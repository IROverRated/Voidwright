namespace Voidwright.Economy;

public sealed record PathResult(int[] Systems, double TotalDistance);

public static class Pathfinding
{
    public static double Distance(Map map, int sysA, int sysB)
    {
        if (sysA == sysB) return 0;
        var a = map.Systems[sysA];
        var b = map.Systems[sysB];
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public static bool IsLaneDisrupted(EconomyWorld world, int sysA, int sysB)
    {
        for (int i = 0; i < world.Disruptions.Count; i++)
        {
            var d = world.Disruptions[i];
            if (d.IsActiveAt(world.Tick) && d.Matches(sysA, sysB)) return true;
        }
        return false;
    }

    public static PathResult? ShortestSafePath(EconomyWorld world, int fromSys, int toSys)
    {
        if (world.PathCache.TryGetValue((fromSys, toSys), out var cached)) return cached;
        var result = ComputeShortestSafePath(world, fromSys, toSys);
        world.PathCache[(fromSys, toSys)] = result;
        return result;
    }

    static PathResult? ComputeShortestSafePath(EconomyWorld world, int fromSys, int toSys)
    {
        if (fromSys == toSys) return new PathResult([fromSys], 0);
        var map = world.Map;
        int n = map.Systems.Length;

        if (world.AdjacencyCache == null || world.AdjacencyTick != world.Tick)
        {
            var built = new List<(int To, double Dist)>[n];
            for (int i = 0; i < n; i++) built[i] = new List<(int, double)>(4);
            foreach (var lane in map.Lanes)
            {
                if (IsLaneDisrupted(world, lane.A, lane.B)) continue;
                double d = Distance(map, lane.A, lane.B);
                built[lane.A].Add((lane.B, d));
                built[lane.B].Add((lane.A, d));
            }
            world.AdjacencyCache = built;
            world.AdjacencyTick = world.Tick;
        }
        var adj = world.AdjacencyCache;

        var dist = new double[n];
        var prev = new int[n];
        var visited = new bool[n];
        Array.Fill(dist, double.PositiveInfinity);
        Array.Fill(prev, -1);
        dist[fromSys] = 0;

        var pq = new PriorityQueue<int, (double Dist, int Node)>();
        pq.Enqueue(fromSys, (0, fromSys));

        while (pq.TryDequeue(out int u, out _))
        {
            if (visited[u]) continue;
            visited[u] = true;
            if (u == toSys) break;
            foreach (var (v, w) in adj[u])
            {
                if (visited[v]) continue;
                double alt = dist[u] + w;
                if (alt < dist[v])
                {
                    dist[v] = alt;
                    prev[v] = u;
                    pq.Enqueue(v, (alt, v));
                }
            }
        }

        if (double.IsPositiveInfinity(dist[toSys])) return null;
        var path = new List<int>();
        for (int cur = toSys; cur >= 0; cur = prev[cur]) path.Add(cur);
        path.Reverse();
        return new PathResult(path.ToArray(), dist[toSys]);
    }
}
