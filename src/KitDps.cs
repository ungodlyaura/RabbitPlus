using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

namespace RabbitSteel.ShopReroll;

// Only managed values cross into the simulator. No game RNG, scripts or inventory writes.
internal record Attack(string Key, double Damage, double Gcd, double Cd=0, int Hits=1,
    double Luck=0, double A=0, double B=0, double Duration=0, int Stock=1,
    string Description="", double[]? Stats=null, double C=0, int ChargeType=1, double Status=0, int CdType=0,long Gold=0,double HiddenMs=0,double LevelFactor=1,double D=0,bool Permanent=false) {
    public bool Potion=>Key.StartsWith("pt_",StringComparison.Ordinal);
    public int Slot {
        get {
            var parts=Key.Split('_');
            return parts.Length>=3 && parts[0]=="mv" && int.TryParse(parts[2],out int slot) && slot is >=0 and <4 ? slot : -1;
        }
    }
}
internal static partial class KitDps {
    public static Dictionary<string,string> ReadTemplates(string folder) {
        Dictionary<string,string> result=new();
        foreach(string type in new[]{"Move","Item","Potion"}) {
            using var csv=new TextFieldParser(Path.Combine(folder,$"Descriptions_{type}.csv"));
            csv.SetDelimiters(",");
            while(!csv.EndOfData) {
                var row=csv.ReadFields();
                if(row is {Length:>=3} && row[1]=="0") result[row[0]]=row[2].Replace("{","").Replace("}","");
            }
        }
        return result;
    }
    public static Attack[] Equip(Attack[] current,Attack offer,bool held) {
        if(held) return current;
        if(offer.Slot<0) return [..current,offer];
        var next=current.ToArray();
        next[offer.Slot]=offer;
        return next;
    }
    public static string Delta(Attack x,double change) {
        if(Math.Round(change)==0 && x.Key is "it_winged_cap" or "it_greysteel_shield") return "";
        bool damage=x.Key is "pt_luck" or "pt_haste" or "pt_time" or "pt_primary" or "pt_secondary" or "pt_special" || x.Damage>0 || x.Stats?.Any(v=>v!=0)==true || x.Slot>=0 ||
            Regex.IsMatch(x.Description,@"(?i)damage|cooldown|GCD|buff|charge|reset|chance|luck|ability|abilities|primary|secondary|defensive|special|strength|attack|critical|\[(HASTE|WARCRY|ELEGY|SUPER|VANISH|FLASH|QUICKDRAW|ASTRA|WAVESTRIKE|STILLNESS|CURSE|BURN|SAP|BLEED|POISON|SPARK|FREEZE|DEEPFREEZE|DECAY|PAINT|GHOSTFLAME|FLOW|REPEAT|BLACKSTRIKE)");
        return Math.Round(change)==0 && !damage ? "" : Math.Round(change).ToString("+0;-0;+0")+" dps";
    }
    internal static string PreviewLabel(Attack offer,Projection before,Projection after,
        Projection? single,double level,bool outgoing) {
        // Only equipped moves get a standalone value. A gem is a replacement.
        if(single==null && offer.Key is "mv_shadow_2_emerald" or "mv_gunner_1_opal" or "mv_gunner_3_opal" or "mv_gunner_3_garnet")
            return "Random DPS";
        string personal=single==null?Delta(offer,(after.Dps-before.Dps)*level):$"{Math.Round(single.Dps*level):0} dps";
        double assist=Math.Round(single?.AllyDps??(after.AllyDps-before.AllyDps));
        if(!outgoing || assist==0) return personal;
        string line=assist.ToString("+0;-0;0")+" assist dps";
        return personal.Length>0?personal+"  "+line:line;
    }
    static readonly string[] Names=["Primary","Secondary","Special","Defensive"];
    sealed class Rule(Attack source) {
        public readonly Attack Item=source;
        public double Power=source.Damage*Math.Max(1,source.Hits), Cd=source.Cd, Gcd=source.Gcd;
        public int Trigger=-1, After=-1, Reset=-1, Charge=-1, Count=1;
        public bool Automatic, ManualBlocked, Disabled, Random, Shackles, ResetsGcd, Restore, Threshold, Dark;
        public int DarkGain, ResetBy, ChargeCount=1;
        public string Buff="";
        public double BonusLuck,Chance=source.Luck,Duration=source.Duration,Start,ActiveBonus;
        public bool HasHaste,HasVanish,OnlyAfterSpecial,ForceCrit,CritBuff,CritAfter,Snare,SingleField,Generates,RunGcd;
        public double Ramp, Critical=1.75, BurnDelay, Dot, Bleed;
        public bool NoCrit,ReduceSpecial,Opening,Increasing;
        public int ChargeTier=1, DamageSlot=-1;
        public bool NoLuck,NoCharge,NoReset,SelfReset;
        public double Freeze,DeepFreeze,Ghost,Paint;
        public bool Invincible,Erases,Smite,Shadowcry,TimedDamage,DualCharge;
        public bool Has(string word)=>Item.Description.Contains(word,StringComparison.OrdinalIgnoreCase);
    }
    // Tests exercise the same compiled modifiers and scheduling loop as the preview.
    internal static (double Cd,double Gcd,bool Disabled)[] Timings(Attack[] kit) =>
        Compile(kit).Select(r=>(r.Cd,r.Gcd,r.Disabled)).ToArray();

    internal static void SampleCasts(Attack[] kit,int policy,int seed,int duration,Action<int,double> record) =>
        Run(Compile(kit),policy,seed,0,false,default,duration,observe:record);

