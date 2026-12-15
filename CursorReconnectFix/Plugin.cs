using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace CursorReconnectFix;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BasePlugin
{
    public const string PluginGuid = "Local.CursorReconnectFix";
    public const string PluginName = "Cursor Reconnect Fix";
    public const string PluginVersion = "1.0.1";

    internal static ManualLogSource Logger { get; private set; } = null!;
    internal static ConfigEntry<bool> Enabled { get; private set; } = null!;
    internal static ConfigEntry<bool> AutoFixOnDeviceChange { get; private set; } = null!;
    internal static ConfigEntry<bool> AutoFixStuckCenterCursor { get; private set; } = null!;
    internal static ConfigEntry<KeyCode> ManualFixHotkey { get; private set; } = null!;
    internal static ConfigEntry<bool> LogFixes { get; private set; } = null!;

    public override void Load()
    {
        Logger = Log;

        Enabled = Config.Bind("General", "Enabled", true,
            "Enable automatic and manual stuck Windows cursor recovery in GTFO.");
        AutoFixOnDeviceChange = Config.Bind("Detection", "AutoFixOnDeviceChange", true,
            "Detect USB/wireless/hub mouse disconnects and reconnects (via read-only Raw Input device enumeration) and automatically re-hide a stuck OS cursor.");
        AutoFixStuckCenterCursor = Config.Bind("Detection", "AutoFixStuckCenterCursor", true,
            "Also detect an OS cursor stuck at the center of the screen while aiming in FPS mode (covers USB hub glitches, mouse overlays, and Alt+Tab focus bugs without interfering with Steam/Discord overlays).");
        ManualFixHotkey = Config.Bind("Controls", "ManualFixHotkey", KeyCode.None,
            "Optional hotkey to immediately force-resync and hide a stuck OS cursor while in FPS mode. Disabled (None) by default because automatic recovery handles reconnects & stuck cursors without keybindings.");
        LogFixes = Config.Bind("General", "LogFixes", true,
            "Write a short info line to BepInEx LogOutput.log whenever a stuck cursor is detected and fixed.");

        AddComponent<CursorFixBehaviour>();
        Logger.LogInfo($"{PluginName} v{PluginVersion} loaded (AutoDevice={AutoFixOnDeviceChange.Value}, AutoCenter={AutoFixStuckCenterCursor.Value}, Hotkey={ManualFixHotkey.Value}).");
    }
}
