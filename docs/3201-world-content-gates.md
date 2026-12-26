# 3201: world content gates (tombfogskip, scubalotskip)

2026-12-22. Decompiled code plus the docs/97 profile samples. Built; one off arm in game. Both switches default ON: they
are exact performance skips. Counters 32808-32816 (block `fixes-32808`, 32817-32823 spare).

| part | file |
|---|---|
| shared flags | `mods/ts3fixes/src/WorldContentFlags.cs` |
| hooks | `WorldGate.cs` |
| check | `WorldGateChecks.cs` |
| agent step `worldgate_force` | `ForceWorldGateHandlers.cs` |
| repro | `worldgate-force` |
| queue | `tools/harness/queues/force-worldgate-1222.json` |

## 1. WorldContentFlags

This is one shared answer to the question "does this world have content X at all". A gate costs two bool reads and an
int test.

- **Scan:** `LotManager.AllLots` once, collecting the bits: 1 for tomb or hidden rooms (`TombRoomManager.HasAnyTombOrHiddenRooms`), 2 for diving lots (`Lot.IsDivingLot`).
- **When the content can change:** tomb tables are written only by `TombRoomManager.RetrieveTombRoomInfoFromTombRoomMarkers`, which runs at world start-up, on build/buy exit and on lot import. A lot's type changes only in Edit Town. [verified, decompiled]
  - All of these happen outside live mode.
  - So a listener on `kExitInWorldSubState` marks the flags dirty.
  - The next gate call in live mode rescans.
  - `EventTracker.SendEvent` is synchronous, so the flags are never stale in live mode.
- **Live mode:** a listener on `kEnterInWorldSubState` tracks it.
- **When a gate falls back to EA:** before the world is loaded, outside live mode, and after a failed scan. In those cases the gate says "unknown" and EA's own code runs.
  - This keeps EA's build-mode marker scan in `IsObjectInATombOrHiddenRoom`.
- **Unbounded worlds:** the scan is linear in the lot count and runs only after a mode change. A streamed world would also mark the flags dirty when a region with lots loads (not wired here; there is no streaming yet).

## 2. tombfogskip

`TombRoomManager.IsObjectInATombOrHiddenRoom(obj, bool)`, `IsObjectInAFoggedRoom(obj, bool)`,
`IsPointInAFoggedRoom` and `IsPointInATombOrHiddenRoom` work in three steps:
1. walk the parent chain (`GetObjectWhoseRoomWeCareAbout`);
2. read `LotCurrent` or `GetLotAtPoint` (native);
3. find the lot's tomb table empty and, in live mode, return false.

Who asks:
- autonomy, for every pair: `CheckAvailability` (tomb), `CommonTests` (fog) and `CacheValuesToOptimizeTestFunctions`;
- `ReactionBroadcaster.GetInRadiusSims`, for every Sim it pulses;
- the klepto swipe test.

docs/97 §3 counts 125 samples: 5.8% of scoring, 0.27% of all managed time [measured].

**Fix:** when no lot of the world holds a tomb or hidden room, the hooks return false at once. That is EA's answer.
In tomb worlds (Al Simhara, Shang Simla, Champs Les Sims, and any world with placed tomb markers), EA's per-lot path runs
unchanged.

**World flag compared with a per-lot memo (the lead's first proposal).** A per-lot or per-search memo still pays the
parent walk and the native `LotCurrent` read for each call, and those are most of the 125 samples [inferred from the
method bodies: the table test itself is one dictionary count]. The world flag removes every step, so in non-tomb worlds
it should save close to the whole 0.27%, against a fraction of it for the per-lot memo [estimate].

The repro times both arms on the same objects (`tomb/fog us`) to replace this estimate with a measurement. The per-lot
fallback in tomb worlds is EA's own code.

## 3. scubalotskip

With Island Paradise installed, `InteractionDefinitionUtilities.ScubaLotTests` runs for every interaction test. It
reads the target's level and lot, the hit lot for terrain, or an inventory owner's lot. It refuses only when one of these
lots `IsDivingLot` [verified]. With no diving lot in the world, its answer is always Pass. docs/97 §3: 63 samples, 2.9% of
scoring [measured].

**Fix:** Pass at once when the flags show no diving lot.

## 4. Switches and counters

| switch | tuning | default |
|---|---|---|
| `tombfogskip` | `kTombFogSkip` | ON |
| `scubalotskip` | `kScubaLotSkip` | ON |

Each switch has its own hooks, and each hook goes in only when its switch is on at load. With the runtime switch off, a
hook runs EA's path and counts "would".

| slot | counter |
|---|---|
| 32808 | content scans |
| 32809 | last content bits |
| 32810 | tomb and fog calls answered at once |
| 32811 | tomb and fog would |
| 32812 | tomb and fog errors |
| 32813 | scuba tests answered at once |
| 32814 | scuba would |
| 32815 | scuba errors |
| 32816 | flag errors |

The skips are exact: they return EA's own answer, so there is no gameplay change. No tuning, route, teleport, save change
or player order is involved.

Overlap:
- `AutOffload` (docs/208) has its own tomb test inside its candidate builder; it is untouched.
- The `[AutShadow]` worker does not model these statics.

## 5. Further gate candidates (not built)

The user asked for the same gating on other checks that only matter with some content. A pass over the per-pair test
and scoring path (`CommonTests`, `CheckAvailability`, `CalculateScoreForObjectInteraction`, `ScubaLotTests`) and over the
docs/97 sample table found only these two gates with measured cost. The other content checks are already behind a
cheap pack flag, season flag or field read, so a world flag would not save anything measurable:

| check | where | why not built |
|---|---|---|
| Showtime performer show | `CommonTests` | `IsInstalled(EP6)` plus two field reads; no samples |
| Supernatural zombie | `CommonTests` | `IsInstalled(EP7)` plus one field read |
| Seasons heavy snow (`IDisallowInteractionsInHeavySnow`) | Autonomy | `SeasonsManager.Enabled` first |
| Rain and hail shelter | scoring | `SeasonsManager.Enabled` and the current weather first. The cost when it does run is an instance allocated per outdoor pair (lead C3), which is a rain-time cost, not a world one |
| Vampire daylight | scoring | `IsOutside` plus an occult flag |
| Kleptomaniac swipe, broadcaster tomb filter | | already covered by `tombfogskip` |

Candidates outside these paths (celebrity, university, resort and tower, pets and horses, holiday and festival
alarms) were not profiled. A census of their alarm and per-Sim costs should come before any gate.

## 6. Proof plan

The forced repro `worldgate-force` runs on a save in a world with no tomb or diving lot. It asks the four tomb and fog
statics and `ScubaLotTests` for the active Sim and up to 64 objects of its lot, 200 rounds, and times both arms.

| arm | expected verdict | counters |
|---|---|---|
| off | `BROKEN`: EA's path | would 32811 and 32814 rise |
| on | `FIXED`: answered at once | skipped 32810 and 32813 rise |

Both arms must give the same answers, and the errors must stay 0. One load so far (2026-12-22, Bridgeport, off arm): scuba would 1300, tomb would 0. Bridgeport is the wrong world for the tomb half: its apartment buildings have hidden rooms (docs/4601), so `tombfogskip` stands aside there and EA's path runs, as designed. It saves time only in worlds with no tomb and no hidden room. The step now prints the content bits and answers `NOCASE` in such a world; run it in Sunset Valley.
