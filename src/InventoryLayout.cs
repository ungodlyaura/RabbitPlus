using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? directionHook;
    private int layoutPlayers,layoutId=-1,layoutDelay,navLog;
    private long layoutMode=-1;
    private double layoutWidth;
    private double nativePanelWidth;
    private void FitPartyHud(IRNSReloaded g,int count) {
        var width=g.FindGlobalValue("uiCharWidth");
        var positions=g.FindGlobalValue("uiCharX");
        if(width==null || positions==null || positions->Type!=RValueType.Array || positions->ArrayLength()<count) return;
        if(count<=4) {
            if(nativePanelWidth>0) { *width=new RValue(nativePanelWidth); nativePanelWidth=0; }
            return;
        }
        double screen=Number(g,"gameResX");
        if(screen<=32) return;
        if(nativePanelWidth<=0) nativePanelWidth=width->ToDouble();
        double step=(screen-32)/count;
        *width=new RValue(Math.Min(nativePanelWidth,Math.Floor(step)));
        for(int p=0;p<count;p++) *positions->Get(p)=new RValue(PartyLayout.Center(screen,count,p));
    }
    private readonly (int Row,int Slot)[] selectedBeforeResize=new (int,int)[PartyLayout.MaxSlots];
    private static double At(RValue* array,int index) {
        var v=Cell(array,index);
        return v==null?double.NaN:v->ToDouble();
    }
    private static (double X,double Y) CursorAt(IRNSReloaded g,int input) =>
        (At(g.FindGlobalValue("selectGx"),input),At(g.FindGlobalValue("selectGy"),input));

    // Resolve an actual registered target, not the slot number. Hidden slots,
    // bought upgrades and other players' controls need not have a square.
    private static bool FocusRegistered(IRNSReloaded g,CInstance* inv,int input,int row,int slot) {
        int count=FieldInt(g,inv,"mousesq_number");
        if(input<0 || count is <1 or >4096 || slot<0 || !(slot<At(g.FindValue(inv,"rowSize"),row))) return false;
        RValue[] args=[new RValue((double)row),new RValue((double)slot)];
        var x=g.ExecuteScript("scr_itemsys_getposx",inv,inv,args)?.ToDouble()??double.NaN;
        var y=g.ExecuteScript("scr_itemsys_getposy",inv,inv,args)?.ToDouble()??double.NaN;
        var xs=g.FindValue(inv,"mousesq_x"); var ys=g.FindValue(inv,"mousesq_y");
        var ports=g.FindValue(inv,"mousesq_inp");
        for(int i=0;i<count;i++) {
            double port=At(ports,i);
            if(port>=0 && port!=input) continue;
            if(!(Math.Abs(At(xs,i)+inv->x-x)<3 && Math.Abs(At(ys,i)+inv->y-y)<3)) continue;
            g.ExecuteScript("scr_mouseob_force_target_sq",inv,inv,[new RValue((double)input),new RValue((double)i)]);
            return true;
        }
        return false;
    }

    private void LayoutStep(IRNSReloaded g,CInstance* inv) {
        int count=g.utils.GetNumPlayers();
        if(count>4 || nativePanelWidth>0) FitPartyHud(g,count);
        if(count>4) EnsurePartyInfo(g,count);
        if(layoutId!=inv->ID || count is <1 or >PartyLayout.MaxSlots) {
            layoutId=inv->ID; layoutPlayers=count; layoutDelay=count>1?3:0;
            Array.Fill(selectedBeforeResize,(-1,-1));
            layoutMode=Number(g,"uiCharMode"); layoutWidth=Number(g,"uiCharWidth");
            return;
        }
        long mode=count>1?Number(g,"uiCharMode"):layoutMode;
        double width=count>1?Number(g,"uiCharWidth"):layoutWidth;
        if(layoutPlayers!=count || layoutMode!=mode || Math.Abs(layoutWidth-width)>0.5) {
            layoutMode=mode; layoutWidth=width;
            int prior=layoutPlayers;
            layoutPlayers=count;
            layoutDelay=prior>0 || count>1?3:0;
            for(int p=0;p<count;p++) selectedBeforeResize[p]=p<prior?
                ((int)PlayerSelection(g,inv,"highlightRow",p),(int)PlayerSelection(g,inv,"highlightSlot",p)):(-1,-1);
        }
        if(layoutDelay==0 || --layoutDelay!=0) return;
        if(RemovalMask(g)!=0) { layoutDelay=3; return; }
        if(g.FindValue(inv,"slots")==null || g.FindValue(inv,"rowSize")==null) return;
        g.ExecuteScript("scr_itemsys_setpos_abilities",inv,inv,[]);
        for(int p=0;p<count;p++) {
            g.ExecuteScript("scr_itemsys_setpos_hand",inv,inv,[new RValue((double)p)]);
            g.ExecuteScript("scr_itemsys_setpos_potion",inv,inv,[new RValue((double)p)]);
        }
        g.ExecuteScript("scr_itemsys_update_selectable",inv,inv,[new RValue(false)]);
        g.ExecuteScript("scr_itemsys_update_highlightpoints",inv,inv,[]);
        int restoredCount=0;
        for(int p=0;p<count;p++) {
            var (row,slot)=selectedBeforeResize[p];
            if(row<PartyLayout.Current.Weapon(0) || row>=PartyLayout.Current.RowCount || (row-3)%PartyLayout.Current.Slots!=p) continue;
            var input=(int)PlayerField(g,"inputP2I",p);
            if(input>=0 && PlayerField(g,"inputI2P",input)==p && FocusRegistered(g,inv,input,row,slot)) restoredCount++;
        }
        JoinLog($"inventory layout rebuilt players={count} restored cursors={restoredCount}");
    }

    private RValue* NavigateShop(CInstance* self,CInstance* other,RValue* result,int n,RValue** args) {
        if(!shopOpen || n!=5 || refreshButtonId<0 || visibleShopInventory==null ||
           gameRef?.TryGetTarget(out var g)!=true) return directionHook!.OriginalFunction(self,other,result,n,args);
        int input=(int)args[0]->ToLong(-1);
        var from=CursorAt(g!,input);
        var ret=directionHook!.OriginalFunction(self,other,result,n,args);
        try {
            var inv=visibleShopInventory;
            if(!shopOpen || input<0 || inv==null || inv!=runInventory || refreshButton==null ||
               g!.ExecuteCodeFunction("instance_exists",[new RValue((double)refreshButtonId)])?.ToBool()!=true ||
               !IsRefreshButton(refreshButton)) return ret;
            var to=CursorAt(g,input);
            if(!double.IsFinite(to.Y) || !double.IsFinite(from.Y) || Math.Abs(to.Y-from.Y)<24) return ret;
            double bx=refreshButton->x+At(g.FindValue(refreshButton,"mousesq_x"),0);
            double by=refreshButton->y+At(g.FindValue(refreshButton,"mousesq_y"),0);
            if(!double.IsFinite(bx)) bx=refreshButton->x;
            if(!double.IsFinite(by)) by=refreshButton->y;
            bool NearButton((double X,double Y) pos)=>Math.Abs(pos.X-bx)<6 && Math.Abs(pos.Y-by)<6;
            if(!(NearButton(from) && to.Y<from.Y || NearButton(to) && from.Y<to.Y)) return ret;
            var offers=ReadShopOffers(g,inv);
            if(offers==null) return ret;
            var targets=new List<(double Distance,int Slot)>();
            for(int i=FirstUpgrade;i<=LastUpgrade && i<offers.Length;i++) {
                if(offers[i]<0 || upgradeCenters[i] is not {} c ||
                    !MenuOrder.Between(from.Y,to.Y,c.Y)) continue;
                targets.Add((Math.Abs(c.X-from.X),i));
            }
            foreach(var target in targets.OrderBy(t=>t.Distance)) {
                if(!FocusRegistered(g,inv,input,StoreRow,target.Slot)) continue;
                if(navLog++<8) JoinLog($"shop direction input={input} restored intermediate gem={target.Slot}");
                break;
            }
        } catch(Exception e) { StatWarning("shop navigation",e); }
        return ret;
    }
}
