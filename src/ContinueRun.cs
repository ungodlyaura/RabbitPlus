using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly Dictionary<int,JoinFrame> stagedStock=new();
    private CInstance* runInventory;
    private int runInventoryId;
    private long routePulse;
    private long remoteClass=-1;
    private bool protectCheckpoint,clearSaved,battleCleared;
    private long retryClearSave;
    private long nextContinueInput,nextContinueExit;
    private JoinFrame? restoredClear;

    private void ContinuePicker(IRNSReloaded g,CInstance* picker) {
        if (carryParty!=null || CurrentShop(g)!=1 || inRun || (resume==null && remoteRoute==null)) return;
        if (Environment.TickCount64<nextContinueInput) return;
        int local=0;
        for(int p=0;p<g.utils.GetNumPlayers();p++)
            if ((!hostController && !clientController) || IsPlayerOwnedByClient(g,picker,Number(g,"clientOwnId"),p)) local++;
        var saved=resume?.Players.FirstOrDefault(x=>x.Id==new RabbitId(0,local));
        long cls=clientController && local==0?remoteClass:saved?.Stock.Character??-1;
        if (cls<0 || !ValidClass(g,cls)) return;
        int input=saved is {Input:>=0} && saved.Input<Number(g,"playerInputMax")?saved.Input:ReturnInput(g);
        if (saved is not {Input:>=0} && returnInput<0) {
            var ports=g.FindGlobalValue("playerInputForController");
            var active=g.FindGlobalValue("playerInputControllerPluggedIn");
            for(int i=0;i<16 && Cell(ports,i)!=null;i++) {
                var slot=(int)ports->Get(i)->ToLong(-1);
                if (slot>=0 && slot<Number(g,"playerInputMax") && Cell(active,i)!=null && active->Get(i)->ToBool()) {
                    input=slot; break;
                }
            }
        }
        var created=Cell(g.FindValue(picker,"playerChooserCreated"),input);
        if (created==null || created->ToBool()) return;
        nextContinueInput=Environment.TickCount64+1500;
        JoinLog($"continue auto-select class={cls} input={input}");
        g.ExecuteScript("scr_charselect2_create_chooser",picker,picker,[new RValue((double)input)]);
    }

    private void ContinueExit(IRNSReloaded g,CInstance* exit) {
        if ((resume==null && carryParty==null) || clientController || CurrentShop(g)!=1 || Number(g,"uiState")!=3 ||
            g.utils.GetNumPlayers()<1 || RemovalMask(g)!=0 || runInventory==null) return;
        if (hostController && coopLobby.RemoteClients.Count!=0 && !coopLobby.IsReady) return;
        if (nextContinueExit==0) nextContinueExit=Environment.TickCount64+700;
        if (Environment.TickCount64<nextContinueExit) return;
        var party=PartyIds(g,exit);
        var required=carryParty?.Members??resume!.Players.Where(x=>x.Id.Steam==0).ToArray();
        foreach(var player in required)
            if (!party.Any(x=>x.Value==player.Id && CharacterOf(g,x.Key)==player.Stock.Character)) return;
        var finished=g.FindValue(exit,"finished");
        if (finished==null || finished->Type==RValueType.Undefined || finished->ToBool()) return;
        *finished=new RValue(true);
        JoinLog($"continue leaving setup for scene={resume?.Route.Total??2}");
    }

    private void SaveClear(IRNSReloaded g,CInstance* hall) {
        if (Environment.TickCount64<retryClearSave || !settings.Continue || clearSaved || clientController || (hostController && !joinHooks) || protectCheckpoint || resume!=null ||
            !(battleRoom && battleCleared || lootRoom && lootClosed) || Number(g,"uiState")!=3 ||
            Number(g,"notchExEnd")>0 || Number(g,"testRun")>0 || displayedPage!=null ||
            runInventory==null || g.ExecuteCodeFunction("instance_exists",[new RValue((double)runInventoryId)])?.ToBool()!=true) return;
        try { SaveScene(g,hall,true); }
        catch(Exception ex) { retryClearSave=Environment.TickCount64+2000; JoinLog($"clear checkpoint failed {ex.Message}"); }
    }

    private static string SaveList(IRNSReloaded g,RValue* list) {
        if (list==null || list->Type!=RValueType.Ref) return "";
        var text=g.ExecuteCodeFunction("ds_list_write",[*list])??new RValue();
        return text.Type==RValueType.String?g.GetString(&text):"";
    }
    private static string[] SaveLists(IRNSReloaded g,string key) {
        var lists=g.FindGlobalValue(key);
        if (lists==null || lists->Type!=RValueType.Array) return [];
        var result=new string[Math.Min(256,lists->ArrayLength())];
        for(int i=0;i<result.Length;i++) result[i]=SaveList(g,lists->Get(i));
        return result;
    }
    private static void LoadList(IRNSReloaded g,RValue* list,string data) {
        if (list==null || list->Type!=RValueType.Ref || string.IsNullOrEmpty(data)) return;
        g.ExecuteCodeFunction("ds_list_clear",[*list]);
        g.ExecuteCodeFunction("ds_list_read",[*list,new RValue(data)]);
    }
    private static void LoadLists(IRNSReloaded g,string key,string[] values) {
        var lists=g.FindGlobalValue(key);
        for(int i=0;i<values.Length;i++) LoadList(g,Cell(lists,i),values[i]);
    }
    private static int FieldInt(IRNSReloaded g,CInstance* s,string key) {
        var v=g.FindValue(s,key);
        return v==null?-1:(int)v->ToLong(-1);
    }

    private SavedRoute? ReadRoute(IRNSReloaded g,CInstance* hall,int offset=1) {
        int position=FieldInt(g,hall,"currentPos")+offset, stage=FieldInt(g,hall,"hallwayPos");
        int count=FieldInt(g,hall,"notchNumber"),length=FieldInt(g,hall,"hallwayNumber");
        if (count is <1 or >20 || position<0 || position>=count || length is <1 or >64 || stage<0 || stage>=length) return null;
        var rooms=new RoomData[count];
        var table=g.FindValue(hall,"notches");
        for(int i=0;i<count;i++) {
            var room=Cell(table,i);
            if (Cell(room,3)==null) return null;
            var enc=room->Get(1);
            rooms[i]=new((int)room->Get(0)->ToLong(),enc->Type==RValueType.String?g.GetString(enc):"",
                room->Get(2)->ToDouble(),(int)room->Get(3)->ToLong());
        }
        var halls=new string[length];
        var seeds=new double[length];
        for(int i=0;i<length;i++) {
            var key=Cell(g.FindValue(hall,"hallkey"),i);
            var seed=Cell(g.FindValue(hall,"hallseed"),i);
            if (key==null || seed==null) return null;
            halls[i]=g.GetString(key);
            seeds[i]=seed->ToDouble();
        }
        var map=g.FindGlobalValue("mapSeed");
        return new(CurrentShop(g)+offset,stage,position,(int)Number(g,"notchCurrent")+offset,map==null?0:map->ToDouble(),
            (int)(g.ExecuteScript("scr_difficulty",hall,hall,[])?.ToLong(-1)??-1),
            (int)Number(g,"treasureSeqIndex"),rooms,halls,seeds,Number(g,"enemyLevel"),Loop:loop,InitialLevel:initialLevel);
    }

    private Dictionary<int,RabbitId> PartyIds(IRNSReloaded g,CInstance* context=null) {
        var ids=RemoteRabbits(g,context==null?runInventory:context);
        int ordinal=0;
        for(int p=0;p<g.utils.GetNumPlayers();p++)
            if (!ids.ContainsKey(p) && (!hostController ||
                IsPlayerOwnedByClient(g,context==null?runInventory:context,Number(g,"clientOwnId"),p)))
                ids[p]=new RabbitId(0,ordinal++);
        return ids;
    }

    private readonly Dictionary<int,(long Id,int Hits)> pendingFloofs=[];
    private static PlayerSnapshot CaptureTrinket(IRNSReloaded g,int p,PlayerSnapshot stock) {
        if(stock.Trinket<0 || g.ExecuteCodeFunction("asset_get_index",[new RValue("obj_trinket")]) is not {} asset || (asset.Type!=RValueType.Ref && asset.ToLong(-1)<0)) return stock;
        foreach(var obj in Instances(g,asset)) {
            if(ReadField(g,obj,"playerId").ToLong(-1)!=p || ReadField(g,obj,"trinketId").ToLong(-1)!=stock.Trinket) continue;
            return stock with {TrinketTriggers=(int)Math.Clamp(ReadField(g,obj,"triggerCount").ToLong(),0,1000000)};
        }
        return stock;
    }
    // Apply after native initialization resets triggerCount. Only cosmetic Floof
    // draw scripts consume this state, leaving gameplay trinkets untouched.
    private void RestoreFloof(IRNSReloaded g,CInstance* trinket,int n,RValue** a) {
        if(pendingFloofs.Count==0 && !assistedRun && restrictedPlayers==0)return;
        int p=FieldInt(g,trinket,"playerId");
        if(assistedRun || p>=0 && p<PartyLayout.Current.Slots && (restrictedPlayers&(1<<p))!=0) {
            var hits=g.FindValue(trinket,"triggerCount");
            if(hits!=null && hits->Type!=RValueType.Undefined && hits->ToLong()<1)*hits=new RValue(1.0);
            pendingFloofs.Remove(p);
            return;
        }
        if(!pendingFloofs.TryGetValue(p,out var state) || FieldInt(g,trinket,"trinketId")!=state.Id) return;
        var count=g.FindValue(trinket,"triggerCount");
        if(count==null || count->Type==RValueType.Undefined) return;
        if(count->ToLong()<state.Hits) *count=new RValue((double)state.Hits);
        pendingFloofs.Remove(p);
        JoinLog($"restored Floof p={p} triggers={state.Hits}");
    }
    private void SaveScene(IRNSReloaded g,CInstance* hall,bool cleared=false) {
        if(testVictory) return;
        var route=ReadRoute(g,hall,cleared?0:1);
        if (route==null || !route.Valid()) return;
        // A transition into a fight is never a usable checkpoint.
        if (!cleared && route.Rooms[route.Position].Type!=6) return;
        if (pendingGuests.Count!=0 || pendingLoadouts.Count!=0) return;
        if (cleared) {
            if (route.Rooms[route.Position].Type==6) return;
            route=route with {ClearedState=(int)Number(g,"gameState")};
        }
        if (!route.Restorable()) return;
        if (RemovalMask(g)!=0) {
            JoinLog($"checkpoint skipped hall={FieldInt(g,hall,"hallwayPos")} position={FieldInt(g,hall,"currentPos")} count={FieldInt(g,hall,"notchNumber")} removing={RemovalMask(g)}");
            return;
        }
        var party=new List<SavedPlayer>();
        var frozen=new List<SavedFreeze>();
        var members=PartyIds(g);
        if (members.Count!=g.utils.GetNumPlayers()) { WarnJoin("checkpoint waiting for player identities"); return; }
        foreach(var (p,id) in members) {
            var stock=Snapshot(g,runInventory,p);
            if (stock==null || stock.Rows[1].Length!=4 || stock.Character<0) return;
            try {
                stock=CaptureTrinket(g,p,stock);
                if(stock.TrinketTriggers>0) JoinLog($"checkpoint p={p} trinket={stock.Trinket} triggers={stock.TrinketTriggers}");
            } catch(Exception ex) {StatWarning("checkpoint trinket",ex);}
            if (id.Steam!=0) history.Save(id,stock);
            var input=id.Steam==0?(int)PlayerField(g,"inputP2I",p):-1;
            party.Add(new(id,stock,RememberPalette(g,p,id),input));
            JoinLog($"checkpoint player={p} remote={id.Steam!=0} level={stock.Level} gold={stock.Gold} loot={stock.Rows[2].Length} potions={stock.Rows[3].Length}");
            var ice=iceBook.TryGetValue(id,out var savedIce)?Thaw(savedIce):null;
            if (ice!=null) frozen.Add(new(id,ice.Slot,ice.Item,ice.Price,ice.UpgradeBin,ice.UpgradeIndex,ice.Carry));
        }
        foreach(var entry in iceBook.Values)
            if(frozen.All(x=>x.Id!=entry.Id)) frozen.Add(entry);
        var save=new RunCheckpoint(1,route,party.ToArray(),history.Export(palettes),SaveLists(g,"possibleTreasure"),
            SaveLists(g,"possibleEnc"),SaveList(g,g.FindGlobalValue("treasureTypeSeq")),frozen.ToArray(),ExportScores(),
            Assisted:assistedRun,NativeHearts:defaultHearts,LatePeers:latePeers.ToArray(),Modifiers:LobbyRules.Pack(settings));
        save.Save(CheckpointPath);
        checkpoint=save;
        if (cleared) clearSaved=true;
        JoinLog($"saved scene={route.Total} hall={route.Hall}/{route.Position} party={party.Count} {history.Summary()}");
    }

    private bool LoadRoute(IRNSReloaded g,CInstance* hall,SavedRoute route) {
        var keys=g.FindValue(hall,"hallkey");
        var seeds=g.FindValue(hall,"hallseed");
        var table=g.FindValue(hall,"notches");
        if (!route.Valid() || Cell(keys,route.Halls.Length-1)==null || Cell(seeds,route.Seeds.Length-1)==null) return false;
        for(int i=0;i<route.Rooms.Length;i++) if (Cell(Cell(table,i),3)==null) return false;
        if (g.FindValue(hall,"currentPos")==null || g.FindValue(hall,"hallwayPos")==null ||
            g.FindGlobalValue("notchCurrentTotal")==null || g.FindGlobalValue("hallwayCurrent")==null ||
            g.FindGlobalValue("notchCurrent")==null) return false;
        SetLoop(route.Loop); initialLevel=route.InitialLevel; loopSeed=loop>0?(long)route.Seed:0;
        if (route.Difficulty is >=0 and <=4) resumedDifficulty=route.Difficulty;
        var enemy=g.FindGlobalValue("enemyLevel");
        if (enemy!=null && route.EnemyLevel>=0) *enemy=new RValue((double)route.EnemyLevel);
        var map=g.FindGlobalValue("mapSeed");
        if (map!=null) *map=new RValue(route.Seed);
        for(int i=0;i<route.Halls.Length;i++) {
            keys->Set(i,new RValue(route.Halls[i]));
            seeds->Set(i,new RValue(route.Seeds[i]));
        }
        Assign(g,hall,"hallwayNumber",new RValue((double)route.Halls.Length));
        Assign(g,hall,"hallwayPos",new RValue((double)route.Hall));
        var scene=new JoinFrame("phase",route.Total,Hall:route.Hall,Position:route.Position,Node:route.Node);
        ApplyCursor(g.FindValue(hall,"currentPos"),g.FindValue(hall,"hallwayPos"),g.FindGlobalValue("notchCurrentTotal"),
            g.FindGlobalValue("hallwayCurrent"),g.FindGlobalValue("notchCurrent"),scene,-1);
        g.ExecuteScript("scr_hallwayprogress_generate",hall,hall,[]);
        g.utils.setHallway(route.Rooms.Select(x=>new Notch((NotchType)x.Type,x.Encounter,x.Seed,x.Flags)).ToList(),hall,g);
        g.ExecuteScript("scr_hallwayprogress_subimgs",hall,hall,[]);
        g.ExecuteScript("scr_hallwayprogress_setpos",hall,hall,[]);
        g.ExecuteScript("scr_hallwayprogress_change_stage",hall,hall,[new RValue(true)]);
        var seq=g.FindGlobalValue("treasureSeqIndex");
        if (seq!=null && route.TreasureIndex>=0) *seq=new RValue((double)route.TreasureIndex);
        return true;
    }

    private void SceneBoundary(IRNSReloaded g,CInstance* hall) {
        if (!settings.Continue || (!joinHooks && (hostController || clientController)) || CurrentShop(g)<1 || g.utils.GetNumPlayers()<1 ||
            runInventory==null || g.ExecuteCodeFunction("instance_exists",[new RValue((double)runInventoryId)])?.ToBool()!=true) return;
        try {
            var route=clientController?remoteRoute:resume?.Route;
            if (route!=null && CurrentShop(g)==1 && entering==null) {
                protectCheckpoint=true;
                if (resume!=null && !clientController) {
                    if (hostController && coopLobby.RemoteClients.Count>0 && !coopLobby.IsReady) {
                        JoinLog("resume skipped, party versions or settings differ"); return;
                    }
                    foreach(var (p,id) in PartyIds(g)) {
                        var expected=resume.Players.FirstOrDefault(x=>x.Id==id)?.Stock.Character ??
                            resume.History.Guests.FirstOrDefault(x=>x.Id==id)?.Character??-1;
                        if (expected>=0 && CharacterOf(g,p)!=expected) {
                            JoinLog($"resume class mismatch p={p} expected={expected}, preserving checkpoint");
                            return;
                        }
                    }
                }
                bool restoredParty=true;
                if (!route.Restorable() || !LoadRoute(g,hall,route)) { JoinLog("resume failed route validation, preserving checkpoint"); return; }
                if (clientController) {
                    foreach(var (p,f) in stagedStock) {
                        if (f.Notch!=route.Total) continue;
                        var ok=RosterRules.Matches(f.Owners,NativeOwners(g),p) && RestoreStock(g,runInventory,p,new([[],f.Weapons!,f.Items!,f.Potions!],f.Gold,
                            f.Character,f.Trinket,-1,f.Level,f.Hp,f.Ranks,f.TrinketTriggers));
                        if(!ok) incoming[p]=f;
                        JoinLog($"staged resume p={p} restored={ok} queued={!ok}");
                    }
                    stagedStock.Clear();
                }
                if (!clientController && resume is {} save) {
                    if(save.Assisted)MarkAssisted("continued run");
                    defaultHearts=save.NativeHearts;
                    latePeers.UnionWith(save.LatePeers??[]);
                    if(save.Modifiers is uint rules) {
                        uint local=LobbyRules.Pack(settings);
                        localRules??=local;
                        ApplyRules((local&0x7ffffu)|(rules&~0x7ffffu));
                    }
                    history=RunHistory.Import(save.History,loop>0 ? id=>{
                        var data=g.FindGlobalValue("itemData");
                        return data!=null && data->Type==RValueType.Array && IsTreasureItem(g,data,id);
                    } : null);
                    foreach(var shelf in save.Shelves??[]) shelfBook[shelf.Id]=shelf;
                    foreach(var ice in save.Frozen) iceBook[ice.Id]=ice;
                    shelfNotch=save.Route.Total;
                    foreach(var score in save.Scores??[]) if (score.Total.Valid) totals[score.Id]=score.Total;
                    foreach(var guest in save.History.Guests) palettes[guest.Id]=guest.Palette;
                    foreach(var player in save.Players) palettes[player.Id]=player.Palette;
                    LoadLists(g,"possibleTreasure",save.Treasure);
                    LoadLists(g,"possibleEnc",save.Encounters);
                    LoadList(g,g.FindGlobalValue("treasureTypeSeq"),save.Sequence);
                    foreach(var (p,id) in PartyIds(g)) {
                        var stock=save.Players.FirstOrDefault(x=>x.Id==id)?.Stock ??
                            save.History.Guests.FirstOrDefault(x=>x.Id==id)?.Stock;
                        if (id.Steam!=0) {
                            if (stock==null) known.Remove(id);
                            else known.Add(id);
                        }
                        if (stock!=null) {
                            var restoredPlayer=RestoreStock(g,runInventory,p,stock);
                            restoredParty &= restoredPlayer;
                            if(!restoredPlayer) QueueLoadout(id,stock);
                            JoinLog($"resume p={p} restored={restoredPlayer} level={stock.Level}");
                        }
                        if (save.Frozen.FirstOrDefault(x=>x.Id==id) is {} ice) {
                            var value=new FrozenUpgrade(ice.Slot,ice.Item,ice.Price,ice.Bin,ice.Index,ice.Carry);
                            if(coopLobby.IsReady) personalFrozen[p]=value;
                            if (!coopLobby.IsReady && p==0) frozenUpgrade=value;
                        }
                    }
                    ResetDelivery();
                }
                if (route.ClearedState>=0) {
                    var type=route.Rooms[route.Position].Type;
                    restoredClear=new("phase",route.Total,Finished:true,Scene:route.ClearedState,Battle:type!=5,Loot:type==5);
                }
                JoinLog($"continued scene={route.Total} hall={route.Hall}/{route.Position}");
                resume=null; remoteRoute=null; remoteClass=-1; protectCheckpoint=!restoredParty || pendingCheckpointProtection;
                return;
            }
            if (!clientController && (!hostController || joinHooks) && !protectCheckpoint && resume==null && Number(g,"testRun")<=0) SaveScene(g,hall);
        } catch(Exception ex) {
            JoinLog($"checkpoint error {ex.GetType().Name}: {ex.Message}");
        }
    }
}
