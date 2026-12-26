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
foreach(int n in new[]{1,2,3,50,500})
foreach(string shape in new[]{"spiral","ellipse"})
    Test($"{shape} {n}",()=>Checks.Validate(Generator.Create(new(-1,n,shape))));
foreach(var bad in new[]{new Settings(Systems:0),new(Systems:10001),new(Spacing:double.NaN),new(Arms:13),
    new(Shape:"cube"),new(Systems:100,Spacing:500)})
    Test("reject "+bad,()=>Reject<ArgumentException>(()=>Generator.Create(bad)));
Console.WriteLine($"{passed} tests passed");
