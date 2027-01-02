using RabbitSteel.ShopReroll;
Check(PotionRules.Total(3)==1.75 && PotionRules.Next(3)==.125,"diminishing copies");
Check(PotionRules.Description("pt_time",2,true).Contains("0.375s") && PotionRules.Description("pt_luck",2,true).Contains("2.5% luck"),"next copy tooltip");
Check(PotionRules.Fire(6)==.35 && PotionRules.Fire(9)==.35 && PotionRules.Fire(3)==.25,"party fire");
Check(PotionRules.Night(2)==.7 && PotionRules.Night(6)==1.05,"darkness cap");
Check(SupportText.Compact(1050000)=="1.05 million","result abbreviation");
Check(PotionDescription.TrimExpiry("Power.  Lasts until the next stage.")=="Power.","potion duration");
Check(PotionDescription.TrimExpiry("Power.#Lasts until#next stage")=="Power.","wrapped duration");
Check(PotionDescription.TrimExpiry("Heal.  Lasts until the next stage, or until healed.")=="Heal.  Lasts until healed.","heal charges");
DiscordChecks.Run();
var listing=new LobbyListing("1.0.8",5,12,false,true,true,0,Guid.NewGuid());
Check(LobbyListing.Parse(listing.Encode())==listing && listing.Label(false).Contains("5/12 players  Lobby"),"public lobby");
var ongoing=listing with {Running=true};
Check(ongoing.Label(false).Contains("Late join") && ongoing.Label(true).Contains("Rejoin"),"late versus returning");
var endless=ongoing with {Loop=3,Late=false};
Check(endless.Label(true).Contains("Endless loop 3  Rejoin") && endless.Label(false).Contains("Rejoin only"),"endless reconnect only");
Check((ongoing with {Players=12}).Label(true).EndsWith("Full") &&
    (ongoing with {Reconnect=false}).Label(true).EndsWith("Closed"),"access restrictions");
Check(LobbyListing.Parse(null)==null && LobbyListing.Parse((listing with {Capacity=0}).Encode())==null &&
    LobbyListing.Parse((listing with {Build="abc#"}).Encode())==null && LobbyListing.Parse("random")==null,"ignore unrecognized listings");
Check(LobbyRules.Order.Distinct().Count()==17,"all guest settings");
var hostRules=new Settings {StartSpeed=150,StartHearts=8,PickSeconds=25,Join=true,Reconnect=false,HostDebug=true};
var guestRules=new Settings();
LobbyRules.Apply(guestRules,LobbyRules.Pack(hostRules));
foreach(int index in LobbyRules.Order)
    Check(LobbyRules.Value(hostRules,index)==LobbyRules.Value(guestRules,index),"guest rule value "+index);
Check(LobbyRules.Value(guestRules,LobbyRules.Speed)=="150%" && LobbyRules.Value(guestRules,4)=="OFF","guest display values");
Console.WriteLine("Passed public listings and guest settings checks.");
var wireRules=new byte[CoopHeartbeat.LobbySize];
var localOptions=new Settings {TeammateOpacity=75,DiscordJoin=false,NormalizeInput=true};
Check(localOptions.LobbySize==0 && localOptions.LongPotions && !localOptions.HostDebug,"lobby defaults");
for(uint size=0;size<=4;size++) for(int index=0;index<LobbyRules.Timer;index++) {
    if(index is 11 or 15) continue; // reserved bits from the formerly separate toggles
    uint rules=(size<<16)|(1u<<index);
    CoopHeartbeat.EncodeLobby(wireRules,rules,true);
    Check(CoopHeartbeat.TryLobby(wireRules,out var echoed,out var match) && match && echoed==rules,"host rule packet");
    Check(!CoopHeartbeat.TryLobby(wireRules.AsSpan(0,7),out _,out _),"legacy heartbeat rejected");
    LobbyRules.Apply(localOptions,rules);
    Check(LobbyRules.Pack(localOptions)==rules,"host options roundtrip");
    Check(localOptions.TeammateOpacity==75 && !localOptions.DiscordJoin && localOptions.NormalizeInput,"private controls remain local");
}
for(int i=LobbyRules.Timer;i<=LobbyRules.Hearts;i++) {
    for(int choice=0;choice<LobbyRules.Values(i).Length;choice++) {
        uint rules=LobbyRules.Change(LobbyRules.Pack(localOptions),i,choice);
        LobbyRules.Apply(localOptions,rules);
        Check(LobbyRules.Index(localOptions,i)==choice && LobbyRules.Pack(localOptions)==rules,"run modifier roundtrip");
    }
}
Check(!LobbyRules.Valid(5u<<16) && !LobbyRules.Valid(uint.MaxValue),"invalid lobby size");
if(args.Contains("--party")) {
    var partyData=Environment.GetEnvironmentVariable("RABBIT_DATA")??throw new Exception("RABBIT_DATA required");
    PartyChecks.Run(ClassChecks.Kits(KitDps.ReadTemplates(partyData)));
    return;
}
PartyChecks.Run();
EndlessSyncChecks.Run();
ChestChecks.Run();
var devices=new InputChoice();
Check(devices.Choose(8,1,1,false)==0,"pad takes over keyboard");
Check(devices.Choose(0,1,1,true)==8,"key takes over held stick");
Check(devices.Choose(8,1,1,false)==8,"held stick cannot steal focus back");
Check(devices.Choose(8,1,0,false)==8 && devices.Choose(8,1,1,false)==0,"new press restores controller");
Check(devices.Choose(0,0,1,false)==8,"unplug returns to keyboard");
Check(devices.Choose(8,128,128,false)==7,"last supported pad");
devices.Reset();
Check(devices.Choose(8,3,2,false)==1,"new session accepts controller input");
Console.WriteLine("Passed keyboard and controller switching checks.");
PerformanceChecks.Run();

static void Check(bool condition, string scenario) {
    if (!condition) throw new Exception(scenario);
}
Check(Enumerable.Range(-1,7).All(i=>SkinColors.Border(i)==0) && SkinColors.Border(10)==0,"native borders for standard and unknown palettes");
Check(new[]{6,7,8,9}.Select(i=>SkinColors.Border(i)).SequenceEqual([0x4545FF,0xFF62C2,0x43CBFF,0x43CBFF]),"Hard, Lunar and Extra borders by palette ID");
Check(Enumerable.Range(0,4).Select(EndlessRules.Health).SequenceEqual([1,4,16,64]),"exponential health per repeat");
Check(Enumerable.Range(0,4).Select(EndlessRules.Speed).SequenceEqual([1,1.1,1.2,1.3]),"linear enemy speed");
var request=new NativeMenuRequest();
request.Arm(44,33,100);
Check(!request.Press(43,18,0,101) && !request.Press(44,19,0,102) && !request.Press(44,18,1,103),"unrelated controls unchanged");
Check(request.Press(44,18,0,104) && !request.Press(44,18,0,105) && request.Consume(33,300) && !request.Consume(33,301),"one victory per request");
request.Arm(44,33,400);
Check(request.Press(44,18,0,410) && !request.Consume(34,450),"room change cancels shortcut");
request.Arm(44,33,500);
Check(!request.Press(44,18,0,700),"expired shortcut leaves pause alone");
request.Arm(44,33,800);
Check(request.Press(44,18,0,801) && !request.Consume(33,2600),"blocked pause never changes a later menu");
Console.WriteLine("Passed victory shortcut isolation, expiry and room checks.");
var window=new FatigueWindow();
Check(!window.Update(0,true) && !window.Update(4999,true) && window.Update(5000,true),"five seconds uninterrupted");
Check(window.Update(5300,false) && window.Update(5999,true) && !window.Update(6000,true),"recasting during fatigue");
window.Reset();
Check(!window.Update(0,true) && !window.Update(3000,false) && !window.Update(4000,true) &&
    !window.Update(5999,true) && window.Update(6000,true),"five in seven with gap");
