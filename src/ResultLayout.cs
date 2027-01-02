using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private bool addingTimer;
    private int cardId=-1;
    private sealed record CardIcon(RValue Sprite,double Frame,double X,double Y,double Scale,double Ox,double Oy,int Copies,int Slot,bool Potion);
    private readonly Dictionary<int,List<CardIcon>> resultIcons=[];
    private void InstallCardTimer(IRNSReloaded g) {
        IHook<ScriptDelegate>? timer=null,make=null;
        RValue* Timer(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            addingTimer=true;
            try {return timer!.OriginalFunction(s,o,r,n,a);}
            finally {addingTimer=false;}
        }
        RValue* Text(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if(!addingTimer || n<2 || a[1]->Type!=RValueType.String)return make!.OriginalFunction(s,o,r,n,a);
            var prior=a[1];
            var value=new RValue(g.GetString(prior)+"    /    Run "+(loop+1));
            a[1]=&value;
            try {return make!.OriginalFunction(s,o,r,n,a);}
            finally {a[1]=prior;}
        }
        if(g.addScriptHook("scr_runmenu_victorydefeat_timer",Timer,out timer))supportHooks.Add(timer!);
        if(g.addScriptHook("scr_runmenu_make_text",Text,out make))supportHooks.Add(make!);
    }
    private List<CardIcon> CardItems(IRNSReloaded g,CInstance* s,int p) {
        if(s->ID!=cardId){resultIcons.Clear();cardId=s->ID;}
        if(resultIcons.TryGetValue(p,out var ready))return ready;
        List<CardIcon> icons=[];
        double px=At(g.FindValue(s,"xPos"),p),py=At(g.FindValue(s,"yPos"),p);
        var mx=g.FindValue(s,"mousesq_x");var my=g.FindValue(s,"mousesq_y");
        var slots=new Dictionary<(int,int),int>();
        for(int j=0;mx!=null && mx->Type==RValueType.Array && j<mx->ArrayLength();j++)
            slots[((int)Math.Round(At(mx,j)*2),(int)Math.Round(At(my,j)*2))]=j;
        foreach(bool pot in new[]{false,true}) {
            string prefix=pot?"pot":"loot";
            var ids=Cell(g.FindValue(s,prefix+"Id"),p);
            var levels=Cell(g.FindValue(s,prefix+"Lv"),p);
            if(ids==null || ids->Type!=RValueType.Array)continue;
            var xs=g.FindValue(s,prefix+"X");var ys=g.FindValue(s,prefix+"Y");
            var used=new List<(int Id,int Slot)>();
            for(int j=0;j<ids->ArrayLength();j++)if(Cell(ids,j)->ToLong(-1) is >=0 and <65536 and var id)used.Add(((int)id,j));
            var groups=used.GroupBy(t=>pot?t.Id:t.Slot).ToArray();
            if(groups.Length==0)continue;
            int columns=1;
            double step=0,height=pot?81:157;
            for(int cols=1;cols<=groups.Length;cols++){
                double size=Math.Min(346.0/cols,height/Math.Ceiling((double)groups.Length/cols));
                if(size>step){step=size;columns=cols;}
            }
            step=Math.Min(step,pot?49:76);
            for(int i=0;i<groups.Length;i++){
                var group=groups[i];var (id,slot)=group.First();
                var row=Cell(Cell(g.FindGlobalValue("itemData"),id),(int)At(levels,slot));
                if(row==null)row=Cell(Cell(g.FindGlobalValue("itemData"),id),0);
                var sprite=Cell(row,4);
                if(sprite==null)continue;
                var spr=*sprite;
                double Dim(string field)=>g.ExecuteCodeFunction("sprite_get_"+field,[spr])?.ToDouble()??0;
                double width=Dim("width"),h=Dim("height");
                if(width<=0 || h<=0)continue;
                double x=-173+step*(i%columns+.5),y=(pot?63:-101)+step*(i/columns+.5);
                double scale=(step-2)/Math.Max(width,h);
                icons.Add(new(spr,At(row,5),x,y,scale,(Dim("xoffset")-width/2)*scale,(Dim("yoffset")-h/2)*scale,pot?group.Count():1,slot,pot));
                foreach(var member in group) {
                    var key=((int)Math.Round((px+At(xs,member.Slot))*2),(int)Math.Round((py+At(ys,member.Slot))*2));
                    if(!slots.TryGetValue(key,out int j) || Cell(mx,j)==null || Cell(my,j)==null)continue;
                    *Cell(mx,j)=new RValue(px+x);
                    *Cell(my,j)=new RValue(py+y);
                }
            }
        }
        return resultIcons[p]=icons;
    }
    private RValue* RenderCard(IRNSReloaded g,CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        var icons=CardItems(g,s,drawingResult);
        if(icons.Count==0)return resultCardHook!.OriginalFunction(s,o,r,n,a);
        var l=Cell(g.FindValue(s,"lootNum"),drawingResult);var p=Cell(g.FindValue(s,"potNum"),drawingResult);
        var lc=l==null?new RValue():*l;var pc=p==null?new RValue():*p;
        if(l!=null)*l=new RValue(0.0);
        if(p!=null)*p=new RValue(0.0);
        RValue* ret;
        try {ret=resultCardHook!.OriginalFunction(s,o,r,n,a);}
        finally {if(l!=null)*l=lc;if(p!=null)*p=pc;}
        double alpha=Math.Clamp(Metric(g,s,"mainAlpha"),0,1);
        foreach(var icon in icons) {
            double x=a[1]->ToDouble()+icon.X,y=a[2]->ToDouble()+icon.Y;
            g.ExecuteCodeFunction("draw_sprite_ext",s,o,[icon.Sprite,icon.Frame,x+icon.Ox,y+icon.Oy,icon.Scale,icon.Scale,0.0,16777215.0,alpha]);
            if(icon.Copies>1 && alpha>.5)PotionBadge(g,x-2,y-2,icon.Copies);
        }
        return ret;
    }
}
