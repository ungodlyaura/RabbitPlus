using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly List<IHook<ScriptDelegate>> supportHooks=[];
    private SupportRound round=new();
    private bool tracking;
    private int supportSamples;
    private int invSource=-1,cdSource=-1,cdDepth;
    private readonly Dictionary<long,int> recentActions=new();
    private readonly HashSet<string> supportWarnings=[];
    private void StatWarning(string name,Exception ex) {
        if (supportWarnings.Add(name)) JoinLog($"stats {name}: {ex.Message}");
    }
    private delegate void Probe(IRNSReloaded g,CInstance* s,int n,RValue** a);
    private void Watch(IRNSReloaded g,string name,Probe before,bool after=false) {
        IHook<ScriptDelegate>? hook=null;
        RValue* Observe(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if (after) hook!.OriginalFunction(s,o,r,n,a);
            try { before(g,s,n,a); } catch(Exception ex) { StatWarning(name,ex); }
            return after?r:hook!.OriginalFunction(s,o,r,n,a);
        }
        if (g.ScriptFindId(name)>=100000 && g.addScriptHook(name,Observe,out hook)) supportHooks.Add(hook!);
        else JoinLog($"stats hook unavailable: {name}");
    }
    private static double Metric(IRNSReloaded g,CInstance* s,string key) {
        var value=g.FindValue(s,key);
        return value==null?0:value->ToDouble();
    }
    private static int Origin(IRNSReloaded g,CInstance* s)=>FieldInt(g,s,"teamId")==0?FieldInt(g,s,"playerId"):-1;
    private static long Tick(IRNSReloaded g)=>Number(g,"gametime");
    private static CInstance* Actor(IRNSReloaded g,int p) {
        var obj=AllyField(g,"player",p);
        return obj!=null && obj->Type==RValueType.Object?obj->Object:null;
    }
    private void InitSupport(IRNSReloaded g) {
        if (!settings.Support && !settings.Endless) return;
        Watch(g,"scr_char_get_hit_ally",(game,s,n,a)=>{
            if(loop>0 && Origin(game,s) is >=0 and <PartyLayout.MaxSlots and var victim) fatigue[victim].Hit(Tick(game));
            if (tracking) round.TookHit(Origin(game,s),Tick(game)+3000);
        });
        Watch(g,"scr_pattern_deal_damage_ally",(game,s,n,a)=>{
            if(loop>0 && n>=3 && a[2]->ToDouble()>0 && FieldInt(game,s,"teamId")==1) *a[2]=new RValue(2.0);
            if(loop>0 && n>=3 && a[0]->ToLong(-1) is >=0 and <PartyLayout.MaxSlots and var slot &&
                fatigue[slot].Vulnerable(Tick(game))) {
                var target=Ally(game,(int)slot);
                if(target!=null) Assign(game,target,"hitInvuln",new RValue(false));
            }
            if (!tracking || n<3 || a[2]->ToDouble()<=0) return;
            int p=(int)a[0]->ToLong(-1);
            if (!SupportRound.Player(p)) return;
            var actor=Actor(game,p);
            if (actor!=null && Metric(game,actor,"hitInvuln")>0)
                round.Contact(p,Tick(game),3000,true,false,false);
        });
        Watch(g,"scr_player_invuln",(game,s,n,a)=>{
            if(loop>0) CheckFatigue(game,s);
            if (!tracking || invSource<0 || n<1) return;
            long now=Tick(game);
            if (Metric(game,s,"hitInvulnStart")>=now-1)
                round.Protect(invSource,Origin(game,s),now+(long)Metric(game,s,"hitInvulnLength"));
        },true);
        Watch(g,"scr_char_get_shielded",(game,s,n,a)=>{
            int p=Origin(game,s);
            if(loop>0 && SupportRound.Player(p)) {
                int count=limits.Block(p);
                JoinLog($"endless shield p={p} absorbed={count} remaining={Math.Max(0,3-count)}");
            }
            if(tracking) round.Contact(p,Tick(game),3000,false,true,false);
        });
        Watch(g,"scr_battlecontroller_start_round",(game,s,n,a)=>{
            limits.StartFight();
            foreach(var f in fatigue) f.Reset();
            if(settings.Support) StartStats(game,s);
        });
        if (!settings.Support) return;
        Watch(g,"scr_battlecontroller_end_round",(game,s,n,a)=>FinishStats(game));
        Watch(g,"scr_gamecontrol_do_gameover",(game,s,n,a)=>FinishStats(game));
        Watch(g,"scr_trigger_call",ObserveTrigger);
        Watch(g,"scr_pattern_deal_damage_enemy_subtract",ObserveDamage);

        foreach(var name in new[]{"scrbp_invincibility_target","scrbp_invincibility","scrbp_run_cooldown",
            "tpat_hb_add_cooldown","tpat_hb_reset_cooldown","tpat_hb_run_cooldown","tpat_hb_run_cooldown_ext"})
            ScopeSupport(g,name);
        Watch(g,"scr_pattern_update_circle_collision",(game,s,n,a)=>CheckEvades(game,s,false));
        Watch(g,"scr_pattern_update_bullet_collision",(game,s,n,a)=>CheckEvades(game,s,true));
        foreach(var effect in new[]{"tpat_player_shield","tpat_player_shield_hbs"})
            Watch(g,effect,(game,s,n,a)=>{
                if (tracking) MarkTargets(game,s);
            });
        InitSupportDraw(g);
        JoinLog($"support tracker hooks={supportHooks.Count}");
    }
    private void ObserveTrigger(IRNSReloaded g,CInstance* s,int n,RValue** a) {
        if (!tracking || n==0) return;
        int kind=(int)a[0]->ToLong(-1);
        if (kind is not (33 or 34 or 35 or 36 or 44)) return;
        int source=Origin(g,s);
        if (!SupportRound.Player(source)) return;
        if (kind==44) {
            int slot=FieldInt(g,s,"slotId"),id=FieldInt(g,s,"uniqueId");
            if (slot is <0 or >3 || id<0) return;
            if(recentActions.Count>=16384) recentActions.Clear();
            recentActions[((long)source<<32)|(uint)id]=slot;
            long when=Tick(g);
            if(previewEnabled) AuditCast(source,slot,when);
            var start=AllyField(g,"playerGcdStart",source);
            var length=AllyField(g,"playerGcdLength",source);
            var lockTime=Cell(g.FindValue(s,"cdData"),2);
            if(start!=null && length!=null && lockTime!=null && lockTime->ToDouble()>0 && start->ToLong(-1)==when) {
                double ms=length->ToDouble();
                int mask=round.Cast(source,when,ms);
                if((mask!=0 && supportSamples<80) || (supportSamples<12 && round.InParty(1))) {
                    supportSamples++;
                    JoinLog($"support cast t={when-roundStart}ms target={source} slot={slot} gcd={ms:0}ms hasteMask={mask} saved~{(mask==0?0:ms*.25):0}ms");
                }
            }
            return;
        }
        int uid=FieldInt(g,s,"hbsUniqueId");
        if (uid<0) return;
        if (kind==36) {
            long when=Tick(g);
            round.Remove(uid,when);
            if(supportSamples<40 && FieldInt(g,s,"aflPlayerId")!=source) {
                supportSamples++;
                JoinLog($"support ended t={when-roundStart}ms id={uid}");
            }
            return;
        }
        int status=FieldInt(g,s,"statusId");
        var key=Cell(Cell(g.FindGlobalValue("hbsInfo"),status),0);
        if (key==null || key->Type!=RValueType.String) return;
        string name=SupportRound.Normalize(g.GetString(key));
        var now=Tick(g);
        var end=(long)Metric(g,s,"endTime");
        if (end<=now) end=now+(long)Metric(g,s,"initLength");
        var flat=Metric(g,s,"strength");
        if (name=="bleed" && g.utils.GetNumPlayers()>1) flat=Math.Floor(flat*.5);
        int target=FieldInt(g,s,"aflPlayerId");
        bool enemy=FieldInt(g,s,"aflTeamId")==1;
        round.Apply(uid,source,target,enemy,name,flat,end>now?end:long.MaxValue,now);
        if((enemy || target!=source) && supportSamples<60) {
            supportSamples++;
            JoinLog($"support status t={now-roundStart}ms event={kind} id={uid} from={source} {(enemy?"enemy":"ally")}={target} key={name} duration={Math.Max(0,end-now)}ms");
        }
    }
    private long nextDamageSample;
    private int hitsSinceSample;
    private void ObserveDamage(IRNSReloaded g,CInstance* s,int n,RValue** a) {
        if (!tracking || n<3 || s==null || a==null || a[1]==null || a[2]==null) return;
        int source=FieldInt(g,s,"playerId"), hb=FieldInt(g,s,"hbId");
        if (!SupportRound.Player(source)) return;
        long now=Tick(g);
        int slot=recentActions.GetValueOrDefault(((long)source<<32)|(uint)hb,-1);
        var enemy=a[1]->ToLong(-1);
        double damage=a[2]->ToDouble();
        var created=g.FindValue(s,"timeCreated");
        long at=created==null?now:created->ToLong(now);
        if(at<roundStart || at>now) at=now;
        double luckBonus=0;
        if(round.Lucky(source,at)) {
            var luck=Cell(AllyField(g,"playerStat",source),23);
            if(luck!=null) luckBonus=SupportRound.LuckGain(luck->ToDouble(),Metric(g,s,"critRatio"),Metric(g,s,"critMult"));
        }
        round.Hit(source,(int)enemy,damage,slot,now,at,luckBonus);
        AuditDamage(source,slot,enemy,damage,now);
        if(++hitsSinceSample>=512 && Environment.TickCount64>=nextDamageSample) {
            JoinLog($"combat load scene={scoreRoom} hits={hitsSinceSample} recentActions={recentActions.Count} managedMB={GC.GetTotalMemory(false)/1048576}");
            hitsSinceSample=0; nextDamageSample=Environment.TickCount64+5000;
        }
    }
    private readonly Dictionary<string,RValue> slotFieldKeys=[];
    private RValue? barAsset;
    private RValue SlotField(IRNSReloaded g,RValue slot,string key) {
        if (slot.Type==RValueType.Object && slot.Object!=null) {
            var value=g.FindValue(slot.Object,key);
            return value==null?new RValue():*value;
        }
        if (!slotFieldKeys.TryGetValue(key,out var name)) slotFieldKeys[key]=name=new RValue(key);
        return g.ExecuteCodeFunction("variable_instance_get",[slot,name])??new RValue();
    }
    private void ScopeSupport(IRNSReloaded g,string name) {
        bool protection=name.StartsWith("scrbp_invincibility");
        IHook<ScriptDelegate>? hook=null;
        RValue* Scope(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if (!tracking || g.utils.GetNumPlayers()<2) return hook!.OriginalFunction(s,o,r,n,a);
            int previous=invSource,prevCd=cdSource;
            var before=new List<(RValue Slot,int Target,double Left)>();
            long now=Tick(g);
            try {
                if (protection) invSource=Origin(g,s);
                else {
                    cdSource=Origin(g,s);
                    if (cdDepth++==0 && round.InParty(cdSource) && cdSource<g.utils.GetNumPlayers()) {
                        // A pattern may operate on one slot, a list, or a whole party.
                        barAsset??=g.ExecuteCodeFunction("asset_get_index",[new RValue("obj_hotbarSlot")]);
                        var list=g.FindValue(s,"ts_hbslots");
                        int count=name=="scrbp_run_cooldown"?0:ListCount(g,list,128);
                        var slots=count>0?Enumerable.Range(0,count).Select(i=>Entry(g,list,i)).ToList():
                            barAsset is {} asset && (asset.Type==RValueType.Ref || asset.ToLong(-1)>=0)?Instances(g,asset,128):[];
                        foreach(var slot in slots) {
                            int target=(int)SlotField(g,slot,"playerId").ToLong(-1);
                            if (!round.InParty(target) || target>=g.utils.GetNumPlayers() || target==cdSource || SlotField(g,slot,"teamId").ToLong(-1)!=0) continue;
                            double left=SlotLeft(g,slot,now);
                            if (left>0) before.Add((slot,target,left));
                        }
                    }
                }
            } catch(Exception ex) { StatWarning(name,ex); }
            try {
                var result=hook!.OriginalFunction(s,o,r,n,a);
                try {
                    foreach(var slot in before) {
                        double after=SlotLeft(g,slot.Slot,now);
                        round.Reduction(cdSource,slot.Target,slot.Left,after);
                        if(after<slot.Left && supportSamples<90) {
                            supportSamples++;
                            JoinLog($"support cooldown t={now-roundStart}ms from={cdSource} ally={slot.Target} slot={SlotField(g,slot.Slot,"slotId").ToLong(-1)} before={slot.Left:0}ms after={after:0}ms");
                        }
                    }
                } catch(Exception ex) { StatWarning(name,ex); }
                return result;
            } finally {
                if (!protection) cdDepth--;
                invSource=previous; cdSource=prevCd;
            }
        }
        if (g.ScriptFindId(name)>=100000 && g.addScriptHook(name,Scope,out hook)) supportHooks.Add(hook!);
    }
    private double SlotLeft(IRNSReloaded g,RValue slot,long now) =>
        Math.Max(0,SlotField(g,slot,"cooldownStarted").ToDouble()+SlotField(g,slot,"cooldownLength").ToDouble()-now);
}
