using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private CInstance* playerBar;
    private int barId=-1;
    private void ReserveLoot(IRNSReloaded g,CInstance* inv) {
        int count=(int)Number(g,"lootSlotCount");
        var sizes=g.FindValue(inv,"rowSize");
        if(!settings.UnlimitedLoot || count<1 || sizes==null) return;
        int players=g.utils.GetNumPlayers();
        if(players>PartyLayout.Current.Slots) return;
        for(int p=0;p<players;p++) {
            var occupied=Cell(sizes,PartyLayout.Current.Loot(p));
            if(occupied!=null && occupied->ToLong()>=count-1) {
                if(!GrowLoot(g,inv,count+1)) JoinLog($"loot expansion deferred, capacity={count} bar={barId}");
                break;
            }
        }
    }
    // Runs from native inventory/hotbar creation, before either has slots.
    // Keep empty lobby hotbars native-sized during character swaps.
    // Grow on demand at chests/shops, or reserve up front for a saved kit.
    private void ReserveInitialSlots(IRNSReloaded g) {
        ReserveInitialPotions(g);
        var capacity=g.FindGlobalValue("lootSlotCount");
        if(capacity==null || capacity->ToLong()<1) return;
        int count=(int)capacity->ToLong();
        int saved=0;
        if(carryParty is {} carry)
            saved=Math.Max(saved,carry.Members.Select(x=>x.Stock.Rows[2].Length).DefaultIfEmpty().Max());
        if(resume is {} checkpoint) {
            saved=Math.Max(saved,checkpoint.Players.Select(x=>x.Stock.Rows[2].Length).DefaultIfEmpty().Max());
            saved=Math.Max(saved,checkpoint.History.Guests.Where(x=>x.Stock!=null)
                .Select(x=>x.Stock!.Rows[2].Length).DefaultIfEmpty().Max());
        }
        int next=LootCapacity.Initial(count,saved);
        if(next<=count) return;
        SetCapacity(g,capacity,count,next);
        JoinLog($"initial loot capacity {count} -> {next} saved={saved}");
    }
    private static void SetCapacity(IRNSReloaded g,RValue* capacity,int count,int next) {
        *capacity=new RValue((double)next);
        var total=g.FindGlobalValue("playerSlotCount");
        if(total!=null) *total=new RValue(total->ToDouble()+next-count);
        var toy=g.FindGlobalValue("toyboxLoadoutLoot");
        for(int p=0;p<PartyLayout.Current.Slots;p++) {
            var row=Cell(toy,p);
            if(row!=null && row->Type==RValueType.Array && row->ArrayLength()<next)
                row->ArrayPush(Enumerable.Repeat(new RValue(-1.0),next-row->ArrayLength()).ToArray());
        }
    }
    // Hotbar slots read inventory positions even for empty entries. Pad
    // the backing arrays without changing rowSize, which counts actual items.
    private bool PadLootRows(IRNSReloaded g,CInstance* inv,int next) {
        var rows=g.FindValue(inv,"slots");
        var sizes=g.FindValue(inv,"rowSize");
        int[] allocated=new int[PartyLayout.Current.Slots],occupied=new int[PartyLayout.Current.Slots];
        var templates=new RValue[PartyLayout.Current.Slots][];
        RValue[]? fallback=null;
        for(int p=0;p<PartyLayout.Current.Slots;p++) {
            var row=Cell(rows,PartyLayout.Current.Loot(p));
            var size=Cell(sizes,PartyLayout.Current.Loot(p));
            if(row==null || row->Type!=RValueType.Array || size==null) {
                RestoreWait($"loot row unavailable p={p} target={next}");
                return false;
            }
            allocated[p]=row->ArrayLength();
            occupied[p]=(int)size->ToLong(-1);
            for(int i=allocated[p]-1;i>=0;i--) {
                var cell=Cell(row,i);
                if(cell==null || cell->Type!=RValueType.Array || cell->ArrayLength()<2) continue;
                templates[p]=CopyEntries(*cell);
                fallback??=templates[p];
                break;
            }
        }
        var padding=LootCapacity.Padding(allocated,occupied,next);
        if(padding==null || fallback==null) {
            RestoreWait($"loot row padding unavailable allocated=[{string.Join(',',allocated)}] occupied=[{string.Join(',',occupied)}] target={next}");
            return false;
        }
        for(int p=0;p<PartyLayout.Current.Slots;p++) {
            var row=Cell(rows,PartyLayout.Current.Loot(p));
            var template=templates[p]??fallback;
            template[1]=new RValue(-1.0);
            for(int n=0;n<padding[p];n++) row->ArrayPush(new RValue(template));
            if(row->ArrayLength()<next) {
                RestoreWait($"loot row padding incomplete p={p} target={next}");
                return false;
            }
        }
        JoinLog($"loot rows padded target={next} occupied=[{string.Join(',',occupied)}]");
        return true;
    }
    private bool GrowLoot(IRNSReloaded g,CInstance* inv,int needed,bool exact=false) {
        var capacity=g.FindGlobalValue("lootSlotCount");
        if(capacity==null || capacity->ToLong()<1) {
            RestoreWait("loot capacity unavailable");
            return false;
        }
        int count=(int)capacity->ToLong();
        int next=exact?Math.Max(count,needed):LootCapacity.Target(count,needed);
        if(next==count) return true;
        int players=g.utils.GetNumPlayers();
        if(playerBar==null || barId<0 || players is <1 or >PartyLayout.MaxSlots ||
           g.ExecuteCodeFunction("instance_exists",[new RValue((double)barId)])?.ToBool()!=true ||
           playerBar->ID!=barId || FieldInt(g,playerBar,"teamId")!=0) {
            RestoreWait($"loot expansion waiting for hotbar capacity={count} needed={needed} bar={barId} players={players}");
            return false;
        }
        if(!PadLootRows(g,inv,next)) return false;
        JoinLog($"loot hotbar rebuild begin capacity={count} target={next} players={players}");
        for(int p=0;p<players;p++)
            g.ExecuteScript("scr_hotbarsyspl_delete_slots_p",playerBar,playerBar,[new RValue((double)p)]);
        SetCapacity(g,capacity,count,next);
        g.ExecuteScript("scr_hotbarsyspl_init_slots",playerBar,playerBar,[]);
        for(int p=0;p<players;p++)
            g.ExecuteScript("scr_hotbarsyspl_create_slots_p",playerBar,playerBar,[new RValue((double)p)]);
        g.ExecuteScript("scr_hotbarsyspl_reassign_ids",playerBar,playerBar,[]);
        for(int p=0;p<players;p++) UpdateHeld(g,inv,p);
        refreshStats=true;
        JoinLog($"loot inventory expanded {count} -> {next} for {players} players");
        return true;
    }

    private void SharePicks(IRNSReloaded g,CInstance* roller,CInstance* other) {
        int players=g.utils.GetNumPlayers();
        if(players is <2 or >PartyLayout.MaxSlots || displayedPage!=null || runInventory==null ||
           ((steamClient || steamHost && coopLobby.RemoteClients.Count>0) && !coopLobby.IsReady) ||
           ReadOfferRow(g,runInventory,ChestRow) is not {} offers) return;
        var votes=g.FindValue(roller,"rolledSlot");
        var claims=g.FindValue(roller,"lootFinished");
        if(Cell(votes,players-1)==null || Cell(claims,players-1)==null) return;
        int eligible=coopChestRerolled?alternateChestVoters:(1<<players)-1;
        int[] picks=new int[players];
        for(int p=0;p<players;p++) {
            picks[p]=(int)votes->Get(p)->ToLong(-1);
            if(claims->Get(p)->ToBool()) eligible &= ~(1<<p);
        }
        int limit=rerollLootSlot>=0?rerollLootSlot:Math.Min(LootRerollOffers.MaxItems,offers.Length);
        int extras=EndlessRules.SharedClaims(picks,eligible,Math.Min(limit,offers.Length));
        for(int p=0;p<players;p++) {
            if((extras & (1<<p))==0) continue;
            long item=offers[picks[p]];
            if(item<0 || ReadOfferRow(g,runInventory,PartyLayout.Current.Loot(p),allowEmpty:true) is not {} before || !settings.UnlimitedLoot && before.Length>=6) continue;
            g.ExecuteScript("scr_itemsys_create_item",runInventory,runInventory,
                [new RValue((double)item),new RValue(0.0),new RValue((double)PartyLayout.Current.Loot(p))]);
            if(ReadOfferRow(g,runInventory,PartyLayout.Current.Loot(p)) is not {} after ||
                after.Count(id=>id==item)<=before.Count(id=>id==item)) continue;
            // Remove each verified shared claim before native dice resolution.
            g.ExecuteScript("scr_itemlootroll_set_slot",roller,other,[new RValue((double)p),new RValue(-10.0)]);
            *votes->Get(p)=new RValue(-10.0);
            *claims->Get(p)=new RValue(true);
            if(!coopChestRerolled) originalChestClaims|=1<<p;
            UpdateHeld(g,runInventory,p);
            refreshStats=true;
            if(historyNotch>=0) {
                history.Award(historyNotch,item);
                if(RemoteRabbits(g,runInventory).TryGetValue(p,out var id)) history.Participate(historyNotch,id);
            }
            JoinLog($"shared chest grant player={p} slot={picks[p]} item={item}");
        }
    }
}
