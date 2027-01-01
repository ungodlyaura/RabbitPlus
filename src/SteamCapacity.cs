using System.Runtime.InteropServices;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    [DllImport("steam_api64.dll", EntryPoint="SteamAPI_SteamMatchmaking_v009", CallingConvention=CallingConvention.Cdecl)]
    private static extern nint Matchmaking();
    [DllImport("steam_api64.dll", EntryPoint="SteamAPI_ISteamMatchmaking_GetLobbyMemberLimit", CallingConvention=CallingConvention.Cdecl)]
    private static extern int MemberLimit(nint api,ulong lobby);
    [DllImport("steam_api64.dll", EntryPoint="SteamAPI_ISteamMatchmaking_SetLobbyMemberLimit", CallingConvention=CallingConvention.Cdecl)]
    [return:MarshalAs(UnmanagedType.I1)]
    private static extern bool SetMemberLimit(nint api,ulong lobby,int limit);
    private long checkCapacity;
    private ulong checkedLobby;
    private void MaintainCapacity(IRNSReloaded g,CInstance* controller,bool host) {
        int width=LobbyLimit;
        if(!host && localRules==null) return;
        var limit=g.FindGlobalValue("playerLimit");
        if(limit!=null && limit->ToLong()!=width) *limit=new RValue((double)width);
        if(!host || Environment.TickCount64<checkCapacity || Number(g,"steamMode")<=0) return;
        checkCapacity=Environment.TickCount64+3000;
        try {
            var module=GetModuleHandleW("Steamworks_x64.dll");
            if(module==0) return;
            var getId=Marshal.GetDelegateForFunctionPointer<RoutineDelegate>(NativeLibrary.GetExport(module,
                "?steam_lobby_get_lobby_id@@YAXAEAURValue@@PEAVCInstance@@1HPEAU1@@Z"));
            RValue value=new();
            getId(&value,controller,controller,0,null);
            ulong id=SteamCoopLobby.GetSteamId(g,&value);
            if(id==0) { checkedLobby=0; return; }
            var api=Matchmaking();
            if(api==0) return;
            int before=MemberLimit(api,id);
            if(before>0 && before!=width) SetMemberLimit(api,id,width);
            if(id!=checkedLobby || before>0 && before!=width)
                JoinLog($"Steam lobby capacity before={before} now={MemberLimit(api,id)} playerLimit={Number(g,"playerLimit")}");
            checkedLobby=id;
        } catch(Exception ex) { StatWarning("Steam lobby capacity",ex); checkedLobby=0; checkCapacity=long.MaxValue; }
    }
}
