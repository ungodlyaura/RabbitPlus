using System.Runtime.InteropServices;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly SteamCoopLobby coopLobby = new();

    private void UpdateCoopLobby(ExecuteItArguments args) {
        if (args.Code == null || gameRef?.TryGetTarget(out var game) != true) return;
        var eventName=EventName((nint)args.Code->Name);
        if(eventName!=null) lastNativeEvent=eventName;
        if(loop>0 && eventName!=null) ObserveTimingEvent(game!,args.Self,eventName);
        switch (eventName) {
            case "gml_Object_obj_mouse_display_Draw_75":
                DebugLobbyHealth(game!);
                DebugPanel(game!);
                try { EndlessHud(game!); } catch(Exception ex) { StatWarning("endless HUD",ex); }
                try { PreviewPanel(game!); DrawInventoryDps(game!); } catch(Exception e) { previewMenu=false; StatWarning("DPS panel",e); }
                try { RuleNotice(game!); } catch(Exception e) { StatWarning("rules HUD",e); }
                return;
            case "gml_Object_obj_npc_Create_0":
                if(spawningStation) {stationId=args.Self->ID;stationNamed=false;}
                return;
            case "gml_Object_obj_npc_Draw_0":
                if(args.Self->ID==stationId)StationDraw(game!,args.Self);
                return;
            case "gml_Object_obj_runMenuSelector_Create_0":
                if(bindingSelector==LobbyRules.Opacity)opacityId=args.Self->ID;
                else if(bindingSelector>=0)ruleSelectors[args.Self->ID]=bindingSelector;
                return;
            case "gml_Object_obj_runMenuSelector_Step_0":
                RuleStep(game!,args.Self);return;
            case "gml_Object_obj_notchExDefeat_Create_0":
                ResetDebug(game!);
                modifiersStopped=true;RestoreRate(game!);
                voting=loopPending=false;
                carryParty=null;
                OnRunDefeat(game!);
                if (tracking) FinishStats(game!);
                EndReports();
                return;
            case "gml_Object_obj_notchExRunWin_Create_0":
            case "gml_Object_obj_runMenuVictoryDeco_Create_0":
                ResetDebug(game!);
                modifiersStopped=true;RestoreRate(game!);
                EndReports(); return;
            case "gml_Object_obj_notchExMainMenu_Create_0":
                if(!steamHost && !steamClient) coopLobby.ReleaseExpiredSession();
                ResetDebug(game!);
                modifiersStopped=true;ResetModifiers(game!,false);RestoreLocalRules();
                testVictory=false;
                ResetEndless();
                EndReports();
                return;
            case "gml_Object_eff_ally_dps_report_Create_0":
                if (settings.Support) {
                    endingReports.Remove(args.Self->ID);
                    reportIds.Add(args.Self->ID);
                }
                return;
            case "gml_Object_eff_ally_dps_report_Step_0":
                if (settings.Support) UpdateReportLifetime(game!,args.Self);
                return;
            case "gml_Object_obj_pauseButton_Step_0":
                stationPause=args.Self->ID;
                TestVictoryShortcut(game!,args.Self);
                return;
            case "gml_Object_obj_runMenuButton_Step_0":
                if(!steamHost && !steamClient) coopLobby.ReleaseExpiredSession();
                if(loopPending && args.Self!=null && args.Self->ID==loopButtonId) LoopStep(game!,args.Self);
                if(args.Self!=null && args.Self->ID==newRunId) TestContinue(game!,args.Self);
                return;
            case "gml_Object_obj_runMenuButton_Create_0":
                if(makingReturn) { returnButton=args.Self;return; }
                if(creatingControlsReset) { resetCreated=args.Self; return; }
                if(creatingNormalize) { normalizeCreated=args.Self;normalizeButton=args.Self->ID; return; }
                if(creatingLoop) { createdLoop=args.Self; return; }
                if (creatingContinue) createdContinue=args.Self;
                else if ((makingNewRun || continueButtonId>=0) && newRunId<0) newRunId=args.Self->ID;
                return;
            case "gml_Object_obj_runMenuButton_Other_11":
                if(args.Self->ID==defaultsButton) { ResetStation(game!);return; }
                if(args.Self->ID==normalizeButton) { ToggleNormalize(game!,args.Self); return; }
                if(args.Self->ID==loopButtonId) { VoteButton(game!,args.Self); return; }
                if(voting && FieldInt(game!,args.Self,"available")!=0) {
                    if(onlineVote) coopLobby.SendJoin(new(steamClient?"loopVote":"loopEnd",voteNotch,loop+1,Choice:0));
                    voting=addLoopButton=false;
                }
                if (args.Self->ID==continueButtonId || args.Self->ID==newRunId) {
                    carryParty=null;
                    resume=args.Self->ID==continueButtonId?checkpoint:null;
                    protectCheckpoint=false;
                    routePulse=0;
                    JoinLog(resume==null?"new run selected":"continue selected");
                }
                return;
            case "gml_Object_obj_statController_Step_0":
                if (refreshStats) {
                    Assign(game!,args.Self,"needsRefresh",new RValue(true));
                    refreshStats=false;
                }
                return;
            case "gml_Object_obj_itemExpGold_Step_0":
                if(loop>0 && settings.HalfGold) ScaleReward(game!,args.Self);
                return;
            case "gml_Object_obj_ally_Step_0":
                if (joinHooks && (hostController || clientController)) ObserveAlly(game!,args.Self);
                return;
            case "gml_Object_obj_input_controller_Step_1":
                PollTeamVisibility(game!);
                if (joinHooks && refreshPorts && inRun && coopLobby.IsReady && Number(game!,"uiState")==3 &&
                    Environment.TickCount64-rosterChanged>=350 && RemovalMask(game!)==0) {
                    refreshPorts=false;
                    int assigned=LocalShopPlayer(game!,args.Self);
                    int port=assigned>=0?(int)PlayerField(game!,"inputP2I",assigned):-1;
                    if (assigned>=0 && (port<0 || PlayerField(game!,"inputI2P",port)!=assigned)) {
                        game!.ExecuteScript("scr_input_setup_ports_single",args.Self,args.Self,[]);
                        JoinLog("refreshed native input assignments after party change");
                    }
                }
                return;
            case "gml_Object_obj_proceedArea_Step_0":
                if (resume!=null || carryParty!=null) ContinueExit(game!,args.Self);
                if (joinHooks && clientController) { StartSpectating(game!,args.Self); RecoverProceed(game!,args.Self); }
                if (joinHooks && hostController && (pendingGuests.Count!=0 || rosterWait.Count!=0 || holding)) HoldExit(game!);
                return;
            case "gml_Object_obj_notchExStore_Create_0":
                storeRoom=true;
                nextKitPoll=0;
                lastForecastShop="";
                shopGemKey="";
                predictions.ClearPending();
                if (joinHooks) JoinLog($"native shop created notch={CurrentShop(game!)} bootstrap={bootstrapNotch}");
                return;
            case "gml_Object_obj_notchExBattle_Step_0":
            case "gml_Object_obj_notchExLoot_Step_0":
                if (completedEntry!=null) RestoreCompletedRoom(game!,args.Self);
                else if(battleRoom && spectatorWin!=null) FinishSpectatorBattle(game!,args.Self);
                else if(lootRoom && bootstrapNotch>=0) FinishSpectatorChest(game!,args.Self);
                return;
            case "gml_Object_obj_notchExLoot_Create_0":
                lootRoom=true; warmType=-1;
                battleRoom=false;
                if (joinHooks && (hostController || clientController)) {
                    JoinLog($"loot room created notch={CurrentShop(game!)}");
                }
                return;
            case "gml_Object_obj_notchExBattle_Create_0":
                predictions.ClearPending();
                battleRoom=true;
                lootRoom=false;
                if (joinHooks && (hostController || clientController)) {
                    inRun=true;
                    postBattle=false;
                    history.SetPostBattle(false);
                    JoinLog($"battle created notch={CurrentShop(game!)}");
                }
                return;
            case "gml_Object_obj_notchExStart_Step_0":
                // The accessory NPC can be absent on a guest's local save.
                if(stationId<0 && FieldInt(game!,args.Self,"hasTrainingDummy")==1)
                    EnsureStation(game!,args.Self,args.Self);
                return;
            case "gml_Object_obj_notchExStart_CleanUp_0":
                guestValues.Clear(); retryStation=0;
                stationId=-1;stationRequest.Clear();
                if (joinHooks && (hostController || clientController)) {
                    inRun=true;
                    joinable=false;
                    JoinLog($"left start area, notch={CurrentShop(game!)} steam={Number(game!,"steamMode")}");
                }
                return;
            case "gml_Object_obj_charselectSystem_v2_Draw_64":
                if (joinHooks) HideReturnPrompt(game!,args.Self);
                return;
            case "gml_Object_obj_charselectSystem_v2_single_Step_0":
                if (joinHooks && coopLobby.IsReady) UpdateSpectatorChoice(game!,args.Self);
                return;
            case "gml_Object_obj_charselectSystem_v2_Step_0":
                // After a victory restart the native selector must own input
                // registration. ChooseClass restores the saved character on Join.
                if (carryParty==null && (resume!=null || remoteRoute!=null)) ContinuePicker(game!,args.Self);
                if (hiddenPicker==args.Self->ID) {
                    Assign(game!,args.Self,"drawPressToJoin",savedPrompt);
                    hiddenPicker=-1;
                }
                if (joinHooks && inRun && coopLobby.IsReady) EnableSpectatorPicker(game!,args.Self);
                return;
            case "gml_Object_obj_hallwayProgress_Step_0":

                DebugHall(game!,args.Self);
                if(loopPending) { LoopStep(game!,args.Self); return; }
                if(loop==0 && CurrentShop(game!)<=1) initialLevel=Math.Max(0,Number(game!,"enemyLevel"));
                SaveClear(game!,args.Self);
                if (joinHooks) AlignSpectator(game!,args.Self);
                return;
            case "gml_Object_obj_inventoryInfo_Create_0":
                if(creatingPartyInfo) createdPartyInfo=args.Self;
                return;
            case "gml_Object_obj_itemSystem_Create_0":
                try { PrepareExpandedGlobals(game!); } catch(Exception e) { StatWarning("player global arrays",e); }
                ReserveInitialSlots(game!);
                return;
            case "gml_Object_obj_hotbarSlot_CleanUp_0":
                if(args.Self!=null) {
                    lastCleanupInstance=args.Self->ID;
                    lastCleanupSlot=FieldInt(game!,args.Self,"uniqueId");
                    lastCleanupPlayer=FieldInt(game!,args.Self,"playerId");
                }
                return;
            case "gml_Object_obj_hotbarSystemPlayer_Create_0":
                ReserveInitialSlots(game!);
                return;
            case "gml_Object_obj_hotbarSystemPlayer_Step_0":
                playerBar=args.Self; barId=args.Self->ID; return;
            case "gml_Object_obj_itemSystem_Other_4":
                EnsurePlayerRows(game!,args.Self);
                return;
            case "gml_Object_obj_itemSystem_Step_0":
                try { EnsurePlayerRows(game!,args.Self); } catch(Exception e) { StatWarning("player inventory rows",e); }
                runInventory=args.Self;
                try {
                    FirePotions(game!,args.Self);
                    if(dirtyPotionRows!=0)ReflowPotions(game!,args.Self);
                    if(storeRoom && !rerollingShop)ReservePotions(game!,args.Self);
                } catch(Exception e) { StatWarning("potion inventory",e); }
                UpdateDiscord(game!);
                runInventoryId=args.Self->ID;
                try { ApplyRunModifiers(game!); } catch(Exception e) { StatWarning("run rules",e); }
                try { CheckLobbySkills(game!,args.Self); } catch(Exception e) { StatWarning("swap skills",e); }
                try { LayoutStep(game!,args.Self); BindChestFocus(game!,args.Self); } catch(Exception e) { StatWarning("inventory layout",e); }
                if(pendingLoadouts.Count>0) {
                    try { RetryLoadouts(game!,args.Self); } catch(Exception e) { StatWarning("loadout retry",e); }
                }
                if(storeRoom && !rerollingShop && (settings.Capture || settings.Refresh || settings.Freeze)) {
                    try { ShelfStep(game!,args.Self); } catch(Exception e) { StatWarning("shop state",e); }
                }
                try { ForecastStep(game!); } catch(Exception ex) { StatWarning("DPS cache",ex); }
                if (joinHooks && (menu!=null || displayedPage!=null)) DisplayCatchup(game!,args.Self);
                if (joinHooks && coopLobby.IsReady) TransferStep(game!,args.Self);
                if (settings.Capture && coopLobby.IsHost && Environment.TickCount64 >= nextSnapshot) {
                    nextSnapshot = Environment.TickCount64 + (storeRoom ? 75 : 1000);
                    CaptureGuests(game!, args.Self);
                }
                return;
            case "gml_Object_obj_netLobbyHostController_Step_0":
                steamHost=true;
                MaintainCapacity(game!,args.Self,true);
                coopLobby.Update(game!, args.Self, isHost: true, (sender, message) => HandleCoopShopMessage(game!, sender, message));
                ResolveVote(game!,args.Self);
                JoinStep(game!,args.Self,true);
                UpdateListing(game!,args.Self,true);
                break;
            case "gml_Object_obj_netLobbyClientController_Step_0":
                steamClient=true;
                MaintainCapacity(game!,args.Self,false);
                coopLobby.Update(game!, args.Self, isHost: false, (sender, message) => HandleCoopShopMessage(game!, sender, message));
                JoinStep(game!,args.Self,false);
                UpdateListing(game!,args.Self,false);
                break;
            case "gml_Object_obj_netLobbyHostController_CleanUp_0":
            case "gml_Object_obj_netLobbyClientController_CleanUp_0":
                steamHost=steamClient=false; checkedLobby=0; checkCapacity=0;
                listingLobby=0; lastPublished=null; nextListing=0;
                if(onlineVote) voting=false;
                if (joinHooks) {
                    stagedStock.Clear();
                    remoteRoute=null;
                    remoteClass=-1;
                    JoinLog("controller cleanup");
                    ResetJoining(game!);
                    hostController=clientController=false;
                }
                hostController=clientController=false;
                coopLobby.Disconnect();
                RestoreLocalRules();
                lastCoopRequest.Clear();
                lastCoopReceipt = 0;
                break;
            default:
                return;
        }
        if(coopLobby.ReadyChanged && storeRoom) {
            shelfCount=-1;
            nextShelfPoll=0;
        }
        if (joinHooks && coopLobby.ReadyChanged) JoinLog($"peer compatibility ready={coopLobby.IsReady}");
        if (coopLobby.ReadyChanged && coopLobby.IsReady && shopOpen) PublishFrozenUpgrade(game!);
        if (coopLobby.ReadyChanged)
            logger.PrintMessage(coopLobby.IsReady ? "Rabbit+: mod detected on every Steam peer."
                : "Rabbit+: waiting for matching Steam peers.", logger.ColorGreen);
    }
}