Check(!window.Update(7000,true) && !window.Update(11999,true) && window.Update(12000,true) &&
    !window.Update(1,true),"single warning and timer wrap");
window.Reset();
Check(!window.Update(0,true) && !window.Update(3000,false) && !window.Update(5500,true) &&
    !window.Update(7500,true) && !window.Update(10499,true) && window.Update(10500,true),"clip partial old span");
var limits=new FightLimits();
for(int i=0;i<3;i++){ Check(limits.Protected(0),"first three blocks"); limits.Block(0); }
Check(!limits.Protected(0) && limits.Protected(1),"independent shield caps");
Check(limits.Gold(0,5)==2 && limits.Gold(1,1)==0 && limits.Gold(0,1)==1 && limits.Gold(0,-15)==-15,"half rewards only");
limits.StartFight();
Check(limits.Protected(0) && limits.Gold(1,1)==1,"fight resets blocks and retains spare coin");
var allPools=Enumerable.Range(1,30).Select(i=>(long)i).ToArray();
var firstPage=LootRerollOffers.Draw(allPools,5,new Random(81));
var nextPage=LootRerollOffers.Alternate(firstPage,allPools,12,0);
Check(firstPage.Distinct().Count()==5 && nextPage.Distinct().Count()==5 &&
    !firstPage.Intersect(nextPage).Any() && nextPage.SequenceEqual(LootRerollOffers.Alternate(firstPage,allPools.Reverse(),12,0)),
    "chest recovery uses same pool regardless of order");
Check(LootRerollOffers.Alternate(firstPage,allPools,12,1).Length==0,"no endless reroll recovery");
Check(LootRerollOffers.IsLoot("it_raven_grimoire") &&
    !new[]{"it_unknown","pt_gold","mv_druid_0","mv_wizard_1_opal",""}.Any(LootRerollOffers.IsLoot),"loot-only filter");
var oldChest=new SavedHistory([], [new SavedChest(3,[100,1,2],[3,4],[1],[])],[]);
var returning=new RabbitId(44,0);
var imported=RunHistory.Import(oldChest,id=>id!=100);
imported.SetPostBattle(true);
imported.Request(returning,RewardMode.Choose);
Check(imported.Page(returning) is {CanReroll:false,Items:[2]} && !imported.Reroll(returning,3),"legacy endless chest");
Check(!HeldSkill.Ready(false,10,0,0,0) && HeldSkill.Ready(false,0,0,0,0) &&
    !HeldSkill.Ready(true,0,0,0,0) && !HeldSkill.Ready(false,0,3,1,2) &&
    HeldSkill.Ready(false,0,4,2,2),"held skills skip disabled, cooling or exhausted slots");
foreach(int count in new[]{24,300}) {
    var items=Enumerable.Range(1,count).Select(i=>(long)i).ToArray();
    var snapshot=new JoinFrame("stock",33,DateTime.UtcNow.Ticks,1,items,Gold:234,Weapons:[1,2,3,4],Potions:[8],
        Level:261,Hp:5,Character:2,Trinket:11,TrinketTriggers:1,Ranks:[[],[0,1,2,3],new long[count],[0]]);
    byte[]? payload=null;
    var packets=new LobbyPackets();
    foreach(var part in LobbyPackets.Split(snapshot.Encode(),99))
        payload=LobbyPackets.Fragment(part)?packets.Receive(8,part,4):part;
    var unpacked=JoinFrame.Parse(payload,false);
    Check(unpacked?.Level==261 && unpacked.Items!.SequenceEqual(items) && unpacked.Ranks![2].Length==count &&
        unpacked.TrinketTriggers==1 && unpacked.Hp==5 && (count>24 || payload!.Length<=900),"late loop inventory packet");
    Console.WriteLine($"Endless loadout {count} loot, {payload!.Length} bytes");
}
var waitingReport=new JoinFrame("stockWait",33,123,1,Party:2,Choice:5,Scene:33,Level:261);
Check(JoinFrame.Parse(waitingReport.Encode(),true)==waitingReport && JoinFrame.Parse(waitingReport.Encode(),false)==null &&
    JoinFrame.Parse((waitingReport with {Choice=7}).Encode(),true)==null,"inventory wait diagnostic validation");
var votes625=new Dictionary<ulong,bool>{{1,true},{2,false}};
Check(EndlessRules.CanTestVictory(false,1,true,true,false,false) &&
    EndlessRules.CanTestVictory(false,1,true,false,true,false) &&
    !EndlessRules.CanTestVictory(true,1,true,true,false,false) &&
    !EndlessRules.CanTestVictory(false,2,true,true,false,false) &&
    !EndlessRules.CanTestVictory(false,0,true,true,false,false) &&
    !EndlessRules.CanTestVictory(false,1,true,false,false,false) &&
    !EndlessRules.CanTestVictory(false,1,false,true,false,false) &&
    !EndlessRules.CanTestVictory(false,1,true,true,false,true),"victory testing requires offline solo free movement outside combat");
Check(EndlessRules.CanStart([1,2],votes625,1) && !EndlessRules.CanStart([1,2,3],votes625,1) &&
    !EndlessRules.CanStart([1,2],votes625,0),"one yes and one decline, missing votes, host decline");
