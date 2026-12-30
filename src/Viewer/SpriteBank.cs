using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using Voidwright.Economy;

// Loads top-down ship/station sprites from res://assets/sprites/.
// Deliberately bypasses the Godot import pipeline: textures are built
// directly from PNG files with Image.LoadFromFile so headless --smoke
// runs cleanly (0 errors) even before any .import files exist.
// A missing/unreadable file yields null and callers fall back to
// vector/polygon drawing.
public static class SpriteBank
{
    static readonly Dictionary<string, Texture2D?> cache = new();

    public static Texture2D? Get(string name)
    {
        if (cache.TryGetValue(name, out var cached)) return cached;
        Texture2D? tex = null;
        try
        {
            string path = ProjectSettings.GlobalizePath($"res://assets/sprites/{name}.png");
            if (File.Exists(path))
            {
                using var img = Image.LoadFromFile(path);
                if (img != null) tex = ImageTexture.CreateFromImage(img);
            }
        }
        catch (Exception)
        {
            tex = null; // headless / missing import: fall back to polygons
        }
        cache[name] = tex;
        return tex;
    }

    public static string CommodityIconName(Commodity c) => c switch
    {
        Commodity.Ore => "icon_ore",
        Commodity.Metal => "icon_metal",
        Commodity.Fuel => "icon_fuel",
        Commodity.RareOre => "icon_rareore",
        Commodity.Electronics => "icon_electronics",
        Commodity.HullParts => "icon_hullparts",
        Commodity.Supplies => "icon_supplies",
        _ => throw new ArgumentOutOfRangeException(nameof(c), c, "Unknown commodity."),
    };

    /// <summary>Adds a <paramref name="size"/>×<paramref name="size"/> commodity
    /// icon to <paramref name="parent"/> immediately. No-op when the texture
    /// is unavailable, so callers keep their text fallback.</summary>
    public static void AddCommodityIcon(Control parent, Commodity c, float size)
    {
        var tex = Get(CommodityIconName(c));
        if (tex == null) return;
        parent.AddChild(new TextureRect
        {
            Texture = tex,
            CustomMinimumSize = new Vector2(size, size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        });
    }

    public static string? FactionEmblemName(int factionId) => factionId switch
    {
        1 => "faction_core",
        2 => "faction_rim",
        3 => "faction_guild",
        _ => null,
    };

    public static string HullSpriteName(string hullId) => hullId switch
    {
        "kestrel_freighter" => "kestrel_freighter",
        "patrol_frigate" => "patrol_frigate",
        "raider_corvette" => "raider_corvette",
        "interceptor" => "interceptor",
        "cruiser_heavy" => "cruiser_heavy",
        _ => "patrol_frigate",
    };

    // Draws tex centred on pos, rotated by rotation (radians, Godot
    // clockwise-positive), occupying a size x size screen rect.
    // Always resets the canvas transform afterwards.
    public static void DrawCentered(CanvasItem ci, Texture2D tex, Vector2 pos, float rotation, float size)
    {
        ci.DrawSetTransform(pos, rotation, Vector2.One);
        ci.DrawTextureRect(tex, new Rect2(-size / 2f, -size / 2f, size, size), tile: false);
        ci.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}
