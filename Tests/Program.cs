using Voidwright;
using Voidwright.Economy;
using System.Text.Json;

int passed=0;
void Test(string name,Action run)
{
    run();
    Console.WriteLine("PASS "+name);
    passed++;
}
void Assert(bool ok, string msg = "Failed assertion"){if(!ok) throw new Exception(msg);}
void Reject<T>(Action run) where T:Exception
{
    try{run();}catch(T){return;}
    throw new Exception("Expected "+typeof(T).Name);
}
string TempFile()=>Path.Combine(Path.GetTempPath(),$"voidwright-test-{Guid.NewGuid():N}.json");

var s=new Settings(Systems:100);
var a=Generator.Create(s);
Test("v1 known coordinates",()=>Assert(a.Systems[0].X==-786.963809 && a.Systems[0].Y==-349.646739));
Test("JSON round trip",()=>Checks.Validate(JsonSerializer.Deserialize<Map>(JsonSerializer.Serialize(a))!));
Test("identical replay",()=>Assert(JsonSerializer.Serialize(a)==JsonSerializer.Serialize(Generator.Create(s))));
Test("seed changes layout",()=>Assert(a.Systems[0].X!=Generator.Create(s with{Seed=43}).Systems[0].X));

// Stream independence checks
Test("stars, names and body geometry independent of shape",()=>{
    var ell=Generator.Create(s with{Shape="ellipse"});
    Assert(a.Systems.Select(x=>(x.Name,x.Planets,x.Stars.Length,x.Stars[0])).SequenceEqual(
        ell.Systems.Select(x=>(x.Name,x.Planets,x.Stars.Length,x.Stars[0]))));
    for(int i=0;i<a.Systems.Length;i++)
    {
        var b1=a.Systems[i].Bodies!;
        var b2=ell.Systems[i].Bodies!;
        Assert(b1.Length==b2.Length);
        for(int k=0;k<b1.Length;k++)
            Assert(b1[k].Kind==b2[k].Kind && b1[k].OrbitAu==b2[k].OrbitAu && b1[k].Habitability==b2[k].Habitability);
    }
});

Test("routing mode independent of systems and resources",()=>{
    var del=Generator.Create(s with{Routing="delaunay"});
    var hyb=Generator.Create(s with{Routing="hybrid"});
    var fre=Generator.Create(s with{Routing="free",AllowDisconnected=true});
    string baseSys=JsonSerializer.Serialize(a.Systems);
    Assert(baseSys==JsonSerializer.Serialize(del.Systems));
    Assert(baseSys==JsonSerializer.Serialize(hyb.Systems));
    Assert(baseSys==JsonSerializer.Serialize(fre.Systems));
});

Test("resource abundance tuning leaves coordinates, stars and lanes unchanged",()=>{
    var poor=Generator.Create(s with{ResourceAbundance=0.4});
    var rich=Generator.Create(s with{ResourceAbundance=2.5});
    Assert(poor.Systems.Select(x=>(x.Id,x.X,x.Y,x.Name,x.Stars[0])).SequenceEqual(
        rich.Systems.Select(x=>(x.Id,x.X,x.Y,x.Name,x.Stars[0]))));
    Assert(poor.Lanes.SequenceEqual(rich.Lanes));
    double poorAvg=poor.Systems.Average(x=>x.Resources!.Metals+x.Resources!.Hydrogen+x.Resources!.RareMinerals);
    double richAvg=rich.Systems.Average(x=>x.Resources!.Metals+x.Resources!.Hydrogen+x.Resources!.RareMinerals);
    Assert(richAvg>poorAvg*1.5, $"Expected richAvg ({richAvg}) > 1.5 * poorAvg ({poorAvg})");
});