foreach(string kind in new[]{"loopVote","loopStart","loopEnd"}) {
    var ballot=new JoinFrame(kind,47,2,Choice:1,LoopSeed:3456,BaseLevel:1);
    Check(JoinFrame.Parse(ballot.Encode(),kind=="loopVote")==ballot &&
        JoinFrame.Parse(ballot.Encode(),kind!="loopVote")==null &&
        JoinFrame.Parse((ballot with {Choice=2}).Encode(),kind=="loopVote")==null,"loop message authority "+kind);
}
Check(JoinFrame.Parse(new JoinFrame("loopStart",47,2,Choice:1).Encode(),false)==null,"missing loop seed");
Check(EndlessRules.ExtraCopies([0,0,0,0],15,5)==14,"all claim one item");
Check(EndlessRules.ExtraCopies([1,1,2,2],15,5)==10,"two pairs");
Check(EndlessRules.ExtraCopies([1,1,4,4],15,4)==2,"reroll tile excluded");
Check(EndlessRules.ExtraCopies([0,0,0,-10],6,4)==4,"only reroll participants");
Check(EndlessRules.ExtraCopies([0,1,2,3],15,5)==0,"independent picks");
var bigBag=Enumerable.Repeat(127L,1200).ToArray();
var bigStock=new JoinFrame("stock",123,4,0,bigBag,Gold:3,Potions:[],Weapons:[],Ranks:[[],[],bigBag,[]]);
Check(JoinFrame.Parse(bigStock.Encode(),false)?.Items?.Length==1200,"large inventory transfer");
Console.WriteLine("Passed endless scaling, fatigue, Steam vote rules, shared chest picks and large inventory transfer.");
var preparedChest=new SoloChestOffers(3,[1,2,3,4,5],[6,7,8,9,10]);
Check(preparedChest.Layout(3,5,5).Length==5,"first chest");
preparedChest.Spend();
Check(preparedChest.Layout(3,5,6).Length==0,"no repeat on reopen");
var laterChest=new SoloChestOffers(5,[654,498,572,595,651],[10,11,12,13,14]);
Check(laterChest.Layout(5,4,5) is [10,11,12,13],"second chest shrinks");
Check(laterChest.Layout(5,5,4).Length==4 && laterChest.Layout(5,5,6).Length==5,"row capacity");
Check(laterChest.Layout(6,5,5).Length==0,"no stale chest reuse");
var historyCheck=new RunHistory();
historyCheck.Record(5,laterChest.Original(5),laterChest.Layout(5,5,5),[]);
historyCheck.AlignUnclaimed(5,laterChest.Original(4),laterChest.Layout(5,4,5));
historyCheck.Award(5,11);
historyCheck.AlignUnclaimed(5,[1],[2]);
Check(historyCheck.Export(new()).Chests.Single() is {First.Length:4,Alternate.Length:4,Taken:[11]},"retain actual chest options and claim");
Console.WriteLine("Passed consecutive chest, capacity, history and one-use checks.");
var first = new RabbitId(101, 0);
var second = new RabbitId(202, 0);
var third = new RabbitId(303, 0);
var bag = new List<long>();
PlayerSnapshot Grant(long item) {
    bag.Add(item);
    return new([bag.ToArray(), [], [], []], 45, 1, 2, 3);
}
var run = new RunHistory();
run.Save(first, new([[15, 16], [7], [9], [23]], 30, 4, 1, 2));
run.Record(1,[1,2,3,4,5],[6,7,8,9,10],[first]);
run.Award(1,2);
run.Award(1,7);
run.Record(1,[1,2,3,4,5],[6,7,8,9,10],[first]);
run.Record(4,[11,12],[13,14],[]);
run.Award(4,11);
run.Award(4,12);
run.Record(7,[15],[15],[]);
run.Award(7,15);
Check(run.Request(second,RewardMode.Choose) && run.Request(third,RewardMode.Choose),"queue");
Check(!run.Request(second,RewardMode.Random) && run.Active == null && run.Page(second)==null,"no midfight admission");
run.SetPostBattle(true);
Check(run.Page(second)!.Items.SequenceEqual([1L,3,4,5]),"first pool after contested claim");
Check(run.Page(third)==null && !run.Pick(third,1,false,1,Grant),"waiting player");
Check(!run.Pick(second,1,false,2,Grant) && !run.Pick(second,1,false,6,Grant),"taken or hidden");
Check(run.Reroll(second,1) && !run.Reroll(second,1),"single reroll");
Check(run.Page(second)!.Items.SequenceEqual([6L,8,9,10]),"second pool");
Check(!run.Pick(second,1,false,1,Grant) && !run.Pick(second,1,true,6,_=>null),"stale and failed");
Check(run.Pick(second,1,true,6,Grant) && !run.Pick(second,1,true,6,Grant),"grant once");
Check(run.Page(second) is {Chest:4,Alternate:true,CanReroll:false},"empty first");
run.Cancel(second);
Check(run.Request(second,RewardMode.Choose),"resume");
Check(run.Reroll(third,1) && !run.Page(third)!.Items.Contains(6),"late claims reserved");
run.Cancel(third);
Check(run.Restore(second)!.Rows[0].SequenceEqual([6L]) && run.Page(second)!.Chest==4,"partial restore");
Check(!run.Finish(second) && run.Pick(second,4,true,14,Grant) && run.Finish(second),"exhausted skipped");
Check(run.Request(first,RewardMode.Random),"reconnect");
Check(run.Restore(first) is {Gold:30,Character:4,Trinket:1,Ring:2,Rows:[[15,16],[7],[9],[23]]},"identity restore");
Check(run.Page(first)!.Chest==4,"only missed chests");
bag.Clear();
Check(run.RandomRewards(first,new Random(1),Grant) && bag.SequenceEqual([13L]) && run.Finish(first),"random remaining");
run=new();run.Record(0,[1],[],[]);run.Record(1,[2],[],[]);run.Request(first,RewardMode.Random);run.SetPostBattle(true);bag.Clear();
Check(run.RandomRewards(first,new Random(1),Grant,1) && bag.Count==1 && run.Page(first)?.Chest==1,"catch-up respects remaining capacity");
var seen = new HashSet<long>();
for (int seed=0; seed<250; seed++) {
    run = new();
    run.Record(0,[1,2,3],[3,4,5],[]);
    run.Award(0,2);
    run.Award(0,4);
    run.Request(first,RewardMode.Random);
    run.SetPostBattle(true);
    bag.Clear();
    Check(run.RandomRewards(first,new Random(seed),Grant) && bag.Count==1,"one random pick");
    seen.Add(bag.Single());
}
Check(seen.SetEquals([1L,3,5]),"random union without taken items");
Console.WriteLine("Passed simulated join, reconnect, loot and 250 random pool trials.");
for (byte host=0;host<128;host++)
for (byte guest=0;guest<128;guest++) {
    var packet=new byte[CoopHeartbeat.Size];
    CoopHeartbeat.Encode(packet,host,true);
    Check(CoopHeartbeat.TryDecode(packet,guest,out var ready)==(host==guest) && ready==(host==guest),"feature mismatch");
    Check(!CoopHeartbeat.TryDecode(packet.AsSpan(0,6),guest,out _),"old handshake");
}
Console.WriteLine("Passed all 16384 pairs of gameplay settings.");
var dir=Directory.CreateTempSubdirectory("rabbit-settings-");
try {
    var ui=new Configurator();
    ui.SetConfigDirectory(dir.FullName);
    var settings=(Settings)ui.GetConfigurations().Single();
    Check(settings.Flags==127 && settings.Capture && settings.ShowDps,"default settings");
    settings.ShowDps=false;
    Check(settings.Flags==127,"DPS visibility is local");
    settings.Chest=false;
    settings.Freeze=false;
    settings.Join=false;
    settings.Reconnect=false;
    settings.Continue=false;
    settings.Save();
    Check(Settings.Load(dir.FullName) is {Flags:97,Capture:false,ShowDps:false},"config round trip");
    File.WriteAllText(settings.FilePath,"{");
    Check(Settings.Load(dir.FullName).Flags==127,"malformed config");
} finally {dir.Delete(true);}
Console.WriteLine("Passed Reloaded configuration round trip.");

