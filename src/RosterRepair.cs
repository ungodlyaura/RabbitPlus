using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly Dictionary<ulong,long> rosterWait=[];
    private int[]? NativeOwners(IRNSReloaded g) {
        int count=g.utils.GetNumPlayers();
        if(count is <1 or >PartyLayout.MaxSlots || RemovalMask(g)!=0) return null;
        var owners=new int[count];
        for(int p=0;p<count;p++) {
            var actor=Ally(g,p);
            if(actor==null || FieldInt(g,actor,"playerId")!=p) return null;
            int owner=FieldInt(g,actor,"clientId");
            if(owner is <0 or >255) return null;
            owners[p]=owner;
        }
        return owners;
    }

    private void CheckRoster(IRNSReloaded g,long now) {
        if(!clientController || phase is not {} f || !coopLobby.IsReady || now<nextMissing) return;
        int local=g.utils.GetNumPlayers();
        if(!RosterRules.NeedsRepair(local,f.Party,CurrentShop(g),f.Notch,
            RemovalMask(g)|f.Removing,now-rosterChanged)) return;
        nextMissing=now+2000;
        coopLobby.SendJoin(new("missing",f.Notch,Player:local,Party:f.Party));
        JoinLog($"requested missing spawns from={local} host={f.Party} scene={f.Notch}");
    }

    // The native spawn handler searches existing choosers by choiceId and
    // silently skips the spawn if the chooser packet has not arrived yet.
    private void PrepareRemoteChooser(IRNSReloaded g,CInstance* socket,RValue map) {
        RValue Get(string key)=>g.ExecuteCodeFunction("ds_map_find_value",[map,new RValue(key)])??new RValue();
        var player=Get("playerId").ToLong(-1);
        var owner=Get("clientId").ToLong(-1);
        var choice=Get("choiceId").ToLong(-1);
        if(player!=g.utils.GetNumPlayers() || player is <1 or >=PartyLayout.MaxSlots || owner is <0 or >255 ||
            owner==Number(g,"clientOwnId") || choice<0 || RemovalMask(g)!=0) return;
        if(pickerParent==null || g.ExecuteCodeFunction("instance_exists",[new RValue((double)pickerParentId)])?.ToBool()!=true) return;
        var asset=g.ExecuteCodeFunction("asset_get_index",[new RValue("obj_charselectSystem_v2_single")]);
        if(asset==null || Instances(g,asset.Value).Any(id=>ReadField(g,id,"choiceId").ToLong(-1)==choice)) return;
        var character=Get("charId");
        var color=Get("colorId");
        if(!ValidClass(g,character.ToLong(-1)) || color.ToLong(-1) is <0 or >65535) return;
        g.ExecuteScript("scr_charselect2_create_chooser_network",pickerParent,socket,
            [Get("clientId"),Get("choiceId"),new RValue(4.0),character,color,Get("playerId")]);
        JoinLog($"created remote chooser owner={owner} choice={choice} p={player}");
    }
}
