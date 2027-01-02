using System.Globalization;

namespace RabbitSteel.ShopReroll;

// One atomic metadata value. No Steam IDs, player names or join credentials.
internal sealed record LobbyListing(string Build,int Players,int Capacity,bool Running,bool Late,bool Reconnect,int Loop,Guid Session) {
    public string Encode()=>FormattableString.Invariant($"{Build}|{Players}|{Capacity}|{(Running?1:0)+(Late?2:0)+(Reconnect?4:0)}|{Loop}|{Session:N}");
    public static LobbyListing? Parse(string? raw) {
        static bool Number(string value,out int n)=>int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out n);
        if(raw is not {Length:>0 and <=96}) return null;
        var f=raw.Split('|');
        if(f.Length!=6 || f[0].Length>14 || !Version.TryParse(f[0],out var v) || v.Build<0 || v.Revision>=0 ||
           v.ToString()!=f[0] || !Number(f[1],out int count) || !Number(f[2],out int limit) ||
           limit is <1 or >PartyLayout.MaxSlots || count>PartyLayout.MaxSlots ||
           !Number(f[3],out int flags) || flags>7 || !Number(f[4],out int loop) || loop>10000 ||
           loop>0 && (flags&1)==0 || !Guid.TryParseExact(f[5],"N",out var id) || id==Guid.Empty) return null;
        return new(f[0],count,limit,(flags&1)!=0,(flags&2)!=0,(flags&4)!=0,loop,id);
    }
    public string Label(bool played) {
        string state=!Running?"Lobby":Loop>0?$"Endless loop {Loop}":"In progress";
        string access=Players>=Capacity?"Full":!Running?"":played && Reconnect?"Rejoin":
            Late && !played?"Late join":Reconnect && !played?"Rejoin only":"Closed";
        return $"Rabbit+ v{Build}  {Players}/{Capacity} players  {state}"+(access.Length>0?"  "+access:"");
    }
}
