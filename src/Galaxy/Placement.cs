namespace Voidwright;

public static partial class Generator
{
    // Overlay positions and members have independent streams so a shape change
    // never relocates a cluster or a void. The base seed keeps v1 draw order.
    static Stream64 Stream(Settings s, uint tag) => new(((ulong)tag << 32) | (uint)s.Seed);

    static double DistanceSquared(double x, double y) => x*x + y*y;

    static (double X, double Y) Disc(Stream64 rng, double radius)
    {
        double r = radius * Math.Sqrt(rng.Next()), a = rng.Next() * Math.Tau;
        return (r * Math.Cos(a), r * Math.Sin(a));
    }

    // Choose well-separated anchors from a bounded set of candidates. Crowded
    // regions may overlap, but an explicit cluster centre cannot be in a void.
    static Region[] Anchors(Stream64 rng, double extent, int count, double radius, Region[] exclusions)
    {
        var result = new Region[count];
        for (int id = 0; id < count; id++)
        {
            double best = double.NegativeInfinity;
            for (int attempt = 0; attempt < 64; attempt++)
            {
                var (x,y) = Disc(rng,extent);
                double room = extent - Math.Sqrt(DistanceSquared(x,y));
                foreach (var hole in exclusions)
                    room = Math.Min(room, Math.Sqrt(DistanceSquared(x-hole.X,y-hole.Y)) - hole.Radius);
                if (room <= 0) continue;
                // Stop rewarding edge clearance once the whole region fits.
                double score = Math.Min(room,radius);
                for (int j = 0; j < id; j++)
                    score = Math.Min(score, .5 * Math.Sqrt(DistanceSquared(x-result[j].X,y-result[j].Y)));
                if (score > best)
                {
                    best = score;
                    result[id] = new Region(id,x,y,radius);
                    if (score >= radius) break;
                }
            }
            if (double.IsNegativeInfinity(best))
                throw new ArgumentException("No cluster centre fits. Reduce void count or void radius.");
        }
        return result;
    }

    static (double X, double Y) InRegion(Stream64 rng, Region region, double extent)
    {
        // A circle wider than the entire galaxy can be sampled in the galaxy disc.
        if (region.Radius >= 2*extent) return Disc(rng,extent);
        var (x,y) = Disc(rng,region.Radius);
        return (x+region.X,y+region.Y);
    }

    static (double X, double Y) BasePoint(Settings s, Stream64 rng, Region[] knots, double phase)
    {
        if (s.CoreFraction > 0 && rng.Next() < s.CoreFraction)
            return Disc(rng, .25*s.Radius);

        double r = Math.Sqrt(rng.Next()), a = rng.Next()*Math.Tau;
        switch (s.Shape)
        {
            case "ellipse":
                return (s.Radius*r*Math.Cos(a), .68*s.Radius*r*Math.Sin(a));
            case "spiral":
                if (rng.Next() > s.InterArmFraction)
                    a = Math.Floor(a*s.Arms/Math.Tau)*Math.Tau/s.Arms
                        + s.Curvature*r + (rng.Next()+rng.Next()-1)*s.ArmWidth;
                break;
            case "barred":
                const double bar = .34;
                if (rng.Next() < .24)
                    return (s.Radius*r*Math.Cos(a)*bar, s.Radius*r*Math.Sin(a)*.065);
                r = Math.Sqrt(bar*bar + (1-bar*bar)*r*r);
                if (rng.Next() > s.InterArmFraction)
                {
                    int arm = (int)(a*s.Arms/Math.Tau);
                    double t = (r-bar)/(1-bar);
                    // Branch arms from the ends of the bar before winding outwards.
                    a = (arm%2)*Math.PI + s.Curvature*t + arm/2 * Math.Tau/s.Arms * Math.Min(1,3*t)
                        + (rng.Next()+rng.Next()-1)*s.ArmWidth;
                }
                break;
            case "ring":
                r = Math.Sqrt(.36 + .64*r*r);
                break;
            case "irregular":
                // Seeded asymmetric boundary with several spatial scales.
                r *= .69 + .16*Math.Sin(3*a+phase) + .10*Math.Cos(5*a-phase) + .05*Math.Sin(9*a);
                break;
            case "clustered":
                // Broad background knots are separate from tagged stellar clusters.
                if (rng.Next() < .92)
                    return InRegion(rng,knots[(int)(rng.Next()*knots.Length)],s.Radius);
                break;
        }
        return (s.Radius*r*Math.Cos(a), s.Radius*r*Math.Sin(a));
    }
}
