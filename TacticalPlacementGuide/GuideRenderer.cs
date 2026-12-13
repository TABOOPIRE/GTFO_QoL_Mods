using System;
using System.Collections.Generic;
using GameData;
using Gear;
using HarmonyLib;
using LevelGeneration;
using Player;
using UnityEngine;

namespace TacticalPlacementGuide;

/// <summary>
/// Thin IL2CPP MonoBehaviour that automatically hides pooled guide renderers whenever
/// no placement update ran on the current frame, and draws the compact holographic readout ONLY while placing.
/// Zero work when idle.
/// </summary>
public sealed class GuideCleanerBehaviour : MonoBehaviour
{
    public GuideCleanerBehaviour(IntPtr ptr) : base(ptr) { }

    private void LateUpdate() => GuideRenderer.EndFrame();

    private void OnGUI() => GuideRenderer.DrawReadoutGui();
}

internal readonly struct SentrySpec
{
    public readonly string ShortName;
    public readonly float Range;
    public readonly float HalfAngle;
    public readonly float OptimalDamageRange;

    public SentrySpec(string shortName, float range, float halfAngle, float optimalDamageRange)
    {
        ShortName = shortName;
        Range = range;
        HalfAngle = halfAngle;
        OptimalDamageRange = optimalDamageRange;
    }
}

/// <summary>
/// Event-driven registry of deployed SentryGunInstances (zero FindObjectsOfType per frame).
/// </summary>
internal static class DeployedSentryTracker
{
    private static readonly List<SentryGunInstance> _sentries = new(8);

    internal static void Register(SentryGunInstance? sentry)
    {
        if (sentry == null || sentry.WasCollected) return;
        IntPtr ptr = sentry.Pointer;
        for (int i = _sentries.Count - 1; i >= 0; i--)
        {
            var s = _sentries[i];
            if (s == null || s.WasCollected)
            {
                _sentries.RemoveAt(i);
                continue;
            }
            if (s.Pointer == ptr) return;
        }
        _sentries.Add(sentry);
    }

    internal static void Unregister(SentryGunInstance? sentry)
    {
        if (sentry == null) return;
        IntPtr ptr = sentry.Pointer;
        for (int i = _sentries.Count - 1; i >= 0; i--)
        {
            var s = _sentries[i];
            if (s == null || s.WasCollected || s.Pointer == ptr)
                _sentries.RemoveAt(i);
        }
    }

    internal static List<SentryGunInstance> GetSnapshot()
    {
        for (int i = _sentries.Count - 1; i >= 0; i--)
        {
            var s = _sentries[i];
            if (s == null || s.WasCollected)
                _sentries.RemoveAt(i);
        }
        return _sentries;
    }
}

/// <summary>
/// Zero-allocation pooled holographic LineRenderer guide for Trip Mines and Sentry Guns.
/// </summary>
internal static class GuideRenderer
{
    private const int RingSegments = 18;
    private const int MaxRangeRings = 4;
    private const int MaxDeployedOverlays = 4;
    private const float SentryMuzzleHeight = 0.52f;
    private const float MineOffsetFromSurface = 0.03f;
    private const float WeakDoorDangerRadius = 2.15f;
    private const float ExplosiveBlastPreviewDist = 3.5f;
    private const float ExplosiveBlastHalfAngle = 24f;

    private static GameObject? _root;
    private static Material? _material;
    private static LineRenderer? _centerLine;
    private static LineRenderer? _secondaryLine;     // Mine impact ring OR Sentry outer detection wedge
    private static LineRenderer? _auxLine;           // Mine blast/foam cone OR Sentry optimal-damage inner arc
    private static LineRenderer? _pitchUpLine;       // Sentry upper vertical pitch line
    private static LineRenderer? _pitchDownLine;     // Sentry lower vertical pitch line
    private static readonly LineRenderer?[] _rangeRings = new LineRenderer?[MaxRangeRings];
    private static readonly LineRenderer?[] _deployedFans = new LineRenderer?[MaxDeployedOverlays];

    private static bool _visible;
    private static int _lastActiveFrame = -1;

    // Floating tactical readout state (drawn only when _visible && _hasReadout)
    private static bool _hasReadout;
    private static Vector3 _readoutWorldPos;
    private static string _readoutText = string.Empty;
    private static Color _readoutAccent = Color.cyan;
    private static GUIStyle? _labelStyle;
    private static Texture2D? _bgTex;
    private static Texture2D? _accentTex;
    private static Color _lastAccentTexCol;

    // Pre-allocated ray distance buffer for range rings (max 49 points, zero GC alloc per frame)
    private static readonly float[] _rayDists = new float[50];
    private static readonly Vector3[] _rayDirs = new Vector3[50];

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
        _auxLine = CreateLine("TPG_Aux", _root.transform);
        _pitchUpLine = CreateLine("TPG_PitchUp", _root.transform);
        _pitchDownLine = CreateLine("TPG_PitchDown", _root.transform);

