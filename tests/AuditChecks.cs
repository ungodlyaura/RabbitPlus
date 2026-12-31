using Microsoft.VisualBasic.FileIO;
using System.Globalization;

namespace RabbitSteel.ShopReroll;

// Test-only inspection keeps the catalogue on the same parser as the actual forecast.
internal static partial class KitDps {
    internal static void AuditChecks(Dictionary<string,string> templates) {
        Attack[] kit=[new("mv_test_0",100,1000),new("mv_test_1",100,1000),new("mv_test_2",100,1000),new("mv_test_3",0,0,2000)];
        Attack Example(string id)=>new(id,100,0,2000,Status:10,Duration:1000,Description:templates[id]);
        Rule Loot(string id)=>Compile([..kit,Example(id)])[4];
        if(Loot("it_strongmans_bar") is not {Trigger:0,After:1} ||
           Loot("it_spear_of_remorse") is not {Trigger:18,Start:2000} ||
           Loot("it_lullaby_harp").Reset!=3 || Loot("it_palette_shield").Paint!=10 ||
           Loot("it_coldsteel_shield").Freeze!=10 || Loot("it_bloodhound_greatsword").Bleed!=10)
            throw new Exception("Loot action and status parsing");
        double Trial(string id,double strength)=>Estimate([..kit,Example(id) with {Status=strength}],3,new(1,true,10)).Dps;
        foreach(string id in new[]{"it_palette_shield","it_coldsteel_shield"})
            if(Math.Abs(Trial(id,10)-Trial(id,0)-5)>.001) throw new Exception("Status payout "+id);
        var attack=Example("mv_assassin_0_opal");
        if(Compile(Equip(kit,attack,false))[0].Reset!=2) throw new Exception("Negated Defensive reset");
        var dancer=Example("mv_dancer_3_sapphire");
        if(Compile(Equip(kit,dancer,false))[3] is not {Buff:"WARCRY",HasVanish:true})
            throw new Exception("Both Dancer buffs must be active");
        var rogue=Example("mv_assassin_2_opal");
        if(!Compile(Equip(kit,rogue,false)).All(x=>x.NoLuck)) throw new Exception("Global proc suppression");
        var locked=Example("mv_ancient_2_sapphire") with {Gcd=1000,Cd=0};
        if(Estimate(Equip(kit,locked,false),2).Dps!=0) throw new Exception("Missing Secondary prerequisite");
        Console.WriteLine("Passed DPS audit trigger, buff, expiry and prerequisite checks.");
    }

