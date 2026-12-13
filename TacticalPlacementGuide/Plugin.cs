using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace TacticalPlacementGuide;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BasePlugin
{
    public const string PluginGuid = "Local.TacticalPlacementGuide";
    public const string PluginName = "Tactical Placement Guide";
    public const string PluginVersion = "1.1.0";

    internal static ManualLogSource Logger { get; private set; } = null!;
    internal static ConfigEntry<bool> Enabled { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowMineGuide { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowSentryGuide { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowBotSentryGuide { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowWhenInvalid { get; private set; } = null!;
    internal static ConfigEntry<bool> UseTrueSentryStats { get; private set; } = null!;
    internal static ConfigEntry<float> BeamWidth { get; private set; } = null!;
    internal static ConfigEntry<float> MineMaxRange { get; private set; } = null!;
    internal static ConfigEntry<float> SentryMaxRange { get; private set; } = null!;
    internal static ConfigEntry<float> SentryConeHalfAngle { get; private set; } = null!;
    internal static ConfigEntry<float> SentryArcRange { get; private set; } = null!;
    internal static ConfigEntry<string> ValidColorHex { get; private set; } = null!;
    internal static ConfigEntry<string> InvalidColorHex { get; private set; } = null!;

    internal static Color ValidColor { get; private set; } = new(0.10f, 0.95f, 0.78f, 0.90f);
    internal static Color InvalidColor { get; private set; } = new(1.00f, 0.28f, 0.28f, 0.55f);

    private Harmony? _harmony;

    public override void Load()
    {
        Logger = Log;

        Enabled = Config.Bind("General", "Enabled", true,
            "Enable sleek holographic placement guides for mines and sentry guns.");
        ShowMineGuide = Config.Bind("Guides", "ShowMineGuide", true,
            "Show laser trajectory beam and wall impact ring when placing Explosive or C-Foam Trip Mines.");
        ShowSentryGuide = Config.Bind("Guides", "ShowSentryGuide", true,
            "Show center sightline and detection cone wedge when placing a Sentry Gun.");
        ShowBotSentryGuide = Config.Bind("Guides", "ShowBotSentryGuide", true,
            "Also show the sentry detection wedge when using the Bot Command placement indicator.");
        ShowWhenInvalid = Config.Bind("Guides", "ShowWhenInvalid", true,
            "Show a muted red guide when aiming at an invalid placement surface.");

        BeamWidth = Config.Bind("Visuals", "BeamWidth", 0.014f,
            new ConfigDescription("Core thickness of holographic guide lines in meters.", new AcceptableValueRange<float>(0.005f, 0.04f)));
        MineMaxRange = Config.Bind("Ranges", "MineMaxRange", 15f,
            new ConfigDescription("Maximum laser preview length for Trip Mines (stops early at walls).", new AcceptableValueRange<float>(3f, 30f)));
        UseTrueSentryStats = Config.Bind("Ranges", "UseTrueSentryStats", true,
            "Automatically read each Sentry Gun's true detection range and cone angle from GTFO ArchetypeDataBlock (Sniper 50m/±20°, Burst & HEL Auto 25m/±30°, Shotgun 10m/±40°, plus custom rundown sentries). Set false to use the manual fallback values below.");
        SentryMaxRange = Config.Bind("Ranges", "SentryMaxRange", 25f,
            new ConfigDescription("Manual fallback center sightline length when UseTrueSentryStats is false.", new AcceptableValueRange<float>(5f, 80f)));
        SentryArcRange = Config.Bind("Ranges", "SentryArcRange", 25f,
            new ConfigDescription("Manual fallback detection wedge length when UseTrueSentryStats is false.", new AcceptableValueRange<float>(2f, 80f)));
        SentryConeHalfAngle = Config.Bind("Ranges", "SentryConeHalfAngle", 30f,
            new ConfigDescription("Manual fallback half-angle in degrees when UseTrueSentryStats is false.", new AcceptableValueRange<float>(5f, 180f)));

        ValidColorHex = Config.Bind("Colors", "ValidColor", "#1AF2C7",
            "Hex color for valid placement guides (default GTFO tactical cyan-emerald).");
        InvalidColorHex = Config.Bind("Colors", "InvalidColor", "#FF4747",
            "Hex color for invalid placement guides.");

        RefreshColors();
        ValidColorHex.SettingChanged += (_, _) => RefreshColors();
        InvalidColorHex.SettingChanged += (_, _) => RefreshColors();

        AddComponent<GuideCleanerBehaviour>();

        _harmony = new Harmony(PluginGuid);
        _harmony.PatchAll(typeof(PlacementPatches));
        Logger.LogInfo($"{PluginName} v{PluginVersion} loaded.");
    }

    private static void RefreshColors()
    {
        if (ColorUtility.TryParseHtmlString(ValidColorHex.Value, out var valid))
            ValidColor = new Color(valid.r, valid.g, valid.b, 0.90f);
        if (ColorUtility.TryParseHtmlString(InvalidColorHex.Value, out var invalid))
            InvalidColor = new Color(invalid.r, invalid.g, invalid.b, 0.55f);
    }
}
