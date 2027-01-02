namespace RabbitSteel.ShopReroll;

// Slot capacity belongs to the receiving environment, never to an incoming
// packet. Native scripts still use four-wide groups for the first 16 rows.
internal sealed class PartyLayout {
    public const int NativeSlots=4, MaxSlots=31, Groups=4;
    public static readonly PartyLayout Native=new(NativeSlots);
    public static PartyLayout Current { get; internal set; }=Native;
    public int Slots {get;}
    public int Mask => (1<<Slots)-1;
    public int RowCount {get;}
    public PartyLayout(int slots,int reservedRows=19) {
        if(slots is <NativeSlots or >MaxSlots) throw new ArgumentOutOfRangeException(nameof(slots));
        if(reservedRows<3+Groups*NativeSlots) throw new ArgumentOutOfRangeException(nameof(reservedRows));
        Slots=slots;
        RowCount=checked(reservedRows+(slots-NativeSlots)*Groups);
    }
    public static double Center(double screen,int count,int slot)=>Math.Round(16+(screen-32)/count*(slot+.5));
    public bool Contains(int p)=>p>=0 && p<Slots;
    public bool ExtraRow(int row,out int player,out int alias) {
        player=alias=-1;
        if(Slots<=NativeSlots || row<3 || row>=3+Groups*Slots) return false;
        player=(row-3)%Slots;
        if(player<NativeSlots) return false;
        alias=row-player+NativeSlots-1;
        return true;
    }
    public bool CanEditRow(int player,int row) =>
        Contains(player) && row>=0 && (row<3 || row<3+Groups*Slots && (row-3)%Slots==player);
    public static bool CanBuyGem(long gold,double price) =>
        double.IsFinite(price) && price>0 && gold>=price;
    public int Row(int group,int player) {
        if(!Contains(player)) throw new ArgumentOutOfRangeException(nameof(player));
        if(group<0 || group>=Groups) throw new ArgumentOutOfRangeException(nameof(group));
        return 3+Slots*group+player;
    }
    public int Weapon(int p)=>Row(1,p);
    public int Loot(int p)=>Row(2,p);
    public int Potion(int p)=>Row(3,p);
}
