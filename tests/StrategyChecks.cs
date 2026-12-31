using RabbitSteel.ShopReroll;
using System.Diagnostics;

static class StrategyChecks {
    public static void Run(Attack[][] classes,Dictionary<string,string> descriptions) {
        Attack Loot(string k,double strength=0,double cd=0,double a=0,double b=0,double c=0,double luck=0,double[]? stats=null)
            =>new("it_"+k,strength,0,cd,A:a,B:b,C:c,Luck:luck,Stats:stats,Description:descriptions["it_"+k]);
        Attack[] pool=[
            Loot("blackhole_charm",200,a:10000,b:10000,c:5),Loot("necronomicon",cd:8000),
            Loot("darkglass_spear",a:30,b:500),Loot("nova_crown",cd:8000,a:30000),
            Loot("lullaby_harp",cd:10000),Loot("divine_mirror",500,a:10),
            Loot("throwing_dagger",120,5000),Loot("obsidian_rod",a:10,b:1000),
            Loot("strongmans_bar",200),Loot("spinning_chakram",80,a:3,b:2),
            Loot("ribboned_staff",350),Loot("pajama_hat",a:2000),Loot("lion_charm",180),
            Loot("giant_stone_club",a:.7,b:600,stats:[0,0,.7,0,0,0,0,0]),
            Loot("altair_dagger",80,luck:.7),Loot("gemini_necklace",luck:.3),
            Loot("gladiator_helmet",a:.2),Loot("haste_boots",a:1100),
            Loot("stonebreaker_staff",a:2000,b:.4,stats:[0,0,0,0,.4,0,0,0]),
            Loot("timespace_dagger",a:10,b:500)];
        if(typeof(Settings).GetProperty("Preview")!=null) throw new Exception("Preview exposed in installer");
        var rng=new Random(713);
        var times=new List<double>();
        double gain=0,largest=0;
        string example="";
        int wins=0,ties=0,losses=0;
        var gaps=new List<double>();
        using var process=Process.GetCurrentProcess();
        var startCpu=process.TotalProcessorTime;
        var bytes=GC.GetAllocatedBytesForCurrentThread();
        var gc=GC.CollectionCount(0);
        var elapsed=Stopwatch.StartNew();
        foreach(var kit in classes) for(int j=0;j<10;j++) {
            var loot=pool.OrderBy(_=>rng.Next()).Take(rng.Next(3,7)).ToArray();
            var watch=Stopwatch.StartNew();
            var result=KitDps.Estimate([..kit,..loot]);
            times.Add(watch.Elapsed.TotalMilliseconds);
            if(!double.IsFinite(result.Dps) || result.Dps<result.FixedDps || result.Pattern.Length>4)
                throw new Exception("strategy regression");
            double diff=result.AdaptiveDps-result.FixedDps;
            if(diff<-.01) gaps.Add(-diff);
            if(diff<-.01) Console.WriteLine($"LOSS {-diff:F2} {kit[0].Key} {string.Join(',',loot.Select(x=>x.Key))} {string.Join(' ',result.Pattern)}");
            if(diff>.01) wins++; else if(diff<-.01) losses++; else ties++;
            gain+=result.Dps/result.FixedDps-1;
            if(diff>largest) {
                largest=diff;
                example=$"{kit[0].Key} {string.Join(',',loot.Select(x=>x.Key))} {result.FixedDps:F1} -> {result.Dps:F1} {string.Join(' ',result.Pattern)}";
            }
        }
        double cpuMs=(process.TotalProcessorTime-startCpu).TotalMilliseconds;
        Console.WriteLine($"Search batch {elapsed.Elapsed.TotalMilliseconds:F0}ms wall, {cpuMs:F0}ms process CPU, {cpuMs/times.Count:F2}ms CPU per kit, {(GC.GetAllocatedBytesForCurrentThread()-bytes)/times.Count/1024} KiB allocated per kit, {GC.CollectionCount(0)-gc} gen0 collections");
        times.Sort();
        gaps.Sort();
        if(gaps.Count!=0) Console.WriteLine($"Median loss {gaps[gaps.Count/2]:F2}, worst {gaps.Last():F2}, below one {gaps.Count(x=>x<1)}");
        Console.WriteLine($"Adaptive wins/ties/losses {wins}/{ties}/{losses} combined gain {gain/times.Count:P2} worker median {times[times.Count/2]:F2} p95 {times[(int)(times.Count*.95)]:F2} max {times.Last():F2} ms");
        Console.WriteLine(example);
        var gun=classes.First(c=>c[0].Key=="mv_gunner_0");
        var gunPlan=KitDps.Estimate(gun);
        Console.WriteLine("Grenadier: "+string.Join(' ',gunPlan.Pattern));
        var noDef=KitDps.Estimate(gun,scenario:new(1,false));
        if(!gunPlan.Pattern.Any(x=>x.Contains("after reloading"))) throw new Exception("reload guidance missing");
        if(noDef.Dps>=gunPlan.Dps || noDef.Pattern.Any(line=>line.Contains("Defensive"))) throw new Exception("defensive setting");
        var queue=new ForecastQueue();
        var dancer=classes.First(c=>c[0].Key=="mv_dancer_0");
        var single=KitDps.Estimate(dancer,0);
        var multi=KitDps.Estimate(dancer,0,new(3,true));
        if(Math.Abs(single.Dps*3-multi.Dps)>.01) throw new Exception("area scaling");
        if(KitDps.Estimate(gun,0,new(3,true)).Dps!=KitDps.Estimate(gun,0).Dps) throw new Exception("single target scaling");
        if(queue.Get("a",dancer,new(1,true))!=null) throw new Exception("synchronous calculation");
        var requests=Stopwatch.StartNew();
        for(int i=0;i<10000;i++) queue.Get("a",dancer,new(1,true));
        Console.WriteLine($"10k queue/cache requests {requests.Elapsed.TotalMilliseconds:F2} ms");
        if(!SpinWait.SpinUntil(()=>queue.Get("a",dancer,new(1,true))!=null,5000)) throw new Exception("worker timeout");
        if(queue.Get("a",dancer,new(2,true))!=null || queue.Get("a",dancer,new(1,false))!=null) throw new Exception("stale options");
        queue.ClearPending();
    }
}
