using System.Text.Json;
namespace RabbitSteel.ShopReroll;

internal sealed record SavedChest(int Notch,long[] First,long[] Alternate,long[] Taken,RabbitId[] Participants);
internal sealed record SavedGuest(RabbitId Id,long Character,PlayerSnapshot? Stock,long Palette);
internal sealed record SavedRoll(RabbitId Id,int Notch);
internal sealed record SavedHistory(SavedGuest[] Guests,SavedChest[] Chests,SavedRoll[] Rolls);
internal sealed record RoomData(int Type,string Encounter,double Seed,int Flags);
internal sealed record SavedRoute(int Total,int Hall,int Position,int Node,double Seed,int Difficulty,
    int TreasureIndex,RoomData[] Rooms,string[] Halls,double[] Seeds,long EnemyLevel=-1,int ClearedState=-1,int Loop=0,long InitialLevel=0) {
    public bool Restorable() => Valid() && (Rooms[Position].Type==6 ? ClearedState==-1 : ClearedState is >=0 and <=64);
    public bool Valid() => Loop is >=0 and <=10000 && InitialLevel is >=0 and <=100000 && EnemyLevel is >=-1 and <=100000 && Difficulty is >=-1 and <=16 && Total is >1 and <=10000 && Hall is >=0 and <64 && Position>=0 &&
        Rooms is {Length:>0 and <=20} && Position<Rooms.Length && Node is >=0 and <1024 &&
        Halls is {Length:>0 and <=64} && Hall<Halls.Length && Seeds?.Length==Halls.Length &&
        Halls.All(k=>k is {Length:<=128}) && Rooms.All(r=>r!=null && r.Type is >=0 and <=14 &&
            r.Encounter is {Length:<=256}) && Rooms[Position].Type is 1 or 2 or 3 or 5 or 6;
}
internal sealed record SavedPlayer(RabbitId Id,PlayerSnapshot Stock,long Palette,int Input=-1);
internal sealed record SavedFreeze(RabbitId Id,int Slot,long Item,double Price,long Bin,long Index,bool Carry);
internal sealed record SavedShelf(RabbitId Id,long[] Items,double?[] Fields,ulong Flags) {
    public bool Valid() => Items is {Length:9} && Items.All(v=>v is >=-1 and <65536) &&
        Fields is {Length:63} && Fields.All(v=>v==null || double.IsFinite(v.Value) && Math.Abs(v.Value)<=int.MaxValue);
}
internal sealed record RunCheckpoint(int Format,SavedRoute Route,SavedPlayer[] Players,SavedHistory History,
    string[] Treasure,string[] Encounters,string Sequence,SavedFreeze[] Frozen,SavedScore[]? Scores=null,SavedShelf[]? Shelves=null,
    bool Assisted=false,int NativeHearts=0,ulong[]? LatePeers=null,uint? Modifiers=null) {
    internal static Action<string>? Log {get;set;}
    public bool Valid(PartyLayout? layout=null) => Format==1 && Route!=null && Route.Valid() && History is {Guests:not null,Chests:not null,Rolls:not null} &&
        (Scores==null || Scores.All(x=>x!=null && x.Total.Valid)) && Frozen!=null && Frozen.All(x=>x!=null && x.Slot is >=2 and <=8 && x.Item is >=0 and <65536 && double.IsFinite(x.Price)) &&
        (Shelves==null || Shelves.All(x=>x!=null && x.Valid())) && Treasure!=null && Encounters!=null && Sequence!=null &&
        Players?.Select(x=>x?.Id).Distinct().Count()==Players?.Length &&
        Players is {Length:>0} && Players.Length<=(layout??PartyLayout.Current).Slots && Players.All(x=>x?.Stock?.Rows is {Length:4} &&
        x.Stock.Character>=0 && x.Stock.Rows[1] is {Length:4}) && Players.Any(x=>x.Id.Steam==0);
    public void Save(string path,PartyLayout? layout=null) {
        if (!Valid(layout)) throw new InvalidDataException("Invalid checkpoint");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp=path+".tmp";
        File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(this));
        if (LoadFile(path,layout)!=null) {
            File.Copy(path,path+".bak",true);
            try { ArchivePrior(path); }
            catch(IOException e) { Log?.Invoke($"checkpoint archive failed: {e.Message}"); }
            catch(UnauthorizedAccessException e) { Log?.Invoke($"checkpoint archive failed: {e.Message}"); }
        }
        File.Move(temp,path,true);
        File.Delete(path+".defeated");
    }
    // Retain earlier complete checkpoints, including shop purchases. The
    // previous single .bak was overwritten by the next purchase or room.
    private static void ArchivePrior(string path) {
        var directory=Path.Combine(Path.GetDirectoryName(path)!,"Continue-history");
        Directory.CreateDirectory(directory);
        var stamp=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff",System.Globalization.CultureInfo.InvariantCulture);
        string dest=Path.Combine(directory,$"Continue-{stamp}.json");
        for(int i=1;File.Exists(dest);i++) dest=Path.Combine(directory,$"Continue-{stamp}-{i}.json");
        File.Copy(path,dest);
    }
    private static RunCheckpoint? LoadFile(string path,PartyLayout? layout=null) {
        try {
            if (!File.Exists(path) || new FileInfo(path).Length>8*1024*1024) return null;
            var save=JsonSerializer.Deserialize<RunCheckpoint>(File.ReadAllBytes(path));
            return save?.Valid(layout)==true?save:null;
        } catch(Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
    public static void MarkDefeated(string path) {
        if(File.Exists(path) || File.Exists(path+".bak")) File.WriteAllText(path+".defeated","defeat");
    }
    public static RunCheckpoint? ContinueFrom(string path,bool testing=false) {
        if(!testing && File.Exists(path+".defeated")) return null;
        var current=Load(path);
        if (current==null || current.Route.Restorable()) return current;
        var previous=LoadFile(path+".bak");
        bool Safe(RunCheckpoint? prior) => prior!=null && prior.Route.Restorable() &&
            prior.Route.Seed==current.Route.Seed && prior.Route.Loop==current.Route.Loop &&
            prior.Route.Difficulty==current.Route.Difficulty && prior.Route.Total<=current.Route.Total;
        if(Safe(previous)) return previous;
        // Older builds could overwrite both live files with consecutive fight entries.
        var dir=Path.Combine(Path.GetDirectoryName(path)??".","Continue-history");
        try {
            if(Directory.Exists(dir)) foreach(var file in Directory.EnumerateFiles(dir,"Continue-*.json")
                .OrderByDescending(x=>x,StringComparer.Ordinal)) {
                var prior=LoadFile(file);
                if(prior==null) continue;
                if(prior.Route.Seed!=current.Route.Seed || prior.Route.Loop!=current.Route.Loop) break;
                if(!Safe(prior)) continue;
                Log?.Invoke($"continue recovered scene={prior!.Route.Total} from {Path.GetFileName(file)}");
                return prior;
            }
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            Log?.Invoke($"continue history unavailable: {ex.Message}");
        }
        Log?.Invoke($"continue unavailable: no cleared room or shop found for scene={current.Route.Total}");
        return null;
    }
    public static RunCheckpoint? Load(string path,PartyLayout? layout=null)=>LoadFile(path,layout)??LoadFile(path+".bak",layout);
}
