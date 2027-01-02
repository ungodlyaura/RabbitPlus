using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? chestHighlightHook, chestPickupHook, chestRollHook, chestFinishedHook, chestUpdateRollHook, chestEraseHook;
    private bool coopChestSupported, coopChestActive, coopChestRerolled;
    private int coopChestPlayer, remoteChestNotch = -1, rerollVoters;
    private long[] remoteChestOffers = [];
    private int originalChestClaims, alternateChestVoters;
    private bool rebuildingChest;

    private IHook<ScriptDelegate>? canEditHook;
    private RValue* CanEditInventory(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        var ret=canEditHook!.OriginalFunction(s,o,r,n,a);
        if(ret==null || !ret->ToBool() || s==null || gameRef?.TryGetTarget(out var g)!=true) return ret;
        int p=FieldInt(g!,s,"mouse_player");
        if(!PartyLayout.Current.Contains(p)) return ret;
        int row=(int)PlayerSelection(g!,s,"highlightRow",p);
        // Other_11 calls this before sending a purchase to peers. Reject
        // foreign inventory clicks here as well as at the pickup itself.
        if(row>=3 && !PartyLayout.Current.CanEditRow(p,row)) *ret=new RValue(false);
        if(row==StoreRow && storeRoom) {
            int slot=(int)PlayerSelection(g!,s,"highlightSlot",p);
            if(slot is >=FirstUpgrade and <=LastUpgrade) {
                var wallet=GetShopGold(g!,p);
                if(wallet==null || !PartyLayout.CanBuyGem(wallet->ToLong(-1),At(g!.FindValue(s,"storeSlotCost"),slot)))
                    *ret=new RValue(false);
            }
        }
        return ret;
    }

    private void InitCoopChest(IRNSReloaded game) {
        game.addScriptHook("scr_itemsys_can_edit",CanEditInventory,out canEditHook);
        coopChestSupported = game.addScriptHook("scr_itemsys_update_highlightpoints", UpdateChestHighlight, out chestHighlightHook) &&
            game.addScriptHook("scr_itemsys_pickup", AwardChestLoot, out chestPickupHook) &&
            game.addScriptHook("scr_itemlootroll_to_roll_step", StartChestRoll, out chestRollHook) &&
            game.addScriptHook("scr_itemlootroll_update_finished", FinishChestRoll, out chestFinishedHook) &&
            game.addScriptHook("scr_itemlootroll_update_roll", UpdateChestRoll, out chestUpdateRollHook) &&
            game.addScriptHook("scr_itemsys_erase_loot_table", EraseChestLoot, out chestEraseHook);
    }

    private long[] remoteFirst=[];
    private int confirmedVoters;
    private void PublishChestOffers(IRNSReloaded game) {
        int scene=CurrentShop(game);
        if(scene<0 || !coopLobby.IsHost) return;
        if(HasOpeningStock(game)) Publish(CoopShopAction.ChestInitial,openingStock!.First);
        Publish(CoopShopAction.ChestOffer,freshChestItems);
        void Publish(CoopShopAction kind,long[] items) {
            for(int i=0;i<items.Length;i++)
                coopLobby.SendShopMessage(new(kind,scene,i,items[i],items.Length));
        }
    }

    private void ReceiveChestOffer(IRNSReloaded game, CoopShopMessage message) {
        if(loop!=0 || coopLobby.IsHost || message.Shop<CurrentShop(game)) return;
        if(remoteChestNotch!=message.Shop) {
            remoteChestNotch=message.Shop;
            remoteFirst=remoteChestOffers=[];
            confirmedVoters=0;
        }
        if(message.Action==CoopShopAction.ChestRound) {
            if(!ChestRerolls || coopChestRerolled || remoteChestOffers.Length!=message.Sequence ||
                remoteChestOffers.Any(id=>id<0)) return;
            confirmedVoters=message.Slot;
            return;
        }
        var data=game.FindGlobalValue("itemData");
        if(data==null || data->Type!=RValueType.Array || message.Item>=data->ArrayLength()) return;
        bool first=message.Action==CoopShopAction.ChestInitial;
        if(first && !IsTreasureItem(game,data,message.Item)) return;
        ref var items=ref (first?ref remoteFirst:ref remoteChestOffers);
        if(items.Length!=message.Sequence) items=Enumerable.Repeat(-1L,(int)message.Sequence).ToArray();
        items[message.Slot]=message.Item;
        if(items.Any(id=>id<0)) return;
        PrioritizeForecast(items);
        if(remoteFirst.Length>0 && remoteFirst.All(id=>id>=0) &&
            (!ChestRerolls || remoteChestOffers.Length==remoteFirst.Length && remoteChestOffers.All(id=>id>=0))) {
            bool changed=openingStock==null || openingStock.Scene!=message.Shop ||
                !openingStock.First.SequenceEqual(remoteFirst);
            openingStock=new(history,message.Shop,remoteFirst.ToArray(),remoteChestOffers.ToArray());
            lateOpeningStock |= coopChestActive && !coopChestRerolled && nativeRewardCount>0 &&
                displayedPage==null &&
                !openingChest && message.Shop==CurrentShop(game) && (!openingExpanded || changed);
        }
        if(!first && coopChestActive && !coopChestRerolled && message.Shop==CurrentShop(game)
            && rerollLootSlot>0 && rerollLootSlot<=remoteChestOffers.Length)
            freshChestItems=remoteChestOffers[..rerollLootSlot];
    }

    private void SyncChestRound(IRNSReloaded g) {
        if(coopLobby.IsHost || remoteChestNotch!=CurrentShop(g) || chestInventory==null) return;
        if(lateOpeningStock && HasOpeningStock(g) && rerollVoters==0 && originalChestClaims==0) {
            lateOpeningStock=false;
            // The old marker must not be mistaken for a reward while rebuilding.
            rerollLootSlot=-1;
            openingChest=true;
            try {
                g.ExecuteScript("scr_itemsys_populate_loot_end",chestInventory,chestInventory,
                    [new RValue((double)nativeRewardCount)]);
            } finally { openingChest=false; }
            RefreshChestDescriptions(g,chestInventory);
        }
        if(confirmedVoters==0 || (confirmedVoters>>g.utils.GetNumPlayers())!=0) return;
        rerollVoters=confirmedVoters;
        // For mixed votes the original awards must execute on this peer
        // before deleting their squares. All-reroll votes have no awards.
        if(!pendingChestReroll && !AllChestPlayersAccountedFor(g)) return;
        freshChestItems=remoteChestOffers.ToArray();
        pendingChestReroll=true;
    }

    private void PrepareCoopChest(IRNSReloaded game, CInstance* inventory) {
        if (!coopChestSupported || !coopLobby.IsReady || rebuildingChest || coopChestRerolled) return;
        if(HasOpeningStock(game)) {
            freshChestItems=openingStock!.Alternate;
            chestPlaceholder=openingStock.First[0];
            chestInventory=inventory;
            chestInventoryId=inventory->ID;
        } else if (!coopLobby.IsHost || !IsChestInventory(inventory) || freshChestItems.Length==0) {
            var originals = ReadOfferRow(game, inventory, ChestRow);
            if (originals == null) return;
            originals = originals.TakeWhile(item => item >= 0).ToArray();
            if (originals.Length is < 1 or > 5) return;
            if(ChestRerolls && originals.Length<5) originals=CompleteNativeChest(game,originals);
            bool received=!coopLobby.IsHost && remoteChestNotch==CurrentShop(game) &&
                originals.Length==remoteChestOffers.Length && remoteChestOffers.All(item=>item>=0);
            freshChestItems = !ChestRerolls ? [] : received ? remoteChestOffers.ToArray() :
                LootRerollOffers.Alternate(originals,Pool(game),CurrentShop(game),loop);
            if(ChestRerolls) openingStock=new(history,CurrentShop(game),originals,freshChestItems);
            if(!received) JoinLog($"recovered chest offer scene={CurrentShop(game)} count={originals.Length}");
            chestPlaceholder = originals[0];
            chestInventory = inventory;
            chestInventoryId = inventory->ID;
        }
        if (!IsChestInventory(inventory)) return;
        if(coopLobby.IsHost) PublishChestOffers(game);
        coopChestPlayer = LocalShopPlayer(game, inventory);
        coopChestActive = true;
    }

    private bool IsCoopLootVisible(int slot) {
        if (!coopChestRerolled && chestInventoryHidden && rerollLootSlot >= 0 && slot >= rerollLootSlot)
            return false;
        if (!coopChestActive || coopChestRerolled) return true;
        return rerollLootSlot < 0 || slot <= rerollLootSlot;
    }

    private RValue* StartChestRoll(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if(settings.SharedLoot && gameRef?.TryGetTarget(out var shareGame)==true)
            try { SharePicks(shareGame!,self,other); } catch(Exception ex) { StatWarning("shared loot",ex); }
        if (coopChestActive && !coopChestRerolled && rerollLootSlot >= 0 &&
            gameRef?.TryGetTarget(out var game) == true) {
            var votes = game!.FindValue(self, "rolledSlot");
            if (votes != null && votes->Type == RValueType.Array) {
                int players=Math.Min(votes->ArrayLength(),game.utils.GetNumPlayers());
                long[] selected=new long[players];
                for(int p=0;p<players;p++) selected[p]=votes->Get(p)->ToLong(-1);
                rerollVoters|=LootRerollOffers.Voters(selected,rerollLootSlot);
                if(rerollVoters!=0 && AllChestPlayersAccountedFor(game)) {
                    pendingChestReroll=true;
                    return result;
                }
                var finished=game.FindValue(self,"lootFinished");
                if(Cell(finished,players-1)!=null)
                    for(int p=0;p<players;p++) if((rerollVoters & (1<<p))!=0) {
                        *votes->Get(p)=new RValue(-10.0);
                        *finished->Get(p)=new RValue(true);
                    }
            }
        }
        return chestRollHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private RValue* AwardChestLoot(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if(argc==3) {
            int buyer=(int)argv[0]->ToLong(-1),source=(int)argv[1]->ToLong(-1);
            if(source>=3 && !PartyLayout.Current.CanEditRow(buyer,source)) {
                JoinLog($"blocked foreign inventory pickup player={buyer} row={source}");
                if(result!=null) *result=new RValue(-1.0);
                return result;
            }
        }
        if(argc==3 && !settings.UnlimitedLoot && argv[1]->ToLong(-1)==ChestRow && argv[0]->ToLong(-1) is >=0 and <PartyLayout.MaxSlots and var cappedPlayer &&
           PartyLayout.Current.Contains((int)cappedPlayer) && gameRef?.TryGetTarget(out var cappedGame)==true &&
           At(cappedGame!.FindValue(self,"rowSize"),PartyLayout.Current.Loot((int)cappedPlayer))>=6) {
            originalChestClaims|=1<<(int)cappedPlayer; return result;
        }
        if (displayedPage!=null && argc==3 && argv[1]->ToLong(-1)==ChestRow) return result;
        if(storeRoom && argc==3 && argv[1]->ToLong(-1)==StoreRow && argv[2]->ToLong(-1)==1) {
            // Repeated level purchases modify no offers. Keep the native RPC,
            // debounce disk snapshots, and refresh only the display multiplier.
            levelSaveAfter=Environment.TickCount64+450;
            var retLevel=chestPickupHook!.OriginalFunction(self,other,result,argc,argv);
            if(!clientController) shelfDirty=true;
            kitCache.Remove((int)argv[0]->ToLong(-1));
            partyPreviews.Clear();
            recentHints.Clear();
            nextKitPoll=0;
            refreshForecast=true;
            return retLevel;
        }
        if (storeRoom && coopLobby.IsReady && argc == 3 && argv[1]->ToLong(-1) == StoreRow &&
            self != null && gameRef?.TryGetTarget(out var game) == true)
            return PurchaseFromPersonalStock(game!, self, other, result, argc, argv);
        if (coopChestActive && coopChestRerolled && argc == 3 && argv[1]->ToLong(-1) == ChestRow &&
            argv[0]->ToLong(-1) is >= 0 and < PartyLayout.MaxSlots and var playerIndex &&
            (alternateChestVoters & (1 << (int)playerIndex)) == 0)
            return result;
        if (coopChestActive && !coopChestRerolled && rerollLootSlot >= 0 && argc == 3 &&
            argv[1]->ToLong(-1) == ChestRow && argv[2]->ToLong(-1) >= rerollLootSlot) {
            var player = argv[0]->ToLong(-1);
            if (player is >= 0 and < PartyLayout.MaxSlots) rerollVoters |= 1 << (int)player;
            return result;
        }
        // Read the actual square before native pickup deletes it. Synthetic votes
        // have already returned above. Never infer a winner from a cursor or vote.
        long taken = -1;
        var notch = historyNotch;
        if (notch >= 0 && argc == 3 && argv[1]->ToLong(-1) == ChestRow &&
            argv[2]->ToLong(-1) is >= 0 and < LootRerollOffers.MaxItems and var slot &&
            gameRef?.TryGetTarget(out var runtime) == true &&
            ReadOfferRow(runtime!, self, ChestRow) is { } row && slot < row.Length)
            taken = row[slot];
        if(argc==3 && argv[1]->ToLong(-1)==StoreRow && gameRef?.TryGetTarget(out var store)==true)
        {
            var purchase=BuyUpgrade(store!,self,other,result,argc,argv);
            if(!clientController && storeRoom) SaveSoloShelf(store!,self);
            return purchase;
        }
        var ret = chestPickupHook!.OriginalFunction(self, other, result, argc, argv);
        if (taken >= 0) {
            history.Award(notch, taken);
            if (gameRef?.TryGetTarget(out var g)==true && RemoteRabbits(g!,self).TryGetValue((int)argv[0]->ToLong(-1),out var recipient))
                history.Participate(notch,recipient);
            if (hostController) JoinLog($"native award chest={notch} item={taken}");
        }
        if (coopLobby.IsHost && argc == 3 && gameRef?.TryGetTarget(out var hostGame) == true)
            CaptureGuests(hostGame!, self);
        if (coopChestActive && !coopChestRerolled && argc == 3 &&
            argv[1]->ToLong(-1) == ChestRow && argv[0]->ToLong(-1) is >= 0 and < PartyLayout.MaxSlots)
            originalChestClaims |= 1 << (int)argv[0]->ToLong();
        return ret;
    }

    private bool AllChestPlayersAccountedFor(IRNSReloaded game) {
        var playerCount = game.utils.GetNumPlayers();
        if (playerCount is < 1 or > PartyLayout.MaxSlots) return false;
        var mask = (1 << playerCount) - 1;
        return ((originalChestClaims | rerollVoters) & mask) == mask;
    }

    private RValue* UpdateChestRoll(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (!coopChestActive || coopChestRerolled || rerollVoters == 0 ||
            gameRef?.TryGetTarget(out var game) != true)
            return chestUpdateRollHook!.OriginalFunction(self, other, result, argc, argv);
        var votes = game!.FindValue(self, "rolledSlot");
        var claims = game.FindValue(self, "lootFinished");
        var players = game.utils.GetNumPlayers();
        var rows = game.FindValue(chestInventory, "rowSize");
        var rowSize = rows == null ? null : rows->Get(ChestRow);
        // The stock resolver counts every occupied slot as loot. Remove the
        // synthetic option from the first resolution and mark its voters done.
        if (votes != null && claims != null && votes->Type == RValueType.Array &&
            claims->Type == RValueType.Array && votes->ArrayLength() >= players &&
            claims->ArrayLength() >= players && rowSize != null && rerollLootSlot >= 0) {
            *rowSize = new RValue((double)rerollLootSlot);
            for (var player = 0; player < players; player++) {
                if ((rerollVoters & (1 << player)) == 0) continue;
                *votes->Get(player) = new RValue(-10.0);
                *claims->Get(player) = new RValue(true);
            }
        }
        var ret = chestUpdateRollHook!.OriginalFunction(self, other, result, argc, argv);
        if (!coopChestActive || coopChestRerolled) return ret;
        var step = game!.FindValue(self, "step");
        var finished = game.FindValue(self, "lootFinished");
        if (AllChestPlayersAccountedFor(game) && originalChestClaims != 0) {
            pendingChestReroll = true;
            return ret;
        }
        if (step == null || step->ToLong(-1) != 0 || finished == null ||
            finished->Type != RValueType.Array) return ret;
        if (finished->ArrayLength() < players) return ret;
        for (var player = 0; player < players; player++) {
            if ((rerollVoters & (1 << player)) == 0 && !finished->Get(player)->ToBool()) return ret;
        }
        logger.PrintMessage($"Chest Reroll: first round resolved, voters {rerollVoters}.", logger.ColorGreen);
        pendingChestReroll = true;
        return ret;
    }

    private RValue* FinishChestRoll(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (!coopChestActive || coopChestRerolled || rerollVoters == 0 ||
            gameRef?.TryGetTarget(out var game) != true)
            return chestFinishedHook!.OriginalFunction(self, other, result, argc, argv);

        pendingChestReroll = true;
        return result;
    }

    private RValue* EraseChestLoot(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (IsChestInventory(self) && coopChestActive && (rebuildingChest ||
            (!coopChestRerolled && pendingChestReroll))) return result;
        return chestEraseHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private void BeginAlternateChestRound(IRNSReloaded game, CInstance* roller, CInstance* other) {
        if (rebuildingChest || coopChestRerolled || rerollVoters == 0 || chestInventory == null || roller == null)
            return;

        // Native inventory calls can run chest hooks while rebuilding the row.
        // Keep the completed vote and alternate stock outside those callbacks.
        var voters = rerollVoters;
        var rewards = freshChestItems.Distinct().ToArray();
        if (rewards.Length == 0) return;
        var inventory = chestInventory;
        rebuildingChest = true;
        coopChestRerolled = true;
        alternateChestVoters = voters;
        try {
            if(coopLobby.IsHost) {
                int scene=CurrentShop(game);
                for(int i=0;i<rewards.Length;i++)
                    coopLobby.SendShopMessage(new(CoopShopAction.ChestOffer,scene,i,rewards[i],rewards.Length));
                coopLobby.SendShopMessage(new(CoopShopAction.ChestRound,scene,voters,-1,rewards.Length));
            }
            // Resolution temporarily excludes the marker. Include it in
            // deletion so its square cannot survive into the second page.
            var size=Cell(game.FindValue(inventory,"rowSize"),ChestRow);
            if(size!=null && rerollLootSlot>=0) *size=new RValue((double)(rerollLootSlot+1));
            rerollLootSlot=-1;
            pendingChestReroll=false;
            chestInventoryHidden=false;
            ReplaceChestRow(game,inventory,rewards);
            game.ExecuteScript("scr_itemsys_populate_loot_end", inventory, inventory, [new RValue((double)rewards.Length)]);
            game.ExecuteScript("scr_itemlootroll_reset", roller, other, []);

            // Reopen selection and mark original-round recipients finished
            // without calling the native skip action during reconstruction.
            var active = game.FindValue(roller, "active");
            if (active != null) *active = new RValue(true);
            SizeRoller(game,rewards.Length);
            Assign(game,roller,"step",new RValue(0.0));
            var slots = game.FindValue(roller, "rolledSlot");
            var finished = game.FindValue(roller, "lootFinished");
            var players = game.utils.GetNumPlayers();
            if (slots != null && finished != null && slots->Type == RValueType.Array &&
                finished->Type == RValueType.Array && slots->ArrayLength() >= players &&
                finished->ArrayLength() >= players) {
                for (var player = 0; player < players; player++) {
                    if ((voters & (1 << player)) != 0) {
                        *slots->Get(player)=new RValue(-1.0);
                        *finished->Get(player)=new RValue(false);
                        continue;
                    }
                    *slots->Get(player) = new RValue(-10.0);
                    *finished->Get(player) = new RValue(true);
                }
            }
            var hidden = game.FindValue(inventory, "lootInvHidden");
            if (hidden != null) *hidden = new RValue(false);
            var chestEnd = game.FindGlobalValue("notchExLootEnd");
            if (chestEnd != null) *chestEnd = new RValue(false);
            // Build the new cursor targets for every peer. Claim eligibility
            // comes from the roller, independently of the visible inventory.
            RefreshChestDescriptions(game, inventory);
            logger.PrintMessage($"Chest Reroll: opened alternate choices [{string.Join(", ", rewards)}] for votes {voters}.",
                logger.ColorGreen);
        } finally {
            rebuildingChest = false;
        }
    }

    private RValue* UpdateChestHighlight(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if(!IsChestInventory(self) || gameRef?.TryGetTarget(out var game)!=true)
            return chestHighlightHook!.OriginalFunction(self,other,result,argc,argv);
        var size=Cell(game!.FindValue(self,"rowSize"),ChestRow);
        if(size==null) return chestHighlightHook!.OriginalFunction(self,other,result,argc,argv);
        var saved=*size;
        if(rerollLootSlot>=0 && chestInventoryHidden) *size=new RValue((double)rerollLootSlot);
        try { return chestHighlightHook!.OriginalFunction(self,other,result,argc,argv); }
        finally {
            *size=saved;
            FocusChestReward(game,self);
        }
    }
}