// Core validation rejections
Test("reject disconnected map",()=>Reject<InvalidDataException>(()=>Checks.Validate(a with{Lanes=[]})));
Test("reject duplicate lane",()=>Reject<InvalidDataException>(()=>Checks.Validate(a with{Lanes=[..a.Lanes,a.Lanes[0]]})));
Test("reject invalid endpoint",()=>Reject<InvalidDataException>(()=>Checks.Validate(a with{Lanes=[new(0,100)]})));
Test("reject invalid lane kind",()=>Reject<InvalidDataException>(()=>Checks.Validate(a with{Lanes=[a.Lanes[0] with{Kind="warp"},..a.Lanes.Skip(1)]})));
Test("reject lane exceeding MaxLaneLength",()=>Reject<InvalidDataException>(()=>Checks.Validate(a with{Settings=s with{MaxLaneLength=5}})));
Test("reject overlapping stars",()=>{
    var stars=a.Systems.ToArray();
    stars[1]=stars[0] with{Id=1};
    Reject<InvalidDataException>(()=>Checks.Validate(a with{Systems=stars}));
});
Test("reject non-increasing orbital bands",()=>{
    var sysWithBodies=a.Systems.First(x=>x.Bodies is {Length:>=2});
    var badBodies=sysWithBodies.Bodies!.ToArray();
    badBodies[1]=badBodies[1] with{OrbitAu=badBodies[0].OrbitAu};
    var copy=a.Systems.ToArray();
    copy[sysWithBodies.Id]=sysWithBodies with{Bodies=badBodies};
    Reject<InvalidDataException>(()=>Checks.Validate(a with{Systems=copy}));
});

// v1 migration against Reports/example.json
string examplePath=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","..","..","Reports","example.json"));
Test("v1 migrate Reports/example.json preserves coordinates and lanes verbatim",()=>{
    var migrated=Snapshots.Load(examplePath);
    Assert(migrated.Version==Map.CurrentVersion);
    Assert(migrated.Systems.Length==100 && migrated.Lanes.Length==137);
    Assert(migrated.Systems.Select(x=>(x.Id,x.X,x.Y)).SequenceEqual(a.Systems.Select(x=>(x.Id,x.X,x.Y))));
    Assert(migrated.Lanes.Select(l=>(l.A,l.B)).SequenceEqual(a.Lanes.Select(l=>(l.A,l.B))));
});

// v2 migration round trip
Test("v2 snapshot migrates cleanly to v3",()=>{
    string v2Json = """
    {
      "Version": 2,
      "Settings": { "Seed": 42, "Systems": 2, "Shape": "spiral", "Spacing": 12, "Arms": 4 },
      "Systems": [
        { "Id": 0, "X": 10, "Y": 20, "Stars": [{ "Type": "G" }], "Planets": 3, "Ore": 55 },
        { "Id": 1, "X": 50, "Y": 60, "Stars": [{ "Type": "K" }], "Planets": 2, "Ore": 40 }
      ],
      "Lanes": [{ "A": 0, "B": 1 }],
      "Clusters": [],
      "Voids": []
    }
    """;
    string path=TempFile();
    try
    {
        File.WriteAllText(path,v2Json);
        var loaded=Snapshots.Load(path);
        Assert(loaded.Version==Map.CurrentVersion);
        Assert(loaded.Systems.Length==2 && loaded.Lanes.Length==1 && loaded.Lanes[0].Kind=="lane");
    }
    finally { if(File.Exists(path)) File.Delete(path); }
});

// Exact v3 save/load round trip
Test("v3 snapshot save and load round trip",()=>{
    var rich=Generator.Create(Presets.Create("frontier",77));
    string path=TempFile();
    try
    {
        Snapshots.Save(rich,path);
        var loaded=Snapshots.Load(path);
        Assert(JsonSerializer.Serialize(loaded)==JsonSerializer.Serialize(rich));
    }
    finally { if(File.Exists(path)) File.Delete(path); }
});

// Bad versions and incomplete/malformed files
foreach (var (label, content) in new[]
{
    ("bad version 99", "{\"Version\":99}"),
    ("missing version", "{\"Settings\":{}}"),
    ("string version", "{\"Version\":\"3\"}"),
    ("incomplete v3", "{\"Version\":3}"),
    ("missing v1 stars", "{\"Version\":1,\"Settings\":{\"Seed\":42,\"Systems\":1}}")
})
{
    Test("reject snapshot: "+label,()=>{
        string path=TempFile();
        try
        {
            File.WriteAllText(path,content);
            Reject<InvalidDataException>(()=>Snapshots.Load(path));
        }
        finally { if(File.Exists(path)) File.Delete(path); }
    });
}
Test("reject malformed JSON snapshot",()=>{
    string path=TempFile();
    try
    {
        File.WriteAllText(path,"{not valid json");
        Reject<JsonException>(()=>Snapshots.Load(path));
    }
    finally { if(File.Exists(path)) File.Delete(path); }
});