        for (int i = 0; i < MaxRangeRings; i++)
            _rangeRings[i] = CreateLine($"TPG_Ring_{i}", _root.transform);
        for (int i = 0; i < MaxDeployedOverlays; i++)
            _deployedFans[i] = CreateLine($"TPG_Deployed_{i}", _root.transform);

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

    private static void DisableExtraLines()
    {
        if (_auxLine != null && !_auxLine.WasCollected) _auxLine.enabled = false;
        if (_pitchUpLine != null && !_pitchUpLine.WasCollected) _pitchUpLine.enabled = false;
        if (_pitchDownLine != null && !_pitchDownLine.WasCollected) _pitchDownLine.enabled = false;
        for (int i = 0; i < MaxRangeRings; i++)
        {
            if (_rangeRings[i] != null && !_rangeRings[i]!.WasCollected)
                _rangeRings[i]!.enabled = false;
        }
        for (int i = 0; i < MaxDeployedOverlays; i++)
        {
            if (_deployedFans[i] != null && !_deployedFans[i]!.WasCollected)
                _deployedFans[i]!.enabled = false;
        }
    }

    internal static void DrawMine(Vector3 hitPoint, Vector3 hitNormal, Collider? placementCollider, bool canPlace, bool isFoamMine)
    {
        if (!Plugin.Enabled.Value || !Plugin.ShowMineGuide.Value) return;
        if (!canPlace && !Plugin.ShowWhenInvalid.Value) return;
        if (!EnsureCreated()) return;

        DisableExtraLines();

        Vector3 dir = hitNormal.normalized;
        Vector3 origin = hitPoint + dir * MineOffsetFromSurface;
        float maxLen = Plugin.MineMaxRange.Value;

        bool hitWall = Physics.Raycast(origin, dir, out RaycastHit endHit, maxLen, LayerManager.MASK_WORLD);
        float beamLen = hitWall ? endHit.distance : maxLen;
        Vector3 endPoint = hitWall ? endHit.point : origin + dir * maxLen;

        // Feature 3: Detect if an Explosive Mine is placed on / aimed into / dangerously close to a destructible Weak Door.
        bool weakDoorDanger = false;
        if (!isFoamMine && canPlace && Plugin.WarnMineNearWeakDoor.Value)
        {
            weakDoorDanger = IsWeakDoorCollider(placementCollider)
                || (hitWall && endHit.distance <= 3.0f && IsWeakDoorCollider(endHit.collider))
                || HasNearbyWeakDoor(origin, WeakDoorDangerRadius);
        }

        Color baseCol = !canPlace
            ? Plugin.InvalidColor
            : isFoamMine
                ? Plugin.FoamMineColor
                : weakDoorDanger
                    ? Plugin.DoorWarnColor
                    : Plugin.ValidColor;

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

        // Feature 3: Explosive forward blast-cone indicator OR C-Foam spray coverage ring.
        if (Plugin.ShowMineBlastGuide.Value && canPlace && _auxLine != null && !_auxLine.WasCollected)
        {
            var aux = _auxLine;
            if (isFoamMine)
            {
                // Subtle C-Foam splash radius circle around the laser mid/impact zone.
                float foamRadius = 1.65f;
                Vector3 foamCenter = hitWall && beamLen < 3.0f
                    ? origin + dir * (beamLen * 0.5f)
                    : origin + dir * Mathf.Min(1.5f, beamLen * 0.5f);
                aux.loop = true;
                aux.positionCount = RingSegments;
                for (int i = 0; i < RingSegments; i++)
                {
                    float rad = (i / (float)RingSegments) * Mathf.PI * 2f;
                    aux.SetPosition(i, foamCenter + (right * Mathf.Cos(rad) + up * Mathf.Sin(rad)) * foamRadius);
                }
            }
            else
            {
                // Subtle forward explosive blast cone aligned horizontally along the laser direction.
                Vector3 blastAxis = right;
                if (Mathf.Abs(dir.y) < 0.85f)
                {
                    blastAxis = Vector3.Cross(Vector3.up, dir);
                    if (blastAxis.sqrMagnitude < 0.0001f) blastAxis = right;
                    else blastAxis.Normalize();
                }

                const int blastSegs = 12;
                float blastLen = Mathf.Min(ExplosiveBlastPreviewDist, Mathf.Max(0.8f, beamLen));
                aux.loop = false;
                aux.positionCount = blastSegs + 3;
                aux.SetPosition(0, origin);
                for (int i = 0; i <= blastSegs; i++)
                {
                    float t = i / (float)blastSegs;
                    float rad = Mathf.Lerp(-ExplosiveBlastHalfAngle, ExplosiveBlastHalfAngle, t) * Mathf.Deg2Rad;
                    Vector3 bDir = (dir * Mathf.Cos(rad) + blastAxis * Mathf.Sin(rad)).normalized;
                    float d = blastLen;
                    if (Physics.Raycast(origin, bDir, out RaycastHit bHit, blastLen, LayerManager.MASK_WORLD))
                        d = bHit.distance;
                    aux.SetPosition(i + 1, origin + bDir * d);
                }
                aux.SetPosition(blastSegs + 2, origin);
            }

            Color auxCol = new(baseCol.r, baseCol.g, baseCol.b, baseCol.a * 0.36f);
            aux.startWidth = w * 0.65f;
            aux.endWidth = w * 0.65f;
            aux.startColor = auxCol;
            aux.endColor = auxCol;
            aux.enabled = true;
        }

        // Feature 5: Compact floating tactical readout
        if (Plugin.ShowTacticalReadout.Value)
        {
            string kind = isFoamMine ? "C-FOAM MINE" : "EXPLOSIVE MINE";
            string distStr = hitWall ? $"{beamLen:F1}m" : $">{maxLen:F0}m";
            string warnStr = weakDoorDanger ? "  |  ! WEAK DOOR" : (!canPlace ? "  |  BLOCKED" : string.Empty);
            _readoutText = $"{kind}  ·  LASER {distStr}{warnStr}";
            _readoutWorldPos = origin + Vector3.up * 0.22f;
            _readoutAccent = baseCol;
            _hasReadout = true;
        }
        else
        {
            _hasReadout = false;
        }

        _visible = true;
        _lastActiveFrame = Time.frameCount;
    }

