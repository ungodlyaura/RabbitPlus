using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private bool battleRoom,lootRoom,storeRoom,lootClosed,refreshPorts;
    private JoinFrame? completedEntry,spectatorWin;
    private void FinishSpectatorBattle(IRNSReloaded g,CInstance* room) {
        if(!clientController || !battleRoom || battleCleared || spectatorWin is not {} f ||
           !coopLobby.IsReady || Number(g,"gameState")!=5 || RemovalMask(g)!=0 ||
           !JoinRules.SpectatorVictory(f,bootstrapNotch,CurrentShop(g),Number(g,"clientOwnId"),g.utils.GetNumPlayers()) ||
           LocalShopPlayer(g,room)>=0) return;
        spectatorWin=null;
        JoinLog($"spectator matching host victory notch={f.Notch} state={f.Scene} latest={phase?.Notch}");
        // Use the same transfer as scr_notchexbattle_update_battle so native
        // cleanup stops attacks and the free state creates its normal exit.
        g.ExecuteScript("scr_notchexbattle_victory_transfer",room,room,[]);
    }
    // A spectator joining an open roll never receives its native close
    // callback. Wait for the host to finish, including roster compaction.
    private void FinishSpectatorChest(IRNSReloaded g,CInstance* room) {
        if(!clientController || !lootRoom || lootClosed || nativeChestOpen || displayedPage!=null ||
           pendingChestReroll || !coopLobby.IsReady || phase is not {Late:true,Loot:true,Finished:true,Free:true,Removing:0} f ||
           f.Notch!=bootstrapNotch || f.Notch!=CurrentShop(g) || f.Scene<0 ||
           f.Recipient!=Number(g,"clientOwnId") || f.Party!=g.utils.GetNumPlayers() ||
           RemovalMask(g)!=0 || Number(g,"uiState")!=3) return;
        var asset=g.ExecuteCodeFunction("asset_get_index",[new RValue("obj_proceedArea")]);
        if(asset is {} exit && g.ExecuteCodeFunction("instance_exists",[exit])?.ToBool()==true) {
            lootClosed=true;
            JoinLog($"spectator chest already has exit notch={f.Notch}");
            return;
        }
        completedEntry=f;
        RestoreCompletedRoom(g,room);
        JoinLog($"spectator chest closed with host notch={f.Notch} party={f.Party}");
    }
    private long rosterChanged;
    private int observedCount=-1,observedRemoval=-1;
    private JoinFrame? entering;
    private SavedRoute? liveStore;
    private readonly Dictionary<long,long> storeAdmissions=new();
    private long shopConfirmed;
    private readonly HashSet<long> sendShopTo=new();
    private int bootstrapNotch=-1;

    private static int RemovalMask(IRNSReloaded g) {
        var flags=Cell(g.FindGlobalValue("playerRemove"),0);
        if (flags==null || flags->Type!=RValueType.Array) return 0;
        int mask=0;
        for(int p=0;p<Math.Min(PartyLayout.Current.Slots,Math.Min(flags->ArrayLength(),g.utils.GetNumPlayers()));p++) {
            var flag=flags->Get(p);
            if (flag!=null && flag->ToBool()) mask|=1<<p;
        }
        return mask;
    }

    private bool SafeToSpawn(IRNSReloaded g) {
        var count=g.utils.GetNumPlayers();
        if (clientController && battleRoom && !battleCleared) return false;
        if (clientController && (phase is not {Free:true,Removing:0} || phase.Notch!=CurrentShop(g) || entering!=null)) return false;
        return JoinRules.CanSpawn(postBattle && !shopOpen && Number(g,"uiState")==3,
            RemovalMask(g),Environment.TickCount64-rosterChanged,count,clientController?phase!.Party:count);
    }

    private void UpdateJoinWindow(IRNSReloaded g,long now) {
        var count=g.utils.GetNumPlayers();
        RestoreOwnership(g);
        var mask=RemovalMask(g);
        if (count!=observedCount || observedRemoval!=mask) {
            if (observedCount>0 && count>observedCount) refreshPorts=true;
            observedCount=count;
            observedRemoval=mask;
            rosterChanged=now;
            nextJoinPulse=0;
            if (hostController) { ResetDelivery(); }
            JoinLog($"roster count={count} removing={mask} room={CurrentShop(g)}");
        }
        if (hostController && (lootRoom || storeRoom) && menu==null && displayedPage==null) {
            // Free movement before opening the chest or after closing it.
            // Do not add a voter to an active native loot roll.
            bool open=Number(g,"uiState")==3 && Number(g,"notchExOnlineReady")==1 && Number(g,"notchExEnd")<=0;
            if (open!=postBattle) {
                postBattle=open;
                history.SetPostBattle(open);
                nextJoinPulse=0;
                JoinLog($"{(storeRoom?"shop":"chest")} join window={open} notch={CurrentShop(g)}");
            }
        }
        if (!clientController || phase is not {} f || !f.Late || f.Notch!=CurrentShop(g)) return;
        if (bootstrapNotch==f.Notch && storeRoom && f.Store && f.Ticket>0 && shopConfirmed!=f.Ticket &&
            f.Ready && Number(g,"uiState")==3 && Number(g,"gameState")==f.Scene &&
            coopLobby.SendJoin(new("shopReady",f.Notch,f.Ticket))) {
            shopConfirmed=f.Ticket;
            JoinLog($"shop loaded, requested native stock scene={f.Notch}");
        }
        if (bootstrapNotch==f.Notch && f.Ready && ((battleRoom && f.Battle) || (lootRoom && f.Loot) || (storeRoom && f.Store))) {
            var ready=g.FindGlobalValue("notchExOnlineReady");
            if (ready!=null && ready->ToLong(-1)==0) {
                *ready=new RValue(true);
                JoinLog($"matched native room readiness notch={f.Notch}");
            }
        }
    }

    private void StartSpectating(IRNSReloaded g,CInstance* exit) {
        if (entering is not {} f || g.utils.GetNumPlayers()<f.Party || !coopLobby.IsReady ||
            Number(g,"uiState")!=3 || battleRoom || lootRoom || CurrentShop(g)!=1) return;
        if (f.Store && phase is {} latest) {
            // Enter the room even while the host is browsing. SafeToSpawn
            // still holds character creation until the host is free.
            if (latest.Store && !JoinRules.CanEnterStore(latest,g.utils.GetNumPlayers())) return;
            if (latest.Notch>=f.Notch) entering=latest;
        }
        var finished=g.FindValue(exit,"finished");
        if (finished==null || finished->Type==RValueType.Undefined || finished->ToBool()) return;
        if(!MatchEntryHotbar(g,phase is {} current && current.Notch==f.Notch?current:f)) return;
        finished=g.FindValue(exit,"finished");
        if(finished==null || finished->Type==RValueType.Undefined) return;
        *finished=new RValue(true);
        JoinLog($"spectator leaving start for notch={f.Notch}");
    }

    // A finished room must still be instantiated. Enter its free state on the first
    // native Step, before the intro can start an encounter or spawn another chest.
    private void RestoreCompletedRoom(IRNSReloaded g,CInstance* room) {
        if (completedEntry is not {} f || CurrentShop(g)!=f.Notch) return;
        completedEntry=null;
        if (!f.Finished || f.Scene<0 || f.Battle!=battleRoom || f.Loot!=lootRoom) return;
        g.ExecuteScript("scr_notchex_change_state",room,room,[new RValue((double)f.Scene),new RValue(true)]);
        var ready=g.FindGlobalValue("notchExOnlineReady");
        if (ready!=null) *ready=new RValue(true);
        if (battleRoom) {
            postBattle=battleCleared=true;
            history.SetPostBattle(true);
        }
        if (lootRoom) {
            lootClosed=true;
            var end=g.FindGlobalValue("notchExLootEnd");
            if (end!=null) *end=new RValue(true);
            g.ExecuteScript("scr_questcontroller_spawn_proceed_area",room,room,[]);
        }
        g.ExecuteScript("scr_invsys_set_uistate",room,room,[new RValue(3.0)]);
        JoinLog($"entered completed room={f.Notch} battle={battleRoom} loot={lootRoom} state={f.Scene}");
    }
}
