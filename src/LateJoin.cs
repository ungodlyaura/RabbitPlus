using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? handlePacketHook, infoHook, oneHook, spawnChoiceHook, rejectHook, chooseHook;
    private bool joinHooks, hostController, clientController, inRun, postBattle, joinable, waitingChoice;
    private bool tapChanged;
    private RValue savedTap;
    private long retryOpen, nextJoinPulse;
    private readonly HashSet<long> sendingInfo = new();
    private bool watchingInfo;
    private int lastPlayers = -1;
    private string lastPeers = "";
    private int logSequence;
    private string lastNativeEvent="unavailable";
    private StreamWriter? joinWriter;
    private readonly List<IHook<ScriptDelegate>> traceHooks=[];
    private void StartJoinLog() {
        try {
            RunCheckpoint.Log=message=>JoinLog(message);
            var directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"RabbitPlus");
            joinWriter=JoinArchive.Start(directory);
            AppDomain.CurrentDomain.UnhandledException+=(_,args)=> {
                try {
                    if (args.ExceptionObject is Exception ex)
                        joinWriter?.WriteLine($"{DateTime.UtcNow:O} unhandled {ex.GetType().FullName} terminating={args.IsTerminating} last event={lastNativeEvent} pattern={lastPatternAction}/{lastPatternId} source={lastPatternTeam}/{lastPatternPlayer} operation={hotbarOperation} lastHotbar={lastCleanupInstance} slot={lastCleanupSlot} p={lastCleanupPlayer} incomingAttack={netAttackPlayer}/{netAttackSlot}/{netAttackLength}\n{ex.StackTrace}");
                } catch (Exception) { /* Preserve the original exception. */ }
            };
        } catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) {
            logger.PrintMessage("Rabbit+ file log unavailable, using Reloaded log",logger.ColorRed);
        }
        JoinLog("v1.0.8 loaded, waiting for game scripts");
    }

    private void TraceNative(IRNSReloaded g,string name) {
        if (g.ScriptFindId(name)<100000) return;
        IHook<ScriptDelegate>? hook=null;
        RValue* Trace(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if (name=="scrc_lb_assign_id") promptUntil=Environment.TickCount64+2400;
            var detail="";
            bool removal=name is "scrc_c_charselect_remove_player" or "scrc_h_charselect_remove_players" or "scr_allyremove_swap";
            if(removal) {
                int client=s==null?-1:FieldInt(g,s,"clientId");
                detail=$" client={client} count={g.utils.GetNumPlayers()} flags={RemovalMask(g)}";
                if(name=="scr_allyremove_swap" && n>=2 && a[0]!=null && a[1]!=null)
                    detail+=$" slots={a[0]->ToLong(-1)},{a[1]->ToLong(-1)}";
            }
            bool spawn=name=="scrc_h_charselect_spawn_player" && clientController && n>0 && IsSquareMap(a[0]);
            if(spawn) {
                var map=*a[0];
                long Id(string key)=>g.ExecuteCodeFunction("ds_map_find_value",[map,new RValue(key)])?.ToLong(-1)??-1;
                detail=$" p={Id("playerId")} owner={Id("clientId")} own={Number(g,"clientOwnId")} choice={Id("choiceId")} before={g.utils.GetNumPlayers()}";
            }
            if(spawn && inRun) {
                try { PrepareRemoteChooser(g,s,*a[0]); }
                catch(Exception ex) { StatWarning("remote chooser",ex); }
            }
            if(name is "scr_lobbyhost_delete_socket" or "scr_lobbyhost_send_kick_buffer" or "scr_clientmap_delete" or "scrc_lb_leave" or "scrc_lb_reject" or "scrc_lb_kick") {
                var values=new List<string>();
                for(int i=0;i<Math.Min(n,5);i++)
                    if(a[i]!=null && a[i]->Type is (RValueType.Real or RValueType.Int32 or RValueType.Bool))
                        values.Add(a[i]->ToDouble().ToString(System.Globalization.CultureInfo.InvariantCulture));
                detail=$" args=[{string.Join(',',values)}]";
            }
            if(name=="scr_clientmap_delete" && hostController && n>0 && a[0]!=null && a[0]->Type is (RValueType.Real or RValueType.Int32)) {
                long slot=a[0]->ToLong(-1);
                if(slot>=0 && slot!=Number(g,"clientOwnId")) {
                    coopLobby.ClientChanged(slot,false);
                    freshAdmissions.Remove(slot);
                    lateSlots.Remove(slot); storeAdmissions.Remove(slot);
                    repairFrom.Remove(slot); sendShopTo.Remove(slot); pendingSpawnPackets.Remove(slot);
                    joinable=false; retryOpen=nextJoinPulse=0;
                }
            }
            JoinLog($"native {name} free={postBattle} running={inRun} scene={CurrentShop(g)}{detail}");
            var ret=hook!.OriginalFunction(s,o,r,n,a);
            if(removal) JoinLog($"completed {name} count={g.utils.GetNumPlayers()} flags={RemovalMask(g)}");
            if(spawn) JoinLog($"spawn result{detail} after={g.utils.GetNumPlayers()}");
            return ret;
        }
        if (g.addScriptHook(name,Trace,out hook)) traceHooks.Add(hook!);
    }
    private void JoinLog(string message) {
        var role = hostController ? "HOST" : clientController ? "CLIENT" : "LOCAL";
        var line=$"Rabbit+ JOIN {++logSequence:D4} {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}Z {role} {message}";
        logger.PrintMessage(line,logger.ColorGreen);
        try { joinWriter?.WriteLine(line); }
        catch (IOException) { joinWriter=null; }
    }

    private static long Number(IRNSReloaded game, string name) {
        var value = game.FindGlobalValue(name);
        return value == null ? -1 : value->ToLong(-1);
    }

    private void InitJoining(IRNSReloaded game) {
        coopLobby.ReceiveJoin = (sender,frame)=>ReceiveJoin(game,sender,frame);

        string[] scripts = ["scr_lobbyhost_handle_buffer","scr_lobbyhost_send_all_info","scr_lobbyhost_call_single",
            "scr_charselect2_update_spawning","scr_lobbyhost_send_rejection","scrc_c_charselect_choose","scr_charselect2_update_chooseclass","scr_charselect2_setup_colors","scr_lobbyhost_buff_charselect_spawn","scr_charselect2_update_network"];
        foreach (var script in scripts)
            if (game.ScriptFindId(script)<100000) { JoinLog($"missing {script}, admission disabled"); return; }
        joinHooks = freeStepHook != null && advanceHook != null &&
            game.addScriptHook(scripts[0],HandleJoinPacket,out handlePacketHook) &&
            game.addScriptHook(scripts[1],SendJoinInfo,out infoHook) &&
            game.addScriptHook(scripts[2],SingleCall,out oneHook) &&
            game.addScriptHook(scripts[3],QueueChoice,out spawnChoiceHook) &&
            game.addScriptHook(scripts[4],LogRejection,out rejectHook) &&
            game.addScriptHook(scripts[5],HostChoose,out chooseHook) &&
            game.addScriptHook(scripts[6],ChooseClass,out classHook) &&
            game.addScriptHook(scripts[8],PackSpawn,out packSpawnHook);
        foreach(var name in new[]{"scr_lobbyhost_add_socket","scr_lobbyhost_delete_socket","scrc_lb_lobbystatus","scrc_lb_remove_client","scr_lobbyhost_send_kick_buffer","scr_clientmap_delete","scrc_lb_leave","scrc_lb_assign_id",
            "scrc_lb_reject","scrc_lb_kick","scrc_h_adventure_set_data","scrc_h_adventure_set_hallway",
            "scrc_c_charselect_remove_player","scrc_h_charselect_remove_players","scr_allyremove_swap",
            "scrc_h_charselect_spawn_player","scr_charselect2_create_chooser","scr_charselect2_spawn_ally",
            "scr_runmenu_lobbyjoin_attempt_join","scr_steamcb_lobbystuff","scrc_h_adventure_proceed_forward"})
            TraceNative(game,name);
        coopLobby.Diagnostic=JoinLog;
        JoinLog($"v1.0.8 hooks={joinHooks} features={settings.Flags} rewards={settings.Rewards}");
    }

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern nint GetModuleHandleW(string name);

    private void OpenToSpectators(IRNSReloaded game,CInstance* controller) {
        if ((!settings.Join && !settings.Reconnect) || Environment.TickCount64<retryOpen) return;
        retryOpen=Environment.TickCount64+10000;
        if (Number(game,"steamMode")<=0) { JoinLog("not a Steam lobby, admission unchanged"); return; }
        try {
            RValue owner=new(), result=new(), yes=new(true);
            // Use only the runner's initialized Steam extension.
            var handle=GetModuleHandleW("Steamworks_x64.dll");
            if (handle==0) { JoinLog("Steam extension not loaded"); return; }
            RoutineDelegate SteamFunction(string name) => Marshal.GetDelegateForFunctionPointer<RoutineDelegate>(
                NativeLibrary.GetExport(handle,"?steam_lobby_"+name+"@@YAXAEAURValue@@PEAVCInstance@@1HPEAU1@@Z"));
            SteamFunction("is_owner")(&owner,controller,controller,0,null);
            if (!owner.ToBool()) { JoinLog($"Steam owner check failed type={owner.Type}"); return; }
            SteamFunction("set_joinable")(&result,controller,controller,1,&yes);
            var wasOpen=joinable;
            joinable=result.Type==RValueType.Undefined || result.ToBool();
            if(!wasOpen || !joinable) JoinLog($"Steam set_joinable(true) result={result.Type}/{result.ToLong(-1)} notch={CurrentShop(game)} firstBattle={Number(game,"firstBattle")}");
        } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) {
            retryOpen=long.MaxValue;
            JoinLog($"Steam extension unavailable {ex.GetType().Name}");
        }
    }

    private RValue* HandleJoinPacket(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if (!joinHooks || !hostController || !inRun || !joinable || gameRef?.TryGetTarget(out var g)!=true)
            return handlePacketHook!.OriginalFunction(s,o,r,n,a);
        var first=g!.FindGlobalValue("firstBattle");
        if (first==null || first->ToLong(-1)!=0) return handlePacketHook!.OriginalFunction(s,o,r,n,a);
        // Only the native packet verifier sees the start-area timing flag.
        // The normal lobby membership, password, capacity and version checks still run.
        var old=*first;
        *first=new RValue(true);
        try { return handlePacketHook!.OriginalFunction(s,o,r,n,a); }
        finally { *first=old; }
    }

    private RValue* LogRejection(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        JoinLog($"native admission rejected, reason code={(n==2?a[1]->ToLong(-1):-1)} inRun={inRun}");
        return rejectHook!.OriginalFunction(s,o,r,n,a);
    }

    private RValue* SingleCall(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if (watchingInfo && n>=2) sendingInfo.Add(a[1]->ToLong(-1));
        return oneHook!.OriginalFunction(s,o,r,n,a);
    }

    private RValue* SendJoinInfo(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if (joinHooks && hostController && inRun && n==1 && a[0]->ToLong(-1)>=0)
            pendingSpawnPackets.Add(a[0]->ToLong());
        if(hostController && n==1 && a[0]!=null) {
            long slot=a[0]->ToLong(-1);
            // An existing socket bypasses add_socket's normal UDP reset.
            // Clear the previous occupant's lastReceived and ping history once,
            // before the host runs its 15-second lag check on the new session.
            if(inRun && coopLobby.ReusingSlot(slot) && gameRef?.TryGetTarget(out var net)==true &&
               slot!=Number(net!,"clientOwnId") && Cell(net!.FindValue(s,"lastReceived"),(int)slot)!=null) {
                net.ExecuteScript("scr_udpcont_reset_client",s,o,[*a[0]]);
                JoinLog($"reset reused socket timing slot={slot}");
            }
            coopLobby.ClientChanged(slot,true);
            nextJoinPulse=retryOpen=0;
        }
        sendingInfo.Clear();
        watchingInfo=true;
        RValue* ret;
        try { ret=infoHook!.OriginalFunction(s,o,r,n,a); }
        finally { watchingInfo=false; }
        JoinLog($"native client accepted inRun={inRun} commands=[{string.Join(',',sendingInfo)}]");
        if (joinHooks && inRun && hostController && n==1 && gameRef?.TryGetTarget(out var g)==true) {
            lateSlots[a[0]->ToLong(-1)]=CurrentShop(g!);
            if(battleRoom && !postBattle) freshAdmissions.Add(a[0]->ToLong(-1));
            if (storeRoom) storeAdmissions[a[0]->ToLong(-1)]=++serial;
            // A reconnect can reuse the same Steam identity AND native slot.
            ResetDelivery();
            if(storeRoom) { shelfCount=-1; nextShelfPoll=0; }
            nextTransfer=0;
            JoinLog("new admission, refreshing party inventories");
            // The native per-client call tracker coalesces commands. Never
            // rebroadcast the existing party's spawns to current players.
            foreach (int code in new[]{7,8,12,13}) {
                if (sendingInfo.Contains(code)) continue;
                g!.ExecuteScript("scr_lobbyhost_call_single",s,o,[*a[0],new RValue((double)code),new RValue()]);
                JoinLog($"requested spectator sync command={code}");
            }
            nextJoinPulse=0;
        }
        return ret;
    }

    private long spawnWaitUntil;
    private RValue* QueueChoice(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if (joinHooks && inRun && (clientController || hostController) && gameRef?.TryGetTarget(out var g)==true) {
            var player=g!.FindValue(s,"playerId");
            var owner=g.FindValue(s,"clientId");
            if (owner!=null && owner->ToLong(-1)==Number(g,"clientOwnId") &&
                (player==null || player->ToLong(-1)<0 || player->ToLong(-1)>=g.utils.GetNumPlayers())) {
                if(clientController && (Environment.TickCount64<spawnWaitUntil ||
                    (phase is {} frame && frame.Party>g.utils.GetNumPlayers()))) {
                    *r=new RValue(); return r;
                }
                if (clientController && lockedClass>=0 && ValidClass(g,lockedClass)) {
                    var selected=g.FindValue(s,"selectedChar");
                    if (selected!=null && selected->ToLong(-1)!=lockedClass) {
                        JoinLog($"replacing selection={selected->ToLong(-1)} with original={lockedClass}");
                        *selected=new RValue((double)lockedClass);
                    }
                }
                if (!coopLobby.IsReady || !SafeToSpawn(g)) {
                    if (!waitingChoice) JoinLog($"character selected, waiting for post-battle, ready={coopLobby.IsReady}");
                    waitingChoice=true;
                    *r=new RValue();
                    return r;
                }
                if(clientController) spawnWaitUntil=Environment.TickCount64+1800;
                if (waitingChoice) JoinLog("releasing queued character to native spawner");
                waitingChoice=false;
            }
        }
        return spawnChoiceHook!.OriginalFunction(s,o,r,n,a);
    }

    private RValue* HostChoose(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if (joinHooks && hostController && inRun) {
            if (!postBattle || !coopLobby.IsReady || gameRef?.TryGetTarget(out var g)!=true ||
                !SafeToSpawn(g!) || g!.utils.GetNumPlayers()>=Math.Min(PartyLayout.Current.Slots,Number(g,"playerLimit"))) {
                JoinLog($"declined out-of-window or full party spawn free={postBattle} ready={coopLobby.IsReady}");
                *r=new RValue();
                return r;
            }
            if (n<1 || !AuthorizeClass(g,s,a[0])) {
                JoinLog("unverified character request declined");
                *r=new RValue();
                return r;
            }
            if (!EnsureChoiceMirror(g,s,*a[0])) {
                JoinLog("declined duplicate or missing character chooser");
                *r=new RValue();
                return r;
            }
            var socketClient=g.FindValue(s,"clientId");
            if (socketClient!=null) {
                var peer=coopLobby.RemoteClients.FirstOrDefault(pair=>pair.Value==socketClient->ToLong(-1)).Key;
                var palette=g.ExecuteCodeFunction("ds_map_find_value",[*a[0],new RValue("colorId")])?.ToLong(-1)??-1;
                if (peer!=0 && palette is >=0 and <65536) palettes.TryAdd(NextRabbit(g,s,peer),palette);
            }
            var before=g.utils.GetNumPlayers();
            var ret=chooseHook!.OriginalFunction(s,o,r,n,a);
            JoinLog($"native character request party={before}->{g.utils.GetNumPlayers()}");
            return ret;
        }
        return chooseHook!.OriginalFunction(s,o,r,n,a);
    }

    private void ResetJoining(IRNSReloaded game) {
        holdUntil=0;
        rosterWait.Clear();
        if (holding) HoldExit(game);
        if (tapChanged) {
            var tap=game.FindGlobalValue("showfloorTapIn");
            if (tap!=null) *tap=savedTap;
        }
        tapChanged=inRun=postBattle=joinable=waitingChoice=false;
        history.SetPostBattle(false);
        retryOpen=nextJoinPulse=0;
        lastPlayers=-1;
        lastPeers="";
        pendingSpawnPackets.Clear();
        hiddenPicker=-1;
        promptUntil=0;
        pickerParent=null;
        pickerSteps.Clear();
        pickerPulse=0;
        ResetTransfers();
    }

    private void JoinStep(IRNSReloaded game,CInstance* controller,bool host) {
        if (!joinHooks) {
            hostController=host;
            clientController=!host;
            return;
        }
        if (host!=hostController || host==clientController)
            JoinLog($"controller started host={host} steam={Number(game,"steamMode")}");
        hostController=host;
        clientController=!host;
        var now=Environment.TickCount64;
        if (host && holding && (!coopLobby.IsReady || pendingGuests.Count==0 || now>=holdUntil)) HoldExit(game);
        var peers=string.Join(',',coopLobby.RemoteClients.Values.Order());
        if (lastPeers!=peers) {
            JoinLog($"client slots [{lastPeers}] -> [{peers}]");
            if(host && lastPeers.Length>0) {
                foreach(var old in lastPeers.Split(',')) {
                    if(!long.TryParse(old,out var slot) || coopLobby.RemoteClients.Values.Contains(slot)) continue;
                    lateSlots.Remove(slot);
                    storeAdmissions.Remove(slot);
                    pendingSpawnPackets.Remove(slot);
                    sendShopTo.Remove(slot);
                    repairFrom.Remove(slot);
                    joinable=false;
                    retryOpen=0;
                }
                foreach(var peer in repairRequests.Keys.Where(p=>!coopLobby.RemoteClients.ContainsKey(p)).ToArray())
                    repairRequests.Remove(peer);
            }
            lastPeers=peers;
            nextJoinPulse=0;
        }
        if (host) {
            synced.RemoveWhere(peer=>!coopLobby.RemoteClients.ContainsKey(peer));
            foreach(var id in known.Where(id=>!coopLobby.RemoteClients.ContainsKey(id.Steam)).ToArray())
                ForgetSlot(id);
        }
        if (host && resume!=null && coopLobby.IsReady && !inRun && now>=routePulse) {
            foreach(var peer in coopLobby.RemoteClients.Keys) {
                var id=new RabbitId(peer,0);
                var participant=resume.Players.FirstOrDefault(x=>x.Id==id);
                var cls=participant?.Stock.Character??resume.History.Guests.FirstOrDefault(x=>x.Id==id)?.Character??-1;
                var recipient=coopLobby.ClientId(peer);
                if (!coopLobby.SendJoin(new("resume",resume.Route.Total,Route:resume.Route,Recipient:recipient,Character:cls,Palette:participant?.Palette??resume.History.Guests.FirstOrDefault(x=>x.Id==id)?.Palette??0),peer))
                    continue;
                foreach(var (p,member) in PartyIds(game,controller)) {
                    var stock=resume.Players.FirstOrDefault(x=>x.Id==member)?.Stock ??
                        resume.History.Guests.FirstOrDefault(x=>x.Id==member)?.Stock;
                    if (stock==null) continue;
                    coopLobby.SendJoin(new("resumeStock",resume.Route.Total,++serial,p,stock.Rows[2],Gold:stock.Gold,
                        Recipient:recipient,Owners:NativeOwners(game),Weapons:stock.Rows[1],Potions:stock.Rows[3],Character:stock.Character,
                        Level:stock.Level,Hp:stock.Hp,Ranks:stock.Ranks,Trinket:stock.Trinket,TrinketTriggers:stock.TrinketTriggers),peer);
                }
            }
            routePulse=now+750;
        }
        if (!inRun) return;
        UpdateJoinWindow(game,now);
        CheckRoster(game,now);
        if (host) foreach(var peer in rosterWait.Keys.ToArray())
            if(now>=rosterWait[peer] || !coopLobby.RemoteClients.ContainsKey(peer)) rosterWait.Remove(peer);
        if (host) OpenToSpectators(game,controller);
        if (!coopLobby.IsReady) {
            if (!host || coopLobby.RemoteClients.Count!=0) WarnJoin("waiting for matching Steam peers");
            return;
        }
        var count=game.utils.GetNumPlayers();
        if (count!=lastPlayers) {
            JoinLog($"party {lastPlayers} -> {count}, notch={CurrentShop(game)}, free={postBattle}");
            lastPlayers=count;
        }
        if (clientController && phase==null) WarnJoin("waiting for host phase");
        if (host && storeRoom && sendShopTo.Count>0) {
            foreach(var client in sendShopTo) {
                if (!coopLobby.RemoteClients.Values.Contains(client)) continue;
                game.ExecuteScript("scr_lobbyhost_call_single",controller,controller,
                    [new RValue((double)client),new RValue((double)NativeStoreStockMessage),new RValue()]);
                shelfCount=-1;
                nextShelfPoll=0;
                JoinLog($"sent native shop stock to client={client} scene={CurrentShop(game)}");
            }
            sendShopTo.Clear();
        }
        if (host && repairRequests.Count>0) {
            foreach(var (peer,slot) in repairRequests.ToArray()) {
                repairRequests.Remove(peer);
                var client=coopLobby.ClientId(peer);
                if (client<0 || slot>=count || RemovalMask(game)!=0) continue;
                repairFrom[client]=slot;
                pendingSpawnPackets.Add(client);
                foreach(int code in new[]{7,8})
                    game.ExecuteScript("scr_lobbyhost_call_single",controller,controller,[new RValue((double)client),new RValue((double)code),new RValue()]);
                JoinLog($"repair roster client={client} from={slot}");
            }
        }
        if (host && now>=nextJoinPulse) {
            nextJoinPulse=now+1000;
            SendPhase(game,controller);
        }
    }
}
