using System.Text.Json;
using System.Text.Json.Serialization;

namespace Voidwright;

// Load the saved geometry verbatim. Replaying the settings is a separate operation.
public static class Snapshots
{
    private sealed record LegacyStar(int Id,double X,double Y,string Type,int Planets,int Ore);
    private sealed record LegacyMapV1(int Version,Settings Settings,LegacyStar[] Stars,Lane[] Lanes);
    private sealed record LegacySystemV2(int Id,double X,double Y,Star[] Stars,int Planets,int Ore,int? ClusterId=null);
    private sealed record LegacyMapV2(int Version,Settings Settings,LegacySystemV2[] Systems,Lane[] Lanes,Region[] Clusters,Region[] Voids);

    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented=true, UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };

    public static Map Load(string path)
    {
        using var input = File.OpenRead(path);
        if (input.Length > 64*1024*1024) throw new InvalidDataException("Map exceeds 64 MiB.");
        using var doc = JsonDocument.Parse(input);
        var root = doc.RootElement;
        if (root.ValueKind!=JsonValueKind.Object || !root.TryGetProperty("Version",out var version)
            || version.ValueKind!=JsonValueKind.Number || !version.TryGetInt32(out int v))
            throw new InvalidDataException("Expected a Voidwright map with a numeric Version.");
        Map map;
        if (v==1)
        {
            var legacy=root.Deserialize<LegacyMapV1>(Format)!;
            if(legacy.Stars==null || legacy.Stars.Any(a=>a==null) || legacy.Settings==null)
                throw new InvalidDataException("Missing legacy system data.");
            map=new(Map.CurrentVersion,legacy.Settings,
                legacy.Stars.Select(a=>new StarSystem(a.Id,a.X,a.Y,[new Star(a.Type)],a.Planets,a.Ore,null,$"VW-{a.Id:D5}")).ToArray(),
                legacy.Lanes,[],[]);
        }
        else if (v==2)
        {
            var legacy=root.Deserialize<LegacyMapV2>(Format)!;
            if(legacy.Systems==null || legacy.Systems.Any(a=>a==null) || legacy.Settings==null)
                throw new InvalidDataException("Missing v2 system data.");
            map=new(Map.CurrentVersion,legacy.Settings,
                legacy.Systems.Select(a=>new StarSystem(a.Id,a.X,a.Y,a.Stars,a.Planets,a.Ore,a.ClusterId,$"VW-{a.Id:D5}")).ToArray(),
                legacy.Lanes,legacy.Clusters,legacy.Voids);
        }
        else if(v==Map.CurrentVersion) map=root.Deserialize<Map>(Format)!;
        else throw new InvalidDataException($"Unsupported map version {v}.");
        Checks.Validate(map);
        return map;
    }

    public static void Save(Map map,string path)
    {
        Checks.Validate(map);
        string target=Path.GetFullPath(path);
        string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))
                JsonSerializer.Serialize(output,map,Format);
            File.Move(temp,target,true);
        }
        finally { File.Delete(temp); }
    }
}
