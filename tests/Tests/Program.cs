using Voidwright;
using Voidwright.Combat;
using Voidwright.Economy;
using Voidwright.Persistence;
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
Test("gates: two per lane, reciprocal pairing, de-collided",()=>{
    Assert(a.Gates!=null && a.Gates.Length==2*a.Lanes.Length);
    foreach(var g in a.Gates!){
        var pair=a.Gates!.First(x=>x.Id==g.PairedGateId);
        Assert(pair.PairedGateId==g.Id && pair.SystemId!=g.SystemId);
    }
    foreach(var grp in a.Gates!.GroupBy(g=>g.SystemId)){
        var angs=grp.Select(g=>g.AngleRad).OrderBy(x=>x).ToArray();
        for(int i=1;i<angs.Length;i++) Assert(angs[i]-angs[i-1]>=0.35-1e-6);
    }
});

// Stream independence checks
Test("reject gate with non-reciprocal pairing",()=>{
    var bad=a.Gates!.Select(g=>g.Id==0?g with{PairedGateId=(g.PairedGateId+1)%a.Gates!.Length}:g).ToArray();
    Reject<InvalidDataException>(()=>Checks.Validate(a with{Gates=bad}));
});
Test("reject gate count not two per lane",()=>{
    Reject<InvalidDataException>(()=>Checks.Validate(a with{Gates=a.Gates!.Skip(1).ToArray()}));
});
Test("reject duplicate gate id",()=>{
    var bad=a.Gates!.Select(g=>g.Id==1?g with{Id=0}:g).ToArray();
    Reject<InvalidDataException>(()=>Checks.Validate(a with{Gates=bad}));
});
Test("reject gate on non-existent lane",()=>{
    int nonLaneB=-1;
    for(int b=1;b<a.Systems.Length;b++) if(!a.Lanes.Any(l=>l.A==0&&l.B==b)){nonLaneB=b;break;}
    Assert(nonLaneB>0);
    var bad=a.Gates!.Select(g=>g.Id==0?g with{LaneA=0,LaneB=nonLaneB}:g).ToArray();
    Reject<InvalidDataException>(()=>Checks.Validate(a with{Gates=bad}));
});
Test("reject gate angle out of range",()=>{
    var bad=a.Gates!.Select(g=>g.Id==0?g with{AngleRad=Math.Tau}:g).ToArray();
    Reject<InvalidDataException>(()=>Checks.Validate(a with{Gates=bad}));
});
Test("reject gates too close in one system",()=>{
    var first=a.Gates!.First();
    var bad=a.Gates!.Select(g=>g.SystemId==first.SystemId&&g.Id!=first.Id?g with{AngleRad=first.AngleRad+0.1}:g).ToArray();
    Reject<InvalidDataException>(()=>Checks.Validate(a with{Gates=bad}));
});
Test("frontier station/hauler density scales with galaxy size",()=>{
    var w150=Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:42,Systems:150)));
    Assert(w150.Stations.Count>=25, $"150 systems should have >=25 stations, got {w150.Stations.Count}");
    Assert(w150.Haulers.Count>=15, $"150 systems should have >=15 haulers, got {w150.Haulers.Count}");
    var w15=Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:42,Systems:15)));
    Assert(w15.Stations.Count>=15 && w15.Haulers.Count>=4, $"small galaxies are populated too, got {w15.Stations.Count} stations/{w15.Haulers.Count} haulers");
});
Test("frontier population: every connected system has a station and a working miner loop",()=>{
    var map=Generator.Create(new Settings(Seed:42,Systems:60));
    var w=Scenarios.FrontierEconomy(map);
    var topo=Topology.Analyze(map);
    int largest=topo.ComponentBySystem.GroupBy(c=>c).OrderByDescending(g=>g.Count()).First().Key;
    foreach(var s in map.Systems.Where(s=>topo.ComponentBySystem[s.Id]==largest))
        Assert(w.Stations.Any(st=>st.SystemId==s.Id), $"connected system {s.Id} has no station; station systems: {string.Join(',', w.Stations.Select(st=>st.SystemId).Distinct().OrderBy(x=>x))} poolLargest={largest} comp53={topo.ComponentBySystem[53]}");
    Assert(w.Miners.Count>=10, $"expected >=10 miners, got {w.Miners.Count}");
    foreach(var m in w.Miners)
        Assert(w.Stations.Any(st=>st.SystemId==m.CurrentSystemId && st.Production.Any(r=>r.Inputs.Length>0)), $"miner {m.Name} has no local refining station");
    Simulator.Run(w,200,verifyEveryTick:true);
    Assert(w.Miners.Sum(m=>m.DeliveriesCompleted)>0, "populated miners should deliver");
});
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
string examplePath=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","..","..","..","Reports","example.json"));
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

Test("P2 hauler with empty tank holds on next leg instead of travelling on fumes",()=>{
    var w=Scenarios.MinimalCycle(42);
    for(int t=0;t<80 && w.Haulers[0].CargoQty==0;t++) Simulator.Step(w);
    var h=w.Haulers[0];
    Assert(h.CargoQty>0 && h.State==HaulerState.HeadingToDropoff,$"Expected loaded hauler heading to dropoff, got {h.State} cargo={h.CargoQty}");
    int sysBefore=h.CurrentSystemId;
    int fuelBefore=h.Fuel;
    h.Fuel=0;
    w.Inventory.ConsumedByDemand[Commodity.Fuel]+=fuelBefore;
    EconomyChecks.Reconcile(w);
    Simulator.Step(w);
    EconomyChecks.Reconcile(w);
    Assert(h.Fuel==0,"Hauler should not burn fuel it does not have");
    Assert(h.CurrentSystemId==sysBefore,$"Hauler moved on empty tank: {sysBefore} -> {h.CurrentSystemId}");
    Assert(h.CargoQty>0 && h.ActiveContract!=null,"Cargo/contract should be retained while holding");
    Assert(h.State==HaulerState.HeadingToDropoff,$"Expected hold in HeadingToDropoff, got {h.State}");
    Assert(h.BlockedTicks>0,"Expected blocked tick while fuel-starved mid-voyage");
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

Test("Phase 76 FullServiceAtStation: refuels and restores CR with exact conserved credits, second call is a no-op",()=>{
    var w=Scenarios.MinimalCycle(42);
    var p=PlayerActions.EnablePlayer(w,"Capt. FullService",startingCredits:4000);
    if(p.DockedStationId is not int dockedStationId) throw new Exception("Player should start docked");
    var station=w.GetStation(dockedStationId);
    w.Inventory.ConsumedByDemand[Commodity.Fuel]+=30; p.Fuel=30; p.CombatReadiness=0.5;
    int missing=p.FuelCapacity-p.Fuel;
    Assert(station.AvailableToSell(Commodity.Fuel)>=missing,$"Station fuel {station.AvailableToSell(Commodity.Fuel)} < missing {missing}");
    long fuelCost=(long)missing*PlayerActions.GetStationSellPrice(station,Commodity.Fuel);
    var (repairCost,_,_)=PlayerActions.EstimateFleetRepairCost(w);
    Assert(repairCost>0,"Repair should be needed at 50% CR");
    long creditsBefore=PlayerActions.GetPlayerFirm(w).Credits;
    var r=PlayerActions.FullServiceAtStation(w);
    Assert(r.Ok,r.Message);
    Assert(p.Fuel==p.FuelCapacity,$"Expected full fuel, got {p.Fuel}/{p.FuelCapacity}");
    Assert(p.CombatReadiness==1.0,$"Expected CR 1.0, got {p.CombatReadiness}");
    Assert(PlayerActions.GetPlayerFirm(w).Credits==creditsBefore-fuelCost-repairCost,$"Expected credits {creditsBefore-fuelCost-repairCost}, got {PlayerActions.GetPlayerFirm(w).Credits}");
    EconomyChecks.Reconcile(w);
    var again=PlayerActions.FullServiceAtStation(w);
    Assert(!again.Ok,"Second FullServiceAtStation should fail when already full and optimal");
    Assert(again.Message=="Fleet is already fueled and at 100% readiness.",again.Message);
    EconomyChecks.Reconcile(w);
});

Test("P20 station bounty: accept rejects double-accept, completion pays conserved credits and standing",()=>{
    var w=Scenarios.MinimalCycle(42);
    w.Factions.Add(new Faction { Id = 1, Name = "Test Hegemony", Code = "TH" });
    var issuer=w.GetFirm(w.Stations[1].OwnerFirmId);
    issuer.FactionId=1;
    var p=PlayerActions.EnablePlayer(w,"Capt. Bounty",startingCredits:4000);
    Assert(p.DockedStationId==1,$"Expected docked at refinery, got {p.DockedStationId}");
    Assert(PlayerActions.GetStationBounty(w,w.Stations[0])==null,"Non-faction station should offer no bounty");
    var offer=PlayerActions.GetStationBounty(w,w.Stations[1]);
    Assert(offer!=null && offer.RewardCredits==450 && offer.StandingBonus==8 && offer.IssuerFactionId==1 && offer.TargetSystemId==1,"Bounty offer mismatch");
    var accept=PlayerActions.AcceptBounty(w);
    Assert(accept.Ok,accept.Message);
    Assert(p.ActiveBounty!=null && p.ActiveBounty.RewardCredits==450);
    Assert(!PlayerActions.AcceptBounty(w).Ok,"Double-accept should be rejected");
    long playerBefore=PlayerActions.GetPlayerFirm(w).Credits;
    long issuerBefore=issuer.Credits;
    int standingBefore=p.GetStanding(1);
    var done=PlayerActions.CompleteActiveBounty(w);
    Assert(done.Ok,done.Message);
    Assert(PlayerActions.GetPlayerFirm(w).Credits==playerBefore+450,"Player should gain 450 cr");
    Assert(issuer.Credits==issuerBefore-450,"Issuer should lose 450 cr");
    Assert(p.GetStanding(1)==standingBefore+8,"Standing should increase by 8");
    Assert(p.BountiesCompleted==1 && p.ActiveBounty==null,"Bounty should be counted and cleared");
    Assert(!PlayerActions.CompleteActiveBounty(w).Ok,"Completing with no active bounty should fail");
    EconomyChecks.Reconcile(w);
});

Test("P20 station bounty: low issuer credits fall back to LaborPool conservatively",()=>{
    var w=Scenarios.MinimalCycle(42);
    w.Factions.Add(new Faction { Id = 1, Name = "Test Hegemony", Code = "TH" });
    var issuer=w.GetFirm(w.Stations[1].OwnerFirmId);
    issuer.FactionId=1;
    var p=PlayerActions.EnablePlayer(w,"Capt. Fallback",startingCredits:4000);
    w.LaborPoolCredits += issuer.Credits - 100; issuer.Credits=100; // conserve total; completion must top up from LaborPool
    Assert(PlayerActions.AcceptBounty(w).Ok);
    long playerBefore=PlayerActions.GetPlayerFirm(w).Credits;
    long poolBefore=w.LaborPoolCredits;
    Assert(PlayerActions.CompleteActiveBounty(w).Ok);
    Assert(PlayerActions.GetPlayerFirm(w).Credits==playerBefore+450,"Player should still gain full 450 cr");
    Assert(issuer.Credits==0,"Issuer should be drained to 0");
    Assert(w.LaborPoolCredits==poolBefore-350,"LaborPool should cover the 350 cr shortfall");
    Assert(p.BountiesCompleted==1 && p.ActiveBounty==null);
    EconomyChecks.Reconcile(w);
});

Test("Phase 75 trade revenue and bounty earnings track exact payouts and round-trip through saves",()=>{
    var w=Scenarios.MinimalCycle(42);
    w.Factions.Add(new Faction { Id = 1, Name = "Test Hegemony", Code = "TH" });
    var issuer=w.GetFirm(w.Stations[1].OwnerFirmId);
    issuer.FactionId=1;
    var p=PlayerActions.EnablePlayer(w,"Capt. Earnings",startingCredits:4000);
    Assert(p.TotalTradeRevenue==0 && p.TotalBountyEarnings==0,"earnings start at zero");
    Assert(PlayerActions.JumpToSystem(w,0).Ok);
    Assert(PlayerActions.Dock(w,0).Ok);
    Assert(PlayerActions.BuyCommodity(w,Commodity.Ore,12).Ok);
    Assert(PlayerActions.JumpToSystem(w,1).Ok);
    Assert(PlayerActions.Dock(w,1).Ok);
    long creditsBeforeSell=PlayerActions.GetPlayerFirm(w).Credits;
    var sell=PlayerActions.SellCommodity(w,Commodity.Ore,12);
    Assert(sell.Ok,sell.Message);
    long saleProceeds=PlayerActions.GetPlayerFirm(w).Credits-creditsBeforeSell;
    Assert(saleProceeds>0,$"sale should pay credits, got {saleProceeds}");
    Assert(p.TotalTradeRevenue==saleProceeds,$"TotalTradeRevenue should equal exact sale proceeds {saleProceeds}, got {p.TotalTradeRevenue}");
    Assert(PlayerActions.AcceptBounty(w).Ok);
    long creditsBeforeBounty=PlayerActions.GetPlayerFirm(w).Credits;
    var done=PlayerActions.CompleteActiveBounty(w);
    Assert(done.Ok,done.Message);
    Assert(PlayerActions.GetPlayerFirm(w).Credits==creditsBeforeBounty+450,"bounty should pay 450 cr");
    Assert(p.TotalBountyEarnings==450,$"TotalBountyEarnings should equal exact bounty payout 450, got {p.TotalBountyEarnings}");
    EconomyChecks.Reconcile(w);
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); AutonomyEngine.Run(aw,5,verifyEveryTick:true);
    var sp=PlayerActions.EnablePlayer(aw.Economy,"Capt. EarningsSave",startingCredits:4000);
    sp.TotalTradeRevenue=12345; sp.TotalBountyEarnings=6789;
    string path=TempFile();
    try{ WorldSave.Save(aw,path); var rp=WorldSave.Load(path).Economy.Player!;
        Assert(rp.TotalTradeRevenue==12345 && rp.TotalBountyEarnings==6789,"WorldSave round-trips earnings totals");
    } finally { if(File.Exists(path)) File.Delete(path); }
    var camp=CampaignEngine.StartNew(seed:42,systems:15,hardCap:18);
    var cp=camp.World.Economy.Player!; cp.TotalTradeRevenue=111; cp.TotalBountyEarnings=222;
    string cpath=TempFile();
    try{ CampaignEngine.Save(camp,cpath); var lp=CampaignEngine.Load(cpath).World.Economy.Player!;
        Assert(lp.TotalTradeRevenue==111 && lp.TotalBountyEarnings==222,"Campaign round-trips earnings totals");
    } finally { if(File.Exists(cpath)) File.Delete(cpath); }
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

Test("MarketIntel upgrades all 4 tiers with standing/credit gating and exact conservation",()=>{
    var w=Scenarios.MinimalCycle(42);
    w.Factions.Add(new Faction{Id=1,Name="Test Hegemony",Code="CORE"});
    w.Firms[0].FactionId=1;
    var p=PlayerActions.EnablePlayer(w,"Capt. Intel",startingCredits:20000);
    Assert(!PlayerActions.UpgradeMarketIntel(w,999).Ok,"Unknown faction should be rejected");
    p.FactionStanding[1]=-1;
    Assert(!PlayerActions.UpgradeMarketIntel(w,1).Ok,"Tier 1 should require standing >= 0");
    p.FactionStanding[1]=0;
    var r1=PlayerActions.UpgradeMarketIntel(w,1); Assert(r1.Ok,r1.Message);
    Assert(p.GetMarketIntelTier(1)==1 && PlayerShip.MarketIntelTierLabel(1)=="In-System");
    Assert(!PlayerActions.UpgradeMarketIntel(w,1).Ok,"Tier 2 should require standing >= 10");
    p.FactionStanding[1]=10;
    Assert(PlayerActions.UpgradeMarketIntel(w,1).Ok);
    Assert(p.GetMarketIntelTier(1)==2 && PlayerShip.MarketIntelTierLabel(2)=="3 Jumps");
    p.FactionStanding[1]=25;
    Assert(PlayerActions.UpgradeMarketIntel(w,1).Ok);
    Assert(p.GetMarketIntelTier(1)==3 && PlayerShip.MarketIntelTierLabel(3)=="5 Jumps");
    p.FactionStanding[1]=50;
    Assert(PlayerActions.UpgradeMarketIntel(w,1).Ok);
    Assert(p.GetMarketIntelTier(1)==4 && PlayerShip.MarketIntelTierLabel(4)=="Galaxy-Wide");
    Assert(!PlayerActions.UpgradeMarketIntel(w,1).Ok,"Tier 4 is maximum");
    Assert(w.Events.Any(e=>e.Kind=="market_intel_upgraded"));
    EconomyChecks.Reconcile(w);
});

Test("MarketIntel rejects insufficient credits without changing tier",()=>{
    var w=Scenarios.MinimalCycle(42);
    w.Factions.Add(new Faction{Id=1,Name="Test Hegemony",Code="CORE"});
    w.Firms[0].FactionId=1;
    var p=PlayerActions.EnablePlayer(w,"Capt. Poor",startingCredits:100);
    Assert(!PlayerActions.UpgradeMarketIntel(w,1).Ok,"Should reject when credits < 500");
    Assert(p.GetMarketIntelTier(1)==0);
    EconomyChecks.Reconcile(w);
});

Test("CanViewStationMarket respects docked, tier 1 in-system and jump ranges",()=>{
    var w=Scenarios.MinimalCycle(42);
    w.Factions.Add(new Faction{Id=1,Name="Test Hegemony",Code="CORE"});
    foreach(var f in w.Firms) f.FactionId=1;
    var p=PlayerActions.EnablePlayer(w,"Capt. Range",startingCredits:20000);
    // Player starts docked at refinery (station 1, system 1); undock to test tiers.
    PlayerActions.Undock(w);
    Assert(!PlayerActions.CanViewStationMarket(w,w.Stations[0]),"Tier 0 should hide remote station");
    p.FactionMarketIntelTier[1]=1;
    Assert(PlayerActions.CanViewStationMarket(w,w.Stations[1]),"Tier 1 should show same-system station");
    Assert(!PlayerActions.CanViewStationMarket(w,w.Stations[0]),"Tier 1 should hide 1-jump station");
    p.FactionMarketIntelTier[1]=2;
    Assert(PlayerActions.CanViewStationMarket(w,w.Stations[0]),"Tier 2 should show 1-jump station");
    Assert(PlayerActions.CanViewStationMarket(w,w.Stations[2]),"Tier 2 should show 1-jump station 2");
    p.FactionMarketIntelTier[1]=4;
    Assert(PlayerActions.CanViewStationMarket(w,w.Stations[2]),"Tier 4 should show any station");
    // Obs mode: no player => always visible.
    var obs=Scenarios.MinimalCycle(42);
    Assert(PlayerActions.CanViewStationMarket(obs,obs.Stations[0]),"Obs mode should show all stations");
});

Test("CanViewStationMarket tier 2/3 reject stations beyond 3/5 jumps",()=>{
    var systems=Enumerable.Range(0,7).Select(i=>(StarSystem)new StarSystem(i,i*100,0,[new Star("G")],3,50,null,$"Sys{i}")).ToArray();
    var lanes=Enumerable.Range(0,6).Select(i=>new Lane(i,i+1,"lane")).ToArray();
    var cfg=new Settings(Seed:42,Systems:7,Spacing:12,Radius:300,Routing:"prim");
    var map=new Map(Map.CurrentVersion,cfg,systems,lanes,[],[]);
    var w=new EconomyWorld{ScenarioName="intel-chain",Seed=42,Map=map,LaborPoolCredits=4000,FuelUnitsPerDistance=0.015};
    w.Factions.Add(new Faction{Id=1,Name="Chain Faction",Code="CORE"});
    w.Firms.Add(new Firm{Id=0,Name="Chain Firm",Kind="mining",Credits=5000,FactionId=1});
    w.InitialTotalCredits=9000;
    w.Stations.Add(new Station{Id=0,Name="Far Station",SystemId=6,OwnerFirmId=0,Role="hub"});
    var p=PlayerActions.EnablePlayer(w,"Capt. Chain",startingCredits:20000);
    p.CurrentSystemId=0; p.DockedStationId=null;
    p.FactionMarketIntelTier[1]=2;
    Assert(!PlayerActions.CanViewStationMarket(w,w.Stations[0]),"Tier 2 should reject 6-jump station");
    p.FactionMarketIntelTier[1]=3;
    Assert(!PlayerActions.CanViewStationMarket(w,w.Stations[0]),"Tier 3 should reject 6-jump station");
    p.FactionMarketIntelTier[1]=4;
    Assert(PlayerActions.CanViewStationMarket(w,w.Stations[0]),"Tier 4 should show 6-jump station");
});

Test("MarketIntel tier survives WorldSave round-trip",()=>{
    var w=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    var p=PlayerActions.EnablePlayer(w.Economy,"Capt. Save",startingCredits:5000);
    int fid=w.Economy.Factions[0].Id;
    var r=PlayerActions.UpgradeMarketIntel(w.Economy,fid); Assert(r.Ok,r.Message);
    string path=TempFile();
    try{ WorldSave.Save(w,path); var reloaded=WorldSave.Load(path);
        Assert(reloaded.Economy.Player!.GetMarketIntelTier(fid)==1,"Intel tier should survive save round-trip");
    } finally { if(File.Exists(path)) File.Delete(path); }
});

// P4 Combat Comparison tests
Test("P4 convoy ambush deterministic replay and Continuous vs Arena comparison",()=>{
    var c1=CombatEngine.Run(CombatScenarios.ConvoyAmbush(42,CombatMode.Continuous),1800);
    var c2=CombatEngine.Run(CombatScenarios.ConvoyAmbush(42,CombatMode.Continuous),1800);
    var a1=CombatEngine.Run(CombatScenarios.ConvoyAmbush(42,CombatMode.Arena),1800);
    Assert(c1.OutcomeHash==c2.OutcomeHash,"Continuous replay mismatch");
    Assert(c1.IsOver && a1.IsOver,"Convoy ambush should resolve within 1800 ticks");
    Assert(c1.ShotsFired>100 && c1.MissilesIntercepted>0,"Expected shots and point-defense missile interceptions");
    Assert(c1.ReinforcementsArrived==2,"Expected 2 QRF reinforcements to arrive");
});

Test("Phase 68 per-ship BattleDamageDealt sums to TotalDamageDealt",()=>{
    var w=CombatScenarios.ConvoyAmbush(42,CombatMode.Continuous);
    CombatEngine.Run(w,900);
    double sum=w.Ships.Sum(s=>s.BattleDamageDealt);
    Assert(sum>0,$"Expected attributed damage > 0, got {sum}");
    Assert(Math.Abs(sum-w.TotalDamageDealt)<=1e-6,$"Per-ship damage sum {sum} should match TotalDamageDealt {w.TotalDamageDealt} within 1e-6");
});

Test("P4 directional front vs rear shields absorb damage on correct hemisphere",()=>{
    var w=new CombatWorld{ ScenarioName="shield-test", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var ship=CombatEngine.SpawnShip(w,"Target",0,"patrol_frigate",0,0,0,FleetOrder.Hold);
    double frontBefore=ship.FrontShield, rearBefore=ship.RearShield;
    // Projectile hitting from the front (+X)
    w.Projectiles.Add(new Projectile{ Id=1, Team=1, SourceShipId=99, Kind="ballistic", X=10, Y=0, Vx=-100, Vy=0, Damage=25, Radius=4, RemainingTicks=10 });
    CombatEngine.Step(w);
    Assert(ship.FrontShield<frontBefore && Math.Abs(ship.RearShield-rearBefore)<1.5,"Front hit should drain front shield only");
    double frontAfterFront=ship.FrontShield;
    // Projectile hitting from the rear (-X)
    w.Projectiles.Add(new Projectile{ Id=2, Team=1, SourceShipId=99, Kind="ballistic", X=-10, Y=0, Vx=100, Vy=0, Damage=25, Radius=4, RemainingTicks=10 });
    CombatEngine.Step(w);
    Assert(ship.RearShield<rearBefore-10 && ship.FrontShield>=frontAfterFront,"Rear hit should drain rear shield only");
});

Test("Phase 53 shield focus: CycleShieldFocus preserves total, shifts 70/30, 30/70, 50/50 caps and recharge respects caps",()=>{
    var w=new CombatWorld{ ScenarioName="shield-focus-test", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var ship=CombatEngine.SpawnShip(w,"FocusTarget",0,"patrol_frigate",0,0,0,FleetOrder.Hold);
    double maxShield=ship.Hull.MaxShield;
    Assert(ship.ShieldFocus==ShieldFocus.Balanced,"Default focus should be Balanced");
    Assert(Math.Abs(CombatEngine.FrontShieldCap(ship)-maxShield*0.5)<0.001 && Math.Abs(CombatEngine.RearShieldCap(ship)-maxShield*0.5)<0.001,"Balanced caps should be 50/50");
    ship.FrontShield=maxShield*0.5; ship.RearShield=maxShield*0.5;
    CombatEngine.CycleShieldFocus(ship);
    Assert(ship.ShieldFocus==ShieldFocus.Front,"First cycle should be Front");
    Assert(Math.Abs(ship.FrontShield+ship.RearShield-maxShield)<0.01,$"Front cycle should preserve total, got {ship.FrontShield}+{ship.RearShield}");
    Assert(Math.Abs(ship.FrontShield-maxShield*0.70)<0.01 && Math.Abs(ship.RearShield-maxShield*0.30)<0.01,"Front cycle should split 70/30");
    Assert(Math.Abs(CombatEngine.FrontShieldCap(ship)-maxShield*0.70)<0.001 && Math.Abs(CombatEngine.RearShieldCap(ship)-maxShield*0.30)<0.001,"Front caps should be 70/30");
    CombatEngine.CycleShieldFocus(ship);
    Assert(ship.ShieldFocus==ShieldFocus.Rear,"Second cycle should be Rear");
    Assert(Math.Abs(ship.FrontShield+ship.RearShield-maxShield)<0.01,"Rear cycle should preserve total");
    Assert(Math.Abs(ship.FrontShield-maxShield*0.30)<0.01 && Math.Abs(ship.RearShield-maxShield*0.70)<0.01,"Rear cycle should split 30/70");
    CombatEngine.CycleShieldFocus(ship);
    Assert(ship.ShieldFocus==ShieldFocus.Balanced,"Third cycle should return to Balanced");
    Assert(Math.Abs(ship.FrontShield-maxShield*0.5)<0.01 && Math.Abs(ship.RearShield-maxShield*0.5)<0.01,"Balanced cycle should split 50/50");
    // Recharge rates: Front-focused hemisphere recharges 1.4x, deprioritised 0.6x.
    ship.ShieldFocus=ShieldFocus.Front; ship.FrontShield=0; ship.RearShield=0;
    CombatEngine.Step(w);
    Assert(Math.Abs(ship.FrontShield-ship.Hull.ShieldRechargePerTick*1.4)<0.001,$"Front recharge should be 1.4x, got {ship.FrontShield}");
    Assert(Math.Abs(ship.RearShield-ship.Hull.ShieldRechargePerTick*0.6)<0.001,$"Rear recharge should be 0.6x, got {ship.RearShield}");
    // Recharge never exceeds focused caps.
    for(int i=0;i<400;i++) CombatEngine.Step(w);
    Assert(ship.FrontShield<=CombatEngine.FrontShieldCap(ship)+0.001 && ship.RearShield<=CombatEngine.RearShieldCap(ship)+0.001,"Recharge should respect focused caps");
    Assert(Math.Abs(ship.FrontShield-maxShield*0.70)<0.001 && Math.Abs(ship.RearShield-maxShield*0.30)<0.001,"Recharge should fill to focused caps");
});

Test("P4 flux: firing builds soft flux, shield hits build hard flux, hard flux persists up and bleeds down",()=>{
    var w=new CombatWorld{ ScenarioName="flux-test", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var ship=CombatEngine.SpawnShip(w,"FluxTarget",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:true));
    Assert(ship.SoftFlux>0,$"Firing should build soft flux, got {ship.SoftFlux}");
    Assert(w.ShotsFired>0,"Firing should produce shots");
    ship.SoftFlux=0; ship.HardFlux=0;
    w.Projectiles.Add(new Projectile{ Id=1, Team=1, SourceShipId=99, Kind="ballistic", X=10, Y=0, Vx=-100, Vy=0, Damage=25, Radius=4, RemainingTicks=10 });
    CombatEngine.Step(w);
    Assert(ship.HardFlux>20,$"Shield absorption should build hard flux, got {ship.HardFlux}");
    double hardUp=ship.HardFlux;
    CombatEngine.Step(w);
    Assert(Math.Abs(ship.HardFlux-hardUp)<0.01,$"Hard flux should persist while shields up, {hardUp} -> {ship.HardFlux}");
    ship.ShieldsUp=false;
    CombatEngine.Step(w);
    Assert(ship.HardFlux<hardUp-0.5,$"Hard flux should dissipate with shields down, {hardUp} -> {ship.HardFlux}");
});

Test("P4 flux: active venting doubles dissipation, drops shields, disables weapons and exits at zero",()=>{
    var w=new CombatWorld{ ScenarioName="vent-test", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var ship=CombatEngine.SpawnShip(w,"Venter",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    ship.SoftFlux=100; ship.HardFlux=50;
    CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false,Vent:true));
    Assert(ship.Venting && !ship.ShieldsUp,"Venting should drop shields");
    Assert(w.VentsPerformed==1,"VentsPerformed should increment");
    Assert(Math.Abs(ship.TotalFlux-(150-2*ship.Hull.FluxDissipation*CombatWorld.Dt))<0.01,$"Venting should dissipate 2x, got total {ship.TotalFlux}");
    int shotsBefore=w.ShotsFired;
    CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:true));
    Assert(w.ShotsFired==shotsBefore,"Weapons should be disabled while venting");
    for(int i=0;i<200 && ship.Venting;i++) CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false));
    Assert(!ship.Venting && ship.TotalFlux<=0.001 && ship.ShieldsUp,$"Vent should exit cleanly at zero flux, venting={ship.Venting} total={ship.TotalFlux} shields={ship.ShieldsUp}");
});

Test("Phase 74 vent-complete: +15% MaxShield split by ShieldFocus (Balanced/Front), clamped to caps",()=>{
    (double Front, double Rear, bool Venting, bool ShieldsUp, double TotalFlux) RunVent(ShieldFocus focus, double front0, double rear0){
        var w=new CombatWorld{ ScenarioName="vent-complete-test", Mode=CombatMode.Arena, Seed=1, RngState=1 };
        var ship=CombatEngine.SpawnShip(w,"VentReward",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
        ship.ShieldFocus=focus; ship.FrontShield=front0; ship.RearShield=rear0; ship.SoftFlux=2; ship.HardFlux=0;
        CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false,Vent:true));
        CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false));
        return (ship.FrontShield, ship.RearShield, ship.Venting, ship.ShieldsUp, ship.TotalFlux);
    }
    double maxShield=95; // patrol_frigate MaxShield; bonus = 14.25
    var balanced=RunVent(ShieldFocus.Balanced,0,0);
    Assert(!balanced.Venting && balanced.ShieldsUp && balanced.TotalFlux<=0.001,$"Balanced vent should complete cleanly, venting={balanced.Venting} shields={balanced.ShieldsUp} total={balanced.TotalFlux}");
    // Completing Step also applies one recharge tick (0.75 * 1.0 Balanced): 7.125 + 0.75 = 7.875 each.
    Assert(Math.Abs(balanced.Front-(maxShield*0.15*0.5+0.75))<0.001 && Math.Abs(balanced.Rear-(maxShield*0.15*0.5+0.75))<0.001,$"Balanced bonus+recharge should be 7.875/7.875, got {balanced.Front}/{balanced.Rear}");
    var front=RunVent(ShieldFocus.Front,0,0);
    Assert(!front.Venting && front.ShieldsUp && front.TotalFlux<=0.001,$"Front vent should complete cleanly, venting={front.Venting} shields={front.ShieldsUp} total={front.TotalFlux}");
    // Completing Step also applies one recharge tick (0.75 * 1.4 front / 0.6 rear): 9.975+1.05=10.975, 4.275+0.45=4.725.
    Assert(Math.Abs(front.Front-(maxShield*0.15*0.70+0.75*1.4))<0.001 && Math.Abs(front.Rear-(maxShield*0.15*0.30+0.75*0.6))<0.001,$"Front bonus+recharge should be 10.975/4.725, got {front.Front}/{front.Rear}");
    var clampBalanced=RunVent(ShieldFocus.Balanced,47,47);
    Assert(Math.Abs(clampBalanced.Front-maxShield*0.5)<0.001 && Math.Abs(clampBalanced.Rear-maxShield*0.5)<0.001,$"Balanced bonus should clamp to 47.5/47.5 caps, got {clampBalanced.Front}/{clampBalanced.Rear}");
    var clampFront=RunVent(ShieldFocus.Front,66,28);
    Assert(Math.Abs(clampFront.Front-maxShield*0.70)<0.001 && Math.Abs(clampFront.Rear-maxShield*0.30)<0.001,$"Front bonus should clamp to 98/42 caps, got {clampFront.Front}/{clampFront.Rear}");
});

Test("P4 flux: reaching MaxFlux triggers overload, disables weapons and recovers",()=>{
    var w=new CombatWorld{ ScenarioName="overload-test", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var ship=CombatEngine.SpawnShip(w,"Overloader",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    ship.SoftFlux=ship.Hull.MaxFlux+5;
    CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false));
    Assert(ship.IsOverloaded && !ship.ShieldsUp,"Overload should stun and drop shields");
    Assert(w.OverloadsTriggered==1,"OverloadsTriggered should increment");
    Assert(w.Events.Any(e=>e.Kind=="overload"),"Overload event should be logged");
    int shotsBefore=w.ShotsFired;
    CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:true));
    Assert(w.ShotsFired==shotsBefore,"Weapons should be disabled while overloaded");
    for(int i=0;i<95 && ship.IsOverloaded;i++) CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false));
    Assert(!ship.IsOverloaded && ship.ShieldsUp,$"Ship should recover after OverloadTicks, overloaded={ship.IsOverloaded} shields={ship.ShieldsUp}");
});

Test("Phase 42 overload EMP discharge fluxes nearby ships within 95u only",()=>{
    var w=new CombatWorld{ ScenarioName="emp-discharge", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var overloader=CombatEngine.SpawnShip(w,"Overloader",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    var near=CombatEngine.SpawnShip(w,"Near",1,"patrol_frigate",60,0,Math.PI,FleetOrder.Hold);
    var far=CombatEngine.SpawnShip(w,"Far",1,"patrol_frigate",150,0,Math.PI,FleetOrder.Hold);
    foreach(var t in near.Turrets) t.HoldFire=true; // isolate EMP flux from weapon flux
    foreach(var t in far.Turrets) t.HoldFire=true;
    overloader.SoftFlux=overloader.Hull.MaxFlux+5;
    CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false));
    Assert(overloader.IsOverloaded,"Overloader should enter overload");
    Assert(near.SoftFlux>17.0 && near.SoftFlux<18.5,$"Near ship (60u) should gain ~+18 SoftFlux, got {near.SoftFlux}");
    Assert(far.SoftFlux<1.0,$"Far ship (150u) should gain no SoftFlux, got {far.SoftFlux}");
    var emp=w.Impacts.FirstOrDefault(i=>i.Kind=="emp_discharge");
    Assert(emp!=null,"emp_discharge CombatImpact should be recorded");
    Assert(emp!.Radius==95 && emp.MaxTicks==12 && emp.RemainingTicks>=11 && emp.RemainingTicks<=12,$"emp_discharge impact should be Radius 95, 12 ticks, got Radius {emp.Radius} Remaining {emp.RemainingTicks}/{emp.MaxTicks}");
});

Test("P4 escort retreat order, player ship switch and reinforcement call work mid-battle",()=>{
    var w=CombatScenarios.ConvoyAmbush(42,CombatMode.Continuous);
    CombatEngine.IssueTeamOrder(w,0,FleetOrder.Retreat,includeFreighters:false);
    var escort=w.Ships.First(s=>s.Team==0 && s.Hull.Role=="fighter");
    Assert(CombatEngine.SwitchPlayerShip(w,escort.Id) && escort.IsPlayerControlled);
    CombatEngine.CallReinforcements(w,0,"interceptor",count:2,delayTicks:10);
    CombatEngine.Run(w,450);
    Assert(w.ReinforcementsArrived>=2,"Called reinforcements should arrive");
    Assert(w.Ships.Any(s=>s.Team==0 && s.Retreated),"Ordered escorts should be able to extract safely");
});

Test("Phase 47 TryCallPlayerQrf succeeds once, schedules 2x interceptor wave at Tick+45, and spawns them",()=>{
    var w=new CombatWorld{ ScenarioName="qrf-test", Mode=CombatMode.Continuous, Seed=1, RngState=1 };
    CombatEngine.SpawnShip(w,"Flagship",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    CombatEngine.SpawnShip(w,"Raider",1,"patrol_frigate",1200,0,Math.PI,FleetOrder.Attack);
    Assert(CombatEngine.TryCallPlayerQrf(w),"First QRF call should succeed");
    Assert(w.Team0QrfCalled,"Team0QrfCalled should be set");
    Assert(w.Reinforcements.Count==1 && w.Reinforcements[0].Team==0 && w.Reinforcements[0].HullId=="interceptor" && w.Reinforcements[0].Count==2 && w.Reinforcements[0].ArrivalTick==w.Tick+45 && !w.Reinforcements[0].Deployed,"QRF wave should be 2x interceptor at Tick+45, undeployed");
    Assert(!CombatEngine.TryCallPlayerQrf(w),"Second QRF call should be rejected");
    Assert(w.Reinforcements.Count==1,"Rejected call should not schedule another wave");
    for(int i=0;i<46;i++) CombatEngine.Step(w);
    Assert(w.Reinforcements[0].Deployed,"QRF wave should be deployed after 46 ticks");
    Assert(w.Ships.Count(s=>s.Team==0 && s.Hull.Id=="interceptor")==2,"Two Team-0 interceptors should have spawned");
});

Test("Phase 64 auto-retreat: crippled Team 0 escort retreats below 20% hull only when enabled",()=>{
    CombatWorld Mk(bool enabled){
        var w=new CombatWorld{ ScenarioName="auto-retreat-test", Mode=CombatMode.Continuous, Seed=1, RngState=1, Team0AutoRetreatCrippled=enabled };
        var escort=CombatEngine.SpawnShip(w,"Escort",0,"interceptor",0,0,0,FleetOrder.Attack);
        escort.HullHp = escort.Hull.MaxHull * 0.15;
        CombatEngine.SpawnShip(w,"Raider",1,"interceptor",600,0,Math.PI,FleetOrder.Attack);
        return w;
    }
    var on=Mk(true);
    var onEscort=on.Ships.First(s=>s.Name=="Escort");
    CombatEngine.Step(on);
    Assert(onEscort.Order==FleetOrder.Retreat,"Enabled escort at 15% hull should switch to Retreat");
    Assert(on.Events.Any(e=>e.Kind=="emergency_retreat" && e.Detail.Contains("Escort") && e.Detail.Contains("15%")),"Enabled escort should log emergency_retreat at 15%");
    var off=Mk(false);
    var offEscort=off.Ships.First(s=>s.Name=="Escort");
    CombatEngine.Step(off);
    Assert(offEscort.Order==FleetOrder.Attack,"Disabled escort at 15% hull should stay in Attack");
    Assert(!off.Events.Any(e=>e.Kind=="emergency_retreat"),"Disabled escort should not log emergency_retreat");
});

Test("Phase 26 rally point sets Hold, moves ships closer, and Attack clears it",()=>{
    var w=new CombatWorld{ ScenarioName="rally-test", Mode=CombatMode.Continuous, Seed=1, RngState=1 };
    var escort=CombatEngine.SpawnShip(w,"Escort",0,"patrol_frigate",0,0,0,FleetOrder.Attack);
    CombatEngine.SpawnShip(w,"Flagship",0,"patrol_frigate",-100,0,0,FleetOrder.Attack,isPlayer:true);
    CombatEngine.SpawnShip(w,"Raider",1,"patrol_frigate",600,0,Math.PI,FleetOrder.Attack);
    CombatEngine.SetTeamRallyPoint(w,0,300,200);
    Assert(w.Team0RallyX==300 && w.Team0RallyY==200,"Rally point should be stored");
    Assert(escort.Order==FleetOrder.Hold,"Non-player Team 0 ship should be set to Hold");
    Assert(w.Events.Any(e=>e.Kind=="rally_point"),"rally_point event should be logged");
    double before=Math.Sqrt((escort.X-300)*(escort.X-300)+(escort.Y-200)*(escort.Y-200));
    for(int i=0;i<60;i++) CombatEngine.Step(w);
    double after=Math.Sqrt((escort.X-300)*(escort.X-300)+(escort.Y-200)*(escort.Y-200));
    Assert(after<before,$"Escort should move closer to rally point: before={before:0.0} after={after:0.0}");
    CombatEngine.IssueTeamOrder(w,0,FleetOrder.Attack);
    Assert(!w.Team0RallyX.HasValue && !w.Team0RallyY.HasValue,"Attack order should clear rally point");
});

Test("P4 combat losses hand off destroyed cargo back to EconomyWorld with exact conservation",()=>{
    var econ=Scenarios.MinimalCycle(42);
    // Advance until hauler 0 is loaded with cargo
    for(int t=0;t<80 && econ.Haulers[0].CargoQty==0;t++) Simulator.Step(econ);
    Assert(econ.Haulers[0].CargoQty>0,"Hauler must be loaded before convoy ambush");
    int expectedCargo=econ.Haulers[0].CargoQty;
    var expectedKind=econ.Haulers[0].CargoKind!.Value;

    var battle=new CombatWorld{ ScenarioName="handoff", Mode=CombatMode.Arena, Seed=7, RngState=7 };
    var freight=CombatEngine.SpawnShip(battle,"MV Kestrel-1",0,"kestrel_freighter",0,0,0,FleetOrder.Hold,
        linkedHaulerId:0,cargoKind:expectedKind,cargoQty:expectedCargo);
    // Overwhelm unescorted freighter with 3 raider corvettes
    CombatEngine.SpawnShip(battle,"R1",1,"raider_corvette",120,0,Math.PI);
    CombatEngine.SpawnShip(battle,"R2",1,"raider_corvette",120,60,Math.PI);
    CombatEngine.SpawnShip(battle,"R3",1,"raider_corvette",120,-60,Math.PI);
    CombatEngine.Run(battle,500);
    Assert(!freight.Alive,"Unescorted freighter should be destroyed");

    int lost=CombatEngine.ApplyOutcomeToEconomy(battle,econ);
    Assert(lost==expectedCargo,$"Expected {expectedCargo} cargo lost in economy, got {lost}");
    Assert(econ.Inventory.DestroyedInTransit[expectedKind]==expectedCargo);
    Assert(econ.Haulers[0].CargoQty==0);
    EconomyChecks.Reconcile(econ);
});

Test("P4 combat handoff accounts cargo when linked hauler has not loaded yet and when unlinked",()=>{
    var econ=Scenarios.MinimalCycle(42);
    for(int t=0;t<200 && econ.Haulers[0].State!=HaulerState.HeadingToPickup;t++) Simulator.Step(econ);
    var h=econ.Haulers[0];
    Assert(h.ActiveContract!=null && !h.ActiveContract.PickedUp && h.CargoQty==0,$"Expected unpicked contract with empty hold, got {h.State} cargo={h.CargoQty}");
    var battle=new CombatWorld{ ScenarioName="handoff-unpicked", Mode=CombatMode.Arena, Seed=11, RngState=11 };
    var linked=CombatEngine.SpawnShip(battle,"MV Kestrel-1",0,"kestrel_freighter",0,0,0,FleetOrder.Hold,linkedHaulerId:0,cargoKind:Commodity.Ore,cargoQty:7);
    var unlinked=CombatEngine.SpawnShip(battle,"MV Stray",0,"kestrel_freighter",0,80,0,FleetOrder.Hold,cargoKind:Commodity.Metal,cargoQty:5);
    CombatEngine.SpawnShip(battle,"R1",1,"raider_corvette",120,0,Math.PI);
    CombatEngine.SpawnShip(battle,"R2",1,"raider_corvette",120,60,Math.PI);
    CombatEngine.SpawnShip(battle,"R3",1,"raider_corvette",120,-60,Math.PI);
    CombatEngine.Run(battle,500);
    Assert(!linked.Alive && !unlinked.Alive,"Both freighters should be destroyed");
    int lost=CombatEngine.ApplyOutcomeToEconomy(battle,econ);
    Assert(lost==12,$"Expected 12 cargo lost in economy, got {lost}");
    Assert(econ.Events.Count(e=>e.Kind=="CombatCargoLost")==2,"Unaccounted combat cargo should be recorded as events, not silently dropped");
    Assert(econ.Inventory.DestroyedInTransit[Commodity.Ore]==0 && econ.Inventory.DestroyedInTransit[Commodity.Metal]==0,"Phantom combat cargo must not enter the economy ledger");
    Assert(h.ActiveContract==null && h.State==HaulerState.Idle,"Unpicked contract should be released on interception");
    EconomyChecks.Reconcile(econ);
});

Test("Phase 89 escort Veteran/Ace promotion recorded in PromotedEscorts, idempotent on re-apply",()=>{
    var econ=Scenarios.MinimalCycle(42);
    var p=PlayerActions.EnablePlayer(econ,"Capt. Promo",startingCredits:4000);
    // Rank 0 (1 kill / 1 battle): +1 kill crosses to VETERAN (rank 1).
    var vet=new PlayerEscortShip{ Id=1, Name="Vigil", HullId="interceptor", Kills=1, BattlesSurvived=1 };
    // Rank 1 (4 kills): +1 kill crosses to ACE (rank 2).
    var ace=new PlayerEscortShip{ Id=2, Name="Bulwark", HullId="patrol_frigate", Kills=4, BattlesSurvived=1 };
    p.Escorts.Add(vet); p.Escorts.Add(ace);
    Assert(vet.VeteranRank==0 && ace.VeteranRank==1,"Pre-battle ranks should be REGULAR and VETERAN");
    var battle=new CombatWorld{ ScenarioName="promo-test", Mode=CombatMode.Arena, Seed=89, RngState=89 };
    var vetShip=CombatEngine.SpawnShip(battle,"Vigil",0,"interceptor",0,0,0,FleetOrder.Attack,linkedPlayerEscortId:1);
    var aceShip=CombatEngine.SpawnShip(battle,"Bulwark",0,"patrol_frigate",0,80,0,FleetOrder.Attack,linkedPlayerEscortId:2);
    vetShip.BattleKills=1; aceShip.BattleKills=1;
    CombatEngine.ApplyOutcomeToEconomy(battle,econ);
    Assert(vet.VeteranRank==1 && vet.VeteranLabel=="VETERAN","Vigil should promote to VETERAN");
    Assert(ace.VeteranRank==2 && ace.VeteranLabel=="ACE","Bulwark should promote to ACE");
    Assert(battle.PromotedEscorts.Count==2,$"Expected 2 promotions, got {battle.PromotedEscorts.Count}");
    Assert(battle.PromotedEscorts.Contains("Vigil → VETERAN"),"PromotedEscorts should contain Vigil → VETERAN");
    Assert(battle.PromotedEscorts.Contains("Bulwark → ACE"),"PromotedEscorts should contain Bulwark → ACE");
    Assert(CombatEngine.ApplyOutcomeToEconomy(battle,econ)==0,"Second ApplyOutcomeToEconomy should be a no-op");
    Assert(battle.PromotedEscorts.Count==2,"Second ApplyOutcomeToEconomy must not duplicate promotions");
});

Test("P4 45-ship and 120-ship fleet skirmish scalability and determinism",()=>{
    var o45=CombatEngine.Run(CombatScenarios.FleetSkirmish(42,45,CombatMode.Continuous),600);
    var o120=CombatEngine.Run(CombatScenarios.FleetSkirmish(42,120,CombatMode.Continuous),400);
    Assert(o45.Team0Started+o45.Team1Started==45 && o45.ShotsFired>200);
    Assert(o120.Team0Started+o120.Team1Started==120 && o120.ShotsFired>500);
});

Test("AI doctrines: CustomBattle assigns varied temperaments and echelon depth",()=>{
    var w=CombatScenarios.CustomBattle(42,CombatMode.Continuous,"patrol_frigate",
        new Dictionary<string,int>{["carrier_bastion"]=1,["cruiser_heavy"]=1,["interceptor"]=3},
        new Dictionary<string,int>{["cruiser_heavy"]=1,["interceptor"]=3});
    var doctrines=w.Ships.Where(s=>!s.IsPlayerControlled).Select(s=>s.Doctrine).Distinct().ToArray();
    Assert(doctrines.Length>=3,$"Expected >=3 distinct doctrines, got {doctrines.Length}");
    var carrier=w.Ships.First(s=>s.Hull.Id=="carrier_bastion");
    var fighter=w.Ships.First(s=>s.Hull.Id=="interceptor");
    Assert(carrier.X < fighter.X - 100,$"Carrier should anchor behind fighters (carrier x={carrier.X}, fighter x={fighter.X})");
    var w2=CombatScenarios.CustomBattle(42,CombatMode.Continuous,"patrol_frigate",
        new Dictionary<string,int>{["carrier_bastion"]=1,["cruiser_heavy"]=1,["interceptor"]=3},
        new Dictionary<string,int>{["cruiser_heavy"]=1,["interceptor"]=3});
    Assert(w.Ships.Select(s=>s.Doctrine).SequenceEqual(w2.Ships.Select(s=>s.Doctrine)),"Doctrine assignment should be deterministic");
});

Test("AI self-preservation: crippled Cautious ship breaks off, critical hull retreats",()=>{
    var w=new CombatWorld{ ScenarioName="doctrine-test", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var cautious=CombatEngine.SpawnShip(w,"Cautious",0,"patrol_frigate",0,0,0,FleetOrder.Attack);
    cautious.Doctrine=AiDoctrine.Cautious;
    CombatEngine.SpawnShip(w,"Foe",1,"raider_corvette",300,0,Math.PI,FleetOrder.Attack);
    cautious.HullHp=cautious.Hull.MaxHull*0.5; cautious.FrontShield=0; cautious.RearShield=0;
    CombatEngine.Step(w);
    Assert(w.Tick < cautious.BreakOffUntilTick || cautious.Vx < 0,$"Cautious ship should break off (BreakOffUntil={cautious.BreakOffUntilTick}, Vx={cautious.Vx})");
    cautious.HullHp=cautious.Hull.MaxHull*0.10;
    CombatEngine.Step(w);
    Assert(cautious.Order==FleetOrder.Retreat,$"Critical hull should convert to Retreat, got {cautious.Order}");
});

Test("AI doctrines: Sniper PickTarget prefers capital over nearer fighter",()=>{
    var w=new CombatWorld{ ScenarioName="sniper-test", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var sniper=CombatEngine.SpawnShip(w,"Sniper",0,"cruiser_heavy",0,0,0,FleetOrder.Attack);
    sniper.Doctrine=AiDoctrine.Sniper;
    CombatEngine.SpawnShip(w,"NearFighter",1,"interceptor",200,0,Math.PI,FleetOrder.Attack);
    var capital=CombatEngine.SpawnShip(w,"FarCapital",1,"carrier_bastion",500,0,Math.PI,FleetOrder.Attack);
    Assert(CombatEngine.PickTarget(w,sniper)==capital,"Sniper should prefer capital hull");
});

Test("Slice 2 doctrine differentiation: Aggressive cruiser closes closer than Cautious over 150 ticks",()=>{
    CombatWorld Make(AiDoctrine d){ var w=new CombatWorld{ScenarioName="slice2-doctrine",Mode=CombatMode.Continuous,Seed=42,RngState=42}; var a=CombatEngine.SpawnShip(w,"Attacker",0,"cruiser_heavy",0,0,0,FleetOrder.Attack); a.Doctrine=d; CombatEngine.SpawnShip(w,"Target",1,"cruiser_heavy",800,0,Math.PI,FleetOrder.Hold); return w; }
    var agg=Make(AiDoctrine.Aggressive); var caut=Make(AiDoctrine.Cautious);
    for(int i=0;i<150;i++){ CombatEngine.Step(agg); CombatEngine.Step(caut); }
    double dAgg=Math.Sqrt(Math.Pow(agg.Ships[1].X-agg.Ships[0].X,2)+Math.Pow(agg.Ships[1].Y-agg.Ships[0].Y,2));
    double dCaut=Math.Sqrt(Math.Pow(caut.Ships[1].X-caut.Ships[0].X,2)+Math.Pow(caut.Ships[1].Y-caut.Ships[0].Y,2));
    Assert(dAgg < dCaut - 20, $"Aggressive should end closer than Cautious (agg={dAgg:0.0}, caut={dCaut:0.0})");
    Assert(agg.Ships.All(s=>double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.Angle)),"no NaN state in doctrine runs");
});
Test("Slice 2 target stickiness: current target retained, critical closer threat switches",()=>{
    var w=new CombatWorld{ScenarioName="slice2-sticky",Mode=CombatMode.Arena,Seed=1,RngState=1};
    var hunter=CombatEngine.SpawnShip(w,"Hunter",0,"destroyer_lancer",0,0,0,FleetOrder.Attack);
    var current=CombatEngine.SpawnShip(w,"Current",1,"patrol_frigate",400,0,Math.PI,FleetOrder.Hold);
    var nearer=CombatEngine.SpawnShip(w,"Nearer",1,"interceptor",350,0,Math.PI,FleetOrder.Hold);
    hunter.AiTargetId=current.Id;
    Assert(CombatEngine.PickTarget(w,hunter)==current,"sticky target retained over slightly nearer fighter");
    nearer.X=120; // much closer critical threat: distance advantage > stickiness bonus
    Assert(CombatEngine.PickTarget(w,hunter)==nearer,"closer critical threat overrides stickiness");
    Assert(w.Ships.All(s=>double.IsFinite(s.X)&&double.IsFinite(s.Y)),"no NaN state after stickiness picks");
});
Test("Slice 2 echelon: carrier/cruiser stay behind forward screen in CapitalFleetBattle",()=>{
    var w=CombatScenarios.CapitalFleetBattle(42);
    for(int i=0;i<45;i++) CombatEngine.Step(w);
    var carrier=w.Ships.First(s=>s.Team==0 && s.Hull.Role=="carrier");
    var screen=w.Ships.Where(s=>s.Team==0 && s.Alive && !s.Retreated && s.Hull.Role is "fighter" or "frigate").ToArray();
    Assert(screen.Length>0,"forward screen present at tick 45");
    Assert(carrier.X < screen.Average(s=>s.X) - 40, $"carrier behind screen at tick 45 (carrier x={carrier.X:0.0}, screen avg x={screen.Average(s=>s.X):0.0})");
    Assert(w.Ships.All(s=>double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.Angle)),"no NaN state at tick 45");
});
Test("Slice 14 damage-type multipliers match Starsector shield/armor triangle",()=>{
    Assert(CombatEngine.ShieldMultiplier(DamageType.Kinetic)==2.0 && CombatEngine.ArmorMultiplier(DamageType.Kinetic)==0.5,"Kinetic 2.0 shield / 0.5 armor");
    Assert(CombatEngine.ShieldMultiplier(DamageType.HighExplosive)==0.5 && CombatEngine.ArmorMultiplier(DamageType.HighExplosive)==2.0,"HE 0.5 shield / 2.0 armor");
    Assert(CombatEngine.ShieldMultiplier(DamageType.Energy)==1.0 && CombatEngine.ArmorMultiplier(DamageType.Energy)==1.0,"Energy 1.0 / 1.0");
    Assert(CombatEngine.ShieldMultiplier(DamageType.Fragmentation)==0.25 && CombatEngine.ArmorMultiplier(DamageType.Fragmentation)==0.25,"Fragmentation 0.25 / 0.25");
    Assert(new Projectile{ Id=1, Team=1, SourceShipId=99, Kind="ballistic", X=0, Y=0, Vx=0, Vy=0, Damage=1 }.DamageType==DamageType.Energy,"Projectile defaults to Energy");
    Assert(new HardpointDef("Test",0,0,0,0,"ballistic",1,100,100,1,1).DamageType==DamageType.Energy,"HardpointDef defaults to Energy");
});

Test("Phase 83 IsInRearFlankArc: behind heading true, ahead/abeam false",()=>{
    var w=new CombatWorld{ ScenarioName="flank-arc", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var target=CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",0,0,0,FleetOrder.Hold);
    var behind=CombatEngine.SpawnShip(w,"Behind",0,"patrol_frigate",-100,0,0,FleetOrder.Hold);
    var ahead=CombatEngine.SpawnShip(w,"Ahead",0,"patrol_frigate",100,0,0,FleetOrder.Hold);
    var abeam=CombatEngine.SpawnShip(w,"Abeam",0,"patrol_frigate",0,100,0,FleetOrder.Hold);
    Assert(CombatEngine.IsInRearFlankArc(behind,target),"Attacker directly behind (+pi) is in the rear flank arc");
    Assert(!CombatEngine.IsInRearFlankArc(ahead,target),"Attacker directly ahead (0) is not in the rear flank arc");
    Assert(!CombatEngine.IsInRearFlankArc(abeam,target),"Attacker abeam (+pi/2) is not in the rear flank arc");
});

Test("Slice 14 Kinetic deals 2x shield damage and hard flux vs Energy, HE deals 0.5x",()=>{
    (double front,double hard) HitShield(DamageType type){
        var w=new CombatWorld{ ScenarioName="dt-shield", Mode=CombatMode.Arena, Seed=1, RngState=1 };
        var ship=CombatEngine.SpawnShip(w,"Target",0,"patrol_frigate",0,0,0,FleetOrder.Hold);
        ship.ShieldFocus=ShieldFocus.Front; ship.FrontShield=66.5; ship.RearShield=28.5; ship.HardFlux=0; ship.SoftFlux=0; ship.ShieldsUp=true;
        w.Projectiles.Add(new Projectile{ Id=1, Team=1, SourceShipId=99, Kind="ballistic", X=10, Y=0, Vx=-100, Vy=0, Damage=25, Radius=4, RemainingTicks=10, DamageType=type });
        CombatEngine.Step(w);
        return (ship.FrontShield, ship.HardFlux);
    }
    var kin=HitShield(DamageType.Kinetic); var en=HitShield(DamageType.Energy); var he=HitShield(DamageType.HighExplosive);
    Assert(Math.Abs(kin.front-16.5)<0.01 && Math.Abs(kin.hard-50)<0.01,$"Kinetic shield 66.5->16.5, hard flux 50, got {kin.front}/{kin.hard}");
    Assert(Math.Abs(en.front-41.5)<0.01 && Math.Abs(en.hard-25)<0.01,$"Energy shield 66.5->41.5, hard flux 25, got {en.front}/{en.hard}");
    Assert(Math.Abs(he.front-54)<0.01 && Math.Abs(he.hard-12.5)<0.01,$"HE shield 66.5->54, hard flux 12.5, got {he.front}/{he.hard}");
    Assert(66.5-kin.front==2*(66.5-en.front) && kin.hard==2*en.hard,"Kinetic is exactly 2x Energy vs shields");
});

Test("Slice 14 HE strips armor far faster than Kinetic (0.5x armor multiplier)",()=>{
    (double armor,double hull) HitArmor(DamageType type,double damage){
        var w=new CombatWorld{ ScenarioName="dt-armor", Mode=CombatMode.Arena, Seed=1, RngState=1 };
        var ship=CombatEngine.SpawnShip(w,"Target",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
        ship.ShieldsUp=false; ship.Armor=110; ship.HullHp=190;
        w.Projectiles.Add(new Projectile{ Id=1, Team=1, SourceShipId=99, Kind="ballistic", X=10, Y=0, Vx=-100, Vy=0, Damage=damage, Radius=4, RemainingTicks=10, DamageType=type });
        CombatEngine.Step(w);
        return (ship.Armor, ship.HullHp);
    }
    var kin=HitArmor(DamageType.Kinetic,20); var he=HitArmor(DamageType.HighExplosive,20);
    double kinLoss=110-kin.armor, heLoss=110-he.armor;
    Assert(Math.Abs(kinLoss-3.773)<0.01,$"Kinetic armor loss ~3.77, got {kinLoss}");
    Assert(Math.Abs(heLoss-28.318)<0.01,$"HE armor loss ~28.32, got {heLoss}");
    Assert(heLoss>5*kinLoss && kin.hull==190 && he.hull==190,"HE strips armor >5x faster; neither penetrates to hull");
});

Test("Slice 14 heavy armor resists light Kinetic far more than heavy HE",()=>{
    (double armor,double hull) HitArmor(DamageType type,double damage){
        var w=new CombatWorld{ ScenarioName="dt-heavy", Mode=CombatMode.Arena, Seed=1, RngState=1 };
        var ship=CombatEngine.SpawnShip(w,"Target",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
        ship.ShieldsUp=false; ship.Armor=200; ship.HullHp=190;
        w.Projectiles.Add(new Projectile{ Id=1, Team=1, SourceShipId=99, Kind="ballistic", X=10, Y=0, Vx=-100, Vy=0, Damage=damage, Radius=4, RemainingTicks=10, DamageType=type });
        CombatEngine.Step(w);
        return (ship.Armor, ship.HullHp);
    }
    var kin=HitArmor(DamageType.Kinetic,10); var he=HitArmor(DamageType.HighExplosive,40);
    Assert(200-kin.armor<1,$"Light Kinetic barely dents heavy armor, loss {200-kin.armor}");
    Assert(200-he.armor>50 && 200-he.armor>20*(200-kin.armor),$"Heavy HE strips heavy armor, loss {200-he.armor}");
    Assert(kin.hull==190 && he.hull==190,"Armor reduction keeps both hits off the hull");
});

Test("Slice 14 hull hardpoints carry authentic damage types and firing propagates them",()=>{
    Assert(HullCatalog.Interceptor.Hardpoints.All(h=>h.DamageType==DamageType.Kinetic),"Interceptor autocannons are Kinetic");
    Assert(HullCatalog.PatrolFrigate.Hardpoints.Any(h=>h.DamageType==DamageType.Fragmentation),"Patrol PD is Fragmentation");
    Assert(HullCatalog.RaiderCorvette.Hardpoints.Any(h=>h.DamageType==DamageType.HighExplosive),"Raider missiles are HE");
    Assert(HullCatalog.RaiderCorvette.Hardpoints.Any(h=>h.DamageType==DamageType.Energy),"Raider plasma is Energy");
    var w=new CombatWorld{ ScenarioName="dt-propagate", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    CombatEngine.SpawnShip(w,"Shooter",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:true));
    Assert(w.Projectiles.Any(p=>p.DamageType==DamageType.Kinetic),"Fired projectiles inherit turret DamageType");
});

Test("Slice 28 Fragmentation PD intercepts incoming missile; ship without PD takes the hit",()=>{
    var w=new CombatWorld{ ScenarioName="pd-intercept", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var pdShip=CombatEngine.SpawnShip(w,"PD",0,"patrol_frigate",0,0,0,FleetOrder.Hold);
    pdShip.ShieldsUp=false;
    double hullBefore=pdShip.HullHp, armorBefore=pdShip.Armor, frontBefore=pdShip.FrontShield, rearBefore=pdShip.RearShield;
    var missile=new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="missile", X=100, Y=0, Vx=-100, Vy=0, Damage=36, DamageType=DamageType.HighExplosive, Radius=4.5, RemainingTicks=30 };
    w.Projectiles.Add(missile);
    for(int i=0;i<12 && w.MissilesIntercepted==0;i++) CombatEngine.Step(w);
    Assert(w.MissilesIntercepted>=1,$"PD should intercept missile, got {w.MissilesIntercepted}");
    Assert(!missile.Active,"Intercepted missile should be deactivated");
    Assert(pdShip.HullHp==hullBefore && pdShip.Armor==armorBefore && pdShip.FrontShield==frontBefore && pdShip.RearShield==rearBefore,"PD ship should take 0 damage");
    var w2=new CombatWorld{ ScenarioName="pd-control", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var bare=CombatEngine.SpawnShip(w2,"Bare",0,"interceptor",0,0,0,FleetOrder.Hold);
    bare.ShieldsUp=false; bare.HardFlux=100; // keep AI from re-raising shields before the hit
    double bareHull=bare.HullHp;
    w2.Projectiles.Add(new Projectile{ Id=w2.NextProjectileId++, Team=1, SourceShipId=99, Kind="missile", X=10, Y=0, Vx=-100, Vy=0, Damage=36, DamageType=DamageType.HighExplosive, Radius=4.5, RemainingTicks=30 });
    CombatEngine.Step(w2);
    Assert(w2.MissilesIntercepted==0,"Ship without PD should not intercept");
    Assert(bare.HullHp<bareHull,$"Ship without PD should take missile damage, hull {bareHull}->{bare.HullHp}");
});

Test("Phase 2 BeamLance spawns ActiveBeam and deals deterministic damage",()=>{
    var w=new CombatWorld{ ScenarioName="beam-lance", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    CombatEngine.SpawnShip(w,"Lancer",0,"raider_corvette",0,0,0,FleetOrder.Hold);
    var target=CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",200,0,Math.PI,FleetOrder.Hold);
    double shieldBefore=target.FrontShield+target.RearShield;
    bool sawBeam=false, sawHit=false;
    for(int i=0;i<30;i++){ CombatEngine.Step(w); sawBeam|=w.Beams.Any(b=>b.Archetype==WeaponArchetype.BeamLance); sawHit|=w.Beams.Any(b=>b.HitTarget); }
    Assert(sawBeam,"BeamLance should spawn an ActiveBeam");
    Assert(sawHit,"BeamLance should hit the in-range target");
    Assert(target.FrontShield+target.RearShield<shieldBefore || target.Armor<110 || target.HullHp<190,"BeamLance should deal damage");
    Assert(w.TotalDamageDealt>0,"BeamLance damage counted");
});

Test("Phase 29 projectile blocked by asteroid does not damage ship behind cover",()=>{
    var w=new CombatWorld{ ScenarioName="asteroid-proj", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var target=CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",200,0,Math.PI,FleetOrder.Hold);
    w.Obstacles.Add(new CombatObstacle{ Id=0, X=100, Y=0, Radius=30, Seed=7 });
    double shieldBefore=target.FrontShield+target.RearShield;
    w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=0, SourceShipId=99, Kind="ballistic", X=50, Y=0, Vx=600, Vy=0, Damage=40, DamageType=DamageType.Kinetic, Radius=2.8, RemainingTicks=30, Archetype=WeaponArchetype.Autocannon });
    CombatEngine.Step(w);
    Assert(w.Projectiles.All(p=>!p.Active),"Projectile hitting asteroid should be deactivated/removed");
    Assert(w.Impacts.Any(i=>i.Kind=="asteroid_hit" && i.Radius==10 && i.RemainingTicks>=7 && i.MaxTicks==8),"Asteroid hit should record asteroid_hit impact");
    Assert(target.FrontShield+target.RearShield==shieldBefore && target.HullHp==target.Hull.MaxHull,"Ship behind asteroid cover should take no damage");
});

Test("Phase 70 asteroid HP shatters and projectiles pass through cleared space",()=>{
    var w=new CombatWorld{ ScenarioName="asteroid-shatter", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var target=CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",200,0,Math.PI,FleetOrder.Hold);
    target.Turrets=[];
    var obs=new CombatObstacle{ Id=0, X=100, Y=0, Radius=30, Seed=7, MaxHp=100, Hp=100 };
    w.Obstacles.Add(obs);
    w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=0, SourceShipId=99, Kind="ballistic", X=50, Y=0, Vx=600, Vy=0, Damage=40, DamageType=DamageType.Kinetic, Radius=2.8, RemainingTicks=30, Archetype=WeaponArchetype.Autocannon });
    for(int i=0;i<5;i++) CombatEngine.Step(w);
    Assert(obs.Hp==60 && !obs.Destroyed,$"Projectile should reduce asteroid Hp to 60, got {obs.Hp}");
    w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=0, SourceShipId=99, Kind="ballistic", X=50, Y=0, Vx=600, Vy=0, Damage=70, DamageType=DamageType.Kinetic, Radius=2.8, RemainingTicks=30, Archetype=WeaponArchetype.Autocannon });
    for(int i=0;i<5;i++) CombatEngine.Step(w);
    Assert(obs.Destroyed && obs.Hp<=0,"Asteroid should shatter when Hp <= 0");
    Assert(w.Impacts.Any(i=>i.Kind=="asteroid_shatter" && i.Radius==obs.Radius*1.4 && i.RemainingTicks<=14 && i.MaxTicks==14),"Shatter should record asteroid_shatter impact");
    Assert(w.Events.Any(e=>e.Kind=="asteroid_shattered"),"Shatter should log asteroid_shattered event");
    double hullBefore=target.HullHp;
    w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=0, SourceShipId=99, Kind="ballistic", X=50, Y=0, Vx=600, Vy=0, Damage=40, DamageType=DamageType.Kinetic, Radius=2.8, RemainingTicks=30, Archetype=WeaponArchetype.Autocannon });
    for(int i=0;i<10;i++) CombatEngine.Step(w);
    Assert(target.HullHp<hullBefore || target.FrontShield+target.RearShield<target.Hull.MaxShield,"Projectile should pass through shattered asteroid and hit target");
});

Test("Phase 29 BeamLance blocked by asteroid terminates at surface with 0 damage behind cover",()=>{
    var w=new CombatWorld{ ScenarioName="asteroid-beam", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    CombatEngine.SpawnShip(w,"Lancer",0,"raider_corvette",0,0,0,FleetOrder.Hold);
    var target=CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",200,0,Math.PI,FleetOrder.Hold);
    w.Obstacles.Add(new CombatObstacle{ Id=0, X=100, Y=0, Radius=30, Seed=7 });
    double shieldBefore=target.FrontShield+target.RearShield;
    bool sawBlockedBeam=false;
    for(int i=0;i<30;i++){ CombatEngine.Step(w); sawBlockedBeam|=w.Beams.Any(b=>b.Archetype==WeaponArchetype.BeamLance && !b.HitTarget && b.EndX>60 && b.EndX<80); }
    Assert(sawBlockedBeam,"BeamLance should terminate at asteroid surface (~70) without hitting target");
    Assert(w.Impacts.Any(i=>i.Kind=="asteroid_hit"),"Blocked beam should record asteroid_hit impact");
    Assert(target.FrontShield+target.RearShield==shieldBefore && target.HullHp==target.Hull.MaxHull,"Ship shielded behind asteroid should take 0 damage");
});

Test("Phase 29 ship colliding with asteroid is pushed cleanly outside",()=>{
    var w=new CombatWorld{ ScenarioName="asteroid-ship", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var ship=CombatEngine.SpawnShip(w,"Ship",0,"patrol_frigate",20,0,0,FleetOrder.Hold);
    w.Obstacles.Add(new CombatObstacle{ Id=0, X=0, Y=0, Radius=30, Seed=7 });
    CombatEngine.Step(w);
    double d=Math.Sqrt(ship.X*ship.X+ship.Y*ship.Y);
    Assert(d>=30+ship.Hull.Radius-1e-6,$"Ship should be pushed outside asteroid (dist {d} < {30+ship.Hull.Radius})");
});

Test("Phase 29 scenarios spawn deterministic asteroid fields with clearances",()=>{
    Assert(CombatScenarios.ConvoyAmbush(42).Obstacles.Count==4,"ConvoyAmbush should have 4 asteroids");
    Assert(CombatScenarios.CapitalFleetBattle(42).Obstacles.Count==6,"CapitalFleetBattle should have 6 asteroids");
    Assert(CombatScenarios.DestroyerWolfpack(42).Obstacles.Count==5,"DestroyerWolfpack should have 5 asteroids");
    Assert(CombatScenarios.FrigateDuel(42).Obstacles.Count==4,"FrigateDuel should have 4 asteroids");
    foreach(var w in new[]{CombatScenarios.ConvoyAmbush(42),CombatScenarios.CapitalFleetBattle(42),CombatScenarios.DestroyerWolfpack(42),CombatScenarios.FrigateDuel(42)}){
        foreach(var o in w.Obstacles){
            Assert(o.Radius>=28 && o.Radius<=58,$"Asteroid radius {o.Radius} should be 28..58");
            Assert(Math.Sqrt(o.X*o.X+o.Y*o.Y)<=0.72*w.BoundaryRadius+1e-6,"Asteroid should be inside 0.72*BoundaryRadius");
            foreach(var s in w.Ships) Assert(Math.Sqrt((o.X-s.X)*(o.X-s.X)+(o.Y-s.Y)*(o.Y-s.Y))>=110-1e-6,"Asteroid should be >=110u from ships");
        }
        for(int i=0;i<w.Obstacles.Count;i++) for(int j=i+1;j<w.Obstacles.Count;j++)
            Assert(Math.Sqrt((w.Obstacles[i].X-w.Obstacles[j].X)*(w.Obstacles[i].X-w.Obstacles[j].X)+(w.Obstacles[i].Y-w.Obstacles[j].Y)*(w.Obstacles[i].Y-w.Obstacles[j].Y))>=120-1e-6,"Asteroids should be >=120u apart");
    }
    Assert(string.Join(",",CombatScenarios.CapitalFleetBattle(42).Obstacles.Select(o=>$"{o.X:0.###},{o.Y:0.###},{o.Radius:0.###}"))==string.Join(",",CombatScenarios.CapitalFleetBattle(42).Obstacles.Select(o=>$"{o.X:0.###},{o.Y:0.###},{o.Radius:0.###}")),"Asteroid field should be deterministic");
});

Test("Phase 7 FlakCannon airburst intercepts nearby hostile missiles and records flak_burst",()=>{
    var w=new CombatWorld{ ScenarioName="flak", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    CombatEngine.SpawnShip(w,"Shooter",0,"interceptor",0,0,0,FleetOrder.Hold);
    var target=CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",120,0,Math.PI,FleetOrder.Hold);
    target.ShieldsUp=false; target.HardFlux=100;
    double hullBefore=target.HullHp;
    w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="missile", X=110, Y=0, Vx=-100, Vy=0, Damage=36, DamageType=DamageType.HighExplosive, Radius=4.5, RemainingTicks=30, Archetype=WeaponArchetype.MissileSalvo, SplashRadius=24, BaseSpeed=300 });
    w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=0, SourceShipId=1, Kind="pd", X=100, Y=0, Vx=100, Vy=0, Damage=14, DamageType=DamageType.Fragmentation, Radius=2.8, RemainingTicks=30, Archetype=WeaponArchetype.FlakCannon, SplashRadius=36 });
    CombatEngine.Step(w);
    Assert(w.Impacts.Any(i=>i.Kind=="flak_burst" && i.DamageType==DamageType.Fragmentation && i.Radius>=32),"Flak airburst should record a flak_burst impact");
    Assert(w.MissilesIntercepted>=1,"Flak airburst should intercept the nearby hostile missile");
    Assert(target.HullHp<hullBefore || target.Armor<110,"Flak airburst should damage opposing ship within splash radius");
});

Test("Phase 7 ActiveBeam tracks moving source ship turret position",()=>{
    var w=new CombatWorld{ ScenarioName="beam-track", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var shooter=CombatEngine.SpawnShip(w,"Lancer",0,"raider_corvette",0,0,0,FleetOrder.Hold);
    CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",200,0,Math.PI,FleetOrder.Hold);
    CombatEngine.Step(w);
    var beam=w.Beams.FirstOrDefault(b=>b.Archetype==WeaponArchetype.BeamLance);
    Assert(beam!=null,"BeamLance should spawn an ActiveBeam");
    double startX0=beam!.StartX, startY0=beam.StartY;
    shooter.X+=50; shooter.Y+=30;
    CombatEngine.Step(w);
    var tracked=w.Beams.FirstOrDefault(b=>b.Archetype==WeaponArchetype.BeamLance);
    if(tracked is not { } trackedBeam) throw new Exception("Beam should persist after source ship moves");
    Assert(Math.Abs(trackedBeam.StartX-(startX0+50))<3.0 && Math.Abs(trackedBeam.StartY-(startY0+30))<3.0,$"Beam start should track turret (was {startX0},{startY0} now {trackedBeam.StartX},{trackedBeam.StartY})");
});

Test("Phase 7 CapitalFleetBattle(42) is deterministic with identical OutcomeHash",()=>{
    var w=CombatScenarios.CapitalFleetBattle(42);
    Assert(w.Ships.Count==12,$"CapitalFleetBattle should field 12 ships, got {w.Ships.Count}");
    Assert(w.Ships.Count(s=>s.Team==0)==6 && w.Ships.Count(s=>s.Team==1)==6,"CapitalFleetBattle should be 6v6");
    Assert(w.Ships.Any(s=>s.Hull.Id=="carrier_bastion" && s.IsPlayerControlled),"BastionCarrier flagship should be player-controlled");
    var o1=CombatEngine.Run(CombatScenarios.CapitalFleetBattle(42),600);
    var o2=CombatEngine.Run(CombatScenarios.CapitalFleetBattle(42),600);
    Assert(o1.OutcomeHash==o2.OutcomeHash,$"CapitalFleetBattle replay mismatch {o1.OutcomeHash} vs {o2.OutcomeHash}");
});

Test("Phase 13 DestroyerWolfpack(42) is deterministic with identical OutcomeHash",()=>{
    var w=CombatScenarios.DestroyerWolfpack(42);
    Assert(w.Ships.Count==11,$"DestroyerWolfpack should field 11 ships, got {w.Ships.Count}");
    Assert(w.Ships.Count(s=>s.Team==0)==5 && w.Ships.Count(s=>s.Team==1)==6,"DestroyerWolfpack should be 5v6");
    Assert(w.Ships.Any(s=>s.Hull.Id=="destroyer_lancer" && s.IsPlayerControlled),"DestroyerWolfpack flagship should be player-controlled Lancer");
    var o1=CombatEngine.Run(CombatScenarios.DestroyerWolfpack(42),600);
    var o2=CombatEngine.Run(CombatScenarios.DestroyerWolfpack(42),600);
    Assert(o1.OutcomeHash==o2.OutcomeHash,$"DestroyerWolfpack replay mismatch {o1.OutcomeHash} vs {o2.OutcomeHash}");
});

Test("Phase 40 BastionSiege(42) spawns 8 asteroids, 5v4, deterministic, no NaN",()=>{
    var w=CombatScenarios.BastionSiege(42);
    Assert(w.Obstacles.Count==8,$"BastionSiege should have 8 asteroids, got {w.Obstacles.Count}");
    Assert(w.Ships.Count==9,$"BastionSiege should field 9 ships, got {w.Ships.Count}");
    Assert(w.Ships.Count(s=>s.Team==0)==5 && w.Ships.Count(s=>s.Team==1)==4,"BastionSiege should be 5v4");
    Assert(w.Ships.Any(s=>s.Team==1 && s.Hull.Id=="carrier_bastion"),"BastionSiege hostile force should include a carrier_bastion");
    Assert(w.Ships.Any(s=>s.Team==0 && s.Hull.Id=="destroyer_lancer" && s.IsPlayerControlled),"BastionSiege flagship should be player-controlled Lancer");
    var w1=CombatScenarios.BastionSiege(42); var o1=CombatEngine.Run(w1,600);
    var w2=CombatScenarios.BastionSiege(42); var o2=CombatEngine.Run(w2,600);
    Assert(o1.OutcomeHash==o2.OutcomeHash,$"BastionSiege replay mismatch {o1.OutcomeHash} vs {o2.OutcomeHash}");
    foreach(var s in w1.Ships) Assert(double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.Vx)&&double.IsFinite(s.Vy)&&double.IsFinite(s.Angle)&&double.IsFinite(s.HullHp)&&double.IsFinite(s.FrontShield)&&double.IsFinite(s.RearShield),"BastionSiege ship should have no NaN/non-finite state");
    foreach(var pr in w1.Projectiles) Assert(double.IsFinite(pr.X)&&double.IsFinite(pr.Y)&&double.IsFinite(pr.Vx)&&double.IsFinite(pr.Vy),"BastionSiege projectile should have no NaN/non-finite state");
    var routed=CombatScenarios.CreateById("bastion_siege",42,CombatMode.Continuous);
    Assert(routed.ScenarioName=="bastion-siege" && routed.Ships.Count==9 && routed.Obstacles.Count==8,"CreateById(bastion_siege) should route to BastionSiege");
    var routedArena=CombatScenarios.CreateById("bastion_siege",42,CombatMode.Arena);
    Assert(routedArena.Mode==CombatMode.Arena && routedArena.BoundaryRadius==1500,"CreateById(bastion_siege, Arena) should honour arena mode");
});

Test("Phase 77 AsteroidAmbush via CreateById: 12 asteroids, 4v4, no tick-0 overlap, 120 ticks finite with damage",()=>{
    var w=CombatScenarios.CreateById("asteroid_ambush",42,CombatMode.Continuous);
    Assert(w.ScenarioName=="asteroid-ambush" && w.Mode==CombatMode.Continuous && w.Seed==42,"AsteroidAmbush should carry name/mode/seed");
    Assert(w.Obstacles.Count==12,$"AsteroidAmbush should have 12 asteroids, got {w.Obstacles.Count}");
    Assert(w.Obstacles.All(o=>o.Radius>=24 && o.Radius<=46 && Math.Abs(o.X)<=280 && Math.Abs(o.Y)<=220),"Asteroids should be radii 24..46 within X -280..280, Y -220..220");
    Assert(w.Ships.Count==8 && w.Ships.Count(s=>s.Team==0)==4 && w.Ships.Count(s=>s.Team==1)==4,"AsteroidAmbush should be 4v4");
    Assert(w.Ships.Any(s=>s.Team==0 && s.IsPlayerControlled),"AsteroidAmbush should have a player-controlled ship");
    foreach(var s in w.Ships) foreach(var o in w.Obstacles){
        double dx=s.X-o.X, dy=s.Y-o.Y;
        Assert(dx*dx+dy*dy > (o.Radius + s.Hull.Radius) * (o.Radius + s.Hull.Radius), $"Ship {s.Name} overlaps asteroid {o.Id} at tick 0");
    }
    for(int i=0;i<120;i++) CombatEngine.Step(w);
    Assert(w.Tick==120,$"AsteroidAmbush should complete 120 ticks, got {w.Tick}");
    foreach(var s in w.Ships) Assert(double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.Vx)&&double.IsFinite(s.Vy)&&double.IsFinite(s.Angle)&&double.IsFinite(s.HullHp)&&double.IsFinite(s.FrontShield)&&double.IsFinite(s.RearShield),"AsteroidAmbush ship should have finite state after 120 ticks");
    Assert(w.TotalDamageDealt>0,$"AsteroidAmbush should deal damage in 120 ticks, got {w.TotalDamageDealt}");
    Assert(w.Ships.Any(s=>s.BattleDamageDealt>0),"AsteroidAmbush should have a ship with BattleDamageDealt>0");
});

Test("Phase 13 FrigateDuel(42) is deterministic with identical OutcomeHash",()=>{
    var w=CombatScenarios.FrigateDuel(42);
    Assert(w.Mode==CombatMode.Arena && w.BoundaryRadius==1400,"FrigateDuel should be a bounded arena of radius 1400");
    Assert(w.Ships.Count==4 && w.Ships.Count(s=>s.Team==0)==2 && w.Ships.Count(s=>s.Team==1)==2,"FrigateDuel should be 2v2");
    var o1=CombatEngine.Run(CombatScenarios.FrigateDuel(42),600);
    var o2=CombatEngine.Run(CombatScenarios.FrigateDuel(42),600);
    Assert(o1.OutcomeHash==o2.OutcomeHash,$"FrigateDuel replay mismatch {o1.OutcomeHash} vs {o2.OutcomeHash}");
});

Test("Phase 18 multi-scenario combat stress: all 4 scenarios x Continuous/Arena, 2400 ticks, finite state, shots/damage, deterministic",()=>{
    string[] ids=["convoy_ambush","capital_fleet","destroyer_wolfpack","frigate_duel"];
    foreach(var id in ids) foreach(var mode in new[]{CombatMode.Continuous,CombatMode.Arena}){
        var w=CombatScenarios.CreateById(id,42,mode);
        Assert(w.Mode==mode,$"{id}/{mode} should honour mode");
        var o1=CombatEngine.Run(w,2400);
        Assert(o1.ShotsFired>0,$"{id}/{mode} should fire shots, got {o1.ShotsFired}");
        Assert(o1.TotalDamageDealt>0,$"{id}/{mode} should deal damage, got {o1.TotalDamageDealt}");
        foreach(var s in w.Ships){
            Assert(double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.Vx)&&double.IsFinite(s.Vy)&&double.IsFinite(s.Angle), $"{id}/{mode} ship {s.Name} has non-finite position/velocity/angle");
            Assert(double.IsFinite(s.FrontShield)&&double.IsFinite(s.RearShield)&&double.IsFinite(s.Armor)&&double.IsFinite(s.HullHp)&&double.IsFinite(s.SoftFlux)&&double.IsFinite(s.HardFlux), $"{id}/{mode} ship {s.Name} has non-finite shield/armor/hull/flux");
        }
        foreach(var pr in w.Projectiles)
            Assert(double.IsFinite(pr.X)&&double.IsFinite(pr.Y)&&double.IsFinite(pr.Vx)&&double.IsFinite(pr.Vy), $"{id}/{mode} projectile {pr.Id} has non-finite position/velocity");
        Assert(double.IsFinite(w.TotalDamageDealt), $"{id}/{mode} TotalDamageDealt should be finite");
        var o2=CombatEngine.Run(CombatScenarios.CreateById(id,42,mode),2400);
        Assert(o1.OutcomeHash==o2.OutcomeHash,$"{id}/{mode} replay mismatch {o1.OutcomeHash} vs {o2.OutcomeHash}");
    }
});

Test("Phase 13 CreateById capital_fleet overrides player flagship hull",()=>{
    var w=CombatScenarios.CreateById("capital_fleet", 42, CombatMode.Arena, "destroyer_lancer");
    Assert(w.Mode==CombatMode.Arena,"CreateById should honour CombatMode.Arena");
    var pl=w.Ships.FirstOrDefault(s=>s.IsPlayerControlled);
    Assert(pl!=null,"CreateById capital_fleet should have a player-controlled ship");
    Assert(pl!.Hull.Id=="destroyer_lancer","Player flagship hull should be overridden to destroyer_lancer");
    Assert(pl.Turrets.Length==4,$"destroyer_lancer flagship should have 4 turrets, got {pl.Turrets.Length}");
    Assert(pl.HullHp==HullCatalog.LancerDestroyer.MaxHull && pl.Armor==HullCatalog.LancerDestroyer.MaxArmor && pl.FrontShield+pl.RearShield==HullCatalog.LancerDestroyer.MaxShield,"Overridden flagship should use Lancer shields/armor/hull");
});

Test("Phase 2 PointDefense intercept spawns PD beam and pd_intercept impact",()=>{
    var w=new CombatWorld{ ScenarioName="pd-beam", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    CombatEngine.SpawnShip(w,"PD",0,"patrol_frigate",0,0,0,FleetOrder.Hold);
    w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="missile", X=100, Y=0, Vx=-100, Vy=0, Damage=36, DamageType=DamageType.HighExplosive, Radius=4.5, RemainingTicks=30, Archetype=WeaponArchetype.MissileSalvo, BaseSpeed=300 });
    for(int i=0;i<12 && w.MissilesIntercepted==0;i++) CombatEngine.Step(w);
    Assert(w.Beams.Any(b=>b.Archetype==WeaponArchetype.PointDefense && b.HitTarget),"PD intercept should spawn a PointDefense beam");
    Assert(w.Impacts.Any(i=>i.Kind=="pd_intercept"),"PD intercept should record a pd_intercept impact");
});

Test("Phase 2 Burst weapons fire multiple shots per trigger cycle",()=>{
    var w=new CombatWorld{ ScenarioName="burst", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    CombatEngine.SpawnShip(w,"Dart",0,"interceptor",0,0,0,FleetOrder.Hold);
    CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",150,0,Math.PI,FleetOrder.Hold);
    for(int i=0;i<15;i++) CombatEngine.Step(w);
    Assert(w.ShotsFired>=4,$"Burst autocannons should fire >=4 shots in 15 ticks, got {w.ShotsFired}");
    Assert(HullCatalog.Interceptor.Hardpoints.All(h=>h.BurstCount==2 && h.Archetype==WeaponArchetype.Autocannon),"Interceptor hardpoints are 2-round autocannon bursts");
});

Test("Phase 2 Missile splash damages nearby opposing ships within SplashRadius",()=>{
    var w=new CombatWorld{ ScenarioName="splash", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var primary=CombatEngine.SpawnShip(w,"Primary",0,"interceptor",100,0,0,FleetOrder.Hold);
    var bystander=CombatEngine.SpawnShip(w,"Bystander",0,"interceptor",125,0,0,FleetOrder.Hold);
    primary.ShieldsUp=false; primary.HardFlux=100; bystander.ShieldsUp=false; bystander.HardFlux=100;
    double byHull=bystander.HullHp, byArmor=bystander.Armor;
    w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="missile", X=110, Y=0, Vx=-100, Vy=0, Damage=40, DamageType=DamageType.HighExplosive, Radius=4.5, RemainingTicks=30, Archetype=WeaponArchetype.MissileSalvo, SplashRadius=32, BaseSpeed=300 });
    CombatEngine.Step(w);
    Assert(w.Impacts.Any(i=>i.Kind=="missile_blast"),"Missile hit should record a missile_blast impact");
    Assert(bystander.HullHp<byHull || bystander.Armor<byArmor,"Bystander within splash radius should take damage");
});

Test("Phase 2 CombatImpact recorded on shield hits",()=>{
    var w=new CombatWorld{ ScenarioName="impact", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var target=CombatEngine.SpawnShip(w,"Target",0,"patrol_frigate",0,0,0,FleetOrder.Hold);
    w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="ballistic", X=10, Y=0, Vx=-100, Vy=0, Damage=11, DamageType=DamageType.Kinetic, Radius=2.8, RemainingTicks=30 });
    CombatEngine.Step(w);
    Assert(w.Impacts.Any(i=>i.Kind=="shield" && i.TargetShipId==target.Id),"Shield hit should record a shield CombatImpact");
});

Test("Slice 15 hull systems assigned by class with duration/cooldown/flux cost",()=>{
    Assert(HullCatalog.KestrelFreighter.ShipSystem==ShipSystemKind.BurnDrive,"Freighter BurnDrive");
    Assert(HullCatalog.PatrolFrigate.ShipSystem==ShipSystemKind.FortressShield,"Patrol FortressShield");
    Assert(HullCatalog.Interceptor.ShipSystem==ShipSystemKind.PhaseCloak,"Interceptor PhaseCloak");
    Assert(HullCatalog.RaiderCorvette.ShipSystem==ShipSystemKind.FlareLauncher,"Corvette FlareLauncher");
    foreach(var h in new[]{HullCatalog.Interceptor,HullCatalog.PatrolFrigate,HullCatalog.KestrelFreighter,HullCatalog.RaiderCorvette})
        Assert(h.SystemDurationTicks>=60 && h.SystemDurationTicks<=75 && h.SystemCooldownTicks>=180 && h.SystemCooldownTicks<=240 && h.SystemFluxCost>0,$"{h.Id} system timing/cost");
});

Test("Visual Slice 2 HeavyCruiser resolves in HullCatalog and spawns cleanly",()=>{
    var def=HullCatalog.Get("cruiser_heavy");
    Assert(ReferenceEquals(def,HullCatalog.HeavyCruiser),"HullCatalog resolves cruiser_heavy");
    Assert(def.Id=="cruiser_heavy" && def.DisplayName=="Vanguard Heavy Cruiser" && def.Role=="cruiser","HeavyCruiser identity");
    Assert(def.Radius==30 && def.MaxSpeed==58 && def.Accel==38 && def.TurnRate==0.55 && def.TurnAccel==0.95 && def.Mass==480,"HeavyCruiser mobility");
    Assert(def.MaxShield==460 && def.MaxArmor==380 && def.MaxHull==680 && def.MaxFlux==640 && def.FluxDissipation==62 && def.ShieldRechargePerTick==1.5 && def.ShieldEfficiency==0.95 && def.ShieldUpkeep==8.0,"HeavyCruiser defenses/flux");
    Assert(def.ShipSystem==ShipSystemKind.FortressShield,"HeavyCruiser FortressShield");
    Assert(def.Hardpoints.Any(h=>h.DamageType==DamageType.Kinetic) && def.Hardpoints.Any(h=>h.DamageType==DamageType.HighExplosive) && def.Hardpoints.Any(h=>h.DamageType==DamageType.Energy) && def.Hardpoints.Any(h=>h.DamageType==DamageType.Fragmentation),"HeavyCruiser hardpoint damage types");
    var w=new CombatWorld{ ScenarioName="cruiser-heavy", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var ship=CombatEngine.SpawnShip(w,"Vanguard",0,"cruiser_heavy",0,0,0,FleetOrder.Hold);
    Assert(ship!=null && ReferenceEquals(ship.Hull,def) && ship.HullHp==680 && ship.Armor==380 && ship.FrontShield+ship.RearShield==460,"HeavyCruiser spawns cleanly");
});

Test("Visual Slice 45 LancerDestroyer resolves in HullCatalog and spawns cleanly",()=>{
    var def=HullCatalog.Get("destroyer_lancer");
    Assert(ReferenceEquals(def,HullCatalog.LancerDestroyer),"HullCatalog resolves destroyer_lancer");
    Assert(def.Id=="destroyer_lancer" && def.DisplayName=="Lancer Strike Destroyer" && def.Role=="destroyer","LancerDestroyer identity");
    Assert(def.Radius==22 && def.MaxSpeed==108 && def.Accel==100 && def.TurnRate==1.5 && def.TurnAccel==3.0 && def.Mass==165,"LancerDestroyer mobility");
    Assert(def.MaxShield==220 && def.MaxArmor==180 && def.MaxHull==330 && def.MaxFlux==340 && def.FluxDissipation==42 && def.ShieldEfficiency==0.95 && def.ShieldUpkeep==5.5,"LancerDestroyer defenses/flux");
    Assert(def.ShipSystem==ShipSystemKind.BurnDrive,"LancerDestroyer BurnDrive");
    Assert(def.Hardpoints.Count(h=>h.DamageType==DamageType.Kinetic)==2 && def.Hardpoints.Any(h=>h.DamageType==DamageType.HighExplosive) && def.Hardpoints.Any(h=>h.DamageType==DamageType.Fragmentation),"LancerDestroyer hardpoints");
    var w=new CombatWorld{ ScenarioName="lancer-destroyer", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var ship=CombatEngine.SpawnShip(w,"Lancer",0,"destroyer_lancer",0,0,0,FleetOrder.Hold);
    Assert(ship!=null && ReferenceEquals(ship.Hull,def) && ship.HullHp==330 && ship.Armor==180 && ship.FrontShield+ship.RearShield==220,"LancerDestroyer spawns cleanly");
});

Test("Visual Slice 46 BastionCarrier resolves in HullCatalog and spawns cleanly",()=>{
    var def=HullCatalog.Get("carrier_bastion");
    Assert(ReferenceEquals(def,HullCatalog.BastionCarrier),"HullCatalog resolves carrier_bastion");
    Assert(def.Id=="carrier_bastion" && def.DisplayName=="Bastion Fleet Carrier" && def.Role=="carrier","BastionCarrier identity");
    Assert(def.Radius==36 && def.MaxSpeed==38 && def.Accel==22 && def.TurnRate==0.36 && def.TurnAccel==0.58 && def.Mass==850,"BastionCarrier mobility");
    Assert(def.MaxShield==620 && def.MaxArmor==480 && def.MaxHull==920 && def.MaxFlux==780 && def.FluxDissipation==72 && def.ShieldRechargePerTick==1.8 && def.ShieldEfficiency==0.90 && def.ShieldUpkeep==9.0,"BastionCarrier defenses/flux");
    Assert(def.ShipSystem==ShipSystemKind.FortressShield,"BastionCarrier FortressShield");
    Assert(def.Hardpoints.Count(h=>h.DamageType==DamageType.Energy)==2 && def.Hardpoints.Any(h=>h.DamageType==DamageType.HighExplosive) && def.Hardpoints.Any(h=>h.DamageType==DamageType.Fragmentation),"BastionCarrier hardpoints");
    var w=new CombatWorld{ ScenarioName="bastion-carrier", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var ship=CombatEngine.SpawnShip(w,"Bastion",0,"carrier_bastion",0,0,0,FleetOrder.Hold);
    Assert(ship!=null && ReferenceEquals(ship.Hull,def) && ship.HullHp==920 && ship.Armor==480 && ship.FrontShield+ship.RearShield==620,"BastionCarrier spawns cleanly");
});

Test("Phase W1 ShipClass_MobilityMassAndDurabilityHierarchy",()=>{
    var chain=new[]{HullCatalog.Interceptor,HullCatalog.RaiderCorvette,HullCatalog.PatrolFrigate,HullCatalog.LancerDestroyer,HullCatalog.HeavyCruiser,HullCatalog.BastionCarrier};
    for(int i=1;i<chain.Length;i++){
        Assert(chain[i-1].MaxSpeed>chain[i].MaxSpeed,$"MaxSpeed strictly decreases {chain[i-1].Id} > {chain[i].Id}");
        Assert(chain[i-1].TurnRate>chain[i].TurnRate,$"TurnRate strictly decreases {chain[i-1].Id} > {chain[i].Id}");
    }
    var massChain=new[]{HullCatalog.Interceptor,HullCatalog.PatrolFrigate,HullCatalog.RaiderCorvette,HullCatalog.LancerDestroyer,HullCatalog.HeavyCruiser,HullCatalog.BastionCarrier};
    for(int i=1;i<massChain.Length;i++) Assert(massChain[i-1].Mass<massChain[i].Mass,$"Mass strictly increases {massChain[i-1].Id} < {massChain[i].Id}");
    var hullChain=new[]{HullCatalog.Interceptor,HullCatalog.RaiderCorvette,HullCatalog.PatrolFrigate,HullCatalog.LancerDestroyer,HullCatalog.HeavyCruiser,HullCatalog.BastionCarrier};
    for(int i=1;i<hullChain.Length;i++) Assert(hullChain[i-1].MaxHull<hullChain[i].MaxHull,$"MaxHull strictly increases {hullChain[i-1].Id} < {hullChain[i].Id}");
    Assert(HullCatalog.Interceptor.Mass==15 && HullCatalog.BastionCarrier.Mass==850,"W1 mass endpoints");
});
Test("Phase W1 AngularInertia_CapitalTurnsSlowerThanFighter",()=>{
    int TicksToHeading(string hullId){
        var w=new CombatWorld{ ScenarioName="w1-inertia", Mode=CombatMode.Arena, Seed=1, RngState=1 };
        var ship=CombatEngine.SpawnShip(w,"Turner",0,hullId,0,0,0,FleetOrder.Hold);
        CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",0,1000,Math.PI,FleetOrder.Hold); // non-cloaking target: PhaseCloak interceptors would vanish from FindNearestEnemy
        double maxAngularVel=0;
        for(int tick=1;tick<=300;tick++){
            CombatEngine.Step(w);
            maxAngularVel=Math.Max(maxAngularVel,Math.Abs(ship.AngularVel));
            if(tick==1) Assert(ship.AngularVel>0 && ship.AngularVel<ship.Hull.TurnRate,$"{hullId} AngularVel ramps up smoothly, not snapped (got {ship.AngularVel})");
            if(Math.Abs(Math.Atan2(Math.Sin(Math.PI/2-ship.Angle),Math.Cos(Math.PI/2-ship.Angle)))<0.05) return tick;
        }
        Assert(false,$"{hullId} never reached pi/2 heading (maxAngularVel={maxAngularVel})");
        return -1;
    }
    int fighterTicks=TicksToHeading("interceptor");
    int carrierTicks=TicksToHeading("carrier_bastion");
    Assert(fighterTicks<60,$"fighter reaches 90deg quickly ({fighterTicks} ticks)");
    Assert(carrierTicks>60 && carrierTicks>fighterTicks*3,$"carrier turns far slower ({carrierTicks} vs {fighterTicks} ticks)");
});
Test("Phase W9 PlayerManualTurning_CapitalCarriesRotationalMomentum",()=>{
    var w=new CombatWorld{ ScenarioName="w9-manual-inertia", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var carrier=CombatEngine.SpawnShip(w,"Bastion",0,"carrier_bastion",0,0,0,FleetOrder.Hold,isPlayer:true);
    var interceptor=CombatEngine.SpawnShip(w,"Dart",0,"interceptor",0,2000,0,FleetOrder.Hold,isPlayer:true);
    Assert(carrier.IsPlayerControlled && interceptor.IsPlayerControlled,"Both ships should be player-controlled");
    // Full right turn (Turn=1) for 10 ticks: both build AngularVel smoothly.
    var right=new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:true,Fire:false);
    double carrierFirstTick=0, interceptorFirstTick=0;
    for(int i=0;i<10;i++){
        CombatEngine.Step(w,right);
        if(i==0){ carrierFirstTick=carrier.AngularVel; interceptorFirstTick=interceptor.AngularVel; }
    }
    Assert(carrierFirstTick>0 && carrierFirstTick<carrier.Hull.TurnRate,$"Carrier AngularVel should ramp, not snap (got {carrierFirstTick})");
    Assert(interceptorFirstTick>0 && interceptorFirstTick<interceptor.Hull.TurnRate,$"Interceptor AngularVel should ramp, not snap (got {interceptorFirstTick})");
    Assert(carrier.AngularVel>0 && interceptor.AngularVel>0,"Both ships should build AngularVel under full right turn");
    Assert(interceptor.AngularVel>carrier.AngularVel,$"Interceptor should spin faster than carrier ({interceptor.AngularVel} vs {carrier.AngularVel})");
    Assert(interceptor.Angle>carrier.Angle*2,$"Interceptor should rotate significantly further than carrier ({interceptor.Angle} vs {carrier.Angle})");
    double carrierPeak=carrier.AngularVel;
    // Release turn (Turn=0) for 5 ticks: carrier damps gradually, not in 1 tick.
    var released=new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false);
    CombatEngine.Step(w,released);
    Assert(carrier.AngularVel>0 && carrier.AngularVel<carrierPeak,$"Carrier should still carry rotational momentum after 1 released tick ({carrier.AngularVel} vs peak {carrierPeak})");
    double afterFirstRelease=carrier.AngularVel;
    for(int i=0;i<4;i++) CombatEngine.Step(w,released);
    Assert(carrier.AngularVel>0 && carrier.AngularVel<afterFirstRelease,$"Carrier AngularVel should damp over multiple ticks, not snap to 0 (got {carrier.AngularVel})");
});
Test("Phase 3 LockedTargetId directs player turrets to locked enemy instead of nearest",()=>{
    var w=new CombatWorld{ ScenarioName="lock", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var player=CombatEngine.SpawnShip(w,"Player",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    var near=CombatEngine.SpawnShip(w,"Near",1,"interceptor",150,0,Math.PI,FleetOrder.Hold);
    var far=CombatEngine.SpawnShip(w,"Far",1,"patrol_frigate",300,0,Math.PI,FleetOrder.Hold);
    player.LockedTargetId=far.Id;
    for(int i=0;i<25;i++) CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:true));
    Assert(near.FrontShield==near.Hull.MaxShield*0.5,"Nearest enemy untouched when locked target is farther");
    Assert(far.FrontShield<far.Hull.MaxShield*0.5 || far.HullHp<far.Hull.MaxHull,"Locked enemy took fire");
});

Test("Phase 3 Autofire fires non-PD turrets in range/arc without Fire; Autofire:false does not",()=>{
    CombatWorld Mk(){ var w=new CombatWorld{ ScenarioName="autofire", Mode=CombatMode.Arena, Seed=1, RngState=1 };
        CombatEngine.SpawnShip(w,"Player",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
        CombatEngine.SpawnShip(w,"Enemy",1,"interceptor",200,0,Math.PI,FleetOrder.Hold); return w; }
    var on=Mk(); CombatEngine.Step(on,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false,Autofire:true));
    Assert(on.Projectiles.Any(p=>p.SourceShipId==on.Ships[0].Id),"Autofire:true fires without Fire");
    var off=Mk(); CombatEngine.Step(off,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false,Autofire:false));
    Assert(!off.Projectiles.Any(p=>p.SourceShipId==off.Ships[0].Id),"Autofire:false + Fire:false fires nothing");
});

Test("Phase 9 HoldFire suppresses autofire for held turret only; manual Fire overrides",()=>{
    CombatWorld Mk(){ var w=new CombatWorld{ ScenarioName="holdfire", Mode=CombatMode.Arena, Seed=1, RngState=1 };
        CombatEngine.SpawnShip(w,"Player",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
        CombatEngine.SpawnShip(w,"Enemy",1,"interceptor",200,0,Math.PI,FleetOrder.Hold); return w; }
    var held=Mk(); held.Ships[0].Turrets[0].HoldFire=true;
    // Slice 8: turret 1 starts staggered by 3 ticks, so step past it.
    for(int i=0;i<4;i++) CombatEngine.Step(held,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false,Autofire:true));
    Assert(held.Ships[0].Turrets[0].Cooldown==0,"Held turret does not fire on autofire");
    Assert(held.Ships[0].Turrets[1].Cooldown>0,"Non-held turret still fires on autofire");
    Assert(held.Projectiles.Any(p=>p.SourceShipId==held.Ships[0].Id),"Non-held turret produced projectiles");
    var manual=Mk(); manual.Ships[0].Turrets[0].HoldFire=true;
    CombatEngine.Step(manual,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:true,Autofire:false));
    Assert(manual.Ships[0].Turrets[0].Cooldown>0,"Manual Fire overrides HoldFire");
});

Test("Phase 3 BastionCarrier launches up to 3 interceptors with CarrierParentId and cooldown",()=>{
    var w=new CombatWorld{ ScenarioName="carrier", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var carrier=CombatEngine.SpawnShip(w,"Bastion",0,"carrier_bastion",0,0,0,FleetOrder.Hold);
    CombatEngine.SpawnShip(w,"Raider",1,"raider_corvette",300,0,Math.PI,FleetOrder.Hold);
    CombatEngine.Step(w);
    var wings=w.Ships.Where(s=>s.CarrierParentId==carrier.Id).ToList();
    Assert(wings.Count==1 && wings[0].Hull.Id=="interceptor" && wings[0].Name=="Bastion Wing-1" && wings[0].Order==FleetOrder.Intercept,"First wing launched");
    Assert(carrier.FighterWingCooldown==180,"Cooldown set to 180 after launch");
    Assert(w.Events.Any(e=>e.Kind=="carrier_launch"),"carrier_launch event logged");
    CombatEngine.Step(w);
    Assert(w.Ships.Count(s=>s.CarrierParentId==carrier.Id)==1,"Cooldown blocks second launch");
    carrier.FighterWingCooldown=0; CombatEngine.Step(w);
    Assert(w.Ships.Count(s=>s.CarrierParentId==carrier.Id)==2,"Second wing after cooldown reset");
    carrier.FighterWingCooldown=0; CombatEngine.Step(w);
    Assert(w.Ships.Count(s=>s.CarrierParentId==carrier.Id)==3,"Third wing after cooldown reset");
    carrier.FighterWingCooldown=0; CombatEngine.Step(w);
    Assert(w.Ships.Count(s=>s.CarrierParentId==carrier.Id)==3,"Max 3 active wings enforced");
});

Test("Phase W2 Capitals_HaveHeavySlowGunsAndMultiPd",()=>{
    var carrier=HullCatalog.BastionCarrier;
    var cruiser=HullCatalog.HeavyCruiser;
    Assert(carrier.Hardpoints.Length==6,"BastionCarrier has 6 hardpoints");
    Assert(cruiser.Hardpoints.Length==5,"HeavyCruiser has 5 hardpoints");
    Assert(carrier.Hardpoints.Count(h=>h.DamageType==DamageType.Fragmentation)==3,"BastionCarrier has 3 PD turrets");
    Assert(carrier.Hardpoints.Any(h=>h.Archetype==WeaponArchetype.FlakCannon),"BastionCarrier has a FlakCannon");
    Assert(cruiser.Hardpoints.Count(h=>h.DamageType==DamageType.Fragmentation)==2,"HeavyCruiser has 2 PD turrets");
    foreach(var hp in carrier.Hardpoints.Where(h=>h.DamageType!=DamageType.Fragmentation))
        Assert(hp.Range>=600 && hp.CooldownTicks>=42,$"BastionCarrier primary {hp.Name} is long-range and slow (range {hp.Range}, cooldown {hp.CooldownTicks})");
    foreach(var hp in cruiser.Hardpoints.Where(h=>h.DamageType!=DamageType.Fragmentation))
        Assert(hp.Range>=600 && hp.CooldownTicks>=42,$"HeavyCruiser primary {hp.Name} is long-range and slow (range {hp.Range}, cooldown {hp.CooldownTicks})");
});

Test("Phase W2 FlakScreen_EngagesHostileFighters",()=>{
    var w=new CombatWorld{ ScenarioName="flak", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var carrier=CombatEngine.SpawnShip(w,"Bastion",0,"carrier_bastion",0,0,0,FleetOrder.Hold);
    CombatEngine.SpawnShip(w,"Hostile",1,"interceptor",200,0,Math.PI,FleetOrder.Hold);
    Assert(!w.Projectiles.Any(p=>p.Kind=="missile"),"No missiles in flak scenario");
    CombatEngine.Step(w);
    var flak=carrier.Turrets.First(t=>t.Def.Name=="Fore Flak Screen");
    Assert(flak.Cooldown>0,"Fore Flak Screen fired on hostile fighter");
    Assert(w.Projectiles.Any(p=>p.SourceShipId==carrier.Id && p.Archetype==WeaponArchetype.FlakCannon && p.DamageType==DamageType.Fragmentation),"Flak projectiles fired at fighter");
});

Test("Phase W5 TurretSlew_HeavyCapitalSlowerThanPd",()=>{
    Assert(CombatEngine.TurretSlewRate(HullCatalog.BastionCarrier.Hardpoints[0])==1.4,"Siege lance slew 1.4 rad/s");
    Assert(CombatEngine.TurretSlewRate(HullCatalog.BastionCarrier.Hardpoints[3])==12.0,"PD slew 12 rad/s");
    Assert(CombatEngine.TurretSlewRate(HullCatalog.HeavyCruiser.Hardpoints[2])==3.2,"Medium turret slew 3.2 rad/s");
    Assert(CombatEngine.TurretSlewRate(HullCatalog.PatrolFrigate.Hardpoints[1])==6.0,"Light turret slew 6 rad/s");
    var w=new CombatWorld{ ScenarioName="w5-slew", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var carrier=CombatEngine.SpawnShip(w,"Bastion",0,"carrier_bastion",0,0,0,FleetOrder.Hold);
    CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",300*Math.Cos(0.5),300*Math.Sin(0.5),Math.PI,FleetOrder.Hold);
    CombatEngine.Step(w);
    var siege=carrier.Turrets.First(t=>t.Def.Name=="Port Siege Tachyon Lance");
    var pd=carrier.Turrets.First(t=>t.Def.Name=="Fore Flak Screen");
    Assert(Math.Abs(siege.AimAngle)>0.02 && Math.Abs(siege.AimAngle)<0.08,$"Siege slews ~1.4*Dt, not snap to 0.5 (got {siege.AimAngle})");
    Assert(Math.Abs(pd.AimAngle)>0.3 && Math.Abs(pd.AimAngle)<=0.45,$"PD slews ~12*Dt (got {pd.AimAngle})");
    Assert(Math.Abs(pd.AimAngle)>4*Math.Abs(siege.AimAngle),"PD slews much faster than siege");
});
Test("Phase W5 RoleDoctrine_AllHullsHaveTagline",()=>{
    Assert(HullCatalog.RoleDoctrine(HullCatalog.BastionCarrier).Contains("Backline capital anchor"),"Carrier doctrine");
    Assert(HullCatalog.RoleDoctrine(HullCatalog.HeavyCruiser).Contains("line-of-battle"),"Cruiser doctrine");
    Assert(HullCatalog.RoleDoctrine(HullCatalog.LancerDestroyer).Contains("strike anchor"),"Destroyer doctrine");
    Assert(HullCatalog.RoleDoctrine(HullCatalog.PatrolFrigate).Contains("skirmisher"),"Frigate doctrine");
    Assert(HullCatalog.RoleDoctrine(HullCatalog.RaiderCorvette).Contains("flanker"),"Corvette doctrine");
    Assert(HullCatalog.RoleDoctrine(HullCatalog.Interceptor).Contains("interceptor"),"Fighter doctrine");
    Assert(HullCatalog.RoleDoctrine(HullCatalog.KestrelFreighter).Contains("hauler"),"Freighter doctrine");
});
Test("Phase W5 CollisionWeight_CarrierBarelyBudgesVsFrigate",()=>{
    var w=new CombatWorld{ ScenarioName="w5-collision", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var frigate=CombatEngine.SpawnShip(w,"Frigate",0,"patrol_frigate",0,0,0,FleetOrder.Hold);
    var carrier=CombatEngine.SpawnShip(w,"Carrier",1,"carrier_bastion",30,0,Math.PI,FleetOrder.Hold);
    frigate.Vx=20; carrier.Vx=-20;
    CombatEngine.Step(w);
    double frigateDelta=Math.Abs(frigate.Vx-0.92*20);
    double carrierDelta=Math.Abs(carrier.Vx-0.92*(-20));
    Assert(carrierDelta>0.001,$"Carrier received some impulse ({carrierDelta})");
    Assert(frigateDelta>10*carrierDelta,$"Frigate impulse {frigateDelta} >10x carrier {carrierDelta}");
});
Test("Phase W5 FragileFrigate_DiesFasterThanCruiserUnderHeavyFire",()=>{
    (bool alive,double hullFrac) Hit(string hullId,double hardFlux){
        var w=new CombatWorld{ ScenarioName="w5-fragile", Mode=CombatMode.Arena, Seed=1, RngState=1 };
        var ship=CombatEngine.SpawnShip(w,"Target",0,hullId,0,0,0,FleetOrder.Hold);
        ship.ShieldsUp=false; ship.FrontShield=0; ship.RearShield=0; ship.HardFlux=hardFlux;
        for(int i=0;i<8;i++) w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="ballistic", X=10, Y=0, Vx=-100, Vy=0, Damage=85, Radius=4, RemainingTicks=10, DamageType=DamageType.Kinetic });
        CombatEngine.Step(w);
        return (ship.Alive, ship.HullHp/ship.Hull.MaxHull);
    }
    var frigate=Hit("patrol_frigate",100);
    var cruiser=Hit("cruiser_heavy",300);
    Assert(!frigate.alive,$"Frigate destroyed under heavy railgun fire (hullFrac {frigate.hullFrac})");
    Assert(cruiser.alive && cruiser.hullFrac>0.60,$"Cruiser retains >60% hull (got {cruiser.hullFrac})");
});
Test("Slice 15 BurnDrive boosts thrust and FortressShield halves hard flux from shield hits",()=>{
    CombatWorld Mk(bool activate){ var w=new CombatWorld{ ScenarioName="sys", Mode=CombatMode.Arena, Seed=1, RngState=1 }; var s=CombatEngine.SpawnShip(w,"S",0,"kestrel_freighter",0,0,0,FleetOrder.Hold,isPlayer:true); if(activate) Assert(CombatEngine.TryActivateSystem(w,s),"BurnDrive activates"); CombatEngine.Step(w,new PlayerFlightInput(Thrust:true,Brake:false,TurnLeft:false,TurnRight:false,Fire:false)); return w; }
    var plain=Mk(false); var burned=Mk(true);
    Assert(Math.Sqrt(burned.Ships[0].Vx* burned.Ships[0].Vx+burned.Ships[0].Vy* burned.Ships[0].Vy) > 1.5*Math.Sqrt(plain.Ships[0].Vx*plain.Ships[0].Vx+plain.Ships[0].Vy*plain.Ships[0].Vy),"BurnDrive thrust >1.5x");
    double HitHardFlux(bool activate){ var w=new CombatWorld{ ScenarioName="sys", Mode=CombatMode.Arena, Seed=1, RngState=1 }; var s=CombatEngine.SpawnShip(w,"S",0,"patrol_frigate",0,0,0,FleetOrder.Hold); if(activate) Assert(CombatEngine.TryActivateSystem(w,s),"Fortress activates"); w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="energy", X=0, Y=0, Vx=100, Vy=0, Damage=20, DamageType=DamageType.Energy, Radius=3, RemainingTicks=30 }); CombatEngine.Step(w); return s.HardFlux; }
    Assert(HitHardFlux(true) < 0.6*HitHardFlux(false),"FortressShield halves hard flux");
});

Test("Slice 15 PhaseCloak dodges projectiles and FlareLauncher intercepts up to 3 missiles",()=>{
    var w=new CombatWorld{ ScenarioName="sys", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var s=CombatEngine.SpawnShip(w,"S",0,"interceptor",0,0,0,FleetOrder.Hold);
    Assert(CombatEngine.TryActivateSystem(w,s),"PhaseCloak activates");
    double hp=s.HullHp;
    w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="energy", X=0, Y=0, Vx=100, Vy=0, Damage=50, DamageType=DamageType.Energy, Radius=3, RemainingTicks=30 });
    CombatEngine.Step(w);
    Assert(s.HullHp==hp && w.Projectiles.Count==1 && w.Projectiles[0].Active,"Phased ship unhittable, projectile passes through");
    var w2=new CombatWorld{ ScenarioName="sys", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var c=CombatEngine.SpawnShip(w2,"C",0,"raider_corvette",0,0,0,FleetOrder.Hold);
    for(int i=0;i<4;i++) w2.Projectiles.Add(new Projectile{ Id=w2.NextProjectileId++, Team=1, SourceShipId=99, Kind="missile", X=100+i*10, Y=0, Vx=-100, Vy=0, Damage=36, DamageType=DamageType.HighExplosive, Radius=4.5, RemainingTicks=30 });
    Assert(CombatEngine.TryActivateSystem(w2,c),"Flare activates");
    Assert(w2.MissilesIntercepted==3 && w2.SystemsActivated==1 && w2.Projectiles.Count(p=>!p.Active)==3,"Flare intercepts 3 of 4 missiles");
});

Test("Phase 14 rear-arc flank crit deals 25% more damage and records flank_crit",()=>{
    CombatWorld Mk(bool rear){ var w=new CombatWorld{ ScenarioName="flank", Mode=CombatMode.Arena, Seed=1, RngState=1 }; var s=CombatEngine.SpawnShip(w,"T",0,"patrol_frigate",0,0,0,FleetOrder.Hold); s.ShieldsUp=false; s.HardFlux=s.Hull.MaxFlux*0.5; s.Armor=0; s.HullHp=s.Hull.MaxHull; double r=s.Hull.Radius; w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="ballistic", X=rear?-r-5:r+5, Y=0, Vx=rear?200:-200, Vy=0, Damage=20, DamageType=DamageType.Energy, Radius=3, RemainingTicks=30 }); CombatEngine.Step(w); return w; }
    var front=Mk(false); var rear=Mk(true);
    Assert(front.FlankCrits==0 && !front.Impacts.Any(i=>i.Kind=="flank_crit"),"frontal hit is not a flank crit");
    Assert(rear.FlankCrits>0 && rear.Impacts.Any(i=>i.Kind=="flank_crit"),"rear hit records flank_crit");
    double frontLoss=front.Ships[0].Hull.MaxHull-front.Ships[0].HullHp;
    double rearLoss=rear.Ships[0].Hull.MaxHull-rear.Ships[0].HullHp;
    Assert(Math.Abs(rearLoss-frontLoss*1.25)<0.01,$"rear damage 25% higher ({rearLoss} vs {frontLoss})");
});

Test("Phase 14 crippled ship below 30% hull caps speed at 80%",()=>{
    var w=new CombatWorld{ ScenarioName="crip", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var s=CombatEngine.SpawnShip(w,"S",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    s.HullHp=s.Hull.MaxHull*0.20; s.Vx=s.Hull.MaxSpeed;
    Assert(s.IsCrippled,"below 30% hull is crippled");
    CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false));
    double speed=Math.Sqrt(s.Vx*s.Vx+s.Vy*s.Vy);
    Assert(speed<=s.Hull.MaxSpeed*0.80+1e-6,$"crippled speed capped at 80% (got {speed})");
    s.HullHp=s.Hull.MaxHull*0.5; Assert(!s.IsCrippled,"above 30% hull is not crippled");
});

Test("Phase 14 FlareLauncher activation records flare_burst impact",()=>{
    var w=new CombatWorld{ ScenarioName="flare", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var c=CombatEngine.SpawnShip(w,"C",0,"raider_corvette",0,0,0,FleetOrder.Hold);
    Assert(CombatEngine.TryActivateSystem(w,c),"Flare activates");
    Assert(w.Impacts.Any(i=>i.Kind=="flare_burst" && i.X==c.X && i.Y==c.Y),"flare_burst impact recorded at ship");
});

Test("Phase 14 BeamLance applies 20% extra hard-flux pressure on shields",()=>{
    double Flux(WeaponArchetype arch){ var w=new CombatWorld{ ScenarioName="beam", Mode=CombatMode.Arena, Seed=1, RngState=1 }; var s=CombatEngine.SpawnShip(w,"T",0,"patrol_frigate",0,0,0,FleetOrder.Hold); w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="energy", X=0, Y=0, Vx=100, Vy=0, Damage=20, DamageType=DamageType.Energy, Radius=3, RemainingTicks=30, Archetype=arch }); CombatEngine.Step(w); return s.HardFlux; }
    Assert(Math.Abs(Flux(WeaponArchetype.BeamLance)-Flux(WeaponArchetype.Autocannon)*1.20)<1e-6,"BeamLance hard flux is 1.2x");
});

Test("Slice 15 system cooldown blocks reactivation and overload cancels active system",()=>{
    var w=new CombatWorld{ ScenarioName="sys", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var s=CombatEngine.SpawnShip(w,"S",0,"interceptor",0,0,0,FleetOrder.Hold);
    Assert(CombatEngine.TryActivateSystem(w,s),"first activation");
    Assert(!CombatEngine.TryActivateSystem(w,s) && s.SystemCooldownRemaining>0,"cooldown blocks reactivation");
    s.OverloadTicks=10; CombatEngine.Step(w);
    Assert(!s.IsSystemActive,"overload cancels system");
    for(int i=0;i<s.Hull.SystemDurationTicks+s.Hull.SystemCooldownTicks+5 && s.SystemCooldownRemaining>0;i++) CombatEngine.Step(w);
    Assert(s.SystemCooldownRemaining<=0 && CombatEngine.TryActivateSystem(w,s),"system ready again after cooldown");
});

// P5 Persistence & Autonomy tests
Test("P5 hard cap never exceeded and no double-counting between active, archived and statistical",()=>{
    var w=AutonomyEngine.Create(seed:42,hardCap:12,systems:15);
    Assert(w.ActiveCharacters.Count==12);
    // Attempting promotion at full cap returns null and leaves statistical pop untouched
    long popBefore=w.StatisticalPop.Sum(b=>b.Total);
    Assert(AutonomyEngine.PromoteFromStatistical(w,"captain",0,0,"Over-cap test")==null);
    Assert(w.StatisticalPop.Sum(b=>b.Total)==popBefore);
    AutonomyEngine.Run(w,120,verifyEveryTick:true);
    Assert(w.ActiveCharacters.Count<=12);
});

Test("P5 remove leader at capacity: share/estate inheritance, separate board CEO, archive, delayed promotion",()=>{
    var w=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    Assert(w.ActiveCharacters.Count==16);
    int firmId=w.FirmCeoByFirmId.Keys.First();
    int ceoId=w.FirmCeoByFirmId[firmId];
    var ceo=w.ActiveCharacters.First(c=>c.Id==ceoId);
    int? heirId=ceo.HeirCharacterId;
    Assert(heirId.HasValue,"Founder CEO should have an heir");
    long heirCreditsBefore=w.ActiveCharacters.First(c=>c.Id==heirId!.Value).PersonalCredits;
    int ceoShares=ceo.SharesByFirm[firmId];
    long ceoCredits=ceo.PersonalCredits;
    long statPopBefore=w.StatisticalPop.Sum(b=>b.Total);

    // Remove CEO at full capacity!
    var archived=AutonomyEngine.RemoveLeader(w,ceoId,"Assassination crisis");
    PersistenceChecks.Validate(w);

    // 1. Active count dropped by 1 (NO instant promotion!)
    Assert(w.ActiveCharacters.Count==15,"Promotion must be delayed, not instant");
    Assert(w.PendingVacancies.Count==1);
    int refillTick=w.PendingVacancies[0].RefillTick;
    Assert(refillTick>w.Tick,"Refill tick must be in the future");

    // 2. Archived identity preserved & excluded from active pool
    Assert(w.ArchivedCharacters.Any(a=>a.Id==ceoId) && !w.ActiveCharacters.Any(c=>c.Id==ceoId));

    // 3. Estate & shares inherited by heir, while board appointed a SEPARATE CEO!
    var heir=w.ActiveCharacters.First(c=>c.Id==heirId!.Value);
    Assert(heir.PersonalCredits==heirCreditsBefore+ceoCredits,"Heir did not receive estate credits");
    Assert(heir.SharesByFirm[firmId]>=ceoShares,"Heir did not inherit corporate shares");
    int newCeoId=w.FirmCeoByFirmId[firmId];
    Assert(newCeoId!=ceoId && newCeoId!=heirId!.Value,"Board should appoint separate CEO from heir");

    // 4. Advance until delayed promotion fires
    AutonomyEngine.Run(w,refillTick-w.Tick+1,verifyEveryTick:true);
    Assert(w.ActiveCharacters.Count==16,"Delayed promotion should refill vacancy after delay");
    Assert(w.StatisticalPop.Sum(b=>b.Total)==statPopBefore-1,"Promoted candidate must transfer out of statistical population");
});

Test("P5 delegated patrol fleet clears lane blockade autonomously without player",()=>{
    var w=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    var lane=w.Economy.Map.Lanes[0];
    Simulator.AddDisruption(w.Economy,lane.A,lane.B,w.Economy.Tick,null,"Pirate blockade");
    Assert(Pathfinding.IsLaneDisrupted(w.Economy,lane.A,lane.B));
    AutonomyEngine.Run(w,30,verifyEveryTick:true);
    Assert(!Pathfinding.IsLaneDisrupted(w.Economy,lane.A,lane.B),"Delegated patrol fleet should clear blockade");
    Assert(w.DelegatedFleets.Sum(f=>f.BlockadesCleared)>=1);
});

Test("P5 versioned save and reload mid-crisis preserves exact deterministic continuation",()=>{
    var w=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    AutonomyEngine.Run(w,60,verifyEveryTick:true);
    // Inject mid-crisis state: active blockade + removed CEO with pending delayed vacancy + haulers mid-transit!
    var lane=w.Economy.Map.Lanes[0];
    Simulator.AddDisruption(w.Economy,lane.A,lane.B,w.Economy.Tick,null,"Mid-crisis blockade");
    AutonomyEngine.RemoveLeader(w,w.FirmCeoByFirmId.Values.First(),"Mid-crisis death");
    PersistenceChecks.Validate(w);

    string path=TempFile();
    try
    {
        WorldSave.Save(w,path);
        var reloaded=WorldSave.Load(path);
        PersistenceChecks.Validate(reloaded);

        // Run both original and reloaded worlds 80 more ticks — outputs must match!
        AutonomyEngine.Run(w,80,verifyEveryTick:true);
        AutonomyEngine.Run(reloaded,80,verifyEveryTick:true);

        Assert(w.Tick==reloaded.Tick);
        Assert(w.ActiveCharacters.Count==reloaded.ActiveCharacters.Count);
        Assert(w.ArchivedCharacters.Count==reloaded.ArchivedCharacters.Count);
        Assert(w.Economy.TotalDeliveries==reloaded.Economy.TotalDeliveries);
        Assert(w.Economy.LaborPoolCredits==reloaded.Economy.LaborPoolCredits);
        Assert(w.ActiveCharacters.Select(c=>(c.Id,c.Name,c.Role,c.PersonalCredits))
            .SequenceEqual(reloaded.ActiveCharacters.Select(c=>(c.Id,c.Name,c.Role,c.PersonalCredits))));
    }
    finally { if(File.Exists(path)) File.Delete(path); }
});

// P6 Unified Campaign Vertical Slice tests
Test("P6 Hand of Fate deterministic start, Fog of War intel aging and live economy integration",()=>{
    var c1=CampaignEngine.StartNew(seed:42,systems:15,hardCap:18);
    var c2=CampaignEngine.StartNew(seed:42,systems:15,hardCap:18);
    Assert(c1.Dossier==c2.Dossier,"Hand of Fate dossier should be deterministic");
    Assert(c1.World.ActiveCharacters.Count<=18);
    int startSys=c1.World.Economy.Player!.CurrentSystemId;
    Assert(CampaignEngine.IntelAge(c1,startSys)==0,"Starting system intel should be LIVE");
    int otherSys=c1.World.Economy.Map.Systems.First(x=>x.Id!=startSys).Id;
    Assert(CampaignEngine.IntelAge(c1,otherSys)==-1,"Unvisited system should be UNEXPLORED");

    // Jump to a neighbor, step 10 ticks, verify old system intel ages while current stays LIVE
    var nb=c1.World.Economy.Map.Lanes.First(l=>l.A==startSys || l.B==startSys);
    int target=nb.A==startSys ? nb.B : nb.A;
    Assert(PlayerActions.JumpToSystem(c1.World.Economy,target).Ok);
    CampaignEngine.RefreshLocalIntel(c1);
    for(int i=0;i<10;i++) CampaignEngine.Step(c1);
    Assert(CampaignEngine.IntelAge(c1,target)==0,"Current system intel should stay LIVE");
    Assert(CampaignEngine.IntelAge(c1,startSys)>=10,"Previous system intel should age");
    PersistenceChecks.Validate(c1.World);
});

Test("P6 live combat encounter victory awards conserved bounty, clears blockade and logs history",()=>{
    var camp=CampaignEngine.StartNew(seed:42,systems:15,hardCap:18);
    int sysId=camp.World.Economy.Player!.CurrentSystemId;
    var lane=camp.World.Economy.Map.Lanes.First(l=>l.A==sysId || l.B==sysId);
    Simulator.AddDisruption(camp.World.Economy,lane.A,lane.B,camp.World.Economy.Tick,null,"Raider blockade");
    long creditsBefore=PlayerActions.GetPlayerFirm(camp.World.Economy).Credits;

    var battle=CampaignEngine.StartEncounter(camp,"Blockade engagement",raiderCount:2);
    CombatEngine.Run(battle,900);
    var (res,summary)=CampaignEngine.ResolveEncounter(camp);
    Assert(res=="Victory",$"Expected Victory against 2 raiders, got {res}: {summary}");
    Assert(camp.EncountersWon==1 && camp.BountiesEarned>0);
    Assert(PlayerActions.GetPlayerFirm(camp.World.Economy).Credits>creditsBefore);
    Assert(!Pathfinding.IsLaneDisrupted(camp.World.Economy,lane.A,lane.B),"Victory should clear system blockade");
    PersistenceChecks.Validate(camp.World);
});

Test("P6 captain succession handoff preserves persistent galaxy and archives fallen captain",()=>{
    var camp=CampaignEngine.StartNew(seed:42,systems:15,hardCap:18);
    int oldCharId=camp.PlayerCharacterId;
    string oldName=camp.Dossier.CaptainName;
    CampaignEngine.TriggerSuccession(camp,"Lost in frontier ambush");
    Assert(camp.SuccessionsSurvived==1);
    Assert(camp.PlayerCharacterId!=oldCharId && camp.Dossier.CaptainName!=oldName);
    Assert(camp.World.ArchivedCharacters.Any(a=>a.Id==oldCharId));
    PersistenceChecks.Validate(camp.World);
});

Test("P6 full unified campaign Save and Reload preserves exact state and conservation",()=>{
    var camp=CampaignEngine.StartNew(seed:42,systems:15,hardCap:18);
    for(int i=0;i<25;i++) CampaignEngine.Step(camp);
    string path=TempFile();
    try
    {
        CampaignEngine.Save(camp,path);
        var loaded=CampaignEngine.Load(path);
        Assert(loaded.Dossier==camp.Dossier);
        Assert(loaded.World.Tick==camp.World.Tick);
        Assert(loaded.KnownIntel.Count==camp.KnownIntel.Count);
        for(int i=0;i<30;i++) { CampaignEngine.Step(camp); CampaignEngine.Step(loaded); }
        Assert(camp.World.Economy.TotalDeliveries==loaded.World.Economy.TotalDeliveries);
        Assert(camp.World.ActiveCharacters.Count==loaded.World.ActiveCharacters.Count);
        PersistenceChecks.Validate(loaded.World);
    }
    finally { if(File.Exists(path)) File.Delete(path); }
});

// P7 Enterprise, Fleet & Station Ownership tests
Test("P7 player commissions autonomous freighter, builds modular mine and patrol with exact conservation",()=>{
    var camp=CampaignEngine.StartNew(seed:42,systems:15,hardCap:18);
    var pf=PlayerActions.GetPlayerFirm(camp.World.Economy);
    pf.Credits+=12000;
    camp.World.Economy.InitialTotalCredits+=12000;

    Assert(EnterpriseActions.CommissionFreighter(camp,"Wayfarer-Hauler-1").Ok);
    Assert(EnterpriseActions.BuildStation(camp,"mine").Ok);
    int stId=camp.World.Economy.Stations[^1].Id;
    var st=camp.World.Economy.Stations[stId];
    Assert(st.Capacity[Commodity.Ore]==160);
    Assert(EnterpriseActions.AddStationModule(camp,stId,"storage").Ok);
    Assert(st.Capacity[Commodity.Ore]==240,"Storage module should add +80 capacity");
    int cycleBefore=st.Production[0].TicksPerCycle;
    Assert(EnterpriseActions.AddStationModule(camp,stId,"production").Ok);
    Assert(st.Production[0].TicksPerCycle==cycleBefore-1,"Production module should speed up cycle");
    Assert(EnterpriseActions.CommissionPatrol(camp).Ok);

    // Trigger a blockade and run 160 ticks — player freighter delivers, player mine extracts, patrol clears blockade!
    var lane=camp.World.Economy.Map.Lanes[0];
    Simulator.AddDisruption(camp.World.Economy,lane.A,lane.B,camp.World.Economy.Tick,null,"P7 patrol test blockade");
    for(int i=0;i<160;i++) CampaignEngine.Step(camp);
    PersistenceChecks.Validate(camp.World);

    var sum=EnterpriseActions.GetSummary(camp);
    Assert(sum.ModulesInstalled==2,$"Expected 2 installed modules (storage+production), got {sum.ModulesInstalled}");
    Assert(sum.OwnedFreighters==1 && sum.FreighterDeliveries>0,$"Player freighter should complete deliveries, got {sum.FreighterDeliveries}");
    Assert(sum.OwnedStations==1 && st.Production[0].CyclesCompleted>10,"Player mine should extract Ore");
    Assert(sum.OwnedPatrols==1 && !Pathfinding.IsLaneDisrupted(camp.World.Economy,lane.A,lane.B));
});

Test("P7 rejects unaffordable enterprise purchases cleanly",()=>{
    var camp=CampaignEngine.StartNew(seed:42,systems:15,hardCap:18);
    var pf=PlayerActions.GetPlayerFirm(camp.World.Economy);
    long before=pf.Credits;
    Assert(EnterpriseActions.CommissionFreighter(camp).Ok); // costs 2400, leaves ~1100
    Assert(!EnterpriseActions.BuildStation(camp,"mine").Ok,"Should reject unaffordable station");
    Assert(!EnterpriseActions.CommissionPatrol(camp).Ok,"Should reject unaffordable patrol");
    Assert(pf.Credits==before-EnterpriseActions.FreighterCost);
    PersistenceChecks.Validate(camp.World);
});

Test("P6 large 150-system barred galaxy campaign initializes and steps cleanly with conservation",()=>{
    var camp=CampaignEngine.StartNew(seed:42,systems:150,hardCap:18,shape:"barred");
    Assert(camp.World.Economy.Map.Systems.Length==150,$"Expected 150 systems, got {camp.World.Economy.Map.Systems.Length}");
    Assert(camp.World.Economy.Map.Settings.Shape=="barred");
    Assert(camp.World.Economy.Map.Settings.Radius>450,"Radius should scale up for larger galaxies");
    for(int i=0;i<15;i++) CampaignEngine.Step(camp);
    PersistenceChecks.Validate(camp.World);
    EconomyChecks.Reconcile(camp.World.Economy);
});

// Production-cycle (OVERNIGHT-production-cycle.md) tests
Test("PC-A reserve depletes, pauses extraction cleanly, regrows capped and never negative",()=>{
    var r=new ReserveState{SystemId=0,Commodity=Commodity.Ore,Remaining=5,Max=10,RegrowPerTick=2};
    Assert(r.Draw(3)==3 && r.Remaining==2);
    Assert(r.Draw(99)==2 && r.Remaining==0);
    Assert(r.Draw(1)==0 && r.Remaining==0);
    r.Regrow(); Assert(r.Remaining==2);
    r.Remaining=9; r.Regrow(); Assert(r.Remaining==10,"Regrow must cap at Max");
    var w=Scenarios.MinimalCycle(42);
    var res=Reserves.GetOrCreate(w,0,Commodity.Ore); res.Remaining=4; res.Max=4; res.RegrowPerTick=0;
    Simulator.Run(w,3,verifyEveryTick:true);
    Assert(res.Remaining==0,"Extraction should draw the reserve");
    Simulator.Run(w,6,verifyEveryTick:true);
    Assert(w.Stations[0].Production[0].Status=="Paused: Reserve depleted",$"Expected reserve pause, got {w.Stations[0].Production[0].Status}");
    Assert(w.Inventory.Extracted[Commodity.Ore]<=4+40,"Extracted must count only drawn output (plus founding stock is separate)");
});
Test("PC-A rich belt out-produces poor belt and replay is deterministic",()=>{
    EconomyWorld Make(int remaining){ var w=Scenarios.MinimalCycle(42); var r=Reserves.GetOrCreate(w,0,Commodity.Ore); r.Remaining=remaining; r.Max=200; r.RegrowPerTick=0; return w; }
    var rich=Make(200); var poor=Make(20);
    Simulator.Run(rich,3,verifyEveryTick:true); Simulator.Run(poor,3,verifyEveryTick:true);
    Assert(rich.Stations[0].GetStock(Commodity.Ore)>poor.Stations[0].GetStock(Commodity.Ore),"Rich belt should out-produce poor belt");
    var w1=Scenarios.Create("frontier",seed:42,systems:15); var w2=Scenarios.Create("frontier",seed:42,systems:15);
    Simulator.Run(w1,100,verifyEveryTick:true); Simulator.Run(w2,100,verifyEveryTick:true);
    Assert(w1.Reserves.Select(r=>(r.SystemId,r.Commodity,r.Remaining)).SequenceEqual(w2.Reserves.Select(r=>(r.SystemId,r.Commodity,r.Remaining))),"Reserve trace must be deterministic");
});
Test("PC-B recipe registry creates fresh instances and rejects unknown names",()=>{
    var a=Recipes.Create("Industrial Smelting"); var b=Recipes.Create("Industrial Smelting");
    Assert(!ReferenceEquals(a,b) && !ReferenceEquals(a.Inputs,b.Inputs));
    a.ProgressTicks=99; Assert(b.ProgressTicks==0);
    Assert(Recipes.All.All(r=>r.Outputs.Length>0));
    Assert(Recipes.All.Where(r=>r.Kind==RecipeKind.Extraction).All(r=>r.SourceCommodity.HasValue));
    Reject<ArgumentException>(()=>Recipes.Create("No Such Recipe"));
});
Test("PC-B prices move monotonically with fill inside the catalog band",()=>{
    int prevSell=int.MaxValue; for(int stock=0;stock<=100;stock+=10){ int p=Pricing.SellPrice(Commodity.Metal,stock,100); Assert(p<=prevSell,"Sell price must fall as fill rises"); Assert(p>=CommodityCatalog.SellMinPrice(Commodity.Metal) && p<=CommodityCatalog.SellMaxPrice(Commodity.Metal),"Sell price outside band"); prevSell=p; }
    int prevBuy=int.MaxValue; for(int stock=0;stock<=100;stock+=10){ int p=Pricing.BuyPrice(Commodity.Metal,stock,100,false); Assert(p<=prevBuy,"Buy price must fall as fill rises"); Assert(p>=CommodityCatalog.BuyMinPrice(Commodity.Metal) && p<=CommodityCatalog.BuyMaxPrice(Commodity.Metal),"Buy price outside band"); prevBuy=p; }
    Assert(Pricing.BuyPrice(Commodity.Metal,0,100,true)>=Pricing.BuyPrice(Commodity.Metal,0,100,false));
});
Test("PC-C miner loads only from own-system reserve and delivers only to refining station",()=>{
    var w=Scenarios.MinimalCycle(42);
    var firm=w.Firms[0];
    w.Miners.Add(new Miner{Id=0,Name="EX-Test",OwnerFirmId=firm.Id,CurrentSystemId=1,CargoCapacity=20,Fuel=50,FuelCapacity=60,Speed=30});
    w.Inventory.Founding[Commodity.Fuel]+=50;
    var res=Reserves.GetOrCreate(w,1,Commodity.Ore); res.Remaining=100; res.Max=100; res.RegrowPerTick=0;
    for(int t=0;t<60 && w.Miners[0].DeliveriesCompleted==0;t++){ Simulator.Step(w); EconomyChecks.Reconcile(w); }
    Assert(w.Miners[0].DeliveriesCompleted>0,"Miner should complete a delivery");
    Assert(res.Remaining<100,"Miner load must draw the reserve");
    Assert(w.Inventory.Extracted[Commodity.Ore]>0);
});
Test("PC-C miner stays idle when only another system has a reserve",()=>{
    var w=Scenarios.MinimalCycle(42);
    w.Miners.Add(new Miner{Id=0,Name="EX-Idle",OwnerFirmId=w.Firms[0].Id,CurrentSystemId=1,CargoCapacity=20,Fuel=50,FuelCapacity=60,Speed=30});
    w.Inventory.Founding[Commodity.Fuel]+=50;
    var own=Reserves.GetOrCreate(w,1,Commodity.Ore); own.Remaining=0; own.RegrowPerTick=0;
    Reserves.GetOrCreate(w,0,Commodity.Ore).Remaining=100;
    Simulator.Run(w,10,verifyEveryTick:true);
    Assert(w.Miners[0].DeliveriesCompleted==0 && w.Miners[0].IdleTicks>0,"Miner must not mine another system's belt");
});
Test("PC-D refinery and factory produce, missing input pauses, haulers deliver",()=>{
    var w=Scenarios.Create("frontier",seed:42,systems:15);
    Simulator.Run(w,250,verifyEveryTick:true);
    var refinery=w.Stations.First(s=>s.Role=="refinery");
    var factory=w.Stations.First(s=>s.Role=="factory");
    Assert(refinery.Production.Sum(r=>r.CyclesCompleted)>0,"Refinery should complete cycles");
    Assert(factory.Production.Sum(r=>r.CyclesCompleted)>0,"Factory should complete cycles");
    Assert(w.TotalDeliveries>0,"Haulers should deliver between sub-stations");
    var w2=Scenarios.MinimalCycle(42);
    w2.Stations[1].Stock[Commodity.Ore]=0; w2.Inventory.Founding[Commodity.Ore]-=12; // deliberate setup, keep ledger honest
    Simulator.Step(w2); EconomyChecks.Reconcile(w2);
    Assert(w2.Stations[1].Production[0].Status.StartsWith("Missing"),"Missing input must pause cleanly");
});

Test("candidate contracts: deliveries occur on multi-seed frontier sweeps",()=>{
    foreach(int seed in new[]{1,2,3,4,5})
    {
        var w=Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:seed,Systems:30)));
        Simulator.Run(w,200,verifyEveryTick:true);
        Assert(w.TotalDeliveries>0,$"seed {seed}: candidate dispatch produced no deliveries");
        Assert(Simulator.LastTickCandidateCount<=128,$"seed {seed}: candidate list exceeded cap, got {Simulator.LastTickCandidateCount}");
    }
});
Test("candidate contracts: identical replay and Id-ordered leg1 routes",()=>{
    EconomyWorld Make()=>Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:42,Systems:30)));
    var w1=Make(); var w2=Make();
    var start1=w1.Haulers.ToDictionary(h=>h.Id,h=>h.CurrentSystemId);
    Simulator.Step(w1); Simulator.Step(w2);
    var assign1=w1.Haulers.Where(h=>h.ActiveContract!=null).Select(h=>(h.Id,h.ActiveContract!.SourceStationId,h.ActiveContract!.DestStationId,h.ActiveContract!.Route[0])).ToArray();
    var assign2=w2.Haulers.Where(h=>h.ActiveContract!=null).Select(h=>(h.Id,h.ActiveContract!.SourceStationId,h.ActiveContract!.DestStationId,h.ActiveContract!.Route[0])).ToArray();
    Assert(assign1.Length>0,"expected at least one dispatch on first tick");
    Assert(assign1.SequenceEqual(assign2),"dispatch assignment must be deterministic across replays");
    foreach(var a in assign1) Assert(a.Item4==start1[a.Id],$"hauler {a.Id} leg1 route must start at its current system");
    Simulator.Run(w1,150,verifyEveryTick:true); Simulator.Run(w2,150,verifyEveryTick:true);
    Assert(JsonSerializer.Serialize(w1)==JsonSerializer.Serialize(w2),"worlds diverged after candidate-contract dispatch");
});
Test("candidate contracts: fuel/cash checks and no over-reservation by competing haulers",()=>{
    var w=Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:42,Systems:30)));
    foreach(var h in w.Haulers) h.Fuel=0;
    Simulator.Step(w);
    Assert(w.Haulers.Where(h=>h.Fuel==0).All(h=>h.ActiveContract==null || h.ActiveContract.Quantity==0),"fuel-less hauler must not take a trade contract");
    var w2=Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:42,Systems:30)));
    Simulator.Run(w2,20,verifyEveryTick:true);
    foreach(var st in w2.Stations)
        foreach(var c in CommodityCatalog.All)
            Assert(st.GetReservedOut(c)<=st.GetStock(c)+st.GetReservedOut(c),"reservation accounting broken");
    foreach(var grp in w2.Haulers.Where(h=>h.ActiveContract!=null && !h.ActiveContract.PickedUp).GroupBy(h=>(h.ActiveContract!.SourceStationId,h.ActiveContract!.Commodity)))
    {
        var st=w2.GetStation(grp.Key.SourceStationId);
        Assert(grp.Sum(h=>h.ActiveContract!.Quantity)<=st.GetReservedOut(grp.Key.Commodity),"competing haulers over-reserved a source");
    }
});
Test("candidate contracts: no sellable stock is a clean no-op",()=>{
    var w=Scenarios.MinimalCycle(42);
    foreach(var st in w.Stations) foreach(var c in CommodityCatalog.All) st.Stock[c]=0;
    Simulator.Step(w); // must not throw; sell quotes require AvailableToSell>0
    Assert(w.Haulers.All(h=>h.ActiveContract==null || h.ActiveContract.Quantity==0),"no sellable stock must dispatch no trade contract");
});
Test("candidate contracts: save/reload preserves deterministic continuation without cache state",()=>{
    var w=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    AutonomyEngine.Run(w,30,verifyEveryTick:true);
    string path=TempFile();
    try
    {
        WorldSave.Save(w,path);
        string text=File.ReadAllText(path);
        Assert(!text.Contains("PathCache") && !text.Contains("ReserveIndex") && !text.Contains("AdjacencyCache"),"serialized save must not contain runtime caches");
        var reloaded=WorldSave.Load(path);
        AutonomyEngine.Run(w,30,verifyEveryTick:true);
        AutonomyEngine.Run(reloaded,30,verifyEveryTick:true);
        Assert(w.Economy.TotalDeliveries==reloaded.Economy.TotalDeliveries,"deliveries diverged after reload");
        Assert(w.Economy.LaborPoolCredits==reloaded.Economy.LaborPoolCredits,"labor pool diverged after reload");
    }
    finally { if(File.Exists(path)) File.Delete(path); }
});

Test("hauler pools: excess fleet above individual cap is pooled, not individual",()=>{
    var w=Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:42,Systems:100)), individualHaulerCap: 4);
    Assert(w.Haulers.Count==4, $"expected 4 individual haulers, got {w.Haulers.Count}");
    Assert(w.HaulerPools.Count>0, "expected pooled excess fleet");
    Assert(w.HaulerPools.Sum(p=>p.Count)==8, $"expected 8 pooled ships, got {w.HaulerPools.Sum(p=>p.Count)}");
    Assert(w.HaulerPools.All(p=>p.Count<=8 && p.AggregateFuel==p.Count*70), "pool fuel must be aggregate of per-ship fuel");
    var wDefault=Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:42,Systems:100)));
    Assert(wDefault.HaulerPools.Count==0, "default cap must keep all haulers individual");
});
Test("hauler pools: dispatch materializes individual haulers and conserves every tick",()=>{
    var w=Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:42,Systems:100)), individualHaulerCap: 4);
    int pooledBefore=w.HaulerPools.Sum(p=>p.Count);
    Simulator.Run(w,5,verifyEveryTick:true);
    Assert(w.MoneyLedger.Count(e=>e.Reason.Contains("pool wages"))>0, "pools should pay aggregate wages");
    Simulator.Run(w,195,verifyEveryTick:true);
    Assert(w.TotalDeliveries>0, "pooled fleet should still produce deliveries");
    Assert(w.Haulers.Count>4, "dispatched pooled ships should materialize as individuals");
    Assert(w.Haulers.Count + w.HaulerPools.Sum(p=>p.Count) == 4 + pooledBefore, "fleet count must be conserved across materialization");
});
Test("hauler pools: save/reload preserves pool state and deterministic continuation",()=>{
    var w=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    // AutonomyEngine uses default FrontierEconomy; inject a pool directly.
    w.Economy.HaulerPools.Add(new HaulerPool { Id=0, Name="Test Pool", OwnerFirmId=w.Economy.Firms.First(f=>f.Kind=="logistics").Id, HomeSystemId=w.Economy.Stations[0].SystemId, Count=3, AggregateFuel=210 });
    w.Economy.Inventory.Founding[Commodity.Fuel]+=210;
    AutonomyEngine.Run(w,20,verifyEveryTick:true);
    string path=TempFile();
    try
    {
        WorldSave.Save(w,path);
        var reloaded=WorldSave.Load(path);
        Assert(reloaded.Economy.HaulerPools.Sum(p=>p.Count)==w.Economy.HaulerPools.Sum(p=>p.Count), "pool count diverged after reload");
        Assert(reloaded.Economy.HaulerPools.Sum(p=>p.AggregateFuel)==w.Economy.HaulerPools.Sum(p=>p.AggregateFuel), "pool fuel diverged after reload");
        AutonomyEngine.Run(w,20,verifyEveryTick:true);
        AutonomyEngine.Run(reloaded,20,verifyEveryTick:true);
        Assert(w.Economy.TotalDeliveries==reloaded.Economy.TotalDeliveries, "deliveries diverged after pool reload");
    }
    finally { if(File.Exists(path)) File.Delete(path); }
});

Test("quote index: RefreshQuotes index matches brute-force cheapest/dearest per (commodity, system)",()=>{
    var w=Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:42,Systems:30)));
    Simulator.Step(w);
    var bruteSells=w.Stations.SelectMany(st=>st.Quotes).Where(q=>q.IsSell)
        .GroupBy(q=>(q.Commodity,q.SystemId)).Select(g=>g.OrderBy(q=>q.UnitPrice).ThenBy(q=>q.StationId).First())
        .OrderBy(q=>q.UnitPrice).ThenBy(q=>q.StationId).ToArray();
    Assert(w.QuoteIndex.Sells.Select(q=>(q.StationId,q.Commodity,q.UnitPrice)).SequenceEqual(bruteSells.Select(q=>(q.StationId,q.Commodity,q.UnitPrice))),"sell index diverged from brute force");
    foreach(var kv in w.QuoteIndex.BuysByCommodity)
    {
        var brute=w.Stations.SelectMany(st=>st.Quotes).Where(q=>!q.IsSell && q.Commodity==kv.Key)
            .GroupBy(q=>(q.Commodity,q.SystemId)).Select(g=>g.OrderByDescending(q=>q.UnitPrice).ThenBy(q=>q.StationId).First())
            .OrderByDescending(q=>q.UnitPrice).ThenBy(q=>q.StationId).ToArray();
        Assert(kv.Value.Select(q=>q.StationId).SequenceEqual(brute.Select(q=>q.StationId)),$"buy index for {kv.Key} diverged");
    }
});
Test("dispatch rotation: budget spreads beyond the first 16 haulers over ticks",()=>{
    var w=Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:42,Systems:100)), targetHaulers: 40);
    Assert(w.Haulers.Count>=40, $"expected >=40 haulers, got {w.Haulers.Count}");
    var dispatched=new HashSet<int>();
    for(int t=0;t<20;t++)
    {
        Simulator.Step(w); EconomyChecks.Reconcile(w);
        foreach(var h in w.Haulers) if(h.ActiveContract!=null) dispatched.Add(h.Id);
    }
    Assert(dispatched.Count>16, $"rotation should dispatch >16 distinct haulers, got {dispatched.Count}");
});

Test("hauler Id invariant: Haulers list stays in contiguous Id order through materialization and reload",()=>{
    var w=Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:42,Systems:100)), individualHaulerCap: 4);
    Simulator.Run(w,50,verifyEveryTick:true);
    Assert(w.Haulers.Select(h=>h.Id).SequenceEqual(Enumerable.Range(0,w.Haulers.Count)),"Haulers list must be contiguous Id order after materialization");
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    AutonomyEngine.Run(aw,10,verifyEveryTick:true);
    string path=TempFile();
    try
    {
        WorldSave.Save(aw,path);
        var reloaded=WorldSave.Load(path);
        Assert(reloaded.Economy.Haulers.Select(h=>h.Id).SequenceEqual(Enumerable.Range(0,reloaded.Economy.Haulers.Count)),"Haulers list must be contiguous Id order after reload");
    }
    finally { if(File.Exists(path)) File.Delete(path); }
});

Test("lane transit log records hauler lane crossings for gate info",()=>{
    var w=Scenarios.FrontierEconomy(Generator.Create(new Settings(Seed:42,Systems:30)));
    Simulator.Run(w,200,verifyEveryTick:true);
    Assert(w.TotalDeliveries>0, "expected deliveries");
    Assert(w.LaneTransitLog.Count>0, "expected lane transits recorded");
    Assert(w.LaneTransitLog.All(e=>e.Tick<=w.Tick), "transit ticks must not exceed current tick");
});

Test("large fleet: 200 haulers sustain healthy deliveries with exact conservation",()=>{
    var w=Scenarios.Create("frontier",42,200,individualHaulerCap:200,targetHaulers:200);
    Assert(w.Haulers.Count>=200, $"expected >=200 haulers, got {w.Haulers.Count}");
    Simulator.Run(w,300,verifyEveryTick:true);
    Assert(w.TotalDeliveries>=50, $"200-hauler fleet should deliver >=50 in 300 ticks, got {w.TotalDeliveries}");
    Assert(w.Firms.All(f=>f.Credits>=0), "firm balances must never go negative");
});
Test("large fleet: 400 haulers at 500 systems do not collapse",()=>{
    var w=Scenarios.Create("frontier",42,500,individualHaulerCap:400,targetHaulers:400);
    Assert(w.Haulers.Count>=400, $"expected >=400 haulers, got {w.Haulers.Count}");
    Simulator.Run(w,300,verifyEveryTick:true);
    Assert(w.TotalDeliveries>=100, $"400-hauler fleet should deliver >=100 in 300 ticks, got {w.TotalDeliveries}");
    Assert(w.Firms.All(f=>f.Credits>=0), "firm balances must never go negative");
});
Test("shipyard builds only when all physical inputs and credits are available",()=>{
    var w=Scenarios.Create("frontier",42,30);
    var yard=w.Stations.First(s=>s.Role=="shipyard");
    int before=w.Haulers.Count;
    Assert(Simulator.TryBuildHauler(w,yard),"stocked shipyard should build");
    Assert(w.Haulers.Count==before+1 && w.ShipsBuilt==1,"built hauler should enter the fleet");
    Assert(yard.GetStock(Commodity.HullParts)==8 && yard.GetStock(Commodity.Electronics)==9 && yard.GetStock(Commodity.Metal)==16 && yard.GetStock(Commodity.Fuel)==60,"inputs should decrease by exactly the recipe (Fuel untouched: dry launches)");
    Assert(w.Haulers[^1].Fuel==0,"new hauler launches dry and refuels via the refuel-trip path");
    Assert(w.Inventory.ConsumedByRecipe[Commodity.HullParts]==2 && w.Inventory.ConsumedByRecipe[Commodity.Electronics]==1 && w.Inventory.ConsumedByRecipe[Commodity.Metal]==2,"consumed inputs should be booked");
    EconomyChecks.Reconcile(w);
    // Each missing input blocks the build with no state change.
    foreach(var c in new[]{Commodity.HullParts,Commodity.Electronics,Commodity.Metal})
    {
        var w2=Scenarios.Create("frontier",42,30);
        var y2=w2.Stations.First(s=>s.Role=="shipyard");
        w2.Inventory.Founding[c] -= y2.GetStock(c); y2.Stock[c]=0; // unseed, keeping the ledger exact
        int n=w2.Haulers.Count;
        Assert(!Simulator.TryBuildHauler(w2,y2),$"missing {c} should block the build");
        Assert(w2.Haulers.Count==n && w2.ShipsBuilt==0,"blocked build must not add a ship");
        EconomyChecks.Reconcile(w2);
    }
    // Insufficient credits block the build.
    var w3=Scenarios.Create("frontier",42,30);
    var y3=w3.Stations.First(s=>s.Role=="shipyard");
    var firm=w3.GetFirm(y3.OwnerFirmId);
    w3.InitialTotalCredits -= firm.Credits - 100; firm.Credits=100;
    Assert(!Simulator.TryBuildHauler(w3,y3),"insufficient credits should block the build");
    EconomyChecks.Reconcile(w3);
});
Test("ship loss accounts cargo and fuel, raises demand, and shipyard replaces it",()=>{
    var w=Scenarios.Create("frontier",42,30);
    w.AttritionRate=0;
    var h=w.Haulers[0];
    var src=w.Stations.First(s=>s.GetStock(Commodity.Metal)>=7);
    src.Stock[Commodity.Metal]=src.GetStock(Commodity.Metal)-7; // load from station stock, ledger-exact
    h.CargoKind=Commodity.Metal; h.CargoQty=7;
    int fuelBefore=h.Fuel;
    long destroyedBefore=w.Inventory.DestroyedInTransit[Commodity.Metal]+w.Inventory.DestroyedInTransit[Commodity.Fuel];
    Simulator.DestroyHauler(w,h,"test loss");
    Assert(!w.Haulers.Contains(h),"destroyed hauler should be removed");
    Assert(w.Inventory.DestroyedInTransit[Commodity.Metal]+w.Inventory.DestroyedInTransit[Commodity.Fuel]==destroyedBefore+7+fuelBefore,"lost cargo and fuel should move to DestroyedInTransit");
    Assert(w.ShipsDestroyed==1 && w.ShipyardDemand==1,"loss should raise replacement demand");
    EconomyChecks.Reconcile(w);
    int builtBefore=w.ShipsBuilt;
    Simulator.Run(w,5,verifyEveryTick:true);
    Assert(w.ShipsBuilt>builtBefore,"stocked shipyard should build a replacement");
    Assert(w.ShipyardDemand==0,"demand should be consumed by the replacement");
});
Test("shipyard does not build replacement when inputs are missing",()=>{
    var w=Scenarios.Create("frontier",42,30);
    w.AttritionRate=0;
    var yard=w.Stations.First(s=>s.Role=="shipyard");
    w.Inventory.Founding[Commodity.HullParts] -= yard.GetStock(Commodity.HullParts); yard.Stock[Commodity.HullParts]=0;
    Simulator.DestroyHauler(w,w.Haulers[0],"test loss");
    int built=w.ShipsBuilt;
    Simulator.Run(w,5,verifyEveryTick:true);
    Assert(w.ShipsBuilt==built,"no replacement without physical inputs");
    Assert(w.ShipyardDemand>=1,"demand should persist until inputs exist");
});
Test("attrition is deterministic and disabled at rate zero",()=>{
    var a=Scenarios.Create("frontier",42,30); a.AttritionRate=0.05;
    var b=Scenarios.Create("frontier",42,30); b.AttritionRate=0.05;
    Simulator.Run(a,50,verifyEveryTick:true); Simulator.Run(b,50,verifyEveryTick:true);
    Assert(a.ShipsDestroyed>0,"attrition should destroy ships at rate 0.05");
    Assert(a.ShipsDestroyed==b.ShipsDestroyed && a.Haulers.Count==b.Haulers.Count,"same seed and rate must destroy the same ships");
    var c=Scenarios.Create("frontier",42,30); c.AttritionRate=0;
    Simulator.Run(c,50,verifyEveryTick:true);
    Assert(c.ShipsDestroyed==0,"rate zero must destroy nothing");
});
Test("shipyard and fleet state survive WorldSave round-trip deterministically",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:30);
    AutonomyEngine.Run(aw,20,verifyEveryTick:true);
    aw.Economy.ShipyardDemand=1;
    string path=TempFile();
    try
    {
        WorldSave.Save(aw,path);
        var reloaded=WorldSave.Load(path);
        Assert(reloaded.Economy.ShipyardDemand==1,"shipyard demand should survive save/load");
        Assert(reloaded.Economy.Haulers.Count==aw.Economy.Haulers.Count,"fleet should survive save/load");
        AutonomyEngine.Run(aw,10,verifyEveryTick:true);
        AutonomyEngine.Run(reloaded,10,verifyEveryTick:true);
        Assert(reloaded.Economy.TotalDeliveries==aw.Economy.TotalDeliveries,"post-load deliveries should match uninterrupted run");
        Assert(reloaded.Economy.Haulers.Count==aw.Economy.Haulers.Count,"post-load fleet should match uninterrupted run");
    }
    finally { if(File.Exists(path)) File.Delete(path); }
});
Test("reporting includes shipyard telemetry and chain totals",()=>{
    var w=Scenarios.Create("frontier",42,30);
    w.AttritionRate=0.05;
    Simulator.Run(w,50,verifyEveryTick:true);
    var report=EconomyReporting.BuildReport(w,10,true);
    string json=JsonSerializer.Serialize(report);
    using var doc=JsonDocument.Parse(json);
    var root=doc.RootElement;
    Assert(root.TryGetProperty("Shipyard",out var yard),"report should include Shipyard");
    foreach(var f in new[]{"ShipsBuilt","ShipsDestroyed","ActiveHaulers","ActiveMiners","ShipyardCycles"})
        Assert(yard.TryGetProperty(f,out _), $"Shipyard report missing {f}");
    Assert(yard.GetProperty("ActiveHaulers").GetInt32()==w.Haulers.Count,"ActiveHaulers should match fleet");
    Assert(root.TryGetProperty("Totals",out var totals),"report should include Totals");
    foreach(var f in new[]{"OreExtracted","MetalSmelted","HullPartsProduced","ElectronicsProduced","TotalDeliveries"})
        Assert(totals.TryGetProperty(f,out _), $"Totals report missing {f}");
    Assert(totals.GetProperty("TotalDeliveries").GetInt32()==w.TotalDeliveries,"TotalDeliveries should match world");
    Assert(totals.GetProperty("OreExtracted").GetInt64()==w.Inventory.Extracted[Commodity.Ore],"OreExtracted should match ledger");
});
Test("population grows when fed and shrinks on shortage",()=>{
    var w=Scenarios.Create("frontier",42,30);
    var fed=w.Stations.First(s=>s.Role=="buyer");
    fed.Population=10; w.Inventory.Founding[Commodity.Supplies]+=50; w.Inventory.Founding[Commodity.Fuel]+=50; fed.Stock[Commodity.Supplies]=fed.GetStock(Commodity.Supplies)+50; fed.Stock[Commodity.Fuel]=fed.GetStock(Commodity.Fuel)+50;
    Simulator.Run(w,20,verifyEveryTick:true);
    Assert(fed.Population>10,$"fed station should grow, got {fed.Population}");
    var starved=w.Stations.First(s=>s.Role=="buyer");
    starved.Population=50; w.Inventory.Founding[Commodity.Supplies]-=starved.GetStock(Commodity.Supplies); w.Inventory.Founding[Commodity.Fuel]-=starved.GetStock(Commodity.Fuel); starved.Stock[Commodity.Supplies]=0; starved.Stock[Commodity.Fuel]=0;
    Simulator.Run(w,20,verifyEveryTick:true);
    Assert(starved.Population<50,$"starved station should shrink, got {starved.Population}");
});
Test("insolvent firm shuts down production and quotes, recovers with cash",()=>{
    var w=Scenarios.Create("frontier",42,30);
    var refinery=w.Stations.First(s=>s.Role=="refinery");
    var firm=w.GetFirm(refinery.OwnerFirmId);
    w.InitialTotalCredits -= firm.Credits; firm.Credits=0;
    foreach(var st in w.Stations.Where(s=>s.OwnerFirmId==firm.Id)) foreach(var kv in st.Stock.ToArray()) { w.Inventory.Founding[kv.Key] -= kv.Value; st.Stock.Remove(kv.Key); }
    Simulator.Run(w,55,verifyEveryTick:true); // 50+ ticks at 0 credits -> insolvent
    Assert(firm.Bankrupt,"firm cash-starved for 50+ ticks should be bankrupt");
    int cyclesBefore=refinery.Production.Sum(p=>p.CyclesCompleted);
    Simulator.Step(w); // production + quotes use the flagged state
    Assert(refinery.Production.Sum(p=>p.CyclesCompleted)==cyclesBefore,"insolvent station must not produce");
    Assert(refinery.Quotes.Count==0,"insolvent station must publish no quotes");
    // Recovery: cash returns, insolvency clears, production resumes.
    firm.Credits=5000; w.InitialTotalCredits+=5000;
    Simulator.Run(w,20,verifyEveryTick:true);
    Assert(!firm.Bankrupt,"firm with cash should recover");
});
Test("firm expansion consumes Metal+HullParts+cash, adds station, conserves exactly",()=>{
    var w=Scenarios.Create("minimal",42);
    var firm=w.Firms[0]; // mining, owns the mine
    var mine=w.Stations[0];
    mine.Capacity[Commodity.Metal]=100; mine.Capacity[Commodity.HullParts]=100;
    w.Inventory.Founding[Commodity.Metal]+=10; w.Inventory.Founding[Commodity.HullParts]+=10;
    mine.Stock[Commodity.Metal]=10; mine.Stock[Commodity.HullParts]=10;
    firm.StartingCredits=1000; firm.Credits=4000; w.InitialTotalCredits=w.LaborPoolCredits+w.Firms.Sum(f=>f.Credits);
    int stationsBefore=w.Stations.Count; long poolBefore=w.LaborPoolCredits;
    Assert(Simulator.TryExpandFirm(w,firm),"expansion should succeed with surplus cash and inputs");
    Assert(w.Stations.Count==stationsBefore+1,"expansion adds one station");
    var added=w.Stations[^1]; Assert(added.OwnerFirmId==firm.Id && added.Production.Count>0,"new station owned by firm with production");
    Assert(mine.GetStock(Commodity.Metal)==10-Simulator.ExpansionMetal && mine.GetStock(Commodity.HullParts)==10-Simulator.ExpansionHullParts,"physical inputs consumed");
    Assert(w.Inventory.ConsumedByRecipe[Commodity.Metal]==Simulator.ExpansionMetal && w.Inventory.ConsumedByRecipe[Commodity.HullParts]==Simulator.ExpansionHullParts,"consumption booked to ledger");
    Assert(firm.Credits==4000-Simulator.ExpansionCashCost && w.LaborPoolCredits==poolBefore+Simulator.ExpansionCashCost,"cash paid to LaborPool");
    Assert(w.Expansions==1 && w.Events.Any(e=>e.Kind=="firm_expansion"),"expansion counted and logged");
    EconomyChecks.Reconcile(w);
});
Test("firm expansion blocked without physical inputs",()=>{
    var w=Scenarios.Create("minimal",42);
    var firm=w.Firms[0]; firm.StartingCredits=1000; firm.Credits=4000; w.InitialTotalCredits=w.LaborPoolCredits+w.Firms.Sum(f=>f.Credits);
    int before=w.Stations.Count;
    Assert(!Simulator.TryExpandFirm(w,firm),"no Metal/HullParts at stations -> no build");
    Assert(w.Stations.Count==before && w.Expansions==0,"no station created");
    EconomyChecks.Reconcile(w);
});
Test("bankrupt firm recovered by same-kind auction, conserves exactly",()=>{
    var w=Scenarios.Create("minimal",42);
    var seller=w.Firms[0];
    var buyer=new Firm { Id=w.Firms.Count, Name="Buyer Mining", Kind="mining", Credits=100000, StartingCredits=100000 }; w.Firms.Add(buyer);
    var mine=w.Stations[0]; mine.Stock[Commodity.Ore]=mine.GetStock(Commodity.Ore)+10; w.Inventory.Founding[Commodity.Ore]+=10;
    seller.Credits=0; seller.Bankrupt=true; seller.BankruptTicks=200; seller.CashStarvedTicks=60;
    buyer.Credits=100000; w.InitialTotalCredits=w.LaborPoolCredits+w.Firms.Sum(f=>f.Credits);
    long buyerBefore=buyer.Credits;
    Assert(Simulator.TryRecoverBankruptFirm(w,seller),"auction should succeed");
    Assert(mine.OwnerFirmId==buyer.Id,"station ownership transferred to buyer");
    Assert(!seller.Bankrupt && seller.BankruptTicks==0 && seller.CashStarvedTicks==0,"seller flags cleared");
    Assert(buyer.Credits<buyerBefore && seller.Credits==buyerBefore-buyer.Credits,"payment transferred buyer->seller");
    Assert(w.Auctions==1 && w.Events.Any(e=>e.Kind=="firm_auction"),"auction counted and logged");
    EconomyChecks.Reconcile(w);
});
Test("bankrupt firm recovered by LaborPool bailout when no buyer, conserves exactly",()=>{
    var w=Scenarios.Create("minimal",42);
    var firm=w.Firms[0]; // sole mining firm
    firm.Credits=0; firm.Bankrupt=true; firm.BankruptTicks=200; firm.CashStarvedTicks=60;
    w.InitialTotalCredits=w.LaborPoolCredits+w.Firms.Sum(f=>f.Credits);
    long poolBefore=w.LaborPoolCredits;
    Assert(Simulator.TryRecoverBankruptFirm(w,firm),"bailout should succeed");
    Assert(firm.Credits==Math.Min(Simulator.BailoutGrant,poolBefore) && w.LaborPoolCredits==poolBefore-firm.Credits,"grant bounded by LaborPool");
    Assert(!firm.Bankrupt && firm.BankruptTicks==0 && firm.CashStarvedTicks==0,"flags cleared");
    Assert(w.Bailouts==1 && w.Events.Any(e=>e.Kind=="firm_bailout"),"bailout counted and logged");
    EconomyChecks.Reconcile(w);
});
Test("expansion and recovery state survive WorldSave round-trip",()=>{
    var w=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    AutonomyEngine.Run(w,20,verifyEveryTick:true);
    var econ=w.Economy; var firm=econ.Firms[0];
    firm.StartingCredits=1000; firm.Credits=4000; firm.BankruptTicks=7;
    econ.Expansions=3; econ.Auctions=1; econ.Bailouts=2;
    econ.InitialTotalCredits=econ.LaborPoolCredits+econ.Firms.Sum(f=>f.Credits);
    string path=TempFile();
    try{
        WorldSave.Save(w,path);
        var reloaded=WorldSave.Load(path);
        var rf=reloaded.Economy.Firms[0];
        Assert(rf.StartingCredits==1000 && rf.BankruptTicks==7,"firm lifecycle fields round-trip");
        Assert(reloaded.Economy.Expansions==3 && reloaded.Economy.Auctions==1 && reloaded.Economy.Bailouts==2,"lifecycle counters round-trip");
        Assert(reloaded.Economy.Stations.Count==econ.Stations.Count,"stations round-trip");
        AutonomyEngine.Run(w,10,verifyEveryTick:true); AutonomyEngine.Run(reloaded,10,verifyEveryTick:true);
        Assert(w.Economy.LaborPoolCredits==reloaded.Economy.LaborPoolCredits && w.Economy.TotalDeliveries==reloaded.Economy.TotalDeliveries,"deterministic continuation after round-trip");
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("procurement orders are issued periodically with a bounded LaborPool transfer",()=>{
    var w=Scenarios.Create("frontier",42,30);
    Simulator.Run(w,60,verifyEveryTick:true);
    Assert(w.ProcurementOrdersIssued>=1,$"expected >=1 procurement order by tick 60, got {w.ProcurementOrdersIssued}");
    var order=w.ProcurementOrders.First();
    Assert(order.IssuedTick==60 && order.ExpiryTick==60+Simulator.ProcurementLifetimeTicks,"order issued at tick 60 with lifetime expiry");
    Assert(order.QuantityRequested>0 && order.PriceMultiplier==Simulator.ProcurementPriceMultiplier,"order has quantity and premium multiplier");
    Assert(w.MoneyLedger.Any(e=>e.Reason.Contains("Civic procurement budget")),"budget transfer recorded in money ledger");
    EconomyChecks.Reconcile(w);
});
Test("procurement order boosts buy quote above every normal buy quote",()=>{
    var w=Scenarios.Create("minimal",42);
    var buyer=w.Stations.First(s=>s.Role=="buyer");
    w.ProcurementOrders.Add(new ProcurementOrder{Id=0,StationId=buyer.Id,Commodity=Commodity.Metal,QuantityRequested=5,PriceMultiplier=1.45,IssuedTick=w.Tick,ExpiryTick=w.Tick+120});
    Pricing.RefreshQuotes(w);
    var quote=buyer.Quotes.FirstOrDefault(q=>!q.IsSell && q.Commodity==Commodity.Metal);
    Assert(quote!=null,"procurement station should publish a buy quote");
    Assert(quote!.UnitPrice>=Pricing.ProcurementBasePrice(Commodity.Metal),"quote at least 1.45x base price");
    foreach(var st in w.Stations) foreach(var q in st.Quotes) if(!q.IsSell && q.Commodity==Commodity.Metal && st.Id!=buyer.Id)
        Assert(quote.UnitPrice>q.UnitPrice,$"procurement quote {quote.UnitPrice} should outbid normal quote {q.UnitPrice} at {st.Name}");
});
Test("hauler delivery fulfils procurement order via standard contract and escrow",()=>{
    var w=Scenarios.Create("minimal",42);
    var buyer=w.Stations.First(s=>s.Role=="buyer");
    var order=new ProcurementOrder{Id=0,StationId=buyer.Id,Commodity=Commodity.Metal,QuantityRequested=5,PriceMultiplier=1.45,IssuedTick=w.Tick,ExpiryTick=w.Tick+120};
    w.ProcurementOrders.Add(order);
    Simulator.Run(w,40,verifyEveryTick:true);
    Assert(w.ProcurementDeliveries>=1,$"expected a procurement delivery, got {w.ProcurementDeliveries}");
    Assert(w.ProcurementUnitsDelivered>=1 && order.QuantityDelivered>=1,"delivered units recorded on order and counters");
    Assert(w.ProcurementCreditsSpent>0,"credits spent recorded");
    Assert(order.Completed && order.QuantityDelivered>=order.QuantityRequested,"order completed when delivered >= requested");
    EconomyChecks.Reconcile(w);
});
Test("procurement outbids normal demand even with a lane disruption",()=>{
    var w=Scenarios.Create("minimal",42);
    var buyer=w.Stations.First(s=>s.Role=="buyer");
    var rival=new Station{Id=w.Stations.Count,Name="Rival Buyer",SystemId=0,OwnerFirmId=buyer.OwnerFirmId,Role="buyer"};
    rival.Capacity[Commodity.Metal]=80;
    rival.Demands.Add(new DemandRule{Commodity=Commodity.Metal,TargetStock=40,ConsumePerCycle=2,TicksPerCycle=5});
    w.Stations.Add(rival);
    w.ProcurementOrders.Add(new ProcurementOrder{Id=0,StationId=buyer.Id,Commodity=Commodity.Metal,QuantityRequested=5,PriceMultiplier=1.45,IssuedTick=w.Tick,ExpiryTick=w.Tick+120});
    Simulator.AddDisruption(w,0,1,w.Tick+1,null,"test disruption");
    Pricing.RefreshQuotes(w);
    var proc=buyer.Quotes.First(q=>!q.IsSell && q.Commodity==Commodity.Metal);
    var normal=rival.Quotes.First(q=>!q.IsSell && q.Commodity==Commodity.Metal);
    Assert(proc.UnitPrice>normal.UnitPrice,$"procurement {proc.UnitPrice} should outbid rival normal demand {normal.UnitPrice} despite disruption");
});
Test("procurement telemetry and WorldSave round-trip preserve orders and counters",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    AutonomyEngine.Run(aw,20,verifyEveryTick:true);
    var econ=aw.Economy;
    var buyer=econ.Stations.First(s=>s.Demands.Count>0);
    econ.ProcurementOrders.Add(new ProcurementOrder{Id=0,StationId=buyer.Id,Commodity=Commodity.Fuel,QuantityRequested=10,QuantityDelivered=3,PriceMultiplier=1.45,IssuedTick=econ.Tick,ExpiryTick=econ.Tick+120});
    econ.ProcurementOrdersIssued=2; econ.ProcurementDeliveries=1; econ.ProcurementUnitsDelivered=3; econ.ProcurementCreditsSpent=1234;
    var report=EconomyReporting.BuildReport(econ,10,true);
    string json=JsonSerializer.Serialize(report);
    using var doc=JsonDocument.Parse(json);
    Assert(doc.RootElement.TryGetProperty("Procurement",out var proc),"report should include Procurement");
    Assert(proc.GetProperty("OrdersIssued").GetInt32()==2 && proc.GetProperty("CreditsSpent").GetInt64()==1234 && proc.GetProperty("ActiveOrders").GetInt32()==1,"procurement telemetry matches counters");
    string path=TempFile();
    try{
        WorldSave.Save(aw,path);
        var reloaded=WorldSave.Load(path);
        var re=reloaded.Economy;
        Assert(re.ProcurementOrders.Count==1 && re.ProcurementOrders[0].StationId==buyer.Id && re.ProcurementOrders[0].QuantityDelivered==3 && !re.ProcurementOrders[0].Completed,"active procurement order round-trips");
        Assert(re.ProcurementOrdersIssued==2 && re.ProcurementDeliveries==1 && re.ProcurementUnitsDelivered==3 && re.ProcurementCreditsSpent==1234,"procurement counters round-trip");
        AutonomyEngine.Run(aw,10,verifyEveryTick:true); AutonomyEngine.Run(reloaded,10,verifyEveryTick:true);
        Assert(re.ProcurementOrders.Count==aw.Economy.ProcurementOrders.Count && re.ProcurementOrdersIssued==aw.Economy.ProcurementOrdersIssued,"deterministic continuation after round-trip");
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("frontier seeds three factions with neutral relations and firm assignments",()=>{
    var w=Scenarios.Create("frontier",42,15);
    Assert(w.Factions.Count==3 && w.Factions.Select(f=>f.Name).SequenceEqual(["Core Hegemony","Rim Syndicate","Free Guilds"]),"three named factions seeded");
    Assert(w.FactionRelations.Count==3 && w.FactionRelations.All(r=>r.TariffBps==0 && !r.Embargo && r.FactionAId<r.FactionBId),"neutral canonical relations");
    Assert(w.Firms.All(f=>f.FactionId>=1 && f.FactionId<=3),"every frontier firm assigned a faction");
    var minimal=Scenarios.Create("minimal",42);
    Assert(minimal.Factions.Count==0 && minimal.Firms.All(f=>f.FactionId==0),"minimal stays neutral/default");
});
Test("faction relation helpers are symmetric, canonical and clamped",()=>{
    var w=Scenarios.Create("frontier",42,15);
    w.SetTariff(2,1,99999); Assert(w.GetRelation(1,2).TariffBps==5000 && w.GetRelation(2,1).TariffBps==5000,"tariff clamped and symmetric");
    w.SetEmbargo(3,1,true); Assert(w.GetRelation(1,3).Embargo && w.FactionRelations.Count(r=>r.FactionAId==1 && r.FactionBId==3)==1,"embargo stored once in canonical order");
    w.SetEmbargo(1,3,false); Assert(!w.GetRelation(3,1).Embargo,"embargo lift symmetric");
});
Test("embargo blocks new cross-faction deliveries and lifting restores them",()=>{
    var w=Scenarios.Create("frontier",42,15);
    Simulator.Run(w,300,verifyEveryTick:true);
    int baselineCross=w.CrossFactionDeliveries;
    Assert(baselineCross>0,$"expected cross-faction deliveries before embargo, got {baselineCross}");
    foreach(var r in w.FactionRelations.ToArray()) w.SetEmbargo(r.FactionAId,r.FactionBId,true);
    int blockedBefore=w.EmbargoBlockedContracts;
    Simulator.Run(w,80,verifyEveryTick:true); // grace for in-flight contracts
    int crossAfterGrace=w.CrossFactionDeliveries;
    Simulator.Run(w,200,verifyEveryTick:true);
    Assert(w.EmbargoBlockedContracts>blockedBefore,"embargo increments EmbargoBlockedContracts");
    Assert(w.CrossFactionDeliveries==crossAfterGrace,$"no new cross-faction deliveries under embargo ({crossAfterGrace} -> {w.CrossFactionDeliveries})");
    foreach(var r in w.FactionRelations.ToArray()) w.SetEmbargo(r.FactionAId,r.FactionBId,false);
    Simulator.Run(w,300,verifyEveryTick:true);
    Assert(w.CrossFactionDeliveries>crossAfterGrace,$"lifting embargo restores cross-faction deliveries ({crossAfterGrace} -> {w.CrossFactionDeliveries})");
    EconomyChecks.Reconcile(w);
});
Test("tariff reduces margin and transfers credits to LaborPool with exact conservation",()=>{
    var w=Scenarios.Create("frontier",42,15);
    foreach(var r in w.FactionRelations.ToArray()) w.SetTariff(r.FactionAId,r.FactionBId,1000);
    Simulator.Run(w,500,verifyEveryTick:true);
    Assert(w.CrossFactionDeliveries>0,$"expected cross-faction deliveries under tariff, got {w.CrossFactionDeliveries}");
    Assert(w.TariffCreditsCollected>0,$"expected tariff credits collected, got {w.TariffCreditsCollected}");
    Assert(w.MoneyLedger.Any(e=>e.Reason=="faction_tariff" && e.ToAccountId==EconomyWorld.LaborPoolAccountId && e.Amount>0),"tariff transfer recorded to LaborPool");
    EconomyChecks.Reconcile(w);
});
Test("faction telemetry and WorldSave round-trip preserve relations, tariffs, embargoes and counters",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    AutonomyEngine.Run(aw,20,verifyEveryTick:true);
    var econ=aw.Economy;
    econ.SetTariff(1,2,2500); econ.SetEmbargo(1,3,true);
    econ.CrossFactionDeliveries=7; econ.SameFactionDeliveries=11; econ.TariffCreditsCollected=1234; econ.EmbargoBlockedContracts=5;
    var report=EconomyReporting.BuildReport(econ,10,true);
    string json=JsonSerializer.Serialize(report);
    using var doc=JsonDocument.Parse(json);
    Assert(doc.RootElement.TryGetProperty("Factions",out var fac),"report includes Factions");
    Assert(fac.GetProperty("CrossFactionDeliveries").GetInt32()==7 && fac.GetProperty("TariffCreditsCollected").GetInt64()==1234 && fac.GetProperty("EmbargoBlockedContracts").GetInt32()==5,"faction counters in telemetry");
    Assert(fac.GetProperty("List").GetArrayLength()==3,"faction list in telemetry");
    string path=TempFile();
    try{
        WorldSave.Save(aw,path);
        var reloaded=WorldSave.Load(path); var re=reloaded.Economy;
        Assert(re.Factions.Count==3 && re.Factions[0].Name=="Core Hegemony" && re.Factions[0].Code=="CORE","factions round-trip");
        Assert(re.GetRelation(2,1).TariffBps==2500 && re.GetRelation(1,3).Embargo,"tariff and embargo round-trip symmetrically");
        Assert(re.Firms.Select(f=>f.FactionId).SequenceEqual(econ.Firms.Select(f=>f.FactionId)),"firm FactionId round-trips");
        Assert(re.CrossFactionDeliveries==7 && re.SameFactionDeliveries==11 && re.TariffCreditsCollected==1234 && re.EmbargoBlockedContracts==5,"faction counters round-trip");
        AutonomyEngine.Run(aw,10,verifyEveryTick:true); AutonomyEngine.Run(reloaded,10,verifyEveryTick:true);
        Assert(re.LaborPoolCredits==econ.LaborPoolCredits && re.TotalDeliveries==econ.TotalDeliveries,"deterministic continuation after faction round-trip");
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Slice 5 cross-faction deliveries count per relation and every 10th improves standing",()=>{
    var w=Scenarios.Create("frontier",42,15);
    foreach(var r in w.FactionRelations){ r.Standing=50; r.DeliveriesCompleted=9; r.TariffBps=0; }
    Simulator.Run(w,119,verifyEveryTick:true); // no diplomacy step before tick 120
    Assert(w.CrossFactionDeliveries>0,$"expected cross-faction deliveries, got {w.CrossFactionDeliveries}");
    Assert(w.FactionRelations.Sum(r=>r.DeliveriesCompleted)==w.CrossFactionDeliveries+27,$"per-relation delivery counts track cross-faction deliveries (seeded 9 each)");
    Assert(w.FactionRelations.Any(r=>r.DeliveriesCompleted>=10 && r.Standing>=51),"10th cross-faction delivery nudges standing +1");
    EconomyChecks.Reconcile(w);
});
Test("Slice 5 diplomacy: hostile standing escalates tariff then embargo, détente lifts it, treaty lowers tariffs",()=>{
    var w=Scenarios.Create("frontier",42,15);
    var rel=w.GetRelation(1,2); rel.Standing=-70; rel.TariffBps=0; rel.Embargo=false;
    Simulator.Run(w,120,verifyEveryTick:true);
    Assert(rel.Embargo,"standing <= -60 imposes embargo");
    Assert(w.DiplomaticEventsCount>=1 && w.Events.Any(e=>e.Kind=="diplomacy_embargo"),"embargo event logged and counted");
    EconomyChecks.Reconcile(w);
    var w2=Scenarios.Create("frontier",42,15);
    var r2=w2.GetRelation(1,2); r2.Standing=-30; r2.TariffBps=2500; r2.Embargo=true;
    Simulator.Run(w2,240,verifyEveryTick:true);
    Assert(!r2.Embargo && r2.TariffBps==500 && r2.Standing>=-20,$"détente lifts embargo and cuts tariff (standing {r2.Standing}, tariff {r2.TariffBps})");
    Assert(w2.Events.Any(e=>e.Kind=="diplomacy_detente"),"détente event logged");
    EconomyChecks.Reconcile(w2);
    var w3=Scenarios.Create("frontier",42,15);
    var r3=w3.GetRelation(1,2); r3.Standing=50; r3.TariffBps=1500; r3.Embargo=false;
    Simulator.Run(w3,120,verifyEveryTick:true);
    Assert(r3.TariffBps<=1000 && w3.Events.Any(e=>e.Kind=="diplomacy_treaty"),"high standing treaty lowers tariff");
    EconomyChecks.Reconcile(w3);
    var minimal=Scenarios.Create("minimal",42);
    Simulator.Run(minimal,240,verifyEveryTick:true);
    Assert(minimal.DiplomaticEventsCount==0 && minimal.FactionRelations.Count==0,"minimal scenario diplomacy is a clean no-op");
});
Test("Slice 5 diplomacy state round-trips through WorldSave deterministically",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    AutonomyEngine.Run(aw,20,verifyEveryTick:true);
    var econ=aw.Economy;
    var rel=econ.GetRelation(1,2); rel.DeliveriesCompleted=42; rel.LastDiplomacyTick=999; rel.Standing=33;
    econ.DiplomaticEventsCount=7;
    string path=TempFile();
    try{
        WorldSave.Save(aw,path);
        var reloaded=WorldSave.Load(path); var re=reloaded.Economy;
        var rr=re.GetRelation(2,1);
        Assert(rr.DeliveriesCompleted==42 && rr.LastDiplomacyTick==999 && rr.Standing==33,"relation diplomacy fields round-trip");
        Assert(re.DiplomaticEventsCount==7,"DiplomaticEventsCount round-trips");
        AutonomyEngine.Run(aw,10,verifyEveryTick:true); AutonomyEngine.Run(reloaded,10,verifyEveryTick:true);
        Assert(re.LaborPoolCredits==econ.LaborPoolCredits && re.TotalDeliveries==econ.TotalDeliveries,"deterministic continuation after diplomacy round-trip");
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Slice 6 shipyard builds patrol consuming inputs, transferring fuel and paying LaborPool",()=>{
    var w=Scenarios.Create("frontier",42,30);
    var yard=w.Stations.First(s=>s.Role=="shipyard");
    var firm=w.GetFirm(yard.OwnerFirmId); long poolBefore=w.LaborPoolCredits;
    int m0=yard.GetStock(Commodity.Metal), h0=yard.GetStock(Commodity.HullParts), e0=yard.GetStock(Commodity.Electronics), f0=yard.GetStock(Commodity.Fuel);
    Assert(Simulator.TryBuildPatrol(w,yard),"stocked shipyard should build patrol");
    Assert(w.Patrols.Count==1 && w.PatrolsBuilt==1,"patrol spawned and counted");
    var p=w.Patrols[0]; Assert(p.Fuel==Simulator.PatrolFuel && p.HomeSystemId==yard.SystemId && p.OwnerFirmId==yard.OwnerFirmId,"patrol fuel/home/owner");
    Assert(yard.GetStock(Commodity.Metal)==m0-Simulator.PatrolMetal && yard.GetStock(Commodity.HullParts)==h0-Simulator.PatrolHullParts && yard.GetStock(Commodity.Electronics)==e0-Simulator.PatrolElectronics && yard.GetStock(Commodity.Fuel)==f0-Simulator.PatrolFuel,"inputs and fuel transferred exactly");
    Assert(w.Inventory.ConsumedByRecipe[Commodity.Metal]==Simulator.PatrolMetal && w.Inventory.ConsumedByRecipe[Commodity.HullParts]==Simulator.PatrolHullParts && w.Inventory.ConsumedByRecipe[Commodity.Electronics]==Simulator.PatrolElectronics,"consumed inputs booked");
    Assert(w.LaborPoolCredits==poolBefore+Simulator.PatrolCreditCost,"build fee paid to LaborPool");
    Assert(w.Events.Any(e=>e.Kind=="patrol_built"),"patrol_built logged");
    EconomyChecks.Reconcile(w);
    foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics,Commodity.Fuel}){
        var w2=Scenarios.Create("frontier",42,30); var y2=w2.Stations.First(s=>s.Role=="shipyard");
        w2.Inventory.Founding[c]-=y2.GetStock(c); y2.Stock[c]=0;
        Assert(!Simulator.TryBuildPatrol(w2,y2),$"missing {c} should block patrol build"); Assert(w2.Patrols.Count==0,"blocked build adds no patrol"); EconomyChecks.Reconcile(w2);
    }
    Simulator.Run(w,5,verifyEveryTick:true); // patrol wages/movement conserve every tick
});
Test("Slice 6 patrol suppresses piracy on patrolled lane, unpatrolled lane loses conserved cargo",()=>{
    // Patrolled: patrol at endpoint, PiracyRate=1 forces a roll on any crossing.
    var w=Scenarios.Create("frontier",42,30); w.PiracyRate=1.0;
    var h=w.Haulers[0]; var src=w.Stations.First(s=>s.GetStock(Commodity.Metal)>=7 && s.GetCapacity(Commodity.Metal)>=7); src.Stock[Commodity.Metal]-=7;
    h.CargoKind=Commodity.Metal; h.CargoQty=7; h.CurrentSystemId=src.SystemId;
    var guard=new PatrolShip{Id=0,Name="PAT-0",OwnerFirmId=h.OwnerFirmId,FactionId=1,HomeSystemId=src.SystemId,CurrentSystemId=src.SystemId,TargetSystemId=src.SystemId,Fuel=20,FuelCapacity=60,WagePerTick=2};
    w.Inventory.Founding[Commodity.Fuel]+=20; w.Patrols.Add(guard);
    // Drive a lane crossing via a contract to a neighbouring system.
    var lane=w.Map.Lanes.First(l=>l.A==src.SystemId||l.B==src.SystemId); int destSys=lane.A==src.SystemId?lane.B:lane.A;
    var dst=w.Stations.FirstOrDefault(s=>s.SystemId==destSys && s.AvailableSpace(Commodity.Metal)>=7) ?? w.Stations.First(s=>s.AvailableSpace(Commodity.Metal)>=7);
    dst.ReservedIn[Commodity.Metal]=dst.GetReservedIn(Commodity.Metal)+7; h.ActiveContract=new TradeContract{SourceStationId=src.Id,DestStationId=dst.Id,Commodity=Commodity.Metal,Quantity=7,Route=[src.SystemId,destSys],RouteStep=0,PickedUp=true,CreatedTick=w.Tick};
    h.State=HaulerState.HeadingToDropoff;
    for(int i=0;i<10 && w.RaidsPrevented==0;i++){ guard.CurrentSystemId=src.SystemId; guard.TargetSystemId=src.SystemId; Simulator.Step(w); EconomyChecks.Reconcile(w); } // hauler crosses; patrol at endpoint prevents raid
    Assert(w.RaidsPrevented>=1 && w.Patrols[0].RaidsPrevented>=1,"patrol should prevent raid");
    Assert(w.PiracyIncidents==0,"no piracy incident when patrolled");
    Assert(w.Events.Any(e=>e.Kind=="patrol_prevented_raid"),"prevention logged");
    EconomyChecks.Reconcile(w);
    // Unpatrolled: same setup, no patrol -> cargo destroyed, escrow released.
    var w2=Scenarios.Create("frontier",42,30); w2.PiracyRate=1.0;
    var h2=w2.Haulers[0]; var src2=w2.Stations.First(s=>s.GetStock(Commodity.Metal)>=7 && s.GetCapacity(Commodity.Metal)>=7); src2.Stock[Commodity.Metal]-=7;
    h2.CargoKind=Commodity.Metal; h2.CargoQty=7; h2.CurrentSystemId=src2.SystemId;
    var lane2=w2.Map.Lanes.First(l=>l.A==src2.SystemId||l.B==src2.SystemId); int dest2=lane2.A==src2.SystemId?lane2.B:lane2.A;
    var dst2=w2.Stations.FirstOrDefault(s=>s.SystemId==dest2 && s.AvailableSpace(Commodity.Metal)>=7) ?? w2.Stations.First(s=>s.AvailableSpace(Commodity.Metal)>=7);
    dst2.ReservedIn[Commodity.Metal]=dst2.GetReservedIn(Commodity.Metal)+7; h2.ActiveContract=new TradeContract{SourceStationId=src2.Id,DestStationId=dst2.Id,Commodity=Commodity.Metal,Quantity=7,Route=[src2.SystemId,dest2],RouteStep=0,PickedUp=true,CreatedTick=w2.Tick};
    h2.State=HaulerState.HeadingToDropoff;
    long destroyedBefore=w2.Inventory.DestroyedInTransit[Commodity.Metal];
    for(int i=0;i<10 && w2.PiracyIncidents==0;i++) Simulator.Step(w2);
    Assert(w2.PiracyIncidents>=1,"unpatrolled lane should suffer piracy");
    Assert(w2.Inventory.DestroyedInTransit[Commodity.Metal]>destroyedBefore,"cargo loss booked to DestroyedInTransit");
    EconomyChecks.Reconcile(w2);
});
Test("Slice 6 patrol clears active route blockade deterministically",()=>{
    var w=Scenarios.Create("frontier",42,30);
    var lane=w.Map.Lanes[0];
    Simulator.AddDisruption(w,lane.A,lane.B,w.Tick+1,null,"test blockade");
    w.Inventory.Founding[Commodity.Fuel]+=20; w.Patrols.Add(new PatrolShip{Id=0,Name="PAT-0",OwnerFirmId=w.Firms[0].Id,FactionId=1,HomeSystemId=lane.A,CurrentSystemId=lane.A,TargetSystemId=lane.A,Fuel=20,FuelCapacity=60,WagePerTick=2});
    w.Tick++; Simulator.StepPatrols(w);
    Assert(w.BlockadesCleared==1 && w.Patrols[0].BlockadesCleared==1,"patrol should clear blockade");
    Assert(!Pathfinding.IsLaneDisrupted(w,lane.A,lane.B),"lane should be reopened");
    Assert(w.Events.Any(e=>e.Kind=="patrol_cleared_blockade"),"clearance logged");
    EconomyChecks.Reconcile(w);
});
Test("Slice 6 patrol telemetry and WorldSave round-trip preserve patrols, fuel and counters",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); AutonomyEngine.Run(aw,10,verifyEveryTick:true);
    var econ=aw.Economy; var yard=econ.Stations.FirstOrDefault(s=>s.Role=="shipyard");
    if(yard!=null) Simulator.TryBuildPatrol(econ,yard);
    if(econ.Patrols.Count==0){ econ.Inventory.Founding[Commodity.Fuel]+=17; econ.Patrols.Add(new PatrolShip{Id=0,Name="PAT-0",OwnerFirmId=econ.Firms[0].Id,FactionId=1,HomeSystemId=0,CurrentSystemId=0,TargetSystemId=0,Fuel=17,FuelCapacity=60,WagePerTick=2,PatrolsCompleted=3,RaidsPrevented=2,BlockadesCleared=1}); }
    econ.PatrolsBuilt=2; econ.RaidsPrevented=2; econ.BlockadesCleared=1; econ.PiracyIncidents=4; econ.PiracyRate=0.25;
    var report=EconomyReporting.BuildReport(econ,10,true); string json=JsonSerializer.Serialize(report);
    using var doc=JsonDocument.Parse(json);
    Assert(doc.RootElement.TryGetProperty("Patrols",out var pat),"report includes Patrols");
    Assert(pat.GetProperty("ActivePatrols").GetInt32()==econ.Patrols.Count && pat.GetProperty("PatrolsBuilt").GetInt32()==2 && pat.GetProperty("PiracyIncidents").GetInt32()==4,"patrol telemetry matches");
    string path=TempFile();
    try{
        WorldSave.Save(aw,path); var reloaded=WorldSave.Load(path); var re=reloaded.Economy;
        Assert(re.Patrols.Count==econ.Patrols.Count && re.Patrols[0].Fuel==econ.Patrols[0].Fuel && re.Patrols[0].Name==econ.Patrols[0].Name,"patrol ships and fuel round-trip");
        Assert(re.PatrolsBuilt==2 && re.RaidsPrevented==2 && re.BlockadesCleared==1 && re.PiracyIncidents==4 && re.PiracyRate==0.25,"patrol counters and rate round-trip");
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Slice 8 destroyed linked patrol is removed, fuel conserved, and shipyard builds replacement",()=>{
    var w=Scenarios.Create("frontier",42,30); w.PiracyRate=0.5;
    var yard=w.Stations.First(s=>s.Role=="shipyard");
    w.Inventory.Founding[Commodity.Fuel]+=20;
    w.Patrols.Add(new PatrolShip{Id=0,Name="PAT-0",OwnerFirmId=yard.OwnerFirmId,FactionId=1,HomeSystemId=yard.SystemId,CurrentSystemId=yard.SystemId,TargetSystemId=yard.SystemId,Fuel=20,FuelCapacity=60,WagePerTick=2});
    long fuelDestroyedBefore=w.Inventory.DestroyedInTransit[Commodity.Fuel];
    var battle=new CombatWorld{ ScenarioName="patrol-loss", Mode=CombatMode.Arena, Seed=7, RngState=7 };
    var ship=CombatEngine.SpawnShip(battle,"PAT-0",0,"patrol_frigate",0,0,0,FleetOrder.Hold,linkedPatrolId:0);
    ship.Alive=false;
    CombatEngine.ApplyOutcomeToEconomy(battle,w);
    Assert(w.Patrols.Count==0,"destroyed patrol removed from economy");
    Assert(w.Inventory.DestroyedInTransit[Commodity.Fuel]==fuelDestroyedBefore+20,"patrol fuel conserved in DestroyedInTransit");
    Assert(w.PatrolsLost==1,"PatrolsLost incremented");
    Assert(w.Events.Any(e=>e.Kind=="patrol_lost_in_combat"),"patrol_lost_in_combat logged");
    EconomyChecks.Reconcile(w);
    int builtBefore=w.PatrolsBuilt;
    Simulator.Step(w); EconomyChecks.Reconcile(w);
    Assert(w.Patrols.Count==1 && w.PatrolsBuilt>builtBefore,"shipyard builds replacement patrol when PiracyRate>0 and inputs stocked");
});
Test("Slice 8 damaged surviving linked patrol pays conserved hull repair credits",()=>{
    var w=Scenarios.Create("frontier",42,30);
    var yard=w.Stations.First(s=>s.Role=="shipyard");
    w.Inventory.Founding[Commodity.Fuel]+=20;
    w.Patrols.Add(new PatrolShip{Id=0,Name="PAT-0",OwnerFirmId=yard.OwnerFirmId,FactionId=1,HomeSystemId=yard.SystemId,CurrentSystemId=yard.SystemId,TargetSystemId=yard.SystemId,Fuel=20,FuelCapacity=60,WagePerTick=2});
    var owner=w.GetFirm(yard.OwnerFirmId); long firmBefore=owner.Credits, poolBefore=w.LaborPoolCredits;
    var battle=new CombatWorld{ ScenarioName="patrol-damage", Mode=CombatMode.Arena, Seed=7, RngState=7 };
    var ship=CombatEngine.SpawnShip(battle,"PAT-0",0,"patrol_frigate",0,0,0,FleetOrder.Hold,linkedPatrolId:0);
    ship.HullHp=ship.Hull.MaxHull*0.5;
    long expected=Math.Min(firmBefore,(long)Math.Ceiling(0.5*150.0));
    CombatEngine.ApplyOutcomeToEconomy(battle,w);
    Assert(w.Patrols.Count==1,"damaged patrol survives");
    Assert(owner.Credits==firmBefore-expected && w.LaborPoolCredits==poolBefore+expected,"repair credits conserved to LaborPool");
    Assert(w.CombatRepairCreditsSpent==expected,"CombatRepairCreditsSpent incremented");
    Assert(w.Events.Any(e=>e.Kind=="patrol_repaired"),"patrol_repaired logged");
    EconomyChecks.Reconcile(w);
});
Test("Slice 8 PatrolsLost and CombatRepairCreditsSpent round-trip through WorldSave and telemetry",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); AutonomyEngine.Run(aw,5,verifyEveryTick:true);
    aw.Economy.PatrolsLost=3; aw.Economy.CombatRepairCreditsSpent=1234;
    var report=EconomyReporting.BuildReport(aw.Economy,10,true); string json=JsonSerializer.Serialize(report);
    using var doc=JsonDocument.Parse(json);
    Assert(doc.RootElement.TryGetProperty("Patrols",out var pat) && pat.GetProperty("PatrolsLost").GetInt32()==3 && pat.GetProperty("CombatRepairCreditsSpent").GetInt64()==1234,"patrol telemetry includes loss/repair counters");
    string path=TempFile();
    try{ WorldSave.Save(aw,path); var reloaded=WorldSave.Load(path);
        Assert(reloaded.Economy.PatrolsLost==3 && reloaded.Economy.CombatRepairCreditsSpent==1234,"counters round-trip through WorldSave");
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Slice 10 combat decays player and patrol CR and awards bounded conserved salvage",()=>{
    var w=Scenarios.Create("frontier",42,30);
    var p=PlayerActions.EnablePlayer(w,"Capt. Salvage",startingCredits:4000);
    p.CombatReadiness=1.0; p.Fuel=60; p.FuelCapacity=70; p.CargoCapacity=16;
    var yard=w.Stations.First(s=>s.Role=="shipyard");
    w.Inventory.Founding[Commodity.Fuel]+=20;
    w.Patrols.Add(new PatrolShip{Id=0,Name="PAT-0",OwnerFirmId=yard.OwnerFirmId,FactionId=1,HomeSystemId=yard.SystemId,CurrentSystemId=yard.SystemId,TargetSystemId=yard.SystemId,Fuel=20,FuelCapacity=60,WagePerTick=2,CombatReadiness=1.0});
    var battle=new CombatWorld{ ScenarioName="salvage", Mode=CombatMode.Arena, Seed=7, RngState=7 };
    CombatEngine.SpawnShip(battle,"Player",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    CombatEngine.SpawnShip(battle,"PAT-0",0,"patrol_frigate",0,0,0,FleetOrder.Hold,linkedPatrolId:0);
    var e1=CombatEngine.SpawnShip(battle,"R1",1,"raider_corvette",120,0,Math.PI);
    var e2=CombatEngine.SpawnShip(battle,"R2",1,"raider_corvette",120,60,Math.PI);
    e1.Alive=false; e2.Alive=false;
    CombatEngine.ApplyOutcomeToEconomy(battle,w);
    Assert(Math.Abs(p.CombatReadiness-0.85)<1e-9,$"player CR decayed to 0.85, got {p.CombatReadiness}");
    Assert(Math.Abs(w.Patrols[0].CombatReadiness-0.88)<1e-9,$"patrol CR decayed to 0.88, got {w.Patrols[0].CombatReadiness}");
    Assert(p.GetCargo(Commodity.Metal)==4 && p.GetCargo(Commodity.Supplies)==2 && p.Fuel==64,"salvage: 2 wrecks yield 4 Metal, 4 Fuel, 2 Supplies");
    Assert(w.Inventory.Salvaged[Commodity.Metal]==4 && w.Inventory.Salvaged[Commodity.Fuel]==4 && w.Inventory.Salvaged[Commodity.Supplies]==2,"Salvaged ledger exact");
    Assert(w.TotalSalvageUnitsRecovered==10,"TotalSalvageUnitsRecovered counts units");
    EconomyChecks.Reconcile(w);
    // Bounded: tiny hold and nearly full tank take only what fits.
    var w2=Scenarios.Create("frontier",42,30);
    var p2=PlayerActions.EnablePlayer(w2,"Capt. Bounded",startingCredits:4000);
    p2.CombatReadiness=1.0; p2.Fuel=69; p2.FuelCapacity=70; p2.CargoCapacity=3;
    w2.Inventory.Founding[Commodity.Fuel]+=9; // account for test-seeded extra tank fuel
    var b2=new CombatWorld{ ScenarioName="salvage-bounded", Mode=CombatMode.Arena, Seed=7, RngState=7 };
    CombatEngine.SpawnShip(b2,"Player",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    var dead=CombatEngine.SpawnShip(b2,"R1",1,"raider_corvette",120,0,Math.PI); dead.Alive=false;
    CombatEngine.ApplyOutcomeToEconomy(b2,w2);
    Assert(p2.GetCargo(Commodity.Metal)==2 && p2.GetCargo(Commodity.Supplies)==1 && p2.Fuel==70,"salvage bounded by cargo space and fuel tank");
    Assert(w2.Inventory.Salvaged[Commodity.Metal]==2 && w2.Inventory.Salvaged[Commodity.Fuel]==1 && w2.Inventory.Salvaged[Commodity.Supplies]==1 && w2.TotalSalvageUnitsRecovered==4,"bounded salvage ledger exact");
    EconomyChecks.Reconcile(w2);
});
Test("Slice 10 supply-based CR recovery consumes Supplies with exact conservation",()=>{
    var w=Scenarios.Create("frontier",42,30);
    var p=PlayerActions.EnablePlayer(w,"Capt. Recovery",startingCredits:4000);
    p.CombatReadiness=0.5; p.Cargo[Commodity.Supplies]=2;
    w.Inventory.Founding[Commodity.Supplies]+=2; // account for test-seeded cargo
    long consumedBefore=w.Inventory.ConsumedByDemand[Commodity.Supplies];
    Assert(Simulator.RecoverPlayerReadiness(w),"player recovery should fire");
    Assert(Math.Abs(p.CombatReadiness-0.7)<1e-9 && p.GetCargo(Commodity.Supplies)==1,"player CR +0.20 for 1 Supplies");
    Assert(w.Inventory.ConsumedByDemand[Commodity.Supplies]==consumedBefore+1,"player recovery booked to ConsumedByDemand");
    EconomyChecks.Reconcile(w);
    // Patrol at a station with Supplies.
    var st=w.Stations.First(s=>s.GetCapacity(Commodity.Supplies)>0);
    w.Inventory.Founding[Commodity.Supplies]+=5; st.Stock[Commodity.Supplies]=st.GetStock(Commodity.Supplies)+5;
    w.Inventory.Founding[Commodity.Fuel]+=20; // account for test-seeded patrol fuel
    w.Patrols.Add(new PatrolShip{Id=0,Name="PAT-0",OwnerFirmId=st.OwnerFirmId,FactionId=1,HomeSystemId=st.SystemId,CurrentSystemId=st.SystemId,TargetSystemId=st.SystemId,Fuel=20,FuelCapacity=60,WagePerTick=2,CombatReadiness=0.5});
    long consumed2=w.Inventory.ConsumedByDemand[Commodity.Supplies];
    int suppliesTotalBefore=w.Stations.Sum(s=>s.GetStock(Commodity.Supplies));
    Simulator.StepPatrols(w);
    Assert(Math.Abs(w.Patrols[0].CombatReadiness-0.7)<1e-9,$"patrol CR +0.20, got {w.Patrols[0].CombatReadiness}");
    Assert(w.Stations.Sum(s=>s.GetStock(Commodity.Supplies))==suppliesTotalBefore-1 && w.Inventory.ConsumedByDemand[Commodity.Supplies]==consumed2+1,"patrol recovery consumed 1 station Supplies, booked to ConsumedByDemand");
    EconomyChecks.Reconcile(w);
});
Test("Slice 10 WorldSave round-trip preserves CR, salvage counter and Salvaged ledger",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); AutonomyEngine.Run(aw,5,verifyEveryTick:true);
    var econ=aw.Economy;
    var p=PlayerActions.EnablePlayer(econ,"Capt. Save",startingCredits:4000);
    p.CombatReadiness=0.42; p.Cargo[Commodity.Metal]=3; p.Cargo[Commodity.Supplies]=2; p.Fuel+=1;
    econ.Inventory.Salvaged[Commodity.Metal]=3; econ.Inventory.Salvaged[Commodity.Supplies]=2; econ.Inventory.Salvaged[Commodity.Fuel]=1;
    econ.TotalSalvageUnitsRecovered=6;
    econ.Inventory.Founding[Commodity.Fuel]+=17; // account for test-seeded patrol fuel
    econ.Patrols.Add(new PatrolShip{Id=0,Name="PAT-0",OwnerFirmId=econ.Firms[0].Id,FactionId=1,HomeSystemId=0,CurrentSystemId=0,TargetSystemId=0,Fuel=17,FuelCapacity=60,WagePerTick=2,CombatReadiness=0.33});
    var report=EconomyReporting.BuildReport(econ,10,true); string json=JsonSerializer.Serialize(report);
    using var doc=JsonDocument.Parse(json);
    Assert(doc.RootElement.TryGetProperty("Salvage",out var salv) && salv.GetProperty("TotalSalvageUnitsRecovered").GetInt32()==6 && salv.GetProperty("PlayerCombatReadiness").GetDouble()==0.42,"reporting includes salvage telemetry and player CR");
    string path=TempFile();
    try{
        WorldSave.Save(aw,path); var reloaded=WorldSave.Load(path); var re=reloaded.Economy;
        Assert(re.Player!=null && Math.Abs(re.Player.CombatReadiness-0.42)<1e-9,"player CR round-trips");
        Assert(re.TotalSalvageUnitsRecovered==6,"TotalSalvageUnitsRecovered round-trips");
        Assert(re.Inventory.Salvaged[Commodity.Metal]==3 && re.Inventory.Salvaged[Commodity.Supplies]==2 && re.Inventory.Salvaged[Commodity.Fuel]==1,"Salvaged ledger round-trips");
        Assert(re.Patrols.Count==1 && Math.Abs(re.Patrols[0].CombatReadiness-0.33)<1e-9,"patrol CR round-trips");
        EconomyChecks.Reconcile(re);
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Slice 11 trading improves standing and hostile standing blocks docking",()=>{
    var w=Scenarios.MinimalCycle(42);
    w.Factions.Add(new Faction{Id=1,Name="Test Hegemony",Code="TH"});
    w.GetFirm(w.Stations[1].OwnerFirmId).FactionId=1;
    var p=PlayerActions.EnablePlayer(w,"Capt. Standing",startingCredits:4000);
    Assert(p.GetStanding(1)==0,"default standing is 0");
    Assert(PlayerActions.BuyCommodity(w,Commodity.Ore,1).Ok,"buy at faction station succeeds");
    Assert(p.GetStanding(1)==1,$"trade improves standing, got {p.GetStanding(1)}");
    p.AdjustStanding(1,-51); Assert(p.GetStanding(1)==-50,"standing clamped/set to -50");
    Assert(PlayerActions.JumpToSystem(w,0).Ok,"jump to mine system");
    w.GetFirm(w.Stations[0].OwnerFirmId).FactionId=1;
    var dock=PlayerActions.Dock(w,0);
    Assert(!dock.Ok && dock.Message=="Hostile faction refuses docking.","hostile faction refuses docking: "+dock.Message);
    Assert(p.DockedStationId!=0,"failed hostile dock does not dock");
    EconomyChecks.Reconcile(w);
});
Test("Slice 11 negative standing applies conserved 10% tariff to LaborPool",()=>{
    var w=Scenarios.MinimalCycle(42);
    w.Factions.Add(new Faction{Id=1,Name="Test Hegemony",Code="TH"});
    w.GetFirm(w.Stations[1].OwnerFirmId).FactionId=1;
    var p=PlayerActions.EnablePlayer(w,"Capt. Tariff",startingCredits:4000);
    p.AdjustStanding(1,-10);
    long poolBefore=w.LaborPoolCredits;
    int unit=PlayerActions.GetStationSellPrice(w.Stations[1],Commodity.Ore);
    var buy=PlayerActions.BuyCommodity(w,Commodity.Ore,2);
    Assert(buy.Ok,buy.Message);
    long expected=Math.Max(1,(2L*unit)/10);
    Assert(w.LaborPoolCredits==poolBefore+expected,$"buy tariff {expected} to LaborPool, pool {poolBefore}->{w.LaborPoolCredits}");
    Assert(w.MoneyLedger.Any(e=>e.Reason=="player_faction_tariff" && e.ToAccountId==EconomyWorld.LaborPoolAccountId && e.Amount==expected),"tariff ledger entry");
    Assert(p.GetStanding(1)==-9,"standing improves after tariffed trade");
    EconomyChecks.Reconcile(w);
    // Sell side: give cargo, set negative standing again, sell at faction station.
    p.Cargo[Commodity.Ore]=p.GetCargo(Commodity.Ore)+1; w.Inventory.Founding[Commodity.Ore]+=1;
    p.AdjustStanding(1,-20);
    poolBefore=w.LaborPoolCredits;
    int sellUnit=PlayerActions.GetStationBuyPrice(w.Stations[1],Commodity.Ore);
    Assert(PlayerActions.SellCommodity(w,Commodity.Ore,1).Ok,"sell at faction station succeeds");
    Assert(w.LaborPoolCredits==poolBefore+Math.Max(1,sellUnit/10),"sell tariff to LaborPool");
    EconomyChecks.Reconcile(w);
});
Test("Slice 11 commission requires +25, pays conserved stipend, stops on resignation",()=>{
    var w=Scenarios.MinimalCycle(42);
    w.Factions.Add(new Faction{Id=1,Name="Test Hegemony",Code="TH"});
    var p=PlayerActions.EnablePlayer(w,"Capt. Commission",startingCredits:4000);
    p.AdjustStanding(1,24);
    Assert(!PlayerActions.AcceptCommission(w,1).Ok,"commission rejected below +25");
    Assert(!PlayerActions.AcceptCommission(w,99).Ok,"commission rejected for unknown faction");
    p.AdjustStanding(1,1);
    var acc=PlayerActions.AcceptCommission(w,1);
    Assert(acc.Ok,acc.Message); Assert(p.CommissionFactionId==1,"commission set");
    Assert(w.Events.Any(e=>e.Kind=="player_commission"),"commission event logged");
    long poolDelta=10000-w.LaborPoolCredits; w.LaborPoolCredits=10000; w.InitialTotalCredits+=poolDelta;
    p.LastStipendTick=w.Tick-100;
    long creditsBefore=PlayerActions.GetPlayerFirm(w).Credits;
    Simulator.Step(w); EconomyChecks.Reconcile(w);
    Assert(p.TotalStipendsReceived==250,$"stipend total 250, got {p.TotalStipendsReceived}");
    Assert(PlayerActions.GetPlayerFirm(w).Credits==creditsBefore+250,"player firm received exactly 250 stipend");
    Assert(w.Events.Any(e=>e.Kind=="commission_stipend"),"stipend event logged");
    Assert(PlayerActions.ResignCommission(w).Ok,"resignation succeeds");
    Assert(p.CommissionFactionId==null && w.Events.Any(e=>e.Kind=="player_commission_resigned"),"resignation clears and logs");
    p.LastStipendTick=w.Tick-100;
    Simulator.Step(w); EconomyChecks.Reconcile(w);
    Assert(p.TotalStipendsReceived==250,"no stipend after resignation");
    EconomyChecks.Reconcile(w);
});
Test("Slice 11 WorldSave and Campaign round-trip standing and commission state",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); AutonomyEngine.Run(aw,5,verifyEveryTick:true);
    var econ=aw.Economy;
    var p=PlayerActions.EnablePlayer(econ,"Capt. Save11",startingCredits:4000);
    p.AdjustStanding(1,30); p.AdjustStanding(2,-60); p.CommissionFactionId=1; p.LastStipendTick=123; p.TotalStipendsReceived=500;
    string path=TempFile();
    try{
        WorldSave.Save(aw,path); var reloaded=WorldSave.Load(path); var rp=reloaded.Economy.Player!;
        Assert(rp.GetStanding(1)==30 && rp.GetStanding(2)==-60 && rp.GetStanding(3)==0,"standing round-trips");
        Assert(rp.CommissionFactionId==1 && rp.LastStipendTick==123 && rp.TotalStipendsReceived==500,"commission state round-trips");
        EconomyChecks.Reconcile(reloaded.Economy);
    } finally { if(File.Exists(path)) File.Delete(path); }
    var camp=CampaignEngine.StartNew(seed:42,systems:15,hardCap:18);
    var cp=camp.World.Economy.Player!; cp.AdjustStanding(1,40); cp.CommissionFactionId=1; cp.LastStipendTick=77; cp.TotalStipendsReceived=250;
    string cpath=TempFile();
    try{
        CampaignEngine.Save(camp,cpath); var loaded=CampaignEngine.Load(cpath); var lp=loaded.World.Economy.Player!;
        Assert(lp.GetStanding(1)==40 && lp.CommissionFactionId==1 && lp.LastStipendTick==77 && lp.TotalStipendsReceived==250,"campaign standing/commission round-trips");
    } finally { if(File.Exists(cpath)) File.Delete(cpath); }
});
Test("Slice 12 station modules install with conserved inputs, credits and exact stat effects",()=>{
    // storage_bay: +50% capacity on all existing keys.
    var w=Scenarios.Create("frontier",42,30); var st=w.Stations.First(s=>s.Production.Count>0);
    var firm=w.GetFirm(st.OwnerFirmId); firm.Credits+=10000; w.InitialTotalCredits+=10000;
    foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ st.Capacity[c]=200; st.Stock[c]=st.GetStock(c)+20; w.Inventory.Founding[c]+=20; }
    int capBefore=st.GetCapacity(Commodity.Metal); long poolBefore=w.LaborPoolCredits; long consumedMetalBefore=w.Inventory.ConsumedByRecipe[Commodity.Metal];
    Assert(Simulator.TryInstallStationModule(w,st,"storage_bay"),"storage_bay installs");
    Assert(st.InstalledModules.Contains("storage_bay") && w.StationModulesBuilt==1,"module recorded and counted");
    Assert(st.GetCapacity(Commodity.Metal)==capBefore*3/2,"capacity +50%");
    Assert(w.Inventory.ConsumedByRecipe[Commodity.Metal]==consumedMetalBefore+4 && w.Inventory.ConsumedByRecipe[Commodity.HullParts]==2,"physical inputs consumed");
    Assert(w.LaborPoolCredits==poolBefore+300,"credit cost paid to LaborPool");
    Assert(w.Events.Any(e=>e.Kind=="station_module_built"),"build logged");
    Assert(!Simulator.TryInstallStationModule(w,st,"storage_bay"),"duplicate install rejected");
    Assert(!Simulator.TryInstallStationModule(w,st,"unknown_module"),"unknown module rejected");
    EconomyChecks.Reconcile(w); Simulator.Run(w,5,verifyEveryTick:true);
    // production_wing: TicksPerCycle -1 (floor 2).
    var w2=Scenarios.Create("frontier",42,30); var st2=w2.Stations.First(s=>s.Production.Count>0);
    var f2=w2.GetFirm(st2.OwnerFirmId); f2.Credits+=10000; w2.InitialTotalCredits+=10000;
    foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ st2.Capacity[c]=200; st2.Stock[c]=st2.GetStock(c)+20; w2.Inventory.Founding[c]+=20; }
    st2.Production[0].TicksPerCycle=5; st2.Production[0].OperatingWage=8;
    Assert(Simulator.TryInstallStationModule(w2,st2,"production_wing"),"production_wing installs");
    Assert(st2.Production[0].TicksPerCycle==4,"production sped up by one tick");
    Assert(w2.Inventory.ConsumedByRecipe[Commodity.Metal]==6 && w2.Inventory.ConsumedByRecipe[Commodity.HullParts]==3 && w2.Inventory.ConsumedByRecipe[Commodity.Electronics]==2,"production_wing inputs consumed");
    EconomyChecks.Reconcile(w2);
    // solar_array: OperatingWage *3/4 (floor 1).
    var w3=Scenarios.Create("frontier",42,30); var st3=w3.Stations.First(s=>s.Production.Count>0);
    var f3=w3.GetFirm(st3.OwnerFirmId); f3.Credits+=10000; w3.InitialTotalCredits+=10000;
    foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ st3.Capacity[c]=200; st3.Stock[c]=st3.GetStock(c)+20; w3.Inventory.Founding[c]+=20; }
    st3.Production[0].OperatingWage=8;
    Assert(Simulator.TryInstallStationModule(w3,st3,"solar_array"),"solar_array installs");
    Assert(st3.Production[0].OperatingWage==6,"wage reduced by 25%");
    EconomyChecks.Reconcile(w3);
    // defense_turret: installs, no production stat change.
    var w4=Scenarios.Create("frontier",42,30); var st4=w4.Stations.First(s=>s.Production.Count>0);
    var f4=w4.GetFirm(st4.OwnerFirmId); f4.Credits+=10000; w4.InitialTotalCredits+=10000;
    foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ st4.Capacity[c]=200; st4.Stock[c]=st4.GetStock(c)+20; w4.Inventory.Founding[c]+=20; }
    int ticksBefore=st4.Production[0].TicksPerCycle;
    Assert(Simulator.TryInstallStationModule(w4,st4,"defense_turret"),"defense_turret installs");
    Assert(st4.Production[0].TicksPerCycle==ticksBefore && w4.StationModulesBuilt==1,"turret has no production effect");
    EconomyChecks.Reconcile(w4);
    // Missing inputs reject with no state change.
    var w5=Scenarios.Create("frontier",42,30); var st5=w5.Stations.First(s=>s.Production.Count>0);
    var f5=w5.GetFirm(st5.OwnerFirmId); f5.Credits+=10000; w5.InitialTotalCredits+=10000;
    foreach(var s in w5.Stations.Where(s=>s.OwnerFirmId==f5.Id)) foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ w5.Inventory.Founding[c]-=s.GetStock(c); s.Stock[c]=0; }
    Assert(!Simulator.TryInstallStationModule(w5,st5,"production_wing"),"missing physical inputs reject");
    Assert(!st5.InstalledModules.Contains("production_wing") && w5.StationModulesBuilt==0,"rejected install changes nothing");
    EconomyChecks.Reconcile(w5);
});
Test("Slice 12 defense_turret suppresses piracy raid on lane touching its system",()=>{
    var w=Scenarios.Create("frontier",42,30); w.PiracyRate=1.0;
    var h=w.Haulers[0]; var src=w.Stations.First(s=>s.GetStock(Commodity.Metal)>=7 && s.GetCapacity(Commodity.Metal)>=7); src.Stock[Commodity.Metal]-=7;
    src.InstalledModules.Add("defense_turret");
    h.CargoKind=Commodity.Metal; h.CargoQty=7; h.CurrentSystemId=src.SystemId;
    var lane=w.Map.Lanes.First(l=>l.A==src.SystemId||l.B==src.SystemId); int destSys=lane.A==src.SystemId?lane.B:lane.A;
    var dst=w.Stations.FirstOrDefault(s=>s.SystemId==destSys && s.AvailableSpace(Commodity.Metal)>=7) ?? w.Stations.First(s=>s.AvailableSpace(Commodity.Metal)>=7);
    dst.ReservedIn[Commodity.Metal]=dst.GetReservedIn(Commodity.Metal)+7; h.ActiveContract=new TradeContract{SourceStationId=src.Id,DestStationId=dst.Id,Commodity=Commodity.Metal,Quantity=7,Route=[src.SystemId,destSys],RouteStep=0,PickedUp=true,CreatedTick=w.Tick};
    h.State=HaulerState.HeadingToDropoff;
    for(int i=0;i<10 && w.RaidsPrevented==0;i++) Simulator.Step(w);
    Assert(w.RaidsPrevented>=1,"turret should prevent raid");
    Assert(w.PiracyIncidents==0,"no piracy incident when turret guards endpoint");
    Assert(w.Events.Any(e=>e.Kind=="turret_prevented_raid"),"turret prevention logged");
    EconomyChecks.Reconcile(w);
});
Test("Slice 12 surplus firm opportunistically installs a station module",()=>{
    var w=Scenarios.Create("frontier",42,30); var st=w.Stations.First(s=>s.Production.Count>0);
    var firm=w.GetFirm(st.OwnerFirmId); firm.StartingCredits=1000; long delta=3000-firm.Credits; firm.Credits=3000; w.InitialTotalCredits+=delta;
    foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ st.Capacity[c]=200; st.Stock[c]=st.GetStock(c)+20; w.Inventory.Founding[c]+=20; }
    Simulator.Step(w); EconomyChecks.Reconcile(w);
    Assert(w.StationModulesBuilt>=1 && w.Stations.Any(s=>s.InstalledModules.Count>0),"surplus firm installed a module");
});
Test("Slice 12 WorldSave and Campaign round-trip InstalledModules and StationModulesBuilt",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); AutonomyEngine.Run(aw,5,verifyEveryTick:true);
    var econ=aw.Economy; var st=econ.Stations.First(s=>s.Production.Count>0);
    var firm=econ.GetFirm(st.OwnerFirmId); firm.Credits+=10000; econ.InitialTotalCredits+=10000;
    foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ st.Capacity[c]=200; st.Stock[c]=st.GetStock(c)+20; econ.Inventory.Founding[c]+=20; }
    Assert(Simulator.TryInstallStationModule(econ,st,"storage_bay"),"install before save");
    var report=EconomyReporting.BuildReport(econ,10,true); string json=JsonSerializer.Serialize(report);
    using var doc=JsonDocument.Parse(json);
    Assert(doc.RootElement.GetProperty("FirmLifecycle").GetProperty("StationModulesBuilt").GetInt32()==1,"telemetry includes StationModulesBuilt");
    string path=TempFile();
    try{ WorldSave.Save(aw,path); var reloaded=WorldSave.Load(path); var re=reloaded.Economy;
        Assert(re.StationModulesBuilt==1,"StationModulesBuilt round-trips");
        Assert(re.Stations[st.Id].InstalledModules.Contains("storage_bay"),"InstalledModules round-trips");
        EconomyChecks.Reconcile(re);
    } finally { if(File.Exists(path)) File.Delete(path); }
    var camp=CampaignEngine.StartNew(seed:42,systems:15,hardCap:18);
    camp.World.Economy.StationModulesBuilt=2; camp.World.Economy.Stations[0].InstalledModules.Add("defense_turret");
    string cpath=TempFile();
    try{ CampaignEngine.Save(camp,cpath); var loaded=CampaignEngine.Load(cpath);
        Assert(loaded.World.Economy.StationModulesBuilt==2,"campaign StationModulesBuilt round-trips");
        Assert(loaded.World.Economy.Stations[0].InstalledModules.Contains("defense_turret"),"campaign InstalledModules round-trips");
    } finally { if(File.Exists(cpath)) File.Delete(cpath); }
});
Test("Slice 13 resource_boom boosts reserve regrowth",()=>{
    var w=Scenarios.Create("frontier",42,15); w.EnableGalaxyEvents=true;
    var r=w.Reserves.First(); r.Remaining=Math.Max(0,r.Max-10); int before=r.Remaining; w.Tick=10;
    var ev=Simulator.TriggerGalaxyEvent(w,"resource_boom",r.SystemId); Assert(ev!=null && ev.IsActiveAt(10),"boom active");
    Simulator.StepGalaxyEvents(w); Assert(r.Remaining>before && r.Remaining<=r.Max,$"boom regrew {before}->{r.Remaining}"); Assert(w.GalaxyEventsTriggered==1,"counter incremented");
    EconomyChecks.Reconcile(w);
});
Test("Slice 13 pirate_surge creates lane disruption",()=>{
    var w=Scenarios.Create("frontier",42,15); w.EnableGalaxyEvents=true; w.Tick=5;
    var ev=Simulator.TriggerGalaxyEvent(w,"pirate_surge",w.Map.Lanes[0].A); Assert(ev!=null,"surge created");
    Assert(w.Disruptions.Any(d=>d.Reason=="Pirate surge" && d.IsActiveAt(w.Tick)),"disruption active");
    EconomyChecks.Reconcile(w);
});
Test("Slice 13 trade_fair posts conserved procurement order",()=>{
    var w=Scenarios.Create("frontier",42,15); w.EnableGalaxyEvents=true; w.Tick=5;
    var st=w.Stations.First(s=>s.Demands.Count>0 && (s.AvailableSpace(Commodity.Fuel)>0||s.AvailableSpace(Commodity.Supplies)>0||s.AvailableSpace(Commodity.Metal)>0));
    w.LaborPoolCredits+=10000; w.InitialTotalCredits+=10000; int before=w.ProcurementOrders.Count; long poolBefore=w.LaborPoolCredits;
    var ev=Simulator.TriggerGalaxyEvent(w,"trade_fair",st.SystemId,st.Id); Assert(ev!=null,"fair created");
    Assert(w.ProcurementOrders.Count==before+1 && w.ProcurementOrders[^1].IsActive(w.Tick),"order posted");
    Assert(w.LaborPoolCredits<poolBefore,"funded from LaborPool");
    EconomyChecks.Reconcile(w);
});
Test("Slice 13 industrial_strike slows production and resolves early",()=>{
    var w=Scenarios.Create("frontier",42,15); w.EnableGalaxyEvents=true;
    var st=w.Stations.First(s=>s.Production.Count>0); var rule=st.Production[0];
    w.Tick=10; var ev=Simulator.TriggerGalaxyEvent(w,"industrial_strike",st.SystemId,st.Id); Assert(ev!=null,"strike created");
    rule.ProgressTicks=rule.TicksPerCycle-1; Simulator.Step(w); // tick 11 (odd): progress skipped
    Assert(rule.ProgressTicks==rule.TicksPerCycle-1,"odd tick progress skipped");
    // Early resolve when Supplies > 50% capacity.
    if(st.GetCapacity(Commodity.Supplies)<=0) st.Capacity[Commodity.Supplies]=100;
    int add=st.GetCapacity(Commodity.Supplies)*3/4 - st.GetStock(Commodity.Supplies); if(add>0){ st.Stock[Commodity.Supplies]=st.GetStock(Commodity.Supplies)+add; w.Inventory.Founding[Commodity.Supplies]+=add; }
    w.Tick=20; Simulator.StepGalaxyEvents(w);
    Assert(ev!.EndTick==20 && w.Events.Any(e=>e.Kind=="galaxy_event_resolved"),"strike resolved early");
    EconomyChecks.Reconcile(w);
});
Test("Slice 13 deterministic 600-tick galaxy-events replay",()=>{
    EconomyWorld Make(){ var w=Scenarios.Create("frontier",42,15); w.EnableGalaxyEvents=true; return w; }
    var w1=Make(); var w2=Make(); Simulator.Run(w1,600,verifyEveryTick:true); Simulator.Run(w2,600,verifyEveryTick:true);
    Assert(w1.GalaxyEventsTriggered>0,"events triggered"); Assert(w1.GalaxyEventsTriggered==w2.GalaxyEventsTriggered,"same trigger count");
    Assert(JsonSerializer.Serialize(w1.ActiveGalaxyEvents)==JsonSerializer.Serialize(w2.ActiveGalaxyEvents),"identical active events");
    Assert(w1.Events.Count(e=>e.Kind=="galaxy_event")==w2.Events.Count(e=>e.Kind=="galaxy_event"),"identical event logs");
    EconomyChecks.Reconcile(w1); EconomyChecks.Reconcile(w2);
});
Test("Slice 13 WorldSave and Campaign round-trip galaxy events",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); var econ=aw.Economy; econ.EnableGalaxyEvents=true; econ.Tick=10;
    Simulator.TriggerGalaxyEvent(econ,"resource_boom",econ.Stations[0].SystemId);
    var st=econ.Stations.First(s=>s.Production.Count>0); Simulator.TriggerGalaxyEvent(econ,"industrial_strike",st.SystemId,st.Id);
    string path=TempFile(); try{ WorldSave.Save(aw,path); var re=WorldSave.Load(path).Economy;
        Assert(re.EnableGalaxyEvents && re.GalaxyEventsTriggered==2 && re.ActiveGalaxyEvents.Count==2,"world save preserves events");
        Assert(re.ActiveGalaxyEvents.Any(e=>e.Kind=="resource_boom") && re.ActiveGalaxyEvents.Any(e=>e.Kind=="industrial_strike"),"kinds preserved");
        EconomyChecks.Reconcile(re);
    } finally { if(File.Exists(path)) File.Delete(path); }
    var camp=CampaignEngine.StartNew(seed:42,systems:15,hardCap:18); var ce=camp.World.Economy; ce.EnableGalaxyEvents=true; ce.Tick=10;
    Simulator.TriggerGalaxyEvent(ce,"resource_boom",ce.Stations[0].SystemId);
    string cpath=TempFile(); try{ CampaignEngine.Save(camp,cpath); var loaded=CampaignEngine.Load(cpath);
        Assert(loaded.World.Economy.EnableGalaxyEvents && loaded.World.Economy.GalaxyEventsTriggered==1 && loaded.World.Economy.ActiveGalaxyEvents.Count==1,"campaign preserves events");
    } finally { if(File.Exists(cpath)) File.Delete(cpath); }
});
Test("Slice 16 BuyEscortShip consumes physical inputs, transfers credits, rejects cleanly",()=>{
    var w=Scenarios.MinimalCycle(42);
    var p=PlayerActions.EnablePlayer(w,"Capt. Escort",startingCredits:4000);
    var st=w.Stations[1]; // docked refinery
    foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ st.Capacity[c]=200; st.Stock[c]=st.GetStock(c)+10; w.Inventory.Founding[c]+=10; }
    long playerBefore=PlayerActions.GetPlayerFirm(w).Credits, ownerBefore=w.GetFirm(st.OwnerFirmId).Credits;
    int metalBefore=st.GetStock(Commodity.Metal), hullBefore=st.GetStock(Commodity.HullParts), elecBefore=st.GetStock(Commodity.Electronics);
    long metalConsBefore=w.Inventory.ConsumedByRecipe[Commodity.Metal], hullConsBefore=w.Inventory.ConsumedByRecipe[Commodity.HullParts], elecConsBefore=w.Inventory.ConsumedByRecipe[Commodity.Electronics];
    var ok=PlayerActions.BuyEscortShip(w,"patrol_frigate","Aegis-1");
    Assert(ok.Ok,ok.Message);
    Assert(p.Escorts.Count==1 && p.Escorts[0].Id==1 && p.Escorts[0].Name=="Aegis-1" && p.Escorts[0].HullId=="patrol_frigate","escort added with deterministic id");
    Assert(st.GetStock(Commodity.Metal)==metalBefore-4 && st.GetStock(Commodity.HullParts)==hullBefore-3 && st.GetStock(Commodity.Electronics)==elecBefore-2,"station stock consumed exactly");
    Assert(w.Inventory.ConsumedByRecipe[Commodity.Metal]==metalConsBefore+4 && w.Inventory.ConsumedByRecipe[Commodity.HullParts]==hullConsBefore+3 && w.Inventory.ConsumedByRecipe[Commodity.Electronics]==elecConsBefore+2,"consumption booked exactly");
    Assert(PlayerActions.GetPlayerFirm(w).Credits==playerBefore-600 && w.GetFirm(st.OwnerFirmId).Credits==ownerBefore+600,"600 cr transferred to station owner");
    Assert(w.Events.Any(e=>e.Kind=="player_bought_escort"),"purchase event logged");
    EconomyChecks.Reconcile(w);
    // Undocked rejection
    PlayerActions.Undock(w);
    Assert(!PlayerActions.BuyEscortShip(w,"interceptor").Ok,"undocked rejected");
    Assert(p.Escorts.Count==1,"no escort added while undocked");
    // Unaffordable rejection
    var w2=Scenarios.MinimalCycle(42); var p2=PlayerActions.EnablePlayer(w2,"Capt. Poor",startingCredits:100);
    var st2=w2.Stations[1]; foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ st2.Capacity[c]=200; st2.Stock[c]=st2.GetStock(c)+10; w2.Inventory.Founding[c]+=10; }
    Assert(!PlayerActions.BuyEscortShip(w2,"patrol_frigate").Ok,"unaffordable rejected");
    Assert(p2.Escorts.Count==0,"no escort when unaffordable");
    // Missing inputs rejection
    var w3=Scenarios.MinimalCycle(42); PlayerActions.EnablePlayer(w3,"Capt. Stockless",startingCredits:4000);
    Assert(!PlayerActions.BuyEscortShip(w3,"patrol_frigate").Ok,"missing inputs rejected");
    Assert(!PlayerActions.BuyEscortShip(w3,"").Ok,"empty hull rejected");
    EconomyChecks.Reconcile(w3);
});
Test("Phase 24 SellEscortShip pays conserved hull-scaled resale, removes escort, rejects undocked/unknown",()=>{
    var w=Scenarios.MinimalCycle(42);
    var p=PlayerActions.EnablePlayer(w,"Capt. Seller",startingCredits:4000);
    var st=w.Stations[1];
    p.Escorts.Add(new PlayerEscortShip{ Id=1, Name="Aegis-1", HullId="patrol_frigate", HullFraction=1.0 });
    p.Escorts.Add(new PlayerEscortShip{ Id=2, Name="Dart-1", HullId="interceptor", HullFraction=0.5 });
    long playerBefore=PlayerActions.GetPlayerFirm(w).Credits, ownerBefore=w.GetFirm(st.OwnerFirmId).Credits;
    var ok=PlayerActions.SellEscortShip(w,1);
    Assert(ok.Ok,ok.Message);
    Assert(p.Escorts.Count==1 && p.Escorts[0].Id==2,"full-hull escort removed");
    Assert(PlayerActions.GetPlayerFirm(w).Credits==playerBefore+300 && w.GetFirm(st.OwnerFirmId).Credits==ownerBefore-300,"300 cr conserved transfer at 100% hull");
    Assert(w.Events.Any(e=>e.Kind=="player_sold_escort"),"player_sold_escort event logged");
    EconomyChecks.Reconcile(w);
    // Hull-scaled: 50% hull -> 150 cr (300*0.5)
    long playerBefore2=PlayerActions.GetPlayerFirm(w).Credits;
    var ok2=PlayerActions.SellEscortShip(w,2);
    Assert(ok2.Ok && ok2.Message.Contains("150"),"50% hull resale is 150 cr: "+ok2.Message);
    Assert(p.Escorts.Count==0,"damaged escort removed");
    Assert(PlayerActions.GetPlayerFirm(w).Credits==playerBefore2+150,"150 cr paid for 50% hull");
    EconomyChecks.Reconcile(w);
    // Unknown id rejected
    Assert(!PlayerActions.SellEscortShip(w,99).Ok,"unknown escort rejected");
    // Undocked rejected
    var w2=Scenarios.MinimalCycle(42); var p2=PlayerActions.EnablePlayer(w2,"Capt. Undocked",startingCredits:4000);
    p2.Escorts.Add(new PlayerEscortShip{ Id=1, Name="Aegis-1", HullId="patrol_frigate", HullFraction=1.0 });
    PlayerActions.Undock(w2);
    Assert(!PlayerActions.SellEscortShip(w2,1).Ok,"undocked rejected");
    Assert(p2.Escorts.Count==1,"escort kept while undocked");
    EconomyChecks.Reconcile(w2);
});
Test("Slice 16 SpawnPlayerEscorts and ApplyOutcomeToEconomy sync hull/CR and losses",()=>{
    var w=Scenarios.MinimalCycle(42);
    var p=PlayerActions.EnablePlayer(w,"Capt. Fleet",startingCredits:4000);
    p.Escorts.Add(new PlayerEscortShip{ Id=1, Name="Aegis-1", HullId="patrol_frigate", CombatReadiness=1.0, HullFraction=0.8 });
    p.Escorts.Add(new PlayerEscortShip{ Id=2, Name="Dart-1", HullId="interceptor", CombatReadiness=1.0, HullFraction=1.0 });
    var battle=new CombatWorld{ ScenarioName="escort-sync", Mode=CombatMode.Arena, Seed=7, RngState=7 };
    var flagship=CombatEngine.SpawnShip(battle,"Flagship",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true);
    CombatEngine.SpawnPlayerEscorts(battle,w,flagship);
    var spawned=battle.Ships.Where(s=>s.LinkedPlayerEscortId.HasValue).ToList();
    Assert(spawned.Count==2,"both escorts spawned");
    Assert(spawned.All(s=>s.Team==0 && s.Order==FleetOrder.Escort && s.EscortTargetId==flagship.Id),"escorts on Team 0 escorting flagship");
    Assert(Math.Abs(spawned.First(s=>s.LinkedPlayerEscortId==1).HullHp-130*0.8)<0.001,"escort hull scaled by HullFraction");
    spawned.First(s=>s.LinkedPlayerEscortId==1).HullHp=65; // half hull
    spawned.First(s=>s.LinkedPlayerEscortId==2).Alive=false;
    CombatEngine.ApplyOutcomeToEconomy(battle,w);
    Assert(p.Escorts.Count==1 && p.Escorts[0].Id==1,"destroyed escort removed");
    Assert(Math.Abs(p.Escorts[0].HullFraction-0.5)<1e-9,"survivor hull fraction synced");
    Assert(Math.Abs(p.Escorts[0].CombatReadiness-0.88)<1e-9,"survivor CR decayed by 0.12");
    Assert(w.Events.Any(e=>e.Kind=="player_escort_lost"),"loss event logged");
    EconomyChecks.Reconcile(w);
});
Test("Phase 33 Veteran ranks: BattleKills, promotion, and SpawnPlayerEscorts skills",()=>{
    // Rank thresholds / labels
    var probe=new PlayerEscortShip();
    Assert(probe.VeteranRank==0 && probe.VeteranLabel=="REGULAR","default rank 0 REGULAR");
    probe.Kills=2; Assert(probe.VeteranRank==1 && probe.VeteranLabel=="VETERAN","2 kills -> Veteran");
    probe.Kills=6; Assert(probe.VeteranRank==2 && probe.VeteranLabel=="ACE","6 kills -> Ace");
    probe.Kills=0; probe.BattlesSurvived=6; Assert(probe.VeteranRank==2,"6 battles -> Ace");
    // Killer BattleKills via projectile kill
    var bw=new CombatWorld{ ScenarioName="vet-kill", Mode=CombatMode.Arena, Seed=7, RngState=7 };
    var killer=CombatEngine.SpawnShip(bw,"Killer",0,"patrol_frigate",100,0,0,FleetOrder.Attack);
    var victim=CombatEngine.SpawnShip(bw,"Victim",1,"interceptor",0,0,Math.PI,FleetOrder.Attack);
    victim.ShieldsUp=false; victim.FrontShield=0; victim.RearShield=0; victim.Armor=0; victim.HullHp=1; victim.Hull=victim.Hull with { ShipSystem=ShipSystemKind.None };
    var proj=new Projectile{ Id=bw.NextProjectileId++, Team=0, SourceShipId=killer.Id, Kind="ballistic", X=victim.X, Y=victim.Y, Vx=0, Vy=0, Damage=100, DamageType=DamageType.Energy, Radius=2.8, RemainingTicks=10, Archetype=WeaponArchetype.Autocannon };
    bw.Projectiles.Add(proj);
    for(int i=0;i<5 && victim.Alive;i++){ proj.X=victim.X; proj.Y=victim.Y; proj.RemainingTicks=10; CombatEngine.Step(bw); }
    Assert(!victim.Alive,"projectile destroyed victim");
    Assert(killer.BattleKills==1,$"killer BattleKills incremented, got {killer.BattleKills}");
    // Spawn skills + outcome transfer / promotion 0->1->2
    var w=Scenarios.MinimalCycle(42);
    var p=PlayerActions.EnablePlayer(w,"Capt. Veteran",startingCredits:4000);
    p.Escorts.Add(new PlayerEscortShip{ Id=1, Name="Vet-1", HullId="patrol_frigate", CombatReadiness=1.0, HullFraction=1.0 });
    var battle=new CombatWorld{ ScenarioName="vet-outcome", Mode=CombatMode.Arena, Seed=7, RngState=7 };
    var flagship=CombatEngine.SpawnShip(battle,"Flagship",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true);
    CombatEngine.SpawnPlayerEscorts(battle,w,flagship);
    var spawned=battle.Ships.First(s=>s.LinkedPlayerEscortId==1);
    Assert(spawned.Skills.Gunnery==0 && spawned.Skills.Shields==0 && spawned.Skills.Helm==0,"regular escort skills 0");
    spawned.BattleKills=2;
    CombatEngine.ApplyOutcomeToEconomy(battle,w);
    Assert(p.Escorts[0].Kills==2 && p.Escorts[0].BattlesSurvived==1 && p.Escorts[0].VeteranRank==1,"outcome transfers kills/battles, promotes to Veteran");
    Assert(w.Events.Any(e=>e.Kind=="escort_promoted"),"escort_promoted event logged");
    var battle2=new CombatWorld{ ScenarioName="vet-outcome2", Mode=CombatMode.Arena, Seed=7, RngState=7 };
    var flagship2=CombatEngine.SpawnShip(battle2,"Flagship",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true);
    CombatEngine.SpawnPlayerEscorts(battle2,w,flagship2);
    var spawned2=battle2.Ships.First(s=>s.LinkedPlayerEscortId==1);
    Assert(spawned2.Skills.Gunnery==1 && spawned2.Skills.Shields==1 && spawned2.Skills.Helm==1,"veteran escort skills 1");
    spawned2.BattleKills=3;
    CombatEngine.ApplyOutcomeToEconomy(battle2,w);
    Assert(p.Escorts[0].Kills==5 && p.Escorts[0].BattlesSurvived==2 && p.Escorts[0].VeteranRank==2,"second outcome promotes to Ace");
    var battle3=new CombatWorld{ ScenarioName="vet-outcome3", Mode=CombatMode.Arena, Seed=7, RngState=7 };
    var flagship3=CombatEngine.SpawnShip(battle3,"Flagship",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true);
    CombatEngine.SpawnPlayerEscorts(battle3,w,flagship3);
    var spawned3=battle3.Ships.First(s=>s.LinkedPlayerEscortId==1);
    Assert(spawned3.Skills.Gunnery==2 && spawned3.Skills.Shields==2 && spawned3.Skills.Helm==2,"ace escort skills 2");
    EconomyChecks.Reconcile(w);
});
Test("Phase 10 FitEscortWeapon transfers conservatively and SpawnPlayerEscorts applies fitted weapon",()=>{
    var w=Scenarios.MinimalCycle(42);
    var p=PlayerActions.EnablePlayer(w,"Capt. Refit",startingCredits:4000);
    p.Escorts.Add(new PlayerEscortShip{ Id=1, Name="Aegis-1", HullId="patrol_frigate", CombatReadiness=1.0, HullFraction=1.0 });
    long playerBefore=PlayerActions.GetPlayerFirm(w).Credits;
    var st=w.GetStation(p.DockedStationId!.Value);
    long ownerBefore=w.GetFirm(st.OwnerFirmId).Credits;
    var ok=PlayerActions.FitEscortWeapon(w,1,0,"plasma_lance",520);
    Assert(ok.Ok,ok.Message);
    Assert(p.Escorts[0].FittedWeapons[0]=="plasma_lance","escort fitted weapon recorded");
    Assert(PlayerActions.GetPlayerFirm(w).Credits==playerBefore-520 && w.GetFirm(st.OwnerFirmId).Credits==ownerBefore+520,"credits transferred conservatively");
    Assert(w.Events.Any(e=>e.Kind=="player_escort_weapon_fitted"),"fit event logged");
    EconomyChecks.Reconcile(w);
    Assert(!PlayerActions.FitEscortWeapon(w,99,0,"plasma_lance",520).Ok,"unknown escort rejected");
    var battle=new CombatWorld{ ScenarioName="escort-refit", Mode=CombatMode.Arena, Seed=7, RngState=7 };
    var flagship=CombatEngine.SpawnShip(battle,"Flagship",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true);
    CombatEngine.SpawnPlayerEscorts(battle,w,flagship);
    var spawned=battle.Ships.First(s=>s.LinkedPlayerEscortId==1);
    Assert(spawned.Turrets[0].Def.Name=="Focused Plasma Lance" && spawned.Turrets[0].Def.Archetype==WeaponArchetype.BeamLance,"spawned escort uses fitted plasma_lance");
    EconomyChecks.Reconcile(w);
});
Test("Slice 16 RecoverPlayerReadiness restores escort CR with Supplies",()=>{
    var w=Scenarios.MinimalCycle(42);
    var p=PlayerActions.EnablePlayer(w,"Capt. Recover",startingCredits:4000);
    p.CombatReadiness=1.0;
    p.Escorts.Add(new PlayerEscortShip{ Id=1, Name="Aegis-1", HullId="patrol_frigate", CombatReadiness=0.5 });
    p.Cargo[Commodity.Supplies]=2; w.Inventory.Founding[Commodity.Supplies]+=2;
    long consumedBefore=w.Inventory.ConsumedByDemand[Commodity.Supplies];
    Assert(Simulator.RecoverPlayerReadiness(w),"escort recovery succeeds");
    Assert(Math.Abs(p.Escorts[0].CombatReadiness-0.7)<1e-9,"escort CR +0.20");
    Assert(p.GetCargo(Commodity.Supplies)==1,"one Supplies consumed");
    Assert(w.Inventory.ConsumedByDemand[Commodity.Supplies]==consumedBefore+1,"Supplies booked to ConsumedByDemand");
    EconomyChecks.Reconcile(w);
});
Test("Slice 16 WorldSave round-trip preserves Player.Escorts",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    var p=PlayerActions.EnablePlayer(aw.Economy,"Capt. Save",startingCredits:4000);
    p.Escorts.Add(new PlayerEscortShip{ Id=1, Name="Aegis-1", HullId="patrol_frigate", CombatReadiness=0.88, HullFraction=0.5 });
    p.Escorts.Add(new PlayerEscortShip{ Id=2, Name="Dart-1", HullId="interceptor", CombatReadiness=1.0, HullFraction=1.0 });
    string path=TempFile();
    try{ WorldSave.Save(aw,path); var re=WorldSave.Load(path).Economy.Player!;
        Assert(re.Escorts.Count==2,"escorts preserved");
        Assert(re.Escorts[0].Id==1 && re.Escorts[0].Name=="Aegis-1" && re.Escorts[0].HullId=="patrol_frigate" && Math.Abs(re.Escorts[0].CombatReadiness-0.88)<1e-9 && Math.Abs(re.Escorts[0].HullFraction-0.5)<1e-9,"first escort fields preserved");
        Assert(re.Escorts[1].Id==2 && re.Escorts[1].HullId=="interceptor","second escort preserved");
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Slice 17 PriceHistory samples every 20 ticks and caps at 60",()=>{
    var w=Scenarios.MinimalCycle(42);
    Simulator.Run(w,40,verifyEveryTick:false);
    Assert(w.PriceHistory.Count==2,$"expected 2 snapshots after 40 ticks, got {w.PriceHistory.Count}");
    Assert(w.PriceHistory[0].Tick==20 && w.PriceHistory[1].Tick==40,"snapshots at ticks 20 and 40");
    Assert(w.PriceHistory.All(s=>s.MeanBuyPrices.Count>0),"snapshots carry mean buy prices");
    var w2=Scenarios.MinimalCycle(42);
    Simulator.Run(w2,1220,verifyEveryTick:false);
    Assert(w2.PriceHistory.Count==60,$"history capped at 60, got {w2.PriceHistory.Count}");
    Assert(w2.PriceHistory[0].Tick==40 && w2.PriceHistory[^1].Tick==1220,"oldest snapshot dropped when capped");
});
Test("Slice 17 ComputeTopTradeOpportunities ranks deterministically, deducts tariffs, excludes embargoes",()=>{
    var cfg=new Settings(Seed:42,Systems:3,Spacing:12,Radius:300,Routing:"prim");
    var systems=new[]{ new StarSystem(0,-110,0,[new Star("K")],2,85,null,"A"), new StarSystem(1,0,0,[new Star("G")],3,50,null,"B"), new StarSystem(2,110,0,[new Star("F")],4,25,null,"C") };
    var map=new Map(Map.CurrentVersion,cfg,systems,new[]{ new Lane(0,1,"lane"), new Lane(1,2,"lane") },[],[]);
    Checks.Validate(map);
    var w=new EconomyWorld{ ScenarioName="advisor", Seed=42, Map=map, Tick=10, LaborPoolCredits=1000 };
    w.Firms.Add(new Firm{ Id=0, Name="Src", FactionId=1, Credits=1000 });
    w.Firms.Add(new Firm{ Id=1, Name="Mid", FactionId=2, Credits=1000 });
    w.Firms.Add(new Firm{ Id=2, Name="Dst", FactionId=1, Credits=1000 });
    w.Stations.Add(new Station{ Id=0, Name="SrcSt", SystemId=0, OwnerFirmId=0 });
    w.Stations.Add(new Station{ Id=1, Name="MidSt", SystemId=1, OwnerFirmId=1 });
    w.Stations.Add(new Station{ Id=2, Name="DstSt", SystemId=2, OwnerFirmId=2 });
    w.Stations[0].Quotes.Add(new MarketQuote(0,0,Commodity.Ore,IsSell:true,UnitPrice:10,AvailableQty:30,IssuedTick:10,MaxAgeTicks:12));
    w.Stations[1].Quotes.Add(new MarketQuote(1,1,Commodity.Ore,IsSell:false,UnitPrice:30,AvailableQty:10,IssuedTick:10,MaxAgeTicks:12));
    w.Stations[2].Quotes.Add(new MarketQuote(2,2,Commodity.Ore,IsSell:false,UnitPrice:25,AvailableQty:30,IssuedTick:10,MaxAgeTicks:12));
    w.SetTariff(1,2,1000);
    var top=EconomyReporting.ComputeTopTradeOpportunities(w,5);
    Assert(top.Count==2,$"expected 2 opportunities, got {top.Count}");
    Assert(top[0].DestStationId==2 && top[0].UnitMargin==15 && top[0].JumpDistance==2 && top[0].AvailableQty==30,"same-faction route ranks first on qty-capped score (15*20 > 17*10)");
    Assert(top[1].DestStationId==1 && top[1].UnitMargin==17 && top[1].JumpDistance==1,"tariff deducted: 30-10-3=17");
    Assert(EconomyReporting.ComputeTopTradeOpportunities(w,5).SequenceEqual(top),"deterministic repeat");
    w.SetEmbargo(1,2,true);
    var afterEmbargo=EconomyReporting.ComputeTopTradeOpportunities(w,5);
    Assert(afterEmbargo.Count==1 && afterEmbargo[0].DestStationId==2,"embargoed cross-faction pair excluded");
    Simulator.AddDisruption(w,0,1,0,100,"blocked"); Simulator.AddDisruption(w,1,2,0,100,"blocked"); w.PathCache.Clear(); w.AdjacencyCache=null; w.AdjacencyTick=-1;
    Assert(EconomyReporting.ComputeTopTradeOpportunities(w,5).Count==0,"unreachable pairs excluded");
});
Test("Slice 17 WorldSave round-trip preserves PriceHistory and report exposes advisor",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    AutonomyEngine.Run(aw,25,verifyEveryTick:true);
    var econ=aw.Economy;
    Assert(econ.PriceHistory.Count>=1,"history sampled before save");
    string json=JsonSerializer.Serialize(EconomyReporting.BuildReport(econ,10,true));
    using var doc=JsonDocument.Parse(json);
    Assert(doc.RootElement.GetProperty("PriceHistoryCount").GetInt32()==econ.PriceHistory.Count,"report PriceHistoryCount");
    Assert(doc.RootElement.TryGetProperty("TopTradeOpportunities",out _),"report includes TopTradeOpportunities");
    string path=TempFile();
    try{ WorldSave.Save(aw,path); var re=WorldSave.Load(path).Economy;
        Assert(re.PriceHistory.Count==econ.PriceHistory.Count,"PriceHistory count round-trips");
        Assert(re.PriceHistory.Select(s=>s.Tick).SequenceEqual(econ.PriceHistory.Select(s=>s.Tick)),"PriceHistory ticks round-trip");
        Assert(re.PriceHistory.SelectMany(s=>s.MeanBuyPrices).SequenceEqual(econ.PriceHistory.SelectMany(s=>s.MeanBuyPrices)),"PriceHistory means round-trip deterministically");
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Slice 18 GetSystemOwnerFactionId scores stations, population, turrets and patrols with lowest-id tie-break",()=>{
    var cfg=new Settings(Seed:42,Systems:4,Spacing:12,Radius:300,Routing:"prim");
    var systems=new[]{ new StarSystem(0,-110,0,[new Star("K")],2,85,null,"A"), new StarSystem(1,0,0,[new Star("G")],3,50,null,"B"), new StarSystem(2,110,0,[new Star("F")],4,25,null,"C"), new StarSystem(3,220,0,[new Star("K")],2,40,null,"D") };
    var map=new Map(Map.CurrentVersion,cfg,systems,new[]{ new Lane(0,1,"lane"), new Lane(1,2,"lane"), new Lane(2,3,"lane") },[],[]);
    Checks.Validate(map);
    var w=new EconomyWorld{ ScenarioName="sovereignty", Seed=42, Map=map, Tick=1, LaborPoolCredits=1000 };
    w.Firms.Add(new Firm{ Id=0, Name="A", FactionId=1, Credits=1000 });
    w.Firms.Add(new Firm{ Id=1, Name="B", FactionId=2, Credits=1000 });
    w.Stations.Add(new Station{ Id=0, Name="S0", SystemId=0, OwnerFirmId=0, Population=10 }); // 20
    var turret=new Station{ Id=1, Name="S1", SystemId=0, OwnerFirmId=1, Population=0 }; turret.InstalledModules.Add("defense_turret"); w.Stations.Add(turret); // 25
    w.Stations.Add(new Station{ Id=2, Name="S2", SystemId=1, OwnerFirmId=0, Population=0 }); // 10
    w.Stations.Add(new Station{ Id=3, Name="S3", SystemId=2, OwnerFirmId=0, Population=0 }); // 10
    w.Stations.Add(new Station{ Id=4, Name="S4", SystemId=2, OwnerFirmId=1, Population=0 }); // 10 tie
    w.Patrols.Add(new PatrolShip{ Id=0, Name="P0", OwnerFirmId=1, FactionId=2, HomeSystemId=1, CurrentSystemId=1, TargetSystemId=1, Fuel=20 }); // +5 to faction 2 in sys 1
    Assert(Simulator.GetSystemOwnerFactionId(w,0)==2,"turret+station score wins system 0");
    Assert(Simulator.GetSystemOwnerFactionId(w,1)==1,"station 10 beats patrol 5 in system 1");
    Assert(Simulator.GetSystemOwnerFactionId(w,2)==1,"tie breaks to lowest FactionId");
    Assert(Simulator.GetSystemOwnerFactionId(w,3)==0,"no presence is unclaimed");
    Assert(Simulator.GetSystemOwnerFactionId(w,0)==Simulator.GetSystemOwnerFactionId(w,0),"deterministic repeat");
    var counts=Simulator.ComputeFactionTerritoryCounts(w);
    Assert(counts.Count==2 && counts[1]==2 && counts[2]==1,$"territory counts 1:2, 2:1 got {string.Join(",",counts.Select(kv=>$"{kv.Key}:{kv.Value}"))}");
});
Test("Slice 18 firm expansion into unclaimed system logs system_claimed and increments SystemsClaimed",()=>{
    var w=Scenarios.Create("minimal",42);
    var firm=w.Firms[0]; firm.FactionId=1;
    var mine=w.Stations[0];
    mine.Capacity[Commodity.Metal]=100; mine.Capacity[Commodity.HullParts]=100;
    w.Inventory.Founding[Commodity.Metal]+=10; w.Inventory.Founding[Commodity.HullParts]+=10;
    mine.Stock[Commodity.Metal]=10; mine.Stock[Commodity.HullParts]=10;
    firm.StartingCredits=1000; firm.Credits=4000; w.InitialTotalCredits=w.LaborPoolCredits+w.Firms.Sum(f=>f.Credits);
    Assert(w.SystemsClaimed==0,"starts unclaimed");
    Assert(Simulator.TryExpandFirm(w,firm),"expansion succeeds");
    Assert(w.SystemsClaimed==1,"SystemsClaimed incremented");
    Assert(w.Events.Any(e=>e.Kind=="system_claimed"),"system_claimed logged");
    EconomyChecks.Reconcile(w);
});
Test("Slice 18 territory reporting and WorldSave round-trip preserve SystemsClaimed",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    AutonomyEngine.Run(aw,10,verifyEveryTick:true);
    var econ=aw.Economy; econ.SystemsClaimed=4;
    string json=JsonSerializer.Serialize(EconomyReporting.BuildReport(econ,10,true));
    using var doc=JsonDocument.Parse(json);
    var fac=doc.RootElement.GetProperty("Factions");
    Assert(fac.GetProperty("SystemsClaimed").GetInt32()==4,"report SystemsClaimed");
    Assert(fac.GetProperty("List").EnumerateArray().All(f=>f.TryGetProperty("SystemsControlled",out _)),"per-faction SystemsControlled in report");
    var counts=Simulator.ComputeFactionTerritoryCounts(econ);
    foreach(var f in fac.GetProperty("List").EnumerateArray())
        Assert(f.GetProperty("SystemsControlled").GetInt32()==counts.GetValueOrDefault(f.GetProperty("Id").GetInt32()),"SystemsControlled matches ComputeFactionTerritoryCounts");
    string path=TempFile();
    try{ WorldSave.Save(aw,path); var re=WorldSave.Load(path).Economy;
        Assert(re.SystemsClaimed==4,"SystemsClaimed round-trips through WorldSave");
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Slice 19 Gunnery reduces weapon soft flux and turret cooldown vs 0/0/0",()=>{
    CombatWorld Make(int gunnery){ var w=new CombatWorld{ScenarioName="gunnery",Mode=CombatMode.Arena,Seed=7,RngState=7}; var p=CombatEngine.SpawnShip(w,"Player",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true); p.Skills.Gunnery=gunnery; CombatEngine.SpawnShip(w,"Enemy",1,"interceptor",200,0,Math.PI,FleetOrder.Attack); return w; }
    var baseW=Make(0); var baseShip=baseW.Ships[0]; CombatEngine.Step(baseW,new PlayerFlightInput(true,false,false,false,true));
    var skillW=Make(3); var skillShip=skillW.Ships[0]; CombatEngine.Step(skillW,new PlayerFlightInput(true,false,false,false,true));
    Assert(baseW.ShotsFired>0 && skillW.ShotsFired>0,"both ships fired");
    Assert(skillShip.SoftFlux < baseShip.SoftFlux - 0.1,$"gunnery soft flux lower ({skillShip.SoftFlux} < {baseShip.SoftFlux})");
    Assert(skillShip.Turrets[0].Cooldown==Math.Max(2,14-3) && baseShip.Turrets[0].Cooldown==14,$"gunnery cooldown reduced ({skillShip.Turrets[0].Cooldown} vs {baseShip.Turrets[0].Cooldown})");
});
Test("Slice 19 Shields reduce hard flux and increase dissipation vs 0/0/0",()=>{
    CombatWorld MakeHit(int shields){ var w=new CombatWorld{ScenarioName="shields",Mode=CombatMode.Arena,Seed=7,RngState=7}; var d=CombatEngine.SpawnShip(w,"Defender",0,"patrol_frigate",0,0,0,FleetOrder.Hold); d.Skills.Shields=shields; d.FrontShield=d.Hull.MaxShield*0.5; d.RearShield=d.Hull.MaxShield*0.5; w.Projectiles.Add(new Projectile{Id=w.NextProjectileId++,Team=1,SourceShipId=99,X=-20,Y=0,Vx=600,Vy=0,Damage=22,DamageType=DamageType.Energy,Radius=2.8,RemainingTicks=10,Active=true}); return w; }
    var bw=MakeHit(0); CombatEngine.Step(bw); var bd=bw.Ships[0];
    var sw=MakeHit(3); CombatEngine.Step(sw); var sd=sw.Ships[0];
    Assert(bd.HardFlux>0 && sd.HardFlux>0,"shield hit generated hard flux");
    Assert(Math.Abs(bd.HardFlux-22)<1e-9,$"baseline hard flux 22, got {bd.HardFlux}");
    Assert(Math.Abs(sd.HardFlux-22*0.76)<1e-9,$"shields hard flux scaled by 0.76, got {sd.HardFlux}");
    CombatWorld MakeDiss(int shields){ var w=new CombatWorld{ScenarioName="diss",Mode=CombatMode.Arena,Seed=7,RngState=7}; var d=CombatEngine.SpawnShip(w,"Defender",0,"patrol_frigate",0,0,0,FleetOrder.Hold); d.Skills.Shields=shields; d.ShieldsUp=false; d.SoftFlux=100; d.HardFlux=100; return w; }
    var dw0=MakeDiss(0); CombatEngine.Step(dw0); var dw3=MakeDiss(3); CombatEngine.Step(dw3);
    Assert(dw3.Ships[0].TotalFlux < dw0.Ships[0].TotalFlux - 0.1,$"shields dissipation higher ({dw3.Ships[0].TotalFlux} < {dw0.Ships[0].TotalFlux})");
});
Test("Slice 19 Helm increases thrust and turn rate vs 0/0/0",()=>{
    CombatWorld Make(int helm){ var w=new CombatWorld{ScenarioName="helm",Mode=CombatMode.Arena,Seed=7,RngState=7}; var p=CombatEngine.SpawnShip(w,"Player",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true); p.Skills.Helm=helm; return w; }
    var bw=Make(0); CombatEngine.Step(bw,new PlayerFlightInput(true,false,true,false,false));
    var sw=Make(3); CombatEngine.Step(sw,new PlayerFlightInput(true,false,true,false,false));
    Assert(sw.Ships[0].Vx > bw.Ships[0].Vx*1.2,$"helm thrust faster ({sw.Ships[0].Vx} > {bw.Ships[0].Vx})");
    Assert(Math.Abs(sw.Ships[0].Angle) > Math.Abs(bw.Ships[0].Angle)*1.2,$"helm turn faster ({sw.Ships[0].Angle} vs {bw.Ships[0].Angle})");
});
Test("Slice 19 combat victory awards XP, skill points at 100 thresholds, TrainSkill caps",()=>{
    var w=Scenarios.MinimalCycle(42); var p=PlayerActions.EnablePlayer(w,"Capt. XP",startingCredits:4000);
    void Battle(int enemies){ var b=new CombatWorld{ScenarioName="xp",Mode=CombatMode.Arena,Seed=7,RngState=7}; CombatEngine.SpawnShip(b,"Player",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true); for(int i=0;i<enemies;i++){ var e=CombatEngine.SpawnShip(b,$"Enemy-{i}",1,"interceptor",200*i,0,Math.PI,FleetOrder.Attack); e.Alive=false; } CombatEngine.ApplyOutcomeToEconomy(b,w); }
    Battle(2); Assert(p.CombatXp==100 && p.UnspentSkillPoints==1 && p.TotalSkillPointsEarned==1,"100 XP grants 1 point"); Assert(w.Events.Any(e=>e.Kind=="captain_level_up"),"captain_level_up logged");
    Battle(1); Assert(p.CombatXp==150 && p.UnspentSkillPoints==1,"150 XP grants no new point");
    Battle(1); Assert(p.CombatXp==200 && p.UnspentSkillPoints==2 && p.TotalSkillPointsEarned==2,"200 XP grants second point");
    Assert(PlayerActions.TrainSkill(w,"GUNNERY").Ok && p.GunnerySkill==1 && p.UnspentSkillPoints==1,"case-insensitive gunnery training");
    Assert(w.Events.Any(e=>e.Kind=="captain_skill_trained"),"captain_skill_trained logged");
    Assert(!PlayerActions.TrainSkill(w,"unknown").Ok,"unknown skill rejected");
    p.GunnerySkill=3; Assert(!PlayerActions.TrainSkill(w,"gunnery").Ok && p.UnspentSkillPoints==1,"capped skill rejected without spending");
    p.UnspentSkillPoints=0; Assert(!PlayerActions.TrainSkill(w,"helm").Ok && p.HelmSkill==0,"no-points training rejected");
    EconomyChecks.Reconcile(w);
});
Test("Phase 44 ApplyOutcomeToEconomy tracks BattlesWon/EnemiesDestroyed and CareerRank progresses",()=>{
    var w=Scenarios.MinimalCycle(42); var p=PlayerActions.EnablePlayer(w,"Capt. Career",startingCredits:4000);
    Assert(p.BattlesWon==0 && p.EnemiesDestroyed==0 && p.CareerRank=="Freelance Courier","fresh captain is Freelance Courier");
    void Battle(int dead, int aliveEnemies=0, bool playerAlive=true){ var b=new CombatWorld{ScenarioName="career",Mode=CombatMode.Arena,Seed=7,RngState=7}; var ps=CombatEngine.SpawnShip(b,"Player",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true); if(!playerAlive) ps.Alive=false; for(int i=0;i<dead;i++){ var e=CombatEngine.SpawnShip(b,$"Enemy-{i}",1,"interceptor",200*i,0,Math.PI,FleetOrder.Attack); e.Alive=false; } for(int i=0;i<aliveEnemies;i++) CombatEngine.SpawnShip(b,$"Survivor-{i}",1,"interceptor",200*(dead+i),0,Math.PI,FleetOrder.Attack); CombatEngine.ApplyOutcomeToEconomy(b,w); }
    Battle(2); Assert(p.BattlesWon==1 && p.EnemiesDestroyed==2,"decisive victory increments BattlesWon and EnemiesDestroyed"); Assert(p.CareerRank=="Armed Contractor","score 4 (100 XP + 1 win) is Armed Contractor");
    Battle(1, aliveEnemies:1); Assert(p.BattlesWon==1 && p.EnemiesDestroyed==3,"surviving enemy: EnemiesDestroyed only, no BattlesWon");
    Battle(1, playerAlive:false); Assert(p.BattlesWon==1 && p.EnemiesDestroyed==4,"player lost: EnemiesDestroyed only, no BattlesWon");
    p.CombatXp=300; Assert(p.CareerRank=="Sector Captain","score 6 is Sector Captain");
    p.CombatXp=700; Assert(p.CareerRank=="Fleet Commander","score 14 is Fleet Commander");
    p.CombatXp=1250; Assert(p.CareerRank=="Void Admiral","score 25 is Void Admiral");
    p.CombatXp=0; p.BattlesWon=0; p.BountiesCompleted=1; p.Escorts.Add(new PlayerEscortShip{Id=1,Name="Escort-1",HullId="patrol_frigate"}); Assert(p.CareerRank=="Armed Contractor","bounty + escort contribute 5 points");
    EconomyChecks.Reconcile(w);
});
Test("Slice 19 WorldSave and Campaign round-trip preserve XP and skills; StartEncounter copies skills",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); var p=PlayerActions.EnablePlayer(aw.Economy,"Capt. Skills",startingCredits:4000);
    p.CombatXp=250; p.GunnerySkill=2; p.ShieldsSkill=1; p.HelmSkill=3; p.UnspentSkillPoints=1; p.TotalSkillPointsEarned=2;
    string path=TempFile(); try{ WorldSave.Save(aw,path); var re=WorldSave.Load(path).Economy.Player!; Assert(re.CombatXp==250 && re.GunnerySkill==2 && re.ShieldsSkill==1 && re.HelmSkill==3 && re.UnspentSkillPoints==1 && re.TotalSkillPointsEarned==2,"WorldSave preserves XP/skills"); } finally { if(File.Exists(path)) File.Delete(path); }
    var camp=CampaignEngine.StartNew(seed:42,systems:15); var cp=camp.World.Economy.Player!; cp.CombatXp=350; cp.GunnerySkill=3; cp.ShieldsSkill=2; cp.HelmSkill=1; cp.UnspentSkillPoints=2; cp.TotalSkillPointsEarned=3;
    var battle=CampaignEngine.StartEncounter(camp,"skill check",raiderCount:1); var flagship=battle.Ships.First(s=>s.IsPlayerControlled); Assert(flagship.Skills.Gunnery==3 && flagship.Skills.Shields==2 && flagship.Skills.Helm==1,"StartEncounter copies captain skills");
    string cpath=TempFile(); try{ CampaignEngine.Save(camp,cpath); var lp=CampaignEngine.Load(cpath).World.Economy.Player!; Assert(lp.CombatXp==350 && lp.GunnerySkill==3 && lp.ShieldsSkill==2 && lp.HelmSkill==1 && lp.UnspentSkillPoints==2 && lp.TotalSkillPointsEarned==3,"Campaign preserves XP/skills"); } finally { if(File.Exists(cpath)) File.Delete(cpath); }
});
Test("Phase 39 ToggleBookmark adds/removes cleanly and round-trips through WorldSave",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); var p=PlayerActions.EnablePlayer(aw.Economy,"Capt. Bookmark",startingCredits:4000);
    Assert(p.BookmarkedSystems.Count==0,"bookmarks start empty");
    Assert(PlayerActions.ToggleBookmark(aw.Economy,3),"toggling 3 on returns true");
    Assert(PlayerActions.ToggleBookmark(aw.Economy,5),"toggling 5 on returns true");
    Assert(p.BookmarkedSystems.SetEquals(new[]{3,5}),"both bookmarks present");
    Assert(!PlayerActions.ToggleBookmark(aw.Economy,3),"toggling 3 off returns false");
    Assert(p.BookmarkedSystems.SetEquals(new[]{5}),"only 5 remains after removal");
    Assert(PlayerActions.ToggleBookmark(aw.Economy,3),"re-adding 3 returns true");
    string path=TempFile(); try{ WorldSave.Save(aw,path); var loaded=WorldSave.Load(path); Assert(loaded.Economy.Player!.BookmarkedSystems.SetEquals(new[]{3,5}),"WorldSave preserves BookmarkedSystems"); Assert(!PlayerActions.ToggleBookmark(loaded.Economy,5) && loaded.Economy.Player!.BookmarkedSystems.SetEquals(new[]{3}),"loaded bookmarks toggle off cleanly"); } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Slice 21 patrol responds to recent piracy hotspot and prevents subsequent raids",()=>{
    var w=Scenarios.Create("frontier",42,30); w.PiracyRate=1.0;
    for(int i=0;i<30 && w.PiracyIncidents==0;i++){ Simulator.Step(w); EconomyChecks.Reconcile(w); }
    Assert(w.PiracyIncidents>=1,"expected a piracy incident to seed a hotspot");
    Assert(w.LastPiracySystemId>=0 && w.LastPiracyTick>0,$"hotspot recorded, got sys={w.LastPiracySystemId} tick={w.LastPiracyTick}");
    int hotspot=w.LastPiracySystemId;
    var lane=w.Map.Lanes.First(l=>l.A==hotspot||l.B==hotspot);
    int neighbor=lane.A==hotspot?lane.B:lane.A;
    w.Inventory.Founding[Commodity.Fuel]+=20;
    var patrol=new PatrolShip{Id=900,Name="PAT-HOT",OwnerFirmId=w.Firms[0].Id,FactionId=1,HomeSystemId=neighbor,CurrentSystemId=neighbor,TargetSystemId=neighbor,Fuel=20,FuelCapacity=60,WagePerTick=2};
    w.Patrols.Add(patrol);
    w.Tick++; Simulator.StepPatrols(w); EconomyChecks.Reconcile(w);
    Assert(patrol.CurrentSystemId==hotspot,$"patrol should step toward hotspot {hotspot}, got {patrol.CurrentSystemId}");
    for(int i=0;i<10 && w.RaidsPrevented==0;i++){ patrol.CurrentSystemId=hotspot; patrol.TargetSystemId=hotspot; Simulator.Step(w); EconomyChecks.Reconcile(w); }
    Assert(w.RaidsPrevented>=1,$"hotspot patrol should prevent a raid, got {w.RaidsPrevented}");
});
Test("Slice 21 combined stress: frontier piracy+events 1000 ticks seeds 42 and 101, exact conservation and replay",()=>{
    EconomyWorld Run(int seed){ var w=Scenarios.Create("frontier",seed,30); w.PiracyRate=0.05; w.EnableGalaxyEvents=true; Simulator.Run(w,1000,verifyEveryTick:true); return w; }
    foreach(int seed in new[]{42,101}){
        var w=Run(seed);
        Assert(w.Tick==1000,$"seed {seed} reached 1000 ticks");
        Assert(w.PatrolsBuilt>0 || w.Patrols.Count>0,$"seed {seed} built/active patrols");
        Assert(w.GalaxyEventsTriggered>0,$"seed {seed} triggered galaxy events");
        Assert(w.ProcurementOrdersIssued>0,$"seed {seed} issued procurement");
        Assert(w.TotalDeliveries>0,$"seed {seed} delivered goods");
        EconomyChecks.Reconcile(w);
    }
    var a=Run(42); var b=Run(42);
    Assert(a.TotalDeliveries==b.TotalDeliveries && a.RaidsPrevented==b.RaidsPrevented && a.PiracyIncidents==b.PiracyIncidents && a.BlockadesCleared==b.BlockadesCleared && a.LastPiracySystemId==b.LastPiracySystemId && a.LastPiracyTick==b.LastPiracyTick,"deterministic replay of combined stress run");
});
Test("Slice 22 InstallHullMod consumes physical inputs, transfers credits, enforces cap/duplicates, expanded cargo",()=>{
    var w=Scenarios.MinimalCycle(42); var p=PlayerActions.EnablePlayer(w,"Capt. HullMod",startingCredits:4000);
    var st=w.GetStation(p.DockedStationId!.Value);
    foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ st.Capacity[c]=200; st.Stock[c]=st.GetStock(c)+10; w.Inventory.Founding[c]+=10; }
    long playerBefore=PlayerActions.GetPlayerFirm(w).Credits, ownerBefore=w.GetFirm(st.OwnerFirmId).Credits;
    int mB=st.GetStock(Commodity.Metal), eB=st.GetStock(Commodity.Electronics);
    long mC=w.Inventory.ConsumedByRecipe[Commodity.Metal], eC=w.Inventory.ConsumedByRecipe[Commodity.Electronics];
    var ok=PlayerActions.InstallHullMod(w,"hardened_shields"); Assert(ok.Ok,ok.Message);
    Assert(p.InstalledHullMods.SequenceEqual(new[]{"hardened_shields"}),"mod installed");
    Assert(st.GetStock(Commodity.Metal)==mB-2 && st.GetStock(Commodity.Electronics)==eB-2,"station stock consumed exactly");
    Assert(w.Inventory.ConsumedByRecipe[Commodity.Metal]==mC+2 && w.Inventory.ConsumedByRecipe[Commodity.Electronics]==eC+2,"consumption booked exactly");
    Assert(PlayerActions.GetPlayerFirm(w).Credits==playerBefore-250 && w.GetFirm(st.OwnerFirmId).Credits==ownerBefore+250,"250 cr transferred to station owner");
    Assert(w.Events.Any(e=>e.Kind=="player_hullmod_installed"),"install event logged");
    Assert(!PlayerActions.InstallHullMod(w,"hardened_shields").Ok,"duplicate rejected");
    Assert(!PlayerActions.InstallHullMod(w,"no_such_mod").Ok,"unknown mod rejected");
    Assert(PlayerActions.InstallHullMod(w,"flux_distributor").Ok,"second mod installed");
    Assert(PlayerActions.InstallHullMod(w,"auxiliary_thrusters").Ok,"third mod installed");
    Assert(!PlayerActions.InstallHullMod(w,"expanded_cargo_holds").Ok,"fourth mod rejected by cap");
    Assert(p.InstalledHullMods.Count==3,"cap enforced at 3");
    EconomyChecks.Reconcile(w);
    PlayerActions.Undock(w); Assert(!PlayerActions.InstallHullMod(w,"heavy_armor").Ok,"undocked rejected");
    var w2=Scenarios.MinimalCycle(42); var p2=PlayerActions.EnablePlayer(w2,"Capt. Cargo",startingCredits:4000);
    var st2=w2.GetStation(p2.DockedStationId!.Value); foreach(var c in new[]{Commodity.Metal,Commodity.HullParts}){ st2.Capacity[c]=200; st2.Stock[c]=st2.GetStock(c)+10; w2.Inventory.Founding[c]+=10; }
    int capBefore=p2.CargoCapacity; Assert(PlayerActions.InstallHullMod(w2,"expanded_cargo_holds").Ok,"expanded cargo installed");
    Assert(p2.CargoCapacity==capBefore+10,"expanded_cargo_holds +10 CargoCapacity");
    EconomyChecks.Reconcile(w2);
});
Test("Phase 31 RemoveHullMod frees slot, logs event, restores cargo capacity and refuses overfull hold",()=>{
    var w=Scenarios.MinimalCycle(42); var p=PlayerActions.EnablePlayer(w,"Capt. RemoveMod",startingCredits:4000);
    var st=w.GetStation(p.DockedStationId!.Value);
    foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ st.Capacity[c]=200; st.Stock[c]=st.GetStock(c)+10; w.Inventory.Founding[c]+=10; }
    Assert(!PlayerActions.RemoveHullMod(w,"hardened_shields").Ok,"removing uninstalled mod rejected");
    Assert(PlayerActions.InstallHullMod(w,"hardened_shields").Ok,"mod installed");
    Assert(p.InstalledHullMods.Count==1,"slot occupied before removal");
    var removed=PlayerActions.RemoveHullMod(w,"hardened_shields"); Assert(removed.Ok,removed.Message);
    Assert(p.InstalledHullMods.Count==0,"removal frees the slot");
    Assert(w.Events.Any(e=>e.Kind=="player_hullmod_removed"),"player_hullmod_removed logged");
    Assert(PlayerActions.InstallHullMod(w,"hardened_shields").Ok,"slot reusable after removal");
    Assert(PlayerActions.RemoveHullMod(w,"hardened_shields").Ok,"cleanup removal");
    int baseCap=p.CargoCapacity; Assert(PlayerActions.InstallHullMod(w,"expanded_cargo_holds").Ok,"expanded cargo installed");
    Assert(p.CargoCapacity==baseCap+10,"expanded cargo +10");
    p.Cargo[Commodity.Supplies]=baseCap+1; w.Inventory.Founding[Commodity.Supplies]+=baseCap+1; // CargoUsed exceeds base capacity but fits expanded hold.
    var refused=PlayerActions.RemoveHullMod(w,"expanded_cargo_holds");
    Assert(!refused.Ok && refused.Message=="Unload cargo before removing Expanded Cargo Holds.","overfull hold refuses removal");
    Assert(p.InstalledHullMods.Contains("expanded_cargo_holds") && p.CargoCapacity==baseCap+10,"mod and capacity retained on refusal");
    p.Cargo[Commodity.Supplies]=baseCap; w.Inventory.Founding[Commodity.Supplies]-=1; // CargoUsed == CargoCapacity - 10: boundary allowed.
    var okRemove=PlayerActions.RemoveHullMod(w,"expanded_cargo_holds"); Assert(okRemove.Ok,okRemove.Message);
    Assert(p.CargoCapacity==baseCap,"removal restores base CargoCapacity");
    Assert(!p.InstalledHullMods.Contains("expanded_cargo_holds"),"expanded cargo mod removed");
    EconomyChecks.Reconcile(w);
    PlayerActions.Undock(w); Assert(!PlayerActions.RemoveHullMod(w,"hardened_shields").Ok,"undocked removal rejected");
});
Test("Slice 22 combat hull mods alter shields, armor, dissipation and thrust vs unmodded baseline",()=>{
    CombatWorld MakeHit(string? mod){ var w=new CombatWorld{ScenarioName="hullmod",Mode=CombatMode.Arena,Seed=7,RngState=7}; var d=CombatEngine.SpawnShip(w,"Defender",0,"patrol_frigate",0,0,0,FleetOrder.Hold); if(mod!=null) CombatEngine.ApplyHullModsToShip(d,new[]{mod}); d.FrontShield=d.Hull.MaxShield*0.5; d.RearShield=d.Hull.MaxShield*0.5; w.Projectiles.Add(new Projectile{Id=w.NextProjectileId++,Team=1,SourceShipId=99,X=-20,Y=0,Vx=600,Vy=0,Damage=22,DamageType=DamageType.Energy,Radius=2.8,RemainingTicks=10,Active=true}); return w; }
    var bw=MakeHit(null); CombatEngine.Step(bw); var bd=bw.Ships[0];
    var hw=MakeHit("hardened_shields"); CombatEngine.Step(hw); var hd=hw.Ships[0];
    Assert(Math.Abs(bd.HardFlux-22)<1e-9 && Math.Abs(hd.HardFlux-22*0.85)<1e-9,$"hardened_shields hard flux 0.85x ({hd.HardFlux} vs {bd.HardFlux})");
    CombatWorld MakeArmor(string? mod){ var w=new CombatWorld{ScenarioName="armor",Mode=CombatMode.Arena,Seed=7,RngState=7}; var d=CombatEngine.SpawnShip(w,"Defender",0,"patrol_frigate",0,0,0,FleetOrder.Hold); if(mod!=null) CombatEngine.ApplyHullModsToShip(d,new[]{mod}); return w; }
    var plain=MakeArmor(null).Ships[0]; var armored=MakeArmor("heavy_armor").Ships[0];
    Assert(Math.Abs(plain.Armor-plain.Hull.MaxArmor)<1e-9 && Math.Abs(armored.Armor-plain.Hull.MaxArmor*1.35)<1e-9,"heavy_armor +35% starting Armor");
    Assert(armored.InstalledHullMods.SequenceEqual(new[]{"heavy_armor"}),"ApplyHullModsToShip copies mods");
    CombatWorld MakeDiss(string? mod){ var w=new CombatWorld{ScenarioName="diss",Mode=CombatMode.Arena,Seed=7,RngState=7}; var d=CombatEngine.SpawnShip(w,"Defender",0,"patrol_frigate",0,0,0,FleetOrder.Hold); if(mod!=null) CombatEngine.ApplyHullModsToShip(d,new[]{mod}); d.ShieldsUp=false; d.SoftFlux=100; d.HardFlux=100; return w; }
    var d0=MakeDiss(null); CombatEngine.Step(d0); var d1=MakeDiss("flux_distributor"); CombatEngine.Step(d1);
    Assert(d1.Ships[0].TotalFlux < d0.Ships[0].TotalFlux - 0.1,$"flux_distributor dissipates faster ({d1.Ships[0].TotalFlux} < {d0.Ships[0].TotalFlux})");
    CombatWorld MakeMove(string? mod){ var w=new CombatWorld{ScenarioName="move",Mode=CombatMode.Arena,Seed=7,RngState=7}; var p=CombatEngine.SpawnShip(w,"Player",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true); if(mod!=null) CombatEngine.ApplyHullModsToShip(p,new[]{mod}); return w; }
    var m0=MakeMove(null); CombatEngine.Step(m0,new PlayerFlightInput(true,false,true,false,false));
    var mAux=MakeMove("auxiliary_thrusters"); CombatEngine.Step(mAux,new PlayerFlightInput(true,false,true,false,false));
    Assert(mAux.Ships[0].Vx > m0.Ships[0].Vx*1.1 && Math.Abs(mAux.Ships[0].Angle) > Math.Abs(m0.Ships[0].Angle)*1.1,$"auxiliary_thrusters +20% thrust/turn ({mAux.Ships[0].Vx} vs {m0.Ships[0].Vx})");
    var mHeavy=MakeMove("heavy_armor"); CombatEngine.Step(mHeavy,new PlayerFlightInput(true,false,false,false,false));
    Assert(mHeavy.Ships[0].Vx < m0.Ships[0].Vx*0.95,$"heavy_armor -10% thrust ({mHeavy.Ships[0].Vx} < {m0.Ships[0].Vx})");
    var empty=MakeMove(null); CombatEngine.ApplyHullModsToShip(empty.Ships[0],Array.Empty<string>()); Assert(empty.Ships[0].InstalledHullMods.Count==0 && Math.Abs(empty.Ships[0].Armor-empty.Ships[0].Hull.MaxArmor)<1e-9,"unmodded ship unchanged");
});
Test("Slice 22 WorldSave and Campaign round-trip preserve InstalledHullMods; StartEncounter applies them",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); var p=PlayerActions.EnablePlayer(aw.Economy,"Capt. Mods",startingCredits:4000);
    p.InstalledHullMods.AddRange(new[]{"hardened_shields","heavy_armor"}); p.CargoCapacity=26;
    string path=TempFile(); try{ WorldSave.Save(aw,path); var re=WorldSave.Load(path).Economy.Player!; Assert(re.InstalledHullMods.SequenceEqual(new[]{"hardened_shields","heavy_armor"}) && re.CargoCapacity==26,"WorldSave preserves InstalledHullMods deterministically"); } finally { if(File.Exists(path)) File.Delete(path); }
    var camp=CampaignEngine.StartNew(seed:42,systems:15); var cp=camp.World.Economy.Player!; cp.InstalledHullMods.AddRange(new[]{"hardened_shields","heavy_armor"});
    var battle=CampaignEngine.StartEncounter(camp,"hull mod check",raiderCount:1); var flagship=battle.Ships.First(s=>s.IsPlayerControlled);
    Assert(flagship.InstalledHullMods.SequenceEqual(new[]{"hardened_shields","heavy_armor"}),"StartEncounter copies hull mods");
    Assert(Math.Abs(flagship.Armor-flagship.Hull.MaxArmor*1.35)<1e-9,"StartEncounter scales heavy_armor Armor");
    string cpath=TempFile(); try{ CampaignEngine.Save(camp,cpath); var lp=CampaignEngine.Load(cpath).World.Economy.Player!; Assert(lp.InstalledHullMods.SequenceEqual(new[]{"hardened_shields","heavy_armor"}),"Campaign preserves InstalledHullMods"); } finally { if(File.Exists(cpath)) File.Delete(cpath); }
});
Test("Slice 23 AllowedCommodities filter: whitelisted-only hauler trades, unlisted-only hauler never dispatches",()=>{
    var blocked=Scenarios.MinimalCycle(42); var bh=blocked.Haulers[0]; bh.AllowedCommodities.Add(Commodity.Supplies);
    for(int i=0;i<120;i++){ Simulator.Step(blocked); EconomyChecks.Reconcile(blocked); }
    Assert(bh.DeliveriesCompleted==0 && bh.ActiveContract==null,"Supplies-only hauler must never dispatch in MinimalCycle");
    var control=Scenarios.MinimalCycle(42); Simulator.Run(control,120,verifyEveryTick:true);
    Assert(control.Haulers[0].DeliveriesCompleted>0,"unfiltered control hauler should deliver");
    var oreOnly=Scenarios.MinimalCycle(42); var oh=oreOnly.Haulers[0]; oh.AllowedCommodities.Add(Commodity.Ore);
    for(int i=0;i<200 && oh.DeliveriesCompleted==0;i++) Simulator.Step(oreOnly);
    Assert(oh.DeliveriesCompleted>0,"Ore-only hauler should deliver Ore");
    Assert(oh.DecisionHistory.Any(e=>e.Contains("Loaded") && e.Contains("Ore")),"Ore-only hauler loaded Ore");
    Assert(!oh.DecisionHistory.Any(e=>e.Contains("Loaded") && e.Contains("Metal")),"Ore-only hauler must never load Metal");
});
Test("Slice 23 HomeSystemId+MaxJumpRange restricts hauler to trades within jump radius",()=>{
    var w=Scenarios.MinimalCycle(42); var h=w.Haulers[0];
    h.HomeSystemId=0; h.MaxJumpRange=1; // sys0->sys1 is 1 hop; sys2 is 2 hops
    for(int i=0;i<200 && h.DeliveriesCompleted==0;i++) Simulator.Step(w);
    Assert(h.DeliveriesCompleted>0,"range-limited hauler should still deliver within radius");
    Assert(h.DecisionHistory.Any(e=>e.Contains("Loaded") && e.Contains("Ore")),"range-limited hauler loaded Ore to sys1");
    Assert(!h.DecisionHistory.Any(e=>e.Contains("Loaded") && e.Contains("Metal")),"range-limited hauler must never load Metal for sys2");
    Assert(!h.DecisionHistory.Any(e=>e.Contains("Meridian Exchange")),"range-limited hauler must never target sys2 buyer");
});
Test("Slice 23 NetProfitEarned accumulates exactly on dropoff and survives WorldSave round-trip",()=>{
    var w=Scenarios.MinimalCycle(42); var h=w.Haulers[0]; long? expected=null;
    for(int i=0;i<200 && h.DeliveriesCompleted==0;i++){
        Simulator.Step(w);
        if(h.State==HaulerState.HeadingToDropoff && h.ActiveContract!=null) expected=(long)(h.ActiveContract.SellUnitPrice-h.ActiveContract.BuyUnitPrice)*h.ActiveContract.Quantity;
    }
    Assert(h.DeliveriesCompleted>0 && expected.HasValue,"hauler should complete a dropoff with a captured contract");
    long expectedProfit = expected.GetValueOrDefault(); // Assert above throws if unset
    Assert(h.NetProfitEarned==expectedProfit,$"NetProfitEarned {h.NetProfitEarned} != expected {expectedProfit}");
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    for(int i=0;i<200 && aw.Economy.Haulers.All(x=>x.DeliveriesCompleted==0);i++) AutonomyEngine.Step(aw);
    var delivered=aw.Economy.Haulers.First(x=>x.DeliveriesCompleted>0);
    delivered.HomeSystemId=delivered.CurrentSystemId; delivered.MaxJumpRange=2; delivered.AllowedCommodities.Add(Commodity.Metal);
    string path=TempFile(); try{
        WorldSave.Save(aw,path); var reloaded=WorldSave.Load(path);
        var rh=reloaded.Economy.Haulers.First(x=>x.Id==delivered.Id);
        Assert(rh.HomeSystemId==delivered.HomeSystemId && rh.MaxJumpRange==2 && rh.AllowedCommodities.SequenceEqual(new[]{Commodity.Metal}),"standing order fields preserved");
        Assert(rh.NetProfitEarned==delivered.NetProfitEarned && rh.DeliveriesCompleted==delivered.DeliveriesCompleted,"NetProfitEarned preserved exactly");
        EconomyChecks.Reconcile(reloaded.Economy);
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Slice 23 ConfigureFreighterOrder sets standing order, clamps range, logs event, rejects non-owned",()=>{
    var camp=CampaignEngine.StartNew(seed:42,systems:15,hardCap:18);
    PlayerActions.GetPlayerFirm(camp.World.Economy).Credits+=12000; camp.World.Economy.InitialTotalCredits+=12000;
    Assert(EnterpriseActions.CommissionFreighter(camp,"Slice23-Freighter").Ok);
    var h=camp.World.Economy.Haulers[^1];
    Assert(!EnterpriseActions.ConfigureFreighterOrder(camp,9999,0,1,null).Ok,"unknown hauler rejected");
    var foreign=camp.World.Economy.Haulers.First(x=>x.OwnerFirmId!=camp.World.Economy.Player!.FirmId);
    Assert(!EnterpriseActions.ConfigureFreighterOrder(camp,foreign.Id,0,1,null).Ok,"non-owned hauler rejected");
    Assert(EnterpriseActions.ConfigureFreighterOrder(camp,h.Id,h.CurrentSystemId,-5,new[]{Commodity.Metal,Commodity.Metal,Commodity.Fuel}).Ok);
    Assert(h.HomeSystemId==h.CurrentSystemId && h.MaxJumpRange==0,"range clamped to >=0");
    Assert(h.AllowedCommodities.SequenceEqual(new[]{Commodity.Metal,Commodity.Fuel}),"allow-list deduplicated");
    Assert(camp.World.Economy.Events.Any(e=>e.Kind=="freighter_order"),"SimEvent logged");
    Assert(EnterpriseActions.ConfigureFreighterOrder(camp,h.Id,null,3,null).Ok);
    Assert(h.HomeSystemId==null && h.MaxJumpRange==3 && h.AllowedCommodities.Count==0,"clearing order resets filters");
});
Test("Slice 24 Flank orbits stationary target tangentially at ~70% weapon range",()=>{
    var w=new CombatWorld{ScenarioName="flank",Mode=CombatMode.Arena,Seed=1,RngState=1};
    var target=CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",0,0,Math.PI,FleetOrder.Hold);
    foreach(var t in target.Turrets) t.Cooldown=10000;
    var attacker=CombatEngine.SpawnShip(w,"Flanker",0,"interceptor",200,0,0,FleetOrder.Flank);
    for(int i=0;i<30;i++) CombatEngine.Step(w);
    double d=Math.Sqrt(attacker.X*attacker.X+attacker.Y*attacker.Y);
    double around=Math.Atan2(attacker.Y,attacker.X);
    Assert(attacker.Alive,"flanker survives flank test");
    Assert(around>0.3,$"flanker moved tangentially around target (angle {around:F2})");
    Assert(Math.Abs(attacker.Y)>30,"flanker gained tangential displacement");
    Assert(d>120 && d<320,$"flanker maintained orbit near 70% of 320 range (d={d:F1})");
});
Test("Slice 24 Intercept picks lightest hull over closer heavier hull",()=>{
    var w=new CombatWorld{ScenarioName="intercept",Mode=CombatMode.Arena,Seed=1,RngState=1};
    var attacker=CombatEngine.SpawnShip(w,"Interceptor",0,"interceptor",0,0,0,FleetOrder.Intercept);
    var heavy=CombatEngine.SpawnShip(w,"Heavy",1,"patrol_frigate",100,0,Math.PI,FleetOrder.Hold);
    var light=CombatEngine.SpawnShip(w,"Light",1,"interceptor",0,400,Math.PI,FleetOrder.Hold);
    Assert(light.Hull.MaxHull<heavy.Hull.MaxHull,"light hull is lighter");
    Assert(CombatEngine.PickTarget(w,attacker)==light,"Intercept prefers lightest hull despite greater distance");
    for(int i=0;i<5;i++) CombatEngine.Step(w);
    Assert(attacker.Angle>0.05 && attacker.AngularVel>0,$"Intercept steers toward light hull (angle {attacker.Angle:F3}, angularVel {attacker.AngularVel:F3})");
});
Test("Slice 24 HighExplosive attacker prefers overloaded/unshielded enemy at equal distance",()=>{
    var w=new CombatWorld{ScenarioName="he-role",Mode=CombatMode.Arena,Seed=1,RngState=1};
    var attacker=new CombatShip{Id=0,Name="HE",Team=0,Hull=HullCatalog.Interceptor,X=0,Y=0,Order=FleetOrder.Attack,Turrets=new TurretState[]{
        new(){Def=new HardpointDef("HE1",0,0,0,1.0,"ballistic",10,320,560,8,5,DamageType.HighExplosive)},
        new(){Def=new HardpointDef("HE2",0,0,0,1.0,"ballistic",10,320,560,8,5,DamageType.HighExplosive)},
        new(){Def=new HardpointDef("E1",0,0,0,1.0,"energy",10,320,560,8,5,DamageType.Energy)}}};
    w.Ships.Add(attacker); w.NextShipId=1;
    var shielded=CombatEngine.SpawnShip(w,"Shielded",1,"interceptor",200,0,Math.PI,FleetOrder.Hold);
    var exposed=CombatEngine.SpawnShip(w,"Exposed",1,"interceptor",200,0,Math.PI,FleetOrder.Hold);
    exposed.OverloadTicks=10; exposed.ShieldsUp=false;
    Assert(CombatEngine.PickTarget(w,attacker)==exposed,"HE attacker prefers overloaded enemy at equal distance");
});
Test("Slice 24 Kinetic attacker prefers shielded enemy at equal distance",()=>{
    var w=new CombatWorld{ScenarioName="kinetic-role",Mode=CombatMode.Arena,Seed=1,RngState=1};
    var attacker=new CombatShip{Id=0,Name="Kin",Team=0,Hull=HullCatalog.Interceptor,X=0,Y=0,Order=FleetOrder.Attack,Turrets=new TurretState[]{
        new(){Def=new HardpointDef("K1",0,0,0,1.0,"ballistic",10,320,560,8,5,DamageType.Kinetic)},
        new(){Def=new HardpointDef("K2",0,0,0,1.0,"ballistic",10,320,560,8,5,DamageType.Kinetic)},
        new(){Def=new HardpointDef("E1",0,0,0,1.0,"energy",10,320,560,8,5,DamageType.Energy)}}};
    w.Ships.Add(attacker); w.NextShipId=1;
    var exposed=CombatEngine.SpawnShip(w,"Exposed",1,"interceptor",200,0,Math.PI,FleetOrder.Hold);
    exposed.OverloadTicks=10; exposed.ShieldsUp=false;
    var shielded=CombatEngine.SpawnShip(w,"Shielded",1,"interceptor",200,0,Math.PI,FleetOrder.Hold);
    Assert(shielded.ShieldsUp && !shielded.IsOverloaded,"shielded candidate has shields up");
    Assert(CombatEngine.PickTarget(w,attacker)==shielded,"Kinetic attacker prefers shielded enemy at equal distance");
});
Test("Slice 27 ComputeFirmLeaderboard values stock at base price, adds 800 per station, ranks by NetWorth then FirmId",()=>{
    var w=new EconomyWorld{ ScenarioName="leaderboard", Seed=42, Tick=1 };
    w.Firms.Add(new Firm{ Id=0, Name="Alpha", Kind="mining", FactionId=1, Credits=1000 });
    w.Firms.Add(new Firm{ Id=1, Name="Beta", Kind="refining", FactionId=2, Credits=5000 });
    w.Firms.Add(new Firm{ Id=2, Name="Gamma", Kind="civic", FactionId=1, Credits=1000 });
    w.Firms.Add(new Firm{ Id=3, Name="Delta", Kind="civic", FactionId=2, Credits=1000, Bankrupt=true });
    var s0=new Station{ Id=0, Name="S0", SystemId=0, OwnerFirmId=0 }; s0.Stock[Commodity.Ore]=10; s0.Stock[Commodity.Fuel]=2; w.Stations.Add(s0);
    w.Stations.Add(new Station{ Id=1, Name="S1", SystemId=0, OwnerFirmId=2 });
    w.Stations.Add(new Station{ Id=2, Name="S2", SystemId=0, OwnerFirmId=3 });
    var board=EconomyReporting.ComputeFirmLeaderboard(w);
    Assert(board.Count==4,"all firms valued");
    Assert(board[0].FirmId==1 && board[0].NetWorth==5000 && board[0].StockValue==0 && board[0].StationCount==0,"cash-only firm ranks first on NetWorth");
    Assert(board[1].FirmId==0 && board[1].StockValue==10*10+2*16 && board[1].StationCount==1 && board[1].NetWorth==1000+132+800,$"stock+station value exact, got {board[1]}");
    Assert(board[2].FirmId==2 && board[2].NetWorth==1800 && board[3].FirmId==3 && board[3].NetWorth==1800 && board[3].Bankrupt,"NetWorth tie breaks to ascending FirmId");
    Assert(board[1].Name=="Alpha" && board[1].Kind=="mining" && board[1].FactionId==1 && board[1].Credits==1000,"valuation carries firm identity");
    Assert(EconomyReporting.ComputeFirmLeaderboard(w).SequenceEqual(board),"deterministic repeat");
});
Test("Slice 27 RationingActive toggles on Supplies/Fuel shortage, clears on resupply, survives WorldSave",()=>{
    var w=Scenarios.MinimalCycle(42);
    var colony=w.Stations.First(st=>st.Demands.Count>0);
    colony.Stock[Commodity.Supplies]=0; colony.Stock[Commodity.Fuel]=0;
    Simulator.Step(w);
    Assert(colony.RationingActive,"rationing on when both Supplies and Fuel are zero");
    colony.Stock[Commodity.Supplies]=10; colony.Stock[Commodity.Fuel]=0;
    Simulator.Step(w);
    Assert(colony.RationingActive,"rationing on Fuel-only shortage");
    colony.Stock[Commodity.Supplies]=0; colony.Stock[Commodity.Fuel]=10;
    Simulator.Step(w);
    Assert(colony.RationingActive,"rationing on Supplies-only shortage");
    colony.Stock[Commodity.Supplies]=10; colony.Stock[Commodity.Fuel]=10;
    Simulator.Step(w);
    Assert(!colony.RationingActive,"rationing clears when resupplied");
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15);
    var target=aw.Economy.Stations.First(st=>st.Demands.Count>0); target.RationingActive=true;
    string path=TempFile();
    try{ WorldSave.Save(aw,path); var re=WorldSave.Load(path).Economy.GetStation(target.Id); Assert(re.RationingActive,"RationingActive round-trips through WorldSave"); } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Slice 27 report exposes CorporateLeaderboard top 5 and RationingStations",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); AutonomyEngine.Run(aw,10,verifyEveryTick:true);
    var econ=aw.Economy; econ.Stations.First(st=>st.Demands.Count>0).RationingActive=true;
    string json=JsonSerializer.Serialize(EconomyReporting.BuildReport(econ,10,true));
    using var doc=JsonDocument.Parse(json);
    var board=doc.RootElement.GetProperty("CorporateLeaderboard");
    Assert(board.GetArrayLength()==Math.Min(5,econ.Firms.Count),"CorporateLeaderboard is top 5");
    long prev=long.MaxValue; foreach(var entry in board.EnumerateArray()){ long nw=entry.GetProperty("NetWorth").GetInt64(); Assert(nw<=prev,"leaderboard sorted by NetWorth descending"); prev=nw; Assert(entry.TryGetProperty("StockValue",out _) && entry.TryGetProperty("StationCount",out _),"leaderboard entries carry stock/station fields"); }
    Assert(doc.RootElement.GetProperty("RationingStations").GetInt32()==econ.Stations.Count(st=>st.RationingActive),"RationingStations matches flagged stations");
});
Test("Slice 29 grand X4 x Starsector integration: frontier economy, commission, hull mod, escort, combat, save continuation",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:30);
    var w=aw.Economy;
    w.PiracyRate=0.05; w.EnableGalaxyEvents=true;
    var p=PlayerActions.EnablePlayer(w,"Capt. Grand",startingCredits:4000);
    p.CombatReadiness=1.0; p.GunnerySkill=2; p.ShieldsSkill=1; p.HelmSkill=1;
    Simulator.Run(w,200,verifyEveryTick:true);
    Assert(w.Tick==200,"200 ticks stepped");
    // Docked (by EnablePlayer) at a stocked faction station.
    var st=w.GetStation(p.DockedStationId!.Value);
    int factionId=w.GetFirm(st.OwnerFirmId).FactionId;
    Assert(factionId>0,$"docked station belongs to a faction, got {factionId}");
    foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ st.Capacity[c]=200; st.Stock[c]=st.GetStock(c)+10; w.Inventory.Founding[c]+=10; }
    EconomyChecks.Reconcile(w);
    p.AdjustStanding(factionId,30);
    Assert(p.GetStanding(factionId)>=25,$"standing >=25, got {p.GetStanding(factionId)}");
    Assert(PlayerActions.AcceptCommission(w,factionId).Ok,"commission accepted");
    EconomyChecks.Reconcile(w);
    Assert(PlayerActions.InstallHullMod(w,"hardened_shields").Ok,"hull mod installed");
    EconomyChecks.Reconcile(w);
    Assert(PlayerActions.BuyEscortShip(w,"patrol_frigate","Grand-1").Ok,"escort bought");
    EconomyChecks.Reconcile(w);
    Assert(p.Escorts.Count==1 && p.InstalledHullMods.Contains("hardened_shields"),"escort and hull mod present");
    Simulator.Run(w,100,verifyEveryTick:true);
    Assert(p.TotalStipendsReceived>0,$"commission stipend paid, got {p.TotalStipendsReceived}");
    // Combat: flagship with hull mods + skills, escorts, 2 raiders.
    p.CombatReadiness=1.0;
    var battle=new CombatWorld{ ScenarioName="grand", Mode=CombatMode.Arena, Seed=42, RngState=42 };
    var flagship=CombatEngine.SpawnShip(battle,"Flagship",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true);
    CombatEngine.ApplyHullModsToShip(flagship,p.InstalledHullMods);
    flagship.Skills.Gunnery=p.GunnerySkill; flagship.Skills.Shields=p.ShieldsSkill; flagship.Skills.Helm=p.HelmSkill;
    CombatEngine.SpawnPlayerEscorts(battle,w,flagship);
    CombatEngine.SpawnShip(battle,"Raider-1",1,"raider_corvette",200,0,Math.PI,FleetOrder.Attack);
    CombatEngine.SpawnShip(battle,"Raider-2",1,"raider_corvette",200,60,Math.PI,FleetOrder.Attack);
    Assert(battle.Ships.Count==4,$"flagship + escort + 2 raiders, got {battle.Ships.Count}");
    for(int i=0;i<300 && !CombatEngine.IsBattleOver(battle);i++) CombatEngine.Step(battle);
    int xpBefore=p.CombatXp, salvageBefore=w.TotalSalvageUnitsRecovered;
    double crBefore=p.CombatReadiness;
    CombatEngine.ApplyOutcomeToEconomy(battle,w);
    Assert(p.CombatReadiness<crBefore || p.CombatReadiness==0.0,$"CR decayed after combat, {crBefore}->{p.CombatReadiness}");
    Assert(p.CombatXp>=xpBefore,"XP not lost");
    if(battle.Ships.Any(s=>s.Team==1 && !s.Alive && !s.Retreated)) Assert(p.CombatXp>xpBefore,"XP awarded for destroyed enemies");
    Assert(w.TotalSalvageUnitsRecovered>=salvageBefore,"salvage counter monotonic");
    EconomyChecks.Reconcile(w);
    // Supplies-based recovery after combat.
    p.Cargo[Commodity.Supplies]=p.GetCargo(Commodity.Supplies)+2; w.Inventory.Founding[Commodity.Supplies]+=2;
    double crPreRecovery=p.CombatReadiness; int suppliesBefore=p.GetCargo(Commodity.Supplies);
    Assert(Simulator.RecoverPlayerReadiness(w),"readiness recovery fires with Supplies");
    Assert(p.CombatReadiness>crPreRecovery && p.GetCargo(Commodity.Supplies)==suppliesBefore-1,"recovery consumed 1 Supplies and restored CR");
    EconomyChecks.Reconcile(w);
    // Save / reload, then identical 50-tick continuation on both.
    string path=TempFile();
    try{
        WorldSave.Save(aw,path);
        var reloaded=WorldSave.Load(path); var re=reloaded.Economy;
        EconomyChecks.Reconcile(re);
        Simulator.Run(w,50,verifyEveryTick:true);
        Simulator.Run(re,50,verifyEveryTick:true);
        Assert(w.Tick==re.Tick && w.Tick==350,$"both worlds at tick 350, got {w.Tick}/{re.Tick}");
        Assert(w.TotalDeliveries==re.TotalDeliveries && w.PiracyIncidents==re.PiracyIncidents && w.GalaxyEventsTriggered==re.GalaxyEventsTriggered && w.TotalSalvageUnitsRecovered==re.TotalSalvageUnitsRecovered,"deterministic continuation counters");
        Assert(Math.Abs(w.Player!.CombatReadiness-re.Player!.CombatReadiness)<1e-9 && w.Player.TotalStipendsReceived==re.Player.TotalStipendsReceived && w.Player.Escorts.Count==re.Player.Escorts.Count && w.Player.InstalledHullMods.SequenceEqual(re.Player.InstalledHullMods),"player state identical after continuation");
        foreach(var c in CommodityCatalog.All) Assert(w.Stations.Sum(s=>s.GetStock(c))==re.Stations.Sum(s=>s.GetStock(c)),$"station stock totals identical for {c}");
        EconomyChecks.Reconcile(w); EconomyChecks.Reconcile(re);
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Phase 6 WeaponCatalog has 13 weapons and WithWeapon preserves mount geometry",()=>{
    Assert(WeaponCatalog.All.Length==13,"expected 13 catalog weapons");
    Assert(WeaponCatalog.All.Select(w=>w.Id).Distinct().Count()==13,"weapon ids unique");
    var siege=WeaponCatalog.TryGet("siege_torpedo"); Assert(siege!=null && siege.Name=="Hammerhead Torpedo Pod" && siege.WeaponKind=="missile" && siege.Archetype==WeaponArchetype.MissileSalvo && siege.DamageType==DamageType.HighExplosive && siege.Damage==68 && siege.Range==640 && siege.ProjectileSpeed==235 && siege.CooldownTicks==60 && siege.HeatCost==18 && siege.BurstCount==1 && siege.BurstIntervalTicks==1 && siege.SpreadRad==0.02 && siege.SplashRadius==48 && siege.BeamDurationTicks==0 && siege.CreditCost==620,"siege_torpedo entry");
    var tachyon=WeaponCatalog.TryGet("tachyon_lance"); Assert(tachyon!=null && tachyon.Name=="Tachyon Heavy Lance" && tachyon.WeaponKind=="energy" && tachyon.Archetype==WeaponArchetype.BeamLance && tachyon.DamageType==DamageType.Energy && tachyon.Damage==42 && tachyon.Range==580 && tachyon.ProjectileSpeed==760 && tachyon.CooldownTicks==26 && tachyon.HeatCost==19 && tachyon.BurstCount==1 && tachyon.BurstIntervalTicks==1 && tachyon.SpreadRad==0.0 && tachyon.SplashRadius==0 && tachyon.BeamDurationTicks==12 && tachyon.CreditCost==680,"tachyon_lance entry");
    var scatter=WeaponCatalog.TryGet("scatter_cannon"); Assert(scatter!=null && scatter.Name=="Broadsword Scattergun" && scatter.WeaponKind=="ballistic" && scatter.Archetype==WeaponArchetype.Autocannon && scatter.DamageType==DamageType.Kinetic && scatter.Damage==6 && scatter.Range==270 && scatter.ProjectileSpeed==540 && scatter.CooldownTicks==14 && scatter.HeatCost==8 && scatter.BurstCount==4 && scatter.BurstIntervalTicks==1 && scatter.SpreadRad==0.16 && scatter.SplashRadius==0 && scatter.BeamDurationTicks==0 && scatter.CreditCost==280,"scatter_cannon entry");
    var ion=WeaponCatalog.TryGet("ion_cannon"); Assert(ion!=null && ion.Name=="Ion Disruptor Cannon" && ion.WeaponKind=="energy" && ion.Archetype==WeaponArchetype.IonDisruptor && ion.DamageType==DamageType.Energy && ion.Damage==16 && ion.Range==420 && ion.ProjectileSpeed==540 && ion.CooldownTicks==18 && ion.HeatCost==13 && ion.BurstCount==1 && ion.BurstIntervalTicks==1 && ion.SpreadRad==0.02 && ion.SplashRadius==0 && ion.BeamDurationTicks==0 && ion.CreditCost==490,"ion_cannon entry");
    var heavyFlak=WeaponCatalog.TryGet("heavy_flak"); Assert(heavyFlak!=null && heavyFlak.Name=="Bastion Flak Battery" && heavyFlak.WeaponKind=="pd" && heavyFlak.Archetype==WeaponArchetype.FlakCannon && heavyFlak.DamageType==DamageType.Fragmentation && heavyFlak.Damage==12 && heavyFlak.Range==340 && heavyFlak.ProjectileSpeed==660 && heavyFlak.CooldownTicks==14 && heavyFlak.HeatCost==7 && heavyFlak.BurstCount==2 && heavyFlak.BurstIntervalTicks==3 && heavyFlak.SpreadRad==0.08 && heavyFlak.SplashRadius==42 && heavyFlak.BeamDurationTicks==0 && heavyFlak.CreditCost==440,"heavy_flak entry");
    var w=WeaponCatalog.TryGet("railgun_mk1"); Assert(w!=null && w.Name=="Coilgun Rail Turret" && w.CreditCost==420,"railgun entry");
    Assert(WeaponCatalog.TryGet("nope")==null,"unknown weapon rejected");
    var hp=HullCatalog.KestrelFreighter.Hardpoints[0];
    var swapped=hp.WithWeapon(w!);
    Assert(swapped.LocalX==hp.LocalX && swapped.LocalY==hp.LocalY && swapped.NeutralAngle==hp.NeutralAngle && swapped.TraverseLimitRad==hp.TraverseLimitRad,"mount geometry preserved");
    Assert(swapped.Name==w!.Name && swapped.Archetype==WeaponArchetype.Railgun && swapped.Damage==28 && swapped.Range==490 && swapped.ProjectileSpeed==720 && swapped.CooldownTicks==16 && swapped.DamageType==DamageType.Kinetic,"weapon stats swapped");
});
Test("Phase 27 All 13 catalog weapons fire for 90 ticks against an in-range target",()=>{
    Assert(WeaponCatalog.All.Length==13,"expected 13 catalog weapons");
    foreach(var weapon in WeaponCatalog.All){
        var w=new CombatWorld{ ScenarioName="phase27-"+weapon.Id, Mode=CombatMode.Arena, Seed=27, RngState=27 };
        var shooter=CombatEngine.SpawnShip(w,"Shooter",0,"patrol_frigate",0,0,0,FleetOrder.Hold);
        CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",150,0,Math.PI,FleetOrder.Hold);
        var fitted=Enumerable.Range(0,shooter.Turrets.Length).ToDictionary(i=>i, _=>weapon.Id);
        CombatEngine.ApplyFittedWeapons(shooter,fitted);
        Assert(shooter.Turrets.All(t=>t.Def.Name==weapon.Name),$"{weapon.Id} fitted on all turrets");
        for(int i=0;i<90;i++) CombatEngine.Step(w);
        Assert(w.ShotsFired>0,$"{weapon.Id} should fire within 90 ticks, got {w.ShotsFired}");
        Assert(w.Ships.All(s=>double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.HullHp)&&double.IsFinite(s.Armor)),$"{weapon.Id} ship state finite");
        Assert(w.Projectiles.All(p=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&double.IsFinite(p.Vx)&&double.IsFinite(p.Vy)),$"{weapon.Id} projectile state finite");
        Assert(w.Beams.All(b=>double.IsFinite(b.StartX)&&double.IsFinite(b.StartY)&&double.IsFinite(b.EndX)&&double.IsFinite(b.EndY)),$"{weapon.Id} beam state finite");
    }
});
Test("Slice 8 SpawnShip staggers non-PD turret cooldowns 0,3,6,9 capped, PD at 0",()=>{
    foreach(var hullId in new[]{"cruiser_heavy","destroyer_lancer","carrier_bastion","interceptor"}){
        var w=new CombatWorld{ ScenarioName="slice8-stagger", Mode=CombatMode.Arena, Seed=8, RngState=8 };
        var s=CombatEngine.SpawnShip(w,"Heavy",0,hullId,0,0,0,FleetOrder.Hold);
        int nonPd=0;
        foreach(var t in s.Turrets){
            if(t.Def.WeaponKind=="pd") Assert(t.Cooldown==0,$"{hullId} PD turret should start at 0, got {t.Cooldown}");
            else { Assert(t.Cooldown==Math.Min(9,nonPd*3),$"{hullId} non-PD #{nonPd} should stagger to {Math.Min(9,nonPd*3)}, got {t.Cooldown}"); nonPd++; }
        }
        Assert(nonPd>=2,$"{hullId} should have >=2 non-PD turrets, got {nonPd}");
        var firsts=s.Turrets.Where(t=>t.Def.WeaponKind!="pd").Select(t=>t.Cooldown).Take(4).ToArray();
        Assert(firsts.Distinct().Count()==firsts.Length,$"{hullId} first non-PD fire ticks should be distinct, got {string.Join(',',firsts)}");
    }
});
Test("Slice 8 all 6 scenarios deterministic, zero-NaN over 300 ticks",()=>{
    var builders=new (string Name, Func<CombatWorld> Build)[]{
        ("ConvoyAmbush",()=>CombatScenarios.ConvoyAmbush(42)),
        ("CapitalFleetBattle",()=>CombatScenarios.CapitalFleetBattle(42)),
        ("DestroyerWolfpack",()=>CombatScenarios.DestroyerWolfpack(42)),
        ("FrigateDuel",()=>CombatScenarios.FrigateDuel(42)),
        ("BastionSiege",()=>CombatScenarios.BastionSiege(42)),
        ("AsteroidAmbush",()=>CombatScenarios.AsteroidAmbush(42)),
    };
    foreach(var (name,build) in builders){
        var o1=CombatEngine.Run(build(),300);
        var o2=CombatEngine.Run(build(),300);
        Assert(o1.OutcomeHash==o2.OutcomeHash,$"{name} replay mismatch {o1.OutcomeHash} vs {o2.OutcomeHash}");
        var w=build(); for(int i=0;i<300;i++) CombatEngine.Step(w);
        Assert(w.Ships.All(s=>double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.Angle)&&double.IsFinite(s.HullHp)&&double.IsFinite(s.Vx)&&double.IsFinite(s.Vy)),$"{name} ship state finite");
        Assert(w.Projectiles.All(p=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&double.IsFinite(p.Vx)&&double.IsFinite(p.Vy)),$"{name} projectile state finite");
        Assert(w.Beams.All(b=>double.IsFinite(b.StartX)&&double.IsFinite(b.StartY)&&double.IsFinite(b.EndX)&&double.IsFinite(b.EndY)),$"{name} beam state finite");
    }
});
Test("Slice 9 all 6 scenarios 600-tick multi-seed stress: finite state, active combat, seed-42 replay",()=>{
    var builders=new (string Name, Func<int,CombatWorld> Build)[]{
        ("ConvoyAmbush",seed=>CombatScenarios.ConvoyAmbush(seed)),
        ("CapitalFleetBattle",seed=>CombatScenarios.CapitalFleetBattle(seed)),
        ("DestroyerWolfpack",seed=>CombatScenarios.DestroyerWolfpack(seed)),
        ("FrigateDuel",seed=>CombatScenarios.FrigateDuel(seed)),
        ("BastionSiege",seed=>CombatScenarios.BastionSiege(seed)),
        ("AsteroidAmbush",seed=>CombatScenarios.AsteroidAmbush(seed)),
    };
    void Run600(CombatWorld w){ for(int i=0;i<600;i++) CombatEngine.Step(w); }
    void AssertFinite(CombatWorld w,string label){
        Assert(w.Tick==600,$"{label} should complete 600 ticks, got {w.Tick}");
        foreach(var s in w.Ships){
            Assert(double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.Vx)&&double.IsFinite(s.Vy)&&double.IsFinite(s.Angle)&&double.IsFinite(s.AngularVel), $"{label} {s.Name} position/velocity/angle finite");
            Assert(double.IsFinite(s.HullHp)&&double.IsFinite(s.FrontShield)&&double.IsFinite(s.RearShield)&&double.IsFinite(s.SoftFlux)&&double.IsFinite(s.HardFlux), $"{label} {s.Name} hull/shields/flux finite");
            Assert(double.IsFinite(s.EngineHp)&&double.IsFinite(s.ReactorHp)&&double.IsFinite(s.ShieldGenHp), $"{label} {s.Name} subsystem HPs finite");
            foreach(var t in s.Turrets) Assert(double.IsFinite(t.Hp), $"{label} {s.Name} turret HP finite");
        }
        Assert(w.Projectiles.All(p=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&double.IsFinite(p.Vx)&&double.IsFinite(p.Vy)), $"{label} projectile state finite");
        Assert(w.Beams.All(b=>double.IsFinite(b.StartX)&&double.IsFinite(b.StartY)&&double.IsFinite(b.EndX)&&double.IsFinite(b.EndY)), $"{label} beam state finite");
    }
    foreach(var (name,build) in builders){
        foreach(int seed in new[]{42,101,777}){
            var w=build(seed); Run600(w);
            AssertFinite(w,$"{name} seed {seed}");
            Assert(w.ShotsFired>0||w.TotalDamageDealt>0, $"{name} seed {seed} should have active combat (shots={w.ShotsFired}, damage={w.TotalDamageDealt})");
        }
        // Deterministic replay on seed 42: identical final positions, hull HPs, event count.
        var a=build(42); Run600(a);
        var b=build(42); Run600(b);
        Assert(a.Ships.Count==b.Ships.Count, $"{name} replay ship count diverged");
        for(int i=0;i<a.Ships.Count;i++){
            Assert(a.Ships[i].Id==b.Ships[i].Id&&a.Ships[i].X==b.Ships[i].X&&a.Ships[i].Y==b.Ships[i].Y&&a.Ships[i].HullHp==b.Ships[i].HullHp, $"{name} replay diverged at ship {i} ({a.Ships[i].Name})");
        }
        Assert(a.Events.Count==b.Events.Count, $"{name} replay event count diverged {a.Events.Count} vs {b.Events.Count}");
        Assert(a.ShotsFired==b.ShotsFired&&a.TotalDamageDealt==b.TotalDamageDealt, $"{name} replay shots/damage diverged");
    }
});
Test("Phase 69 IonDisruptor hit applies +32 bonus flux and +6 turret cooldown ticks",()=>{
    var w=new CombatWorld{ ScenarioName="ion", Mode=CombatMode.Arena, Seed=69, RngState=69 };
    var target=CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",0,0,0,FleetOrder.Hold);
    target.SoftFlux=0; foreach(var t in target.Turrets) t.Cooldown=0;
    w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=0, SourceShipId=99, Kind="energy", X=0, Y=0, Vx=100, Vy=0, Damage=16, DamageType=DamageType.Energy, Radius=3, RemainingTicks=30, Archetype=WeaponArchetype.IonDisruptor });
    CombatEngine.Step(w);
    Assert(Math.Abs(target.SoftFlux-32.0)<1e-9,$"IonDisruptor should add +32 SoftFlux, got {target.SoftFlux}");
    Assert(target.Turrets.All(t=>t.Cooldown==6),"IonDisruptor should add +6 ticks to each turret cooldown");
    Assert(w.Impacts.Any(i=>i.Kind=="ion_hit"),"IonDisruptor hit should record an ion_hit impact");
});
Test("Phase 6 FitFlagshipWeapon transfers credits conservatively and updates FittedWeapons",()=>{
    var w=Scenarios.MinimalCycle(42); var p=PlayerActions.EnablePlayer(w,"Capt. Refit",startingCredits:4000);
    var st=w.GetStation(p.DockedStationId!.Value);
    long playerBefore=PlayerActions.GetPlayerFirm(w).Credits, ownerBefore=w.GetFirm(st.OwnerFirmId).Credits;
    var r=PlayerActions.FitFlagshipWeapon(w,0,"railgun_mk1",420); Assert(r.Ok,r.Message);
    Assert(r.Message=="Fitted railgun_mk1 on hardpoint #1 for 420 cr.","fit message");
    Assert(p.FittedWeapons[0]=="railgun_mk1","fitted weapon recorded");
    Assert(PlayerActions.GetPlayerFirm(w).Credits==playerBefore-420 && w.GetFirm(st.OwnerFirmId).Credits==ownerBefore+420,"credits transferred to station owner");
    Assert(w.Events.Any(e=>e.Kind=="player_weapon_fitted"),"fit event logged");
    EconomyChecks.Reconcile(w);
    PlayerActions.Undock(w); Assert(!PlayerActions.FitFlagshipWeapon(w,1,"pd_laser",180).Ok,"undocked fit rejected");
    Assert(!p.FittedWeapons.ContainsKey(1),"no fit while undocked");
});
Test("Phase 6 ApplyFittedWeapons swaps turret archetype and WorldSave round-trips FittedWeapons",()=>{
    var battle=new CombatWorld{ScenarioName="fit",Mode=CombatMode.Arena,Seed=7,RngState=7};
    var ship=CombatEngine.SpawnShip(battle,"Flagship",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true);
    var orig=ship.Turrets[0].Def; double aim=ship.Turrets[0].AimAngle;
    CombatEngine.ApplyFittedWeapons(ship,new Dictionary<int,string>{{0,"plasma_lance"},{99,"pd_laser"},{1,"nope"}});
    Assert(ship.Turrets[0].Def.Archetype==WeaponArchetype.BeamLance && ship.Turrets[0].Def.Name=="Focused Plasma Lance" && ship.Turrets[0].Def.Damage==26,"turret swapped to plasma lance");
    Assert(ship.Turrets[0].Def.LocalX==orig.LocalX && ship.Turrets[0].Def.LocalY==orig.LocalY && ship.Turrets[0].AimAngle==aim,"geometry and aim preserved");
    Assert(ship.Turrets[1].Def.Archetype==WeaponArchetype.PulseLaser,"unknown weapon leaves turret unchanged");
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); var p=PlayerActions.EnablePlayer(aw.Economy,"Capt. SaveFit",startingCredits:4000);
    p.FittedWeapons[0]="railgun_mk1"; p.FittedWeapons[1]="pd_laser";
    string path=TempFile(); try{ WorldSave.Save(aw,path); var re=WorldSave.Load(path).Economy.Player!;
        Assert(re.FittedWeapons.Count==2 && re.FittedWeapons[0]=="railgun_mk1" && re.FittedWeapons[1]=="pd_laser","FittedWeapons round-trip"); } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Phase 8 RepairAndRestoreFleet restores hull/CR conservatively and rejects undocked/optimal",()=>{
    var w=Scenarios.MinimalCycle(42); var p=PlayerActions.EnablePlayer(w,"Capt. Repair",startingCredits:4000);
    p.CombatReadiness=0.5;
    p.Escorts.Add(new PlayerEscortShip{ Id=1, Name="Aegis-1", HullId="patrol_frigate", CombatReadiness=0.4, HullFraction=0.5 });
    var (cost,damaged,lowCr)=PlayerActions.EstimateFleetRepairCost(w);
    Assert(cost==60+90+60 && damaged==1 && lowCr==2,$"estimate cost={cost} damaged={damaged} lowCr={lowCr}");
    long playerBefore=PlayerActions.GetPlayerFirm(w).Credits;
    var st=w.GetStation(p.DockedStationId!.Value); long ownerBefore=w.GetFirm(st.OwnerFirmId).Credits;
    var r=PlayerActions.RepairAndRestoreFleet(w); Assert(r.Ok,r.Message);
    Assert(p.CombatReadiness==1.0 && p.Escorts[0].HullFraction==1.0 && p.Escorts[0].CombatReadiness==1.0,"fleet restored to 100%");
    Assert(PlayerActions.GetPlayerFirm(w).Credits==playerBefore-cost && w.GetFirm(st.OwnerFirmId).Credits==ownerBefore+cost,"credits conserved to station owner");
    Assert(w.Events.Any(e=>e.Kind=="player_fleet_repaired"),"repair event logged");
    EconomyChecks.Reconcile(w);
    Assert(!PlayerActions.RepairAndRestoreFleet(w).Ok,"already optimal rejected");
    PlayerActions.Undock(w); p.CombatReadiness=0.5;
    Assert(!PlayerActions.RepairAndRestoreFleet(w).Ok,"undocked rejected");
    EconomyChecks.Reconcile(w);
});
Test("Phase 8 SpawnPlayerEscorts honors PlayerEscortShip.DefaultOrder",()=>{
    var w=Scenarios.MinimalCycle(42); var p=PlayerActions.EnablePlayer(w,"Capt. Doctrine",startingCredits:4000);
    p.Escorts.Add(new PlayerEscortShip{ Id=1, Name="Flanker-1", HullId="interceptor", DefaultOrder="Flank" });
    p.Escorts.Add(new PlayerEscortShip{ Id=2, Name="Bogus-1", HullId="interceptor", DefaultOrder="Bogus" });
    var battle=new CombatWorld{ ScenarioName="doctrine", Mode=CombatMode.Arena, Seed=7, RngState=7 };
    var flagship=CombatEngine.SpawnShip(battle,"Flagship",0,"patrol_frigate",0,0,0,FleetOrder.Attack,isPlayer:true);
    CombatEngine.SpawnPlayerEscorts(battle,w,flagship);
    Assert(battle.Ships.First(s=>s.LinkedPlayerEscortId==1).Order==FleetOrder.Flank,"Flank doctrine honored");
    Assert(battle.Ships.First(s=>s.LinkedPlayerEscortId==2).Order==FleetOrder.Escort,"invalid doctrine falls back to Escort");
});
Test("Phase 15 focus-fire: wingmen PickTarget far target, fallback on death",()=>{
    var w=new CombatWorld{ScenarioName="focus",Mode=CombatMode.Arena,Seed=1,RngState=1};
    var wingman=CombatEngine.SpawnShip(w,"Wingman",0,"patrol_frigate",0,0,0,FleetOrder.Attack);
    var near=CombatEngine.SpawnShip(w,"Near",1,"interceptor",100,0,Math.PI,FleetOrder.Hold);
    var target=CombatEngine.SpawnShip(w,"Far",1,"patrol_frigate",400,0,Math.PI,FleetOrder.Hold);
    Assert(CombatEngine.PickTarget(w,wingman)==near,"nearest picked before focus set");
    CombatEngine.SetTeamFocusTarget(w,0,target.Id);
    Assert(w.Team0FocusTargetId==target.Id,"focus target stored");
    Assert(w.Events.Any(e=>e.Kind=="focus_target"),"focus_target event logged");
    Assert(CombatEngine.PickTarget(w,wingman)==target,"wingman picks focus target over closer hostile");
    target.Alive=false;
    Assert(CombatEngine.PickTarget(w,wingman)==near,"falls back to nearest after focus target destroyed");
    Assert(w.Team0FocusTargetId==null,"stale focus cleared on fallback");
    CombatEngine.SetTeamFocusTarget(w,0,null);
    Assert(w.Team0FocusTargetId==null,"null clears focus");
});
Test("Phase 16 PromoteEscortToFlagship swaps name, HullId, readiness and fitted weapons",()=>{
    var w=Scenarios.MinimalCycle(42); var p=PlayerActions.EnablePlayer(w,"Capt. Transfer",startingCredits:4000);
    Assert(p.HullId=="kestrel_freighter" && p.HullName=="Kestrel Light Freighter","default flagship hull identity");
    p.ShipName="MV Wayfarer"; p.CombatReadiness=0.5; p.FittedWeapons[0]="plasma_lance"; p.FittedWeapons[1]="pd_laser";
    var escort=new PlayerEscortShip{ Id=1, Name="Aegis-1", HullId="patrol_frigate", CombatReadiness=0.8 };
    escort.FittedWeapons[0]="railgun_mk1";
    p.Escorts.Add(escort);
    var (ok,msg)=PlayerActions.PromoteEscortToFlagship(w,1,"Aegis Patrol Frigate");
    Assert(ok,$"promotion succeeds: {msg}");
    Assert(msg=="Transferred command flag to Aegis-1 (Aegis Patrol Frigate).",$"promotion message: {msg}");
    Assert(p.ShipName=="Aegis-1" && p.HullId=="patrol_frigate" && p.HullName=="Aegis Patrol Frigate","flagship took escort identity");
    Assert(Math.Abs(p.CombatReadiness-0.8)<1e-9,"flagship took escort readiness");
    Assert(p.FittedWeapons.Count==1 && p.FittedWeapons[0]=="railgun_mk1","flagship took escort fitted weapons");
    Assert(escort.Name=="MV Wayfarer" && escort.HullId=="kestrel_freighter","escort took former flagship identity");
    Assert(Math.Abs(escort.CombatReadiness-0.5)<1e-9,"escort took former flagship readiness");
    Assert(escort.FittedWeapons.Count==2 && escort.FittedWeapons[0]=="plasma_lance" && escort.FittedWeapons[1]=="pd_laser","escort took former flagship fitted weapons");
    Assert(w.Events.Any(e=>e.Kind=="player_flagship_changed"),"player_flagship_changed logged");
    Assert(!PlayerActions.PromoteEscortToFlagship(w,99,"X").Ok,"unknown escort rejected");
    EconomyChecks.Reconcile(w);
});
Test("Phase 16 StartEncounter uses promoted HullId, default keeps patrol_frigate",()=>{
    var camp=CampaignEngine.StartNew(seed:42,systems:15); var p=camp.World.Economy.Player!;
    var def=CampaignEngine.StartEncounter(camp,"default",raiderCount:1);
    Assert(def.Ships.First(s=>s.IsPlayerControlled).Hull.Id=="patrol_frigate","default kestrel keeps patrol_frigate profile");
    p.HullId="interceptor";
    var promoted=CampaignEngine.StartEncounter(camp,"promoted",raiderCount:1);
    Assert(promoted.Ships.First(s=>s.IsPlayerControlled).Hull.Id=="interceptor","promoted HullId used for flagship spawn");
    p.HullId="bogus_hull";
    var invalid=CampaignEngine.StartEncounter(camp,"invalid",raiderCount:1);
    Assert(invalid.Ships.First(s=>s.IsPlayerControlled).Hull.Id=="patrol_frigate","invalid HullId falls back to patrol_frigate");
});
Test("Phase 35 ComputeFormationOffset distinct symmetric port/starboard for Wedge Line Screen",()=>{
    var w0=CombatEngine.ComputeFormationOffset(FleetFormation.Wedge,0,0);
    var w1=CombatEngine.ComputeFormationOffset(FleetFormation.Wedge,1,0);
    var w2=CombatEngine.ComputeFormationOffset(FleetFormation.Wedge,2,0);
    Assert(w0==(-85,-100) && w1==(-85,100) && w2==(-170,-200), $"wedge offsets: {w0} {w1} {w2}");
    var l0=CombatEngine.ComputeFormationOffset(FleetFormation.Line,0,0);
    var l1=CombatEngine.ComputeFormationOffset(FleetFormation.Line,1,0);
    Assert(l0==(0,-110) && l1==(0,110), $"line offsets: {l0} {l1}");
    var s0=CombatEngine.ComputeFormationOffset(FleetFormation.Screen,0,0);
    var s1=CombatEngine.ComputeFormationOffset(FleetFormation.Screen,1,0);
    var s2=CombatEngine.ComputeFormationOffset(FleetFormation.Screen,2,0);
    Assert(s0==(65,-95) && s1==(65,95) && s2==(45,-190), $"screen offsets: {s0} {s1} {s2}");
    Assert(w0!=l0 && l0!=s0 && w0!=s0, "formations distinct for slot 0");
    Assert(Math.Abs(w0.OffsetY+w1.OffsetY)<1e-9 && Math.Abs(l0.OffsetY+l1.OffsetY)<1e-9 && Math.Abs(s0.OffsetY+s1.OffsetY)<1e-9, "port/starboard symmetric");
    var rot=CombatEngine.ComputeFormationOffset(FleetFormation.Wedge,0,Math.PI/2);
    Assert(Math.Abs(rot.OffsetX-100)<1e-9 && Math.Abs(rot.OffsetY+85)<1e-9, $"rotated wedge: {rot}");
});
Test("Phase 35 SpawnPlayerEscorts assigns slots/formation and Escort AI steers to slots",()=>{
    var w=Scenarios.MinimalCycle(42); var p=PlayerActions.EnablePlayer(w,"Capt. Formation",startingCredits:4000);
    p.FleetFormation="Line";
    p.Escorts.Add(new PlayerEscortShip{ Id=1, Name="Escort-A", HullId="patrol_frigate", DefaultOrder="Escort" });
    p.Escorts.Add(new PlayerEscortShip{ Id=2, Name="Escort-B", HullId="patrol_frigate", DefaultOrder="Escort" });
    var combat=new CombatWorld{ ScenarioName="formation-test", Mode=CombatMode.Continuous, Seed=42, BoundaryRadius=1800, RngState=12345 };
    var flagship=CombatEngine.SpawnShip(combat,"Flagship",0,"patrol_frigate",0,0,0,FleetOrder.Attack);
    CombatEngine.SpawnPlayerEscorts(combat,w,flagship);
    Assert(combat.Team0Formation==FleetFormation.Line, $"Team0Formation from player: {combat.Team0Formation}");
    var spawned=combat.Ships.Where(s=>s.LinkedPlayerEscortId.HasValue).OrderBy(s=>s.FormationSlotIndex).ToArray();
    Assert(spawned.Length==2 && spawned[0].FormationSlotIndex==0 && spawned[1].FormationSlotIndex==1, "formation slot indices assigned");
    for(int i=0;i<spawned.Length;i++){
        var off=CombatEngine.ComputeFormationOffset(FleetFormation.Line,i,0);
        Assert(Math.Abs(spawned[i].X-off.OffsetX)<1e-9 && Math.Abs(spawned[i].Y-off.OffsetY)<1e-9, $"escort {i} spawned at formation offset");
    }
    var escort=spawned[0];
    var slot=CombatEngine.ComputeFormationOffset(FleetFormation.Line,0,0);
    escort.X=slot.OffsetX+400; escort.Y=slot.OffsetY+400; escort.Vx=0; escort.Vy=0;
    double before=Math.Sqrt((escort.X-slot.OffsetX)*(escort.X-slot.OffsetX)+(escort.Y-slot.OffsetY)*(escort.Y-slot.OffsetY));
    for(int i=0;i<60;i++) CombatEngine.Step(combat);
    double after=Math.Sqrt((escort.X-slot.OffsetX)*(escort.X-slot.OffsetX)+(escort.Y-slot.OffsetY)*(escort.Y-slot.OffsetY));
    Assert(after<before, $"escort steers toward formation slot: before={before:0.0} after={after:0.0}");
});
Test("Phase 36 targeting_core extends non-PD range by 15%",()=>{
    var tc=HullModCatalog.TryGet("targeting_core"); Assert(tc!=null && tc.Name=="Advanced Targeting Core" && tc.MetalCost==2 && tc.HullPartsCost==1 && tc.ElectronicsCost==3 && tc.CreditCost==350 && tc.Summary=="+15% weapon range on all non-PD hardpoints","targeting_core catalog entry");
    double baseRange=HullCatalog.PatrolFrigate.Hardpoints.Max(h=>h.WeaponKind!="pd"?h.Range:0);
    Assert(baseRange==460,"patrol_frigate max non-PD range is 460");
    CombatWorld Make(string? mod){ var w=new CombatWorld{ScenarioName="targeting",Mode=CombatMode.Arena,Seed=7,RngState=7}; var s=CombatEngine.SpawnShip(w,"Shooter",0,"patrol_frigate",0,0,0,FleetOrder.Hold); if(mod!=null) CombatEngine.ApplyHullModsToShip(s,new[]{mod}); CombatEngine.SpawnShip(w,"Target",1,"patrol_frigate",1.10*baseRange,0,Math.PI,FleetOrder.Hold); return w; }
    var plain=Make(null); for(int i=0;i<10;i++) CombatEngine.Step(plain);
    Assert(plain.ShotsFired==0,$"without targeting_core, target at 1.10x range should not be engaged, got {plain.ShotsFired} shots");
    var boosted=Make("targeting_core"); for(int i=0;i<10;i++) CombatEngine.Step(boosted);
    Assert(boosted.ShotsFired>0,$"with targeting_core, target at 1.10x range should be engaged, got {boosted.ShotsFired} shots");
});
Test("Phase 36 missile_racks adds +1 missile per salvo",()=>{
    var mr=HullModCatalog.TryGet("missile_racks"); Assert(mr!=null && mr.Name=="Expanded Missile Racks" && mr.MetalCost==3 && mr.HullPartsCost==2 && mr.ElectronicsCost==2 && mr.CreditCost==380 && mr.Summary=="+1 extra missile per salvo on Missile hardpoints","missile_racks catalog entry");
    var salvo=HullCatalog.RaiderCorvette.Hardpoints.First(h=>h.WeaponKind=="missile"); Assert(salvo.Archetype==WeaponArchetype.MissileSalvo && salvo.BurstCount==2,"raider salvo hardpoint is MissileSalvo BurstCount 2");
    CombatWorld Make(string? mod){ var w=new CombatWorld{ScenarioName="missile-racks",Mode=CombatMode.Arena,Seed=7,RngState=7}; var s=CombatEngine.SpawnShip(w,"Shooter",0,"raider_corvette",0,0,0,FleetOrder.Hold); if(mod!=null) CombatEngine.ApplyHullModsToShip(s,new[]{mod}); CombatEngine.SpawnShip(w,"Target",1,"interceptor",200,0,Math.PI,FleetOrder.Hold); return w; }
    var plain=Make(null); for(int i=0;i<4;i++) CombatEngine.Step(plain); // Slice 8: missile turret staggered 3 ticks
    var plainTurret=plain.Ships[0].Turrets.First(t=>t.Def.WeaponKind=="missile");
    Assert(plain.Projectiles.Count(p=>p.Kind=="missile")==1 && plainTurret.BurstRemaining==1,$"without missile_racks, salvo fires 1 missile with 1 burst remaining, got {plain.Projectiles.Count(p=>p.Kind=="missile")} missiles / BurstRemaining {plainTurret.BurstRemaining}");
    var boosted=Make("missile_racks"); for(int i=0;i<4;i++) CombatEngine.Step(boosted);
    var boostedTurret=boosted.Ships[0].Turrets.First(t=>t.Def.WeaponKind=="missile");
    Assert(boosted.Projectiles.Count(p=>p.Kind=="missile")==1 && boostedTurret.BurstRemaining==2,$"with missile_racks, salvo fires 1 missile with 2 burst remaining (+1), got {boosted.Projectiles.Count(p=>p.Kind=="missile")} missiles / BurstRemaining {boostedTurret.BurstRemaining}");
});
Test("Phase 45 WorldSave round-trip preserves every player and escort field",()=>{
    var aw=AutonomyEngine.Create(seed:42,hardCap:16,systems:15); AutonomyEngine.Run(aw,5,verifyEveryTick:true);
    var econ=aw.Economy;
    var p=PlayerActions.EnablePlayer(econ,"Capt. RoundTrip",startingCredits:4000);
    p.HullId="patrol_frigate"; p.ShipName="VNS RoundTrip"; p.HullName="Patrol Frigate";
    p.FittedWeapons[0]="railgun_mk1"; p.FittedWeapons[1]="pulse_laser"; p.FittedWeapons[2]="missile_salvo";
    p.InstalledHullMods.Add("targeting_core"); p.InstalledHullMods.Add("missile_racks"); p.InstalledHullMods.Add("heavy_armor");
    p.ActiveBounty=new BountyContract(1,2,3,"Bounty Target",12345,9);
    p.BountiesCompleted=4; p.BattlesWon=7; p.EnemiesDestroyed=23; p.FleetFormation="Screen";
    foreach(var id in econ.Map.Systems.Take(3).Select(s=>s.Id)) p.BookmarkedSystems.Add(id);
    var ace=new PlayerEscortShip{Id=1,Name="VNS Ace",HullId="interceptor",DefaultOrder="Intercept",Kills=6,BattlesSurvived=7};
    ace.FittedWeapons[0]="plasma_lance"; ace.FittedWeapons[1]="pd_laser";
    var vet=new PlayerEscortShip{Id=2,Name="VNS Vet",HullId="raider_corvette",DefaultOrder="Flank",Kills=3,BattlesSurvived=2};
    vet.FittedWeapons[0]="missile_salvo";
    p.Escorts.Add(ace); p.Escorts.Add(vet);
    Assert(ace.VeteranRank==2 && vet.VeteranRank==1,"escort veteran ranks set up as ACE/VETERAN");
    EconomyChecks.Reconcile(econ);
    string path=TempFile();
    try{
        WorldSave.Save(aw,path);
        var reloaded=WorldSave.Load(path); var rp=reloaded.Economy.Player!;
        Assert(rp.HullId=="patrol_frigate" && rp.ShipName=="VNS RoundTrip" && rp.HullName=="Patrol Frigate","flagship identity round-trips");
        Assert(rp.FittedWeapons.Count==3 && rp.FittedWeapons[0]=="railgun_mk1" && rp.FittedWeapons[1]=="pulse_laser" && rp.FittedWeapons[2]=="missile_salvo","flagship fitted weapons round-trip");
        Assert(rp.InstalledHullMods.Count==3 && rp.InstalledHullMods.Contains("targeting_core") && rp.InstalledHullMods.Contains("missile_racks") && rp.InstalledHullMods.Contains("heavy_armor"),"installed hull mods incl. targeting_core/missile_racks round-trip");
        Assert(rp.ActiveBounty is { IssuerFirmId:1, IssuerFactionId:2, TargetSystemId:3, TargetSystemName:"Bounty Target", RewardCredits:12345, StandingBonus:9 },"active bounty round-trips");
        Assert(rp.BountiesCompleted==4 && rp.BattlesWon==7 && rp.EnemiesDestroyed==23,"combat counters round-trip");
        Assert(rp.FleetFormation=="Screen","fleet formation round-trips");
        Assert(rp.BookmarkedSystems.Count==3 && econ.Map.Systems.Take(3).All(s=>rp.BookmarkedSystems.Contains(s.Id)),"bookmarked systems round-trip");
        Assert(rp.Escorts.Count==2,"escorts round-trip");
        var ra=rp.Escorts[0];
        Assert(ra.Name=="VNS Ace" && ra.HullId=="interceptor" && ra.DefaultOrder=="Intercept" && ra.Kills==6 && ra.BattlesSurvived==7 && ra.VeteranRank==2,"ace escort fields and derived VeteranRank round-trip");
        Assert(ra.FittedWeapons.Count==2 && ra.FittedWeapons[0]=="plasma_lance" && ra.FittedWeapons[1]=="pd_laser","ace escort fitted weapons round-trip");
        var rv=rp.Escorts[1];
        Assert(rv.Name=="VNS Vet" && rv.HullId=="raider_corvette" && rv.DefaultOrder=="Flank" && rv.Kills==3 && rv.BattlesSurvived==2 && rv.VeteranRank==1,"veteran escort fields and derived VeteranRank round-trip");
        Assert(rv.FittedWeapons.Count==1 && rv.FittedWeapons[0]=="missile_salvo","veteran escort fitted weapons round-trip");
        EconomyChecks.Reconcile(reloaded.Economy);
    } finally { if(File.Exists(path)) File.Delete(path); }
});
Test("Phase 52 BastionCarrier AI kites away when hostile closes inside 180u",()=>{
    var w=new CombatWorld{ScenarioName="carrier-kite",Mode=CombatMode.Continuous,Seed=42,RngState=42};
    var carrier=CombatEngine.SpawnShip(w,"Bastion",0,"carrier_bastion",0,0,Math.PI,FleetOrder.Attack);
    var hostile=CombatEngine.SpawnShip(w,"Raider",1,"interceptor",180,0,Math.PI,FleetOrder.Hold);
    double initial=Math.Sqrt((hostile.X-carrier.X)*(hostile.X-carrier.X)+(hostile.Y-carrier.Y)*(hostile.Y-carrier.Y));
    Assert(initial<260,"carrier starts inside kite threshold");
    for(int i=0;i<45;i++) CombatEngine.Step(w);
    double final=Math.Sqrt((hostile.X-carrier.X)*(hostile.X-carrier.X)+(hostile.Y-carrier.Y)*(hostile.Y-carrier.Y));
    Assert(final>initial,$"carrier kites away: initial={initial:0.0} final={final:0.0}");
    Assert(!double.IsNaN(carrier.X)&&!double.IsNaN(carrier.Y)&&!double.IsNaN(carrier.Angle),"carrier state finite");
});
Test("Phase W3 RoleTargeting_CapitalPrefersCruiserOverFighter",()=>{
    var w=new CombatWorld{ScenarioName="w3-targeting",Mode=CombatMode.Continuous,Seed=42,RngState=42};
    var cruiser=CombatEngine.SpawnShip(w,"HeavyCruiser",0,"cruiser_heavy",0,0,0,FleetOrder.Attack);
    var fighter=CombatEngine.SpawnShip(w,"Interceptor",1,"interceptor",350,0,Math.PI,FleetOrder.Hold);
    var hostileCruiser=CombatEngine.SpawnShip(w,"HostileHeavyCruiser",1,"cruiser_heavy",480,0,Math.PI,FleetOrder.Hold);
    var picked=CombatEngine.PickTarget(w,cruiser);
    if(picked is not { } pickedShip || pickedShip.Id!=hostileCruiser.Id) throw new Exception($"cruiser prefers hostile cruiser at 480u over closer fighter at 350u (picked {picked?.Name ?? "null"})");
    Assert(pickedShip.Id!=fighter.Id,"cruiser does not target closer fighter");
});
Test("Phase W3 BacklineDoctrine_CarrierStaysBehindEscortScreen",()=>{
    var w=CombatScenarios.CapitalFleetBattle(42);
    // Team 1 has no carrier_bastion in this 6v6 (its backline anchor is the
    // Corsair Vanguard cruiser); assert the AI backline anchor stays behind
    // its forward interceptor/corvette screen on average over 120 ticks.
    var backline=w.Ships.First(s=>s.Team==1 && s.Name=="Corsair Vanguard");
    Assert(backline.X>w.Ships.Where(s=>s.Team==1 && s.Hull.Role is "fighter" or "corvette").Max(s=>s.X),"backline anchor starts behind screen");
    double backSum=0,screenSum=0; int backN=0,screenN=0;
    for(int i=0;i<120;i++){
        CombatEngine.Step(w);
        if(backline.Alive && !backline.Retreated){ backSum+=backline.X; backN++; }
        foreach(var s in w.Ships.Where(s=>s.Team==1 && s.Alive && !s.Retreated && s.Hull.Role is "fighter" or "corvette")){ screenSum+=s.X; screenN++; }
    }
    Assert(backN>0 && screenN>0,"backline and screen sampled over 120 ticks");
    Assert(backSum/backN>screenSum/screenN,$"backline anchor stays behind screen: avgX backline={backSum/backN:0.0} screen={screenSum/screenN:0.0}");
});
Test("Phase 52 AI steering directly toward asteroid biases around it",()=>{
    var w=new CombatWorld{ScenarioName="asteroid-avoid",Mode=CombatMode.Continuous,Seed=42,RngState=42};
    var ship=CombatEngine.SpawnShip(w,"Aegis",0,"patrol_frigate",0,0,0,FleetOrder.Attack);
    CombatEngine.SpawnShip(w,"Raider",1,"interceptor",600,0,Math.PI,FleetOrder.Hold);
    w.Obstacles.Add(new CombatObstacle{Id=0,X=100,Y=0,Radius=40,Seed=1,Kind="asteroid"});
    for(int i=0;i<10;i++) CombatEngine.Step(w);
    Assert(Math.Abs(ship.Angle)>0.15,$"heading biased around asteroid: angle={ship.Angle:0.00}");
    Assert(!double.IsNaN(ship.X)&&!double.IsNaN(ship.Y)&&!double.IsNaN(ship.Vx)&&!double.IsNaN(ship.Vy),"ship state finite");
});
Test("Phase 52 all 5 combat scenarios deterministic with zero NaN state",()=>{
    (string,Func<CombatWorld>)[] factories=[
        ("convoy",()=>CombatScenarios.ConvoyAmbush(42,CombatMode.Continuous)),
        ("capital",()=>CombatScenarios.CapitalFleetBattle(42,CombatMode.Continuous)),
        ("wolfpack",()=>CombatScenarios.DestroyerWolfpack(42,CombatMode.Continuous)),
        ("duel",()=>CombatScenarios.FrigateDuel(42,CombatMode.Arena)),
        ("siege",()=>CombatScenarios.BastionSiege(42,CombatMode.Continuous))];
    foreach(var (name,make) in factories){
        var o1=CombatEngine.Run(make(),600);
        var w2=make(); var o2=CombatEngine.Run(w2,600);
        Assert(o1.OutcomeHash==o2.OutcomeHash,$"{name} deterministic: {o1.OutcomeHash} vs {o2.OutcomeHash}");
        foreach(var s in w2.Ships) Assert(!double.IsNaN(s.X)&&!double.IsNaN(s.Y)&&!double.IsNaN(s.Vx)&&!double.IsNaN(s.Vy)&&!double.IsNaN(s.Angle)&&!double.IsNaN(s.HullHp), $"{name} ship {s.Name} has no NaN state");
    }
});
Test("Phase 58 full end-to-end campaign playtest: trade, bounty, fit, combat, repair, save/reload",()=>{
    var camp=CampaignEngine.StartNew(seed:42,systems:40,hardCap:18);
    var econ=camp.World.Economy;
    var p=econ.Player!;
    Assert(p.DockedStationId.HasValue,"player starts docked");
    // Dock at a faction station in the current system so a bounty is available.
    var factionStation=econ.Stations.FirstOrDefault(st=>st.SystemId==p.CurrentSystemId && econ.GetFirm(st.OwnerFirmId).FactionId>0);
    Assert(factionStation!=null,"current system has a faction station");
    if(p.DockedStationId!=factionStation!.Id) Assert(PlayerActions.Dock(econ,factionStation.Id).Ok,"dock at faction station");
    var st=econ.GetStation(p.DockedStationId!.Value);
    // Ensure ample credits and physical stock for every purchase below.
    var firm=PlayerActions.GetPlayerFirm(econ); firm.Credits+=20000; econ.InitialTotalCredits+=20000;
    foreach(var c in new[]{Commodity.Metal,Commodity.HullParts,Commodity.Electronics}){ st.Capacity[c]=200; st.Stock[c]=st.GetStock(c)+30; econ.Inventory.Founding[c]+=30; }
    EconomyChecks.Reconcile(econ);
    // 1. Buy & sell a commodity.
    Assert(PlayerActions.BuyCommodity(econ,Commodity.Metal,2).Ok,"buy Metal");
    Assert(p.GetCargo(Commodity.Metal)>=2,"Metal in cargo after buy");
    Assert(PlayerActions.SellCommodity(econ,Commodity.Metal,1).Ok,"sell Metal");
    Assert(p.GetCargo(Commodity.Metal)>=1,"Metal remains after selling one");
    EconomyChecks.Reconcile(econ);
    // 2. Accept the station's Raider Bounty.
    Assert(PlayerActions.AcceptBounty(econ).Ok,"accept bounty");
    Assert(p.ActiveBounty!=null,"ActiveBounty set");
    int bountyFaction=p.ActiveBounty!.IssuerFactionId;
    int standingBefore=p.GetStanding(bountyFaction);
    // 3. Commission escort, fit custom weapons, install hull mods, bookmarks, formation/order.
    var escortBuy=PlayerActions.BuyEscortShip(econ,"patrol_frigate","E2E Escort"); Assert(escortBuy.Ok,escortBuy.Message);
    int escortId=p.Escorts[^1].Id;
    Assert(PlayerActions.FitFlagshipWeapon(econ,0,"tachyon_lance",680).Ok,"fit tachyon_lance on flagship");
    Assert(PlayerActions.FitEscortWeapon(econ,escortId,0,"siege_torpedo",620).Ok,"fit siege_torpedo on escort");
    Assert(PlayerActions.InstallHullMod(econ,"targeting_core").Ok,"install targeting_core");
    Assert(PlayerActions.InstallHullMod(econ,"missile_racks").Ok,"install missile_racks");
    int bm1=econ.Map.Systems[0].Id, bm2=econ.Map.Systems[1].Id;
    Assert(PlayerActions.ToggleBookmark(econ,bm1) && PlayerActions.ToggleBookmark(econ,bm2),"bookmark two systems");
    Assert(p.BookmarkedSystems.SetEquals(new[]{bm1,bm2}),"two bookmarks recorded");
    p.FleetFormation="Line";
    p.Escorts.First(e=>e.Id==escortId).DefaultOrder="Flank";
    EconomyChecks.Reconcile(econ);
    // 4. Start campaign encounter and verify loadout/formation propagation.
    var battle=CampaignEngine.StartEncounter(camp,"Phase 58 bounty",raiderCount:1);
    var flagship=battle.Ships.First(s=>s.IsPlayerControlled);
    Assert(flagship.Turrets.Any(t=>t.Def.Name=="Tachyon Heavy Lance"),"flagship has tachyon_lance");
    Assert(flagship.InstalledHullMods.Contains("targeting_core") && flagship.InstalledHullMods.Contains("missile_racks"),"flagship has targeting_core + missile_racks");
    var spawnedEscort=battle.Ships.First(s=>s.LinkedPlayerEscortId==escortId);
    Assert(spawnedEscort.Turrets.Any(t=>t.Def.Name=="Hammerhead Torpedo Pod"),"escort has siege_torpedo");
    Assert(spawnedEscort.Order==FleetOrder.Flank,"escort order is Flank");
    Assert(battle.Team0Formation==FleetFormation.Line,"Team0Formation is Line");
    Assert(battle.Obstacles.Count==4,"StartEncounter spawns 4 asteroid obstacles");
    // 5. Run combat to a decisive player victory, then resolve into the campaign.
    // ResolveEncounter alone must apply the economy handoff (no explicit ApplyOutcomeToEconomy).
    var outcome=CombatEngine.Run(battle,1800);
    Assert(outcome.IsOver && outcome.Team1Alive==0 && flagship.Alive,$"decisive player victory: {outcome.Scenario} t1Alive={outcome.Team1Alive} flagshipAlive={flagship.Alive}");
    spawnedEscort.BattleKills=1;
    int xpBefore=p.CombatXp, salvageBefore=econ.TotalSalvageUnitsRecovered;
    var escortBefore=p.Escorts.First(e=>e.Id==escortId);
    int escortKillsBefore=escortBefore.Kills, escortBattlesBefore=escortBefore.BattlesSurvived;
    var (res,summary)=CampaignEngine.ResolveEncounter(camp);
    Assert(res=="Victory",$"ResolveEncounter victory: {res}: {summary}");
    Assert(battle.OutcomeAppliedToEconomy,"ResolveEncounter applied outcome to economy");
    Assert(p.CombatXp>xpBefore,"ResolveEncounter awarded Captain XP");
    Assert(econ.TotalSalvageUnitsRecovered>salvageBefore,"ResolveEncounter awarded salvage");
    Assert(p.BountiesCompleted==1,"BountiesCompleted == 1");
    Assert(p.ActiveBounty==null,"ActiveBounty cleared");
    Assert(p.EnemiesDestroyed>0,"EnemiesDestroyed > 0");
    Assert(p.BattlesWon>=1,"BattlesWon >= 1");
    var escortAfter=p.Escorts.First(e=>e.Id==escortId);
    Assert(escortAfter.Kills>escortKillsBefore,"ResolveEncounter synced escort Kills");
    Assert(escortAfter.BattlesSurvived>escortBattlesBefore,"ResolveEncounter synced escort BattlesSurvived");
    Assert(p.GetStanding(bountyFaction)>standingBefore,"faction standing increased");
    // Idempotency: a second direct application must be a no-op returning 0.
    int xpAfter=p.CombatXp, battlesAfter=p.BattlesWon, enemiesAfter=p.EnemiesDestroyed;
    Assert(CombatEngine.ApplyOutcomeToEconomy(battle,econ)==0,"second ApplyOutcomeToEconomy returns 0");
    Assert(p.CombatXp==xpAfter && p.BattlesWon==battlesAfter && p.EnemiesDestroyed==enemiesAfter,"second ApplyOutcomeToEconomy does not double-apply");
    EconomyChecks.Reconcile(econ);
    // 6. Dock, repair/restore, remove a hull mod, then save & reload.
    var home=econ.Stations.First(s=>s.SystemId==p.CurrentSystemId);
    Assert(PlayerActions.Dock(econ,home.Id).Ok,"re-dock after combat");
    var repair=PlayerActions.RepairAndRestoreFleet(econ); Assert(repair.Ok,repair.Message);
    Assert(p.CombatReadiness==1.0,"readiness restored");
    Assert(PlayerActions.RemoveHullMod(econ,"missile_racks").Ok,"remove missile_racks");
    Assert(!p.InstalledHullMods.Contains("missile_racks") && p.InstalledHullMods.Contains("targeting_core"),"missile_racks removed, targeting_core kept");
    EconomyChecks.Reconcile(econ);
    string path=TempFile();
    try{
        WorldSave.Save(camp.World,path);
        var reloaded=WorldSave.Load(path); var rp=reloaded.Economy.Player!;
        Assert(rp.BountiesCompleted==1 && rp.BattlesWon==p.BattlesWon && rp.EnemiesDestroyed==p.EnemiesDestroyed,"reloaded combat counters match");
        Assert(rp.ActiveBounty==null && rp.FleetFormation=="Line","reloaded bounty/formation match");
        Assert(rp.BookmarkedSystems.SetEquals(p.BookmarkedSystems),"reloaded bookmarks match");
        Assert(rp.InstalledHullMods.Count==1 && rp.InstalledHullMods.Contains("targeting_core"),"reloaded hull mods match");
        Assert(rp.FittedWeapons[0]=="tachyon_lance","reloaded flagship weapon matches");
        Assert(rp.Escorts.Count==p.Escorts.Count && rp.Escorts.First(e=>e.Id==escortId).DefaultOrder=="Flank" && rp.Escorts.First(e=>e.Id==escortId).FittedWeapons[0]=="siege_torpedo","reloaded escort matches");
        Assert(reloaded.Economy.GetFirm(rp.FirmId).Credits==PlayerActions.GetPlayerFirm(econ).Credits,"reloaded credits match");
        EconomyChecks.Reconcile(reloaded.Economy);
    } finally { if(File.Exists(path)) File.Delete(path); }
});
// Phase 91: weapon archetypes, all-six-scenarios determinism, formations, QRF.
Test("Phase 91 WeaponCatalog_AllArchetypesValidAndFireable",()=>{
    var expected=new[]{WeaponArchetype.Autocannon,WeaponArchetype.Railgun,WeaponArchetype.PulseLaser,WeaponArchetype.BeamLance,WeaponArchetype.PlasmaCannon,WeaponArchetype.MissileSalvo,WeaponArchetype.PointDefense,WeaponArchetype.FlakCannon,WeaponArchetype.IonDisruptor};
    Assert(WeaponCatalog.All.Length>0,"WeaponCatalog.All should not be empty");
    foreach(var arch in expected) Assert(WeaponCatalog.All.Any(w=>w.Archetype==arch),"WeaponCatalog.All missing archetype "+arch);
    Assert(WeaponCatalog.All.Select(w=>w.Archetype).Distinct().Count()==expected.Length,"WeaponCatalog.All should cover exactly the 9 archetypes");
    Assert(WeaponCatalog.All.Select(w=>w.Id).Distinct().Count()==WeaponCatalog.All.Length,"Weapon ids should be unique");
    foreach(var w in WeaponCatalog.All){
        Assert(!string.IsNullOrWhiteSpace(w.Id),"Weapon Id should be non-empty");
        Assert(!string.IsNullOrWhiteSpace(w.Name),"Weapon Name should be non-empty: "+w.Id);
        Assert(w.Damage>0,"Weapon Damage should be positive: "+w.Id);
        Assert(w.Range>0,"Weapon Range should be positive: "+w.Id);
        Assert(w.CooldownTicks>0,"Weapon CooldownTicks should be positive: "+w.Id);
        Assert(w.BurstCount>0,"Weapon BurstCount should be positive: "+w.Id);
        Assert(w.CreditCost>0,"Weapon CreditCost (BuyPrice) should be positive: "+w.Id);
        Assert(w.ProjectileSpeed>0,"Weapon ProjectileSpeed should be positive: "+w.Id);
    }
});
Test("Phase 91 AllSixSkirmishScenarios_DeterministicAndFinite",()=>{
    string[] ids=["convoy_ambush","capital_fleet","destroyer_wolfpack","frigate_duel","bastion_siege","asteroid_ambush"];
    (CombatWorld World,int Fired) RunOnce(string id){
        var w=CombatScenarios.CreateById(id,77,CombatMode.Continuous);
        int fired=0;
        for(int i=0;i<90;i++){ CombatEngine.Step(w); if(w.Projectiles.Count>0||w.Beams.Count>0) fired++; }
        return (w,fired);
    }
    void ValidateFinite(CombatWorld w,string id){
        foreach(var s in w.Ships){
            Assert(!double.IsNaN(s.X)&&!double.IsInfinity(s.X)&&!double.IsNaN(s.Y)&&!double.IsInfinity(s.Y),"Non-finite ship position in "+id+": "+s.Name);
            Assert(s.HullHp>=-0.001&&s.HullHp<=s.Hull.MaxHull+0.001,"HullHp out of range in "+id+": "+s.Name);
            Assert(s.FrontShield>=-0.001&&s.FrontShield<=s.Hull.MaxShield+0.001&&s.RearShield>=-0.001&&s.RearShield<=s.Hull.MaxShield+0.001,"Shield out of range in "+id+": "+s.Name);
            Assert(!double.IsNaN(s.SoftFlux)&&!double.IsInfinity(s.SoftFlux)&&s.SoftFlux>=-0.001&&!double.IsNaN(s.HardFlux)&&!double.IsInfinity(s.HardFlux)&&s.HardFlux>=-0.001,"Flux out of range in "+id+": "+s.Name);
        }
    }
    foreach(var id in ids){
        var (a,firedA)=RunOnce(id); var (b,firedB)=RunOnce(id);
        ValidateFinite(a,id); ValidateFinite(b,id);
        Assert(a.Ships.Count==b.Ships.Count,"Ship count diverged in "+id);
        for(int i=0;i<a.Ships.Count;i++){
            Assert(a.Ships[i].Id==b.Ships[i].Id&&a.Ships[i].X==b.Ships[i].X&&a.Ships[i].Y==b.Ships[i].Y&&a.Ships[i].HullHp==b.Ships[i].HullHp,"Non-deterministic ship state in "+id+" at index "+i);
        }
        Assert(a.Projectiles.Count==b.Projectiles.Count,"Projectile count diverged in "+id);
        Assert(a.ShotsFired==b.ShotsFired,"ShotsFired diverged in "+id);
        Assert(firedA>0||a.ShotsFired>0,"No projectiles/beams fired in "+id);
        Assert(firedA==firedB,"Fired-tick count diverged in "+id);
    }
});
Test("Phase 91 CombatFormations_ApplyDistinctOffsets",()=>{
    CombatWorld Build(FleetFormation formation){
        var w=new CombatWorld{ ScenarioName="formation-test", Mode=CombatMode.Continuous, Seed=1, RngState=1, Team0Formation=formation };
        var flag=CombatEngine.SpawnShip(w,"Flagship",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
        (double,double)[] starts=[(400.0,300.0),(-400.0,300.0),(400.0,-300.0)];
        for(int i=0;i<3;i++){
            var e=CombatEngine.SpawnShip(w,"Escort-"+i,0,"interceptor",starts[i].Item1,starts[i].Item2,0,FleetOrder.Escort,escortTargetId:flag.Id);
            e.FormationSlotIndex=i;
        }
        return w;
    }
    var finals=new Dictionary<FleetFormation,(double,double)[]>();
    foreach(var formation in new[]{FleetFormation.Wedge,FleetFormation.Line,FleetFormation.Screen}){
        var w=Build(formation);
        var escorts=w.Ships.Where(s=>s.Name.StartsWith("Escort-")).ToArray();
        var initialDist=escorts.Select(e=>{var (ox,oy)=CombatEngine.ComputeFormationOffset(formation,e.FormationSlotIndex,0.0); return Math.Sqrt((e.X-ox)*(e.X-ox)+(e.Y-oy)*(e.Y-oy));}).ToArray();
        for(int i=0;i<60;i++) CombatEngine.Step(w);
        foreach(var e in escorts){
            Assert(!double.IsNaN(e.X)&&!double.IsInfinity(e.X)&&!double.IsNaN(e.Y)&&!double.IsInfinity(e.Y),"Non-finite escort position in "+formation);
            var (ox,oy)=CombatEngine.ComputeFormationOffset(formation,e.FormationSlotIndex,0.0);
            double finalDist=Math.Sqrt((e.X-ox)*(e.X-ox)+(e.Y-oy)*(e.Y-oy));
            Assert(finalDist<initialDist[Array.IndexOf(escorts,e)],"Escort should converge toward its "+formation+" slot");
        }
        for(int i=0;i<escorts.Length;i++) for(int j=i+1;j<escorts.Length;j++)
            Assert(Math.Sqrt((escorts[i].X-escorts[j].X)*(escorts[i].X-escorts[j].X)+(escorts[i].Y-escorts[j].Y)*(escorts[i].Y-escorts[j].Y))>1.0,"Escorts should occupy distinct positions in "+formation);
        finals[formation]=escorts.Select(e=>(e.X,e.Y)).ToArray();
    }
    foreach(var formation in new[]{FleetFormation.Wedge,FleetFormation.Line,FleetFormation.Screen})
        for(int slot=0;slot<3;slot++){
            var offsets=new[]{FleetFormation.Wedge,FleetFormation.Line,FleetFormation.Screen}.Select(f=>CombatEngine.ComputeFormationOffset(f,slot,0.0)).ToArray();
            Assert(offsets[0]!=offsets[1]&&offsets[1]!=offsets[2]&&offsets[0]!=offsets[2],"Formation offsets should be distinct for slot "+slot);
        }
    Assert(finals[FleetFormation.Wedge].Zip(finals[FleetFormation.Line]).Any(p=>Math.Abs(p.First.Item1-p.Second.Item1)>1.0||Math.Abs(p.First.Item2-p.Second.Item2)>1.0),"Wedge and Line final geometries should differ");
});
Test("Phase 91 CombatQrf_ReinforcementsSpawnOnCooldownAndTrigger",()=>{
    var w=new CombatWorld{ ScenarioName="qrf-phase91", Mode=CombatMode.Continuous, Seed=1, RngState=1 };
    CombatEngine.SpawnShip(w,"Flagship",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    CombatEngine.SpawnShip(w,"Raider",1,"patrol_frigate",1200,0,Math.PI,FleetOrder.Attack);
    int before=w.Ships.Count;
    Assert(CombatEngine.TryCallPlayerQrf(w),"First QRF call should succeed");
    Assert(!CombatEngine.TryCallPlayerQrf(w),"Second QRF call on same tick should be rejected");
    Assert(w.Reinforcements.Count==1,"QRF spam should not schedule extra waves");
    var wave=w.Reinforcements[0];
    Assert(wave.Team==0&&wave.HullId=="interceptor"&&wave.Count==2&&wave.ArrivalTick==w.Tick+45&&!wave.Deployed,"QRF wave should be 2x team-0 interceptors at Tick+45");
    Assert(w.Ships.Count==before,"Reinforcements should not spawn before arrival tick");
    for(int i=0;i<46;i++) CombatEngine.Step(w);
    Assert(wave.Deployed&&w.ReinforcementsArrived==2,"QRF wave should deploy 2 ships on arrival");
    Assert(w.Ships.Count(s=>s.Team==0&&s.Hull.Id=="interceptor")==2,"Two team-0 interceptor reinforcements should have spawned");
    Assert(!CombatEngine.TryCallPlayerQrf(w),"QRF should remain on cooldown after deployment");
    Assert(w.Reinforcements.Count==1,"No extra wave after cooldown rejection");
});
Test("Phase W7 ArmorRicochet_LightAutocannonRicochetsOffCapitalArmor",()=>{
    (CombatWorld W,CombatShip Ship,double ArmorBefore) Hit(double dmg,DamageType type){
        var w=new CombatWorld{ ScenarioName="w7-ricochet", Mode=CombatMode.Arena, Seed=42, RngState=42 };
        var s=CombatEngine.SpawnShip(w,"Bastion",0,"carrier_bastion",0,0,0,FleetOrder.Hold);
        s.ShieldsUp=false; s.FrontShield=0; s.RearShield=0; s.HardFlux=s.Hull.MaxFlux*0.5; s.Armor=480; s.HullHp=s.Hull.MaxHull; // mid flux keeps StepFlux from re-raising shields
        double armorBefore=s.Armor;
        double r=s.Hull.Radius;
        w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="ballistic", X=r+5, Y=0, Vx=-200, Vy=0, Damage=dmg, DamageType=type, Radius=3, RemainingTicks=30, Archetype=WeaponArchetype.Autocannon });
        CombatEngine.Step(w);
        return (w,s,armorBefore);
    }
    var light=Hit(7,DamageType.Kinetic);
    Assert(light.W.Impacts.Any(i=>i.Kind=="armor_ricochet"),"light Kinetic hit ricochets off 480 armor");
    Assert(light.ArmorBefore-light.Ship.Armor < 0.35*7,$"ricochet armor loss <35% of raw damage, got {light.ArmorBefore-light.Ship.Armor}");
    var heavy=Hit(85,DamageType.HighExplosive);
    Assert(heavy.W.Impacts.Any(i=>i.Kind=="armor"),"heavy HighExplosive hit punches through as armor");
    Assert(!heavy.W.Impacts.Any(i=>i.Kind=="armor_ricochet"),"heavy HighExplosive hit is not a ricochet");
});
Test("Phase W7 CombatPacing_AllSixScenariosActiveAndFinite300Ticks",()=>{
    string[] ids=["convoy_ambush","capital_fleet","destroyer_wolfpack","frigate_duel","bastion_siege","asteroid_ambush"];
    foreach(var id in ids){
        var w=CombatScenarios.CreateById(id,42,CombatMode.Continuous);
        for(int i=0;i<300;i++) CombatEngine.Step(w);
        foreach(var s in w.Ships) Assert(!double.IsNaN(s.X)&&!double.IsInfinity(s.X)&&!double.IsNaN(s.Y)&&!double.IsInfinity(s.Y),"finite position in "+id+": "+s.Name);
        Assert(w.ShotsFired>=20,$"{id} ShotsFired>=20, got {w.ShotsFired}");
        Assert(w.Ships.Sum(s=>s.BattleDamageDealt)>0,$"{id} positive total BattleDamageDealt");
    }
});
Test("Slice 10 stern hits deplete AftArmor and penetrate to HullHp while ForeArmor intact",()=>{
    var w=new CombatWorld{ ScenarioName="s10-stern", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var s=CombatEngine.SpawnShip(w,"Target",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    s.ShieldsUp=false; s.FrontShield=0; s.RearShield=0; s.HardFlux=s.Hull.MaxFlux*0.5;
    s.ForeArmor=100; s.PortArmor=100; s.StarboardArmor=100; s.AftArmor=10; s.Armor=310; s.HullHp=200;
    Assert(CombatEngine.GetArmorQuadrant(s,Math.PI)==3 && CombatEngine.GetArmorQuadrant(s,0)==0,"quadrant mapping fore/aft");
    double r=s.Hull.Radius;
    w.Projectiles.Add(new Projectile{ Id=1, Team=1, SourceShipId=99, Kind="ballistic", X=-(r+5), Y=0, Vx=200, Vy=0, Damage=100, DamageType=DamageType.HighExplosive, Radius=3, RemainingTicks=30, Archetype=WeaponArchetype.Autocannon });
    CombatEngine.Step(w);
    Assert(s.AftArmor==0,$"AftArmor depleted, got {s.AftArmor}");
    Assert(s.ForeArmor==100 && s.PortArmor==100 && s.StarboardArmor==100,"other quadrants intact");
    Assert(s.HullHp<200,$"overflow penetrated to hull, HullHp={s.HullHp}");
    Assert(Math.Abs(s.Armor-(s.ForeArmor+s.PortArmor+s.StarboardArmor+s.AftArmor))<1e-9,"Armor synced to quadrant sum");
});
Test("Slice 10 broadside port hits deplete PortArmor while StarboardArmor intact",()=>{
    var w=new CombatWorld{ ScenarioName="s10-port", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var s=CombatEngine.SpawnShip(w,"Target",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    s.ShieldsUp=false; s.FrontShield=0; s.RearShield=0; s.HardFlux=s.Hull.MaxFlux*0.5;
    s.ForeArmor=100; s.PortArmor=10; s.StarboardArmor=100; s.AftArmor=100; s.Armor=310; s.HullHp=200;
    Assert(CombatEngine.GetArmorQuadrant(s,-Math.PI/2)==2 && CombatEngine.GetArmorQuadrant(s,Math.PI/2)==1,"quadrant mapping port/starboard");
    double r=s.Hull.Radius;
    w.Projectiles.Add(new Projectile{ Id=1, Team=1, SourceShipId=99, Kind="ballistic", X=0, Y=-(r+5), Vx=0, Vy=200, Damage=100, DamageType=DamageType.HighExplosive, Radius=3, RemainingTicks=30, Archetype=WeaponArchetype.Autocannon });
    CombatEngine.Step(w);
    Assert(s.PortArmor==0,$"PortArmor depleted, got {s.PortArmor}");
    Assert(s.StarboardArmor==100 && s.ForeArmor==100 && s.AftArmor==100,"other quadrants intact");
    Assert(s.HullHp<200,$"overflow penetrated to hull, HullHp={s.HullHp}");
});
Test("Slice 11 cruiser with depleted PortArmor presents starboard broadside",()=>{
    var w=new CombatWorld{ScenarioName="s11-broadside",Mode=CombatMode.Arena,Seed=1,RngState=1};
    var cruiser=CombatEngine.SpawnShip(w,"Cruiser",0,"cruiser_heavy",0,0,0,FleetOrder.Attack);
    var enemy=CombatEngine.SpawnShip(w,"Enemy",1,"patrol_frigate",470,0,0,FleetOrder.Hold);
    foreach(var t in cruiser.Turrets) t.Cooldown=10000;
    foreach(var t in enemy.Turrets) t.Cooldown=10000;
    cruiser.PortArmor=0; // stripped port broadside
    cruiser.StarboardArmor=cruiser.StarboardArmorMax; // intact starboard
    CombatEngine.SyncArmorTotal(cruiser);
    for(int i=0;i<150;i++){ CombatEngine.Step(w); enemy.X=470; enemy.Y=0; enemy.Angle=0; enemy.Vx=0; enemy.Vy=0; }
    Assert(cruiser.InStandoffBand,$"cruiser in standoff band (d={Math.Sqrt(enemy.X*enemy.X+enemy.Y*enemy.Y):F1})");
    Assert(CombatEngine.ChooseBroadsideSide(cruiser)==1,$"starboard chosen, got {cruiser.BroadsideSide}");
    double rel=Math.Atan2(Math.Sin(Math.Atan2(enemy.Y-cruiser.Y,enemy.X-cruiser.X)-cruiser.Angle),Math.Cos(Math.Atan2(enemy.Y-cruiser.Y,enemy.X-cruiser.X)-cruiser.Angle));
    Assert(CombatEngine.GetArmorQuadrant(cruiser,Math.Atan2(enemy.Y-cruiser.Y,enemy.X-cruiser.X))==1,$"enemy in starboard quadrant (rel={rel:F2})");
    Assert(rel>Math.PI/4 && rel<3*Math.PI/4,$"enemy bearing in starboard arc rel={rel:F2}");
});
Test("Slice 11 flanker maneuvers behind cruiser stern over 150 ticks",()=>{
    var w=new CombatWorld{ScenarioName="s11-flanker",Mode=CombatMode.Arena,Seed=1,RngState=1};
    var cruiser=CombatEngine.SpawnShip(w,"Cruiser",1,"cruiser_heavy",0,0,0,FleetOrder.Hold);
    var flanker=CombatEngine.SpawnShip(w,"Flanker",0,"interceptor",600,0,0,FleetOrder.Attack);
    flanker.Doctrine=AiDoctrine.Flanker;
    foreach(var t in cruiser.Turrets) t.Cooldown=10000;
    foreach(var t in flanker.Turrets) t.Cooldown=10000;
    for(int i=0;i<150;i++){ CombatEngine.Step(w); cruiser.X=0; cruiser.Y=0; cruiser.Angle=0; cruiser.Vx=0; cruiser.Vy=0; }
    Assert(flanker.Alive,"flanker survives");
    Assert(CombatEngine.IsInRearFlankArc(flanker,cruiser),"flanker in rear flank arc (pos {flanker.X:F1},{flanker.Y:F1})");
    double d=Math.Sqrt(flanker.X*flanker.X+flanker.Y*flanker.Y);
    Assert(d<420,$"flanker closed to stern arc (d={d:F1})");
});
Test("Slice 10 all six skirmish scenarios deterministic and zero-NaN over 300 ticks with quadrant armor",()=>{
    string[] ids=["convoy_ambush","capital_fleet","destroyer_wolfpack","frigate_duel","bastion_siege","asteroid_ambush"];
    foreach(var id in ids){
        string Hash(){ var w=CombatScenarios.CreateById(id,42,CombatMode.Continuous); for(int i=0;i<300;i++) CombatEngine.Step(w); return CombatEngine.BuildOutcome(w).OutcomeHash; }
        Assert(Hash()==Hash(),$"{id} deterministic over 300 ticks");
        var w2=CombatScenarios.CreateById(id,42,CombatMode.Continuous); for(int i=0;i<300;i++) CombatEngine.Step(w2);
        foreach(var s in w2.Ships) Assert(double.IsFinite(s.ForeArmor)&&double.IsFinite(s.PortArmor)&&double.IsFinite(s.StarboardArmor)&&double.IsFinite(s.AftArmor)&&Math.Abs(s.Armor-(s.ForeArmor+s.PortArmor+s.StarboardArmor+s.AftArmor))<1e-6,$"quadrant armor finite/synced in {id}: {s.Name}");
    }
});
Test("Phase W10 BastionSiege_CarrierProjectsWingsFromBackline",()=>{
    var w=CombatScenarios.BastionSiege(42);
    double backSum=0,screenSum=0; int backN=0,screenN=0;
    for(int i=0;i<240;i++){
        CombatEngine.Step(w,new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:false,Autofire:true));
        foreach(var s in w.Ships.Where(s=>s.Team==1 && s.Alive && !s.Retreated && s.Name is "Corsair Dreadnought" or "Corsair Vanguard")){ backSum+=s.X; backN++; }
        foreach(var s in w.Ships.Where(s=>s.Team==1 && s.Alive && !s.Retreated && (s.Name.StartsWith("Corsair Fang") || s.CarrierParentId!=null))){ screenSum+=s.X; screenN++; }
    }
    Assert(w.Ships.Any(s=>s.CarrierParentId!=null && s.Team==1),"hostile Corsair Dreadnought launches at least 1 interceptor wing");
    Assert(backN>0 && screenN>0,$"backline and screen sampled over 240 ticks (backN={backN} screenN={screenN})");
    Assert(backSum/backN>screenSum/screenN,$"hostile capitals maintain backline average X greater than forward screen: backline={backSum/backN:0.0} screen={screenSum/screenN:0.0}");
    foreach(var s in w.Ships) Assert(double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.Vx)&&double.IsFinite(s.Vy),"BastionSiege ship position/velocity finite: "+s.Name);
    Assert(w.ShotsFired>40,$"combat actively underway: ShotsFired={w.ShotsFired}");
    Assert(w.Ships.Sum(s=>s.BattleDamageDealt)>0,"combat actively underway: total BattleDamageDealt>0");
});
Test("Slice 3 MassScaledAngularInertia_CarrierCruiserSlowerThanInterceptor",()=>{
    // 30 ticks of full-right player turn: heavy hulls ramp AngularVel far
    // slower than the interceptor and stay below their TurnRate cap.
    (CombatShip Ship,double First) Run(string hullId){
        var w=new CombatWorld{ ScenarioName="s3-inertia", Mode=CombatMode.Arena, Seed=1, RngState=1 };
        var s=CombatEngine.SpawnShip(w,"T",0,hullId,0,0,0,FleetOrder.Hold,isPlayer:true);
        var right=new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:true,Fire:false);
        double first=0;
        for(int i=0;i<30;i++){ CombatEngine.Step(w,right); if(i==0) first=s.AngularVel; }
        return (s,first);
    }
    var carrier=Run("carrier_bastion"); var cruiser=Run("cruiser_heavy"); var interceptor=Run("interceptor");
    Assert(carrier.First>0 && carrier.First<carrier.Ship.Hull.TurnRate,$"carrier AngularVel ramps, not snaps ({carrier.First})");
    Assert(interceptor.First>0 && interceptor.First<interceptor.Ship.Hull.TurnRate,$"interceptor AngularVel ramps, not snaps ({interceptor.First})");
    Assert(interceptor.Ship.AngularVel>cruiser.Ship.AngularVel && cruiser.Ship.AngularVel>carrier.Ship.AngularVel,$"mass-scaled turn: interceptor {interceptor.Ship.AngularVel} > cruiser {cruiser.Ship.AngularVel} > carrier {carrier.Ship.AngularVel}");
    Assert(interceptor.Ship.AngularVel>carrier.Ship.AngularVel*3,$"interceptor AngularVel >3x carrier ({interceptor.Ship.AngularVel} vs {carrier.Ship.AngularVel})");
    Assert(double.IsFinite(carrier.Ship.AngularVel)&&double.IsFinite(cruiser.Ship.AngularVel),"AngularVel finite");
});
Test("Slice 3 HeavyHitImpulse_MassScaledFiniteVelocity",()=>{
    CombatShip Hit(string hullId,double dmg,WeaponArchetype arch){
        var w=new CombatWorld{ ScenarioName="s3-impulse", Mode=CombatMode.Arena, Seed=1, RngState=1 };
        var s=CombatEngine.SpawnShip(w,"T",0,hullId,0,0,0,FleetOrder.Hold);
        s.ShieldsUp=false; s.FrontShield=0; s.RearShield=0; s.HardFlux=s.Hull.MaxFlux*0.95; s.SoftFlux=0; s.Vx=0; s.Vy=0; // high flux blocks PhaseCloak activation on the close projectile
        double r=s.Hull.Radius;
        w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="ballistic", X=r+5, Y=0, Vx=-800, Vy=0, Damage=dmg, DamageType=DamageType.Kinetic, Radius=3, RemainingTicks=30, Archetype=arch });
        CombatEngine.Step(w);
        return s;
    }
    var light=Hit("interceptor",40,WeaponArchetype.Railgun); // survives: hull dmg after armor < 55
    var heavy=Hit("carrier_bastion",85,WeaponArchetype.Railgun);
    Assert(double.IsFinite(light.Vx)&&double.IsFinite(light.Vy)&&double.IsFinite(heavy.Vx)&&double.IsFinite(heavy.Vy),"impulse velocities finite, no NaN");
    Assert(light.Vx<-0.5,$"light hull shoved by railgun (Vx={light.Vx})");
    Assert(light.Vx<heavy.Vx*5,$"impulse mass-scaled: interceptor Vx {light.Vx} << carrier Vx {heavy.Vx}");
    Assert(heavy.Vx<=-0.0 && heavy.Vx>-2.0,$"carrier barely moves from single railgun (Vx={heavy.Vx})");
});
Test("Slice 3 AllSixScenarios_WidenedSeparationActiveFinite300Ticks",()=>{
    string[] ids=["convoy_ambush","capital_fleet","destroyer_wolfpack","frigate_duel","bastion_siege","asteroid_ambush"];
    foreach(var id in ids){
        var w=CombatScenarios.CreateById(id,42,CombatMode.Continuous);
        double min0=w.Ships.Where(s=>s.Team==0).Min(s=>s.X), max1=w.Ships.Where(s=>s.Team==1).Max(s=>s.X);
        Assert(max1-min0>=900,$"{id} initial front-line separation >=900 (got {max1-min0})");
        for(int i=0;i<300;i++) CombatEngine.Step(w);
        foreach(var s in w.Ships) Assert(double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.Vx)&&double.IsFinite(s.Vy),"finite state in "+id+": "+s.Name);
        Assert(w.ShotsFired>=20,$"{id} still engages in 300 ticks (ShotsFired={w.ShotsFired})");
        Assert(w.Ships.Sum(s=>s.BattleDamageDealt)>0,$"{id} damage dealt");
    }
});
Test("Slice 5 stern hits damage engines, degrade speed/turn, and log subsystem_disabled",()=>{
    var w1=new CombatWorld{ ScenarioName="s5-engines", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var damaged=CombatEngine.SpawnShip(w1,"T",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    damaged.ShieldsUp=false; damaged.FrontShield=0; damaged.RearShield=0; damaged.Armor=0; damaged.HullHp=damaged.Hull.MaxHull; damaged.EngineHp=5;
    double r0=damaged.Hull.Radius; w1.Projectiles.Add(new Projectile{ Id=w1.NextProjectileId++, Team=1, SourceShipId=99, Kind="ballistic", X=-r0-8, Y=0, Vx=300, Vy=0, Damage=40, DamageType=DamageType.HighExplosive, Radius=3, RemainingTicks=30, Archetype=WeaponArchetype.Autocannon });
    CombatEngine.Step(w1);
    Assert(damaged.EnginesDisabled && damaged.EngineIntegrity==0,$"stern hit disables engines (Hp={damaged.EngineHp})");
    Assert(w1.Events.Any(e=>e.Kind=="subsystem_disabled" && e.Detail.Contains("Engines disabled")),"engines disabled event logged");
    var w2=new CombatWorld{ ScenarioName="s5-engines", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var fresh=CombatEngine.SpawnShip(w2,"T",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    var inp=new PlayerFlightInput(Thrust:true,Brake:false,TurnLeft:false,TurnRight:true,Fire:false);
    for(int i=0;i<30;i++){ CombatEngine.Step(w1,inp); CombatEngine.Step(w2,inp); }
    Assert(damaged.AngularVel<fresh.AngularVel,$"damaged turn slower ({damaged.AngularVel} vs {fresh.AngularVel})");
    Assert(Math.Sqrt(damaged.Vx*damaged.Vx+damaged.Vy*damaged.Vy)<Math.Sqrt(fresh.Vx*fresh.Vx+fresh.Vy*fresh.Vy),"damaged speed lower");
    Assert(double.IsFinite(damaged.Vx)&&double.IsFinite(damaged.AngularVel),"finite after engine loss");
});
Test("Slice 5 turret-arc hits disable a turret, stop it firing, and log subsystem_disabled",()=>{
    var w=new CombatWorld{ ScenarioName="s5-turret", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var s=CombatEngine.SpawnShip(w,"T",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    CombatEngine.SpawnShip(w,"Enemy",1,"interceptor",200,0,Math.PI,FleetOrder.Hold);
    s.ShieldsUp=false; s.FrontShield=0; s.RearShield=0; s.Armor=0; s.HullHp=s.Hull.MaxHull;
    foreach(var t in s.Turrets) t.Hp=1;
    double r0=s.Hull.Radius; w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="ballistic", X=0, Y=r0+5, Vx=0, Vy=-300, Damage=40, DamageType=DamageType.HighExplosive, Radius=3, RemainingTicks=30, Archetype=WeaponArchetype.Autocannon });
    CombatEngine.Step(w);
    Assert(s.Turrets.Any(t=>t.Disabled),"a turret is disabled by side hit");
    Assert(w.Events.Any(e=>e.Kind=="subsystem_disabled" && e.Detail.Contains("offline")),"turret offline event logged");
    foreach(var t in s.Turrets) t.Hp=0;
    foreach(var other in w.Ships) foreach(var t in other.Turrets) t.Hp=0; // isolate: no ship can fire
    int shotsBefore=w.ShotsFired;
    var inp=new PlayerFlightInput(Thrust:false,Brake:false,TurnLeft:false,TurnRight:false,Fire:true);
    for(int i=0;i<60;i++) CombatEngine.Step(w,inp);
    Assert(w.ShotsFired==shotsBefore,$"disabled turrets do not fire (shots {shotsBefore}->{w.ShotsFired})");
});
Test("Slice 5 all six scenarios deterministic, active, zero-NaN over 300 ticks with sub-systems",()=>{
    string[] ids=["convoy_ambush","capital_fleet","destroyer_wolfpack","frigate_duel","bastion_siege","asteroid_ambush"];
    foreach(var id in ids){
        var w1=CombatScenarios.CreateById(id,42,CombatMode.Continuous); var w2=CombatScenarios.CreateById(id,42,CombatMode.Continuous);
        for(int i=0;i<300;i++){ CombatEngine.Step(w1); CombatEngine.Step(w2); }
        Assert(w1.ShotsFired>=20,$"{id} active (ShotsFired={w1.ShotsFired})");
        Assert(w1.ShotsFired==w2.ShotsFired && w1.Ships.Sum(s=>s.BattleDamageDealt)==w2.Ships.Sum(s=>s.BattleDamageDealt),"{id} deterministic");
        foreach(var s in w1.Ships) Assert(double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.Vx)&&double.IsFinite(s.Vy)&&double.IsFinite(s.EngineHp)&&s.Turrets.All(t=>double.IsFinite(t.Hp)),"finite sub-system state in "+id+": "+s.Name);
    }
});
Test("Slice 6 reactor/shield-gen damage degrades flux dissipation and shield recharge, logs subsystem_disabled",()=>{
    var w=new CombatWorld{ ScenarioName="s6-core", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var s=CombatEngine.SpawnShip(w,"T",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    s.ShieldsUp=false; s.FrontShield=0; s.RearShield=0; s.Armor=0; s.HullHp=s.Hull.MaxHull*0.5; s.ReactorHp=5; s.ShieldGenHp=5;
    double r0=s.Hull.Radius; w.Projectiles.Add(new Projectile{ Id=w.NextProjectileId++, Team=1, SourceShipId=99, Kind="ballistic", X=0, Y=r0+5, Vx=0, Vy=-300, Damage=40, DamageType=DamageType.HighExplosive, Radius=3, RemainingTicks=30, Archetype=WeaponArchetype.Autocannon });
    CombatEngine.Step(w);
    Assert(s.ReactorDisabled && s.ShieldGenDisabled,$"core hit disables reactor/shield-gen (R={s.ReactorHp} SG={s.ShieldGenHp})");
    Assert(w.Events.Any(e=>e.Kind=="subsystem_disabled" && e.Detail.Contains("Reactor disabled")),"reactor disabled event");
    Assert(w.Events.Any(e=>e.Kind=="subsystem_disabled" && e.Detail.Contains("Shield generator disabled")),"shield-gen disabled event");
    // Shield recharge blocked while shield-gen disabled (within 90-tick repair window).
    s.ShieldsUp=true; s.FrontShield=0; s.RearShield=0;
    for(int i=0;i<30;i++) CombatEngine.Step(w);
    Assert(s.FrontShield==0 && s.RearShield==0,$"no shield recharge while shield-gen disabled ({s.FrontShield}/{s.RearShield})");
    // Flux dissipation degraded by dead reactor vs fresh ship.
    var w2=new CombatWorld{ ScenarioName="s6-flux", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var dead=CombatEngine.SpawnShip(w2,"D",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    var fresh=CombatEngine.SpawnShip(w2,"F",0,"patrol_frigate",500,0,0,FleetOrder.Hold,isPlayer:true);
    dead.ReactorHp=0; dead.SoftFlux=100; fresh.SoftFlux=100;
    CombatEngine.Step(w2);
    Assert(dead.SoftFlux>fresh.SoftFlux,$"dead reactor dissipates slower ({dead.SoftFlux} vs {fresh.SoftFlux})");
});
Test("Slice 6 emergency damage control restores disabled subsystems after quiet ticks",()=>{
    var w=new CombatWorld{ ScenarioName="s6-edc", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var s=CombatEngine.SpawnShip(w,"T",0,"patrol_frigate",0,0,0,FleetOrder.Hold);
    s.EngineHp=0; s.ReactorHp=0; s.ShieldGenHp=0; foreach(var t in s.Turrets) t.Hp=0;
    s.LastHullHitTick=w.Tick-100;
    for(int i=0;i<500;i++) CombatEngine.Step(w);
    Assert(s.EngineHp>0.25*s.EngineMaxHp,$"engines repaired ({s.EngineHp}/{s.EngineMaxHp})");
    Assert(s.ReactorHp>0.25*s.ReactorMaxHp,$"reactor repaired ({s.ReactorHp}/{s.ReactorMaxHp})");
    Assert(w.Events.Any(e=>e.Kind=="subsystem_repaired" && e.Detail.Contains("Engines restored")),"engines restored event");
    Assert(w.Events.Any(e=>e.Kind=="subsystem_repaired" && e.Detail.Contains("back online")),"turret restored event");
});
Test("Slice 13 SubsystemsDisabledCount/RepairedCount track subsystem_disabled/repaired events",()=>{
    // Stern hit disables engines -> exactly one disabled count.
    var w1=new CombatWorld{ ScenarioName="s13-count", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var damaged=CombatEngine.SpawnShip(w1,"T",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    damaged.ShieldsUp=false; damaged.FrontShield=0; damaged.RearShield=0; damaged.Armor=0; damaged.HullHp=damaged.Hull.MaxHull; damaged.EngineHp=5;
    double r1=damaged.Hull.Radius; w1.Projectiles.Add(new Projectile{ Id=w1.NextProjectileId++, Team=1, SourceShipId=99, Kind="ballistic", X=-r1-8, Y=0, Vx=300, Vy=0, Damage=40, DamageType=DamageType.HighExplosive, Radius=3, RemainingTicks=30, Archetype=WeaponArchetype.Autocannon });
    Assert(w1.SubsystemsDisabledCount==0 && w1.SubsystemsRepairedCount==0,"counters start at zero");
    CombatEngine.Step(w1);
    Assert(damaged.EnginesDisabled,"engines disabled by stern hit");
    Assert(w1.SubsystemsDisabledCount==1,$"one disabled counted (got {w1.SubsystemsDisabledCount})");
    Assert(w1.SubsystemsDisabledCount==w1.Events.Count(e=>e.Kind=="subsystem_disabled"),"disabled count matches event log");
    // Side hit disables a turret -> second disabled count.
    var w2=new CombatWorld{ ScenarioName="s13-count", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var s=CombatEngine.SpawnShip(w2,"T",0,"patrol_frigate",0,0,0,FleetOrder.Hold,isPlayer:true);
    s.ShieldsUp=false; s.FrontShield=0; s.RearShield=0; s.Armor=0; s.HullHp=s.Hull.MaxHull;
    foreach(var t in s.Turrets) t.Hp=1;
    double r2=s.Hull.Radius; w2.Projectiles.Add(new Projectile{ Id=w2.NextProjectileId++, Team=1, SourceShipId=99, Kind="ballistic", X=0, Y=r2+5, Vx=0, Vy=-300, Damage=40, DamageType=DamageType.HighExplosive, Radius=3, RemainingTicks=30, Archetype=WeaponArchetype.Autocannon });
    CombatEngine.Step(w2);
    Assert(s.Turrets.Any(t=>t.Disabled),"a turret disabled by side hit");
    Assert(w2.SubsystemsDisabledCount==1,$"turret disable counted (got {w2.SubsystemsDisabledCount})");
    Assert(w2.SubsystemsDisabledCount==w2.Events.Count(e=>e.Kind=="subsystem_disabled"),"turret disabled count matches event log");
    // Emergency damage control crossing 25% restores subsystems -> repaired count.
    var w3=new CombatWorld{ ScenarioName="s13-count", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var r=CombatEngine.SpawnShip(w3,"T",0,"patrol_frigate",0,0,0,FleetOrder.Hold);
    r.EngineHp=0; r.ReactorHp=0; r.ShieldGenHp=0; foreach(var t in r.Turrets) t.Hp=0;
    r.LastHullHitTick=w3.Tick-100;
    for(int i=0;i<500;i++) CombatEngine.Step(w3);
    Assert(w3.SubsystemsRepairedCount>0,$"repairs counted (got {w3.SubsystemsRepairedCount})");
    Assert(w3.SubsystemsRepairedCount==w3.Events.Count(e=>e.Kind=="subsystem_repaired"),"repaired count matches event log");
    Assert(w3.SubsystemsDisabledCount==0,"no disables fired during pure repair run");
});
Test("Slice 6 AI with all non-PD turrets disabled switches to Retreat",()=>{
    var w=new CombatWorld{ ScenarioName="s6-ai", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var ai=CombatEngine.SpawnShip(w,"AI",1,"patrol_frigate",400,0,Math.PI,FleetOrder.Attack);
    CombatEngine.SpawnShip(w,"Enemy",0,"interceptor",-400,0,0,FleetOrder.Attack);
    foreach(var t in ai.Turrets) if(t.Def.WeaponKind!="pd") t.Hp=0;
    CombatEngine.Step(w);
    Assert(ai.Order==FleetOrder.Retreat,$"all non-PD turrets disabled -> Retreat (got {ai.Order})");
});
Test("Slice 6 all six scenarios deterministic and zero-NaN over 300 ticks with reactor/shield-gen",()=>{
    string[] ids=["convoy_ambush","capital_fleet","destroyer_wolfpack","frigate_duel","bastion_siege","asteroid_ambush"];
    foreach(var id in ids){
        var w1=CombatScenarios.CreateById(id,42,CombatMode.Continuous); var w2=CombatScenarios.CreateById(id,42,CombatMode.Continuous);
        for(int i=0;i<300;i++){ CombatEngine.Step(w1); CombatEngine.Step(w2); }
        Assert(w1.ShotsFired==w2.ShotsFired && w1.Ships.Sum(s=>s.BattleDamageDealt)==w2.Ships.Sum(s=>s.BattleDamageDealt),"deterministic "+id);
        foreach(var s in w1.Ships) Assert(double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.ReactorHp)&&double.IsFinite(s.ShieldGenHp)&&double.IsFinite(s.EngineHp),"finite core state in "+id+": "+s.Name);
    }
});
Test("Slice 14 hostile cruiser rams frigate: mass-scaled damage, frigate far worse, ram_impact logged",()=>{
    var w=new CombatWorld{ ScenarioName="ram-hostile", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var cruiser=CombatEngine.SpawnShip(w,"Cruiser",0,"cruiser_heavy",0,0,0,FleetOrder.Hold);
    var frigate=CombatEngine.SpawnShip(w,"Frigate",1,"patrol_frigate",44,0,Math.PI,FleetOrder.Hold);
    foreach(var s in w.Ships) foreach(var t in s.Turrets) t.Hp=0; // isolate ramming from turret fire
    cruiser.Vx=50; frigate.Vx=-50; // head-on, closing ~85 u/s after Hold drag
    CombatEngine.Step(w);
    double Loss(CombatShip s)=>(s.Hull.MaxShield+s.Hull.MaxArmor+s.Hull.MaxHull)-(s.FrontShield+s.RearShield+s.Armor+s.HullHp);
    double frigateLoss=Loss(frigate), cruiserLoss=Loss(cruiser);
    Assert(frigateLoss>30,$"frigate should take heavy ramming damage, got {frigateLoss}");
    Assert(frigateLoss>cruiserLoss*3,$"frigate loss {frigateLoss} should dwarf cruiser loss {cruiserLoss}");
    Assert(cruiserLoss<20,$"cruiser should take only a glancing scrape, got {cruiserLoss}");
    Assert(w.Events.Any(e=>e.Kind=="ram_impact" && e.Detail.Contains("Cruiser") && e.Detail.Contains("Frigate")),"ram_impact event logged");
    Assert(w.Impacts.Any(i=>i.Kind=="ram_impact"),"ram_impact CombatImpact emitted");
    foreach(var s in w.Ships) Assert(double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.HullHp),"finite state after ram");
});
Test("Slice 14 friendly collision deals zero ramming damage",()=>{
    var w=new CombatWorld{ ScenarioName="ram-friendly", Mode=CombatMode.Arena, Seed=1, RngState=1 };
    var cruiser=CombatEngine.SpawnShip(w,"Cruiser",0,"cruiser_heavy",0,0,0,FleetOrder.Hold);
    var frigate=CombatEngine.SpawnShip(w,"Frigate",0,"patrol_frigate",44,0,Math.PI,FleetOrder.Hold);
    foreach(var s in w.Ships) foreach(var t in s.Turrets) t.Hp=0;
    cruiser.Vx=50; frigate.Vx=-50;
    CombatEngine.Step(w);
    Assert(!w.Events.Any(e=>e.Kind=="ram_impact"),"no ram_impact event for friendly collision");
    Assert(!w.Impacts.Any(i=>i.Kind=="ram_impact"),"no ram_impact impact for friendly collision");
    Assert(cruiser.HullHp==cruiser.Hull.MaxHull && frigate.HullHp==frigate.Hull.MaxHull,"friendly hulls untouched");
    Assert(cruiser.Armor==cruiser.Hull.MaxArmor && frigate.Armor==frigate.Hull.MaxArmor,"friendly armor untouched");
});
Test("Slice 17 pacing/balance audit: all 6 scenarios seed 42, up to 1500 ticks",()=>{
    var builders=new (string Name, Func<CombatWorld> Build, bool Heavy)[]{
        ("ConvoyAmbush",()=>CombatScenarios.ConvoyAmbush(42),false),
        ("CapitalFleetBattle",()=>CombatScenarios.CapitalFleetBattle(42),true),
        ("DestroyerWolfpack",()=>CombatScenarios.DestroyerWolfpack(42),false),
        ("FrigateDuel",()=>CombatScenarios.FrigateDuel(42),false),
        ("BastionSiege",()=>CombatScenarios.BastionSiege(42),true),
        ("AsteroidAmbush",()=>CombatScenarios.AsteroidAmbush(42),false),
    };
    Console.WriteLine("Slice 17 pacing audit (seed 42, max 1500 ticks):");
    Console.WriteLine("  Scenario | ticks | over | firstDmg | firstKill | shots | damage | destroyed | subsDisabled | subsRepaired | alive0/alive1");
    int totalDisabled=0, totalRepaired=0; bool anyQuadrantDamaged=false;
    foreach(var (name,build,heavy) in builders){
        var w=build();
        int firstDamageTick=0, firstKillTick=0, firstDisabledTick=0;
        double prevDamage=0; int prevDead=0, prevDisabled=0;
        for(int i=0;i<1500;i++){
            CombatEngine.Step(w);
            if(firstDamageTick==0 && w.TotalDamageDealt>prevDamage) firstDamageTick=w.Tick;
            int dead=w.Ships.Count(s=>!s.Alive);
            if(firstKillTick==0 && dead>prevDead) firstKillTick=w.Tick;
            if(firstDisabledTick==0 && w.SubsystemsDisabledCount>prevDisabled) firstDisabledTick=w.Tick;
            prevDamage=w.TotalDamageDealt; prevDead=dead; prevDisabled=w.SubsystemsDisabledCount;
            foreach(var s in w.Ships) Assert(double.IsFinite(s.X)&&double.IsFinite(s.Y)&&double.IsFinite(s.Vx)&&double.IsFinite(s.Vy)&&double.IsFinite(s.Angle)&&double.IsFinite(s.HullHp)&&double.IsFinite(s.EngineHp)&&double.IsFinite(s.ReactorHp)&&double.IsFinite(s.ShieldGenHp), $"{name} {s.Name} finite at tick {w.Tick}");
            Assert(w.Projectiles.All(p=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&double.IsFinite(p.Vx)&&double.IsFinite(p.Vy)), $"{name} projectiles finite at tick {w.Tick}");
            Assert(w.Beams.All(b=>double.IsFinite(b.StartX)&&double.IsFinite(b.StartY)&&double.IsFinite(b.EndX)&&double.IsFinite(b.EndY)), $"{name} beams finite at tick {w.Tick}");
            if(CombatEngine.IsBattleOver(w) && w.Reinforcements.All(r=>r.Deployed)) break;
        }
        int destroyed=w.Ships.Count(s=>!s.Alive);
        int alive0=w.Ships.Count(s=>s.Team==0&&s.Alive&&!s.Retreated);
        int alive1=w.Ships.Count(s=>s.Team==1&&s.Alive&&!s.Retreated);
        totalDisabled+=w.SubsystemsDisabledCount; totalRepaired+=w.SubsystemsRepairedCount;
        anyQuadrantDamaged |= w.Ships.Any(s=>s.ForeArmor<s.ForeArmorMax-1e-9||s.PortArmor<s.PortArmorMax-1e-9||s.StarboardArmor<s.StarboardArmorMax-1e-9||s.AftArmor<s.AftArmorMax-1e-9);
        Console.WriteLine($"  {name} | {w.Tick} | {CombatEngine.IsBattleOver(w)} | {firstDamageTick} | {firstKillTick} | {w.ShotsFired} | {w.TotalDamageDealt:0.0} | {destroyed} | {w.SubsystemsDisabledCount} | {w.SubsystemsRepairedCount} | {alive0}/{alive1}");
        Assert(w.TotalDamageDealt>0, $"{name} should deal damage (got {w.TotalDamageDealt})");
        Assert(w.ShotsFired>0, $"{name} should fire shots (got {w.ShotsFired})");
        Assert(firstDamageTick>1, $"{name} first damage should not be tick 1 (got {firstDamageTick})");
        if(heavy){
            Assert(firstKillTick==0||firstKillTick>30, $"{name} no ship destroyed in first 30 ticks (first kill {firstKillTick})");
            Assert(destroyed>=1||w.SubsystemsDisabledCount>=1, $"{name} should show attrition by 1500 ticks (destroyed={destroyed}, disabled={w.SubsystemsDisabledCount})");
        }
        if(w.Mode==CombatMode.Arena) foreach(var s in w.Ships.Where(s=>s.Alive&&!s.Retreated)) Assert(Math.Sqrt(s.X*s.X+s.Y*s.Y)<=w.BoundaryRadius+1e-6, $"{name} {s.Name} inside arena boundary");
    }
    Assert(totalDisabled>0, $"sub-systems should disable across the audit (total {totalDisabled})");
    Assert(anyQuadrantDamaged, "4-quadrant armor should take damage across the audit");
});
Console.WriteLine($"{passed} tests passed");
