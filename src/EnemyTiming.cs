using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    // An enemy warning may be attached to a player, or have no owner at all.
    // Remember which effects were created by an enemy attack, including its
    // nested bullet patterns. Never speed up the global game clock.
    private bool enemyScript,animationTiming;
    private readonly HashSet<int> hostileEffects=[];
    private readonly HashSet<int> normalEffects=[];
    private readonly HashSet<int> acceleratedObjects=[];
    private readonly Dictionary<int,double> cueBirth=[];
    private readonly HashSet<string> timingLog=[];
    private void ResetEnemyTiming() {
        hostileEffects.Clear();
        normalEffects.Clear();
        acceleratedObjects.Clear();
        cueBirth.Clear();
        timingLog.Clear();
        ClearPhases();
    }
    private void TimingLog(string kind) {
        if(timingLog.Add(kind)) JoinLog($"endless timing {kind} speed={EndlessRules.Speed(loop):F2} scene-loop={loop}");
    }
    private void ObserveTimingEvent(IRNSReloaded g,CInstance* s,string name) {
        if(s==null || loop<=0) return;
        if(name=="gml_Object_obj_pattern_CleanUp_0" || name=="gml_Object_obj_patternDestroyer_CleanUp_0") {
            acceleratedObjects.Remove(s->ID);
            timedFinish.Remove(s->ID);
            phaseStart.Remove(s->ID);
            replaying.Remove(s->ID);
            return;
        }
        if(name.StartsWith("gml_Object_eff_",StringComparison.Ordinal) && name.EndsWith("_Create_0",StringComparison.Ordinal) &&
           (enemyScript || EnemyTiming.Warning(name))) {
            if(animationTiming) normalEffects.Add(s->ID);
            else hostileEffects.Add(s->ID);
            return;
        }
        if(name=="gml_Object_obj_effect_Create_0") {
            if(animationTiming) normalEffects.Add(s->ID);
            if(enemyScript && !animationTiming) hostileEffects.Add(s->ID);

            return;
        }
        if(name=="gml_Object_obj_effect_Step_0") {
            // Origin metadata also covers native effects created outside the
            // pattern callback. Player casts and GUI feedback keep normal time.
            if(!normalEffects.Contains(s->ID) && !hostileEffects.Contains(s->ID) && FieldInt(g,s,"originTeamId")==1 &&
               FieldInt(g,s,"isBattle")==1 && FieldInt(g,s,"isGui")!=1)
                hostileEffects.Add(s->ID);
            return;
        }
        if(name is "gml_Object_obj_pattern_Step_0" or "gml_Object_obj_enemy_Step_0" or
           "gml_Object_obj_enemyEnrageProc_Step_0" or "gml_Object_obj_patternTransformer_Step_0" or
           "gml_Object_obj_patternTransformerSmall_Step_0" or "gml_Object_obj_patternDestroyer_Step_0") {
            if(FieldInt(g,s,"teamId")==1) {
                acceleratedObjects.Add(s->ID);
                TimingLog(name);
            } else acceleratedObjects.Remove(s->ID);
            return;
        }
        if(!name.StartsWith("gml_Object_obj_battleDeco_",StringComparison.Ordinal)) return;
        if(name.EndsWith("_Create_0",StringComparison.Ordinal)) {
            cueBirth[s->ID]=MetricGlobalTime(g);
            acceleratedObjects.Remove(s->ID);
            if(enemyScript) hostileEffects.Add(s->ID);
            return;
        }
        if(!name.Contains("_Step_",StringComparison.Ordinal) || acceleratedObjects.Contains(s->ID)) return;
        var cue=name.AsSpan("gml_Object_obj_battleDeco_".Length);
        cue=cue[..cue.LastIndexOf("_Step_")];
        bool spawned=hostileEffects.Contains(s->ID);
        if(!EnemyTiming.BossCue(cue) && !spawned) return;
        acceleratedObjects.Add(s->ID);
        TimingLog(name);
        if(!cueBirth.Remove(s->ID,out double birth)) birth=MetricGlobalTime(g);
        // These particular fields are absolute gametime timestamps, unlike
        // lifespan, warnTime and the other relative timegt fields.
        if(cue=="movecheck_under") Shorten(g,s,"endTime",birth);
        if(cue.StartsWith("gravity_") || cue.StartsWith("deathwall") || cue.StartsWith("fieldwall") ||
           cue=="butterfly" || cue=="astralseal") Shorten(g,s,"deleteTime",birth);
        if(cue=="generic_countdown" || cue=="astralseal") Shorten(g,s,"countdownBetween",0);
    }
    private static double MetricGlobalTime(IRNSReloaded g) {
        var time=g.FindGlobalValue("gametime");
        return time==null?0:time->ToDouble();
    }
    private void Shorten(IRNSReloaded g,CInstance* s,string key,double start) {
        var v=g.FindValue(s,key);
        if(v==null || v->Type is not (RValueType.Real or RValueType.Int32 or RValueType.Int64)) return;
        var old=v->ToDouble();
        var next=EnemyTiming.Deadline(start,old,loop);
        if(next!=old) *v=new RValue(next);
    }
    private void SpeedClock(IRNSReloaded g,CInstance* s,string prefix) {
        if(loop<=0 || s==null || normalEffects.Contains(s->ID) || !(acceleratedObjects.Contains(s->ID) || hostileEffects.Contains(s->ID))) return;
        var current=g.FindValue(s,prefix=="gt"?"timegt_current":"timect_current");
        var start=g.FindValue(s,prefix=="gt"?"timegt_starttime":"timect_starttime");
        if(current==null || start==null) return;
        var now=current->ToDouble();
        double extra=EnemyTiming.Extra(now,Metric(g,s,prefix=="gt"?"timegt_previous":"timect_previous"),loop);
        if(extra<=0) return;
        *current=new RValue(now+extra);
        *start=new RValue(start->ToDouble()-extra);
    }
    private long lastPatternAction=-1;
    private int lastPatternId=-1,lastPatternTeam=-1,lastPatternPlayer=-1;
    private void HookAttackSource(IRNSReloaded g,string script) {
        IHook<ScriptDelegate>? hook=null;
        RValue* Source(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if(s!=null && s->ID!=lastPatternId && (steamClient || steamHost) &&
               script is "scr_pattern_update" or "scr_pattern_update_external") {
                lastPatternId=s->ID;
                lastPatternTeam=FieldInt(g,s,"teamId");
                lastPatternPlayer=FieldInt(g,s,"playerId");
                var action=g.FindValue(s,"actionScript");
                lastPatternAction=action==null?-1:action->Type==RValueType.Ref?action->Int64:action->ToLong(-1);
            }
            if(loop<=0 || s==null) return hook!.OriginalFunction(s,o,r,n,a);
            bool prior=enemyScript;
            enemyScript=acceleratedObjects.Contains(s->ID);
            try {
                var result=hook!.OriginalFunction(s,o,r,n,a);
                if(timedFinish.Count!=0 && script is "scr_pattern_update" or "scr_pattern_update_external")
                    RepeatPhase(g,s);
                return result;
            } finally { enemyScript=prior; }
        }
        if(g.addScriptHook(script,Source,out hook)) supportHooks.Add(hook!);
        else JoinLog($"endless missing source {script}");
    }
    private void HookTimingField(IRNSReloaded g,string script,string field,bool animation) {
        IHook<ScriptDelegate>? hook=null;
        RValue* Timed(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if(loop<=0 || s==null || FieldInt(g,s,"teamId")!=1 || animation && animationTiming)
                return hook!.OriginalFunction(s,o,r,n,a);
            var v=g.FindValue(s,field);
            if(v==null || v->ToDouble()<=0) return hook!.OriginalFunction(s,o,r,n,a);
            var original=*v;
            bool previous=animationTiming;
            if(animation) animationTiming=true;
            double speed=EndlessRules.Speed(loop);
            *v=new RValue(animation?original.ToDouble()*speed:original.ToDouble()/speed);
            try { return hook!.OriginalFunction(s,o,r,n,a); }
            finally {
                animationTiming=previous;
                var current=g.FindValue(s,field);
                if(current!=null) *current=original;
            }
        }
        if(g.addScriptHook(script,Timed,out hook)) supportHooks.Add(hook!);
        else JoinLog($"endless missing timer {script}");
    }
    private void HookCountdown(IRNSReloaded g,string script,int duration,bool offset=true) {
        IHook<ScriptDelegate>? hook=null;
        RValue* Display(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if(loop<=0 || s==null || n<=duration || n>16 || !enemyScript && FieldInt(g,s,"teamId")!=1)
                return hook!.OriginalFunction(s,o,r,n,a);
            // Native countdown lists store absolute game time plus an offset.
            // Use private argument copies, since the caller may reuse its values.
            RValue** args=stackalloc RValue*[n];
            RValue* values=stackalloc RValue[2];
            for(int i=0;i<n;i++) args[i]=a[i];
            for(int i=duration;i<n && i<=duration+(offset?1:0);i++) {
                if(a[i]==null || a[i]->Type is not (RValueType.Real or RValueType.Int32 or RValueType.Int64)) continue;
                double amount=a[i]->ToDouble();
                if(i==duration && amount<=0) continue;
                values[i-duration]=new RValue(amount/EndlessRules.Speed(loop));
                args[i]=values+(i-duration);
            }
            TimingLog(script);
            return hook!.OriginalFunction(s,o,r,n,args);
        }
        if(g.addScriptHook(script,Display,out hook)) supportHooks.Add(hook!);
        else JoinLog($"endless missing countdown {script}");
    }
    private void InitEnemyTiming(IRNSReloaded g) {
        Watch(g,"scr_timegt_update",(game,s,n,a)=>SpeedClock(game,s,"gt"),true);
        Watch(g,"scr_timect_update",(game,s,n,a)=>SpeedClock(game,s,"ct"),true);
        HookAttackSource(g,"scr_pattern_update");
        HookAttackSource(g,"scr_pattern_update_external");
        foreach(var type in new[]{"bullet","laser","ray","line","circle","cone","donut"})
            HookAttackSource(g,$"scr_pattern_update_{type}_subpattern");
        foreach(var name in new[]{"scrbp_animation","scrbp_spawn_animation","scrbp_summon_animation"})
            HookTimingField(g,name,"patternSpeed",true);
        HookTimingField(g,"scrbp_add_hbs","hbsDuration",false);
        HookCountdown(g,"scrbp_attacklock",0,false);
        HookCountdown(g,"scrbp_movelock",0,false);
        HookCountdown(g,"scrbp_movelock_target",1,false);
        HookCountdown(g,"scrbp_movespeed_mult",1,false);
        HookCountdown(g,"scrbp_movespeed_mult_sec",1,false);
        HookCountdown(g,"scrbp_summon_forcemarch",2,false);
        HookCountdown(g,"scr_cddisp_add_timer_pl",4);
        HookCountdown(g,"scr_cddisp_add_timer_pos",5);
        HookCountdown(g,"scr_cddisp_add_spr_pl",8);
        HookCountdown(g,"scr_cddisp_add_spr_pos",9);
    }
}
