using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private bool previewMenu;
    private RValue textEntryAsset;
    private readonly Dictionary<string,RValue> menuText=[];
    private readonly int[] panelKeys=[49,50,51,52,53,54,55,56,57];
    private static readonly int[] fightLengths=[5,10,15,20,30,45,60,90,120,180,240,300];
    private string closeKey=";";
    private long nextPanelRefresh;
    private string[] guidance=[];
    private static HashSet<int> KeyboardBindings(IRNSReloaded g) {
        HashSet<int> used=[];
        // scr_input_get_vkey takes the keyboard bindings from input row 8.
        var row=Cell(g.FindGlobalValue("playerInputKeybind"),8);
        if(row!=null && row->Type==RValueType.Array) {
            int n=Math.Min(row->ArrayLength(),256);
            for(int k=0;k<n;k++) used.Add((int)row->Get(k)->ToLong(-1));
        }
        return used;
    }
    private static string PanelKey(int key)=>key>=112?"F"+(key-111):((char)key).ToString();
    private void PreviewPanel(IRNSReloaded g) {
        bool Press(int k)=>g.ExecuteCodeFunction("keyboard_check_pressed",[new RValue((double)k)])?.ToBool()==true;
        bool semi=Press(186),fallback=Press(121);
        if(!previewMenu && !semi && !fallback) return;
        if((textEntryAsset.Type==RValueType.Ref || textEntryAsset.ToLong(-1)>=0) &&
           g.ExecuteCodeFunction("instance_exists",[textEntryAsset])?.ToBool()==true) {
            previewMenu=false;
            return;
        }
        if(semi || fallback) {
            var used=KeyboardBindings(g);
            if(!previewMenu && used.Contains(semi?186:121)) return;
            if(previewMenu) {previewMenu=false;return;}
            closeKey=semi?";":"F10";
            var keys=new[]{49,50,51,52,53,54,55,56,57,117,118,119,120,122}.Where(x=>!used.Contains(x)).Take(panelKeys.Length).ToArray();
            if(keys.Length<panelKeys.Length) return;
            keys.CopyTo(panelKeys,0);
            previewMenu=true;
            nextPanelRefresh=0;
        } else {
            var prior=previewOptions;
            bool enabled=previewEnabled;
            if(Press(panelKeys[8]) && normalizeReady) {
                settings.NormalizeInput=!settings.NormalizeInput;
                inputChoice.Reset();
                settings.Save();
                JoinLog($"normalize keyboard/controller enabled={settings.NormalizeInput}");
            }
            if(Press(panelKeys[0])) previewEnabled=!previewEnabled;
            if(Press(panelKeys[1])) previewOptions=previewOptions with {Targets=Math.Max(1,previewOptions.Targets-1)};
            if(Press(panelKeys[2])) previewOptions=previewOptions with {Targets=Math.Min(8,previewOptions.Targets+1)};
            if(Press(panelKeys[3])) previewOptions=previewOptions with {Defensive=!previewOptions.Defensive};
            int index=Array.IndexOf(fightLengths,previewOptions.Seconds);
            if(Press(panelKeys[4]) && index>0) previewOptions=previewOptions with {Seconds=fightLengths[index-1]};
            if(Press(panelKeys[5]) && index<fightLengths.Length-1) previewOptions=previewOptions with {Seconds=fightLengths[index+1]};
            if(Press(panelKeys[6])) previewOptions=previewOptions with {Allies=!previewOptions.Allies};
            if(Press(panelKeys[7])) previewOptions=previewOptions with {Outgoing=!previewOptions.Outgoing};
            if(prior!=previewOptions || enabled!=previewEnabled) {
                recentHints.Clear(); kitCache.Clear(); partyPreviews.Clear(); predictions.ClearPending();
                warmType=-1; refreshForecast=true; nextPanelRefresh=0;
                JoinLog($"DPS preview enabled={previewEnabled} targets={previewOptions.Targets} defensive={previewOptions.Defensive} duration={previewOptions.Seconds} allies={previewOptions.Allies} outgoing={previewOptions.Outgoing}");
            }
        }
        if(Environment.TickCount64>=nextPanelRefresh) {
            nextPanelRefresh=Environment.TickCount64+250;
            guidance=PanelRotation(g);
        }
        DrawPreviewPanel(g);
    }
    private string[] PanelRotation(IRNSReloaded g) {
        if(!previewEnabled) return ["Enable previews to see a rotation."];
        if(runInventory==null || g.ExecuteCodeFunction("instance_exists",[new RValue((double)runInventoryId)])?.ToBool()!=true ||
           g.utils.GetNumPlayers()<1) return ["Select a character to see a rotation."];
        int p=LocalShopPlayer(g,runInventory);
        if(p is <0 or >3 || PreviewStock(g,p,Environment.TickCount64) is not {} snap ||
           !LoadKit(g,snap,out var kit,out var keys)) return ["Waiting for equipped skills."];
        var forecast=predictions.Get(string.Join(',',keys),kit,previewOptions,party:PartyForPreview(g,p));
        if(forecast==null) {nextPanelRefresh=Environment.TickCount64+40;return ["Comparing rotations..."];}
        return forecast.Pattern;
    }
    private void DrawPreviewPanel(IRNSReloaded g,string? banner=null,int player=-1) {
        RValue? Call(string name,params RValue[] args)=>g.ExecuteCodeFunction(name,args);
        double width=Call("display_get_gui_width")?.ToDouble()??1920;
        double height=Call("display_get_gui_height")?.ToDouble()??1080;
        if(width<=0 || height<=0) return;
        double scale=Math.Min(width/1600,height/900);
        double left=(width-610*scale)/2,top=(height-660*scale)/2;
        var color=Call("draw_get_color");var alpha=Call("draw_get_alpha");
        var font=Call("draw_get_font");var align=Call("draw_get_halign");var vertical=Call("draw_get_valign");
        if(color==null || alpha==null || font==null || align==null || vertical==null) return;
        const int gold=0x8EDFFF,white=0xFFF6F1,dim=0xD2BEB6,green=0xB3E893;
        void Box(int x,int y,int w,int h,int tint,bool outline=false) {
            Call("draw_set_color",tint);
            DrawRectangle(g,left+x*scale,top+y*scale,left+(x+w)*scale,top+(y+h)*scale,outline);
        }
        void Text(string text,int x,int y,int size,int tint,int maxWidth) {
            if(!menuText.TryGetValue(text,out var value)) menuText[text]=value=new RValue(text);
            double w=Call("string_width",value)?.ToDouble()??1,h=Call("string_height",value)?.ToDouble()??1;
            double factor=scale*Math.Min(maxWidth/Math.Max(1,w),size/Math.Max(1,h));
            Call("draw_set_color",tint);
            Call("draw_text_transformed",left+x*scale,top+y*scale,value,factor,factor,0.0);
        }
        try {
            Call("draw_set_halign",0.0);Call("draw_set_valign",0.0);
            if(hintFont.Type==RValueType.Ref || hintFont.ToLong(-1)>=0) Call("draw_set_font",hintFont);
            Call("draw_set_alpha",.98);
            if(banner!=null) {
                top=(35+Math.Max(0,player)*56)*scale;
                Box(0,0,610,52,0x281A17);
                Box(2,2,606,48,player<0?gold:0x6868FF,true);
                Text(banner,19,11,29,player<0?gold:0x9090FF,572);
                return;
            }
            Box(0,0,610,660,0x281A17); Box(4,4,602,652,0x816854,true);
            Box(24,66,562,1,0x816854);
            Text("Rabbit+ settings",28,18,34,gold,365);
            Text($"[{closeKey}] Close",463,25,21,dim,118);
            string[] labels=["Show DPS","Targets","Use Defensive","Fight length","Receive ally buffs","Show assist DPS","Normalize input"];
            string[] values=[previewEnabled?"On":"Off",previewOptions.Targets.ToString(),previewOptions.Defensive?"Yes":"No",previewOptions.Seconds+"s",previewOptions.Allies?"On":"Off",previewOptions.Outgoing?"On":"Off",!normalizeReady?"N/A":settings.NormalizeInput?"On":"Off"];
            for(int j=0;j<labels.Length;j++) {
                int y=82+j*49;
                Box(24,y,562,43,0x402E29);
                Text(labels[j],38,y+7,26,white,265);
                Text(values[j],331,y+7,26,green,75);
                int button=j switch {0=>0,1=>1,2=>3,3=>4,4=>6,5=>7,_=>8};
                string key=j is 1 or 3?$"[{PanelKey(panelKeys[button])}] -   [{PanelKey(panelKeys[button+1])}] +":$"[{PanelKey(panelKeys[button])}] Toggle";
                Text(key,430,y+10,21,gold,144);
            }
            Text("Suggested rotation",28,447,27,gold,410);
            for(int j=0;j<guidance.Length && j<4;j++) Text(guidance[j],29,494+35*j,24,white,551);
        } finally {
            Call("draw_set_color",color.Value);Call("draw_set_alpha",alpha.Value);
            Call("draw_set_font",font.Value);Call("draw_set_halign",align.Value);Call("draw_set_valign",vertical.Value);
        }
    }
}
