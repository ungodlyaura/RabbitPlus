using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private const int NativeStoreStockMessage = 24;
    private readonly Dictionary<ulong, long> lastCoopRequest = new();
    private IHook<ScriptDelegate>? sendNativeShopHook;
    private bool stagingNativeStock;
    private RValue[]? nativeShopArguments;

    private void InitCoopShop(IRNSReloaded game) =>
        game.addScriptHook("scr_lobbyhost_call_all", StageNativeShopStock, out sendNativeShopHook);

    private RValue* StageNativeShopStock(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (!stagingNativeStock || argc != 4 || argv[0]->ToLong(-1) != NativeStoreStockMessage)
            return sendNativeShopHook!.OriginalFunction(self, other, result, argc, argv);

        // The native command carries only the command ID and undefined
        // arguments. It reads the stock when it actually writes the packet.
        if (argv[1]->Type != RValueType.Undefined || argv[2]->Type != RValueType.Undefined ||
            argv[3]->Type != RValueType.Undefined) return result;
        nativeShopArguments = [*argv[0], *argv[1], *argv[2], *argv[3]];
        return result;
    }

    private long nextCoopRequest = DateTime.UtcNow.Ticks;
    private long nextCoopReceipt = DateTime.UtcNow.Ticks;
    private long lastCoopReceipt;
    private int coopShopPlayer = -1;

    private static bool IsPlayerOwnedByClient(IRNSReloaded game, CInstance* inventory, long client, int player) =>
        client >= 0 && player >= 0 && player < game.utils.GetNumPlayers() &&
        game.ExecuteScript("scr_client_plbin_check", inventory, inventory,
            [new RValue((double)client), new RValue((double)player)])?.ToBool() == true;

    private static RValue* GetShopGold(IRNSReloaded game, int player) {
        if (player < 0) return null;
        var gold = game.FindGlobalValue("playerGold");
        if (gold == null || gold->Type != RValueType.Array || player >= gold->ArrayLength()) return null;
        // The game's shop reads playerGold[player][0]. The second index is
        // the currency, so it stays zero even when a guest is player one.
        var wallet = gold->Get(player);
        if (wallet == null) return null;
        if (wallet->Type == RValueType.Array)
            return wallet->ArrayLength() > 0 ? wallet->Get(0) : null;
        return wallet;
    }

    private void SendCoopShopRequest(IRNSReloaded game, CoopShopAction action, int slot) {
        var shop = CurrentShop(game);
        if (shop >= 0) coopLobby.SendShopMessage(new CoopShopMessage(action, shop, slot, -1, ++nextCoopRequest));
    }

    private bool ExecuteCoopRefresh(IRNSReloaded game, int player) {
        var balance = GetShopGold(game, player);
        var shop = CurrentShop(game);
        if (shop < 0 || balance == null || balance->ToLong(-1) < Price || stockSeed == null ||
            sendNativeShopHook == null) return false;
        var inventory = visibleShopInventory != null ? visibleShopInventory : stockSelf;
        if (inventory == null) return false;
        BeginPersonalShop(game, inventory);
        if (!personalStock.TryGetValue(player, out var before) ||
            CapturePersonalStock(game, inventory) is not { } localStock) return false;

        var local = LocalShopPlayer(game, inventory);
        var savedSeed = stockSeed;
        var savedFreeze = frozenUpgrade;
        var savedOffers = currentOffers;
        ShopStock? refreshed = null;
        nativeShopArguments = null;
        stagingNativeStock = true;
        rerollingShop = true;
        try {
            if (player != local) ApplyPersonalStock(game, inventory, before);
            currentOffers = before.Items;
            frozenUpgrade = personalFrozen.GetValueOrDefault(player);
            var goldBefore = balance->ToLong();
            if (Reroll(game, balance)) {
                refreshed = CapturePersonalStock(game, inventory);
                if (refreshed == null) WriteBalance(balance, goldBefore);
            }
        } finally {
            rerollingShop = false;
            stagingNativeStock = false;
            nativeShopArguments = null;
            stockSeed = savedSeed;
            frozenUpgrade = savedFreeze;
            if (player != local || refreshed == null) {
                ApplyPersonalStock(game, inventory, localStock);
                currentOffers = savedOffers;
                RefreshStoreDisplay(game, inventory);
            }
        }
        if (refreshed == null) return false;
        personalStock[player] = refreshed;
        RememberShelf(player);
        PublishPersonalStock(shop, player, refreshed);
        coopLobby.SendShopMessage(new CoopShopMessage(CoopShopAction.RefreshPaid, shop, player, -1, ++nextCoopReceipt));
        return true;
    }

    private void ApplyCoopRefreshFee(IRNSReloaded game, CoopShopMessage message) {
        if (CurrentShop(game) != message.Shop || message.Sequence <= lastCoopReceipt) return;
        var balance = GetShopGold(game, message.Slot);
        if (balance == null || balance->ToLong(-1) < Price) return;
        if (!WriteBalance(balance, balance->ToLong() - Price)) return;
        lastCoopReceipt = message.Sequence;
        if (message.Slot == coopShopPlayer) PlayPurchaseSound(game);
    }

    private void UpdateCoopShop(IRNSReloaded game, CInstance* instance, string? name) {
        if (name == "gml_Object_obj_itemCloseButton_Step_0") {
            if (needButton && coopShopPlayer >= 0 && !IsRefreshButton(instance))
                AddRefreshButton(game, instance);
        } else if (name == "gml_Object_obj_itemCloseButton_Draw_64") {
            if (IsRefreshButton(instance)) {
                var balance = GetShopGold(game, coopShopPlayer);
                UpdateButtonLabel(game, instance, balance != null && balance->ToLong(-1) >= Price);
            } else {
                DrawFreezeHint(game, instance);
            }
        } else if (name == "gml_Object_obj_itemSystem_Step_0") {
            coopShopPlayer = LocalShopPlayer(game, instance);
            BeginPersonalShop(game, instance);
            UpdateFreezeInput(game, instance);
            if (!pending) return;
            pending = false;
            var balance = GetShopGold(game, coopShopPlayer);
            if (balance == null || balance->ToLong(-1) < Price) return;
            if (coopLobby.IsHost)
                _ = ExecuteCoopRefresh(game, coopShopPlayer);
            else
                SendCoopShopRequest(game, CoopShopAction.RefreshRequest, coopShopPlayer);
        }
    }
}