    internal static void DrawSentry(Vector3 groundPos, Quaternion lookRot, bool canPlace, SentrySpec spec, float centerRange, float wedgeRange)
    {
        if (!Plugin.Enabled.Value) return;
        if (!canPlace && !Plugin.ShowWhenInvalid.Value) return;
        if (!EnsureCreated()) return;

        DisableExtraLines();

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
        float maxLen = Mathf.Clamp(centerRange, 2f, 120f);
        float arcLen = Mathf.Clamp(wedgeRange, 2f, 120f);
        float halfDeg = Mathf.Clamp(spec.HalfAngle, 3f, 180f);

        bool blocked = Physics.Raycast(origin, forward, out RaycastHit hit, maxLen, LayerManager.MASK_SENTRYGUN_DETECTION_BLOCKERS);
        Vector3 centerEnd = blocked ? hit.point : origin + forward * maxLen;

        Color baseCol = canPlace ? Plugin.ValidColor : Plugin.InvalidColor;
        Color fadeCol = new(baseCol.r, baseCol.g, baseCol.b, baseCol.a * (blocked ? 0.65f : 0.14f));
        float w = Plugin.BeamWidth.Value;

        // 1. Center LOS laser sightline extending to this sentry's exact detection range (clipped by walls/pillars).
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

        // 2. Wall-conforming horizontal detection fan extending to this sentry's exact range and cone angle.
        Vector3 right = Vector3.Cross(up, forward).normalized;
        int arcSegments = Mathf.Clamp((int)Mathf.Ceil(halfDeg * 0.65f), 16, 48);
        bool fullCircle = halfDeg >= 179f;
        int rayCount = fullCircle ? arcSegments : arcSegments + 1;

        var wedge = _secondaryLine!;
        if (fullCircle)
        {
            wedge.loop = true;
            wedge.positionCount = arcSegments;
            for (int i = 0; i < arcSegments; i++)
            {
                float rad = (i / (float)arcSegments) * Mathf.PI * 2f;
                Vector3 dir = (forward * Mathf.Cos(rad) + right * Mathf.Sin(rad)).normalized;
                float dist = arcLen;
                if (Physics.Raycast(origin, dir, out RaycastHit edgeHit, arcLen, LayerManager.MASK_SENTRYGUN_DETECTION_BLOCKERS))
                    dist = edgeHit.distance;
                _rayDirs[i] = dir;
                _rayDists[i] = dist;
                wedge.SetPosition(i, origin + dir * dist);
            }
        }
        else
        {
            int totalPoints = arcSegments + 3;
            wedge.loop = false;
            wedge.positionCount = totalPoints;
            wedge.SetPosition(0, origin);

            for (int i = 0; i <= arcSegments; i++)
            {
                float t = i / (float)arcSegments;
                float deg = Mathf.Lerp(-halfDeg, halfDeg, t);
                float rad = deg * Mathf.Deg2Rad;
                Vector3 dir = (forward * Mathf.Cos(rad) + right * Mathf.Sin(rad)).normalized;
                float dist = arcLen;
                if (Physics.Raycast(origin, dir, out RaycastHit edgeHit, arcLen, LayerManager.MASK_SENTRYGUN_DETECTION_BLOCKERS))
                    dist = edgeHit.distance;
                _rayDirs[i] = dir;
                _rayDists[i] = dist;
                wedge.SetPosition(i + 1, origin + dir * dist);
            }
            wedge.SetPosition(totalPoints - 1, origin);
        }

        Color wedgeCol = new(baseCol.r, baseCol.g, baseCol.b, baseCol.a * 0.50f);
        wedge.startWidth = w * 0.78f;
        wedge.endWidth = w * 0.78f;
        wedge.startColor = wedgeCol;
        wedge.endColor = wedgeCol;
        wedge.enabled = true;

        // Feature 2A: Optimal Full-Damage Falloff Inner Arc (reuses cached _rayDirs/_rayDists -> ZERO extra raycasts!)
        if (Plugin.ShowOptimalRangeArc.Value && spec.OptimalDamageRange > 1.5f && spec.OptimalDamageRange < arcLen - 0.5f && _auxLine != null && !_auxLine.WasCollected)
        {
            Color optCol = new(baseCol.r, baseCol.g, baseCol.b, baseCol.a * 0.42f);
            DrawConcentricArc(_auxLine, origin, spec.OptimalDamageRange, rayCount, fullCircle, w * 0.62f, optCol);
        }

        // Feature 2B: Subtle Concentric Range Tick Arcs every N meters (reuses cached _rayDirs/_rayDists -> ZERO extra raycasts!)
        if (Plugin.ShowRangeRings.Value)
        {
            float step = Mathf.Max(5f, Plugin.RangeRingInterval.Value);
            int ringIdx = 0;
            Color tickCol = new(baseCol.r, baseCol.g, baseCol.b, baseCol.a * 0.18f);
            for (float r = step; r < arcLen - 1.0f && ringIdx < MaxRangeRings; r += step)
            {
                // Skip if virtually identical to the optimal-damage inner arc so lines never double-stack
                if (Plugin.ShowOptimalRangeArc.Value && Mathf.Abs(r - spec.OptimalDamageRange) < 1.25f)
                    continue;
                var lr = _rangeRings[ringIdx++];
                if (lr != null && !lr.WasCollected)
                    DrawConcentricArc(lr, origin, r, rayCount, fullCircle, w * 0.45f, tickCol);
            }
        }

        // Feature 4: Subtle Vertical Pitch Sightlines (upper & lower depression boundaries for stairs/catwalks/wall mounts)
        if (Plugin.ShowVerticalPitch.Value && !fullCircle && _pitchUpLine != null && _pitchDownLine != null)
        {
            float pitchDeg = Mathf.Min(halfDeg, 30f);
            float pitchRad = pitchDeg * Mathf.Deg2Rad;
            float pitchLen = Mathf.Min(arcLen, 20f);
            Color pitchCol = new(baseCol.r, baseCol.g, baseCol.b, baseCol.a * 0.24f);
            Color pitchTail = new(baseCol.r, baseCol.g, baseCol.b, baseCol.a * 0.04f);

            Vector3 upDir = (forward * Mathf.Cos(pitchRad) + up * Mathf.Sin(pitchRad)).normalized;
            Vector3 downDir = (forward * Mathf.Cos(pitchRad) - up * Mathf.Sin(pitchRad)).normalized;

            DrawSimpleRay(_pitchUpLine, origin, upDir, pitchLen, w * 0.50f, pitchCol, pitchTail);
            DrawSimpleRay(_pitchDownLine, origin, downDir, pitchLen, w * 0.50f, pitchCol, pitchTail);
        }

        // Feature 1: Nearby Already-Deployed Teammate/Own Sentry Crossfire Overlay
        if (Plugin.ShowDeployedSentries.Value)
        {
            DrawNearbyDeployedSentries(origin, w);
        }

        // Feature 5: Compact Floating Tactical Readout
        if (Plugin.ShowTacticalReadout.Value)
        {
            string optPart = spec.OptimalDamageRange > 1f && spec.OptimalDamageRange < arcLen
                ? $"  ·  FULL DMG {spec.OptimalDamageRange:F0}m"
                : string.Empty;
            string losPart = blocked ? $"LOS {hit.distance:F1}m" : "CLEAR";
            string statusPart = !canPlace ? "  |  INVALID" : string.Empty;
            string angleStr = fullCircle ? "360°" : $"±{halfDeg:F0}°";
            _readoutText = $"{spec.ShortName}  ·  {arcLen:F0}m  ·  {angleStr}{optPart}  |  {losPart}{statusPart}";
            _readoutWorldPos = origin + up * 0.35f;
            _readoutAccent = baseCol;
            _hasReadout = true;
        }
        else
        {
            _hasReadout = false;
        }

        _visible = true;
        _lastActiveFrame = Time.frameCount;
    }

