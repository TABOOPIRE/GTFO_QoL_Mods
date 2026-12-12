using AK;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace CleanSentryPlacement;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BasePlugin
{
    public const string PluginGuid = "Local.CleanSentryPlacement";
    public const string PluginName = "Clean Sentry Placement";
    public const string PluginVersion = "1.0.0";

    internal static ManualLogSource Logger { get; private set; } = null!;
    internal static ConfigEntry<bool> Enabled { get; private set; } = null!;
    internal static ConfigEntry<bool> AllowAnySurface { get; private set; } = null!;
    internal static ConfigEntry<float> MaxSurfaceAngle { get; private set; } = null!;
    internal static ConfigEntry<float> PlacementRange { get; private set; } = null!;
    internal static ConfigEntry<float> PickupHitboxScale { get; private set; } = null!;

    private Harmony? _harmony;

    public override void Load()
    {
        Logger = Log;

        Enabled = Config.Bind("General", "Enabled", true,
            "Allow placing Sentry Guns on stairs, crates, ledges, walls, and uneven surfaces without ugly debug wireframes.");
        AllowAnySurface = Config.Bind("Placement", "AllowAnySurface", true,
            "Allow placing Sentry Guns on any solid surface including walls and ceilings. Set to false to limit by MaxSurfaceAngle.");
        MaxSurfaceAngle = Config.Bind("Placement", "MaxSurfaceAngle", 60f,
            new ConfigDescription("Maximum surface tilt angle in degrees from flat ground when AllowAnySurface is false.", new AcceptableValueRange<float>(15f, 180f)));
        PlacementRange = Config.Bind("Placement", "PlacementRange", 3.2f,
            new ConfigDescription("Maximum reach distance (meters) for placing a Sentry Gun.", new AcceptableValueRange<float>(1.5f, 6.0f)));
        PickupHitboxScale = Config.Bind("Pickup", "PickupHitboxScale", 1.6f,
            new ConfigDescription("Scale multiplier for placed Sentry Gun pickup hitbox so wall/ledge sentries are always easy to retrieve.", new AcceptableValueRange<float>(1.0f, 3.0f)));

        _harmony = new Harmony(PluginGuid);
        _harmony.PatchAll(typeof(SentryPlacementPatches));
        Logger.LogInfo($"{PluginName} v{PluginVersion} loaded.");
    }
}

internal static class SentryPlacementPatches
{
    private static bool _hasCustomPlacement;
    private static Vector3 _lastPlacePos;
    private static Quaternion _lastPlaceRot = Quaternion.identity;

    [HarmonyPatch(typeof(SentryGunFirstPerson), nameof(SentryGunFirstPerson.CheckCanPlace))]
    [HarmonyPrefix]
    private static bool CheckCanPlacePrefix(SentryGunFirstPerson __instance, ref bool __result)
    {
        if (!Plugin.Enabled.Value || __instance == null) return true;

        var owner = __instance.Owner;
        if (owner == null || owner.WasCollected) return true;
        var cam = owner.FPSCamera;
        if (cam == null || cam.WasCollected) return true;

        Vector3 camPos = cam.Position;
        Vector3 camForward = cam.Forward;
        bool prevCanPlace = __instance.m_lastCanPlace;

        bool hasHit = Physics.Raycast(camPos, camForward, out RaycastHit hit, Plugin.PlacementRange.Value, LayerManager.MASK_TRIPMINE_CAMERARAY);
        bool canPlace = false;
        Quaternion placeRot = __instance.m_cameraLookRot;

        if (hasHit)
        {
            Vector3 normal = hit.normal.normalized;
            float surfaceAngle = Vector3.Angle(Vector3.up, normal);
            bool angleOk = Plugin.AllowAnySurface.Value || surfaceAngle <= Plugin.MaxSurfaceAngle.Value;

            // Only treat an intermediate blocker strictly between the player (>0.25m out) and target surface (-0.07m) as blocked,
            // so the player's own collider and the target floor/wall never cause false-positive blocks.
            bool blocked = false;
            float checkDist = hit.distance - 0.32f;
            if (checkDist > 0.05f)
                blocked = Physics.Raycast(camPos + camForward * 0.25f, camForward, checkDist, LayerManager.MASK_TRIPMINE_PLACEMENT_BLOCKERS);

            canPlace = angleOk && !blocked;

            // Keep flat floors strictly level; align slopes/walls/ceilings cleanly flush to the surface normal.
            Vector3 up = normal.y > 0.94f ? Vector3.up : normal;
            Vector3 projectedForward = Vector3.ProjectOnPlane(camForward, up);
            if (projectedForward.sqrMagnitude < 0.0004f)
                projectedForward = Vector3.ProjectOnPlane(cam.transform.up, up);
            if (projectedForward.sqrMagnitude < 0.0004f)
                projectedForward = Vector3.Cross(up, Vector3.right);
            placeRot = Quaternion.LookRotation(projectedForward.normalized, up);

            __instance.m_hasRayHit = true;
            __instance.m_lastRayHit = hit;
            __instance.m_placePos = hit.point;
            __instance.m_cameraLookRot = placeRot;

            _hasCustomPlacement = canPlace;
            _lastPlacePos = hit.point;
            _lastPlaceRot = placeRot;
        }
        else
        {
            __instance.m_hasRayHit = false;
            _hasCustomPlacement = false;
        }

        __instance.m_lastCanPlace = canPlace;
        __result = canPlace;

        var indicator = __instance.m_placementIndicator;
        if (indicator != null && !indicator.WasCollected)
        {
            indicator.SetVisible(hasHit);
            if (hasHit)
            {
                var t = indicator.transform;
                t.position = hit.point;
                t.rotation = placeRot;
                indicator.SetPlacementEnabled(canPlace);
            }
        }

        if (canPlace != prevCanPlace && __instance.Sound != null)
        {
            __instance.Sound.UpdatePosition(hasHit ? hit.point : camPos);
            __instance.Sound.Post(canPlace ? EVENTS.DEPLOYER_BEEP_TARGET_ACQUIRED : EVENTS.DEPLOYER_BEEP_TARGET_LOST, true);
        }

        return false;
    }

    [HarmonyPatch(typeof(SentryGunFirstPerson), nameof(SentryGunFirstPerson.PlaceOnGround))]
    [HarmonyPrefix]
    private static void PlaceOnGroundPrefix(SentryGunFirstPerson __instance)
    {
        if (!Plugin.Enabled.Value || !_hasCustomPlacement || __instance == null) return;
        __instance.m_placePos = _lastPlacePos;
        __instance.m_cameraLookRot = _lastPlaceRot;
    }

    [HarmonyPatch(typeof(SentryGunInstance), nameof(SentryGunInstance.Setup))]
    [HarmonyPostfix]
    private static void SentrySetupPostfix(SentryGunInstance __instance)
    {
        if (!Plugin.Enabled.Value || __instance == null || __instance.WasCollected) return;
        float scale = Plugin.PickupHitboxScale.Value;
        if (scale <= 1.01f) return;

        var interact = __instance.m_interactPickup;
        if (interact == null || interact.WasCollected) return;

        var col = interact.m_colliderToOwn;
        if (col != null && !col.WasCollected)
            col.transform.localScale *= scale;
        else
            interact.transform.localScale *= scale;
    }
}
