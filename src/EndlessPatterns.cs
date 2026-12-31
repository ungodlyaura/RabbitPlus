using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly Dictionary<(RValueType,long),string> patternNames=[];
    private readonly Dictionary<int,double> phaseStart=[];
    private readonly Dictionary<int,string> timedFinish=[];
    private readonly HashSet<int> replaying=[];

    private void ClearPhases() {
        phaseStart.Clear();
        timedFinish.Clear();
        replaying.Clear();
    }

    private string PatternName(IRNSReloaded g,RValue* arg) {
        if(arg==null || arg->Type is not (RValueType.Ref or RValueType.Real or RValueType.Int32 or RValueType.Int64)) return "";
        var key=(arg->Type,arg->Int64);
        if(patternNames.TryGetValue(key,out var name)) return name;
        if(g.ExecuteCodeFunction("script_get_name",[*arg]) is not {Type:RValueType.String} script) return "";
        name=g.GetString(&script);
        if(name.StartsWith("gml_Script_",StringComparison.Ordinal)) name=name[11..];
        return patternNames[key]=name;
    }

    private void InitEndlessPatterns(IRNSReloaded g) {
        // Keep each live phase's own controller and randomized attack state.
        // Mark the time after its one-off transformation and healing sequence.
        IHook<ScriptDelegate>? heal=null;
        RValue* PhaseHeal(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if(loop>0 && s!=null && FieldInt(g,s,"teamId")==1) {
                if(replaying.Contains(s->ID)) return r;
                phaseStart[s->ID]=Math.Max(0,Metric(g,s,"intervalEnd"));
            }
            return heal!.OriginalFunction(s,o,r,n,a);
        }
        if(g.addScriptHook("scrbp_boss_heal",PhaseHeal,out heal)) supportHooks.Add(heal!);
        else JoinLog("endless boss heal marker unavailable");
        foreach(string script in new[]{"bpatt_add","bpatt_add_spawn"}) {
            IHook<ScriptDelegate>? add=null;
            int slot=script=="bpatt_add"?0:1;
            RValue* Schedule(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
                if(loop>0 && s!=null && n>slot && FieldInt(g,s,"teamId")==1) {
                    string name=PatternName(g,a[slot]);
                    if(EndlessRules.DeadlineAttack(name)) {
                        timedFinish[s->ID]=name;
                        return r;
                    }
                }
                return add!.OriginalFunction(s,o,r,n,a);
            }
            if(g.addScriptHook(script,Schedule,out add)) supportHooks.Add(add!);
            else JoinLog($"endless deadline hook unavailable {script}");
        }
    }

    private void RepeatPhase(IRNSReloaded g,CInstance* s) {
        if(!timedFinish.Remove(s->ID,out var attack)) return;
        // Ordinary encounters often already have a repeating attack scheduled.
        // Avoid spawning another copy on top of that existing schedule.
        if(!EndlessRules.NeedsReplay(attack,Metric(g,s,"patternEnded")>0)) {
            JoinLog($"endless skipped {attack}, continuing native schedule id={s->ID}");
            return;
        }
        double end=Metric(g,s,"intervalEnd");
        double start=EndlessRules.ReplayStart(phaseStart.GetValueOrDefault(s->ID),end);
        Assign(g,s,"patternEnded",new RValue(false));
        Assign(g,s,"intervalEndF",new RValue(start));
        Assign(g,s,"intervalStart",new RValue(start));
        Assign(g,s,"intervalEnd",new RValue(start));
        Assign(g,s,"patternNextUpdate",new RValue(0.0));
        replaying.Add(s->ID);
        JoinLog($"endless replaced {attack} id={s->ID} clock={end:0}->{start:0}");
    }
}
