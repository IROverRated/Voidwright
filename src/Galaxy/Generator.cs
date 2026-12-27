namespace Voidwright;

public static partial class Generator
{
    // Stable SplitMix64 streams. Stellar attributes, bodies, resources and routing
    // never consume placement draws.
    sealed class Stream64(ulong state)
    {
        public double Next()
        {
            var v = state += 0x9E3779B97F4A7C15UL;
            v = (v ^ (v >> 30)) * 0xBF58476D1CE4E5B9UL;
            v = (v ^ (v >> 27)) * 0x94D049BB133111EBUL;
            return ((v ^ (v >> 31)) >> 11) / 9007199254740992d;
        }
    }

    // Two gates per lane (one per endpoint), bearing toward the neighbour,
    // de-collided per system to >= 0.35 rad separation. Deterministic:
    // same lanes + positions always yield the same gates.
    static Gate[] BuildGates(List<StarSystem> stars, Lane[] lanes)
    {
        var perSystem = new Dictionary<int, List<(Lane lane, double angle)>>();
        foreach (var lane in lanes)
        {
            foreach (int end in new[] { lane.A, lane.B })
            {
                var from = stars[end];
                var to = stars[end == lane.A ? lane.B : lane.A];
                double angle = Math.Atan2(to.Y - from.Y, to.X - from.X);
                if (angle < 0) angle += Math.Tau;
                if (!perSystem.TryGetValue(end, out var list)) perSystem[end] = list = [];
                list.Add((lane, angle));
            }
        }
        // Assign ids in (system, angle) order, then link each lane's two ends.
        var pending = new List<(int sysId, Lane lane, double angle)>();
        foreach (var (sysId, list) in perSystem.OrderBy(kv => kv.Key))
        {
            var sorted = list.OrderBy(x => x.angle).ToList();
            if (sorted.Count > 1)
            {
                // Rotate so the largest gap sits at the wrap: then only
                // linear forward pushes are needed, never a negative angle.
                int best = 0; double bestGap = -1;
                for (int i = 0; i < sorted.Count; i++)
                {
                    double gap = (sorted[(i + 1) % sorted.Count].angle - sorted[i].angle + Math.Tau) % Math.Tau;
                    if (gap > bestGap) { bestGap = gap; best = i; }
                }
                sorted = sorted.Skip(best + 1).Select(x => (x.lane, x.angle + Math.Tau)).Concat(sorted.Take(best + 1)).ToList();
                for (int i = 1; i < sorted.Count; i++)
                    if (sorted[i].angle - sorted[i - 1].angle < 0.35)
                        sorted[i] = (sorted[i].lane, sorted[i - 1].angle + 0.35);
            }
            pending.AddRange(sorted.Select(x => (sysId, x.lane, x.angle)));
        }
        var idByEnd = new Dictionary<(int sysId, int other), int>();
        var gates = new List<Gate>();
        for (int i = 0; i < pending.Count; i++)
        {
            var (sysId, lane, angle) = pending[i];
            int other = sysId == lane.A ? lane.B : lane.A;
            idByEnd[(sysId, other)] = i;
            gates.Add(new Gate(i, sysId, lane.A, lane.B, ((angle % Math.Tau) + Math.Tau) % Math.Tau, -1));
        }
        return gates.Select(g => g with { PairedGateId = idByEnd[(g.SystemId == g.LaneA ? g.LaneB : g.LaneA, g.SystemId)] }).ToArray();
    }

    public static Map Create(Settings s)
    {
        s.Validate();
        var voids = Anchors(Stream(s,0x564F4944),s.Radius,s.Voids,s.VoidRadius,[]);
        var clusters = Anchors(Stream(s,0x434C5354),s.Radius,s.Clusters,s.ClusterRadius,voids);
        Region[] knots = s.Shape=="clustered"
            ? Anchors(Stream(s,0x4B4E4F54),s.Radius,8,.21*s.Radius,[]) : [];
        double phase = Stream(s,0x49525247).Next()*Math.Tau;
        int quota = clusters.Length==0 ? 0 : (int)Math.Round(s.Systems*s.ClusterFraction,MidpointRounding.AwayFromZero);
        var overlay = Stream(s,0x4D454D42);
        var rng = new Stream64((uint)s.Seed);
        var field = new ResourceField(s);
        var stars = new List<StarSystem>(s.Systems);
        var grid = new Dictionary<(int,int),List<StarSystem>>();
        bool Clear(int cx,int cy,double x,double y)
        {
            if (DistanceSquared(x,y)>s.Radius*s.Radius) return false;
            foreach (var hole in voids)
                if (DistanceSquared(x-hole.X,y-hole.Y)<=hole.Radius*hole.Radius) return false;
            for(int i=cx-1;i<=cx+1;i++)
            for(int j=cy-1;j<=cy+1;j++)
                if(grid.TryGetValue((i,j),out var cell))
                    foreach(var t in cell)
                        if(DistanceSquared(x-t.X,y-t.Y)<s.Spacing*s.Spacing) return false;
            return true;
        }

        int clusterIndex=0;
        for(int tries=0;stars.Count<s.Systems;tries++)
        {
            int id=stars.Count;
            if (tries>=s.Systems*150)
            {
                string hint = id<quota
                    ? "Increase cluster radius or reduce the clustered fraction or spacing."
                    : "Increase galaxy radius or reduce spacing, void coverage or system count.";
                throw new ArgumentException($"Placed {id}/{s.Systems}. {hint}");
            }

            // Fill the tighter constraints first. Retry each of the first members
            // on its own anchor, then let any cluster with space accept members.
            Region? cluster = id>=quota ? null : clusters[id<clusters.Length ? id : clusterIndex];
            if (cluster!=null) clusterIndex=(clusterIndex+1)%clusters.Length;
            var (u,v) = cluster==null ? BasePoint(s,rng,knots,phase) : InRegion(overlay,cluster,s.Radius);
            double x=Math.Round(u,6), y=Math.Round(v,6);
            if (cluster!=null && DistanceSquared(x-cluster.X,y-cluster.Y)>cluster.Radius*cluster.Radius) continue;
            var key=((int)Math.Floor(x/s.Spacing),(int)Math.Floor(y/s.Spacing));
            if(!Clear(key.Item1,key.Item2,x,y)) continue;

            var systemStars = GenerateStars(id, s.Seed);
            var regional = field.Sample(x, y);
            var (bodies, planetCount, resources) = GenerateSystemContents(id, s.Seed, systemStars, regional, s.ResourceAbundance);
            string name = GenerateName(id, s.Seed);
            var system = new StarSystem(
                Id: id,
                X: x,
                Y: y,
                Stars: systemStars,
                Planets: planetCount,
                Ore: resources.Metals,
                ClusterId: cluster?.Id,
                Name: name,
                Bodies: bodies,
                Resources: resources);
            stars.Add(system);
            if(!grid.TryGetValue(key,out var list)) grid[key]=list=new();
            list.Add(system);
        }
        var lanes = BuildLanes(stars, s);
        return new(Map.CurrentVersion, s, stars.ToArray(), lanes, clusters, voids, BuildGates(stars, lanes));
    }
}
