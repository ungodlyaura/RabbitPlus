using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly Dictionary<RabbitId,PlayerSnapshot> pendingLoadouts=[];
    private bool pendingCheckpointProtection;
    private long nextLoadoutAttempt;
    private void QueueLoadout(RabbitId id,PlayerSnapshot stock) {
        pendingLoadouts[id]=stock;
        pendingCheckpointProtection=true;
        protectCheckpoint=true;
        nextLoadoutAttempt=0;
        JoinLog($"queued loadout recovery player={id.Local} remote={id.Steam!=0} class={stock.Character} loot={stock.Rows[2].Length}");
    }
    private void RetryLoadouts(IRNSReloaded g,CInstance* inv) {
        if(pendingLoadouts.Count==0 || shopOpen || RemovalMask(g)!=0 || Environment.TickCount64<nextLoadoutAttempt) return;
        nextLoadoutAttempt=Environment.TickCount64+500;
        var owners=PartyIds(g,inv);
        if(clientController) {
            owners.Clear();
            int local=0;
            for(int p=0;p<g.utils.GetNumPlayers();p++)
                if(IsPlayerOwnedByClient(g,inv,Number(g,"clientOwnId"),p)) owners[p]=new RabbitId(0,local++);
        }
        foreach(var (p,id) in owners) {
            if(!pendingLoadouts.TryGetValue(id,out var stock) || !RestoreStock(g,inv,p,stock)) continue;
            pendingLoadouts.Remove(id);
            if(hostController && id.Steam!=0) {history.Save(id,stock);known.Add(id);PublishStock(g,p,stock);}
            JoinLog($"recovered loadout p={p} loot={stock.Rows[2].Length}");
        }
        if(pendingLoadouts.Count==0 && pendingCheckpointProtection) {
            pendingCheckpointProtection=false;
            protectCheckpoint=false;
        }
    }
}
