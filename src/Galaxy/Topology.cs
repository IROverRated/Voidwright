namespace Voidwright;

public sealed record HubEntry(int SystemId, string Name, double Centrality, int Degree);

public sealed record TopologySummary(
    int Systems,
    int Lanes,
    bool IsConnected,
    int Components,
    int LargestComponentSize,
    int IsolatedSystems,
    int DeadEnds,
    int Bridges,
    int Chokepoints,
    int ViableStartSystems,
    double MinLaneLength,
    double MeanLaneLength,
    double MaxLaneLength,
    double TotalLaneLength,
    double MeanDegree,
    int MaxDegree,
    HubEntry[] TopHubs);

public sealed record TopologyReport(
    TopologySummary Summary,
    int[] BridgeLaneIndices,
    int[] ChokepointSystemIds,
    int[] DeadEndSystemIds,
    int[] ComponentBySystem,
    double[] Centrality);

public static class Topology
{
    public static TopologyReport Analyze(Map map)
    {
        int n = map.Systems.Length;
        int m = map.Lanes.Length;
        var adj = new List<(int To, int LaneIdx)>[n];
        for (int i = 0; i < n; i++) adj[i] = new List<(int, int)>();

        double minLen = m > 0 ? double.PositiveInfinity : 0;
        double maxLen = 0, totalLen = 0;
        for (int idx = 0; idx < m; idx++)
        {
            var e = map.Lanes[idx];
            adj[e.A].Add((e.B, idx));
            adj[e.B].Add((e.A, idx));
            var sa = map.Systems[e.A];
            var sb = map.Systems[e.B];
            double len = Math.Sqrt((sa.X - sb.X) * (sa.X - sb.X) + (sa.Y - sb.Y) * (sa.Y - sb.Y));
            if (len < minLen) minLen = len;
            if (len > maxLen) maxLen = len;
            totalLen += len;
        }
        double meanLen = m > 0 ? totalLen / m : 0;

        // Connected components
        var compBySys = new int[n];
        Array.Fill(compBySys, -1);
        int components = 0, largestCompId = 0, largestCompSize = 0;
        var q = new Queue<int>();
        for (int i = 0; i < n; i++)
        {
            if (compBySys[i] >= 0) continue;
            int cid = components++;
            int size = 0;
            compBySys[i] = cid;
            q.Enqueue(i);
            while (q.TryDequeue(out int u))
            {
                size++;
                foreach (var (v, _) in adj[u])
                {
                    if (compBySys[v] >= 0) continue;
                    compBySys[v] = cid;
                    q.Enqueue(v);
                }
            }
            if (size > largestCompSize)
            {
                largestCompSize = size;
                largestCompId = cid;
            }
        }

        // Degrees, isolated, dead ends, viable starts
        int isolated = 0, maxDeg = 0, viableStarts = 0;
        long degreeSum = 0;
        var deadEnds = new List<int>();
        for (int i = 0; i < n; i++)
        {
            int deg = adj[i].Count;
            degreeSum += deg;
            if (deg > maxDeg) maxDeg = deg;
            if (deg == 0) isolated++;
            else if (deg == 1) deadEnds.Add(i);
            if (compBySys[i] == largestCompId && (deg >= 1 || n == 1))
                viableStarts++;
        }

        // Iterative Tarjan DFS for exact bridges and articulation points (chokepoints)
        var disc = new int[n];
        var low = new int[n];
        var parent = new int[n];
        var parentEdge = new int[n];
        var nextEdge = new int[n];
        var children = new int[n];
        var isArticulation = new bool[n];
        var bridgeIndices = new List<int>();
        Array.Fill(disc, -1);
        Array.Fill(parent, -1);
        Array.Fill(parentEdge, -1);

        int timer = 0;
        var stack = new Stack<int>();
        for (int root = 0; root < n; root++)
        {
            if (disc[root] >= 0) continue;
            disc[root] = low[root] = timer++;
            stack.Push(root);
            while (stack.Count > 0)
            {
                int u = stack.Peek();
                if (nextEdge[u] < adj[u].Count)
                {
                    var (v, laneIdx) = adj[u][nextEdge[u]++];
                    if (laneIdx == parentEdge[u]) continue;
                    if (disc[v] < 0)
                    {
                        parent[v] = u;
                        parentEdge[v] = laneIdx;
                        children[u]++;
                        disc[v] = low[v] = timer++;
                        stack.Push(v);
                    }
                    else
                    {
                        if (disc[v] < low[u]) low[u] = disc[v];
                    }
                }
                else
                {
                    stack.Pop();
                    int p = parent[u];
                    if (p >= 0)
                    {
                        if (low[u] < low[p]) low[p] = low[u];
                        if (low[u] > disc[p]) bridgeIndices.Add(parentEdge[u]);
                        if (parent[p] >= 0 && low[u] >= disc[p]) isArticulation[p] = true;
                    }
                    else if (children[u] > 1)
                    {
                        isArticulation[u] = true;
                    }
                }
            }
        }
        bridgeIndices.Sort();
        var chokepoints = new List<int>();
        for (int i = 0; i < n; i++)
            if (isArticulation[i]) chokepoints.Add(i);

        // Brandes betweenness centrality (exact for N <= 600, deterministic evenly-spaced 128 sources above)
        var centrality = ComputeCentrality(n, adj);

        var topHubs = Enumerable.Range(0, n)
            .OrderByDescending(i => centrality[i])
            .ThenByDescending(i => adj[i].Count)
            .ThenBy(i => i)
            .Take(Math.Min(5, n))
            .Select(i => new HubEntry(
                i,
                string.IsNullOrEmpty(map.Systems[i].Name) ? $"VW-{i:D5}" : map.Systems[i].Name,
                Math.Round(centrality[i], 4),
                adj[i].Count))
            .ToArray();

        var summary = new TopologySummary(
            Systems: n,
            Lanes: m,
            IsConnected: components <= 1,
            Components: components,
            LargestComponentSize: largestCompSize,
            IsolatedSystems: isolated,
            DeadEnds: deadEnds.Count,
            Bridges: bridgeIndices.Count,
            Chokepoints: chokepoints.Count,
            ViableStartSystems: viableStarts,
            MinLaneLength: Math.Round(minLen, 2),
            MeanLaneLength: Math.Round(meanLen, 2),
            MaxLaneLength: Math.Round(maxLen, 2),
            TotalLaneLength: Math.Round(totalLen, 2),
            MeanDegree: n > 0 ? Math.Round((double)degreeSum / n, 3) : 0,
            MaxDegree: maxDeg,
            TopHubs: topHubs);

        return new TopologyReport(
            summary,
            bridgeIndices.ToArray(),
            chokepoints.ToArray(),
            deadEnds.ToArray(),
            compBySys,
            centrality);
    }

