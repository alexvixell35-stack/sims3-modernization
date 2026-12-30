# Sunset Valley park: 10.4 Sims in vanilla, 2.1 with clouding and far-Sim on (2026-12-13)

## Builder (bugfix/far-park-crowd-1213, 2026-12-13): done / left / next

Branch `bugfix/far-park-crowd-1213` on dev, from `feature/far-sim-1212e` 6a6e62128 plus the triage commit below. Worktree `.claude/worktrees/far-park-crowd-fix-1213`
(the folder `far-park-crowd-1213` is the triage worktree on `docs/far-park-crowd-1213`). Nothing was run in the game.

**Done**
1. Sample line (38a5e876b, 2b4966090). `live_census {detail: true}` (ts3agent, `LiveCensusHandlers.cs` `LotDetail`) and `live-tour.ts` print at the end of every `livesample:` line:
   `onlot=` EA's Sims on the lot, `lotplayer=` household among them, `lothidden=` / `lotwhy=` NPCs there that nobody sees and why, `ea=` EA's own count, `going=` Sims on their way,
   `want=` EA's wanted number, `wantnow=` the scaled number EA's score compares with, `vtype=` EA's venue type, `hiddenwhy=` the town-wide reasons. Read-only, one pass over the lot per sample,
   the same without our mod; only tests ask for it. `live_tour`'s result ends with `venue detail <n>` (samples that carried EA's count). 12 of 12 mutants of `live-tour.ts` killed (5 new).
2. Floor (e03e27e96, a59f564f9). `LivenessCore.Short(live, target, gap)`; `LgFloor` asks `LgVenue` first. Offline test first: with the old rule `short venue in view: want 8 got 0` and
   `short venue pending: want 6 got 0`. 16 of 16 mutants of `LivenessCore.cs` killed (7 new). A parked Sim on screen is no candidate (no pop-in); player, selected and unknown-scope Sims stay excluded
   (`IsPlayerSim` at the candidate list, `LgT4` for records, and again at every push). The lot scan is skipped when nobody is far. Cost: one pass over the lots every 10 sim frames while a Sim is far.
   A Sim woken for a venue stays in the pending count until it is on that lot or in its use list (`LivenessCore.IsArrived`, 2 sim hours at most): being near the viewers no longer drops it,
   so a venue whose visits are refused cannot drain every far Sim.
3. EA's code, both editions (docs/51 V-1213-70 .. I-1213-77). The count includes hidden Sims and household Sims and the Sims of the lot's use list. Wanted number for the Summer Festival with the
   household there: 15 from 10:00 (6 at 9:00), capped by the machine class (4 / 9 / 13 / 20) and scaled by live Sims over the town's total demand. **No lane of ours was found that keeps hidden Sims
   on a venue the player is at** (far parking refuses viewer lots, Sims inside R_far and Sims on screen; the walk-time hold leaves a Sim at its start). So the "hidden Sims fill the count" cause is
   not shown and **no count fix was built**. The sample line decides it: `ea` near `wantnow` with a high `lothidden` in our arms would prove it and `lotwhy` names the lane.
4. Queue `tools/harness/queues/far-park-crowd-1213.json` (2b4966090): arms `fpc-sv-van`, `fpc-sv-noec` (package `-main`, `kEventCrowd` forbidden), `fpc-sv-ec` (package `-main-eventcrowd`,
   `kEventCrowd` required); repro `world-far-park-crowd-sv` (Central Park, Monday 10:00 to 15:00). No save, no travel, `gateWaived`. Packages registered in `docs/data/builds.json`
   (`ts3fixes.package.far-park-crowd-1213-ea169-main`, `-main-eventcrowd`: EA 1.69 managed build of a59f564f9; `ts3agent.package.far-park-crowd-1213-ea169`: of 38a5e876b; asi and ini stay `far-sim-1213-ea169`).
   Dry run rc 0, `preflight: ok` (one WARN, `liveness hour:`, the same as the original queue). Not started.
5. Both editions compile: `build-fixes.ts` and `build-agent.ts` against `assemblies-ea169` and `assemblies-steam167`; `refs-resolve-check` 0 unresolved on both `Ts3Fixes.dll`.

