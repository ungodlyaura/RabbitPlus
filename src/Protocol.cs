using System.Buffers.Binary;

namespace RabbitSteel.ShopReroll;

internal static class CoopHeartbeat {
    private const uint Magic = 0x43535252;
    private const byte Version = 36;
    public const int Size = 7;
    public const int LobbySize = Size+sizeof(uint);
    public static void EncodeLobby(Span<byte> packet, uint rules, bool ready) {
        Encode(packet,0,ready);
        BinaryPrimitives.WriteUInt32LittleEndian(packet[Size..],rules);
    }
    public static bool TryLobby(ReadOnlySpan<byte> packet,out uint rules,out bool ready) {
        rules=0;ready=false;
        if(packet.Length!=LobbySize || !TryDecode(packet[..Size],0,out var flag)) return false;
        uint bits=BinaryPrimitives.ReadUInt32LittleEndian(packet[Size..]);
        if(!LobbyRules.Valid(bits))return false;
        rules=bits;ready=flag;
        return true;
    }

    public static void Encode(Span<byte> packet, byte features, bool ready) {
        BinaryPrimitives.WriteUInt32LittleEndian(packet, Magic);
        packet[4] = Version;
        packet[6] = features;
        packet[5] = ready ? (byte)1 : (byte)0;
    }

    public static bool TryDecode(ReadOnlySpan<byte> packet, byte features, out bool ready) {
        ready = false;
        if (packet.Length != Size || BinaryPrimitives.ReadUInt32LittleEndian(packet) != Magic ||
            packet[4] != Version || packet[6] != features || packet[5] > 1) return false;
        ready = packet[5] == 1;
        return true;
    }
}

internal enum CoopShopAction : byte {
    FreezeRequest = 1,
    FrozenState,
    RefreshRequest,
    RefreshPaid,
    ChestOffer,
    PersonalStock,
    ChestInitial,
    ChestRound, TimedPick
}

internal readonly record struct CoopShopMessage(CoopShopAction Action, int Shop, int Slot, long Item, long Sequence = 0) {
    private const uint Magic = 0x46535252;
    public const int Size = 30;

    public bool IsRequest => Action is CoopShopAction.FreezeRequest or CoopShopAction.RefreshRequest;

    public void Encode(Span<byte> packet) {
        BinaryPrimitives.WriteUInt32LittleEndian(packet, Magic);
        packet[4] = 23;
        packet[5] = (byte)Action;
        BinaryPrimitives.WriteInt32LittleEndian(packet[6..], Shop);
        BinaryPrimitives.WriteInt32LittleEndian(packet[10..], Slot);
        BinaryPrimitives.WriteInt64LittleEndian(packet[14..], Item);
        BinaryPrimitives.WriteInt64LittleEndian(packet[22..], Sequence);
    }

    public static bool TryDecode(ReadOnlySpan<byte> packet, out CoopShopMessage result,PartyLayout? layout=null) {
        layout??=PartyLayout.Native;
        result = default;
        if (packet.Length != Size || BinaryPrimitives.ReadUInt32LittleEndian(packet) != Magic || packet[4] != 23)
            return false;
        var action = (CoopShopAction)packet[5];
        var shop = BinaryPrimitives.ReadInt32LittleEndian(packet[6..]);
        var slot = BinaryPrimitives.ReadInt32LittleEndian(packet[10..]);
        var item = BinaryPrimitives.ReadInt64LittleEndian(packet[14..]);
        var sequence = BinaryPrimitives.ReadInt64LittleEndian(packet[22..]);
        if (shop < 0 || sequence < 0) return false;
        var valid = action switch {
            CoopShopAction.FreezeRequest => slot is >= 2 and <= 8 && item == -1 && sequence > 0,
            CoopShopAction.FrozenState => (slot == -1 && item == -1) || (slot is >= 2 and <= 8 && item >= 0),
            CoopShopAction.PersonalStock => slot>=0 && slot<100*layout.Slots &&
                (slot % 100 < 72 || slot % 100 == 99) && sequence > 0,
            CoopShopAction.ChestOffer or CoopShopAction.ChestInitial =>
                slot >= 0 && item is >= 0 and <= int.MaxValue && sequence is >= 1 and <= LootRerollOffers.MaxItems && slot < sequence,
            CoopShopAction.TimedPick => layout.Contains(slot) && item is >=0 and <LootRerollOffers.MaxItems && sequence is 1 or 2,
            CoopShopAction.ChestRound => slot>0 && slot<=layout.Mask && item == -1 && sequence is >= 1 and <= LootRerollOffers.MaxItems,
            CoopShopAction.RefreshRequest or CoopShopAction.RefreshPaid =>
                layout.Contains(slot) && item == -1 && sequence > 0,
            _ => false
        };
        if (!valid) return false;
        result = new CoopShopMessage(action, shop, slot, item, sequence);
        return true;
    }
}

