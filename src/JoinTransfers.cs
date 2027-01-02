using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly HashSet<RabbitId> known=[];
    private readonly Dictionary<RabbitId,int> pendingGuests=[];
    private readonly HashSet<RabbitId> restored=[];
    private readonly Dictionary<int,JoinFrame> incoming=[];
    private readonly HashSet<ulong> synced=[];
    private long nextStockTry,nextMissing;
    private bool refreshStats;
    private readonly Dictionary<long,int> repairFrom=[];
    private readonly Dictionary<ulong,int> repairRequests=[];
    private readonly StockDelivery delivery=new();
    private readonly Dictionary<int,long> appliedStock=[];
    private void ResetDelivery() {
        synced.Clear();
        handDelivery.Clear(); pendingHands.Clear(); sentHands=0; handRoom=-1; delivery.Clear(); rosterWait.Clear(); repairRequests.Clear();
        nextStockTry=0;
    }
    private long serial=DateTime.UtcNow.Ticks;
    private JoinFrame? phase, menu, sentPage, choice;
    private long hallPosition=-1, nextTransfer, nextWarning, resendPage;
    private readonly ArrivalCursor arrival=new();
    private readonly Dictionary<long,int> lateSlots=[];
    private long holdUntil;
    private bool holding;
    private void HoldExit(IRNSReloaded g) {
        var hide=g.FindGlobalValue("notchExHideProceed");
        if (hide==null || hide->Type==RValueType.Undefined) return;
        if (hostController && postBattle && coopLobby.IsReady &&
            (rosterWait.Count>0 || pendingGuests.Count!=0 && Environment.TickCount64<holdUntil)) {
            if (!hide->ToBool()) {
                *hide=new RValue(true);
                if (!holding) JoinLog("holding exit for catch-up");
                holding=true;
            }
        } else if (holding) {
            *hide=new RValue(false);
            holding=false;
            JoinLog("exit released");
        }
    }


    private void ResetTransfers() {
        legacyWideHotbar=false;
        admissionHand=null;
        known.Clear(); pendingGuests.Clear(); restored.Clear(); incoming.Clear(); ResetDelivery(); appliedStock.Clear(); refreshPorts=false;
        lockedClass=-1;
        freshAdmissions.Clear(); spawnWaitUntil=0; pickerSteps.Clear(); pickerPulse=0;
        Array.Clear(nextStockStatus);
        occupants.Clear(); liveAllies.Clear(); palettes.Clear(); reattached.Clear();
        spectatorWin=null;
        completedEntry=null;
        lockedPalette=nextAuto=0;
        nativeChestOpen=autoChooser=lootClosed=storeRoom=false;
        phase=menu=sentPage=choice=displayedPage=null;
        closedPage=dismissedPage=0;
        hallPosition=-1;
        proceedRecovery.Clear();
        arrival.Reset(); repairFrom.Clear(); repairRequests.Clear(); nextMissing=0;
        entering=null;
        battleRoom=lootRoom=false;
        observedRemoval=observedCount=bootstrapNotch=-1;
        holding=false;
        lateSlots.Clear();
        liveStore=null; storeAdmissions.Clear(); sendShopTo.Clear(); shopConfirmed=0;
        holdUntil=nextStockTry=0;
        nextTransfer=nextWarning=resendPage=0;
    }
    private void WarnJoin(string message) {
        if (Environment.TickCount64<nextWarning) return;
        nextWarning=Environment.TickCount64+5000;
        JoinLog(message);
    }
    private void EnableSpectatorPicker(IRNSReloaded g,CInstance* picker) {
        pickerParent=picker;
        pickerParentId=picker->ID;
        var tap=g.FindGlobalValue("showfloorTapIn");
        if (tap==null || tap->Type==RValueType.Undefined) return;
        if (!tapChanged) {
            savedTap=*tap;
            tapChanged=true;
            JoinLog("native character picker active");
        }
        // A device already controlling a rabbit is not a spectator. Avoid
        // interpreting an input-device change in the shop as another join.
        bool seated=LocalShopPlayer(g,picker)>=0;
        *tap=seated && clientController?savedTap:new RValue(true);
        if(seated) { waitingChoice=false; spawnWaitUntil=0; }
        AutoReturn(g,picker);
        var prompt=g.FindValue(picker,"drawPressToJoin");
        if (prompt!=null && prompt->Type!=RValueType.Undefined)
            *prompt=new RValue(lockedClass<0 && entering==null && !waitingChoice && menu==null && LocalShopPlayer(g,picker)<0 &&
                g.utils.GetNumPlayers()<Math.Min(PartyLayout.Current.Slots,Number(g,"playerLimit")));
    }

    private void SendPhase(IRNSReloaded g,CInstance* controller) {
        var notch=CurrentShop(g);
        if (notch<0 || g.utils.GetNumPlayers()<1) return;
        restrictedPlayers=0;
        foreach(var (steam,slot) in coopLobby.RemoteClients) {
            if(lateSlots.ContainsKey(slot))latePeers.Add(steam);
            if(!latePeers.Contains(steam))continue;
            for(int p=0;p<Math.Min(g.utils.GetNumPlayers(),PartyLayout.Current.Slots);p++)
                if(IsPlayerOwnedByClient(g,controller,slot,p))restrictedPlayers|=1<<p;
        }
        foreach (var peer in coopLobby.RemoteClients.Keys) {
            var rabbit=NextRabbit(g,controller,peer);
            var saved=history.Character(rabbit);
            var shopTicket=storeRoom?storeAdmissions.GetValueOrDefault(coopLobby.ClientId(peer)):0;
            // Only the admission room needs a full cleared-room snapshot.
            // Subsequent rooms use the normal native transition.
            var cleared=lateSlots.TryGetValue(coopLobby.ClientId(peer),out var admission) && admission==notch && (battleRoom && postBattle || lootRoom && lootClosed)
                && checkpoint?.Route.Total==notch && checkpoint.Route.ClearedState==Number(g,"gameState")
                && checkpoint.Route.Seed==Number(g,"mapSeed") ? checkpoint.Route:null;
            coopLobby.SendJoin(new("phase",notch,LootSlots:(int)Number(g,"lootSlotCount"),
                PotionSlots:(int)Number(g,"potionSlotCount"),ModBuild:CombatBuild,Assisted:assistedRun,Ineligible:latePeers.Contains(peer),
                Restricted:restrictedPlayers,NativeHearts:defaultHearts,Loop:loop,LoopSeed:loop>0?loopSeed:0,BaseLevel:initialLevel,Ticket:shopTicket,Route:shopTicket>0?liveStore:cleared,Free:SafeToSpawn(g),Hall:(int)Number(g,"hallwayCurrent"),
                Position:(int)(hallPosition>=0?hallPosition:Number(g,"notchCurrent")),
                Party:battleRoom && !postBattle?g.utils.GetNumPlayers():JoinRules.VisibleParty(g.utils.GetNumPlayers(),RemovalMask(g)),Character:saved,Node:(int)Number(g,"notchCurrent"),
                Late:lateSlots.ContainsKey(coopLobby.ClientId(peer)),Battle:battleRoom,Loot:lootRoom,
                Ready:Number(g,"notchExOnlineReady")==1,Finished:battleRoom && postBattle || lootRoom && lootClosed,
                Recipient:coopLobby.ClientId(peer),Store:storeRoom,Scene:(int)Number(g,"gameState"),Palette:palettes.GetValueOrDefault(rabbit),
                Owners:reattached.Count==0?null:Enumerable.Range(0,PartyLayout.Current.Slots).Select(p=>reattached.GetValueOrDefault(p,-1)).ToArray(),Removing:RemovalMask(g)),peer);
        }
    }

    private readonly ProceedRecovery proceedRecovery=new();
    private void RecoverProceed(IRNSReloaded g,CInstance* exit) {
        if(!coopLobby.IsReady || !inRun || entering!=null || arrival.Pending!=null || phase is not {} host ||
           !proceedRecovery.Ready(CurrentShop(g),Environment.TickCount64) || host.Party!=g.utils.GetNumPlayers() ||
           host.Recipient!=Number(g,"clientOwnId") || host.Loop!=loop ||
           !(battleRoom && battleCleared || lootRoom && lootClosed || storeRoom) ||
           nativeChestOpen || displayedPage!=null || RemovalMask(g)!=0) return;
        // Native proceed normally dismisses the store. The missed command
        // used to leave the recovery path waiting on that same dismissal.
        if(storeRoom && shopOpen && runInventory!=null &&
           g.ExecuteCodeFunction("instance_exists",[new RValue((double)runInventoryId)])?.ToBool()==true) {
            JoinLog($"closing shop for confirmed host exit target={host.Notch} ui={Number(g,"uiState")}");
            g.ExecuteScript("scr_itemsys_close_store",runInventory,runInventory,[]);
            g.ExecuteScript("scr_invsys_set_uistate",runInventory,runInventory,[new RValue(3.0)]);
        }
        if(Number(g,"uiState")!=3 || shopOpen) return;
        var finished=g.FindValue(exit,"finished");
        if(finished==null || finished->Type==RValueType.Undefined || finished->ToBool()) return;
        // Match native proceed. Never write the next cursor or skip a room.
        *finished=new RValue(true);
        proceedRecovery.Clear();
        JoinLog($"recovered missed native proceed after repeated host phase target={host.Notch}");
    }

    private void AlignSpectator(IRNSReloaded g,CInstance* hallway) {
        var pos=g.FindValue(hallway,"currentPos");
        if (pos==null) return;
        hallPosition=pos->ToLong(-1);
        if (!clientController || arrival.Pending is not { } f || CurrentShop(g)<1) return;
        var count=g.FindValue(hallway,"notchNumber");
        var hall=g.FindGlobalValue("hallwayCurrent");
        var local=g.FindGlobalValue("notchCurrent");
        var total=g.FindGlobalValue("notchCurrentTotal");
        var stage=g.FindValue(hallway,"hallwayPos");
        var stages=g.FindValue(hallway,"hallwayNumber");
        if (count==null || total==null || local==null || hall==null || stage==null || stages==null ||
            (!arrival.Fits(stages->ToLong(-1),count->ToLong(-1)) && !JoinRules.MatchesClear(f) && !JoinRules.MatchesStore(f))) {
            WarnJoin($"spectator awaiting hallway host={f.Hall}/{f.Position} party={g.utils.GetNumPlayers()}/{f.Party}");
            return;
        }
        if (JoinRules.EnterRoom(f,CurrentShop(g)) && CurrentShop(g)==1 && !battleRoom && !lootRoom) {
            entering=f;
            arrival.Complete();
            JoinLog($"queued native spectator entry notch={f.Notch} battle={f.Battle} loot={f.Loot}");
            return;
        }
        // Non-encounter transitions continue with the native proceed.
        if (CurrentShop(g)>f.Notch) { arrival.Complete(); return; }
        ApplyCursor(pos,stage,total,hall,local,f,0);
        arrival.Complete();
        JoinLog($"spectator cursor aligned {f.Hall}/{f.Position} total={f.Notch} party={g.utils.GetNumPlayers()}/{f.Party}");
    }

    private void ApplyCursor(RValue* pos,RValue* stage,RValue* total,RValue* hall,RValue* local,JoinFrame f,int offset) {
        *pos=new RValue((double)f.Position+offset);
        *stage=new RValue((double)f.Hall);
        *total=new RValue((double)f.Notch+offset);
        *hall=new RValue((double)f.Hall);
        *local=new RValue((double)f.Node+offset);
        hallPosition=f.Position+offset;
    }

    private void ReceiveJoin(IRNSReloaded g,ulong sender,JoinFrame f) {
        if (f.Kind.StartsWith("loop",StringComparison.Ordinal)) { ReceiveVote(g,sender,f); return; }
        if (f.Kind=="phase" && !voting && !loopPending && !coopLobby.IsHost && f.Notch>=CurrentShop(g) && f.Loop>loop) {
            SetLoop(f.Loop);
            initialLevel=f.BaseLevel;
            loopSeed=f.LoopSeed;
            var seed=g.FindGlobalValue("mapSeed");
            if(seed!=null && loopSeed>0) *seed=new RValue((double)loopSeed);
        }
        if (f.Kind is "supportRow" or "supportTotals") {
            try { ReceiveStats(g,sender,f); } catch(Exception ex) { StatWarning("receive",ex); }
            return;
        }
        if(f.Kind=="shelf") { ReceiveShelf(g,f); return; }
        if (!joinHooks) return;
        switch(f.Kind) {
            case "resumeStock":
                if (clientController && settings.Continue && !inRun && remoteRoute?.Total==f.Notch &&
                    f.Recipient==Number(g,"clientOwnId")) stagedStock[f.Player]=f;
                break;
            case "resume":
                if (clientController && settings.Continue && !inRun && f.Recipient==Number(g,"clientOwnId")) {
                    stagedStock.Clear();
                    remoteRoute=f.Route;
                    remoteClass=f.Character;
                    lockedPalette=f.Palette;
                }
                break;
            case "phase":
                if (f.Recipient!=Number(g,"clientOwnId")) { WarnJoin("ignored phase for old client slot"); return; }
                if(f.Notch<CurrentShop(g) || f.Loop!=loop || phase is {} prior && prior.Loop==loop && prior.Notch>f.Notch) return;
                if(f.Assisted)MarkAssisted("host rules");
                if(f.Late || f.Ineligible)lateParticipant=true;
                restrictedPlayers=f.Restricted;
                if(f.NativeHearts>0)defaultHearts=f.NativeHearts;
                proceedRecovery.Observe(CurrentShop(g),f,Environment.TickCount64,
                    battleRoom && bootstrapNotch==CurrentShop(g) && (battleCleared || spectatorWin!=null));
                arrival.Observe(f);
                if (phase!=f) JoinLog($"host phase build={f.ModBuild??"unknown"} slots={f.LootSlots}/{f.PotionSlots} notch={f.Notch} cursor={f.Hall}/{f.Position} late={f.Late} battle={f.Battle} loot={f.Loot} store={f.Store} finished={f.Finished} state={f.Scene} removing={f.Removing} party={f.Party} free={f.Free} local={CurrentShop(g)}");
                if (lockedClass!=f.Character) JoinLog($"host class lock={f.Character}");
                if (lockedClass!=f.Character) autoChooser=false;
                lockedClass=f.Character;
                lockedPalette=f.Palette;
                phase=f;
                if(clientController && battleRoom && !battleCleared &&
                   JoinRules.SpectatorVictory(f,bootstrapNotch,CurrentShop(g),Number(g,"clientOwnId"),g.utils.GetNumPlayers()))
                    spectatorWin=f;
                inRun=true;
                postBattle=f.Free;
                if(f.Finished && f.Battle && f.Notch==CurrentShop(g) && reattached.Count>0)
                    ReleaseReturnees(g);
                break;
            case "shopReady":
                var slot=coopLobby.ClientId(sender);
                if (hostController && storeRoom && f.Notch==CurrentShop(g) && slot>=0 &&
                    storeAdmissions.GetValueOrDefault(slot)==f.Ticket) {
                    storeAdmissions.Remove(slot);
                    sendShopTo.Add(slot);
                    nextJoinPulse=0;
                }
                break;
            case "missing":
                if (hostController && f.Notch==CurrentShop(g) && f.Party==g.utils.GetNumPlayers() &&
                    RemovalMask(g)==0 && coopLobby.ClientId(sender)>=0) {
                    repairRequests[sender]=f.Player;
                    rosterWait.TryAdd(sender,Environment.TickCount64+8000);
                    synced.Remove(sender);
                    nextStockTry=0;
                }
                break;
            case "stockWait":
                if(delivery.Pending(sender,f)) {
                    string reason=f.Choice switch {0=>"shop",1=>"chest",2=>"removal",3=>"scene",4=>"roster",_=>"native restore"};
                    JoinLog($"peer inventory waiting p={f.Player} reason={reason} scene={f.Scene}/{f.Notch} party={f.Party} level={f.Level} ticket={f.Ticket}");
                }
                break;
            case "chestHand":
                if(f.Notch>=CurrentShop(g) && (!pendingHands.TryGetValue(f.Player,out var previousHand) || previousHand.Ticket<f.Ticket))
                    pendingHands[f.Player]=f;
                break;
            case "applied":
                if(handDelivery.Confirm(sender,f)) break;
                if (delivery.Confirm(sender,f)) { rosterWait.Remove(sender); JoinLog($"inventory confirmed p={f.Player} ticket={f.Ticket}"); }
                break;
            case "stock":
                if (appliedStock.GetValueOrDefault(f.Player)>=f.Ticket) {
                    coopLobby.SendJoin(new("applied",f.Notch,f.Ticket,f.Player));
                    break;
                }
                if (!incoming.TryGetValue(f.Player,out var old) || old.Ticket<f.Ticket) {
                    incoming[f.Player]=f;
                    JoinLog($"inventory received p={f.Player} owners=[{string.Join(',',f.Owners??[])}] items={f.Items!.Length} ticket={f.Ticket}");
                }
                break;
            case "page":
                if (f.Ticket<=Math.Max(closedPage,menu?.Ticket??0)) return;
                menu=f;
                JoinLog($"missed chest={f.Notch} alternate={f.Alternate} offers={f.Items!.Length}");
                break;
            case "done":
                if (f.Ticket<=Math.Max(closedPage,menu?.Ticket??0)) return;
                closedPage=f.Ticket;
                menu=null;
                JoinLog("catch-up complete");
                break;
            case "pick":
                if (history.Active is { } id && id.Steam==sender && sentPage is { } page &&
                    page.Ticket==f.Ticket && page.Notch==f.Notch) choice=f;
                else JoinLog("ignored stale or unowned reward choice");
                break;
        }
    }

    private void PublishStock(IRNSReloaded g,int p,PlayerSnapshot stock,ulong target=0) {
        var owners=NativeOwners(g);
        if(owners==null) { WarnJoin("waiting for stable inventory owners"); return; }
        var frame=new JoinFrame("stock",CurrentShop(g),++serial,p,stock.Rows[2],Owners:owners,
            Gold:stock.Gold,Potions:stock.Rows[3],Weapons:stock.Rows[1],Character:stock.Character,Level:stock.Level,Hp:stock.Hp,Ranks:stock.Ranks,Trinket:stock.Trinket,TrinketTriggers:stock.TrinketTriggers);
        foreach(var peer in coopLobby.RemoteClients.Keys)
            if (target==0 || target==peer) delivery.Track(peer,frame,Environment.TickCount64);
        var ok=coopLobby.SendJoin(frame,target);
        JoinLog($"inventory sent={ok} bytes={frame.Encode().Length} ticket={frame.Ticket} level={stock.Level} p={p} hand={stock.Rows[2].Length} potions={stock.Rows[3].Length}");
    }

    private long nextRestoreMessage;
    private void RestoreWait(string reason) {
        long now=Environment.TickCount64;
        if(now<nextRestoreMessage) return;
        nextRestoreMessage=now+5000;
        JoinLog($"inventory restore waiting: {reason}");
    }
    private bool RestoreStock(IRNSReloaded g,CInstance* inv,int p,PlayerSnapshot stock,bool returning=false) {
        var data=g.FindGlobalValue("itemData");
        if (data==null || data->Type!=RValueType.Array) { RestoreWait("item data unavailable"); return false; }
        if (Snapshot(g,inv,p) is not { } before) { RestoreWait($"cannot read native inventory p={p}"); return false; }
        if (stock.Character<0 || before.Character!=stock.Character || before.Rows[1].Length==0) {
            RestoreWait($"character or weapon row p={p} expected={stock.Character} actual={before.Character} weapons={before.Rows[1].Length}"); return false;
        }
        int max=data->ArrayLength();
        if (stock.Rows.SelectMany(x=>x).Any(i=>i<0 || i>=max)) { RestoreWait($"invalid item id p={p}"); return false; }
        // A new native guest can inherit inventory rows left in its old slot.
        // Only reconcile extras on the host during a verified fresh rejoin.
        if(returning) {
            foreach(int i in new[]{2,3}) {
                if(!MissingItems(before.Rows[i],stock.Rows[i]).Any()) continue;
                int row=PartyLayout.Current.Row(i,p);
                var slots=ReadOfferRow(g,inv,row);
                if(slots==null) return false;
                var extras=RosterRules.Extras(slots,stock.Rows[i]);
                JoinLog($"rejoin p={p} clearing stale row={row} extras={extras.Length}");
                foreach(int slot in extras)
                    g.ExecuteScript("scr_itemsys_delete_square_rowslot",inv,inv,[(double)row,(double)slot]);
            }
            if(Snapshot(g,inv,p) is not {} updated || updated.Character!=stock.Character ||
                MissingItems(updated.Rows[2],stock.Rows[2]).Any() || MissingItems(updated.Rows[3],stock.Rows[3]).Any()) return false;
            before=updated;
        }
        long Rank(int row,int slot) => stock.Ranks?[row][slot]??0;
        foreach(var i in new[]{2,3}) {
            var row=PartyLayout.Current.Row(i,p);
            if (i==2 && stock.Rows[i].Length>0) {
                int needed=before.Rows[i].Length+MissingItems(stock.Rows[i],before.Rows[i]).Count();
                if(!GrowLoot(g,inv,needed)) return false;
            }
            if(i==3 && !GrowPotions(g,inv,before.Rows[i].Length+MissingItems(stock.Rows[i],before.Rows[i]).Count()))return false;
            var held=before.Rows[i].ToList();
            for(int slot=0;slot<stock.Rows[i].Length;slot++) {
                var item=stock.Rows[i][slot];
                if (!held.Remove(item))
                    g.ExecuteScript("scr_itemsys_create_item",inv,inv,[new RValue((double)item),new RValue((double)Rank(i,slot)),new RValue((double)row)]);
            }
        }
        if (before.Character==stock.Character && stock.Character>=0 &&
            stock.Rows[1].Length==4 && before.Rows[1].Length==4) {
            for(int i=0;i<4;i++) {
                if (before.Rows[1][i]==stock.Rows[1][i] && before.Ranks![1][i]==Rank(1,i)) continue;
                g.ExecuteScript("scr_itemsys_delete_square_rowslot",inv,inv,[new RValue((double)PartyLayout.Current.Weapon(p)),new RValue((double)i)]);
                g.ExecuteScript("scr_itemsys_create_item",inv,inv,[new RValue((double)stock.Rows[1][i]),new RValue((double)Rank(1,i)),new RValue((double)PartyLayout.Current.Weapon(p))]);
            }
        }
        var level=Cell(g.FindGlobalValue("playerLv"),p);
        var nested=AllyField(g,"playerLv",p);
        if (nested!=null) level=nested;
        if (stock.Level>=0 && level!=null) WriteBalance(level,stock.Level);
        var hp=AllyField(g,"playerHp",p);
        var ko=AllyField(g,"playerKO",p);
        if (hp!=null && stock.Hp>0 && (ko==null || !ko->ToBool())) WriteBalance(hp,stock.Hp);
        refreshStats=true;
        g.ExecuteScript("scr_itemsys_setpos_potion",inv,inv,[new RValue((double)p)]);
        var wallet=GetShopGold(g,p);
        if (wallet!=null && stock.Gold>=0) WriteBalance(wallet,stock.Gold);
        UpdateHeld(g,inv,p);
        if(stock.TrinketTriggers>0 && stock.Trinket>=0)
            pendingFloofs[p]=(stock.Trinket,stock.TrinketTriggers);
        var after=Snapshot(g,inv,p);
        if(after==null) { RestoreWait($"cannot read inventory after restore p={p}"); return false; }
        bool ok=(stock.Level<0 || after.Level==stock.Level) &&
            (stock.Rows[1].Length!=4 || after.Rows[1].SequenceEqual(stock.Rows[1]) &&
                (stock.Ranks==null || after.Ranks![1].SequenceEqual(stock.Ranks[1]))) &&
            !MissingItems(stock.Rows[2],after.Rows[2]).Any() && !MissingItems(stock.Rows[3],after.Rows[3]).Any();
        if(!ok) RestoreWait($"p={p} level={after.Level}/{stock.Level} weapons={string.Join(',',after.Rows[1])}/{string.Join(',',stock.Rows[1])} missingLoot={string.Join(',',MissingItems(stock.Rows[2],after.Rows[2]))} missingPotions={string.Join(',',MissingItems(stock.Rows[3],after.Rows[3]))}");
        return ok;
    }

    private static IEnumerable<long> MissingItems(long[] wanted,long[] held) {
        var left=held.ToList();
        foreach(var item in wanted)
            if (!left.Remove(item)) yield return item;
    }

    private static void UpdateHeld(IRNSReloaded g,CInstance* inv,int p) {
        g.ExecuteScript("scr_itemsys_setpos_hand",inv,inv,[new RValue((double)p)]);
        g.ExecuteScript("scr_itemsys_update_hbslot",inv,inv,[new RValue((double)p)]);
        g.ExecuteScript("scr_itemsys_sort_hand_xpyp",inv,inv,[new RValue((double)p)]);
        g.ExecuteScript("scr_itemsys_update_selectable",inv,inv,[new RValue(false)]);
        g.ExecuteScript("scr_itemsys_update_uipos",inv,inv,[]);
        g.ExecuteScript("scr_itemsys_update_highlightpoints",inv,inv,[]);
    }

    private void ForgetSlot(RabbitId id) {
        known.Remove(id); pendingGuests.Remove(id); restored.Remove(id);
        if(occupants.TryGetValue(id,out var old) && reattached.GetValueOrDefault(old.Slot,-1)==old.Client)
            reattached.Remove(old.Slot);
        if (history.Active==id) EndPage();
        history.Cancel(id);
        JoinLog($"guest left, retained class={history.Character(id)}. {history.Summary()}");
    }

    private readonly long[] nextStockStatus=new long[PartyLayout.MaxSlots];
    private void ReportStockWait(IRNSReloaded g,JoinFrame frame,int reason,long now) {
        int p=frame.Player;
        if(!SupportRound.Player(p) || now<nextStockStatus[p]) return;
        nextStockStatus[p]=now+5000;
        coopLobby.SendJoin(new("stockWait",frame.Notch,frame.Ticket,p,Choice:reason,
            Scene:CurrentShop(g),Party:g.utils.GetNumPlayers(),Level:PlayerField(g,"playerLv",p)));
    }

    private void TransferStep(IRNSReloaded g,CInstance* inv) {
        long now=Environment.TickCount64;
        if (now<nextTransfer || inv==null) return;
        nextTransfer=now+200;
        try { SyncChestHands(g,inv,now); } catch(Exception ex) { StatWarning("chest hands",ex); }
        if (!coopLobby.IsHost) {
            if(legacyWideHotbar) RepairLegacyLayout(g);
            VerifyAdmissionHand(g,inv,now);
            if(incoming.Count==0) return;
            int removing=RemovalMask(g);
            foreach(var (p,f) in incoming.ToArray()) {
                // A stale pointer from the preceding chest must not prevent recovery in combat.
                if(shopOpen || (lootRoom && nativeChestOpen && !lootClosed) || (removing & (1<<p))!=0) {
                    ReportStockWait(g,f,shopOpen?0:(removing & (1<<p))!=0?2:1,now);
                    continue;
                }
                if (CurrentShop(g)<f.Notch || p>=g.utils.GetNumPlayers()) {
                    ReportStockWait(g,f,CurrentShop(g)<f.Notch?3:4,now);
                    WarnJoin($"waiting for native roster p={p} local party={g.utils.GetNumPlayers()}");
                    continue;
                }
                if (CurrentShop(g)>f.Notch) { incoming.Remove(p); JoinLog($"expired stock p={p}"); continue; }
                var owners=NativeOwners(g);
                if (!RosterRules.Matches(f.Owners,owners,p)) {
                    ReportStockWait(g,f,4,now);
                    WarnJoin($"blocked stock p={p} expected=[{string.Join(',',f.Owners??[])}] local=[{string.Join(',',owners??[])}]");
                    continue;
                }
                if (!RestoreStock(g,inv,p,new([[],f.Weapons!,f.Items!,f.Potions!],f.Gold,f.Character,f.Trinket,-1,f.Level,f.Hp,f.Ranks,f.TrinketTriggers))) {
                    ReportStockWait(g,f,5,now);
                    WarnJoin($"waiting for inventory p={p}"); continue;
                }
                incoming.Remove(p);
                appliedStock[p]=f.Ticket;
                if(f.Notch==bootstrapNotch && lootRoom && f.Items is {Length:>0} &&
                   owners!=null && owners[p]==Number(g,"clientOwnId") && LocalShopPlayer(g,inv)==p) {
                    admissionHand=f;
                    checkHandAt=now+900;
                }
                coopLobby.SendJoin(new("applied",f.Notch,f.Ticket,p));
                JoinLog($"stock applied p={p} hand={f.Items!.Length} ticket={f.Ticket}");
            }
            return;
        }
        if (RemovalMask(g)!=0 || inRun && (now-rosterChanged<350 || NativeOwners(g)==null)) return;
        var roster=RemoteRabbits(g,inv);
        if (inRun && PartyIds(g,inv).Count!=g.utils.GetNumPlayers()) {
            WarnJoin("waiting for consistent Steam and native player ownership");
            return;
        }
        if (!inRun) synced.UnionWith(coopLobby.RemoteClients.Keys);
        foreach(var id in known.Where(x=>!roster.ContainsValue(x)).ToArray()) ForgetSlot(id);
        foreach(var (p,id) in roster) {
            TrackOwner(g,p,id);
            history.Remember(id,CharacterOf(g,p),!inRun);
            if (!known.Add(id)) {
                if (pendingGuests.ContainsKey(id)) pendingGuests[id]=p;
                continue;
            }
            if (!inRun) { JoinLog($"initial member player={p} character={history.Character(id)}"); continue; }
            pendingGuests[id]=p;
            holdUntil=now+90000;

            history.Request(id,settings.Rewards);
            JoinLog($"guest spawned p={p} mode={settings.Rewards} {history.Summary()}");
        }
        if (!inRun || shopOpen || (lootRoom && nativeChestOpen && !lootClosed && displayedPage==null) || RemovalMask(g)!=0 ||
            now-rosterChanged<350) return;
        foreach(var (recipient,frame) in delivery.Due(now)) {
            if (!coopLobby.RemoteClients.ContainsKey(recipient)) { delivery.Confirm(recipient,frame); continue; }
            if (frame.Notch!=CurrentShop(g)) {
                delivery.Confirm(recipient,frame);
                synced.Remove(recipient);
                continue;
            }
            coopLobby.SendJoin(frame,recipient);
            WarnJoin($"retry inventory p={frame.Player} ticket={frame.Ticket}");
        }
        foreach(var peer in coopLobby.RemoteClients.Keys) {
            if (synced.Contains(peer) || now<nextStockTry) continue;
            var count=g.utils.GetNumPlayers();
            if (count<1) continue;
            bool complete=true;
            for(int p=0;p<count;p++) {
                if (pendingGuests.ContainsValue(p)) { complete=false; continue; }
                if (Snapshot(g,inv,p) is {Character:>=0} snap && snap.Rows[1].Length>0) PublishStock(g,p,snap,peer);
                else complete=false;
            }
            if (complete) synced.Add(peer);
            else { nextStockTry=now+3000; WarnJoin("could not read all inventory rows for spectator"); }
        }
        if (!postBattle || history.Active is not { } active || !pendingGuests.TryGetValue(active,out int player)) return;
        if (!roster.TryGetValue(player,out var verified) || verified!=active) {
            WarnJoin($"blocked stale catch-up slot p={player}");
            return;
        }
        if (!restored.Contains(active)) {
            if (history.Character(active)<0 || CharacterOf(g,player)!=history.Character(active)) {
                WarnJoin("holding inventory until native character matches host");
                return;
            }
            if (history.Restore(active) is { } saved) {
                if (!RestoreStock(g,inv,player,saved,returning:true)) { WarnJoin($"restore waiting p={player}"); return; }
                JoinLog($"reconnected p={player} level={saved.Level} hp={saved.Hp} hand={saved.Rows[2].Length} potions={saved.Rows[3].Length}");
                PublishStock(g,player,saved);
            }
            restored.Add(active);
        }
        PlayerSnapshot? Grant(long item) {
            if (Snapshot(g,inv,player) is not { } before) return null;
            g.ExecuteScript("scr_itemsys_create_item",inv,inv,[new RValue((double)item),new RValue(0.0),new RValue((double)PartyLayout.Current.Loot(player))]);
            UpdateHeld(g,inv,player);
            var after=Snapshot(g,inv,player);
            if (after==null || after.Rows[2].Count(x=>x==item)<=before.Rows[2].Count(x=>x==item)) return null;
            JoinLog($"confirmed grant p={player} item={item}");
            PublishStock(g,player,after);
            return after;
        }
        int remaining=settings.UnlimitedLoot?int.MaxValue:Math.Max(0,6-(int)At(g.FindValue(inv,"rowSize"),PartyLayout.Current.Loot(player)));
        if(remaining==0) {
            history.Cancel(active);
            choice=null;
        } else if (settings.Rewards==RewardMode.Random) {
            if (!history.RandomRewards(active,Random.Shared,Grant,remaining)) { WarnJoin("random grant failed"); return; }
        } else if (choice is { } pick && history.Page(active) is { } current) {
            choice=null;
            holdUntil=now+90000;
            bool ok=pick.Choice==-1 ? history.Reroll(active,current.Chest) :
                pick.Choice<current.Items.Length && history.Pick(active,current.Chest,current.Alternate,current.Items[pick.Choice],Grant);
            JoinLog($"chest={current.Chest} choice={pick.Choice} accepted={ok}");
            sentPage=null;
        }
        if(!settings.UnlimitedLoot && At(g.FindValue(inv,"rowSize"),PartyLayout.Current.Loot(player))>=6)
            history.Cancel(active);
        if (history.Page(active) is { } page) {
            if (sentPage==null || now>=resendPage) {
                sentPage??=new("page",page.Chest,++serial,player,page.Items,Alternate:page.Alternate,CanReroll:page.CanReroll);
                menu=sentPage;
                coopLobby.SendJoin(sentPage);
                resendPage=now+2500;
            }
            return;
        }
        history.Finish(active);
        pendingGuests.Remove(active);
        nextStockTry=0;
        synced.Clear();
        restored.Remove(active);
        EndPage();
        JoinLog($"p={player} completed catch-up");
    }
}
