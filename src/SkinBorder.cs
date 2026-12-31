using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? skinDrawHook, skinFogHook;
    [ThreadStatic] private static nint skinChooser;
    [ThreadStatic] private static int skinTint;

    private void InstallSkinBorder(IRNSReloaded g) {
        if (g.ScriptFindId("scr_charselect2_draw_menu") < 100000 ||
            g.ScriptFindId("d3d_set_fog") < 100000 ||
            !g.addScriptHook("scr_charselect2_draw_menu",DrawSkinMenu,out skinDrawHook) ||
            !g.addScriptHook("d3d_set_fog",TintSkinBorder,out skinFogHook))
            JoinLog("Skin border unavailable, keeping native highlight");
    }

    private RValue* DrawSkinMenu(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        var previous=skinChooser;
        int oldTint=skinTint;
        skinChooser=(nint)s;
        skinTint=0;
        try {
            if (s!=null && gameRef?.TryGetTarget(out var g)==true && FieldInt(g!,s,"step")==2) {
                int slot=FieldInt(g!,s,"cursorPos");
                if (slot>=0 && slot<FieldInt(g!,s,"menuNum"))
                    skinTint=SkinColors.Border(ReadUpgradeField(g!,s,"menuPalette",slot));
            }
            return skinDrawHook!.OriginalFunction(s,o,r,n,a);
        } finally {
            skinChooser=previous;
            skinTint=oldTint;
        }
    }

    private RValue* TintSkinBorder(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        // Only the selected icon's white silhouette pass. Leave fog reset and artwork untouched.
        if (skinTint==0 || (nint)s!=skinChooser || n!=4 || a==null || a[0]==null || a[1]==null ||
            a[0]->ToLong(0)!=1 || a[1]->ToLong(0)!=0xFFFFFF)
            return skinFogHook!.OriginalFunction(s,o,r,n,a);
        var color=new RValue((double)skinTint);
        RValue** args=stackalloc RValue*[4] { a[0], &color, a[2], a[3] };
        return skinFogHook!.OriginalFunction(s,o,r,n,args);
    }
}