    static Rule[] Compile(Attack[] kit) {
        var rules=kit.Select(x=>new Rule(x)).ToArray();
        for(int i=0;i<rules.Length;i++) {
            var r=rules[i]; var x=r.Item;
            bool loot=i>=4;
            if(r.Has("[BURN-") && x.Damage>0) r.BurnDelay=x.Duration;
            r.Smite=r.Has("[SMITE-");
            r.Shadowcry=r.Has("[SHADOWCRY]");
            r.TimedDamage=r.Has("over [VAR1_SECONDS]");
            r.DualCharge=r.Has("Primary and Special");
            r.Invincible=!loot && r.Has("invulnerability") && !r.Has("No longer grants invulnerability")
                && !r.Has("no longer deals damage or grants invulnerability") && x.Key!="mv_shadow_0_ruby";
            if(!loot && r.Has("no longer has a GCD")) r.Gcd=0;
            r.Erases=r.Has("erase") && (r.Has("projectile") || r.Has("bullet"));
            r.NoCrit=r.Has("cannot hit for critical");
            r.Increasing=x.Key=="it_tiny_hourglass";
            r.Opening=r.Has("at the beginning of the fight") || r.Has("at the beginning of each fight");
            r.ReduceSpecial=r.Has("Reduces the cooldown of your Special by [VAR1_SECONDS]");
            r.ChargeTier=r.Has("[OMEGACHARGE")?4:r.Has("[ULTRACHARGE")?3:r.Has("[SUPERCHARGE")?2:1;
            r.Snare=r.Has("[SNARE-") || r.Has("[SNARE2-");
            r.NoCharge=r.Has("can no longer be charged") || r.Has("cannot gain [CHARGE]");
            r.NoReset=r.Has("cannot be reset") || r.Has("can no longer be reset") || r.Has("can't be reset");
            r.SelfReset=r.Has("of instantly resetting") || r.Has("of resetting instantly");
            r.SingleField=x.Key is "mv_druid_1" or "mv_druid_1_sapphire" or "mv_druid_1_garnet" || r.Has("Only one such field");
            r.Generates=r.Has("uses every time you use") || x.Key=="mv_defender_2_emerald";
            r.RunGcd=r.Has("runs your GCD for");
            if(r.Has("Starts battle on cooldown") || r.Has("Starts battles on cooldown") || r.Has("Starts fights on cooldown")) r.Start=r.Cd;
            r.HasHaste=r.Has("[HASTE");
            r.HasVanish=r.Has("[VANISH]") && !r.Has("will not break");
            r.OnlyAfterSpecial=r.Has("Only usable directly after using your Special");
            r.Shackles=r.Has("Activates [SHACKLES]");
            r.Random=r.Has("[LUCK] chance");
            r.ResetsGcd=r.Has("resets your GCD");
            r.Restore=r.Has("Restores one usage");
            r.Threshold=r.Has("or less on its cooldown");
            r.Dark=r.Has("Hits twice when you have [DARKSPELL]");
            if(r.Has("resetting when your Primary")) r.ResetBy=1;
            if(r.Has("resetting every time your Primary or Secondary") || x.Key=="mv_dancer_2_sapphire") r.ResetBy=3;
            if(r.Has("more damage if the enemy is facing away")) r.Power*=1+x.A;
            if(r.Has("[VAR0_TIMES]") && !r.Has("your Primary [VAR0_TIMES]") && x.A is >1 and <=100 && x.Hits<=1 &&
                Regex.IsMatch(x.Description,@"damage[^.#]*\[VAR0_TIMES\]|\[VAR0_TIMES\][^.#]*damage"))
                r.Power=x.Damage*x.A;

            if(r.Dark) r.Power=x.Damage;
            if(r.Snare) r.Cd=Math.Max(r.Cd,r.Duration);
            if(r.Has("no longer deals damage") || r.Has("no longer deals any damage")) r.Power=0;
            if(r.Has("cooldown resets if you hit")) r.Cd=0;
            foreach(var buff in new[]{"WARCRY","HASTE","SUPER","VANISH","BERSERK","CURSE","SHADOWCURSE","ASTRA","STILLNESS","HEX","QUICKDRAW","ELEGY","WAVESTRIKE","LUCKY","FLASH-STR","FLASH-INT","FLASH-DEX","FLASH-CHR"})
                if(r.Has("["+buff+"]") || r.Has("["+buff+"-")) r.Buff=buff;
            for(int j=0;j<4;j++) {
                string name=Names[j];
                if(r.Has("reset your "+name)||r.Has("resets your "+name)||r.Has("resetting your "+name)||r.Has("resets "+name+" cooldown")
                   ||r.Has("Restores one usage of your "+name)) r.Reset=j;
                if(r.Has("CHARGE] your "+name)||r.Has("CHARGES] your "+name)) {
                    r.Charge=j;
                    if(r.Has(name+" [VAR1_TIMES]")) r.ChargeCount=Math.Clamp((int)x.B,1,10);
                    if(r.Has(name+" [VAR0_TIMES]")) r.ChargeCount=Math.Clamp((int)x.A,1,10);
                }
                if(r.Has("your "+name+" becomes permanently unusable")||x.Key!="it_hells_codex" && r.Has("Disables your "+name)) rules[j].ManualBlocked=true;
                if(!loot || x.Potion) continue;
                if(r.Has("directly after your "+name)) r.After=j;
                if(Regex.IsMatch(x.Description,@"(?i)(us(?:e|ing) (?:your )?|your )"+name+@" (?:will|has|deals damage|additionally|directly|to |,)|us(?:e|ing) your "+name+@"[, .]"))
                    r.Trigger=j;
                if(r.Has(name+"'s cooldown by [VAR0_SECONDS]") && rules[j].Cd>0) rules[j].Cd=Math.Max(100,rules[j].Cd-x.A);
                if(r.Has(name+"'s cooldown becomes [VAR0_SECONDS]") && !r.Has("[VAR0_SECONDS] longer")) rules[j].Cd=x.A;
                if(r.Has("Your "+name+" deals") && r.Has("Its GCD is increased")) rules[j].Gcd+=x.B;
            }
            if(r.After>=0) for(int k=0;k<4;k++)
                if(r.Has("use your "+Names[k]+" directly after")) r.Trigger=k;
            if(r.Threshold && r.Has("your Defensive")) r.Reset=3;
            if(r.Reset>=0 && (r.Has("[CHARGES] it") || r.Has("[CHARGE] it") || r.Has("[SUPERCHARGE] it") || r.Has("[SUPERCHARGES] it") || r.Has("[OMEGACHARGE] it"))) r.Charge=r.Reset;
            switch(x.Key) {
                // Automatic hotbar skills use the auto-use path, which does not
                // check the manual cross-out. Event skills wait for their trigger.
                case "mv_ancient_1_emerald": case "mv_ancient_2_emerald":
                case "mv_defender_1_emerald":
                case "mv_spsword_1_emerald":
                    r.Automatic=true; r.Gcd=0; break;
                case "mv_assassin_1_sapphire": case "mv_defender_2_sapphire": case "mv_pyro_0_emerald":
                    r.Automatic=true; r.Gcd=0; r.Cd=0;
                    if(i==0) r.Reset=-1;
                    r.Count=(int)Math.Clamp(i==1?x.C:i==2?x.B:1,1,1000); break;
                case "mv_bruiser_0_garnet": r.Reset=2; break;
                case "mv_bruiser_1_emerald":
                    r.Disabled=true;
                    foreach(var move in rules.Take(4)) if(move.Gcd>0) move.Gcd=x.A;
                    break;
                case "mv_bruiser_0_sapphire": r.Power*=1+x.B; break;
                case "mv_bruiser_3_ruby": r.ChargeCount=2; break;
                case "mv_bruiser_2_emerald": r.Buff="ABYSSRAGE"; break;
                case "mv_hammer_0_sapphire": r.Disabled=true; break;
                case "mv_hammer_1_ruby": r.Power=0; break;
                case "mv_hammer_2_emerald":
                    r.Disabled=true;
                    foreach(var move in rules.Take(4)) if(move.Gcd>x.A) move.Gcd=x.B;
                    break;
                case "mv_hammer_3_emerald": r.Power=0; break;
                case "mv_assassin_0_opal": r.Reset=2; break;
                case "mv_assassin_1_ruby": r.Power=x.Damage; break;
                case "mv_assassin_2_emerald": case "mv_assassin_3_ruby":
                    r.HasVanish=false; r.Buff=""; break;
                case "mv_assassin_3_emerald": case "mv_pyro_3_sapphire":
                    r.HasVanish=false; r.Buff="GHOST"; break;
                case "mv_pyro_3_garnet": r.Reset=r.Charge=0; break;
                case "mv_pyro_3_opal": r.Reset=r.Charge=0; break;
                case "mv_dancer_2_sapphire": case "mv_spsword_2_emerald": r.Cd=0; break;
                case "mv_dancer_3_sapphire": case "mv_dancer_3_opal": r.Buff="WARCRY"; break;
                case "mv_dancer_1_opal": case "mv_dancer_1_garnet": r.Reset=-1; break;
                case "mv_dancer_1_emerald": r.Reset=-1; r.Automatic=true; r.Gcd=0; break;
                case "mv_dancer_0_opal": r.Charge=1; r.ChargeTier=1; r.ChargeCount=Math.Max(1,(int)x.B); break;
                case "mv_sniper_1_sapphire": r.Power=x.Damage; break;
                case "mv_sniper_0_opal": r.Reset=2; r.Restore=true; break;
                case "mv_sniper_0_garnet": r.Cd=0; break;
                case "mv_sniper_1_emerald": r.Charge=-1; break;
                case "mv_sniper_1_garnet": r.Reset=r.Charge=2; r.Restore=true; break;
                case "mv_gunner_3_ruby": rules[2].Cd+=x.B; rules[2].NoReset=true; break;
                case "mv_gunner_3_sapphire": rules[2].Power*=2; break;
                case "mv_spsword_3_garnet": r.Buff="ANTIHEX"; break;
                case "mv_spsword_3_opal": r.Buff="SHADOWCURSE"; break;
                case "mv_spsword_3_emerald": r.Buff="HEX"; r.Dot=x.Status; break;
                case "mv_druid_0_emerald":
                    r.Power=x.Damage*Math.Max(1,x.B); break;
                case "mv_druid_1_ruby":
                    r.SingleField=false;
                    r.Power=x.Damage;
                    break;
                case "mv_druid_3_ruby":
                    // Standing still earns a stock. This is not a cooldown.
                    r.Start=x.B; r.Cd=0; break;
                case "mv_druid_3_emerald": r.Disabled=true; break;
                case "mv_druid_1_emerald": r.Dot=x.Status; break;
                case "mv_ancient_0_garnet": r.Reset=1; r.Restore=true; break;
                case "mv_ancient_1_ruby": r.Invincible=false; break;
                case "mv_ancient_3_emerald":
                    // Only the pet's protection is bound to Special. The jump and
                    // Secondary refill require a real Defensive activation.
                    r.Invincible=r.Erases=false;
                    rules[2].Invincible=rules[2].Erases=true; break;
                case "mv_shadow_2_ruby": r.Reset=r.Charge=2; break;
                case "mv_shadow_1_garnet": r.Reset=r.Charge=-1; break;
                case "mv_defender_0_opal": r.ChargeTier=1; break;
                case "mv_wizard_1_sapphire": r.Disabled=true; r.Charge=-1; break;
                case "mv_wizard_1_garnet": r.Reset=r.Charge=2; break;
                case "mv_wizard_1_emerald": r.Charge=0; r.ChargeCount=Math.Max(1,(int)x.A); r.DualCharge=true; break;
                case "mv_wizard_0_ruby": r.Reset=3; r.Restore=true; break;
                case "mv_wizard_2_opal": case "mv_wizard_2_emerald": r.ResetBy=0; r.Random=false; break;
                case "mv_wizard_2_ruby": r.ResetBy=8; r.Random=false; break;
                case "mv_wizard_3_ruby": r.Buff="NOVA"; break;
                case "mv_wizard_3_opal": r.Buff="REPEAT"; break;
                case "mv_wizard_3_sapphire": r.Buff="GHOST"; r.HasVanish=false; break;
                case "mv_gunner_1_sapphire": rules[0].Gcd=x.A; rules[0].Power+=x.B; break;
                case "mv_gunner_1_ruby": rules[0].Gcd+=x.A; rules[0].Power*=2; break;
                case "mv_gunner_0_garnet": case "mv_gunner_0_sapphire": r.Power=x.Damage*Math.Max(1,x.B); break;
                case "mv_gunner_1_garnet": case "mv_gunner_3_emerald": r.Power=0; break;
                case "mv_assassin_0_emerald": r.HasVanish=false; r.Buff=""; break;
                case "mv_assassin_1_emerald": case "mv_assassin_1_opal": r.Disabled=true; break;
                case "mv_assassin_3_opal": case "mv_hblade_3_opal": r.Power=kit[2].Damage; break;
                case "mv_defender_1_opal": r.Power=kit[2].Damage*.5; break;
                case "mv_hblade_1_opal": r.Reset=2; break;
                case "mv_sniper_0_sapphire":
                    foreach(var move in rules.Take(4)) if(move.Gcd>0) move.Gcd=Math.Max(300,move.Gcd-x.A);
                    break;
            }
            if(!loot) continue;
            if(x.Potion) {
                // Potion damage occurs once, at the indicated offset. Passive potions
                // contribute through stats and must never fire as autonomous loot.
                r.Trigger=-2;
                if(!x.Permanent && x.Key is ("pt_fire" or "pt_night")) {
                    r.Trigger=-1; r.Start=x.Cd; r.Opening=true;
                }
                continue;
            }
            if(x.Key is "it_sand_shovel" or "it_saltwater_staff" or "it_large_umbrella" or "it_onepiece_swimsuit") {
                r.Trigger=x.Key switch {"it_sand_shovel"=>1,"it_saltwater_staff"=>2,"it_large_umbrella"=>3,_=>10};
            }
            if(r.Has("Every [VAR0] times you use")) {
                r.Count=Math.Max(1,(int)x.A);
                if(r.Has("times you use an ability")) r.Trigger=4;
                else for(int k=0;k<4;k++) if(r.Has("times you use your "+Names[k])) r.Trigger=k;
            }
            if(r.Has("additional [VAR0] blows")) r.Power=x.Damage*Math.Max(1,x.A);
            if(r.Has("reset its cooldown") && r.Trigger>=0) r.Reset=r.Trigger;
            switch(x.Key) {
                case "it_bloodhound_greatsword": r.Bleed=x.Status; break;
                case "it_coldsteel_shield": r.Trigger=3; r.Freeze=x.Status; break;
                case "it_palette_shield": r.Trigger=3; r.Paint=x.Status; break;
                case "it_lullaby_harp": r.Reset=3; break;
                case "it_spear_of_remorse": case "it_staff_of_sorrow": r.Trigger=18; break;
                case "it_brightstorm_spear": case "it_darkstorm_knife":
                    r.DamageSlot=x.Key=="it_brightstorm_spear"?0:1;
                    r.Trigger=r.DamageSlot; r.Random=true; break;
                case "it_blackwing_staff": case "it_curse_talon": case "it_raven_grimoire":
                    r.Trigger=x.Key=="it_blackwing_staff"?0:x.Key=="it_curse_talon"?1:2; r.Buff="CURSE"; break;
                case "it_obsidian_hairpin": r.Trigger=8; r.Reset=2; break;
                case "it_crowfeather_hairpin": case "it_redblack_ribbon":
                    r.Trigger=17; r.Reset=x.Key=="it_redblack_ribbon"?3:2; break;
                case "it_iron_pickaxe": r.Trigger=r.DamageSlot=0; break;
                case "it_rockdragon_mail": r.Trigger=3; r.Buff="DRAGONSKIN"; break;
                case "it_kappa_shield": rules[3].Cd=Math.Max(100,rules[3].Cd-x.A); break;
                case "it_feathered_overcoat": rules[3].Disabled=true; break;
                case "it_caramel_tea": r.Opening=true; r.Buff="ELEGY"; break;
                case "it_reflection_shield": r.Trigger=9; r.Buff="COUNTER"; break;
                case "it_wind_spear": case "it_rain_spear":
                    r.Trigger=16;
                    if(x.Key=="it_wind_spear") r.Power=150;
                    break;
                case "it_blacksteel_buckler": r.Trigger=3; r.Buff="COUNTER"; rules[3].Cd=Math.Max(100,rules[3].Cd-x.B); break;
                case "it_battlemaiden_armor": r.Trigger=3; break;
                case "it_firststrike_bracelet": r.Trigger=1; r.Buff="BLACKSTRIKE"; break;
                case "it_waterfall_polearm": r.Trigger=0; r.Buff="FLOW0"; break;
                case "it_vorpal_dao": r.Trigger=1; r.Buff="FLOW1"; break;
                case "it_watermage_pendant": r.Trigger=-1; r.Buff="FLOW2"; break;
                case "it_raindrop_earrings": r.Trigger=-1; r.Buff="REPEAT"; break;
                case "it_glacier_spear": case "it_frost_dagger": case "it_frozen_staff":
                    r.Trigger=x.Key=="it_glacier_spear"?0:x.Key=="it_frost_dagger"?1:2; r.Freeze=x.Status; break;
                case "it_polar_coat": case "it_icicle_earrings": r.Trigger=x.Key=="it_polar_coat"?8:10; r.DeepFreeze=x.Status; break;
                case "it_snow_boots": r.Trigger=-1; r.Start=x.A; r.Cd=1000; r.Freeze=x.Status; break;
                case "it_winter_hat": r.Trigger=14; r.Freeze=x.Status; break;
                case "it_giant_paintbrush": case "it_sewing_sword": case "it_sketchbook":
                    r.Trigger=x.Key=="it_giant_paintbrush"?0:x.Key=="it_sewing_sword"?1:2; r.Paint=x.Status; break;
                case "it_ghost_spear": case "it_phantom_dagger": case "it_cursed_candlestaff":
                    r.Trigger=x.Key=="it_ghost_spear"?0:x.Key=="it_phantom_dagger"?1:2;
                    rules[r.Trigger].Power=x.A*rules[r.Trigger].Item.Hits; r.Ghost=x.Status; break;
                case "it_maid_outfit": case "it_calling_bell": r.Trigger=x.Key=="it_maid_outfit"?8:-1; r.Ghost=x.Status; break;
                case "it_lost_pendant": r.Trigger=10; r.Dot=x.Status; break;
                case "it_compound_gloves": r.Trigger=15; r.Dot=x.Status; break;
                case "it_blood_vial": r.Opening=true; r.Trigger=-1; break;
                case "it_vampiric_dagger": case "it_leech_staff": case "it_bloody_bandage":
                    r.Trigger=x.Key=="it_leech_staff"?0:x.Key=="it_vampiric_dagger"?1:3;
                    r.Bleed=x.Status; break;
                case "it_ivy_staff": case "it_bluebolt_staff": r.Trigger=0; r.Dot=x.Status; break;
                case "it_snakefang_dagger": case "it_lapis_sword": r.Trigger=1; r.Dot=x.Status; break;
                case "it_deathcap_tome": case "it_shockwave_tome": r.Trigger=2; r.Dot=x.Status; break;
                case "it_chemists_coat": r.Trigger=3; r.Dot=x.Status; break;
                case "it_spiderbite_bow": r.Dot=x.Status; break;
                case "it_poisonfrog_charm": r.Dot=x.Status; r.Opening=true; break;
                case "it_staticshock_earrings": case "it_blackbolt_ribbon": case "it_battery_shield": case "it_raiju_crown":
                    r.Trigger=13; r.Count=Math.Max(1,(int)x.A);
                    if(x.Key=="it_raiju_crown") r.Dot=x.Status;
                    if(x.Key=="it_battery_shield") r.Reset=3;
                    break;
                case "it_golden_katana": case "it_sparrow_feather": r.Trigger=12; break;
                case "it_volcano_spear": rules[0].BurnDelay=x.Duration; break;
                case "it_reddragon_blade": rules[1].BurnDelay=x.Duration; break;
                case "it_meteor_staff": rules[2].BurnDelay=x.Duration; break;
                case "it_bloodflower_brooch": r.Trigger=4; r.Power=x.Damage*Math.Max(1,x.A); break;
                case "it_thunderclap_gloves": case "it_spark_of_determination": r.Trigger=4; break;
                case "it_storm_petticoat": case "it_cavers_cloak": r.Trigger=8; break;
                case "it_spiked_shield": r.Trigger=9; break;
                case "it_crown_of_storms": case "it_colorful_earrings": case "it_ninja_robe": r.Trigger=10; break;
                case "it_gemini_necklace": r.Trigger=11; break;
                case "it_shinsoku_katana": r.Trigger=rules[0].Gcd>0?0:-2; break;
                case "it_sharpedged_shield": r.Trigger=3; r.Power=x.Damage*Math.Max(1,x.B); break;
                case "it_crown_of_swords": r.Trigger=7; r.Count=Math.Max(1,(int)x.A); break;
                case "it_pajama_hat": r.Trigger=-2; break;
                // Add to base cooldowns before applying cooldown reductions.
                case "it_occult_dagger": case "it_tactician_rod": rules[1].Cd+=x.B; break;
                case "it_teacher_knife": rules[0].Cd+=x.B; break;
                case "it_grandmaster_spear": rules[2].Cd+=x.B; break;
                case "it_lancer_gauntlets": rules[0].Cd+=x.B; rules[1].Cd+=x.B; break;
                case "it_smoke_shield": r.Trigger=3; r.Buff="GHOST"; r.Start=x.B; break;
                case "it_abyss_artifact": r.Trigger=3; r.Start=x.A; break;
                case "it_stonebreaker_staff": rules[2].Cd+=x.A; break;
                case "it_sun_sword": case "it_night_sword": case "it_memory_greatsword": r.Trigger=-1; break;
                case "it_lion_charm": case "it_blackhole_charm": case "it_crown_of_love": r.Trigger=6; break;
                case "it_reaper_cloak": r.Trigger=3; r.Power=x.Damage*Math.Max(1,x.A); break;
                case "it_dragonhead_spear": case "it_vega_spear": rules[0].Cd+=x.B; break;
                case "it_throwing_dagger": r.Trigger=-1; break;
                case "it_nova_crown": rules[2].Cd=x.A; r.Reset=r.Charge=2; r.Trigger=-1; break;
                case "it_nightingale_gown": r.Charge=2; r.ChargeTier=4; r.Trigger=-1; break;
                case "it_stuffed_rabbit": case "it_garnet_staff": r.Trigger=2; r.Invincible=true; break;
                case "it_peridot_rapier": r.Trigger=1; r.Invincible=true; break;
                case "it_iron_grieves": r.Trigger=-1; r.Invincible=true; r.Reset=3; break;
                case "it_stormdance_gown": r.Trigger=13; r.Count=Math.Max(1,(int)x.A); r.Invincible=true; break;
                case "it_moss_shield": r.Trigger=r.Reset=3; break;
                case "it_necronomicon": r.Trigger=r.Reset=r.Charge=2; break;
                case "it_spinning_chakram": r.Trigger=4; r.Count=Math.Max(1,(int)x.A); r.Power=x.Damage*Math.Max(1,x.B); break;
                case "it_jesters_hat": r.Trigger=5; break;
                case "it_windbite_dagger":
                    rules[1].Gcd=x.A;
                    if(x.Stats is not {Length:>3} || x.Stats[3]==0) rules[1].Power*=1-x.B;
                    break;
                case "it_twinstar_earrings": rules[0].Gcd=rules[1].Gcd=x.A; break;
                case "it_amethyst_bracelet": foreach(var skill in rules) skill.Power*=1+x.A; break;
                case "it_haste_boots": foreach(var skill in rules.Where(s=>s.Gcd>0)) skill.Gcd=x.A; break;
                case "it_tough_gauntlet": foreach(var skill in rules.Where(s=>s.Gcd>0)) skill.Gcd+=x.B; break;
                case "it_hexed_blindfold": foreach(var skill in rules.Where(s=>s.Gcd>0)) skill.Gcd=Math.Max(100,skill.Gcd-x.A); break;
            }
            if(r.Trigger<0 && r.Cd>0 && !r.Has("Every [CD]") && !r.Has("standing still") && !r.Has("stand still")) {
                r.Trigger=-2;
            }
        }
        // Identical applications of one persistent status share one timer.
        // Direct damage from independent equipment copies still fires normally.
        var statusKeys=new HashSet<string>();
        foreach(var r in rules.Skip(4)) {
            if(r.Item.Key is "it_volcano_spear" or "it_reddragon_blade" or "it_meteor_staff") {
                r.Trigger=-2; r.Power=0; r.BurnDelay=0;
            }
            if(!statusKeys.Add(r.Item.Key)) {
                r.Dot=r.Bleed=r.Ghost=r.Paint=0;
                if(r.Power==0 && r.Item.Key is "it_ivy_staff" or "it_deathcap_tome" or "it_chemists_coat" or "it_snakefang_dagger")
                    r.Trigger=-2;
            }
        }
        // Resolve fixed cooldowns before reductions, then evaluate cooldown-dependent strength.
        foreach(var r in rules) {
            int luckCopies=0;
            foreach(var x in kit) {
                if(x.Key=="mv_pyro_1_garnet" && r.Cd>0 && !r.Item.Potion) r.Cd+=x.A;
                if(x.Key=="pt_haste" && r.Gcd>0) r.Gcd=Math.Max(100,r.Gcd*(1-x.A));
                if(!x.Permanent && x.Key=="pt_time" && (r==rules[2] || r==rules[3]) && r.Cd>0) r.Cd=Math.Max(100,r.Cd-x.A);
                if(x.Key=="pt_experiment") r.NoCrit=true;
                if(x.Key=="it_kyou_no_omikuji") r.NoLuck=true;
                if(x.Key=="it_queens_crown") r.BonusLuck+=(kit[0].Gold>=x.A?.10:0)+(kit[0].Gold>=x.B?.20:0);
                if(x.Key=="it_lonesome_pendant" && r.Cd>=x.A && r.Cd>0 && x.B>0) r.Cd=x.B;
                if(x.Key=="it_timemage_cap" && r.Cd>0 && r.Cd<=x.A) r.Cd=x.B;
                if(x.Key=="it_quartz_shield" && r.Cd>0)
                    r.Cd=r==rules[3]?r.Cd+x.A:Math.Max(100,r.Cd-x.B);
                if(!r.Item.Potion && r.Cd>0 && (x.Key=="it_pajama_hat" && (r==rules[3] || r.Item.Slot<0) ||
                   x.Key is "it_mermaid_scale" or "mv_dancer_2_opal" or "mv_wizard_2_opal"))
                    r.Cd=Math.Max(100,r.Cd-x.A);
                if(x.Key=="it_mermaid_scale" && !r.Item.Potion && r.Cd>0) r.Start=x.B;
                if(x.Key=="it_redwhite_ribbon") r.Duration*=1+x.A;
                if(x.Key=="it_shrinemaidens_kosode") r.ActiveBonus+=x.A;
                if(x.Stats is {Length:>24} crit) r.Critical+=crit[24];
                if(x.Key=="it_greatsword_pendant" && r.Item.Slot<0 || r.Has("always deal critical damage") && r.Item.Key!="it_greatsword_pendant") r.ForceCrit=true;
                if(x.Key=="it_hooked_staff" && r==rules[2]) r.CritBuff=true;
                if(x.Key=="it_springloaded_scythe" && r==rules[0] || x.Key=="it_hidden_blade" && r==rules[1]) r.CritAfter=true;
                if(x.Stats is {Length:>23} stats) r.BonusLuck+=x.Permanent && x.Key=="pt_luck"?.1*PotionRules.Next(luckCopies++):stats[23];
            }
            if((r==rules[2] || r==rules[3]) && r.Cd>0)
                r.Cd=Math.Max(100,r.Cd-1500*PotionRules.Total(kit.Count(x=>x.Permanent && x.Key=="pt_time")));
            if(r.ManualBlocked && !r.Automatic) r.Disabled=true;
            if(r.Item.Key=="mv_druid_2_emerald") r.Cd=r.Item.Cd;
            if(r.Item.Key=="mv_druid_3_ruby") { r.Start=r.Item.B; if(r.Start<=0) r.Disabled=true; }
            if(kit.Take(4).Any(m=>m.Description.Contains("% chance triggers no longer happen",StringComparison.OrdinalIgnoreCase))) r.NoLuck=true;
            if(r.Has("unaffected by loot that changes the cooldown")) {
                r.Cd=r.Item.Cd;
                r.Start=r.Has("Starts battles on cooldown")?r.Cd:0;
            }
            r.Chance+=r.BonusLuck;
            if(r.Item.Key=="it_tidal_greatsword") {r.Cd=rules.Where(z=>z!=r).Max(z=>z.Cd);r.Trigger=-1;}
        }
        foreach(var x in kit) {
            double Cap(double amount)=>Math.Clamp(amount,0,x.B>0?x.B:double.MaxValue);
            switch(x.Key) {
                case "it_obsidian_rod": rules[2].Power=Cap(rules.Sum(s=>s.Cd)*x.A/1000); break;
                case "it_timespace_dagger": rules[1].Power=Cap((rules[2].Cd+rules[3].Cd)*x.A/1000); break;
                case "it_darkglass_spear": rules[0].Power=Cap(rules[2].Cd*x.A/1000-kit[1].Damage); break;
            }
        }
        foreach(var r in rules)
            if(r.Item.Key=="it_comforting_coat") r.Power*=rules.Count(z=>!z.Item.Potion && z.Cd>0);
        int strongest=Array.FindIndex(kit,x=>x.Damage==kit.Take(4).Max(y=>y.Damage));
        int damagingLoot=rules.Skip(4).Count(r=>!r.Item.Potion && (r.Power>0 || r.Dot>0 || r.Ghost>0 || r.Paint>0 || r.Freeze>0 || r.DeepFreeze>0 || r.Has("[BURN-") || r.Has("[BLEED")));
        for(int i=0;i<rules.Length;i++) {
            var r=rules[i];
            if(r.Item.Key=="mv_druid_3_ruby") r.Power=kit[0].Damage*r.Item.A;
            // Hammermaid copies a weapon's modified strength per strike.
            // Do not copy its hit count, on-hit effects or its GCD.
            int source=r.Item.Key.StartsWith("mv_hammer_") && r.Has("instead uses") ?
                (r.Has("instead uses your Primary")?0:1) : -1;
            if(source>=0) r.Power=kit[source].Damage*Math.Max(1,r.Item.A);
            int damageSlot=source>=0?source:i;
            double bonus=0,flat=0;
            foreach(var x in kit) {
                if(x.Key!="it_heavens_codex" && x.Stats is {Length:>=8} stats)
                    bonus+=stats[2+Math.Min(damageSlot,4)]+stats[7];
                if(x.Key is "mv_hblade_3_emerald" or "mv_wizard_3_emerald" or "mv_dancer_3_emerald" or "mv_hammer_3_emerald"
                    && i<4 && !(x.Stats is {Length:>7} st && (st[7]!=0 || st[2+damageSlot]!=0))) bonus+=x.A;
                if(x.Key=="it_stoneplate_armor") bonus+=.2;
                if(x.Key=="it_strawberry_cake") bonus+=x.B*x.C;
                if(x.Key=="it_royal_staff" && damageSlot==2 && x.B>0) bonus+=x.A*Math.Floor(kit[0].Gold/x.B);
                if(x.Key=="it_venom_hood") {
                    if(i<4) flat+=x.A;
                    if(r.Dot>0) r.Dot+=x.B;
                    if(r.Bleed>0) r.Bleed+=x.B;
                }
                if(x.Key=="it_snipers_eyeglasses" || x.Key=="it_nightguard_gloves" && i==strongest) bonus+=x.A;
                if(x.Key=="it_darkmage_charm" && damageSlot==2) bonus+=x.B;
                if(x.Key=="it_pyrite_earrings") bonus+=x.A+x.B*damagingLoot;
                if(x.Key=="mv_assassin_1_emerald" && i!=1) {
                    flat+=x.A;
                    if(r.Dot>0) r.Dot+=x.A;
                    if(r.Bleed>0) r.Bleed+=x.A;
                }
                if(x.Key=="it_eaglewing_charm" && i<4) flat+=x.A;
                if(x.Key=="it_kunoichi_hood") flat+=i<4?x.A:x.B;
                if(x.Key=="it_shadow_bracelet" && r.Item.Hits>1) flat+=x.A;
                if(x.Key=="it_ruby_circlet" && damageSlot==2) bonus+=x.A;
                if(x.Key=="it_gladiator_helmet" && r.Cd>0) bonus+=x.A;
                if(x.Key=="it_pocketwatch" && i<4 && r.Gcd>0 && r.Gcd<=x.A) bonus+=x.B;
                if(x.Key=="it_sacredstone_charm" && i<4 && r.Gcd>0 && r.Gcd>=x.A) bonus+=x.B;
            }
            if(r.Power>0) {
                double basis=r.Power+flat*r.Item.Hits;
                if(r.Item.Key=="mv_ancient_2_opal") r.Ramp=basis*r.Item.B;
                r.Power=basis*Math.Max(0,1+bonus);
                foreach(var x in kit) {
                    if(x.Key=="it_old_bonnet" && r.Item.Hits==1) r.Power=x.A;
                    if(x.Key=="it_haunted_gloves" && r.Item.Damage<=x.A) r.Power=x.B*r.Item.Hits;
                }
            }
        }
        return rules;
    }
    // Compare fixed priority orders and rotations that omit GCD spenders. A lower
    // damage attack can still win by charging another skill or firing a loot proc.
    private static readonly int[][] Orders=[[0,1,2],[0,2,1],[1,0,2],[1,2,0],[2,0,1],[2,1,0]];
    // Cyclic fillers keep their place when a Special interrupts them.
    static readonly int[][] Cycles=[[0,1],[0,0,1],[1,1,0],[0,0,0,1],[1,1,1,0]];
    readonly record struct Bias(double Primary,double Secondary,double Special,int Anchor=-1,double Preference=0,bool ChaseFlow=false,int Bank=0) {
        public double Factor(int slot)=>slot switch {0=>Primary,1=>Secondary,2=>Special,_=>0};
        public Bias Adjust(int slot,double amount)=>slot switch {
            0=>this with { Primary=amount }, 1=>this with { Secondary=amount }, _=>this with { Special=amount }
        };
    }
    public static Projection Estimate(Attack[] kit,int only=-1,Scenario? scenario=null,bool adaptive=true,Attack[][]? allies=null) {
        return Solve(kit,only,scenario??Scenario.Standard,adaptive,allies,null);
    }
    static Projection Solve(Attack[] kit,int only,Scenario options,bool adaptive,Attack[][]? allies,Grant[][][]? supplied) {
        if(kit.Length>4 && kit[^1].Key=="it_rainbow_cape") {
            var last=kit.Skip(4).LastOrDefault(x=>!x.Potion && x.Key!="it_rainbow_cape");
            if(last!=null) kit=[..kit[..^1],last];
        }
        var rules=Compile(kit);
        foreach(var r in rules) {
            int targets=Math.Clamp(options.Targets,1,8);
            if(r.Item.Key.StartsWith("mv_spsword_1",StringComparison.Ordinal)) r.DarkGain=(int)Math.Min(r.Item.B,r.Item.A*targets);
            if(r.Item.Key=="mv_gunner_0_garnet" && targets>1)
                r.Power=r.Power/Math.Max(1,r.Item.B)*Math.Min(targets,Math.Max(1,r.Item.C));
            else if(r.Has("all enemies") || r.Has("radius") || r.Has("in a line") || r.Has("to your left and right") ||
               r.Has("area in front") || r.Has("enemies within") || r.Has("to a line") || r.Has("to enemies in"))
                r.Power*=targets;
            else if(r.Item.Key=="it_bloodflower_brooch") r.Power*=Math.Min(targets,Math.Max(1,r.Item.B));
        }
        double best=-1,variable=0;
        int length=options.Milliseconds;
        var party=supplied??(options.Allies && allies is {Length:>0}?BuildSupport(allies,length):null);
        int seeds=rules.Any(r=>r.Random || r.Shackles || r.Item.Key=="it_seashell_shield") || party?.Length>1?8:1;
        Grant[][]? Support(int seed)=>party?[seed%party.Length];
        (int Policy,int Omit,bool Delay,Bias Weights) winner=default;
        int topAdaptive=13;
        Bias topWeights=default;
        void Try(int policy,int omit,bool delay,Bias weights=default) {
            if(!options.Defensive) omit|=8;
            double total=0;
            for(int seed=0;seed<seeds;seed++) total+=Run(rules,policy,seed,omit,delay,weights,length,Support(seed));
            double mean=total/seeds;
            if(policy>=13 && mean>variable) { variable=mean; topAdaptive=policy; topWeights=weights; }
            if(mean>best) {best=mean; winner=(policy,omit,delay,weights);}
        }
        Projection Finish(double fixedScore,double adaptiveScore) {
            var trace=new Rotation();
            var outgoing=options.Outgoing && allies is {Length:>0}?SupportSources(rules):null;
            var grants=new Grant[seeds][][];
            for(int seed=0;seed<seeds;seed++) {
                trace.Begin();
                var streams=outgoing?.ToDictionary(pair=>pair.Key,_=>new List<Grant>());
                void Record(int slot,double time) {
                    if(!outgoing!.TryGetValue(slot,out var kind) || only>=0 && only!=slot) return;
                    var r=rules[slot];
                    double at=time+(r.Item.Key=="mv_defender_3_opal"?r.Item.A:0);
                    if(at<length) streams![slot].Add(PartyGrant(at,kind,r));
                }
                Run(rules,winner.Policy,seed,winner.Omit,winner.Delay,winner.Weights,length,Support(seed),trace,
                    streams==null?null:Record);
                grants[seed]=streams?.Values.Where(x=>x.Count>0).Select(x=>x.ToArray()).ToArray()??[];
            }
            var gains=outgoing==null?null:OutgoingDps(allies!,options,grants,adaptive);
            return new Projection(best,fixedScore,adaptiveScore,only>=0?[]:trace.Summarize(kit,options.Defensive)) { Gains=gains }.Scaled(allies);
        }
        if(only>=0) {
            Try(0,15^(1<<only),false);
            return options.Outgoing?Finish(best,0):new(best,best,0,[]);
        }
        bool hold=options.Defensive && (rules[3].ResetsGcd || rules[3].Reset>=0);
        for(int mode=0;mode<=(hold?1:0);mode++) {
            for(int policy=0;policy<8;policy++) Try(policy,0,mode!=0);
            if(rules[0].Gcd>0 && rules[1].Gcd>0 && !rules[0].Item.Key.StartsWith("mv_gunner_"))
                for(int c=0;c<Cycles.Length;c++) {
                    Try(8+c,0,mode!=0);
                    if(rules[2].Gcd>0) Try(8+c,4,mode!=0);
                }
            if(rules[3].RunGcd || kit.Any(x=>x.Key=="it_demon_horns")) Try(1,8,mode!=0);
            for(int i=0;i<4;i++) if(rules[i].Gcd>0) Try(1,1<<i,mode!=0);
        }
        if(kit[2].Key is "mv_hammer_2_ruby" or "mv_hammer_2_opal") {
            // Compare banking against the ordinary immediate-spend plans.
            int minimum=kit[2].Key=="mv_hammer_2_ruby"?2:(int)kit[2].B;
            for(int bank=Math.Max(2,minimum);bank<=Math.Min(5,kit[2].Stock);bank++)
                foreach(int order in new[]{1,5,7}) {
                    Try(order,0,false,new(0,0,0,Bank:bank));
                    if(rules[3].RunGcd) Try(order,8,false,new(0,0,0,Bank:bank));
                }
        }
        double baseline=best;
        var anchor=winner;
        if(adaptive) {
            // Compare different weights for immediate damage, setup and cooldown use.
            for(int policy=13;policy<25;policy++) Try(policy,0,hold);
            // Refine this loadout's best reactive strategy. Keep improvements as the
            // starting point for the next slot, including when a fixed order still leads.
            for(int i=0;i<3;i++) {
                if(rules[i].Gcd<=0 || rules[i].Disabled) continue;
                var start=topWeights;
                Try(topAdaptive,0,hold,start.Adjust(i,-.42));
                Try(topAdaptive,0,hold,start.Adjust(i,.7));
            }
            for(int i=0;i<4;i++) if(rules[i].Gcd>0 || rules[i].RunGcd)
                Try(topAdaptive,1<<i,hold,topWeights);
            if(hold) for(int policy=13;policy<25;policy++) Try(policy,0,false,topWeights);
            // Use the best fixed plan as a soft preference. Procs, charged
            // attacks and setup opportunities can still interrupt its cycle.
            if(variable<baseline*1.03) {
                foreach(double preference in new[]{.3,.8,1.6}) {
                    var shaped=topWeights with {Anchor=anchor.Policy,Preference=preference};
                    Try(topAdaptive,anchor.Omit,anchor.Delay,shaped);
                    Try(14,anchor.Omit,anchor.Delay,new(0,0,0,anchor.Policy,preference));
                }
            }
            // A reset can be worth less than a ready high-power attack. Test
            // spending stocked abilities before another charge would be wasted.
            if(variable<baseline && (rules[1].Item.Stock>1 || rules[3].Restore || rules[0].Item.Stock>1)) {
                foreach(double priority in new[]{.4,1.0,2.0}) {
                    Try(16,anchor.Omit,anchor.Delay,new(0,priority,0,anchor.Policy,.5));
                    Try(18,anchor.Omit,anchor.Delay,new(0,-.25,priority,anchor.Policy,.5));
                    Try(23,anchor.Omit,anchor.Delay,new(priority,0,0,anchor.Policy,.5));
                }
            }
            if(rules[3].RunGcd) {
                for(int policy=13;policy<25;policy++) Try(policy,8,hold);
            }
        }
        // Test opening Flow on cooldown and spending the window, even when
        // the unbuffed cast is weaker. Retain every ordinary policy as well.
        if(adaptive && rules.Any(r=>r.Buff is "FLOW0" or "FLOW1" or "FLOW2")) {
            foreach(int policy in new[]{13,15,18,21})
                Try(policy,0,hold,new(0,0,0,ChaseFlow:true));
        }
        // Pre-charge the next Special once. Compare early setup, just-in-time
        // setup and an uncharged opener against the unrestricted policies.
        if(adaptive && rules[1].Charge==2 && kit[1].Key.StartsWith("mv_wizard_"))
            for(int policy=25;policy<=27;policy++) Try(policy,0,false);
        // Compare the complete search again with Defensive excluded, including
        // combinations where another spender must also be omitted.
        if(options.Defensive && kit.Any(x=>x.Key is "it_demon_horns" or "it_firescale_corset" or "it_flamewalker_boots" or "it_robe_of_dark" or "it_robe_of_light")) {
            var skip=Solve(kit,only,options with {Defensive=false},adaptive,allies,supplied);
            baseline=Math.Max(baseline,skip.FixedDps);
            variable=Math.Max(variable,skip.AdaptiveDps);
            if(skip.Dps>=best) return new(skip.Dps,baseline,variable,["Skip Defensive.",..skip.Pattern],skip.AllyDps);
        }
        return Finish(baseline,variable);
    }
    // Advance directly to the next ready action. Cooldowns and timestamps use game milliseconds.
    static double Run(Rule[] rules,int policy,int seed,int omit,bool delay,Bias weights,int length,Grant[][]? sources=null,
        Rotation? trace=null,Action<int,double>? observe=null) {
        var cursors=sources==null?null:new Cursor[sources.Length];
        var random=new Random(7121+seed);
        var ready=rules.Select(r=>r.Start).ToArray();
        // scr_hotbar_run_hidden_cd tracks this per button, separately from resettable time.
        var hiddenUntil=new double[rules.Length];
        int preferred=weights.Preference>0?weights.Anchor:policy;
        var cycle=preferred is >=8 and <13?Cycles[preferred-8]:null;
        int cursor=0,quick=0,wave=0,flash=-1;
        double smite=0,shadowcry=0,elegy=0,lucky=0,longest=rules.Max(r=>r.Cd);
        int[] stocks=rules.Select(r=>Math.Clamp(r.Item.Stock,1,50)).ToArray();
        int[] count=new int[rules.Length],charges=new int[4];
        int previous=-1,locked=-1,dark=0;
        bool dancerStock=rules[2].Item.Key=="mv_dancer_2_sapphire";
        if(dancerStock) stocks[2]=0;
        double time=0,gcd=0,damage=0,war=0,haste=0,super=0,curse=0,shadow=0,vanish=0,berserk=0,astra=0,still=0;
        bool gun=rules[0].Item.Key.StartsWith("mv_gunner_"),hammer=rules[2].Has("Gains one use whenever");
        int magazine=gun?Math.Clamp((int)rules[0].Item.A+(rules[1].Item.Key=="mv_gunner_1_emerald"?(int)rules[1].Item.C:0),1,100):0;
        int ammo=magazine;
        bool darkKit=rules[0].Item.Key.StartsWith("mv_spsword_",StringComparison.Ordinal);
        int hammerStock=0,chain=0;
        int hammerGoal=weights.Bank>0?weights.Bank:policy==0 && rules[2].Item.Key=="mv_hammer_2_opal"
            ?Math.Clamp((int)rules[2].Item.B,0,rules[2].Item.Stock):0;
        double abyssUntil=0,rageUntil=0,antiHex=0;
        double debuffFactor=1+rules.Where(z=>z.Item.Key is "mv_sniper_1_opal" or "it_witchs_cloak").Sum(z=>z.Item.A);
        int generators=0,earned=0;
        int druid=rules[3].Item.Key switch {"mv_druid_3_opal"=>1,"mv_druid_3_sapphire"=>2,"mv_druid_3_garnet"=>3,_=>0};
        int druidProgress=0,druidStock=druid==3?Math.Max(1,rules[3].Item.Stock):0;
        int[] tier=[1,1,1,1];
        bool ruby=rules[0].Item.Key=="mv_shadow_0_ruby", sapphire=rules[1].Item.Key=="mv_shadow_1_sapphire";
        // Darkspell and Shackles use the same data field as charges, but are not higher tiers.
        double ChargeBonus(int slot) {
            int native=rules[slot].Item.ChargeType;
            return .5*Math.Max(tier[slot],native is >=1 and <=4?native:1);
        }
        void GrantCharge(int slot,int strength,int amount=1) {
            if(rules[slot].NoCharge) return;
            if(charges[slot]==0 || strength>tier[slot]) charges[slot]=0;
            else if(strength<tier[slot]) return;
            tier[slot]=strength;
            charges[slot]=Math.Min(10,charges[slot]+amount);
        }
        bool autoHits=rules[1].Item.Key=="mv_assassin_1_sapphire";
        bool autoAbilities=rules[2].Item.Key=="mv_defender_2_sapphire";
        bool autoSecondary=rules[0].Item.Key=="mv_pyro_0_emerald";
        int pendingInvulnerability=0;
        var invulnLoot=rules.Select((r,i)=>(r,i)).Where(t=>t.r.Trigger==8).Select(t=>t.i).ToArray();
        var recharge=new double[4];
        var activations=new int[rules.Length];
        var critEvents=new double[rules.Length];
        var crowns=rules.Select((r,i)=>(r,i)).Where(t=>t.r.Trigger==7).Select(t=>t.i).ToArray();
        double snareEnd=length;
        var sap=Array.Find(rules,r=>r.Item.Key=="it_blood_vial")?.Item;
        // critRatioDef and scr_pattern_set_strcalc. Use the expectation rather than
        // rolling crits so a new attack cannot perturb the other proc samples.

        var horns=Array.Find(rules,r=>r.Item.Key=="it_demon_horns")?.Item.A??0;
        var canary=Array.Find(rules,r=>r.Item.Key=="it_canary_charm")?.Item;
        var feather=Array.Find(rules,r=>r.Item.Key=="it_whitewing_bracelet")?.Item.A??0;
        var counters=rules.Select((r,i)=>(r,i)).Where(t=>t.r.Trigger==13).Select(t=>t.i).ToArray();
        double[] expires=new double[rules.Length];
        double allyBleed=0,allyBleedUntil=0,hexUntil=0,bleed=0,bleedUntil=0,allySap=0,sapUntil=0;
        int opener=-1;
        var flow=new double[3];
        double placedUntil=0,placedRate=0;
        bool placedWithFlow=false;
        double blackstrike=0,repeat=0;
        double boots=0,corset=0,robe=0,straw=0,youkai=0;
        bool darkRobe=false,lightRobe=false;
        Attack? shell=null,fork=null,spoon=null;
        double counter=0,wings=0,dragon=0;
        var debuffResets=rules.Select((r,i)=>(r,i)).Where(t=>t.r.Trigger==17).Select(t=>t.i).ToArray();
        bool fixedDefense=rules[3].NoReset,noRepeat=false,smoke=false;
        double ghost=0,fieldEnd=0,nova=0;
        bool wizardField=rules[3].Item.Key.StartsWith("mv_wizard_3") && rules[3].Item.Key!="mv_wizard_3_emerald";
        int codexLeft=0;
        bool hell=false;
        foreach(var effect in rules) switch(effect.Item.Key) {
            case "it_tiny_fork": fork=effect.Item; break;
            case "it_stirring_spoon": spoon=effect.Item; break;
            case "it_heavens_codex": case "it_hells_codex":
                hell=effect.Item.Key=="it_hells_codex"; codexLeft=Math.Max(1,(int)effect.Item.A); break;
            case "it_unsacred_pendant": noRepeat=true; break;
            case "it_smoke_shield": smoke=true; break;
            case "it_kappa_shield": fixedDefense=true; break;
            case "it_dark_wings": wings+=effect.Item.A; break;
            case "it_firescale_corset": corset+=effect.Item.A; break;
            case "it_flamewalker_boots": boots+=effect.Item.A; break;
            case "it_straw_hat": straw+=.3; break;
            case "it_youkai_bracelet": youkai+=effect.Item.A; break;
            case "it_robe_of_dark": darkRobe=true; robe=effect.Item.A; break;
            case "it_robe_of_light": lightRobe=true; robe=200; break;
            case "it_seashell_shield": shell=effect.Item; break;
        }
        bool startsLight=lightRobe;
        int procs=0;
        double ExtraLuck() {
            double chance=((lightRobe?1:0)-(startsLight?1:0))*.15+(time<lucky?1:0);
            if(straw>0 && (war>time || haste>time || super>time || vanish>time || astra>time || still>time ||
                smite>time || shadowcry>time || elegy>time || wave>0 || quick>0 || blackstrike>time || repeat>time ||
                flow[0]>time || flow[1]>time || flow[2]>time)) chance+=straw;
            return chance;
        }
        // scr_triggerex_init adds stat 23 to trigger luck, then adds half of it
        // to patternCritRatioBase. Forced and disabled crits use their own rules.
        double CritRate(Rule r,bool guaranteed)=>r.NoCrit?0:guaranteed?1:
            Math.Clamp(.30+.5*(r.BonusLuck+ExtraLuck()),0,.60);
        double Crit(Rule r,bool guaranteed)=>1+CritRate(r,guaranteed)*(r.Critical-1);
        double Chance(Rule r) {
            if(!r.Random) return 1;
            if(r.NoLuck || darkRobe) return 0;
            return Math.Clamp(r.Chance+ExtraLuck(),0,1);
        }
        bool Roll(Rule r) {
            if(!r.Random) return true;
            if(r.NoLuck || darkRobe || random.NextDouble()>=Chance(r)) return false;
            youkai=0;
            procs++;
            return true;
        }
        void Fire(int i,int from=-1) {
            observe?.Invoke(i,time);
            var r=rules[i]; var x=r.Item;
            if(i<4 && i==previous) wings=0;
            if(i==3 && !r.Automatic) {
                horns=boots=corset=0;
                (darkRobe,lightRobe)=(lightRobe,darkRobe);
            }
            if(druid!=0) {
                if(i==3) druidStock--;
                else if(druid==3 && i<4) {
                    if(Roll(rules[3])) druidStock=Math.Min(druidStock+1,Math.Max(1,(int)rules[3].Item.A));
                } else if(druid!=3) {
                    int needed=Math.Max(1,(int)rules[3].Item.A);
                    druidProgress+=druid==1?(r.Cd>0?1:0):(r.Power>0?x.Hits:0);
                    if(druidProgress>=needed) {druidStock=1;druidProgress%=needed;}
                }
            }
            double mult=(smite>time?1.1:1)*(shadowcry>time?1.15:1)*(war>time?1.2:1)*(super>time?1.3:1)*(curse>time?1.1:1)*(shadow>time?1.2:1)
                *(astra>time?1.15:1)*(still>time?1.3:1);
            int buffs=(smite>time?1:0)+(shadowcry>time?1:0)+(war>time?1:0)+(haste>time?1:0)+(super>time?1:0)+(vanish>time?1:0)+
                (elegy>time?1:0)+(still>time?1:0)+(astra>time?1:0)+(lucky>time?1:0)+(wave>0?1:0)+(quick>0?1:0);
            mult*=(elegy>time?1.3:1)*(buffs>0?1+r.ActiveBonus:1);
            bool charged=i<4 && charges[i]>0 && x.Key!="mv_dancer_0_emerald";
            if(r.Invincible && (i!=1 || !sapphire || charged)) pendingInvulnerability++;
            if(sapphire && i<4 && i!=1 && charges[1]==0) GrantCharge(1,1);
            if(i==2 && rules[0].Item.Key=="mv_defender_0_opal") GrantCharge(0,4);
            if(darkKit && i<4) {
                int before=dark;
                switch(x.Key) {
                    case "mv_spsword_0_opal": case "mv_spsword_0_ruby": case "mv_spsword_2_opal":
                        int cost=(int)(i==0?x.B:x.C);
                        int hits=Math.Min(Math.Max(1,x.Hits),Math.Min(dark,cost)+1);
                        mult*=(double)hits/Math.Max(1,x.Hits);
                        dark=Math.Max(0,dark-cost);
                        break;
                    case "mv_spsword_1_ruby": if(dark<=x.D) mult*=x.C; break;
                    case "mv_spsword_2_ruby": mult*=dark; dark=0; break;
                    default:
                        if(r.Dark && dark>0) {
                            mult*=2;
                            if(x.Key!="mv_spsword_0_emerald") dark--;
                        }
                        if(x.Key=="mv_spsword_1_sapphire" && before<x.D) mult*=1+x.C/(before>0?2:1);
                        break;
                }
                if(i==1) dark=Math.Min((int)x.B,dark+r.DarkGain);
            }
            if(i<4 && r.Power>0) {
                if(i==0 && fork is {Cd:>0} && Math.Floor(time/fork.Cd)%2==1) mult*=1+fork.A;
                if(i==1 && spoon is {Cd:>0} && Math.Floor(time/spoon.Cd)%2==0) mult*=1+spoon.A;
                if(counter>time) {mult*=1.5; counter=0;}
                if(i<3 && flow[i]>time) mult*=1.7;
                if(blackstrike>time) { mult*=3; blackstrike=0; }
                if(charged) { mult*=1+ChargeBonus(i); charges[i]--; }
                if(wave>0) { mult*=2; wave--; }
                if(flash==i || flash==4) mult*=flash==4?1.7:2.5;
                flash=-1;
                if(vanish>time) { mult*=1.3; if(x.Key is not ("mv_assassin_0_emerald" or "mv_assassin_2_emerald") && (i!=0 || rules[3].Item.Key!="mv_pyro_3_sapphire") && (i!=1 || !smoke) && !(fieldEnd>time && rules[3].Item.Key=="mv_wizard_3_sapphire")) vanish=0; }
                if(ghost>time) { mult*=1.6; if(x.Key is not ("mv_assassin_0_emerald" or "mv_assassin_2_emerald") && (i!=0 || rules[3].Item.Key!="mv_pyro_3_sapphire") && (i!=1 || !smoke) && !(fieldEnd>time && rules[3].Item.Key=="mv_wizard_3_sapphire")) ghost=0; }
            }
            double power=r.Power;
            bool burst=false;
            if(time<abyssUntil || time<rageUntil) mult*=1.2;
            if(time<antiHex) mult*=1.2;
            if(time<hexUntil) mult*=1.1;
            switch(x.Key) {
                case "mv_hammer_2_ruby": power*=hammerStock; hammerStock=1; break;
                case "mv_hblade_2_opal": case "mv_sniper_2_emerald": power*=stocks[2]; stocks[2]=1; break;
                case "mv_ancient_0_opal": ready[2]=Math.Max(time,ready[2]-x.A); break;
                case "mv_ancient_0_ruby": if(previous is 1 or 2 or 3) power*=Math.Max(1,x.A); break;
                case "mv_shadow_1_ruby": power*=2; break; // assume leap range
                case "mv_shadow_1_emerald": if(previous==1) power*=1+x.B*Math.Min(x.C,chain); break;
                case "mv_shadow_0_emerald":
                    burst=x.B>0 && ++activations[0]%x.B==0;
                    if(burst) power*=x.C/Math.Max(1,x.Hits);
                    break;
                case "mv_pyro_2_garnet": if(charged && Roll(r)) power+=r.Power; break;
                case "mv_pyro_1_emerald": if(x.B>0 && ++activations[1]%x.B==0) abyssUntil=time+r.Duration; break;
                case "mv_defender_3_garnet":
                    if(rules[2].Generates) earned=Math.Min(rules[2].Item.Stock,earned+(int)x.B);
                    GrantCharge(2,1,(int)x.C); break;
                case "mv_defender_3_sapphire": case "mv_defender_3_opal": case "mv_defender_3_ruby":
                case "mv_defender_1_ruby": generators+=(int)x.B; break;
                case "mv_defender_1_sapphire": generators+=(int)x.A; break;
                case "mv_defender_0_emerald": generators+=(int)x.D; break;
                case "mv_sniper_3_garnet": GrantCharge(1,2); break;
                case "mv_shadow_0_opal":
                    for(int j=1;j<rules.Length;j++) if(ready[j]>time && ready[j]-time<x.B && rules[j].Cd>0) {
                        ready[j]=time+1; stocks[j]=Math.Max(stocks[j],1); if(j<4) recharge[j]=0;
                    }
                    break;
            }
            if(i<4 && codexLeft>0 && power>0) {
                if(hell) power+=30*x.Hits;
                else if(i==2 && !hammer) power*=1.2;
            }
            if(x.Key is "it_sun_sword" or "it_night_sword") activations[i]++;
            // Do not pay out the whole field or summon when the fight ends mid-effect.
            if(x.B>0 && time+x.B>length && r.TimedDamage && x.Key!="mv_druid_2_ruby") power*=(length-time)/x.B;
            if(r.Increasing) power*=++activations[i];
            if(r.Ramp>0) power+=r.Ramp*Math.Min(x.C,activations[i]++);
            if(x.Key=="it_blackhole_charm" && from>=0 && x.B>0)
                power*=Math.Clamp(1+Math.Floor((rules[from].Cd-x.A)/x.B),1,Math.Max(1,x.C));
            if(x.Key=="it_shinsoku_katana") gcd=time+x.A;
            if(x.Key=="it_gemini_necklace" && from>=0) ready[from]=time+50;
            if(x.Key=="it_spark_of_determination") {
                int last=Array.IndexOf(ready,ready.Max());
                if(ready[last]>time) ready[last]=time+50;
            }
            if(x.Key is "it_cavers_cloak" or "it_miners_headlamp")
                for(int k=0;k<rules.Length;k++) if(k!=i && ready[k]>time && rules[k].Cd>0)
                    ready[k]=Math.Max(time+50,ready[k]-x.A);
            if(r.ReduceSpecial) ready[2]=Math.Max(time,ready[2]-x.B);
            if(x.Key=="mv_druid_0_garnet") {
                if(Roll(r)) power+=r.Power;
                if(random.NextDouble()<Math.Clamp(x.A+r.BonusLuck+ExtraLuck(),0,1) && !r.NoLuck && !darkRobe) power+=r.Power;
            }
            if(x.Key=="mv_druid_0_opal" && rules[2].Item.Key!="mv_druid_2_emerald")
                ready[2]=Math.Max(time,ready[2]-x.A);
            if(x.Key=="mv_druid_1_ruby") placedUntil=time+x.B;
            if(x.Key=="mv_dancer_1_ruby") power+=x.Damage*Math.Min(x.C,buffs);
            if(x.Key is "mv_dancer_1_sapphire" or "mv_pyro_1_sapphire" && Roll(r)) power+=x.Damage*(x.Key=="mv_pyro_1_sapphire"?x.B:x.C);
            if(x.Key=="mv_dancer_0_garnet" && Roll(r)) power+=x.Damage;
            bool guaranteed=r.ForceCrit || r.CritBuff && buffs>0 || r.CritAfter && previous>=0 && previous!=i;
            if(power>0) power+=youkai*x.Hits;
            if(x.Key=="it_battlemaiden_armor") {
                for(int j=0;j<rules.Length;j++) if(j!=i && !(j==3 && fixedDefense) && ready[j]>time && ready[j]-time<x.A) {
                    ready[j]=time; stocks[j]=Math.Max(1,stocks[j]); if(j<4) recharge[j]=0;
                }
            }
            if(r.Freeze>0 || r.DeepFreeze>0) {
                int cap=r.Freeze>0?3:6;
                if(time>=expires[i] || activations[i]>=cap) activations[i]=0;
                damage+=debuffFactor*(r.Freeze+r.DeepFreeze)*++activations[i];
                expires[i]=time+r.Duration;
            }
            if(r.Ghost>0 || r.Paint>0) {
                // Refreshing the same source postpones its expiry payout.
                if(time<expires[i] && expires[i]<=length) damage-=debuffFactor*(r.Ghost+r.Paint);
                expires[i]=time+r.Duration;
                damage+=debuffFactor*(r.Ghost+(expires[i]<=length?r.Ghost+r.Paint:0));
            }
            if(i<4 && power>0 && opener<0) opener=i;
            if(i==opener) power+=feather*x.Hits;
            mult*=1+horns;
            if(nova>time) mult*=1.5;
            if(time<dragon) mult*=1.4;
            if(x.Key=="it_altair_dagger") power*=1+x.A*Math.Min(activations[i]++,x.B);
            if(canary is {Cd:>0}) mult*=1+Math.Min(canary.C,canary.A+canary.B*Math.Floor(time/canary.Cd));
            double dealt=power*mult*Crit(r,guaranteed);
            if(power>0) dealt+=Math.Max(time<bleedUntil?debuffFactor*bleed:0,time<allyBleedUntil?allyBleed:0)*x.Hits;
            if(r.Bleed>0) { bleedUntil=time+r.Duration; bleed=r.Bleed; }
            // Each source renews its own status. Only add ticks beyond existing coverage.
            if(r.Dot>0) {
                double end=Math.Min(length,time+r.Duration);
                damage+=debuffFactor*r.Dot*Math.Max(0,Math.Floor(end/1000)-Math.Floor(Math.Max(time,expires[i])/1000));
                expires[i]=end;
            }
            if(power>0 && i!=1 && autoHits) count[1]+=Math.Max(1,x.Hits);
            if(i<4 && i!=2 && autoAbilities) count[2]++;
            if(i==1 && autoSecondary) count[0]++;
            if(power>0) dealt+=Math.Max(sap!=null && time<sap.Duration?sap.Status:0,time<sapUntil?allySap:0)*Math.Max(1,x.Hits);
            if(i==1 && r.SingleField && x.B>0) {
                // Damage was booked through the end of the field (or fight).
                // Replacing it cancels whatever portion has not happened yet.
                damage-=placedRate*Math.Max(0,Math.Min(length,placedUntil)-time);
                placedUntil=time+x.B;
                placedWithFlow=flow[1]>time;
                placedRate=dealt/Math.Max(1,Math.Min(length,placedUntil)-time);
            }
            damage+=dealt;
            if(r.BurnDelay>0 && time+r.BurnDelay+(x.Key is "mv_druid_1_ruby" or "mv_druid_2_ruby"?x.B:0)<=length) damage+=dealt*debuffFactor;
            if(power>0 && r.Trigger!=13 && r.Trigger!=7) foreach(int j in counters) {
                count[j]+=x.Hits;
                while(count[j]>=rules[j].Count) { count[j]-=rules[j].Count; Fire(j); }
            }
            if(power>0 && !r.NoCrit && r.Trigger!=7)
                foreach(int j in crowns) {
                    critEvents[j]+=CritRate(r,guaranteed);
                    if(critEvents[j]+1e-8>=rules[j].Count) { critEvents[j]-=rules[j].Count; Fire(j); }
                }
            if(rules[1].Item.Key=="mv_spsword_1_opal" && i!=1 &&
                (r.BurnDelay>0 || r.Dot>0 || r.Bleed>0 || r.Ghost>0 || r.Paint>0 || r.Freeze>0 || r.DeepFreeze>0 ||
                 r.Buff is "CURSE" or "HEX" or "SHADOWCURSE")) {
                damage+=rules[1].Power*Crit(rules[1],false);
                dark+=(int)rules[1].Item.A;
            }
            if(debuffResets.Length>0 && (r.BurnDelay>0 || r.Dot>0 || r.Bleed>0 || r.Ghost>0 ||
                r.Paint>0 || r.Freeze>0 || r.DeepFreeze>0 || r.Buff is "CURSE" or "HEX" or "SHADOWCURSE"))
                foreach(int j in debuffResets) if(Roll(rules[j])) Fire(j,i);
            if(r.Snare) snareEnd=time+r.Duration;
            if(rules[1].Item.Key=="mv_sniper_1_sapphire" &&
               (r.Snare || r.BurnDelay>0 || r.Dot>0 || r.Bleed>0 || r.Ghost>0 || r.Paint>0 || r.Freeze>0 ||
                r.DeepFreeze>0 || r.Buff is "CURSE" or "HEX" or "SHADOWCURSE"))
                damage+=rules[1].Power*rules[1].Item.A*Crit(rules[1],false);
            if(r.RunGcd) gcd=Math.Max(time,gcd)+x.B;
            if(r.Generates) earned--;
            if(i<4 && i!=2 && x.Key!="mv_defender_0_ruby" && rules[2].Generates && ++generators>=rules[2].Item.B) {
                generators%=(int)Math.Max(1,rules[2].Item.B); earned=Math.Min(rules[2].Item.Stock,earned+(rules[2].Item.Key=="mv_defender_2_emerald"?1:(int)rules[2].Item.A));
            }
            if(x.Key=="mv_dancer_1_opal" && charged && !rules[2].NoReset) ready[2]=time;
            if(x.Key=="mv_dancer_0_opal") { charges[2]=1; tier[2]=2; }
            double cooldown=r.Cd>0 && !x.Potion?Math.Max(100,r.Cd-corset-wings-(abyssUntil>time?2000:0)):r.Cd;
            if(i==3 && shell!=null) cooldown=shell.A+random.NextDouble()*(shell.B-shell.A);
            // Stock type 3 refills the entire batch. Type 4 grants one use.
            // The timer begins with the first spent use and runs while stock remains.
            if(i==2 && dancerStock) {
                stocks[2]--;
                ready[2]=time+50;
            } else if(i<4 && (x.CdType==4 || x.CdType==3) && r.Cd>0) {
                if(recharge[i]<=0) recharge[i]=time+cooldown;
                ready[i]=--stocks[i]==0?recharge[i]:time+50;
            } else if(--stocks[i]<=0) {
                ready[i]=time+Math.Max(i<4?50:100,cooldown);
                stocks[i]=Math.Clamp(x.Stock,1,50);
            } else ready[i]=time+(r.Buff=="ASTRA"?Math.Max(50,x.A):50);
            if(i==2 && repeat>time && cooldown>0) {ready[i]=time+50; stocks[i]=Math.Max(1,stocks[i]);}
            if(i<4 && codexLeft>0) {
                if(!hell && i==2) {ready[i]=time; stocks[i]=Math.Max(1,stocks[i]);}
                if(--codexLeft==0) { hell=!hell; codexLeft=hell?8:3; }
            }
            if(r.Opening) ready[i]=length;
            if(i<4 && r.Gcd>0) {
                gcd=time+Math.Max(300,(quick>0?500:berserk>time || rageUntil>time?800:(charged && x.Key=="mv_bruiser_0_opal"?x.B:burst && x.D>0?x.D:r.Gcd)-boots-(darkRobe?robe:0))*(haste>time?0.8:1));
                if(quick>0) quick--;
            }
            if(x.Key=="mv_druid_3_ruby") ready[i]=time+Math.Max(1,x.B);
            if(r.Shackles) locked=random.Next(3);
            bool success=i>=4 || i==3 && druid==3 || !r.Random || r.ResetBy==0 && Roll(r);
            if(x.Key=="mv_dancer_1_garnet" && charged && success && !fixedDefense) ready[3]=time;
            if(x.Key=="mv_shadow_1_garnet") {
                for(int j=2;j<=3;j++) if((j==2?success:Roll(r)) && !(j==3 && fixedDefense)) {
                    ready[j]=time+1; GrantCharge(j,2);
                }
            }
            if(x.Key=="mv_pyro_1_garnet" && Roll(r)) {ready[0]=time+1; GrantCharge(0,4);}
            if(success && x.Key=="mv_spsword_2_garnet") {stocks[2]=Math.Min(x.Stock,stocks[2]+1); ready[2]=time+1; GrantCharge(2,1);}
            if(success && x.Key=="mv_defender_2_garnet") earned=Math.Min(x.Stock,earned+1);
            if(success && x.Key=="mv_defender_1_garnet" && charged) {
                earned=Math.Min(rules[2].Item.Stock,earned+1);
                GrantCharge(2,2);
            }
            if(success && r.SelfReset && i<4) {ready[i]=time+1; stocks[i]=Math.Max(1,stocks[i]);}
            if(i==3 && rules[0].Item.Key=="mv_assassin_0_ruby") GrantCharge(0,2);
            if(x.Key is "mv_assassin_1_garnet" or "mv_pyro_3_opal") {
                if(!fixedDefense && i==1) ready[3]=time+1;
                if(i==3) { if(!rules[2].NoReset) ready[2]=time+1; GrantCharge(2,2); }
            }
            if(!success && !x.Key.StartsWith("mv_dancer_") && !r.SelfReset && x.Key is not ("mv_bruiser_3_garnet" or "mv_ancient_3_garnet" or "mv_sniper_1_garnet" or "mv_pyro_3_garnet")) return;
            if(success && x.Key=="mv_hammer_0_garnet") for(int j=0;j<4;j++) GrantCharge(j,2);
            if(success && x.Key=="mv_hammer_2_garnet") { hammerStock++; GrantCharge(2,1); }
            bool canReset=success || x.Key is "mv_ancient_3_garnet" or "mv_sniper_1_garnet" or "mv_pyro_3_garnet";
            if(canReset && r.Reset>=0 && !rules[r.Reset].NoReset && (x.Key!="mv_bruiser_0_garnet" || charged) &&
               !(r.Reset==3 && fixedDefense) && (!r.Threshold || ready[r.Reset]-time<=(x.Key=="mv_hblade_1_opal"?x.A:x.B))) {
                if(rules[r.Reset].Item.CdType==3 && !r.Restore) {
                    stocks[r.Reset]=rules[r.Reset].Item.Stock; recharge[r.Reset]=0;
                } else if(r.Restore || stocks[r.Reset]==0) stocks[r.Reset]=Math.Min(stocks[r.Reset]+1,rules[r.Reset].Item.Stock);
                ready[r.Reset]=time+1;
            }
            if(x.Key=="mv_hammer_1_garnet") {
                if(charges[2]<Math.Max(1,(int)x.A)) GrantCharge(2,1);
            } else if(r.Charge>=0 && (x.Key!="mv_spsword_0_ruby" || dark<=x.C)) GrantCharge(r.Charge,r.ChargeTier,r.ChargeCount);
            if(r.Charge==0 && r.DualCharge) GrantCharge(2,r.ChargeTier,x.Key=="mv_wizard_1_emerald"?Math.Max(1,(int)x.B):1);
            if(r.ResetsGcd) gcd=time;
            double until=time+r.Duration;
            if(i==3 && wizardField) fieldEnd=until=time+x.A;
            if(i==3 && rules[0].Item.Key=="mv_wizard_0_garnet") flow[0]=time+rules[0].Duration;
            if(x.Key is "mv_wizard_0_opal" or "mv_ancient_3_opal" or "mv_pyro_1_opal" or "mv_hammer_0_opal" or "mv_sniper_2_opal" or "mv_bruiser_1_opal") for(int j=0;j<rules.Length;j++) {
                if(i==j) continue;
                double cut=i==2?x.C:i==1?x.B:x.A;
                if(ready[j]>time && rules[j].Cd>0) ready[j]=Math.Max(time,ready[j]-cut);
                if(j<4 && recharge[j]>time) recharge[j]=Math.Max(time+1,recharge[j]-cut);
            }
            if(x.Key is "it_sand_shovel" or "it_saltwater_staff" or "it_large_umbrella" or "it_onepiece_swimsuit") return;
            if(r.Smite) smite=until;
            if(r.Shadowcry) shadowcry=until;
            if(r.HasHaste) haste=until;
            if(r.HasVanish) vanish=until;
            switch(r.Buff) {
                case "ANTIHEX": antiHex=until; break;
                case "ABYSSRAGE": rageUntil=until; break;
                case "NOVA": nova=until; break;
                case "DRAGONSKIN": dragon=until; break;
                case "COUNTER": counter=until; break;
                case "BLACKSTRIKE": blackstrike=until; break;
                case "FLOW0": flow[0]=until; break;
                case "FLOW1": flow[1]=until; break;
                case "FLOW2": flow[2]=until; break;
                case "REPEAT": repeat=until; break;
                case "QUICKDRAW": quick=3; break;
                case "WAVESTRIKE": wave=2; break;
                case "FLASH-STR": flash=0; break;
                case "FLASH-DEX": flash=1; break;
                case "FLASH-INT": flash=2; break;
                case "FLASH-CHR": flash=4; break;
                case "ELEGY": elegy=until; break;
                case "LUCKY": lucky=until; break;
                case "WARCRY": war=until; break;
                case "SUPER": super=until; break;
                case "HASTE": haste=until; break;
                case "VANISH": vanish=until; break;
                case "GHOST": ghost=until; break;
                case "ASTRA": astra=time+x.A; break;
                case "STILLNESS": still=length; break;
                case "HEX": hexUntil=until; break;
                case "CURSE": curse=until; break;
                case "SHADOWCURSE": shadow=until; break;
                case "BERSERK": berserk=until; break;
            }
            if(r.Buff!="")
                for(int j=4;j<rules.Length;j++)
                    if(j!=i && rules[j].Item.Key=="it_sacred_bow") ready[j]=Math.Min(ready[j],time+1);
        }
        // Re-evaluate the setup value at each decision, including procs that are actually ready.
        double Adaptive(int i,Rule r) {
            int variant=policy-13;
            double setup=(variant%4)*.45,cdWeight=(variant/4)*.20;
            double raw=r.Power+r.Ramp*Math.Min(r.Item.C,activations[i]);
            // Reload unlocks an entire magazine. Its value depends on the
            // remaining fight time and whether Defensive can cancel the lock.
            if(gun && i==1 && ammo==0 && (omit&1)==0) {
                double rounds=Math.Min(Math.Max(1,rules[0].Item.A),
                    Math.Max(0,(length-time)/Math.Max(100,rules[0].Gcd)));
                double lockTime=delay && (omit&8)==0 && ready[3]<=time?0:r.Gcd;
                raw+=setup*rules[0].Power*rounds*r.Gcd/Math.Max(100,lockTime+rounds*rules[0].Gcd);
            }
            if(i<3 && flow[i]>time) raw*=1.7;
            if(charges[i]>0) raw*=1+ChargeBonus(i);
            if(r.Dark && dark>0) raw*=2;
            if(r.ForceCrit || r.CritAfter && previous>=0 && previous!=i || r.CritBuff && (war>time || haste>time))
                raw*=Crit(r,true)/Math.Max(.01,Crit(r,false));
            if(flash==i) raw*=2.5;
            if(r.Snare) raw+=r.Item.Status;
            if(r.Generates && earned==rules[2].Item.Stock) raw*=1.25;
            if(r.ReduceSpecial && ready[2]>time) raw+=setup*rules[2].Power*r.Item.B/Math.Max(1,rules[2].Cd);
            if(r.Dark && i==1 && dark==0) raw+=setup*r.Item.A*rules[0].Power;
            if(r.Charge>=0 && charges[r.Charge]==0) raw+=setup*.5*r.ChargeTier*r.ChargeCount*rules[r.Charge].Power*Chance(r);
            if(ruby && r.Invincible && (!sapphire || i!=1 || charges[1]>0) && charges[0]==0)
                raw+=setup*2*rules[0].Power;
            if(r.Reset>=0 && ready[r.Reset]>time) raw+=setup*rules[r.Reset].Power*Chance(r);
            if((rules[2].ResetBy & (1<<i))!=0 && ready[2]>time) raw+=setup*Chance(rules[2])*rules[2].Power;
            for(int j=4;j<rules.Length;j++) {
                var loot=rules[j];
                if(ready[j]>time) continue;
                if(loot.Trigger==i && (loot.Buff=="FLOW1" && i==1 || loot.Buff=="FLOW0" && i==0) &&
                   !noRepeat && flow[i]<=time && r.Power>0) {
                    double interval=Math.Max(r.Item.HiddenMs,Math.Max(r.Gcd,stocks[i]>1?0:r.Cd));
                    if(interval<loot.Duration && time+interval<length)
                        raw+=setup*.7*r.Power;
                }
                if(loot.DamageSlot==i && r.Power>0) raw+=loot.Power*Chance(loot)*r.Item.Hits;
                else if(loot.Trigger==i && loot.DamageSlot<0 && (loot.After<0 || previous==loot.After) ||
                   loot.Trigger==12 && i<2 || loot.Trigger==4 && (count[j]+1)%loot.Count==0 ||
                   loot.Trigger==6 && r.Cd>0 || loot.Trigger==8 && r.Invincible)
                    raw+=loot.Power*Chance(loot);
                if(loot.After==i && loot.Trigger is >=0 and <4 && ready[loot.Trigger]<=time+r.Gcd)
                    raw+=setup*loot.Power*.5;
            }
            return raw*(1+weights.Factor(i))*(r.Cd>0?1+cdWeight:1)/Math.Max(100,r.Gcd);
        }
        double nightBonus=length>40000?PotionRules.Night(rules.Count(r=>r.Item.Permanent && r.Item.Key=="pt_night")):0;
        double earlyDamage=-1;
        for(int step=0;time<length && step<length/5;step++) {
            if(nightBonus>0 && time>=40000 && earlyDamage<0)earlyDamage=damage;
            if(snareEnd<=time) {
                damage+=debuffFactor*rules[1].Item.Status*Crit(rules[1],false);
                if(rules[1].Item.Key=="mv_sniper_1_emerald") {
                    stocks[2]=rules[2].Item.Stock; recharge[2]=0;
                    GrantCharge(2,1,stocks[2]);
                }
                ready[2]=time; stocks[2]=Math.Max(stocks[2],1); snareEnd=length;
            }
            double next=snareEnd,score=double.NegativeInfinity;
            if(sources!=null) for(int j=0;j<sources.Length;j++) {
                ref var supportCursor=ref cursors![j];
                var events=sources[j];
                if(supportCursor.Index>=events.Length) continue;
                var ev=events[supportCursor.Index];
                double due=ev.Time+supportCursor.Slip;
                if(due>time) {next=Math.Min(next,due);continue;}
                // Hold duplicate buffs until expiration. Delaying a cast also moves
                // subsequent casts from that source so no cooldown can be banked.
                double active=ev.Kind switch {
                    "WARCRY"=>war,"HASTE"=>haste,"SUPER"=>super,"ELEGY"=>elegy,
                    "LUCKY"=>lucky,"SHADOWCRY"=>shadowcry,"SMITE"=>smite,"VANISH"=>vanish,_=>0
                };
                if(active>time) {next=Math.Min(next,active);continue;}
                if(ev.Kind=="WAVESTRIKE" && wave>0 || ev.Kind=="FLASH-CHR" && flash>=0) continue;
                if(ev.Kind=="RESET" && ready[3]<=time) continue;
                supportCursor.Index++;
                supportCursor.Slip+=time-due;
                double end=time+ev.Duration;
                switch(ev.Kind) {
                    case "CURSE": curse=Math.Max(curse,end);break;
                    case "HEX": hexUntil=Math.Max(hexUntil,end);break;
                    case "ANTIHEX": antiHex=Math.Max(antiHex,end);break;
                    case "SHADOWCURSE": shadow=Math.Max(shadow,end);break;
                    case "BLEED": allyBleed=ev.Amount; allyBleedUntil=end;break;
                    case "SAP": allySap=ev.Amount; sapUntil=end;break;
                    case "WARCRY": war=end;break;
                    case "HASTE": haste=end;break;
                    case "SUPER": super=end;break;
                    case "ELEGY": elegy=end;break;
                    case "SMITE": smite=end;break;
                    case "SHADOWCRY": shadowcry=end;break;
                    case "LUCKY": lucky=end;break;
                    case "VANISH": vanish=end;break;
                    case "WAVESTRIKE": wave=2;break;
                    case "FLASH-CHR": flash=4;break;
                    case "RESET":
                        if(!fixedDefense && rules[3].Item.Key is not ("mv_dancer_3_garnet" or "mv_dancer_3_ruby")) {
                            ready[3]=time;
                            stocks[3]=rules[3].Item.CdType==3?rules[3].Item.Stock:Math.Max(1,stocks[3]);
                            if(rules[3].Item.CdType==3) recharge[3]=0;
                        }
                        break;
                }
                if(ev.Haste) haste=Math.Max(haste,end);
                if(ev.Vanish) vanish=Math.Max(vanish,end);
                if(ev.Kind is not ("RESET" or "CURSE" or "SAP" or "HEX" or "SHADOWCURSE" or "BLEED")) for(int b=4;b<rules.Length;b++)
                    if(rules[b].Item.Key=="it_sacred_bow") ready[b]=time;
                if(supportCursor.Index<events.Length) next=Math.Min(next,events[supportCursor.Index].Time+supportCursor.Slip);
            }
            int pick=-1,preferredSlot=-1;
            double preferredScore=double.NegativeInfinity,preferredRate=0;
            for(int i=0;i<rules.Length;i++) {
                var r=rules[i];
                if(i<4 && recharge[i]>0) {
                    if(time>=recharge[i]) {
                        stocks[i]=r.Item.CdType==3?r.Item.Stock:Math.Min(r.Item.Stock,stocks[i]+1);
                        recharge[i]=stocks[i]<r.Item.Stock?time+r.Cd:0;
                    }
                    if(recharge[i]>time) next=Math.Min(next,recharge[i]);
                }
                if(i<4 && ((omit & (1<<i))!=0 || noRepeat && previous==i || i==2 && hell)) continue;
                if(r.Item.Key=="mv_ancient_2_sapphire" && previous!=1 ||
                   r.Item.Key=="mv_sniper_1_ruby" && previous is -1 or 1 ||
                   r.Item.Key=="mv_spsword_2_emerald" && dark!=r.Item.A) continue;
                if(policy>=25 && i==1 && charges[2]>0) continue;
                // A Grenadier reload spends the GCD. Save the reset until that lock starts.
                if(delay && i==3 && (r.ResetsGcd ? gcd<=time || gun && previous!=1 :
                    r.Reset>=0 && ready[r.Reset]<=time)) continue;
                if(hammerGoal>0 && i<4) {
                    bool spending=hammerStock>=hammerGoal || previous==2 && chain<hammerGoal && hammerStock>0;
                    if(i==2 && !spending && length-time>rules[2].Gcd*(r.Item.Key=="mv_hammer_2_ruby"?1:hammerGoal)) continue;
                    if(spending && i!=2 && (omit & 4)==0 && !rules[2].Disabled) continue;
                }
                if(i==2 && dancerStock && stocks[2]<=0) continue;
                if(i==3 && druid!=0 && druidStock<=0) continue;
                bool eventCast=i==0 && autoSecondary || i==1 && autoHits || i==2 && autoAbilities;
                if(eventCast && count[i]<r.Count) continue;
                if(r.Disabled || r.Generates && earned<=0 || r.OnlyAfterSpecial && previous!=2 || i==locked || i>=4 && r.Trigger!=-1 ||
                   r.Gcd<=0 && r.Cd<=0 && !eventCast && !(i==3 && druid!=0) && r.Item.Key!="mv_druid_3_ruby" && !r.Opening && !(i==2 && hammer) ||
                   gun && (i==0 && ammo==0 || i==1 && ammo>0) || hammer && i==2 && hammerStock<=0) continue;
                double at=Math.Max(hiddenUntil[i],Math.Max(ready[i],r.Gcd>0?gcd:0));
                if(r.Item.Key=="mv_druid_1_ruby") at=Math.Max(at,placedUntil);
                if(r.Item.Key is "mv_druid_1_ruby" or "mv_druid_2_ruby" && at+r.Item.B>length) continue;
                if(i==1 && r.SingleField && placedUntil>time &&
                   !(weights.ChaseFlow && !placedWithFlow && flow[1]>at))
                    at=Math.Max(at,placedUntil);
                if(i==3 && wizardField) at=Math.Max(at,fieldEnd);
                if((sources!=null || druid!=0) && i==3) {
                    double active=r.HasHaste?haste:r.HasVanish?vanish:r.Buff switch {
                        "WARCRY"=>war,"SUPER"=>super,"LUCKY"=>lucky,_=>0};
                    at=Math.Max(at,active);
                }
                if(at>time) {next=Math.Min(next,at); continue;}
                double rate=r.Power/Math.Max(100,r.Gcd);
                double rank=r.Gcd<=0?1e9+i:policy==0?r.Cd+rate:rate+r.Cd*1e-8;
                if(policy>=13 && i<4 && r.Gcd>0) {
                    rank=Adaptive(i,r);
                    if(weights.ChaseFlow && i<3 && flow[i]>time && r.Power>0) rank+=1e6;
                    if(weights.Preference>0) {
                        double priority=preferred==0?r.Cd+rate:preferred==1 || i==3?rate:
                            cycle!=null?(i==2?3:i==cycle[cursor]?2:1):Orders[preferred-2][i]+1;
                        if(priority>preferredScore) {preferredScore=priority;preferredSlot=i;preferredRate=rank;}
                    }
                }
                else if(policy>=2 && i<3 && r.Gcd>0)
                    rank=cycle==null?Orders[policy-2][i]+1:i==2?3:i==cycle[cursor]?2:1;
                if(policy>=25 && i<3 && r.Gcd>0) {
                    bool setup=charges[2]==0 && (policy==25 || ready[2]<=time+rules[1].Gcd);
                    rank=i switch { 2=>charges[2]>0 || policy==27?5:2, 1=>setup?4:1, _=>3 };
                }
                if(r.Dark && r.Gcd>0 && policy==1) rank=dark>0?(i==2?3:i==0?2:1):(i==1?3:1);
                if(flash==i && r.Gcd>0 && policy==1) rank=1e7;
                if(rank>score) {score=rank; pick=i;}
            }
            if(preferredSlot>=0 && preferredRate*(1+weights.Preference)>=score) pick=preferredSlot;
            if(pick<0) {time=next;continue;}
            if(pick<4) trace?.Add(pick,charges[pick]>0,time-Math.Max(hiddenUntil[pick],Math.Max(ready[pick],rules[pick].Gcd>0?gcd:0)));
            procs=0;
            var used=rules[pick];
            if(pick<3 && rules[3].Item.Key=="mv_pyro_3_garnet" && Roll(rules[3])) ready[3]=time+1;
            if(pick==0 && autoSecondary || pick==1 && autoHits || pick==2 && autoAbilities)
                count[pick]-=used.Count;
            hiddenUntil[pick]=time+Math.Max(used.Item.HiddenMs,pick>=4?500:used.Gcd>0?300:700);
            Fire(pick);
            if(rules[pick].Cd>0) for(int j=4;j<rules.Length;j++) {
                var proc=rules[j];
                if(proc.Trigger!=6 || j==pick || ready[j]>time) continue;
                if(proc.Item.Key=="it_crown_of_love" && rules[pick].Cd<longest ||
                    proc.Item.Key=="it_blackhole_charm" && rules[pick].Cd<proc.Item.A) continue;
                Fire(j,pick);
            }
            void ApplyInvulnerability() {
                int gains=pendingInvulnerability;
                pendingInvulnerability=0;
                for(int n=0;n<gains;n++) {
                    if(rules[3].Item.Key=="mv_shadow_3_ruby") damage+=BonusHit(3,rules[3].Power);
                    if(rules[1].Item.Key=="mv_ancient_1_ruby" && charges[1]==0) GrantCharge(1,2);
                    if(ruby && (charges[0]==0 || tier[0]<4)) GrantCharge(0,4);
                    foreach(int j in invulnLoot) if(ready[j]<=time && Roll(rules[j])) Fire(j,pick);
                }
            }
            if(pendingInvulnerability>0) ApplyInvulnerability();
            // Additional hits are not extra casts and never spend a GCD or trigger themselves.
            double BonusHit(int slot,double amount)=>amount*Crit(rules[slot],rules[slot].ForceCrit)*(war>time?1.2:1)*(super>time?1.3:1)*(astra>time?1.15:1);
            if(rules[0].Item.Key=="mv_hammer_0_sapphire" && (pick<4 || used.Cd>0)) damage+=BonusHit(0,rules[0].Power);
            if(rules[1].Item.Key=="mv_assassin_1_opal" && used.Cd>0) {
                damage+=BonusHit(1,rules[1].Power);
                if(ready[3]-time<=rules[1].Item.B) ready[3]=time+1;
            }
            if(pick>=4) continue;
            if(rules[0].Item.Key=="mv_assassin_0_emerald" && (used.HasVanish || used.HasHaste || used.Buff!="")) GrantCharge(0,1);
            if(pick==0 && rules[1].Item.Key=="mv_gunner_1_garnet") damage+=BonusHit(1,rules[1].Item.Damage*Chance(rules[1])*used.Item.Hits);
            if(pick==2 && rules[3].Item.Key=="mv_gunner_3_emerald") damage+=BonusHit(3,rules[3].Item.Damage*rules[3].Item.Hits);
            if(pick==1 && rules[0].Item.Key=="mv_shadow_0_sapphire") damage+=BonusHit(0,rules[0].Power);
            if(rules[0].Item.Key=="mv_shadow_0_garnet" && used.Power>0) damage+=BonusHit(0,rules[0].Item.Damage*Chance(rules[0])*used.Item.Hits);
            if(rules[0].Item.Key=="mv_hblade_0_garnet" && rules[0].Item.A>0 && ++count[0]>=rules[0].Item.A) {
                count[0]=0; damage+=BonusHit(0,rules[0].Power);
            }
            if(pick!=0 && rules[0].Item.Key=="mv_druid_0_sapphire" && !rules[0].Disabled)
                damage+=rules[0].Power*Crit(rules[0],rules[0].ForceCrit)*(war>time?1.2:1)*(super>time?1.3:1);
            if(rules[1].Item.Key=="mv_wizard_1_sapphire") {
                damage+=rules[1].Power*Crit(rules[1],false)*(war>time?1.2:1)*(astra>time?1.15:1);
            }
            if(cycle!=null && pick==cycle[cursor]) cursor=(cursor+1)%cycle.Length;
            if(gun && pick==0) ammo--;
            if(gun && pick==1) ammo=magazine;
            if(hammer) {
                hammerStock=Math.Clamp(hammerStock+(pick==2?-1:1),0,rules[2].Item.Stock);
                if(used.Item.Key=="mv_hammer_2_opal" && used.Item.B>0 && previous==2 && (chain+1)%used.Item.B==0)
                    for(int j=0;j<rules.Length;j++) if(rules[j].Cd>0 && !rules[j].NoReset) {ready[j]=time+1;stocks[j]=Math.Max(1,stocks[j]);if(j<4) recharge[j]=0;}
            }
            if((rules[2].ResetBy & (1<<pick))!=0 && Roll(rules[2])) {
                ready[2]=time+1;
                if(rules[2].Item.Key=="mv_dancer_2_sapphire")
                    stocks[2]=random.Next(Math.Max(1,(int)rules[2].Item.A),Math.Max(1,(int)rules[2].Item.B)+1);
            }
            for(int j=4;j<rules.Length;j++) {
                var r=rules[j];
                if(r.Item.Key is "it_sun_sword" or "it_night_sword") {
                    bool night=(r.Item.Key=="it_night_sword") ^ (activations[j]%2!=0);
                    if(pick==(night?1:0)) ready[j]=Math.Max(time,ready[j]-(r.Item.Key=="it_night_sword"?r.Item.B:r.Item.A));
                }
                if(pick==1 && r.Item.Key=="it_memory_greatsword" || pick==3 && r.Item.Key=="it_spear_of_remorse" ||
                   pick==0 && r.Item.Key=="it_staff_of_sorrow") ready[j]=time+r.Item.A;
                if(pick==2 && r.Item.Key=="it_throwing_dagger") ready[j]=time;
                if(r.Trigger==16) {
                    bool rain=(r.Item.Key=="it_rain_spear") ^ ((count[j]++/Math.Max(1,(int)r.Item.A))%2==1);
                    if(rain && pick==2) Fire(j,pick);
                    if(!rain && pick==0) ready[2]=Math.Max(time,ready[2]-(r.Item.B>0?r.Item.B:2000));
                    continue;
                }
                if(r.DamageSlot>=0 || r.Trigger is 14 or 15) {
                    if(r.DamageSlot>=0 && r.DamageSlot!=pick || rules[pick].Power<=0) continue;
                    if(r.Trigger==14 && (rules[pick].Gcd<=0 || rules[pick].Gcd>r.Item.A)) continue;
                    for(int hit=0;hit<rules[pick].Item.Hits && (r.Cd<=0 || ready[j]<=time);hit++)
                        if(Roll(r)) Fire(j,pick);
                    continue;
                }
                if(ready[j]>time || r.After>=0 && previous!=r.After) continue;
                if((r.Trigger==pick || r.Trigger==4 || r.Trigger==5 && rules[pick].Power==0 ||
                    r.Trigger==9 && rules[pick].Erases ||
                    r.Trigger==18 && pick<3 || r.Trigger==12 && pick<2 || r.Trigger==11 && pick>=2) && ++count[j]%r.Count==0) {
                    if(Roll(r)) Fire(j,pick);
                    else if(r.Item.Key=="it_altair_dagger") activations[j]=0;
                }
            }
            if(procs>0) for(int j=4;j<rules.Length;j++) {
                var r=rules[j];
                if(r.Trigger==10)
                    for(int n=procs;n>0 && (r.Cd<=0 || ready[j]<=time);n--) Fire(j);
                if(r.Item.Key=="it_lightning_bow") ready[j]=time;
                if(r.Item.Key=="it_vega_spear") ready[0]=time+50;
                if(r.Item.Key=="it_oni_staff") ready[2]=time+r.Item.B;
            }
            if(pendingInvulnerability>0) ApplyInvulnerability();
            chain=pick==previous?chain+1:1; previous=pick;
        }
        if(earlyDamage>=0)damage+=(damage-earlyDamage)*nightBonus;
        return damage/(length/1000d);
    }
}
