using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Gear;
using HarmonyLib;
using LevelGeneration;
using Player;
using UnityEngine;

namespace CleanResourceMarker;

/// <summary>
/// Thin IL2CPP MonoBehaviour driver for throttled discovery & marker fade updates.
/// </summary>
public sealed class ResourceMarkerBehaviour : MonoBehaviour
{
    public ResourceMarkerBehaviour(IntPtr ptr) : base(ptr) { }

    private void LateUpdate() => ResourceTracker.OnLateUpdate();
}

internal static class ResourceTracker
{
    private sealed class TrackedItem
    {
        internal int InstanceId;
        internal LG_PickupItem_Sync Sync = null!;
        internal GameObject Go = null!;
        internal Transform Transform = null!;
        internal ResourceSpec Spec = null!;
        internal bool ContainerResolved;
        internal LG_WeakResourceContainer? ParentContainer;
        internal bool Discovered;
        internal bool IsPlaced;
        internal float Ammo;
        internal float ForceShowUntil;
        internal float DiscoveredAt;
        internal NavMarker? Marker;
        internal bool MarkerVisible;
        internal float LastAppliedAlpha = -1f;
        internal string LastTitle = "";
    }

    private const float DiscoveryInterval = 0.35f;
    private const float MarkerUpdateInterval = 0.10f;
    private const float DiscoveryRangeSq = 10.5f * 10.5f;
    private const float LocalViewCosThreshold = 0.25f; // ~75 deg half-FOV for local discovery
    private const float FadeInSeconds = 0.35f;

    private static readonly Dictionary<int, TrackedItem> ById = new(64);
    private static readonly List<TrackedItem> Items = new(64);

    private static float _nextDiscoveryTime;
    private static float _nextMarkerUpdateTime;
    private static float _adsAlpha = 1f;

    internal static void Register(LG_PickupItem_Sync sync)
    {
        if (sync == null || sync.WasCollected) return;
        var item = sync.item;
        if (item == null || item.WasCollected) return;
        var block = item.ItemDataBlock;
        if (block == null) return;

        if (!ResourceCatalog.TryGet(block, out var spec)) return;

        var go = sync.gameObject;
        if (go == null || go.WasCollected) return;
        int id = go.GetInstanceID();

        if (ById.TryGetValue(id, out var existing))
        {
            SyncState(existing, sync.GetCurrentState());
            return;
        }

        var state = sync.GetCurrentState();
        float liveAmmo = ReadLiveAmmo(sync, state);
        var tracked = new TrackedItem
        {
            InstanceId = id,
            Sync = sync,
            Go = go,
            Transform = go.transform,
            Spec = spec,
            IsPlaced = state.status == ePickupItemStatus.PlacedInLevel,
            Ammo = liveAmmo,
        };

        ById[id] = tracked;
        Items.Add(tracked);
    }

    internal static void OnContainerStateChanged(LG_WeakResourceContainer container, eResourceContainerStatus status)
    {
        if (container == null || container.WasCollected) return;

        var storage = container.m_storage?.TryCast<LG_ResourceContainer_Storage>();
        if (status == eResourceContainerStatus.Open)
        {
            RevealContainerContents(container, storage);
        }
        else if (status == eResourceContainerStatus.Closed || status == eResourceContainerStatus.Locked)
        {
            HideContainerContents(container, storage);
        }
    }

    internal static void OnStorageInteractionsEnabled(LG_ResourceContainer_Storage storage)
    {
        if (storage == null || storage.WasCollected) return;
        var container = storage.m_core?.TryCast<LG_WeakResourceContainer>();
        if (container != null && !container.WasCollected && !container.ISOpen) return;
        RevealContainerContents(container, storage);
    }

    internal static void OnStorageInteractionsDisabled(LG_ResourceContainer_Storage storage)
    {
        if (storage == null || storage.WasCollected) return;
        var container = storage.m_core?.TryCast<LG_WeakResourceContainer>();
        HideContainerContents(container, storage);
    }

