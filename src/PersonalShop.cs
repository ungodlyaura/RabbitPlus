using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private static readonly string[] ShopFields = [
        "storeSlotCost", "storeSlotHeal", "storeSlotOPC", "storeSlotOPCBin",
        "storeSlotUpgrade", "storeSlotUpgradeBin", "storeSlotUpgradeInd"
    ];

    private sealed record ShopStock(long[] Items, RValue[][] Fields);
    private readonly Dictionary<int, ShopStock> personalStock = new();
    private readonly Dictionary<int, FrozenUpgrade> personalFrozen = new();
    private ShopStock? CapturePersonalStock(IRNSReloaded game, CInstance* inventory, long[]? knownItems = null) {
        if (inventory == null) return null;
        var items = ReadShopOffers(game, inventory);
        if (items == null) {
            var fallback = knownItems ?? currentOffers;
            var slots = game.FindValue(inventory, "slots");
            var row = slots == null ? null : slots->Get(StoreRow);
            if (fallback.Length == 0 || row == null || row->Type != RValueType.Array) return null;
            items = fallback.ToArray();
            for (var i = 0; i < Math.Min(items.Length, row->ArrayLength()); i++) {
                var tile = row->Get(i);
                var square = tile == null ? null : tile->Get(1);
                if (square == null || square->ToLong(-1) < 0) items[i] = -1;
            }
        }
        if (items == null || items.Length < 1) return null;
        var visibleCount = Math.Min(items.Length, 9);
        Array.Resize(ref items, 9);
        for (var i = visibleCount; i < items.Length; i++) items[i] = -1;
        var fields = new RValue[ShopFields.Length][];
        for (var field = 0; field < ShopFields.Length; field++) {
            var array = game.FindValue(inventory, ShopFields[field]);
            if (field == 0 && (array == null || array->Type != RValueType.Array)) return null;
            fields[field] = new RValue[items.Length];
            for (var slot = 0; slot < items.Length; slot++) {
                var value = array != null && array->Type == RValueType.Array && slot < array->ArrayLength()
                    ? array->Get(slot) : null;
                fields[field][slot] = value != null && value->Type is
                    (RValueType.Real or RValueType.Bool or RValueType.Int32 or RValueType.Int64)
                    ? *value : new RValue {Type=RValueType.Undefined};
            }
        }
        return new ShopStock(items, fields);
    }

    private static void ApplyPersonalStock(IRNSReloaded game, CInstance* inventory, ShopStock stock) {
        // Repeated shelf packets and price-only updates must retain native square IDs.
        bool replace=ReadShopOffers(game,inventory) is not {} visible || !visible.SequenceEqual(stock.Items);
        if(replace) {
            for (var slot = 0; slot < stock.Items.Length; slot++)
                game.ExecuteScript("scr_itemsys_delete_square_rowslot", inventory, inventory,
                    [new RValue((double)StoreRow), new RValue((double)slot)]);
            // Fill the row first so the game assigns each offer its usual slot.
            var filler = stock.Items.FirstOrDefault(item => item >= 0, -1);
            if (filler >= 0) {
                foreach (var item in stock.Items)
                    game.ExecuteScript("scr_itemsys_create_item", inventory, inventory,
                        [new RValue((double)(item >= 0 ? item : filler)), new RValue(0.0), new RValue((double)StoreRow)]);
                for (var slot = 0; slot < stock.Items.Length; slot++) {
                    if (stock.Items[slot] < 0)
                        game.ExecuteScript("scr_itemsys_delete_square_rowslot", inventory, inventory,
                            [new RValue((double)StoreRow), new RValue((double)slot)]);
                }
            }
        }

        for (var field = 0; field < ShopFields.Length; field++) {
            var array = game.FindValue(inventory, ShopFields[field]);
            if (array == null || array->Type != RValueType.Array) continue;
            for (var slot = 0; slot < Math.Min(array->ArrayLength(), stock.Items.Length); slot++) {
                if (stock.Fields[field][slot].Type != RValueType.Undefined)
                    *array->Get(slot) = stock.Fields[field][slot];
            }
        }
        if(replace) game.ExecuteScript("scr_itemsys_setpos_store", inventory, inventory, []);
    }

    private static bool PotionSold(int slot,long buyers,int player) =>
        slot is >=FirstFreezable and <FirstUpgrade && player is >=0 and <31 &&
        (buyers & (1L<<player))!=0;

    private static void MarkPotionSold(IRNSReloaded g,CInstance* inv,int slot,int player) {
        var bin=Cell(g.FindValue(inv,"storeSlotOPCBin"),slot);
        if(bin!=null) *bin=new RValue((double)(bin->ToLong(0) | (1L<<player)));
    }

    // The native confirm event checks the once-per-customer bit before
    // creating a pickup animation. Rejecting inside pickup leaves that
    // animation running without a valid item.
    private void CheckPotionCaps(IRNSReloaded g,CInstance* inv) {
        int player=LocalShopPlayer(g,inv);
        if(!PartyLayout.Current.Contains(player) || ReadShopOffers(g,inv) is not {} offers) return;
        long[]? held=null;
        for(int slot=FirstFreezable;slot<FirstUpgrade && slot<offers.Length;slot++) {
            long item=offers[slot];
            if(item<0 || PotionSold(slot,ReadUpgradeField(g,inv,"storeSlotOPCBin",slot),player)) continue;
            var key=DebugKey(g,g.FindGlobalValue("itemData"),(int)item);
            int limit=PotionLimit(key);
            if(limit==0) continue;
            held??=ReadOfferRow(g,inv,PartyLayout.Current.Potion(player),allowEmpty:true);
            if(held==null || (key=="pt_fire"?PartyFire(g,inv):held.Count(id=>id==item))<limit) continue;
            MarkPotionSold(g,inv,slot,player);
            JoinLog($"potion unavailable before pickup p={player} item={item} slot={slot} limit={limit}");
        }
    }
    private RValue* BuyUpgrade(IRNSReloaded g,CInstance* inv,CInstance* other,RValue* result,int n,RValue** a) {
        int player=(int)a[0]->ToLong(-1),slot=(int)a[2]->ToLong(-1);
        if(!PartyLayout.Current.Contains(player) || slot<0 || slot>LastUpgrade) {
            if(result!=null) *result=new RValue(-1.0);
            return result;
        }
        // Check after installing the buyer's shelf, before native pickup
        // grants the upgrade and clamps a negative wallet to zero.
        if(slot>=FirstUpgrade) {
            var funds=GetShopGold(g,player);
            long balance=funds==null?-1:funds->ToLong(-1);
            double price=At(g.FindValue(inv,"storeSlotCost"),slot);
            if(!PartyLayout.CanBuyGem(balance,price)) {
                JoinLog($"blocked gem purchase player={player} slot={slot} gold={balance} price={price}");
                if(result!=null) *result=new RValue(-1.0);
                return result;
            }
        }
        bool potion=slot is >=FirstFreezable and <FirstUpgrade;
        var ice=coopLobby.IsReady?personalFrozen.GetValueOrDefault(player):frozenUpgrade;
        if(!potion && ice?.Slot!=slot) return chestPickupHook!.OriginalFunction(inv,other,result,n,a);
        var stockBefore=ReadShopOffers(g,inv);
        long item=stockBefore!=null && slot>=0 && slot<stockBefore.Length?stockBefore[slot]:-1;
        var wallet=GetShopGold(g,player);
        long gold=wallet==null?-1:wallet->ToLong(-1);
        var before=potion?null:ReadOfferRow(g,inv,PartyLayout.Current.Weapon(player));
        var potionsBefore=potion?ReadOfferRow(g,inv,PartyLayout.Current.Potion(player),allowEmpty:true):null;
        var ret=chestPickupHook!.OriginalFunction(inv,other,result,n,a);
        wallet=GetShopGold(g,player);
        var after=potion?null:ReadOfferRow(g,inv,PartyLayout.Current.Weapon(player));
        var potionsAfter=potion?ReadOfferRow(g,inv,PartyLayout.Current.Potion(player),allowEmpty:true):null;
        var stock=ReadShopOffers(g,inv);
        bool paid=gold>=0 && wallet!=null && wallet->ToLong(-1)<gold;
        bool received=item>=0 && potionsBefore!=null && potionsAfter!=null &&
            potionsAfter.Count(x=>x==item)>potionsBefore.Count(x=>x==item);
        bool sold=stockBefore!=null && stock!=null && slot>=0 && slot<stock.Length &&
            slot<stockBefore.Length && stock[slot]!=stockBefore[slot];
        bool purchased=paid || received || sold;
        if(purchased && potion && item>=0) {
            MarkPotionSold(g,inv,slot,player);
        }
        if(ice!=null && ice.Slot==slot &&
           (purchased || before!=null && after!=null && after.Contains(ice.Item) && !before.SequenceEqual(after))) {
            personalFrozen.Remove(player);
            if(!coopLobby.IsReady || player==0) frozenUpgrade=null;
            PublishFrozenUpgrade(g);
            JoinLog($"purchased frozen offer p={player} item={ice.Item} slot={slot}, freeze cleared");
        }
        return ret;
    }

    // Temporarily change only the purchased square. Native purchase handlers
    // hold references into the visible shop while pickup is executing.
    private sealed record PurchaseSquare(RValue Id,RValue Original,int Slot,int Donor,RValue[][] Fields);
    private PurchaseSquare? PrepareRemotePurchase(IRNSReloaded g,CInstance* inv,int slot,ShopStock target) {
        if(slot<0 || slot>=target.Items.Length || target.Items[slot]<0) return null;
        var slots=g.FindValue(inv,"slots");
        var row=Cell(slots,StoreRow);
        var dest=Cell(Cell(row,slot),1);
        if(dest==null) return null;
        var squares=new long[target.Items.Length];
        for(int i=0;i<squares.Length;i++) {
            var v=Cell(Cell(row,i),1);
            squares[i]=v==null?-1:v->ToLong(-1);
        }
        int donor=ShopSquarePlan.Donor(squares,slot);
        if(donor<0) return null;
        var source=Cell(Cell(row,donor),1);
        if(source==null) return null;
        var squareId=*source;
        var map=g.FindGlobalValue("squareMap");
        if(!IsSquareMap(map)) map=g.FindValue(inv,"squareMap");
        if(!IsSquareMap(map)) return null;
        var value=g.ExecuteCodeFunction("ds_map_find_value",[*map,squareId]);
        if(value is not {Type:RValueType.Array} sq || sq.ArrayLength()<2) return null;
        var entry=sq.Get(1);
        if(entry==null || entry->Type is not (RValueType.Real or RValueType.Int32 or RValueType.Int64)) return null;
        var original=*entry;
        var fields=new RValue[ShopFields.Length][];
        for(int i=0;i<ShopFields.Length;i++) {
            fields[i]=new RValue[1];
            var field=Cell(g.FindValue(inv,ShopFields[i]),slot);
            fields[i][0]=field==null?new RValue():*field;
        }
        row=Cell(g.FindValue(inv,"slots"),StoreRow);
        dest=Cell(Cell(row,slot),1);
        source=Cell(Cell(row,donor),1);
        if(dest==null || source==null || source->ToLong(-1)!=squareId.ToLong(-1) ||
           donor!=slot && dest->ToLong(-1)>=0) return null;
        if(donor!=slot) { *dest=squareId; *source=new RValue(-1.0); }
        *entry=new RValue((double)target.Items[slot]);
        for(int i=0;i<ShopFields.Length;i++) {
            var field=Cell(g.FindValue(inv,ShopFields[i]),slot);
            if(field!=null && target.Fields[i][slot].Type!=RValueType.Undefined) *field=target.Fields[i][slot];
        }
        return new(squareId,original,slot,donor,fields);
    }
    private bool RestoreRemotePurchase(IRNSReloaded g,CInstance* inv,PurchaseSquare state) {
        var map=g.FindGlobalValue("squareMap");
        if(!IsSquareMap(map)) map=g.FindValue(inv,"squareMap");
        var square=IsSquareMap(map)?g.ExecuteCodeFunction("ds_map_find_value",[*map,state.Id]):null;
        bool restored=false;
        if(square is {Type:RValueType.Array} sq && sq.ArrayLength()>1 && sq.Get(1)!=null) {
            *sq.Get(1)=state.Original;
            restored=true;
        }
        var row=Cell(g.FindValue(inv,"slots"),StoreRow);
        if(state.Donor!=state.Slot) {
            var destination=Cell(Cell(row,state.Slot),1);
            var source=Cell(Cell(row,state.Donor),1);
            if(destination!=null && source!=null) { *source=state.Id; *destination=new RValue(-1.0); }
            else restored=false;
        }
        for(int i=0;i<ShopFields.Length;i++) {
            var field=Cell(g.FindValue(inv,ShopFields[i]),state.Slot);
            if(field!=null) *field=state.Fields[i][0];
        }
        return restored;
    }

    private RValue* PurchaseFromPersonalStock(IRNSReloaded game, CInstance* self, CInstance* other,
        RValue* result, int argc, RValue** argv) {
        int player=(int)argv[0]->ToLong(-1),slot=(int)argv[2]->ToLong(-1);
        var inventory=self;
        int local=LocalShopPlayer(game,inventory);
        if(!personalStock.TryGetValue(player,out var stock) || slot<0 || slot>=stock.Items.Length) {
            JoinLog($"shop purchase stock unavailable p={player} slot={slot} local={local}");
            return BuyUpgrade(game,self,other,result,argc,argv);
        }
        var localStock=CapturePersonalStock(game,inventory);
        if(localStock==null) return BuyUpgrade(game,self,other,result,argc,argv);
        var wallet=GetShopGold(game,player);
        long gold=wallet==null?-1:wallet->ToLong(-1);
        JoinLog($"shop purchase begin scene={CurrentShop(game)} player={player} local={local} slot={slot} item={stock.Items[slot]} gold={gold}");
        PurchaseSquare? swapped=null;
        bool fallback=false;
        if(player!=local) {
            swapped=PrepareRemotePurchase(game,inventory,slot,stock);
            if(swapped==null) {
                // No square is available to reuse. Keep the native fallback
                // for an entirely depleted local shelf.
                fallback=true;
                JoinLog($"shop purchase fallback scene={CurrentShop(game)} player={player} slot={slot}");
                ApplyPersonalStock(game,inventory,stock);
            }
        }
        try {
            var ret=BuyUpgrade(game,self,other,result,argc,argv);
            if(settings.Capture) CaptureGuests(game,inventory);
            if(CapturePersonalStock(game,inventory,stock.Items) is {} updated) {
                if(player!=local && !fallback) {
                    var merged=new ShopStock(stock.Items.ToArray(),stock.Fields.Select(f=>f.ToArray()).ToArray());
                    merged.Items[slot]=updated.Items[slot];
                    for(int f=0;f<ShopFields.Length;f++) merged.Fields[f][slot]=updated.Fields[f][slot];
                    updated=merged;
                }
                personalStock[player]=updated;
                if(player==local) currentOffers=updated.Items;
                if(coopLobby.IsHost && personalFrozen.TryGetValue(player,out var frozen) &&
                   updated.Items[frozen.Slot]!=frozen.Item) {
                    personalFrozen.Remove(player);
                    PublishFrozenUpgrade(game);
                }
                if(coopLobby.IsHost) RememberShelf(player);
            } else if(coopLobby.IsHost) {
                shelfDirty=true;
                JoinLog($"shop purchase shelf capture unavailable p={player}");
            }
            wallet=GetShopGold(game,player);
            var after=Snapshot(game,inventory,player);
            JoinLog($"shop purchase end scene={CurrentShop(game)} player={player} slot={slot} gold={(wallet==null?-1:wallet->ToLong(-1))} level={after?.Level} loot={after?.Rows[2].Length}");
            return ret;
        } finally {
            if(swapped!=null && !RestoreRemotePurchase(game,inventory,swapped)) {
                personalStock[local]=localStock;
                applyShelf=true;
                nextShelfPoll=0;
                JoinLog($"shop purchase square missing, queued local shelf restore slot={slot}");
            }
            if(fallback) {
                personalStock[local]=localStock;
                applyShelf=true;
                nextShelfPoll=0;
            }
        }
    }
}