    private static void DrawConcentricArc(LineRenderer lr, Vector3 origin, float targetRadius, int rayCount, bool fullCircle, float width, Color color)
    {
        lr.loop = fullCircle;
        lr.positionCount = rayCount;
        for (int i = 0; i < rayCount; i++)
        {
            float d = Mathf.Min(targetRadius, _rayDists[i]);
            lr.SetPosition(i, origin + _rayDirs[i] * d);
        }
        lr.startWidth = width;
        lr.endWidth = width;
        lr.startColor = color;
        lr.endColor = color;
        lr.enabled = true;
    }

    private static void DrawSimpleRay(LineRenderer lr, Vector3 origin, Vector3 dir, float maxLen, float width, Color startCol, Color endCol)
    {
        bool hitWall = Physics.Raycast(origin, dir, out RaycastHit h, maxLen, LayerManager.MASK_SENTRYGUN_DETECTION_BLOCKERS);
        Vector3 end = hitWall ? h.point : origin + dir * maxLen;
        lr.loop = false;
        lr.positionCount = 2;
        lr.SetPosition(0, origin);
        lr.SetPosition(1, end);
        lr.startWidth = width;
        lr.endWidth = width * 0.6f;
        lr.startColor = startCol;
        lr.endColor = hitWall ? startCol : endCol;
        lr.enabled = true;
    }