internal sealed unsafe class SteamCoopLobby {
    private const int Channel = 183;
    private const int Reliable = 2;
    private readonly LobbyPackets fragments=new();
    private uint sendSerial;
    private long nextFailure;
    private void CloseChannel(ulong peer) {
        fragments.Forget(peer);
        if(network==0 || peer==0 || peer==localPeer) return;
        try { ClosePeerChannel(network,peer,Channel); }
        catch(EntryPointNotFoundException) { Diagnostic?.Invoke("Steam channel cleanup unavailable"); }
    }
    // A dead native client can remain in socketMap until its next admission.
    // Keep the tombstone across empty roster polls, but never across lobbies.
    private readonly HashSet<long> departed=[];
    public bool ReusingSlot(long slot)=>departed.Contains(slot);
    public void ClientChanged(long slot,bool admitted) {
        if(slot is <0 or >255) return;
        if(admitted) departed.Remove(slot); else departed.Add(slot);
        foreach(var peer in mappedClients.Where(x=>x.Value==slot).Select(x=>x.Key).ToArray()) {
            mappedClients.Remove(peer);
            heartbeats.Remove(peer);
            fragments.Forget(peer);
            if(!admitted) CloseChannel(peer);
        }
        SetReady(false);
        nextUpdate=0;
        Diagnostic?.Invoke($"native slot={slot} admitted={admitted} awaiting fresh roster");
    }
    private ulong expiredOwner;
    // Let native cleanup send its leave message before releasing the failed
    // connection. Never close a live peer while still in the lobby.
    public void ReleaseExpiredSession() {
        if(expiredOwner==0 || host!=0) return;
        var peer=expiredOwner;
        expiredOwner=0;
        try {
            var api=SteamNetworking();
            if(api!=0) {
                var closed=CloseSession(api,peer);
                Diagnostic?.Invoke($"released expired client Steam session result={closed}");
            }
        } catch(EntryPointNotFoundException) { Diagnostic?.Invoke("Steam session cleanup unavailable"); }
    }
    public void Disconnect() {
        departed.Clear();
        if(!IsHost && host!=0) expiredOwner=host;
        for(int i=0;i<memberCount;i++) CloseChannel(members[i]);
        Reset();
    }
    private void Failed(string kind,int size) {
        long now=Environment.TickCount64;
        if(now<nextFailure) return;
        nextFailure=now+3000;
        Diagnostic?.Invoke($"Steam send failed kind={kind} bytes={size} host={IsHost}");
    }
    private const int HeartbeatMilliseconds = 1000;
    private const int PeerExpiryMilliseconds = 4500;
    private readonly Dictionary<ulong, long> heartbeats = new();
    private ulong[] members = new ulong[4];
    private readonly Dictionary<ulong, long> mappedClients = new();
    private readonly byte[] receiveBuffer = new byte[65536];
    private ulong host, localPeer;
    private nint network;
    private long nextUpdate;
    private int memberCount;
    private bool unavailable;

