namespace Voidwright;

public static partial class Generator
{
    static Lane[] BuildLanes(List<StarSystem> stars, Settings s) => s.Routing switch
    {
        "prim" => ConnectPrim(stars, s),
        "delaunay" => ConnectDelaunay(stars, s, hybrid: false),
        "hybrid" => ConnectDelaunay(stars, s, hybrid: true),
        "free" => ConnectFree(stars, s),
        _ => throw new ArgumentException($"Unsupported routing '{s.Routing}'.")
    };

    static double DistSq(StarSystem a, StarSystem b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return dx * dx + dy * dy;
    }

    static Lane[] FinalizeEdges(Dictionary<(int A, int B), string> edges) =>
        edges.OrderBy(kv => kv.Key.A).ThenBy(kv => kv.Key.B)
             .Select(kv => new Lane(kv.Key.A, kv.Key.B, kv.Value))
             .ToArray();

    static void AddEdge(Dictionary<(int A, int B), string> edges, int i, int j, string kind = "lane")
    {
        if (i == j) return;
        var key = i < j ? (i, j) : (j, i);
        if (!edges.TryGetValue(key, out var existing))
        {
            edges[key] = kind;
            return;
        }
        // Prefer backbone kinds when two rules emit the same pair.
        if (KindRank(kind) > KindRank(existing)) edges[key] = kind;
    }

    static int KindRank(string kind) => kind switch
    {
        "gate" => 4,
        "lane" => 3,
        "local" => 2,
        "jump" => 1,
        _ => 0
    };

    // Dense Prim with nearest-neighbour shortcuts. Exact v1/v2 replay when MaxLaneLength == 0.
    static Lane[] ConnectPrim(List<StarSystem> stars, Settings s)
    {
        int n = stars.Count;
        if (n <= 1) return [];
        double maxD2 = s.MaxLaneLength > 0 ? s.MaxLaneLength * s.MaxLaneLength : double.PositiveInfinity;
        var used = new bool[n];
        var best = Enumerable.Repeat(double.PositiveInfinity, n).ToArray();
        var parent = new int[n];
        var edges = new Dictionary<(int, int), string>();

        int visited = 0, current = 0;
        while (visited < n)
        {
            used[current] = true;
            visited++;
            var a = stars[current];
            double min = double.PositiveInfinity, first = min, second = min;
            int next = -1, near = -1, other = -1;
            for (int j = 0; j < n; j++)
            {
                if (j == current) continue;
                double d = DistSq(a, stars[j]);
                if (d <= maxD2)
                {
                    if (d < first) { second = first; other = near; first = d; near = j; }
                    else if (d < second) { second = d; other = j; }
                }
                if (used[j]) continue;
                if (d <= maxD2 && d < best[j]) { best[j] = d; parent[j] = current; }
                if (best[j] < min) { min = best[j]; next = j; }
            }
            if (other >= 0) AddEdge(edges, current, other, "lane");
            if (visited < n)
            {
                if (next >= 0)
                {
                    AddEdge(edges, parent[next], next, "lane");
                    current = next;
                }
                else
                {
                    if (!s.AllowDisconnected)
                        throw new ArgumentException($"MaxLaneLength {s.MaxLaneLength} cannot connect all {n} systems. Increase MaxLaneLength or allow disconnected networks.");
                    current = Array.IndexOf(used, false);
                }
            }
        }
        return FinalizeEdges(edges);
    }

