namespace Voidwright;

public static class Checks
{
    public static void Validate(Map map)
    {
        int n=map.Settings.Systems;
        if(map.Version!=Map.CurrentVersion || map.Systems.Length!=n || n is <1 or >10000) throw new InvalidDataException("Invalid header");
        var graph=Enumerable.Range(0,n).Select(_=>new List<int>()).ToArray();
        for(int i=0;i<n;i++)
        {
            var a=map.Systems[i];
            if(a.Id!=i || !(a.X*a.X+a.Y*a.Y<=1000000.01) || a.Ore is <0 or >100 || a.Planets is <0 or >10)
                throw new InvalidDataException($"Invalid system {i}");
            for(int j=0;j<i;j++)
            {
                var b=map.Systems[j];
                if((a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y)<Math.Pow(map.Settings.Spacing,2))
                    throw new InvalidDataException($"Spacing violation {i}/{j}");
            }
        }
        var unique=new HashSet<Lane>();
        foreach(var e in map.Lanes)
        {
            if(e.A<0 || e.B>=n || e.A>=e.B || !unique.Add(e)) throw new InvalidDataException("Invalid lane");
            graph[e.A].Add(e.B);
            graph[e.B].Add(e.A);
        }
        var seen=new HashSet<int>{0};
        var queue=new Queue<int>();
        queue.Enqueue(0);
        while(queue.TryDequeue(out int i))
            foreach(int j in graph[i]) if(seen.Add(j)) queue.Enqueue(j);
        if(seen.Count!=n) throw new InvalidDataException("Disconnected network");
    }
}
