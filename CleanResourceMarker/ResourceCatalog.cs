using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;

namespace CleanResourceMarker;

internal sealed class ResourceSpec
{
    internal uint ItemId { get; }
    internal string IconKey { get; }
    internal bool IsPack { get; }
    internal float AmmoDivisor { get; }
    internal NavMarkerOption FallbackOption { get; }
    internal ConfigEntry<string> DisplayName { get; }
    internal ConfigEntry<string> ColorHex { get; }
    internal Color Color { get; private set; }

    internal ResourceSpec(uint itemId, string iconKey, bool isPack, float ammoDivisor, Color defaultColor, NavMarkerOption fallbackOption, ConfigEntry<string> displayName, ConfigEntry<string> colorHex)
    {
        ItemId = itemId;
        IconKey = iconKey;
        IsPack = isPack;
        AmmoDivisor = ammoDivisor;
        FallbackOption = fallbackOption;
        DisplayName = displayName;
        ColorHex = colorHex;
        Color = defaultColor;
        RefreshColor(defaultColor);
        ColorHex.SettingChanged += (_, _) => RefreshColor(defaultColor);
    }

    internal float NormalRange => IsPack ? Plugin.PackDisplayRange.Value : Plugin.ConsumableDisplayRange.Value;

    private void RefreshColor(Color fallback)
    {
        if (ColorUtility.TryParseHtmlString(ColorHex.Value, out var parsed))
            Color = new Color(parsed.r, parsed.g, parsed.b, 1f);
        else
            Color = fallback;
    }
}

internal static class ResourceCatalog
{
    private static readonly Dictionary<uint, ResourceSpec> Specs = new();
    private static readonly Dictionary<string, Sprite?> SpriteCache = new();
    private static string _iconFolder = "";

    internal static int Count => Specs.Count;

    internal static void Initialize(ConfigFile config, string iconFolder)
    {
        _iconFolder = iconFolder;
        Specs.Clear();
        SpriteCache.Clear();

        // Resource Packs — matched to Warden HoloHUD legend & squad palette
        Add(config, 101, "ammo", "Ammo Pack", "AMMO", true, 20f, "#F57B4E", NavMarkerOption.AmmoTitleDistance);
        Add(config, 102, "med", "Med Pack", "MED", true, 20f, "#F25A4B", NavMarkerOption.HealthTitleDistance);
        Add(config, 127, "tool", "Tool Pack", "TOOL", true, 20f, "#F2B441", NavMarkerOption.ToolRefill | NavMarkerOption.Title | NavMarkerOption.Distance);
        Add(config, 132, "disinfection", "Disinfection Pack", "DISINFECT", true, 20f, "#A875FF", NavMarkerOption.DisinfectionTitleDistance);

        // Consumables — matched to Warden HoloHUD holographic accent palette
        Add(config, 115, "cfoam_grenade", "C-Foam Grenade", "C-FOAM", false, 1f, "#38E4FF", NavMarkerOption.ConsumableTitleDistance);
        Add(config, 144, "cfoam_mine", "C-Foam Trip Mine", "C-MINE", false, 1f, "#38E4FF", NavMarkerOption.ConsumableTitleDistance);
        Add(config, 139, "explosive_mine", "Explosive Trip Mine", "E-MINE", false, 1f, "#FF7847", NavMarkerOption.ConsumableTitleDistance);
        Add(config, 117, "fog_repeller", "Fog Repeller", "FOG REP", false, 1f, "#9EE6F5", NavMarkerOption.ConsumableTitleDistance);
        Add(config, 116, "lock_melter", "Lock Melter", "MELTER", false, 1f, "#FFCA47", NavMarkerOption.ConsumableTitleDistance);
        Add(config, 140, "syringe_red", "I2-LP Syringe", "I2-LP", false, 0f, "#FF5C7C", NavMarkerOption.ConsumableTitleDistance);
        Add(config, 142, "syringe_yellow", "IIx Syringe", "IIX", false, 0f, "#FFE055", NavMarkerOption.ConsumableTitleDistance);
        Add(config, 30, "flashlight", "Long Range Flashlight", "FLASHLIGHT", false, 0f, "#DCEEF5", NavMarkerOption.ConsumableTitleDistance);

        // Glowsticks (all 4 vanilla persistentIDs share one config entry & HoloHUD emerald tint)
        var glowName = config.Bind("Item Names", "Glow Stick", "GLOWSTICK", "Display name for Glow Sticks.");
        var glowColorHex = config.Bind("Colors", "Glow Stick", "#42E695", "Hex color for Glow Sticks.");
        ColorUtility.TryParseHtmlString("#42E695", out var glowCol);
        foreach (uint glowId in new uint[] { 114, 130, 167, 174 })
            Specs[glowId] = new ResourceSpec(glowId, "glowstick", false, 1f, glowCol, NavMarkerOption.ConsumableTitleDistance, glowName, glowColorHex);
    }

    private static void Add(ConfigFile config, uint id, string iconKey, string cfgKey, string defaultName, bool isPack, float divisor, string defaultHex, NavMarkerOption fallback)
    {
        var section = isPack ? "Pack Names" : "Item Names";
        var nameEntry = config.Bind(section, cfgKey, defaultName, $"Display name for {cfgKey}.");
        var colorEntry = config.Bind("Colors", cfgKey, defaultHex, $"Hex color for {cfgKey}.");
        if (!ColorUtility.TryParseHtmlString(defaultHex, out var col)) col = Color.white;
        Specs[id] = new ResourceSpec(id, iconKey, isPack, divisor, col, fallback, nameEntry, colorEntry);
    }

    internal static bool TryGet(uint itemId, out ResourceSpec spec) => Specs.TryGetValue(itemId, out spec!);

    internal static Sprite? GetSprite(string iconKey)
    {
        if (SpriteCache.TryGetValue(iconKey, out var cached))
            return cached;

        Sprite? sprite = null;
        string path = Path.Combine(_iconFolder, iconKey + ".png");
        if (File.Exists(path))
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                if (ImageConversion.LoadImage(tex, bytes, markNonReadable: true))
                {
                    tex.filterMode = FilterMode.Bilinear;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    sprite.hideFlags = HideFlags.HideAndDontSave;
                }
                else
                {
                    UnityEngine.Object.Destroy(tex);
                }
            }
            catch
            {
                sprite = null;
            }
        }

        SpriteCache[iconKey] = sprite;
        return sprite;
    }
}
