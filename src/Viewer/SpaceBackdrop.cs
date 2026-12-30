using Godot;

// Visual Slice 15: deterministic 3-layer parallax starfield + nebula
// glows + foreground space dust. Pure CanvasItem _Draw calls only —
// no Node/Control allocations, no state, no leaks.
public static class SpaceBackdrop
{
    static readonly Color[] NebulaTints =
    [
        new Color(0.23f, 0.20f, 0.55f), // deep indigo
        new Color(0.15f, 0.45f, 0.45f), // muted teal
        new Color(0.55f, 0.25f, 0.35f), // dusty rose
        new Color(0.55f, 0.38f, 0.18f), // warm amber
    ];

    static readonly Color[] MidTints =
    [
        new Color(0.72f, 0.84f, 1.00f), // pale blue
        new Color(1.00f, 0.98f, 0.92f), // warm white
        new Color(1.00f, 0.88f, 0.62f), // soft gold
    ];

    // SplitMix32-style integer hash: deterministic across runs/platforms.
    static uint Hash(int cellX, int cellY, int layer, int index, int seed)
    {
        unchecked
        {
            uint h = (uint)seed * 0x9E3779B9u;
            h ^= (uint)cellX * 0x85EBCA6Bu;
            h ^= (uint)cellY * 0xC2B2AE35u;
            h ^= (uint)layer * 0x27D4EB2Fu;
            h ^= (uint)index * 0x165667B1u;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return h;
        }
    }

    static float Frac(uint h, int shift) => ((h >> shift) & 0x3FFu) / 1024f; // 0..1

    static float Mod(float v, float m) => v - MathF.Floor(v / m) * m;

    public static void Draw(CanvasItem canvas, Vector2 viewSize, Vector2 cameraWorldPos, Vector2 cameraVelocity, int seed)
    {
        if (viewSize.X <= 0f || viewSize.Y <= 0f) return;

        DrawNebulae(canvas, viewSize, cameraWorldPos, seed);
        DrawLayer(canvas, viewSize, cameraWorldPos, seed, layer: 0, cellSize: 280f, parallax: 0.15f);
        DrawLayer(canvas, viewSize, cameraWorldPos, seed, layer: 1, cellSize: 220f, parallax: 0.40f);
        DrawDust(canvas, viewSize, cameraWorldPos, cameraVelocity, seed);
    }

    static void DrawNebulae(CanvasItem canvas, Vector2 viewSize, Vector2 cameraWorldPos, int seed)
    {
        const int count = 4;
        for (int i = 0; i < count; i++)
        {
            uint h = Hash(i, 7919, 99, 0, seed);
            float baseX = Frac(h, 0) * 1600f;
            float baseY = Frac(h, 10) * 1200f;
            float radius = 320f + Frac(h, 20) * 200f; // 320..520
            float alpha = 0.04f + Frac(h, 30) * 0.04f; // 0.04..0.08
            Color tint = NebulaTints[(int)(h % (uint)NebulaTints.Length)];

            // 0.06x parallax, wrapped so a glow is always in view.
            float spanX = viewSize.X + radius * 2f;
            float spanY = viewSize.Y + radius * 2f;
            Vector2 pos = new(
                Mod(baseX - cameraWorldPos.X * 0.06f, spanX) - radius,
                Mod(baseY - cameraWorldPos.Y * 0.06f, spanY) - radius);

            // Two concentric passes fake a soft radial falloff.
            canvas.DrawCircle(pos, radius, new Color(tint, alpha * 0.5f));
            canvas.DrawCircle(pos, radius * 0.55f, new Color(tint, alpha));
        }
    }

    static void DrawLayer(CanvasItem canvas, Vector2 viewSize, Vector2 cameraWorldPos, int seed, int layer, float cellSize, float parallax)
    {
        Vector2 offset = cameraWorldPos * parallax;
        int x0 = (int)MathF.Floor(offset.X / cellSize);
        int y0 = (int)MathF.Floor(offset.Y / cellSize);
        int x1 = x0 + (int)MathF.Ceiling(viewSize.X / cellSize) + 1;
        int y1 = y0 + (int)MathF.Ceiling(viewSize.Y / cellSize) + 1;

        for (int cx = x0; cx <= x1; cx++)
        for (int cy = y0; cy <= y1; cy++)
        {
            int count = layer == 0 ? 3 + (int)(Hash(cx, cy, layer, 0, seed) % 2u) // 3..4 far
                                   : 2 + (int)(Hash(cx, cy, layer, 0, seed) % 2u); // 2..3 mid
            for (int i = 0; i < count; i++)
            {
                uint h = Hash(cx, cy, layer, i + 1, seed);
                Vector2 pos = new(
                    cx * cellSize + Frac(h, 0) * cellSize - offset.X,
                    cy * cellSize + Frac(h, 10) * cellSize - offset.Y);
                if (layer == 0)
                {
                    float alpha = 0.35f + Frac(h, 20) * 0.25f;
                    canvas.DrawCircle(pos, 1.0f + Frac(h, 30) * 0.4f, new Color(0.85f, 0.88f, 0.95f, alpha));
                }
                else
                {
                    float alpha = 0.6f + Frac(h, 20) * 0.3f;
                    canvas.DrawCircle(pos, 1.4f + Frac(h, 30) * 0.8f, new Color(MidTints[(int)(h % (uint)MidTints.Length)], alpha));
                }
            }
        }
    }

    static void DrawDust(CanvasItem canvas, Vector2 viewSize, Vector2 cameraWorldPos, Vector2 cameraVelocity, int seed)
    {
        const float cellSize = 180f;
        const float parallax = 0.85f;
        Vector2 offset = cameraWorldPos * parallax;
        int x0 = (int)MathF.Floor(offset.X / cellSize);
        int y0 = (int)MathF.Floor(offset.Y / cellSize);
        int x1 = x0 + (int)MathF.Ceiling(viewSize.X / cellSize) + 1;
        int y1 = y0 + (int)MathF.Ceiling(viewSize.Y / cellSize) + 1;

        bool streaking = cameraVelocity.Length() > 25f;
        Vector2 dir = streaking ? cameraVelocity.Normalized() : Vector2.Zero;
        float streakLen = streaking ? Math.Clamp(cameraVelocity.Length() * 0.06f, 6f, 18f) : 0f;

        for (int cx = x0; cx <= x1; cx++)
        for (int cy = y0; cy <= y1; cy++)
        {
            int count = 1 + (int)(Hash(cx, cy, 2, 0, seed) % 2u); // 1..2 motes
            for (int i = 0; i < count; i++)
            {
                uint h = Hash(cx, cy, 2, i + 1, seed);
                Vector2 pos = new(
                    cx * cellSize + Frac(h, 0) * cellSize - offset.X,
                    cy * cellSize + Frac(h, 10) * cellSize - offset.Y);
                float alpha = 0.25f + Frac(h, 20) * 0.2f;
                Color col = new(0.75f, 0.72f, 0.68f, alpha);
                if (streaking)
                    canvas.DrawLine(pos - dir * streakLen, pos, col, 1.2f, true);
                else
                    canvas.DrawCircle(pos, 1.2f + Frac(h, 30) * 0.8f, col);
            }
        }
    }
}