**Start (from the main checkout, when no game job runs):**

    TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe node tools/harness/chain.ts start far-park-crowd-1213 .claude/worktrees/far-park-crowd-fix-1213:tools/harness/queues/far-park-crowd-1213.json

About 60 min for the three jobs [estimate: 20 min each]. Read:

    node tools/harness/liveness-ratio.ts --main probe-out/queue/far-park-crowd-1213-*-fpc-sv-noec.log --vanilla probe-out/queue/far-park-crowd-1213-*-fpc-sv-van.log --repro world-far-park-crowd-sv
    node tools/harness/liveness-ratio.ts --main probe-out/queue/far-park-crowd-1213-*-fpc-sv-ec.log --vanilla probe-out/queue/far-park-crowd-1213-*-fpc-sv-van.log --repro world-far-park-crowd-sv
    grep -h "livesample: place=festival-summer" probe-out/queue/far-park-crowd-1213-*-fpc-sv-*.log | grep " ok=1 "

Second venue of the finished 12-13 run, corrected (`--repro` gives the Sunset Valley places; second place `venue-b-gym`):

    node tools/harness/liveness-ratio.ts --main probe-out/queue/liveness-visible-1212-*-lvv-sv-main.log --vanilla probe-out/queue/liveness-visible-1212-*-lvv-sv-van.log --repro world-liveness-visible-sv

