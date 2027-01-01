using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? titleHook,titleButtonHook,difficultyHook;
    private int resumedDifficulty=-1;
    private RValue* RunDifficulty(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if (resumedDifficulty<0) return difficultyHook!.OriginalFunction(s,o,r,n,a);
        *r=new RValue((double)resumedDifficulty);
        return r;
    }
    private bool firstTitleButton,creatingContinue;
    private int continueButtonId=-1,newRunId=-1;
    private CInstance* createdContinue;
    private RunCheckpoint? checkpoint,resume;
    private SavedRoute? remoteRoute;
    private static string CheckpointPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"RabbitPlus","Continue.json");
    private bool makingNewRun;
    private RunCheckpoint? testCheckpoint;
    private void OnRunDefeat(IRNSReloaded g) {
        if(testVictory || !settings.Continue || clientController || Number(g,"testRun")>0) return;
        protectCheckpoint=true;
        try {
            RunCheckpoint.MarkDefeated(CheckpointPath);
            JoinLog("defeat: hid Continue Run, retained testing checkpoint");
        } catch(Exception ex) {StatWarning("defeat checkpoint",ex);}
    }
    private void TestContinue(IRNSReloaded g,CInstance* button) {
        if(button->ID!=newRunId || testCheckpoint==null || resume!=null ||
           g.ExecuteCodeFunction("keyboard_check",[new RValue(17.0)])?.ToBool()!=true ||
           g.ExecuteCodeFunction("keyboard_check_pressed",[new RValue(82.0)])?.ToBool()!=true) return;
        var available=g.FindValue(button,"available");
        if(available!=null && !available->ToBool()) return;
        resume=testCheckpoint;
        protectCheckpoint=false;
        routePulse=0;
        JoinLog($"Ctrl+R testing continue scene={resume.Route.Total}");
        g.ExecuteScript("scr_runmenu_main_classic",button,button,[]);
    }
    private void InitContinue(IRNSReloaded g) {
        if(!g.addScriptHook("scr_runmenu_make_button",MakeTitleButton,out titleButtonHook))
            JoinLog("native menu buttons unavailable");
        if(normalizeReady) g.addScriptHook("scr_runmenu_keyconfig_setup",SetupControls,out controlsHook);
        foreach(var name in new[]{"trdr_floofball","trdr_floofball_rainbow","trdr_floofball_spell"})
            Watch(g,name,RestoreFloof);
        if ((!settings.Continue && !settings.Endless) || advanceHook==null) return;
        g.addScriptHook("scr_difficulty",RunDifficulty,out difficultyHook);
        if (settings.Continue && !g.addScriptHook("scr_runmenu_main_setup",SetupTitle,out titleHook))
            JoinLog("continue menu unavailable");
    }

    private RValue* SetupTitle(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        resumedDifficulty=-1;
        stagedStock.Clear();
        bool defeated=File.Exists(CheckpointPath+".defeated");
        testCheckpoint=RunCheckpoint.ContinueFrom(CheckpointPath,true);
        checkpoint=defeated?null:testCheckpoint;
        JoinLog($"title checkpoint main={File.Exists(CheckpointPath)} backup={File.Exists(CheckpointPath+".bak")} defeated={defeated} playable={testCheckpoint?.Route.Total??-1}");
        pendingFloofs.Clear();
        resume=null;
        remoteRoute=null;
        remoteClass=-1;
        protectCheckpoint=false;
        continueButtonId=newRunId=-1;
        firstTitleButton=testCheckpoint!=null;
        try { return titleHook!.OriginalFunction(s,o,r,n,a); }
        finally { firstTitleButton=false; }
    }

    private RValue* MakeTitleButton(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if(n==9 && a[0]->Type==RValueType.String && gameRef?.TryGetTarget(out var sprites)==true && sprites!.GetString(a[0])=="options")gearSprite=*a[2];
        if(buildingControls && n==9 && a[0]->Type==RValueType.String &&
            gameRef?.TryGetTarget(out var controlsGame)==true && controlsGame!.GetString(a[0])=="reset_controls")
            return MakeControlsButtons(controlsGame,s,o,r,n,a);
        if(addLoopButton && voting && n==9 && gameRef?.TryGetTarget(out var runtime)==true) {
            addLoopButton=false;
            var native=runtime!;
            var loopKey=new RValue("rabbitplus_endless");
            var loopLabel=new RValue("Endless Run");
            var top=new RValue(a[5]->ToDouble()-Math.Abs(a[7]->ToDouble())-14.0);
            var noop=new RValue((double)native.ScriptFindId("scr_nothing"));
            RValue** copy=stackalloc RValue*[9]{&loopKey,&loopLabel,a[2],a[3],a[4],&top,a[6],a[7],&noop};
            RValue extraButton=new();
            createdLoop=null;
            creatingLoop=true;
            try { titleButtonHook!.OriginalFunction(s,o,&extraButton,n,copy); }
            finally { creatingLoop=false; }
            if(createdLoop!=null) {
                loopButtonId=createdLoop->ID;
                Assign(native,createdLoop,"spriteSc",new RValue(0.0));
                Assign(native,createdLoop,"textScX",new RValue(.75));
                Assign(native,createdLoop,"textScY",new RValue(.75));
                Assign(native,createdLoop,"available",new RValue(true));
                JoinLog($"native victory button id={loopButtonId} y={top.ToDouble()}");
            }
            createdLoop=null;
        }
        if (!firstTitleButton || n!=9 || gameRef?.TryGetTarget(out var game)!=true)
            return titleButtonHook!.OriginalFunction(s,o,r,n,a);
        firstTitleButton=false;
        if(checkpoint==null) {
            makingNewRun=true;
            try { return titleButtonHook!.OriginalFunction(s,o,r,n,a); }
            finally {makingNewRun=false;}
        }
        var g=game!;
        var key=new RValue("rabbitplus_continue");
        var label=new RValue("Continue Run");
        var y=new RValue(a[5]->ToDouble()-Math.Abs(a[7]->ToDouble())-14.0);
        RValue** args=stackalloc RValue*[9]{&key,&label,a[2],a[3],a[4],&y,a[6],a[7],a[8]};
        RValue extra=new();
        createdContinue=null;
        creatingContinue=true;
        try { titleButtonHook!.OriginalFunction(s,o,&extra,n,args); }
        finally { creatingContinue=false; }
        if (createdContinue!=null) {
            continueButtonId=createdContinue->ID;
            Assign(g,createdContinue,"spriteSc",new RValue(0.0));
            Assign(g,createdContinue,"textScX",new RValue(0.75));
            Assign(g,createdContinue,"textScY",new RValue(0.75));
        }
        createdContinue=null;
        var ret=titleButtonHook!.OriginalFunction(s,o,r,n,a);
        JoinLog($"title Continue Run id={continueButtonId} new={newRunId} scene={checkpoint!.Route.Total}");
        return ret;
    }
}
