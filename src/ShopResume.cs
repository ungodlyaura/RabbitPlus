using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    // Numeric slots can change when Steam guests leave. Only use them for the
    // live native inventory. Checkpoints and reconnects use the stable owner.
    private readonly Dictionary<RabbitId,SavedShelf> shelfBook=[];
    private readonly Dictionary<RabbitId,SavedFreeze> iceBook=[];
    private readonly Dictionary<int,RabbitId> shelfOwners=[];
    private readonly Dictionary<int,JoinFrame> queuedShelves=[];
    private int shelfNotch=-1, shelfCount=-1, shelfLocal=-1;
    private ShopStock? startingShelf;
    private bool soloRestored, applyShelf, shelfDirty;
    private int populatedNotch=-1;
    private long nextShelfPoll,levelSaveAfter;
    private static FrozenUpgrade Thaw(SavedFreeze x)=>new(x.Slot,x.Item,x.Price,x.Bin,x.Index,x.Carry);
    private void ResetShelfRoom() {
        personalStock.Clear(); personalFrozen.Clear(); shelfOwners.Clear();
        startingShelf=null; shelfCount=shelfLocal=-1;
        soloRestored=applyShelf=shelfDirty=false;
        nextShelfPoll=levelSaveAfter=0;
    }
    private void ShelfRoom(int notch) {
        if(shelfNotch==notch) return;
        ResetShelfRoom();
        shelfNotch=notch;
        shelfBook.Clear();
        foreach(var id in iceBook.Keys.ToArray())
            if(!iceBook[id].Carry) iceBook.Remove(id);
    }
    private static SavedShelf PackShelf(RabbitId id,ShopStock stock) {
        double?[] fields=new double?[63];
        ulong flags=0;
        for(int i=0;i<63;i++) {
            var v=stock.Fields[i/9][i%9];
            if(v.Type==RValueType.Undefined) continue;
            if(v.Type==RValueType.Bool) flags|=1UL<<i;
            fields[i]=v.ToDouble();
        }
        return new(id,stock.Items.ToArray(),fields,flags);
    }
    private static ShopStock UnpackShelf(SavedShelf saved) {
        var fields=Enumerable.Range(0,7).Select(_=>new RValue[9]).ToArray();
        for(int i=0;i<63;i++)
            fields[i/9][i%9]=saved.Fields[i] is double value
                ? (saved.Flags&(1UL<<i))!=0?new RValue(value!=0):new RValue(value)
                : new RValue {Type=RValueType.Undefined};
        return new(saved.Items.ToArray(),fields);
    }
    private static bool FitsShelf(IRNSReloaded g,SavedShelf shelf) {
        var items=g.FindGlobalValue("itemData");
        if(items==null || items->Type!=RValueType.Array || !shelf.Valid()) return false;
        int count=items->ArrayLength();
        return shelf.Items.All(v=>v<count);
    }
    private ShopStock RestoreShelf(IRNSReloaded g,RabbitId id,int player,ShopStock initial,out FrozenUpgrade? ice) {
        ice=null;
        bool restored=shelfBook.TryGetValue(id,out var saved) && FitsShelf(g,saved);
        var stock=restored?UnpackShelf(saved!):UnpackShelf(PackShelf(id,initial));
        // Each personal shelf belongs to one stable owner. The owner's
        // native buyer bit can move when a guest rejoins in another slot.
        for(int slot=FirstFreezable;slot<FirstUpgrade;slot++) {
            bool sold=restored && stock.Fields[3][slot].ToLong(0)!=0;
            stock.Fields[3][slot]=new RValue(sold?(double)(1L<<player):0.0);
        }
        if(iceBook.TryGetValue(id,out var frozen) && settings.Freeze) {
            if(frozen.Slot is >=FirstFreezable and <FirstUpgrade &&
               PotionSold(frozen.Slot,stock.Fields[3][frozen.Slot].ToLong(0),player)) return stock;
            var items=g.FindGlobalValue("itemData");
            if(items!=null && items->Type==RValueType.Array && frozen.Item<items->ArrayLength()) {
                ice=Thaw(frozen);
                if(!restored) ice=ice with {Carry=false};
                int slot=ice.Slot;
                stock.Items[slot]=ice.Item;
                stock.Fields[0][slot]=new RValue(ice.Price);
                stock.Fields[4][slot]=new RValue(slot>=FirstUpgrade);
                if(ice.UpgradeBin!=long.MinValue) stock.Fields[5][slot]=new RValue(ice.UpgradeBin);
                if(ice.UpgradeIndex!=long.MinValue) stock.Fields[6][slot]=new RValue(ice.UpgradeIndex);
            }
        }
        return stock;
    }
    private void RecordShelf(RabbitId id,ShopStock stock,FrozenUpgrade? ice) {
        shelfBook[id]=PackShelf(id,stock);
        if(ice==null) iceBook.Remove(id);
        else iceBook[id]=new(id,ice.Slot,ice.Item,ice.Price,ice.UpgradeBin,ice.UpgradeIndex,ice.Carry);
        shelfDirty=true;
    }
    private void RememberShelf(int player) {
        if(!coopLobby.IsHost || !shelfOwners.TryGetValue(player,out var id) ||
           !personalStock.TryGetValue(player,out var stock)) return;
        RecordShelf(id,stock,personalFrozen.GetValueOrDefault(player));
        JoinLog($"shop changed scene={shelfNotch} p={player} ice={personalFrozen.GetValueOrDefault(player)?.Item} offers={string.Join(',',stock.Items)}");
    }
    private void ShowShelf(IRNSReloaded g,CInstance* inv,ShopStock stock) {
        ApplyPersonalStock(g,inv,stock);
        currentOffers=stock.Items;
        if(shopOpen) RefreshStoreDisplay(g,inv);
    }
    private void BeginSoloShelf(IRNSReloaded g,CInstance* inv) {
        ShelfRoom(CurrentShop(g));
        if(soloRestored || !storeRoom || CapturePersonalStock(g,inv) is not {} initial || initial.Items.All(x=>x<0)) return;
        startingShelf??=initial;
        var id=new RabbitId(0,0);
        var stock=RestoreShelf(g,id,0,initial,out frozenUpgrade);
        soloRestored=true;
        if(shelfBook.ContainsKey(id) || frozenUpgrade!=null) ShowShelf(g,inv,stock);
        RecordShelf(id,stock,frozenUpgrade);
    }
    private void SaveSoloShelf(IRNSReloaded g,CInstance* inv) {
        if(!storeRoom || clientController || g.utils.GetNumPlayers()!=1 || CapturePersonalStock(g,inv) is not {} stock) return;
        ShelfRoom(CurrentShop(g));
        RecordShelf(new(0,0),stock,frozenUpgrade);
    }
    private void SaveShopProgress(IRNSReloaded g,CInstance* inv) {
        if(!shelfDirty || clientController || !settings.Continue || testVictory || protectCheckpoint ||
            checkpoint is not {} save || save.Route.Total!=shelfNotch || save.Route.Seed!=(g.FindGlobalValue("mapSeed")==null ? 0 : g.FindGlobalValue("mapSeed")->ToDouble()) ||
            save.Route.Rooms[save.Route.Position].Type!=6 || RemovalMask(g)!=0 || pendingGuests.Count!=0) return;
        var players=save.Players.ToList();
        if(hostController && g.utils.GetNumPlayers()>1 && !coopLobby.IsReady) return;
        foreach(var (p,id) in PartyIds(g,inv)) {
            if(id.Steam!=0 && joinHooks && !known.Contains(id)) return;
            if(Snapshot(g,inv,p) is not {Character:>=0} stock || stock.Rows[1].Length!=4) return;
            stock=CaptureTrinket(g,p,stock);
            if(id.Steam!=0) history.Save(id,stock);
            int index=players.FindIndex(x=>x.Id==id);
            if(index>=0) players[index]=players[index] with {Stock=stock};
            else if(players.Count<PartyLayout.Current.Slots) players.Add(new(id,stock,RememberPalette(g,p,id)));
            JoinLog($"shop checkpoint player={p} remote={id.Steam!=0} level={stock.Level} gold={stock.Gold} loot={stock.Rows[2].Length} potions={stock.Rows[3].Length}");
        }
        var next=save with {Players=players.ToArray(),History=history.Export(palettes),
            Shelves=shelfBook.Values.ToArray(),Frozen=iceBook.Values.ToArray()};
        next.Save(CheckpointPath);
        checkpoint=next;
        shelfDirty=false;
        JoinLog($"saved shop scene={shelfNotch} shelves={shelfBook.Count} frozen={iceBook.Count}");
    }
    private void ShelfStep(IRNSReloaded g,CInstance* inv) {
        long now=Environment.TickCount64;
        if(now<nextShelfPoll) return;
        nextShelfPoll=now+200;
        if(RemovalMask(g)!=0 || !shopOpen && populatedNotch!=CurrentShop(g) && !clientController) return;
        if(coopLobby.IsReady && g.utils.GetNumPlayers()>1) {
            soloRestored=false;
            BeginPersonalShop(g,inv);
        }
        else if(!clientController && g.utils.GetNumPlayers()==1 && (shopOpen || stockSelf==inv && currentOffers.Length>=9))
        {
            shelfCount=-1;
            BeginSoloShelf(g,inv);
        }
        if(!clientController && shelfDirty && now>=levelSaveAfter) SaveShopProgress(g,inv);
    }
    private void BeginPersonalShop(IRNSReloaded g,CInstance* inv) {
        if(!coopLobby.IsReady || !storeRoom || inv==null || g.utils.GetNumPlayers()<2) return;
        int notch=CurrentShop(g);
        ShelfRoom(notch);
        int count=g.utils.GetNumPlayers();
        int local=LocalShopPlayer(g,inv);
        if(startingShelf==null) {
            var row=CapturePersonalStock(g,inv);
            if(row==null || row.Items.All(x=>x<0)) return;
            startingShelf=row;
        }
        var owners=coopLobby.IsHost?PartyIds(g,inv):null;
        bool ownerChanged=owners!=null && (owners.Count!=shelfOwners.Count ||
            owners.Any(pair=>!shelfOwners.TryGetValue(pair.Key,out var old) || old!=pair.Value));
        if(shelfCount!=count || shelfLocal!=local || ownerChanged) {
            shelfCount=count; shelfLocal=local;
            if(owners!=null) {
                shelfOwners.Clear();
                foreach(var (p,id) in owners) {
                    var stock=RestoreShelf(g,id,p,startingShelf,out var ice);
                    shelfOwners[p]=id;
                    personalStock[p]=stock;
                    if(ice==null) personalFrozen.Remove(p); else personalFrozen[p]=ice;
                    RecordShelf(id,stock,ice);
                    PublishPersonalStock(notch,p,stock);
                    JoinLog($"shop sync scene={notch} p={p} ice={ice?.Item} offers={string.Join(',',stock.Items)}");
                }
                frozenUpgrade=null;
                PublishFrozenUpgrade(g);
            }
            applyShelf=true;
        }
        if(!coopLobby.IsHost) foreach(var (p,f) in queuedShelves.ToArray()) {
            if(f.Notch>notch || p>=count) continue;
            queuedShelves.Remove(p);
            if(f.Notch!=notch || !FitsShelf(g,f.Shelf!)) continue;
            personalStock[p]=UnpackShelf(f.Shelf!);
            if(p==local) applyShelf=true;
            JoinLog($"shop received scene={notch} p={p} offers={string.Join(',',f.Shelf!.Items)}");
        }
        if(applyShelf && personalStock.TryGetValue(local,out var mine)) {
            applyShelf=false;
            ShowShelf(g,inv,mine);
        }
    }
    private void PublishPersonalStock(int notch,int player,ShopStock stock) =>
        coopLobby.SendJoin(new("shelf",notch,++nextCoopReceipt,player,Shelf:PackShelf(default,stock)));
    private void ReceiveShelf(IRNSReloaded g,JoinFrame f) {
        if(f.Notch<CurrentShop(g) || coopLobby.IsHost) return;
        queuedShelves[f.Player]=f;
        nextShelfPoll=0;
    }
}
