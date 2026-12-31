using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using System.Runtime.InteropServices;

namespace RabbitSteel.ShopReroll;

// All Discord I/O runs off the game thread. Only an immutable JSON snapshot
// crosses the boundary. Steam still decides whether the user can enter.
internal sealed class DiscordTransport {
    internal const string App="1588248306478485517";
    internal const string Repository="https://github.com/ungodlyaura/RabbitPlus";
    private readonly Action<string> log;
    private volatile string? latest;
    public DiscordTransport(Action<string> log) {
        this.log=log;
        _=Task.Run(Worker);
    }
    public void Publish(string status)=>latest=status;
    internal static string Activity(string details,string state,bool github,ulong lobby,ulong owner,int count,int capacity) {
        var activity=new Dictionary<string,object> {
            ["details"]=details,["state"]=state,["type"]=0,
            ["assets"]=new {large_image="https://cdn.discordapp.com/app-icons/1588248306478485517/ab0931735f8b191616087688260de85f.png?size=512",large_text="Rabbit+"}
        };
        if(github) activity["details_url"]=Repository;
        if(github && (lobby==0 || owner==0 || count>=capacity)) activity["buttons"]=new[]{new {label="Rabbit+ on GitHub",url=Repository}};
        if(lobby!=0 && owner!=0 && count<capacity) {
            activity["party"]=new {id=$"rabbitplus-{lobby}",size=new[]{Math.Max(1,count),capacity}};
            activity["secrets"]=new {join=$"rp1:{lobby}:{owner}"};
            activity["instance"]=true;
        }
        return JsonSerializer.Serialize(activity);
    }
    internal static string? JoinUri(string? secret) {
        var fields=secret?.Split(':');
        if(fields is not ["rp1",_,_] || !ulong.TryParse(fields[1],out var lobby) ||
           !ulong.TryParse(fields[2],out var owner) || (lobby>>52)!=0x018 || (owner>>52)!=0x011 ||
           secret!=$"rp1:{lobby}:{owner}") return null;
        return $"steam://joinlobby/2132850/{lobby}/{owner}";
    }
    private async Task Worker() {
        bool wine=OperatingSystem.IsWindows() && NativeLibrary.TryLoad("ntdll.dll",out var dll) &&
            NativeLibrary.TryGetExport(dll,"wine_get_version",out _);
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"RabbitPlus","discord.json");
        bool warned=false;
        while(true) {
            try {
                if(wine) {
                    if(latest is {} status) {
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        await File.WriteAllTextAsync(path+".tmp",status);
                        File.Move(path+".tmp",path,true);
                    }
                    await Task.Delay(4000);
                } else await Connect();
                warned=false;
            } catch(Exception e) {
                if(!warned) log($"Discord unavailable ({e.GetType().Name}), retrying");
                warned=true;
                await Task.Delay(15000);
            }
        }
    }
    private static async Task Send(Stream stream,int op,byte[] payload) {
        var bytes=new byte[8+payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(bytes,op);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4),payload.Length);
        payload.CopyTo(bytes,8);
        await stream.WriteAsync(bytes);
    }
    private static Task Command(Stream s,object command)=>Send(s,1,JsonSerializer.SerializeToUtf8Bytes(command));
    private async Task Connect() {
        for(int i=0;i<10;i++) {
            using var pipe=new NamedPipeClientStream(".","discord-ipc-"+i,PipeDirection.InOut,PipeOptions.Asynchronous);
            try { await pipe.ConnectAsync(200); } catch(TimeoutException) { continue; }
            await Send(pipe,0,JsonSerializer.SerializeToUtf8Bytes(new {v=1,client_id=App}));
            using var cancel=new CancellationTokenSource();
            try { await Session(pipe,cancel.Token); } finally { cancel.Cancel(); }
            return;
        }
        throw new IOException("No Discord desktop pipe");
    }
    private async Task Session(Stream pipe,CancellationToken token) {
        var header=new byte[8];
        bool ready=false;
        string? previous=null;
        long next=0,deadline=Environment.TickCount64+15000;
        Task? read=null;
        while(true) {
            read??=pipe.ReadExactlyAsync(header,token).AsTask();
            if(await Task.WhenAny(read,Task.Delay(1000,token))==read) {
                await read;
                read=null;
                int op=BitConverter.ToInt32(header),size=BitConverter.ToInt32(header,4);
                if(size is <0 or >65536 || op==2) throw new IOException("Discord closed the pipe");
                var payload=new byte[size];
                await pipe.ReadExactlyAsync(payload,token);
                if(op==3) { await Send(pipe,4,payload); continue; }
                if(op!=1) continue;
                using var json=JsonDocument.Parse(payload);
                var root=json.RootElement;
                string? evt=root.TryGetProperty("evt",out var e)?e.GetString():null;
                if(evt=="READY") {
                    ready=true;
                    log("Discord connected");
                    await Command(pipe,new {cmd="SUBSCRIBE",evt="ACTIVITY_JOIN",nonce=Guid.NewGuid()});
                } else if(evt=="ACTIVITY_JOIN" && ready && root.GetProperty("cmd").GetString()=="DISPATCH" &&
                    JoinUri(root.GetProperty("data").GetProperty("secret").GetString()) is {} uri) {
                    Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});
                } else if(evt=="ERROR") log("Discord rejected "+root.GetProperty("cmd").GetString());
            }
            if(!ready && Environment.TickCount64>deadline) throw new TimeoutException();
            if(ready && latest is {} status && previous!=status && Environment.TickCount64>=next) {
                using var activity=JsonDocument.Parse(status);
                await Command(pipe,new {cmd="SET_ACTIVITY",args=new {pid=Environment.ProcessId,activity=activity.RootElement},nonce=Guid.NewGuid()});
                previous=status;
                next=Environment.TickCount64+5000;
            }
        }
    }
}
