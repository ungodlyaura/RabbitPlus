using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? packSpawnHook;
    private readonly HashSet<long> pendingSpawnPackets=[];
    private long pickerPulse;
    private CInstance* pickerParent;
    private int pickerParentId;
    private readonly Dictionary<(long Owner,long Choice),(long Step,long Ui)> pickerSteps=[];

    private static RValue ReadField(IRNSReloaded g,RValue obj,string field) =>
        g.ExecuteCodeFunction("variable_instance_get",[obj,new RValue(field)]) ?? new RValue();
    private static List<RValue> Instances(IRNSReloaded g,RValue asset,int limit=16) {
        var result=new List<RValue>();
        var count=g.ExecuteCodeFunction("instance_number",[asset])?.ToLong()??0;
        for(int i=0;i<Math.Min(count,limit);i++) {
            var instance=g.ExecuteCodeFunction("instance_find",[asset,new RValue((double)i)]);
            if (instance is {} id && (id.Type==RValueType.Ref || id.ToLong(-1)>=0)) result.Add(id);
        }
        return result;
    }

    // The starting area deletes its spawn records, but keeps character choosers.
    // Rebuild only the requested suffix on admission or targeted roster repair.
    private RValue* PackSpawn(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        var target=n>=2?a[1]->ToLong(-1):-1;
        if (!hostController || !inRun || !pendingSpawnPackets.Remove(target) ||
            gameRef?.TryGetTarget(out var game)!=true)
            return packSpawnHook!.OriginalFunction(s,o,r,n,a);
        var g=game!;
        repairFrom.Remove(target,out var firstSlot);
        var temporary=new List<RValue>();
        var hidden=new List<(RValue Buffer,RValue Player)>();
        try {
            var asset=g.ExecuteCodeFunction("asset_get_index",[new RValue("obj_netBuffCharSpawnPlayer")]);
            var chooser=g.ExecuteCodeFunction("asset_get_index",[new RValue("obj_charselectSystem_v2_single")]);
            if (asset is {} buff && chooser is {} single && (buff.Type==RValueType.Ref || buff.ToLong(-1)>=0) &&
                (single.Type==RValueType.Ref || single.ToLong(-1)>=0)) {
                var removing=RemovalMask(g);
                var party=battleRoom && !postBattle?g.utils.GetNumPlayers():JoinRules.VisibleParty(g.utils.GetNumPlayers(),removing);
                var present=new HashSet<long>();
                // Discard stale buffers left at a reassigned slot, even for identical classes.
                bool Current(RValue record,long p) {
                    var actor=Ally(g,(int)p);
                    return actor!=null && FieldInt(g,actor,"playerId")==p &&
                        ReadField(g,record,"clientId").ToLong(-1)==FieldInt(g,actor,"clientId") &&
                        ReadField(g,record,"choiceId").ToLong(-1)==FieldInt(g,actor,"choiceId");
                }
                foreach(var record in Instances(g,buff)) {
                    var player=ReadField(g,record,"playerId");
                    var index=player.ToLong(-1);
                    if (index<0) continue;
                    if (index>=firstSlot && index<party && Current(record,index) && present.Add(index)) continue;
                    // The encoder matches playerId against 0..playerMax-1.
                    hidden.Add((record,player));
                    g.ExecuteCodeFunction("variable_instance_set",[record,new RValue("playerId"),new RValue(-1.0)]);
                }
                foreach(var source in Instances(g,single)) {
                    var p=ReadField(g,source,"playerId").ToLong(-1);
                    if (p<firstSlot || p>=party || present.Contains(p) || !Current(source,p) || ReadField(g,source,"shouldDelete").ToBool()) continue;
                    var character=ReadField(g,source,"selectedChar");
                    if (!ValidClass(g,character.ToLong(-1))) continue;
                    var created=g.ExecuteCodeFunction("instance_create_depth",[new RValue(0.0),new RValue(0.0),new RValue(0.0),buff]);
                    if (created is not {} id || (id.Type!=RValueType.Ref && id.ToLong(-1)<0)) continue;
                    temporary.Add(id);
                    void Set(string key,RValue value) => g.ExecuteCodeFunction("variable_instance_set",[id,new RValue(key),value]);
                    foreach(var key in new[]{"playerId","clientId","choiceId","trinketId","ringId","name"})
                        Set(key,ReadField(g,source,key));
                    Set("charId",character);
                    Set("colorId",ReadField(g,source,"selectedPalette"));
                    // Use the native buffer step's source for the live spawn coordinates.
                    var players=g.FindGlobalValue("player");
                    if (players!=null && players->Type==RValueType.Array && players->ArrayLength()>0) {
                        var row=players->Get(0);
                        if (row!=null && row->Type==RValueType.Array && p<row->ArrayLength()) {
                            var actor=row->Get((int)p);
                            if (actor!=null && actor->Type==RValueType.Object && actor->Object!=null) {
                                Set("spawnX",new RValue((double)actor->Object->x));
                                Set("spawnY",new RValue((double)actor->Object->y));
                            }
                        }
                    }
                    present.Add(p);
                }
                JoinLog($"spawn packet client={target} rebuilt={temporary.Count} suppressed={hidden.Count} removing={removing} slots=[{string.Join(',',present)}] party={party}");
            } else JoinLog("spawn packet missing native assets");
            return packSpawnHook!.OriginalFunction(s,o,r,n,a);
        } finally {
            foreach(var pair in hidden)
                g.ExecuteCodeFunction("variable_instance_set",[pair.Buffer,new RValue("playerId"),pair.Player]);
            foreach(var id in temporary) g.ExecuteCodeFunction("instance_destroy",s,o,[id]);
        }
    }

    // Native choose only acts on a host-side chooser with both matching IDs.
    // If its status update was lost, reconstruct the mirror after authorization.
    private bool EnsureChoiceMirror(IRNSReloaded g,CInstance* socket,RValue map) {
        var client=g.FindValue(socket,"clientId");
        RValue Get(string key) => g.ExecuteCodeFunction("ds_map_find_value",[map,new RValue(key)])??new RValue();
        var choice=Get("choiceId");
        var asset=g.ExecuteCodeFunction("asset_get_index",[new RValue("obj_charselectSystem_v2_single")]);
        if (client==null || choice.ToLong(-1)<0 || asset==null) return false;
        var owner=client->ToLong(-1);
        var matches=Instances(g,asset.Value).Where(id=>ReadField(g,id,"clientId").ToLong(-1)==owner &&
            ReadField(g,id,"choiceId").ToLong(-1)==choice.ToLong()).ToList();
        if (matches.Count>0) return matches.Count==1 && ReadField(g,matches[0],"playerId").ToLong(-1)<0;
        if (pickerParent==null || g.ExecuteCodeFunction("instance_exists",[new RValue((double)pickerParentId)])?.ToBool()!=true)
            return false;
        var color=Get("colorId");
        if (color.ToLong(-1)<0) return false;
        g.ExecuteScript("scr_charselect2_create_chooser_network",pickerParent,socket,
            [*client,choice,new RValue(4.0),Get("charId"),color,new RValue((double)g.utils.GetNumPlayers())]);
        var created=Instances(g,asset.Value).Any(id=>ReadField(g,id,"clientId").ToLong(-1)==owner &&
            ReadField(g,id,"choiceId").ToLong(-1)==choice.ToLong());
        JoinLog($"recreated chooser client={owner} choice={choice.ToLong()} success={created}");
        return created;
    }

    private void UpdateSpectatorChoice(IRNSReloaded g,CInstance* single) {
        var owner=g.FindValue(single,"clientId");
        var step=g.FindValue(single,"step");
        var choiceId=g.FindValue(single,"choiceId");
        if (owner!=null && owner->ToLong(-1)==Number(g,"clientOwnId")) {
            var input=g.FindValue(single,"inputId");
            if (input!=null && input->ToLong(-1)>=0) returnInput=(int)input->ToLong();
        }
        if (owner==null || step==null || choiceId==null) return;
        var assigned=g.FindValue(single,"playerId");
        if (assigned!=null && assigned->ToLong(-1)>=0 && assigned->ToLong()<g.utils.GetNumPlayers()) {
            if (hostController && owner->ToLong(-1)!=Number(g,"clientOwnId") && coopLobby.IsReady) {
                var peer=coopLobby.RemoteClients.FirstOrDefault(x=>x.Value==owner->ToLong(-1)).Key;
                var palette=g.FindValue(single,"selectedPalette");
                if (peer!=0 && palette!=null && palette->ToLong(-1) is >=0 and <65536) {
                    int ordinal=0;
                    for(int p=0;p<assigned->ToLong();p++)
                        if (IsPlayerOwnedByClient(g,single,owner->ToLong(),p)) ordinal++;
                    palettes[new(peer,ordinal)]=palette->ToLong();
                }
            }
            return;
        }
        var local=Number(g,"clientOwnId");
        if (!inRun || step->ToLong(-1) is <0 or >4) return;
        var state=step->ToLong();
        var ui=Number(g,"uiState");
        var key=(owner->ToLong(-1),choiceId->ToLong(-1));
        if (!pickerSteps.TryGetValue(key,out var old) || old!=(state,ui)) {
            pickerSteps[key]=(state,ui);
            JoinLog($"picker owner={owner->ToLong(-1)} local={local} choice={key} step={state} ui={ui} free={postBattle}");
            pickerPulse=0;
        }
        if (hostController && owner->ToLong(-1)!=local && Environment.TickCount64>=pickerPulse) {
            pickerPulse=Environment.TickCount64+400;
            g.ExecuteScript("scr_charselect2_update_network",single,single,[]);
        }
        if (local<0 || owner->ToLong(-1)!=local || !clientController || phase==null ||
            phase.Party>=Math.Min(PartyLayout.Current.Slots,Number(g,"playerLimit")) || menu!=null || shopOpen) return;
        if (lockedClass>=0 && ValidClass(g,lockedClass) && state<4) {
            Assign(g,single,"selectedChar",new RValue((double)lockedClass));
            Assign(g,single,"selectedPalette",new RValue((double)lockedPalette));
            Assign(g,single,"randomSelect",new RValue(false));
            Assign(g,single,"shouldDraw",new RValue(false));
            *step=new RValue(4L);
            state=4;
            autoChooser=true;
            JoinLog("restored character and palette without selection");
        }
        if (Environment.TickCount64>=pickerPulse) {
            pickerPulse=Environment.TickCount64+400;
            g.ExecuteScript("scr_charselect2_update_network",single,single,[]);
        }
        // Use the matched host's phase to release the local waiting screen.
        // The actual character request still goes through HostChoose.
        if (state==0) {
            var returned=g.FindValue(single,"netcallReturned");
            if (returned!=null) *returned=new RValue(true);
        }
        if (ui==2 && chestInventory==null) {
            string script=state switch {
                0=>"scr_charselect2_update_hidden",1=>"scr_charselect2_update_chooseclass",
                2=>"scr_charselect2_update_choosecolor",3=>"scr_charselect2_update_choosename",
                _=>"scr_charselect2_update_spawning"
            };
            g.ExecuteScript(script,single,single,[]);
        }
    }
}