var reconnect=new RunHistory();
reconnect.Remember(first,3,true);
reconnect.Remember(first,5,true);
reconnect.Remember(first,7);
Check(reconnect.Character(first)==5 && reconnect.Character(second)==-1,"lock only during run");
reconnect.Save(first,new([[1],[2],[3],[4]],22,5,0,0));
reconnect.Save(first,new([[],[],[],[]],0,8,0,0));
reconnect.Request(first,RewardMode.Choose);
reconnect.SetPostBattle(true);
Check(reconnect.Restore(first) is {Character:5,Gold:22},"wrong character cannot replace gear");
reconnect.Cancel(first);
Check(reconnect.Character(first)==5 && new RunHistory().Character(first)==-1,"rejoin retained / reset clears");
Check(reconnect.Character(new(first.Steam,1))==-1,"second local player has own class");
Console.WriteLine("Passed reconnect character ownership and save retention.");
foreach (JoinFrame frame in new JoinFrame[]{
    new("phase",3,Free:true,Hall:0,Position:3,Party:1,Character:5),
    new("page",2,56,1,[42,58],CanReroll:true),
    new("stock",3,55,1,[3,3],Gold:45,Weapons:[8,9,10,11],Potions:[],Character:8),
    new("done",3,57),new("pick",2,56,Choice:-1)}) {
    var bytes=frame.Encode();
    var host=frame.Kind=="pick";
    Check(JoinFrame.Parse(bytes,host)?.Encode().SequenceEqual(bytes)==true,"join round trip");
    Check(JoinFrame.Parse(bytes,!host)==null,"reject wrong direction");
    Check(JoinFrame.Parse(bytes.AsSpan(0,bytes.Length-1),host)==null,"truncated");
}
Check(JoinFrame.Parse(new JoinFrame("pick",1,44,Choice:LootRerollOffers.MaxItems).Encode(),true)==null,"choice bounds");
Check(JoinFrame.Parse(new JoinFrame("page",1,44,Items:[0,-1]).Encode(),false)==null,"reject invalid offers");
Check(JoinFrame.Parse(new JoinFrame("stock",1,45,8,[3],Gold:12,Weapons:[],Potions:[]).Encode(),false)==null,"invalid slot");
foreach(var message in new CoopShopMessage[]{
    new(CoopShopAction.RefreshRequest,3,1,-1,123456),
    new(CoopShopAction.RefreshPaid,3,1,-1,123456),
    new(CoopShopAction.FreezeRequest,4,2,-1,123456),
    new(CoopShopAction.FrozenState,4,4,690,1),
    new(CoopShopAction.FreezeRequest,4,6,-1,123456),
    new(CoopShopAction.FrozenState,4,6,788,1),
    new(CoopShopAction.ChestOffer,2,2,123,4),
    new(CoopShopAction.PersonalStock,7,199,long.MinValue,123456)}) {
    var bytes=new byte[CoopShopMessage.Size];
    message.Encode(bytes);
    Check(CoopShopMessage.TryDecode(bytes,out var decoded) && decoded==message,"legacy feature packet");
    Check(JoinFrame.Parse(bytes,false)==null,"unrelated packet");
}
Console.WriteLine("Passed join frame validation and shop, freeze and chest message checks.");

var arrival=new ArrivalCursor();
var battle=new JoinFrame("phase",2,Hall:0,Position:1,Party:1,Node:1,Late:true);
var chest=battle with {Notch=3,Position=2,Node=2};
arrival.Observe(battle with {Late=false});
Check(arrival.Pending==null,"starting spectator should follow native moves");
arrival.Observe(battle);
Check(!arrival.Fits(0,0) && !arrival.Fits(1,1),"wait for hallway bounds");
arrival.Observe(chest);
Check(arrival.Fits(1,3) && arrival.Pending==battle,"roster may be empty, pin battle before native move");
arrival.Complete();
arrival.Observe(chest);
Check(arrival.Pending==null,"ignore subsequent host phases for alignment");
arrival.Reset();
arrival.Observe(chest);
Check(arrival.Pending==chest,"fresh connection starts from current chest");
var heartbeat=new byte[CoopHeartbeat.Size];
CoopHeartbeat.Encode(heartbeat,15,true);
Check(CoopHeartbeat.TryDecode(heartbeat,15,out var compatible) && compatible,"current peer");
heartbeat[4]=15;
Check(!CoopHeartbeat.TryDecode(heartbeat,15,out _),"reject 0.6.0 peer");
Console.WriteLine("Passed spectator admission, hallway timing and peer version tests.");
heartbeat[4]=16;
Check(!CoopHeartbeat.TryDecode(heartbeat,15,out _),"reject 0.6.1 peer");
Check(JoinRules.VisibleParty(2,2)==1 && JoinRules.VisibleParty(3,2)==3,"omit trailing disconnect without slot shift");
Check(!JoinRules.CanSpawn(true,2,800,2,2) && !JoinRules.CanSpawn(true,0,100,1,1) &&
    !JoinRules.CanSpawn(true,0,800,2,1) && JoinRules.CanSpawn(true,0,800,1,1),"wait for native removal and stable roster");
Check(JoinRules.EnterRoom(battle with {Battle=true},1) && JoinRules.EnterRoom(battle with {Battle=true,Finished=true},1)
    && JoinRules.EnterRoom(chest with {Loot=true},1),"enter active and completed rooms");
var delivery=new StockDelivery();
var stockPacket=new JoinFrame("stock",6,50,0,[619,474],Gold:10,Weapons:[1,2,3,4],Potions:[]);
delivery.Track(23,stockPacket,0);
var receipt=new JoinFrame("applied",6,50,0);
Check(JoinFrame.Parse(receipt.Encode(),true)==receipt && JoinFrame.Parse(receipt.Encode(),false)==null,"ack direction");
Check(!delivery.Confirm(24,receipt) && !delivery.Confirm(23,receipt with {Ticket=49}),"reject wrong receipt");
Check(!delivery.Due(500).Any() && delivery.Due(1800).Single().Frame==stockPacket,"retry missing host inventory");
Check(delivery.Confirm(23,receipt) && !delivery.Due(5000).Any(),"receipt halts retry");
delivery.Track(23,stockPacket,5000);
delivery.Clear();
delivery.Track(23,stockPacket with {Ticket=51},6000);
Check(!delivery.Confirm(23,receipt) && delivery.Due(8000).Single().Frame.Ticket==51,"same peer reconnect");
var lootRun=new RunHistory();
lootRun.Record(3,[5,6],[7],[]);
lootRun.Participate(3,first);
lootRun.Request(first,RewardMode.Choose);
lootRun.SetPostBattle(true);
Check(lootRun.Page(first)==null,"no second grant for current native chest");
var logs=Directory.CreateTempSubdirectory("rabbit-logs-");
try {
    File.WriteAllText(Path.Combine(logs.FullName,"Join.previous.log"),"pre-crash");
    File.WriteAllText(Path.Combine(logs.FullName,"Join.log"),"crash");
    var sameTime=DateTime.UtcNow;
    foreach(var path in Directory.GetFiles(logs.FullName)) File.SetLastWriteTimeUtc(path,sameTime);
    for(int i=0;i<5;i++) {
        using var writer=JoinArchive.Start(logs.FullName);
        writer.WriteLine($"session-{i}");
        Check(File.ReadAllText(Path.Combine(logs.FullName,"Join.log")).Trim()==$"session-{i}","live log flushed");
    }
    var records=Directory.GetFiles(logs.FullName).Select(x=>File.ReadAllText(x).Trim()).ToHashSet();
    Check(records.Count==7 && records.Contains("crash") && records.Contains("pre-crash"),"preserve all sessions across restarts");
} finally { logs.Delete(true); }
Console.WriteLine("Passed reconnect, room entry, inventory delivery, chest participation and log archive checks.");
heartbeat[4]=17;
Check(!CoopHeartbeat.TryDecode(heartbeat,15,out _),"reject 0.6.2 peer");
var returned=battle with {Battle=true,Owners=[-1,2,-1,-1],Recipient=2,Palette=3,Scene=5,Party=2};
Check(JoinFrame.Parse(returned.Encode(),false) is {Owners:[-1,2,-1,-1],Recipient:2,Palette:3},"reclaimed party roundtrip");
Check(JoinFrame.Parse(returned.Encode(),true)==null,"only host assigns ownership");
Check(JoinFrame.Parse((returned with {Owners=[0,2,999,-1]}).Encode(),false)==null,"invalid binding");
Check(JoinRules.CanReclaim(27,27,true,2,2) && !JoinRules.CanReclaim(27,28,true,2,2) &&
    !JoinRules.CanReclaim(27,27,false,2,2) && !JoinRules.CanReclaim(27,27,true,2,3),"protect reused slots");
