using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private delegate void DrawPlayerBars(CInstance* self,CInstance* other);
    private IHook<DrawPlayerBars>? barDrawHook;
    private IReloadedHooks? partyHooks;
    private void InstallPartyHud(nint image) {
        if(partyHooks==null || barDrawHook!=null) return;
        // Same verified executable as the row constants. Transform only the
        // bottom HUD event so world sprites, shop and mouse input stay native.
        barDrawHook=partyHooks.CreateHook<DrawPlayerBars>(DrawPartyHud,(long)image+0x2432e60);
        barDrawHook.Activate();
        InstallCardScale(image);
    }
    private void DrawPartyHud(CInstance* s,CInstance* o) {
        if(layoutPlayers<=4 || nativePanelWidth<=0 || gameRef?.TryGetTarget(out var g)!=true) {
            barDrawHook!.OriginalFunction(s,o); return;
        }
        var width=g!.FindGlobalValue("uiCharWidth");
        var x=g.FindGlobalValue("uiCharX");
        int count=layoutPlayers;
        double screen=Number(g,"gameResX");
        if(screen<=32 || width==null || Cell(x,count-1)==null || count>PartyLayout.Current.Slots) {
            barDrawHook!.OriginalFunction(s,o); return;
        }
        double scale=width->ToDouble()/nativePanelWidth;
        double h=Number(g,"gameResY");
        if(h<=0) h=g.ExecuteCodeFunction("display_get_gui_height",[])?.ToDouble()??1080;
        var world=new RValue(2.0);
        var old=g.ExecuteCodeFunction("matrix_get",[world]);
        var fit=g.ExecuteCodeFunction("matrix_build",[0.0,h*(1-scale),0.0,0.0,0.0,0.0,scale,scale,1.0]);
        if(old is not { Type:RValueType.Array } || fit is not { Type:RValueType.Array } || !(scale>0 && scale<1)) {
            barDrawHook!.OriginalFunction(s,o); return;
        }
        RValue previous=*width;
        var positions=stackalloc RValue[count];
        for(int i=0;i<count;i++) positions[i]=*x->Get(i);
        try {
            *width=new RValue(nativePanelWidth);
            for(int i=0;i<count;i++) *x->Get(i)=new RValue(PartyLayout.Center(screen,count,i)/scale);
            g.ExecuteCodeFunction("matrix_set",[world,fit.Value]);
            barDrawHook!.OriginalFunction(s,o);
        } finally {
            *width=previous;
            for(int i=0;i<count;i++) *x->Get(i)=positions[i];
            g.ExecuteCodeFunction("matrix_set",[world,old.Value]);
        }
    }
}
