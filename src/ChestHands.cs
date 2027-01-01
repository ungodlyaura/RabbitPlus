using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly StockDelivery handDelivery=new();
    private readonly Dictionary<int,JoinFrame> pendingHands=[];
    private int handRoom=-1,sentHands;
    private JoinFrame? admissionHand;
    private long checkHandAt;

    // Native spawn setup can finish after the first inventory acknowledgement.
    // Recheck just the local hand, never replay HP, currency or potion state.
    private void VerifyAdmissionHand(IRNSReloaded g,CInstance* inv,long now) {
        if(admissionHand is not {} f || now<checkHandAt) return;
        int p=f.Player,room=CurrentShop(g);
        if(room!=f.Notch || !lootRoom || f.Items==null || appliedStock.GetValueOrDefault(p)!=f.Ticket) {
            admissionHand=null; return;
        }
        if(!lootClosed || nativeChestOpen || displayedPage!=null || pendingChestReroll ||
           incoming.ContainsKey(p) || RemovalMask(g)!=0) return;
        if(!RosterRules.Matches(f.Owners,NativeOwners(g),p) || LocalShopPlayer(g,inv)!=p ||
           Snapshot(g,inv,p) is not {} before || before.Character!=f.Character) {
            admissionHand=null; return;
        }
        var missing=RosterRules.MissingCopies(f.Items,before.Rows[2]);
        admissionHand=null;
        JoinLog($"admission hand check p={p} wanted=[{string.Join(',',f.Items)}] held=[{string.Join(',',before.Rows[2])}] missing={missing.Length}");
        if(missing.Length>0 && f.Ranks is {Length:4} && !pendingHands.ContainsKey(p)) {
            // Reuse the duplicate-aware, item-validated chest repair path.
            pendingHands[p]=f with {Kind="chestHand",Ranks=[f.Ranks[2]]};
        } else if(missing.Length==0) {
            g.ExecuteScript("scr_itemsys_setpos_hand",inv,inv,[(double)p]);
            g.ExecuteScript("scr_itemsys_update_uipos",inv,inv,[]);
        }
    }

    // Native awards and extra copies follow different paths. Compare final
    // hands only once both sides have closed the chest, including any reroll.
    private void SyncChestHands(IRNSReloaded g,CInstance* inv,long now) {
        int room=CurrentShop(g);
        if(handRoom!=room) {
            handRoom=room; sentHands=0; handDelivery.Clear();
            foreach(var pair in pendingHands.ToArray())
                if(pair.Value.Notch<room) pendingHands.Remove(pair.Key);
        }
        if(!lootRoom || !lootClosed || nativeChestOpen || displayedPage!=null || pendingChestReroll || shopOpen) return;
        int players=g.utils.GetNumPlayers();
        if(players is <2 or >PartyLayout.MaxSlots) return;
        if(coopLobby.IsHost) {
            foreach(var (peer,packet) in handDelivery.Due(now))
                if(coopLobby.RemoteClients.ContainsKey(peer)) coopLobby.SendJoin(packet,peer);
            if(sentHands==(1<<players)-1 || NativeOwners(g) is not {} owners) return;
            for(int p=0;p<players;p++) {
                if((sentHands&(1<<p))!=0 || Snapshot(g,inv,p) is not {Character:>=0,Ranks:not null} snap) continue;
                if(snap.Rows[2].Length==0) continue;
                var packet=new JoinFrame("chestHand",room,++serial,p,snap.Rows[2],Character:snap.Character,
                    Owners:owners,Ranks:[snap.Ranks[2]]);
                foreach(var peer in coopLobby.RemoteClients.Keys) handDelivery.Track(peer,packet,now);
                coopLobby.SendJoin(packet);
                sentHands|=1<<p;
                JoinLog($"chest hand scene={room} p={p} count={snap.Rows[2].Length} ticket={serial}");
            }
            return;
        }
        if(pendingHands.Count==0 || NativeOwners(g) is not {} local) return;
        var data=g.FindGlobalValue("itemData");
        if(data==null || data->Type!=RValueType.Array) return;
        foreach(var (p,f) in pendingHands.ToArray()) {
            if(f.Notch!=room || !RosterRules.Matches(f.Owners,local,p) ||
                Snapshot(g,inv,p) is not {} before || before.Character!=f.Character) continue;
            var missing=RosterRules.MissingCopies(f.Items!,before.Rows[2]);
            if(missing.Length>0) {
                bool valid=true;
                foreach(int i in missing) if(!IsTreasureItem(g,data,f.Items![i])) valid=false;
                if(!valid || !GrowLoot(g,inv,before.Rows[2].Length+missing.Length)) continue;
                foreach(int i in missing)
                    g.ExecuteScript("scr_itemsys_create_item",inv,inv,[(double)f.Items![i],(double)f.Ranks![0][i],(double)PartyLayout.Current.Loot(p)]);
                UpdateHeld(g,inv,p);
                refreshStats=true;
                kitCache.Remove(p); partyPreviews.Clear(); nextKitPoll=0;
                if(Snapshot(g,inv,p) is not {} after || MissingItems(f.Items!,after.Rows[2]).Any()) continue;
            }
            pendingHands.Remove(p);
            coopLobby.SendJoin(new("applied",room,f.Ticket,p));
            JoinLog($"chest verified scene={room} p={p} repaired=[{string.Join(',',missing.Select(i=>f.Items![i]))}] ticket={f.Ticket}");
        }
    }
}