    private static void DrawNearbyDeployedSentries(Vector3 currentPos, float baseWidth)
    {
        var list = DeployedSentryTracker.GetSnapshot();
        if (list.Count == 0) return;

        float maxDistSq = Plugin.DeployedSentryRadius.Value * Plugin.DeployedSentryRadius.Value;
        Color depCol = Plugin.DeployedSentryColor;
        int used = 0;

        for (int i = 0; i < list.Count && used < MaxDeployedOverlays; i++)
        {
            var s = list[i];
            if (s == null || s.WasCollected) continue;
            if (!s.gameObject.activeInHierarchy) continue;

            Transform t = s.transform;
            if (t == null) continue;
            Vector3 pos = t.position;
            if ((pos - currentPos).sqrMagnitude > maxDistSq) continue;

            var spec = SentryStatsResolver.ResolveFromDeployed(s);
            Vector3 up = t.up.normalized;
            Vector3 fwd = t.forward.normalized;
            if (up.y > 0.96f)
            {
                up = Vector3.up;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                fwd.Normalize();
            }

            Vector3 origin = pos + up * SentryMuzzleHeight;
            Vector3 right = Vector3.Cross(up, fwd).normalized;
            float range = Mathf.Clamp(spec.Range, 2f, 100f);
            float halfDeg = Mathf.Clamp(spec.HalfAngle, 3f, 180f);
            bool fullCircle = halfDeg >= 179f;
            const int segs = 14;

            var lr = _deployedFans[used++];
            if (lr == null || lr.WasCollected) continue;

            if (fullCircle)
            {
                lr.loop = true;
                lr.positionCount = segs;
                for (int k = 0; k < segs; k++)
                {
                    float rad = (k / (float)segs) * Mathf.PI * 2f;
                    Vector3 d = (fwd * Mathf.Cos(rad) + right * Mathf.Sin(rad)).normalized;
                    float dist = range;
                    if (Physics.Raycast(origin, d, out RaycastHit h, range, LayerManager.MASK_SENTRYGUN_DETECTION_BLOCKERS))
                        dist = h.distance;
                    lr.SetPosition(k, origin + d * dist);
                }
            }
            else
            {
                lr.loop = false;
                lr.positionCount = segs + 3;
                lr.SetPosition(0, origin);
                for (int k = 0; k <= segs; k++)
                {
                    float rad = Mathf.Lerp(-halfDeg, halfDeg, k / (float)segs) * Mathf.Deg2Rad;
                    Vector3 d = (fwd * Mathf.Cos(rad) + right * Mathf.Sin(rad)).normalized;
                    float dist = range;
                    if (Physics.Raycast(origin, d, out RaycastHit h, range, LayerManager.MASK_SENTRYGUN_DETECTION_BLOCKERS))
                        dist = h.distance;
                    lr.SetPosition(k + 1, origin + d * dist);
                }
                lr.SetPosition(segs + 2, origin);
            }

            lr.startWidth = baseWidth * 0.62f;
            lr.endWidth = baseWidth * 0.62f;
            lr.startColor = depCol;
            lr.endColor = depCol;
            lr.enabled = true;
        }
    }

