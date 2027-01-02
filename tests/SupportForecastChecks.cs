using RabbitSteel.ShopReroll;
static class SupportForecastChecks {
    public static void Run(Attack[][] classes,Dictionary<string,string> map) {
        var dancer=classes.First(c=>c[0].Key=="mv_dancer_0");
        Attack[] dummy=[new("mv_test_0",100,1000),new("mv_test_1",0,0),new("mv_test_2",0,0),new("mv_test_3",0,0)];
        double Test(int seconds,params Attack[][] team)=>KitDps.Estimate(dummy,scenario:new(1,true,seconds,true),allies:team).Dps;
        static void Near(double expected,double actual,string why) {
            if(Math.Abs(expected-actual)>.001) throw new Exception($"{why}: {actual} expected {expected}");
        }
        Near(122.5,Test(30),"no allies");
        Attack Potion(string key,int stat=-1,double amount=0,double a=0,double dmg=0,double delay=0) {
            var stats=new double[25];
            if(stat>=0) stats[stat]=amount;
            return new(key,dmg,0,delay,A:a,Stats:stats,Description:map[key]);
        }
        double Sim(params Attack[] extra)=>KitDps.Estimate([..dummy,..extra]).Dps;
        var snow=new Attack("it_snow_boots",0,0,A:1000,Duration:5000,Status:50,Description:map["it_snow_boots"]);
        if(Sim(snow)<215) throw new Exception("stationary Snow Boots independent one second timer");
        var spear=new Attack("it_brightstorm_spear",100,0,Luck:.3,Description:map["it_brightstorm_spear"]);
        var knife=spear with {Key="it_darkstorm_knife",Description=map["it_darkstorm_knife"]};
        var luckPotion=Potion("pt_luck",23,.1);
        var diminishing=luckPotion with {Permanent=true};
        Near(128.125,Sim(diminishing,diminishing),"two permanent luck potions");
        Near(122.5,Sim(Potion("pt_fire",dmg:1000,delay:2000) with {Permanent=true}),"no old flat fire");
        Near(122.5*(1+.4*80/120),Sim(Potion("pt_night",dmg:1000,delay:40000) with {Permanent=true}),"night after forty seconds");
        if(Sim(spear)<=145 || Sim(spear,luckPotion)<=Sim(spear)) throw new Exception("Spear rolls or luck");
        var foot=Potion("it_mimick_rabbitfoot",23,.15);
        Near(128.125,Sim(foot),"15% luck adds 7.5 points of crit");
        if(Sim(spear,foot)<=Sim(spear,luckPotion)) throw new Exception("equipment luck on damage proc");
        double baseDancer=KitDps.Estimate(dancer).Dps;
        double luckyDancer=KitDps.Estimate([..dancer,foot]).Dps;
        if(luckyDancer<=baseDancer) throw new Exception("equipment luck on Dancer Special resets");
        var dao=new Attack("it_vorpal_dao",0,0,10000,Duration:5000,Description:map["it_vorpal_dao"]);
        var druid=classes.First(c=>c[0].Key=="mv_druid_0");
        var baseDruid=KitDps.Estimate(druid);
        var daoDruid=KitDps.Estimate([..druid,dao]);
        var gown=Potion("it_ballroom_gown",23,.1);
        var gownDruid=KitDps.Estimate([..druid,gown]);
        Near(baseDruid.Dps*1.2625/1.225,gownDruid.Dps,"Druid luck scales normal crits");
        Console.WriteLine($"Druid + Ballroom Gown {gownDruid.Dps-baseDruid.Dps:F1} DPS");
        if(daoDruid.Dps<=baseDruid.Dps || !daoDruid.Pattern.Any(x=>x.Contains("Flow-Dex")))
            throw new Exception($"Druid should replace its field with Flow-Dex {baseDruid.Dps} -> {daoDruid.Dps} {string.Join(" ",daoDruid.Pattern)}");
        if(daoDruid.Dps-baseDruid.Dps>120*6/12*.7*1.225+.001) throw new Exception("overlapping Druid fields");
        Console.WriteLine($"Druid {baseDruid.Dps:F1} -> {daoDruid.Dps:F1} with Vorpal Dao. {string.Join(" ",daoDruid.Pattern)}");
        var shortFight=new Scenario(1,true,30);
        var shortBase=KitDps.Estimate(druid,scenario:shortFight).Dps;
        var shortDao=KitDps.Estimate([..druid,dao],scenario:shortFight).Dps;
        var shortGown=KitDps.Estimate([..druid,gown],scenario:shortFight).Dps;
        if(shortDao<=shortBase || shortGown<=shortBase) throw new Exception("30s Druid chest previews");
        Console.WriteLine($"30s Druid {shortBase:F1}, Gown +{shortGown-shortBase:F1}, Dao +{shortDao-shortBase:F1}");
        Attack[] pair=[dummy[0],dummy[1] with {Damage=88,Gcd=1000},dummy[2],dummy[3],dao];
        var flow=KitDps.Estimate(pair);
        // One opener, four boosted Secondaries, then five stronger Primaries.
        Near((88+4*88*1.7+500)*1.225/10,flow.Dps,"Flow-Dex rotation");
        if(!flow.Pattern.Any(x=>x.Contains("Flow-Dex"))) throw new Exception("Flow-Dex guidance");

        Console.WriteLine($"Luck check Dancer {baseDancer:F1} -> {luckyDancer:F1}, spear {Sim(spear):F1} -> {Sim(spear,foot):F1}, Flow-Dex {flow.Dps:F1}");
        Near(122.5,Sim(knife),"knife requires damaging Secondary");
        Near(126.25,Sim(luckPotion),"luck increases crit chance");
        Near(145,Sim(foot,foot,foot,foot,foot),"60 percent crit cap");
        Near(100,Sim(luckPotion,new Attack("pt_experiment",0,0)),"crit disabled despite luck");
        Near(126.25+175,Sim(luckPotion,new Attack("it_greatsword_pendant",0,0),new Attack("it_pulse",100,0,1000,Description:"Every [CD], deal damage.")),"forced crit bypasses cap");
        Near(147,Sim(Potion("pt_primary",2,.2)),"primary potion");
        Near(134*122.5/120,Sim(Potion("pt_haste",22,.9,.1)),"haste potion");
        Near(122.5+1225d/120,Sim(Potion("pt_fire",dmg:1000,delay:2000)),"one fire hit per fight");
        var specialKit=dummy.ToArray(); specialKit[2]=new("mv_test_2",100,0,3000);
        Near(122.5+80*122.5/120,KitDps.Estimate([..specialKit,Potion("pt_time",a:1500)]).Dps,"special reduction potion");
        var quick=Potion("pt_time",a:1500) with {Permanent=true};
        Near(122.5+160*122.5/120,KitDps.Estimate([..specialKit,quick,quick]).Dps,"two permanent quickening potions");
        Near(122.5+172*122.5/120,KitDps.Estimate([..specialKit,new Attack("it_firescale_corset",0,0,A:3000)]).Dps,"per-skill hidden delay independent of GCD");
        var multi=dummy.ToArray(); multi[0]=multi[0] with {Hits=3};
        Near(735,KitDps.Estimate([..multi,spear with {Luck=1}]).Dps,"spear once per damaging hit");
        Near(126.25,Sim(spear,luckPotion,new Attack("it_kyou_no_omikuji",0,0)),"disabled chance effects separate from crits");
        var horns=new Attack("it_demon_horns",0,0,A:.3,Description:map["it_demon_horns"]);
        var withHorns=KitDps.Estimate([..dancer,horns]);
        Near(KitDps.Estimate(dancer,scenario:new(1,false)).Dps*1.3,withHorns.Dps,"Dancer optimizes around horns");
        if(!withHorns.Pattern.Any(l=>l.Contains("Skip Defensive"))) throw new Exception("Horns guidance");
        var decisive=dummy.ToArray(); decisive[3]=new("mv_test_3",1000,0,10000);
        Near(245,KitDps.Estimate([..decisive,horns]).Dps,"valuable Defensive breaks horns");
        Console.WriteLine($"Dancer + Brightstorm {KitDps.Estimate([..dancer,spear]).Dps-KitDps.Estimate(dancer).Dps:F1}, with luck {KitDps.Estimate([..dancer,spear,luckPotion]).Dps-KitDps.Estimate(dancer).Dps:F1}, horns {withHorns.Dps:F1} {string.Join(" ",withHorns.Pattern)}");
        Near(122.5,KitDps.Estimate(dummy,scenario:new(1,true,30),allies:[dancer]).Dps,"opt-in only");
        Near(147,Test(5,dancer),"opening Warcry");
        Near(122.5*(1+.2/3),Test(30,dancer),"Warcry uptime");
        Near(122.5*(1+.4/3),Test(30,dancer,dancer),"two rotating Warcries");
        Near(147,Test(60,dancer,dancer,dancer),"three consecutive Warcries, no overlap");
        Near(147,Test(60,dancer,dancer,dancer,dancer),"no duplicate multiplier");
        Attack[] flute=[..dummy,new Attack("it_eternity_flute",0,0,10000,Duration:10000,Description:map["it_eternity_flute"])];
        Near(122.5*1.25,Test(20,flute),"ally GCD buff");
        Attack[] harp=[..dummy,new Attack("it_lullaby_harp",0,0,10000,Description:map["it_lullaby_harp"])];
        var user=dummy.ToArray();
        user[3]=new("mv_test_3",200,0,20000);
        double reset=KitDps.Estimate(user,scenario:new(1,true,30,true),allies:[harp]).Dps;
        if(reset<=KitDps.Estimate(user,scenario:new(1,true,30)).Dps) throw new Exception("ally cooldown reset");
        Near(122.5,KitDps.Estimate(user,scenario:new(1,false,30,true),allies:[harp]).Dps,"Defensive off despite harp");
        Attack[] staff=[..dummy,new Attack("it_saltwater_staff",0,0,Description:map["it_saltwater_staff"])];
        staff[2]=new("mv_test_2",0,0,5000);
        if(Test(30,staff)<=Test(30)) throw new Exception("Special grants Flash");
        var opal=dancer.ToArray();
        opal[3]=dancer[3] with {Key="mv_dancer_3_opal",Description=map["mv_dancer_3_opal"]};
        if(Test(20,opal)<=Test(20,dancer)) throw new Exception("paired Warcry and Haste");
        foreach(var k in new[]{"mv_spsword_3","mv_spsword_3_garnet","mv_spsword_3_emerald","mv_spsword_3_opal"}) {
            var ally=dancer.ToArray();
            ally[3]=new(k,100,0,10000,Duration:5000,Description:map[k]);
            if(Test(30,ally)<=Test(30)) throw new Exception($"ally hex missing {k}");
        }
        Attack[] bleedTeam=[..dummy,new("it_leech_staff",0,0,Duration:3000,Status:20,Description:map["it_leech_staff"])];
        Near(132.5,Test(30,bleedTeam),"half bleed on ally hits");
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var longParty=KitDps.Estimate(dancer,scenario:new(1,true,300,true),allies:[dancer,flute,harp]);
        if(longParty.Dps<=KitDps.Estimate(dancer).Dps) throw new Exception("combined support");
        Console.WriteLine($"300s Dancer + three supporters {longParty.Dps:F1} DPS in {watch.Elapsed.TotalMilliseconds:F1}ms including baseline");
        var worker=new ForecastQueue();
        var options=new Scenario(1,true,30,true);
        PartyKit one=new("one",[dancer]),three=new("three",[dancer,dancer,dancer]);
        Projection? Get(PartyKit team)=>worker.Get("dummy",dummy,options,party:team);
        if(!SpinWait.SpinUntil(()=>Get(one)!=null,5000)) throw new Exception("timeout");
        if(Get(three)!=null || worker.Get("dummy",dummy,options with {Seconds=60},party:one)!=null)
            throw new Exception("stale party or duration");
        if(!SpinWait.SpinUntil(()=>worker.Busy==0,5000)) throw new Exception("queue failed to drain");
        for(int page=0;page<2;page++) for(int i=0;i<5;i++)
            worker.Get($"offer{page}-{i}",[..dummy,new Attack("it_flame_bow",180,0,10000,Duration:3000,Description:map["it_flame_bow"])],Scenario.Standard);
        if(!SpinWait.SpinUntil(()=>worker.Busy==0,5000)) throw new Exception("warmup failed");
        for(int page=0;page<2;page++) for(int i=0;i<5;i++)
            if(worker.Get($"offer{page}-{i}",dummy,Scenario.Standard)==null) throw new Exception("chest page not cached");
        Console.WriteLine("Passed ally timing, buff overlap, trigger, cooldown, duration and cache checks.");
    }
}
