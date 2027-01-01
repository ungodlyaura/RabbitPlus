using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private int boardPad=-1;
    private int boardPlayer=-1;
    private void DrawLobbySettings(IRNSReloaded g) {
        if(lobbyFrame==0 || Environment.TickCount64-lobbyFrame>180 || CurrentShop(g)!=1 ||
           Number(g,"uiState")!=3 || previewMenu || debugOpen || Number(g,"chatShown")>0 ||
           Number(g,"isPaused")>0 || g.utils.GetNumPlayers()==0) {boardOpen=false;return;}
        RValue? Call(string name,params RValue[] args)=>g.ExecuteCodeFunction(name,args);
        double w=Call("display_get_gui_width")?.ToDouble()??0,h=Call("display_get_gui_height")?.ToDouble()??0;
        if(w<=0 || h<=0)return;
        double scale=Math.Min(w/1920,h/1080),cx=w/2,cy=h/2;
        var color=Call("draw_get_color");var alpha=Call("draw_get_alpha");
        var font=Call("draw_get_font");var align=Call("draw_get_halign");var vertical=Call("draw_get_valign");
        if(color==null || alpha==null || font==null || align==null || vertical==null)return;
        bool Key(int k)=>Call("keyboard_check_pressed",(double)k)?.ToBool()==true;
        bool Pad(int code)=>boardPad>=0 && Call("gamepad_button_check_pressed",(double)boardPad,(double)code)?.ToBool()==true;
        double mx=((Call("device_mouse_x_to_gui",0.0)?.ToDouble()??-5000)-cx)/scale;
        double my=((Call("device_mouse_y_to_gui",0.0)?.ToDouble()??-5000)-cy)/scale;
        bool click=Call("mouse_check_button_pressed",1.0)?.ToBool()==true;
        bool inside(double x,double y,double width,double height)=>mx>=x && mx<x+width && my>=y && my<y+height;
        void Box(double x,double y,double width,double height,int tint,bool border=false) {
            Call("draw_set_color",tint);
            DrawRectangle(g,cx+x*scale,cy+y*scale,cx+(x+width)*scale,cy+(y+height)*scale,border);
        }
        void Text(string value,double x,double y,double size,int tint,double maxWidth) {
            if(!menuText.TryGetValue(value,out var str)) menuText[value]=str=new RValue(value);
            double factor=scale*Math.Min(size/Math.Max(1,Call("string_height",str)?.ToDouble()??1),
                maxWidth/Math.Max(1,Call("string_width",str)?.ToDouble()??1));
            Call("draw_set_color",tint);
            Call("draw_text_transformed",cx+x*scale,cy+y*scale,str,factor,factor,0.0);
        }
        const int ink=0x231B20,edge=0x91776B,mint=0xB5EBA4,gold=0x8CDAFF,white=0xFFF7F7,dim=0xCAB7B3;
        int p=LocalShopPlayer(g,runInventory);
        var actor=p<0?null:Ally(g,p);
        bool near=actor!=null && Math.Abs(actor->x-960)<170 && Math.Abs(actor->y-230)<145;
        bool host=!steamClient && !clientController;
        bool opened=false;
        try {
            Call("draw_set_halign",0.0);Call("draw_set_valign",0.0);Call("draw_set_alpha",1.0);
            if(hintFont.Type==RValueType.Ref || hintFont.ToLong(-1)>=0)Call("draw_set_font",hintFont);
            if(!boardOpen) {
                bool hot=near || inside(-147,-377,294,147);
                Call("draw_set_color",ink);Call("draw_circle",cx,cy-329*scale,46*scale,false);
                Call("draw_set_color",hot?gold:edge);Call("draw_circle",cx,cy-329*scale,46*scale,true);
                Call("draw_circle",cx,cy-329*scale,41*scale,true);
                Box(-24,-336,48,14,0x4247FF);Box(-7,-353,14,48,0x4247FF);
                Box(-147,-275,294,44,ink);Box(-147,-275,294,44,hot?gold:edge,true);
                Text(hot?"Rabbit+   [Enter / Y]":"Rabbit+ Settings",-125,-269,30,hot?gold:white,252);
                boardPad=-1;
                if(near || p<0)for(int i=0;i<Math.Min(8,NumberGamepads(g));i++) {
                    boardPad=i;if(Pad(32772)) {opened=true;break;}
                    boardPad=-1;
                }
                if(!opened && !((near || p<0) && Key(13)) && !(click && hot))return;
                boardOpen=opened=true;boardRow=0;boardPlayer=p;
            }
            const int total=17;
            if(!opened) {
                if(Key(8) || Key(27) || Pad(32770) || click && !inside(-525,-440,1050,880)) {boardOpen=false;return;}
                if(Key(38)||Pad(32781))boardRow=(boardRow+total-1)%total;
                if(Key(40)||Pad(32782))boardRow=(boardRow+1)%total;
                if(Key(37)||Key(39)||Pad(32783)||Pad(32784))boardRow=boardRow==16?0:(boardRow+8)%16;
            }
            Box(-525,-440,1050,880,ink);Box(-525,-440,1050,880,edge,true);
            Text("Rabbit+   /   Lobby settings",-489,-409,45,gold,720);
            Text(host?"HOST":"VIEW ONLY",305,-398,26,mint,170);
            Text("Lobby rules",-489,-339,26,dim,300);
            bool confirm=!opened && (Key(13)||Pad(32769));
            uint mask=LobbyRules.Pack(settings);
            for(int i=0;i<total;i++){
                bool personal=i==16;
                int x=-489+i/8%2*495,y=personal?238:-292+i%8*57;
                bool hover=inside(x,y,477,50);
                if(!opened && click && hover)boardRow=i;
                if((confirm && boardRow==i || !opened && click && hover) && (host || personal)) {
                    if(personal) settings.TeammateOpacity=settings.TeammateOpacity switch {<10=>10,<25=>25,<50=>50,<75=>75,<100=>100,_=>0};
                    else {mask^=1u<<i;ApplyRules(mask);}
                    SaveOptions();
                    JoinLog($"lobby settings changed index={i} host={host} rules={mask:X}");
                }
                bool on=(mask&(1u<<i))!=0;
                Box(x,y,477,50,hover || boardRow==i?0x51413B:0x372A2C);
                if(i==boardRow)Box(x,y,477,50,gold,true);
                string title=personal?"Faded teammate opacity":LobbyRules.Labels[i];
                if(i==8 && !on)title="Equipment limit";
                Text(title,x+13,y+10,28,white,365);
                Text(personal?$"{settings.TeammateOpacity}%":on?"ON":i==8?"6":"OFF",x+397,y+10,26,on||personal?mint:dim,69);
            }
            Text("This device",-489,192,26,dim,350);
            Text("Arrows / D-pad to move     Enter / A to change",-489,354,26,dim,692);
            bool close=inside(303,338,183,57);
            Box(303,338,183,57,close?gold:edge,true);Text("Close   [B]",323,351,28,gold,150);
            if(click && close)boardOpen=false;
        } finally {
            Call("draw_set_color",color.Value);Call("draw_set_alpha",alpha.Value);
            Call("draw_set_font",font.Value);Call("draw_set_halign",align.Value);Call("draw_set_valign",vertical.Value);
        }
    }
    private static int NumberGamepads(IRNSReloaded g)=>(int)(g.ExecuteCodeFunction("gamepad_get_device_count",[])?.ToLong()??0);
}
