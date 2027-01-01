using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? expiryHook,deleteSlotHook;
    private int expiringPotions,pricedSlots;
    private void InitPotions(IRNSReloaded g) {
        if(!g.addScriptHook("scr_itemsys_delete_square_rowslot",DeleteUnlessPermanent,out deleteSlotHook) ||
           !g.addScriptHook("scr_itemsys_erase_potions",ExpirePotions,out expiryHook))
            JoinLog("potion expiry hook unavailable");
    }
    private RValue* ExpirePotions(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        expiringPotions++;
        try {return expiryHook!.OriginalFunction(s,o,r,n,a);}
        finally {expiringPotions--;}
    }
    private static bool PersistentPotion(IRNSReloaded g,long id) {
        if(id<0 || id>65535)return false;
        var key=Cell(Cell(Cell(g.FindGlobalValue("itemData"),(int)id),0),0);
        if(key==null || key->Type!=RValueType.String)return false;
        string name=g.GetString(key);
        return name.StartsWith("pt_",StringComparison.Ordinal) && name!="pt_gold";
    }
    private RValue* DeleteUnlessPermanent(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if(expiringPotions>0 && settings.LongPotions && n==2 && gameRef?.TryGetTarget(out var g)==true) {
            int row=(int)a[0]->ToLong(-1),slot=(int)a[1]->ToLong(-1);
            if(row>=PartyLayout.Current.Potion(0) && row<PartyLayout.Current.RowCount &&
               ReadOfferRow(g!,s,row) is {} items && slot>=0 && slot<items.Length && PersistentPotion(g!,items[slot])) {
                if(r!=null) *r=new RValue();
                return r;
            }
        }
        return deleteSlotHook!.OriginalFunction(s,o,r,n,a);
    }
    // Called once per native stock roll, before freezing and network snapshots.
    private void PricePotions(IRNSReloaded g,CInstance* inv,IReadOnlyList<long> offers) {
        if(!settings.LongPotions || expiryHook==null || inv==null)return;
        var costs=g.FindValue(inv,"storeSlotCost");
        for(int i=2;i<Math.Min(FirstUpgrade,offers.Count);i++) {
            var cost=Cell(costs,i);
            if((pricedSlots&(1<<i))==0 && cost!=null && cost->ToDouble()>0 && PersistentPotion(g,offers[i])) {
                pricedSlots|=1<<i;
                *cost=new RValue(cost->ToDouble()*2);
            }
        }
    }
}
