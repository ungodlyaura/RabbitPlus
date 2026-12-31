namespace RabbitSteel.ShopReroll;

// A successful Steam send only queues a packet. Retain it until the specific
// recipient reports that the native inventory contains the requested items.
internal sealed class StockDelivery {
    private readonly Dictionary<(ulong Peer,int Player),(JoinFrame Frame,long Due)> pending=[];
    public void Track(ulong peer,JoinFrame frame,long now) =>
        pending[(peer,frame.Player)]=(frame,now+1800);
    public bool Pending(ulong peer,JoinFrame f) =>
        pending.TryGetValue((peer,f.Player),out var delivery) && delivery.Frame.Ticket==f.Ticket && delivery.Frame.Notch==f.Notch;
    public bool Confirm(ulong peer,JoinFrame ack) {
        var key=(peer,ack.Player);
        return pending.TryGetValue(key,out var x) && x.Frame.Ticket==ack.Ticket &&
            x.Frame.Notch==ack.Notch && pending.Remove(key);
    }
    public void Clear() => pending.Clear();
    public IEnumerable<(ulong Peer,JoinFrame Frame)> Due(long now) {
        foreach(var (key,x) in pending.ToArray()) {
            if (now<x.Due) continue;
            pending[key]=(x.Frame,now+2500);
            yield return (key.Peer,x.Frame);
        }
    }
}