    internal static void DrawReadoutGui()
    {
        if (!_visible || !_hasReadout || !Plugin.ShowTacticalReadout.Value) return;
        if (string.IsNullOrEmpty(_readoutText)) return;

        var cam = Camera.main;
        if (cam == null || cam.WasCollected) return;

        Vector3 sp = cam.WorldToScreenPoint(_readoutWorldPos);
        if (sp.z <= 0.1f) return;

        if (_labelStyle == null)
        {
            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 0.0145f), 12, 20),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false
            };
            _labelStyle.normal.textColor = new Color(0.93f, 0.98f, 1.0f, 0.96f);
        }

        if (_bgTex == null || _bgTex.WasCollected)
        {
            _bgTex = new Texture2D(1, 1);
            _bgTex.SetPixel(0, 0, new Color(0.03f, 0.06f, 0.09f, 0.78f));
            _bgTex.Apply();
        }

        if (_accentTex == null || _accentTex.WasCollected || _lastAccentTexCol != _readoutAccent)
        {
            if (_accentTex == null || _accentTex.WasCollected)
                _accentTex = new Texture2D(1, 1);
            _accentTex.SetPixel(0, 0, new Color(_readoutAccent.r, _readoutAccent.g, _readoutAccent.b, 0.92f));
            _accentTex.Apply();
            _lastAccentTexCol = _readoutAccent;
        }

        var content = new GUIContent(_readoutText);
        Vector2 size = _labelStyle.CalcSize(content);
        float padX = 12f;
        float padY = 5f;
        float boxW = size.x + padX * 2f;
        float boxH = size.y + padY * 2f;

        float x = sp.x - boxW * 0.5f;
        float y = (Screen.height - sp.y) - boxH - 22f;

        // Avoid overlapping screen edges or dead-center crosshair
        x = Mathf.Clamp(x, 12f, Screen.width - boxW - 12f);
        y = Mathf.Clamp(y, 12f, Screen.height - boxH - 12f);
        float centerY = Screen.height * 0.5f;
        if (Mathf.Abs((y + boxH * 0.5f) - centerY) < 34f && Mathf.Abs((x + boxW * 0.5f) - Screen.width * 0.5f) < boxW * 0.55f)
        {
            y = centerY + 42f;
        }

        var rect = new Rect(x, y, boxW, boxH);
        GUI.DrawTexture(rect, _bgTex);
        GUI.DrawTexture(new Rect(x, y, 3f, boxH), _accentTex);
        GUI.Label(rect, content, _labelStyle);
    }

    internal static void HideNow()
    {
        if (!_visible) return;
        _visible = false;
        _hasReadout = false;
        if (_centerLine != null && !_centerLine.WasCollected) _centerLine.enabled = false;
        if (_secondaryLine != null && !_secondaryLine.WasCollected) _secondaryLine.enabled = false;
        DisableExtraLines();
    }

    internal static void EndFrame()
    {
        if (_visible && _lastActiveFrame != Time.frameCount)
            HideNow();
    }

    private static bool IsWeakDoorCollider(Collider? col)
    {
        if (col == null || col.WasCollected) return false;
        var door = col.GetComponentInParent<LG_WeakDoor>();
        return door != null && !door.WasCollected;
    }

    private static bool HasNearbyWeakDoor(Vector3 pos, float radius)
    {
        var cols = Physics.OverlapSphere(pos, radius, LayerManager.MASK_WORLD | LayerManager.MASK_DEFAULT, QueryTriggerInteraction.Ignore);
        if (cols == null) return false;
        for (int i = 0; i < cols.Length; i++)
        {
            if (IsWeakDoorCollider(cols[i]))
                return true;
        }
        return false;
    }

    private static void BuildBasis(Vector3 normal, out Vector3 right, out Vector3 up)
    {
        Vector3 refVec = Mathf.Abs(normal.y) > 0.95f ? Vector3.right : Vector3.up;
        right = Vector3.Cross(refVec, normal).normalized;
        up = Vector3.Cross(normal, right).normalized;
    }
}

internal static class SentryStatsResolver
{
    private static IntPtr _cachedLocalItemPtr;
    private static SentrySpec _cachedLocalSpec;

    private static SentrySpec _cachedBotSpec;
    private static bool _hasBotCache;

    internal static void GetLocalSentryParams(SentryGunFirstPerson sentry, out SentrySpec spec, out float centerRange, out float wedgeRange)
    {
        if (!Plugin.UseTrueSentryStats.Value)
        {
            spec = new SentrySpec("SENTRY", Plugin.SentryMaxRange.Value, Plugin.SentryConeHalfAngle.Value, 0f);
            centerRange = Plugin.SentryMaxRange.Value;
            wedgeRange = Plugin.SentryArcRange.Value;
            return;
        }

        if (sentry.Pointer != _cachedLocalItemPtr || _cachedLocalSpec.Range <= 0f)
        {
            _cachedLocalItemPtr = sentry.Pointer;
            if (TryResolveFromItem(sentry, out var resolved))
                _cachedLocalSpec = resolved;
            else
                _cachedLocalSpec = new SentrySpec("SENTRY", Plugin.SentryMaxRange.Value, Plugin.SentryConeHalfAngle.Value, 0f);
        }

        spec = _cachedLocalSpec;
        centerRange = spec.Range;
        wedgeRange = spec.Range;
    }

