using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private const int CoopFreezeKey = 71; // G. F opens chat in online runs.
    private RValue coopFreezeKeyLabel;
    private readonly Dictionary<int, CoopShopMessage> remoteFrozenUpgrades = new();
    private IHook<ScriptDelegate>? packStoreHook;

    private void InitCoopFreeze(IRNSReloaded game) {
        game.addScriptHook("scr_lobbyhost_buff_storepopulate", PackCoopStore, out packStoreHook);
        game.OnExecuteIt += UpdateCoopLobby;
    }

    private RValue* PackCoopStore(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        // Native replication can happen before the populate call returns.
        if (capturedOffers is {} stock && gameRef?.TryGetTarget(out var g)==true)
            PricePotions(g!,stockSelf,stock);
        if (!coopLobby.IsReady && capturedOffers is { } offers)
            RestoreFrozenPrice(stockSelf, offers);
        return packStoreHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private static int CurrentShop(IRNSReloaded game) {
        var shop = game.FindGlobalValue("notchCurrentTotal");
        return shop == null ? -1 : (int)shop->ToLong(-1);
    }

    private int LocalShopPlayer(IRNSReloaded game, CInstance* inventory) {
        if (!coopLobby.IsReady) return 0;
        var owner = game.FindGlobalValue("clientOwnId");
        if (owner == null || owner->ToLong(-1) < 0) return -1;
        for (var i = 0; i < game.utils.GetNumPlayers(); i++) {
            if (IsPlayerOwnedByClient(game, inventory, owner->ToLong(-1), i)) return i;
        }
        return -1;
    }

    private int FrozenShopSlot(IRNSReloaded game) {
        if (!coopLobby.IsReady) return frozenUpgrade?.Slot ?? -1;
        if (coopLobby.IsHost) return personalFrozen.TryGetValue(coopShopPlayer, out var frozen) ? frozen.Slot : -1;
        if (remoteFrozenUpgrades.TryGetValue(coopShopPlayer, out var state) &&
            state.Shop == CurrentShop(game)) return state.Slot;
        return -1;
    }

    private void HandleCoopShopMessage(IRNSReloaded game, ulong sender, CoopShopMessage message) {
        if(message.Action==CoopShopAction.TimedPick) {
            if(!coopLobby.IsHost && message.Shop==CurrentShop(game))
                forcedPicks[(message.Shop,(int)message.Sequence,message.Slot)]=(int)message.Item;
            return;
        }
        if ((!settings.Refresh && message.Action is CoopShopAction.RefreshRequest or CoopShopAction.RefreshPaid) ||
            (!settings.Freeze && message.Action is CoopShopAction.FreezeRequest or CoopShopAction.FrozenState) ||
            (!ChestRerolls && message.Action == CoopShopAction.ChestOffer)) return;
        if (message.Action == CoopShopAction.FrozenState) {
            if (message.Sequence is >= 0 and < PartyLayout.MaxSlots)
                remoteFrozenUpgrades[(int)message.Sequence] = message;
            return;
        }
        if (message.Action == CoopShopAction.RefreshPaid) {
            ApplyCoopRefreshFee(game, message);
            return;
        }
        if (message.Action is CoopShopAction.ChestOffer or CoopShopAction.ChestInitial or CoopShopAction.ChestRound) {
            ReceiveChestOffer(game, message);
            return;
        }
        if (!storeRoom || CurrentShop(game) != message.Shop || stockSelf == null ||
            game.ExecuteCodeFunction("instance_exists", [new RValue((double)stockInstanceId)])?.ToBool() != true ||
            message.Sequence <= lastCoopRequest.GetValueOrDefault(sender)) return;
        lastCoopRequest[sender] = message.Sequence;
        if (message.Action == CoopShopAction.FreezeRequest) {
            for (var player = 0; player < game.utils.GetNumPlayers(); player++) {
                if (IsPlayerOwnedByClient(game, stockSelf, coopLobby.ClientId(sender), player)) {
                    TogglePersonalFreeze(game, player, message.Slot);
                    break;
                }
            }
        }
        else if (IsPlayerOwnedByClient(game, stockSelf, coopLobby.ClientId(sender), message.Slot))
            _ = ExecuteCoopRefresh(game, message.Slot);
    }

    private void TogglePersonalFreeze(IRNSReloaded game, int player, int slot) {
        var inventory = visibleShopInventory != null ? visibleShopInventory : stockSelf;
        if (inventory == null || slot is < FirstFreezable or > LastUpgrade) return;
        BeginPersonalShop(game, inventory);
        if (!personalStock.TryGetValue(player, out var stock) || stock.Items[slot] < 0) return;
        var item = stock.Items[slot];
        if(PotionSold(slot,stock.Fields[3][slot].ToLong(0),player))return;
        if (personalFrozen.TryGetValue(player, out var existing) && existing.Item == item && existing.Slot == slot) {
            personalFrozen.Remove(player);
        } else {
            personalFrozen[player] = new FrozenUpgrade(slot, item, stock.Fields[0][slot].ToDouble(),
                stock.Fields[5][slot].ToLong(long.MinValue), stock.Fields[6][slot].ToLong(long.MinValue), Carry: true);
        }
        RememberShelf(player);
        PublishFrozenUpgrade(game);
    }

    private void PublishFrozenUpgrade(IRNSReloaded game) {
        var shop = CurrentShop(game);
        if (!coopLobby.IsReady || !coopLobby.IsHost || shop < 0) return;
        for (var player = 0; player < game.utils.GetNumPlayers(); player++) {
            var frozen = personalFrozen.GetValueOrDefault(player);
            coopLobby.SendShopMessage(new CoopShopMessage(CoopShopAction.FrozenState, shop,
                frozen?.Slot ?? -1, frozen?.Item ?? -1, player));
        }
    }
}
