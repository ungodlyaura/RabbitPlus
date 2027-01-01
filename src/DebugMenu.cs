using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private static readonly string[] debugLabels=["Health","Max health","Money","EXP","Level","Game speed",
        "Add item","Remove item","Primary","Secondary","Special","Defensive","Stage","Current stage room"];
    private int[] debugKeys=[];
    private int debugHeld=-1;
    private long debugRepeat;
    private int DebugCurrent(IRNSReloaded g,DebugRow row) {
        if(row<DebugRow.Speed) return DebugNumber(DebugStat(g,row));
        if(row==DebugRow.Speed) return debugSpeed;
        if(row==DebugRow.Stage) return debugRoute?.Hall??-1;
        if(row==DebugRow.Room) return debugRoute?.Position??-1;
        if(row is >=DebugRow.Primary and <=DebugRow.Defensive &&
           ReadOfferRow(g,runInventory,PartyLayout.Current.Weapon(0)) is { Length:4 } skills) return (int)skills[row-DebugRow.Primary];
        return -1;
    }
    private void DebugSelect(IRNSReloaded g) {
        debugOptions=debugRow>=DebugRow.Add?DebugChoices(g):[];
        int current=DebugCurrent(g,debugRow);
        debugValue=debugRow>=DebugRow.Add?Math.Max(0,Array.FindIndex(debugOptions,x=>x.Value==current)):current;
    }
    private void DebugAdjust(IRNSReloaded g,int by) {
        if(debugRow>=DebugRow.Add) {
            if(debugOptions.Length>0) debugValue=((debugValue+by)%debugOptions.Length+debugOptions.Length)%debugOptions.Length;
            return;
        }
        if(debugValue<0) return;
        var (min,max,step)=debugRow switch {
            DebugRow.Hp=>(1,Math.Max(1,DebugNumber(DebugStat(g,DebugRow.MaxHp))),1),
            DebugRow.MaxHp=>(1,99,1),
            DebugRow.Gold or DebugRow.Exp=>(0,999999,1),
            DebugRow.Level=>(1,999,1),
            _=>(25,300,5)
        };
        debugValue=Math.Clamp(debugValue+by*step,min,max);
    }

    private void DebugPanel(IRNSReloaded g) {
        bool Press(int k)=>g.ExecuteCodeFunction("keyboard_check_pressed",[(double)k])?.ToBool()==true;
        try {
            bool toggle=Press(119);
            if(!debugOpen && !toggle && debugInventory<0) return;
            if(debugInventory>=0 && !DebugSolo(g)) { ResetDebug(g); return; }
            if(!debugOpen && !toggle) return;
            if(previewMenu || (textEntryAsset.Type==RValueType.Ref || textEntryAsset.ToLong(-1)>=0) &&
               g.ExecuteCodeFunction("instance_exists",[textEntryAsset])?.ToBool()==true) {
                debugApply=debugOpen=false;
                return;
            }
            if(toggle) {
                if(debugOpen) { debugOpen=debugApply=false; return; }
                var used=KeyboardBindings(g);
                if(used.Contains(119)) return;
                debugKeys=new[]{49,50,51,52,53,54,55,56,57,117,118,120,122}.Where(x=>!used.Contains(x)).Take(8).ToArray();
                if(debugKeys.Length!=8) return;
                debugInventory=runInventoryId;
                if(!DebugSolo(g) || Snapshot(g,runInventory,0)?.Rows[1].Length!=4) { ResetDebug(g); return; }
                debugHeld=-1;
                debugOpen=true;
                MarkAssisted("debug menu opened");
                debugMessage="";
                debugRow=DebugRow.Hp;
                DebugSelect(g);
            } else if(!debugApply) {
                int action=Array.FindIndex(debugKeys,Press);
                long now=Environment.TickCount64;
                if(action>=0) {
                    debugHeld=action is >=2 and <=5?action:-1;
                    debugRepeat=now+350;
                } else if(debugHeld>=0) {
                    if(g.ExecuteCodeFunction("keyboard_check",[(double)debugKeys[debugHeld]])?.ToBool()!=true) debugHeld=-1;
                    else if(now>=debugRepeat) { action=debugHeld;debugRepeat=now+60; }
                }
                if(action>=0) debugMessage="";
                switch(action) {
                    case 0: case 1:
                        int length=debugLabels.Length;
                        debugRow=(DebugRow)(((int)debugRow+(action==0?-1:1)+length)%length);
                        DebugSelect(g);
                        break;
                    case 2: case 3: case 4: case 5:
                        DebugAdjust(g,action switch {2=>-1,3=>1,4=>-10,_=>10});
                        break;
                    case 6: debugApply=debugValue>=0; break;
                    case 7: debugTrip=null;debugMessage="Travel cancelled";break;
                }
            }
            DrawDebug(g);
        } catch(Exception ex) { ResetDebug(g); StatWarning("debug panel",ex); }
    }

    private void DrawDebug(IRNSReloaded g) {
        RValue? Call(string name,params RValue[] args)=>g.ExecuteCodeFunction(name,args);
        double width=Call("display_get_gui_width")?.ToDouble()??1920,height=Call("display_get_gui_height")?.ToDouble()??1080;
        double scale=Math.Min(width/1600,height/900);
        var color=Call("draw_get_color"); var alpha=Call("draw_get_alpha");
        var font=Call("draw_get_font"); var align=Call("draw_get_halign"); var vertical=Call("draw_get_valign");
        if(scale<=0 || color==null || alpha==null || font==null || align==null || vertical==null) return;
        const int gold=0x8EDFFF,white=0xFFF6F1,dim=0xD2BEB6,green=0xB3E893;
        double left=width-775*scale,top=(height-816*scale)/2;
        void Box(int x,int y,int w,int h,int tint) {
            Call("draw_set_color",tint);
            DrawRectangle(g,left+x*scale,top+y*scale,left+(x+w)*scale,top+(y+h)*scale,false);
        }
        void Text(string text,int x,int y,int size,int tint,int maxWidth) {
            if(text.Length==0) return;
            if(!menuText.TryGetValue(text,out var value)) menuText[text]=value=new RValue(text);
            double w=Call("string_width",value)?.ToDouble()??1,h=Call("string_height",value)?.ToDouble()??1;
            double factor=scale*Math.Min(maxWidth/Math.Max(1,w),size/Math.Max(1,h));
            Call("draw_set_color",tint);
            Call("draw_text_transformed",left+x*scale,top+y*scale,value,factor,factor,0.0);
        }
        string Key(int i)=>"["+PanelKey(debugKeys[i])+"]";
        var skills=ReadOfferRow(g,runInventory,PartyLayout.Current.Weapon(0));
        var data=g.FindGlobalValue("itemData");
        try {
            Call("draw_set_halign",0.0);Call("draw_set_valign",0.0);
            if(hintFont.Type==RValueType.Ref || hintFont.ToLong(-1)>=0) Call("draw_set_font",hintFont);
            Call("draw_set_alpha",.97);
            Box(0,0,750,816,0x281A17);
            Text("Solo debug",26,15,33,gold,290);
            Text("Live game    [F8] Close",403,21,22,dim,320);
            Text("Change",33,65,22,dim,204);
            Text("Now",266,65,22,dim,131);
            Text("Set to",422,65,22,dim,290);
            for(int i=0;i<debugLabels.Length;i++) {
                int y=96+41*i;
                var row=(DebugRow)i;
                bool selected=row==debugRow;
                Box(20,y,710,38,selected?0x694439:0x402E29);
                if(selected) Box(20,y,4,38,gold);
                Text(debugLabels[i],33,y+6,24,selected?gold:white,221);
                string current=row switch {
                    DebugRow.Add or DebugRow.Remove=>"",
                    DebugRow.Stage=>debugRoute is {} r?r.Halls[r.Hall]:"-",
                    DebugRow.Room=>debugRoute is {} h?$"{h.Position+1}  {(NotchType)h.Rooms[h.Position].Type}":"-",
                    >=DebugRow.Primary and <=DebugRow.Defensive=>skills is {Length:4}?
                        DebugSkill(DebugKey(g,data,(int)skills[row-DebugRow.Primary])):"-",
                    DebugRow.Speed=>debugSpeed+"%",
                    _=>DebugCurrent(g,row) is >=0 and var v?v.ToString():"-"
                };
                Text(current,266,y+6,24,dim,140);
                if(!selected) continue;
                string value=row>=DebugRow.Add
                    ?debugOptions.Length>0?debugOptions[debugValue].Label:"No choices"
                    :debugValue<0?"Unavailable":debugValue+(row==DebugRow.Speed?"%":"");
                Text(value,422,y+6,24,green,295);
            }
            string status=debugTrip!=null?"Next exit   "+debugTrip.Label:debugMessage.Length>0?debugMessage:
                debugRow>=DebugRow.Add && !DebugFree(g)?"Finish the room and close other menus first.":
                debugRow>=DebugRow.Stage?"Travel takes effect at the next exit.":"Changes apply to this run.";
            Text(status,30,680,24,green,688);
            Text($"{Key(0)} Up    {Key(1)} Down    {Key(2)} -    {Key(3)} +    {Key(4)} -10    {Key(5)} +10",30,728,23,white,690);
            Text($"{Key(6)} Apply      {Key(7)} Cancel travel",30,766,23,gold,690);
        } finally {
            Call("draw_set_color",color.Value);Call("draw_set_alpha",alpha.Value);
            Call("draw_set_font",font.Value);Call("draw_set_halign",align.Value);Call("draw_set_valign",vertical.Value);
        }
    }
}