Check(JoinRules.EnterRoom(chest with {Loot=true,Finished=true},1) &&
    JoinRules.EnterRoom(chest with {Store=true},1) && !JoinRules.EnterRoom(chest with {Store=true,Late=false},1),"late room selection");
var interrupted=new RunHistory();
interrupted.Record(5,[594,610,620],[645,646],[]);
interrupted.Award(5,594);
interrupted.Participate(5,first);
interrupted.SetPostBattle(true);
interrupted.Request(second,RewardMode.Choose);
Check(interrupted.Page(second) is {Items:[610,620],CanReroll:true},"disconnect before chest award");
var nativePage=new JoinFrame("page",5,123,1,[610,620],CanReroll:true);
Check(JoinRules.CanChoose(nativePage,1,2) && !JoinRules.CanChoose(nativePage,0,1) &&
    !JoinRules.CanChoose(nativePage,1,3) && !JoinRules.CanChoose(nativePage with {CanReroll=false},1,2),"native viewer and reroll eligibility");
Check(interrupted.Reroll(second,5),"reroll interrupted chest");
interrupted.Cancel(second);
interrupted.Request(second,RewardMode.Choose);
Check(interrupted.Page(second) is {Items:[645,646],CanReroll:false},"disconnect on alternate offers");
Check(interrupted.Pick(second,5,true,645,Grant) && interrupted.Finish(second),"award missed item");
interrupted.Request(first,RewardMode.Choose);
Check(interrupted.Page(first)==null,"native recipient cannot double dip");
Console.WriteLine("Passed return ownership, completed rooms and interrupted chest tests.");
var purchased=new PlayerSnapshot([[],[1,2,3,4],[91],[100,101]],10,4,1,2,7,9,[[],[0,1,0,2],[0],[0,1]]);
var purchaseHistory=new RunHistory();
purchaseHistory.Save(first,purchased);
purchaseHistory.Request(first,RewardMode.Choose);
purchaseHistory.SetPostBattle(true);
Check(purchaseHistory.Restore(first) is {Gold:10,Level:7,Hp:9,Ranks:[[],[0,1,0,2],[0],[0,1]]},"purchase restore");
var bought=new JoinFrame("stock",8,55,1,purchased.Rows[2],Weapons:purchased.Rows[1],Potions:purchased.Rows[3],Gold:10,Character:4,Level:7,Hp:9,Ranks:purchased.Ranks);
Check(JoinFrame.Parse(bought.Encode(),false) is {Level:7,Hp:9,Potions:[100,101],Ranks:[[],[0,1,0,2],[0],[0,1]]},"store state on all peers");
Check(JoinFrame.Parse((bought with {Ranks=[[],[],[],[]]}).Encode(),false)==null,"mismatched ranks");
Check(JoinFrame.Parse((bought with {Trinket=19,TrinketTriggers=2}).Encode(),false) is {Trinket:19,TrinketTriggers:2},"trinket state in stock");
Check(JoinFrame.Parse((bought with {TrinketTriggers=-1}).Encode(),false)==null,"invalid trinket count");
Console.WriteLine("Passed purchase snapshot and network checks.");

var route=new SavedRoute(5,0,1,1,123,1,2,[new(0,"",0,0),new(2,"boss",345,0)],["hall"],[123]);
Check((route with {Loop=2,InitialLevel=1}).Valid() && !(route with {Loop=-1}).Valid(),"loop checkpoint validation");
var savedRun=new RunHistory();
savedRun.Save(first,purchased);
savedRun.Record(4,[601,602],[603,604],[first]);
savedRun.Award(4,602);
var checkpoint=new RunCheckpoint(1,route,[new(new(0,0),purchased,0),new(first,purchased,2)],
    savedRun.Export(new(){{first,2}}),["treasure"],["encounter"],"sequence",[new(first,6,424,15,2,0,true)]);
var folder=Directory.CreateTempSubdirectory();
try {
    var file=Path.Combine(folder.FullName,"Continue.json");
    checkpoint.Save(file);
    var guestShelf=new SavedShelf(first,[679,680,-1,687,692,709,424,711,704],
        Enumerable.Range(0,63).Select(i=>i==2?(double?)null:i).ToArray(),1UL<<42);
    var localShelf=guestShelf with {Id=new(0,0),Items=[679,680,693,687,692,705,710,711,704]};
    var shopSave=checkpoint with {Shelves=[localShelf,guestShelf]};
    shopSave.Save(file);
    var archived=Directory.GetFiles(Path.Combine(folder.FullName,"Continue-history"),"*.json");
    Check(archived.Length>0 && RunCheckpoint.Load(archived[0])?.Route.Total==checkpoint.Route.Total,
        "checkpoint history retains overwritten save");
    var shopBack=RunCheckpoint.Load(file)!;
    var returnedShelf=shopBack.Shelves!.Single(x=>x.Id==first);
    Check(returnedShelf.Items.SequenceEqual(guestShelf.Items) && returnedShelf.Fields.SequenceEqual(guestShelf.Fields)
        && returnedShelf.Flags==guestShelf.Flags && shopBack.Frozen.Single().Item==returnedShelf.Items[6],"guest frozen shelf and sold slots");
    Check(shopBack.Shelves!.Single(x=>x.Id.Steam==0).Items[5]==705,"host shelf isolated");
    var shelfMessage=new JoinFrame("shelf",22,42,0,Shelf:guestShelf with {Id=default});
    var shelfBytes=shelfMessage.Encode();
    Check(shelfBytes.Length<=900 && JoinFrame.Parse(shelfBytes,false)?.Shelf?.Items[5]==709 &&
        JoinFrame.Parse(shelfBytes,true)==null,"compact host-only shop message");
    Check(JoinFrame.Parse((shelfMessage with {Shelf=guestShelf with {Fields=[1]}}).Encode(),false)==null,"incomplete shelf");
    Check(!(shopSave with {Shelves=[guestShelf with {Items=[-2]}]}).Valid(),"reject bad shelf");
    Check(RunCheckpoint.Load(file)!.Shelves!.Length==2,"shop save preserved");
    Console.WriteLine($"Passed shop reconnect, personal freeze and stock checks ({shelfBytes.Length} bytes).");
    var safe=checkpoint with {Route=route with {ClearedState=4},Players=[new(new(0,0),purchased with {TrinketTriggers=3},0)]};
    safe.Save(file);
    RunCheckpoint.MarkDefeated(file);
    Check(RunCheckpoint.ContinueFrom(file)==null,"no continue on defeat");
    Check(RunCheckpoint.ContinueFrom(file,true)?.Players[0].Stock.TrinketTriggers==3,"testing recovery with damaged cosmetic");
    safe.Save(file);
    Check(RunCheckpoint.ContinueFrom(file)!=null,"new checkpoint clears defeat");
    checkpoint.Save(file);
    var loaded=RunCheckpoint.Load(file)!;
    Check(loaded.Players[1].Stock.Level==7 && loaded.Frozen.Single().Id==first &&
        loaded.Route.Rooms[1].Encounter=="boss" && loaded.History.Guests.Single().Palette==2,"checkpoint round trip");
    var continued=RunHistory.Import(loaded.History);
    continued.SetPostBattle(true);
    continued.Request(second,RewardMode.Choose);
    Check(continued.Page(second) is {Items:[601],CanReroll:true} && continued.Reroll(second,4) &&
        continued.Page(second) is {Items:[603,604]},"continued unclaimed rewards");
    (checkpoint with {Route=route with {Total=6}}).Save(file);
    Check(RunCheckpoint.Load(file)?.Route.Total==6,"latest scene");
    File.WriteAllText(file,"{");
    Check(RunCheckpoint.Load(file)?.Route.Total==5,"backup recovery");
} finally {folder.Delete(true);}
var stageFrame=new JoinFrame("resume",5,Recipient:1,Route:route with {ClearedState=4});
Check(JoinFrame.Parse(stageFrame.Encode(),false)?.Route?.Position==1 &&
    JoinFrame.Parse(stageFrame.Encode(),true)==null &&
    JoinFrame.Parse((stageFrame with {Route=route with {Position=2}}).Encode(),false)==null,"host-only resume route");