// All presets + repeatability + unknown preset
foreach (string preset in Presets.Names)
{
    Test($"preset {preset} valid and repeatable",()=>{
        var cfg=Presets.Create(preset,42);
        var m1=Generator.Create(cfg);
        var m2=Generator.Create(cfg);
        Checks.Validate(m1);
        Assert(JsonSerializer.Serialize(m1)==JsonSerializer.Serialize(m2));
    });
}
Test("reject unknown preset",()=>Reject<ArgumentException>(()=>Presets.Create("nebula",42)));

// Same cluster anchors across shapes
Test("same cluster anchors across shapes",()=>{
    var baseMap=Generator.Create(new Settings(Seed:42,Systems:100,Shape:"spiral",Clusters:4,ClusterRadius:120));
    foreach (string shape in new[]{"ellipse","barred","ring","irregular"})
    {
        var other=Generator.Create(new Settings(Seed:42,Systems:100,Shape:shape,Clusters:4,ClusterRadius:120));
        Checks.Validate(other);
        Assert(baseMap.Clusters.SequenceEqual(other.Clusters));
    }
});

// Cluster quota and void exclusion
Test("cluster quota and void exclusion",()=>{
    var cfg=new Settings(Seed:123,Systems:200,Shape:"spiral",Clusters:4,ClusterFraction:0.35,ClusterRadius:140,Voids:3,VoidRadius:120);
    var m=Generator.Create(cfg);
    Checks.Validate(m);
    int clustered=m.Systems.Count(x=>x.ClusterId.HasValue);
    Assert(clustered==(int)Math.Round(cfg.Systems*cfg.ClusterFraction));
    Assert(m.Voids.Length==3);
});

// 0.3 Routing modes & MaxLaneLength / AllowDisconnected checks
foreach (string mode in Settings.RoutingModes)
{
    Test($"routing {mode} valid and repeatable",()=>{
        var cfg=new Settings(Seed:99,Systems:120,Shape:"spiral",Clusters:3,ClusterRadius:130,
            Routing:mode,AllowDisconnected:mode=="free");
        var m1=Generator.Create(cfg);
        var m2=Generator.Create(cfg);
        Checks.Validate(m1);
        Assert(JsonSerializer.Serialize(m1)==JsonSerializer.Serialize(m2));
    });
}

Test("delaunay ExtraLinks=0 forms pure spanning tree",()=>{
    var m=Generator.Create(new Settings(Seed:42,Systems:100,Routing:"delaunay",ExtraLinks:0));
    Checks.Validate(m);
    var t=Topology.Analyze(m);
    Assert(m.Lanes.Length==99 && t.Summary.Bridges==99 && t.Summary.IsConnected);
});

Test("delaunay ExtraLinks=0.5 adds loops and lowers bridges",()=>{
    var tree=Generator.Create(new Settings(Seed:42,Systems:100,Routing:"delaunay",ExtraLinks:0));
    var loopy=Generator.Create(new Settings(Seed:42,Systems:100,Routing:"delaunay",ExtraLinks:0.5));
    Checks.Validate(loopy);
    var tTree=Topology.Analyze(tree);
    var tLoopy=Topology.Analyze(loopy);
    Assert(loopy.Lanes.Length>tree.Lanes.Length);
    Assert(tLoopy.Summary.Bridges<tTree.Summary.Bridges);
});

Test("hybrid emits both gate and local lanes",()=>{
    var m=Generator.Create(Presets.Create("frontier",42));
    Checks.Validate(m);
    Assert(m.Lanes.Any(l=>l.Kind=="gate"));
    Assert(m.Lanes.Any(l=>l.Kind=="local"));
});

Test("free emits jump lanes within MaxLaneLength",()=>{
    var m=Generator.Create(new Settings(Seed:42,Systems:120,Routing:"free",MaxLaneLength:160,AllowDisconnected:true));
    Checks.Validate(m);
    Assert(m.Lanes.Length>0 && m.Lanes.All(l=>l.Kind=="jump"));
    var t=Topology.Analyze(m);
    Assert(t.Summary.MaxLaneLength<=160.01);
});

