namespace RabbitSteel.ShopReroll;

// A client can own more than one local rabbit. Native player and client indices
// can both change when the host removes a disconnected player.
internal readonly record struct RabbitId(ulong Steam, int Local);
internal sealed record PlayerSnapshot(long[][] Rows, long Gold, long Character, long Trinket, long Ring, long Level=-1,long Hp=-1,long[][]? Ranks=null,int TrinketTriggers=0);
public enum RewardMode { Choose, Random }
internal sealed record RewardPage(int Chest, bool Alternate, long[] Items, bool CanReroll);

internal sealed class RunHistory {
    private sealed class Chest(long[] first, long[] alternate) {
        public long[] First { get; } = first.Distinct().ToArray();
        public long[] Alternate { get; } = alternate.Distinct().ToArray();
        public HashSet<long> Taken { get; } = [];
        public HashSet<RabbitId> Participants { get; } = [];
    }

    private readonly SortedDictionary<int, Chest> chests = new();
    private readonly Dictionary<RabbitId, PlayerSnapshot> players = new();
    private readonly Dictionary<RabbitId,long> characters = new();
    public long Character(RabbitId id) => characters.GetValueOrDefault(id,-1);
    public void Remember(RabbitId id,long character,bool beforeRun=false) {
        if (character>=0 && (beforeRun || !characters.ContainsKey(id))) characters[id]=character;
    }
    private readonly HashSet<(RabbitId, int)> rerolled = [];
    private readonly Queue<(RabbitId Id, RewardMode Mode)> waiting = new();
    private readonly HashSet<RabbitId> queued = [];
    private bool afterBattle;

    public void Record(int notch, long[] first, long[] alternate, IEnumerable<RabbitId> present) {
        if (notch < 0 || first.Length == 0) return;
        if (!chests.TryGetValue(notch, out var chest))
            chests.Add(notch, chest = new Chest(first, alternate));
        chest.Participants.UnionWith(present);
    }

    private int? firstOpened;
    internal bool IsOpeningChest(int scene) => scene>=0 && (firstOpened==null || firstOpened==scene);
    internal void OpenChest(int scene) {
        if(scene>=0) firstOpened??=scene;
    }

    internal void AlignUnclaimed(int notch,long[] first,long[] alternate) {
        if(chests.TryGetValue(notch,out var chest) && chest.Taken.Count==0 && chest.Participants.Count==0)
            chests[notch]=new Chest(first,alternate);
    }

    public void Participate(int notch,RabbitId id) {
        if (chests.TryGetValue(notch,out var chest)) chest.Participants.Add(id);
    }

    public void Award(int notch, long item) {
        if (chests.TryGetValue(notch, out var chest) &&
            (chest.First.Contains(item) || chest.Alternate.Contains(item))) chest.Taken.Add(item);
    }

    public string Summary() => $"{players.Count} guest snapshots, {chests.Count} chests, " +
        $"{chests.Values.Sum(c => c.Taken.Count)} claimed items.";

    public void Save(RabbitId id, PlayerSnapshot snapshot) {
        Remember(id,snapshot.Character);
        if (Character(id)>=0 && snapshot.Character!=Character(id)) return;
        players[id]=snapshot;
    }
    public void SetPostBattle(bool open) => afterBattle = open;

    public bool Request(RabbitId id, RewardMode mode) {
        if (id.Steam == 0 || id.Local is < 0 or > 3 || !queued.Add(id)) return false;
        waiting.Enqueue((id, mode));
        return true;
    }

    // One active picker at a time. Commit only after the native inventory
    // accepted the grant, so a failed spawn or disconnect can resume safely.
    public RabbitId? Active => afterBattle && waiting.TryPeek(out var next) ? next.Id : null;
    public PlayerSnapshot? Restore(RabbitId id) =>
        Active == id ? players.GetValueOrDefault(id) : null;

    public RewardPage? Page(RabbitId id) {
        if (Active != id) return null;
        foreach (var (notch, chest) in chests) {
            if (chest.Participants.Contains(id)) continue;
            var first = chest.First.Except(chest.Taken).ToArray();
            var second = chest.Alternate.Except(chest.Taken).ToArray();
            if (first.Length + second.Length == 0) continue;
            if (waiting.Peek().Mode == RewardMode.Random)
                return new(notch, false, first.Union(second).ToArray(), false);
            if (first.Length == 0 || rerolled.Contains((id, notch))) {
                if (second.Length != 0) return new(notch, true, second, false);
                if (rerolled.Contains((id, notch))) continue;
            }
            return new(notch, false, first, second.Length > 0);
        }
        return null;
    }

    public bool Reroll(RabbitId id, int notch) =>
        Page(id) is { CanReroll: true } page && page.Chest == notch && rerolled.Add((id, notch));

    public bool Pick(RabbitId id, int notch, bool alternate, long item, Func<long, PlayerSnapshot?> grant) {
        if (Page(id) is not { } page || waiting.Peek().Mode != RewardMode.Choose ||
            page.Chest != notch || page.Alternate != alternate || !page.Items.Contains(item)) return false;
        return Commit(id, page, item, grant);
    }

    public bool RandomRewards(RabbitId id, Random rng, Func<long, PlayerSnapshot?> grant, int remaining=int.MaxValue) {
        if (Active != id || waiting.Peek().Mode != RewardMode.Random) return false;
        while (remaining-- > 0 && Page(id) is { } page)
            if (!Commit(id, page, page.Items[rng.Next(page.Items.Length)], grant)) return false;
        return true;
    }

    private bool Commit(RabbitId id, RewardPage page, long item, Func<long, PlayerSnapshot?> grant) {
        if (grant(item) is not { } inventory) return false;
        Save(id, inventory);
        var chest = chests[page.Chest];
        chest.Participants.Add(id);
        chest.Taken.Add(item);
        return true;
    }

    public bool Finish(RabbitId id) {
        if (Active != id || Page(id) != null) return false;
        Cancel(id);
        return true;
    }

    public void Cancel(RabbitId id) {
        if (!queued.Remove(id)) return;
        for (var n = waiting.Count; n > 0; n--) {
            var next = waiting.Dequeue();
            if (next.Id != id) waiting.Enqueue(next);
        }
    }

    internal SavedHistory Export(Dictionary<RabbitId,long> palettes) => new(
        characters.Select(x=>new SavedGuest(x.Key,x.Value,players.GetValueOrDefault(x.Key),palettes.GetValueOrDefault(x.Key))).ToArray(),
        chests.Select(x=>new SavedChest(x.Key,x.Value.First,x.Value.Alternate,x.Value.Taken.ToArray(),x.Value.Participants.ToArray())).ToArray(),
        rerolled.Select(x=>new SavedRoll(x.Item1,x.Item2)).ToArray());

    internal static RunHistory Import(SavedHistory state,Func<long,bool>? endlessItem=null) {
        var run=new RunHistory();
        foreach(var guest in state.Guests) {
            run.Remember(guest.Id,guest.Character);
            if (guest.Stock!=null) run.Save(guest.Id,guest.Stock);
        }
        foreach(var chest in state.Chests) {
            // Old Endless saves may contain skill IDs and a second page.
            var first=endlessItem==null?chest.First:chest.First.Where(endlessItem).ToArray();
            run.OpenChest(chest.Notch);
            run.Record(chest.Notch,first,endlessItem==null?chest.Alternate:[],chest.Participants);
            foreach(var item in chest.Taken) run.Award(chest.Notch,item);
        }
        if(endlessItem==null) foreach(var roll in state.Rolls) run.rerolled.Add((roll.Id,roll.Notch));
        return run;
    }
}
