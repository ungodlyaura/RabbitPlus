using System.Text.Json;

namespace RabbitSteel.ShopReroll;

// The host controls gameplay state. Client score rows are display-only and
// ownership is checked against the Steam sender before aggregation.
internal sealed record JoinFrame(string Kind, int Notch, long Ticket=0, int Player=-1,
    long[]? Items=null, bool Free=false, int Hall=-1, int Position=-1, int Party=0,
    long Gold=-1, bool Alternate=false, bool CanReroll=false, int Choice=-1,
    long[]? Potions=null, long[]? Weapons=null, long Character=-1, int Node=0, bool Late=false,
    bool Battle=false,bool Loot=false,int Removing=0,bool Ready=false,bool Finished=false,
    bool Store=false,int Scene=-1,long Palette=0,int[]? Owners=null,long Recipient=-1,long Level=-1,long Hp=-1,long[][]? Ranks=null,SavedRoute? Route=null,Contribution[]? Scores=null,long Trinket=-1,int TrinketTriggers=0,int Loop=0,long LoopSeed=0,long BaseLevel=0,SavedShelf? Shelf=null,
    bool Assisted=false,bool Ineligible=false,int Restricted=0,int NativeHearts=0,int LootSlots=0,int PotionSlots=0,string? ModBuild=null) {
    // Keep display-only reports in a single datagram. The other fields have
    // constructor defaults and computed properties never need to cross Steam.
    private sealed record ScorePacket(string Kind,int Notch,int? Player,Contribution[]? Scores);
    private static readonly JsonSerializerOptions ScoreOptions=new() { IgnoreReadOnlyProperties=true,
        DefaultIgnoreCondition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault };
    private sealed record StockPacket(string Kind,int Notch,long Ticket,int Player,long[]? Items,long Gold,
        long[]? Potions,long[]? Weapons,long Character,long Level,long Hp,long[][]? Ranks,long Trinket,int TrinketTriggers,long Recipient,int[]? Owners);
    private sealed record ShelfPacket(string Kind,int Notch,long Ticket,int Player,SavedShelf Shelf);
    internal byte[] Encode() => Kind is "stock" or "resumeStock"
        ? JsonSerializer.SerializeToUtf8Bytes(new StockPacket(Kind,Notch,Ticket,Player,Items,Gold,Potions,Weapons,Character,Level,Hp,Ranks,Trinket,TrinketTriggers,Recipient,Owners))
        : Kind=="shelf" && Shelf!=null
        ? JsonSerializer.SerializeToUtf8Bytes(new ShelfPacket(Kind,Notch,Ticket,Player,Shelf))
        : Kind is "supportTotals" or "supportRow"
        ? JsonSerializer.SerializeToUtf8Bytes(new ScorePacket(Kind,Notch,Player,Scores),ScoreOptions)
        : JsonSerializer.SerializeToUtf8Bytes(this);
    private static bool Valid(long[]? ids,int max) => ids is not null && ids.Length<=max &&
        ids.All(i=>i is >=0 and <65536);
    public static JoinFrame? Parse(ReadOnlySpan<byte> packet,bool receivingHost,PartyLayout? layout=null) {
        layout??=PartyLayout.Native;
        if (packet.Length is <10 or >65536 || packet[0]!='{') return null;
        try {
            var f=JsonSerializer.Deserialize<JoinFrame>(packet);
            if (f==null || f.Loop is <0 or >10000 || f.LoopSeed is <0 or >2147483647 || f.BaseLevel is <0 or >100000 || f.TrinketTriggers is <0 or >1000000 || f.Trinket is <-1 or >65535 || f.Notch is <0 or >10000 || f.Ticket<0) return null;
            if (f.Kind is "loopVote" or "loopStart" or "loopEnd")
                return receivingHost==(f.Kind=="loopVote") && f.Ticket is >0 and <=10000 &&
                    f.Choice is 0 or 1 && (f.Kind!="loopStart" || f.LoopSeed>0 && f.Choice==1) ? f:null;
            if (f.Kind=="supportRow" || f.Kind=="supportTotals") {
                if (f.Scores==null || f.Scores.Any(x=>!x.Valid)) return null;
                if (!receivingHost) return f.Kind=="supportTotals" && f.Scores.Length>=8 && f.Scores.Length%2==0 && f.Scores.Length<=2*layout.Slots?f:null;
                if (f.Kind!="supportRow" || !layout.Contains(f.Player) || f.Scores.Length<4 || f.Scores.Length>layout.Slots || f.Player>=f.Scores.Length) return null;
                for(int p=0;p<f.Scores.Length;p++) {
                    var x=f.Scores[p];
                    if (x.Seconds!=0 || (p!=f.Player && x.Damage!=0) ||
                        (p==f.Player && (x.Assist!=0 || x.Gcd!=0 || x.Reduced!=0 || x.Saves!=0 || x.Haste))) return null;
                }
                return f;
            }
            if (receivingHost && f.Kind=="missing")
                return f.Player>=1 && layout.Contains(f.Player) && f.Party>f.Player && f.Party<=layout.Slots ? f:null;
            if (receivingHost) return f.Ticket>0 && (f.Kind=="shopReady" && f.Notch>1 || f.Kind=="pick" && f.Choice is >=-1 and <LootRerollOffers.MaxItems ||
                f.Kind=="stockWait" && layout.Contains(f.Player) && f.Choice is >=0 and <=5 &&
                f.Scene is >=-1 and <=10000 && f.Level is >=-1 and <=1000000 && f.Party>=0 && f.Party<=layout.Slots ||
                f.Kind=="applied" && layout.Contains(f.Player)) ? f:null;
            return f.Kind switch {
                "chestHand" when layout.Contains(f.Player) && f.Ticket>0 && f.Character is >=0 and <65536 &&
                    RosterRules.Matches(f.Owners,f.Owners,f.Player,layout) && Valid(f.Items,4096) && f.Items!.Length>0 &&
                    f.Ranks is {Length:1} && Valid(f.Ranks[0],4096) && f.Ranks[0].Length==f.Items.Length => f,
                "shelf" when layout.Contains(f.Player) && f.Ticket>0 && f.Shelf?.Valid()==true => f,
                "resume" when f.Palette is >=0 and <65536 && f.Route?.Restorable()==true && f.Route.Total==f.Notch && f.Recipient is >=0 and <=255 &&
                    f.Character is >=-1 and <65536 => f,
                "phase" when f.ModBuild is not {Length:>32} && (f.LootSlots==0 && f.PotionSlots==0 ||
                    f.LootSlots is >=6 and <=1024 && f.PotionSlots is >=3 and <=1024) && f.Restricted>=0 && f.Restricted<=layout.Mask && f.NativeHearts is >=0 and <=1000 && (f.Route==null || JoinRules.MatchesStore(f) || JoinRules.MatchesClear(f)) && f.Recipient is >=-1 and <=255 && f.Scene is >=-1 and <=64 && f.Palette is >=0 and <65536 &&
                    (f.Owners==null || f.Owners.Length==layout.Slots && f.Owners.All(x=>x is >=-1 and <=255)) &&
                    !(f.Store && (f.Battle || f.Loot)) && f.Removing>=0 && f.Removing<=layout.Mask && !(f.Battle && f.Loot) && f.Node is >=0 and <1024 && f.Character is >=-1 and <65536 && f.Party>=1 && f.Party<=layout.Slots && f.Position is >=0 and <1024 && f.Hall is >=0 and <1024 => f,
                "stock" or "resumeStock" when layout.Contains(f.Player) && f.Gold is >=0 and <=1000000 && f.Ticket>0 &&
                    (f.Owners==null || RosterRules.Matches(f.Owners,f.Owners,f.Player,layout)) && Valid(f.Items,65536) && Valid(f.Potions,65536) && Valid(f.Weapons,64) &&
                    f.Level is >=-1 and <=65535 && f.Hp is >=-1 and <=1000000 &&
                    (f.Ranks==null || f.Ranks.Length==4 && f.Ranks.All(row=>Valid(row,65536)) &&
                     f.Ranks[1].Length==f.Weapons!.Length && f.Ranks[2].Length==f.Items!.Length &&
                     f.Ranks[3].Length==f.Potions!.Length) => f,
                "page" when layout.Contains(f.Player) && f.Ticket>0 && Valid(f.Items,LootRerollOffers.MaxItems) && f.Items!.Length>0 => f,
                "done" when f.Ticket>0 => f,
                _ => null
            };
        } catch (JsonException) { return null; }
    }
}