foreach (string mode in Settings.RoutingModes)
{
    Test($"tight MaxLaneLength rejected when AllowDisconnected=false ({mode})",()=>
        Reject<ArgumentException>(()=>Generator.Create(new Settings(Seed:42,Systems:80,Routing:mode,MaxLaneLength:40,AllowDisconnected:false))));
    Test($"tight MaxLaneLength allowed when AllowDisconnected=true ({mode})",()=>{
        var m=Generator.Create(new Settings(Seed:42,Systems:80,Routing:mode,MaxLaneLength:80,AllowDisconnected:true));
        Checks.Validate(m);
        var t=Topology.Analyze(m);
        Assert(!t.Summary.IsConnected && t.Summary.Components>1 && t.Summary.ViableStartSystems<80);
    });
}

// Exact Tarjan bridge/chokepoint/dead-end/centrality oracle on synthetic barbell graph
Test("topology exact barbell graph oracle",()=>{
    var cfg=new Settings(Seed:1,Systems:7,Spacing:10,AllowDisconnected:false);
    StarSystem Sys(int id,double x,double y)=>new(id,x,y,[new Star("G")],1,50,null,$"S{id}");
    var systems=new[]{
        Sys(0,0,0), Sys(1,0,30), Sys(2,30,15),
        Sys(3,80,15), Sys(4,110,0), Sys(5,110,30), Sys(6,140,30)
    };
    var lanes=new Lane[]{
        new(0,1), new(0,2), new(1,2),
        new(2,3),
        new(3,4), new(3,5), new(4,5),
        new(5,6)
    };
    var synth=new Map(Map.CurrentVersion,cfg,systems,lanes,[],[]);
    Checks.Validate(synth);
    var rep=Topology.Analyze(synth);
    Assert(rep.Summary.IsConnected && rep.Summary.Components==1);
    Assert(rep.Summary.Bridges==2, $"Bridges={rep.Summary.Bridges}");
    Assert(rep.BridgeLaneIndices.SequenceEqual([3,7]));
    Assert(rep.ChokepointSystemIds.SequenceEqual([2,3,5]));
    Assert(rep.DeadEndSystemIds.SequenceEqual([6]));
    Assert(rep.Summary.IsolatedSystems==0 && rep.Summary.ViableStartSystems==7);
    Assert(rep.Summary.TopHubs[0].SystemId is 2 or 3);
});

Test("topology exact disconnected graph oracle",()=>{
    var cfg=new Settings(Seed:1,Systems:6,Spacing:10,AllowDisconnected:true);
    StarSystem Sys(int id,double x,double y)=>new(id,x,y,[new Star("G")],1,50,null,$"S{id}");
    var systems=new[]{ Sys(0,0,0), Sys(1,30,0), Sys(2,60,0), Sys(3,200,0), Sys(4,230,0), Sys(5,400,0) };
    var lanes=new Lane[]{ new(0,1), new(1,2), new(3,4) };
    var synth=new Map(Map.CurrentVersion,cfg,systems,lanes,[],[]);
    Checks.Validate(synth);
    var rep=Topology.Analyze(synth);
    Assert(!rep.Summary.IsConnected && rep.Summary.Components==3);
    Assert(rep.Summary.LargestComponentSize==3 && rep.Summary.IsolatedSystems==1 && rep.Summary.ViableStartSystems==3);
});

