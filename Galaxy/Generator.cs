namespace Voidwright;

public static partial class Generator
{
    // Stable SplitMix64 streams. Stellar attributes never consume placement draws.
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
            var attr=new Stream64(((ulong)(id+1)<<32)|(uint)s.Seed);
            var primary=new Star("MMMMMKKGFA"[(int)(attr.Next()*10)].ToString());
            var star=new StarSystem(id,x,y,[primary],(int)(attr.Next()*11),(int)(attr.Next()*101),cluster?.Id);
            stars.Add(star);
            if(!grid.TryGetValue(key,out var list)) grid[key]=list=new();
            list.Add(star);
        }
        return new(Map.CurrentVersion,s,stars.ToArray(),Connect(stars),clusters,voids);
    }

    // Dense Prim with nearest-neighbour shortcuts. Linear storage, quadratic time.
    static Lane[] Connect(List<StarSystem> stars)
    {
        int n=stars.Count, current=0;
        var used=new bool[n];
        var best=Enumerable.Repeat(double.PositiveInfinity,n).ToArray();
        var parent=new int[n];
        var edges=new HashSet<Lane>();
        void Link(int i,int j)=>edges.Add(new(Math.Min(i,j),Math.Max(i,j)));
        for(int k=0;k<n;k++)
        {
            used[current]=true;
            var a=stars[current];
            double min=double.PositiveInfinity, first=min, second=min;
            int next=0, near=-1, other=-1;
            for(int j=0;j<n;j++)
            {
                if(j==current) continue;
                var b=stars[j];
                double d=(a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y);
                if(d<first){ second=first; other=near; first=d; near=j; }
                else if(d<second){ second=d; other=j; }
                if(used[j]) continue;
                if(d<best[j]){best[j]=d;parent[j]=current;}
                if(best[j]<min){ min=best[j]; next=j; }
            }
            if(other>=0) Link(current,other);
            if(k+1<n) Link(parent[next],next);
            current=next;
        }
        return edges.OrderBy(e=>e.A).ThenBy(e=>e.B).ToArray();
    }
}
