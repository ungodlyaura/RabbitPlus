using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly FightLimits limits=new();
    private readonly HashSet<int> scaledRewards=[];

    // The priority scan tests input before it tries to queue. Ignore a disabled
    // slot at that first test so the next held action still gets considered.
    private void InitHeldSkills(IRNSReloaded g) {
        IHook<ScriptDelegate>? input=null;
        int script=g.ScriptFindId("scr_hotbarslot_can_queue");
        var data=script>=100000?g.GetScriptData(script-100000):null;
        ScriptDelegate? canQueue=data==null || data->Functions==null || data->Functions->Function==0
            ? null : System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer<ScriptDelegate>(data->Functions->Function);
        RValue* Filter(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            var ret=input!.OriginalFunction(s,o,r,n,a);
            if(ret==null || !ret->ToBool() || s==null || n!=3) return ret;
            if(s->ID==stationId && a[0]->ToLong(-1)==16 && a[1]->ToLong(-1)==0) {
                int player=(int)a[2]->ToLong(-1);
                if(!previewMenu && !debugOpen && Number(g,"uiState")==3 &&
                   (!(steamHost || steamClient) || IsPlayerOwnedByClient(g,s,Number(g,"clientOwnId"),player))) {
                    stationRequest.Arm(stationPause,1,Environment.TickCount64);
                    JoinLog($"settings requested player={player} guest={steamClient || clientController}");
                }
                *ret=new RValue(false);return ret;
            }
            // scr_input_check_p(action, mode, player). Only filter held skill
            // checks. Preserve taps, releases, menu inputs and native key bindings.
            if(a[1]->ToLong(-1)!=2 || a[0]->ToLong(-1)<0 ||
                FieldInt(g,s,"keybind")!=a[0]->ToLong() ||
                Origin(g,s) is not (>=0 and <PartyLayout.MaxSlots and var p) || a[2]->ToLong(-1)!=p) return ret;
            var cd=g.FindValue(s,"cdData");
            var type=Cell(cd,0);
            if(type==null) return ret;
            long mode=type->ToLong();
            var cost=Cell(cd,4);
            bool blocked=Metric(g,s,"isCrossedOut")>0;
            double time=Metric(g,s,"milSecLeft");
            bool ready=HeldSkill.Ready(blocked,time,mode,Metric(g,s,"stock"),cost==null?0:cost->ToDouble());
            if(ready) {
                if(canQueue==null) return ret;
                var allowed=new RValue();
                var verdict=canQueue(s,o,&allowed,0,null);
                if(verdict==null || verdict->ToBool()) return ret;
            }
            *ret=new RValue(false);
            // Preserve a deliberately buffered tap during its cooldown.
            if(!blocked && time>0) return ret;
            var queued=AllyField(g,"hbQueuedId",p);
            int id=FieldInt(g,s,"uniqueId");
            if(queued!=null && id>=0 && queued->ToLong(-1)==id) *queued=new RValue(-1.0);
            return ret;
        }
        if(g.addScriptHook("scr_input_check_p",Filter,out input)) supportHooks.Add(input!);
        else JoinLog("held ability filter unavailable");
    }

    private void ScaleReward(IRNSReloaded g,CInstance* s) {
        if(s==null) return;
        if(Metric(g,s,"started")>0) { scaledRewards.Remove(s->ID); return; }
        if(scaledRewards.Contains(s->ID)) return;
        int p=FieldInt(g,s,"playerId");
        var gold=g.FindValue(s,"goldAmount");
        if(!SupportRound.Player(p) || gold==null || gold->ToLong()<=0) return;
        scaledRewards.Add(s->ID);
        WriteBalance(gold,limits.Gold(p,gold->ToLong()));
    }

    private void InitLoopLimits(IRNSReloaded g) {
        IHook<ScriptDelegate>? flag=null,bonus=null;
        RValue* Shield(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            var ret=flag!.OriginalFunction(s,o,r,n,a);
            // Native ally damage checks flag 2 for the hit-absorbing shield.
            if(loop>0 && settings.ProtectionLimits && ret!=null && n==3 && a[0]->ToLong(-1)==0 &&
                a[1]->ToLong(-1) is >=0 and <PartyLayout.MaxSlots and var p && a[2]->ToLong() is 1 or 2 or 32) {
                if((a[2]->ToLong()==2 && !limits.Protected((int)p)) || fatigue[p].Vulnerable(Tick(g)))
                    *ret=new RValue(false);
            }
            return ret;
        }
        RValue* Bonus(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if(loop==0 || !settings.HalfGold || Origin(g,s) is not (>=0 and <PartyLayout.MaxSlots and var p)) return bonus!.OriginalFunction(s,o,r,n,a);
            var wallet=GetShopGold(g,p);
            long before=wallet==null?-1:wallet->ToLong(-1);
            var result=bonus!.OriginalFunction(s,o,r,n,a);
            wallet=GetShopGold(g,p);
            if(wallet!=null && before>=0 && wallet->ToLong()>before)
                WriteBalance(wallet,before+limits.Gold(p,wallet->ToLong()-before));
            return result;
        }
        if(g.addScriptHook("scr_hbsflag_check",Shield,out flag)) supportHooks.Add(flag!);
        else JoinLog("shield limit unavailable");
        if(g.addScriptHook("tpat_player_add_gold",Bonus,out bonus)) supportHooks.Add(bonus!);
        else JoinLog("gold bonus limit unavailable");
    }

    private bool fadeTeam;
    private void PollTeamVisibility(IRNSReloaded g) {
        if(Number(g,"uiState")!=3 || Number(g,"chatShown")>0 || !(At(g.FindGlobalValue("playerNum"),0)>=2) || runInventory==null) return;
        // H and left stick click. Only read edges, leaving gameplay input unchanged.
        bool pressed=g.ExecuteCodeFunction("keyboard_check_pressed",[new RValue(72.0)])?.ToBool()==true;
        long count=g.ExecuteCodeFunction("gamepad_get_device_count",[])?.ToLong()??0;
        for(int i=0;!pressed && i<count;i++)
            pressed=g.ExecuteCodeFunction("gamepad_button_check_pressed",[new RValue((double)i),new RValue(32779.0)])?.ToBool()==true;
        if(!pressed) return;
        fadeTeam=!fadeTeam;
        JoinLog($"teammate transparency={fadeTeam}");
    }
    private void InitRabbitDraw(IRNSReloaded g) {
        IHook<ScriptDelegate>? draw=null;
        RValue* Draw(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if(s==null || (!fadeTeam && loop==0)) return draw!.OriginalFunction(s,o,r,n,a);
            int p=Origin(g,s);
            if(!PartyLayout.Current.Contains(p)) return draw!.OriginalFunction(s,o,r,n,a);
            bool marker=loop>0 && fatigue[p].Vulnerable(Tick(g)) && ActiveRabbit(g,s,p);
            if(marker) SuppressImmunity(g,s);
            long own=fadeTeam?Number(g,"clientOwnId"):-1;
            int owner=fadeTeam?FieldInt(g,s,"clientId"):-1;
            bool fade=fadeTeam && (steamHost || steamClient || hostController || clientController ? own>=0 && owner>=0 && owner!=own : p!=0);
            // obj_ally passes x, y, facing and vanishAlpha. Keep the original
            // opacity for stealth, the local rabbit and subsequent draw calls.
            RValue* ret;
            if(fade && n==4 && a[3]!=null) {
                var opacity=new RValue(a[3]->ToDouble()*Math.Clamp(settings.TeammateOpacity,0,100)/100.0);
                RValue** copy=stackalloc RValue*[4]{a[0],a[1],a[2],&opacity};
                ret=draw!.OriginalFunction(s,o,r,n,copy);
            } else ret=draw!.OriginalFunction(s,o,r,n,a);
            if(!marker) return ret;
            double x=s->x,y=s->y-56;
            var color=g.ExecuteCodeFunction("draw_get_color",[]);
            var alpha=g.ExecuteCodeFunction("draw_get_alpha",[]);
            if(color==null || alpha==null) return ret;
            try {
                g.ExecuteCodeFunction("draw_set_alpha",[new RValue(1.0)]);
                g.ExecuteCodeFunction("draw_set_color",[new RValue(0x22172B)]);
                g.ExecuteCodeFunction("draw_circle",[new RValue(x),new RValue(y),new RValue(13.0),new RValue(false)]);
                g.ExecuteCodeFunction("draw_set_color",[new RValue(0x3633E5)]);
                g.ExecuteCodeFunction("draw_circle",[new RValue(x),new RValue(y),new RValue(11.0),new RValue(false)]);
                g.ExecuteCodeFunction("draw_set_color",[new RValue(0xFFFFFF)]);
                for(int sign=-1;sign<=1;sign+=2)
                    g.ExecuteCodeFunction("draw_line_width",[new RValue(x-5),new RValue(y-5*sign),
                        new RValue(x+5),new RValue(y+5*sign),new RValue(3.0)]);
            } finally {
                g.ExecuteCodeFunction("draw_set_color",[color.Value]);
                g.ExecuteCodeFunction("draw_set_alpha",[alpha.Value]);
            }
            return ret;
        }
        if(g.addScriptHook("scr_player_draw",Draw,out draw)) supportHooks.Add(draw!);
        else JoinLog("fatigue marker unavailable");
    }
}
