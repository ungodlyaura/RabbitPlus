using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private RunHistory history = new();
    private int historyNotch = -1;
    private long nextSnapshot;
    private IHook<ScriptDelegate>? freeStepHook, advanceHook;
    private void InitRunCapture(IRNSReloaded game) {
        if (!game.addScriptHook("scr_hallwayprogress_move_next", AdvanceRun, out advanceHook) ||
            !game.addScriptHook("scr_notchexbattle_update_free", PostBattle, out freeStepHook))
            logger.PrintMessage("Rabbit+: battle boundary hooks unavailable.", logger.ColorRed);
    }

    private RValue* PostBattle(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        if (tracking && gameRef?.TryGetTarget(out var statsGame)==true) FinishStats(statsGame!);
        battleCleared=true;
        if(reattached.Count!=0 && gameRef?.TryGetTarget(out var recovered)==true)
            ReleaseReturnees(recovered!);
        if (!postBattle && (hostController || clientController)) {
            JoinLog("post-battle window opened");
            postBattle=true;
            nextJoinPulse=0;
        }
        history.SetPostBattle(true);
        return freeStepHook!.OriginalFunction(self, other, result, argc, argv);
    }

    private RValue* AdvanceRun(CInstance* self, CInstance* other, RValue* result, int argc, RValue** argv) {
        chestHealed=false;potionStart=-1;
        if(gameRef?.TryGetTarget(out var rulesGame)==true && CurrentShop(rulesGame!)==1 &&
           resume==null && remoteRoute==null && EasierRules && !steamClient && !clientController)
            MarkAssisted("lobby rules");
        spectatorWin=null;
        ResetLootClock();
        if(reattached.Count>0 && gameRef?.TryGetTarget(out var exiting)==true)
            ReleaseReturnees(exiting!);
        if(carryParty!=null && gameRef?.TryGetTarget(out var loopGame)==true)
            RestoreLoopParty(loopGame!,self);
        if(gameRef?.TryGetTarget(out var debugGame)==true) DebugAdvance(debugGame!,self);
        if (settings.Continue && gameRef?.TryGetTarget(out var checkpointGame)==true) SceneBoundary(checkpointGame!,self);
        if (coopLobby.IsHost || historyNotch >= 0)
            logger.PrintMessage($"Rabbit+ run history: {history.Summary()}", logger.ColorGreen);
        if (clientController && entering is {} target && gameRef?.TryGetTarget(out var game)==true) {
            // The original move increments before creating the room. Seed it with
            // the predecessor only at the point of consumption, never in Step.
            var pos=game!.FindValue(self,"currentPos");
            var stage=game.FindValue(self,"hallwayPos");
            var total=game.FindGlobalValue("notchCurrentTotal");
            var hall=game.FindGlobalValue("hallwayCurrent");
            var local=game.FindGlobalValue("notchCurrent");
            if (pos!=null && stage!=null && total!=null && hall!=null && local!=null && CurrentShop(game)==1) {
                bool loaded=false;
                if (JoinRules.MatchesStore(target) || JoinRules.MatchesClear(target)) {
                    try {
                        loaded=LoadRoute(game,self,target.Route!);
                        JoinLog($"installed host scene layout={loaded} hall={target.Hall}/{target.Position}");
                    } catch (Exception ex) { JoinLog($"room layout failed: {ex.Message}"); }
                }
                if (!loaded) ApplyCursor(pos,stage,total,hall,local,target,-1);
                bootstrapNotch=target.Notch;
                completedEntry=target.Finished?target:null;
                JoinLog($"entering host room via native move notch={target.Notch}");
            }
            entering=null;
        } else bootstrapNotch=-1;
        if (bootstrapNotch<0) completedEntry=null;
        remoteChestNotch=-1;
        remoteChestOffers=[];
        ResetShelfRoom();
        liveStore=null; storeAdmissions.Clear(); sendShopTo.Clear(); shopConfirmed=0;
        if (restoredClear!=null) { completedEntry=restoredClear; restoredClear=null; }
        battleCleared=false;
        clearSaved=completedEntry!=null;
        nativeChestOpen=lootRoom=battleRoom=storeRoom=lootClosed=false;
        reattached.Clear(); freshAdmissions.Clear();
        postBattle=false;
        if (holding && gameRef?.TryGetTarget(out var g)==true) HoldExit(g!);
        nextJoinPulse=0;
        history.SetPostBattle(false);
        historyNotch = -1;
        ResetEnemyTiming();
        var ret=advanceHook!.OriginalFunction(self, other, result, argc, argv);
        if (joinHooks && (hostController || clientController) && gameRef?.TryGetTarget(out var runtime)==true) {
            var pos=runtime!.FindValue(self,"currentPos");
            hallPosition=pos==null?-1:pos->ToLong(-1);
            if (hostController && storeRoom) {
                try {
                    var layout=ReadRoute(runtime,self,0);
                    if (layout?.Valid()==true && layout.Rooms[layout.Position].Type==6) liveStore=layout;
                    JoinLog($"shop layout captured={liveStore!=null} scene={CurrentShop(runtime)}");
                } catch(Exception ex) { JoinLog($"shop layout unavailable: {ex.Message}"); }
            }
            JoinLog($"advanced notch={CurrentShop(runtime)} cursor={hallPosition} party={runtime.utils.GetNumPlayers()}");
        }
        return ret;
    }

    private Dictionary<int, RabbitId> RemoteRabbits(IRNSReloaded game, CInstance* inventory) {
        Dictionary<int, RabbitId> result = new();
        foreach (var (peer, client) in coopLobby.RemoteClients) {
            var local = 0;
            for (var p = 0; p < Math.Min(PartyLayout.Current.Slots, game.utils.GetNumPlayers()); p++) {
                if (!IsPlayerOwnedByClient(game, inventory, client, p)) continue;
                var id=new RabbitId(peer,local++);
                if (inRun) {
                    var actor=Ally(game,p);
                    if(actor==null || FieldInt(game,actor,"clientId")!=client || FieldInt(game,actor,"playerId")!=p) continue;
                }
                result[p]=id;
            }
        }
        return result;
    }

    private static long CharacterOf(IRNSReloaded g,int p) {
        var players=g.FindGlobalValue("player");
        if (players!=null && players->Type==RValueType.Array && players->ArrayLength()>0) {
            var allies=players->Get(0);
            if (allies!=null && allies->Type==RValueType.Array && p>=0 && p<allies->ArrayLength()) {
                var actor=allies->Get(p);
                if (actor!=null && actor->Type==RValueType.Object && actor->Object!=null) {
                    var id=actor->Get("allyId");
                    if (id!=null && ValidClass(g,id->ToLong(-1))) return id->ToLong();
                }
            }
        }
        return PlayerField(g,"playerCharId",p);
    }

    private static long PlayerField(IRNSReloaded game, string field, int player) {
        var values = game.FindGlobalValue(field);
        if (values != null && values->Type == RValueType.Array && values->ArrayLength() > 0 &&
            values->Get(0) != null && values->Get(0)->Type == RValueType.Array)
            values = values->Get(0);
        if (values == null || values->Type != RValueType.Array || player >= values->ArrayLength()) return -1;
        var value = values->Get(player);
        return value == null ? -1 : value->ToLong(-1);
    }

    private long RememberPalette(IRNSReloaded g,int p,RabbitId id) {
        var actor=Actor(g,p);
        long palette=actor==null?-1:FieldInt(g,actor,"paletteId");
        if(palette<0) palette=PlayerField(g,"playerPaletteId",p);
        if(palette is >=0 and <65536) palettes[id]=palette;
        return palettes.GetValueOrDefault(id);
    }

    private void CaptureGuests(IRNSReloaded game, CInstance* inventory) {
        if (!settings.Capture || !coopLobby.IsHost || inventory == null || !coopLobby.IsReady ||
            RemovalMask(game)!=0 || Environment.TickCount64-rosterChanged<350) return;
        var sizes = game.FindValue(inventory, "rowSize");
        if (sizes == null || sizes->Type != RValueType.Array) return;
        foreach (var (p, id) in RemoteRabbits(game, inventory)) {
            if (joinHooks && inRun && (!known.Contains(id) || pendingGuests.ContainsKey(id))) continue;
            if ((RemovalMask(game)&(1<<p))!=0 || (reattached.ContainsKey(p) && PlayerField(game,"playerHp",p)<=0)) continue;
            if (Snapshot(game, inventory, p) is { } snapshot && snapshot.Rows[1].Length==4) {
                if(settings.Continue) {
                    try { snapshot=CaptureTrinket(game,p,snapshot); }
                    catch(Exception ex) {StatWarning("guest trinket",ex);}
                }
                RememberPalette(game,p,id);
                history.Save(id,snapshot);
            }
            else WarnJoin($"incomplete inventory p={p}, keeping last snapshot");
        }
    }

    private static PlayerSnapshot? Snapshot(IRNSReloaded game,CInstance* inventory,int p) {
        if(!PartyLayout.Current.Contains(p)) return null;
        var gold=GetShopGold(game,p);
        var sizes=game.FindValue(inventory,"rowSize");
        if (gold==null || sizes==null || sizes->Type!=RValueType.Array || sizes->ArrayLength()<=PartyLayout.Current.Potion(p)) return null;
        // 3+p is a character portrait, not an item. Only read real equipment rows.
        long[][] rows=[[],[],[],[]], ranks=[[],[],[],[]];
        for(int i=1;i<4;i++) {
            int row=PartyLayout.Current.Row(i,p);
            var size=sizes->Get(row);
            if (size==null) return null;
            if (size->ToLong(-1)==0) continue;
            if (ReadOfferRow(game,inventory,row) is not { } items) return null;
            rows[i]=items.Where(item=>item>=0).ToArray();
            var levels=ReadOfferRow(game,inventory,row,2);
            if (levels==null) return null;
            ranks[i]=levels.Where((_,slot)=>items[slot]>=0).ToArray();
        }
        return new(rows,gold->ToLong(-1),CharacterOf(game,p),
            PlayerField(game,"playerTrinket",p),PlayerField(game,"playerRing",p),
            PlayerField(game,"playerLv",p),PlayerField(game,"playerHp",p),ranks);
    }
}
