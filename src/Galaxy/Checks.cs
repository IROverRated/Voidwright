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

    private static void CheckDeposits(BodyDeposits d, string label)
    {
        if (d == null || d.Metals is <0 or >100 || d.Hydrogen is <0 or >100 ||
            d.RareMinerals is <0 or >100 || d.Organics is <0 or >100)
            throw new InvalidDataException($"Invalid deposits for {label}.");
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
                || a.Stars==null || a.Stars.Length==0 || a.Stars.Length>3
                || a.Stars.Any(star=>star==null || !Star.Types.Contains(star.Type)
                    || !(star.MassSolar>0) || !(star.RadiusSolar>0) || star.TemperatureK<0
                    || !(star.LuminositySolar>=0) || !(star.AgeGyr>=0) || !(star.Radiation>=0)))
                throw new InvalidDataException($"Invalid system {i}.");
            if (a.Resources != null)
            {
                var res = a.Resources;
                if (res.Metals is <0 or >100 || res.Hydrogen is <0 or >100 ||
                    res.RareMinerals is <0 or >100 || res.Organics is <0 or >100)
                    throw new InvalidDataException($"Invalid resources for system {i}.");
            }
            if (a.Bodies != null)
            {
                double prevAu = 0;
                for (int bIdx = 0; bIdx < a.Bodies.Length; bIdx++)
                {
                    var body = a.Bodies[bIdx];
                    if (body == null || body.Index != bIdx + 1 || !OrbitalBody.Kinds.Contains(body.Kind)
                        || !OrbitalBody.Atmospheres.Contains(body.Atmosphere)
                        || !(body.OrbitAu > prevAu) || !(body.RadiusEarth > 0) || !(body.GravityG >= 0)
                        || body.TemperatureK < 0 || !(body.Water >= 0 && body.Water <= 1)
                        || !(body.Habitability >= 0 && body.Habitability <= 1) || body.Moons is <0 or >12)
                        throw new InvalidDataException($"Invalid orbital body {bIdx} in system {i}.");
                    CheckDeposits(body.Deposits, $"system {i} body {bIdx}");
                    prevAu = body.OrbitAu;
                }
            }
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
        double maxLenSq = s.MaxLaneLength > 0 ? Square(s.MaxLaneLength + Tolerance) : double.PositiveInfinity;
        foreach(var e in map.Lanes)
        {
            if(e==null || e.A<0 || e.B>=n || e.A>=e.B || !Lane.Kinds.Contains(e.Kind) ||
               (previous!=null && (e.A<previous.A || (e.A==previous.A && e.B<=previous.B))))
                throw new InvalidDataException("Invalid, duplicate or unordered lane.");
            var sa = map.Systems[e.A];
            var sb = map.Systems[e.B];
            if (Square(sa.X-sb.X)+Square(sa.Y-sb.Y) > maxLenSq)
                throw new InvalidDataException($"Lane {e.A}-{e.B} exceeds MaxLaneLength.");
            graph[e.A].Add(e.B);
            graph[e.B].Add(e.A);
            previous=e;
        }
        if (map.Gates != null)
        {
            if (map.Gates.Length != 2 * map.Lanes.Length)
                throw new InvalidDataException("Gate count must be two per lane.");
            var byId = new Dictionary<int, Gate>();
            foreach (var g in map.Gates)
            {
                if (g == null || g.Id < 0 || g.Id >= map.Gates.Length || byId.ContainsKey(g.Id)
                    || g.SystemId < 0 || g.SystemId >= n || g.LaneA < 0 || g.LaneB >= n || g.LaneA >= g.LaneB
                    || !(g.AngleRad >= 0 && g.AngleRad < Math.Tau)
                    || !map.Lanes.Any(l => l.A == g.LaneA && l.B == g.LaneB)
                    || (g.SystemId != g.LaneA && g.SystemId != g.LaneB))
                    throw new InvalidDataException($"Invalid gate {g?.Id}.");
                byId[g.Id] = g;
            }
            foreach (var g in map.Gates)
            {
                if (!byId.TryGetValue(g.PairedGateId, out var pair) || pair.PairedGateId != g.Id
                    || pair.SystemId == g.SystemId || pair.LaneA != g.LaneA || pair.LaneB != g.LaneB)
                    throw new InvalidDataException($"Gate {g.Id} pairing is not reciprocal.");
            }
            foreach (var group in map.Gates.GroupBy(g => g.SystemId))
            {
                var angles = group.Select(g => g.AngleRad).OrderBy(a => a).ToArray();
                for (int i = 1; i < angles.Length; i++)
                    if (angles[i] - angles[i - 1] < 0.35 - Tolerance)
                        throw new InvalidDataException($"Gates in system {group.Key} are too close.");
                if (angles.Length > 1 && angles[0] + Math.Tau - angles[^1] < 0.35 - Tolerance)
                    throw new InvalidDataException($"Gates in system {group.Key} wrap too close.");
            }
        }
        if (!s.AllowDisconnected)
        {
            var seen=new HashSet<int>{0};
            var queue=new Queue<int>();
            queue.Enqueue(0);
            while(queue.TryDequeue(out int i))
                foreach(int j in graph[i]) if(seen.Add(j)) queue.Enqueue(j);
            if(seen.Count!=n) throw new InvalidDataException("Disconnected network.");
        }
    }
}
