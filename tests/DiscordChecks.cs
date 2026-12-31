using System.Text.Json;
using RabbitSteel.ShopReroll;
internal static class DiscordChecks {
    public static void Run() {
        const ulong lobby=109775240000000123,owner=76561198000000123;
        string secret=$"rp1:{lobby}:{owner}";
        if(DiscordTransport.JoinUri(secret)!=$"steam://joinlobby/2132850/{lobby}/{owner}") throw new Exception("invalid Steam join");
        foreach(string bad in new[]{"",secret+"/foo","rp1:1:2",secret+" ",secret+":123","https://invalid"})
            if(DiscordTransport.JoinUri(bad)!=null) throw new Exception("invalid join accepted");
        foreach(bool share in new[]{false,true}) foreach(int players in new[]{1,12}) {
            using var status=JsonDocument.Parse(DiscordTransport.Activity("Dancer","Shop",share,lobby,share?owner:0,players,12));
            var root=status.RootElement;
            if(root.TryGetProperty("details_url",out _)!=share || root.TryGetProperty("buttons",out _)!=(share && players>=12) ||
               root.TryGetProperty("secrets",out var secrets)!=(share && players<12) ||
               share && players<12 && secrets.GetProperty("join").GetString()!=secret)
                throw new Exception("Discord setting mismatch");
        }
        Console.WriteLine("Discord join and privacy checks passed");
    }
}