    // X-sorted sweep-line Bowyer-Watson 2D Delaunay triangulation + MST + selective extra edges.
    static Lane[] ConnectDelaunay(List<StarSystem> stars, Settings s, bool hybrid)
    {
        int n = stars.Count;
        if (n <= 1) return [];
        double maxD2 = s.MaxLaneLength > 0 ? s.MaxLaneLength * s.MaxLaneLength : double.PositiveInfinity;

        var candidates = DelaunayEdges(stars);
        var validCandidates = new List<(int A, int B, double D2)>(candidates.Count);
        foreach (var (a, b) in candidates)
        {
            double d2 = DistSq(stars[a], stars[b]);
            if (d2 <= maxD2) validCandidates.Add((a, b, d2));
        }
        validCandidates.Sort((x, y) =>
        {
            int c = x.D2.CompareTo(y.D2);
            if (c != 0) return c;
            c = x.A.CompareTo(y.A);
            return c != 0 ? c : x.B.CompareTo(y.B);
        });

        var uf = new UnionFind(n);
        var edges = new Dictionary<(int, int), string>();
        var nonMst = new List<(int A, int B, double D2)>();

        foreach (var e in validCandidates)
        {
            if (uf.Union(e.A, e.B))
                AddEdge(edges, e.A, e.B, hybrid ? "gate" : "lane");
            else
                nonMst.Add(e);
        }

        // If degenerate collinearity or tight voids left components that DO have valid edges <= maxD2,
        // connect remaining components using shortest legal cross-component links.
        if (uf.Components > 1)
            BridgeComponents(stars, uf, edges, maxD2, hybrid ? "gate" : "lane");

        if (uf.Components > 1 && !s.AllowDisconnected)
            throw new ArgumentException($"MaxLaneLength {s.MaxLaneLength} cannot connect all {n} systems ({uf.Components} components). Increase MaxLaneLength or allow disconnected networks.");

        // Add selective extra Delaunay edges favouring shorter strategic chords with deterministic tie variation.
        if (s.ExtraLinks > 0 && nonMst.Count > 0)
        {
            var routeRng = Stream(s, 0x524F5554);
            int targetExtra = (int)Math.Round(nonMst.Count * s.ExtraLinks, MidpointRounding.AwayFromZero);
            var scored = new (int A, int B, double Score)[nonMst.Count];
            for (int i = 0; i < nonMst.Count; i++)
            {
                var e = nonMst[i];
                // Blend edge length with mild deterministic jitter so similar chords vary naturally.
                double score = Math.Sqrt(e.D2) * (0.85 + 0.30 * routeRng.Next());
                scored[i] = (e.A, e.B, score);
            }
            Array.Sort(scored, (x, y) =>
            {
                int c = x.Score.CompareTo(y.Score);
                if (c != 0) return c;
                c = x.A.CompareTo(y.A);
                return c != 0 ? c : x.B.CompareTo(y.B);
            });
            for (int i = 0; i < targetExtra && i < scored.Length; i++)
                AddEdge(edges, scored[i].A, scored[i].B, hybrid ? "gate" : "lane");
        }

        if (hybrid)
            ApplyHybridKinds(stars, edges, s, maxD2);

        return FinalizeEdges(edges);
    }

