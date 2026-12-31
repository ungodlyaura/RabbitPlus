using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? unpackShopStockHook;

    private void InitShopDisplay(IRNSReloaded game) =>
        game.addScriptHook("scrc_h_store_populate", UnpackShopStock, out unpackShopStockHook);

    private RValue* UnpackShopStock(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        var previousCapture = capturedOffers;
        capturedOffers = [];
        RValue* ret;
        try {
            ret = unpackShopStockHook!.OriginalFunction(self, other, result, argc, argv);
            if (capturedOffers.Count > 0) currentOffers = capturedOffers.ToArray();
        } finally {
            capturedOffers = previousCapture;
        }
        if(clientController && storeRoom) {
            applyShelf=true;
            nextShelfPoll=0;
        }
        if (shopOpen && visibleShopInventory != null && gameRef?.TryGetTarget(out var game) == true)
            RefreshStoreDisplay(game!, visibleShopInventory);
        return ret;
    }

    private static void RefreshStoreDisplay(IRNSReloaded game, CInstance* inventory) {
        var displays = game.FindValue(inventory, "infoDisplay");
        if (displays != null && displays->Type == RValueType.Array) {
            for (var i = 0; i < displays->ArrayLength(); i++) {
                var display = displays->Get(i);
                if (display != null && display->Type == RValueType.Object && display->Object != null)
                    game.ExecuteScript("scr_infoviewob_nodata", display->Object, inventory, []);
            }
        }
        game.ExecuteScript("scr_itemsys_update_selectable", inventory, inventory, [new RValue(false)]);
        game.ExecuteScript("scr_itemsys_update_highlightpoints", inventory, inventory, []);
        game.ExecuteScript("scr_itemsys_update_info", inventory, inventory, []);
    }

    // The native shop row contains slot records. Field 1 holds the square
    // ID, and field 1 of that square is the item data ID.
    private static long[]? ReadShopOffers(IRNSReloaded game, CInstance* inventory) =>
        ReadOfferRow(game, inventory, StoreRow);

    private static bool IsSquareMap(RValue* map) => map != null &&
        map->Type is RValueType.Ref or RValueType.Int32 or RValueType.Real;

    private static long[]? ReadOfferRow(IRNSReloaded game, CInstance* inventory, int rowIndex,int field=1,bool allowEmpty=false) {
        if (inventory == null) return null;
        var slots = game.FindValue(inventory, "slots");
        var sizes = game.FindValue(inventory, "rowSize");
        var map = game.FindGlobalValue("squareMap");
        if (!IsSquareMap(map)) map = game.FindValue(inventory, "squareMap");
        if (slots == null || slots->Type != RValueType.Array || slots->ArrayLength() <= rowIndex ||
            sizes == null || sizes->Type != RValueType.Array || sizes->ArrayLength() <= rowIndex ||
            !IsSquareMap(map)) return null;
        var row = slots->Get(rowIndex);
        var count = sizes->Get(rowIndex)->ToLong(-1);
        if (row == null || row->Type != RValueType.Array || count < (allowEmpty?0:1) ||
            count > row->ArrayLength()) return null;

        var offers = new long[count];
        Array.Fill(offers, -1);
        for (var i = 0; i < offers.Length; i++) {
            var slot = row->Get(i);
            if (slot == null || slot->Type != RValueType.Array || slot->ArrayLength() < 2) return null;
            var squareId = slot->Get(1);
            if (squareId == null || squareId->ToLong(-1) < 0) continue;
            var entry = game.ExecuteCodeFunction("ds_map_find_value", [*map, *squareId]);
            if (entry is not { Type: RValueType.Array } square || square.ArrayLength() <= field) return null;
            offers[i] = square.Get(field)->ToLong(-1);
            if (offers[i] < 0) return null;
        }
        return offers;
    }
}
