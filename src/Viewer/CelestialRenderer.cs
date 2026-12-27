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
                ZIndex = 1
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
                ZIndex = 2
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
            ZIndex = 2
        };
        AddChild(asteroidMesh);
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

    public void HideCelestials()
    {
        foreach (var (rect, _) in starPool) rect.Visible = false;
        foreach (var (rect, _) in planetPool) rect.Visible = false;
        if (asteroidMesh != null) asteroidMesh.Visible = false;
    }

    public void UpdateSystemCelestials(
        StarSystem sys,
        Vector2 origin,
        float sysScale,
        double elapsed,
        Func<string, Color> starColorLookup)
    {
        int starCount = Math.Min(sys.Stars.Length, starPool.Count);
        Color primaryStarCol = starColorLookup(sys.Stars[0].Type);
        Vector3 lightCol = new(
            Mathf.Lerp(primaryStarCol.R, 1.0f, 0.35f),
            Mathf.Lerp(primaryStarCol.G, 1.0f, 0.35f),
            Mathf.Lerp(primaryStarCol.B, 1.0f, 0.35f));

        // Central star(s)
        for (int i = 0; i < starPool.Count; i++)
        {
            var (rect, mat) = starPool[i];
            if (i >= starCount)
            {
                rect.Visible = false;
                continue;
            }

            Vector2 off = i == 0 ? Vector2.Zero : new Vector2(i == 1 ? 180f : -150f, i == 1 ? -120f : 140f);
            float sr = i == 0 ? 320f : 140f;
            // Quad is larger than the star body to fit the corona / accretion halo
            float quadRadius = Math.Max(14f, sr * 2.35f * sysScale);
            Vector2 center = origin + off * sysScale;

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
            float ang = (float)(sys.Id * 1.7 + b.Index * 2.399963 + elapsed * 0.03 / Math.Pow(Math.Max(0.1, b.OrbitAu), 1.5));
            Vector2 bp = origin + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * r * sysScale;

            float br = b.Kind == "gas" ? 95f : b.Kind == "temperate" ? 64f : 48f;
            float quadRadius = Math.Max(5f, br * 1.24f * sysScale);

            rect.Visible = true;
            rect.Position = bp - new Vector2(quadRadius, quadRadius);
            rect.Size = new Vector2(quadRadius * 2f, quadRadius * 2f);

            // Light points from planet toward central star
            Vector2 toStar = (origin - bp).Normalized();
            if (toStar.LengthSquared() < 0.0001f) toStar = new Vector2(-1, 0);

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
            mat.SetShaderParameter("light_dir", toStar);
            mat.SetShaderParameter("star_light_color", lightCol);
            mat.SetShaderParameter("seed", (float)(sys.Id * 0.73 + b.Index * 1.91));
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

                    float spin = (u3 + (float)elapsed * (0.01f + u1 * 0.025f) * (ri % 2 == 0 ? 1f : -1f)) % 1f;
                    if (spin < 0f) spin += 1f;
                    // Normalized [0, 1] world-space angle pointing from asteroid toward central star
                    float lightAngNorm = MathF.Atan2(-dir.Y, -dir.X) / MathF.Tau;
                    if (lightAngNorm < 0f) lightAngNorm += 1f;

                    // Keep quad axis-aligned so screen-space star lighting matches planets 1:1;
                    // rock tumbling is applied inside asteroid.gdshader.
                    var xform = new Transform2D(0f, new Vector2(pxR, pxR), 0f, rp);
                    asteroidMultiMesh.SetInstanceTransform2D(inst, xform);
                    asteroidMultiMesh.SetInstanceCustomData(inst, new Color(u1, lightAngNorm, u2, spin));
                    inst++;
                }
            }
            asteroidMultiMesh.VisibleInstanceCount = inst;
            asteroidMesh.Visible = inst > 0;
        }
    }
}