// 0.4 Stellar catalog, orbital bodies and regional resources checks
Test("0.4 catalog diversity, orbital bodies and regional resource variance",()=>{
    var m=Generator.Create(new Settings(Seed:42,Systems:500,Routing:"delaunay"));
    Checks.Validate(m);
    Assert(m.Systems.All(x=>!string.IsNullOrWhiteSpace(x.Name)));
    Assert(m.Systems.Any(x=>x.Stars.Length==1) && m.Systems.Any(x=>x.Stars.Length==2) && m.Systems.Any(x=>x.Stars.Length==3));
    var types=m.Systems.SelectMany(x=>x.Stars).Select(st=>st.Type).ToHashSet();
    foreach (string expected in new[]{"M","K","G","F","A","WD"}) Assert(types.Contains(expected), $"Missing star type {expected}");
    Assert(types.Contains("O") || types.Contains("B") || types.Contains("NS") || types.Contains("BH"));
    var allBodies=m.Systems.SelectMany(x=>x.Bodies!).ToArray();
    Assert(allBodies.Any(b=>b.Kind=="belt"));
    Assert(allBodies.Any(b=>b.Kind=="temperate" && b.Habitability>=0.4));
    Assert(allBodies.Any(b=>b.Kind=="gas" && b.Moons>0));
    Assert(m.Systems.All(x=>x.Planets==x.Bodies!.Count(b=>b.Kind!="belt")));
    // Verify regional variance so systems are not uniformly self-sufficient
    double StdDev(IEnumerable<double> vals)
    {
        var arr=vals.ToArray();
        double mean=arr.Average();
        return Math.Sqrt(arr.Average(v=>(v-mean)*(v-mean)));
    }
    Assert(StdDev(m.Systems.Select(x=>(double)x.Resources!.Metals))>10);
    Assert(StdDev(m.Systems.Select(x=>(double)x.Resources!.Hydrogen))>10);
    Assert(StdDev(m.Systems.Select(x=>(double)x.Resources!.RareMinerals))>10);
    Assert(StdDev(m.Systems.Select(x=>(double)x.Resources!.Organics))>10);
    // Verify not every system is rich in all 4 simultaneously
    int superRich=m.Systems.Count(x=>x.Resources!.Metals>75 && x.Resources!.Hydrogen>75 && x.Resources!.RareMinerals>75 && x.Resources!.Organics>75);
    Assert(superRich<m.Systems.Length*0.15, $"Too many universally rich systems: {superRich}");
});

// All 6 shapes at various sizes
foreach(int n in new[]{1,2,3,50,200})
foreach(string shape in Settings.Shapes)
    Test($"{shape} {n}",()=>Checks.Validate(Generator.Create(new(-1,n,shape,Clusters:shape=="clustered"?4:0))));

// Invalid and impossible settings
foreach(var bad in new[]{
    new Settings(Systems:0),
    new Settings(Systems:10001),
    new Settings(Spacing:double.NaN),
    new Settings(Arms:13),
    new Settings(Shape:"cube"),
    new Settings(Systems:100,Spacing:500),
    new Settings(Radius:50),
    new Settings(Clusters:65),
    new Settings(Voids:-1),
    new Settings(CoreFraction:1.5),
    new Settings(Systems:100,Voids:1,VoidRadius:2000),
    new Settings(Routing:"wormhole"),
    new Settings(MaxLaneLength:-10),
    new Settings(ExtraLinks:1.5),
    new Settings(ResourceAbundance:0.05),
    new Settings(ResourceAbundance:10)
})
    Test("reject "+bad,()=>Reject<ArgumentException>(()=>Generator.Create(bad)));

// P2 Headless Economy tests
Test("P2 minimal full cycle ore -> refinery -> metal -> buyer reconciles every tick",()=>{
    var w=Scenarios.MinimalCycle(42);
    Simulator.Run(w,150,verifyEveryTick:true);
    Assert(w.Inventory.Extracted[Commodity.Ore]>0,"No Ore extracted");
    Assert(w.Inventory.Produced[Commodity.Metal]>0,"No Metal produced");
    Assert(w.Inventory.ConsumedByDemand[Commodity.Metal]>0,"No Metal consumed by buyer");
    Assert(w.Inventory.ConsumedByDemand[Commodity.Fuel]>0,"No Fuel burned by hauler");
    Assert(w.TotalDeliveries>=8,$"Expected >=8 deliveries, got {w.TotalDeliveries}");
    Assert(w.Firms.All(f=>f.Revenue>0 && !f.Bankrupt),"Every firm should participate in closed loop");
});

