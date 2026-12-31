using RabbitSteel.ShopReroll;

internal static class PerformanceChecks {
    internal static void Run() {
        static void Assert(bool ok,string cause) { if(!ok) throw new Exception(cause); }
        var attack=new Attack("mv_test_0",120,1000,Gold:75);
        string Key(long gold,params Attack[] extras) => ForecastQueue.BuildKey("kit",[attack with {Gold=gold},..extras]);
        Assert(Key(10)==Key(5),"buying levels reuses the rotation");
        var staff=new Attack("it_royal_staff",0,0,B:10);
        var crown=new Attack("it_queens_crown",0,0,A:20,B:40);
        Assert(Key(39,staff)==Key(30,staff) && Key(40,staff)!=Key(39,staff),"staff tiers");
        Assert(Key(39,crown)==Key(20,crown) && Key(19,crown)!=Key(20,crown) && Key(39,crown)!=Key(40,crown),"crown tiers");
        var result=new Projection(100,100,90,[]){Gains=[5,20]};
        Assert(result.Scaled([[attack],[attack with {LevelFactor=2}]]).AllyDps==45 && result.AllyDps==0,"apply each level once");
        Assert(MenuOrder.Between(620,150,400) && MenuOrder.Between(150,620,400) &&
            !MenuOrder.Between(620,405,400) && !MenuOrder.Between(620,620,400),"insert upgrade row only on skips");
        var round=new SupportRound(4);
        for(int i=0;i<10;i++) {
            round.Apply(i,1,i,true,"bleed",20,30000);
            round.Apply(10+i,2,i,true,"bleed",10,30000);
            round.Apply(20+i,2,i,true,"bleed",15,30000);
        }
        for(int i=0;i<1000;i++) round.Hit(0,i%10,100,1,i);
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<20000;i++) round.Hit(0,i%10,100,1,i);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Assert(bytes<2048 && round.Rows[0][1].Assist==210000 && round.Rows[0][2].Assist==210000,"allocation/duplicate bleed regression "+bytes);
        Console.WriteLine($"20,000 multi-target assist hits allocated {bytes} managed bytes after warmup.");
    }
}
