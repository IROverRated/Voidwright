namespace Voidwright;

public static partial class Generator
{
    static readonly string[] NameRoots =
    [
        "Aurelia", "Boreas", "Calypso", "Draco", "Eridani", "Fornax", "Galatea", "Helios",
        "Icarus", "Janus", "Kestrel", "Lyra", "Meridian", "Nereid", "Orion", "Perseus",
        "Quasar", "Rigel", "Sable", "Talos", "Ursa", "Vega", "Warden", "Xanthe",
        "Ymir", "Zephyr", "Altair", "Bellatrix", "Carina", "Delphinus", "Elara", "Fenris",
        "Gorgon", "Hyperion", "Indus", "Juno", "Kepler", "Lacus", "Mimas", "Nyx",
        "Oakhaven", "Pallas", "Rhea", "Solstice", "Tethys", "Umbra", "Vesper", "Wayfarer",
        "Arcturus", "Canopus", "Deneb", "Fomalhaut", "Hadar", "Mira", "Polaris", "Procyon",
        "Regulus", "Sirius", "Spica", "Thuban", "Volans", "Zosma", "Cygni", "Tauri"
    ];

    static readonly string[] NameTags =
    [
        "Prime", "Reach", "Gate", "Drift", "Hold", "Cross", "Haven", "Spire",
        "Deep", "Verge", "Crown", "Basin", "Vault", "Mark", "Hollow", "Watch"
    ];

    static string GenerateName(int id, int seed)
    {
        var rng = new Stream64(((ulong)0x4E414D45 << 32) ^ ((ulong)(id + 1) * 0x9E3779B9UL) ^ (uint)seed);
        string root = NameRoots[(int)(rng.Next() * NameRoots.Length)];
        double mode = rng.Next();
        if (mode < 0.38)
            return $"{root} {NameTags[(int)(rng.Next() * NameTags.Length)]}";
        if (mode < 0.72)
            return $"{root}-{id + 1}";
        return $"{root} {Roman((id % 9) + 1)}";
    }

    static string Roman(int n) => n switch
    {
        1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V",
        6 => "VI", 7 => "VII", 8 => "VIII", _ => "IX"
    };

    static Star[] GenerateStars(int id, int seed)
    {
        var rng = new Stream64(((ulong)(id + 1) << 32) | (uint)seed);
        double multRoll = rng.Next();
        int count = multRoll < 0.70 ? 1 : multRoll < 0.94 ? 2 : 3;
        var stars = new Star[count];
        double age = Math.Round(0.3 + rng.Next() * 11.7, 2);
        double metallicity = Math.Round(-0.8 + (rng.Next() + rng.Next()) * 0.7, 2);
        for (int i = 0; i < count; i++)
        {
            string type = PickStarType(rng, isCompanion: i > 0);
            stars[i] = BuildStar(type, rng, age, metallicity);
        }
        return stars;
    }

    static string PickStarType(Stream64 rng, bool isCompanion)
    {
        double u = rng.Next();
        if (isCompanion)
        {
            // Companions skew cooler and include white dwarfs.
            if (u < 0.56) return "M";
            if (u < 0.78) return "K";
            if (u < 0.89) return "G";
            if (u < 0.94) return "F";
            if (u < 0.99) return "WD";
            return "NS";
        }
        if (u < 0.44) return "M";
        if (u < 0.64) return "K";
        if (u < 0.77) return "G";
        if (u < 0.86) return "F";
        if (u < 0.91) return "A";
        if (u < 0.935) return "B";
        if (u < 0.943) return "O";
        if (u < 0.980) return "WD";
        if (u < 0.993) return "NS";
        return "BH";
    }

