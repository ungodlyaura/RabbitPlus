using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private long potionStart=-1;
    private bool fireDone,chestHealed,firing;
    private readonly Dictionary<int,double> darkBoost=[];
    private static int CountPotion(IRNSReloaded g,CInstance* inv,int p,string name,int before=int.MaxValue) {
        if(inv==null || !PartyLayout.Current.Contains(p) || ReadOfferRow(g,inv,PartyLayout.Current.Potion(p),allowEmpty:true) is not {} row)return 0;
        var data=g.FindGlobalValue("itemData");
        int count=0;
        for(int i=0;i<Math.Min(before,row.Length);i++)
            if(row[i] is >=0 and <65536 && DebugKey(g,data,(int)row[i])==name)count++;
        return count;
    }
    private static int PartyFire(IRNSReloaded g,CInstance* inv) {
        int total=0;
        for(int p=0;p<Math.Min(g.utils.GetNumPlayers(),PartyLayout.Current.Slots);p++)total+=CountPotion(g,inv,p,"pt_fire");
        return total;
    }
    private bool LiveBag(IRNSReloaded g)=>runInventory!=null && runInventoryId>=0 &&
        g.ExecuteCodeFunction("instance_exists",[(double)runInventoryId])?.ToBool()==true;
    private void InitPotionEffects(IRNSReloaded g) {
        IHook<ScriptDelegate>? bind=null,damage=null;
        RValue* Bind(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if(!settings.LongPotions || n<2 || s==null)return bind!.OriginalFunction(s,o,r,n,a);
            int id=(int)a[0]->ToLong(-1),lv=(int)a[1]->ToLong(-1);
            var data=g.FindGlobalValue("itemData");
            string key=id>=0?DebugKey(g,data,id):"";
            if(key is not ("pt_time" or "pt_regen" or "pt_fire" or "pt_night" or "pt_shield" or "pt_luck"))
                return bind!.OriginalFunction(s,o,r,n,a);
            int index=key=="pt_shield"?34:key=="pt_luck"?23:26;
            RValue* Target()=>Cell(Cell(Cell(g.FindGlobalValue(index==26?"itemData":"itemStat"),id),lv),index);
            int prior=key=="pt_luck" && LiveBag(g)?CountPotion(g,runInventory,FieldInt(g,s,"playerId"),key,FieldInt(g,s,"itemSlotId")):0;
            var field=Target();
            if(field==null)return bind!.OriginalFunction(s,o,r,n,a);
            var saved=*field;
            // Slot creation copies the stat or registers native triggers synchronously.
            *field=new RValue(index==26?0d:index==34?500d:.1*PotionRules.Next(prior));
            try {return bind!.OriginalFunction(s,o,r,n,a);}
            finally {var restore=Target();if(restore!=null)*restore=saved;}
        }
        RValue* Damage(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            RValue* old=null;
            RValue scaled=new();
            if(!firing && settings.LongPotions && potionStart>=0 && darkBoost.Count>0 && n>=3 && s!=null &&
                Tick(g)-potionStart>=40000 && darkBoost.TryGetValue(FieldInt(g,s,"playerId"),out var boost)) {
                old=a[2];scaled=new RValue(Math.Round(old->ToDouble()*(1+boost)));a[2]=&scaled;
            }
            try {
                try {ObserveDamage(g,s,n,a);} catch(Exception ex){StatWarning("damage",ex);}
                return damage!.OriginalFunction(s,o,r,n,a);
            } finally {if(old!=null)a[2]=old;}
        }
        if(g.addScriptHook("scr_hotbarslot_set_itemdata",Bind,out bind))supportHooks.Add(bind!);
        if(g.addScriptHook("scr_pattern_deal_damage_enemy_subtract",Damage,out damage))supportHooks.Add(damage!);
        Watch(g,"scr_statcontroller_update_slot",Quickening,true);
    }
    // Native rebuilds cdData from itemCd before every slot update.
    private void Quickening(IRNSReloaded g,CInstance* s,int n,RValue** a) {
        if(!settings.LongPotions || !LiveBag(g))return;
        int players=Math.Clamp(g.utils.GetNumPlayers(),0,PartyLayout.Current.Slots);
        Span<int> copies=stackalloc int[players];
        for(int p=0;p<players;p++)copies[p]=CountPotion(g,runInventory,p,"pt_time");
        if(!copies.ContainsAnyExcept(0))return;
        var bars=g.FindGlobalValue("hotbar");
        int count=(int)Number(g,"hotbarCount");
        for(int i=0;i<count;i++) {
            var entry=Cell(bars,i);
            if(entry==null || entry->Type==RValueType.Undefined)continue;
            var bar=*entry;
            int p=(int)SlotField(g,bar,"playerId").ToLong(-1);
            if(p<0 || p>=players || copies[p]==0 || SlotField(g,bar,"teamId").ToLong(-1)!=0 ||
                SlotField(g,bar,"slotId").ToLong(-1) is not (2 or 3))continue;
            int id=(int)SlotField(g,bar,"dataId").ToLong(-1);
            if(id<0)continue;
            string key=DebugKey(g,g.FindGlobalValue("itemData"),id);
            if(!key.StartsWith("mv_") || templates.GetValueOrDefault(key,"").Contains("unaffected by loot that changes the cooldown",StringComparison.OrdinalIgnoreCase))continue;
            var cd=SlotField(g,bar,"cdData");
            if(cd.Type!=RValueType.Array)continue;
            var duration=Cell(&cd,1);
            if(duration!=null && duration->ToDouble()>0)
                *duration=new RValue(Math.Max(100,duration->ToDouble()-1500*PotionRules.Total(copies[p])));
        }
    }
    private void StartPotions(IRNSReloaded g) {
        darkBoost.Clear();
        fireDone=false;
        potionStart=settings.LongPotions?Tick(g):-1;
        if(potionStart<0 || !LiveBag(g))return;
        for(int p=0;p<Math.Min(g.utils.GetNumPlayers(),PartyLayout.Current.Slots);p++) {
            int copies=CountPotion(g,runInventory,p,"pt_night");
            if(copies>0)darkBoost[p]=PotionRules.Night(copies);
        }
    }
    private void FirePotions(IRNSReloaded g,CInstance* inv) {
        if(potionStart<0 || fireDone || !settings.LongPotions || clientController || steamClient || Tick(g)-potionStart<2000)return;
        fireDone=true;
        int copies=PartyFire(g,inv);
        if(copies==0)return;
        for(int p=0;p<g.utils.GetNumPlayers();p++) {
            var owner=Ally(g,p);
            if(owner==null || CountPotion(g,inv,p,"pt_fire")==0)continue;
            firing=true;
            try {
                int enemies=(int)At(g.FindGlobalValue("playerNum"),1);
                for(int i=0;i<enemies;i++) {
                    if(At(Cell(g.FindGlobalValue("playerHp"),1),i)<=0)continue;
                    double max=At(Cell(Cell(g.FindGlobalValue("playerStat"),1),i),1);
                    if(max<=0 || !double.IsFinite(max))continue;
                    double amount=Math.Round(max*PotionRules.Fire(copies));
                    g.ExecuteScript("scr_pattern_deal_damage_enemy_subtract",owner,owner,[1.0,(double)i,amount]);
                    JoinLog($"fire potion party={copies} enemy={i} max={max} damage={amount}");
                }
            } finally {firing=false;}
            break;
        }
    }
    private void ChestHealing(IRNSReloaded g,CInstance* inv) {
        if(chestHealed || !settings.LongPotions)return;
        chestHealed=true;
        for(int p=0;p<Math.Min(g.utils.GetNumPlayers(),PartyLayout.Current.Slots);p++) {
            int copies=CountPotion(g,inv,p,"pt_regen");
            if(copies==0)continue;
            var hp=AllyField(g,"playerHp",p);
            double max=At(AllyField(g,"playerStat",p),1);
            if(hp!=null && hp->ToDouble()>0 && max>hp->ToDouble())*hp=new RValue(Math.Min(max,hp->ToDouble()+copies));
        }
    }
}
