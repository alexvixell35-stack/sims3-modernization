# proof-j3-1231: J3, automatic re-cloud after play (one job, not run)

Queue `tools/harness/queues/proof-j3-1231-ea.json`, repro `proof-j3-recloud-sv`, pinned `clfinal1231d-ea169`, about 35 min (estimate, not measured; job cap 90 min; step limits add up to about 3 h, only reached when waits run out).

| switch | trigger in the job | line required |
|---|---|---|
| kCloudedRecloudAuto | household leaves the Jolina home, camera to the map corner | `recloud-auto: distance camera`, `recloud-auto: lot=0x6C11001CBF267060 out` x2 |
| kCloudedRecloudHomes | the home's only resident is away | same `out` lines, `RcIsOut` true, no forced take-out |
| kCloudedRecloudState | camera page-in, then the resident returns | `recloud in lot=... state=equal` x2; any `differs` fails |
| kCloudedLeftovers | household guitar left on a park, trigger takes the park out | `cloudedleftovers: returned Guitar`, park `out=1`, guitar family=1 |
| kCloudedRecloudRouteCross | NPC routes during the day (not forced) | report only: `recloud proof: ... kCloudedRecloudRouteCross=N` |

The park is chosen and the guitar placed by test commands (`CloudedOwnedHoldCheck` census and park); the take-out itself is the trigger's.

Open, not provable here:
- kCloudedRecloudNpcCancel: no existing step makes the trigger cancel an unseen NPC's use for sure. Grep the log for `recloud npc-cancel` after the run.
- kCloudedRecloudFarRoute: needs a far route end folded out of a stamp, no step forces it.
- kCloudedOwnedHold: with leftovers on the line is mostly `cloudedleftovers:`; no refusal forced.
- kCloudedTakeoutEndDefer: rare (time-cap flush). kCloudedRecloudKeep: needs its own new-game pinned-lot case.

## Audit fixes (2026-12-31, nothing run in game)

- Camera page-in miss is a FAIL. The park must answer `out=1` before the guitar check. Trigger held (`recloud-auto:off`) from the switch read-back until the park is chosen.
- After reload: wait for `CloudedBornLeft` = 0, `reload equal` 1 or more, guitar check last.
- Skip causes: `recloud-auto:sum` is written before each home-out wait (ts3native.log).
- RouteCross, RecloudKeep and OwnedHold are report only (grep the log).

Camera distance (2026-12-31, after merging 77dbcd39bc; nothing run in game):

- Both home-out waits are preceded by `camera_away` {lot: home, park}: 600 m or more from the home and the park, proven on the read-back, else HOLLOW. `park` (second lot, camera-pose.ts) is kept from the `CloudedOwnedHoldCheck park` answer.
- `hollow` removed from the two home-out waits and the `home-outs` wait: no take-out reads FAIL. An NPC visitor holding the home also reads FAIL; read `recloud-auto:sum`.
- `lot_objects` step dropped (back since the second audit, beside each `sum`).

Left open:
- A park too near to the home (household ring) reads HOLLOW at the `out=1` wait; the camera proof does not cover that ring.
- Park steps stay before the save: a park failure still hides the reload part. Moving them after the reload would lose the guitar-after-reload check, and `OhPark` after a reload is unverified.

Second audit (2026-12-31, nothing run in game):

- Two new games (copy of `cloudedleftovers-sv` steps): game 1 marks, game 2 has the born lots; `OhPark` picks only born lots.
- Park `state`/`fam` checks moved to just before `save_game`: an occupied lot (library, Jamie) never goes out.
- Forbidden: `cloudedleftovers: FAILED`, `the household's (Guitar)` (else a leftovers failure reads HOLLOW). The second also fires if the trigger asks for the park while the guitar cannot move (in use, park is the active lot): read the refusal before blaming leftovers.
- `lot_objects` (`sims`) on the home beside each `sum`; `recloud-auto:off` before `main_menu`/`load_save`; `dialog_expect` 900 s (the agent caps the window there), re-armed before game 2 and the reload.

## Second job (read in source 2026-12-31, not built)

NpcCancel can fire (CloudedRecloudTrigger.cs, CloudedRecloudNpcCancel.cs):
- `RtLotRefusal` sets `Movers.Cancel`; `RtNpcHold` asks `RtNcAsk` for a non-household Sim that uses the lot but is not on it (`RcSimUses`, CloudedRecloud.cs:591: a queued interaction targeting the lot counts). The cancel is sent only when nothing else holds the lot (`RtNcCancelNow`).
- Blocks (`RecloudCore.NpcCancelBlock`, RecloudCore.cs:1123): household/unknown, seen (`TownieUnseen`, Fixes.cs:5850; a Sim not standing, so in a vehicle, counts as seen), role/service, pregnant/guest tie, with household, protected or non-EA interaction, other situation. A block logs `recloud npc-cancel blocked (<cause>)`.
- Jamie: not the active household, so household scope does not apply while `UdPlayer` is false (not read back in game).
- One lot per round, farthest first, refused lots skipped in the same round; scan every 10 s, `recloud-auto:now` forces one. So let the trigger drain the other lots first, then `recloud-auto:off`, Jamie to the library, `sim_go_home`, `recloud-auto:on` + `now`.
- Camera: `camera_away` {lot: home, park: library 7787005354294925872} proves distance from both (`park` is any second lot).
- HOLLOW when not fired: an until on local op `log_match` (repro.ts:62) for `recloud npc-cancel cancelled .*lot=0x6C11001CBF267060` with `hollow`; read its answer shape first.
- After it: `RcIsOut` true, then `sim_go_home` Jamie again must arrive and page the home in (not stuck: FAIL).
- Not checked: the type name of the go-home interaction against `kNcProtected`; whether she takes a car from the library (then blocked, HOLLOW).

FarRoute: only the use in `RtRouteTo` was read (CloudedRecloudTrigger.cs:671-683: a household Sim's route with an end far from the lot is still walked for references). It needs a household walker, not an NPC. The stamp side that stops seeing a household far route start, and a log line of its own, were not found yet: no trigger claimed.

Unverified:
- Nothing run in game.
- The `recloud proof:` line is not in the pinned build (branch feature/proof-lines-1231): repin before running, or that logRequire FAILS and preflight calls the format unknown.

Next step: repin to a build with the proof lines, `queue.ts <queue> --dry-run`, run.
