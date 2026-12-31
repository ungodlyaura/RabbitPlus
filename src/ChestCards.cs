using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;
public unsafe partial class Mod {
    private IHook<DrawPlayerBars>? cardHook;
    private void InstallCardScale(nint image) {
        if(partyHooks==null || cardHook!=null) return;
        cardHook=partyHooks.CreateHook<DrawPlayerBars>(DrawGridCard,(long)image+0x25038e0);
        cardHook.Activate();
    }
    private void DrawGridCard(CInstance* s,CInstance* o) {
        if(gridRewards<=5 || chestInventory==null || gameRef?.TryGetTarget(out var g)!=true ||
           FieldInt(g!,s,"shouldDraw")<=0 || FieldInt(g!,s,"slotId")>=gridRewards) {
            cardHook!.OriginalFunction(s,o);return;
        }
        double scale=Math.Min(0.78,Math.Min(360.0/Math.Max(1,FieldInt(g!,s,"width")),194.0/Math.Max(1,FieldInt(g!,s,"height"))));
        int slot=FieldInt(g!,s,"slotId");
        double center=At(Cell(Cell(g!.FindValue(chestInventory,"slots"),ChestRow),slot),2);
        if(!double.IsFinite(center)) center=s->x;
        var old=g!.ExecuteCodeFunction("matrix_get",[2.0]);
        var fit=g.ExecuteCodeFunction("matrix_build",[center-s->x*scale,s->y*(1-scale)+16,0.0,0.0,0.0,0.0,scale,scale,1.0]);
        if(old is not {Type:RValueType.Array} || fit is not {Type:RValueType.Array}) {
            cardHook!.OriginalFunction(s,o); return;
        }
        try {
            g.ExecuteCodeFunction("matrix_set",[2.0,fit.Value]);
            cardHook!.OriginalFunction(s,o);
        } finally { g.ExecuteCodeFunction("matrix_set",[2.0,old.Value]); }
    }
    private readonly Dictionary<(int,bool),RValue> extraCards=[];
    private void EnsureGridCards(IRNSReloaded g,int count) {
        var asset=g.ExecuteCodeFunction("asset_get_index",[new RValue("obj_lootInfo")]);
        if(asset==null || asset.Value.Type!=RValueType.Ref && asset.Value.ToLong(-1)<0) return;
        var first=g.ExecuteCodeFunction("instance_find",[asset.Value,0.0]);
        if(first==null) return;
        var sys=g.ExecuteCodeFunction("variable_instance_get",[first.Value,new RValue("itemSys")]);
        var depth=g.ExecuteCodeFunction("variable_instance_get",[first.Value,new RValue("depth")]);
        if(sys==null || depth==null)return;
        for(int i=5;i<count;i++) for(int mode=0;mode<2;mode++) {
            var key=(i,mode==1);
            if(extraCards.TryGetValue(key,out var prior) && g.ExecuteCodeFunction("instance_exists",[prior])?.ToBool()==true) continue;
            var obj=g.ExecuteCodeFunction("instance_create_depth",[-10000.0,-10000.0,depth.Value,asset.Value]);
            if(obj==null) continue;
            g.ExecuteCodeFunction("variable_instance_set",[obj.Value,new RValue("itemSys"),sys.Value]);
            g.ExecuteCodeFunction("variable_instance_set",[obj.Value,new RValue("slotId"),(double)i]);
            g.ExecuteCodeFunction("variable_instance_set",[obj.Value,new RValue("isTransform"),new RValue(mode==1)]);
            extraCards[key]=obj.Value;
        }
    }
}
