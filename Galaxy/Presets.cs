namespace Voidwright;

public static class Presets
{
    public static readonly string[] Names =
        ["classic", "islands", "rift", "bar", "halo", "cloud", "frontier", "archipelago"];

    public static Settings Create(string name, int seed) => name switch
    {
        "classic" => new(seed),
        "islands" => new(seed, Shape:"clustered", Clusters:6, ClusterRadius:140),
        "rift" => new(seed, Shape:"spiral", Arms:2, Clusters:5, ClusterRadius:140, Voids:3, VoidRadius:140),
        "bar" => new(seed, Shape:"barred", Arms:2, CoreFraction:.12),
        "halo" => new(seed, Shape:"ring", Clusters:4, ClusterFraction:.2, ClusterRadius:125),
        "cloud" => new(seed, Shape:"irregular", Voids:4),
        "frontier" => new(seed, Shape:"spiral", Arms:3, Clusters:5, ClusterRadius:130, Voids:2, VoidRadius:120,
            Routing:"hybrid", ExtraLinks:.2),
        "archipelago" => new(seed, Shape:"clustered", Clusters:6, ClusterRadius:125, Voids:3, VoidRadius:130,
            Routing:"delaunay", MaxLaneLength:180, ExtraLinks:.3, AllowDisconnected:true),
        _ => throw new ArgumentException($"Unknown preset '{name}'. Choose {string.Join(", ", Names)}.")
    };
}
