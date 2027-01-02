using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? potionDraw;
    private readonly Dictionary<int,Dictionary<int,int>> potionGroups=[];
    private long nextPotionReserve;
    private int dirtyPotionRows;
    private void ReflowPotions(IRNSReloaded g,CInstance* inv) {
        int dirty=dirtyPotionRows;
        dirtyPotionRows=0;
        int players=Math.Min(PartyLayout.Current.Slots,g.utils.GetNumPlayers());
        for(int p=0;p<players;p++)if((dirty&(1<<p))!=0)
            g.ExecuteScript("scr_itemsys_setpos_potion",inv,inv,[(double)p]);
    }
    private int PotionLimit(string key)=>key switch { "pt_evade"=>2,"pt_fire" when settings.LongPotions=>6,"pt_night" when settings.LongPotions=>5,"pt_maxhp" when settings.LongPotions=>2,"pt_charspeed"=>3,_=>0 };

    private static void PotionCapacity(IRNSReloaded g,int next) {
        var cap=g.FindGlobalValue("potionSlotCount");
        var total=g.FindGlobalValue("playerSlotCount");
        if(cap==null || total==null || cap->ToLong()<1 || total->ToLong()<1)return;
        int change=next-(int)cap->ToLong();
        *cap=new RValue((double)next);
        *total=new RValue(total->ToDouble()+change);
        var toy=g.FindGlobalValue("toyboxLoadoutPot");
        for(int p=0;p<PartyLayout.Current.Slots;p++) {
            var row=Cell(toy,p);
            if(row!=null && row->Type==RValueType.Array && row->ArrayLength()<next)
                row->ArrayPush(Enumerable.Repeat(new RValue(-1.0),next-row->ArrayLength()).ToArray());
        }
    }
    private void ReserveInitialPotions(IRNSReloaded g) {
        int count=(int)Number(g,"potionSlotCount");
        if(count<1)return;
        int saved=0;
        if(carryParty is {} party)saved=party.Members.Select(m=>m.Stock.Rows[3].Length).DefaultIfEmpty().Max();
        if(resume is {} save)saved=Math.Max(saved,save.Players.Select(m=>m.Stock.Rows[3].Length).DefaultIfEmpty().Max());
        if(saved==0)return;
        int next=Math.Max(count,Math.Max(9,saved+3));
        if(next>count)PotionCapacity(g,next);
    }
    // Only rebuild outside a purchase. A shop can sell three more potions
    // before a refresh, even when another client owns the visible shelf.
    private void ReservePotions(IRNSReloaded g,CInstance* inv) {
        long now=Environment.TickCount64;
        if(now<nextPotionReserve)return;
        nextPotionReserve=now+200;
        int capacity=(int)Number(g,"potionSlotCount");
        int players=g.utils.GetNumPlayers();
        if(capacity<1 || players<1 || players>PartyLayout.Current.Slots)return;
        // Reserve before the first sale. Growing just after the first
        // purchase would destroy its hotbar while the pickup is animating.
        if(capacity<9) {
            if(!shopOpen) GrowPotions(g,inv,9);
            return;
        }
        var slots=g.FindValue(inv,"slots");
        for(int p=0;p<players;p++) {
            var row=Cell(slots,PartyLayout.Current.Potion(p));
            int used=0;
            for(int i=0;i<capacity;i++) {
                var square=Cell(Cell(row,i),1);
                if(square!=null && square->ToLong(-1)>=0)used++;
            }
            if(used+3>capacity) { GrowPotions(g,inv,used+3);break; }
        }
    }
    private bool GrowPotions(IRNSReloaded g,CInstance* inv,int needed,bool exact=false) {
        int capacity=(int)Number(g,"potionSlotCount");
        if(needed<=capacity)return true;
        int players=g.utils.GetNumPlayers();
        if(capacity<1 || players<1 || players>PartyLayout.Current.Slots || playerBar==null || barId<0 ||
           g.ExecuteCodeFunction("instance_exists",[(double)barId])?.ToBool()!=true ||
           playerBar->ID!=barId || FieldInt(g,playerBar,"teamId")!=0)return false;
        int next=exact?needed:LootCapacity.Target(capacity,needed);
        var slots=g.FindValue(inv,"slots");
        var sizes=g.FindValue(inv,"rowSize");
        for(int p=0;p<PartyLayout.Current.Slots;p++) {
            int id=PartyLayout.Current.Potion(p);
            var row=Cell(slots,id);
            if(Cell(sizes,id)==null || Cell(Cell(row,0),1)==null)return false;
            var template=CopyEntries(*row->Get(0));
            template[1]=new RValue(-1.0);
            for(int i=row->ArrayLength();i<next;i++)row->ArrayPush(new RValue(template));
            if(row->ArrayLength()<next)return false;
        }
        for(int p=0;p<players;p++)g.ExecuteScript("scr_hotbarsyspl_delete_slots_p",playerBar,playerBar,[(double)p]);
        PotionCapacity(g,next);
        for(int p=0;p<PartyLayout.Current.Slots;p++)*sizes->Get(PartyLayout.Current.Potion(p))=new RValue((double)next);
        g.ExecuteScript("scr_hotbarsyspl_init_slots",playerBar,playerBar,[]);
        for(int p=0;p<players;p++)g.ExecuteScript("scr_hotbarsyspl_create_slots_p",playerBar,playerBar,[(double)p]);
        g.ExecuteScript("scr_hotbarsyspl_reassign_ids",playerBar,playerBar,[]);
        for(int p=0;p<players;p++) {
            g.ExecuteScript("scr_itemsys_setpos_potion",inv,inv,[(double)p]);
            UpdateHeld(g,inv,p);
        }
        refreshStats=true;
        JoinLog($"potion capacity {capacity} -> {next}");
        return true;
    }

    // Keep a native square for every effect and every independent charge.
    // Only the displayed icon and its position are shared by equal IDs.
    private void GroupPotions(IRNSReloaded g,CInstance* inv,int n,RValue** a) {
        if(n<1 || !PartyLayout.Current.Contains((int)a[0]->ToLong(-1)))return;
        int row=PartyLayout.Current.Potion((int)a[0]->ToLong());
        dirtyPotionRows&=~(1<<(int)a[0]->ToLong());
        potionGroups.Remove(row);
        if(ReadOfferRow(g,inv,row) is not {} ids)return;
        var groups=ids.Select((id,i)=>(id,i)).Where(v=>v.id>=0).GroupBy(v=>v.id).ToArray();
        if(groups.Length==0)return;
        var slots=Cell(g.FindValue(inv,"slots"),row);
        var counts=new Dictionary<int,int>();
        var positions=groups.SelectMany(t=>t).OrderBy(v=>v.i).Select(v=>At(Cell(slots,v.i),2)).ToArray();
        double left=positions[0],right=positions[^1];
        if(!double.IsFinite(left) || !double.IsFinite(right))return;
        double step=positions.Length>1?(right-left)/(positions.Length-1):0;
        double width=Number(g,"uiCharWidth");
        if(width>0 && groups.Length>1)step=Math.CopySign(Math.Min(Math.Abs(step),(width-32)/(groups.Length-1)),step);
        for(int j=0;j<groups.Length;j++) {
            var group=groups[j];
            foreach(var (_,i) in group) {
                counts[i]=i==group.First().i?group.Count():0;
                if(groups.Length==positions.Length && groups.Length<=3)continue;
                var x=Cell(Cell(slots,i),2);
                if(x!=null)*x=new RValue((left+right)/2+(j-(groups.Length-1)/2.0)*step);
            }
        }
        potionGroups[row]=counts;
    }
    private RValue* DrawPotionBar(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if(n!=2 || potionGroups.Count==0 || gameRef?.TryGetTarget(out var g)!=true ||
           !potionGroups.TryGetValue(FieldInt(g!,s,"itemRowId"),out var group) ||
           !group.TryGetValue(FieldInt(g!,s,"itemSlotId"),out int copies))
            return potionDraw!.OriginalFunction(s,o,r,n,a);
        if(copies==0)return r;
        var result=potionDraw!.OriginalFunction(s,o,r,n,a);
        if(copies>1)PotionBadge(g!,a[0]->ToDouble(),a[1]->ToDouble(),copies);
        return result;
    }
    private void PotionBadge(IRNSReloaded g,double x,double y,int copies) {
        RValue? Draw(string key,params RValue[] a)=>g.ExecuteCodeFunction(key,a);
        var color=Draw("draw_get_color");var alpha=Draw("draw_get_alpha");
        var align=Draw("draw_get_halign");var vertical=Draw("draw_get_valign");
        if(color==null || alpha==null || align==null || vertical==null)return;
        try {
            string label=copies.ToString();
            if(!menuText.TryGetValue(label,out var text))menuText[label]=text=new RValue(label);
            double scale=18/Math.Max(1,Draw("string_height",text)?.ToDouble()??1);
            x+=13;y+=12;
            Draw("draw_set_halign",1.0);Draw("draw_set_valign",1.0);
            Draw("draw_set_alpha",1.0);Draw("draw_set_color",0x221728);
            Draw("draw_circle",x,y,10.0+3*(label.Length-1),new RValue(false));
            Draw("draw_set_color",0xFFFFFF);
            Draw("draw_text_transformed",x,y,text,scale,scale,0.0);
        } finally {
            Draw("draw_set_color",color.Value);Draw("draw_set_alpha",alpha.Value);
            Draw("draw_set_halign",align.Value);Draw("draw_set_valign",vertical.Value);
        }
    }
}