    public IReadOnlyDictionary<ulong, long> RemoteClients => mappedClients;
    public Action<ulong, JoinFrame>? ReceiveJoin;
    public Action<string>? Diagnostic;
    private long nextMismatch;
    private PartyLayout packetLayout=PartyLayout.Native;
    public Func<uint> ReadRules=()=>0;
    public Action<uint>? AcceptRules;
    public bool IsReady { get; private set; }
    public long ClientId(ulong sender) => mappedClients.GetValueOrDefault(sender, -1);
    public bool IsHost => host != 0 && host == localPeer;
    public bool ReadyChanged { get; private set; }

    public void Reset() {
        fragments.Clear();
        host = 0;
        localPeer = 0;
        network = 0;
        nextUpdate = 0;
        memberCount = 0;
        heartbeats.Clear();
        mappedClients.Clear();
        ReadyChanged = IsReady;
        IsReady = false;
    }

    public void Update(IRNSReloaded game, CInstance* controller, bool isHost, Action<ulong, CoopShopMessage> onMessage) {
        expiredOwner=0;
        var max=game.FindGlobalValue("playerMax");
        int partyCapacity=max!=null && max->Type==RValueType.Array && max->ArrayLength()>0 ? (int)max->Get(0)->ToLong(4) : 4;
        packetLayout=partyCapacity==PartyLayout.Current.Slots ? PartyLayout.Current : PartyLayout.Native;
        ReadyChanged = false;
        if (unavailable) return;
        var now = Environment.TickCount64;
        if (now < nextUpdate) {
            if (network != 0) ReceivePackets(network, now, onMessage);
            return;
        }
        nextUpdate = now + HeartbeatMilliseconds;
        try {
            var user = SteamUser();
            localPeer = user == 0 ? 0UL : GetSteamId(user);
            var owner = isHost ? localPeer : GetSteamId(game, FindLobbyValue(game, controller, "steamLobbyOwnerId"));
            if (localPeer == 0 || owner == 0 || !RefreshMembers(game, controller, isHost, localPeer, owner)) {
                if(IsReady) Diagnostic?.Invoke($"Steam roster unavailable host={isHost} ownerKnown={owner!=0}");
                Reset();
                nextUpdate = now + HeartbeatMilliseconds;
                return;
            }
            if (host != owner) {
                fragments.Clear();
                heartbeats.Clear();
                SetReady(false);
            }
            host = owner;
            var lobbyMembers = members.AsSpan(0, memberCount);
            foreach (var peer in heartbeats.Keys.ToArray())
                if (!lobbyMembers.Contains(peer)) { CloseChannel(peer); heartbeats.Remove(peer); }

            network = SteamNetworking();
            if (network == 0) return;
            ReceivePackets(network, now, onMessage);
            if (isHost) {
                var ready = true;
                foreach (var peer in lobbyMembers)
                    if (peer != localPeer && !WasSeenRecently(peer, now)) ready = false;
                SetReady(ready);
                foreach (var peer in lobbyMembers)
                    if (peer != localPeer && WasSeenRecently(peer, now)) SendHeartbeat(network, peer, ready);
            } else {
                SendHeartbeat(network, host, ready: false);
                if (!WasSeenRecently(host, now)) SetReady(false);
            }
        } catch (DllNotFoundException) {
            unavailable = true;
            Reset();
        } catch (EntryPointNotFoundException) {
            unavailable = true;
            Reset();
        }
    }

