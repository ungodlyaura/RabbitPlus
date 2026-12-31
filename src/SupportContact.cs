using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private static int ListCount(IRNSReloaded g,RValue* list,int limit) =>
        list==null || list->Type!=RValueType.Ref?0:(int)Math.Clamp(g.ExecuteCodeFunction("ds_list_size",[*list])?.ToLong()??0,0,limit);
    private static RValue Entry(IRNSReloaded g,RValue* list,int i)=>
        g.ExecuteCodeFunction("ds_list_find_value",[*list,new RValue((double)i)])??new RValue();
    private void MarkTargets(IRNSReloaded g,CInstance* pattern) {
        int source=Origin(g,pattern);
        if (!SupportRound.Player(source)) return;
        var targets=g.FindValue(pattern,"ts_players");
        int count=ListCount(g,targets,PartyLayout.Current.Slots);
        for(int i=0;i<count;i++) {
            var actor=Entry(g,targets,i);
            int target=actor.Type==RValueType.Object && actor.Object!=null?Origin(g,actor.Object):
                ReadField(g,actor,"teamId").ToLong(-1)==0?(int)ReadField(g,actor,"playerId").ToLong(-1):-1;
            round.Block(source,target,Tick(g));
        }
    }

    // Vanish and Ghost can bypass the game's damage handler entirely. Only
    // observe active enemy projectiles, never toggle collision or replay a hit.
    private void CheckEvades(IRNSReloaded g,CInstance* pattern,bool bullet) {
        if (!tracking || !round.HasEvasion || FieldInt(g,pattern,"teamId")!=1 ||
            Metric(g,pattern,"collisionOn")<=0 || Metric(g,pattern,"invulnPierce")>0 ||
            Metric(g,pattern,"strength")<=0) return;
        long now=Tick(g);
        var targets=g.FindValue(pattern,"ts_players");
        int count=ListCount(g,targets,PartyLayout.Current.Slots);
        var list=g.FindValue(pattern,"projectiles");
        var data=bullet?Cell(g.FindGlobalValue("projData"),FieldInt(g,pattern,"projDataId")):null;
        for(int t=0;t<count;t++) {
            var target=Entry(g,targets,t);
            int p=target.Type==RValueType.Object && target.Object!=null?Origin(g,target.Object):
                (int)ReadField(g,target,"playerId").ToLong(-1);
            if (!SupportRound.Player(p) || !round.Evading(p,now)) continue;
            var actor=Actor(g,p);
            if (actor==null || Metric(g,actor,"noCollision")<=0 || Metric(g,actor,"hitInvuln")>0) continue;
            double body=Metric(g,actor,"radius");
            int size=ListCount(g,list,512);
            for(int i=0;i<size;i++) {
                var row=Entry(g,list,i);
                if (Cell(&row,bullet?8:7)==null) continue;
                double x=row.Get(4)->ToDouble(),y=row.Get(5)->ToDouble(),radius=row.Get(6)->ToDouble();
                if (bullet) {
                    var proj=Cell(data,(int)row.Get(0)->ToLong(-1));
                    var r=Cell(proj,9);
                    if (r==null) continue;
                    radius=r->ToDouble()*row.Get(8)->ToDouble();
                } else if (row.Get(7)->ToLong()!=1) continue;
                if (radius<=0 || radius>4000) continue;
                double dx=x-actor->x,dy=y-actor->y;
                if (dx*dx+dy*dy>(radius+body)*(radius+body)) continue;
                round.Contact(p,now,3000,false,false,true);
                break;
            }
        }
    }
}