Test("P2 route disruption causes shortage and price spike, then recovers cleanly",()=>{
    var w=Scenarios.MinimalCycle(42);
    Simulator.AddDisruption(w,0,1,40,130,"Test blockade");
    Simulator.Run(w,125,verifyEveryTick:true);
    var refinery=w.Stations[1];
    var oreRule=refinery.Production[0];
    var hauler=w.Haulers[0];
    Assert(oreRule.StarvedTicks>0,$"Expected refinery starvation during blockade, got {oreRule.StarvedTicks}");
    Assert(hauler.BlockedTicks>0,"Expected hauler blocked ticks during blockade");
    Assert(hauler.DecisionHistory.Any(d=>d.Contains("disrupted") || d.Contains("Blocked")),"Expected explainable disruption decision");
    int deliveriesAtBlockadeEnd=w.TotalDeliveries;
    int cyclesAtBlockadeEnd=oreRule.CyclesCompleted;

    Simulator.Run(w,125,verifyEveryTick:true);
    Assert(w.TotalDeliveries>deliveriesAtBlockadeEnd+3,"Deliveries did not resume after route restored");
    Assert(oreRule.CyclesCompleted>cyclesAtBlockadeEnd+3,"Refinery production did not recover");
    Assert(oreRule.Status=="Active" || oreRule.OutputFullTicks>0,"Refinery failed to recover");
});

Test("P2 raider interception destroys physical cargo and releases escrow cleanly",()=>{
    var w=Scenarios.MinimalCycle(42);
    int lost=0;
    for(int t=0;t<80;t++)
    {
        Simulator.Step(w);
        EconomyChecks.Reconcile(w);
        if(w.Haulers[0].CargoQty>0 && lost==0)
        {
            lost=Simulator.InterceptHauler(w,0,"Pirate ambush");
            EconomyChecks.Reconcile(w);
            break;
        }
    }
    Assert(lost>0,"Hauler never loaded cargo to intercept");
    Assert(w.InterceptedShipments==1);
    Assert(w.Inventory.DestroyedInTransit.Values.Sum()==lost);
    Assert(w.Haulers[0].CargoQty==0 && w.Haulers[0].ActiveContract==null);
    // Continue 100 ticks to verify economy recovers cleanly
    Simulator.Run(w,100,verifyEveryTick:true);
    Assert(w.TotalDeliveries>0);
});

Test("P2 safe pathfinding reroutes around disrupted lane when alternate exists",()=>{
    var w=Scenarios.MinimalCycle(42);
    // Add direct lane 0-2 so triangle 0-1-2-0 exists
    var triMap=w.Map with { Lanes=[new(0,1),new(0,2),new(1,2)] };
    var wTri=new EconomyWorld{ ScenarioName="tri", Seed=1, Map=triMap, LaborPoolCredits=1000 };
    wTri.InitialTotalCredits=1000;
    Simulator.AddDisruption(wTri,0,2,0,100,"Direct lane mined");
    var path=Pathfinding.ShortestSafePath(wTri,0,2);
    Assert(path!=null && path.Systems.SequenceEqual([0,1,2]),"Failed to reroute around disrupted lane");
});

Test("P2 frontier multi-firm economy deterministic replay and multi-tier deliveries",()=>{
    var w1=Scenarios.Create("frontier",seed:42,systems:15);
    var w2=Scenarios.Create("frontier",seed:42,systems:15);
    Simulator.Run(w1,250,verifyEveryTick:true,checkpointInterval:50);
    Simulator.Run(w2,250,verifyEveryTick:true,checkpointInterval:50);
    Assert(w1.TotalDeliveries>=25,$"Expected >=25 frontier deliveries, got {w1.TotalDeliveries}");
    Assert(w1.Inventory.Produced[Commodity.Metal]>0);
    Assert(w1.Inventory.Produced[Commodity.HullParts]>0 || w1.Inventory.Produced[Commodity.Electronics]>0);
    Assert(w1.Haulers.Count(h=>h.DeliveriesCompleted>0)>=3,"Competing haulers should all deliver");
    string r1=JsonSerializer.Serialize(EconomyReporting.BuildReport(w1,1.0,includeTrace:true));
    string r2=JsonSerializer.Serialize(EconomyReporting.BuildReport(w2,1.0,includeTrace:true));
    Assert(r1==r2,"Frontier economy replay mismatch");
});

Test("P2 reconciliation auditor rejects monetary, stock and escrow tampering",()=>{
    var w=Scenarios.MinimalCycle(42);
    Simulator.Run(w,20,verifyEveryTick:true);
    w.Firms[0].Credits+=1;
    Reject<InvalidDataException>(()=>EconomyChecks.Reconcile(w));
    w.Firms[0].Credits-=1;
    EconomyChecks.Reconcile(w);

    w.Stations[0].Stock[Commodity.Ore]=w.Stations[0].GetStock(Commodity.Ore)+1;
    Reject<InvalidDataException>(()=>EconomyChecks.Reconcile(w));
    w.Stations[0].Stock[Commodity.Ore]=w.Stations[0].GetStock(Commodity.Ore)-1;
    EconomyChecks.Reconcile(w);

    w.Stations[2].ReservedCash+=50;
    Reject<InvalidDataException>(()=>EconomyChecks.Reconcile(w));
    w.Stations[2].ReservedCash-=50;
    EconomyChecks.Reconcile(w);
});

