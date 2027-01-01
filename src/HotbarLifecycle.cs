using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private const int NativeHotbarEntries=80;
    private string hotbarOperation="";
    private int lastCleanupSlot=-1, lastCleanupInstance=-1, lastCleanupPlayer=-1;

    // The native initializer and ID reassignment only clear through index 79.
    // Keep the native live prefix. The remaining entries can reference slots
    // from the previous roster, especially after removal and compaction.
    private void ClearHotbarTail(IRNSReloaded g,bool initializing) {
        var table=g.FindGlobalValue("hotbar");
        if(table==null || table->Type!=RValueType.Array) return;
        int length=table->ArrayLength();
        if(length<=NativeHotbarEntries) return;
        long count=initializing?0:Number(g,"hotbarCount");
        if(count<0 || count>length || !initializing && count==0 && g.utils.GetNumPlayers()>0) return;
        int cleared=0;
        for(int i=Math.Max(NativeHotbarEntries,(int)count);i<length;i++) {
            var entry=table->Get(i);
            if(entry==null || entry->Type==RValueType.Undefined) continue;
            table->Set(i,new RValue {Type=RValueType.Undefined});
            cleared++;
        }
        if(cleared>0) JoinLog($"hotbar cleared stale={cleared} count={count} length={length} init={initializing}");
    }

    private void InitHotbarLifecycle(IRNSReloaded g) {
        foreach(var name in new[]{"scr_hotbarsyspl_init_slots","scr_hotbarsyspl_reassign_ids","scr_hotbarsyspl_delete_slots_p"}) {
            IHook<ScriptDelegate>? hook=null;
            RValue* Handle(CInstance* s,CInstance* o,RValue* result,int n,RValue** a) {
                bool removing=name=="scr_hotbarsyspl_delete_slots_p";
                string previous=hotbarOperation;
                int player=removing && n>0 && a[0]!=null?(int)a[0]->ToLong(-1):-1;
                hotbarOperation=$"{name} p={player}";
                if(removing) {
                    lastCleanupSlot=lastCleanupPlayer=lastCleanupInstance=-1;
                    JoinLog($"hotbar removal begin p={player} slots={Number(g,"hotbarCount")} party={g.utils.GetNumPlayers()}");
                }
                var ret=hook!.OriginalFunction(s,o,result,n,a);
                if(removing) JoinLog($"hotbar removal complete p={player} last={lastCleanupSlot}");
                else {
                    try { ClearHotbarTail(g,name=="scr_hotbarsyspl_init_slots"); }
                    catch(Exception e) { StatWarning("hotbar tail",e); }
                }
                hotbarOperation=previous;
                return ret;
            }
            if(g.addScriptHook(name,Handle,out hook)) traceHooks.Add(hook!);
            else JoinLog($"hotbar hook unavailable {name}");
        }
    }
}
