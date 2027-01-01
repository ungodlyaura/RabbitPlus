namespace RabbitSteel.ShopReroll;

// Only game rules travel over Steam. Controller bindings, Discord permissions
// and opacity always stay on the device that configured them.
internal static class LobbyRules {
    internal static readonly string[] Labels=[
        "Refresh shop","Freeze upgrade or potion","Chest reroll","Late join",
        "Reconnect","Shared loot","Ten-item opening chest","Permanent potions (2x price)",
        "Unlimited equipment","Endless mode","Endless protection limits","Half gold in Endless",
        "DPS estimates","Host debug menu","Choose missed items","Support statistics"];
    internal static uint Pack(Settings s) {
        bool[] flags=[s.Refresh,s.Freeze,s.Chest,s.Join,s.Reconnect,s.SharedLoot,s.BigChest,
            s.LongPotions,s.UnlimitedLoot,s.Endless,s.ProtectionLimits,s.HalfGold,s.ShowDps,
            s.HostDebug,s.Rewards==RewardMode.Choose,s.Support];
        uint result=(uint)Math.Clamp(s.LobbySize,0,4)<<16;
        for(int i=0;i<flags.Length;i++) if(flags[i]) result|=1u<<i;
        return result;
    }
    internal static bool Valid(uint bits)=>bits>>16<=4;
    internal static void Apply(Settings s,uint bits) {
        if(!Valid(bits)) throw new ArgumentOutOfRangeException(nameof(bits));
        bool On(int i)=>(bits & (1u<<i))!=0;
        s.Refresh=On(0);s.Freeze=On(1);s.Chest=On(2);s.Join=On(3);
        s.Reconnect=On(4);s.SharedLoot=On(5);s.BigChest=On(6);s.LongPotions=On(7);
        s.UnlimitedLoot=On(8);s.Endless=On(9);s.ProtectionLimits=On(10);s.HalfGold=On(11);
        s.ShowDps=On(12);s.HostDebug=On(13);s.Rewards=On(14)?RewardMode.Choose:RewardMode.Random;
        s.Support=On(15);s.LobbySize=(int)(bits>>16);
    }
}
