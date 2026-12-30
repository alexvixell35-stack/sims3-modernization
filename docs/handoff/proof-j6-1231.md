# proof-j6-1231: J6 aged-lot clouding proof

Job `cloud-j6-aged-sv` (tools/harness/repros.json), queue `tools/harness/queues/proof-j6-1231-ea.json`, pin clfinal1231d-ea169. Not run. Job `cloud-j6b-ce-ol` added. About 33 + 15 min (estimate).

## Switch to evidence
| Switch | Evidence |
|---|---|
| kCloudedCatchUp | lot line with a non-none `mechanisms=` (Plant.EvaluatePlantGrowth), CloudedCatchUp.cs:383 |
| kCloudedCatchUpSeasonJump | `season-skip=[1-9]`, CloudedCatchUp.cs:211, 385 |
| kCloudedCatchUpFishingSpots | `Fishing...:n` in mechanisms, CloudedCatchUp.cs:326-328 |
| kCloudedCatchUpCoopEggs | `coops=n coop-eggs=n`, CloudedCatchUpCoop.cs:51-57 |
| kCloudedCatchUpCost | `slices=n` (off prints `cost=off`), CloudedCatchUp.cs CxCostTail |
| kCloudedHolidayLights | `holidaylights in ... reapplied` / engine kept, CatchupTimed.cs:85 |

## Forced since (2026-12-31, unverified in game)
| Switch | Trigger | Hard line (queue logRequire) |
|---|---|---|
| kCloudedWildflowerSkip | spring + wildflower + pagein-due | wildflower skip n>=1 |
| kCloudedSpawnerCatchUp | none: page-in of any born spawner lot | ObjectSpawner.TriggerSpawn:n |

Risks (unverified in game): Sunset Valley may have no born spawner lot; the trigger steps now read HOLLOW when their precondition is missing.

## Not proven by this job
| Switch | Why | Smallest log line needed |
|---|---|---|
| kCloudedCatchUpPlausible | only visible when a cap bites (`never-skip=`) | count of damped alarms, CloudedCatchUp.cs:268 |
| kCloudedCatchUpStaleOnce | `stale-skipped=` only if a daily alarm falls outside its span | none; not forced |
| kCloudedShopStock | logs nothing | DiagLine at CloudedSpawnerSweep.cs:130 |
| kCloudedSmallReplays | needs a lot with DigitalFishTank, ClothingPedestal or MinorPetBirdLarge | count line in CbSmallReplay |

## Open points
- Unverified in game: the coop needs the Store coop package (else the job goes HOLLOW at `catchupcoop`); the Sunset Valley pick lot having fishing spots (sibling season-jump requires it); holiday-lights ops on Sunset Valley (sibling runs Bridgeport).
- Ticks past the first page-in: the lot is paged in once before the coop is placed, then re-clouded.

## Checks
- `repro-wiring-selftest.ts` without arguments exits 2 as usage only. With `--self-check`: ok, 38 cases, rc 0.
- Camera: distance now measured (step with `cameraFarFrom`, placeholders filled, 700 m for eye and target against the `lot_info` centre, else HOLLOW). The open point above is closed in code, unverified in game.

- 12-31 checks: repro-order-check, fixes-require, queue.ts self-checks ok; test-audit --at write rc 0; queue dry-run both jobs OK, reach 0 errors. selftest-all not run.

## Aged-lots audit fixes: applied (no game run)
J6 no longer forces the NPC party or a fire; a venue lot is re-clouded (recloud-kind:venue) before the clock jumps and before wildflower, and recloud-in runs before the left-0 wait. kCloudedSpawnerCatchUp is a final hollow log_match. J6b has no hold, recloud or meteor steps and requires `spawners>=1 changed=1`.

## Open: own jobs still to write
| Switch | Why it left J6 | Notes |
|---|---|---|
| kCloudedNpcParty (OPEN) | party host is random and its home is loaded | job cloud-j6-party-sv: wait for CloudedBornCheck recloud-npc to report no loaded NPC home, then party, then `npc party home .* paged=1`, hollow (unverified proposal) |
| kCloudedCatchUpFireDamp (OPEN) | fire block removed from the aged job | job cloud-j6-fire-sv: start_fire on the out lot, no clock jumps, recloud-in, require `fires-out=[1-9]`, hollow; fire on an out lot is inferred |
| kCloudedMeteorSkip (OPEN) | hold, recloud and meteor steps removed from J6b | no job forces it now |
- 12-31 after the audit fixes: repro-wiring --self-check, repro-order-check, fixes-require, queue.ts and walk-target self-checks ok; queue regexCases ok; test-audit --at write rc 0; dry-run both jobs OK, reach 0 errors. No game run, selftest-all or gate.

## 12-31 second audit: fixed (no game run)
- Blockers: wildflower step needs `can-spawn True` and a hard `wildflower skip` step follows; cost needs `cache=hit` (hard) and 2+ slices (hollow); holiday lights proof is only `engine=0 recorded=1 reapplied=1`, else HOLLOW; queue forbids `threw=`; last `catchupstate` needs dirt and eggs; fish tank line has its own hard step.
- Found while fixing: three J6 `catchupstate` mustMatch used `season=Summer .*` / `Winter .*`, but CxState prints `season=Winter/frost0.00`: they could never match.
- Should-fix: wildflower placed or dropped (hard), placed `ok=1` (hollow: EA spring / placement conditions); arrival pass hollow step in J6b; hollow texts on `catchuppage` and re-cloud wait; pick note; `recloud-instate` check that the first venue lot (J6; J6b has none) is still out.
- Risk: if the engine keeps holiday lights on a re-clouded lot, J6 reads HOLLOW and stops before the last steps (slicing, placed, TriggerSpawn).
- Checks: test-audit --at write rc 0; dry run both jobs OK, reach 0; fixes-require, repro-wiring (38 cases), repro-order-check ok; 2323 repro ids. No selftest-all, gate or game run.

## 12-31 aged-lots audit, second round (no game run)
- The 12 bare `log_match` steps now need `(?!none$)`. Queue forbids a dropped due wildflower (spring=1 same-spring=0 can-spawn=1) and a `clouded-catchup: ... FAIL` line.
- Holiday lights block is last, with a hard `holidaylights in` check (same lot, any engine value) before the engine read.
- soft: venue `recloud-instate`, slices, wildflower placed ok=1, TriggerSpawn. `softVerdict` (repro-loop.ts) turns PASS into FAIL; verdict.ts reads a hollow text as HOLLOW. Never PASS.
- Caveat: verdict.ts ranks a hollow line above other FAILs, so a soft HOLLOW plus a later real FAIL reads HOLLOW. Read the `soft failures` list. logForbid hits still read FAIL.
- `pagein-due` accepts `FAIL no lot` (refused or deferred) and the placed|dropped poll (180 s) judges it. First catch-up check polls 300 s. J6b timeoutMin 90.
