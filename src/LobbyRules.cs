namespace RabbitSteel.ShopReroll;

// Only game rules travel over Steam. Controller bindings, Discord permissions
// and opacity always stay on the device that configured them.
internal static class LobbyRules {
    internal static readonly string[] Labels=[
        "Refresh shop","Freeze upgrade or potion","Chest reroll","Late join",
        "Reconnect","Shared loot","Ten-item opening chest","Permanent potions",
        "Unlimited equipment","Endless mode","Endless mode debuffs","",
        "DPS and support stats","Host debug menu","Missed loot","",
        "Loot timer","Game speed","Starting HP"];
    internal static readonly int[] Order=[0,1,7,2,6,5,8,14,16,3,4,17,18,9,10,12,13];
    internal static string Value(Settings settings,int index)=>Values(index)[Index(settings,index)];
    internal const int Timer=16,Speed=17,Hearts=18,Opacity=19;
    internal static readonly int[] Seconds=[-1,0,5,10,15,20,25,30];
    internal static readonly int[] Speeds=Enumerable.Range(5,16).Select(i=>10*i).ToArray();
    internal static int Index(Settings s,int i)=>i switch {
        Timer=>Math.Max(0,Array.IndexOf(Seconds,s.PickSeconds)),
        Speed=>Math.Clamp(s.StartSpeed/10-5,0,15),
        Hearts=>Math.Clamp(s.StartHearts,0,10),
        _=>(int)((Pack(s)>>i)&1)
    };
    internal static string[] Values(int i)=>i switch {
        Timer=>Seconds.Select(t=>t<0?"NONE":t+"S").ToArray(),
        Speed=>Speeds.Select(speed=>speed+"%").ToArray(),
        Hearts=>Enumerable.Range(0,11).Select(h=>h==0?"DEFAULT":h.ToString()).ToArray(),
        14=>["RANDOM","CHOOSE"],
        _=>["OFF","ON"]
    };
    internal static uint Change(uint bits,int i,int choice) {
        var (shift,mask)=i switch { Timer=>(19,7u), Speed=>(22,15u), Hearts=>(26,63u), _=>(i,1u) };
        uint value=(uint)(i==Speed?(choice+11)%16:choice);
        return value>mask?bits:(bits&~(mask<<shift))|(value<<shift);
    }
    internal static uint Pack(Settings s) {
        bool[] flags=[s.Refresh,s.Freeze,s.Chest,s.Join,s.Reconnect,s.SharedLoot,s.BigChest,
            s.LongPotions,s.UnlimitedLoot,s.Endless,s.ProtectionLimits,false,s.ShowDps,
            s.HostDebug,s.Rewards==RewardMode.Choose,false];
        uint result=(uint)Math.Clamp(s.LobbySize,0,4)<<16;
        for(int i=0;i<flags.Length;i++) if(flags[i]) result|=1u<<i;
        for(int i=Timer;i<=Hearts;i++)result=Change(result,i,Index(s,i));
        return result;
    }
    internal static bool Valid(uint bits)=>((bits>>16)&7)<=4;
    internal static void Apply(Settings s,uint bits) {
        if(!Valid(bits)) throw new ArgumentOutOfRangeException(nameof(bits));
        bool On(int i)=>(bits & (1u<<i))!=0;
        s.Refresh=On(0);s.Freeze=On(1);s.Chest=On(2);s.Join=On(3);
        s.Reconnect=On(4);s.SharedLoot=On(5);s.BigChest=On(6);s.LongPotions=On(7);
        s.UnlimitedLoot=On(8);s.Endless=On(9);s.ProtectionLimits=On(10);
        s.ShowDps=On(12);s.HostDebug=On(13);s.Rewards=On(14)?RewardMode.Choose:RewardMode.Random;
        s.LobbySize=(int)((bits>>16)&7);
        s.PickSeconds=Seconds[(bits>>19)&7];
        s.StartSpeed=Speeds[(((bits>>22)&15)+5)%16];
        s.StartHearts=Math.Min(10,(int)(bits>>26));
    }
}