Console.WriteLine("Passed scene checkpoint, co-op history, backup and host-only resume tests.");
Check(RosterRules.NeedsRepair(2,3,12,12,0,700) && RosterRules.NeedsRepair(2,3,13,13,0,1000),"missing third player in chest and combat");
Check(!RosterRules.NeedsRepair(2,3,12,13,0,900) && !RosterRules.NeedsRepair(2,3,12,12,2,900),"wait through transitions and removals");
Check(JoinFrame.Parse(new JoinFrame("missing",12,Player:2,Party:3).Encode(),true) is {Player:2} &&
    JoinFrame.Parse(new JoinFrame("missing",12,Player:3,Party:3).Encode(),true)==null,"request only missing native slots");
Check(RosterRules.Extras([8,-1,9,8,8,4],[8,8,3]).SequenceEqual([5,4,2]),"remove inherited items in reverse slot order while preserving duplicate counts");
var ownerFrame=JoinFrame.Parse((bought with {Owners=[0,3,2]}).Encode(),false);
Check(RosterRules.Matches(ownerFrame?.Owners,[0,3,2],1) && !RosterRules.Matches(ownerFrame?.Owners,[0,2,3],1)
    && !RosterRules.Matches(ownerFrame?.Owners,[0,3],1) && !RosterRules.Matches(null,[0,3],1),"reject stale owners even with identical classes");
Check(JoinFrame.Parse((bought with {Owners=[0,256]}).Encode(),false)==null,"reject invalid owner");
var staged=(bought with {Kind="resumeStock",Recipient=2}).Encode();
Check(JoinFrame.Parse(staged,false)?.Level==7 && JoinFrame.Parse(staged,true)==null,"staged inventory authority");
var shopLayout=route with {Total=8,Hall=1,Position=0,Node=1,Halls=["first","second"],Seeds=[1,2],
    Rooms=[new(6,"",558118593.7401057,8),new(1,"enc",55,0)]};
if (args.Length==1 && args[0]!="--checkpoint") shopLayout=System.Text.Json.JsonSerializer.Deserialize<SavedRoute>(File.ReadAllText(args[0]))!;
var shopEntry=new JoinFrame("phase",shopLayout.Total,Ticket:555,Hall:shopLayout.Hall,Position:shopLayout.Position,
    Node:shopLayout.Node,Party:1,Late:true,Store:true,Free:false,Ready:true,Recipient:1,Route:shopLayout);
var shopWire=shopEntry.Encode();
Check(JoinFrame.Parse(shopWire,false) is {} decodedShop && JoinRules.MatchesStore(decodedShop) &&
    JoinRules.EnterRoom(decodedShop,1) && JoinRules.CanEnterStore(decodedShop,1),"enter host shop while host browsing");
Check(!JoinRules.CanEnterStore(shopEntry with {Removing=1},1) && !JoinRules.CanEnterStore(shopEntry with {Ready=false},1)
    && !JoinRules.CanEnterStore(shopEntry,0),"wait for room and native roster");
Check(JoinFrame.Parse((shopEntry with {Position=1}).Encode(),false)==null &&
    JoinFrame.Parse((shopEntry with {Late=false}).Encode(),false)==null &&
    JoinFrame.Parse(shopWire,true)==null,"reject mismatched or client-supplied shop layout");
var ackShop=new JoinFrame("shopReady",8,555);
Check(JoinFrame.Parse(ackShop.Encode(),true)!=null && JoinFrame.Parse(ackShop.Encode(),false)==null &&
    JoinFrame.Parse((ackShop with {Ticket=0}).Encode(),true)==null,"shop stock request direction and ticket");
Console.WriteLine($"Passed live shop room sync and stock request checks ({shopWire.Length} bytes).");

