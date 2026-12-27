# 381: Clouding player settings (Apex settings PR plan)

Status: plan only, nothing built. Decided 2026-12-06 with Rodney; PR to Apex Radiance in the week of 2026-12-07.

## Goal
Let players choose how much of the world is clouded (lots paged out under fog, docs/370) without editing files.

## Split
| Part | Where | Why |
|---|---|---|
| Clouding level slider + lot-type toggles | Apex Radiance settings UI (PR) | Players already use it; avoids modding the TS3 options menu (hard, 4-8 h, risky) |
| Per-lot "Keep loaded" / "Cloud now" | In game, ts3fixes lot interaction | Only the game knows the clicked lot and the refusal reason |
| Logic and source of truth | Our ini `[Clouded]` keys, read by ts3fixes/ts3native | Logic stays ours (Apex owns engine/memory, we own script/routing); players without Apex keep the ini |

Label it "World streaming / clouded lots", not only memory: clouding also cuts load time and stutter.

## Settings
- `[Clouded] Level=` off / light / normal / aggressive. It maps to distance rings from household + camera and a loaded-lot cap.
  - normal: cap ~30 loaded lots, the proposed default.
  - aggressive: cap ~15, opt-in for heavy CC / low headroom.
  - The cap is a ceiling, filled by distance first (dense areas like downtown Bridgeport may need more).
- Lot-type toggles (advanced, off by default): never cloud community lots; never cloud NPC homes.
- Per-lot overrides are stored in the sidecar file, never in the save (no mod data in saves).
- First version applies at the next world load. A live change needs an Apex -> native reload signal; that comes later.

## Rules that stay whatever the player picks
- The household lot and lots near a household Sim never cloud, even on click; the UI shows the reason ("Household nearby").
- Lots that can't cloud yet (holder-matrix "never" families, docs/data/clouded-holders-matrix-*) show greyed out with their pin reason.
- Click-uncloud pages the lot in with a short fog fade; it may hitch briefly.

## Expected gain (inferred, not measured)
| Loaded lots | Clouded (of ~90-100) | Less in TS3W.exe |
|---|---|---|
| 20-30 (normal) | ~60-70 | ~100-500 MB |
| 10-15 (aggressive) | ~80-85 | ~150-650 MB |

The basis is ~2-8 MB per furnished lot (objects plus Mono, routing clone ~0.4-0.5 MB per lot from docs/66, and lot-only model data). The fixed base (exe, Mono, terrain, streets, household Sims, shared models) doesn't shrink. With the Apex bridge, textures already live out of process, so the gain is smaller than on plain EA. CC-heavy lots and big worlds (Bridgeport, Isla Paradiso) give the most.

Aggressive costs more page-ins near the camera (fog and small hitches), so it stays opt-in.

## Effort (wall clock, agents)
| Piece | Effort |
|---|---|
| ini level -> rings + cap | ~1-2 h |
| Apex settings PR (slider + toggles writing the ini) | ~1-2 h if their UI has an ini-backed option pattern (not checked) |
| Per-lot interaction on the re-cloud path (`RecloudDecide`) | ~3-5 h |
| Sidecar for the overrides | ~1 h |
| Lot-type toggles | ~1-2 h |
| Greyed lots with reason | ~2-3 h |
| Tests | 2-4 game jobs + 1 night: click near household refuses, click-uncloud with a Sim arriving, save/reload of overrides |

## Before setting the default
- Memory A/B per world with [MemDiag] (off vs 30 vs 15 loaded, same save and game time: private bytes, largest free block), about 15 min per world.
- Hitch p99 during camera pans at 30 vs 15.
- If 30 shows no extra hitches and 15 does, 30 is the default and 15 stays the aggressive opt-in.
- These are timing-style runs, so they wait until the correctness-only phase ends.

## Order
1. Ini level plus the Apex PR.
2. Per-lot click and sidecar.
3. Lot-type toggles and the greyed-lot display.
