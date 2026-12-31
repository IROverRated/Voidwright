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

    public static string? SkillIconName(string skill) => skill.ToLowerInvariant() switch
    {
        "gunnery" => "skill_gunnery",
        "shields" => "skill_shields",
        "helm" => "skill_helm",
        _ => null,
    };

    public static string HullModIconName(string modId) => modId switch
    {
        "hardened_shields" => "mod_hardened_shields",
        "heavy_armor" => "mod_heavy_armor",
        "flux_distributor" => "mod_flux_distributor",
        "auxiliary_thrusters" => "mod_auxiliary_thrusters",
        "expanded_cargo_holds" => "mod_expanded_cargo_holds",
        "targeting_core" => "mod_flux_distributor",
        "missile_racks" => "mod_expanded_cargo_holds",
        _ => $"mod_{modId}",
    };

    public static string StationModuleIconName(string moduleId) => moduleId switch
    {
        "storage_bay" => "smod_storage_bay",
        "production_wing" => "smod_production_wing",
        "solar_array" => "smod_solar_array",
        "defense_turret" => "smod_defense_turret",
        _ => $"smod_{moduleId}",
    };

    /// <summary>Adds a <paramref name="size"/>×<paramref name="size"/> icon for
    /// <paramref name="spriteName"/> to <paramref name="parent"/> immediately.
    /// No-op when the name is null or the texture is unavailable, so callers
    /// keep their text fallback.</summary>
    public static void AddIcon(Control parent, string? spriteName, int size)
    {
        if (spriteName == null) return;
        var tex = Get(spriteName);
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

    /// <summary>Adds a <paramref name="size"/>×<paramref name="size"/> commodity
    /// icon to <paramref name="parent"/> immediately. No-op when the texture
    /// is unavailable, so callers keep their text fallback.</summary>
    public static void AddCommodityIcon(Control parent, Commodity c, float size) =>
        AddIcon(parent, CommodityIconName(c), (int)Math.Round(size));

    public static string? FactionPortraitName(int factionId) => factionId switch
    {
        1 => "portrait_core",
        2 => "portrait_rim",
        3 => "portrait_guild",
        _ => null,
    };

    /// <summary>Adds a framed <paramref name="size"/>×<paramref name="size"/>
    /// portrait for <paramref name="spriteName"/> to <paramref name="parent"/>
    /// immediately. No-op when the name is null or the texture is unavailable.</summary>
    public static void AddFramedPortrait(Control parent, string? spriteName, int size)
    {
        if (spriteName == null) return;
        var tex = Get(spriteName);
        if (tex == null) return;
        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(size + 4, size + 4),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        frame.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, UiTheme.BorderAccent, 1, 4, 2, 2));
        frame.AddChild(new TextureRect
        {
            Texture = tex,
            CustomMinimumSize = new Vector2(size, size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        });
        parent.AddChild(frame);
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
        "destroyer_lancer" => "destroyer_lancer",
        "carrier_bastion" => "carrier_bastion",
        _ => "patrol_frigate",
    };

    // Draws tex centred on pos, rotated by rotation (radians, Godot
    // clockwise-positive), occupying a size x size screen rect.
    // Always resets the canvas transform afterwards.
    public static void DrawCentered(CanvasItem ci, Texture2D tex, Vector2 pos, float rotation, float size, Color? modulate = null)
    {
        ci.DrawSetTransform(pos, rotation, Vector2.One);
        ci.DrawTextureRect(tex, new Rect2(-size / 2f, -size / 2f, size, size), tile: false, modulate: modulate ?? new Color(1f, 1f, 1f, 1f));
        ci.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}