    static void ApplyHybridKinds(List<StarSystem> stars, Dictionary<(int A, int B), string> edges, Settings s, double maxD2)
    {
        // Fast local links inside tagged clusters, plus classify short local hops vs long-range gates.
        if (s.Clusters > 0)
        {
            double localCap = Math.Min(s.ClusterRadius * 0.85, s.MaxLaneLength > 0 ? s.MaxLaneLength : double.PositiveInfinity);
            double localCap2 = localCap * localCap;
            var byCluster = new Dictionary<int, List<StarSystem>>();
            foreach (var st in stars)
                if (st.ClusterId is int cid)
                {
                    if (!byCluster.TryGetValue(cid, out var list)) byCluster[cid] = list = new();
                    list.Add(st);
                }
            foreach (var list in byCluster.Values)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    int b1 = -1, b2 = -1;
                    double d1 = double.PositiveInfinity, d2 = double.PositiveInfinity;
                    for (int j = 0; j < list.Count; j++)
                    {
                        if (i == j) continue;
                        double d = DistSq(list[i], list[j]);
                        if (d > localCap2 || d > maxD2) continue;
                        if (d < d1) { d2 = d1; b2 = b1; d1 = d; b1 = list[j].Id; }
                        else if (d < d2) { d2 = d; b2 = list[j].Id; }
                    }
                    if (b1 >= 0) AddLocal(edges, list[i].Id, b1);
                    if (b2 >= 0) AddLocal(edges, list[i].Id, b2);
                }
            }
            // Demote purely intra-cluster edges to "local" so inter-cluster backbone stays "gate".
            foreach (var key in edges.Keys.ToArray())
            {
                var a = stars[key.A];
                var b = stars[key.B];
                if (a.ClusterId.HasValue && a.ClusterId == b.ClusterId)
                    edges[key] = "local";
            }
        }
        else if (edges.Count > 0)
        {
            // When no explicit clusters exist, mark the shorter half of edges as "local" and longer backbone as "gate".
            var lengths = edges.Keys.Select(k => DistSq(stars[k.A], stars[k.B])).Order().ToArray();
            double median = lengths[lengths.Length / 2];
            foreach (var key in edges.Keys.ToArray())
                edges[key] = DistSq(stars[key.A], stars[key.B]) <= median ? "local" : "gate";
        }
    }

    static void AddLocal(Dictionary<(int A, int B), string> edges, int i, int j)
    {
        var key = i < j ? (i, j) : (j, i);
        edges[key] = "local";
    }

    // Ranged jump / free-navigation network using a spatial hash of cell size = jump range.
    static Lane[] ConnectFree(List<StarSystem> stars, Settings s)
    {
        int n = stars.Count;
        if (n <= 1) return [];
        double range = s.MaxLaneLength > 0
            ? s.MaxLaneLength
            : Math.Max(s.Spacing * 2.5, 2.2 * s.Radius / Math.Sqrt(n));
        double range2 = range * range;
        var grid = new Dictionary<(int, int), List<int>>();
        for (int i = 0; i < n; i++)
        {
            var key = ((int)Math.Floor(stars[i].X / range), (int)Math.Floor(stars[i].Y / range));
            if (!grid.TryGetValue(key, out var list)) grid[key] = list = new();
            list.Add(i);
        }

        const int maxPerSystem = 6;
        var edges = new Dictionary<(int, int), string>();
        var uf = new UnionFind(n);
        var nearby = new List<(int Id, double D2)>();
        for (int i = 0; i < n; i++)
        {
            nearby.Clear();
            var a = stars[i];
            int cx = (int)Math.Floor(a.X / range), cy = (int)Math.Floor(a.Y / range);
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (!grid.TryGetValue((cx + dx, cy + dy), out var cell)) continue;
                foreach (int j in cell)
                {
                    if (j == i) continue;
                    double d2 = DistSq(a, stars[j]);
                    if (d2 <= range2) nearby.Add((j, d2));
                }
            }
            nearby.Sort((x, y) =>
            {
                int c = x.D2.CompareTo(y.D2);
                return c != 0 ? c : x.Id.CompareTo(y.Id);
            });
            int take = Math.Min(maxPerSystem, nearby.Count);
            for (int k = 0; k < take; k++)
            {
                AddEdge(edges, i, nearby[k].Id, "jump");
                uf.Union(i, nearby[k].Id);
            }
        }

        if (uf.Components > 1)
            BridgeComponents(stars, uf, edges, range2, "jump");

        if (uf.Components > 1 && !s.AllowDisconnected)
            throw new ArgumentException($"Jump range {range:F1} cannot connect all {n} systems ({uf.Components} components). Increase MaxLaneLength or allow disconnected networks.");

        return FinalizeEdges(edges);
    }

    static void BridgeComponents(List<StarSystem> stars, UnionFind uf, Dictionary<(int A, int B), string> edges, double maxD2, string kind)
    {
        int n = stars.Count;
        // Boruvka-style shortest cross-component bridging within maxD2.
        while (uf.Components > 1)
        {
            var bestEdge = new Dictionary<int, (int A, int B, double D2)>();
            for (int i = 0; i < n; i++)
            {
                int ri = uf.Find(i);
                var a = stars[i];
                for (int j = i + 1; j < n; j++)
                {
                    int rj = uf.Find(j);
                    if (ri == rj) continue;
                    double d2 = DistSq(a, stars[j]);
                    if (d2 > maxD2) continue;
                    if (!bestEdge.TryGetValue(ri, out var curI) || d2 < curI.D2)
                        bestEdge[ri] = (i, j, d2);
                    if (!bestEdge.TryGetValue(rj, out var curJ) || d2 < curJ.D2)
                        bestEdge[rj] = (i, j, d2);
                }
            }
            if (bestEdge.Count == 0) break;
            bool mergedAny = false;
            foreach (var e in bestEdge.Values.OrderBy(x => x.D2).ThenBy(x => x.A).ThenBy(x => x.B))
            {
                if (uf.Union(e.A, e.B))
                {
                    AddEdge(edges, e.A, e.B, kind);
                    mergedAny = true;
                }
            }
            if (!mergedAny) break;
        }
    }

    struct Tri
    {
        public int A, B, C;
        public double Cx, Cy, R2, MaxX;
    }

    static HashSet<(int A, int B)> DelaunayEdges(List<StarSystem> stars)
    {
        int n = stars.Count;
        var result = new HashSet<(int, int)>();
        if (n < 2) return result;
        if (n == 2) { result.Add((0, 1)); return result; }

        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        var px = new double[n + 3];
        var py = new double[n + 3];
        for (int i = 0; i < n; i++)
        {
            double x = stars[i].X, y = stars[i].Y;
            px[i] = x; py[i] = y;
            if (x < minX) minX = x; if (x > maxX) maxX = x;
            if (y < minY) minY = y; if (y > maxY) maxY = y;
        }
        double span = Math.Max(Math.Max(maxX - minX, maxY - minY), 100.0);
        double midX = 0.5 * (minX + maxX), midY = 0.5 * (minY + maxY);
        int s0 = n, s1 = n + 1, s2 = n + 2;
        px[s0] = midX - 20 * span; py[s0] = midY - 10 * span;
        px[s1] = midX + 20 * span; py[s1] = midY - 10 * span;
        px[s2] = midX;             py[s2] = midY + 20 * span;

        var order = Enumerable.Range(0, n).ToArray();
        Array.Sort(order, (i, j) =>
        {
            int c = px[i].CompareTo(px[j]);
            if (c != 0) return c;
            c = py[i].CompareTo(py[j]);
            return c != 0 ? c : i.CompareTo(j);
        });

        var active = new List<Tri>(64);
        if (TryMakeTri(s0, s1, s2, px, py, out var superTri))
            active.Add(superTri);

        void EmitTri(in Tri t)
        {
            if (t.A < n && t.B < n) result.Add(t.A < t.B ? (t.A, t.B) : (t.B, t.A));
            if (t.B < n && t.C < n) result.Add(t.B < t.C ? (t.B, t.C) : (t.C, t.B));
            if (t.C < n && t.A < n) result.Add(t.C < t.A ? (t.C, t.A) : (t.A, t.C));
        }

        var polyEdges = new Dictionary<(int, int), int>(32);
        void ToggleEdge(int u, int v)
        {
            var key = u < v ? (u, v) : (v, u);
            polyEdges[key] = polyEdges.TryGetValue(key, out int c) ? c + 1 : 1;
        }

        foreach (int idx in order)
        {
            double x = px[idx], y = py[idx];
            polyEdges.Clear();
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var t = active[i];
                if (t.MaxX < x - 1e-6)
                {
                    EmitTri(in t);
                    active[i] = active[^1];
                    active.RemoveAt(active.Count - 1);
                    continue;
                }
                double dx = x - t.Cx, dy = y - t.Cy;
                if (dx * dx + dy * dy <= t.R2 + 1e-7 * Math.Max(1.0, t.R2))
                {
                    ToggleEdge(t.A, t.B);
                    ToggleEdge(t.B, t.C);
                    ToggleEdge(t.C, t.A);
                    active[i] = active[^1];
                    active.RemoveAt(active.Count - 1);
                }
            }
            foreach (var kv in polyEdges)
            {
                if (kv.Value != 1) continue;
                if (TryMakeTri(kv.Key.Item1, kv.Key.Item2, idx, px, py, out var nt))
                    active.Add(nt);
            }
        }

        for (int i = 0; i < active.Count; i++)
            EmitTri(active[i]);

        return result;
    }

    static bool TryMakeTri(int a, int b, int c, double[] px, double[] py, out Tri tri)
    {
        double ax = px[a], ay = py[a];
        double bx = px[b] - ax, by = py[b] - ay;
        double cx = px[c] - ax, cy = py[c] - ay;
        double d = 2.0 * (bx * cy - by * cx);
        if (Math.Abs(d) < 1e-9)
        {
            tri = default;
            return false;
        }
        double b2 = bx * bx + by * by;
        double c2 = cx * cx + cy * cy;
        double ux = (cy * b2 - by * c2) / d;
        double uy = (bx * c2 - cx * b2) / d;
        double r2 = ux * ux + uy * uy;
        double centerX = ax + ux;
        tri = new Tri
        {
            A = a, B = b, C = c,
            Cx = centerX,
            Cy = ay + uy,
            R2 = r2,
            MaxX = centerX + Math.Sqrt(r2)
        };
        return true;
    }

    sealed class UnionFind
    {
        readonly int[] parent;
        readonly byte[] rank;
        public int Components { get; private set; }

        public UnionFind(int n)
        {
            parent = new int[n];
            rank = new byte[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            Components = n;
        }

        public int Find(int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }
            return x;
        }

        public bool Union(int a, int b)
        {
            int ra = Find(a), rb = Find(b);
            if (ra == rb) return false;
            if (rank[ra] < rank[rb]) (ra, rb) = (rb, ra);
            parent[rb] = ra;
            if (rank[ra] == rank[rb]) rank[ra]++;
            Components--;
            return true;
        }
    }
}
