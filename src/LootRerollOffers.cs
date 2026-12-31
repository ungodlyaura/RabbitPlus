namespace RabbitSteel.ShopReroll;

internal static class LootRerollOffers {
    internal const int MaxItems=10;
    // Layout bounds come from the game's five-item preset. Its two rows
    // are staggered and the slot order is not a column index.
    internal static (double X,double Y) GridPoint(int count,int index,double centerX,double centerY) {
        const double pitch=374;
        const double gap=304;
        if(index==count) return (centerX+390,centerY-470);
        int columns=(count+1)/2;
        bool lower=index>=columns;
        int cells=lower?count-columns:columns;
        return (centerX+(index%columns-(cells-1)*.5)*pitch,centerY-10+(lower?.5:-.5)*gap);
    }
    internal static int OpeningCount(int requested,int available) =>
        requested is >=1 and <=5 && available>=requested*2 ? requested*2 : 0;

    internal static long[] CompleteChest(long[] native,IEnumerable<long> pool,int scene) {
        if(native.Length is <1 or >=5) return native;
        var candidates=pool.Where(id=>id>=0).Except(native).Order().ToArray();
        int seed=scene;
        foreach(long id in native) seed=unchecked(seed*31+(int)id);
        new Random(seed).Shuffle(candidates);
        return [..native,..candidates.Take(5-native.Length)];
    }
    internal static int Voters(IEnumerable<long> selections,int marker) {
        int mask=0, player=0;
        foreach(long slot in selections.Take(PartyLayout.MaxSlots)) {
            if(marker>0 && slot==marker) mask|=1<<player;
            player++;
        }
        return mask;
    }
    internal static bool IsLoot(string key) => key.StartsWith("it_",StringComparison.Ordinal) &&
        key.Length>3 && key!="it_unknown";
    internal static long[] Draw(IEnumerable<long> pool,int count,Random random) {
        var choices=pool.Where(id=>id>=0).Distinct().ToArray();
        random.Shuffle(choices);
        return choices.Take(count).ToArray();
    }
    // The native first page is replicated by the host. Both peers can recover
    // the same alternate if the separate offer message misses the open event.
    internal static long[] Alternate(long[] first,IEnumerable<long> pool,int scene,int loop) {
        if(loop>0) return [];
        int seed=unchecked(scene*7919+loop*104729);
        foreach(long id in first) seed=unchecked(seed*31+(int)id);
        TryCreate(first,pool.Order(),new Random(seed),out var alternate);
        return alternate;
    }
    public static bool TryCreate(IReadOnlyList<long> original, IEnumerable<long> pool, Random random,
        out long[] replacement) {
        replacement = [];
        if (original.Count == 0 || original.Any(item => item < 0)) return false;

        var shown = original.ToHashSet();
        var candidates = pool.Where(item => item >= 0).Distinct().ToArray();
        var unseen = candidates.Where(item => !shown.Contains(item)).ToArray();
        var previouslyShown = candidates.Where(shown.Contains).Concat(original).Distinct().ToArray();
        random.Shuffle(unseen);
        random.Shuffle(previouslyShown);
        var choices = unseen.Concat(previouslyShown).ToArray();
        replacement = Enumerable.Range(0, original.Count).Select(i => choices[i % choices.Length]).ToArray();
        return true;
    }
}

// A native chest may prepare more squares than it ultimately displays.
// Inventory close/reset callbacks must not consume an unspent offer.
internal sealed class SoloChestOffers(int room, long[] original, long[] alternate) {
    public bool Spent { get; private set; }
    public bool Available(int scene) => !Spent && room==scene && alternate.Length>0;
    public void Spend() => Spent=true;
    public long Placeholder => original[0];
    public long[] Layout(int scene,int requested,int capacity) {
        if(!Available(scene) || requested<=0 || capacity<=0) return [];
        int n=Math.Min(Math.Min(requested,capacity),Math.Min(original.Length,alternate.Length));
        return alternate[..n];
    }
    public long[] Original(int count) => original[..count];
}
