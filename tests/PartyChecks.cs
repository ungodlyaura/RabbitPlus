using RabbitSteel.ShopReroll;

internal static class PartyChecks {
    static void Check(bool ok,string scenario) {
        if(!ok) throw new Exception("Party check failed: "+scenario);
    }
    public static void Run(Attack[][]? kits=null) {
        foreach(int count in new[]{4,5,8,12}) Simulate(new PartyLayout(count),count>5?null:kits);
        Check(JoinFrame.Parse(new JoinFrame("phase",2,Hall:0,Position:0,Party:2,LootSlots:24).Encode(),false)==null,
            "reject incomplete host layout");
        Check(JoinFrame.Parse(new JoinFrame("phase",2,Hall:0,Position:0,Party:2,LootSlots:6,PotionSlots:int.MaxValue).Encode(),false)==null,
            "reject excessive host layout");
        Check(new PartyLayout(5,25).RowCount==29,"reserve native non-player rows");
        Check(JoinFrame.Parse(new JoinFrame("phase",2,Hall:0,Position:0,Party:5).Encode(),false)==null,
            "native session rejects unsupported fifth player");
    }

    static void Simulate(PartyLayout layout,Attack[][]? kits) {
        int n=layout.Slots,last=n-1;
        for(int row=-1;row<=layout.RowCount;row++) {
            bool extra=layout.ExtraRow(row,out int owner,out int alias);
            Check(extra==(row>=3 && row<layout.RowCount && (row-3)%n>=4),"extra HUD row detection");
            if(extra) Check(layout.Row((row-3)/n,owner)==row && alias==layout.Row((row-3)/n,3),"HUD row group and owner");
        }
        foreach(int buyer in Enumerable.Range(0,n))
            for(int row=0;row<layout.RowCount;row++)
                Check(layout.CanEditRow(buyer,row)==(row<3 || (row-3)%n==buyer),"inventory ownership");
        Check(!PartyLayout.CanBuyGem(0,24) && !PartyLayout.CanBuyGem(23,24) &&
              !PartyLayout.CanBuyGem(24,0) && PartyLayout.CanBuyGem(24,24),"gem wallet");
        int[] players=Enumerable.Range(0,n).ToArray();
        foreach(double screen in new[]{1280d,1920d}) {
            double half=Math.Floor((screen-32)/n)/2;
            double right=0;
            foreach(int p in players) {
                double center=PartyLayout.Center(screen,n,p);
                Check(center-half>=right && center+half<=screen,"party bars fit without overlap");
                right=center+half;
            }
        }
        var identities=players.Select(p=>new RabbitId((ulong)(100+p),0)).ToArray();
        var scores=new SupportRound(n);
        var history=new RunHistory();
        var rows=new long[layout.RowCount][];
        var receivers=players.Select(_=>new LobbyPackets()).ToArray();
        uint serial=0;
        JoinFrame Deliver(JoinFrame frame,int receiver,bool host=false) {
            byte[]? decoded=null;
            foreach(var packet in LobbyPackets.Split(frame.Encode(),++serial))
                decoded=LobbyPackets.Fragment(packet)?receivers[receiver].Receive(1,packet,100):packet;
            return JoinFrame.Parse(decoded,host,layout)??throw new Exception($"Rejected {frame.Kind} player={frame.Player}");
        }
        foreach(int p in players) {
            for(int group=0;group<4;group++) {
                int row=layout.Row(group,p);
                Check(rows[row]==null && row>=3,"unique equipment rows");
                if(n==4) Check(row==3+4*group+p,"preserve native positions");
                if(n==5) Check(row==3+5*group+p,"match native five-player row mapping");
                rows[row]=group==1?[p,10+p,20+p,30+p]:[100*group+p];
            }
        }
        var copies=EndlessRules.ExtraCopies(new int[n],layout.Mask,5);
        Check(copies==layout.Mask-1,"extra copies for all but native winner");
        Check(EndlessRules.SharedClaims(new int[n],layout.Mask,5)==layout.Mask,"every shared pick");
        Check(EndlessRules.SharedClaims([1,1,2,3],15,5)==3,"leave distinct choices for native pickup");
        Check(EndlessRules.SharedClaims([1,1,4,4],14,4)==0,"exclude finished players and rerolls");
        Check(LootRerollOffers.Voters(Enumerable.Repeat(5L,n),5)==layout.Mask,"all marker votes");
        var guests=new List<SavedPlayer>();
        foreach(int p in players) {
            var phase=Deliver(new("phase",2,Party:n,Hall:0,Position:1,Owners:players,Battle:true,LootSlots:24,PotionSlots:9),p);
            Check(phase.LootSlots==24 && phase.PotionSlots==9,"late join preserves empty hotbar slots");
            Check(phase.Party==n && RosterRules.Matches(phase.Owners,players,p,layout),"phase roster");
            int i=layout.Loot(p);
            rows[i]=[..rows[i],426,426];
            var hand=new JoinFrame("chestHand",2,p+1,p,rows[i],Character:p,Owners:players,Ranks:[[0,0,1]]);
            foreach(int peer in players) {
                var view=Deliver(hand,peer);
                var missing=RosterRules.MissingCopies(view.Items!,[200+p,426]);
                Check(missing.SequenceEqual([2]) && view.Ranks![0][2]==1,"duplicate ownership");
                Check(Deliver(new("applied",2,view.Ticket,p),0,true).Player==p,"ack");
            }
            long[][] stock=[[],rows[layout.Weapon(p)],rows[i],rows[layout.Potion(p)]];
            var snapshot=new PlayerSnapshot(stock,45,p,0,0);
            history.Save(identities[p],snapshot);
            guests.Add(new(p==0?new RabbitId(0,0):identities[p],snapshot,1));
            scores.Apply(p,p,(p+1)%n,false,"warcry",0,2000);
        }
        history.SetPostBattle(true);
        foreach(int p in players) {
            var id=identities[p];
            Check(history.Request(id,RewardMode.Choose),"rejoin queue");
            var stock=history.Restore(id)!;
            var restored=Deliver(new("stock",3,20+p,p,stock.Rows[2],Owners:players,Character:p,
                Gold:stock.Gold,Weapons:stock.Rows[1],Potions:stock.Rows[3]),p);
            Check(restored.Items!.SequenceEqual([200L+p,426,426]) && restored.Weapons![0]==p &&
                restored.Potions![0]==300+p,"no inventory crossover");
            history.Cancel(id);
            scores.Hit(p,0,120,0,100);
        }
        scores.Apply(11,last,0,false,"haste",0,2000);
        scores.Cast(0,200,800);
        scores.Reduction(last,0,5000,1000);
        scores.Protect(last,0,500);
        scores.Contact(0,300,3000,true,false,false);
        foreach(int p in players) {
            var row=Deliver(new("supportRow",3,Player:p,Scores:scores.Rows[p]),0,true);
            Check(row.Scores!.SequenceEqual(scores.Rows[p]),"score row");
            Check(scores.Score(p,10) is {Damage:120,Assist:20},"damage and assists");
        }
        var totals=players.Select(p=>scores.Score(p,10)).ToArray();
        var report=Deliver(new("supportTotals",3,Scores:[..totals,..totals]),last);
        Check(report.Scores![last+n] is {Saves:1,Reduced:4,Gcd:.2},"last player support");
        Check(!scores.InParty(n) && scores.Score(n,1)==default,"score bounds");
        Check(JoinRules.CanSpawn(true,0,800,last,last,layout) && !JoinRules.CanSpawn(true,0,800,n,n,layout),"spawn bound");
        Check(RosterRules.NeedsRepair(last,n,3,3,0,700,layout),"missing peer");
        var bytes=new byte[CoopShopMessage.Size];
        new CoopShopMessage(CoopShopAction.ChestRound,2,layout.Mask,-1,5).Encode(bytes);
        Check(CoopShopMessage.TryDecode(bytes,out var msg,layout) && msg.Slot==layout.Mask,"all reroll");
        new CoopShopMessage(CoopShopAction.PersonalStock,2,last*100+99,0,5).Encode(bytes);
        Check(CoopShopMessage.TryDecode(bytes,out _,layout),"personal shelf");
        Check(JoinFrame.Parse(new JoinFrame("phase",2,Party:n+1,Hall:0,Position:1).Encode(),false,layout)==null,"oversize roster");
        var route=new SavedRoute(5,0,1,1,123,1,2,[new(0,"",0,0),new(2,"boss",345,0)],["hall"],[123]);
        var save=new RunCheckpoint(1,route,guests.ToArray(),new([],[],[]),[],[],"",[]);
        var dir=Directory.CreateTempSubdirectory();
        try {
            string path=Path.Combine(dir.FullName,"sim.json");
            save.Save(path,layout);
            var read=RunCheckpoint.Load(path,layout);
            Check(read?.Players.Length==n && read.Players[last].Stock.Rows[2][0]==200+last,"checkpoint");
            if(n==5) Check(RunCheckpoint.Load(path)==null,"native checkpoint limit");
        } finally { dir.Delete(true); }
        if(kits!=null) foreach(int p in players) {
            var allies=kits.Take(n).Where((_,i)=>i!=p).ToArray();
            var dps=KitDps.Estimate(kits[p],scenario:new(1,true,60,true),allies:allies).Dps;
            Check(dps>0 && double.IsFinite(dps),"DPS");
            Console.WriteLine($"{n}P {kits[p][0].Key} {dps:F1}");
        }
        Console.WriteLine($"Passed {n}P, {serial} deliveries, {rows.Count(r=>r!=null)} rows, {n} recoveries and score reports.");
    }
}
