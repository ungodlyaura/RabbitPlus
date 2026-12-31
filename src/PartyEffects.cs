namespace RabbitSteel.ShopReroll;

internal static partial class KitDps {
    readonly record struct Grant(double Time,string Kind,double Duration,bool Haste,bool Vanish,double Amount=0);
    struct Cursor { public int Index; public double Slip; }

    static Dictionary<int,string> SupportSources(Rule[] rules) {
        var sources=new Dictionary<int,string>();
        for(int i=0;i<rules.Length;i++) {
            var r=rules[i];
            if(r.Duration>0 && r.Buff is "CURSE" or "HEX" or "ANTIHEX" or "SHADOWCURSE") {
                sources[i]=r.Buff; continue;
            }
            if(r.Bleed>0 && r.Duration>0) {sources[i]="BLEED";continue;}
            if(r.Item.Key=="it_blood_vial") {sources[i]="SAP";continue;}
            if(!r.Has("allies") || r.Has("random buff") || r.Has("no longer gives buffs")) continue;
            string kind=r.Item.Key switch {
                "it_lullaby_harp"=>"RESET","it_ornamental_bell"=>"SMITE",
                "mv_shadow_2_garnet"=>"SHADOWCRY",
                _ when r.Has("[WARCRY]")=>"WARCRY",
                _ when r.Has("[HASTE-")=>"HASTE",
                _=>r.Buff
            };
            if(kind is not ("WARCRY" or "HASTE" or "SUPER" or "ELEGY" or "LUCKY" or
                "SMITE" or "VANISH" or "WAVESTRIKE" or "FLASH-CHR" or "RESET" or "SHADOWCRY")) continue;
            if(kind is not ("RESET" or "WAVESTRIKE" or "FLASH-CHR") && r.Duration<=0) continue;
            sources[i]=kind;
        }
        return sources;
    }

    private static Grant PartyGrant(double at,string kind,Rule r) =>
        new(at,kind,r.Duration,r.HasHaste,r.HasVanish,kind=="BLEED"?Math.Floor(r.Bleed*.5):r.Item.Status);

    // Replay only the bonuses that the winning personal rotation actually produced.
    // Receiver simulations cannot feed support back into the original character.
    static double[] OutgoingDps(Attack[][] team,Scenario options,Grant[][][] grants,bool adaptive) {
        var gains=new double[team.Length];
        if(!grants.Any(seed=>seed.Length>0)) return gains;
        var receiver=options with {Defensive=true,Allies=false,Outgoing=false};
        for(int i=0;i<team.Length;i++) {
            var member=team[i];
            if(member.Length<4) continue;
            double alone=Solve(member,-1,receiver,adaptive,null,null).Dps;
            double supported=Solve(member,-1,receiver,adaptive,null,grants).Dps;
            gains[i]=Math.Max(0,supported-alone);
        }
        return gains;
    }

    // One stream per ally skill or loot item. Simulate its owner's cooldowns and
    // triggers, but pass only effects that can reach the selected player.
    static Grant[][][]? BuildSupport(Attack[][] allies,int length) {
        var plans=new List<(Rule[] Rules,Dictionary<int,string> Sources)>();
        foreach(var kit in allies) {
            if(kit.Length<4) continue;
            var rules=Compile(kit);
            var sources=SupportSources(rules);
            if(sources.Count>0) plans.Add((rules,sources));
        }
        if(plans.Count==0) return null;
        int seeds=plans.Any(p=>p.Rules.Any(r=>r.Random || r.Shackles))?8:1;
        var result=Enumerable.Range(0,seeds).Select(_=>new List<Grant[]>()).ToArray();
        int player=0;
        foreach(var (rules,sources) in plans) {
            player++;
            double best=-1;
            List<Grant[]>[]? chosen=null;
            // Select one policy over all seeds, optimizing useful support instead
            // of cherry-picking the luckiest sequence for each fight.
            foreach(int policy in new[]{0,1,3,5,7,8,9,15,20}) {
                double value=0;
                var runs=new List<Grant[]>[seeds];
                for(int seed=0;seed<seeds;seed++) {
                    var streams=sources.Keys.ToDictionary(i=>i,_=>new List<Grant>());
                    Run(rules,policy,seed+player*101,0,false,default,length,observe:(i,time)=>{
                        if(!sources.TryGetValue(i,out var kind)) return;
                        var r=rules[i];
                        double at=time+(r.Item.Key=="mv_defender_3_opal"?r.Item.A:0);
                        if(at>=length) return;
                        streams[i].Add(PartyGrant(at,kind,r));
                        value+=kind is "RESET" or "WAVESTRIKE" or "FLASH-CHR"?1500:Math.Min(length-at,r.Duration);
                    });
                    runs[seed]=streams.Values.Where(x=>x.Count>0).Select(x=>x.ToArray()).ToList();
                }
                if(value>best) {best=value;chosen=runs;}
            }
            for(int seed=0;seed<seeds;seed++) result[seed].AddRange(chosen![seed]);
        }
        return result.Select(streams=>streams.ToArray()).ToArray();
    }
}
