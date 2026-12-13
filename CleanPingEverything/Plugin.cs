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
    public const string PluginVersion = "1.0.2";

    internal static ManualLogSource Logger { get; private set; } = null!;
    internal static ConfigEntry<bool> Enabled { get; private set; } = null!;
    internal static ConfigEntry<bool> PlayPingSound { get; private set; } = null!;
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
        PlayPingSound = Config.Bind("General", "PlayPingSound", true,
            "Play GTFO's native Wwise ping placement sound (PING_PLACED_GENERIC / PING_PLACED_SPECIFIC) on custom pings.");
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
/// Only casts a sorted non-trigger ray on the exact frame Middle Mouse is pressed in FPS mode AND vanilla did not already consume the ping.
/// </summary>
internal static class PingPatches
{
    private static bool _pingPressedThisFrame;
    private static float _pingTimerBefore;
    private static float _nextCustomPingUnscaledTime;

    [HarmonyPatch(typeof(LocalPlayerAgent), nameof(LocalPlayerAgent.UpdateGlobalInput))]
    [HarmonyPrefix]
    private static void UpdateGlobalInputPrefix(LocalPlayerAgent __instance)
    {
        _pingPressedThisFrame = false;
        if (!Plugin.Enabled.Value || __instance == null || __instance.WasCollected) return;
        if (!__instance.Alive) return;
        if (FocusStateManager.CurrentState != eFocusState.FPS) return;
        if (!InputMapper.GetButtonDown.Invoke(InputAction.NavMarkerPing, __instance.InputFilter)) return;

        _pingPressedThisFrame = true;
        _pingTimerBefore = __instance.m_pingAgainTimer;
    }

    [HarmonyPatch(typeof(LocalPlayerAgent), nameof(LocalPlayerAgent.UpdateGlobalInput))]
    [HarmonyPostfix]
    private static void UpdateGlobalInputPostfix(LocalPlayerAgent __instance)
    {
        if (!_pingPressedThisFrame || __instance == null || __instance.WasCollected) return;
        _pingPressedThisFrame = false;

        if (!__instance.Alive) return;

        // If vanilla GTFO already pinged a standard target (door, terminal, locker, box, objective), do not double-ping.
        if (__instance.m_pingAgainTimer > _pingTimerBefore + 0.01f) return;

        // Use Time.unscaledTime (never resets across expeditions / level restarts / checkpoints unlike Clock.Time!).
        float nowUnscaled = Time.unscaledTime;
        if (nowUnscaled < _nextCustomPingUnscaledTime) return;

        var cam = __instance.FPSCamera;
        if (cam == null || cam.WasCollected) return;

        Vector3 origin = cam.Position;
        Vector3 dir = cam.Forward;
        if (dir.sqrMagnitude < 0.0001f) return;
        dir.Normalize();

        float maxDist = Plugin.MaxSurfacePingDistance.Value;
        int mask = LayerManager.MASK_BULLETWEAPON_RAY | LayerManager.MASK_WORLD | LayerManager.MASK_DEFAULT;

        // Ignore invisible trigger volumes (bioscans, door triggers, fog volumes, ladders) and sort hits by distance.
        var hits = Physics.RaycastAll(origin, dir, maxDist, mask, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0)
            return;

        // Selection-sort indices by distance (small array, runs ONLY on the single frame Middle Mouse is clicked).
        int count = hits.Length;
        for (int i = 0; i < count - 1; i++)
        {
            int minIdx = i;
            float minD = hits[i].distance;
            for (int j = i + 1; j < count; j++)
            {
                if (hits[j].distance < minD)
                {
                    minD = hits[j].distance;
                    minIdx = j;
                }
            }
            if (minIdx != i)
            {
                var tmp = hits[i];
                hits[i] = hits[minIdx];
                hits[minIdx] = tmp;
            }
        }

        bool foundTarget = false;
        Vector3 pingPos = Vector3.zero;
        eNavMarkerStyle style = eNavMarkerStyle.PlayerPingLookat;

        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            if (hit.distance < 0.35f) continue;

            var col = hit.collider;
            if (col == null || col.WasCollected || col.isTrigger) continue;

            // Never let your own body or a teammate/bot standing near your crosshair block a ping.
            var player = col.GetComponentInParent<PlayerAgent>();
            if (player != null && !player.WasCollected)
                continue;

            var enemy = col.GetComponentInParent<EnemyAgent>();
            if (enemy != null && !enemy.WasCollected)
            {
                if (CanPingEnemy(enemy, hit.distance))
                {
                    pingPos = hit.point;
                    style = eNavMarkerStyle.PlayerPingEnemy;
                    foundTarget = true;
                    break;
                }

                // Un-pingable enemy (dead corpse, awake enemy, shadow enemy, or sleeper beyond range):
                // pass cleanly through to the world surface behind it instead of swallowing the ping!
                continue;
            }

            // Valid solid world geometry (wall, floor, door, crate, pillar, bridge, glass, stair).
            // Nudge 4cm off the surface along hit.normal so the 3D ping marker never clips into walls.
            pingPos = hit.point + hit.normal * 0.04f;
            style = eNavMarkerStyle.PlayerPingLookat;
            foundTarget = true;
            break;
        }

        if (!foundTarget)
            return;

        _nextCustomPingUnscaledTime = nowUnscaled + Plugin.PingCooldown.Value;
        __instance.m_pingPos = pingPos;
        __instance.m_pingAgainTimer = Clock.Time + Plugin.PingCooldown.Value;
        GuiManager.AttemptSetPlayerPingStatus(__instance, true, pingPos, style);

        var crosshair = GuiManager.CrosshairLayer;
        if (crosshair != null && !crosshair.WasCollected)
            crosshair.PopAngryPingIndicator();

        if (Plugin.PlayPingSound.Value)
        {
            uint soundEvent = style == eNavMarkerStyle.PlayerPingEnemy
                ? AK.EVENTS.PING_PLACED_SPECIFIC
                : AK.EVENTS.PING_PLACED_GENERIC;
            CellSound.Post(soundEvent);
        }
    }

    private static bool CanPingEnemy(EnemyAgent enemy, float distance)
    {
        if (!Plugin.AllowSleepingEnemyPing.Value) return false;
        if (distance > Plugin.SleepingEnemyMaxDistance.Value) return false;
        if (!enemy.Alive) return false;

        var loco = enemy.Locomotion;
        if (loco == null || loco.CurrentStateEnum != ES_StateEnum.Hibernate) return false;

        // Preserve fair balance: never allow pinging invisible/shadow enemies (native flag + name guard).
        if (enemy.RequireTagForDetection) return false;

        var data = enemy.EnemyData;
        if (data != null && !string.IsNullOrEmpty(data.name) &&
            data.name.Contains("Shadow", StringComparison.OrdinalIgnoreCase))
            return false;

        return true;
    }
}