Check(!route.Restorable() && (route with {ClearedState=4}).Restorable() && shopLayout.Restorable(),"never start a live fight on continue");
var lootLayout=route with {Rooms=[new(0,"",0,0),new(5,"",0,0)]};
Check(!lootLayout.Restorable() && (lootLayout with {ClearedState=3}).Restorable(),"only settled chests");
var meter=new SupportRound();
meter.Apply(1,0,2,false,"hbs_warcry",0,5000);
meter.Hit(2,0,120,0,100);
Check(Math.Abs(meter.Score(0,0).Assist-20)<.001 && meter.Score(2,0).Damage==120,"warcry bonus excludes base");
meter.Apply(2,1,2,false,"warcry",0,5000);
meter.Hit(2,0,120,0,105);
Check(Math.Abs(meter.Score(0,0).Assist-30)<.001 && Math.Abs(meter.Score(1,0).Assist-10)<.001,"overlap split once");
meter.Apply(3,0,2,false,"hbs_haste",0,5000);
Check(!meter.Score(0,0).Haste && meter.Cast(2,106,0)==0 && meter.Cast(2,107,300)==0,"unused haste and floor");
Check(meter.Cast(2,108,800)==1 && meter.Cast(2,108,800)==0 && meter.Score(0,0).Gcd==.2,"one shortened lock per cast");
meter.Apply(4,2,2,false,"hbs_haste",0,5000);
Check(meter.Cast(2,109,800)==0 && meter.Cast(2,5000,800)==0,"self haste and expiry");
var windows=new SupportRound(3);
windows.Apply(31,0,2,false,"hbs_flash-chr",0,2200,500);
windows.Remove(31,700);
windows.Apply(32,1,0,true,"hbs_hex_super",0,1100,800);
windows.Hit(2,0,190,2,900,600);
windows.Hit(2,0,100,2,1200,400);
windows.Hit(2,0,100,2,1250,750);
Check(windows.Score(0,1).AssistText=="70" && windows.Score(1,1).AssistText=="20","consumed launch buff and impact vulnerability");
Check(SupportText.Lines(new(Gcd:.2))=="gcd reduction ~0.2s","haste alone is visible");
Check(SupportRound.LuckGain(1,.6,1.75)>.18 && SupportRound.LuckGain(1,1,1.75)==0 && SupportRound.LuckGain(1.6,.6,1.75)==0,"lucky expected crit excludes guaranteed and capped");
Check(meter.Score(0,0).AssistText=="30+" && meter.Score(2,0).AssistText=="0","GCD marker only, exclude self");
meter.Remove(1); meter.Remove(2);
meter.Apply(5,1,3,true,"hbs_bleed",5,4000);
meter.Hit(2,2,100,1,500);
meter.Hit(2,3,105,1,500);
meter.Hit(2,3,100,1,5100);
Check(meter.Score(1,0).AssistText=="15" && meter.Score(0,0).AssistText=="30+","targeted bleed, expiry and no speculative haste damage");
meter.Reduction(1,2,5200,200);
meter.Reduction(1,2,0,0);
meter.Reduction(1,1,5000,0);
meter.Reduction(1,2,200,1000);
Check(meter.Score(1,0).Reduced==5,"actual seconds saved");
meter.Protect(1,2,10000);
meter.Contact(2,1000,3000,true,false,false);
meter.Contact(2,3999,3000,true,false,false);
meter.Contact(2,4000,3000,true,false,false);
meter.TookHit(2,11000);
meter.Contact(2,6000,3000,true,false,false);
Check(meter.Score(1,0).Saves==2,"contact grace interval and native hit immunity");
meter.Apply(6,0,2,false,"vanish",0,15000);
meter.Contact(2,12000,3000,false,false,true);
meter.Apply(7,0,2,false,"stoneskin",0,17500);
meter.Contact(2,16000,3000,false,true,false);
Check(meter.Score(0,0).Saves==2,"evasion and shield attribution");
var combined=meter.Score(2,10)+new Contribution(Damage:55,Seconds:20);
Check(combined.Damage==600 && combined.Dps==20,"duration weighted run DPS");
var handPacket=new JoinFrame("chestHand",3,14,1,[426,12,426],Character:3,Owners:[0,1],Ranks:[[0,0,1]]);
Check(JoinFrame.Parse(handPacket.Encode(),false)!=null && JoinFrame.Parse(handPacket.Encode(),true)==null &&
    JoinFrame.Parse((handPacket with {Owners=[0]}).Encode(),false)==null &&
    JoinFrame.Parse((handPacket with {Ranks=[[0]]}).Encode(),false)==null,"chest ownership, ranks and host direction");
Check(RosterRules.MissingCopies([426,12,426],[12,426,9]).SequenceEqual(new[]{2}) &&
    RosterRules.MissingCopies([426,12,426],[12,426,9,426]).Length==0,"recover exactly one missing duplicate and ignore repeat delivery");
var sampleRow=new JoinFrame("supportRow",5,Player:2,Scores:meter.Rows[2]);
var sampleTotal=new JoinFrame("supportTotals",5,Scores:Enumerable.Repeat(meter.Score(1,10),8).ToArray());
Check(JoinFrame.Parse(sampleRow.Encode(),true)!=null && JoinFrame.Parse(sampleTotal.Encode(),false)!=null &&
    JoinFrame.Parse(sampleTotal.Encode(),true)==null && JoinFrame.Parse(sampleRow.Encode(),false)==null &&
    JoinFrame.Parse((sampleRow with {Player=1}).Encode(),true)==null,"score network ownership and direction");
var scoreFolder=Directory.CreateTempSubdirectory();
try {
    var file=Path.Combine(scoreFolder.FullName,"Continue.json");
    var cleared=checkpoint with {Route=route with {ClearedState=4},Scores=[new(first,meter.Score(0,10))]};
    cleared.Save(file);
    Check(RunCheckpoint.ContinueFrom(file)?.Scores?.Single().Total.AssistText=="30+","support stats checkpoint");
    (checkpoint with {Route=route with {Total=6}}).Save(file);
    Check(RunCheckpoint.ContinueFrom(file)?.Route.Total==5,"recover cleared checkpoint instead of live fight");
    (checkpoint with {Route=route with {Total=7}}).Save(file);
    Check(RunCheckpoint.ContinueFrom(file)?.Route.Total==5,"host archive recovery after consecutive live scenes");
    RunCheckpoint.MarkDefeated(file);
    Check(RunCheckpoint.ContinueFrom(file)==null && RunCheckpoint.ContinueFrom(file,true)?.Route.Total==5,"archived defeat only available for Ctrl+R");
    (checkpoint with {Route=route with {Total=7,Seed=345}}).Save(file);
    Check(RunCheckpoint.ContinueFrom(file)==null,"no unrelated backup");
} finally {scoreFolder.Delete(true);}
Console.WriteLine("Passed cleared checkpoints, assist sharing, GCD labels, cooldowns, saves, run totals and score transfer.");
var clearedFrame=new JoinFrame("phase",5,Hall:0,Position:1,Node:1,Party:2,Finished:true,Scene:4,Battle:true,
    Late:true,Route:route with {ClearedState=4});
Check(JoinFrame.Parse(clearedFrame.Encode(),false)!=null &&
    JoinFrame.Parse((clearedFrame with {Finished=false}).Encode(),false)==null,"late guest completed room validation");
if (args.Contains("--checkpoint")) {
    var existing=System.Text.Json.JsonSerializer.Deserialize<RunCheckpoint>(Console.In.ReadToEnd())!;
    Check(existing.Valid() && existing.Route.Restorable() && existing.Route.Rooms[existing.Route.Position].Type==6,
        "prior release shop save migration");
    var data=new JoinFrame("resume",existing.Route.Total,Route:existing.Route,Recipient:1);
    Check(JoinFrame.Parse(data.Encode(),false)!=null,"shop resume packet");
    Console.WriteLine($"Existing scene {existing.Route.Total} accepted as a shop. {existing.History.Guests.Length} guest records.");
}

var singlePlayer=new SupportRound(1);
singlePlayer.Reduction(0,1,50,0);
singlePlayer.Reduction(0,0,50,0);
Check(singlePlayer.Rows[1][0].Reduced==0 && SupportText.Lines(singlePlayer.Score(0,1))=="","solo has no cooldown credit even with a stale hotbar");
var duo=new SupportRound(2);
duo.Reduction(0,1,50,0);
Check(SupportText.Lines(duo.Score(0,10))=="cooldown reduction 0.05s","actual ally reduction retains hundredths");
Check(SupportText.Lines(new(Assist:200,Reduced:2.5,Saves:3,Seconds:10,Haste:true))==
    "assist dps 20+\ncooldown reduction 2.5s\nhits blocked 3","native lines and rate");
Check(SupportText.Lines(new(Assist:1,Reduced:.001,Seconds:10,Haste:true))=="","no rounded zero or marker-only lines");
Check(SupportText.Lines(new(Saves:1),new(Damage:400,Assist:80,Seconds:20))==
    "hits blocked 1\ntotal damage 400\naverage dps 20\nrun assist dps 4","end report values only");
Console.WriteLine("Passed native report formatting, assist DPS and solo credit checks.");
Check(SupportText.Overhead("damage dealt: 5000\ndps: 250",new(Damage:5000,Seconds:20))=="dps: 250","round DPS only in solo");
Check(SupportText.Overhead("ダメージ: 5000\r\nDPS: 250\r\n",new(Damage:5000,Assist:400,Seconds:20,Saves:1),"ダメージ: ")==
    "DPS: 250\nassist dps 20\nhits blocked 1","keep localized DPS and nonzero support only");
