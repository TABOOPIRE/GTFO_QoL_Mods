# Changelog

## 1.0.1

- Fixed I2-LP (red) and IIx (yellow) syringes erroneously displaying `x12` from internal GTFO item ammo data; syringes now display cleanly by name only.
- Omitted redundant `x1` suffix on single-count consumables (e.g. `C-FOAM`, `FOG REP`, `MELTER`) while keeping counts for resource packs (`AMMO x1`–`x6+`) and multi-use stacks (`GLOWSTICK x12`, `C-MINE x3`, etc.).

## 1.0.0

- Initial release.
- Event-driven item tracking via `LG_PickupItem_Sync` and `LG_ResourceContainer_Storage` (zero `SphereCastAll`).
- Crisp 128x128 custom tactical vector icons for all 16 vanilla resource pack and consumable IDs.
- Middle-Mouse ping long-range boost, smooth ADS auto-fade, and checkpoint/level cleanup support.
