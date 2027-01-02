using RabbitSteel.ShopReroll;
static class GemChecks {
    public static void Run(Attack[][] classes,Dictionary<string,string> map) {
        KitDps.AuditChecks(map);
        var kit=classes.Single(c=>c[0].Key=="mv_druid_0");
        Attack Gem(Attack a)=>a with {Description=map[a.Key]};
        var ruby=Gem(new("mv_druid_1_ruby",900,1500,A:1,B:8000));
        var emerald=Gem(new("mv_druid_0_emerald",120,1500,B:2));
        var ward=Gem(new("mv_druid_3_ruby",0,0,A:3,B:8000));
        void Check(Attack gem,int seconds,double total) {
            var d=KitDps.Estimate(KitDps.Equip(kit,gem,false),gem.Slot,new Scenario(1,true,seconds)).Dps;
            Console.WriteLine($"{gem.Key} {seconds}s {d:F2} DPS");
            if(Math.Abs(d*seconds-total*1.225)>.01) throw new Exception($"unexpected {gem.Key} total {d*seconds}");
        }
        Check(ruby,7,0); Check(ruby,8,900); Check(ruby,15,900); Check(ruby,30,2700);
        Check(emerald,30,4800); Check(ward,29,1080);
        var withBall=KitDps.Equip(kit,ruby,false);
        var ballTimes=new List<double>();
        KitDps.SampleCasts(withBall,0,0,60000,(i,t)=>{if(i==1)ballTimes.Add(t);});
        if(ballTimes.Count<2 || ballTimes.Zip(ballTimes.Skip(1)).Any(x=>x.Second-x.First<8000) || ballTimes.Last()>52000)
            throw new Exception("Ruby spacing in full rotation");
        var forecast=new Scenario(1,true,30);
        double Full(Attack[] a)=>KitDps.Estimate(a,-1,forecast).Dps;
        foreach(var item in new[]{ruby,ward,emerald}) {
            var gain=Full(KitDps.Equip(kit,item,false))-Full(kit);
            Console.WriteLine($"Druid rotation {item.Key} delta {gain:F1}");
            if(gain<=0 || gain>120) throw new Exception("Druid gem rotation");
        }
        var hammer=classes.Single(c=>c[0].Key=="mv_hammer_0");
        var stone=Gem(new("it_giant_stone_club",0,0,A:.7,B:600,Stats:[0,0,.7,0,0,0,0,0]));
        var spear=Gem(new("it_volcano_spear",0,0,Duration:3000));
        var wheel=Gem(hammer[3] with {Key="mv_hammer_3_ruby",A=4,Hits=4});
        var emeraldSmash=Gem(hammer[0] with {Key="mv_hammer_0_emerald",Damage=240,Gcd=2000});
        var chargedSwing=Gem(hammer[1] with {Key="mv_hammer_1_garnet",Damage=130,A=5});
        var sapphireSmash=Gem(hammer[2] with {Key="mv_hammer_2_sapphire",Hits=3,A=3});
        var banked=Gem(hammer[2] with {Key="mv_hammer_2_ruby",A=1,Hits=1,Gcd=1800});
        Attack[] logged=[..hammer,stone,spear];
        double damage=Full(logged);
        foreach(var gem in new[]{emeraldSmash,chargedSwing,sapphireSmash,wheel,banked})
            Console.WriteLine($"Hammer club + spear {gem.Key} delta {Full(KitDps.Equip(logged,gem,false))-damage:F1}");
        double Wheel(Attack[] current)=>KitDps.Estimate(KitDps.Equip(current,wheel,false),3,forecast).Dps;
        if(Math.Abs(Wheel([..hammer,stone])/Wheel(hammer)-1.7)>.001 ||
            Math.Abs(Wheel([..hammer,stone,spear])-Wheel([..hammer,stone]))>.001)
            throw new Exception("Hammer copies Primary strength but not its burn");
        var specialOnly=new Attack("it_test_special",0,0,Stats:[0,0,0,0,.75,0,0,0]);
        var circlet=Gem(new("it_ruby_circlet",0,0,A:.4));
        foreach(var move in new[]{hammer[2],sapphireSmash,banked}) {
            var build=KitDps.Equip(hammer,move,false);
            if(Math.Abs(Full([..build,specialOnly,circlet])-Full(build))>.001)
                throw new Exception("Hammer copied hits gained Special-only damage "+move.Key);
        }
        var opal=Gem(hammer[2] with {Key="mv_hammer_2_opal",B=4});
        var timer=new Attack("it_test",500,0,20000,Description:"Every [CD], deal [STR] damage.");
        if(Full([..KitDps.Equip(hammer,opal,false),timer])<=Full([..hammer,timer]))
            throw new Exception("Hammer Opal failed to reset cooldown loot");
        var blade=Gem(new("it_reddragon_blade",0,0,Duration:3000));
        double D(params Attack[] items)=>KitDps.Estimate([..kit,..items],1,new Scenario(1,true,30)).Dps;
        Console.WriteLine($"Burn secondary {D()} -> {D(blade)} -> {D(blade,blade)}");
        if(D(blade)<=D() || D(blade)!=D(blade,blade)) throw new Exception("Reddragon duplicate burn");
        // Optional offline sweep of exported numeric overrides, never call game code.
        if(Environment.GetEnvironmentVariable("RABBIT_GEMS") is {} path) {
            var names=new HashSet<string>();
            List<(Attack gem,double delta)> gems=[];
            foreach(var line in File.ReadLines(path)) {
                var parts=line.Split(' ',2);
                var name=parts[0];
                if(!names.Add(name)) throw new Exception("duplicate gem "+name);
                var row=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,Dictionary<string,double>>>(parts[1])!;
                double Get(string table,int k,double d)=>row.TryGetValue(table,out var dict)?dict.GetValueOrDefault(k.ToString(),d):d;
                double H(int k,double d=0)=>Get("hitbox",k,d);
                double C(int k,double d=0)=>Get("cdinfo",k,d);
                var c=classes.Single(x=>name.StartsWith(x[0].Key[..^1]));
                var a=c.Single(x=>name.StartsWith(x.Key));
                var gem=Gem(new(name,H(4,a.Damage),C(2,a.Gcd),C(1,a.Cd),Math.Max(1,(int)H(5,a.Hits)),H(11,a.Luck),H(17,a.A),H(18,a.B),H(9,a.Duration),Math.Max(1,(int)C(6,a.Stock)),
                    Stats:Enumerable.Range(0,25).Select(k=>Get("stat",k,0)).ToArray(),C:H(19),ChargeType:(int)H(10,a.ChargeType),Status:H(8,a.Status),CdType:(int)C(0,a.CdType),HiddenMs:C(3),D:H(20)));
                var next=KitDps.Equip(c,gem,false);
                var s=new Scenario(1,true,60);
                double delta=KitDps.Estimate(next,-1,s).Dps-KitDps.Estimate(c,-1,s).Dps;
                if(!double.IsFinite(delta)) throw new Exception(name);
                gems.Add((gem,delta));
                Console.WriteLine($"AUDIT {name} {Math.Round(delta)}");
            }
            if(names.Count!=classes.Length*20) throw new Exception("incomplete gem audit");
            if(Environment.GetEnvironmentVariable("RABBIT_AUDIT") is {} report)
                KitDps.WriteAudit(report,Environment.GetEnvironmentVariable("RABBIT_DATA")!,map,classes,gems);
        }
    }
}
