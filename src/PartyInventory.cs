using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? partyXHook,partyYHook,partyRowHook;
    private RValue* PartyX(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) =>
        PartyPosition(partyXHook!,true,s,o,r,n,a);
    private RValue* PartyY(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) =>
        PartyPosition(partyYHook!,false,s,o,r,n,a);
    private RValue* IsPartyRow(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if(n>0 && r!=null && PartyLayout.Current.ExtraRow((int)a[0]->ToLong(-1),out _,out _)) {
            *r=new RValue(true);
            return r;
        }
        return partyRowHook!.OriginalFunction(s,o,r,n,a);
    }

    // All four native coordinate readers switch on four literal row IDs per group.
    // Route the read through the last supported case with the actual player's
    // slot offsets and panel anchor. Keep animated and hit-test positions together.
    private RValue* PartyPosition(IHook<ScriptDelegate> hook,bool horizontal,CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if(s==null || n<2 || n>8 || !PartyLayout.Current.ExtraRow((int)a[0]->ToLong(-1),out int p,out int alias)
           || gameRef?.TryGetTarget(out var g)!=true)
            return hook.OriginalFunction(s,o,r,n,a);
        var rows=g!.FindValue(s,"slots");
        var source=Cell(rows,(int)a[0]->ToLong());
        var target=Cell(rows,alias);
        var anchors=g.FindGlobalValue(horizontal?"uiCharX":"uiCharY");
        var value=Cell(anchors,p);
        var anchor=Cell(anchors,PartyLayout.NativeSlots-1);
        if(target==null || source==null || value==null || anchor==null || Cell(source,(int)a[1]->ToLong(-1))==null)
            return hook.OriginalFunction(s,o,r,n,a);
        var row=new RValue((double)alias);
        RValue** args=stackalloc RValue*[n];
        args[0]=&row;
        for(int i=1;i<n;i++) args[i]=a[i];
        var savedRow=*target;
        var savedAnchor=*anchor;
        try {
            *target=*source;
            *anchor=*value;
            return hook.OriginalFunction(s,o,r,n,args);
        } finally {
            *target=savedRow;
            *anchor=savedAnchor;
        }
    }

    private bool creatingPartyInfo;
    private CInstance* createdPartyInfo;
    private long retryPartyInfo;
    private static CInstance* Panel(IRNSReloaded g,int p) {
        var entry=Cell(g.FindGlobalValue("infoDisplay"),p);
        return entry!=null && entry->Type==RValueType.Object ? entry->Object : null;
    }
    // The native panel reads forceUpdate on its next step. Its source is
    // the item system, which has already populated the invinfo_* arrays.
    private static void RefreshPartyDescriptions(IRNSReloaded g) {
        int count=Math.Min(g.utils.GetNumPlayers(),PartyLayout.Current.Slots);
        for(int p=0;p<count;p++) {
            var panel=Panel(g,p);
            if(panel!=null) Assign(g,panel,"forceUpdate",new RValue(true));
        }
    }
    private static bool PartyInfoReady(IRNSReloaded g,int count) {
        for(int p=4;p<count;p++) if(Panel(g,p)==null) return false;
        return true;
    }
    private void EnsurePartyInfo(IRNSReloaded g,int count) {
        if(count>PartyLayout.Current.Slots || Environment.TickCount64<retryPartyInfo || PartyInfoReady(g,count)) return;
        retryPartyInfo=Environment.TickCount64+2000;
        var template=Panel(g,0);
        if(template==null) { JoinLog("inventory info waiting for native panel");return; }
        var asset=g.ExecuteCodeFunction("asset_get_index",[new RValue("obj_inventoryInfo")]);
        var depth=g.ExecuteCodeFunction("variable_instance_get",[(double)template->ID,new RValue("depth")]);
        if(asset==null || depth==null || asset.Value.Type!=RValueType.Ref && asset.Value.ToLong(-1)<0) return;
        for(int p=4;p<count;p++) {
            if(Panel(g,p)!=null) continue;
            createdPartyInfo=null;
            creatingPartyInfo=true;
            try { g.ExecuteCodeFunction("instance_create_depth",[-10000.0,-10000.0,depth.Value,asset.Value]); }
            finally { creatingPartyInfo=false; }
            var panel=createdPartyInfo;
            createdPartyInfo=null;
            if(panel==null) { JoinLog($"inventory info creation failed p={p}");return; }
            Assign(g,panel,"myPlayerId",new RValue((double)p));
            var from=g.FindValue(template,"registeredObjects");
            var to=g.FindValue(panel,"registeredObjects");
            if(from!=null && to!=null) g.ExecuteCodeFunction("ds_list_copy",[*to,*from]);
            // Room Start registers self in global.infoDisplay[myPlayerId].
            g.ExecuteCodeFunction("event_perform",panel,panel,[7.0,4.0]);
            bool ready=Panel(g,p)==panel;
            JoinLog($"inventory info p={p} id={panel->ID} registered={ready}");
            if(!ready) {
                g.ExecuteCodeFunction("instance_destroy",panel,panel,[]);
                return;
            }
        }
    }
}
