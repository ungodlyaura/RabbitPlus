using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? spawnStation,makeSelector;
    private int stationId=-1,stationPause=-1,opacityId=-1;
    private readonly NativeMenuRequest stationRequest=new();
    private bool makingReturn;
    private int defaultsButton=-1;
    private RValue eligibilityLabel;
    private bool lastEligibility;
    private string EligibilityText()=>(NoUnlocks || EasierRules)?"ACHIEVEMENTS DISABLED":"ACHIEVEMENTS ENABLED";
    private void ResetStation(IRNSReloaded g) {
        if(steamClient || clientController || CurrentShop(g)!=1)return;
        uint old=LobbyRules.Pack(settings);
        ApplyRules(LobbyRules.Pack(new Settings {LobbySize=settings.LobbySize}));
        if(!SaveOptions()) { ApplyRules(old); return; }
        nextJoinPulse=0;
        ruleSelectors.Clear();
        JoinLog("lobby settings restored to defaults");
    }
    private void StationButton(IRNSReloaded g,CInstance* s,bool defaults,double x) {
        makingReturn=true;
        try {
            g.ExecuteScript("scr_runmenu_make_button",s,s,[new RValue(defaults?"rp_defaults":"continue_run"),
                new RValue(defaults?"RESTORE DEFAULTS":"RETURN"),gearSprite,0.0,x,395.0,710.0,108.0,
                (double)g.ScriptFindId("scr_runmenu_midrun_continue")]);
            if(returnButton!=null) {
                if(defaults)defaultsButton=returnButton->ID;
                Assign(g,returnButton,"spriteOffsetX",new RValue(-300.0));
                Assign(g,returnButton,"spriteSc",new RValue(0.62));
            }
        } finally {makingReturn=false;returnButton=null;}
    }
    private CInstance* returnButton;
    private bool spawningStation,stationNamed;
    private RValue gearSprite;
    private int bindingSelector=-1;
    private readonly Dictionary<int,int> ruleSelectors=[];
    private int[] opacityValues=[0,10,25,50,75,100];

    // Spawn a second native trinket station. Its proximity, prompt, animation,
    // focus and interaction are handled by the same NPC as the original.
    private RValue* SpawnStation(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        var ret=spawnStation!.OriginalFunction(s,o,r,n,a);
        if(n==2 && gameRef?.TryGetTarget(out var g)==true) EnsureStation(g!,s,o);
        return ret;
    }
    private long retryStation;
    private void EnsureStation(IRNSReloaded g,CInstance* s,CInstance* o) {
        if(stationId>=0 || spawningStation || spawnStation==null || pauseInputHook==null ||
           midrunMenuHook==null || CurrentShop(g)!=1 || Environment.TickCount64<retryStation) return;
        retryStation=Environment.TickCount64+1000;
        RValue x=new(960.0),y=new(222.0),extra=new();
        RValue** pos=stackalloc RValue*[2]{&x,&y};
        spawningStation=true;
        try { spawnStation.OriginalFunction(s,o,&extra,2,pos); }
        finally { spawningStation=false; }
        JoinLog($"lobby station id={stationId} guest={steamClient || clientController}");
    }

    private void StationDraw(IRNSReloaded g,CInstance* s) {
        if(!stationNamed) {
            g.ExecuteCodeFunction("variable_instance_set",[(double)s->ID,new RValue("interactString"),new RValue("Rabbit+")]);
            stationNamed=true;
        }
        if(gearSprite.Type!=RValueType.Ref)return;
        Assign(g,s,"sprite",gearSprite);
        Assign(g,s,"currentAnimationFrame",new RValue(5.0));
        Assign(g,s,"characterDrawScale",new RValue(0.60));
    }

    private void MakeRule(IRNSReloaded g,CInstance* s,int index,string key,string name,double x,double y,double width,int selected,string[] values) {
        var args=new RValue[8+values.Length*2];
        args[0]=new(key);args[1]=new(name);args[2]=new(x);args[3]=new(y);
        args[4]=new(width);args[5]=new(60.0);args[6]=new((double)selected);
        args[7]=new((double)g.ScriptFindId("scr_nothing"));
        for(int i=0;i<values.Length;i++) {
            args[8+2*i]=new(values[i]);args[9+2*i]=new((double)i);
        }
        bindingSelector=index;
        try { g.ExecuteScript("scr_runmenu_make_selector",s,s,args); }
        finally { bindingSelector=-1; }
    }
    private RValue* MakeOptionSelector(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        // Build before Show Border. GameMaker configures the last selector
        // after this function returns and must still see its original object.
        if(bindingSelector<0 && n>=8 && a[0]->Type==RValueType.String &&
           gameRef?.TryGetTarget(out var g)==true && g!.GetString(a[0])=="stage_border") {
            int value=Math.Clamp(settings.TeammateOpacity,0,100);
            if(!opacityValues.Contains(value))opacityValues=opacityValues.Append(value).Order().ToArray();
            MakeRule(g,s,LobbyRules.Opacity,"rp_fade","FADED ALLIES",a[2]->ToDouble(),a[3]->ToDouble()+62,a[4]->ToDouble(),
                Array.IndexOf(opacityValues,value),opacityValues.Select(v=>v+"%").ToArray());
        }
        return makeSelector!.OriginalFunction(s,o,r,n,a);
    }

    private void RuleStep(IRNSReloaded g,CInstance* s) {
        bool opacity=s->ID==opacityId;
        int index=-1;
        if(!opacity && !ruleSelectors.TryGetValue(s->ID,out index))return;
        int choice=FieldInt(g,s,"cursorPos");
        if(opacity) {
            if(choice<0 || choice>=opacityValues.Length || opacityValues[choice]==settings.TeammateOpacity)return;
            int previous=settings.TeammateOpacity;
            settings.TeammateOpacity=opacityValues[choice];
            if(!SaveOptions()) {
                settings.TeammateOpacity=previous;
                Assign(g,s,"cursorPos",new RValue((double)Array.IndexOf(opacityValues,previous)));
            } else JoinLog($"local faded ally opacity={settings.TeammateOpacity}%");
            return;
        }
        if(index==LobbyRules.Hearts && lastEligibility!=(NoUnlocks || EasierRules)) {
            lastEligibility=NoUnlocks || EasierRules;
            if(g.ExecuteCodeFunction("instance_exists",[eligibilityLabel])?.ToBool()==true)
                g.ExecuteCodeFunction("variable_instance_set",[eligibilityLabel,new RValue("text"),new RValue(EligibilityText())]);
        }
        uint mask=LobbyRules.Pack(settings);
        int actual=index<16?(int)((mask>>index)&1u):LobbyRules.Index(settings,index);
        bool guest=steamClient || clientController;
        if(guest)Assign(g,s,"available",new RValue(false));
        if(choice==actual)return;
        if(guest || choice<0 || choice>=LobbyRules.Values(index).Length) {Assign(g,s,"cursorPos",new RValue((double)actual));return;}
        ApplyRules(LobbyRules.Change(mask,index,choice));
        if(!SaveOptions()) {
            ApplyRules(mask);
            Assign(g,s,"cursorPos",new RValue((double)actual));return;
        }
        JoinLog($"host rule {LobbyRules.Labels[index]}={choice}");
    }

    // Unavailable native selectors can be hidden by the menu. Build no
    // selectors at all for guests, just labels and live values.
    private readonly Dictionary<int,RValue> guestValues=[];
    private RValue GuestText(IRNSReloaded g,CInstance* s,string key,string text,double x,double y,int align) {
        g.ExecuteScript("scr_runmenu_make_text",s,s,[new RValue(key),new RValue(text),x,y]);
        var instance=g.FindValue(s,"lastInst");
        if(instance==null) return new RValue(-1.0);
        var id=*instance;
        g.ExecuteCodeFunction("variable_instance_set",[id,new RValue("textAlign"),(double)align]);
        g.ExecuteCodeFunction("variable_instance_set",[id,new RValue("textScX"),0.80]);
        g.ExecuteCodeFunction("variable_instance_set",[id,new RValue("textScY"),0.80]);
        return id;
    }
    private void RefreshGuestRows(IRNSReloaded g) {
        if(guestValues.Count==0) return;
        foreach(var (i,id) in guestValues) {
            if(g.ExecuteCodeFunction("instance_exists",[id])?.ToBool()!=true) continue;
            g.ExecuteCodeFunction("variable_instance_set",[id,new RValue("text"),new RValue(LobbyRules.Value(settings,i))]);
        }
        if(g.ExecuteCodeFunction("instance_exists",[eligibilityLabel])?.ToBool()==true)
            g.ExecuteCodeFunction("variable_instance_set",[eligibilityLabel,new RValue("text"),new RValue(EligibilityText())]);
    }

    private void OpenStationMenu(IRNSReloaded g,CInstance* s) {
        ruleSelectors.Clear();
        guestValues.Clear();
        bool guest=steamClient || clientController;
        JoinLog($"native lobby settings guest={guest}");
        g.ExecuteScript("scr_runmenu_set_bg_alpha",s,s,[0.85]);
        g.ExecuteScript("scr_runmenu_make_text",s,s,[new RValue("rp_title"),new RValue(guest?"RABBIT+   /   LOBBY SETTINGS   (VIEW ONLY)":"RABBIT+   /   LOBBY SETTINGS"),0.0,-437.0]);
        g.ExecuteScript("scr_runmenu_make_divider",s,s,[new RValue("rp_div"),0.0,-18.0,new RValue(true),660.0]);
        g.ExecuteScript("scr_runmenu_make_text",s,s,[new RValue("rp_warning"),new RValue(EligibilityText()),432.0,257.0]);
        lastEligibility=NoUnlocks || EasierRules;
        var label=g.FindValue(s,"lastInst");
        eligibilityLabel=label!=null?*label:new RValue(-1.0);
        for(int row=0;row<LobbyRules.Order.Length;row++) {
            int i=LobbyRules.Order[row];
            double x=row<9?-432:432,y=-343+row%9*75;
            string name=LobbyRules.Labels[i].ToUpperInvariant();
            if(guest) {
                GuestText(g,s,"rp_label"+i,name,x-365,y,0);
                guestValues[i]=GuestText(g,s,"rp_value"+i,LobbyRules.Value(settings,i),x+365,y,2);
            } else MakeRule(g,s,i,"rp_rule"+i,name,x,y,770,LobbyRules.Index(settings,i),LobbyRules.Values(i));
        }
        defaultsButton=-1;
        if(!guest)StationButton(g,s,true,-432);
        StationButton(g,s,false,guest?0:432);
    }
}
