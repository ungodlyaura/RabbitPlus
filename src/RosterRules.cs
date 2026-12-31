namespace RabbitSteel.ShopReroll;

internal static class RosterRules {
    // Native slots compact on disconnect. A class match cannot identify two
    // players using the same rabbit. Compare the ordered network owners too.
    internal static bool Matches(int[]? expected,int[]? actual,int player,PartyLayout? layout=null) =>
        expected is {Length:>0} && expected.Length<=(layout??PartyLayout.Current).Slots && player>=0 && player<expected.Length &&
        expected.All(x=>x is >=0 and <=255) && actual!=null && expected.SequenceEqual(actual);

    internal static int[] MissingCopies(long[] wanted,long[] held) {
        var available=held.ToList();
        var missing=new List<int>();
        for(int i=0;i<wanted.Length;i++)
            if(!available.Remove(wanted[i])) missing.Add(i);
        return missing.ToArray();
    }

    internal static int[] Extras(long[] slots,long[] saved) {
        var keep=saved.ToList();
        var extras=new List<int>();
        for(int i=0;i<slots.Length;i++)
            if(slots[i]>=0 && !keep.Remove(slots[i])) extras.Add(i);
        extras.Reverse();
        return extras.ToArray();
    }

    internal static bool NeedsRepair(int local,int host,int localScene,int hostScene,int removing,long stableMs,PartyLayout? layout=null) =>
        local>=1 && local<host && host<=(layout??PartyLayout.Current).Slots && localScene==hostScene && removing==0 && stableMs>=650;
}