// The Steam phase for the next room can arrive before the native proceed.
// Only the first late-join phase is the base for that relative move.
internal sealed class ArrivalCursor {
    internal JoinFrame? Pending {get; private set;}
    private bool completed;
    internal void Observe(JoinFrame f) {
        if (!completed && f is {Kind:"phase",Late:true}) Pending??=f;
    }
    internal bool Fits(long halls,long nodes) =>
        Pending is {} f && f.Hall>=0 && f.Hall<halls && f.Position>=0 && f.Position<nodes;
    internal void Complete() { Pending=null; completed=true; }
    internal void Reset() { Pending=null; completed=false; }
}

internal static class JoinRules {
    // Only trim a suffix. Removing a middle slot here would renumber live players
    // before the native ally remover performs its swap.
    public static int VisibleParty(int count,int removing) {
        while (count>1 && (removing & (1<<(count-1)))!=0) count--;
        return count;
    }
    public static bool CanReclaim(int storedActor,int currentActor,bool removing,long savedClass,long actualClass) =>
        removing && storedActor==currentActor && savedClass>=0 && savedClass==actualClass;
    public static bool ShowPage(bool inStore,long ticket,long dismissed,bool ownsPlayer) =>
        ticket!=dismissed && (!inStore || ownsPlayer);
    public static bool CanChoose(JoinFrame page,int player,int slot) =>
        page.Kind=="page" && player==page.Player && slot>=0 && page.Items!=null &&
        slot<page.Items.Length+(page.CanReroll?1:0);
    public static bool CanSpawn(bool safe,int removing,long stableMs,int party,int expected,PartyLayout? layout=null) =>
        safe && removing==0 && stableMs>=600 && party==expected && party>=1 && party<(layout??PartyLayout.Current).Slots;
    // A late spectator can still be in the countdown when the host wins.
    // Keep the win latched through the hallway transition, but never use a
    // different battle or a roster change as evidence for a local victory.
    public static bool SpectatorVictory(JoinFrame f,int admission,int local,long recipient,int players) =>
        f.Late && f.Battle && !f.Store && !f.Loot && admission>1 && f.Notch==admission && local==admission &&
        f.Recipient==recipient && f.Removing==0 && f.Party==players &&
        (f.Scene==6 || f.Finished && f.Scene==1);
    public static bool MatchesClear(JoinFrame f) =>
        f.Late && f.Finished && !f.Store && f.Route is {} route && route.Restorable() &&
        route.ClearedState==f.Scene && route.Total==f.Notch && route.Hall==f.Hall && route.Position==f.Position &&
        route.Node==f.Node && (route.Rooms[route.Position].Type==5 ? f.Loot && !f.Battle : f.Battle && !f.Loot);
    public static bool MatchesStore(JoinFrame f) =>
        f.Store && f.Late && !f.Battle && !f.Loot && f.Ticket>0 && f.Route is {} route && route.Valid() &&
        route.Total==f.Notch && route.Hall==f.Hall && route.Position==f.Position &&
        route.Node==f.Node && route.Rooms[route.Position].Type==6;
    public static bool CanEnterStore(JoinFrame f,int players) =>
        f.Store && f.Ready && f.Removing==0 && players>=f.Party;
    public static bool EnterRoom(JoinFrame frame,int local) =>
        frame.Late && frame.Notch>local && frame.Notch>1 && (frame.Loot || frame.Battle || frame.Store);
}
