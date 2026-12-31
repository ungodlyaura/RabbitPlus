using RabbitSteel.ShopReroll;

// Base numeric inputs from the installed build. No localized descriptions are bundled.
static class ClassChecks {
    internal static Attack[][] Kits(Dictionary<string,string> map) {
        Attack Move(string key,double power,double gcd,double cd,int hits,double chance,double a,double b,double duration,int stock,int charge,double status=0,int type=0) =>
            new(key,power,gcd,cd,hits,chance,a,b,duration,stock,map[key],ChargeType:charge,Status:status,CdType:type);
        Attack[][] classes=[
            [
                Move("mv_ancient_0",70,1200,0,2,0,0,0,0,1,1,0,2),
                Move("mv_ancient_1",240,1200,6000,1,0,2,4000,0,2,1,0,4),
                Move("mv_ancient_2",180,1200,20000,4,0,4,0,0,1,1,0,2),
                Move("mv_ancient_3",0,0,10000,1,0,0,0,0,1,1,0,1),
            ],
            [
                Move("mv_assassin_0",100,1200,0,2,0.15,2,0,0,1,1,0,2),
                Move("mv_assassin_1",50,1200,0,3,0,3,5000,0,1,1,0,2),
                Move("mv_assassin_2",250,1200,6000,1,0,0.3,0,0,2,1,0,4),
                Move("mv_assassin_3",0,0,12000,1,0,0,0,3000,1,1,0,1),
            ],
            [
                Move("mv_bruiser_0",170,1600,0,1,0,4,0,0,1,1,0,2),
                Move("mv_bruiser_1",70,1000,0,2,0.3,2,0,0,1,1,0,2),
                Move("mv_bruiser_2",100,1200,12000,1,0,2,0,5000,1,1,0,2),
                Move("mv_bruiser_3",0,0,8000,1,0,3,0,0,2,1,0,3),
            ],
            [
                Move("mv_dancer_0",60,1200,0,2,0,2,2,0,1,1,0,2),
                Move("mv_dancer_1",50,1200,0,2,0,2,2,0,1,1,0,2),
                Move("mv_dancer_2",350,1200,8000,1,0.3,0,0,0,1,1,0,2),
                Move("mv_dancer_3",0,0,15000,1,0,0,0,5000,1,1,0,1),
            ],
            [
                Move("mv_defender_0",50,1200,0,3,0,3,1,0,1,1,0,2),
                Move("mv_defender_1",130,1200,0,1,0,0,0,0,1,1,0,2),
                Move("mv_defender_2",380,1500,0,1,0,2,5,0,5,1,0,5),
                Move("mv_defender_3",0,0,15000,1,0,500,0,0,1,1,0,1),
            ],
            [
                Move("mv_druid_0",120,1500,0,1,0,0,0,0,1,1,0,2),
                Move("mv_druid_1",120,1500,0,6,0,6,12000,0,1,1,0,2),
                Move("mv_druid_2",170,1500,7000,4,0,4,12000,0,1,1,0,2),
                Move("mv_druid_3",0,0,15000,1,0,0,0,3000,1,1,0,1),
            ],
            [
                Move("mv_gunner_0",120,500,0,1,0,6,0,0,6,1,0,5),
                Move("mv_gunner_1",0,1500,0,1,0,0,0,0,1,1,0,2),
                Move("mv_gunner_2",340,1000,6000,1,0,0,0,0,1,1,0,2),
                Move("mv_gunner_3",0,0,12000,1,0,0,0,0,1,1,0,1),
            ],
            [
                Move("mv_hammer_0",180,1200,0,1,0,0,0,0,1,1,0,2),
                Move("mv_hammer_1",100,1200,0,1,0,0,0,0,1,1,0,2),
                Move("mv_hammer_2",0,1400,0,2,0,2,0,0,5,1,0,5),
                Move("mv_hammer_3",0,0,15000,3,0,3,1500,0,1,1,0,1),
            ],
            [
                Move("mv_hblade_0",220,1400,0,1,0,0,0,0,1,1,0,2),
                Move("mv_hblade_1",60,1400,0,1,0,0,0,0,1,1,0,2),
                Move("mv_hblade_2",300,1000,8000,1,0,2,0,0,2,1,0,4),
                Move("mv_hblade_3",0,0,15000,1,0,2000,0,0,1,1,0,1),
            ],
            [
                Move("mv_pyro_0",140,0,3000,1,0.5,0,0,0,1,1,0,1),
                Move("mv_pyro_1",50,1200,0,2,0,2,0,0,1,1,0,2),
                Move("mv_pyro_2",260,1400,12000,1,0,0,0,0,1,1,0,2),
                Move("mv_pyro_3",0,0,15000,1,0,0,0,0,1,1,0,1),
            ],
            [
                Move("mv_shadow_0",100,1000,0,2,0,2,0,0,1,6,0,2),
                Move("mv_shadow_1",90,1000,0,2,0,2,3,0,1,6,0,2),
                Move("mv_shadow_2",250,1000,4000,1,0,0,0,0,1,6,0,2),
                Move("mv_shadow_3",90,1000,15000,4,0,4,0,0,1,6,0,2),
            ],
            [
                Move("mv_sniper_0",200,1500,4000,1,0,0,0,0,1,1,0,2),
                Move("mv_sniper_1",100,1200,0,1,0,0,0,5000,1,1,200,2),
                Move("mv_sniper_2",90,1200,10000,3,0,3,3,0,3,1,0,4),
                Move("mv_sniper_3",0,0,10000,1,0,0,0,0,1,2,0,1),
            ],
            [
                Move("mv_spsword_0",90,1000,0,2,0,0,0,0,1,5,0,2),
                Move("mv_spsword_1",80,1500,0,2,0,5,9,0,1,5,0,2),
                Move("mv_spsword_2",120,800,10000,2,0,3,0,0,3,5,0,4),
                Move("mv_spsword_3",50,0,15000,2,0,0,0,5000,1,5,0,1),
            ],
            [
                Move("mv_wizard_0",210,1500,0,1,0.2,0,0,0,1,1,0,2),
                Move("mv_wizard_1",120,1200,0,1,0,0,0,0,1,1,0,2),
                Move("mv_wizard_2",280,1200,7000,1,0.3,0,0,0,1,1,0,2),
                Move("mv_wizard_3",0,0,20000,1,0,10000,2,1000,2,1,0,3),
            ],
        ];
        return classes;
    }
    public static void Run(Dictionary<string,string> map) {
        var classes=Kits(map);
        // Reference ranges supplied for comparison, never passed into the model.
        (double low,double high)[] reference=[(222.6,249),(214.4,243.8),(229.2,242.2),(216.3,230.8),
            (203,203),(250.8,250.8),(232.8,263.5),(254.4,254.4),(224.2,224.2),(220.7,248.7),
            (254.2,266.7),(238,254.4),(220.4,228.6),(211.8,243.5)];
        int index=0;
        GemChecks.Run(classes,map);
        TradeoffChecks.Run(classes,map);
        StrategyChecks.Run(classes,map);
        SupportForecastChecks.Run(classes,map);
        foreach(var kit in classes) {
            double d=KitDps.Estimate(kit).Dps;
            var (low,high)=reference[index++];
            double error=d/Math.Clamp(d,low,high)-1;
            Console.WriteLine($"{kit[0].Key} {d:F1} outside range {error:P1}");
            if(!double.IsFinite(d) || Math.Abs(error)>.10) throw new Exception(kit[0].Key+" drifted over 10%");
            if(kit[0].Key=="mv_defender_0") {
                var noSecondary=kit.ToArray();
                noSecondary[1]=kit[1] with {Gcd=0};
                Console.WriteLine($"Defender excluding Secondary {KitDps.Estimate(noSecondary).Dps:F1}");
            }
            if(kit[0].Key!="mv_dancer_0") continue;
            var mirror=new Attack("it_divine_mirror",500,0,A:10,Description:map["it_divine_mirror"]);
            var hat=new Attack("it_pajama_hat",0,0,A:2000,Description:map["it_pajama_hat"]);
            var helmet=new Attack("it_gladiator_helmet",0,0,A:.2,Description:map["it_gladiator_helmet"]);
            var club=new Attack("it_giant_stone_club",0,0,A:.7,B:600,Stats:[0,0,.7,0,0,0,0,0],Description:map["it_giant_stone_club"]);
            double With(params Attack[] more)=>KitDps.Estimate([..kit,..more]).Dps;
            if(With(hat)<=d || With(mirror)-d<40 || With(club)<=d || With(mirror,helmet)<=With(mirror))
                throw new Exception("Dancer item effects");
            if(Math.Abs(KitDps.Estimate(kit,0).Dps-122.5)>.01 || KitDps.Estimate(kit,3).Dps!=0)
                throw new Exception("per-skill isolated damage");
            if(KitDps.Estimate([..kit,mirror],0).Dps<=122.5) throw new Exception("ability count proc in isolated rotation");
            Console.WriteLine($"Dancer hat {With(hat):F2} mirror {With(mirror):F2} club {With(club):F2} saved {With(mirror,helmet)*1.04:F2}");
        }
    }
}
