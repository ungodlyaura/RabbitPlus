using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? logoHook;
    private RValue* DrawTitlePlus(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        var result=logoHook!.OriginalFunction(s,o,r,n,a);
        if(s==null || gameRef?.TryGetTarget(out var game)!=true) return result;
        try {
            if(n<3) return result;
            var dx=game!.FindValue(s,"logoOffX");
            var dy=game.FindValue(s,"logoOffY");
            if(dx==null || dy==null) return result;
            // Extra Mode uses a 450px wordmark, standard uses 600px.
            bool extra=Number(game,"startIsDlc")>0;
            double x=a[0]->ToDouble()+dx->ToDouble()+(extra?157:268);
            double y=a[1]->ToDouble()+dy->ToDouble()-(extra?82:72);
            double opacity=Math.Clamp(a[2]->ToDouble(),0,1);
            var reveal=game.FindValue(s,"logoPercent");
            if(reveal!=null) opacity*=Math.Clamp(reveal->ToDouble(),0,1);
            if(opacity>0) PaintPlus(game,x,y,opacity);
        } catch(Exception ex) { StatWarning("title mark",ex); }
        return result;
    }

    private static void PaintPlus(IRNSReloaded g,double x,double y,double opacity) {
        var color=g.ExecuteCodeFunction("draw_get_color",[]);
        var alpha=g.ExecuteCodeFunction("draw_get_alpha",[]);
        if(color==null || alpha==null) return;
        void Cross(double radius,double half,int tint,double blend) {
            g.ExecuteCodeFunction("draw_set_color",[new RValue(tint)]);
            g.ExecuteCodeFunction("draw_set_alpha",[new RValue(opacity*blend)]);
            DrawRectangle(g,x-half,y-radius,x+half,y+radius,false);
            DrawRectangle(g,x-radius,y-half,x-half,y+half,false);
            DrawRectangle(g,x+half,y-half,x+radius,y+half,false);
        }
        try {
            Cross(40,12,0x531D42,.18);
            Cross(37,9,0x551B41,.38);
            Cross(35,7,0x5F2C47,.72);
            Cross(33,5,0xFFF9FD,1);
        } finally {
            g.ExecuteCodeFunction("draw_set_color",[color.Value]);
            g.ExecuteCodeFunction("draw_set_alpha",[alpha.Value]);
        }
    }
}
