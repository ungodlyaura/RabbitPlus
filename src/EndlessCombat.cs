using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private int loop;
    private long initialLevel;
    private readonly FatigueWindow[] fatigue=Enumerable.Range(0,PartyLayout.MaxSlots).Select(_=>new FatigueWindow()).ToArray();
    private void SetLoop(int value) {
        ResetEnemyTiming();
        loop=settings.Endless?value:0;
        limits.NewLoop();
        scaledRewards.Clear();
        foreach(var f in fatigue) f.Reset();
    }
    private void InitEndless(IRNSReloaded g) {
        InitHeldSkills(g);
        InitRabbitDraw(g);
        if(!settings.Endless) return;
        InitLoopLimits(g);
        if(!g.addScriptHook("scr_runmenu_victory_setup",VictoryMenu,out victoryMenuHook) ||
           !g.addScriptHook("scr_runmenu_midrun_setup",MidrunMenu,out midrunMenuHook) ||
           !g.addScriptHook("scr_input_check",CheckPauseInput,out pauseInputHook))
            JoinLog("Ctrl+End unavailable, native menu hooks missing");
        Watch(g,"scr_player_update_status",(game,s,n,a)=>CheckFatigue(game,s),true);
        InitEnemyTiming(g);
        InitEndlessPatterns(g);
        IHook<ScriptDelegate>? hp=null,march=null;
        RValue* Health(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            var result=hp!.OriginalFunction(s,o,r,n,a);
            if(loop>0 && result!=null) *result=new RValue(result->ToDouble()*EndlessRules.Health(loop));
            return result;
        }
        RValue* Move(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if(loop==0 || FieldInt(g,s,"teamId")!=1 || Metric(g,s,"forcedMarch")==0)
                return march!.OriginalFunction(s,o,r,n,a);
            var length=g.FindValue(s,"forcedMarchLength");
            if(length==null) return march!.OriginalFunction(s,o,r,n,a);
            var original=*length;
            *length=new RValue(original.ToDouble()/EndlessRules.Speed(loop));
            try { return march!.OriginalFunction(s,o,r,n,a); }
            finally { *length=original; }
        }
        if(g.addScriptHook("scr_enemy_calc_hp_mult",Health,out hp)) supportHooks.Add(hp!);
        if(g.addScriptHook("scr_char_update_forcedmarch",Move,out march)) supportHooks.Add(march!);
    }
    private void CheckFatigue(IRNSReloaded g,CInstance* s) {
        if(loop==0 || Origin(g,s) is not (>=0 and <PartyLayout.MaxSlots and var p)) return;
        var f=fatigue[p];
        long now=Tick(g), prior=f.Until;
        bool immune=Metric(g,s,"hitInvuln")>0;
        if(prior>0 && now>=prior && !immune && Metric(g,s,"hitInvulnStart")+Metric(g,s,"hitInvulnLength")>now) {
            Assign(g,s,"hitInvuln",new RValue(true));
            immune=true;
        }
        if(!ActiveRabbit(g,s,p)) { if(!f.Vulnerable(now)) f.Reset(); return; }
        if(!f.Update(now,immune || Metric(g,s,"noCollision")>0)) return;
        if(prior!=f.Until) JoinLog($"endless fatigue p={p} start={now} until={f.Until}");
        SuppressImmunity(g,s);
    }
    private static bool ActiveRabbit(IRNSReloaded g,CInstance* s,int p) {
        var ko=AllyField(g,"playerKO",p);
        var removed=AllyField(g,"playerRemove",p);
        return (ko==null || !ko->ToBool()) && (removed==null || !removed->ToBool()) &&
            Metric(g,s,"networkLagging")==0 && Metric(g,s,"noDraw")==0;
    }
    private static void SuppressImmunity(IRNSReloaded g,CInstance* s) {
        Assign(g,s,"hitInvuln",new RValue(false));
        Assign(g,s,"noCollision",new RValue(false));
        Assign(g,s,"vanishAlpha",new RValue(1.0));
    }
}