// Reliable Steam messages arrive in order per peer. Only retain one bounded
// partial payload per member. A new first part supersedes a failed transfer.
internal sealed class LobbyPackets {
    internal const int MaxPacket=900, Header=12, Payload=MaxPacket-Header;
    private const uint Magic=0x31504652;
    private sealed record Partial(uint Serial,byte[] Bytes,long Until) { public int Received; }
    private readonly Dictionary<ulong,Partial> pending=[];
    internal void Clear()=>pending.Clear();
    internal void Forget(ulong id)=>pending.Remove(id);
    internal static IEnumerable<byte[]> Split(byte[] bytes,uint serial) {
        if(bytes.Length is <1 or >65536) yield break;
        if(bytes.Length<=MaxPacket) {yield return bytes; yield break;}
        for(int i=0;i<bytes.Length;i+=Payload) {
            int amount=Math.Min(Payload,bytes.Length-i);
            byte[] packet=new byte[Header+amount];
            BinaryPrimitives.WriteUInt32LittleEndian(packet,Magic);
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4),serial);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(8),(ushort)(bytes.Length-1));
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(10),(ushort)i);
            Buffer.BlockCopy(bytes,i,packet,Header,amount);
            yield return packet;
        }
    }
    internal static bool Fragment(ReadOnlySpan<byte> packet)=>packet.Length>=Header && BinaryPrimitives.ReadUInt32LittleEndian(packet)==Magic;
    internal byte[]? Receive(ulong sender,ReadOnlySpan<byte> packet,long now) {
        if(!Fragment(packet) || packet.Length>MaxPacket) return null;
        uint serial=BinaryPrimitives.ReadUInt32LittleEndian(packet[4..]);
        int total=1+BinaryPrimitives.ReadUInt16LittleEndian(packet[8..]);
        int offset=BinaryPrimitives.ReadUInt16LittleEndian(packet[10..]);
        if(total<=MaxPacket || offset>=total || offset%Payload!=0 || packet.Length-Header!=Math.Min(total-offset,Payload)) return null;
        if(offset==0) pending[sender]=new(serial,new byte[total],now+10000);
        if(!pending.TryGetValue(sender,out var entry) || entry.Serial!=serial || entry.Until<now ||
           entry.Bytes.Length!=total || entry.Received!=offset) return null;
        packet[Header..].CopyTo(entry.Bytes.AsSpan(offset));
        entry.Received+=packet.Length-Header;
        if(entry.Received!=total) return null;
        pending.Remove(sender);
        return entry.Bytes;
    }
}

internal sealed class ProceedRecovery {
    private int target=-1,observations;
    private long first,last;
    internal void Clear() {target=-1; observations=0;}
    internal void Observe(int local,JoinFrame host,long now,bool leavingAdmission=false) {
        // At a hallway boundary the host passes through a transition room
        // before the shop. Only authorize the first local exit, never skip it.
        bool crossing=leavingAdmission && host.Late && host.Store && host.Position==0 && host.Notch==local+2;
        if(local<=1 || host.Notch!=local+1 && !crossing || host.Removing!=0) {Clear();return;}
        if(target!=local+1 || now-last>2600) {first=now; observations=0; target=local+1;}
        last=now;observations++;
    }
    internal bool Ready(int local,long now)=>target==local+1 && observations>=3 && now-first>=1800 && now-last<=1500;
}

internal static class ShopSquarePlan {
    // A remote purchase may target a slot that is empty in the local shop.
    // Reuse another square temporarily to keep existing native IDs stable.
    internal static int Donor(long[] squares,int slot) {
        if(slot<0 || slot>=squares.Length) return -1;
        if(squares[slot]>=0) return slot;
        for(int i=0;i<squares.Length;i++) if(squares[i]>=0) return i;
        return -1;
    }
}