    internal static void WriteAudit(string path,string data,Dictionary<string,string> map,Attack[][] classes,List<(Attack gem,double delta)> gems) {
        var labels=new Dictionary<string,string>();
        foreach(string type in new[]{"Move","Item","Potion"}) {
            using var csv=new TextFieldParser(Path.Combine(data,"Names_"+type+".csv"));
            csv.SetDelimiters(",");
            while(!csv.EndOfData)
                if(csv.ReadFields() is {Length:>=3} row && row[1]=="0") labels[row[0]]=row[2];
        }
        var notes=File.ReadLines(Path.Combine(Path.GetDirectoryName(Environment.GetEnvironmentVariable("RABBIT_GEMS"))!,"AuditNotes.txt"))
            .Where(l=>l.Length>0).Select(l=>l.Split(' ',2)).ToDictionary(a=>a[0],a=>a[1]);
        var loot=map.Keys.Where(k=>k.StartsWith("it_") && k!="it_unknown" || k.StartsWith("pt_")).ToArray();
        var expected=loot.Concat(classes.SelectMany(c=>c.Select(a=>a.Key))).Concat(gems.Select(g=>g.gem.Key)).ToHashSet();
        if(!expected.SetEquals(map.Keys.Where(k=>k!="it_unknown" && !k.StartsWith("mv_none_") && k!="mv_unknown_0" &&
           !k.EndsWith("_diamond") && (k.StartsWith("it_") || k.StartsWith("pt_") || k.StartsWith("mv_")))) ||
           notes.Keys.Except(expected).Any() || loot.Length!=296 || gems.Count!=280)
            throw new Exception("Audit catalogue and installed content disagree");
        var previous=CultureInfo.CurrentCulture;
        try {
            CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
            using var file=new StreamWriter(path);
            void Line(string text="")=>file.WriteLine(text);
            Line("""
# Rabbit+ DPS calculation audit

280 loot items · 16 potions · 14 classes · 56 base skills · 280 upgrades

Search by English name or game key. See [loot](#loot), [potions](#potions) and [skills](#skills).
The catalogue covers the installed level-zero English templates. The 56 Diamond descriptions contain only question marks. Empty and unknown slots, pickups and affinity selectors have no separate attack calculation.

## Reading the numbers

- For an offer, Rabbit+ reruns the whole rotation with the loot added or the gem replacing one slot. The displayed change is (new DPS − original DPS) × player level factor, rounded. Held loot uses the same comparison against removing one copy. Equipped skill tooltips use just that button plus applicable passives and loot.
- A trial sums the damage that fits in the fight and divides by seconds. The solver compares priority orders, skipped buttons, repeating patterns and adaptive decisions. It takes the best mean across eight deterministic trials for randomized kits and one for deterministic kits. This search can miss a better rotation.
- Direct power starts at hit damage × hit count. Flat bonuses apply per hit, then additive slot and global percentages, conditional multipliers and expected crit damage. Ordinary crit factor is 1 + clamp(30% + half bonus luck, 0%, 60%) × (75% + bonus crit damage). At baseline a 100-power hit contributes 122.5 expected damage. A forced crit uses 100%, a blocked crit uses zero. Procs use their own chance plus luck, capped at 100%.
- Timers use milliseconds internally. GCD is the shared action lock. CD is a separate cooldown. The hidden minimum between uses stays in force through resets, at least 300 ms for GCD skills and 700 ms for other skills. Event loot waits for its trigger and periodic loot starts ready unless delayed. A zero delta can come from an unused button or a missing partner effect.
- P, S, X and D mean Primary, Secondary, Special and Defensive. Charge tiers 1–4 increase damage by 50%, 100%, 150% and 200%. Warcry ×1.2, Super and Elegy ×1.3, Smite ×1.1, Astra ×1.15, Nova ×1.5, Vanish ×1.3, Ghost ×1.6, Flow ×1.7 on its slot. Haste multiplies the GCD by 0.8. Flash multiplies the next matching attack by 2.5, or 1.7 for CHR. Wavestrike doubles two attacks. Quickdraw sets three GCDs to 500 ms.
- Burn repeats damage if its delay fits. Poison, Spark and Decay use whole-second ticks over non-overlapping coverage per source. Bleed and Sap add damage per hit. Freeze cycles through 1–3 times status strength and Deep Freeze through 1–6. Ghostflame pays on application and expiry. Paint pays on expiry. Refreshing delays expiry. Random follow-up debuffs, Decay stacks, geometry, individual projectile timing and some secondary proc chains are omitted. Target scaling uses wording heuristics on direct power, so mixed-area attacks and status spread can differ.
- The model assumes hits land, favorable facing, range and stationary conditions, no incoming hits and unspent consumables. Some cooldown reductions, reset immunities and multi-stock refills are approximate, especially when combined. Ally support has a separate simulation. These are code estimates, not measurements in the game.
- Inputs come from DpsPreview.ReadAttack. A, B, C and D in formulas mean hitbox fields 17–20 in order. STR, hit count, status strength, duration and chance come from fields 4, 5, 8, 9 and 11. Stat rows 2–7 supply slot, loot and global bonuses. Rows 23 and 24 supply luck and crit bonuses. The game supplies loot numbers at runtime, so the loot table shows formulas rather than invented example values.

Regenerate from the repository root by setting RABBIT_DATA to the installed Data folder, RABBIT_GEMS to tests/GemOverrides.txt and RABBIT_AUDIT to DPS_AUDIT.md when running the Release test suite. Tests read the actual compiled rules plus reviewed notes from tests/AuditNotes.txt. Recheck the notes after rules or game data change.
""");
            string Id(string key)=>labels.GetValueOrDefault(key,key)+" `"+key+"`";
            foreach(var group in new[]{"it_","pt_"}) {
                Line(group=="it_"?"## Loot":"## Potions");
                Line();
                Line("| Name and key | Personal DPS calculation and limits |");
                Line("|---|---|");
                foreach(var k in loot.Where(k=>k.StartsWith(group)).OrderBy(k=>labels.GetValueOrDefault(k,k)))
                    Line($"| {Id(k)} | {notes[k]} |");
                Line();
            }
            Line("## Skills");
            Line();
            Line("The example is a 60-second solo fight with one target, Defensive enabled, no loot, and level factor 1. Base rows give the full class DPS. Gem rows give the difference from that base. Power is the compiled direct amount before in-combat modifiers. A passive or unavailable move may retain a power value that only a separate trigger can use. GCD and CD are in seconds. The fixture inherits missing fields from the base, so generated game values may differ.");
            Line();
            foreach(var kit in classes) {
                var name=kit[0].Key.Split('_')[1];
                Line("### "+name);
                Line();
                Line("| Skill | Power | GCD / CD | DPS | Calculation and conditions |");
                Line("|---|---:|---:|---:|---|");
                var dps=Estimate(kit,-1,new(1,true,60)).Dps;
                foreach(var a in kit) {
                    void Row(Attack x,string value) {
                        var r=Compile(Equip(kit,x,false))[x.Slot];
                        List<string> effects=[Names[x.Slot]];
                        if(r.Disabled) effects.Add("no manual cast");
                        if(r.Automatic) effects.Add("automatic");
                        if(r.Start>0) effects.Add($"wait {r.Start/1000:g}s");
                        if(x.Stock>1) effects.Add($"capacity {x.Stock}");
                        if(r.Random) effects.Add($"base proc {x.Luck:P0}");
                        if(r.NoLuck) effects.Add("blocks chance procs");
                        if(r.NoReset) effects.Add("reset protection");
                        if(r.SelfReset) effects.Add("self reset");
                        if(r.Reset>=0) effects.Add((r.Restore?"refill ":"reset ")+Names[r.Reset]+(r.Threshold?" near expiry":""));
                        if(r.ResetBy!=0) effects.Add("reset via "+(r.ResetBy==1?"P":r.ResetBy==8?"D":"P/S"));
                        if(r.Charge>=0) effects.Add($"tier {r.ChargeTier} ×{r.ChargeCount} to {Names[r.Charge]}"+(r.DualCharge?" and Special":""));
                        if(r.Buff!="") effects.Add(r.Buff);
                        if(r.HasVanish && r.Buff!="VANISH") effects.Add("Vanish");
                        if(r.HasHaste && r.Buff!="HASTE") effects.Add("Haste");
                        if(r.Shadowcry) effects.Add("Shadowcry");
                        if(r.BurnDelay>0) effects.Add($"Burn after {r.BurnDelay/1000:g}s");
                        if(r.Snare) effects.Add($"Snare {x.Status} and X reset at expiry");
                        if(r.Dot>0) effects.Add($"{r.Dot}/s");
                        if(x.Key.StartsWith("mv_wizard_3") && r.Buff!="") effects.Add($"{x.A/1000:g}s field");
                        else if(r.Duration>0 && (r.Dot>0 || r.Buff!="" || r.Snare || r.Shadowcry)) effects.Add($"{r.Duration/1000:g}s status");
                        if(x.Key.StartsWith("mv_spsword_1")) effects.Add($"gain {x.A} Darkspell per target up to {x.B}");
                        if(x.Key.StartsWith("mv_gunner_0")) effects.Add($"{x.A} rounds per magazine");
                        if(x.Key.StartsWith("mv_hammer_") && r.Has("instead uses"))
                            effects.Add($"{x.A} × {(r.Has("instead uses your Primary")?"P":"S")} damage with weapon bonuses");
                        if(r.Has("Gains one use whenever")) effects.Add("gain stock on other ability");
                        if(r.Has("more damage if the enemy is facing away")) effects.Add($"backstab +{x.A:0%} included");
                        if(value=="Random") effects.Add("unpredictable effects excluded from numeric comparisons");
                        if(r.ReduceSpecial) effects.Add($"X cooldown −{x.B/1000:g}s");
                        if(r.ResetsGcd) effects.Add("reset GCD");
                        if(r.RunGcd) effects.Add($"add {x.B/1000:g}s to GCD");
                        if(r.Shackles) effects.Add("lock one random attack");
                        if(r.Dark) effects.Add("double with Darkspell");
                        if(r.TimedDamage) effects.Add($"prorate over {x.B/1000:g}s");
                        if(r.SingleField) effects.Add("one field");
                        if(r.OnlyAfterSpecial) effects.Add("only after X");
                        if(r.Generates) effects.Add($"gain {(x.Key=="mv_defender_2_emerald"?1:x.A)} per {x.B} other casts");
                        if(r.Invincible) effects.Add("invulnerability trigger");
                        if(r.Erases) effects.Add("erase trigger");
                        if(x.Stats is {} stats) foreach(int i in new[]{2,3,4,5,6,7,23,24})
                            if(stats[i]!=0) effects.Add((i<6?Names[i-2]:i==6?"Loot":i==7?"All":i==23?"Luck":"Crit")+$" {stats[i]:+0.#%;-0.#%}");
                        if(notes.TryGetValue(x.Key,out var note)) {
                            effects.Add(note);
                            if(x.A!=0 || x.B!=0 || x.C!=0 || x.D!=0) effects.Add($"A/B/C/D = {x.A:g}/{x.B:g}/{x.C:g}/{x.D:g}");
                        }
                        Line($"| {Id(x.Key)} | {r.Power:0.##} | {r.Gcd/1000:g} / {r.Cd/1000:g} | {value} | {string.Join(" · ",effects)} |");
                    }
                    Row(a,$"{dps:F1}");
                    foreach(var (gem,delta) in gems.Where(g=>g.gem.Key.StartsWith(a.Key+"_")).OrderBy(g=>g.gem.Key))
                        Row(gem,PreviewLabel(gem,new(0,0,0,[]),new(delta,0,0,[]),null,1,false)=="Random DPS"?"Random":delta.ToString("+0.0;-0.0;0.0"));
                }
                Line();
            }
        } finally { CultureInfo.CurrentCulture=previous; }
    }
}
