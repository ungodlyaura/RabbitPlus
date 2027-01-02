using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private const string ListingKey="rabbitplus_status";
    [DllImport("steam_api64.dll",EntryPoint="SteamAPI_ISteamMatchmaking_SetLobbyData",CallingConvention=CallingConvention.Cdecl)]
    [return:MarshalAs(UnmanagedType.I1)]
    private static extern bool PublishListing(nint api,ulong lobby,string key,string value);
    [DllImport("steam_api64.dll",EntryPoint="SteamAPI_ISteamMatchmaking_GetLobbyData",CallingConvention=CallingConvention.Cdecl)]
    private static extern nint ListingData(nint api,ulong lobby,string key);
    [DllImport("steam_api64.dll",EntryPoint="SteamAPI_ISteamMatchmaking_GetLobbyByIndex",CallingConvention=CallingConvention.Cdecl)]
    private static extern ulong ListedLobby(nint api,int index);

    private IHook<ScriptDelegate>? listingHook,descriptionHook;
    private string? listingPrefix;
    private LobbyListing? lastPublished;
    private long nextListing;
    private ulong listingLobby,historyAccount;
    private Guid listingSession;
    private readonly List<string> playedSessions=[];
    private int listingLogs;
    private RoutineDelegate? activeLobbyId;

    private void InitListings(IRNSReloaded g) {
        if(!g.addScriptHook("scr_lobbylist_add_entry_steam",ReadListing,out listingHook) ||
           !g.addScriptHook("scr_lobbylist_edit_description",DescribeLobby,out descriptionHook))
            JoinLog("Steam lobby description hooks unavailable");
    }

    private static LobbyListing? ReadStatus(nint api,ulong lobby) =>
        api==0 || lobby==0?null:LobbyListing.Parse(Marshal.PtrToStringUTF8(ListingData(api,lobby,ListingKey)));

    // Remember actual participation locally across crashes. Spectating alone
    // never marks a run as played. The host still authorizes every reconnect.
    private bool Played(ulong lobby,Guid session,bool remember) {
        ulong account=SteamCoopLobby.Account();
        if(account==0) return false;
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "RabbitPlus",$"Played-{account}.txt");
        string key=$"{lobby}/{session:N}";
        if(historyAccount!=account) {
            playedSessions.Clear();
            historyAccount=account;
            if(File.Exists(path)) playedSessions.AddRange(File.ReadLines(path).Take(32));
        }
        if(playedSessions.Contains(key)) return true;
        if(!remember) return false;
        playedSessions.Insert(0,key);
        if(playedSessions.Count>32) playedSessions.RemoveAt(32);
        File.WriteAllLines(path,playedSessions);
        return true;
    }

    private void UpdateListing(IRNSReloaded g,CInstance* s,bool host) {
        long now=Environment.TickCount64;
        if(now<nextListing || Number(g,"steamMode")<=0) return;
        nextListing=now+1500;
        try {
            var api=Matchmaking();
            if(api==0) return;
            if(host) {
                if(checkedLobby==0) return;
                bool running=inRun && CurrentShop(g)>1 || loop>0 || loopPending || voting;
                if(listingLobby!=checkedLobby || listingSession==Guid.Empty || lastPublished is {Running:true} && !running) {
                    listingLobby=checkedLobby;
                    listingSession=Guid.NewGuid();
                }
                var status=new LobbyListing(CombatBuild,g.utils.GetNumPlayers(),LobbyLimit,running,
                    joinHooks && settings.Join,joinHooks && settings.Reconnect,Math.Max(0,loop),listingSession);
                if(status==lastPublished) return;
                if(PublishListing(api,checkedLobby,ListingKey,status.Encode())) {
                    lastPublished=status;
                    JoinLog($"Steam listing {status.Label(false)}");
                } else JoinLog("Steam listing update declined");
                return;
            }
            if(!inRun || !coopLobby.IsReady || LocalShopPlayer(g,s)<0) return;
            var module=GetModuleHandleW("Steamworks_x64.dll");
            if(module==0) return;
            activeLobbyId??=Marshal.GetDelegateForFunctionPointer<RoutineDelegate>(NativeLibrary.GetExport(module,
                "?steam_lobby_get_lobby_id@@YAXAEAURValue@@PEAVCInstance@@1HPEAU1@@Z"));
            RValue id=new();
            activeLobbyId(&id,s,s,0,null);
            ulong lobby=SteamCoopLobby.GetSteamId(g,&id);
            if(ReadStatus(api,lobby) is {Running:true} run) Played(lobby,run.Session,true);
        } catch(Exception e) { StatWarning("Steam listing",e); nextListing=now+15000; }
    }

    private RValue* ReadListing(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        var prior=listingPrefix;
        listingPrefix=null;
        try {
            if(n==1 && a[0]!=null && a[0]->ToLong(-1) is >=0 and <10000 and var index) {
                var api=Matchmaking();
                if(api!=0) {
                    ulong id=ListedLobby(api,(int)index);
                    if(ReadStatus(api,id) is {} status)
                        listingPrefix=status.Label(status.Running && Played(id,status.Session,false));
                }
            }
        } catch(Exception e) { StatWarning("reading Steam listing",e); }
        try { return listingHook!.OriginalFunction(s,o,r,n,a); }
        finally { listingPrefix=prior; }
    }

    // Prefix only the browser's display copy before its native line wrapping.
    // Keep the host's saved description, filter data and join target intact.
    private RValue* DescribeLobby(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if(listingPrefix==null || n!=3 || a[0]->Type!=RValueType.String || gameRef?.TryGetTarget(out var g)!=true)
            return descriptionHook!.OriginalFunction(s,o,r,n,a);
        string original=g!.GetString(a[0]);
        var description=new RValue(listingPrefix+(original.Length==0?"":"#"+original));
        RValue** copy=stackalloc RValue*[3]{&description,a[1],a[2]};
        if(listingLogs++<8) JoinLog($"Steam browser {listingPrefix}");
        return descriptionHook!.OriginalFunction(s,o,r,n,copy);
    }
}
