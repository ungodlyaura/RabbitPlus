using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly Dictionary<ulong,bool> ballots=[];
    private bool voting,onlineVote,loopPending,steamClient,steamHost;
    private int myVote=-1,voteNotch;
    private long nextBallot,startAfter,loopSeed;
    private bool addLoopButton,creatingLoop;
    private CInstance* createdLoop;
    private int loopButtonId=-1;
    private sealed record LoopParty(int Number,int Difficulty,SavedPlayer[] Members);
    private LoopParty? carryParty;
    private SavedPlayer[]? victoryParty;
    private int victoryDifficulty;
    private bool testVictory;
    private readonly NativeMenuRequest victoryRequest=new();
    private IHook<ScriptDelegate>? pauseInputHook,midrunMenuHook,victoryMenuHook;
    private void TestVictoryShortcut(IRNSReloaded g,CInstance* pause) {
        if(!settings.Endless || pauseInputHook==null || pause==null || voting || loopPending || carryParty!=null ||
            g.ExecuteCodeFunction("keyboard_check",[new RValue(17.0)])?.ToBool()!=true ||
            g.ExecuteCodeFunction("keyboard_check_pressed",[new RValue(35.0)])?.ToBool()!=true) return;
        int notch=CurrentShop(g);
        if(!EndlessRules.CanTestVictory(steamClient || steamHost || hostController || clientController || coopLobby.IsReady,
            g.utils.GetNumPlayers(),Number(g,"uiState")==3 && !shopOpen && !nativeChestOpen && !previewMenu,
            notch==1,notch>1 && (storeRoom || lootRoom && lootClosed || battleRoom && battleCleared),
            resume!=null || remoteRoute!=null || entering!=null || displayedPage!=null || RemovalMask(g)!=0) ||
            runInventory==null || g.ExecuteCodeFunction("instance_exists",[new RValue((double)runInventoryId)])?.ToBool()!=true ||
            Snapshot(g,runInventory,0) is not {} stock || stock.Rows[1].Length!=4) {
            JoinLog($"Ctrl+End ignored notch={notch} ui={Number(g,"uiState")} players={g.utils.GetNumPlayers()}");
            return;
        }
        // The pause button checks action 18, mode 0 in its own Step.
        // Let the game open its menu, manage the fade and supply the menu instance.
        victoryRequest.Arm(pause->ID,notch,Environment.TickCount64);
        JoinLog($"Ctrl+End armed native pause notch={notch} class={stock.Character} loop={loop}");
    }
    private RValue* CheckPauseInput(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if(stationRequest.Armed && s!=null && n==2 && stationRequest.Press(s->ID,a[0]->ToLong(-1),a[1]->ToLong(-1),Environment.TickCount64)) {
            *r=new RValue(true);return r;
        }
        if(victoryRequest.Armed && s!=null && n==2 && a!=null && a[0]!=null && a[1]!=null &&
           victoryRequest.Press(s->ID,a[0]->ToLong(-1),a[1]->ToLong(-1),Environment.TickCount64)) {
            JoinLog("Ctrl+End accepted by native pause button");
            *r=new RValue(true);
            return r;
        }
        return pauseInputHook!.OriginalFunction(s,o,r,n,a);
    }
    private RValue* MidrunMenu(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if(stationRequest.Waiting && gameRef?.TryGetTarget(out var stationGame)==true &&
            stationRequest.Consume(CurrentShop(stationGame!),Environment.TickCount64)) {
            OpenStationMenu(stationGame!,s);return r;
        }
        if(victoryRequest.Waiting && gameRef?.TryGetTarget(out var game)==true &&
           victoryRequest.Consume(CurrentShop(game!),Environment.TickCount64) &&
           !steamHost && !steamClient && !coopLobby.IsReady && game!.utils.GetNumPlayers()==1 && !voting && carryParty==null) {
            JoinLog("Ctrl+End received native menu context");
            try { OpenVote(game,s); } catch(Exception ex) { StatWarning("test victory snapshot",ex); }
            if(voting && addLoopButton) {
                testVictory=true;
                return BuildVictory(s,o,r,n,a);
            }
            JoinLog("Ctrl+End snapshot unavailable, keeping ordinary pause menu");
        }
        return midrunMenuHook!.OriginalFunction(s,o,r,n,a);
    }
    private RValue* VictoryMenu(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if(settings.Endless && gameRef?.TryGetTarget(out var game)==true)
            try { OpenVote(game!,s); } catch(Exception ex) { StatWarning("victory snapshot",ex); }
        return BuildVictory(s,o,r,n,a);
    }
    private RValue* BuildVictory(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        try { return victoryMenuHook!.OriginalFunction(s,o,r,n,a); }
        finally { addLoopButton=false; }
    }
    private void ResetEndless() {
        victoryRequest.Clear();
        addLoopButton=false; loopButtonId=-1;
        victoryParty=null;
        SetLoop(0);
        initialLevel=0;
        voting=loopPending=false;
        ballots.Clear();
    }
    private void OpenVote(IRNSReloaded g,CInstance* menu) {
        if(voting || loopPending) return;
        onlineVote=steamClient || coopLobby.RemoteClients.Count>0 || coopLobby.IsReady;
        if((onlineVote || steamHost && g.utils.GetNumPlayers()>1) && !coopLobby.IsReady) return;
        voteNotch=CurrentShop(g);
        if(voteNotch<0) return;
        loopSeed=Math.Max(1,Number(g,"mapSeed"));
        if(runInventory==null || g.ExecuteCodeFunction("instance_exists",[new RValue((double)runInventoryId)])?.ToBool()!=true) return;
        victoryDifficulty=(int)(g.ExecuteScript("scr_difficulty",menu,menu,[])?.ToLong(-1)??-1);
        var members=new List<SavedPlayer>();
        foreach(var (p,owner) in PartyIds(g)) {
            // Clients only need their own local chooser slots. The host owns
            // the complete roster and sends each remote stock on room entry.
            if(steamClient && !IsPlayerOwnedByClient(g,runInventory,Number(g,"clientOwnId"),p)) continue;
            var id=steamClient?new RabbitId(0,members.Count):owner;
            var stock=Snapshot(g,runInventory,p);
            if(stock==null || stock.Rows[1].Length!=4) { JoinLog($"endless snapshot unavailable p={p}"); return; }
            members.Add(new(id,CaptureTrinket(g,p,stock),RememberPalette(g,p,id),
                id.Steam==0?(int)PlayerField(g,"inputP2I",p):-1));
        }
        if(members.Count==0) return;
        victoryParty=members.ToArray();
        voting=addLoopButton=true;
        ballots.Clear();
        myVote=-1;
        nextBallot=Environment.TickCount64+500;
        JoinLog($"endless vote opened at {voteNotch}, next loop {loop+1}, online={onlineVote}");
    }
    private void ReceiveVote(IRNSReloaded g,ulong sender,JoinFrame frame) {
        if(!voting || !onlineVote || frame.Notch!=voteNotch || frame.Ticket!=loop+1) return;
        if(coopLobby.IsHost) {
            if(frame.Kind=="loopVote" && coopLobby.RemoteClients.ContainsKey(sender))
                ballots.TryAdd(sender,frame.Choice==1);
        } else if(frame.Kind=="loopStart" && myVote==1) {
            loopSeed=frame.LoopSeed;
            initialLevel=frame.BaseLevel;
            QueueLoop();
        }
        else if(frame.Kind=="loopEnd") voting=false;
    }
    private void QueueLoop() {
        voting=false;
        if(victoryParty==null) return;
        var members=victoryParty.Where(p=>p.Id.Steam==0 || !steamHost || ballots.GetValueOrDefault(p.Id.Steam)).ToArray();
        carryParty=new(loop+1,victoryDifficulty,members);
        loopPending=!steamClient;
        startAfter=Environment.TickCount64+650;
    }
    private void ResolveVote(IRNSReloaded g,CInstance* host) {
        if(!voting || !onlineVote || myVote<0) return;
        if(!coopLobby.IsReady || !coopLobby.IsHost) {
            if(steamHost && coopLobby.RemoteClients.Count==0 && g.utils.GetNumPlayers()==1) {
                if(myVote==1) QueueLoop(); else voting=false;
            }
            return;
        }
        if(myVote==0) {
            if(coopLobby.SendJoin(new("loopEnd",voteNotch,loop+1,Choice:0))) voting=false;
            return;
        }
        var peers=coopLobby.RemoteClients;
        if(!EndlessRules.CanStart(peers.Keys,ballots,myVote)) return;
        foreach(var peer in peers.Keys)
            if(ballots[peer] && !coopLobby.SendJoin(new("loopStart",voteNotch,loop+1,Choice:1,LoopSeed:loopSeed,BaseLevel:initialLevel),peer)) return;
        QueueLoop();
        foreach(var (peer,id) in peers.ToArray()) {
            if(ballots[peer]) continue;
            JoinLog($"endless decline, removing client {id}");
            g.ExecuteScript("scr_lobbyhost_kick_client",host,host,[new RValue((double)id)]);
        }
    }
    private void EndlessHud(IRNSReloaded g) {
        if(!voting && loop==0) return;
        if(!voting) return;
        if(myVote<0) return;
        if(steamClient && Environment.TickCount64>=nextBallot) {
            coopLobby.SendJoin(new("loopVote",voteNotch,loop+1,Choice:myVote));
            nextBallot=Environment.TickCount64+500;
        }
        DrawPreviewPanel(g,steamClient?"Endless Run     Waiting for host":$"Endless Run     Votes   {1+ballots.Count}/{1+coopLobby.RemoteClients.Count}");
    }

    private void VoteButton(IRNSReloaded g,CInstance* button) {
        if(!voting || myVote>=0 || FieldInt(g,button,"available")==0) return;
        myVote=1;
        nextBallot=0;
        Assign(g,button,"available",new RValue(false));
        JoinLog($"endless button selected loop={loop+1} online={onlineVote}");
        if(!onlineVote) QueueLoop();
    }

    private void LoopStep(IRNSReloaded g,CInstance* hall) {
        if(!loopPending || Environment.TickCount64<startAfter || carryParty==null) return;
        loopPending=false;
        // Use the game's own victory restart, which recreates the adventure
        // room and initializes a new map, inventory and player controllers.
        var action=steamHost?"scr_runmenu_victory_returnhost":"scr_runmenu_victory_restart";
        JoinLog($"endless restarting via {action} loop={carryParty.Number} players={carryParty.Members.Length} difficulty={carryParty.Difficulty}");
        g.ExecuteScript(action,hall,hall,[]);
    }

    private void RestoreLoopParty(IRNSReloaded g,CInstance* hall) {
        if(carryParty is not {} party || CurrentShop(g)!=1 || runInventory==null) return;
        SetLoop(party.Number);
        resumedDifficulty=party.Difficulty;
        loopSeed=Math.Max(1,Number(g,"mapSeed"));
        int localIndex=0;
        foreach(var (p,owner) in PartyIds(g,hall)) {
            if(steamClient && !IsPlayerOwnedByClient(g,hall,Number(g,"clientOwnId"),p)) continue;
            var id=steamClient?new RabbitId(0,localIndex++):owner;
            var saved=party.Members.FirstOrDefault(x=>x.Id==id);
            if(saved==null || CharacterOf(g,p)!=saved.Stock.Character) {
                JoinLog($"endless character mismatch p={p}"); continue;
            }
            palettes[id]=saved.Palette;
            bool restoredStock=RestoreStock(g,runInventory,p,saved.Stock);
            if(!restoredStock) QueueLoadout(id,saved.Stock);
            if(restoredStock && id.Steam!=0) {
                history.Save(id,saved.Stock);
                known.Add(id);
            }
            JoinLog($"endless restored p={p} class={saved.Stock.Character} palette={saved.Palette} loot={saved.Stock.Rows[2].Length} success={restoredStock}");
        }
        carryParty=null;
        ResetDelivery();
    }
}
