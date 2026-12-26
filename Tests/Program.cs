using Voidwright;
using System.Text.Json;

int passed=0;
void Test(string name,Action run)
{
    run();
    Console.WriteLine("PASS "+name);
    passed++;
}
void Assert(bool ok){if(!ok) throw new Exception("Failed assertion");}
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
Test("attributes independent of geometry",()=>Assert(a.Systems.Select(x=>(x.Stars[0].Type,x.Ore,x.Planets)).SequenceEqual(
    Generator.Create(s with{Shape="ellipse"}).Systems.Select(x=>(x.Stars[0].Type,x.Ore,x.Planets)))));
Test("reject disconnected map",()=>Reject<InvalidDataException>(()=>Checks.Validate(a with{Lanes=[]})));
Test("reject duplicate lane",()=>Reject<InvalidDataException>(()=>Checks.Validate(a with{Lanes=[..a.Lanes,a.Lanes[0]]})));
Test("reject invalid endpoint",()=>Reject<InvalidDataException>(()=>Checks.Validate(a with{Lanes=[new(0,100)]})));
Test("reject overlapping stars",()=>{
    var stars=a.Systems.ToArray();
    stars[1]=stars[0] with{Id=1};
    Reject<InvalidDataException>(()=>Checks.Validate(a with{Systems=stars}));
});

// v1 migration against Reports/example.json
string examplePath=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","..","..","Reports","example.json"));
Test("v1 migrate Reports/example.json matches seed 42 100-system default",()=>{
    var migrated=Snapshots.Load(examplePath);
    Assert(JsonSerializer.Serialize(migrated)==JsonSerializer.Serialize(a));
});

// Exact v2 save/load round trip
Test("v2 snapshot save and load round trip",()=>{
    var rich=Generator.Create(Presets.Create("rift",77));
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
    ("string version", "{\"Version\":\"2\"}"),
    ("incomplete v2", "{\"Version\":2}"),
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
    new Settings(Systems:100,Voids:1,VoidRadius:2000)
})
    Test("reject "+bad,()=>Reject<ArgumentException>(()=>Generator.Create(bad)));

Console.WriteLine($"{passed} tests passed");
