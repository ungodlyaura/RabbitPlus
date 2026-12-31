using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? controlsHook;
    private bool buildingControls,creatingNormalize;
    private int normalizeButton=-1;
    private CInstance* normalizeCreated;
    private CInstance* resetCreated;
    private bool creatingControlsReset;
    private string NormalizeLabel()=>settings.NormalizeInput?"NORMALIZE INPUT  ON":"NORMALIZE INPUT  OFF";

    private RValue* SetupControls(CInstance* s,CInstance* o,RValue* r,int n,RValue** args) {
        if(gameRef?.TryGetTarget(out var game)!=true)
            return controlsHook!.OriginalFunction(s,o,r,n,args);
        // The keybind screen has four local columns, independent of Steam seats.
        var max=Cell(game!.FindGlobalValue("playerMax"),0);
        var previous=max==null?default:*max;
        bool narrow=max!=null && max->ToLong()>4 && game.utils.GetNumPlayers()<=4;
        buildingControls=true;
        normalizeButton=-1;
        try {
            if(narrow) *max=new RValue(4.0);
            var result=controlsHook!.OriginalFunction(s,o,r,n,args);
            if(normalizeCreated!=null && resetCreated!=null) {
                foreach(var field in new[]{"textScX","textScY"}) {
                    var value=game.FindValue(resetCreated,field);
                    if(value!=null) Assign(game,normalizeCreated,field,*value);
                }
            }
            return result;
        } finally {
            if(narrow) *max=previous;
            buildingControls=false;
            normalizeCreated=resetCreated=null;
        }
    }
    private RValue* MakeControlsButtons(IRNSReloaded g,CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        var id=new RValue("rabbitplus_normalize");
        var text=new RValue(NormalizeLabel());
        var noop=new RValue((double)g.ScriptFindId("scr_nothing"));
        double offset=a[6]->ToDouble()/2+12;
        var left=new RValue(a[4]->ToDouble()-offset);
        var right=new RValue(a[4]->ToDouble()+offset);
        RValue** toggle=stackalloc RValue*[9]{&id,&text,a[2],a[3],&left,a[5],a[6],a[7],&noop};
        RValue extra=new();
        creatingNormalize=true;
        try { titleButtonHook!.OriginalFunction(s,o,&extra,n,toggle); }
        finally { creatingNormalize=false; }
        // Reset must be last so native font and position adjustments still apply.
        RValue** reset=stackalloc RValue*[9]{a[0],a[1],a[2],a[3],&right,a[5],a[6],a[7],a[8]};
        creatingControlsReset=true;
        try { return titleButtonHook!.OriginalFunction(s,o,r,n,reset); }
        finally { creatingControlsReset=false; }
    }
    private void ToggleNormalize(IRNSReloaded g,CInstance* button) {
        settings.NormalizeInput=!settings.NormalizeInput;
        try { settings.Save(); }
        catch(Exception ex) {
            settings.NormalizeInput=!settings.NormalizeInput;
            StatWarning("saving input preference",ex);
            return;
        }
        inputChoice.Reset();
        g.ExecuteCodeFunction("variable_instance_set",[new RValue((double)button->ID),new RValue("name"),new RValue(NormalizeLabel())]);
        JoinLog($"keyboard/controller normalization={settings.NormalizeInput}");
    }
}
