using Godot;
using Voidwright;

/// <summary>
/// Manages pooled shader-backed ColorRects for the deep-space parallax backdrop,
/// central star(s), and procedural planets in the local system view.
/// All child nodes remain attached to the scene tree for clean Godot teardown.
/// </summary>
public sealed partial class CelestialRenderer : Node2D
{
    const int MaxStars = 4;
    const int MaxPlanets = 20;
    const int MaxAsteroids = 1200;

    ColorRect? backdrop;
    ShaderMaterial? backdropMat;
    ColorRect? warpOverlay;
    ShaderMaterial? warpMat;
    MultiMeshInstance2D? asteroidMesh;
    MultiMesh? asteroidMultiMesh;
    readonly List<(ColorRect Rect, ShaderMaterial Mat)> starPool = new();
    readonly List<(ColorRect Rect, ShaderMaterial Mat)> planetPool = new();

    public override void _Ready()
    {
        ZIndex = -10;

        var bgShader = GD.Load<Shader>("res://shaders/space_backdrop.gdshader");
        var starShader = GD.Load<Shader>("res://shaders/star.gdshader");
        var planetShader = GD.Load<Shader>("res://shaders/planet.gdshader");
        var asteroidShader = GD.Load<Shader>("res://shaders/asteroid.gdshader");
        var warpShader = GD.Load<Shader>("res://shaders/warp_lane.gdshader");

        backdropMat = bgShader != null ? new ShaderMaterial { Shader = bgShader } : null;
        backdrop = new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = backdropMat,
            Color = new Color(0.018f, 0.036f, 0.078f, 1f),
            ZIndex = -10
        };
        AddChild(backdrop);

