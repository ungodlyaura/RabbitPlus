using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? makeLimit,changeLimit;
    private int LobbyLimit=>settings.LobbySize is >=1 and <=4?settings.LobbySize:PartyLayout.Current.Slots;
    private uint? localRules;
    private void InitLobbyOptions(IRNSReloaded g) {
        InitListings(g);
        if(!g.addScriptHook("scr_runmenu_make_selector",MakeOptionSelector,out makeSelector) ||
            !g.addScriptHook("scr_questcontroller_spawn_trinket_npc",SpawnStation,out spawnStation))JoinLog("station hooks unavailable");
        if(!g.addScriptHook("scr_runmenu_lobbysettings_playernum",ChangeCapacity,out changeLimit) ||
           !g.addScriptHook("scr_runmenu_make_radio",MakeCapacity,out makeLimit)) JoinLog("lobby capacity selector unavailable");
    }
    private RValue* MakeCapacity(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if(n!=12 || a[0]->Type!=RValueType.String || gameRef?.TryGetTarget(out var g)!=true || g!.GetString(a[0])!="playernum")
            return makeLimit!.OriginalFunction(s,o,r,n,a);
        var text=new RValue("unlimited");
        var selected=new RValue(settings.LobbySize is >=1 and <=4?settings.LobbySize-1.0:4.0);
        var width=new RValue(1620.0);
        RValue** copy=stackalloc RValue*[13];
        for(int i=0;i<n;i++)copy[i]=a[i];
        copy[3]=&width;copy[6]=&selected;copy[12]=&text;
        return makeLimit!.OriginalFunction(s,o,r,13,copy);
    }
    private RValue* ChangeCapacity(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if(gameRef?.TryGetTarget(out var g)!=true || s==null) return changeLimit!.OriginalFunction(s,o,r,n,a);
        var cursor=g!.FindValue(s,"cursorPos");
        if(cursor==null || cursor->ToLong(-1) is <0 or >4)return changeLimit!.OriginalFunction(s,o,r,n,a);
        var choice=*cursor;
        settings.LobbySize=((int)choice.ToLong()+1)%5;
        checkCapacity=0;
        SaveOptions();
        // Vanilla save data only accepts indices 0..3.
        if(settings.LobbySize==0)*cursor=new RValue(3.0);
        try{return changeLimit!.OriginalFunction(s,o,r,n,a);}
        finally {*cursor=choice;}
    }
    private bool SaveOptions() {
        var active=LobbyRules.Pack(settings);
        try {
            if(localRules is {} original)LobbyRules.Apply(settings,original);
            settings.Save(); return true;
        } catch(Exception e) { StatWarning("saving preferences",e); return false; }
        finally { LobbyRules.Apply(settings,active); }
    }
    private void ApplyHostRules(uint rules) {
        if(!steamClient || steamHost)return;
        localRules??=LobbyRules.Pack(settings);
        ApplyRules(rules);
        if(gameRef?.TryGetTarget(out var g)==true) RefreshGuestRows(g!);
        JoinLog($"received host rules={rules:X}");
    }
    private void ApplyRules(uint rules) {
        bool changeDps=settings.ShowDps!=((rules&(1u<<12))!=0);
        LobbyRules.Apply(settings,rules);
        nextModifierStep=0;
        if(changeDps) { previewEnabled=settings.ShowDps; previewMenu=false; recentHints.Clear(); kitCache.Clear(); predictions.ClearPending(); }
    }
    private void RestoreLocalRules() {
        if(localRules is {} saved)ApplyRules(saved);
        localRules=null;
        guestValues.Clear();
        stationId=-1;stationRequest.Clear();
    }
}
