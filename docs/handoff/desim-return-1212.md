# Handoff: desim return (2026-12-12, fourth agent, context cap). Repro and queue draft written; ts3fixes compiles; selftests and game NOT RUN

Branch `bugfix/desim-return-1212` from `merge/integration-1212d` @e8593fa72. Design: docs/handoff/liveness-release-gate-1212.md sec. 5.

## Built (mods/ts3fixes/src)
- `DesimReturn.cs` (new), pure rules `RetClaim` / `RetStep` in `UnloadDesimCore.cs`. Both switches default OFF in code and TUNING_XML.
- `kCloudedDesimReturn` (`clouddesimreturn`): claims (`sDs`) whose Sim is gone go on `sUdRsLater`; `DrTick` replaces `UdReinstateLaterTick`:
  one make per second, oldest first, entry point unseen, home not being clouded or queued, no save, not paused. 3 tries, 10 s apart
  [assumed], then "gave up": the claim stays, so the next save or load still makes it.
- `kCloudedHomesKeepOccupied` (`clouddesimkeep`): `KoHold` in `RcOutIter` (second pass, save-complete, in-play trigger) and in `HlStep`
  before a houseboat unit op. Harness re-clouds are not asked. An out home with a waiting resident pages in, one per 10 s [assumed].
- A Sim EA made ends the claim (`DsBuilt`); the make needs `CreatedSim == null`. Household, selected, unknown: `UdRsDecide` -> `IsPlayerDesc`.
- Counters 9248-9255 (reserved `fixes-9248`): removed, returned, by others, waiting (gauge), gave up, load entries made, home page-ins,
  homes kept. Log line `desimreturn: removed= back= other= gone= waiting= ...` when a value changes; harness op `cloudedborn desimreturn`.
  Per world: removed = back + other + gone (Sims with a home only).

## Point 3: yes [verified in code]
`UdLive` -> `ClearArea(clouded: true)` fades the Sim, counts it as "desim in flight", returns false; `UdLive` then gives the must-load
reason and `CbStep` pages the lot in, without its resident. With `clouddesimreturn` on, `ClearArea` removes nobody on a lot that is
already out; the lot pages in as before, with the Sim.

## Saves [read in code, not run]
No mod data. The claims are memory only. `DsBeforeSave` makes every claim (or direct save arms it) before EA writes, also one that gave up:
the file holds the same Sims as today. After a carry save `DsResumeTick` removes the Sims of out homes again, as today; they then wait again.

## Review 2026-12-12 (second agent): found by reading, fixed, NOT COMPILED
- A clouded home paged in for a resident who is away, dead or has a role: `RetDecide` asks the clouded home last, `UdAway` before each act.
- A Sim that moved out was made at its old address: no home now = dropped.
- One entry that threw stopped the whole return every second: a throw is a failed try of that Sim only (`DrFail`).
- The oldest home that cannot load took every page-in slot: after a request its resident goes to the end of the list.
- `KoHold` kept homes of far-held residents (far-Sim owns them) and of away residents loaded for good: both no longer hold a home.
- No make in travel, CAS, build / buy, Edit Town, play flow (`DrHeld`). A harness op other than `recloud:<ids>` counts as busy for all homes.
- Cost: the away scan and the camera test run only for an entry that may act now. The log line no longer repeats when the camera moves.
- Duplicate Sim, world change, save: no fault found. Cycle with the 1212d trigger: bounded by its minimum live time and out cap, plus the 10 s page-in gap.

## Written, not run
- `tools/selftest/unloaddesim`: RetClaim, RetDecide, RetStep cases, 11 source pins, 15 mutants (`run.ts --mutate`). A text check
  found each mutant anchor once and each pin true; nothing was compiled.
- `householdexempt`: the sweep now reads DesimReturn.cs, one row added. DesimSave.cs is still outside the sweep (7 scope lines).
- `-on` in integration-1212d.md has `clouddesimreturn`, `-homeskeep` adds the keep switch. No package is built.

## Decisions of 2026-12-12
- Liveness counts only for what the household or the camera sees. `clouddesimreturn` alone is the candidate (homes cloud, residents wait);
  both switches are the fallback, package variant `-homeskeep`. `-on` has only `clouddesimreturn`.
- Far-Sim goes ON in the release of 2026-12-19. Another agent plans the far-Sim switch set for 1212d.

