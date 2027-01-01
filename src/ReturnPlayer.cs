using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly Dictionary<RabbitId,(int Slot,long Client,int Actor)> occupants=[];
    private readonly Dictionary<RabbitId,long> palettes=[];
    private readonly Dictionary<int,int> reattached=[];
    private readonly HashSet<long> freshAdmissions=[];
    private int returnInput=-1;
    private long nextAuto,lockedPalette,promptUntil;
    private int hiddenPicker=-1;
    private RValue savedPrompt;
    private bool autoChooser;

    private static RValue* Cell(RValue* row,int i) =>
        row!=null && row->Type==RValueType.Array && i>=0 && i<row->ArrayLength()?row->Get(i):null;
    private static RValue* AllyField(IRNSReloaded g,string name,int p) =>
        Cell(Cell(g.FindGlobalValue(name),0),p);
    private readonly Dictionary<int,(int Id,nint Address)> liveAllies=[];
    private void ObserveAlly(IRNSReloaded g,CInstance* self) {
        var player=g.FindValue(self,"playerId");
        if (player!=null && player->ToLong(-1) is >=0 and <PartyLayout.MaxSlots)
            liveAllies[(int)player->ToLong()]=(self->ID,(nint)self);
    }
    private CInstance* Ally(IRNSReloaded g,int p) {
        var actor=AllyField(g,"player",p);
        if (actor!=null && actor->Type==RValueType.Object) return actor->Object;
        if (!liveAllies.TryGetValue(p,out var cached) ||
            g.ExecuteCodeFunction("instance_exists",[new RValue((double)cached.Id)])?.ToBool()!=true) return null;
        var self=(CInstance*)cached.Address;
        var player=g.FindValue(self,"playerId");
        return player!=null && player->ToLong(-1)==p?self:null;
    }
    private static void Assign(IRNSReloaded g,CInstance* actor,string field,RValue value) {
        var slot=g.FindValue(actor,field);
        if (slot!=null && slot->Type!=RValueType.Undefined) *slot=value;
    }

    private void TrackOwner(IRNSReloaded g,int p,RabbitId id) {
        var actor=Ally(g,p);
        var client=coopLobby.ClientId(id.Steam);
        if (actor==null || client<0) return;
        occupants[id]=(p,client,actor->ID);
    }

    private void RestoreOwnership(IRNSReloaded g) {
        if (!settings.Reconnect || !battleRoom || battleCleared || postBattle || !coopLobby.IsReady) return;
        if (hostController) {
            foreach (var (id,old) in occupants.ToArray()) {
                var client=coopLobby.ClientId(id.Steam);
                if (client<0 || client>255 || old.Slot>=g.utils.GetNumPlayers() ||
                    (client==old.Client && !freshAdmissions.Contains(client))) continue;
                var actor=Ally(g,old.Slot);
                var flag=AllyField(g,"playerRemove",old.Slot);
                if (actor==null || flag==null || !JoinRules.CanReclaim(old.Actor,actor->ID,flag->ToBool(),
                    history.Character(id),CharacterOf(g,old.Slot))) continue;
                if (!Rebind(g,old.Slot,(int)client)) continue;
                occupants[id]=(old.Slot,client,old.Actor);
                known.Add(id);
                ResetDelivery();
                nextJoinPulse=0;
            }
            if(freshAdmissions.Count>0)
                freshAdmissions.RemoveWhere(client=>occupants.Any(pair=>pair.Value.Client==client && reattached.ContainsKey(pair.Value.Slot)));
        } else if (phase is {Battle:true,Finished:false,Owners:{} owners} f && f.Notch==CurrentShop(g)) {
            for(int p=0;p<Math.Min(owners.Length,g.utils.GetNumPlayers());p++)
                if (owners[p]>=0 && reattached.GetValueOrDefault(p,-1)!=owners[p]) Rebind(g,p,owners[p]);
                else if(owners[p]<0) reattached.Remove(p);
        }
    }

    private bool Rebind(IRNSReloaded g,int p,int client) {
        var actor=Ally(g,p);
        var bins=g.FindGlobalValue("clientPlBin");
        var next=Cell(bins,client);
        var remove=AllyField(g,"playerRemove",p);
        var ko=AllyField(g,"playerKO",p);
        if (actor==null || next==null || remove==null || ko==null || next->Type==RValueType.Array) {
            WarnJoin($"rebind pending p={p} actor={actor!=null} bins={next!=null} remove={remove!=null} ko={ko!=null}");
            return false;
        }
        var old=g.FindValue(actor,"clientId");
        if (old==null || old->ToLong(-1)<0) return false;
        var previous=Cell(bins,(int)old->ToLong());
        if (previous!=null) *previous=new RValue((double)(previous->ToLong() & ~(1L<<p)));
        *next=new RValue((double)(next->ToLong() | (1L<<p)));
        *old=new RValue((double)client);
        *remove=new RValue(false);
        Assign(g,actor,"networkLagging",new RValue(false));
        if (client==Number(g,"clientOwnId")) {
            var input=ReturnInput(g);
            var p2i=Cell(g.FindGlobalValue("inputP2I"),p);
            var i2p=Cell(g.FindGlobalValue("inputI2P"),input);
            if (p2i!=null && i2p!=null) {
                int stale=(int)p2i->ToLong(-1);
                var priorInput=Cell(g.FindGlobalValue("inputI2P"),stale);
                if(stale!=input && priorInput!=null && priorInput->ToLong(-1)==p)
                    *priorInput=new RValue(-1.0);
                *p2i=new RValue((double)input);
                *i2p=new RValue((double)p);
                Assign(g,actor,"inputId",new RValue((double)input));
            }
            refreshPorts=true;
        }
        foreach(var name in new[]{"obj_charselectSystem_v2_single","obj_netBuffCharSpawnPlayer"}) {
            var asset=g.ExecuteCodeFunction("asset_get_index",[new RValue(name)]);
            if (asset==null) continue;
            foreach(var obj in Instances(g,asset.Value))
                if (ReadField(g,obj,"playerId").ToLong(-1)==p)
                    g.ExecuteCodeFunction("variable_instance_set",[obj,new RValue("clientId"),new RValue((double)client)]);
        }
        reattached[p]=client;
        // Set the downed state once. The native KO tracker owns recovery from here.
        *ko=new RValue(true);
        var hp=AllyField(g,"playerHp",p);
        if(hp!=null) WriteBalance(hp,0);
        JoinLog($"reclaimed existing actor p={p} client={client} native revive enabled");
        return true;
    }

    private void ReleaseReturnees(IRNSReloaded g) {
        foreach(var (p,client) in reattached.ToArray()) {
            var actor=Ally(g,p);
            var hp=AllyField(g,"playerHp",p);
            var ko=AllyField(g,"playerKO",p);
            var remove=AllyField(g,"playerRemove",p);
            if(actor==null || hp==null || ko==null || remove==null ||
                FieldInt(g,actor,"clientId")!=client || remove->ToBool()) continue;
            if(ko->ToBool() || hp->ToLong()<=0) {
                g.ExecuteScript("scr_kotracker_heal_player",actor,actor,[new RValue((double)p),new RValue(1.0)]);
                hp=AllyField(g,"playerHp",p);
                ko=AllyField(g,"playerKO",p);
                if(hp==null || ko==null) continue;
                if(hp->ToLong()<=0) WriteBalance(hp,1);
                *ko=new RValue(false);
            }
            Assign(g,actor,"networkLagging",new RValue(false));
            reattached.Remove(p);
            if(client==Number(g,"clientOwnId")) refreshPorts=true;
            JoinLog($"released returning player p={p} hp={hp->ToLong()} ko={ko->ToBool()}");
        }
        if(hostController && reattached.Count==0) ResetDelivery();
    }

    private int ReturnInput(IRNSReloaded g) {
        var count=Number(g,"playerInputMax");
        if (returnInput>=0 && returnInput<count) return returnInput;
        var keyboard=Number(g,"playerInputForKeyboard");
        return keyboard>=0 && keyboard<count?(int)keyboard:0;
    }

    private void HideReturnPrompt(IRNSReloaded g,CInstance* picker) {
        if (!clientController || !(lockedClass>=0 || entering!=null || menu!=null ||
            (phase==null && Environment.TickCount64<promptUntil) || (inRun && LocalShopPlayer(g,picker)>=0))) return;
        var prompt=g.FindValue(picker,"drawPressToJoin");
        if (prompt==null || prompt->Type==RValueType.Undefined || hiddenPicker==picker->ID) return;
        savedPrompt=*prompt;
        hiddenPicker=picker->ID;
        *prompt=new RValue(false);
    }

    private void AutoReturn(IRNSReloaded g,CInstance* picker) {
        if (!clientController || lockedClass<0 || !ValidClass(g,lockedClass) || !SafeToSpawn(g) ||
            LocalShopPlayer(g,picker)>=0 || menu!=null || autoChooser || Environment.TickCount64<nextAuto) return;
        int input=ReturnInput(g);
        var created=Cell(g.FindValue(picker,"playerChooserCreated"),input);
        if (created==null || created->ToBool()) return;
        nextAuto=Environment.TickCount64+1500;
        JoinLog($"automatic return class={lockedClass} palette={lockedPalette} input={input}");
        g.ExecuteScript("scr_charselect2_create_chooser",picker,picker,[new RValue((double)input)]);
    }
}
