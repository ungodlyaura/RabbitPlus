using RabbitSteel.ShopReroll;

internal static class ChestChecks {
    public static void Run() {
        static void Check(bool ok,string name) { if(!ok) throw new Exception(name); }
        for(int n=6;n<=10;n++) {
            var points=Enumerable.Range(0,n+1).Select(i=>LootRerollOffers.GridPoint(n,i,960,610)).ToArray();
            Check(points.Distinct().Count()==n+1 && points[n].X-60>=1140,"reroll clears native header");
            var rows=points.Take(n).GroupBy(point=>point.Y).ToArray();
            Check(rows.Length==2 && rows.All(row=>row.Average(p=>p.X)==960 && row.Count()<=5),"two balanced rows");
            Check(rows[0].Key-260>points[n].Y+40 && rows[1].Key-rows[0].Key>=300,"clear marker and captions");
            Check(points.Take(n).All(point=>point.X>=185 && point.X<=1735 && point.Y>=445 && point.Y<=760),"card bounds");
            foreach(var row in rows) Check(row.Zip(row.Skip(1)).All(pair=>pair.Second.X-pair.First.X>=370),"description separation");
        }
        Check(!JoinRules.ShowPage(true,14,0,false) && JoinRules.ShowPage(true,14,0,true)
            && JoinRules.ShowPage(false,14,0,false) && !JoinRules.ShowPage(false,14,14,false),
            "shop observer keeps inventory control and guest keeps catch-up");
        var pool=Enumerable.Range(1,50).Select(x=>(long)x).ToArray();
        var filled=LootRerollOffers.CompleteChest([2,4,7,9],pool,12);
        Check(filled.Length==5 && filled.Distinct().Count()==5 && filled.Take(4).SequenceEqual(new long[]{2,4,7,9}) &&
            filled.SequenceEqual(LootRerollOffers.CompleteChest([2,4,7,9],pool.Reverse(),12)) &&
            !LootRerollOffers.Alternate(filled,pool,12,0).Intersect(filled).Any(),"four-player chest normalizes to five plus a fresh page");
        var first=LootRerollOffers.Draw(pool,10,new Random(3));
        var second=LootRerollOffers.Alternate(first,pool,3,0);
        Check(first.Concat(second).Distinct().Count()==20,"opening rewards and reroll distinct");
        Check(LootRerollOffers.OpeningCount(3,10)==6 && LootRerollOffers.OpeningCount(5,10)==10 &&
            LootRerollOffers.OpeningCount(6,10)==0 && LootRerollOffers.OpeningCount(4,7)==0,"double visible count only");
        Check(LootRerollOffers.Voters([10,10],10)==3 && LootRerollOffers.Voters([9,10,-10,10],10)==10 &&
            LootRerollOffers.Voters([-1,-1],-1)==0,"shared marker voters");
        var history=new RunHistory();
        Check(history.IsOpeningChest(3),"fresh run");
        history.Record(3,first,second,[]);
        Check(history.IsOpeningChest(4),"preparing a chest does not consume opening bonus");
        history.OpenChest(3);
        Check(!history.IsOpeningChest(4),"opening consumes bonus");
        history.Award(3,second[9]);
        var resumed=RunHistory.Import(history.Export(new()));
        Check(!resumed.IsOpeningChest(5),"continued run retains first chest");
        var rabbit=new RabbitId(8,0);
        resumed.Request(rabbit,RewardMode.Choose);
        resumed.SetPostBattle(true);
        Check(resumed.Page(rabbit) is {Items.Length:10,CanReroll:true} && resumed.Reroll(rabbit,3) &&
            resumed.Page(rabbit) is {Items.Length:9} page && !page.Items.Contains(second[9]),"guest receives unclaimed items");
        Check(JoinFrame.Parse(new JoinFrame("page",3,1,1,first).Encode(),false)!=null &&
            JoinFrame.Parse(new JoinFrame("pick",3,1,Choice:9).Encode(),true)!=null &&
            JoinFrame.Parse(new JoinFrame("page",3,1,1,[..first,51]).Encode(),false)==null,"wide page bounds");
        foreach(var action in new[]{CoopShopAction.ChestOffer,CoopShopAction.ChestInitial,CoopShopAction.ChestRound}) {
            var message=action==CoopShopAction.ChestRound?new CoopShopMessage(action,3,3,-1,10):new(action,3,9,first[9],10);
            var bytes=new byte[CoopShopMessage.Size];
            message.Encode(bytes);
            Check(CoopShopMessage.TryDecode(bytes,out var decoded) && decoded==message,"host stock and round");
            (message with {Sequence=11}).Encode(bytes);
            Check(!CoopShopMessage.TryDecode(bytes,out _),"oversized reward list");
        }
        Console.WriteLine("Passed opening chest, shared reroll votes, host packet and catch-up checks.");
    }
}
