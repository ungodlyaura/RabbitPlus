using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
using System.Runtime.InteropServices;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private string modDirectory="";
    private DiscordTransport? discord;
    private long nextPresence;
    [DllImport("steam_api64.dll",EntryPoint="SteamAPI_ISteamMatchmaking_GetLobbyOwner",CallingConvention=CallingConvention.Cdecl)]
    private static extern ulong LobbyOwner(nint api,ulong lobby);
    private string PresenceClass(IRNSReloaded g,int player) {
        var row=ReadOfferRow(g,runInventory,PartyLayout.Current.Weapon(player));
        if(row is not {Length:>0} || row[0] is <0 or >int.MaxValue) return "";
        var key=Cell(Cell(Cell(g.FindGlobalValue("itemData"),(int)row[0]),0),0);
        if(key==null || key->Type!=RValueType.String) return "";
        var id=g.GetString(key).Split('_');
        if(id.Length<3 || id[0]!="mv" || id[1].Length==0) return "";
        return id[1] switch {
            "gunner"=>"Grenadier","hammer"=>"Hammermaid","hblade"=>"Heavyblade",
            "spsword"=>"Spellsword","pyro"=>"Pyromancer", "none" or "unknown"=>"",
            var name=>char.ToUpperInvariant(name[0])+name[1..]
        };
    }
    private void UpdateDiscord(IRNSReloaded g) {
        long now=Environment.TickCount64;
        if(!settings.DiscordEnabled || now<nextPresence) return;
        nextPresence=now+3000;
        try {
            int count=g.utils.GetNumPlayers();
            int p=count>0 && (!steamClient || coopLobby.IsReady)?LocalShopPlayer(g,runInventory):-1;
            var parts=new List<string>();
            if(PartyLayout.Current.Contains(p) && p<count) {
                if(settings.DiscordClass && PresenceClass(g,p) is {Length:>0} name) parts.Add(name);
                long level=PlayerField(g,"playerLv",p), hp=PlayerField(g,"playerHp",p);
                if(settings.DiscordLevel && level>=0) parts.Add($"Lv {level}");
                if(settings.DiscordHealth && hp>=0) parts.Add($"{hp} HP");
            }
            int room=CurrentShop(g);
            string state=room<=0?"Main menu":room==1?"Starting lobby":"In a run";
            if(settings.DiscordStage && room>1) {
                string area=storeRoom?"Shop":lootRoom?"Chest":battleRoom?"Battle":"Exploring";
                state=$"Stage {Number(g,"hallwayCurrent")+1} · Room {room} · {area}"+(loop>0?$" · Loop {loop}":"");
            }
            ulong owner=0;
            if(settings.DiscordJoin && steamHost && room>0 && checkedLobby!=0 && now<=checkCapacity+1000 &&
               (room==1 || joinable) && count<LobbyLimit && Matchmaking() is var api && api!=0)
                owner=LobbyOwner(api,checkedLobby);
            var status=DiscordTransport.Activity(parts.Count==0?"Rabbit+":string.Join(" · ",parts),
                state,settings.DiscordGithub,checkedLobby,owner,count,LobbyLimit);
            (discord??=new DiscordTransport(JoinLog,modDirectory)).Publish(status);
        } catch(Exception ex) { nextPresence=now+30000; StatWarning("Discord presence",ex); }
    }
}
