using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private int scoreRoom=-1;
    private long roundStart;
    private double roundSeconds;
    private Dictionary<int,RabbitId> scoringParty=[];
    private readonly Dictionary<RabbitId,Contribution> totals=[];
    private Contribution[]? hostResults;
    private readonly HashSet<int> receivedRows=[];
    private readonly Dictionary<int,Contribution[]> earlyScores=[];
    private Contribution CurrentScore(int p)=>hostResults?[p]??round.Score(p,roundSeconds);
    private Contribution RunScore(int p)=>hostResults?[round.Width+p]??
        (totals.GetValueOrDefault(scoringParty.GetValueOrDefault(p,new RabbitId(0,p)))+CurrentScore(p));
    private SavedScore[] ExportScores() {
        var all=new Dictionary<RabbitId,Contribution>(totals);
        if (scoreRoom>=0 && !tracking)
            foreach(var (p,id) in scoringParty) all[id]=RunScore(p);
        return all.Select(x=>new SavedScore(x.Key,x.Value)).ToArray();
    }
    private void ResetStats() {
        totals.Clear(); scoringParty.Clear(); receivedRows.Clear(); earlyScores.Clear(); recentActions.Clear();
        scoreRoom=-1; tracking=false; hostResults=null; round=new(); roundSeconds=0;
        EndReports();
    }
    private void StartStats(IRNSReloaded g,CInstance* s) {
        int notch=CurrentShop(g);
        if (scoreRoom==notch && tracking) return;
        if (scoreRoom>=0 && !tracking) {
            foreach(var (p,id) in scoringParty) totals[id]=RunScore(p);
        }
        scoringParty=PartyIds(g,s);
        round=new(g.utils.GetNumPlayers()); supportSamples=0; hostResults=null; receivedRows.Clear(); earlyScores.Clear(); recentActions.Clear();
        scoreLabels.Clear(); EndReports(); scoreRoom=notch; roundStart=Tick(g); roundSeconds=0; tracking=true;
        hitsSinceSample=0; nextDamageSample=0;
        ResetAudit();
        JoinLog($"support round start scene={notch} players={scoringParty.Count}");
    }
    private void FinishStats(IRNSReloaded g) {
        if (!tracking) return;
        tracking=false;
        // A client may finish first. Its completed row must not receive the
        // last few host hits again while the host is still processing combat.
        foreach(var (player,row) in earlyScores) round.Rows[player]=row;
        earlyScores.Clear();
        double seconds=(Tick(g)-roundStart)/1000.0;
        var elapsed=Number(g,"elapsedTime")/1000.0;
        roundSeconds=elapsed>0 && Math.Abs(elapsed-seconds)<5?elapsed:Math.Max(.001,seconds);
        for(int p=0;p<round.Width;p++) {
            var damage=Cell(g.FindGlobalValue("playerDamage"),p);
            if (damage!=null && damage->ToDouble()>0)
                round.Rows[p][p]=round.Rows[p][p] with {Damage=damage->ToDouble()};
            var value=round.Score(p,roundSeconds);
            if (!scoringParty.ContainsKey(p)) continue;
            JoinLog($"support p={p} damage={value.Damage:0} assist={value.AssistText} gcdEstimate={value.Gcd:0.00}s cooldown={value.Reduced:0.00}s saves={value.Saves} time={roundSeconds:0.0}s");
            AuditResult(g,p,value.Dps);
            if (coopLobby.IsReady && clientController && runInventory!=null &&
                IsPlayerOwnedByClient(g,runInventory,Number(g,"clientOwnId"),p))
                coopLobby.SendJoin(new("supportRow",scoreRoom,Player:p,Scores:round.Rows[p]));
        }
        PublishStats();
    }
    private void PublishStats() {
        if (hostController && coopLobby.IsReady && !tracking && scoreRoom>=0)
            coopLobby.SendJoin(new("supportTotals",scoreRoom,Scores:
                [..Enumerable.Range(0,round.Width).Select(CurrentScore),..Enumerable.Range(0,round.Width).Select(RunScore)]));
    }
    private void ReceiveStats(IRNSReloaded g,ulong peer,JoinFrame f) {
        if (!settings.Support || f.Notch!=scoreRoom || f.Scores==null ||
            f.Scores.Length!=round.Width*(f.Kind=="supportTotals"?2:1)) return;
        if (clientController && f.Kind=="supportTotals") {
            hostResults=f.Scores;
            return;
        }
        if (!hostController || f.Kind!="supportRow" || runInventory==null ||
            !IsPlayerOwnedByClient(g,runInventory,coopLobby.ClientId(peer),f.Player) ||
            !receivedRows.Add(f.Player)) return;
        if(tracking) earlyScores[f.Player]=f.Scores;
        else round.Rows[f.Player]=f.Scores;
        JoinLog($"support received local observations for player={f.Player}");
        PublishStats();
    }
}
