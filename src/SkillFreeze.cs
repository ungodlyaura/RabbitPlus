using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private const int StoreRow = 2;
    private const int FreezeKey = 70; // F
    private const int FreezeGamepadButton = 32780; // GameMaker gp_stickr
    private const int FirstFreezable=2;
    private const int FirstUpgrade = 5;
    private const int LastUpgrade = 8;
    private const int MarkerBlue = 0xFFAC49; // GameMaker stores color as BGR.
    private readonly (double X, double Y)?[] upgradeCenters = new (double, double)?[LastUpgrade + 1];
    private sealed record FrozenUpgrade(int Slot, long Item, double Price, long UpgradeBin, long UpgradeIndex, bool Carry);
    private FrozenUpgrade? frozenUpgrade;
    private IHook<ScriptDelegate>? drawItemHook, initInventoryHook, getYHook, getXHook, sparkleHook, numberBubbleHook, typeBubbleHook;
    private (double X, double Y)? drawingFrozenGem;
    private int selectedUpgrade = -1;
    private bool drawingShopSparkles;
    private RValue freezeHint, unfreezeHint, freezeKeyLabel, freezeGamepadLabel, hintFont;
    private bool rerollingShop, freezeKeyHeld;

    private void InitSkillFreeze(IRNSReloaded game) {
        game.addScriptHook("scr_itemsys_draw_item", DrawShopItem, out drawItemHook);
        game.addScriptHook("scr_init_adventure_inventory", ResetFreeze, out initInventoryHook);
        game.addScriptHook("scr_itemsys_getposvy", FreezeVerticalPosition, out getYHook);
        game.addScriptHook("scr_itemsys_getposvx", HideFrozenSparkleX, out getXHook);
        game.addScriptHook("scr_itemsys_draw_itemsparkles", DrawShopSparkles, out sparkleHook);
        game.addScriptHook("scr_draw_bubble_number", DrawPriceBubble, out numberBubbleHook);
        game.addScriptHook("scr_draw_bubble_weapontype", DrawTypeBubble, out typeBubbleHook);
        freezeHint = new RValue("Freeze item");
        unfreezeHint = new RValue("Unfreeze item");
        freezeKeyLabel = new RValue("F");
        coopFreezeKeyLabel = new RValue("G");
        freezeGamepadLabel = new RValue("R3");
        hintFont = game.ExecuteCodeFunction("asset_get_index", [new RValue("font_normal")]) ?? new RValue(-1);
    }

    private RValue* ResetFreeze(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        modifiersStopped=false;
        if(gameRef?.TryGetTarget(out var modifiers)==true)ResetModifiers(modifiers!,carryParty!=null);
        ResetEndless();
        if (joinHooks && gameRef?.TryGetTarget(out var runtime)==true) ResetJoining(runtime!);
        nextContinueExit=nextContinueInput=retryClearSave=0;
        // Retry from defeat can stay in the lobby without ever rebuilding the title.
        // Keep the on-disk defeat marker until this run writes its first safe save.
        if (resume==null && remoteRoute==null) {
            if(protectCheckpoint) JoinLog("fresh adventure: re-enabled checkpoints after defeat");
            protectCheckpoint=false;
        }
        pendingLoadouts.Clear(); pendingCheckpointProtection=false; nextLoadoutAttempt=0;
        ResetStats();
        clearSaved=battleCleared=false;
        restoredClear=null;
        resumedDifficulty=carryParty?.Difficulty??-1;
        if(carryParty is {} next) {
            SetLoop(next.Number);
            JoinLog($"endless fresh inventory loop={next.Number}");
        }
        history = new();
        historyNotch = -1;
        potionGroups.Clear();dirtyPotionRows=0;nextPotionReserve=0;
        frozenUpgrade = null;
        personalFrozen.Clear();
        personalStock.Clear();
        shelfBook.Clear(); iceBook.Clear(); queuedShelves.Clear(); shelfNotch=populatedNotch=-1; ResetShelfRoom();
        remoteFrozenUpgrades.Clear();

        soloOffers=null;
        ClearChestReroll();
        return initInventoryHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private void PrepareFreezeForStock() {
        Array.Clear(upgradeCenters);
        if (rerollingShop) return;
        // Keep the native row neutral for guests. Restore each player's
        // frozen slot from the identity book after population.
        frozenUpgrade=null;
    }

    private void RestoreFrozenPrice(CInstance* self, IReadOnlyList<long>? offers = null) {
        offers ??= currentOffers;
        if (frozenUpgrade is not { } frozen || frozen.Slot >= offers.Count ||
            offers[frozen.Slot] != frozen.Item || gameRef?.TryGetTarget(out var game) != true) return;
        var prices = game!.FindValue(self, "storeSlotCost");
        var entry = prices == null ? null : prices->Get(frozen.Slot);
        if (entry != null && entry->Type == RValueType.Real) entry->Real = frozen.Price;
        RestoreUpgradeField(game, self, "storeSlotUpgradeBin", frozen.Slot, frozen.UpgradeBin);
        RestoreUpgradeField(game, self, "storeSlotUpgradeInd", frozen.Slot, frozen.UpgradeIndex);
    }

    private static long ReadUpgradeField(IRNSReloaded game, CInstance* inventory, string field, int slot) {
        var values = game.FindValue(inventory, field);
        return values != null && values->Type == RValueType.Array && slot < values->ArrayLength()
            ? values->Get(slot)->ToLong(long.MinValue) : long.MinValue;
    }

    private static void RestoreUpgradeField(IRNSReloaded game, CInstance* inventory, string field, int slot, long value) {
        if (value == long.MinValue) return;
        var values = game.FindValue(inventory, field);
        if (values != null && values->Type == RValueType.Array && slot < values->ArrayLength()) {
            var entry = values->Get(slot);
            if (entry->Type == RValueType.Real) entry->Real = value;
            else if (entry->Type == RValueType.Int64) entry->Int64 = value;
            else if (entry->Type == RValueType.Int32) entry->Int32 = (int)value;
        }
    }

    private static long PlayerSelection(IRNSReloaded game, CInstance* self, string key, int player) {
        var value = game.FindValue(self, key);
        if (value == null) return -1;
        var selected = value->Type == RValueType.Array && player < value->ArrayLength() ? value->Get(player) : value;
        return selected == null ? -1 : selected->ToLong(-1);
    }

    private void UpdateFreezeInput(IRNSReloaded game, CInstance* self) {
        if (!settings.Freeze || drawItemHook == null || initInventoryHook == null) return;
        var player = LocalShopPlayer(game, self);
        if (player < 0) {
            selectedUpgrade = -1;
            return;
        }
        var shortcut = coopLobby.IsReady ? CoopFreezeKey : FreezeKey;
        var held = game.ExecuteCodeFunction("keyboard_check", [new RValue((double)shortcut)])?.ToBool() == true;
        var pressed = held && !freezeKeyHeld;
        freezeKeyHeld = held;

        var row = PlayerSelection(game, self, "highlightRow", player);
        var slot = row == StoreRow ? PlayerSelection(game, self, "highlightSlot", player) : -1;
        var nativeUpgradeSelected = slot is >= FirstFreezable and <= LastUpgrade;
        if (!nativeUpgradeSelected) {
            var cursorX = game.ExecuteCodeFunction("device_mouse_x_to_gui", [new RValue(0.0)])?.ToDouble();
            var cursorY = game.ExecuteCodeFunction("device_mouse_y_to_gui", [new RValue(0.0)])?.ToDouble();
            for (var i = FirstFreezable; i <= LastUpgrade; i++) {
                if (upgradeCenters[i] is { } target && Math.Abs((cursorX ?? -999) - target.X) <= 52 &&
                    Math.Abs((cursorY ?? -999) - target.Y) <= 52) {
                    slot = i;
                    break;
                }
            }
        }

        selectedUpgrade = slot is >= FirstFreezable and <= LastUpgrade &&
            upgradeCenters[slot] != null ? (int)slot : -1;
        if (selectedUpgrade is >=FirstFreezable and <FirstUpgrade &&
            PotionSold(selectedUpgrade,ReadUpgradeField(game,self,"storeSlotOPCBin",selectedUpgrade),player))
            selectedUpgrade=-1;
        if (selectedUpgrade < 0 || (!pressed && !(nativeUpgradeSelected && FreezeGamepadPressed(game)))) return;
        if (coopLobby.IsReady && game.utils.GetNumPlayers() > 1) {
            if (coopLobby.IsHost) TogglePersonalFreeze(game, player, selectedUpgrade);
            else SendCoopShopRequest(game, CoopShopAction.FreezeRequest, selectedUpgrade);
            return;
        }
        ToggleFrozenUpgrade(game, self, selectedUpgrade);
    }

    private void ToggleFrozenUpgrade(IRNSReloaded game, CInstance* self, int slot) {
        if (slot is < FirstFreezable or > LastUpgrade || slot >= currentOffers.Length) return;
        var prices = game.FindValue(self, "storeSlotCost");
        var price = prices == null ? null : prices->Get((int)slot);
        if (price == null || price->Type != RValueType.Real) return;
        var offers=ReadShopOffers(game,self) ?? currentOffers;
        if(slot>=offers.Length || PotionSold(slot,ReadUpgradeField(game,self,"storeSlotOPCBin",slot),0)) return;
        var item=offers[slot];
        if(item<0) return;
        if (frozenUpgrade is { } frozen && frozen.Item == item && frozen.Slot == slot) {
            frozenUpgrade = null;
            SaveSoloShelf(game,self);
            PublishFrozenUpgrade(game);
            return;
        }
        frozenUpgrade = new FrozenUpgrade(slot, item, price->Real,
            ReadUpgradeField(game, self, "storeSlotUpgradeBin", slot),
            ReadUpgradeField(game, self, "storeSlotUpgradeInd", slot), Carry: true);
        SaveSoloShelf(game,self);
        logger.PrintMessage($"Rabbit+: offer {item} frozen for the next shop.", logger.ColorGreen);
        PublishFrozenUpgrade(game);
    }

    private static bool FreezeGamepadPressed(IRNSReloaded game) {
        var count = game.ExecuteCodeFunction("gamepad_get_device_count", [])?.ToLong() ?? 0;
        for (var index = 0; index < count; index++) {
            var slot = new RValue((double)index);
            if (game.ExecuteCodeFunction("gamepad_button_check_pressed", [slot, new RValue((double)FreezeGamepadButton)])
                ?.ToBool() == true) return true;
        }
        return false;
    }

    private bool IsFrozenPosition(int argc, RValue** argv) =>
        shopOpen && argc == 2 && argv[0]->ToLong(-1) == StoreRow &&
        gameRef?.TryGetTarget(out var game) == true && FrozenShopSlot(game!) is >= 0 and var slot &&
        argv[1]->ToLong(-1) == slot;

    private RValue* FreezeVerticalPosition(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        var ret = getYHook!.OriginalFunction(self, other, result, argc, argv);
        if (IsFrozenPosition(argc, argv) && ret != null && ret->Type == RValueType.Real &&
            gameRef?.TryGetTarget(out var game) == true) {
            var y = game!.ExecuteScript("scr_itemsys_getposy", self, other, argc, argv);
            if (y is { Type: RValueType.Real } position && Math.Abs(position.Real - ret->Real) <= 80.0)
                ret->Real = position.Real;
        }
        return ret;
    }

    private RValue* HideFrozenSparkleX(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (drawingShopSparkles && IsFrozenPosition(argc, argv)) {
            *result = new RValue(-4096.0);
            return result;
        }
        return getXHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private RValue* DrawShopSparkles(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        var previous = drawingShopSparkles;
        drawingShopSparkles = shopOpen && gameRef?.TryGetTarget(out var game) == true && FrozenShopSlot(game!) >= 0;
        try {
            return sparkleHook!.OriginalFunction(self, other, result, argc, argv);
        } finally {
            drawingShopSparkles = previous;
        }
    }

    private RValue* DrawShopItem(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if(argc==5 && argv[3]->ToLong(-1)>=PartyLayout.Current.Potion(0) &&
           potionGroups.TryGetValue((int)argv[3]->ToLong(),out var group) &&
           group.TryGetValue((int)argv[4]->ToLong(),out int copies)) {
            if(copies==0)return result;
            var drawn=drawItemHook!.OriginalFunction(self,other,result,argc,argv);
            if(copies>1 && gameRef?.TryGetTarget(out var potGame)==true)
                PotionBadge(potGame!,argv[1]->ToDouble(),argv[2]->ToDouble(),copies);
            return drawn;
        }
        if (argc == 5 && argv[3]->ToLong(-1) == ChestRow &&
            !IsCoopLootVisible((int)argv[4]->ToLong(-1))) return result;
        if (IsLootRerollTile(argc, argv) && gameRef?.TryGetTarget(out var lootGame) == true) {
            DrawLootRerollTile(lootGame!, argv[1]->ToDouble(), argv[2]->ToDouble());
            return result;
        }
        if (!shopOpen || argc != 5 || argv[3]->ToLong(-1) != StoreRow)
            return drawItemHook!.OriginalFunction(self, other, result, argc, argv);
        var slot = argv[4]->ToLong(-1);
        if (slot is < FirstFreezable or > LastUpgrade)
            return drawItemHook!.OriginalFunction(self, other, result, argc, argv);

        var x = argv[1]->ToDouble();
        var y = argv[2]->ToDouble();
        upgradeCenters[slot] = (x, y);
        if (gameRef?.TryGetTarget(out var game) != true || FrozenShopSlot(game!) != slot)
            return drawItemHook!.OriginalFunction(self, other, result, argc, argv);

        drawingFrozenGem = (x, y);
        try {
            var ret = drawItemHook!.OriginalFunction(self, other, result, argc, argv);
            DrawPendingFrozenOverlay();
            return ret;
        } finally {
            drawingFrozenGem = null;
        }
    }

    private RValue* DrawPriceBubble(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        DrawPendingFrozenOverlay();
        return numberBubbleHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private RValue* DrawTypeBubble(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        DrawPendingFrozenOverlay();
        return typeBubbleHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private void DrawPendingFrozenOverlay() {
        if (drawingFrozenGem is not { } gem || gameRef?.TryGetTarget(out var game) != true) return;
        drawingFrozenGem = null;
        DrawFrozenSquare(game!, gem.X, gem.Y);
    }

    private void DrawFreezeHint(IRNSReloaded game, CInstance* exitButton) {
        if (!settings.Freeze || selectedUpgrade < 0) return;
        var color = game.ExecuteCodeFunction("draw_get_color", []);
        var alpha = game.ExecuteCodeFunction("draw_get_alpha", []);
        var align = game.ExecuteCodeFunction("draw_get_halign", []);
        var valign = game.ExecuteCodeFunction("draw_get_valign", []);
        var font = game.ExecuteCodeFunction("draw_get_font", []);
        if (color == null || alpha == null || align == null || valign == null || font == null) return;
        if (upgradeCenters[FirstUpgrade] is not { } firstUpgrade) return;
        var left = firstUpgrade.X - 166;
        var y = exitButton->y - 552.0;
        var label = FrozenShopSlot(game) == selectedUpgrade ? unfreezeHint : freezeHint;
        try {
            if (hintFont.Type == RValueType.Ref || hintFont.ToLong(-1) >= 0)
                game.ExecuteCodeFunction("draw_set_font", [hintFont]);
            var width = game.ExecuteCodeFunction("string_width", [label])?.ToDouble() ?? 160;
            var height = game.ExecuteCodeFunction("string_height", [label])?.ToDouble() ?? 20;
            var scale = Math.Min(1, Math.Min(182 / Math.Max(1, width), 20 / Math.Max(1, height)));
            var right = left + 106 + width * scale;

            game.ExecuteCodeFunction("draw_set_color", [new RValue(0x20150F)]);
            game.ExecuteCodeFunction("draw_set_alpha", [new RValue(0.92)]);
            DrawRectangle(game, left, y - 18, right, y + 18, false);
            game.ExecuteCodeFunction("draw_set_alpha", [new RValue(1.0)]);
            game.ExecuteCodeFunction("draw_set_color", [new RValue(0x745B43)]);
            DrawRectangle(game, left, y - 18, right, y + 18, true);
            game.ExecuteCodeFunction("draw_set_color", [new RValue(MarkerBlue)]);
            DrawRectangle(game, left + 9, y - 12, left + 35, y + 12, true);
            DrawRectangle(game, left + 43, y - 12, left + 80, y + 12, true);

            game.ExecuteCodeFunction("draw_set_halign", [new RValue(1.0)]);
            game.ExecuteCodeFunction("draw_set_valign", [new RValue(1.0)]);
            game.ExecuteCodeFunction("draw_text_transformed", [
                new RValue(left + 22), new RValue(y), coopLobby.IsReady ? coopFreezeKeyLabel : freezeKeyLabel,
                new RValue(scale), new RValue(scale), new RValue(0.0)
            ]);
            game.ExecuteCodeFunction("draw_text_transformed", [
                new RValue(left + 61.5), new RValue(y), freezeGamepadLabel,
                new RValue(scale), new RValue(scale), new RValue(0.0)
            ]);
            game.ExecuteCodeFunction("draw_set_halign", [new RValue(0.0)]);
            game.ExecuteCodeFunction("draw_set_color", [new RValue(0xFFF2E2)]);
            game.ExecuteCodeFunction("draw_text_transformed", [
                new RValue(left + 92), new RValue(y), label,
                new RValue(scale), new RValue(scale), new RValue(0.0)
            ]);
        } finally {
            game.ExecuteCodeFunction("draw_set_font", [font.Value]);
            game.ExecuteCodeFunction("draw_set_halign", [align.Value]);
            game.ExecuteCodeFunction("draw_set_valign", [valign.Value]);
            game.ExecuteCodeFunction("draw_set_color", [color.Value]);
            game.ExecuteCodeFunction("draw_set_alpha", [alpha.Value]);
        }
    }

    private static void DrawRectangle(IRNSReloaded game, double x1, double y1, double x2, double y2, bool outline) =>
        game.ExecuteCodeFunction("draw_rectangle", [
            new RValue(x1), new RValue(y1), new RValue(x2), new RValue(y2), new RValue(outline)
        ]);

    private static void DrawFrozenSquare(IRNSReloaded game, double x, double y) {
        var color = game.ExecuteCodeFunction("draw_get_color", []);
        var alpha = game.ExecuteCodeFunction("draw_get_alpha", []);
        if (color == null || alpha == null) return;
        try {
            game.ExecuteCodeFunction("draw_set_color", [new RValue(0xE46B28)]);
            game.ExecuteCodeFunction("draw_set_alpha", [new RValue(0.35)]);
            DrawRectangle(game, x - 50, y - 50, x + 50, y + 50, false);
            game.ExecuteCodeFunction("draw_set_color", [new RValue(MarkerBlue)]);
            game.ExecuteCodeFunction("draw_set_alpha", [new RValue(0.95)]);
            for (var radius = 49; radius <= 51; radius++)
                DrawRectangle(game, x - radius, y - radius, x + radius, y + radius, true);
        } finally {
            game.ExecuteCodeFunction("draw_set_color", [color.Value]);
            game.ExecuteCodeFunction("draw_set_alpha", [alpha.Value]);
        }
    }
}
