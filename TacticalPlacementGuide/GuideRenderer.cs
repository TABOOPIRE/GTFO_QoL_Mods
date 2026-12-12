using System;
using HarmonyLib;
using UnityEngine;

namespace TacticalPlacementGuide;

/// <summary>
/// Thin IL2CPP MonoBehaviour that automatically hides pooled guide renderers whenever
/// no placement update ran on the current frame (e.g. weapon switched, mine depleted, menu opened).
/// Zero work when idle.
/// </summary>
public sealed class GuideCleanerBehaviour : MonoBehaviour
{
    public GuideCleanerBehaviour(IntPtr ptr) : base(ptr) { }

    private void LateUpdate() => GuideRenderer.EndFrame();
}

/// <summary>
/// Zero-allocation pooled holographic LineRenderer guide for Trip Mines and Sentry Guns.
/// Replaces crude DebugDraw3D wireframes with crisp, wall-occluded tactical beams, impact rings, and detection wedges.
/// </summary>
internal static class GuideRenderer
{
    private const int RingSegments = 16;
    private const int ArcSegments = 14;
    private const float SentryMuzzleHeight = 0.52f;
    private const float MineOffsetFromSurface = 0.03f;

    private static GameObject? _root;
    private static Material? _material;
    private static LineRenderer? _centerLine;
    private static LineRenderer? _secondaryLine; // Mine impact ring OR Sentry cone wedge
    private static bool _visible;
    private static int _lastActiveFrame = -1;

    private static bool EnsureCreated()
    {
        if (_root != null && !_root.WasCollected && _centerLine != null && !_centerLine.WasCollected && _secondaryLine != null && !_secondaryLine.WasCollected)
            return true;

        var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("Unlit/Color");
        if (shader == null) return false;

        _material = new Material(shader);
        _material.hideFlags = HideFlags.HideAndDontSave;

        _root = new GameObject("TacticalPlacementGuide_Root");
        UnityEngine.Object.DontDestroyOnLoad(_root);
        _root.hideFlags = HideFlags.HideAndDontSave;

        _centerLine = CreateLine("TPG_Center", _root.transform);
        _secondaryLine = CreateLine("TPG_Secondary", _root.transform);
        _visible = false;
        return true;
    }

    private static LineRenderer CreateLine(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.hideFlags = HideFlags.HideAndDontSave;

        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.loop = false;
        lr.alignment = LineAlignment.View;
        lr.numCapVertices = 3;
        lr.numCornerVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.allowOcclusionWhenDynamic = false;
        lr.sharedMaterial = _material;
        lr.enabled = false;
        return lr;
    }

    internal static void DrawMine(Vector3 hitPoint, Vector3 hitNormal, bool canPlace)
    {
        if (!Plugin.Enabled.Value || !Plugin.ShowMineGuide.Value) return;
        if (!canPlace && !Plugin.ShowWhenInvalid.Value) return;
        if (!EnsureCreated()) return;

        Vector3 dir = hitNormal.normalized;
        Vector3 origin = hitPoint + dir * MineOffsetFromSurface;
        float maxLen = Plugin.MineMaxRange.Value;

        bool hitWall = Physics.Raycast(origin, dir, out RaycastHit endHit, maxLen, LayerManager.MASK_WORLD);
        Vector3 endPoint = hitWall ? endHit.point : origin + dir * maxLen;

        Color baseCol = canPlace ? Plugin.ValidColor : Plugin.InvalidColor;
        Color tailCol = new(baseCol.r, baseCol.g, baseCol.b, baseCol.a * (hitWall ? 0.65f : 0.08f));
        float w = Plugin.BeamWidth.Value;

        var center = _centerLine!;
        center.loop = false;
        center.positionCount = 2;
        center.SetPosition(0, origin);
        center.SetPosition(1, endPoint);
        center.startWidth = w;
        center.endWidth = w * 0.65f;
        center.startColor = baseCol;
        center.endColor = tailCol;
        center.enabled = true;

        // Crisp tactical ring on the impact surface (or subtle emitter base ring if open air).
        var ring = _secondaryLine!;
        Vector3 ringCenter = hitWall ? endHit.point + endHit.normal * 0.015f : origin;
        Vector3 ringNormal = hitWall ? endHit.normal : dir;
        float radius = hitWall ? 0.085f : 0.055f;
        BuildBasis(ringNormal, out Vector3 right, out Vector3 up);

        ring.loop = true;
        ring.positionCount = RingSegments;
        for (int i = 0; i < RingSegments; i++)
        {
            float rad = (i / (float)RingSegments) * Mathf.PI * 2f;
            Vector3 p = ringCenter + (right * Mathf.Cos(rad) + up * Mathf.Sin(rad)) * radius;
            ring.SetPosition(i, p);
        }
        ring.startWidth = w * 0.8f;
        ring.endWidth = w * 0.8f;
        Color ringCol = new(baseCol.r, baseCol.g, baseCol.b, baseCol.a * 0.85f);
        ring.startColor = ringCol;
        ring.endColor = ringCol;
        ring.enabled = true;

        _visible = true;
        _lastActiveFrame = Time.frameCount;
    }