    private bool RefreshMembers(IRNSReloaded game, CInstance* controller, bool isHost, ulong localPeer, ulong owner) {
        mappedClients.Clear();
        members[0] = localPeer;
        memberCount = 1;
        if (!isHost) {
            members[memberCount++] = owner;
            return owner != localPeer;
        }

        var socketMap = FindLobbyValue(game, controller, "socketMap");
        if (socketMap == null || socketMap->Type is not (RValueType.Ref or RValueType.Real or RValueType.Int32))
            return false;
        var map = *socketMap;
        var count = game.ExecuteCodeFunction("ds_map_size", [map])?.ToLong(-1) ?? -1;
        if (count is <0 or >int.MaxValue-2) return false;
        if(count+2>members.Length) Array.Resize(ref members,(int)count+2);
        var key = game.ExecuteCodeFunction("ds_map_find_first", [map]);
        for (var i = 0; i < count && key is { } current; i++) {
            var peer = GetSteamId(game, &current);
            if (peer == 0) return false;
            if (peer != localPeer) {
                if (memberCount == members.Length) return false;
                var clientId = game.ExecuteCodeFunction("ds_map_find_value", [map, current])?.ToLong(-1) ?? -1;
                if(departed.Contains(clientId)) {
                    key=game.ExecuteCodeFunction("ds_map_find_next",[map,current]);
                    continue;
                }
                if (clientId is <0 or >255 || mappedClients.ContainsValue(clientId)) return false;
                mappedClients.Add(peer, clientId);
                members[memberCount++] = peer;
            }
            key = game.ExecuteCodeFunction("ds_map_find_next", [map, current]);
        }
        if(memberCount>=2) return true;
        foreach(var peer in heartbeats.Keys) CloseChannel(peer);
        return false;
    }