    internal static SentrySpec ResolveFromDeployed(SentryGunInstance sentry)
    {
        try
        {
            if (TryReadArchetype(sentry.ArchetypeData, out var spec))
                return spec;
        }
        catch { }
        return new SentrySpec("SENTRY", Plugin.SentryMaxRange.Value, Plugin.SentryConeHalfAngle.Value, 0f);
    }

    internal static void CacheBotSentry(PlayerAgent? bot)
    {
        _hasBotCache = false;
        if (bot == null || bot.WasCollected || bot.Owner == null) return;

        try
        {
            if (PlayerBackpackManager.TryGetBackpack(bot.Owner, out var backpack) &&
                backpack != null &&
                backpack.TryGetBackpackItem(InventorySlot.GearClass, out var bpItem) &&
                bpItem != null)
            {
                if (bpItem.Instance != null && !bpItem.Instance.WasCollected)
                {
                    var equippable = bpItem.Instance.TryCast<ItemEquippable>();
                    if (equippable != null && TryResolveFromItem(equippable, out var resolved))
                    {
                        _cachedBotSpec = resolved;
                        _hasBotCache = true;
                        return;
                    }
                }

                if (bpItem.GearIDRange != null && TryResolveFromGearId(bpItem.GearIDRange, out var resolved2))
                {
                    _cachedBotSpec = resolved2;
                    _hasBotCache = true;
                }
            }
        }
        catch { }
    }

    internal static void GetBotSentryParams(out SentrySpec spec, out float centerRange, out float wedgeRange)
    {
        if (Plugin.UseTrueSentryStats.Value && _hasBotCache && _cachedBotSpec.Range > 0f)
        {
            spec = _cachedBotSpec;
            centerRange = spec.Range;
            wedgeRange = spec.Range;
            return;
        }

        spec = new SentrySpec("BOT SENTRY", Plugin.SentryMaxRange.Value, Plugin.SentryConeHalfAngle.Value, 0f);
        centerRange = Plugin.SentryMaxRange.Value;
        wedgeRange = Plugin.SentryArcRange.Value;
    }

