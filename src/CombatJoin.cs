using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private static readonly string CombatBuild=typeof(Mod).Assembly.GetName().Version?.ToString(3)??"unknown";
    private int netAttackPlayer=-1,netAttackSlot=-1,netAttackLength=-1;
    private long nextBadAttackLog;

    // Attack packets identify a hotbar entry by its flat index. Even a
    // spectator needs the same number of EMPTY slots as the host.
    private bool MatchEntryHotbar(IRNSReloaded g,JoinFrame f) {
        int loot=(int)Number(g,"lootSlotCount"),potions=(int)Number(g,"potionSlotCount");
        if(f.LootSlots==0 && f.PotionSlots==0) {
            JoinLog($"legacy host did not send hotbar layout, local={loot}/{potions}");
            return true;
        }
        if(loot==f.LootSlots && potions==f.PotionSlots) return true;
        if(runInventory==null || RemovalMask(g)!=0 ||
           g.ExecuteCodeFunction("instance_exists",[(double)runInventoryId])?.ToBool()!=true ||
           runInventory->ID!=runInventoryId) return false;
        if(!GrowLoot(g,runInventory,f.LootSlots,exact:true) ||
           !GrowPotions(g,runInventory,f.PotionSlots,exact:true)) {
            RestoreWait($"joining hotbar waiting local={loot}/{potions} host={f.LootSlots}/{f.PotionSlots}");
            return false;
        }
        // Do not discard a larger inventory containing previously restored items.
        JoinLog($"entry hotbar previous={loot}/{potions} local={Number(g,"lootSlotCount")}/{Number(g,"potionSlotCount")} host={f.LootSlots}/{f.PotionSlots}");
        return true;
    }

    private void InitNetworkAttacks(IRNSReloaded g) {
        IHook<ScriptDelegate>? hook=null;
        RValue* Receive(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
            if(s==null || (!clientController && !hostController) || FieldInt(g,s,"teamId")!=0)
                return hook!.OriginalFunction(s,o,r,n,a);
            int p=FieldInt(g,s,"playerId"),id=FieldInt(g,s,"hbId");
            var table=g.FindGlobalValue("hotbar");
            int length=table!=null && table->Type==RValueType.Array?table->ArrayLength():0;
            netAttackPlayer=p; netAttackSlot=id; netAttackLength=length;
            // scr_pattern_set_hb reads hotbar[id] BEFORE checking undefined.
            // Use its native no-source path on stale or out-of-range IDs.
            var entry=id>=0 && id<length?table->Get(id):null;
            if(id>=0 && (entry==null || entry->Type==RValueType.Undefined)) {
                Assign(g,s,"hbId",new RValue(-1.0));
                long now=Environment.TickCount64;
                if(now>=nextBadAttackLog) {
                    nextBadAttackLog=now+2000;
                    JoinLog($"ignored missing attack source p={p} hb={id} length={length} local={Number(g,"lootSlotCount")}/{Number(g,"potionSlotCount")}");
                }
            }
            var ret=hook!.OriginalFunction(s,o,r,n,a);
            netAttackPlayer=netAttackSlot=netAttackLength=-1;
            return ret;
        }
        if(g.addScriptHook("scr_pattnetbuff_create_pattern",Receive,out hook)) traceHooks.Add(hook!);
        else JoinLog("network attack guard unavailable");
    }
}
