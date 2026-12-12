using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Enemies;
using HarmonyLib;
using Player;
using UnityEngine;

namespace CleanPingEverything;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BasePlugin
{
    public const string PluginGuid = "Local.CleanPingEverything";
    public const string PluginName = "Clean Ping Everything";
    public const string PluginVersion = "1.0.0";

    internal static ManualLogSource Logger { get; private set; } = null!;
    internal static ConfigEntry<bool> Enabled { get; private set; } = null!;
    internal static ConfigEntry<float> MaxSurfacePingDistance { get; private set; } = null!;
    internal static ConfigEntry<bool> AllowSleepingEnemyPing { get; private set; } = null!;
    internal static ConfigEntry<float> SleepingEnemyMaxDistance { get; private set; } = null!;
    internal static ConfigEntry<float> PingCooldown { get; private set; } = null!;

    private Harmony? _harmony;

    public override void Load()
    {
        Logger = Log;

        Enabled = Config.Bind("General", "Enabled", true,
            "Allow Middle-Mouse pinging any surface (walls, floors, doors, chokepoints) and close-range sleeping enemies.");
        MaxSurfacePingDistance = Config.Bind("Ranges", "MaxSurfacePingDistance", 85f,
            new ConfigDescription("Maximum distance (meters) to ping walls, floors, and world geometry.", new AcceptableValueRange<float>(10f, 200f)));
        AllowSleepingEnemyPing = Config.Bind("Enemies", "AllowSleepingEnemyPing", true,
            "Allow Middle-Mouse pinging visible sleeping enemies at close range (never marks awake or shadow enemies).");
        SleepingEnemyMaxDistance = Config.Bind("Enemies", "SleepingEnemyMaxDistance", 12f,
            new ConfigDescription("Maximum distance (meters) to ping a sleeping enemy.", new AcceptableValueRange<float>(3f, 30f)));
        PingCooldown = Config.Bind("General", "PingCooldown", 0.35f,
            new ConfigDescription("Minimum seconds between custom fallback pings.", new AcceptableValueRange<float>(0.1f, 2.0f)));

        _harmony = new Harmony(PluginGuid);
        _harmony.PatchAll(typeof(PingPatches));
        Logger.LogInfo($"{PluginName} v{PluginVersion} loaded.");
    }
}

/// <summary>
/// Non-destructive Prefix + Postfix on LocalPlayerAgent.UpdateGlobalInput:
/// Never overrides vanilla input handling (so Communication Menu, Map, Pause, and vanilla ping targets always work normally).
/// Only casts a single ray on the exact frame Middle Mouse is pressed in FPS mode AND vanilla did not already consume the ping.
/// </summary>
internal static class PingPatches
{
    private static bool _pingPressedThisFrame;
    private static float _pingTimerBefore;
    private static float _nextCustomPingTime;

    [HarmonyPatch(typeof(LocalPlayerAgent), nameof(LocalPlayerAgent.UpdateGlobalInput))]
    [HarmonyPrefix]
    private static void UpdateGlobalInputPrefix(LocalPlayerAgent __instance)
    {
        _pingPressedThisFrame = false;
        if (!Plugin.Enabled.Value || __instance == null) return;
        if (FocusStateManager.CurrentState != eFocusState.FPS) return;
        if (!InputMapper.GetButtonDown.Invoke(InputAction.NavMarkerPing, __instance.InputFilter)) return;

        _pingPressedThisFrame = true;
        _pingTimerBefore = __instance.m_pingAgainTimer;
    }

    [HarmonyPatch(typeof(LocalPlayerAgent), nameof(LocalPlayerAgent.UpdateGlobalInput))]
    [HarmonyPostfix]
    private static void UpdateGlobalInputPostfix(LocalPlayerAgent __instance)
    {
        if (!_pingPressedThisFrame || __instance == null) return;
        _pingPressedThisFrame = false;

        // If vanilla GTFO already pinged a standard target (door, terminal, locker, box, objective), do not double-ping.
        if (__instance.m_pingAgainTimer > _pingTimerBefore + 0.01f) return;

        float now = Clock.Time;
        if (now < _nextCustomPingTime) return;

        var cam = __instance.FPSCamera;
        if (cam == null || cam.WasCollected) return;

        Vector3 origin = __instance.CamPos;
        Vector3 dir = cam.Forward;
        float maxDist = Plugin.MaxSurfacePingDistance.Value;

        if (!Physics.Raycast(origin, dir, out RaycastHit hit, maxDist, LayerManager.MASK_BULLETWEAPON_RAY))
            return;

        eNavMarkerStyle style = eNavMarkerStyle.PlayerPingLookat;
        var col = hit.collider;
        if (col != null)
        {
            var enemy = col.GetComponentInParent<EnemyAgent>();
            if (enemy != null && !enemy.WasCollected)
            {
                if (!CanPingEnemy(enemy, hit.distance))
                    return;
                style = eNavMarkerStyle.PlayerPingEnemy;
            }
        }

        _nextCustomPingTime = now + Plugin.PingCooldown.Value;
        __instance.m_pingPos = hit.point;
        __instance.m_pingAgainTimer = now + Plugin.PingCooldown.Value;
        GuiManager.AttemptSetPlayerPingStatus(__instance, true, hit.point, style);

        var crosshair = GuiManager.CrosshairLayer;
        if (crosshair != null && !crosshair.WasCollected)
            crosshair.PopAngryPingIndicator();
    }

    private static bool CanPingEnemy(EnemyAgent enemy, float distance)
    {
        if (!Plugin.AllowSleepingEnemyPing.Value) return false;
        if (distance > Plugin.SleepingEnemyMaxDistance.Value) return false;
        if (!enemy.Alive) return false;

        var loco = enemy.Locomotion;
        if (loco == null || loco.CurrentStateEnum != ES_StateEnum.Hibernate) return false;

        // Preserve fair balance: never allow pinging invisible/shadow enemies.
        var data = enemy.EnemyData;
        if (data != null && !string.IsNullOrEmpty(data.name) &&
            data.name.Contains("Shadow", StringComparison.OrdinalIgnoreCase))
            return false;

        return true;
    }
}
