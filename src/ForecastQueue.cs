namespace RabbitSteel.ShopReroll;

// Exactly one worker drains immutable, managed inputs. GameMaker values stay on the game thread.
internal record PartyKit(string Signature,Attack[][] Members);
internal static class ForecastScaling {
    internal static Projection Scaled(this Projection result,Attack[][]? team) {
        if(result.Gains is not {} gains || team==null) return result;
        double total=0;
        for(int i=0;i<Math.Min(gains.Length,team.Length);i++)
            if(team[i].Length>0) total+=gains[i]*team[i][0].LevelFactor;
        return total==result.AllyDps?result:result with {AllyDps=total};
    }
}
internal sealed class ForecastQueue {
    // Use the effective gold tier, including a newly previewed item. Buying
    // levels does not change any other attack rule or the winning rotation.
    internal static string BuildKey(string signature,Attack[] kit) {
        if(kit.Length==0) return signature;
        long gold=kit[0].Gold;
        foreach(var item in kit) {
            if(item.Key=="it_queens_crown") signature+=$"q{(gold>=item.A?1:0)+(gold>=item.B?2:0)}";
            if(item.Key=="it_royal_staff" && item.B>0) signature+=$"r{Math.Floor(gold/item.B)}";
        }
        return signature;
    }
    readonly record struct Key(string Kit,string Party,Scenario Options,int Only);
    readonly object gate=new();
    // A Dictionary reuses the removed slot. Evicting Keys.First() repeatedly
    // discarded the previous result as soon as its comparison partner arrived.
    readonly LinkedList<Key> recency=new();
    readonly Dictionary<Key,(Projection Result,LinkedListNode<Key> Node)> complete=[];
    public int Cached { get {lock(gate) return complete.Count;} }
    readonly Queue<(Key Key,Attack[] Kit,Attack[][]? Allies)> pending=[];
    readonly HashSet<Key> active=[];
    bool running;
    public int Busy { get { lock(gate) return active.Count; } }
    Exception? error;
    public Projection? Get(string signature,Attack[] kit,Scenario options,int only=-1,PartyKit? party=null) {
        if(!options.Allies && !options.Outgoing) party=null;
        var key=new Key(BuildKey(signature,kit),party?.Signature??"",options,only);
        lock(gate) {
            if(error!=null) { var e=error;error=null;throw new InvalidOperationException("DPS worker failed",e); }
            if(complete.TryGetValue(key,out var hit)) {
                if(recency.Last!=hit.Node) {recency.Remove(hit.Node); recency.AddLast(hit.Node);}
                return hit.Result.Scaled(party?.Members);
            }
            if(active.Contains(key) || pending.Count>=16) return null;
            active.Add(key);
            pending.Enqueue((key,kit,party?.Members));
            if(!running) {running=true; _=Task.Run(Drain);}
            return null;
        }
    }
    public void ClearPending() {
        lock(gate) while(pending.TryDequeue(out var job)) active.Remove(job.Key);
    }
    void Drain() {
        while(true) {
            (Key Key,Attack[] Kit,Attack[][]? Allies) job;
            lock(gate) if(!pending.TryDequeue(out job)) {running=false;return;}
            try {
                var answer=KitDps.Estimate(job.Kit,job.Key.Only,job.Key.Options,allies:job.Allies);
                lock(gate) {
                    if(complete.Count>=512) {
                        complete.Remove(recency.First!.Value);
                        recency.RemoveFirst();
                    }
                    complete[job.Key]=(answer,recency.AddLast(job.Key));
                }
            } catch(Exception e) {lock(gate) error=e;}
            finally {lock(gate) active.Remove(job.Key);}
        }
    }
}
