using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private bool modifiersStopped,assistedRun,lateParticipant;
    private bool NoUnlocks=>assistedRun || lateParticipant;
    private readonly Dictionary<int,(int Actor,int Target)> startingHealth=[];
    private bool EasierRules=>!settings.ProtectionLimits || settings.HostDebug || settings.StartSpeed<100 ||
        defaultHearts>0 && settings.StartHearts>defaultHearts;
    private readonly HashSet<ulong> latePeers=[];
    private int restrictedPlayers,defaultHearts;
    private double originalRate;
    private int appliedSpeed=100;
    private bool heartOverride;
    private long nextModifierStep;
    private void InstallRewardGuards(IRNSReloaded g) {
        Watch(g,"scr_statcontroller_update_base",AfterBaseStats,true);
        foreach(string script in new[]{"scr_steam_achievement","scr_unlock_check","scr_unlock_check_local",
                "scr_unlock_check_online","scr_unlock_trinket",
                "scr_unlock_trinket_local","scr_unlock_trinket_client","scr_unlock_other",
                "scr_unlock_other_local","scr_unlock_other_client"}) {
            IHook<ScriptDelegate>? hook=null;
            RValue* Grant(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
                if(!NoUnlocks)return hook!.OriginalFunction(s,o,r,n,a);
                if(r!=null)*r=new RValue(false);
                return r;
            }
            if(g.addScriptHook(script,Grant,out hook))supportHooks.Add(hook!);
            else JoinLog($"reward guard unavailable {script}");
        }
    }

    private void RestoreRate(IRNSReloaded g) {
        if(originalRate>0)g.ExecuteCodeFunction("game_set_speed",[originalRate,0.0]);
        originalRate=0;appliedSpeed=100;
    }
    private void ResetModifiers(IRNSReloaded g,bool loopRestart) {
        chestHealed=false;potionStart=-1;
        RestoreRate(g);
        startingHealth.Clear();heartOverride=false;skillChecks.Clear();nextModifierStep=nextSkillCheck=0;
        ResetLootClock();
        if(loopRestart)return;
        latePeers.Clear();restrictedPlayers=defaultHearts=0;
        assistedRun=lateParticipant=false;
    }
    private void MarkAssisted(string reason) {
        if(assistedRun)return;
        assistedRun=true;
        JoinLog($"achievements and unlocks disabled for run: {reason}");
    }
    private void ApplyRunModifiers(IRNSReloaded g) {
        long now=Environment.TickCount64;
        if((steamClient || clientController) && !coopLobby.IsReady)return;
        if(modifiersStopped || now<nextModifierStep || CurrentShop(g)<1 || voting || loopPending)return;
        nextModifierStep=now+180;
        int players=g.utils.GetNumPlayers();
        if(players<1 || players>PartyLayout.Current.Slots || RemovalMask(g)!=0)return;
        if(resume!=null || remoteRoute!=null || carryParty!=null)return;
        if(CurrentShop(g)>1 && EasierRules)MarkAssisted("lobby rules");
        if(debugFps==0 && settings.StartSpeed!=appliedSpeed) {
            if(originalRate==0)originalRate=g.ExecuteCodeFunction("game_get_speed",[0.0])?.ToDouble()??0;
            if(originalRate is >=1 and <=1000) {
                g.ExecuteCodeFunction("game_set_speed",[originalRate*settings.StartSpeed/100.0,0.0]);
                appliedSpeed=settings.StartSpeed;
                JoinLog($"game speed={appliedSpeed}% base={originalRate}");
            }
        }
        ApplyHearts(g,players,false);
    }

    // Native stat refresh rewrites base HP from scr_diffswitch before applying
    // equipment. Reapply only the difference to preserve equipment modifiers.
    private void AfterBaseStats(IRNSReloaded g,CInstance* s,int n,RValue** a) {
        if((steamClient || clientController) && !coopLobby.IsReady)return;
        if(modifiersStopped || resume!=null || remoteRoute!=null || carryParty!=null || CurrentShop(g)<1)return;
        int count=g.utils.GetNumPlayers();
        if(count>0 && count<=PartyLayout.Current.Slots)ApplyHearts(g,count,true);
    }
    private void ApplyHearts(IRNSReloaded g,int players,bool rebuilt) {
        bool lobby=CurrentShop(g)==1 && loop==0 && entering==null && !lateParticipant && !inRun;
        if(settings.StartHearts==0 && !heartOverride && debugMax==0 && !rebuilt && defaultHearts>0)return;
        for(int p=0;p<players;p++) {
            var hp=AllyField(g,"playerHp",p);
            var max=Cell(AllyField(g,"playerStat",p),1);
            var basis=Cell(AllyField(g,"playerBaseStat",p),1);
            int current=DebugNumber(max),baseValue=DebugNumber(basis);
            if(current<=0 || baseValue<=0 || hp==null || DebugNumber(hp)<0)continue;
            if(rebuilt || defaultHearts==0)defaultHearts=baseValue;
            int target=settings.StartHearts==0?defaultHearts:settings.StartHearts;
            if(p==0 && debugMax>0) {
                if(current!=debugMax)WriteBalance(max,debugMax);
                if(hp->ToLong()>debugMax)WriteBalance(hp,debugMax);
                continue;
            }
            if(settings.StartHearts==0 && !heartOverride)continue;
            if(target>defaultHearts && !lobby)MarkAssisted("extra starting hearts");
            int delta=target-baseValue;
            int adjusted=Math.Max(1,current+delta);
            if(delta!=0) {
                if(basis!=max)WriteBalance(basis,target);
                WriteBalance(max,adjusted);
                if(!rebuilt)JoinLog($"starting HP p={p} native={defaultHearts} max={adjusted} delta={delta}");
            }
            // Only fill in the initial lobby. Never heal on a stat refresh,
            // checkpoint restore or reconnect outside the starting room.
            bool fill=false;
            if(lobby && hp->ToLong()>0) {
                var actor=Ally(g,p);
                if(actor!=null && (!startingHealth.TryGetValue(p,out var last) || last!=(actor->ID,target))) {
                    startingHealth[p]=(actor->ID,target);
                    fill=true;
                }
            }
            if(hp->ToLong()>0 && (fill || hp->ToLong()>adjusted))
                WriteBalance(hp,adjusted);
        }
        heartOverride=settings.StartHearts!=0;
    }

    private void RuleNotice(IRNSReloaded g) {
        bool timer=lootLabelUntil>Environment.TickCount64 && settings.PickSeconds>=0;
        if(!timer && !NoUnlocks)return;
        RValue? Call(string key,params RValue[] a)=>g.ExecuteCodeFunction(key,a);
        var color=Call("draw_get_color");var alpha=Call("draw_get_alpha");
        var font=Call("draw_get_font");var align=Call("draw_get_halign");var vertical=Call("draw_get_valign");
        if(color==null || alpha==null || font==null || align==null || vertical==null)return;
        double w=Call("display_get_gui_width")?.ToDouble()??1920,h=Call("display_get_gui_height")?.ToDouble()??1080;
        double scale=Math.Min(w/1920,h/1080);
        void Label(string text,double x,double y,int tint) {
            if(!menuText.TryGetValue(text,out var value))menuText[text]=value=new RValue(text);
            double factor=24*scale/Math.Max(1,Call("string_height",value)?.ToDouble()??1);
            double half=(Call("string_width",value)?.ToDouble()??1)*factor/2+12*scale;
            Call("draw_set_alpha",0.85);Call("draw_set_color",0x17141B);
            DrawRectangle(g,x-half,y-4*scale,x+half,y+28*scale,false);
            Call("draw_set_alpha",1.0);Call("draw_set_color",tint);
            Call("draw_text_transformed",x,y,value,factor,factor,0.0);
        }
        try {
            Call("draw_set_halign",1.0);Call("draw_set_valign",0.0);
            if(hintFont.Type==RValueType.Ref || hintFont.ToLong(-1)>=0)Call("draw_set_font",hintFont);
            if(NoUnlocks)Label("Achievements disabled",w-335*scale,12*scale,0x9898FF);
            if(timer)Label($"Auto-pick in {lootSeconds}s",w/2,12*scale,0x86DEFF);
        } finally {
            Call("draw_set_color",color.Value);Call("draw_set_alpha",alpha.Value);
            Call("draw_set_font",font.Value);Call("draw_set_halign",align.Value);Call("draw_set_valign",vertical.Value);
        }
    }
}