**Left**
- The three-arm run and its reading (table "What would decide the cause" below; the queue note repeats it).
- `gate-check.ts` on this branch (waived for this run only), `selftest-all.ts` (not run here: other agents' heavy jobs were running), fold into `merge/integration-1212e` by whoever owns the fold.
  `repros.json`, `builds.json` and docs/51 will meet `bugfix/far-standdown-1213` there (both add entries; use `tools/agent-merge.cjs`).
- The clock step of the repro still jumps while a page-out may be frozen ("Also found" below): not changed here.
- `wait-progress` notice for step 1 of the repro (inherited from `world-liveness-visible-sv`; a violation from 2026-12-15).
- The worktree has a `game-copy` junction (made by the dry run): remove the worktree only with `node tools/worktree-clean.ts <path> --yes`.
- `tools/selftest/faron/run.ts --package` still reports `switch cloudedrecloudhomes is on` for every `-main` package: the set needs a decision or the check an allowed exception (triage, Fix 1).

---

Triage only, nothing was changed in code. Runs: EA laptop, `liveness-visible-1212-far-sim-1213-ea169`, jobs `lvv-sv-van` and `lvv-sv-main`
(and the same pair for Bridgeport, `bp`). One run per arm. Code lines are those of `feature/far-sim-1212e` at 6a6e62128.
[run] = seen in a log or a tool run, [code] = read in our source, [EA code] = read in EA's decompiled assemblies, [inferred] = not shown.

## Short answer
1. The sample called "park" was a **Summer Festival**. The lot turned into "Central Park Summer Festival" between 10:06 and 10:30 in both arms [run].
2. The tested package had our festival crowd filler **switched off**. `eventcrowd` (`kEventCrowd`) belongs to the far-Sim set in
   `tools/setup/far-on.json:3`, but the `-main` package was built without it [run]. So the run did not test what we mean to ship.
3. The Sims were not missing from the town: both arms had the same number of live Sims. They were somewhere else or hidden [run].
4. Far takes do not explain the gap: one Sim (Gunther Goth) was far before the park hours ended, about 9 are missing [run].
5. Our world floor (`farsimfloor`) could not help either: it stops at "8 live Sims within 250 m" before it looks at the place on screen [code, run].
6. Which of our parts sent or kept the Sims elsewhere is **not decided**. The log has no list of who was on the lot and no reason for hidden Sims.

## Numbers
Means per hour, vanilla / ours [run]:

| Hour | place | on the lot | near the camera | live in town | hidden |
|---|---|---|---|---|---|
| 10 | street | - | 4.5 / 4.0 | 72 / 79.5 | 11 / 16 |
| 11 | street | - | 8.7 / 3.3 | 78 / 83 | 16 / 19.3 |
| 12 | festival | 11 / 2.0 | 14 / 7.5 | 81.3 / 83.2 | 15.7 / 22.8 |
| 13 | festival | 11 / 2.2 | 15.2 / 5.8 | 85.5 / 85.8 | 15 / 23.5 |
| 14 | festival | 9.2 / 2.0 | 14.2 / 6.7 | 87 / 85.3 | 11.5 / 22.3 |
| 17 | gym | 6.0 / 6.5 | 8.0 / 6.5 | 76 / 74 | 15.2 / 28 |
| 18 | gym | 6.0 / 5.7 | 6.5 / 5.7 | 75.5 / 73.7 | 17.8 / 30.3 |

An ordinary venue (the gym) is level. Bridgeport, an ordinary park: 13 h 4.0 / 3.0, 14 h 5.3 / 3.8; dive bar level.

## The questions
**Is vanilla's 10.4 normal?** Normal for a festival, not for a park [inferred]. EA's wanted number for the Fall festival with the household there read
9 to 10.6 between 10 and 18 h (`festival_read`, run ev-on). The summer number was not read. It is still one run with the same crowd standing there for hours.

**Are the arms comparable?** Yes in what can be checked [run]: Monday, day 2, same hours, same lot, 25 `clock_hour` steps to 9:00 in both
(1983.5 and 1980.8 min), festival opened at the same time. One small difference: ours switched the selected Sim from Nick to Holly Alto at 10.9 h.

**Where are the Sims?**

| Possible cause | Finding |
|---|---|
| far and not brought back | No. One Sim far before the end of the park hours; the other detach lines come later [run] |
| clouded home out, removed as homeless | No sign: homes marked 0, no body-removal line [run] |
| park lot clouded | No: `kept loaded`, and the later page-out was refused twice [run] |
| elsewhere in town | Yes for at least 11 named Sims: routes ending 286 to 288 m from the nearest viewer between 11 and 14 h, several doing `ViewObjects` [run]. Probably the art gallery [inferred] |
| hidden | Ours has 7 to 11 more hidden Sims at 12-14 h, close to the 9 missing [run]. But the gym hours have the same excess and no gap, so this alone proves nothing |
| visit never pushed | Our lanes pushed nobody: `push 0`, `vPush 0`, no `eventcrowd:` line [run]. EA's own pushes are not logged |
| who stood there in vanilla | Not known: the census has no names, so a Sim by Sim comparison is not possible with these logs |

**Why hidden Sims could matter [EA code]:** EA's score for a lot drops to zero when the Sims on it or going to it reach the wanted number. That count takes every
Sim on the lot, hidden ones too, and entries of Sims still listed as coming. Ten hidden Sims on the lot would make the festival look full to EA,
to `EventCrowd.cs:103` and to `Liveness.cs:327`, while the player sees two. Whether that happened is open.

**Which lane?** Not homes, not far takes, not the wake radius [run]. The floor is not the cause, but it is a safety net that cannot work here. What is left:
where EA's own choice sent the live Sims, the extra hidden Sims, or chance.

## Fix 1 (smallest): test and ship the set we meant
Build the liveness `main` package with `kEventCrowd` on, as `far-on.json` says. No mod code changes. The package exists: `ts3fixes.package.far-sim-1213-ea169-main-eventcrowd`.

- **Offline test that fails now** [run]: `node tools/selftest/faron/run.ts --package <game-copy>/ts3fixes.package.far-sim-1213-ea169-main` gives
  `switch eventcrowd is off` and `tuning kEventCrowd is false`. On `-main-eventcrowd` both lines are gone. `cloudedrecloudhomes is on` stays in both:
  the liveness queue wants that switch, so the check needs an allowed exception for it or the set needs a decision.
- **Queue:** add `^ts3fixes: settings on: (.*, )?kEventCrowd(, |$)` with its `regexCases` (copy from `event-crowds-1212-far-sim-1213-ea169.json:9`) to the two
  main jobs of `liveness-visible-1212.json` (notes at lines 220 and 291). Then a package without the switch fails at once.
- **Evidence:** the Fall festival run with the switch on was level (5.6 vs 5.6). Its line said `target=2 live-before=2 back-homeless=4 at-opening=5`: a small target,
  so it does not prove a crowd of 10.
- **Limit:** it fills festivals only, and does nothing if hidden Sims already fill the count.

## Fix 2: the floor must look at the place the player sees
`mods/ts3fixes/src/Liveness.cs:274`: `if (sLg.Need(live, target) == 0) return false;` runs before `LgVenue` (line 276). The count above it takes any live teen or older
human within 250 m, also hidden ones [code]. With `kFarSimFloorCount = 8` (`Instantiator.cs:864`, marked as a placeholder) it was met all day: 0 short in the first 1939 checks [run].

- **Change:** ask `LgVenue` first. When its lot is in view and misses at least one Sim, the floor is short, whatever `live` says. Put the decision into
  `LivenessCore` (next to `Need`, line 45) so it can be tested, for example `Short(live, target, seenVenueGap)`; pending Sims count against the gap as today.
- **Offline test that fails now** in `tools/selftest/liveness/LivenessTest.cs` (after line 34): 9 live in the radius, target 8, seen venue wants 10 and has 2:
  expected 8 missing; today's rule (`Need(9, 8)`) answers 0. Second case: the venue is not in view, expected 0. Add one mutant that ignores the venue gap.
- **Limit:** the floor only wakes far Sims. With one far Sim in town this fix alone would not have filled the festival. It matters for ordinary venues
  such as the Bridgeport park, once many Sims are far.
- **Household:** candidates already leave out player Sims (`IsPlayerSim`, unknown scope counts as household). Keep that and the "never page a lot in" test.

## What would decide the cause
Extend the sample line, then run one short pair. `hidden_why` is already in the answer of `live_census` (`LiveCensusHandlers.cs`), only not printed.

1. `tools/harness/live-tour.ts:32` `sampleLine`: add `hiddenwhy=` (the census counts per reason).
2. `LiveCensusHandlers.cs`, at a venue place: add `ids=` (Sims on the lot, with `h` for hidden), `going=` (EA's `NumSimsGoingToOrAtThisLot`) and
   `want=` (EA's desired number). The agent runs in both arms, so vanilla gets the same line.
3. Run `world-liveness-visible-sv`, hours 10 to 14 only, three arms: vanilla, `-main`, `-main-eventcrowd`. About 15 min each [estimate].

| Result in `-main` | Meaning |
|---|---|
| `going` near `want`, few visible | hidden or stale Sims fill the count. Fix that count, not the filler |
| `going` far below `want` | EA sends too few. Fix 1 covers festivals |
| `want` itself is low | our change to the Sim total or to "household is there" lowers the demand |
| level with vanilla this time | the first run was chance; repeat once before closing |

No save or travel in these runs: the builds are not save-safe.

## Also found
- **`venue-b-divebar` HOLLOW is a wrong command, not a missing sample** [run]. `liveness-ratio.ts` uses the Bridgeport places unless told otherwise. With
  `--repro world-liveness-visible-sv`, as the queue note says, the second place is `venue-b-gym`: 6.0 / 6.0 PASS. The festival stays FAIL, street PASS (2.2 / 1.4).
  Small guard: refuse when the log's places do not match the repro's.
- **Clock jump and the frozen page-out.** The second page-out of the park froze the lot while the test jumped the clock. The cancel logged
  `frozen dt ... sim-min=1500.5`, and `FpoRelease` (`CloudedFrozenPageOut.cs:377`) moves the lot's non-daily alarms by that time, here 25 hours. Other runs had 0.5.
  The jump comes from the harness, normal play should not do it [inferred]. A link to the empty festival is **not shown**; the festival did open on time.
  It can still spoil a test: wait for the page-out to end before `clock_hour`.

## Not checked
EA's wanted number for the Summer Festival, the place of the art gallery, EA's own visit pushes, and an older run without far-Sim (none is on this laptop).

## For the builder
Order: fix 1 with its queue line, then the sample line, then the three-arm run. Build fix 2 in any case, it is a real gap, but do not expect it to solve this case.
EA names above are for Steam 1.67 and EA 1.69 alike only as far as the EA 1.69 assemblies were read; check 1.67 before using `NumSimsGoingToOrAtThisLot` in the agent.
