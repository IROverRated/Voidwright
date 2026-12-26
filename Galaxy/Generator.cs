namespace Voidwright;

public record Settings(int Seed=42,int Systems=500,string Shape="spiral",double Spacing=12,int Arms=4);
public record Star(int Id,double X,double Y,string Type,int Planets,int Ore);
public record Lane(int A,int B);
public record Map(int Version, Settings Settings, Star[] Stars, Lane[] Lanes);

public static class Generator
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
        if(s.Systems is <1 or >10000 || s.Arms is <1 or >12 ||
           s.Shape is not ("spiral" or "ellipse") || !(s.Spacing is >=1 and <=500))
            throw new ArgumentException("Use 1..10000 systems, 1..12 arms, spiral or ellipse, spacing 1..500.");
        var rng = new Stream64((uint)s.Seed);
        var stars = new List<Star>();
        var grid = new Dictionary<(int,int),List<Star>>();
        bool Clear(int cx,int cy,double x,double y)
        {
            for(int i=cx-1;i<=cx+1;i++)
            for(int j=cy-1;j<=cy+1;j++)
                if(grid.TryGetValue((i,j),out var cell))
                    foreach(var t in cell)
                        if((x-t.X)*(x-t.X)+(y-t.Y)*(y-t.Y)<s.Spacing*s.Spacing) return false;
            return true;
        }
        for(int tries=0;stars.Count<s.Systems;tries++)
        {
            if(tries>=s.Systems*150) throw new ArgumentException($"Placed {stars.Count}/{s.Systems}. Reduce spacing or system count.");
            double r=Math.Sqrt(rng.Next()), a=rng.Next()*Math.Tau;
            bool spiral=s.Shape=="spiral";
            if(spiral && rng.Next()>.14)
                a=Math.Floor(a*s.Arms/Math.Tau)*Math.Tau/s.Arms+4.6*r+(rng.Next()+rng.Next()-1)*.65;
            double x=Math.Round(1000*r*Math.Cos(a),6), y=Math.Round((spiral?1000:680)*r*Math.Sin(a),6);
            var key=((int)Math.Floor(x/s.Spacing),(int)Math.Floor(y/s.Spacing));
            if(!Clear(key.Item1,key.Item2,x,y)) continue;
            int id=stars.Count;
            var attr=new Stream64(((ulong)(id+1)<<32)|(uint)s.Seed);
            var star=new Star(id,x,y,"MMMMMKKGFA"[ (int)(attr.Next()*10) ].ToString(),(int)(attr.Next()*11),(int)(attr.Next()*101));
            stars.Add(star);
            if(!grid.TryGetValue(key,out var list)) grid[key]=list=new();
            list.Add(star);
        }
        return new(1,s,stars.ToArray(),Connect(stars));
    }

    // Dense Prim with nearest-neighbour shortcuts. Linear storage, quadratic time.
    static Lane[] Connect(List<Star> stars)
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
