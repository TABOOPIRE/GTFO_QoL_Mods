using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace CleanResourceMarker;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BasePlugin
{
    public const string PluginGuid = "Local.CleanResourceMarker";
    public const string PluginName = "Clean Resource Marker";
    public const string PluginVersion = "1.0.0";

    internal static ManualLogSource Logger { get; private set; } = null!;
    internal static string PluginFolder { get; private set; } = "";

    internal static ConfigEntry<bool> Enabled { get; private set; } = null!;
    internal static ConfigEntry<float> AdsFadeFactor { get; private set; } = null!;
    internal static ConfigEntry<float> PackDisplayRange { get; private set; } = null!;
    internal static ConfigEntry<float> ConsumableDisplayRange { get; private set; } = null!;
    internal static ConfigEntry<float> PingBoostRadius { get; private set; } = null!;
    internal static ConfigEntry<float> PingBoostDuration { get; private set; } = null!;
    internal static ConfigEntry<float> PingBoostRange { get; private set; } = null!;
    internal static ConfigEntry<float> IconScale { get; private set; } = null!;

    private Harmony? _harmony;

    public override void Load()
    {
        Logger = Log;
        PluginFolder = Path.GetDirectoryName(typeof(Plugin).Assembly.Location) ?? "";

        Enabled = Config.Bind("General", "Enabled", true,
            "Enable lightweight event-driven resource markers for discovered packs and consumables.");
        AdsFadeFactor = Config.Bind("Visuals", "AdsFadeFactor", 0.45f,
            new ConfigDescription("Opacity multiplier when aiming down sights (0.0 = hidden while ADS, 1.0 = no fade).", new AcceptableValueRange<float>(0f, 1f)));
        IconScale = Config.Bind("Visuals", "IconScale", 1.0f,
            new ConfigDescription("Scale multiplier of resource icons relative to GTFO's native NavMarker icon size.", new AcceptableValueRange<float>(0.4f, 2.0f)));

        PackDisplayRange = Config.Bind("Ranges", "PackDisplayRange", 40f,
            new ConfigDescription("Normal display distance (meters) for discovered Resource Packs (Ammo/Med/Tool/Disinfection).", new AcceptableValueRange<float>(10f, 100f)));
        ConsumableDisplayRange = Config.Bind("Ranges", "ConsumableDisplayRange", 12f,
            new ConfigDescription("Normal display distance (meters) for discovered Consumables (Mines/C-Foam/Syringes/Glowsticks/etc.).", new AcceptableValueRange<float>(4f, 60f)));
        PingBoostRadius = Config.Bind("Ping Boost", "PingBoostRadius", 14f,
            new ConfigDescription("Resources within this radius (meters) of a Middle-Mouse ping become visible from far away.", new AcceptableValueRange<float>(3f, 35f)));
        PingBoostDuration = Config.Bind("Ping Boost", "PingBoostDuration", 25f,
            new ConfigDescription("How many seconds ping-boosted resources stay visible at long range.", new AcceptableValueRange<float>(5f, 90f)));
        PingBoostRange = Config.Bind("Ping Boost", "PingBoostRange", 85f,
            new ConfigDescription("Maximum display distance (meters) while a resource is ping-boosted.", new AcceptableValueRange<float>(30f, 200f)));

        ResourceCatalog.Initialize(Config, Path.Combine(PluginFolder, "icons"));

        AddComponent<ResourceMarkerBehaviour>();

        _harmony = new Harmony(PluginGuid);
        _harmony.PatchAll(typeof(ResourcePatches));
        Logger.LogInfo($"{PluginName} v{PluginVersion} loaded ({ResourceCatalog.Count} tracked item IDs, event-driven zero-SphereCastAll).");
    }
}