    private static RValue* FindLobbyValue(IRNSReloaded game, CInstance* controller, string name) {
        if (controller == null) return null;
        var value = game.FindValue(controller, name);
        return value != null && value->Type != RValueType.Undefined ? value : game.FindGlobalValue(name);
    }

    internal static ulong GetSteamId(IRNSReloaded game, RValue* value) {
        if (value == null) return 0;
        if (value->Type == RValueType.Int64 && value->Int64 > 0) return (ulong)value->Int64;
        if (value->Type == RValueType.String &&
            ulong.TryParse(game.GetString(value), out var id)) return id;
        return 0;
    }

    private bool WasSeenRecently(ulong peer, long now) =>
        heartbeats.TryGetValue(peer, out var seen) && now - seen < PeerExpiryMilliseconds;

    private void ReceivePackets(nint network, long now, Action<ulong, CoopShopMessage> onMessage) {
        for (var i = 0; i < 16 && IsPacketAvailable(network, out _, Channel); i++) {
            ulong sender;
            uint size;
            fixed (byte* buffer = receiveBuffer) {
                if (!ReadPacket(network, buffer, (uint)receiveBuffer.Length, out size, out sender, Channel))
                    break;
            }
            if (sender == localPeer || !members.AsSpan(0, memberCount).Contains(sender)) continue;
            ReadOnlySpan<byte> packet = receiveBuffer.AsSpan(0, (int)size);
            if(LobbyPackets.Fragment(packet)) {
                if(!IsReady || !WasSeenRecently(sender,now) || (!IsHost && sender!=host)) continue;
                var whole=fragments.Receive(sender,packet,now);
                if(whole==null) continue;
                packet=whole;
            }
            if (CoopHeartbeat.TryLobby(packet,out uint rules,out bool ready)) {
                if(!IsHost && sender==host && rules!=ReadRules()) AcceptRules?.Invoke(rules);
                if(IsHost && rules!=ReadRules()) {
                    SendHeartbeat(network,sender,false);
                    heartbeats.Remove(sender);
                    SetReady(false);
                    continue;
                }
                heartbeats[sender] = now;
                if (sender == host) SetReady(ready);
            } else if (IsReady && WasSeenRecently(sender, now) && CoopShopMessage.TryDecode(packet, out var message,packetLayout) &&
                (IsHost ? message.IsRequest : !message.IsRequest && sender == host)) {
                onMessage(sender, message);
            } else if (IsReady && WasSeenRecently(sender,now) && (IsHost || sender==host) &&
                JoinFrame.Parse(packet,IsHost,packetLayout) is { } frame) {
                ReceiveJoin?.Invoke(sender,frame);
            } else if (packet.Length>10 && packet[0]=='{' && now>=nextMismatch) {
                Diagnostic?.Invoke($"ignored join frame bytes={packet.Length} host={IsHost} ready={IsReady} recent={WasSeenRecently(sender,now)}");
                nextMismatch=now+5000;
            } else if (packet.Length is 6 or 7 or CoopHeartbeat.LobbySize && now>=nextMismatch) {
                Diagnostic?.Invoke($"heartbeat mismatch remote protocol={packet[4]} bytes={packet.Length} local rules={ReadRules():X}");
                nextMismatch=now+10000;
            }
        }
    }