    static Star BuildStar(string type, Stream64 rng, double age, double metallicity)
    {
        double Lerp(double lo, double hi) => lo + (hi - lo) * rng.Next();
        var (mass, radius, temp, lum, rad) = type switch
        {
            "O"  => (Lerp(16, 45),   Lerp(6.6, 15),   Lerp(30000, 46000), Lerp(30000, 200000), Lerp(12, 35)),
            "B"  => (Lerp(2.1, 16),  Lerp(1.8, 6.6),  Lerp(10000, 30000), Lerp(25, 30000),     Lerp(4.5, 14)),
            "A"  => (Lerp(1.4, 2.1), Lerp(1.4, 1.8),  Lerp(7500, 10000),  Lerp(5, 25),         Lerp(1.8, 4.2)),
            "F"  => (Lerp(1.04, 1.4),Lerp(1.15, 1.4), Lerp(6000, 7500),   Lerp(1.5, 5),        Lerp(1.1, 2.0)),
            "G"  => (Lerp(0.8, 1.04),Lerp(0.96, 1.15),Lerp(5200, 6000),   Lerp(0.6, 1.5),      Lerp(0.8, 1.3)),
            "K"  => (Lerp(0.45, 0.8),Lerp(0.7, 0.96), Lerp(3700, 5200),   Lerp(0.08, 0.6),     Lerp(0.5, 0.95)),
            "M"  => (Lerp(0.08, 0.45),Lerp(0.15, 0.7),Lerp(2400, 3700),   Lerp(0.002, 0.08),   Lerp(0.35, 1.8)),
            "WD" => (Lerp(0.5, 1.3), Lerp(0.008,0.02),Lerp(7000, 32000),  Lerp(0.001, 0.05),   Lerp(2.0, 8.0)),
            "NS" => (Lerp(1.2, 2.1), 0.00002,         Lerp(80000, 300000),Lerp(0.0005, 0.02),  Lerp(18, 48)),
            "BH" => (Lerp(4.5, 25),  0.00005,         0.0,                0.0,                 Lerp(8, 30)),
            _    => (1.0, 1.0, 5778.0, 1.0, 1.0)
        };
        double starAge = type is "O" or "B" ? Math.Round(0.01 + rng.Next() * 0.25, 2) : age;
        return new Star(
            Type: type,
            MassSolar: Math.Round(mass, 3),
            RadiusSolar: Math.Round(radius, 5),
            TemperatureK: (int)Math.Round(temp),
            LuminositySolar: Math.Round(lum, 4),
            AgeGyr: starAge,
            Metallicity: metallicity,
            Radiation: Math.Round(rad, 2));
    }