    internal static bool IsFoamMine(MineDeployerFirstPerson mine)
    {
        try
        {
            var block = mine.ItemDataBlock;
            if (block != null)
            {
                string n = (block.publicName ?? string.Empty) + " " + (block.name ?? string.Empty);
                if (n.Contains("Foam", StringComparison.OrdinalIgnoreCase) ||
                    n.Contains("Glue", StringComparison.OrdinalIgnoreCase) ||
                    n.Contains("C-Foam", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch { }
        return false;
    }

    private static bool TryResolveFromItem(ItemEquippable item, out SentrySpec spec)
    {
        spec = default;
        try
        {
            if (TryReadArchetype(item.ArchetypeData, out spec))
                return true;
            if (item.GearIDRange != null && TryResolveFromGearId(item.GearIDRange, out spec))
                return true;
        }
        catch { }
        return false;
    }

    private static bool TryResolveFromGearId(GearIDRange gearId, out SentrySpec spec)
    {
        spec = default;
        try
        {
            uint catId = gearId.GetCompID(eGearComponent.Category);
            var catBlock = GearCategoryDataBlock.GetBlock(catId);
            if (catBlock == null) return false;

            var fireMode = (eWeaponFireMode)gearId.GetCompID(eGearComponent.FireMode);
            uint archId = fireMode switch
            {
                eWeaponFireMode.Semi => catBlock.SemiArchetype,
                eWeaponFireMode.Burst => catBlock.BurstArchetype,
                eWeaponFireMode.Auto => catBlock.AutoArchetype,
                eWeaponFireMode.SemiBurst => catBlock.SemiBurstArchetype,
                _ => catBlock.SemiArchetype
            };

            if (archId == 0)
            {
                archId = catBlock.SemiArchetype != 0 ? catBlock.SemiArchetype
                       : catBlock.BurstArchetype != 0 ? catBlock.BurstArchetype
                       : catBlock.AutoArchetype != 0 ? catBlock.AutoArchetype
                       : catBlock.SemiBurstArchetype;
            }

            if (archId == 0) return false;
            return TryReadArchetype(ArchetypeDataBlock.GetBlock(archId), out spec);
        }
        catch
        {
            return false;
        }
    }

    private static bool TryReadArchetype(ArchetypeDataBlock? arch, out SentrySpec spec)
    {
        spec = default;
        if (arch == null) return false;

        float r = arch.Sentry_DetectionMaxRange;
        float a = arch.Sentry_DetectionMaxAngle;
        if (r <= 0.1f || a <= 0.1f) return false;

        float optDmg = 0f;
        try
        {
            float fx = arch.DamageFalloff.x;
            if (fx > 1f && fx < r) optDmg = fx;
        }
        catch { }

        string label = FormatSentryLabel(arch);
        spec = new SentrySpec(label, r, a, optDmg);
        return true;
    }

    private static string FormatSentryLabel(ArchetypeDataBlock arch)
    {
        string pub = arch.PublicName ?? string.Empty;
        string raw = pub + " " + (arch.name ?? string.Empty);
        if (raw.Contains("Sniper", StringComparison.OrdinalIgnoreCase)) return "SNIPER SENTRY";
        if (raw.Contains("Shotgun", StringComparison.OrdinalIgnoreCase)) return "SHOTGUN SENTRY";
        if (raw.Contains("Burst", StringComparison.OrdinalIgnoreCase)) return "BURST SENTRY";
        if (raw.Contains("Auto", StringComparison.OrdinalIgnoreCase)) return "AUTO SENTRY";
        if (!string.IsNullOrWhiteSpace(pub)) return pub.ToUpperInvariant();
        return "SENTRY";
    }
}

internal static class PlacementPatches
{
    private static IntPtr _localPlayerSentryIndicatorPtr;

    [HarmonyPatch(typeof(SentryGunInstance), nameof(SentryGunInstance.SyncedTurnOn))]
    [HarmonyPostfix]
    private static void SentryTurnOnPostfix(SentryGunInstance __instance)
    {
        DeployedSentryTracker.Register(__instance);
    }

    [HarmonyPatch(typeof(SentryGunInstance), nameof(SentryGunInstance.SyncedTurnOff))]
    [HarmonyPostfix]
    private static void SentryTurnOffPostfix(SentryGunInstance __instance)
    {
        DeployedSentryTracker.Unregister(__instance);
    }

    [HarmonyPatch(typeof(SentryGunInstance), nameof(SentryGunInstance.SyncedPickup))]
    [HarmonyPostfix]
    private static void SentryPickupPostfix(SentryGunInstance __instance)
    {
        DeployedSentryTracker.Unregister(__instance);
    }

    [HarmonyPatch(typeof(SentryGunInstance), nameof(SentryGunInstance.OnDespawn))]
    [HarmonyPostfix]
    private static void SentryDespawnPostfix(SentryGunInstance __instance)
    {
        DeployedSentryTracker.Unregister(__instance);
    }

    [HarmonyPatch(typeof(MineDeployerFirstPerson), nameof(MineDeployerFirstPerson.Update))]
    [HarmonyPostfix]
    private static void MineUpdatePostfix(MineDeployerFirstPerson __instance)
    {
        if (__instance == null || !__instance.CanWield || !__instance.m_hasRayHit) return;
        var hit = __instance.m_lastRayHit;
        bool isFoam = SentryStatsResolver.IsFoamMine(__instance);
        GuideRenderer.DrawMine(hit.point, hit.normal, hit.collider, __instance.m_lastCanPlace, isFoam);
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

        SentryStatsResolver.GetLocalSentryParams(__instance, out var spec, out float centerRange, out float wedgeRange);
        GuideRenderer.DrawSentry(__instance.m_lastRayHit.point, __instance.m_cameraLookRot, __instance.m_lastCanPlace, spec, centerRange, wedgeRange);
    }

    [HarmonyPatch(typeof(SentryGunFirstPerson), nameof(SentryGunFirstPerson.OnUnWield))]
    [HarmonyPostfix]
    private static void SentryUnWieldPostfix() => GuideRenderer.HideNow();

    [HarmonyPatch(typeof(PUI_CommunicationMenu), nameof(PUI_CommunicationMenu.OnButtonPressedDeploySentryGun))]
    [HarmonyPostfix]
    private static void BotDeploySentryButtonPostfix([HarmonyArgument(1)] PlayerAgent targetBot)
    {
        if (!Plugin.ShowBotSentryGuide.Value) return;
        SentryStatsResolver.CacheBotSentry(targetBot);
    }

    [HarmonyPatch(typeof(SentryGunPlacementIndicator), nameof(SentryGunPlacementIndicator.SetPlacementEnabled))]
    [HarmonyPostfix]
    private static void BotSentryIndicatorPostfix(SentryGunPlacementIndicator __instance, bool enabled)
    {
        if (!Plugin.ShowBotSentryGuide.Value) return;
        if (__instance == null || !__instance.m_visible) return;
        if (__instance.Pointer == _localPlayerSentryIndicatorPtr) return;

        var t = __instance.transform;
        SentryStatsResolver.GetBotSentryParams(out var spec, out float centerRange, out float wedgeRange);
        GuideRenderer.DrawSentry(t.position, t.rotation, enabled, spec, centerRange, wedgeRange);
    }
}
