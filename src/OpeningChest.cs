using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    // The native lobby packet carries at most five squares. Expand only after
    // that packet, when populate_loot_end tells us the actual visible count.
    private sealed record OpeningStock(RunHistory Run,int Scene,long[] First,long[] Alternate);
    private OpeningStock? openingStock;
    private int nativeRewardCount;
    private bool openingExpanded, lateOpeningStock;
    private bool HasOpeningStock(IRNSReloaded g) =>
        openingStock is {} plan && plan.Run==history && plan.Scene==CurrentShop(g) &&
        loop==0 && displayedPage==null && !coopChestRerolled && soloOffers?.Spent!=true;

    private void SizeRoller(IRNSReloaded g,int count) {
        if(count>5 || expandedLootSlots) SetMaxLootSlots(g,Math.Max(5,count));
        expandedLootSlots=count>5;
    }

    private void ReplaceChestRow(IRNSReloaded g,CInstance* inv,long[] items) {
        var prior=Cell(Cell(g.FindValue(inv,"slots"),ChestRow),0);
        var template=prior!=null && prior->Type==RValueType.Array ? prior->IterateArray().ToArray() : [];
        g.ExecuteScript("scr_itemsys_delete_row",inv,inv,[new RValue((long)ChestRow)]);
        var row=Cell(g.FindValue(inv,"slots"),ChestRow);
        var size=Cell(g.FindValue(inv,"rowSize"),ChestRow);
        if(row!=null && row->Type==RValueType.Array && template.Length>=4 && size!=null) {
            template[1]=new RValue(-1.0);
            while(row->ArrayLength()<items.Length) {
                int before=row->ArrayLength();
                row->ArrayPush(new RValue(template));
                if(row->ArrayLength()<=before) break;
            }
            *size=new RValue((double)Math.Min(row->ArrayLength(),items.Length));
        }
        SizeRoller(g,items.Length);
        foreach(long item in items) CreateLootSquare(g,inv,inv,item);
    }

    private long[] CompleteNativeChest(IRNSReloaded g,long[] native) {
        var data=g.FindGlobalValue("itemData");
        if(data==null || data->Type!=RValueType.Array) return native;
        var local=Pool(g).Where(id=>IsTreasureItem(g,data,id)).ToArray();
        var stock=LootRerollOffers.CompleteChest(native,local,CurrentShop(g));
        return stock.Length==5?stock:LootRerollOffers.CompleteChest(stock,Pool(g,true),CurrentShop(g));
    }

    private int ExpandOpeningChest(IRNSReloaded g,CInstance* inv,int requested) {
        if(!HasOpeningStock(g)) return requested;
        var plan=openingStock!;
        // A host plan is authoritative even if a client has a different native
        // lootAmount or the replicated row stopped at four populated squares.
        int count=g.utils.GetNumPlayers()>1 ? plan.First.Length : LootRerollOffers.OpeningCount(requested,plan.First.Length);
        if(count==0) return requested;
        openingExpanded=true;
        long[] first=plan.First[..count];
        freshChestItems=plan.Alternate.Take(count).ToArray();
        chestPlaceholder=first[0];
        var visible=ReadOfferRow(g,inv,ChestRow);
        if(visible==null || !visible.TakeWhile(id=>id>=0).SequenceEqual(first))
            ReplaceChestRow(g,inv,first);
        if(g.utils.GetNumPlayers()==1) soloOffers=new(plan.Scene,first,freshChestItems);
        if(coopLobby.IsHost || g.utils.GetNumPlayers()==1)
            history.AlignUnclaimed(plan.Scene,first,freshChestItems);
        JoinLog($"chest layout scene={plan.Scene} native={requested} visible={count} reroll={freshChestItems.Length}");
        return count;
    }

    private int gridRewards;
    private void PositionGrid(IRNSReloaded g,CInstance* inv,RValue* row,int count) {
        double left=double.PositiveInfinity,top=double.PositiveInfinity;
        double right=double.NegativeInfinity,bottom=double.NegativeInfinity;
        int shown=count+(rerollLootSlot==count?1:0);
        for(int i=0;i<shown;i++) {
            var cell=Cell(row,i);
            if(Cell(cell,3)==null) return;
            if(i>=5) continue;
            double x=cell->Get(2)->ToDouble(), y=cell->Get(3)->ToDouble();
            left=Math.Min(left,x); right=Math.Max(right,x);
            top=Math.Min(top,y); bottom=Math.Max(bottom,y);
        }
        double cx=(left+right)/2, cy=(top+bottom)/2;
        if(!double.IsFinite(cx+cy) || right<=left) return;
        for(int i=0;i<shown;i++) {
            var cell=row->Get(i);
            var point=LootRerollOffers.GridPoint(count,i,cx,cy);
            *cell->Get(2)=new RValue(point.X);
            *cell->Get(3)=new RValue(point.Y);
        }
        gridRewards=count;
        EnsureGridCards(g,count);
        // Native cards look
        // up each caption width and transformation alpha by reward index.
        static void Extend(RValue* a,int needed) {
            if(a==null || a->Type!=RValueType.Array) return;
            int n=a->ArrayLength();
            if(n>=0 && n<needed) a->ArrayPush(Enumerable.Repeat(new RValue(0.0),needed-n).ToArray());
        }
        Extend(g.FindValue(inv,"lootStringWidth"),shown);
        Extend(g.FindGlobalValue("itemTransformAlpha"),shown);
        Extend(g.FindGlobalValue("itemTransformLastChanged"),shown);
        Assign(g,inv,"lootSmallStrings",new RValue(false));
        Assign(g,inv,"lootRefreshStringWidths",new RValue(true));
        JoinLog($"chest grid count={count} marker={rerollLootSlot} center={cx:0},{cy:0} span={right-left:0} cards=native");
    }

    private void FocusChestReward(IRNSReloaded g,CInstance* inv,bool reset=false) {
        if(!IsChestInventory(inv) || chestInventoryHidden) return;
        var rows=g.FindValue(inv,"highlightRow");
        var selected=g.FindValue(inv,"highlightSlot");
        var row=Cell(g.FindValue(inv,"slots"),ChestRow);
        var size=Cell(g.FindValue(inv,"rowSize"),ChestRow);
        if(size==null || row==null || row->Type!=RValueType.Array || rows==null || selected==null) return;
        int visible=Math.Min((int)size->ToLong(-1),row->ArrayLength());
        int rewards=rerollLootSlot<0?visible:Math.Min(visible,rerollLootSlot);
        int first=0;
        while(first<rewards && !Occupied(first)) first++;
        if(first>=rewards) return;
        for(int p=0;p<g.utils.GetNumPlayers();p++) {
            var r=rows->Type==RValueType.Array?Cell(rows,p):rows;
            var s=selected->Type==RValueType.Array?Cell(selected,p):selected;
            if(r==null || s==null) continue;
            if(!reset && r->ToLong(-1)!=ChestRow) {
                // The directional cursor can already be on a reward while the
                // native highlight still reports "no slot". Respect any other
                // active row and only repair an exact local cursor match.
                if(r->ToLong(-1)>=0 || Number(g,"uiState")!=1) continue;
                int port=(int)PlayerField(g,"inputP2I",p);
                if(port<0 || PlayerField(g,"inputI2P",port)!=p) continue;
                var cursor=CursorAt(g,port);
                for(int i=0;i<visible;i++) {
                    if(!Occupied(i) || !(Math.Abs(At(Cell(row,i),2)-cursor.X)<3)) continue;
                    var y=g.ExecuteScript("scr_itemsys_getposy",inv,inv,[(double)ChestRow,(double)i])?.ToDouble()??double.NaN;
                    if(!(Math.Abs(y-cursor.Y)<3)) continue;
                    *r=new RValue((double)ChestRow);
                    *s=new RValue((double)i);
                    break;
                }
                continue;
            }
            int slot=(int)s->ToLong(-1);
            if(!reset && slot>=0 && slot<visible && Occupied(slot)) continue;
            *r=new RValue((double)ChestRow);
            *s=new RValue((double)first);
        }
        bool Occupied(int index) {
            var square=Cell(Cell(row,index),1);
            return square!=null && square->ToLong(-1)>=0;
        }
    }
}
