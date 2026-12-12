# Changelog

## 1.0.2

- Fixed intermittent missing icons when opening lockers and small resource boxes (both solo and co-op):
  - Hooked both `LG_WeakResourceContainer.OnSyncStateChanged` and `LG_ResourceContainer_Storage.EnablePickupInteractions` directly, reading native `m_pickupInteractions` and `ItemInLevel.container` so every locker and small box item registers reliably regardless of hierarchy.
  - Upgraded discovery line-of-sight to a multi-probe check (including locker front openings and small-box top openings) so open doors, shelf lips, and recessed foam rims never block icons while keeping zero closed-container / wall X-ray.
  - Made `LG_WeakResourceContainer.ISOpen` authoritative for contained items (immune to temporary door-animation `interact.IsBlocked` flickers) and added co-op client `PlacedInLevel` state recovery.
  - Added automatic `ItemDataBlock` slot/name fallback matching so all R7/R8 variant Glowsticks, packs, and consumables (even with alternate `persistentID`s) display cleanly.

## 1.0.1

- Fixed I2-LP (red) and IIx (yellow) syringes erroneously displaying `x12` from internal GTFO item ammo data; syringes now display cleanly by name only.
- Omitted redundant `x1` suffix on single-count consumables (e.g. `C-FOAM`, `FOG REP`, `MELTER`) while keeping counts for resource packs (`AMMO x1`–`x6+`) and multi-use stacks (`GLOWSTICK x12`, `C-MINE x3`, etc.).

## 1.0.0

- Initial release.
- Event-driven item tracking via `LG_PickupItem_Sync` and `LG_ResourceContainer_Storage` (zero `SphereCastAll`).
- Crisp 128x128 custom tactical vector icons for all 16 vanilla resource pack and consumable IDs.
- Middle-Mouse ping long-range boost, smooth ADS auto-fade, and checkpoint/level cleanup support.