Check(SupportText.Overhead("dps: 300",new(Damage:9000,Seconds:30))=="dps: 300","single line fallback");
Console.WriteLine("Passed overhead and end-screen stat separation checks.");
double lifetime=9000;
for (int age=0;age<=600000;age+=100) {
    lifetime=SupportText.ReportLifetime(age,lifetime,false);
    Check(lifetime-age>=4500,"hold report beyond normal fade for ten minutes");
}
Check(SupportText.ReportLifetime(600000,lifetime,true)==1 &&
    SupportText.ReportLifetime(600016,1,false)==1,"expire without reactivating at next battle");
Console.WriteLine("Passed overhead report lifetime and battle reset checks.");

Check(SupportText.Overhead("dps: 256.75\ndamage dealt: 12500",new(Damage:12500,Seconds:50))=="dps: 256.75","native average preserved even when first or differently rounded");
Check(SupportText.Overhead("dps: 250\ndamage dealt: 5000",new(Damage:5000,Seconds:20,Assist:200))=="dps: 250\nassist dps 10","round average before support");
Check(SupportText.Overhead("dps: 333\nother line",new())=="dps: 333\nother line","unknown native text kept intact");
Console.WriteLine("Passed round average DPS retention and localized total filtering.");

{
    Attack[] basis=[new("mv_test_0",100,1000),new("mv_test_1",0,0),
        new("mv_test_2",0,0),new("mv_test_3",0,0)];
    double Dps(params Attack[] extras)=>Math.Round(KitDps.Estimate([..basis,..extras]).Dps/1.225,6);
    var pulse=new Attack("it_pulse",200,0,2000,Description:"Every [CD], deal [STR] damage.");
    var flame=new Attack("it_flame_bow",180,0,10000,Duration:3000,Description:"Every [CD], deals [STR] damage and applies [BURN-3].");
    Check(Dps(flame)==136 && Math.Round(KitDps.Estimate([..basis,flame]).Dps-122.5,2)==44.1,"Flame Bow burn plus expected crits");
    Check(KitDps.Estimate([..basis,flame with {Duration=6000}],scenario:new(1,true,5)).Dps==KitDps.Estimate([..basis,flame with {Duration=0}],scenario:new(1,true,5)).Dps,"no burn after fight");
    Check(Dps(new("it_blood_vial",0,0,Duration:99000,Status:20,Description:"[SAP]"),pulse)>220,"Sap timed bonus on attacks and loot");
    Check(Dps(flame,new("it_timemage_cap",0,0,A:10000,B:5000))==172,"Timemage modifies cooldown at inclusive cutoff");
    Check(Dps(pulse,new("it_pyrite_earrings",0,0,A:.05,B:.1))==230,"Pyrite damage and loot count");
    Check(Dps(new Attack("it_golden_katana",100,0,Hits:5,Luck:.05,Description:"[LUCK] chance"))>100,"Golden Katana primary");
    Check(Math.Abs(KitDps.Estimate([..basis,new Attack("it_ivy_staff",0,0,Duration:5000,Status:40)]).Dps-162.5)<.001,"poison refresh without stacking");
    Check(Dps(new Attack("it_staticshock_earrings",200,0,A:10))==120,"damage count");
    Check(Dps()==100 && Dps(pulse)==200 && Dps(pulse,pulse)==300,"independent damage and duplicates");
    Check(KitDps.Estimate(KitDps.Equip(basis,new("mv_test_0_opal",150,1000),false)).Dps==183.75 && Dps()==100,"gem replaces only one slot");
    Check(KitDps.Equip(basis,pulse,true).Length==4,"equipped item not added again");
    Check(Dps(new Attack("it_test",0,0,Stats:[0,0,.25,0,0,0,0,0]))==125,"slot stat");
    Check(Dps(new Attack("it_proc",50,0,Description:"Whenever you use your Primary, deal [STR] damage."))==150,"ability proc");
    Check(Dps(new Attack("it_test",0,0,10000,Duration:5000,Description:"Every [CD], gain [WARCRY]."))==110,"self buff uptime");
    Check(KitDps.Delta(pulse,0)=="+0 dps" && KitDps.Delta(pulse,-19.6)=="-20 dps" &&
        KitDps.Delta(new("it_speed",0,0,Description:"Increases movement speed."),0)=="","compact signed item labels");
    Check(Math.Abs(KitDps.Estimate(basis).Dps-122.5)<.01,"expected 30% crit at 1.75x");
    var boosted=new double[25]; boosted[24]=1;
    Check(Math.Abs(KitDps.Estimate([..basis,new("it_pointed_ring",0,0,Stats:boosted)]).Dps-152.5)<.01,"bonus critical damage");
    Check(Math.Abs(KitDps.Estimate([..basis,pulse,new("it_greatsword_pendant",0,0)]).Dps-297.5)<.01,"forced loot critical");
    Check(Math.Abs(KitDps.Estimate([..basis,pulse with {Description="Every [CD], this loot cannot hit for critical damage."}]).Dps-222.5)<.01,"noncritical damage");
    basis[2]=new("mv_test_2",200,0,10000);
    Check(Dps()==120 && Dps(new Attack("it_reset",0,0,5000,Description:"Every [CD], reset your Special."))==140,"reset independent attack");
    Check(Dps(new Attack("it_obsidian_rod",0,0,A:10,B:1000))==110,"cooldown scaling");
    basis[0]=new("mv_shadow_0",100,1000,Description:"Activates [SHACKLES].");
    basis[1]=new("mv_shadow_1",50,1000,Description:"Activates [SHACKLES].");
    basis[2]=new("mv_shadow_2",75,1000,Description:"Activates [SHACKLES].");
    Check(Dps()==Dps() && Dps() is >50 and <100,"repeatable random lockout");
    Attack[] grenadier=[new("mv_gunner_0",100,1000,A:2),new("mv_gunner_1",0,1500),new("mv_gunner_2",0,0),new("mv_gunner_3",0,0,12000,Description:"Resets your GCD when used.")];
    var delayed=KitDps.Estimate(grenadier).Dps;
    grenadier[3]=new("mv_gunner_3",0,0,12000);
    Check(delayed>KitDps.Estimate(grenadier).Dps+5,"save Defensive for reload GCD");
    Attack[] skip=[new("mv_test_0",100,1000),new("mv_test_1",25,1500,2000),new("mv_test_2",0,0),new("mv_test_3",0,0)];
    Check(Math.Round(KitDps.Estimate(skip).Dps,2)==122.5,"skip inefficient spender");
    if(Environment.GetEnvironmentVariable("RABBIT_DATA") is string dataDirectory) {
        var map=KitDps.ReadTemplates(dataDirectory);
        ClassChecks.Run(map);
        Check(map.Count>600 && map.ContainsKey("mv_shadow_1") && map.ContainsKey("it_obsidian_rod"),"native template loading");
        foreach(var pair in map) {
            var candidate=new Attack(pair.Key,100,0,5000,A:2,B:3,Description:pair.Value);
            Check(double.IsFinite(KitDps.Estimate(KitDps.Equip(basis,candidate,false),adaptive:false).Dps),pair.Key);
        }
        Console.WriteLine($"Parsed and smoke-tested {map.Count} installed templates with synthetic stats.");
    }
    Console.WriteLine("Passed kit damage checks.");
}
