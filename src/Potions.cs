using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? expiryHook,deleteSlotHook;
    private int expiringPotions,pricedSlots;
    private void InitPotions(IRNSReloaded g) {
        InitPotionEffects(g);
        Watch(g,"scr_itemsys_setpos_potion",GroupPotions,true);
        g.addScriptHook("scr_hotbarslot_draw_loot",DrawPotionBar,out potionDraw);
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
        if(n==2) {
            int p=(int)a[0]->ToLong(-1)-PartyLayout.Current.Potion(0);
            if(PartyLayout.Current.Contains(p))dirtyPotionRows|=1<<p;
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
    private void PotionText(IRNSReloaded g,RValue* ret,int id) {
        if(id<0 || id>65535)return;
        var key=DebugKey(g,g.FindGlobalValue("itemData"),id);
        if(!key.StartsWith("pt_",StringComparison.Ordinal))return;
        if(settings.LongPotions && expiryHook!=null && PersistentPotion(g,id)) {
            var held=0;
            bool buying=shopOpen;
            if(runInventory!=null && runInventoryId>=0 && g.ExecuteCodeFunction("instance_exists",[(double)runInventoryId])?.ToBool()==true) {
                int p=LocalShopPlayer(g,runInventory);
                if(PartyLayout.Current.Contains(p)) {
                    int row=(int)PlayerSelection(g,runInventory,"highlightRow",p);
                    int potionRow=PartyLayout.Current.Potion(0);
                    if(row>=potionRow && row<potionRow+g.utils.GetNumPlayers()){p=row-potionRow;buying=false;}
                    held=key=="pt_fire"?PartyFire(g,runInventory):CountPotion(g,runInventory,p,key);
                }
            }
            var custom=PotionRules.Description(key,held,buying || held==0);
            if(custom.Length>0) {
                if(!menuText.TryGetValue(custom,out var value))menuText[custom]=value=new RValue(custom);
                *ret=value;
                return;
            }
            var text=g.GetString(ret);
            var clean=PotionDescription.TrimExpiry(text);
            if(clean!=text) {
                if(clean.All(c=>c<128)) *ret=new RValue(clean);
                else {
                    // Keep localized strings in GameMaker's UTF-8 storage.
                    int start=0;
                    while(start<clean.Length && text[start]==clean[start]) start++;
                    if(g.ExecuteCodeFunction("string_delete",[*ret,(double)text[..start].EnumerateRunes().Count()+1,
                       (double)text.Substring(start,text.Length-clean.Length).EnumerateRunes().Count()]) is {Type:RValueType.String} trimmed)*ret=trimmed;
                }
            }
        }
        int limit=PotionLimit(key);
        if(limit>0 && g.ExecuteCodeFunction("string_length",[*ret]) is {} len &&
           g.ExecuteCodeFunction("string_insert",[new RValue($" (Max {limit})"),*ret,len.ToDouble()+1]) is {Type:RValueType.String} capped)*ret=capped;
    }
}
