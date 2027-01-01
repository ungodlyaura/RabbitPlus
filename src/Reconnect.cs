using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
using Reloaded.Hooks.Definitions;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? classHook;
    private long lockedClass=-1;
    private static bool ValidClass(IRNSReloaded g,long character) {
        var allies=g.FindGlobalValue("allyData");
        return character>=0 && allies!=null && allies->Type==RValueType.Array && character<allies->ArrayLength();
    }

    // Only count slots owned by the current native client. Do not trust a
    // peer-supplied player index or choiceId to identify a returning player.
    private RabbitId NextRabbit(IRNSReloaded g,CInstance* controller,ulong peer) {
        int ordinal=0;
        long client=coopLobby.ClientId(peer);
        for(int p=0;p<Math.Min(PartyLayout.Current.Slots,g.utils.GetNumPlayers());p++)
            if (IsPlayerOwnedByClient(g,controller,client,p)) ordinal++;
        return new(peer,ordinal);
    }

    private bool AuthorizeClass(IRNSReloaded g,CInstance* controller,RValue* map) {
        var client=g.FindValue(controller,"clientId");
        if (client==null || map==null || !IsSquareMap(map)) return false;
        var peer=coopLobby.RemoteClients.FirstOrDefault(x=>x.Value==client->ToLong(-1)).Key;
        if (peer==0) { JoinLog("no authenticated slot for character request"); return false; }
        var id=NextRabbit(g,controller,peer);
        var field=new RValue("charId");
        var requested=g.ExecuteCodeFunction("ds_map_find_value",[*map,field])?.ToLong(-1)??-1;
        var saved=history.Character(id);
        JoinLog($"character request client={client->ToLong(-1)} local={id.Local} saved={saved} requested={requested}");
        if(inRun && !(saved<0?settings.Join:settings.Reconnect)) {
            JoinLog($"character denied by lobby rules returning={saved>=0}"); return false;
        }
        if(inRun && ValidClass(g,saved<0?requested:saved))latePeers.Add(peer);
        if (saved<0) return ValidClass(g,requested);
        if (!ValidClass(g,saved)) return false;
        if(palettes.TryGetValue(id,out var original) && original is >=0 and <65536)
            g.ExecuteCodeFunction("ds_map_replace",[*map,new RValue("colorId"),new RValue((double)original)]);
        if (saved!=requested) {
            g.ExecuteCodeFunction("ds_map_replace",[*map,field,new RValue((double)saved)]);
            var applied=g.ExecuteCodeFunction("ds_map_find_value",[*map,field])?.ToLong(-1);
            JoinLog($"forced original character={saved} verified={applied==saved}");
            return applied==saved;
        }
        return true;
    }

    private RValue* ChooseClass(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if ((resume!=null || remoteRoute!=null || carryParty!=null) && !inRun && gameRef?.TryGetTarget(out var runtime)==true) {
            var game=runtime!;
            var owner=game.FindValue(s,"clientId");
            int local=0;
            for(int p=0;p<Math.Min(PartyLayout.Current.Slots,game.utils.GetNumPlayers());p++)
                if (!hostController && !clientController || IsPlayerOwnedByClient(game,s,Number(game,"clientOwnId"),p)) local++;
            var saved=(carryParty?.Members??resume?.Players)?.FirstOrDefault(x=>x.Id==new RabbitId(0,local));
            long cls=clientController && carryParty==null?remoteClass:saved?.Stock.Character??-1;
            if ((!hostController && !clientController || owner!=null && owner->ToLong(-1)==Number(game,"clientOwnId")) &&
                cls>=0 && ValidClass(game,cls)) {
                if(carryParty!=null && FieldInt(game,s,"step")!=4)
                    JoinLog($"endless native join slot={local} class={cls} palette={saved?.Palette}");
                Assign(game,s,"selectedChar",new RValue((double)cls));
                Assign(game,s,"randomSelect",new RValue(false));
                Assign(game,s,"selectedPalette",new RValue((double)(clientController && carryParty==null?lockedPalette:saved?.Palette??0)));
                if (saved?.Stock.Trinket>=0) Assign(game,s,"trinketId",new RValue((double)saved.Stock.Trinket));
                if (saved?.Stock.Ring>=0) Assign(game,s,"ringId",new RValue((double)saved.Stock.Ring));
                Assign(game,s,"step",new RValue(4L));
                *r=new RValue();
                return r;
            }
        }
        if (clientController && inRun && lockedClass>=0 && gameRef?.TryGetTarget(out var g)==true) {
            var owner=g!.FindValue(s,"clientId");
            var selected=g.FindValue(s,"selectedChar");
            var step=g.FindValue(s,"step");
            if (owner!=null && owner->ToLong(-1)==Number(g,"clientOwnId") && selected!=null &&
                step!=null && ValidClass(g,lockedClass)) {
                *selected=new RValue((double)lockedClass);
                var random=g.FindValue(s,"randomSelect");
                if (random!=null) *random=new RValue(false);
                Assign(g,s,"selectedPalette",new RValue((double)lockedPalette));
                *step=new RValue(4L);
                JoinLog($"skipped selection, restoring character={lockedClass} palette={lockedPalette}");
                *r=new RValue();
                return r;
            }
        }
        return classHook!.OriginalFunction(s,o,r,n,a);
    }
}
