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
    public const string PluginVersion = "1.2.1";

    internal static ManualLogSource Logger { get; private set; } = null!;
    internal static ConfigEntry<bool> Enabled { get; private set; } = null!;
    internal static ConfigEntry<string> LanguageOverride { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowMineGuide { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowMineBlastGuide { get; private set; } = null!;
    internal static ConfigEntry<bool> WarnMineNearWeakDoor { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowSentryGuide { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowBotSentryGuide { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowDeployedSentries { get; private set; } = null!;
    internal static ConfigEntry<float> DeployedSentryRadius { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowRangeRings { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowOptimalRangeArc { get; private set; } = null!;
    internal static ConfigEntry<float> RangeRingInterval { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowVerticalPitch { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowTacticalReadout { get; private set; } = null!;
    internal static ConfigEntry<bool> ShowWhenInvalid { get; private set; } = null!;
    internal static ConfigEntry<bool> UseTrueSentryStats { get; private set; } = null!;
    internal static ConfigEntry<float> BeamWidth { get; private set; } = null!;
    internal static ConfigEntry<float> MineMaxRange { get; private set; } = null!;
    internal static ConfigEntry<float> SentryMaxRange { get; private set; } = null!;
    internal static ConfigEntry<float> SentryConeHalfAngle { get; private set; } = null!;
    internal static ConfigEntry<float> SentryArcRange { get; private set; } = null!;
    internal static ConfigEntry<string> ValidColorHex { get; private set; } = null!;
    internal static ConfigEntry<string> InvalidColorHex { get; private set; } = null!;
    internal static ConfigEntry<string> FoamMineColorHex { get; private set; } = null!;
    internal static ConfigEntry<string> DoorWarnColorHex { get; private set; } = null!;
    internal static ConfigEntry<string> DeployedSentryColorHex { get; private set; } = null!;

    internal static Color ValidColor { get; private set; } = new(0.10f, 0.95f, 0.78f, 0.90f);
    internal static Color InvalidColor { get; private set; } = new(1.00f, 0.28f, 0.28f, 0.55f);
    internal static Color FoamMineColor { get; private set; } = new(0.32f, 0.83f, 1.00f, 0.90f);
    internal static Color DoorWarnColor { get; private set; } = new(1.00f, 0.60f, 0.18f, 0.92f);
    internal static Color DeployedSentryColor { get; private set; } = new(0.95f, 0.78f, 0.32f, 0.34f);

    private Harmony? _harmony;

    public override void Load()
    {
        Logger = Log;

        Enabled = Config.Bind("General", "Enabled", true,
            "Enable sleek holographic placement guides for mines and sentry guns.");
        LanguageOverride = Config.Bind("General", "Language", "Auto",
            "Readout language: Auto (follows GTFO client language), ZH-TW (Traditional Chinese), ZH-CN (Simplified Chinese), or EN (English).");
        ShowMineGuide = Config.Bind("Guides", "ShowMineGuide", true,
            "Show laser trajectory beam and wall impact ring when placing Explosive or C-Foam Trip Mines.");
        ShowMineBlastGuide = Config.Bind("Guides", "ShowMineBlastGuide", true,
            "Show forward blast cone / C-Foam coverage indicator on trip mines.");
        WarnMineNearWeakDoor = Config.Bind("Guides", "WarnMineNearWeakDoor", true,
            "Highlight explosive trip mines in amber with a warning tag if placed near or aimed into a destructible weak door.");
        ShowSentryGuide = Config.Bind("Guides", "ShowSentryGuide", true,
            "Show center sightline and detection cone wedge when placing a Sentry Gun.");
        ShowBotSentryGuide = Config.Bind("Guides", "ShowBotSentryGuide", true,
            "Also show the sentry detection wedge when using the Bot Command placement indicator.");
        ShowDeployedSentries = Config.Bind("Guides", "ShowDeployedSentries", true,
            "While holding a Sentry Gun to place, faintly overlay already-deployed nearby sentries' detection cones for crossfire alignment.");
        DeployedSentryRadius = Config.Bind("Guides", "DeployedSentryRadius", 35f,
            new ConfigDescription("Maximum distance (meters) to overlay nearby deployed sentries while placing a new one.", new AcceptableValueRange<float>(10f, 80f)));
        ShowRangeRings = Config.Bind("Guides", "ShowRangeRings", true,
            "Show subtle concentric distance tick arcs inside the sentry detection cone.");
        ShowOptimalRangeArc = Config.Bind("Guides", "ShowOptimalRangeArc", true,
            "Show an accented inner arc at the sentry's true full-damage range (ArchetypeDataBlock.DamageFalloff.x).");
        RangeRingInterval = Config.Bind("Guides", "RangeRingInterval", 10f,
            new ConfigDescription("Distance spacing in meters between concentric sentry range tick arcs.", new AcceptableValueRange<float>(5f, 25f)));
        ShowVerticalPitch = Config.Bind("Guides", "ShowVerticalPitch", true,
            "Show subtle upper/lower vertical pitch sightlines on Sentry Guns (ideal for stairs, catwalks, and wall placements).");
        ShowTacticalReadout = Config.Bind("Guides", "ShowTacticalReadout", true,
            "Show a compact floating holographic telemetry label (sentry type, range, angle, LOS, mine length, door warning) while placing.");
        ShowWhenInvalid = Config.Bind("Guides", "ShowWhenInvalid", true,
            "Show a muted red guide when aiming at an invalid placement surface.");

        BeamWidth = Config.Bind("Visuals", "BeamWidth", 0.014f,
            new ConfigDescription("Core thickness of holographic guide lines in meters.", new AcceptableValueRange<float>(0.005f, 0.04f)));
        MineMaxRange = Config.Bind("Ranges", "MineMaxRange", 15f,
            new ConfigDescription("Maximum laser preview length for Trip Mines (stops early at walls).", new AcceptableValueRange<float>(3f, 30f)));
        UseTrueSentryStats = Config.Bind("Ranges", "UseTrueSentryStats", true,
            "Automatically read each Sentry Gun's true detection range, cone angle, and full-damage falloff from GTFO ArchetypeDataBlock.");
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
        FoamMineColorHex = Config.Bind("Colors", "FoamMineColor", "#52D4FF",
            "Hex color for C-Foam Trip Mines.");
        DoorWarnColorHex = Config.Bind("Colors", "DoorWarnColor", "#FF9A2E",
            "Hex color for explosive mines positioned dangerously close to a destructible weak door.");
        DeployedSentryColorHex = Config.Bind("Colors", "DeployedSentryColor", "#F2C752",
            "Hex color for nearby already-deployed teammate/own sentry crossfire overlays.");

        RefreshColors();
        ValidColorHex.SettingChanged += (_, _) => RefreshColors();
        InvalidColorHex.SettingChanged += (_, _) => RefreshColors();
        FoamMineColorHex.SettingChanged += (_, _) => RefreshColors();
        DoorWarnColorHex.SettingChanged += (_, _) => RefreshColors();
        DeployedSentryColorHex.SettingChanged += (_, _) => RefreshColors();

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
        if (ColorUtility.TryParseHtmlString(FoamMineColorHex.Value, out var foam))
            FoamMineColor = new Color(foam.r, foam.g, foam.b, 0.90f);
        if (ColorUtility.TryParseHtmlString(DoorWarnColorHex.Value, out var warn))
            DoorWarnColor = new Color(warn.r, warn.g, warn.b, 0.92f);
        if (ColorUtility.TryParseHtmlString(DeployedSentryColorHex.Value, out var dep))
            DeployedSentryColor = new Color(dep.r, dep.g, dep.b, 0.34f);
    }
}