    private static void CollectContainerSyncs(LG_WeakResourceContainer? container, LG_ResourceContainer_Storage? storage, List<LG_PickupItem_Sync> results)
    {
        results.Clear();
        var seen = new HashSet<IntPtr>();

        // 1. Authoritative GTFO storage list (works for ALL lockers & small boxes even when items aren't parented under the container!)
        if (storage != null && !storage.WasCollected && storage.m_pickupInteractions != null)
        {
            var interacts = storage.m_pickupInteractions;
            for (int i = 0; i < interacts.Count; i++)
            {
                var ib = interacts[i];
                if (ib == null || ib.WasCollected) continue;
                var sync = ib.GetComponentInParent<LG_PickupItem_Sync>() ?? ib.GetComponentInChildren<LG_PickupItem_Sync>(true);
                if (sync != null && !sync.WasCollected && seen.Add(sync.Pointer))
                    results.Add(sync);
            }
        }

        // 2. Hierarchy fallback for any parented items
        if (container != null && !container.WasCollected)
        {
            var childSyncs = container.GetComponentsInChildren<LG_PickupItem_Sync>(true);
            if (childSyncs != null)
            {
                for (int i = 0; i < childSyncs.Count; i++)
                {
                    var sync = childSyncs[i];
                    if (sync != null && !sync.WasCollected && seen.Add(sync.Pointer))
                        results.Add(sync);
                }
            }
        }
    }

    private static readonly List<LG_PickupItem_Sync> ContainerSyncScratch = new(8);

    private static void RevealContainerContents(LG_WeakResourceContainer? container, LG_ResourceContainer_Storage? storage)
    {
        CollectContainerSyncs(container, storage, ContainerSyncScratch);
        if (ContainerSyncScratch.Count == 0) return;

        Vector3 refPos = container != null && !container.WasCollected
            ? container.transform.position
            : (storage != null && !storage.WasCollected ? storage.transform.position : Vector3.zero);
        bool anyPlayerNearContainer = IsAnyPlayerNear(refPos, 9.5f);

        for (int i = 0; i < ContainerSyncScratch.Count; i++)
        {
            var sync = ContainerSyncScratch[i];
            Register(sync);
            var go = sync.gameObject;
            if (go == null || go.WasCollected) continue;
            if (!ById.TryGetValue(go.GetInstanceID(), out var tracked)) continue;

            if (container != null && !container.WasCollected)
            {
                tracked.ParentContainer = container;
                tracked.ContainerResolved = true;
            }
            SyncState(tracked, sync.GetCurrentState());

            // If a player just opened this locker or small box nearby, reveal its contents immediately
            // so locker door edges, shelf lips, or recessed box foam rims never block discovery!
            if (anyPlayerNearContainer && tracked.IsPlaced && !tracked.Discovered)
                Discover(tracked);
        }
    }

    private static void HideContainerContents(LG_WeakResourceContainer? container, LG_ResourceContainer_Storage? storage)
    {
        CollectContainerSyncs(container, storage, ContainerSyncScratch);
        for (int i = 0; i < ContainerSyncScratch.Count; i++)
        {
            var sync = ContainerSyncScratch[i];
            var go = sync.gameObject;
            if (go == null || go.WasCollected) continue;
            if (ById.TryGetValue(go.GetInstanceID(), out var tracked))
            {
                if (container != null && !container.WasCollected)
                {
                    tracked.ParentContainer = container;
                    tracked.ContainerResolved = true;
                }
                if (tracked.Discovered)
                {
                    tracked.Discovered = false;
                    HideMarker(tracked);
                }
            }
        }
    }

    private static bool IsAnyPlayerNear(Vector3 pos, float maxDist)
    {
        var players = PlayerManager.PlayerAgentsInLevel;
        if (players == null) return false;
        float maxSq = maxDist * maxDist;
        for (int i = 0; i < players.Count; i++)
        {
            var a = players[i];
            if (a != null && !a.WasCollected && (a.Position - pos).sqrMagnitude <= maxSq)
                return true;
        }
        return false;
    }

    internal static void OnItemStateChanged(LG_PickupItem_Sync sync, pPickupItemState newState)
    {
        if (sync == null || sync.WasCollected) return;
        var go = sync.gameObject;
        if (go == null || go.WasCollected) return;

        if (!ById.TryGetValue(go.GetInstanceID(), out var tracked))
        {
            Register(sync);
            if (!ById.TryGetValue(go.GetInstanceID(), out tracked)) return;
        }

        SyncState(tracked, newState);
    }

    internal static void OnCustomDataChanged(LG_PickupItem_Sync sync)
    {
        if (sync == null || sync.WasCollected) return;
        var go = sync.gameObject;
        if (go == null || go.WasCollected) return;

        if (!ById.TryGetValue(go.GetInstanceID(), out var tracked))
        {
            Register(sync);
            return;
        }

        SyncState(tracked, sync.GetCurrentState());
    }

