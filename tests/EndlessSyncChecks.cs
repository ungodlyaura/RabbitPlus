using RabbitSteel.ShopReroll;
static class EndlessSyncChecks {
    static void Require(bool ok,string test) { if(!ok) throw new Exception(test); }
    public static void Run() {
        var exhausted=new FatigueWindow();
        Require(!exhausted.Update(0,true) && !exhausted.Update(2800,false) &&
            !exhausted.Update(4200,true) && exhausted.Update(6400,false),"threshold on immunity expiry");
        for(int tick=6400;tick<7400;tick++) {
            Require(exhausted.Update(tick,tick%2==0) && exhausted.Vulnerable(tick) &&
                exhausted.Until==7400,"full penalty despite recast");
        }
        Require(!exhausted.Update(7400,true) && !exhausted.Vulnerable(7400),"exact fatigue expiry");
        exhausted.Reset();
        exhausted.Update(0,true);
        Require(exhausted.Update(5000,true),"initial fatigue");
        exhausted.Hit(5100);
        Require(!exhausted.Vulnerable(5100) && !exhausted.Update(5110,true) &&
            !exhausted.Update(8100,true) && !exhausted.Update(13099,true) &&
            exhausted.Update(13100,true),"native recovery survives fatigue and consumes no budget");
        Require(EndlessRules.DeadlineAttack("bp_rabbit_queen1_enrage") &&
            EndlessRules.DeadlineAttack("bp_enrage_star") && EndlessRules.DeadlineAttack("bp_enrage") &&
            !EndlessRules.DeadlineAttack("bp_rabbit_queen1_pt9") &&
            !EndlessRules.DeadlineAttack("bp_mouse_paladin1_holyshield") &&
            EndlessRules.NeedsReplay("bp_rabbit_queen1_enrage",false) &&
            EndlessRules.NeedsReplay("bp_enrage",true) && !EndlessRules.NeedsReplay("bp_enrage",false) &&
            EndlessRules.ReplayStart(3200,70000)==3200 && EndlessRules.ReplayStart(0,60000)==-1,
            "deadline removal, phase replay and ordinary attacks");
        foreach(int loop in new[]{0,1,2,5,9}) {
            double start=876543.2,now=start,previous=0,reference=start;
            double speed=1+.1*loop;
            for(int i=0;i<12000;i++) {
                now+=i%7==0?0:5+i%27;
                double current=now-reference;
                double extra=EnemyTiming.Extra(current,previous,loop);
                reference-=extra;
                previous=current+extra;
                Require(Math.Abs(previous-(now-start)*speed)<.001,"clock drift");
                Require(Math.Abs(EnemyTiming.Deadline(start,start+previous,loop)-now)<.001,"warning and hit drift");
            }
        }
        Require(EnemyTiming.Extra(0,99,1)==0 && EnemyTiming.Deadline(99,-1,3)==-1,"reset");
        Require(EnemyTiming.BossCue("movecheck_under") && EnemyTiming.BossCue("thorncheck_fixed") &&
            EnemyTiming.BossCue("wolf_enrage_timer") && !EnemyTiming.BossCue("latlife_ruby") &&
            EnemyTiming.Warning("gml_Object_eff_bullet_warning_prs_Create_0") &&
            !EnemyTiming.Warning("gml_Object_eff_sniper_shot_warning_Create_0") &&
            !EnemyTiming.Warning("gml_Object_eff_hb_cooldown_ready_Create_0"),"enemy cue scope");
        Require(LootCapacity.Target(6,0)==6 && LootCapacity.Target(6,6)==6 &&
            LootCapacity.Target(6,8)==14 && LootCapacity.Target(6,24)==24 &&
            LootCapacity.Target(14,15)==22,
            "loot capacity and empty inventory restore");
        var occupied=new[]{5,3,0,0};
        var padding=LootCapacity.Padding([6,6,6,6],occupied,14);
        Require(padding!=null && padding.SequenceEqual([8,8,8,8]) &&
            occupied.SequenceEqual([5,3,0,0]),"pad slots without creating loot");
        Require(LootCapacity.Padding([5,6,6,6],[6,3,0,0],14)==null &&
            LootCapacity.Padding([5,6,6,6],[5,3,0,0],14)!.SequenceEqual([9,8,8,8]) &&
            LootCapacity.Initial(6,0)==6 && LootCapacity.Initial(6,5)==24 && LootCapacity.Initial(6,30)==42,
            "native inventory capacity and restored items");
        Require(ShopSquarePlan.Donor([12,15,18],1)==1 &&
            ShopSquarePlan.Donor([-1,15,18],0)==1 &&
            ShopSquarePlan.Donor([-1,-1,-1],0)==-1 &&
            ShopSquarePlan.Donor([1,2],2)==-1,
            "remote purchase preserves local square identities");
        var packets=new LobbyPackets();
        foreach(int length in new[]{901,1776,2000,65536}) {
            var buffer=new byte[length];new Random(length).NextBytes(buffer);
            var parts=LobbyPackets.Split(buffer,2).ToArray();
            Require(parts.All(p=>p.Length<=900),"oversized packet");
            Require(packets.Receive(2,parts.Last(),1)==null,"missing first");
            Require(packets.Receive(3,parts[0],2)==null,"partial");
            byte[]? full=null;
            foreach(var p in parts) full=packets.Receive(2,p,3);
            Require(full!=null && full.SequenceEqual(buffer),"reassembly");
            packets.Clear();
            Require(packets.Receive(3,parts.Last(),4)==null,"old connection");
        }
        var row=new JoinFrame("supportRow",6,Player:0,Scores:new Contribution[4]);
        Require(JoinFrame.Parse(row.Encode(),true)?.Player==0,"first player score");
        var scores=new JoinFrame("supportTotals",6,Scores:Enumerable.Repeat(new Contribution(6600,610,1.5,1,20),8).ToArray());
        var raw=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(scores);
        Require(JoinFrame.Parse(scores.Encode(),false)?.Scores?.SequenceEqual(scores.Scores!)==true,"compact stats");
        var win=new JoinFrame("phase",13,Party:4,Late:true,Battle:true,Scene:6,Recipient:5);
        bool Match(JoinFrame f)=>JoinRules.SpectatorVictory(f,13,13,5,4);
        Require(Match(win) && Match(win with {Scene=1,Finished=true}) &&
            !Match(win with {Scene=5}) && !Match(win with {Late=false}) &&
            !Match(win with {Notch=14}) && !Match(win with {Party=5}) &&
            !Match(win with {Recipient=2}) && !Match(win with {Removing=1}),"late spectator victory");
        var boundary=new ProceedRecovery();
        var shop=win with {Notch=15,Position=0,Store=true,Battle=false,Scene=1};
        for(int i=0;i<3;i++) boundary.Observe(13,shop,i*1000);
        Require(!boundary.Ready(13,2000),"no cross-room recovery for normal joins");
        for(int i=0;i<3;i++) boundary.Observe(13,shop,i*1000,true);
        Require(boundary.Ready(13,2000) && !boundary.Ready(14,2000),"recover only the missed battle exit");
        var recovery=new ProceedRecovery();
        var f=new JoinFrame("phase",7,Party:2);
        recovery.Observe(6,f,0);
        recovery.Observe(6,f,1000);
        Require(!recovery.Ready(6,2200),"early proceed");
        recovery.Observe(6,f,2010);
        Require(recovery.Ready(6,2100) && !recovery.Ready(7,2100) && !recovery.Ready(6,4000),"same room only");
        recovery.Observe(6,f with {Notch=8},2200);
        Require(!recovery.Ready(6,2200),"no skipping");
        Console.WriteLine($"Passed 60,000 clock steps, cue isolation, Steam transfer, reconnect cleanup and proceed checks. Score packet {raw.Length} -> {scores.Encode().Length} bytes.");
    }
}
