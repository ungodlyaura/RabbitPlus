using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using Reloaded.Mod.Interfaces;
using Reloaded.Mod.Interfaces.Internal;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod : IMod {
    // YYC event names have stable addresses throughout a game session.
    private readonly Dictionary<nint,string> nativeNames=[];
    private string? EventName(nint address) {
        if(address==0) return null;
        if(nativeNames.TryGetValue(address,out var name)) return name;
        if(nativeNames.Count>=8192) nativeNames.Clear();
        return nativeNames[address]=Marshal.PtrToStringAnsi(address)??"";
    }
    private Settings settings = new();
    private const int Price = 15;
    private const int FixedServiceCount = 2;
    private WeakReference<IRNSReloaded>? gameRef;
    private ILoggerV1 logger = null!;
    private IHook<ScriptDelegate>? openHook, closeHook, populateHook, inputIconHook, closeButtonPressHook;
    private IHook<ScriptDelegate>? createItemHook, registerButtonHook;
    private double refreshButtonOffset;
    private List<long>? capturedOffers;
    private long[] currentOffers = [];
    private CInstance* stockSelf;
    private CInstance* visibleShopInventory;
    private CInstance* stockOther;
    private int stockInstanceId;
    private double? stockSeed;
    private bool shopOpen, needButton, creatingButton, nativeActivation, pending;
    private CInstance* refreshButton;
    private int refreshButtonId = -1;
    private int labelMode = -1;
    private RValue closeButtonAsset;
    private RValue refreshLabel, unaffordableLabel, labelVariable;
    private RValue purchaseSound;

    public void StartEx(IModLoaderV1 loader, IModConfigV1 modConfig) {
        loader.GetController<IReloadedHooks>()?.TryGetTarget(out partyHooks);
        modDirectory=((IModLoader)loader).GetDirectoryForModId(modConfig.ModId);
        settings = Settings.Load(((IModLoader)loader).GetModConfigDirectory(modConfig.ModId));
        coopLobby.ReadRules=()=>LobbyRules.Pack(settings);
        coopLobby.AcceptRules=ApplyHostRules;
        gameRef = loader.GetController<IRNSReloaded>();
        logger = loader.GetLogger();
        StartJoinLog();
        if (gameRef?.TryGetTarget(out var game) == true) game.OnReady += Ready;
    }

    private void Ready() {
        if (gameRef?.TryGetTarget(out var game) != true) return;
        game!.LimitOnlinePlay();
        InstallSkinBorder(game);
        if (!game.addScriptHook("scr_itemsys_open_store", OpenStore, out openHook) ||
            !game.addScriptHook("scr_itemsys_close_store", CloseStore, out closeHook) ||
            !game.addScriptHook("scr_itemsys_populate_store", PopulateStore, out populateHook) ||
            !game.addScriptHook("scr_input_draw_sprite_all_inputs", DrawInputIcon, out inputIconHook) ||
            !game.addScriptHook("scr_closebutton_press", CloseButtonPress, out closeButtonPressHook) ||
            !game.addScriptHook("scr_itemsys_create_item", CreateItem, out createItemHook) ||
            !game.addScriptHook("scr_inventory_register_object", RegisterButton, out registerButtonHook)) {
            logger.PrintMessage("Rabbit+: required game script missing.", logger.ColorRed);
            return;
        }
        refreshLabel = new RValue($"Refresh Shop - {Price} Gold");
        labelVariable = new RValue("storeCloseStr");
        closeButtonAsset = game.ExecuteCodeFunction("asset_get_index", [new RValue("obj_itemCloseButton")]) ?? new RValue(-1);
        unaffordableLabel = new RValue($"Need {Price} Gold");
        purchaseSound = game.ExecuteCodeFunction("asset_get_index", [new RValue("sound_purchase")]) ?? new RValue(-1);
        InitExpandedRows(game);
        InitHotbarLifecycle(game);
        InitNetworkAttacks(game);
        InitNormalizedInput(game);
        InitLobbyOptions(game);
        InstallRewardGuards(game);
        InitPotions(game);
        game.addScriptHook("scr_logodeco_draw",DrawTitlePlus,out logoHook);
        InitSkillFreeze(game);
        InitChestReroll(game);
        game.OnExecuteIt += UpdateShop;
        InitCoopFreeze(game);
        InitCoopShop(game);
        InitShopDisplay(game);
        game.addScriptHook("scr_mousecursor_find_target_fan",NavigateShop,out directionHook);
        InitRunCapture(game);
        InitJoining(game);
        InitContinue(game);
        InitEndless(game);
        InitSupport(game);
        InitPreview(game);
        logger.PrintMessage("Rabbit+ ready.", logger.ColorGreen);
    }

    private RValue* OpenStore(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if(gameRef?.TryGetTarget(out var capacityGame)==true) {
            ReserveLoot(capacityGame!,self);
            if(Number(capacityGame!,"potionSlotCount") is >0 and <9) GrowPotions(capacityGame!,self,9);
        }
        shopOpen = true;
        previewLog=potionLog=0;
        lastForecastShop="";
        kitCache.Clear();
        recentHints.Clear();
        nextKitPoll=0;
        coopShopPlayer = -1;
        needButton = settings.Refresh;
        pending = false;
        var ret = openHook!.OriginalFunction(self, other, result, argc, argv);
        if (gameRef?.TryGetTarget(out var game) == true) {
            if (coopLobby.IsReady && game!.utils.GetNumPlayers() > 1) {
                visibleShopInventory = self;
                BeginPersonalShop(game, self);
            }
            if(!clientController && game!.utils.GetNumPlayers()==1) BeginSoloShelf(game,self);
            CheckPotionCaps(game!,self);
            PublishFrozenUpgrade(game!);
        }
        return ret;
    }

    private RValue* CloseStore(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (settings.Capture && coopLobby.IsHost && gameRef?.TryGetTarget(out var runtime)==true)
            CaptureGuests(runtime!,self);
        if(storeRoom && shelfDirty && !clientController && gameRef?.TryGetTarget(out var shopGame)==true) {
            try { SaveShopProgress(shopGame!,self); } catch(Exception e) { StatWarning("shop checkpoint",e); }
        }
        shopOpen = false;
        visibleShopInventory = null;
        needButton = false;
        pending = false;
        return closeHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private RValue* PopulateStore(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        // Native shops choose their stock before the shop screen opens.
        stockSeed = argc == 1 && argv[0]->Type == RValueType.Real ? argv[0]->Real : null;
        stockSelf = self;
        stockOther = other;
        stockInstanceId = self == null ? -1 : self->ID;
        PrepareFreezeForStock();
        pricedSlots=0;
        capturedOffers = [];
        try {
            var ret = populateHook!.OriginalFunction(self, other, result, argc, argv);
            currentOffers = capturedOffers.ToArray();
            if(gameRef?.TryGetTarget(out var pricing)==true) PricePotions(pricing!,self,currentOffers);
            if(!rerollingShop && gameRef?.TryGetTarget(out var shopRuntime)==true) {
                populatedNotch=CurrentShop(shopRuntime!);
                shelfCount=-1; soloRestored=false; nextShelfPoll=0;
            }
            RestoreFrozenPrice(self);
            return ret;
        } finally {
            capturedOffers = null;
        }
    }

    private RValue* CreateItem(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (capturedChestItems != null && argc == 3 && argv[2]->ToLong(-1) == ChestRow) {
            if(capturedChestItems.Count<endlessDraw.Length) {
                var selected=new RValue((double)endlessDraw[capturedChestItems.Count]);
                capturedChestItems.Add(selected.ToLong());
                RValue** slots=stackalloc RValue*[3]{&selected,argv[1],argv[2]};
                return createItemHook!.OriginalFunction(self,other,result,argc,slots);
            }
            capturedChestItems.Add(argv[0]->ToLong(-1));
        }
        if (capturedOffers == null || argc != 3 || argv[2]->ToLong(-1) != StoreRow)
            return createItemHook!.OriginalFunction(self, other, result, argc, argv);
        if (frozenUpgrade is { } frozen && capturedOffers.Count == frozen.Slot) {
            var item = new RValue((double)frozen.Item);
            RValue** arguments = stackalloc RValue*[3] { &item, argv[1], argv[2] };
            capturedOffers.Add(frozen.Item);
            return createItemHook!.OriginalFunction(self, other, result, argc, arguments);
        }
        capturedOffers.Add(argv[0]->ToLong(-1));
        return createItemHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private bool IsRefreshButton(CInstance* instance) =>
        instance != null && instance == refreshButton && instance->ID == refreshButtonId;

    private RValue* DrawInputIcon(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        // Refresh uses the normal selected-button action. The Exit Store
        // shortcut remains associated with the original instance.
        return IsRefreshButton(self) ? result : inputIconHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private RValue* CloseButtonPress(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (!IsRefreshButton(self))
            return closeButtonPressHook!.OriginalFunction(self, other, result, argc, argv);
        if (shopOpen && nativeActivation) pending = true;
        return result;
    }

    private void UpdateShop(ExecuteItArguments args) {
        if (args.Code == null || args.Self == null || gameRef?.TryGetTarget(out var game) != true) return;
        if (!shopOpen && !creatingButton) return;
        var name = EventName((nint)args.Code->Name);
        if (creatingButton && name == "gml_Object_obj_itemCloseButton_Create_0") {
            refreshButton = args.Self;
            refreshButtonId = args.Self->ID;
            return;
        }
        if (name == "gml_Object_obj_itemSystem_Other_11") {
            CheckPotionCaps(game!,args.Self);
            return;
        }
        if (name == "gml_Object_obj_itemCloseButton_Other_11") {
            nativeActivation = IsRefreshButton(args.Self);
            return;
        }
        if (name == "gml_Object_obj_itemCloseButton_Step_0") nativeActivation = false;
        if (name == "gml_Object_obj_itemSystem_Step_0") visibleShopInventory = args.Self;
        if (coopLobby.IsReady && game!.utils.GetNumPlayers() > 1) {
            UpdateCoopShop(game, args.Self, name);
            return;
        }

        if (name == "gml_Object_obj_itemCloseButton_Step_0") {
            if (needButton && !IsRefreshButton(args.Self) && stockSeed != null && game!.utils.GetNumPlayers() == 1)
                AddRefreshButton(game, args.Self);
            return;
        }
        if (name is not ("gml_Object_obj_itemSystem_Step_0" or "gml_Object_obj_itemCloseButton_Draw_64") ||
            stockSeed == null || game!.utils.GetNumPlayers() != 1) return;

        var balance = GetShopGold(game, 0);
        if (balance == null || balance->Type is not (RValueType.Real or RValueType.Int32 or RValueType.Int64)) return;

        if (name == "gml_Object_obj_itemCloseButton_Draw_64") {
            if (IsRefreshButton(args.Self)) UpdateButtonLabel(game, args.Self, balance->ToLong() >= Price);
            else DrawFreezeHint(game, args.Self);
        } else {
            UpdateFreezeInput(game, args.Self);
            if (pending) {
                pending = false;
                if (balance->ToLong() >= Price) {
                    rerollingShop = true;
                    try {
                        if(Reroll(game, balance)) SaveSoloShelf(game,args.Self);
                    } finally {
                        rerollingShop = false;
                    }
                }
            }
        }
    }

    private RValue* RegisterButton(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (!creatingButton || !IsRefreshButton(self) || argc != 4)
            return registerButtonHook!.OriginalFunction(self, other, result, argc, argv);

        // Registration sets x from the layout offset and also retains that offset
        // for later layout updates. Moving only x leaves the control at Exit Store.
        // This button is anchored to the right edge, so a larger inset moves it left.
        var offset = new RValue(argv[1]->ToDouble() + refreshButtonOffset);
        RValue** positionedArgs = stackalloc RValue*[4] { argv[0], &offset, argv[2], argv[3] };
        return registerButtonHook!.OriginalFunction(self, other, result, argc, positionedArgs);
    }

    private void AddRefreshButton(IRNSReloaded game, CInstance* exitButton) {
        var width = game.FindValue(exitButton, "width");
        if (width == null || closeButtonAsset.ToLong(-1) < 0 && closeButtonAsset.Type != RValueType.Ref) return;
        refreshButtonOffset = width->ToDouble() + 24;
        var x = exitButton->x - refreshButtonOffset;
        var y = exitButton->y;
        needButton = false;
        labelMode = -1;
        refreshButton = null;
        refreshButtonId = -1;
        creatingButton = true;
        try {
            // Creating the same object registers a real focus target in the
            // game's menu cursor system, including its usual confirm action.
            game.ExecuteCodeFunction("instance_create_layer", [
                new RValue(x), new RValue((double)y), new RValue((double)exitButton->layerID), closeButtonAsset
            ]);
        } finally {
            creatingButton = false;
        }
        if (refreshButton != null) {
            var scales = game.FindValue(refreshButton, "textScX");
            if (scales != null) *scales = new RValue(scales->ToDouble() * 0.86);
        }
    }

    private void UpdateButtonLabel(IRNSReloaded game, CInstance* button, bool affordable) {
        var mode = affordable ? 0 : 1;
        if (mode != labelMode) {
            var label = affordable ? refreshLabel : unaffordableLabel;
            game.ExecuteCodeFunction("variable_instance_set", [new RValue((double)button->ID), labelVariable, label]);
            labelMode = mode;
        }
        if (!affordable) {
            // The disabled button should stay steady even when selected.
            var focus = game.FindValue(button, "mouse_focus");
            if (focus != null) *focus = new RValue(false);
        }
    }

    private bool Reroll(IRNSReloaded game, RValue* balance) {
        if (stockSelf == null || game.ExecuteCodeFunction("instance_exists", [new RValue((double)stockInstanceId)])?.ToLong() != 1) return false;
        var previousOffers = ReadShopOffers(game, visibleShopInventory) ?? currentOffers;
        var previousItems = previousOffers.Skip(FixedServiceCount).Where(item => item >= 0).ToHashSet();
        if (previousItems.Count == 0) {
            logger.PrintMessage("Rabbit+: couldn't read any current shop offers. Gold unchanged.", logger.ColorRed);
            return false;
        }

        var previousSeed = stockSeed!.Value;
        var previousCount = previousOffers.Skip(FixedServiceCount).Count(item => item >= 0);
        if (!TryPopulateFromFreshPools(game, previousItems, previousCount)) {
            game.ExecuteScript("scr_itemsys_populate_store", stockSelf, stockOther, [new RValue(previousSeed)]);
            logger.PrintMessage("Rabbit+: couldn't create complete, non-repeating stock. Gold unchanged.", logger.ColorRed);
            return false;
        }

        if (stagingNativeStock && nativeShopArguments == null) {
            game.ExecuteScript("scr_itemsys_populate_store", stockSelf, stockOther, [new RValue(previousSeed)]);
            logger.PrintMessage("Rabbit+: missing native stock update. Gold unchanged.", logger.ColorRed);
            return false;
        }

        RefreshStoreDisplay(game, visibleShopInventory != null ? visibleShopInventory : stockSelf);
        var remaining = balance->ToLong() - Price;
        if (!WriteBalance(balance, remaining)) return false;
        logger.PrintMessage($"Shop rerolled for {Price} gold. Balance: {remaining}.", logger.ColorGreen);
        PlayPurchaseSound(game);
        return true;
    }

    private static bool WriteBalance(RValue* balance, long value) {
        switch (balance->Type) {
            case RValueType.Real: balance->Real = value; return true;
            case RValueType.Int32: balance->Int32 = (int)value; return true;
            case RValueType.Int64: balance->Int64 = value; return true;
            default: return false;
        }
    }

    private void PlayPurchaseSound(IRNSReloaded game) {
        var enabled = game.FindGlobalValue("soundEnabled");
        if (enabled != null && !enabled->ToBool()) return;
        if (purchaseSound.Type == RValueType.Ref || purchaseSound.ToLong(-1) >= 0)
            game.ExecuteCodeFunction("audio_play_sound", [purchaseSound, new RValue(0.0), new RValue(false), new RValue(0.16)]);
    }

    private const int RegularPotionPool = 28;
    private const int SpecialPotionPool = 29;

    private static List<RValue> ReadShopPool(IRNSReloaded game, RValue pool) {
        var items = new List<RValue>();
        if (pool.Type != RValueType.Ref) return items;
        var size = game.ExecuteCodeFunction("ds_list_size", [pool])?.ToLong(-1) ?? -1;
        if (size is < 1 or > 4096) return items;
        for (var i = 0; i < size; i++) {
            var item = game.ExecuteCodeFunction("ds_list_find_value", [pool, new RValue((double)i)]);
            if (item is { } value && value.ToLong(-1) >= 0) items.Add(value);
        }
        return items;
    }

    private bool TryPopulateFromFreshPools(IRNSReloaded game, HashSet<long> previousItems, int previousCount) {
        // Restrict the native generator's item pools for this call only. The
        // original lists are kept alive and never edited.
        var pools = game.FindGlobalValue("possibleTreasure");
        if (pools == null || pools->Type != RValueType.Array) return false;
        var length = pools->ArrayLength();
        if (length < 1 || length > 128) return false;
        var replacements = new List<(int Index, RValue Original, RValue Temporary)>();
        try {
            var freshPotions = length > SpecialPotionPool
                ? ReadShopPool(game, *pools->Get(RegularPotionPool))
                    .Concat(ReadShopPool(game, *pools->Get(SpecialPotionPool)))
                    .Where(item => !previousItems.Contains(item.ToLong(-1)))
                    .DistinctBy(item => item.ToLong(-1)).ToArray()
                : [];
            for (var i = 0; i < length; i++) {
                var pool = *pools->Get(i);
                var original = ReadShopPool(game, pool);
                if (pool.Type != RValueType.Ref || original.Count == 0) continue;

                var items = original.Where(item => !previousItems.Contains(item.ToLong(-1))).ToList();
                // The shop can draw from two potion pools. Fill a depleted
                // pool from the other one so the generator can still offer potions.
                if (i is RegularPotionPool or SpecialPotionPool && items.Count < 3) {
                    var present = items.Select(item => item.ToLong(-1)).ToHashSet();
                    items.AddRange(freshPotions.Where(item => present.Add(item.ToLong(-1))));
                }
                if (items.Count == 0 || items.SequenceEqual(original)) continue;
                var temporary = game.ExecuteCodeFunction("ds_list_create", []);
                if (temporary == null) return false;
                replacements.Add((i, pool, temporary.Value));
                foreach (var item in items) game.ExecuteCodeFunction("ds_list_add", [temporary.Value, item]);
                *pools->Get(i) = temporary.Value;
            }
            long[] lastOffers = [];
            long[] lastRepeated = [];
            for (var attempt = 0; attempt < 64; attempt++) {
                var seed = System.Security.Cryptography.RandomNumberGenerator.GetInt32(1, int.MaxValue);
                if (seed == stockSeed) seed--;
                if (game.ExecuteScript("scr_itemsys_populate_store", stockSelf, stockOther,
                    [new RValue((double)seed)]) == null) continue;

                var offers = ReadShopOffers(game, visibleShopInventory) ?? currentOffers;
                var repeated = offers.Select((item, slot) => (item, slot)).Skip(FixedServiceCount)
                    .Where(offer => previousItems.Contains(offer.item) &&
                        !(frozenUpgrade is { } frozen && offer.slot == frozen.Slot && offer.item == frozen.Item))
                    .Select(offer => offer.item).Distinct().ToArray();
                var replacementCount = offers.Skip(FixedServiceCount).Count(item => item >= 0);
                if (replacementCount >= previousCount && repeated.Length == 0) return true;
                lastOffers = offers;
                lastRepeated = repeated;
            }
            logger.PrintMessage($"Rabbit+: 64 stock seeds failed (target {previousCount}, " +
                $"last stock [{string.Join(", ", lastOffers)}], repeats [{string.Join(", ", lastRepeated)}]).", logger.ColorRed);
            return false;
        } finally {
            foreach (var (index, original, temporary) in replacements) {
                *pools->Get(index) = original;
                game.ExecuteCodeFunction("ds_list_destroy", [temporary]);
            }
        }
    }

    public void Suspend() { }
    public void Resume() { }
    public bool CanSuspend() => false;
    public void Unload() { }
    public bool CanUnload() => false;
    public Action Disposing => () => { };
}
