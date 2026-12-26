namespace Voidwright;

public static class Checks
{
    private static double Square(double n) => n*n;
    private static double DistanceSquared(StarSystem system, Region area) =>
        Square(system.X-area.X)+Square(system.Y-area.Y);

    // Positions are rounded to six decimal places at generation.
    private const double Tolerance = .000001;
    private static void CheckRegions(Region[] regions, int count, double radius, double extent)
    {
        if (regions == null || regions.Length != count)
            throw new InvalidDataException("Region count does not match settings.");
        for (int i=0; i<count; i++)
        {
            var r=regions[i];
            if (r == null || r.Id!=i || r.Radius!=radius ||
                !(Square(r.X)+Square(r.Y)<=Square(extent+Tolerance)))
                throw new InvalidDataException($"Invalid region {i}.");
        }
    }

    public static void Validate(Map map)
    {
        if (map?.Settings == null || map.Version!=Map.CurrentVersion ||
            map.Systems == null || map.Lanes == null || map.Systems.Length!=map.Settings.Systems)
            throw new InvalidDataException("Invalid map header.");
        var s=map.Settings;
        try { s.Validate(); }
        catch (ArgumentException e) { throw new InvalidDataException(e.Message,e); }
        CheckRegions(map.Clusters,s.Clusters,s.ClusterRadius,s.Radius);
        CheckRegions(map.Voids,s.Voids,s.VoidRadius,s.Radius);

        int n=s.Systems;
        for(int i=0;i<n;i++)
        {
            var a=map.Systems[i];
            if (a==null || a.Id!=i || !(Square(a.X)+Square(a.Y)<=Square(s.Radius+Tolerance))
                || a.Ore is <0 or >100 || a.Planets is <0 or >10
                || a.Stars==null || a.Stars.Length==0 || a.Stars.Any(star=>string.IsNullOrWhiteSpace(star?.Type)))
                throw new InvalidDataException($"Invalid system {i}.");
            if (a.ClusterId is int id && (id<0 || id>=s.Clusters ||
                DistanceSquared(a,map.Clusters[id])>Square(s.ClusterRadius+Tolerance)))
                throw new InvalidDataException($"Invalid cluster membership for system {i}.");
            foreach (var hole in map.Voids)
                if (DistanceSquared(a,hole)<Square(s.VoidRadius))
                    throw new InvalidDataException($"System {i} inside void {hole.Id}.");
            // Independent pairwise oracle for the generator's spatial hash.
            for(int j=0;j<i;j++)
            {
                var b=map.Systems[j];
                if(Square(a.X-b.X)+Square(a.Y-b.Y)<Square(s.Spacing))
                    throw new InvalidDataException($"Spacing violation {i}/{j}.");
            }
        }
        var graph=Enumerable.Range(0,n).Select(_=>new List<int>()).ToArray();
        Lane? previous=null;
        foreach(var e in map.Lanes)
        {
            if(e==null || e.A<0 || e.B>=n || e.A>=e.B ||
               (previous!=null && (e.A<previous.A || (e.A==previous.A && e.B<=previous.B))))
                throw new InvalidDataException("Invalid, duplicate or unordered lane.");
            graph[e.A].Add(e.B);
            graph[e.B].Add(e.A);
            previous=e;
        }
        var seen=new HashSet<int>{0};
        var queue=new Queue<int>();
        queue.Enqueue(0);
        while(queue.TryDequeue(out int i))
            foreach(int j in graph[i]) if(seen.Add(j)) queue.Enqueue(j);
        if(seen.Count!=n) throw new InvalidDataException("Disconnected network.");
    }
}
