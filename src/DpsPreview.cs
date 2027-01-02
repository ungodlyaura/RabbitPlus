using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private IHook<ScriptDelegate>? previewHook;
    private Dictionary<string,string> templates=new();
    private readonly Dictionary<(int,int),Attack> attackData=new();
    private readonly ForecastQueue predictions=new();
    private bool previewEnabled;
    private Scenario previewOptions=Scenario.Standard with { Seconds=30, Outgoing=true };
    private readonly Dictionary<(int Player,int Id,int Rank,int Row),(long Until,string Text)> recentHints=new();
    private int previewLog,potionLog;
    private readonly Dictionary<int,(int Inventory,long Until,PlayerSnapshot Stock)> kitCache=new();
    private PlayerSnapshot? PreviewStock(IRNSReloaded g,int p,long now) {
        if(kitCache.TryGetValue(p,out var old) && old.Inventory==runInventoryId && old.Until>now) return old.Stock;
        var stock=Snapshot(g,runInventory,p);
        if(stock!=null) kitCache[p]=(runInventoryId,now+75,stock);
        return stock;
    }
    private void InitPreview(IRNSReloaded g) {
        previewEnabled=settings.ShowDps;
        textEntryAsset=g.ExecuteCodeFunction("asset_get_index",[new RValue("obj_text_entry_box")])??new RValue(-1);
        try {
            foreach(var root in new[]{Path.GetDirectoryName(Environment.ProcessPath),Environment.CurrentDirectory,AppContext.BaseDirectory}) {
                if(root==null || !File.Exists(Path.Combine(root,"Data","Descriptions_Move.csv"))) continue;
                templates=KitDps.ReadTemplates(Path.Combine(root,"Data"));
                break;
            }
        } catch(Exception e) { StatWarning("kit templates",e); }
        bool ok=g.ScriptFindId("scr_infodraw_get_item_desc")>=100000 &&
            g.addScriptHook("scr_infodraw_get_item_desc",PreviewDescription,out previewHook);
        JoinLog($"kit dps hook={ok} templates={templates.Count}");
    }
    private static double Datum(RValue* row,int index) {
        var v=Cell(row,index);
        return v==null?0:v->ToDouble();
    }
    private Attack? ReadAttack(IRNSReloaded g,int id,int rank) {
        if(attackData.TryGetValue((id,rank),out var cached) && (!cached.Potion || cached.Permanent==settings.LongPotions)) return cached;
        RValue* Table(string field)=>Cell(Cell(g.FindGlobalValue(field),id),rank);
        var keyCell=Cell(Table("itemData"),0);
        if(keyCell==null || keyCell->Type!=RValueType.String) return null;
        string key=g.GetString(keyCell);
        if(!key.StartsWith("mv_") && !key.StartsWith("it_") && !key.StartsWith("pt_")) return null;
        var hb=Table("itemHitbox"); var cd=Table("itemCd"); var stat=Table("itemStat");
        if(!key.StartsWith("pt_") && (Cell(hb,4)==null || Cell(cd,2)==null)) return null;
        var stats=new double[25];
        stats[23]=Datum(stat,23);
        stats[24]=Datum(stat,24);
        for(int k=2;k<8;k++) stats[k]=Datum(stat,k);
        return attackData[(id,rank)]=new Attack(key,Math.Max(0,Datum(hb,4)),Math.Max(0,Datum(cd,2)),
            Math.Max(0,Datum(cd,1)),Math.Clamp((int)Datum(hb,5),1,100),Datum(hb,11),
            Datum(hb,17),Datum(hb,18),Datum(hb,9),Math.Max(1,(int)Datum(cd,6)),
            templates.GetValueOrDefault(key,""),stats,Datum(hb,19),(int)Datum(hb,10),Datum(hb,8),(int)Datum(cd,0),HiddenMs:Datum(cd,3),D:Datum(hb,20),Permanent:key.StartsWith("pt_") && settings.LongPotions);
    }
    private bool LoadKit(IRNSReloaded g,PlayerSnapshot snap,out Attack[] current,out List<string> keys) {
        current=[];
        keys=[];
        if(snap.Ranks==null || snap.Rows[1].Length!=4) return false;
        List<Attack> kit=[];
        for(int i=1;i<=3;i++) for(int j=0;j<snap.Rows[i].Length;j++) {
            int item=(int)snap.Rows[i][j],lv=(int)snap.Ranks[i][j];
            var skill=ReadAttack(g,item,lv);
            if(i==3 && skill?.Potion!=true) continue;
            if(skill==null || i==1 && skill.Slot!=j) {
                if(previewLog++<8) JoinLog($"kit dps missing row={i} slot={j} id={item} lv={lv} key={skill?.Key}");
                return false;
            }
            kit.Add(skill);
            keys.Add($"{item}.{lv}"+(skill.Permanent?"p":""));
        }
        kit[0]=kit[0] with { Gold=Math.Max(0,snap.Gold) };

        current=kit.ToArray();
        return true;
    }
    private readonly Dictionary<int,(int Inventory,long Until,PartyKit Kit)> partyPreviews=[];
    private PartyKit? PartyForPreview(IRNSReloaded g,int p) {
        if((!previewOptions.Allies && !previewOptions.Outgoing) || runInventory==null || g.utils.GetNumPlayers()<2) return null;
        long now=Environment.TickCount64;
        if(partyPreviews.TryGetValue(p,out var seen) && seen.Inventory==runInventoryId && seen.Until>now) return seen.Kit;
        List<Attack[]> members=[];
        List<string> ids=[];
        for(int other=0;other<Math.Min(PartyLayout.Current.Slots,g.utils.GetNumPlayers());other++) {
            if(other==p || PreviewStock(g,other,now) is not {} stock ||
                !LoadKit(g,stock,out var kit,out var keys)) continue;
            double factor=g.ExecuteScript("scr_player_levelmult_calc",runInventory,runInventory,[new RValue((double)other)])?.ToDouble()??1;
            if(factor<=0 || !double.IsFinite(factor)) factor=1;
            kit[0]=kit[0] with {LevelFactor=factor};
            ids.Add(ForecastQueue.BuildKey(string.Join(',',keys),kit));
            members.Add(kit);
        }
        var party=new PartyKit(string.Join('|',ids),members.ToArray());
        partyPreviews[p]=(runInventoryId,now+250,party);
        return party;
    }
    private string KitHint(IRNSReloaded g,CInstance* s,int id,int rank) {
        if(runInventory==null || s==null || id<0 || rank<0 || g.utils.GetNumPlayers()<1 ||
           g.ExecuteCodeFunction("instance_exists",[new RValue((double)runInventoryId)])?.ToBool()!=true) return "";
        var offer=ReadAttack(g,id,rank);
        if(offer==null || offer.Permanent && offer.Key=="pt_fire") return "";
        int p=LocalShopPlayer(g,runInventory);
        if(!coopLobby.IsReady && g.utils.GetNumPlayers()>1) {
            int who=FieldInt(g,s,offer.Slot>=0?"myPlayerId":"playerId");
            if(who>=0 && who<g.utils.GetNumPlayers()) p=who;
        }
        if(!PartyLayout.Current.Contains(p) || p>=g.utils.GetNumPlayers()) return "";
        int row=(int)PlayerSelection(g,runInventory,"highlightRow",p);
        if(nativeChestOpen && row!=PartyLayout.Current.Loot(p) && offer.Slot<0 && ReadOfferRow(g,runInventory,ChestRow)?.Contains((long)id)==true) row=ChestRow;

        var cacheKey=(p,id,rank,row);
        long now=Environment.TickCount64;
        if(recentHints.TryGetValue(cacheKey,out var hint) && hint.Until>now) return hint.Text;
        if(PreviewStock(g,p,now) is not {Ranks:not null} snap || snap.Rows[1].Length!=4) return "";
        if(!LoadKit(g,snap,out var current,out var keys)) return "";
        bool held=offer.Slot<0 && row!=ChestRow && row!=StoreRow && snap.Rows[offer.Potion?3:2].Contains((long)id);
        if(offer.Slot==0) offer=offer with {Gold=current[0].Gold};
        var next=KitDps.Equip(current,offer,held);
        var party=PartyForPreview(g,p);
        Projection? Predict(string signature,Attack[] actions)=>predictions.Get(signature,actions,previewOptions,party:party);
        string offerKey=$"{id}.{rank}"+(offer.Permanent?"p":"");
        bool ownSkill=offer.Slot>=0 && keys[offer.Slot]==offerKey;
        var before=Predict(string.Join(',',keys),current);
        if(offer.Slot>=0) keys[offer.Slot]=offerKey;
        else if(!held) keys.Add(offerKey);
        var signature=string.Join(',',keys);
        var after=Predict(signature,next);
        if(held) {
            // Compare against removing one copy, retaining the other stacks.
            int slot=keys.LastIndexOf(offerKey);
            if(slot<4) return "";
            keys.RemoveAt(slot);
            before=Predict(string.Join(',',keys),current.Where((_,i)=>i!=slot).ToArray());
        }
        var move=ownSkill?predictions.Get(signature,next,previewOptions,offer.Slot,party):null;
        if(before==null || after==null || ownSkill && move==null) { refreshForecast=true; return ""; }
        double level=g.ExecuteScript("scr_player_levelmult_calc",s,s,[new RValue((double)p)])?.ToDouble()??1;
        if(level<=0 || !double.IsFinite(level)) level=1;
        if(!double.IsFinite(after.Dps) || !double.IsFinite(before.Dps)) return "";
        string text=KitDps.PreviewLabel(offer,before,after,move,level,previewOptions.Outgoing);
        if(offer.Potion && potionLog++<20)
            JoinLog($"DPS potion={offer.Key} rank={rank} held={held} row={row} delta={after.Dps-before.Dps:F1}");
        if(previewLog++<12) JoinLog($"kit dps p={p} offer={offer.Key} held={held} level={level} {text}");
        if(recentHints.Count>128) recentHints.Clear();
        recentHints[cacheKey]=(now+150,text);
        return text;
    }
    private RValue* PreviewDescription(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        var ret=previewHook!.OriginalFunction(s,o,r,n,a);
        if(ret==null || ret->Type!=RValueType.String || n<1 || gameRef?.TryGetTarget(out var g)!=true) return ret;
        try {
            PotionText(g!,ret,(int)a[0]->ToLong(-1));
            if(n<2 || !previewEnabled)return ret;
            string text=KitHint(g!,s,(int)a[0]->ToLong(-1),(int)a[1]->ToLong(-1));
            if(text.Length==0) return ret;
            // Let GameMaker concatenate so the localized text never passes through ANSI.
            var length=g!.ExecuteCodeFunction("string_length",[*ret]);
            if(length!=null && g.ExecuteCodeFunction("string_insert",[new RValue("\n"+text),*ret,
               new RValue(length.Value.ToDouble()+1)]) is {Type:RValueType.String} joined) *ret=joined;
        } catch(Exception e) { StatWarning("kit dps",e); }
        return ret;
    }
}
