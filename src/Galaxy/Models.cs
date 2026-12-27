namespace Voidwright;

// Distances are in abstract 2D galaxy units. Fractions are in [0,1].
public sealed record Settings(
    int Seed=42, int Systems=500, string Shape="spiral", double Spacing=12, int Arms=4,
    double Radius=1000, double ArmWidth=.65, double Curvature=4.6,
    double CoreFraction=0, double InterArmFraction=.14,
    int Clusters=0, double ClusterFraction=.35, double ClusterRadius=90,
    int Voids=0, double VoidRadius=100,
    string Routing="prim", double MaxLaneLength=0, double ExtraLinks=.25,
    bool AllowDisconnected=false, double ResourceAbundance=1.0)
{
    public static readonly string[] Shapes = ["spiral","ellipse","barred","ring","irregular","clustered"];
    public static readonly string[] RoutingModes = ["prim","delaunay","hybrid","free"];

    public void Validate()
    {
        if (Systems is <1 or >10000 || Arms is <1 or >12 || !Shapes.Contains(Shape))
            throw new ArgumentException("Use 1..10000 systems, 1..12 arms and a supported shape.");
        if (!RoutingModes.Contains(Routing))
            throw new ArgumentException($"Unsupported routing '{Routing}'. Choose {string.Join(", ", RoutingModes)}.");
        Check(Spacing,1,500,nameof(Spacing));
        Check(Radius,100,100000,nameof(Radius));
        Check(ArmWidth,0,6.3,nameof(ArmWidth));
        Check(Curvature,-20,20,nameof(Curvature));
        Check(CoreFraction,0,1,nameof(CoreFraction));
        Check(InterArmFraction,0,1,nameof(InterArmFraction));
        Check(ClusterFraction,0,1,nameof(ClusterFraction));
        if (Clusters is <0 or >64 || Voids is <0 or >64)
            throw new ArgumentException("Use 0..64 clusters and voids.");
        Check(ClusterRadius,1,100000,nameof(ClusterRadius));
        Check(VoidRadius,1,100000,nameof(VoidRadius));
        Check(MaxLaneLength,0,200000,nameof(MaxLaneLength));
        Check(ExtraLinks,0,1,nameof(ExtraLinks));
        Check(ResourceAbundance,0.1,5.0,nameof(ResourceAbundance));
    }

    static void Check(double value,double min,double max,string name)
    {
        if (!(value>=min && value<=max))
            throw new ArgumentException($"{name} must be between {min} and {max}.");
    }
}

public sealed record Star(
    string Type,
    double MassSolar=1,
    double RadiusSolar=1,
    int TemperatureK=5778,
    double LuminositySolar=1,
    double AgeGyr=4.6,
    double Metallicity=0,
    double Radiation=1)
{
    public static readonly string[] Types = ["O","B","A","F","G","K","M","WD","NS","BH"];
}

public sealed record BodyDeposits(int Metals=0, int Hydrogen=0, int RareMinerals=0, int Organics=0);

public sealed record OrbitalBody(
    int Index,
    string Kind,
    double OrbitAu,
    double RadiusEarth,
    double GravityG,
    int TemperatureK,
    string Atmosphere,
    double Water,
    double Habitability,
    int Moons,
    BodyDeposits Deposits)
{
    public static readonly string[] Kinds = ["molten","rocky","temperate","gas","ice","belt","rogue"];
    public static readonly string[] Atmospheres = ["none","thin","breathable","dense","toxic","hydrogen"];
}

public sealed record SystemResources(int Metals=0, int Hydrogen=0, int RareMinerals=0, int Organics=0);

public sealed record StarSystem(
    int Id,
    double X,
    double Y,
    Star[] Stars,
    int Planets,
    int Ore,
    int? ClusterId=null,
    string Name="",
    OrbitalBody[]? Bodies=null,
    SystemResources? Resources=null);

public sealed record Region(int Id,double X,double Y,double Radius);

public sealed record Lane(int A,int B,string Kind="lane")
{
    public static readonly string[] Kinds = ["lane","gate","local","jump"];
}

// One physical gate per lane endpoint. PairedGateId links the two ends of
// a lane. AngleRad is the rim bearing from the system centre, de-collided
// so no two gates in a system sit closer than 0.35 rad. Gates are data
// (not render-time derivation) so future gate state — blockades, upgrades,
// ambush points — has an identity to attach to. Null on legacy maps.
public sealed record Gate(int Id, int SystemId, int LaneA, int LaneB, double AngleRad, int PairedGateId);

public sealed record Map(int Version, Settings Settings, StarSystem[] Systems, Lane[] Lanes,
    Region[] Clusters, Region[] Voids, Gate[]? Gates=null)
{
    public const int CurrentVersion=3;
}