    public bool SendJoin(JoinFrame frame, ulong target=0) {
        if (!IsReady || network==0 || IsHost==(frame.Kind is "pick" or "stockWait" or "applied" or "missing" or "shopReady" or "supportRow" or "loopVote")) return false;
        var packet=frame.Encode();
        if (packet.Length>65536) return false;
        bool sent=false;
        uint serial=++sendSerial;
        // Compact, repeated room updates can bypass a stalled reliable transfer.
        int delivery=packet.Length<=LobbyPackets.MaxPacket && frame.Kind=="phase" && frame.Route==null?0:Reliable;
        foreach(var peer in members.AsSpan(0,memberCount)) {
            if(peer==localPeer || target!=0 && peer!=target || !IsHost && peer!=host) continue;
            foreach(var piece in LobbyPackets.Split(packet,serial)) {
                fixed(byte* bytes=piece) {
                    if(!SendPacket(network,peer,bytes,(uint)piece.Length,delivery,Channel)) {
                        Failed(frame.Kind,piece.Length);
                        return false;
                    }
                }
            }
            sent=true;
        }
        return sent;
    }

    public void SendShopMessage(CoopShopMessage message) {
        if (!IsReady || network == 0 || IsHost == message.IsRequest) return;
        Span<byte> packet = stackalloc byte[CoopShopMessage.Size];
        message.Encode(packet);
        fixed (byte* data = packet) {
            if (IsHost) {
                foreach (var peer in members.AsSpan(0, memberCount))
                    if (peer != localPeer) SendPacket(network, peer, data, (uint)packet.Length, Reliable, Channel);
            } else {
                SendPacket(network, host, data, (uint)packet.Length, Reliable, Channel);
            }
        }
    }