## Repro and queue (never run in the game)
Queue `tools/harness/queues/desim-return-1212.json`, pins are placeholders (`integration-1212d`, not built). Sunset Valley, new game, Monday 06:00,
household held at home, three NPC homes cloud, ten game hours, then per job:
| job | repro | switches | about | passes when |
|---|---|---|---|---|
| 1 | clouded-desim-return-sv | return | 32 min | removed = back + other + gone; back when the home pages in; same after save and reload; the log says how many still wait |
| 2 | clouded-desim-return-homeskeep-sv | return + keep | 32 min | the same and gone = 0; homes-kept >= 1 |
| 3 | clouded-desim-return-ctl-sv | none | 23 min | inverted: at least one NPC is still gone, also with its home loaded |
| 4 | clouded-desim-return-far-sv | return + far-Sim | 34 min | a far record held >= 1, then as job 1. PLACEHOLDER switch set |
- New test parts: `npc_ledger returns`, `save minHomeM`; agent `npc_records` gives `bodies` and `home_m`; `clock_hour` takes a weekday.
  The agent package must be built from this branch or later, else `returns` passes without the duplicate check.
- Livecensus is read before the save and at the end, information only. It counts per NPC within 60 m, on the street, arrivals at the household home.
- Job 2 has the keep switch off during the removals only: with it on, the home is asked back at once and the ledger would see nobody gone.
- Before arming: real pins, the version read-back line, the far switch set of job 4. Whether the second pass meets an occupied home (job 2) is [inferred].

## The change that acts with both switches off: kept, on purpose
`FarSimT4.cs:131`: an NPC whose far-Sim rebuild failed is now a claim (`DsClaim`), so the next save makes its Sim. Before, it stood only on the
in-memory return list (`UdReinstateLater`), so a save before its home came in was written WITHOUT its Sim [verified in code]. The record
(SimDescription) was in the file; the body was not, and came back only through our load-time return, never in a game without the mod. Same
fault as desimsave-1211, so it is not behind `clouddesimreturn`. `DirectSave.cs:172` only replaces the same claim by the shared function.

## Can a waiting Sim still come as a visitor, walker or venue guest?
No [verified, docs/1002 sec. 1, S1, S2, S4]: visits, venue population and street life come from a live Sim's own autonomy. Party guests (S5) and
EA's own service pool (S3) are made from the description, so those still work. EA's venue target shrinks with the live count too (S2).

## With far-Sim on: do removed Sims become far records?
- Partly [verified in code]. `ClearArea` offers the NPC to far-Sim first (`unloaddesimfar`, FarTake.cs); a taken one is a T4 record held at its
  home while the home is out, and G1 reads exactly those records (`sFt4.Ids()`, Liveness.cs). Parked T3 Sims are its second source.
- Refused ones go to the stub: not young adult or adult, a career or role far-Sim does not take, a home within R_far + gap of a viewer
  (`HoldStays`), seen, time-out, or the far driver not running. They are claims, not records: G1 and G2 do not see them.
- So `clouddesimreturn` stays needed for: refused NPCs (children, teens, elders, near homes), and a failed far rebuild.
- Smallest hook: in the G1 pick (Liveness.cs, after the `sFt4.Ids()` loop) add the waiting list `sUdRsLater` as a fourth kind `CWait`, last in
  order, made by `UdRsInstantiate`-like code at an unseen spot, then the same venue push (`FsvPush`). About 1 h with selftest, one live job.
  Without the far driver G1 does not run at all (it ticks on the far frame).

## Design only: people near the household or camera (nothing built)
1. Venues and visits: G1 (venues) and G2 (visits) with far-Sim on, plus the `CWait` hook above. G2 draws from T4 records only; `CWait` there is
   the same kind of addition [inferred, G2 code not read line by line].
2. Street walkers: no picker exists in EA. Smallest version: G1 with the Sim made on a road or lot entry 80-250 m from every viewer and off screen,
   then EA's `VisitCommunityLot` to the venue G1 chose. The walk there is the street life; no separate walker system.
3. How many: do not aim at a fixed 8. Let r = removed residents / all residents (both known without a vanilla run). The live NPCs near the viewer are
   then about (1 - r) of vanilla, so target = live near / (1 - r), capped by EA's `GetTotalSimsRequired(hour)` and a hard cap. [inferred: assumes the
   removed Sims would have been spread like the others; check with livecensus]. Near r = 1 the cap decides.