Test("P2 long-run 1000-tick minimal cycle stability without deadlock",()=>{
    var w=Scenarios.MinimalCycle(42);
    Simulator.Run(w,1000,verifyEveryTick:false);
    EconomyChecks.Reconcile(w);
    Assert(w.TotalDeliveries>=80,$"Expected sustained deliveries over 1000 ticks, got {w.TotalDeliveries}");
    Assert(w.Inventory.ConsumedByDemand[Commodity.Metal]>=200);
});

Test("P2 multi-seed frontier economy conservation sweep (20 seeds)",()=>{
    for(int seed=42;seed<62;seed++)
    {
        var w=Scenarios.Create("frontier",seed:seed,systems:15);
        Simulator.Run(w,150,verifyEveryTick:true);
        Assert(w.TotalDeliveries>0,$"No deliveries on frontier seed {seed}");
    }
});

Test("P2 fuel starvation strands hauler with clear diagnostic and recovers on fuel delivery",()=>{
    var w=Scenarios.MinimalCycle(42);
    // Move hauler to System 0 (no fuel depot) with 0 fuel (cannot reach System 1)
    var h=w.Haulers[0];
    int burned=h.Fuel;
    h.Fuel=0;
    w.Inventory.ConsumedByDemand[Commodity.Fuel]+=burned;
    h.CurrentSystemId=0;
    EconomyChecks.Reconcile(w);
    Simulator.Step(w);
    EconomyChecks.Reconcile(w);
    Assert(h.State==HaulerState.Stranded,$"Expected Stranded, got {h.State}");
    Assert(h.StatusReason.Contains("Stranded"),$"Expected Stranded diagnostic, got {h.StatusReason}");
    // Inject fuel at System 0 mine (accounted in Founding) so hauler can refuel and resume
    w.Stations[0].Capacity[Commodity.Fuel]=20;
    w.Stations[0].Stock[Commodity.Fuel]=20;
    w.Inventory.Founding[Commodity.Fuel]+=20;
    EconomyChecks.Reconcile(w);
    Simulator.Run(w,20,verifyEveryTick:true);
    Assert(h.State!=HaulerState.Stranded,"Hauler did not recover after fuel became available");
    Assert(h.Fuel>0,"Hauler did not refuel");
});

// P3 First Playable Voyage tests
Test("P3 complete playable voyage: jump, buy, deliver, refuel and refit with exact ledger conservation",()=>{
    var w=Scenarios.MinimalCycle(42);
    var p=PlayerActions.EnablePlayer(w,"Capt. Test",startingCredits:4000);
    var pf=PlayerActions.GetPlayerFirm(w);
    Simulator.Run(w,5,verifyEveryTick:true);

    // Jump from Foundry Hub (1) -> Iron Ridge Mine (0), dock and buy Ore
    var j1=PlayerActions.JumpToSystem(w,0);
    Assert(j1.Ok,j1.Message);
    Assert(PlayerActions.Dock(w,0).Ok);
    var buyOre=PlayerActions.BuyCommodity(w,Commodity.Ore,12);
    Assert(buyOre.Ok,buyOre.Message);
    Assert(p.GetCargo(Commodity.Ore)==12);
    EconomyChecks.Reconcile(w);

    // Jump back to Foundry Prime Refinery (1), dock, sell Ore, refuel and refit cargo + engines
    Assert(PlayerActions.JumpToSystem(w,1).Ok);
    Assert(PlayerActions.Dock(w,1).Ok);
    var sellOre=PlayerActions.SellCommodity(w,Commodity.Ore,12);
    Assert(sellOre.Ok,sellOre.Message);
    Assert(p.CargoUsed==0);
    Assert(PlayerActions.Refuel(w,0).Ok);
    Assert(p.Fuel==p.FuelCapacity);
    var refitCargo=PlayerActions.BuyRefit(w,"cargo");
    Assert(refitCargo.Ok,refitCargo.Message);
    Assert(p.CargoTier==2 && p.CargoCapacity==28);
    var refitEng=PlayerActions.BuyRefit(w,"engine");
    Assert(refitEng.Ok,refitEng.Message);
    Assert(p.EngineTier==2 && p.CruiseSpeed==80.0);
    EconomyChecks.Reconcile(w);

    // Step simulation with competing NPC hauler and confirm conservation holds
    Simulator.Run(w,40,verifyEveryTick:true);
    Assert(p.TradesCompleted>=2 && p.JumpsCompleted==2);
    Assert(pf.Credits>0);
});