    static (OrbitalBody[] Bodies, int Planets, SystemResources Resources) GenerateSystemContents(
        int id, int seed, Star[] stars,
        (double Metals, double Hydrogen, double Rare, double Organics) regional,
        double abundance)
    {
        var rng = new Stream64(((ulong)0x424F4459 << 32) ^ ((ulong)(id + 1) * 0xBF58476DUL) ^ (uint)seed);
        string primary = stars[0].Type;
        double totalLum = Math.Max(0.001, stars.Sum(st => st.LuminositySolar));
        double totalRad = stars.Sum(st => st.Radiation);
        double metallicity = stars[0].Metallicity;
        double metalFactor = Math.Clamp(1.0 + 0.35 * metallicity, 0.45, 1.65);

        int maxPlanets = primary switch
        {
            "BH" or "NS" => 4,
            "O" => 5,
            "WD" => 6,
            _ => 10
        };
        int planetSlots = (int)(rng.Next() * (maxPlanets + 1));
        int beltSlots = rng.Next() < 0.65 ? (rng.Next() < 0.3 ? 2 : 1) : 0;
        int totalSlots = planetSlots + beltSlots;
        if (totalSlots == 0)
        {
            var bare = new SystemResources(
                Metals: ClampPct(8 * regional.Metals * abundance),
                Hydrogen: ClampPct(10 * regional.Hydrogen * abundance),
                RareMinerals: ClampPct(6 * regional.Rare * abundance),
                Organics: 0);
            return ([], 0, bare);
        }

        // Choose which indices are belts vs planets deterministically.
        var isBelt = new bool[totalSlots];
        for (int b = 0; b < beltSlots; b++)
        {
            int pos = (int)(rng.Next() * totalSlots);
            while (isBelt[pos]) pos = (pos + 1) % totalSlots;
            isBelt[pos] = true;
        }

        double hzScale = Math.Sqrt(totalLum);
        double orbitAu = Math.Max(0.08, (0.18 + 0.25 * rng.Next()) * Math.Pow(totalLum, 0.28));
        var bodies = new OrbitalBody[totalSlots];

        double sumM = 0, sumH = 0, sumR = 0, sumO = 0;
        double maxM = 0, maxH = 0, maxR = 0, maxO = 0;
        int planetCount = 0;

        for (int i = 0; i < totalSlots; i++)
        {
            if (i > 0) orbitAu = orbitAu * (1.42 + 0.65 * rng.Next()) + 0.06;
            double au = Math.Round(orbitAu, 3);
            int eqTemp = primary == "BH"
                ? (int)Math.Round(12 + 40 / Math.Sqrt(au))
                : (int)Math.Round(Math.Clamp(278.0 * Math.Pow(totalLum, 0.25) / Math.Sqrt(au), 10, 4500));

            string kind;
            if (isBelt[i])
            {
                kind = "belt";
            }
            else
            {
                planetCount++;
                if (i == totalSlots - 1 && au > Math.Max(8.0, 5.0 * hzScale) && rng.Next() < 0.08)
                    kind = "rogue";
                else if (eqTemp > 680)
                    kind = "molten";
                else if (eqTemp >= 215 && eqTemp <= 345)
                    kind = rng.Next() < 0.58 ? "temperate" : "rocky";
                else if (eqTemp > 345)
                    kind = "rocky";
                else
                    kind = rng.Next() < 0.48 ? "gas" : "ice";
            }

            double radiusEarth = kind switch
            {
                "belt" => Math.Round(0.05 + rng.Next() * 0.25, 3),
                "gas" => Math.Round(4.0 + rng.Next() * 9.5, 2),
                "ice" => Math.Round(0.6 + rng.Next() * 3.4, 2),
                "temperate" => Math.Round(0.72 + rng.Next() * 0.95, 2),
                "molten" => Math.Round(0.45 + rng.Next() * 1.4, 2),
                "rogue" => Math.Round(0.5 + rng.Next() * 2.2, 2),
                _ => Math.Round(0.4 + rng.Next() * 1.6, 2)
            };

            double gravity = kind switch
            {
                "belt" => 0.0,
                "gas" => Math.Round(0.9 + rng.Next() * 2.4, 2),
                "ice" => Math.Round(0.35 + rng.Next() * 1.1, 2),
                _ => Math.Round(Math.Clamp(radiusEarth * (0.75 + 0.45 * rng.Next()), 0.15, 2.8), 2)
            };

            string atmo = kind switch
            {
                "belt" => "none",
                "gas" => "hydrogen",
                "molten" => rng.Next() < 0.55 ? "toxic" : "thin",
                "temperate" => rng.Next() < 0.65 ? "breathable" : (rng.Next() < 0.5 ? "dense" : "thin"),
                "ice" => rng.Next() < 0.45 ? "thin" : "none",
                "rogue" => rng.Next() < 0.35 ? "dense" : "none",
                _ => rng.Next() < 0.45 ? "none" : (rng.Next() < 0.55 ? "thin" : "toxic")
            };

            double water = kind switch
            {
                "temperate" => Math.Round(0.20 + rng.Next() * 0.72, 2),
                "ice" => Math.Round(0.35 + rng.Next() * 0.60, 2),
                "rocky" => Math.Round(rng.Next() * 0.22, 2),
                _ => 0.0
            };

            double habitability = 0.0;
            if (kind == "temperate" && atmo is "breathable" or "thin" or "dense")
            {
                double tempScore = Math.Clamp(1.0 - Math.Abs(eqTemp - 285.0) / 85.0, 0, 1);
                double gravScore = Math.Clamp(1.0 - Math.Abs(gravity - 1.0) / 1.4, 0, 1);
                double atmoScore = atmo == "breathable" ? 1.0 : 0.45;
                double radPenalty = Math.Clamp(1.4 / (0.6 + totalRad), 0.1, 1.0);
                habitability = Math.Round(Math.Clamp(tempScore * gravScore * atmoScore * (0.35 + 0.65 * water) * radPenalty, 0, 1), 2);
            }
            else if (kind == "rocky" && eqTemp is >= 200 and <= 360 && atmo != "none")
            {
                habitability = Math.Round(0.05 + rng.Next() * 0.18, 2);
            }

            int moons = kind switch
            {
                "belt" => 0,
                "gas" => 1 + (int)(rng.Next() * 8),
                "ice" => (int)(rng.Next() * 4),
                "temperate" or "rocky" => rng.Next() < 0.55 ? (int)(rng.Next() * 3) : 0,
                _ => rng.Next() < 0.25 ? 1 : 0
            };

            // Local geology * regional density field * abundance
            double rawM = kind switch
            {
                "belt" => 45 + rng.Next() * 45,
                "molten" => 40 + rng.Next() * 45,
                "rocky" => 30 + rng.Next() * 45,
                "temperate" => 22 + rng.Next() * 35,
                "rogue" => 25 + rng.Next() * 40,
                "ice" => 10 + rng.Next() * 20,
                _ => 0
            };
            double rawH = kind switch
            {
                "gas" => 55 + rng.Next() * 40,
                "ice" => 25 + rng.Next() * 35,
                "belt" => 8 + rng.Next() * 18,
                "temperate" => 10 + rng.Next() * 15,
                _ => 2 + rng.Next() * 8
            };
            double rawR = kind switch
            {
                "belt" => 35 + rng.Next() * 50,
                "molten" => 35 + rng.Next() * 45,
                "rogue" => 40 + rng.Next() * 45,
                "rocky" => 15 + rng.Next() * 35,
                "ice" => 10 + rng.Next() * 25,
                "temperate" => 12 + rng.Next() * 25,
                _ => 4 + rng.Next() * 12
            };
            double remnantBonus = primary is "NS" or "BH" or "WD" ? 1.35 : 1.0;
            double rawO = habitability > 0
                ? (35 + 60 * habitability) * (0.7 + 0.5 * rng.Next())
                : (kind == "ice" && water > 0.5 ? 5 + rng.Next() * 10 : 0);

            int dm = ClampPct(rawM * metalFactor * regional.Metals * abundance);
            int dh = ClampPct(rawH * regional.Hydrogen * abundance);
            int dr = ClampPct(rawR * metalFactor * remnantBonus * regional.Rare * abundance);
            int dox = ClampPct(rawO * regional.Organics * abundance);

            var deposits = new BodyDeposits(dm, dh, dr, dox);
            bodies[i] = new OrbitalBody(
                Index: i + 1,
                Kind: kind,
                OrbitAu: au,
                RadiusEarth: radiusEarth,
                GravityG: gravity,
                TemperatureK: eqTemp,
                Atmosphere: atmo,
                Water: water,
                Habitability: habitability,
                Moons: moons,
                Deposits: deposits);

            sumM += dm; sumH += dh; sumR += dr; sumO += dox;
            if (dm > maxM) maxM = dm;
            if (dh > maxH) maxH = dh;
            if (dr > maxR) maxR = dr;
            if (dox > maxO) maxO = dox;
        }

        // System-level index blends peak deposit richness with total breadth across bodies.
        var resources = new SystemResources(
            Metals: ClampPct(0.70 * maxM + 0.12 * sumM),
            Hydrogen: ClampPct(0.70 * maxH + 0.12 * sumH),
            RareMinerals: ClampPct(0.70 * maxR + 0.12 * sumR),
            Organics: ClampPct(0.78 * maxO + 0.10 * sumO));

        return (bodies, planetCount, resources);
    }

    static int ClampPct(double value) => (int)Math.Clamp(Math.Round(value), 0, 100);
}
