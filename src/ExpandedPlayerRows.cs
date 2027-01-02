using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    // The published and local RNSReloaded builds expose different array iterators.
    // Use the indexed API shared by both.
    private static RValue[] CopyEntries(RValue value) {
        if(value.Type!=RValueType.Array) return [];
        var entries=new RValue[value.ArrayLength()];
        for(int i=0;i<entries.Length;i++) {
            var entry=value.Get(i);
            if(entry==null) throw new InvalidOperationException($"Missing array entry {i}");
            entries[i]=*entry;
        }
        return entries;
    }

    private IHook<ScriptDelegate>? expandedWeaponsHook,expandedPlaceHook;
    private void InitExpandedRows(IRNSReloaded g) {
        g.addScriptHook("scr_itemsys_getposx",PartyX,out partyXHook);
        g.addScriptHook("scr_itemsys_getposy",PartyY,out partyYHook);
        g.addScriptHook("scr_itemsys_is_player_row",IsPartyRow,out partyRowHook);
        if(!g.addScriptHook("scr_itemsys_place_item_in_row",PlaceExpandedItem,out expandedPlaceHook))
            JoinLog("expanded item placement hook unavailable");
        if(!g.addScriptHook("scr_itemsys_create_defweapon",ExpandedDefaultWeapons,out expandedWeaponsHook))
            JoinLog("expanded weapon hook unavailable");
    }
    private RValue* ExpandedDefaultWeapons(CInstance* s,CInstance* o,RValue* result,int n,RValue** args) {
        if(n<2 || gameRef?.TryGetTarget(out var g)!=true || !ExpandedRowsEnabled(g!))
            return expandedWeaponsHook!.OriginalFunction(s,o,result,n,args);
        long row=args[1]->ToLong(-1);
        if(row<7 || row>=7+PartyLayout.Current.Slots) return expandedWeaponsHook!.OriginalFunction(s,o,result,n,args);
        var replacement=new RValue((double)(row+PartyLayout.Current.Slots-4));
        RValue** copy=stackalloc RValue*[n];
        for(int i=0;i<n;i++) copy[i]=args[i];
        copy[1]=&replacement;
        return expandedWeaponsHook!.OriginalFunction(s,o,result,n,copy);
    }
    private static bool ExpandedRowsEnabled(IRNSReloaded g) {
        var max=Cell(g.FindGlobalValue("playerMax"),0);
        return max!=null && max->ToLong()>4;
    }
    private RValue* PlaceExpandedItem(CInstance* s,CInstance* o,RValue* result,int n,RValue** a) {
        if(s==null || n<2 || gameRef?.TryGetTarget(out var g)!=true || !ExpandedRowsEnabled(g!))
            return expandedPlaceHook!.OriginalFunction(s,o,result,n,a);
        int row=(int)a[1]->ToLong(-1);
        var size=Cell(g!.FindValue(s,"rowSize"),row);
        bool loot=row>=3+2*PartyLayout.Current.Slots && row<3+3*PartyLayout.Current.Slots;
        if(size==null || loot==(row is >=11 and <=14))
            return expandedPlaceHook!.OriginalFunction(s,o,result,n,a);
        double before=size->ToDouble();

        var slots=Cell(g!.FindValue(s,"slots"),row);
        if(slots==null || slots->Type!=RValueType.Array)
            return expandedPlaceHook!.OriginalFunction(s,o,result,n,a);
        bool available=false;
        for(int i=0;i<slots->ArrayLength();i++) {
            var square=Cell(Cell(slots,i),1);
            if(square!=null && square->ToLong(-1)<0) {available=true;break;}
        }
        if(!available) { if(result!=null) *result=new RValue(-1.0); return result; }
        // The native code adds to rowSize for its old loot rows 11–14.
        // Compensate before placement so it never scans past weapon slots.
        *size=new RValue(loot?before+1:Math.Max(0,before-1));
        var ret=expandedPlaceHook!.OriginalFunction(s,o,result,n,a);
        size=Cell(g!.FindValue(s,"rowSize"),row);
        if(size!=null && !loot) *size=new RValue(before);
        return ret;
    }
    // Several independent UI and economy arrays are initialized before the
    // room constructor reads playerMax. Extend them before creating players.
    private static RValue CopySlot(RValue value) =>
        value.Type==RValueType.Array ? new RValue(CopyEntries(value).Select(CopySlot).ToArray()) : value;
    private void ExpandLootTable(IRNSReloaded g,int width) {
        var table=g.FindGlobalValue("lootAmount");
        if(table==null || table->Type!=RValueType.Array || table->ArrayLength()<5 || table->ArrayLength()>width) return;
        var native=*table->Get(4);
        for(int i=table->ArrayLength();i<=width;i++) table->ArrayPush([native]);
        JoinLog($"chest party table entries={table->ArrayLength()} max={width}");
    }
    // scr_allyremove_swap reads both [team][player][move] arrays even for
    // players who never bought a gem. Initialize the rows before any spawn,
    // while the last native row still contains the game's own defaults.
    private void ExpandWeaponTables(IRNSReloaded g,int width) {
        foreach(string name in new[]{"weapTypeHbId","weapTypeElm"}) {
            var allies=Cell(g.FindGlobalValue(name),0);
            int count=allies!=null && allies->Type==RValueType.Array ? allies->ArrayLength() : 0;
            var template=Cell(allies,count-1);
            if(count>width) continue;
            if(count<4 || template==null || template->Type!=RValueType.Array || template->ArrayLength()<4) {
                JoinLog($"weapon table unavailable {name} rows={count}");
                continue;
            }
            // ArrayPush can relocate its entries. Never keep a pointer to
            // the old row, and don't share one player's gem array with another.
            var defaults=*template;
            for(int p=count;p<=width;p++) allies->ArrayPush([CopySlot(defaults)]);
            JoinLog($"weapon table {name} rows={count}->{allies->ArrayLength()}");
        }
    }

    private void PrepareExpandedGlobals(IRNSReloaded g) {
        var cap=Cell(g.FindGlobalValue("playerMax"),0);
        var limit=g.FindGlobalValue("playerLimit");
        var clients=g.FindGlobalValue("clientPlBin");
        if(expandedPlaceHook==null || expandedWeaponsHook==null || cap==null || limit==null || clients==null || clients->Type!=RValueType.Array) return;
        int width=Math.Clamp(clients->ArrayLength(),4,PartyLayout.MaxSlots);
        if(!SetRowConstants(width)) return;
        // Native itemTransformUpdate reads lootAmount[playerMax] on every chest.
        ExpandLootTable(g,width);
        var hp=g.FindGlobalValue("multiplayerHpMult");
        if(hp!=null && hp->Type==RValueType.Array && hp->ArrayLength()==5) {
            double four=hp->Get(4)->ToDouble(),delta=four-hp->Get(3)->ToDouble();
            JoinLog($"party health base={four} extra={delta}");
            for(int n=5;n<=width;n++) hp->ArrayPush([new RValue(four+(n-4)*delta)]);
        }
        PartyLayout.Current=new PartyLayout(width);
        *cap=new RValue((double)width);
        *limit=new RValue((double)LobbyLimit);
        JoinLog($"allocated party width={width}");
        ExpandWeaponTables(g,width);
        foreach(var name in new[]{
            "player","playerBaseStat","playerCharId","playerColor","playerColorBase",
            "playerColorBlur","playerColorDark","playerColorFade","playerColorSat","playerGcdLastClicked",
            "playerGcdLength","playerGcdStart","playerHp","playerImmune","playerKO",
            "playerMarker","playerMiniColor","playerMiniSpr","playerMiniSubimg","playerName",
            "playerNameSc","playerNameShort","playerPainguardRatio","playerPainshareRatio","playerPhaseAlpha",
            "playerRemove","playerSpecialFlags","playerStat","playerTargetType","hbProcDelay",
            "hbsFrameCount","hbsDamageCount","hbsBuffCount","hbsDebuffCount","hbLastUsed",
            "hbQueuedId","hotbar","playerPaletteId","playerColorHb0","playerColorHb1",
            "playerDamage","playerDamageSingle","itemProcSoundLast","inputP2I",
        }) {
            var outer=g.FindGlobalValue(name);
            if(outer==null || outer->Type!=RValueType.Array) continue;
            if(outer->ArrayLength()!=2) continue;
            var allies=Cell(outer,0);
            if(allies==null || allies->Type!=RValueType.Array || allies->ArrayLength()!=5) continue;
            for(int i=5;i<=width;i++) allies->ArrayPush([CopySlot(*allies->Get(4))]);
        }
        foreach(var name in new[]{"uiCharX","uiCharY","uiCharAlpha","bfCharAlpha","effCharAlpha","hbNumberAlpha","inputS2I","playerLv","playerGold","playerExp","playerExpNext",
            "playerDpsMaxMT","playerDpsMaxST","playerDamageMax","playerTrinket","playerRing","inputP2I",
            "hbAutoOn","plThornFaded","plThornGood","plThornActive"}) {
            var array=g.FindGlobalValue(name);
            if(array==null || array->Type!=RValueType.Array || array->ArrayLength()!=4) continue;
            var prototype=*array->Get(3);

            for(int i=4;i<width;i++)
                array->ArrayPush([CopySlot(prototype)]);
        }
    }
    // The constructor builds four-wide groups even when playerMax is larger.
    // Reshape while the inventory is empty, before any character is spawned.
    private bool EnsurePlayerRows(IRNSReloaded g,CInstance* inv) {
        var count=Cell(g.FindGlobalValue("playerMax"),0);
        int width=PartyLayout.Current.Slots;
        if(count==null || width<=4 || count->ToLong()!=width) return false;
        var existing=g.FindValue(inv,"slots");
        if(existing!=null && existing->Type==RValueType.Array && existing->ArrayLength()==PartyLayout.Current.RowCount) return true;
        string[] names=["slots","rowDrawLayer","rowDrawSlot","rowSize","rowSlotSc","rowSpriteSc"];
        var arrays=new nint[names.Length];
        for(int i=0;i<names.Length;i++) {
            var array=g.FindValue(inv,names[i]);
            if(array==null || array->Type!=RValueType.Array) return false;
            if(array->ArrayLength()==PartyLayout.Current.RowCount && i==0) return true;
            if(array->ArrayLength()!=19) return false;
            arrays[i]=(nint)array;
        }
        if(g.utils.GetNumPlayers()!=0) return false;
        foreach(var key in new[]{"mouse_focus_p","highlightRow","highlightSlot","highlightRowOld","highlightSlotOld"}) {
            var arr=g.FindValue(inv,key);
            if(arr==null || arr->Type!=RValueType.Array || arr->ArrayLength() is <4 or >5) continue;
            while(arr->ArrayLength()<width) { int len=arr->ArrayLength(); arr->ArrayPush([CopySlot(*arr->Get(3))]); if(arr->ArrayLength()<=len) return false; }
        }
        var sizes=(RValue*)arrays[3];
        if(sizes->Get(3)->ToLong()!=1 || sizes->Get(7)->ToLong()!=4 || sizes->Get(18)->ToLong()!=Number(g,"potionSlotCount")) return false;
        var data=new RValue[names.Length][];
        for(int i=0;i<names.Length;i++) {
            var arr=(RValue*)arrays[i];
            var old=CopyEntries(*arr);
            var expanded=new RValue[PartyLayout.Current.RowCount];
            Array.Copy(old,expanded,3);
            for(int group=0;group<4;group++) {
                var source=old[3+group*4+3];
                for(int p=0;p<width;p++) {
                var template=source;
                if(i==0) {
                    if(template.Type!=RValueType.Array) return false;
                    var slots=new List<RValue>();
                    foreach(var value in CopyEntries(template)) {
                        var slot=value;
                        if(slot.Type!=RValueType.Array || slot.ArrayLength()<2) return false;
                        var copy=CopyEntries(slot);
                        copy[1]=new RValue(-1.0);
                        slots.Add(new RValue(copy));
                    }
                    template=new RValue(slots.ToArray());
                }
                expanded[3+group*width+p]=template;
                }
            }
            data[i]=expanded;
        }
        for(int i=0;i<arrays.Length;i++) *(RValue*)arrays[i]=new RValue(data[i]);
        var slotsArray=g.FindValue(inv,"slots");
        var dx=g.FindValue(inv,"slotCharOffsetX");
        var dy=g.FindValue(inv,"slotCharOffsetY");
        for(int p=0;p<width;p++) for(int i=0;i<4;i++) {
            var slot=Cell(Cell(slotsArray,3+width+p),i);
            var x=Cell(dx,i); var y=Cell(dy,i);
            var xdest=Cell(slot,2); var ydest=Cell(slot,3);
            if(x!=null && y!=null && xdest!=null && ydest!=null) { *xdest=*x; *ydest=*y; }
        }
        JoinLog("reshaped native inventory into expanded rows");
        return true;
    }
}