Test("P3 player spots urgent refinery shortage, delivers Ore for bonus and production resumes",()=>{
    var w=Scenarios.MinimalCycle(42);
    PlayerActions.EnablePlayer(w,"Capt. Relief",startingCredits:3500);
    // Blockade lane 0-1 so refinery starves of Ore
    Simulator.AddDisruption(w,0,1,1,95,"Test shortage blockade");
    Simulator.Run(w,94,verifyEveryTick:true);
    var refinery=w.Stations[1];
    Assert(refinery.Production[0].StarvedTicks>0,"Refinery should be starved before relief");
    Assert(refinery.Production[0].Status.StartsWith("Missing"),$"Expected Missing input, got {refinery.Production[0].Status}");

    // Confirm player cannot jump across an active blockade
    Assert(!PlayerActions.JumpToSystem(w,0).Ok,"Should reject jump across active blockade");

    // Lift blockade on tick 95, inspect urgent jobs
    Simulator.Step(w);
    EconomyChecks.Reconcile(w);
    var jobs=PlayerActions.GetAvailableJobs(w);
    var oreJob=jobs.FirstOrDefault(j=>j.DestStationId==1 && j.Commodity==Commodity.Ore && j.IsUrgentShortage);
    Assert(oreJob!=null,"Expected urgent Ore shortage contract for Foundry Prime Refinery");
    Assert(PlayerActions.AcceptJob(w,oreJob!).Ok);

    // Player jumps to Iron Ridge Mine, buys Ore, delivers to Foundry Prime Refinery
    Assert(PlayerActions.JumpToSystem(w,0).Ok);
    Assert(PlayerActions.Dock(w,0).Ok);
    Assert(PlayerActions.BuyCommodity(w,Commodity.Ore,oreJob!.Quantity).Ok);
    Assert(PlayerActions.JumpToSystem(w,1).Ok);
    Assert(PlayerActions.Dock(w,1).Ok);
    int cyclesBefore=refinery.Production[0].CyclesCompleted;
    var sellRes=PlayerActions.SellCommodity(w,Commodity.Ore,oreJob.Quantity);
    Assert(sellRes.Ok,sellRes.Message);
    Assert(w.Player!.JobsCompleted==1 && w.Player.ActiveJob==null,"Urgent contract should complete with bonus");
    EconomyChecks.Reconcile(w);

    // Verify refinery production resumes immediately within 5 ticks!
    Simulator.Run(w,5,verifyEveryTick:true);
    Assert(refinery.Production[0].CyclesCompleted>cyclesBefore,"Refinery production did not resume after player delivery");
});

Test("P3 player rejects invalid jumps, undocked trades and unaffordable refits cleanly",()=>{
    var w=Scenarios.MinimalCycle(42);
    var p=PlayerActions.EnablePlayer(w,"Capt. Strict",startingCredits:100);
    PlayerActions.Undock(w);
    Assert(!PlayerActions.BuyCommodity(w,Commodity.Ore,1).Ok,"Should reject undocked buy");
    Assert(!PlayerActions.JumpToSystem(w,2).Ok || p.CurrentSystemId==2); // valid jump from 1->2
    Assert(!PlayerActions.JumpToSystem(w,0).Ok,"No direct lane between 2 and 0");
    Assert(PlayerActions.Dock(w,2).Ok);
    Assert(!PlayerActions.BuyRefit(w,"cargo").Ok,"Should reject unaffordable refit");
    EconomyChecks.Reconcile(w);
});

Console.WriteLine($"{passed} tests passed");
