using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private const int ChestRow = 1;
    private IHook<ScriptDelegate>? populateLootHook, openLootHook, layoutLootHook, closeLootHook, selectLootHook, lootPositionHook;
    private List<long>? capturedChestItems;
    private long[] endlessDraw=[];
    private bool ChestRerolls => loop==0 && settings.Chest;
    private static bool IsTreasureItem(IRNSReloaded g,RValue* data,long id) {
        if(id<0 || id>=data->ArrayLength()) return false;
        var key=Cell(Cell(Cell(data,(int)id),0),0);
        return key!=null && key->Type==RValueType.String && LootRerollOffers.IsLoot(g.GetString(key));
    }
    private long[] Pool(IRNSReloaded g,bool all=false) {
        if(loop==0 && !all) return ReadChestPool(g);
        var pools=g.FindGlobalValue("possibleTreasure");
        var data=g.FindGlobalValue("itemData");
        if(pools==null || pools->Type!=RValueType.Array || data==null || data->Type!=RValueType.Array) return [];
        var ids=new HashSet<long>();
        for(int i=0;i<pools->ArrayLength();i++)
            foreach(long id in ReadChestPool(g,i)) if(id>=0) ids.Add(id);
        // possibleTreasure contains class upgrades and other non-equipment rows too.
        foreach(long id in ids.ToArray()) if(!IsTreasureItem(g,data,id)) ids.Remove(id);
        return ids.ToArray();
    }
    private long[] freshChestItems = [];
    private CInstance* chestInventory;
    private int chestInventoryId = -1;
    private bool nativeChestOpen,openingChest, pendingChestReroll, expandedLootSlots;
    private int rerollLootSlot = -1;
    private long chestPlaceholder;
    private SoloChestOffers? soloOffers;
    private RValue lootRollerAsset, maxLootSlotsVariable;
    private RValue rerollLootLabel, rerollLootDescription;
    private IHook<ScriptDelegate>? chestInfoHook, lootRowPositionHook, inventoryToggleHook, refreshLootInfoHook, lootNamesHook;
    private bool chestInventoryHidden, refreshLootInfo;
    private readonly HashSet<int> refreshedLootInfo = new();

    private void InitChestReroll(IRNSReloaded game) {
        if (!game.addScriptHook("scr_itemsys_open_loot_table", OpenLoot, out openLootHook) ||
            !game.addScriptHook("scr_itemsys_populate_loot_end", LayoutLoot, out layoutLootHook) ||
            !game.addScriptHook("scr_itemsys_setpos_loot", PositionLoot, out lootPositionHook) ||
            !game.addScriptHook("scr_itemsys_close_loot_table", CloseLoot, out closeLootHook) ||
            !game.addScriptHook("scr_itemlootroll_set_slot", SelectLoot, out selectLootHook) ||
            !game.addScriptHook("scr_itemsys_populate_loot", PopulateLoot, out populateLootHook)) {
            logger.PrintMessage("Chest Reroll: required game script missing.", logger.ColorRed);
            return;
        }
        rerollLootLabel = new RValue("Reroll");
        rerollLootDescription = new RValue("Choose from a fresh set of items.");
        game.addScriptHook("scr_itemsys_update_info", UpdateRerollInfo, out chestInfoHook);
        if(!game.addScriptHook("scr_lvlupinfo_draw_loot",DrawLootNames,out lootNamesHook))
            JoinLog("native chest label hook unavailable");
        game.addScriptHook("scr_lootinfo_refresh", RefreshNativeLootInfo, out refreshLootInfoHook);
        game.addScriptHook("scr_itemsys_setpos_loot_row", PositionLootRow, out lootRowPositionHook);
        game.addScriptHook("scr_invviewtoggle_press", ToggleChestInventory, out inventoryToggleHook);
        maxLootSlotsVariable = new RValue("maxLootSlots");
        lootRollerAsset = game.ExecuteCodeFunction("asset_get_index", [new RValue("obj_itemLootRoller")]) ?? new RValue(-1);
        InitCoopChest(game);
        game.addScriptHook("scr_itemlootroll_skip",SkipPage,out skipPageHook);
        game.OnExecuteIt += UpdateChestReroll;
    }

    private void ClearChestReroll() {
        if (rebuildingChest) return;
        gridRewards=0;
        pendingChestFocus=0;
        nativeRewardCount=0;
        lateOpeningStock=openingExpanded=false;
        alternateChestVoters = 0;
        refreshLootInfo = false;
        refreshedLootInfo.Clear();
        chestInventoryHidden = false;
        pendingChestReroll = false;
        coopChestActive = coopChestRerolled = false;
        rerollVoters = 0;
        originalChestClaims = 0;
        expandedLootSlots = false;
        chestInventory = null;
        chestInventoryId = -1;
        freshChestItems = [];
        rerollLootSlot = -1;
    }

    private RValue* PopulateLoot(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (rebuildingChest) return result;
        soloOffers=null;
        ClearChestReroll();
        historyNotch = -1;
        if (gameRef?.TryGetTarget(out var game) != true ||
            game!.utils.GetNumPlayers() != 1 && (!coopLobby.IsHost ||
            (loop==0 && !settings.Capture && !coopChestSupported)))
            return populateLootHook!.OriginalFunction(self, other, result, argc, argv);

        var items = new List<long>();
        int scene=CurrentShop(game);
        bool opening=settings.BigChest && loop==0 && history.IsOpeningChest(scene) &&
            (game.utils.GetNumPlayers()==1 || coopLobby.IsReady && coopChestSupported);
        var pool=Pool(game,opening);
        var draw=opening?LootRerollOffers.Draw(pool,LootRerollOffers.MaxItems,Random.Shared):[];
        opening=draw.Length==LootRerollOffers.MaxItems;
        endlessDraw=loop>0?LootRerollOffers.Draw(pool,5,Random.Shared):opening?draw:[];
        capturedChestItems = items;
        RValue* ret;
        try {
            ret = populateLootHook!.OriginalFunction(self, other, result, argc, argv);
        } finally {
            capturedChestItems = null;
            endlessDraw=[];
        }
        if (items.Count is < 1 or > 5 || items.Any(item => item < 0)) return ret;

        bool shared=loop==0 && coopChestSupported && coopLobby.IsReady && game.utils.GetNumPlayers()>1;
        if(opening) items=draw.ToList();
        else if(shared && ChestRerolls && items.Count<5)
            items=CompleteNativeChest(game,items.ToArray()).ToList();
        long[] replacements = [];
        if (ChestRerolls && (game.utils.GetNumPlayers() == 1 || coopChestSupported))
            replacements=LootRerollOffers.Alternate(items.ToArray(),pool,CurrentShop(game),loop);
        if(loop>0) JoinLog($"endless chest pool={pool.Length} first={string.Join(',',items)} alternate={string.Join(',',replacements)}");
        if(opening || shared && ChestRerolls) openingStock=new(history,scene,items.ToArray(),replacements);
        if ((settings.Capture || opening) && (coopLobby.IsHost || game.utils.GetNumPlayers() == 1)) {
            historyNotch = CurrentShop(game);
            history.Record(historyNotch, items.ToArray(), replacements, []);
            if (hostController) JoinLog($"record chest={historyNotch} first={items.Count} alternate={replacements.Length}");
        }
        PrioritizeForecast(items.Concat(replacements));
        if (replacements.Length == 0 && !opening) return ret;
        if(game.utils.GetNumPlayers()==1)
            soloOffers=new(CurrentShop(game),items.ToArray(),replacements);
        freshChestItems = replacements;
        chestPlaceholder = items[0];
        if (game.utils.GetNumPlayers() > 1) PublishChestOffers(game);
        chestInventory = self;
        chestInventoryId = self->ID;
        logger.PrintMessage($"Chest Reroll: initial rewards [{string.Join(", ", items)}].", logger.ColorGreen);
        return ret;
    }

    private static long[] ReadChestPool(IRNSReloaded game,int index=-1) {
        var type = game.FindGlobalValue("treasureTypeCurrent");
        var pools = game.FindGlobalValue("possibleTreasure");
        var poolIndex = index>=0 ? index : type == null ? -1 : type->ToLong(-1);
        if (pools == null || pools->Type != RValueType.Array || poolIndex < 0 || poolIndex >= pools->ArrayLength())
            return [];
        var pool = pools->Get((int)poolIndex);
        if (pool == null || pool->Type != RValueType.Ref) return [];
        var size = game.ExecuteCodeFunction("ds_list_size", [*pool])?.ToLong(-1) ?? -1;
        if (size is < 1 or > 4096) return [];

        var candidates = new long[size];
        for (var i = 0; i < candidates.Length; i++) {
            candidates[i] = game.ExecuteCodeFunction(
                "ds_list_find_value", [*pool, new RValue((double)i)])?.ToLong(-1) ?? -1;
        }
        return candidates;
    }

    private RValue* OpenLoot(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        lootDeadline=0;
        if(gameRef?.TryGetTarget(out var tableGame)==true) ExpandLootTable(tableGame!,PartyLayout.Current.Slots);
        if(gameRef?.TryGetTarget(out var capacityGame)==true) ReserveLoot(capacityGame!,self);
        if (displayedPage==null && lootRoom) nativeChestOpen=true;
        if(displayedPage==null && lootRoom && !rebuildingChest && gameRef?.TryGetTarget(out var healGame)==true)ChestHealing(healGame!,self);
        if(displayedPage==null && loop==0 && !rebuildingChest && gameRef?.TryGetTarget(out var opened)==true)
            history.OpenChest(CurrentShop(opened!));
        if (displayedPage==null && loop==0 && gameRef?.TryGetTarget(out var game) == true && game!.utils.GetNumPlayers() > 1)
            PrepareCoopChest(game, self);
        if(displayedPage==null && ChestRerolls && !rebuildingChest &&
           gameRef?.TryGetTarget(out var runtime)==true && runtime!.utils.GetNumPlayers()==1 &&
           soloOffers is {} prepared && prepared.Available(CurrentShop(runtime))) {
            chestInventory=self;
            chestInventoryId=self->ID;
            chestPlaceholder=prepared.Placeholder;
        }
        openingChest = IsChestInventory(self) && (displayedPage!=null || coopChestActive ||
            gameRef?.TryGetTarget(out var local)==true && local!.utils.GetNumPlayers()==1);
        try {
            var ret=openLootHook!.OriginalFunction(self, other, result, argc, argv);
            if(openingChest && gameRef?.TryGetTarget(out var g)==true) {
                RefreshChestDescriptions(g!,self);
                if(displayedPage==null && coopChestActive) {
                    var visible=ReadOfferRow(g!,self,ChestRow);
                    JoinLog($"opened chest scene={CurrentShop(g!)} party={g!.utils.GetNumPlayers()} requested={nativeRewardCount} occupied={visible?.Count(id=>id>=0)} marker={rerollLootSlot} alternate={freshChestItems.Length}");
                }
            }
            return ret;
        } finally {
            openingChest = false;
        }
    }

    private bool IsChestInventory(CInstance* self) =>
        self != null && self == chestInventory && self->ID == chestInventoryId;

    private RValue* LayoutLoot(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (displayedPage is {} page && openingChest && argc==1) {
            var countArg=new RValue((double)page.Items!.Length);
            RValue** pageArgs=stackalloc RValue*[1]{&countArg};
            argv=pageArgs;
            if (!page.CanReroll) return layoutLootHook!.OriginalFunction(self,other,result,argc,argv);
        }
        if (!openingChest || !IsChestInventory(self) || argc != 1 || gameRef?.TryGetTarget(out var game) != true)
            return layoutLootHook!.OriginalFunction(self, other, result, argc, argv);

        int requested=(int)argv[0]->ToLong(-1);
        if(displayedPage==null && !rebuildingChest) {
            nativeRewardCount=requested;
            requested=ExpandOpeningChest(game!,self,requested);
            if(freshChestItems.Length==0) {
                var visible=new RValue((double)requested);
                RValue** args=stackalloc RValue*[1]{&visible};
                return layoutLootHook!.OriginalFunction(self,other,result,argc,args);
            }
        }
        var slots = game!.FindValue(self, "slots");
        var sizes = game.FindValue(self, "rowSize");
        var row = Cell(slots,ChestRow);
        var size = Cell(sizes,ChestRow);
        if (row == null || size == null || row->Type != RValueType.Array) {
            JoinLog($"chest layout missing row requested={requested}");
            return layoutLootHook!.OriginalFunction(self, other, result, argc, argv);
        }
        int capacity=Math.Min((int)size->ToLong(-1),row->ArrayLength());
        if(displayedPage==null && !coopChestActive && game.utils.GetNumPlayers()==1 && soloOffers is {} plan) {
            int scene=CurrentShop(game);
            freshChestItems=plan.Layout(scene,requested,capacity);
            JoinLog($"solo chest scene={scene} requested={requested} capacity={capacity} choices={freshChestItems.Length} spent={plan.Spent}");
            if(freshChestItems.Length>0 && settings.Capture && scene==historyNotch)
                history.AlignUnclaimed(scene,plan.Original(freshChestItems.Length),freshChestItems);
        } else if(coopChestActive && !coopChestRerolled && displayedPage==null && requested>0 &&
            requested<freshChestItems.Length && requested<=capacity) {
            freshChestItems=freshChestItems[..requested];
            if(coopLobby.IsHost && settings.Capture && historyNotch==CurrentShop(game) &&
                ReadOfferRow(game,self,ChestRow) is {} first)
                history.AlignUnclaimed(historyNotch,first[..requested],freshChestItems);
        } else if(requested!=freshChestItems.Length)
            return layoutLootHook!.OriginalFunction(self, other, result, argc, argv);
        if(freshChestItems.Length==0 || capacity<freshChestItems.Length)
            return layoutLootHook!.OriginalFunction(self, other, result, argc, argv);

        var template = row->Get(0);
        if (template == null || template->Type != RValueType.Array || template->ArrayLength() < 4)
            return layoutLootHook!.OriginalFunction(self, other, result, argc, argv);
        // Clone the slot shape and clear its square ID. The game creates
        // and registers a new square for the selectable Reroll tile.
        var fields = CopyEntries(*template);
        fields[1] = new RValue(-1.0);
        var extraSlot = new RValue(fields);
        rerollLootSlot = freshChestItems.Length;
        if (row->ArrayLength() <= rerollLootSlot)
            row->ArrayPush(extraSlot);
        else {
            var spare = row->Get(rerollLootSlot);
            if (spare != null && spare->Type == RValueType.Array && spare->ArrayLength() >= 2 &&
                spare->Get(1)->ToLong(-1) >= 0) {
                game.ExecuteScript("scr_itemsys_delete_square_rowslot", self, other,
                    [new RValue((double)ChestRow), new RValue((double)rerollLootSlot)]);
            }
            row->Set(rerollLootSlot, extraSlot);
        }
        if (row->ArrayLength() <= rerollLootSlot) {
            rerollLootSlot = -1;
            return layoutLootHook!.OriginalFunction(self, other, result, argc, argv);
        }

        var count = new RValue((double)(rerollLootSlot + 1));
        *size = count;
        CreateLootSquare(game, self, other, chestPlaceholder);
        SizeRoller(game,rerollLootSlot+1);
        RValue** arguments = stackalloc RValue*[1] { &count };
        JoinLog($"chest reroll ready slot={rerollLootSlot}");
        return layoutLootHook!.OriginalFunction(self, other, result, argc, arguments);
    }

    private RValue* PositionLoot(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) =>
        PositionLootWithReroll(lootPositionHook!, self, other, result, argc, argv);

    private RValue* PositionLootRow(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) =>
        PositionLootWithReroll(lootRowPositionHook!, self, other, result, argc, argv);

    // The compact name list, card positioning and native row layout iterate
    // rowSize independently. Expose only reward slots for those calls, restoring
    // the full row before input, item drawing or co-op vote resolution runs.
    private RValue* WithRewardSlots(IHook<ScriptDelegate> hook,CInstance* self,CInstance* other,
        RValue* result,int argc,RValue** argv) {
        if(rerollLootSlot is <1 or >LootRerollOffers.MaxItems || chestInventory==null || coopChestRerolled ||
           gameRef?.TryGetTarget(out var g)!=true)
            return hook.OriginalFunction(self,other,result,argc,argv);
        var size=Cell(g!.FindValue(chestInventory,"rowSize"),ChestRow);
        if(size==null || size->ToLong(-1)<=rerollLootSlot)
            return hook.OriginalFunction(self,other,result,argc,argv);
        var saved=*size;
        *size=new RValue((double)rerollLootSlot);
        try {return hook.OriginalFunction(self,other,result,argc,argv);}
        finally {*size=saved;}
    }

    private RValue* DrawLootNames(CInstance* self,CInstance* other,RValue* result,int argc,RValue** argv) =>
        IsChestInventory(self) ? WithRewardSlots(lootNamesHook!,self,other,result,argc,argv)
                              : lootNamesHook!.OriginalFunction(self,other,result,argc,argv);

    private RValue* PositionLootWithReroll(IHook<ScriptDelegate> hook, CInstance* self, CInstance* other,
        RValue* result, int argc, RValue** argv) {
        if (!IsChestInventory(self) || argc!=1 || gameRef?.TryGetTarget(out var game)!=true)
            return hook.OriginalFunction(self,other,result,argc,argv);
        int visible=(int)argv[0]->ToLong(-1);
        int rewards=rerollLootSlot>0?rerollLootSlot:visible;
        if(rewards is <1 or >LootRerollOffers.MaxItems || visible<rewards || (rerollLootSlot<0 && rewards<=5))
            return hook.OriginalFunction(self,other,result,argc,argv);
        int columns=Math.Min(5,rewards);
        var count=new RValue((double)columns);
        RValue** arguments=stackalloc RValue*[1]{&count};
        var size=Cell(game!.FindValue(self,"rowSize"),ChestRow);
        if(size==null) return hook.OriginalFunction(self,other,result,argc,argv);
        var saved=*size;
        *size=count;
        RValue* ret;
        try { ret=hook.OriginalFunction(self,other,result,argc,arguments); }
        finally { *size=saved; }
        var row=Cell(game.FindValue(self,"slots"),ChestRow);
        if(Cell(row,rewards-1)==null) return ret;
        gridRewards=0;
        if(rewards>5) {
            PositionGrid(game,self,row,rewards);
            Assign(game,self,"lootCount",new RValue((double)(rewards+(rerollLootSlot>=0?1:0))));
            return ret;
        }
        var marker=Cell(row,rerollLootSlot);
        if(Cell(marker,3)!=null) {
            var left=row->Get(0);
            var right=row->Get(columns-1);
            *marker->Get(2)=new RValue((left->Get(2)->ToDouble()+right->Get(2)->ToDouble())/2);
            *marker->Get(3)=new RValue(row->Get(columns/2)->Get(3)->ToDouble()-330);
        }
        Assign(game,self,"lootCount",new RValue((double)(rewards+(rerollLootSlot>=0?1:0))));
        return ret;
    }

    private RValue* ToggleChestInventory(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (chestInventory == null || gameRef?.TryGetTarget(out var game) != true)
            return inventoryToggleHook!.OriginalFunction(self, other, result, argc, argv);
        var mode = game!.FindGlobalValue("uiCharMode");
        var before = mode == null ? -1 : mode->ToLong(-1);
        var ret = inventoryToggleHook!.OriginalFunction(self, other, result, argc, argv);
        if (chestInventory!=null && mode != null && mode->ToLong(-1) != before) {
            // The toggle moves the squares but keeps the old card surfaces.
            // Refresh after the native layout finishes in either direction.
            refreshLootInfo=true;
            refreshedLootInfo.Clear();
            Assign(game,chestInventory,"lootRefreshStringWidths",new RValue(true));
            chestInventoryHidden = !chestInventoryHidden;
            if(gridRewards>5) Assign(game,chestInventory,"lootSmallStrings",new RValue(false));
            game.ExecuteScript("scr_itemsys_update_highlightpoints", chestInventory, chestInventory, []);
        }
        return ret;
    }

    private void SetMaxLootSlots(IRNSReloaded game, int count) {
        var roller = game.ExecuteCodeFunction("instance_find", [lootRollerAsset, new RValue(0.0)]);
        if (roller != null && game.ExecuteCodeFunction("instance_exists", [roller.Value])?.ToBool() == true)
            game.ExecuteCodeFunction("variable_instance_set",
                [roller.Value, maxLootSlotsVariable, new RValue((double)count)]);
    }

    private static void CreateLootSquare(IRNSReloaded game, CInstance* self, CInstance* other, long item) =>
        game.ExecuteScript("scr_itemsys_create_item", self, other,
            [new RValue((double)item), new RValue(0.0), new RValue((long)ChestRow)]);

    private RValue* CloseLoot(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (displayedPage!=null && !changingPage) return result;
        if (lootRoom && !changingPage && !rebuildingChest && !pendingChestReroll &&
            !(coopChestActive && !coopChestRerolled && rerollVoters!=0) && nativeChestOpen) {
            nativeChestOpen=false;
            lootClosed=true;
            if (hostController && historyNotch>=0 && gameRef?.TryGetTarget(out var runtime)==true) {
                // A deliberate skip counts at resolution. A pending disconnect does not.
                int removing=RemovalMask(runtime!);
                foreach(var (p,id) in RemoteRabbits(runtime!,self))
                    if ((removing & (1<<p))==0 && !pendingGuests.ContainsKey(id))
                        history.Participate(historyNotch,id);
            }
        }
        if (IsChestInventory(self)) {
            if (rebuildingChest) return result;
            if (coopChestActive && !coopChestRerolled && rerollVoters!=0 &&
                (pendingChestReroll || gameRef?.TryGetTarget(out var chestGame)==true && AllChestPlayersAccountedFor(chestGame!))) {
                pendingChestReroll = true;
                return result;
            }
            if(gameRef?.TryGetTarget(out var game)==true) {
                if(expandedLootSlots) SetMaxLootSlots(game!,5);
                if(gridRewards>5) Assign(game!,self,"lootSmallStrings",new RValue(false));
            }
            remoteChestOffers=remoteFirst=[];
            confirmedVoters=0;
            ClearChestReroll();
        }
        return closeLootHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private RValue* SelectLoot(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (argc != 2) return selectLootHook!.OriginalFunction(self, other, result, argc, argv);

        var player = argv[0]->ToLong(-1);
        var slot = argv[1]->ToLong(-1);
        if (displayedPage!=null) {
            if (gameRef?.TryGetTarget(out var runtime)==true) PickPage(runtime!,player,slot);
            *result=new RValue();
            return result;
        }
        if (coopChestActive && coopChestRerolled && player is >= 0 and < PartyLayout.MaxSlots && slot >= 0 &&
            (alternateChestVoters & (1 << (int)player)) == 0)
            return result;
        if (freshChestItems.Length == 0 || rerollLootSlot < 0)
            return selectLootHook!.OriginalFunction(self, other, result, argc, argv);
        if (coopChestActive && player is >= 0 and < PartyLayout.MaxSlots) {
            if (slot == rerollLootSlot && gameRef?.TryGetTarget(out var game) == true &&
                game!.utils.GetNumPlayers() == 1) {
                rerollVoters = 1;
                pendingChestReroll = true;
                return result;
            }
            // The visible marker is the only cursor target. Resolve all
            // votes for it together before native contested-item rolls.
            if (slot==rerollLootSlot) rerollVoters|=1<<(int)player;
            else rerollVoters&=~(1<<(int)player);
            return selectLootHook!.OriginalFunction(self,other,result,argc,argv);
        }
        if (!coopChestActive && player == 0 && slot == rerollLootSlot && soloOffers?.Spent!=true) {
            pendingChestReroll = true;
            return result;
        }
        return selectLootHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private bool HideRerollLootInfo(IRNSReloaded game, CInstance* info) {
        if (rerollLootSlot < 0 || chestInventory == null) return false;
        var slot = game.FindValue(info, "slotId");
        if (slot == null || slot->ToLong(-1) < rerollLootSlot) return false;
        var hidden = game.FindValue(info, "isHidden");
        if (hidden != null) *hidden = new RValue(true);
        Assign(game,info,"shouldDraw",new RValue(false));
        Assign(game,info,"alpha",new RValue(0.0));
        return true;
    }

    private RValue* RefreshNativeLootInfo(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (gameRef?.TryGetTarget(out var game) == true && HideRerollLootInfo(game!, self)) {
            game!.ExecuteScript("scr_infoview_reset", self, other, []);
            HideRerollLootInfo(game, self);
            *result = new RValue();
            return result;
        }
        return WithRewardSlots(refreshLootInfoHook!,self,other,result,argc,argv);
    }

    private void UpdateChestReroll(ExecuteItArguments args) {
        if (args.Code == null || args.Self == null || gameRef?.TryGetTarget(out var game) != true) return;
        var eventName = EventName((nint)args.Code->Name);
        if (eventName is "gml_Object_obj_lootInfo_Draw_64" or "gml_Object_obj_lootInfo_Draw_74") {
            HideRerollLootInfo(game!, args.Self);
            return;
        }
        if (refreshLootInfo && eventName is "gml_Object_obj_lootInfo_Step_0" or "gml_Object_obj_lootInfo_Step_2") {
            if (refreshedLootInfo.Add(args.Self->ID))
                game!.ExecuteScript("scr_lootinfo_refresh", args.Self, args.Self, []);
            return;
        }
        if (eventName != "gml_Object_obj_itemLootRoller_Step_0") return;
        try { TimedLoot(game!,args.Self); } catch(Exception ex) { StatWarning("loot timer",ex); }
        if(chestInventory!=null && runInventory==chestInventory && Number(game!,"uiState")==1)
            FocusChestReward(game!,chestInventory);
        if (displayedPage!=null) { RestrictPage(game!,args.Self); return; }
        if (coopChestActive && !coopChestRerolled) {
            if(game!.ExecuteCodeFunction("instance_exists",[new RValue((double)chestInventoryId)])?.ToBool()!=true) return;
            SyncChestRound(game);
            if (rerollVoters != 0 && AllChestPlayersAccountedFor(game!))
                pendingChestReroll = true;
        }
        if (!pendingChestReroll) return;
        // A fully resolved native vote is also sufficient if a host
        // message was lost during the Steam compatibility handshake.
        pendingChestReroll = false;
        if (game!.ExecuteCodeFunction("instance_exists", [new RValue((double)chestInventoryId)])?.ToBool() != true)
            return;

        if (freshChestItems.Length == 0) return;
        if (coopChestActive) {
            BeginAlternateChestRound(game, args.Self, args.Self);
            return;
        }
        var inventory = chestInventory;
        var rewards = freshChestItems;
        soloOffers?.Spend();
        freshChestItems = [];
        rerollLootSlot = -1;
        ReplaceChestRow(game,inventory,rewards);
        game.ExecuteScript("scr_itemsys_populate_loot_end", inventory, inventory, [new RValue((double)rewards.Length)]);
        RefreshChestDescriptions(game, inventory);
        logger.PrintMessage($"Chest rerolled. Fresh rewards [{string.Join(", ", rewards)}].", logger.ColorGreen);
    }

    private void RefreshChestDescriptions(IRNSReloaded game, CInstance* inventory) {
        // Each loot tile owns a separate description object. Refresh each
        // live object on its next Step after all new squares have registered.
        refreshLootInfo = true;
        refreshedLootInfo.Clear();
        Assign(game,inventory,"lootSmallStrings",new RValue(false));
        if(gridRewards>5) Assign(game,inventory,"lootRefreshStringWidths",new RValue(true));
        FocusChestReward(game,inventory,true);
        RefreshStoreDisplay(game, inventory);
        // The item system is still offscreen and has zero registered targets
        // during open. Bind each local input once its actual squares exist.
        pendingChestFocus=0;
        for(int p=0;p<Math.Min(PartyLayout.Current.Slots,game.utils.GetNumPlayers());p++) {
            int port=(int)PlayerField(game,"inputP2I",p);
            if(port>=0 && PlayerField(game,"inputI2P",port)==p) pendingChestFocus|=1<<p;
        }
        focusFrames=90;
    }

    private int pendingChestFocus,focusFrames;
    private void BindChestFocus(IRNSReloaded game,CInstance* inventory) {
        if(pendingChestFocus==0 || !IsChestInventory(inventory) || chestInventoryHidden) return;
        if(--focusFrames<0) {pendingChestFocus=0;return;}
        if(FieldInt(game,inventory,"mousesq_number")<=0 || Number(game,"uiState")!=1) return;
        var row=Cell(game.FindValue(inventory,"slots"),ChestRow);
        int count=(int)At(game.FindValue(inventory,"rowSize"),ChestRow);
        if(count<1 || count>LootRerollOffers.MaxItems+1) return;
        for(int p=0;p<game.utils.GetNumPlayers();p++) {
            if((pendingChestFocus & (1<<p))==0)continue;
            int port=(int)PlayerField(game,"inputP2I",p);
            if(port<0 || PlayerField(game,"inputI2P",port)!=p)continue;
            for(int i=0;i<count;i++) {
                if(i==rerollLootSlot || !(At(Cell(row,i),1)>=0) || !FocusRegistered(game,inventory,port,ChestRow,i)) continue;
                pendingChestFocus &= ~(1<<p);
                JoinLog($"chest focus input={port} reward={i} cursor={CursorAt(game,port)}");
                break;
            }
        }
    }

    private bool IsRerollHighlighted(IRNSReloaded game) {
        if (rerollLootSlot < 0 || chestInventory == null || chestInventoryHidden) return false;
        var player = coopChestActive || displayedPage!=null ? coopChestPlayer : 0;
        return player >= 0 && PlayerSelection(game, chestInventory, "highlightRow", player) == ChestRow &&
            PlayerSelection(game, chestInventory, "highlightSlot", player) == rerollLootSlot;
    }

    private RValue* UpdateRerollInfo(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if(PartyLayout.Current.Slots>4 && gameRef?.TryGetTarget(out var infoGame)==true && !PartyInfoReady(infoGame!,infoGame!.utils.GetNumPlayers())) {
            if(result!=null) *result=new RValue(0.0);
            return result;
        }
        if(IsChestInventory(self) && !openingChest && gameRef?.TryGetTarget(out var focus)==true)
        {
            if(gridRewards>5) Assign(focus!,self,"lootSmallStrings",new RValue(false));
            FocusChestReward(focus!,self);
        }
        if (!IsChestInventory(self) || gameRef?.TryGetTarget(out var game) != true || !IsRerollHighlighted(game!))
            return chestInfoHook!.OriginalFunction(self, other, result, argc, argv);

        var selected = game!.FindValue(self, "highlightSlot");
        var player = coopChestActive || displayedPage!=null ? coopChestPlayer : 0;
        var index = selected != null && selected->Type == RValueType.Array && player >= 0 && player < selected->ArrayLength()
            ? selected->Get(player) : null;
        if (index == null) return chestInfoHook!.OriginalFunction(self, other, result, argc, argv);
        var saved = *index;
        *index = new RValue(-1.0);
        try {
            return chestInfoHook!.OriginalFunction(self, other, result, argc, argv);
        } finally {
            *index = saved;
        }
    }

    private bool IsLootRerollTile(int argc, RValue** argv) =>
        !coopChestRerolled && rerollLootSlot >= 0 && argc == 5 && argv[3]->ToLong(-1) == ChestRow &&
        argv[4]->ToLong(-1) == rerollLootSlot;

    private void DrawLootRerollTile(IRNSReloaded game, double x, double y) {
        var color = game.ExecuteCodeFunction("draw_get_color", []);
        var alpha = game.ExecuteCodeFunction("draw_get_alpha", []);
        var align = game.ExecuteCodeFunction("draw_get_halign", []);
        var valign = game.ExecuteCodeFunction("draw_get_valign", []);
        var font = game.ExecuteCodeFunction("draw_get_font", []);
        if (color == null || alpha == null || align == null || valign == null || font == null) return;
        try {
            game.ExecuteCodeFunction("draw_set_alpha", [new RValue(1.0)]);
            game.ExecuteCodeFunction("draw_set_color", [new RValue(0x251509)]);
            DrawRectangle(game, x - 60, y - 37, x + 60, y + 37, false);
            game.ExecuteCodeFunction("draw_set_color", [new RValue(MarkerBlue)]);
            DrawRectangle(game, x - 60, y - 37, x + 60, y + 37, true);
            game.ExecuteCodeFunction("draw_set_halign", [new RValue(1.0)]);
            game.ExecuteCodeFunction("draw_set_valign", [new RValue(1.0)]);
            if (hintFont.Type == RValueType.Ref || hintFont.ToLong(-1) >= 0)
                game.ExecuteCodeFunction("draw_set_font", [hintFont]);
            var width = game.ExecuteCodeFunction("string_width", [rerollLootLabel])?.ToDouble() ?? 100;
            var height = game.ExecuteCodeFunction("string_height", [rerollLootLabel])?.ToDouble() ?? 24;
            var scale = Math.Min(1, Math.Min(100 / Math.Max(1, width), 24 / Math.Max(1, height)));
            game.ExecuteCodeFunction("draw_text_transformed",
                [new RValue(x), new RValue(y), rerollLootLabel, new RValue(scale), new RValue(scale), new RValue(0.0)]);
            if (IsRerollHighlighted(game)) {
                if(gridRewards>5) { x+=260; y-=69; }
                game.ExecuteCodeFunction("draw_set_color", [new RValue(0x251509)]);
                DrawRectangle(game, x - 180, y + 46, x + 180, y + 92, false);
                game.ExecuteCodeFunction("draw_set_color", [new RValue(MarkerBlue)]);
                DrawRectangle(game, x - 180, y + 46, x + 180, y + 92, true);
                var descriptionWidth = game.ExecuteCodeFunction("string_width", [rerollLootDescription])?.ToDouble() ?? 330;
                var descriptionScale = Math.Min(0.8, 330 / Math.Max(1, descriptionWidth));
                game.ExecuteCodeFunction("draw_text_transformed",
                    [new RValue(x), new RValue(y + 69), rerollLootDescription,
                     new RValue(descriptionScale), new RValue(descriptionScale), new RValue(0.0)]);
            }
        } finally {
            game.ExecuteCodeFunction("draw_set_font", [font.Value]);
            game.ExecuteCodeFunction("draw_set_halign", [align.Value]);
            game.ExecuteCodeFunction("draw_set_valign", [valign.Value]);
            game.ExecuteCodeFunction("draw_set_color", [color.Value]);
            game.ExecuteCodeFunction("draw_set_alpha", [alpha.Value]);
        }
    }
}