    internal static void DrawSentry(Vector3 groundPos, Quaternion lookRot, bool canPlace)
    {
        if (!Plugin.Enabled.Value) return;
        if (!canPlace && !Plugin.ShowWhenInvalid.Value) return;
        if (!EnsureCreated()) return;

        // Follow the sentry's true 3D up/forward basis so both flat floors and wall/slope placements align accurately.
        Vector3 up = (lookRot * Vector3.up).normalized;
        Vector3 forward = (lookRot * Vector3.forward).normalized;
        if (up.y > 0.96f)
        {
            up = Vector3.up;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();
        }

        Vector3 origin = groundPos + up * SentryMuzzleHeight;
        float maxLen = Plugin.SentryMaxRange.Value;
        bool blocked = Physics.Raycast(origin, forward, out RaycastHit hit, maxLen, LayerManager.MASK_SENTRYGUN_DETECTION_BLOCKERS);
        Vector3 centerEnd = blocked ? hit.point : origin + forward * maxLen;

        Color baseCol = canPlace ? Plugin.ValidColor : Plugin.InvalidColor;
        Color fadeCol = new(baseCol.r, baseCol.g, baseCol.b, baseCol.a * (blocked ? 0.65f : 0.10f));
        float w = Plugin.BeamWidth.Value;

        // 1. Center LOS laser sightline (immediately reveals boxes/pillars blocking the sentry).
        var center = _centerLine!;
        center.loop = false;
        center.positionCount = 2;
        center.SetPosition(0, origin);
        center.SetPosition(1, centerEnd);
        center.startWidth = w;
        center.endWidth = w * 0.6f;
        center.startColor = baseCol;
        center.endColor = fadeCol;
        center.enabled = true;

        // 2. Single-polyline holographic horizontal detection wedge: Origin -> Left Edge -> Arc -> Right Edge -> Origin.
        float halfDeg = Plugin.SentryConeHalfAngle.Value;
        float wedgeLen = Mathf.Min(Plugin.SentryArcRange.Value, blocked ? Mathf.Max(1.5f, hit.distance) : Plugin.SentryArcRange.Value);
        Vector3 right = Vector3.Cross(up, forward).normalized;

        var wedge = _secondaryLine!;
        int totalPoints = ArcSegments + 3; // 0: origin, 1..ArcSegments+1: arc points from -halfDeg..+halfDeg, last: origin
        wedge.loop = false;
        wedge.positionCount = totalPoints;
        wedge.SetPosition(0, origin);

        for (int i = 0; i <= ArcSegments; i++)
        {
            float t = i / (float)ArcSegments;
            float deg = Mathf.Lerp(-halfDeg, halfDeg, t);
            float rad = deg * Mathf.Deg2Rad;
            Vector3 dir = (forward * Mathf.Cos(rad) + right * Mathf.Sin(rad)).normalized;
            float dist = wedgeLen;
            if (Physics.Raycast(origin, dir, out RaycastHit edgeHit, wedgeLen, LayerManager.MASK_SENTRYGUN_DETECTION_BLOCKERS))
                dist = edgeHit.distance;
            wedge.SetPosition(i + 1, origin + dir * dist);
        }
        wedge.SetPosition(totalPoints - 1, origin);

        Color wedgeCol = new(baseCol.r, baseCol.g, baseCol.b, baseCol.a * 0.48f);
        wedge.startWidth = w * 0.75f;
        wedge.endWidth = w * 0.75f;
        wedge.startColor = wedgeCol;
        wedge.endColor = wedgeCol;
        wedge.enabled = true;

        _visible = true;
        _lastActiveFrame = Time.frameCount;
    }