4. Who: reuse `LgIdle` (awake, not at work or school, teen or older); venue by EA's demand, visits by relationship and EA's 3-day limit. Never role,
   service, household, selected or unknown-scope Sims (`IsPlayerDesc`).
5. Afterwards: go back to waiting once unseen, do not page the home in. Going home pages it in through the Instantiate / destination hooks, which undoes
   the clouding. Needs one new rule: a woken Sim that leaves for a clouded home and is unseen is claimed again (`DsClaim`) after its fade.
   Limits: one make per 3 sim frames (docs/325, as G1), at most the target number woken, a woken Sim stays at least 2 game hours.

## Left, in this order
1. `tools/selftest/recloudtrigger/run.ts` is in no class of `tools/selftest-pure.txt` (inherited from 1212d, suggested PURE): `selftest-all` refuses to
   run until it is listed. The 1212d branch should fix it once.
2. unloaddesim, householdexempt, directsave, recloudtrigger, savecomplete, cloudinggates, npc-ledger mutants (5 new), then `--mutate`.
   `run-mutants.ts --dry` really runs mutants.
3. DesimSave.cs into the household sweep (7 scope lines). NOT STARTED.
4. PLAN.md, fix ledger, docs/index.md, docs/registry.md slot text, docs/51 (3 tries, 10 s, 10 s assumed; the target formula above). NOT STARTED.
5. Registration, gate, real pins.

## Homes the keep switch holds loaded (offline estimate, 2026-12-12)
| | Sunset Valley | Bridgeport |
|---|---|---|
| home lots in the world file | 63 | 53 |
| with a household (docs/data/clouded-world-scan-1205.csv) [counted] | 38 | 31 (23 apartment lots) |
| with a Sim on the lot at a new game (docs/370 sec. 12) [measured] | 37 | 24 |
| lots the second pass fed in one log (2026-12-12 fold smoke) [counted] | 41, of them 26 with a household | no log with the second pass |

So at a load the keep switch holds up to 26 of those 41 Sunset Valley lots loaded (37 homes in all at most), and 24 to 31 homes in Bridgeport
[inferred: residents are at home at a load]. Only 15 of the 41 then still cloud. By day, with residents at work, fewer are held: not measured.
This undoes most of the NPC home clouding: decided 2026-12-12, the keep switch stays off in `-on`. Far-held residents do not hold a home.

## Vanilla: residents without a Sim after a load
- EA makes no resident at a load. The Sims are objects in the save; `SimDescription.PostLoadFixUp` only makes boarding-school children without
  EP4, the travel code only travellers and new children [verified in the decompiled code, also docs/324 sec. 5.3]. A resident saved without a Sim
  stays without one until something in EA asks for it.
- That is rare: 17 load counts in old logs, 15 with no such resident, 2 with one (the same job twice) [counted].
- Rule (2026-12-12): the live population matches vanilla. The code did more than that: every such resident paged its home in.
  Changed: only a claim (`sDs`) pages a home in or holds it (`RetLoadsHome`, `KoHold`). Others wait until their home comes in by itself.
  Unchanged from master: a resident without a Sim whose home is loaded is still made once after a load (repairs saves of older builds).
- A game restart, without mod data: every save we write holds a Sim for each NPC we removed (`DsBeforeSave`), or, with kDirectSimSave, EA's own
  `SendSimHome` alarm for it, which `DvLoad` turns back into a claim. So a resident that has neither is not ours. Exceptions: a travel save
  written after a failed make (logged "TRAVEL save written with no Sim"), and saves of builds from before the save fix: those wait for their home.
- Also changed: `DsClaim` is the one way to make a claim (stub, direct save load, failed T4 rebuild), so `removed` counts all of them. With both
  switches off the failed T4 rebuild is now also a claim, so the next save makes that Sim. An NPC `DvTick` still holds is not made (`DrFar`).

## Pre-mortem
- Many waiting residents after a load: homes page in one per 10 s; a save-load deferred home pages in in one call (a hitch).
- A home the camera looks at all the time keeps its resident waiting (`wait-seen`).
- How many homes fewer cloud: see the estimate above, not measured in play; read `homes-kept` and the second-pass "fed=" line in the first run.