    private static readonly Regex RichTextTagRegex = new("<[^>]*>", RegexOptions.Compiled);
    private static readonly Regex PromptUsesRegex = new(@"(?:\(|（)\s*(?:剩下|剩余|剩餘)?\s*(\d+)\s*(?:次|uses?|use)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex PromptPctRegex = new(@"(\d{2,3})\s*%", RegexOptions.Compiled);

    private static float ReadLiveAmmo(LG_PickupItem_Sync sync, pPickupItemState state)
    {
        float ammo = state.custom.ammo;
        if (ammo <= 0.1f)
            ammo = sync.GetCustomData().ammo;
        if (ammo <= 0.1f)
        {
            var item = sync.item;
            if (item != null && !item.WasCollected)
            {
                ammo = item.GetCustomData().ammo;
                if (ammo <= 0.1f)
                    ammo = item.Get_pItemData().custom.ammo;
            }
        }
        return ammo;
    }

    private static int ComputeUses(TrackedItem t)
    {
        if (t.Spec.AmmoDivisor <= 0f) return 0;

        // Match Warden HoloHUD's exact ResourcePackPickup count logic (strip rich-text tags like <size=80%> first!).
        if (t.Spec.IsPack && TryReadPackUsesFromPrompt(t, out int promptUses))
            return promptUses;

        if (t.Ammo > 0.1f)
            return Math.Max(1, Mathf.RoundToInt(t.Ammo / t.Spec.AmmoDivisor));

        return 1;
    }

    private static bool TryReadPackUsesFromPrompt(TrackedItem t, out int uses)
    {
        uses = 0;
        if (t.Sync == null || t.Sync.WasCollected) return false;
        var item = t.Sync.item;
        if (item == null || item.WasCollected) return false;

        Interact_Timed? interact = null;
        var pack = item.TryCast<ResourcePackPickup>();
        if (pack == null || pack.WasCollected)
            pack = t.Go != null && !t.Go.WasCollected ? t.Go.GetComponentInChildren<ResourcePackPickup>() : null;
        if (pack != null && !pack.WasCollected && pack.m_interact != null && !pack.m_interact.WasCollected)
            interact = pack.m_interact.TryCast<Interact_Timed>();
        if (interact == null)
            interact = item.PickupInteraction?.TryCast<Interact_Timed>();
        if (interact == null || interact.WasCollected) return false;

        string raw = interact.InteractionMessage;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        // CRITICAL: Strip Unity rich-text tags (e.g. <size=80%>, <color=...>) before parsing numbers!
        string clean = RichTextTagRegex.Replace(raw, string.Empty);
        if (string.IsNullOrWhiteSpace(clean)) return false;

        var mUses = PromptUsesRegex.Match(clean);
        if (mUses.Success && int.TryParse(mUses.Groups[1].Value, out int parsedUses) && parsedUses > 0)
        {
            uses = parsedUses;
            return true;
        }

        var mPct = PromptPctRegex.Match(clean);
        if (mPct.Success && int.TryParse(mPct.Groups[1].Value, out int parsedPct) && parsedPct > 0)
        {
            uses = Math.Max(1, Mathf.RoundToInt(parsedPct / 20f));
            return true;
        }

        return false;
    }

    private static void SyncState(TrackedItem tracked, pPickupItemState state)
    {
        tracked.IsPlaced = state.status == ePickupItemStatus.PlacedInLevel;
        tracked.Ammo = ReadLiveAmmo(tracked.Sync, state);

        if (tracked.IsPlaced && state.placement.droppedOnFloor)
        {
            // A player dropped an item onto the floor: clear container link and show to the team.
            tracked.ContainerResolved = true;
            tracked.ParentContainer = null;
            if (!tracked.Discovered) Discover(tracked);
        }

        if (!tracked.IsPlaced)
        {
            HideMarker(tracked);
        }
        else if (tracked.Discovered)
        {
            UpdateMarkerTitle(tracked);
        }
    }

    internal static void OnPlayerPing(pNavMarkerState state)
    {
        if (!Plugin.Enabled.Value || state.status != eNavMarkerStatus.Visible) return;
        Vector3 pingPos = state.worldPos;
        float boostRadSq = Plugin.PingBoostRadius.Value * Plugin.PingBoostRadius.Value;
        float boostUntil = Clock.Time + Plugin.PingBoostDuration.Value;

        for (int i = 0; i < Items.Count; i++)
        {
            var t = Items[i];
            if (!t.IsPlaced || t.Go == null || t.Go.WasCollected) continue;
            float distSq = (t.Transform.position - pingPos).sqrMagnitude;
            if (distSq > boostRadSq) continue;

            // Only discover via ping if the item is actually exposed (not inside a closed locker/box).
            if (!t.Discovered && distSq <= 9f && IsItemExposed(t))
                Discover(t);

            if (t.Discovered)
                t.ForceShowUntil = Math.Max(t.ForceShowUntil, boostUntil);
        }
    }

    internal static void OnCheckpointRestored()
    {
        for (int i = Items.Count - 1; i >= 0; i--)
        {
            var t = Items[i];
            if (t.Sync == null || t.Sync.WasCollected || t.Go == null || t.Go.WasCollected)
            {
                RemoveAt(i);
                continue;
            }
            // If checkpoint rolled back before a container was opened, hide and un-discover it again.
            if (t.Discovered && !IsItemExposed(t))
            {
                t.Discovered = false;
                HideMarker(t);
            }
            SyncState(t, t.Sync.GetCurrentState());
        }
    }

    internal static void ClearAll()
    {
        for (int i = 0; i < Items.Count; i++)
            DestroyMarker(Items[i]);
        Items.Clear();
        ById.Clear();
        _adsAlpha = 1f;
    }

    internal static void OnLateUpdate()
    {
        if (Items.Count == 0) return;

        if (!Plugin.Enabled.Value)
        {
            for (int i = 0; i < Items.Count; i++) HideMarker(Items[i]);
            return;
        }

        var local = PlayerManager.GetLocalPlayerAgent();
        if (local == null || local.WasCollected) return;

        // Smooth ADS fade (1 cheap bool read per frame; no Harmony patch on UpdateItemTransition).
        bool aiming = local.FPItemHolder != null && !local.FPItemHolder.WasCollected && local.FPItemHolder.ItemAimTrigger;
        float targetAds = aiming ? Plugin.AdsFadeFactor.Value : 1f;
        bool adsChanged = Mathf.Abs(_adsAlpha - targetAds) > 0.004f;
        if (adsChanged)
            _adsAlpha = Mathf.MoveTowards(_adsAlpha, targetAds, Time.unscaledDeltaTime * 6f);

        float now = Clock.Time;
        if (now >= _nextDiscoveryTime)
        {
            _nextDiscoveryTime = now + DiscoveryInterval;
            RunDiscoveryScan(local);
        }

        if (adsChanged || now >= _nextMarkerUpdateTime)
        {
            _nextMarkerUpdateTime = now + MarkerUpdateInterval;
            UpdateMarkers(local.EyePosition, now);
        }
    }

    /// <summary>
    /// Verifies an item is genuinely exposed in the world (not sealed inside a closed locker or box).
    /// When enclosed in an LG_WeakResourceContainer, ISOpen is authoritative (immune to brief door-animation IsBlocked flickers).
    /// </summary>
    private static bool IsItemExposed(TrackedItem t)
    {
        var item = t.Sync.item;
        if (item == null || item.WasCollected) return false;

        // Resolve enclosing locker/box via GTFO's authoritative ItemInLevel.container reference first, then hierarchy fallback.
        if (!t.ContainerResolved || t.ParentContainer == null)
        {
            LG_WeakResourceContainer? found = null;
            var inLevel = item.TryCast<ItemInLevel>();
            if (inLevel != null && !inLevel.WasCollected && inLevel.container != null && !inLevel.container.WasCollected)
                found = inLevel.container.m_core?.TryCast<LG_WeakResourceContainer>();
            if (found == null || found.WasCollected)
                found = t.Go.GetComponentInParent<LG_WeakResourceContainer>();

            if (found != null && !found.WasCollected)
            {
                t.ParentContainer = found;
                t.ContainerResolved = true;
            }
        }

        if (t.ParentContainer != null && !t.ParentContainer.WasCollected)
        {
            // Inside a locker/box: strictly hidden while closed (zero X-ray), immediately exposed once opened!
            return t.ParentContainer.ISOpen;
        }

        // Loose world/floor item (not in a container): verify pickup interaction is active.
        var interact = item.PickupInteraction;
        if (interact == null || interact.WasCollected) return false;
        if (!interact.IsActive || !interact.enabled) return false;

        var col = interact.m_colliderToOwn;
        if (col != null && !col.WasCollected && !col.enabled) return false;

        return true;
    }

    private static bool HasLineOfSightToItem(Vector3 eye, Vector3 itemBasePos, TrackedItem t)
    {
        // Probe 1 & 2: item center + slightly above shelf surface
        if (!Physics.Linecast(eye, itemBasePos + Vector3.up * 0.14f, LayerManager.MASK_WORLD))
            return true;
        if (!Physics.Linecast(eye, itemBasePos + Vector3.up * 0.34f, LayerManager.MASK_WORLD))
            return true;

        // Probe 3: for items inside an ALREADY-OPEN locker or small box, check LOS to the container's open front/top
        // so standing beside the open door, looking down at the bottom shelf, or recessed box foam rims never block discovery!
        var container = t.ParentContainer;
        if (container != null && !container.WasCollected && container.ISOpen)
        {
            var ct = container.transform;
            Vector3 openProbe = container.m_isLocker
                ? ct.position + Vector3.up * 1.10f + ct.forward * 0.45f
                : ct.position + Vector3.up * 0.48f;
            if (!Physics.Linecast(eye, openProbe, LayerManager.MASK_WORLD))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Zero-SphereCastAll discovery: checks only undiscovered PlacedInLevel items within 10.5m of any player
    /// that are genuinely exposed (container open + pickup interaction active) and have clear line-of-sight.
    /// </summary>
    private static void RunDiscoveryScan(PlayerAgent local)
    {
        var players = PlayerManager.PlayerAgentsInLevel;
        if (players == null || players.Count == 0) return;

        Vector3 localForward = local.FPSCamera != null && !local.FPSCamera.WasCollected
            ? local.FPSCamera.Forward
            : local.transform.forward;

        int playerCount = players.Count;
        for (int i = Items.Count - 1; i >= 0; i--)
        {
            var t = Items[i];
            if (t.Go == null || t.Go.WasCollected || t.Sync == null || t.Sync.WasCollected)
            {
                RemoveAt(i);
                continue;
            }
            if (t.Discovered) continue;
            if (!t.IsPlaced)
            {
                // Recover from any co-op client initial state sync race where Setup ran before PlacedInLevel replicated.
                if (t.Sync.GetCurrentState().status == ePickupItemStatus.PlacedInLevel)
                {
                    t.IsPlaced = true;
                    t.Ammo = ReadLiveAmmo(t.Sync, t.Sync.GetCurrentState());
                }
                else
                {
                    continue;
                }
            }

            Vector3 itemBasePos = t.Transform.position;
            Vector3 itemPos = itemBasePos + Vector3.up * 0.14f;

            // Fast squared-distance pre-filter BEFORE checking container/interaction or linecast.
            bool anyPlayerNear = false;
            for (int p = 0; p < playerCount; p++)
            {
                var agent = players[p];
                if (agent == null || agent.WasCollected) continue;
                if ((itemPos - agent.EyePosition).sqrMagnitude <= DiscoveryRangeSq)
                {
                    anyPlayerNear = true;
                    break;
                }
            }
            if (!anyPlayerNear) continue;

            // Never discover items inside closed lockers or boxes!
            if (!IsItemExposed(t)) continue;

            for (int p = 0; p < playerCount; p++)
            {
                var agent = players[p];
                if (agent == null || agent.WasCollected) continue;
                Vector3 eye = agent.EyePosition;
                Vector3 toItem = itemPos - eye;
                float distSq = toItem.sqrMagnitude;
                if (distSq > DiscoveryRangeSq) continue;

                // For the local player, require the item to be within their forward viewing cone (no eyes in the back of the head).
                if (agent.Pointer == local.Pointer && distSq > 0.25f)
                {
                    Vector3 dir = toItem / Mathf.Sqrt(distSq);
                    if (Vector3.Dot(localForward, dir) < LocalViewCosThreshold) continue;
                }

                // Enforce world geometry line-of-sight with multi-probe check (immune to locker door/shelf self-occlusion, still zero wall/closed-locker X-ray).
                if (HasLineOfSightToItem(eye, itemBasePos, t))
                {
                    Discover(t);
                    break;
                }
            }
        }
    }

    private static void Discover(TrackedItem t)
    {
        if (t.Discovered) return;
        t.Discovered = true;
        t.DiscoveredAt = Clock.Time;
        if (t.Sync != null && !t.Sync.WasCollected)
            t.Ammo = ReadLiveAmmo(t.Sync, t.Sync.GetCurrentState());
        EnsureMarker(t);
    }

    private static void EnsureMarker(TrackedItem t)
    {
        if (t.Marker != null && !t.Marker.WasCollected) return;
        var layer = GuiManager.NavMarkerLayer;
        if (layer == null || layer.WasCollected) return;

        var marker = layer.PrepareGenericMarker(t.Go);
        if (marker == null) return;

        var customSprite = ResourceCatalog.GetSprite(t.Spec.IconKey);
        if (customSprite != null && marker.m_carryitem != null)
        {
            marker.SetVisualStates(NavMarkerOption.CarryItemTitleDistance, NavMarkerOption.CarryItemTitleDistance, NavMarkerOption.Empty, NavMarkerOption.Empty);
            var sr = marker.m_carryitem.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                float nativeWidth = sr.sprite != null && sr.sprite.bounds.size.x > 0.001f ? sr.sprite.bounds.size.x : customSprite.bounds.size.x;
                float scaleFactor = (nativeWidth / customSprite.bounds.size.x) * Plugin.IconScale.Value;
                sr.sprite = customSprite;
                sr.transform.localScale *= scaleFactor;
            }
        }
        else
        {
            var opt = t.Spec.FallbackOption;
            marker.SetVisualStates(opt, opt, NavMarkerOption.Empty, NavMarkerOption.Empty);
        }

        marker.SetColor(t.Spec.Color);
        marker.SetState(NavMarkerState.Visible);
        marker.SetVisible(false);
        t.Marker = marker;
        t.MarkerVisible = false;
        t.LastAppliedAlpha = -1f;
        t.LastTitle = "";
        UpdateMarkerTitle(t);
    }

    private static void UpdateMarkerTitle(TrackedItem t)
    {
        if (t.Marker == null || t.Marker.WasCollected) return;
        string name = t.Spec.DisplayName.Value;
        string title;
        if (t.Spec.AmmoDivisor > 0f)
        {
            int uses = ComputeUses(t);
            title = (t.Spec.IsPack || uses > 1) ? $"{name} x{uses}" : name;
        }
        else
        {
            title = name;
        }

        if (title != t.LastTitle)
        {
            t.LastTitle = title;
            t.Marker.SetTitle(title);
        }
    }

    private static void UpdateMarkers(Vector3 eyePos, float now)
    {
        float pingRange = Plugin.PingBoostRange.Value;
        for (int i = Items.Count - 1; i >= 0; i--)
        {
            var t = Items[i];
            if (t.Go == null || t.Go.WasCollected)
            {
                RemoveAt(i);
                continue;
            }
            if (!t.Discovered || !t.IsPlaced)
            {
                HideMarker(t);
                continue;
            }

            if (t.Marker == null || t.Marker.WasCollected) EnsureMarker(t);
            if (t.Marker == null) continue;

            // Keep displayed uses synced with live replicated ammo & prompt (handles factory spawn, x6 packs, and ResourceStack).
            if (t.Sync != null && !t.Sync.WasCollected)
            {
                float liveAmmo = ReadLiveAmmo(t.Sync, t.Sync.GetCurrentState());
                if (Mathf.Abs(liveAmmo - t.Ammo) > 0.01f)
                    t.Ammo = liveAmmo;
                UpdateMarkerTitle(t);
            }

            float maxDist = now < t.ForceShowUntil ? pingRange : t.Spec.NormalRange;
            float distSq = (t.Transform.position - eyePos).sqrMagnitude;
            if (distSq > maxDist * maxDist)
            {
                HideMarker(t);
                continue;
            }

            // Smooth distance fade over the outer 25% of range + gentle discovery fade-in + ADS fade.
            float dist = Mathf.Sqrt(distSq);
            float fadeStart = maxDist * 0.75f;
            float distAlpha = dist <= fadeStart ? 1f : Mathf.Clamp01(1f - (dist - fadeStart) / (maxDist - fadeStart));
            float fadeIn = Mathf.Clamp01((now - t.DiscoveredAt) / FadeInSeconds);
            float finalAlpha = distAlpha * fadeIn * _adsAlpha;

            if (finalAlpha <= 0.01f)
            {
                HideMarker(t);
                continue;
            }

            if (!t.MarkerVisible)
            {
                t.MarkerVisible = true;
                t.Marker.SetVisible(true);
            }

            if (Mathf.Abs(finalAlpha - t.LastAppliedAlpha) > 0.015f)
            {
                t.LastAppliedAlpha = finalAlpha;
                t.Marker.SetAlpha(finalAlpha);
            }
        }
    }

    private static void HideMarker(TrackedItem t)
    {
        if (!t.MarkerVisible) return;
        t.MarkerVisible = false;
        if (t.Marker != null && !t.Marker.WasCollected)
            t.Marker.SetVisible(false);
    }

    private static void DestroyMarker(TrackedItem t)
    {
        t.MarkerVisible = false;
        if (t.Marker != null && !t.Marker.WasCollected)
        {
            var layer = GuiManager.NavMarkerLayer;
            if (layer != null && !layer.WasCollected)
                layer.RemoveMarker(t.Marker);
        }
        t.Marker = null;
    }

    private static void RemoveAt(int index)
    {
        var t = Items[index];
        DestroyMarker(t);
        ById.Remove(t.InstanceId);
        int last = Items.Count - 1;
        if (index != last) Items[index] = Items[last];
        Items.RemoveAt(last);
    }
}

internal static class ResourcePatches
{
    [HarmonyPatch(typeof(LG_PickupItem_Sync), nameof(LG_PickupItem_Sync.Setup))]
    [HarmonyPostfix]
    private static void PickupSetupPostfix(LG_PickupItem_Sync __instance) => ResourceTracker.Register(__instance);

    [HarmonyPatch(typeof(LG_PickupItem_Sync), nameof(LG_PickupItem_Sync.SetStateFromFactory))]
    [HarmonyPostfix]
    private static void PickupFactoryStatePostfix(LG_PickupItem_Sync __instance) => ResourceTracker.OnCustomDataChanged(__instance);

    [HarmonyPatch(typeof(LG_PickupItem_Sync), nameof(LG_PickupItem_Sync.SetCustomData))]
    [HarmonyPostfix]
    private static void PickupCustomDataPostfix(LG_PickupItem_Sync __instance) => ResourceTracker.OnCustomDataChanged(__instance);

    [HarmonyPatch(typeof(LG_PickupItem_Sync), nameof(LG_PickupItem_Sync.OnStateChange))]
    [HarmonyPostfix]
    private static void PickupStatePostfix(LG_PickupItem_Sync __instance, pPickupItemState newState) => ResourceTracker.OnItemStateChanged(__instance, newState);

    [HarmonyPatch(typeof(LG_WeakResourceContainer), nameof(LG_WeakResourceContainer.OnSyncStateChanged))]
    [HarmonyPostfix]
    private static void ContainerStatePostfix(LG_WeakResourceContainer __instance, eResourceContainerStatus status) => ResourceTracker.OnContainerStateChanged(__instance, status);

    [HarmonyPatch(typeof(LG_ResourceContainer_Storage), nameof(LG_ResourceContainer_Storage.EnablePickupInteractions))]
    [HarmonyPostfix]
    private static void StorageEnablePostfix(LG_ResourceContainer_Storage __instance) => ResourceTracker.OnStorageInteractionsEnabled(__instance);

    [HarmonyPatch(typeof(LG_ResourceContainer_Storage), nameof(LG_ResourceContainer_Storage.DisablePickupInteractions))]
    [HarmonyPostfix]
    private static void StorageDisablePostfix(LG_ResourceContainer_Storage __instance) => ResourceTracker.OnStorageInteractionsDisabled(__instance);

    [HarmonyPatch(typeof(SyncedNavMarkerWrapper), nameof(SyncedNavMarkerWrapper.OnStateChange))]
    [HarmonyPostfix]
    private static void PingStatePostfix(pNavMarkerState newState) => ResourceTracker.OnPlayerPing(newState);

    [HarmonyPatch(typeof(CheckpointManager), nameof(CheckpointManager.OnStateChange))]
    [HarmonyPostfix]
    private static void CheckpointStatePostfix(pCheckpointState oldState, pCheckpointState newState)
    {
        if (oldState.isReloadingCheckpoint && !newState.isReloadingCheckpoint)
            ResourceTracker.OnCheckpointRestored();
    }

    [HarmonyPatch(typeof(NavMarkerLayer), nameof(NavMarkerLayer.OnLevelCleanup))]
    [HarmonyPostfix]
    private static void LevelCleanupPostfix() => ResourceTracker.ClearAll();
}