    internal static void HideNow()
    {
        if (!_visible) return;
        _visible = false;
        if (_centerLine != null && !_centerLine.WasCollected) _centerLine.enabled = false;
        if (_secondaryLine != null && !_secondaryLine.WasCollected) _secondaryLine.enabled = false;
    }

    internal static void EndFrame()
    {
        if (_visible && _lastActiveFrame != Time.frameCount)
            HideNow();
    }

    private static void BuildBasis(Vector3 normal, out Vector3 right, out Vector3 up)
    {
        Vector3 refVec = Mathf.Abs(normal.y) > 0.95f ? Vector3.right : Vector3.up;
        right = Vector3.Cross(refVec, normal).normalized;
        up = Vector3.Cross(normal, right).normalized;
    }
}

internal static class PlacementPatches
{
    private static IntPtr _localPlayerSentryIndicatorPtr;

    [HarmonyPatch(typeof(MineDeployerFirstPerson), nameof(MineDeployerFirstPerson.Update))]
    [HarmonyPostfix]
    private static void MineUpdatePostfix(MineDeployerFirstPerson __instance)
    {
        if (__instance == null || !__instance.CanWield || !__instance.m_hasRayHit) return;
        var hit = __instance.m_lastRayHit;
        GuideRenderer.DrawMine(hit.point, hit.normal, __instance.m_lastCanPlace);
    }

    [HarmonyPatch(typeof(MineDeployerFirstPerson), nameof(MineDeployerFirstPerson.OnUnWield))]
    [HarmonyPostfix]
    private static void MineUnWieldPostfix() => GuideRenderer.HideNow();

    [HarmonyPatch(typeof(SentryGunFirstPerson), nameof(SentryGunFirstPerson.Update))]
    [HarmonyPostfix]
    private static void SentryUpdatePostfix(SentryGunFirstPerson __instance)
    {
        if (!Plugin.ShowSentryGuide.Value) return;
        if (__instance == null || !__instance.m_hasRayHit) return;
        if (__instance.m_placementIndicator != null && !__instance.m_placementIndicator.WasCollected)
            _localPlayerSentryIndicatorPtr = __instance.m_placementIndicator.Pointer;
        GuideRenderer.DrawSentry(__instance.m_lastRayHit.point, __instance.m_cameraLookRot, __instance.m_lastCanPlace);
    }

    [HarmonyPatch(typeof(SentryGunFirstPerson), nameof(SentryGunFirstPerson.OnUnWield))]
    [HarmonyPostfix]
    private static void SentryUnWieldPostfix() => GuideRenderer.HideNow();

    [HarmonyPatch(typeof(SentryGunPlacementIndicator), nameof(SentryGunPlacementIndicator.SetPlacementEnabled))]
    [HarmonyPostfix]
    private static void BotSentryIndicatorPostfix(SentryGunPlacementIndicator __instance, bool enabled)
    {
        if (!Plugin.ShowBotSentryGuide.Value) return;
        if (__instance == null || !__instance.m_visible) return;
        if (__instance.Pointer == _localPlayerSentryIndicatorPtr) return;
        var t = __instance.transform;
        GuideRenderer.DrawSentry(t.position, t.rotation, enabled);
    }
}
