using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private enum DebugRow { Hp,MaxHp,Gold,Exp,Level,Speed,Add,Remove,Primary,Secondary,Special,Defensive,Stage,Room }
    private sealed record DebugOption(int Value,string Label,int Slot=-1);
    private sealed record DebugTrip(int From,int Stage,int Position,string Label);
    private DebugTrip? debugTrip;
    private SavedRoute? debugRoute;
    private int debugInventory=-1,debugMax,debugSpeed=100;
    private int debugLobbyHp=-1,debugLobbyActor=-1;
    private void DebugLobbyHealth(IRNSReloaded g) {
        // The starting room natively heals on every Step. Preserve a manual
        // adjustment only for that actor and only until the lobby exit.
        if(debugLobbyHp<1)return;
        if(CurrentShop(g)!=1 || runInventoryId!=debugInventory) { debugLobbyHp=-1;return; }
        var actor=Ally(g,0);
        if(actor==null || actor->ID!=debugLobbyActor) { debugLobbyHp=-1;return; }
        var hp=DebugStat(g,DebugRow.Hp);
        int max=DebugNumber(DebugStat(g,DebugRow.MaxHp));
        if(max>0 && DebugNumber(hp)>0)WriteBalance(hp,Math.Min(max,debugLobbyHp));
    }
    private double debugFps;
    private bool debugOpen,debugApply;
    private string debugMessage="";
    private DebugRow debugRow;
    private int debugValue;
    private DebugOption[] debugOptions=[];
    private DebugOption[] debugLoot=[];

    private bool DebugSolo(IRNSReloaded g) =>
        !steamClient && !clientController && (settings.HostDebug || (!steamHost && !hostController && !coopLobby.IsReady && coopLobby.RemoteClients.Count==0)) && DebugNumber(Cell(g.FindGlobalValue("playerNum"),0))>=1 && CurrentShop(g)>0 &&
        !voting && !loopPending && carryParty==null && resume==null && remoteRoute==null &&
        entering==null && runInventory!=null && runInventoryId==debugInventory &&
        g.ExecuteCodeFunction("instance_exists",[(double)runInventoryId])?.ToBool()==true;

    private bool DebugFree(IRNSReloaded g) =>
        Number(g,"uiState")==3 && !shopOpen && !nativeChestOpen && !previewMenu &&
        (CurrentShop(g)==1 || storeRoom || (battleRoom && battleCleared) || (lootRoom && lootClosed));

    private void ResetDebug(IRNSReloaded g) {
        debugOpen=debugApply=false;
        debugRoute=null;
        debugTrip=null;
        debugInventory=-1;
        debugLoot=debugOptions=[];
        debugMessage="";
        if(debugMax>0) refreshStats=true;
        debugMax=0;debugLobbyHp=-1;
        debugSpeed=100;
        if(debugFps>0) {
            try { g.ExecuteCodeFunction("game_set_speed",[debugFps,0.0]); }
            catch(Exception ex) { StatWarning("restore game speed",ex); }
            debugFps=0;
        }
    }

    private static RValue* DebugStat(IRNSReloaded g,DebugRow row) {
        // stat.hp is index 1, shared by itemStat and playerStat.
        if(row==DebugRow.MaxHp) return Cell(AllyField(g,"playerStat",0),1);
        if(row==DebugRow.Hp) return AllyField(g,"playerHp",0);
        if(row==DebugRow.Gold) return GetShopGold(g,0);
        if(row is not (DebugRow.Exp or DebugRow.Level)) return null;
        var value=g.FindGlobalValue(row==DebugRow.Exp?"playerExp":"playerLv");
        if(value!=null && value->Type==RValueType.Array) value=Cell(value,0);
        return value!=null && value->Type==RValueType.Array?Cell(value,0):value;
    }

    private static int DebugNumber(RValue* value) =>
        value!=null && value->Type is RValueType.Real or RValueType.Int32 or RValueType.Int64
            ?(int)value->ToLong(-1):-1;

    private bool DebugChange(IRNSReloaded g) {
        if(debugRow==DebugRow.Speed) {
            double fps=debugFps>0?debugFps:g.ExecuteCodeFunction("game_get_speed",[0.0])?.ToDouble()??0;
            if(!double.IsFinite(fps) || fps is <1 or >1000) return false;
            debugFps=fps;
            double target=fps*debugValue/100;
            g.ExecuteCodeFunction("game_set_speed",[target,0.0]);
            double actual=g.ExecuteCodeFunction("game_get_speed",[0.0])?.ToDouble()??0;
            if(!double.IsFinite(actual) || Math.Abs(actual-target)>1) {
                g.ExecuteCodeFunction("game_set_speed",[fps,0.0]);
                debugFps=0;
                debugSpeed=100;
                return false;
            }
            debugSpeed=debugValue;
            if(debugSpeed==100) debugFps=0;
            return true;
        }
        if(debugRow<DebugRow.Speed) {
            var stat=DebugStat(g,debugRow);
            var hp=DebugStat(g,DebugRow.Hp);
            if(DebugNumber(stat)<0 || DebugNumber(hp)<1 ||
               debugRow==DebugRow.Hp && debugValue>DebugNumber(DebugStat(g,DebugRow.MaxHp))) return false;
            if(!WriteBalance(stat,debugValue)) return false;
            if(debugRow==DebugRow.Hp && CurrentShop(g)==1) {
                var actor=Ally(g,0);
                if(actor!=null) { debugLobbyActor=actor->ID;debugLobbyHp=debugValue; }
            }
            if(debugRow==DebugRow.MaxHp) {
                debugMax=debugValue;
                if(DebugNumber(hp)>debugMax) WriteBalance(hp,debugMax);
            }
            if(debugRow==DebugRow.Level) refreshStats=true;
            return true;
        }
        if(debugValue<0 || debugValue>=debugOptions.Length || !DebugFree(g)) return false;
        var option=debugOptions[debugValue];
        if(debugRow is DebugRow.Stage or DebugRow.Room) {
            if(debugRoute is not {} route || route.Total!=CurrentShop(g) || advanceHook==null) return false;
            debugTrip=debugRow==DebugRow.Stage
                ?new(route.Total,option.Value,-1,option.Label)
                :new(route.Total,route.Hall,option.Value,option.Label);
            return true;
        }
        return DebugEquip(g,option);
    }

    // Apply inventory changes in Step, never in the middle of drawing the HUD.
    private void DebugHall(IRNSReloaded g,CInstance* hall) {
        if(debugInventory<0 || hall==null || (!debugOpen && debugMax==0 && debugLobbyHp<1)) return;
        try {
            if(!DebugSolo(g)) { ResetDebug(g); return; }
            if(debugMax>0) {
                var max=DebugStat(g,DebugRow.MaxHp);
                if(DebugNumber(max)>0 && DebugNumber(max)!=debugMax) WriteBalance(max,debugMax);
            }
            DebugLobbyHealth(g);
            if(!debugOpen) return;
            if(debugRoute?.Total!=CurrentShop(g)) {
                debugRoute=ReadRoute(g,hall,0);
                if(debugRow>=DebugRow.Stage) DebugSelect(g);
            }
            if(!debugApply) return;
            debugApply=false;
            bool applied=DebugChange(g);
            debugMessage=applied?"Applied":debugRow>=DebugRow.Add && !DebugFree(g)
                ?"Finish the room and close other menus first.":"Unavailable. Check the current value or inventory.";
            DebugSelect(g);
        } catch(Exception ex) { ResetDebug(g); StatWarning("debug step",ex); }
    }

    private static bool DebugPlayable(RoomData room) => room.Type is 1 or 2 or 3 or 5 or 6;
    private static void DebugRedrawHall(IRNSReloaded g,CInstance* hall) {
        g.ExecuteScript("scr_hallwayprogress_subimgs",hall,hall,[]);
        g.ExecuteScript("scr_hallwayprogress_setpos",hall,hall,[]);
        g.ExecuteScript("scr_hallwayprogress_change_stage",hall,hall,[new RValue(true)]);
    }

    private void DebugAdvance(IRNSReloaded g,CInstance* hall) {
        DebugLobbyHealth(g);debugLobbyHp=-1;
        var trip=debugTrip;
        debugTrip=null;
        debugRoute=null;
        debugApply=debugOpen=false;
        if(trip==null || hall==null) return;
        try {
            if(!DebugSolo(g) || CurrentShop(g)!=trip.From || ReadRoute(g,hall,0) is not {} route ||
               trip.Stage<0 || trip.Stage>=route.Halls.Length || string.IsNullOrEmpty(route.Halls[trip.Stage])) return;
            var pos=g.FindValue(hall,"currentPos");
            var stage=g.FindValue(hall,"hallwayPos");
            var total=g.FindGlobalValue("notchCurrentTotal");
            var current=g.FindGlobalValue("hallwayCurrent");
            var local=g.FindGlobalValue("notchCurrent");
            if(pos==null || stage==null || total==null || current==null || local==null) return;
            // Generate another hall using its native key and seed. Keep the
            // running total monotonic so the next exit still gets a checkpoint.
            int target=trip.Position;
            if(trip.Stage!=route.Hall) {
                bool changed=false;
                try {
                    *stage=*current=new RValue((double)trip.Stage);
                    *pos=*local=new RValue(-1.0);
                    g.ExecuteScript("scr_hallwayprogress_generate",hall,hall,[]);
                    var generated=ReadRoute(g,hall,1);
                    if(generated==null || generated.Hall!=trip.Stage) return;
                    target=Array.FindIndex(generated.Rooms,DebugPlayable);
                    if(target<0) return;
                    *pos=*local=new RValue((double)target-1);
                    DebugRedrawHall(g,hall);
                    changed=true;
                } finally {
                    if(!changed) {
                        *stage=*current=new RValue((double)route.Hall);
                        *pos=new RValue((double)route.Position);
                        *local=new RValue((double)route.Node);
                        g.ExecuteScript("scr_hallwayprogress_generate",hall,hall,[]);
                        g.utils.setHallway(route.Rooms.Select(x=>new Notch((NotchType)x.Type,x.Encounter,x.Seed,x.Flags)).ToList(),hall,g);
                        DebugRedrawHall(g,hall);
                    }
                }
            } else {
                if(target<0) target=Array.FindIndex(route.Rooms,DebugPlayable);
                if(target<0 || target>=route.Rooms.Length || !DebugPlayable(route.Rooms[target])) return;
            }
            var scene=new JoinFrame("phase",route.Total+1,Hall:trip.Stage,Position:target,Node:target);
            ApplyCursor(pos,stage,total,current,local,scene,-1);
            JoinLog($"debug exit {trip.Label} stage={trip.Stage} position={target}");
        } catch(Exception ex) { StatWarning("debug travel",ex); }
    }
}