    static double[] ComputeCentrality(int n, List<(int To, int LaneIdx)>[] adj)
    {
        var cb = new double[n];
        if (n <= 2) return cb;

        int sourceCount = n <= 600 ? n : 128;
        var dist = new int[n];
        var sigma = new double[n];
        var delta = new double[n];
        var pred = new List<int>[n];
        for (int i = 0; i < n; i++) pred[i] = new List<int>(4);
        var order = new int[n];
        var queue = new int[n];

        for (int si = 0; si < sourceCount; si++)
        {
            int s = sourceCount == n ? si : (int)((long)si * n / sourceCount);
            Array.Fill(dist, -1);
            Array.Clear(sigma);
            Array.Clear(delta);
            int orderCount = 0, qHead = 0, qTail = 0;
            dist[s] = 0;
            sigma[s] = 1.0;
            queue[qTail++] = s;

            while (qHead < qTail)
            {
                int v = queue[qHead++];
                order[orderCount++] = v;
                int dv = dist[v];
                foreach (var (w, _) in adj[v])
                {
                    if (dist[w] < 0)
                    {
                        dist[w] = dv + 1;
                        pred[w].Clear();
                        queue[qTail++] = w;
                    }
                    if (dist[w] == dv + 1)
                    {
                        sigma[w] += sigma[v];
                        pred[w].Add(v);
                    }
                }
            }

            for (int i = orderCount - 1; i >= 0; i--)
            {
                int w = order[i];
                double coeff = (1.0 + delta[w]) / sigma[w];
                foreach (int v in pred[w])
                    delta[v] += sigma[v] * coeff;
                if (w != s) cb[w] += delta[w];
            }
        }

        double maxVal = 0;
        for (int i = 0; i < n; i++)
            if (cb[i] > maxVal) maxVal = cb[i];
        if (maxVal > 0)
            for (int i = 0; i < n; i++)
                cb[i] /= maxVal;
        return cb;
    }
}