        for (int i = 0; i < MaxStars; i++)
        {
            var mat = starShader != null ? new ShaderMaterial { Shader = starShader } : null;
            var rect = new ColorRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Material = mat,
                Visible = false,
                ZIndex = 8 // effective -2: above backdrop (-20), below Atlas._Draw HUD/ships (0)
            };
            AddChild(rect);
            if (mat != null) starPool.Add((rect, mat));
        }

        for (int i = 0; i < MaxPlanets; i++)
        {
            var mat = planetShader != null ? new ShaderMaterial { Shader = planetShader } : null;
            var rect = new ColorRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Material = mat,
                Visible = false,
                ZIndex = 9 // effective -1: above backdrop/stars, below Atlas._Draw HUD/ships (0)
            };
            AddChild(rect);
            if (mat != null) planetPool.Add((rect, mat));
        }

        // Single-draw-call instanced asteroid field
        var quad = new QuadMesh { Size = new Vector2(2f, 2f) };
        asteroidMultiMesh = new MultiMesh
        {
            Mesh = quad,
            TransformFormat = MultiMesh.TransformFormatEnum.Transform2D,
            UseCustomData = true,
            InstanceCount = MaxAsteroids,
            VisibleInstanceCount = 0
        };
        asteroidMesh = new MultiMeshInstance2D
        {
            Multimesh = asteroidMultiMesh,
            Material = asteroidShader != null ? new ShaderMaterial { Shader = asteroidShader } : null,
            Visible = false,
            ZIndex = 9 // effective -1: above backdrop, below Atlas._Draw HUD/ships (0)
        };
        AddChild(asteroidMesh);

        // Full-viewport warp-lane transit overlay (shown only during jumpTransiting && cameraLocked)
        warpMat = warpShader != null ? new ShaderMaterial { Shader = warpShader } : null;
        warpOverlay = new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = warpMat,
            Visible = false,
            ZIndex = 9
        };
        AddChild(warpOverlay);
    }

    public void UpdateWarpTransit(Vector2 viewportSize, Vector2 centerPx, float progress, Color originStarCol, Color destStarCol)
    {
        if (warpOverlay == null) return;
        warpOverlay.Position = Vector2.Zero;
        warpOverlay.Size = viewportSize;
        warpOverlay.Visible = true;
        if (warpMat == null) return;

        Vector2 centerUv = new(
            viewportSize.X > 1f ? centerPx.X / viewportSize.X : 0.5f,
            viewportSize.Y > 1f ? centerPx.Y / viewportSize.Y : 0.5f);
        warpMat.SetShaderParameter("progress", Math.Clamp(progress, 0f, 1f));
        warpMat.SetShaderParameter("center_uv", centerUv);
        warpMat.SetShaderParameter("origin_color", new Vector3(originStarCol.R, originStarCol.G, originStarCol.B));
        warpMat.SetShaderParameter("dest_color", new Vector3(destStarCol.R, destStarCol.G, destStarCol.B));
    }

    public void HideWarpTransit()
    {
        if (warpOverlay != null) warpOverlay.Visible = false;
    }

    public void UpdateBackdrop(Vector2 viewportSize, Vector2 cameraOffset, float zoom, bool inSystem, Color primaryTint, Color secondaryTint, float seedOffset)
    {
        if (backdrop == null) return;
        backdrop.Position = Vector2.Zero;
        backdrop.Size = viewportSize;
        if (backdropMat == null) return;

        backdropMat.SetShaderParameter("camera_offset", cameraOffset);
        backdropMat.SetShaderParameter("camera_zoom", zoom);
        backdropMat.SetShaderParameter("mode_system", inSystem ? 1.0f : 0.0f);
        backdropMat.SetShaderParameter("tint_primary", new Vector3(primaryTint.R, primaryTint.G, primaryTint.B));
        backdropMat.SetShaderParameter("tint_secondary", new Vector3(secondaryTint.R, secondaryTint.G, secondaryTint.B));
        backdropMat.SetShaderParameter("seed_offset", seedOffset);
    }

    /// <summary>Effective lighting luminosity. NS/WD have near-zero
    /// LuminositySolar in the data (their energy is in Radiation), yet the
    /// star shader draws them bright — so floor them for lighting only.
    /// BH stays dark. Generation/HZ math still uses raw LuminositySolar.</summary>
    public static double EffectiveLuminosity(Star star) => star.Type switch
    {
        "NS" => Math.Max(star.LuminositySolar, 0.25),
        "WD" => Math.Max(star.LuminositySolar, 0.05),
        "BH" => 0.0,
        _ => star.LuminositySolar
    };

    /// <summary>Screen position of star <paramref name="i"/> (primary at origin,
    /// companions on a slow orbit clear of both discs). Single source of truth
    /// for star placement and for per-star lighting direction/weight.</summary>
    /// <summary>Visual star size. Remnants (NS/WD/BH) have true radii of
    /// 0.00002–0.02 R☉, which would render as sub-pixel dots — floor them
    /// so they read as stars on screen, not background specks.</summary>
    public static float StarSr(StarSystem sys, int i)
    {
        if (i == 0) return 320f;
        float sr = 140f * Math.Clamp((float)(sys.Stars[i].RadiusSolar / Math.Max(0.01, sys.Stars[0].RadiusSolar)), 0.15f, 1.0f);
        return sys.Stars[i].Type switch { "NS" => Math.Max(sr, 70f), "WD" => Math.Max(sr, 55f), "BH" => Math.Max(sr, 80f), _ => sr };
    }

    public static Vector2 StarCenter(StarSystem sys, int i, Vector2 origin, float sysScale, double elapsed)
    {
        if (i == 0) return origin;
        float sr = StarSr(sys, i);
        float primaryBodyR = 0.44f * Math.Max(14f, 320f * 2.35f * sysScale);
        float companionBodyR = 0.44f * Math.Max(14f, sr * 2.35f * sysScale);
        float sep = primaryBodyR + companionBodyR + 0.35f * primaryBodyR;
        float baseAng = i == 1 ? -0.6f : 2.4f;
        float ang = baseAng + (float)elapsed * 0.008f * (i == 1 ? 1f : -1f);
        return origin + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * sep;
    }

    public void HideCelestials()
    {
        foreach (var (rect, _) in starPool) rect.Visible = false;
        foreach (var (rect, _) in planetPool) rect.Visible = false;
        if (asteroidMesh != null) asteroidMesh.Visible = false;
        if (warpOverlay != null) warpOverlay.Visible = false;
    }

    public void UpdateSystemCelestials(
        StarSystem sys,
        Vector2 origin,
        float sysScale,
        double elapsed,
        Func<string, Color> starColorLookup)
    {
        int starCount = Math.Min(sys.Stars.Length, starPool.Count);
        var starCenters = new Vector2[starCount];
        for (int i = 0; i < starCount; i++) starCenters[i] = StarCenter(sys, i, origin, sysScale, elapsed);

        // Central star(s)
        for (int i = 0; i < starPool.Count; i++)
        {
            var (rect, mat) = starPool[i];
            if (i >= starCount)
            {
                rect.Visible = false;
                continue;
            }

            float sr = StarSr(sys, i);
            // Quad is larger than the star body to fit the corona / accretion halo
            float quadRadius = Math.Max(14f, sr * 2.35f * sysScale);
            Vector2 center = starCenters[i];

            rect.Visible = true;
            rect.Position = center - new Vector2(quadRadius, quadRadius);
            rect.Size = new Vector2(quadRadius * 2f, quadRadius * 2f);

            Color sc = starColorLookup(sys.Stars[i].Type);
            int starKind = sys.Stars[i].Type switch
            {
                "BH" => 1,
                "NS" => 2,
                _ => 0
            };
            mat.SetShaderParameter("star_color", new Vector3(sc.R, sc.G, sc.B));
            mat.SetShaderParameter("star_kind", starKind);
            mat.SetShaderParameter("seed", (float)(sys.Id * 0.37 + i * 3.1));
        }

        // Orbital planets (non-belt bodies)
        double totalLum = Math.Max(0.001, sys.Stars.Sum(st => st.LuminositySolar));
        double hzOut = 1.45 * Math.Sqrt(totalLum);
        var bodies = sys.Bodies ?? [];
        double maxAu = bodies.Length > 0 ? Math.Max(bodies[^1].OrbitAu, hzOut * 1.2) : Math.Max(2.0, hzOut * 1.4);
        float MapAu(double au) => 500f + 3100f * (float)(Math.Log(1.0 + au * 3.0) / Math.Log(1.0 + maxAu * 3.0));

        int pIdx = 0;
        foreach (var b in bodies)
        {
            if (b.Kind == "belt" || pIdx >= planetPool.Count) continue;
            var (rect, mat) = planetPool[pIdx++];

            float r = MapAu(b.OrbitAu);
            float ang = (float)(sys.Id * 1.7 + b.Index * 2.399963 + elapsed * 0.002 / Math.Pow(Math.Max(0.35, b.OrbitAu), 1.5));
            Vector2 bp = origin + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * r * sysScale;

            float br = b.Kind == "gas" ? 95f : b.Kind == "temperate" ? 64f : 48f;
            // Deterministic ring decision: stable hash of system id + body
            // index (no name on OrbitalBody), ~50% of gas giants ringed.
            uint ringHash = unchecked((uint)(sys.Id * 73856093) ^ (uint)(b.Index * 19349663) ^ 0x9E3779B9u);
            ringHash ^= ringHash >> 13; ringHash *= 1274126177u; ringHash ^= ringHash >> 16;
            bool ringed = b.Kind == "gas" && (ringHash & 1u) == 0u;
            float quadRadius = Math.Max(5f, (ringed ? br * 2.05f : br * 1.24f) * sysScale);

            rect.Visible = true;
            rect.Position = bp - new Vector2(quadRadius, quadRadius);
            rect.Size = new Vector2(quadRadius * 2f, quadRadius * 2f);

            // Multi-star lighting: one light per star, direction from the body
            // to that star's actual position, weight = Luminosity / d^2 (screen
            // distance), normalised by the primary's weight so single-star
            // systems render exactly as before. BH/NS have ~0 luminosity and
            // correctly contribute almost nothing.
            mat.SetShaderParameter("light_dir2", Vector2.Zero);
            mat.SetShaderParameter("light_dir3", Vector2.Zero);
            mat.SetShaderParameter("light_weight2", 0f);
            mat.SetShaderParameter("light_weight3", 0f);
            float primaryWeight = MathF.Max(0.0001f, (float)(EffectiveLuminosity(sys.Stars[0]) / MathF.Max(1f, (bp - starCenters[0]).LengthSquared())));
            for (int li = 0; li < starCount; li++)
            {
                Vector2 d = starCenters[li] - bp;
                float dist = MathF.Max(1f, d.Length());
                Vector2 dir = d / dist;
                float w = (float)(EffectiveLuminosity(sys.Stars[li]) / (dist * dist)) / primaryWeight;
                Color sc = starColorLookup(sys.Stars[li].Type);
                Vector3 lc = new(Mathf.Lerp(sc.R, 1f, 0.35f), Mathf.Lerp(sc.G, 1f, 0.35f), Mathf.Lerp(sc.B, 1f, 0.35f));
                string suffix = li switch { 0 => "", 1 => "2", _ => "3" };
                mat.SetShaderParameter($"light_dir{suffix}", dir);
                mat.SetShaderParameter($"light_color{suffix}", lc);
                mat.SetShaderParameter($"light_weight{suffix}", w);
            }

            int kindId = b.Kind switch
            {
                "molten" => 1,
                "temperate" => 2,
                "gas" => 3,
                "ice" => 4,
                "rogue" => 5,
                _ => 0
            };

            mat.SetShaderParameter("planet_kind", kindId);
            mat.SetShaderParameter("seed", (float)(sys.Id * 0.73 + b.Index * 1.91));
            // Rings: enlarged quad keeps disc pixel size via disc_scale.
            mat.SetShaderParameter("ring_enabled", ringed ? 1f : 0f);
            mat.SetShaderParameter("disc_scale", ringed ? 1.24f / 2.05f : 1f);
            if (ringed) {
                float tilt = (((ringHash >> 4) & 0xFFu) / 255f - 0.5f) * 1.2f;
                float squash = 0.22f + (((ringHash >> 12) & 0xFFu) / 255f) * 0.16f;
                float warm = ((ringHash >> 20) & 0xFFu) / 255f;
                mat.SetShaderParameter("ring_tilt", tilt);
                mat.SetShaderParameter("ring_squash", squash);
                mat.SetShaderParameter("ring_color", new Vector3(Mathf.Lerp(0.82f, 0.95f, warm), Mathf.Lerp(0.72f, 0.85f, warm), Mathf.Lerp(0.55f, 0.65f, warm)));
            }
        }

        for (int i = pIdx; i < planetPool.Count; i++)
            planetPool[i].Rect.Visible = false;

        // Instanced 3D-lit asteroids for all belt bodies in this system
        if (asteroidMesh != null && asteroidMultiMesh != null)
        {
            int inst = 0;
            const int rocksPerBelt = 360;
            foreach (var b in bodies)
            {
                if (b.Kind != "belt") continue;
                float r = MapAu(b.OrbitAu);
                for (int ri = 0; ri < rocksPerBelt && inst < MaxAsteroids; ri++)
                {
                    uint h1 = (uint)(sys.Id * 73856093 ^ b.Index * 19349663 ^ ri * 83492791);
                    h1 ^= h1 >> 13; h1 *= 1274126177u; h1 ^= h1 >> 16;
                    uint h2 = h1 * 2654435761u; h2 ^= h2 >> 15;
                    float u1 = (h1 & 0xFFFF) / 65535f;
                    float u2 = ((h1 >> 16) & 0xFFFF) / 65535f;
                    float u3 = (h2 & 0xFFFF) / 65535f;
                    float u4 = ((h2 >> 16) & 0xFFFF) / 65535f;

                    float a = (float)(ri * (MathF.Tau / rocksPerBelt) + (u1 - 0.5f) * 0.24f + elapsed * (0.0018 + u2 * 0.0012));
                    float radialJitter = ((u2 + u3 + u1) / 3f - 0.5f) * 520f;
                    Vector2 dir = new(MathF.Cos(a), MathF.Sin(a));
                    Vector2 rp = origin + dir * (r + radialJitter) * sysScale;

                    float sizePow = u4 * u4 * u4;
                    float worldSize = 6f + sizePow * 42f;
                    float pxR = Math.Clamp(worldSize * sysScale, 1.4f, 14f);

                    // Two brightest lights by Luminosity/d^2 (not always the
                    // primary): custom = (seed, angle1, angle2, relIntensity2).
                    // Tone/spin are derived from seed inside the shader.
                    float w1 = -1f, w2 = -1f; Vector2 d1 = Vector2.Zero, d2 = Vector2.Zero;
                    for (int li = 0; li < starCount; li++)
                    {
                        Vector2 dv = starCenters[li] - rp;
                        float dist = MathF.Max(1f, dv.Length());
                        float w = (float)(EffectiveLuminosity(sys.Stars[li]) / (dist * dist));
                        if (w > w1) { w2 = w1; d2 = d1; w1 = w; d1 = dv / dist; }
                        else if (w > w2) { w2 = w; d2 = dv / dist; }
                    }
                    float AngNorm(Vector2 v) { float a = MathF.Atan2(v.Y, v.X) / MathF.Tau; return a < 0f ? a + 1f : a; }
                    float rel2 = w1 > 0f ? Math.Clamp(w2 / w1, 0f, 1f) : 0f;
                    var xform = new Transform2D(0f, new Vector2(pxR, pxR), 0f, rp);
                    asteroidMultiMesh.SetInstanceTransform2D(inst, xform);
                    asteroidMultiMesh.SetInstanceCustomData(inst, new Color(u1, AngNorm(d1), AngNorm(d2), rel2));
                    inst++;
                }
            }
            // Second-light tint: brightest companion's colour (per-system
            // material, so this is safe); falls back to warm white.
            if (asteroidMesh.Material is ShaderMaterial am)
            {
                Color sc = starColorLookup(sys.Stars[^1].Type);
                am.SetShaderParameter("light2_color", new Vector3(Mathf.Lerp(sc.R, 1f, 0.35f), Mathf.Lerp(sc.G, 1f, 0.35f), Mathf.Lerp(sc.B, 1f, 0.35f)));
            }
            asteroidMultiMesh.VisibleInstanceCount = inst;
            asteroidMesh.Visible = inst > 0;
        }
    }
}
