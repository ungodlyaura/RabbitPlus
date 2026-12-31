using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private bool refreshForecast;
    private string lastForecastShop="";
    private int warmType=-1, warmIndex;
    private long[] warmIds=[];
    private string warmKey="", inventoryLabel="";
    private long nextKitPoll, labelUntil;
    private Attack[] warmKit=[];
    private PartyKit? warmParty;

    // Put confirmed offers first even when the host sends them after room creation.
    private void PrioritizeForecast(IEnumerable<long> offers) {
        if(!previewEnabled || !lootRoom) return;
        warmIds=offers.Concat(warmIds.Skip(warmIndex)).Where(id=>id>=0).Distinct().ToArray();
        warmIndex=0;
    }

    private long lastPriceLevel=-1;
    private string shopGemKey="";
    private int shopGemIndex;
    private readonly List<(int Id,Attack Move)> shopGems=[];
    // The store squares are generic gems. The native description resolves their
    // class-specific move ID only on hover. Warm the whole class, including rerolls.
    private void WarmShopGems(IRNSReloaded g,PlayerSnapshot stock,Attack[] kit,List<string> keys,string key,PartyKit? party) {
        string identity=$"{ForecastQueue.BuildKey(key,kit)}|{previewOptions}|{party?.Signature}";
        if(identity!=shopGemKey) {
            shopGemKey=identity;
            shopGemIndex=0;
            shopGems.Clear();
            var seen=new HashSet<int>();
            for(int slot=0;slot<4;slot++) {
                int equipped=(int)stock.Rows[1][slot];
                string prefix=string.Join("_",kit[slot].Key.Split('_').Take(3))+"_";
                // Each skill has seven consecutive IDs, including base and Diamond.
                for(int id=Math.Max(0,equipped-6);id<=equipped+6;id++) {
                    if(id==equipped || ReadAttack(g,id,0) is not {} move || move.Slot!=slot ||
                       !move.Key.StartsWith(prefix,StringComparison.Ordinal) || move.Key.EndsWith("_diamond") || !seen.Add(id)) continue;
                    shopGems.Add((id,move));
                }
            }
            JoinLog($"DPS shop warmup open={shopOpen} gems={shopGems.Count} kit={key}");
        }
        while(shopGemIndex<shopGems.Count && predictions.Busy<5) {
            var (id,move)=shopGems[shopGemIndex++];
            var signature=keys.ToArray();
            signature[move.Slot]=$"{id}.0";
            var offer=move.Slot==0?move with {Gold=kit[0].Gold}:move;
            predictions.Get(string.Join(',',signature),KitDps.Equip(kit,offer,false),previewOptions,party:party);
        }
    }
    private void ForecastStep(IRNSReloaded g) {
        long now=Environment.TickCount64;
        // Native descriptions persist on the tiles even after the worker finishes.
        if(refreshForecast && predictions.Busy==0) {
            refreshForecast=false;
            recentHints.Clear();
            if(lootRoom || nativeChestOpen || displayedPage!=null) {
                refreshLootInfo=true;
                refreshedLootInfo.Clear();
            }
            var displays=g.FindValue(runInventory,"infoDisplay");
            if(displays!=null && displays->Type==RValueType.Array) {
                for(int j=0;j<displays->ArrayLength();j++) {
                    var display=displays->Get(j);
                    if(display!=null && display->Type==RValueType.Object && display->Object!=null)
                        g.ExecuteScript("scr_infoviewob_nodata",display->Object,runInventory,[]);
                }
                g.ExecuteScript("scr_itemsys_update_info",runInventory,runInventory,[]);
            }
        }
        if(!previewEnabled || g.utils.GetNumPlayers()<1) { inventoryLabel=""; return; }
        int p=LocalShopPlayer(g,runInventory);
        if(p is <0 or >3) { inventoryLabel=""; return; }
        var hidden=Cell(g.FindValue(runInventory,"playerInvHidden"),p);
        bool visible=hidden!=null && !hidden->ToBool();
        if(!visible) inventoryLabel="";
        if(!lootRoom && !visible && !shopOpen && !storeRoom) return;
        if(now>=nextKitPoll || lootRoom && warmType<0 || storeRoom && shopGemIndex<shopGems.Count && predictions.Busy<3) {
            nextKitPoll=now+125;
            if(PreviewStock(g,p,now) is not {} stock || !LoadKit(g,stock,out var kit,out var keys)) return;
            string key=string.Join(',',keys);
            var party=PartyForPreview(g,p);
            var projection=predictions.Get(key,kit,previewOptions,party:party);
            if(visible && projection!=null) {
                double level=g.ExecuteScript("scr_player_levelmult_calc",runInventory,runInventory,[new RValue((double)p)])?.ToDouble()??1;
                inventoryLabel=$"Estimated DPS  {projection.Dps*(level>0 && double.IsFinite(level)?level:1):0}";
                if(previewOptions.Outgoing && Math.Round(projection.AllyDps)>0)
                    inventoryLabel+=$"   +{projection.AllyDps:0} assist dps";
                labelUntil=now+300;
            }
            if(shopOpen || storeRoom) {
                if(lastPriceLevel!=stock.Level) {
                    lastPriceLevel=stock.Level;
                    recentHints.Clear();
                    refreshForecast=true;
                }
                WarmShopGems(g,stock,kit,keys,key,party);
                var offers=ReadShopOffers(g,runInventory);
                var ranks=ReadOfferRow(g,runInventory,StoreRow,2);
                if(offers!=null && ranks?.Length==offers.Length) {
                    bool waiting=projection==null;
                    int requested=0;
                    for(int j=0;j<offers.Length;j++) {
                        int id=(int)offers[j], rank=(int)ranks[j];
                        if(id<0 || rank<0 || ReadAttack(g,id,rank) is not {} offer) continue;
                        if(!offer.Potion && offer.Slot<0) continue;
                        var next=KitDps.Equip(kit,offer.Slot==0?offer with {Gold=kit[0].Gold}:offer,false);
                        var signature=new List<string>(keys);
                        string token=$"{id}.{rank}";
                        if(offer.Slot<0) signature.Add(token);
                        else signature[offer.Slot]=token;
                        requested++;
                        if(predictions.Get(string.Join(',',signature),next,previewOptions,party:party)==null) waiting=true;
                    }
                    string state=$"{ForecastQueue.BuildKey(key,kit)} offers={string.Join(',',offers)} ranks={string.Join(',',ranks)} requested={requested} waiting={waiting}";
                    if(state!=lastForecastShop) {
                        lastForecastShop=state;
                        JoinLog($"DPS shop p={p} kit={state} cached={predictions.Cached} busy={predictions.Busy}");
                        refreshForecast=true;
                    }
                }
            }
            if(!lootRoom) return;
            var type=g.FindGlobalValue("treasureTypeCurrent");
            int pool=type==null?-1:(int)type->ToLong(-1);
            if(pool<0) return;
            if(pool!=warmType || key!=warmKey || party?.Signature!=warmParty?.Signature) {
                warmIds=Pool(g).Where(id=>id>=0).Distinct().ToArray();
                if(warmIds.Length==0) return;
                warmType=pool; warmKey=key; warmParty=party; warmKit=kit; warmIndex=0;
                JoinLog($"DPS room pool={pool} offers={warmIds.Length} p={p}");
            }
        }
        // Leave space for visible offers and avoid a frame of bulk GameMaker reads.
        if(!lootRoom || warmType<0 || refreshForecast) return;
        for(int n=0;n<4 && warmIndex<warmIds.Length && predictions.Busy<5;n++) {
            int id=(int)warmIds[warmIndex++];
            if(ReadAttack(g,id,0) is {} offer)
                predictions.Get($"{warmKey},{id}.0",[..warmKit,offer],previewOptions,party:warmParty);
        }
    }
    private void DrawInventoryDps(IRNSReloaded g) {
        if(!previewEnabled || previewMenu || inventoryLabel.Length==0 || Environment.TickCount64>labelUntil) return;
        RValue? Call(string name,params RValue[] args)=>g.ExecuteCodeFunction(name,args);
        double w=Call("display_get_gui_width")?.ToDouble()??0,h=Call("display_get_gui_height")?.ToDouble()??0;
        var color=Call("draw_get_color"); var alpha=Call("draw_get_alpha");
        var font=Call("draw_get_font"); var align=Call("draw_get_halign"); var vertical=Call("draw_get_valign");
        if(w<=0 || h<=0 || color==null || alpha==null || font==null || align==null || vertical==null) return;
        try {
            Call("draw_set_halign",2.0); Call("draw_set_valign",0.0);
            if(hintFont.Type==RValueType.Ref || hintFont.ToLong(-1)>=0) Call("draw_set_font",hintFont);
            if(!menuText.TryGetValue(inventoryLabel,out var text)) menuText[inventoryLabel]=text=new RValue(inventoryLabel);
            double scale=Math.Min(w/1600,h/900);
            double size=26*scale/Math.Max(1,Call("string_height",text)?.ToDouble()??1);
            Call("draw_set_alpha",1.0);
            void Line(double offset,int tint) {
                Call("draw_set_color",tint);
                Call("draw_text_transformed",w-26*scale+offset,22*scale+offset,text,size,size,0.0);
            }
            Line(2*scale,0x211627); Line(0,0x8EDFFF);
        } finally {
            Call("draw_set_color",color.Value); Call("draw_set_alpha",alpha.Value);
            Call("draw_set_font",font.Value); Call("draw_set_halign",align.Value); Call("draw_set_valign",vertical.Value);
        }
    }
}
