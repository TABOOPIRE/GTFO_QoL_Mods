using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using GameData;
using Player;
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
    private static readonly Dictionary<string, ResourceSpec> ByIconKey = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Sprite?> SpriteCache = new();
    private static string _iconFolder = "";

    internal static int Count => Specs.Count;

    internal static void Initialize(ConfigFile config, string iconFolder)
    {
        _iconFolder = iconFolder;
        Specs.Clear();
        ByIconKey.Clear();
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

        // Glowsticks (all known vanilla persistentIDs share one config entry & HoloHUD emerald tint)
        var glowName = config.Bind("Item Names", "Glow Stick", "GLOWSTICK", "Display name for Glow Sticks.");
        var glowColorHex = config.Bind("Colors", "Glow Stick", "#42E695", "Hex color for Glow Sticks.");
        ColorUtility.TryParseHtmlString("#42E695", out var glowCol);
        ResourceSpec? glowSpec = null;
        foreach (uint glowId in new uint[] { 114, 130, 167, 174 })
        {
            var sp = new ResourceSpec(glowId, "glowstick", false, 1f, glowCol, NavMarkerOption.ConsumableTitleDistance, glowName, glowColorHex);
            Specs[glowId] = sp;
            glowSpec ??= sp;
        }
        if (glowSpec != null) ByIconKey["glowstick"] = glowSpec;
    }

    private static void Add(ConfigFile config, uint id, string iconKey, string cfgKey, string defaultName, bool isPack, float divisor, string defaultHex, NavMarkerOption fallback)
    {
        var section = isPack ? "Pack Names" : "Item Names";
        var nameEntry = config.Bind(section, cfgKey, defaultName, $"Display name for {cfgKey}.");
        var colorEntry = config.Bind("Colors", cfgKey, defaultHex, $"Hex color for {cfgKey}.");
        if (!ColorUtility.TryParseHtmlString(defaultHex, out var col)) col = Color.white;
        var spec = new ResourceSpec(id, iconKey, isPack, divisor, col, fallback, nameEntry, colorEntry);
        Specs[id] = spec;
        ByIconKey[iconKey] = spec;
    }

    internal static bool TryGet(ItemDataBlock block, out ResourceSpec spec)
    {
        uint id = block.persistentID;
        if (Specs.TryGetValue(id, out spec!))
            return true;

        // Fallback for R7/R8 variant IDs or custom rundown consumables/packs (cached on first hit!)
        var slot = block.inventorySlot;
        if (slot != InventorySlot.ResourcePack && slot != InventorySlot.Consumable)
            return false;

        string haystack = $"{block.publicName} {block.terminalItemShortName} {block.name}".ToLowerInvariant();
        string? iconKey = MatchFallbackIconKey(haystack, slot);
        if (iconKey != null && ByIconKey.TryGetValue(iconKey, out var matched))
        {
            Specs[id] = matched;
            spec = matched;
            return true;
        }

        return false;
    }

    private static string? MatchFallbackIconKey(string text, InventorySlot slot)
    {
        if (slot == InventorySlot.ResourcePack)
        {
            if (text.Contains("ammo") || text.Contains("彈藥") || text.Contains("弹药")) return "ammo";
            if (text.Contains("medi") || text.Contains("med") || text.Contains("醫療") || text.Contains("医疗")) return "med";
            if (text.Contains("tool") || text.Contains("工具")) return "tool";
            if (text.Contains("disinfect") || text.Contains("消毒")) return "disinfection";
            return null;
        }

        if (text.Contains("glow") || text.Contains("stick") || text.Contains("螢光") || text.Contains("荧光")) return "glowstick";
        if (text.Contains("c-foam") || text.Contains("cfoam") || text.Contains("glue") || text.Contains("泡棉") || text.Contains("泡沫"))
            return text.Contains("mine") || text.Contains("雷") ? "cfoam_mine" : "cfoam_grenade";
        if (text.Contains("mine") || text.Contains("tripmine") || text.Contains("地雷")) return "explosive_mine";
        if (text.Contains("fog") || text.Contains("repel") || text.Contains("驅霧") || text.Contains("驱雾")) return "fog_repeller";
        if (text.Contains("melter") || text.Contains("lock") || text.Contains("開鎖") || text.Contains("开锁")) return "lock_melter";
        if (text.Contains("iix") || text.Contains("yellow") || text.Contains("aggress")) return "syringe_yellow";
        if (text.Contains("i2") || text.Contains("syringe") || text.Contains("針") || text.Contains("针")) return "syringe_red";
        if (text.Contains("flash") || text.Contains("light") || text.Contains("手電") || text.Contains("手电")) return "flashlight";
        return null;
    }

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