    private void SetReady(bool ready) {
        if(!ready && IsReady) {
            fragments.Clear();
            long now=Environment.TickCount64;
            Diagnostic?.Invoke($"Steam sync lost host={IsHost} peers={memberCount-1} lastHeartbeatMs=[{string.Join(',',heartbeats.Values.Select(t=>now-t))}]");
        }
        ReadyChanged |= ready != IsReady;
        IsReady = ready;
    }

    private void SendHeartbeat(nint network, ulong peer, bool ready) {
        Span<byte> packet = stackalloc byte[CoopHeartbeat.LobbySize];
        CoopHeartbeat.EncodeLobby(packet,ReadRules(),ready);
        fixed (byte* data = packet)
            if(!SendPacket(network, peer, data, (uint)packet.Length, heartbeats.ContainsKey(peer)?0:Reliable, Channel)) Failed("heartbeat",packet.Length);
    }

    [DllImport("steam_api64.dll", EntryPoint = "SteamAPI_SteamUser_v023", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint SteamUser();
    internal static ulong Account() { var user=SteamUser(); return user==0?0:GetSteamId(user); }

    [DllImport("steam_api64.dll", EntryPoint="SteamAPI_ISteamNetworking_CloseP2PSessionWithUser",CallingConvention=CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CloseSession(nint network,ulong peer);
    [DllImport("steam_api64.dll", EntryPoint="SteamAPI_ISteamNetworking_CloseP2PChannelWithUser",CallingConvention=CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool ClosePeerChannel(nint network,ulong peer,int channel);

    [DllImport("steam_api64.dll", EntryPoint = "SteamAPI_ISteamUser_GetSteamID", CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong GetSteamId(nint user);

    [DllImport("steam_api64.dll", EntryPoint = "SteamAPI_SteamNetworking_v006", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint SteamNetworking();

    [DllImport("steam_api64.dll", EntryPoint = "SteamAPI_ISteamNetworking_IsP2PPacketAvailable", CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool IsPacketAvailable(nint network, out uint size, int channel);

    [DllImport("steam_api64.dll", EntryPoint = "SteamAPI_ISteamNetworking_ReadP2PPacket", CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool ReadPacket(nint network, byte* data, uint capacity, out uint size, out ulong sender, int channel);

    [DllImport("steam_api64.dll", EntryPoint = "SteamAPI_ISteamNetworking_SendP2PPacket", CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SendPacket(nint network, ulong peer, byte* data, uint size, int sendType, int channel);
}
