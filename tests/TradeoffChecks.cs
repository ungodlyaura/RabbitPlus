using RabbitSteel.ShopReroll;

static class TradeoffChecks {
    public static void Run(Attack[][] classes,Dictionary<string,string> map) {
        static void Check(bool ok,string message) {
            if(!ok) throw new Exception("DPS tradeoff: "+message);
        }
        Attack Loot(string key,double a=0,double b=0,double cd=0,double[]? stats=null) =>
            new(key,0,0,cd,A:a,B:b,Description:map[key],Stats:stats);
        Attack[] kit=[new("mv_test_0",100,1200,1000),new("mv_test_1",100,1200,1500),
            new("mv_test_2",100,1200,8000),new("mv_test_3",0,0,15000)];
        var dagger=Loot("it_occult_dagger",.8,5000,stats:[0,0,0,.8,0,0,0,0]);
        foreach(var (offer,slot,expected) in new[]{
            (dagger,1,6500),(Loot("it_teacher_knife",.4,2000),0,3000),
            (Loot("it_tactician_rod",.3,2000),1,3500),(Loot("it_grandmaster_spear",.4,4000),2,12000),
            (Loot("it_lancer_gauntlets",.3,2000),0,3000),(Loot("it_lancer_gauntlets",.3,2000),1,3500),
            (Loot("it_dragonhead_spear",.4,3000),0,4000),(Loot("it_vega_spear",.7,7000),0,8000),
            (Loot("it_stonebreaker_staff",2000,.4),2,10000),(Loot("it_quartz_shield",2000,2000),3,17000),
            (Loot("it_quartz_shield",2000,2000),2,6000),(Loot("it_nova_crown",30000,0,8000),2,30000)}) {
            Check(KitDps.Timings([..kit,offer])[slot].Cd==expected,offer.Key);
        }
        foreach(var (key,slot,delta) in new[]{("it_giant_stone_club",0,600),("it_ruins_sword",1,800),
            ("it_mountain_staff",2,2500),("it_tough_gauntlet",1,500)}) {
            Check(KitDps.Timings([..kit,Loot(key,.5,delta)])[slot].Gcd==1200+delta,key);
        }
        var windbite=Loot("it_windbite_dagger",500,.6,stats:[0,0,0,-.6,0,0,0,0]);
        var secondary=kit[1] with {Cd=0};
        Attack[] fast=[kit[0],secondary,kit[2],kit[3],windbite];
        Check(Math.Abs(KitDps.Estimate(fast,only:1).Dps-98)<.01,"Windbite penalty applied exactly once");
        Check(KitDps.Timings([..kit,dagger,Loot("it_tactician_rod",.3,2000)])[1].Cd==8500,"stacked cooldown");
        string[] disabled=["it_righthand_cast","it_lefthand_cast","it_hexed_blindfold","it_angels_halo"];
        for(int j=0;j<4;j++) Check(KitDps.Timings([..kit,Loot(disabled[j])])[j].Disabled,disabled[j]);
        var ancient=classes.Single(c=>c[0].Key=="mv_ancient_0");
        Attack[] deck=[..ancient,Loot("it_granite_greatsword",cd:16000) with {Damage=700},Loot("it_lion_charm") with {Damage=180}];
        deck[0]=deck[0] with {Gold=46};
        var cache=new ForecastQueue();
        for(int page=0;page<32;page++) {
            for(int i=0;i<16;i++) cache.Get($"warm{page}-{i}",ancient,new(1,true,5),0);
            Check(SpinWait.SpinUntil(()=>cache.Busy==0,5000),"fill forecast cache");
        }
        Attack[][] offers=[deck,.. Enumerable.Range(0,4).Select(i=>{
            string k=$"mv_ancient_{i}_ruby";
            return KitDps.Equip(deck,ancient[i] with {Key=k,Description=map[k]},false);
        }),[..deck,Loot("it_pocketwatch",1100,.3)]];
        for(int j=0;j<offers.Length;j++) cache.Get($"shop{j}",offers[j],Scenario.Standard);
        Check(SpinWait.SpinUntil(()=>cache.Busy==0,5000),"Ancient shop completion");
        for(int j=0;j<offers.Length;j++)
            Check(cache.Get($"shop{j}",offers[j],Scenario.Standard)!=null,$"Ancient shop estimate {j} lost after 512 warmups");
        Console.WriteLine("Passed Ancient shop cache rollover.");
        var halo=Loot("it_angels_halo",.4,stats:[0,0,0,0,0,0,0,.4]);
        var horns=Loot("it_demon_horns",.3);
        var wolf=Loot("it_wolf_hood",cd:6000) with {Damage=250};
        Attack Upgrade(string k,Attack source)=>source with {Key=k,Description=map[k]};
        Attack[] logged=[Upgrade("mv_ancient_0_garnet",ancient[0]) with {Damage=90,Luck=.3},ancient[1],ancient[2],ancient[3],halo,wolf,horns];
        var emerald=KitDps.Equip(logged,Upgrade("mv_ancient_3_emerald",ancient[3]) with {Cd=4000},false);
        var opal=KitDps.Equip(logged,Upgrade("mv_ancient_2_opal",ancient[2]) with {B=.1,C=20},false);
        double baseDps=KitDps.Estimate(logged).Dps, emeraldDps=KitDps.Estimate(emerald).Dps, opalDps=KitDps.Estimate(opal).Dps;
        Console.WriteLine($"Ancient Halo/Horns base {baseDps:F1}, Emerald {emeraldDps:F1}, Opal {opalDps:F1}");
        Check(emeraldDps==baseDps && opalDps>baseDps,"passive protection and ramp");
        var shield=Loot("it_spiked_shield") with {Damage=100};
        Check(KitDps.Estimate([..emerald,shield],2).Dps>KitDps.Estimate([..logged,shield],2).Dps,"passive erase without Defensive");
        Check(Math.Abs(KitDps.Estimate(emerald,2).Dps/KitDps.Estimate(emerald[..^1],2).Dps-1.3)<.001,"pet keeps Horns");
        var manual=ancient[3] with {Damage=150};
        Check(KitDps.Estimate([..ancient[..3],manual,horns],3).Dps==KitDps.Estimate([..ancient[..3],manual],3).Dps,"manual Defensive ends Horns");
        var clocked=opal[2] with {Damage=100,A=1,Hits=1,Cd=1000,Gcd=0};
        Attack[] rampKit=[ancient[0],ancient[1],clocked,ancient[3]];
        double Ramp(int seconds)=>KitDps.Estimate(rampKit,2,new(1,true,seconds)).Dps;
        Console.WriteLine($"Opal ramp test {Ramp(5)} {Ramp(30)}");
        Check(Math.Abs(Ramp(5)-4.6*122.5/5)<.01 && Math.Abs(Ramp(30)-(39+9*3)*122.5/30)<.01,"Opal starts on cooldown, stacks per use and caps at 20");
        var autoGem=Upgrade("mv_ancient_2_emerald",ancient[2]) with {Cd=16000,Gcd=0};
        var blind=Loot("it_hexed_blindfold",200);
        Check(KitDps.Estimate([..ancient,blind],2).Dps==0 && KitDps.Estimate([ancient[0],ancient[1],autoGem,ancient[3],blind],2).Dps>0,"automatic Special bypasses manual disable");
        var wizard=classes.Single(k=>k[0].Key=="mv_wizard_0");
        var shadow=classes.Single(k=>k[0].Key=="mv_shadow_0");
        Attack[] Gem(int slot,string key) => KitDps.Equip(shadow,shadow[slot] with {Key=key,Description=map[key]},false);
        var ruby=Gem(0,"mv_shadow_0_ruby");
        var sapphire=Gem(2,"mv_shadow_2_sapphire");
        var pocket=Loot("it_pocketwatch",1100,.3);
        var winter=Loot("it_winter_hat",1100) with {Status=50};
        Check(KitDps.Timings(sapphire)[2].Gcd==0,"Sapphire removes Special GCD");
        foreach(var item in new[]{pocket,winter}) {
            Check(KitDps.Estimate([..sapphire,item],2).Dps==KitDps.Estimate(sapphire,2).Dps,"no GCD "+item.Key);
            Check(KitDps.Estimate([..shadow,item],2).Dps>KitDps.Estimate(shadow,2).Dps,"short GCD "+item.Key);
            Check(KitDps.Estimate([..kit,item],0).Dps==KitDps.Estimate(kit,0).Dps,"long GCD "+item.Key);
        }
        var periodic=new Attack("it_test",100,0,1000,Description:"Every [CD]");
        Check(KitDps.Estimate([..kit,periodic,pocket],3).Dps==KitDps.Estimate([..kit,periodic],3).Dps,"Pocketwatch ignores loot");
        var rubyDps=KitDps.Estimate(ruby).Dps;
        Console.WriteLine($"Ruby {rubyDps:F1}, base Shadow {KitDps.Estimate(shadow).Dps:F1}");
        Check(rubyDps>KitDps.Estimate(shadow).Dps,"Ruby gains Omegacharge");
        Check(KitDps.Estimate(ruby,0).Dps==KitDps.Estimate(shadow,0).Dps,"Ruby cannot charge itself");
        var isolated=ruby.ToArray(); isolated[0]=isolated[0] with {Description=""}; // Avoid permanent solo Shackles lock.
        Check(KitDps.Estimate([..isolated,Loot("it_iron_grieves",cd:12000)],0).Dps>KitDps.Estimate(isolated,0).Dps,"invulnerability from loot");
        var gown=Loot("it_nightingale_gown",cd:15000);
        var special=kit[2] with {Cd=15000,ChargeType=6};
        Attack[] shadowTier=[kit[0],kit[1],special,kit[3]];
        Check(Math.Abs(KitDps.Estimate([..shadowTier,gown],2).Dps/KitDps.Estimate(shadowTier,2).Dps-3)<.01,"Omega triples damage with Shackles");
        var calls=new List<(int slot,double time)>();
        void Capture(int slot,double time) { if(slot<4) calls.Add((slot,time)); }
        KitDps.SampleCasts(wizard,25,0,60000,Capture);
        Check(calls.Where(c=>c.slot==3).Select(c=>c.time).SequenceEqual(new double[]{0,10000,20000,30000,40000,50000}),"Astra intervals");
        bool charged=false;
        foreach(var c in calls) {
            if(c.slot==1) {Check(!charged,"redundant Wizard charge"); charged=true;}
            if(c.slot==2) {Check(charged,"spent uncharged Special"); charged=false;}
        }
        calls.Clear();
        KitDps.SampleCasts([..shadow,dagger],5,0,120000,Capture);
        var times=calls.Where(c=>c.slot==1).Select(c=>c.time).ToArray();
        Check(times.Length is >0 and <=24 && times.Zip(times.Skip(1)).All(t=>t.Second-t.First>=5000),"Occult cooldown");
        Check(calls.Zip(calls.Skip(1)).Any(t=>t.Second.time-t.First.time>1000),"Shackles idle time");
        calls.Clear();
        KitDps.SampleCasts([..shadow,Loot("it_unsacred_pendant")],1,4,60000,Capture);
        Check(calls.Count>5 && calls.Zip(calls.Skip(1)).All(t=>t.First.slot!=t.Second.slot),"Unsacred Pendant");
        var projected=KitDps.Estimate([..shadow,dagger]);
        Console.WriteLine($"Shadow {KitDps.Estimate(shadow).Dps:F1}, Occult {projected.Dps:F1}, Wizard {KitDps.Estimate(wizard).Dps:F1}");
        var dancer=classes.Single(k=>k[0].Key=="mv_dancer_0");
        Attack[] ally=[new("mv_test_0",100,1000),new("mv_test_1",0,0),new("mv_test_2",0,0),new("mv_test_3",0,0)];
        var options=new Scenario(1,true,30,Outgoing:true);
        double Assist(Attack[][] team)=>KitDps.Estimate(dancer,scenario:options,allies:team).AllyDps;
        Check(KitDps.Estimate(dancer,allies:[ally]).AllyDps==0 && Assist([])==0,"off by default and solo");
        Check(Math.Abs(Assist([ally,ally])-2*122.5*.2/3)<.01,"outgoing party gain");
        Check(KitDps.Estimate(dancer,scenario:options with {Defensive=false},allies:[ally]).AllyDps==0,"no Warcry when omitted");
        Projection a=new(200,0,0,[],12),b=new(245,0,0,[],20);
        Check(KitDps.PreviewLabel(wizard[3],a,b,null,1,false)=="+45 dps","single upgrade delta");
        Check(KitDps.PreviewLabel(wizard[3],a,b,null,1,true)=="+45 dps  +8 assist dps","inline assist DPS");
        Check(KitDps.PreviewLabel(dancer[3],a,b,new(0,0,0,[],8),1,true)=="0 dps  +8 assist dps","equipped skill");
        Console.WriteLine("Passed cooldown costs, disables, cast intervals, outgoing DPS and tooltip checks.");
    }
}
