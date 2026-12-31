using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private static string DebugKey(IRNSReloaded g,RValue* data,int id) {
        var key=Cell(Cell(Cell(data,id),0),0);
        return key!=null && key->Type==RValueType.String?g.GetString(key):"";
    }
    private static string DebugName(string key) => key.StartsWith("it_")?key[3..].Replace('_',' '):key;
    private static string DebugSkill(string key) => key.Split('_') is [..,var gem] && !int.TryParse(gem,out _)?gem:"base";
    private DebugOption[] DebugChoices(IRNSReloaded g) {
        if(debugRow==DebugRow.Stage && debugRoute is {} route)
            return route.Halls.Select((key,i)=>new DebugOption(i,$"{i+1}  {key}"))
                .Where(x=>!string.IsNullOrWhiteSpace(route.Halls[x.Value])).ToArray();
        if(debugRow==DebugRow.Room && debugRoute is {} h)
            return h.Rooms.Select((room,i)=>new DebugOption(i,$"{i+1}  {(NotchType)room.Type}  {room.Encounter}"))
                .Where(x=>DebugPlayable(h.Rooms[x.Value])).ToArray();
        var data=g.FindGlobalValue("itemData");
        if(data==null || data->Type!=RValueType.Array) return [];
        if(debugRow==DebugRow.Add) {
            if(debugLoot.Length==0)
                debugLoot=Enumerable.Range(0,data->ArrayLength()).Where(i=>IsTreasureItem(g,data,i))
                    .Select(i=>new DebugOption(i,DebugName(DebugKey(g,data,i))))
                    .OrderBy(x=>x.Label,StringComparer.OrdinalIgnoreCase).ToArray();
            return debugLoot;
        }
        if(debugRow==DebugRow.Remove)
            return (ReadOfferRow(g,runInventory,PartyLayout.Current.Loot(0))??[]).Select((id,i)=>new DebugOption((int)id,
                $"{i+1}  {DebugName(DebugKey(g,data,(int)id))}",i)).Where(x=>x.Value>=0).ToArray();
        int slot=debugRow-DebugRow.Primary;
        if(slot<0 || slot>3 || ReadOfferRow(g,runInventory,PartyLayout.Current.Weapon(0)) is not { Length:4 } skills) return [];
        int equipped=(int)skills[slot];
        var key=DebugKey(g,data,equipped);
        if(!key.StartsWith("mv_")) return [];
        string prefix=string.Join("_",key.Split('_').Take(3));
        var choices=new List<DebugOption>();
        for(int id=Math.Max(0,equipped-6);id<=equipped+6;id++) {
            var move=DebugKey(g,data,id);
            if((move==prefix || move.StartsWith(prefix+"_",StringComparison.Ordinal)) &&
               ReadAttack(g,id,0)?.Slot==slot) choices.Add(new(id,DebugSkill(move),slot));
        }
        return choices.ToArray();
    }

    private bool DebugEquip(IRNSReloaded g,DebugOption option) {
        if(!DebugChoices(g).Contains(option)) return false;
        var inv=runInventory;
        int row=debugRow is DebugRow.Add or DebugRow.Remove?PartyLayout.Current.Loot(0):PartyLayout.Current.Weapon(0);
        var before=ReadOfferRow(g,inv,row)??[];
        int Count(long[] items)=>items.Count(x=>x==option.Value);
        if(debugRow==DebugRow.Add && !GrowLoot(g,inv,before.Count(x=>x>=0)+1)) return false;
        if(row==PartyLayout.Current.Weapon(0) && before[option.Slot]==option.Value) return true;
        if(debugRow!=DebugRow.Add)
            g.ExecuteScript("scr_itemsys_delete_square_rowslot",inv,inv,[(double)row,(double)option.Slot]);
        if(debugRow!=DebugRow.Remove)
            g.ExecuteScript("scr_itemsys_create_item",inv,inv,[(double)option.Value,0.0,(double)row]);
        var after=ReadOfferRow(g,inv,row)??[];
        if(row==PartyLayout.Current.Weapon(0) && after.Length==4 && after[option.Slot]<0)
            g.ExecuteScript("scr_itemsys_create_item",inv,inv,[(double)before[option.Slot],0.0,(double)row]);
        UpdateHeld(g,inv,0);
        refreshStats=refreshForecast=true;
        kitCache.Clear();
        recentHints.Clear();
        return row==PartyLayout.Current.Weapon(0)?after.Length==4 && after[option.Slot]==option.Value:
            Count(after)==Count(before)+(debugRow==DebugRow.Add?1:-1);
    }
}
