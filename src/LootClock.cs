using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private long lootDeadline,lootTicket,lootLabelUntil;
    private int lootClockRoom=-1,lootClockRoller=-1,lootSeconds=-1;
    private bool lootClockSecond;
    private readonly Dictionary<(int Room,int Page,int Player),int> forcedPicks=[];
    private void ResetLootClock() {
        lootDeadline=lootLabelUntil=0;
        forcedPicks.Clear();
    }
    private void TimedLoot(IRNSReloaded g,CInstance* roller) {
        if(Number(g,"uiState")!=1)return;
        if(settings.PickSeconds<0 || runInventory==null || pendingChestReroll ||
           (!nativeChestOpen && displayedPage==null) ||
           FieldInt(g,roller,"active")!=1 || FieldInt(g,roller,"step")!=0) {
            lootDeadline=0;return;
        }
        var page=displayedPage;
        bool second=coopChestRerolled || soloOffers?.Spent==true;
        int room=CurrentShop(g),round=second?2:1;
        long ticket=page?.Ticket??0,now=Environment.TickCount64;
        if(lootDeadline==0 || room!=lootClockRoom || ticket!=lootTicket || second!=lootClockSecond || roller->ID!=lootClockRoller) {
            lootClockRoom=room;lootTicket=ticket;lootClockSecond=second;lootClockRoller=roller->ID;
            lootDeadline=now+settings.PickSeconds*1000L;
        }
        lootSeconds=(int)Math.Max(0,(lootDeadline-now+999)/1000);
        lootLabelUntil=now+140;
        if(page?.Items is {Length:>0} options) {
            if(now>=lootDeadline && now>=nextPick)PickPage(g,page.Player,Random.Shared.Next(options.Length));
            return;
        }
        bool guest=steamClient || clientController;
        if(guest?forcedPicks.Count==0:now<lootDeadline)return;
        int players=g.utils.GetNumPlayers();
        if(players<1 || players>PartyLayout.Current.Slots)return;
        var votes=g.FindValue(roller,"rolledSlot");
        var finished=g.FindValue(roller,"lootFinished");
        if(Cell(votes,players-1)==null || Cell(finished,players-1)==null)return;
        var offers=ReadOfferRow(g,runInventory,ChestRow);
        if(offers==null)return;
        var candidates=Enumerable.Range(0,Math.Min(offers.Length,LootRerollOffers.MaxItems))
            .Where(i=>offers[i]>=0 && (rerollLootSlot<0 || i<rerollLootSlot)).ToArray();
        if(candidates.Length==0)return;
        var used=new HashSet<int>();
        for(int p=0;p<players;p++)used.Add((int)votes->Get(p)->ToLong(-1));
        bool changed=false;
        for(int p=0;p<players;p++) {
            if(finished->Get(p)->ToBool() || votes->Get(p)->ToLong(-1)!=-1 ||
                coopChestRerolled && (alternateChestVoters&(1<<p))==0)continue;
            int pick;
            if(guest) {
                if(!forcedPicks.Remove((room,round,p),out pick) || !candidates.Contains(pick))continue;
            } else {
                var free=settings.SharedLoot?candidates:candidates.Where(i=>!used.Contains(i)).ToArray();
                if(free.Length==0)free=candidates;
                pick=free[Random.Shared.Next(free.Length)];
                used.Add(pick);
            }
            g.ExecuteScript("scr_itemlootroll_set_slot",roller,roller,[(double)p,(double)pick]);
            if(votes->Get(p)->ToLong(-1)!=pick)continue;
            changed=true;
            if(coopLobby.IsHost)coopLobby.SendShopMessage(new(CoopShopAction.TimedPick,room,p,pick,round));
            JoinLog($"loot timeout room={room} round={round} player={p} slot={pick}");
        }
        // Native status 22 replicates the roller. The direct message also
        // reaches the owning client, which normally ignores its own echo.
        if(changed && !guest && hostController && players>1)
            g.ExecuteScript("scr_lobbyhost_call_all",roller,roller,[new RValue(22L),new RValue(),new RValue(),new RValue()]);
    }
}
