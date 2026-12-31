namespace RabbitSteel.ShopReroll;

internal readonly record struct Scenario(int Targets,bool Defensive,int Seconds=120,bool Allies=false,bool Outgoing=false) {
    public int Milliseconds=>Math.Clamp(Seconds,5,300)*1000;
    public static readonly Scenario Standard=new(1,true);
}
internal record Projection(double Dps,double FixedDps,double AdaptiveDps,string[] Pattern,double AllyDps=0) { internal double[]? Gains {get; init;} }
internal sealed class Rotation {
    readonly int[] casts=new int[4],waiting=new int[4],paired=new int[4],charged=new int[4];
    readonly int[,] after=new int[4,4];
    readonly List<int> fillers=[];
    readonly bool[] seen=new bool[4];
    int last=-1;
    public void Begin() { last=-1; Array.Clear(seen); }
    public void Add(int slot,bool charge,double wait) {
        casts[slot]++;
        if(seen[slot] && wait>150) waiting[slot]++;
        seen[slot]=true;
        if(last>=0) after[last,slot]++;
        if(charge) charged[slot]++;
        if(slot<2) fillers.Add(slot);
        if(slot==3 && last==1) paired[3]++;
        last=slot;
    }
    public string[] Summarize(Attack[] kit,bool defensive) {
        List<string> lines=[];
        bool gun=kit[0].Key.StartsWith("mv_gunner_");
        int buttons=defensive?4:3;
        if(!gun && Enumerable.Range(0,buttons).All(i=>casts[i]>1 && waiting[i]==0 && kit[i].Cd>0))
            return [defensive?"Use all four skills as they become ready.":"Use all three attacks as they become ready."];
        if(gun && casts[1]>0) lines.Add("Fire Primary until empty, then reload.");
        if(gun && casts[3]>0 && paired[3]>=casts[3]*.75)
            lines.Add("Use Defensive after reloading when ready.");
        if(kit.Any(x=>x.Key=="it_vorpal_dao") && after[1,1]>=2 && after[1,1]*5>=casts[1])
            lines.Add("Repeat Secondary during Flow-Dex.");
        if(kit[1].Key=="mv_wizard_1" && casts[1]>0 && casts[2]>0 && casts[1]<=casts[2]*1.08 && charged[2]>=.9*casts[2])
            lines.Add("Charge Special once. Fill with Primary.");
        else if(!gun && fillers.Count>0) {
            string? cycle=null;
            for(int n=1;n<=5 && n*4<=fillers.Count;n++) {
                int matches=0;
                for(int j=n;j<fillers.Count;j++) if(fillers[j]==fillers[j-n]) matches++;
                if(matches<(fillers.Count-n)*.91) continue;
                var seq=fillers.Take(n).ToArray();
                if(n==1) cycle="Use "+Names[seq[0]]+" as filler.";
                else {
                    var orders=Enumerable.Range(0,n).Select(i=>string.Concat(seq.Skip(i).Concat(seq.Take(i))));
                    var order=orders.OrderBy(x=>x).First();
                    cycle="Repeat "+string.Join(" / ",order.Select(c=>c=='0'?"Primary":"Secondary"))+".";
                }
                break;
            }
            if(cycle!=null) lines.Add(cycle);
            else if(waiting[0]+waiting[1]==0 && kit[0].Cd>0 && kit[1].Cd>0)
                lines.Add("Use Primary and Secondary when ready.");
            else if(casts[0]>2 && charged[0]>.8*casts[0]) lines.Add("Favor charged Primary.");
            else if(casts[1]>2 && charged[1]>.8*casts[1]) lines.Add("Favor charged Secondary.");
            else lines.Add("Mix Primary and Secondary as available.");
        }
        for(int i=2;i<(defensive?4:3);i++) {
            if(casts[i]==0 || i==3 && gun && paired[3]>=casts[3]*.75) continue;
            if(i==3 && kit[3].Key=="mv_wizard_3") {
                lines.Add("Refresh Astra when its field expires.");
                continue;
            }
            int next=Enumerable.Range(0,4).MaxBy(j=>after[i,j]);
            if(casts[i]>=4 && next!=i && after[i,next]>.88*casts[i] && casts[next]<=casts[i]*1.6)
                lines.Add($"{Names[i]} into {Names[next]}.");
            else if(waiting[i]<casts[i]*.18) lines.Add(Names[i]+" when ready.");
            else {
                int before=Enumerable.Range(0,4).MaxBy(j=>after[j,i]);
                lines.Add(after[before,i]>.75*casts[i] && before!=i
                    ? $"Use {Names[i]} after {Names[before]}."
                    : $"Weave in {Names[i]} between attacks.");
            }
        }
        var skip=Enumerable.Range(0,defensive?4:3).Where(i=>casts[i]==0).Select(i=>Names[i]);
        if(skip.Any()) lines.Add("Skip "+string.Join(" and ",skip)+".");
        return lines.Distinct().Take(4).ToArray();
    }
    static readonly string[] Names=["Primary","Secondary","Special","Defensive"];
}
