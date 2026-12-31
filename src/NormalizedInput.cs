using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly InputChoice inputChoice=new();
    private IHook<ScriptDelegate>? assignKeys,assignPad,sampleDevices;
    private bool normalizeReady;
    private void InitNormalizedInput(IRNSReloaded game) {

        normalizeReady=game.ScriptFindId("scr_input_controller_any")>=100000 &&
            game.addScriptHook("scr_input_assign_slot_keyboard",AssignKeys,out assignKeys) &&
            game.addScriptHook("scr_input_assign_slot_controller",AssignPad,out assignPad) &&
            game.addScriptHook("scr_input_controller_update_all",SampleDevices,out sampleDevices);
        JoinLog($"single local input hooks={normalizeReady}");
    }
    private bool OneLocalPort(IRNSReloaded g) =>
        settings.NormalizeInput && normalizeReady && Number(g,"playerInputs")==1 &&
        Number(g,"playerInputControllerSlotsMax")==InputChoice.Keyboard &&
        At(g.FindGlobalValue("playerInputType"),0) is 0 or 1 or 3;

    private RValue* AssignKeys(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) =>
        AssignLocalDevice(assignKeys!,s,o,r,n,a);
    private RValue* AssignPad(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) =>
        AssignLocalDevice(assignPad!,s,o,r,n,a);
    private RValue* AssignLocalDevice(IHook<ScriptDelegate> hook,CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        // Let the game allocate the first port, including its chooser. Later
        // devices are sampled on that port instead of creating extra choosers.
        if(gameRef?.TryGetTarget(out var g)==true && OneLocalPort(g!)) {
            if(r!=null)*r=new RValue(0.0);
            return r;
        }
        return hook.OriginalFunction(s,o,r,n,a);
    }
    private RValue* SampleDevices(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        try {
            if(gameRef?.TryGetTarget(out var g)==true && OneLocalPort(g!)) {
                var plugged=g!.FindGlobalValue("playerInputControllerPluggedIn");
                int connected=0,active=0;
                for(int i=0;i<InputChoice.Keyboard;i++) {
                    var pad=Cell(plugged,i);
                    if(pad==null || !pad->ToBool())continue;
                    connected|=1<<i;
                    if(g.ExecuteScript("scr_input_controller_any",s,o,[(double)i])?.ToBool()==true) active|=1<<i;
                }
                bool keys=g.ExecuteCodeFunction("keyboard_check_pressed",[1.0])?.ToBool()==true;
                RouteDevice(g,connected,active,keys);
            } else inputChoice.Reset();
        } catch(Exception ex) { StatWarning("input normalization",ex); }
        return sampleDevices!.OriginalFunction(s,o,r,n,a);
    }
    private void RouteDevice(IRNSReloaded g,int connected,int active,bool keys) {
        var type=Cell(g.FindGlobalValue("playerInputType"),0);
        var slot=Cell(g.FindGlobalValue("playerInputControllerSlot"),0);
        var keyboard=g.FindGlobalValue("playerInputForKeyboard");
        var pads=g.FindGlobalValue("playerInputForController");
        if(type==null || slot==null || keyboard==null || Cell(pads,7)==null || !OneLocalPort(g)) return;
        int current=(int)slot->ToLong(-1);
        int device=inputChoice.Choose(current,connected,active,keys);
        bool keyboardActive=device==InputChoice.Keyboard;
        int kind=keyboardActive?0:1;
        if(current==device && type->ToLong()==kind) return;
        // Keep inputI2P, inputP2I, playerInputs and all network rows intact.
        for(int i=0;i<InputChoice.Keyboard;i++) {
            var owner=pads->Get(i);
            if(i==device)*owner=new RValue(0.0);
            else if(owner->ToLong(-1)==0)*owner=new RValue(-1.0);
        }
        *keyboard=new RValue(keyboardActive?0.0:-1.0);
        *type=new RValue((double)kind);
        *slot=new RValue((double)device);
        JoinLog($"local input port=0 device={device} player={PlayerField(g,"inputI2P",0)}");
    }
}
