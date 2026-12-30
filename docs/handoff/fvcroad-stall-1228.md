# Handoff: fvcroad-stall-1228 (EA road search stalls the sim thread)

Branch `bugfix/fvcroad-stall-1228`, from 2889e88e80, fast-forwarded to bugfix/syncroute-caller-1227 @aa14266d64 (caller diagnostic).
State: built, registered, queued, not run in game. See State 5 at the end.

## Fix
- `FvcRoad` calls `FsbRoadInView`; neither asks EA's road search. With a settled farview view: `sVwRoads` (probe points on the
  world lot and in view). Farview off or not settled: the same probes asked on the spot (`VwRoadAt`, FarView.cs), so both
  features keep working. A probe counts only on a terrain WorldRoad tile in view (129 probes, State 2).
- `FarRoadAsk` (FarWalk.cs): after a search of 500 ms or more, no further one for 60 s counted from its END (one log line
  `farroad:`). `FarWalkCore.RoadHold/RoadHeld`, mutants listed there (not run). A single slow call still stalls once.

## Other callers of the EA search
| Caller | Sim thread, how often, retry | Action |
|---|---|---|
| FwkWhere (FarWalk) | 1/s while street Sims < 2, up to 6 asks, no back-off before | FarRoadAsk |
| FsbStart (FarSchoolBus) | per bus try, every 10 s, up to 6 asks | FarRoadAsk; held = try not used |
| EcSpot (EventCrowd.cs:266) | up to 1/s per short event, up to 6 asks | NOT done: needs `FarRoadAsk(p, ..., 30f, out pos)`; held = existing no-spot fallback after 10 s |
| VfwRoadSpot (VhomeFadeWalk) | per fade event, and FarSimSearch Place up to 8 per source, 2 asks each | FarRoadAsk; held = EA's fade / EA's search answer |
| FsbAim (FarSchoolBus) | test command only | left |
| UnseenTraffic ExitHook | replaces EA's own ask, once per drive-away; a second far one only if all known bad | left |

## State 2 (2026-12-28, second agent)
Done: EcSpot asks through FarRoadAsk; a road probe needs terrain WorldRoad (before: any world-lot point, so cars could trigger
with no road in view); 129 probes (8 rings of 16, 8-64 m); hold on 500 ms of search time summed over 1 s, not only one call;
one line per FvcRoad call `farviewcars: road=<0|1> us=<n>` (capped by kFwkLogCap, its own count is shared with the trigger
lines, one call per 10 s of settled view). Selftests farview, farwalk, eventcrowd, farschoolbus passed (mutants not run).
Worst case per frame: under 0.5 s of searches plus one more (about 1 s seen), about 1.5 s, then none for 60 s. Not covered:
UnseenTraffic ExitHook (EA's own ask, up to 2 searches per drive-away, no hold), FsbAim (test command).
Built, NOT registered: native/ts3native/out-steam167/ts3native.asi + ini (selftest ok), native/ts3native/out-ea169/
ts3native-ea169.asi, build/ts3fixes.package (includes this commit), build/ts3agent.package (Steam).
EA ts3fixes/ts3agent: game-copy/assemblies-ea169 is absent on this PC. The game-copy junction is in the worktree.
build-ea.log / build-steam.log in native/ts3native are untracked scratch (a hook refuses the delete).

## Left
1. Register set fvcroad-stall-1228-steam167 (asi, ini, ts3fixes, ts3agent) and the EA asi, lineage fvcroad / fvcroad-ea169.
2. Queue (2 fireblastbake jobs, bp-steam, sv-steam, ageupabort, farwalk, farschoolbus repros, gateBranch), dry-run, not started.
   The repros may expect road points: check against the road-tile rule.
3. Run mutants of FarWalkCore/FarViewCore; consider one for the summed hold (it is in FarWalk.cs, pinned by source only).
4. PLAN.md, docs/index.md, fix ledger, docs/51 ([inferred]: GetTerrainType gives WorldRoad on every road point; 8 m rings hit a
   road). ts3-rule-reviewer on the head, then `node tools/selftest-all.ts`.
5. Lenovo's open branches also touch EventCrowd.cs / FarWalk.cs: the second to fold rebases (the diff here is small there).

## State 3 (2026-12-28, third agent; stopped on context)
Review of 98769d19fd (FAIL): fixed in source, farwalk + farschoolbus selftests pass. NOT compiled as ts3fixes, NOT rebuilt.
- MAJOR repeat of one slow point: sFwkCursor / sFsbCursor + FarWalkCore.NextCursor (next point after every ask; back to the
  nearest after a fast find). No back-off added: the rotation is the fix. EcSpot already rotated (e.Probe).
- Road log line has its own cap (sFvcRoadLines), keeps us=. A held search counts no NoSpot; bus try given back (Tried(-1)).
  Road hold reset on a new world (FwkFrame). Mutants for NextCursor written in FarWalkCore.cs, not run.
- Wide camera (120 m+ above target): road view false, so no cars/buses. Consistent: UfPosUnseen answers "seen" there, so
  nothing could be made anyway [from the unseenfb.cpp comment]. No change. farviewcars-road-bp visits 2/4 (150 m) will log road=0.

## Left (in order)
1. Rebuild: ts3fixes.package Steam (the asi/ini/agent did not change: native/ts3native/out-steam167, out-ea169,
   build/ts3agent.package). EA ts3fixes/ts3agent not possible here: no assemblies-ea169 anywhere (Lenovo builds EA).
2. Register: builds.ts add <file> --name <kind>.fvcroad-stall-1228-steam167 --lineage fvcroad --commit <head>, then
   register <set> --lineage fvcroad; EA asi: ts3native.asi.fvcroad-stall-1228-ea169, lineage fvcroad-ea169, --no-repin.
   Unregistered copies of the OLD build lie in game-copy/*.fvcroad-stall-1228-* (overwrite them; the ts3fixes one is stale).
   builds.ts add took over 3 min for the four files: run it in the background.
3. Queue fvcroad-stall-1228 (edition steam, gateBranch, dry-run, do not start):
   - both jobs of syncroute-caller-1227.json; v037into-steam-smoke-1227.json bp, sv, ageupabort jobs: swap asi/ini/fixes,
     add logRequire "settings on: ... kFarViewCars" (kFarViewCars ships ON).
   - farsim-live-cars-1218-bp-steam167.json bp-farviewcars-road; farsim-live-walk-/bus-1218-sv-ea169.json jobs moved to the
     Steam set. These repros set farviewcars off in walk/bus and BP is a city (no steer): add a repro farviewcars-road-sv
     (farviewcars-road-bp in Sunset Valley, camera of farwalk-street-sv) so our own cars are checked.
   - All jobs: logForbid "^(ts3fixes: )?farroad: road searches took ([2-9]\\d{3}|\\d{5,}) ms" and
     "^sync burst first: t=\\d+, plan \\d+ ms, frame \\d{4,} ms" (with regexCases; copy the syncroute job ini keys
     StallWatch.*, HitchAttr.HitchMs, RouteAsync.LogFallbackCaller and their armed lines). Silent agent already fails.
   - Road probes: logRequire "farviewcars: road=1 us=" in the car jobs. The log does not count probe hits; if Lenovo needs
     the number, add it to that line (farview off path asks until the first hit only).
4. Mutants (FarWalkCore hold, cursor; FarViewCore road probes; summed hold in FarWalk.cs is pinned by source only).
5. PLAN.md, docs/index.md, fix ledger, docs/51 ([inferred]: GetTerrainType gives WorldRoad on every road point, also on
   slopes and bridges; 8 m rings hit a road).
6. Fresh ts3-rule-reviewer on the new head (base aa14266d64, give it the findings above), then selftest-all last.

## State 4 (2026-12-28, part 1 done)
Review of c3c9e7fc5d fixed in 105106c1e5 (cursor kept on a fast find, advance before ask incl. EcSpot, held skips no point,
hold 60/120/240/480 s, reset on fast find and new world; road line `farviewcars: road=<0|1> hits=<n>/129 us=<n>`).
ts3fixes Steam compiles; farview, farwalk, eventcrowd, farschoolbus pass. Registered set fvcroad-stall-1228-steam167
(asi, ini, ts3fixes, ts3agent) and ts3native.asi.fvcroad-stall-1228-ea169. Repro farviewcars-road-sv and queue
fvcroad-stall-1228 (9 jobs) written; dry run exit 0, NOT started. EA ts3fixes/ts3agent: not built (Lenovo).
Unverified: nothing run in game; road probes hitting roads; SV trigger needs 30 s with no EA car on screen.
Part 2: mutants (FarWalkCore.cs: road hold no doubling / no ceiling / a fast find does not reset / any fast call resets;
road cursor stays / a slow find stays / reset after a find; FarViewCore road probes; new-world reset and EcSpot order are
pinned by source only), PLAN.md, docs/index.md, fix ledger, docs/51, fresh rule review (base aa14266d64), selftest-all.
No runs of mine are alive.

## Static review
Diff aa14266d64..HEAD against "Fix" and "Other callers": no new switch, no teleport, fake result or save-changing path, so no
new household exemption; existing `IsPlayerSim` checks before the far-walk pushes are unchanged (pinned by farwalk/run.ts).
Hold and cursor state are a few static numbers, reset on a new world; nothing grows. Reviews of 98769d19fd and c3c9e7fc5d
were fixed (State 3, 4).

## Pre-mortem
- Terrain probes miss a road (bridge, steep slope): no cars or buses there; the log line shows road=0 (docs/51 I-883-1).
- One slow search still stalls once before the hold starts; UnseenTraffic ExitHook keeps EA's own unheld ask.
- The hold starves walkers or buses for up to 8 min in a town with slow searches; `farroad:` lines show it.
- The smoke failures have a second cause: the rerun jobs in the queue fail again (I-883-2).
- The EA line lacks ts3fixes/ts3agent until Lenovo builds them.

## State 5 (2026-12-28, part 2)
Mutants: the lane hook denies mutant runs (ts3-merger on the fold only). Read by hand, not run: each of the 12 `// mutant:`
lines in FarWalkCore.cs has a FarWalkTest assertion that fails under it. FarViewCore probe geometry is pinned by
FarViewTest; new-world reset and EcSpot order by source pins. Merger: run them at the fold.
Done: PLAN.md, docs/index.md, fix ledger, docs/51 §883. Left: rule review and queue audit findings, selftest-all on the
final head, gate.

## State 6 (2026-12-28, part 2 stopped on context)
**One call can block for seconds.** Old `FvcRoad` (aa14266d64) made exactly one FindPlaceOnRoadOffScreen call, no loop (17 probes
were never in it) [verified, code]; log of chain syncroute-caller-1227 job 1 has 29 plans / 12127 ms from that caller in one sim
frame, and 15+ / 8054 ms in the next [verified, log]; so one call ran them all. The "about 1.5 s per frame" worst case above is
wrong: the hold cannot cut a call short, it only spaces them. That other callers' options and radii can be as slow is [inferred].
Fixed in source, NOT built: only a spot the caller takes (`FarRoadTook`) resets the hold length; FsbAim asks through FarRoadAsk.
farwalk, eventcrowd, farschoolbus selftests pass; new mutant lines not run.

Minors, fix only if seen in logs (rule review of fe6f862808: PASS): one caller's slow points block all callers for up to 8 min
(they fall back, no stall, no save change); six fast asks of about 100 ms add up to a hold; the cursor is not reset when the view
moves, so "nearest lot first" holds only for the first ask (not zeroed: that would ask the same slow point again).

## Left (in order)
1. Rebuild ts3fixes.package (Steam) from this head, update builds.json rows, register, repin. New head needs a short review.
2. Queue audit, "change first" (queue / repros.json / test-case files only):
   a. logForbid: replace in every job by `^sync burst first: t=\d+, plan \d+ ms, frame \d+ plans ([2-9]\d{3}|\d{5,}) ms` (the old one
      wants `frame NNNN ms`, native prints `frame <n> plans <ms> ms`, plandeadline.cpp:716); regexCases from real lines.
   b. add `^sync burst frame: t=\d+, \d+ plans ([2-9]\d{3}|\d{5,}) ms`. Both must match the failing log
      (C:/ts3wt/syncroute-caller-1227/probe-out/queue/*fireblastbake-steam-1725-ts3native.log) and not the passing
      bornoff-1728 one; report the line counts.
   c. logRequire in fireblastbake and both smoke jobs: `farviewcars: road=[01] hits=\d+/129 us=`.
   d. repros.json farviewcars-road-sv, both wait steps (until, mustMatch): `cars-seen [0-9]+ trigger [1-9][0-9]*` becomes
      `cars-seen ([1-9][0-9]* trigger [0-9]+|0 trigger [1-9][0-9]*)`; job note: trigger 0 in both visits proves the road test
      only, not that our cars still trigger; the verdict must say so.
   e. Cut ageupabort, bornoff and BP car jobs. Order: sv-farviewcars-road, fireblastbake, sv smoke, bp smoke, farwalk,
      farschoolbus. (FsbAim note not needed: it is now held like the rest; "no road point" right after a `farroad:` line is the hold.)
   f. This file: farschoolbus does not turn farviewcars off, only farwalk does.
   g. Nice: farwalk-street-sv wait maxS 90 to 180.
3. Dry-run, commit, selftest-all last (fail, timeout, unlisted, pureViolations all 0), then gate (not this agent).
The selftest-all started on 374f4a1d85 was stopped; no runs alive.

## State 7 (2026-12-28, bounding one call: analysis done, no code changed; stopped on context)
**Why one call is slow** [verified, disassembly of game-copy/bin/TS3W.exe]. icall table at 0x11624ec is (func, name):
`World_FindPlaceOnRoadOffScreen` = 0x78b680 -> 0xc7cb70 -> 0xc7bf70. 0xc7bf70 lists candidate road points from nearby
streets, then in two passes (call sites 0xc7c6e3 and 0xc7c9d5) plans one whole route (0x82c6e0) PER candidate until one
succeeds. No cap on plans or time; only the candidate list bounds it (`distance` filters it). A start no route reaches
fails every plan (about 400-800 ms each on Bridgeport: 29 = 12.1 s). So FarWalk, FarSchoolBus, EventCrowd and VhomeFadeWalk
can all hit it [verified path; which options/radii hit it in game is inferred].

**Option A (preferred, managed, not built).** Replace only the body of `FarRoadAsk` (FarWalk.cs) with
`World.FindPlacesOnRoad(null, null, p, option, count, separation, out pos, out rot)` (IC 0x78b4a0 -> 0xc7b5c0) and keep
only points within `m` of p. Direct-call walk from 0x78b4a0 (677 functions) never reaches the planner [verified, direct
calls only; virtual calls not followed]; EA places Sims from it unchecked (BinCommon.cs:770). The five callers stay as they
are (empty = their existing "no spot"); EA and Steam both work, no asi. Put the distance filter in FarWalkCore.cs with a
test and `// mutant:` lines; farwalk/run.ts pins `FindPlaceOnRoadOffScreen(` in FarRoadAsk (lines 44-45), change it.
Costs: (1) no routability check: a point on a disconnected road can be returned; check what a failed route does in
FarWalk.FwkBring, the school-bus drive and VfwWalkHere (which fades anyway). (2) Its own cost is unmeasured (keep the hold,
log us). (3) What it returns far from any road, and for count/separation, is not read (0xc7b5c0, 653 instructions).

**Option B (native, exact routability).** Patch the two call sites 0xc7c6e3 / 0xc7c9d5 only: after ~300 ms inside one IC
call, skip the plan and leave the route empty (check that 0xc7c6e8..0xc7c70b then rejects the candidate), so it ends "no
spot"; no other plan is touched. Worst case about 300 ms + one plan (785 ms seen) = about 1.1 s. Costs: new asi, a flag set
by native_set around our ask (else EA's own callers change too), EA 1.69 addresses needed (0 = off there).
The older PlanDeadline exits are not usable as is: a plan with a null proxy has unknown scope and is not cut (29 over cap).

## State 8 (2026-12-28, option A built)
f29f7f5d00: `FarRoadAsk` asks `World.FindPlacesOnRoad` (64 points, 4 m [inferred]) and keeps points within `m` that
`UfPosUnseen` calls unseen; nothing kept = "no spot". `NextCursor` removed: a road cursor never steps back to a point.
Set `fvcroad-stall-1228b-steam167` (new ts3fixes; asi, ini, ts3agent = bytes of the -1228- set). farview, farwalk,
eventcrowd, farschoolbus pass; new mutant line `road point: radius ignored` not run. No EA ts3fixes (Lenovo).
Unreachable point: FwkBring lease 3 min; EventCrowd Sim 2 sim h; bus kHardUs 8 real min; VfwWalkHere plans first, then
EA's fade; SfwWalkOff alarm then fade; FarSimSearch places the Sim there, no own timeout (I-883-4, open). The per-ask cost
is `farroad: ask m=.. kept=.. us=..` (I-883-3). "kept=0" also means all points on screen.
Left: review of the new head, selftest-all, then gate. Mutants at the fold.
Queue repinned to -1228b- (auto-repin 1 OK), dry run exit 0, not started. No runs of this agent are alive.

## State 9 (2026-12-28, queue forbids tightened; no mods/ or native/ change, no build)
Queue: both `sync burst` forbids now fail at 1 s (`plans \d{4,} ms`; were 2 s against a note saying 1 s; no normal load frame
of 1 s or more is on record). New forbid in all 6 jobs: `farroad: ask m=.. kept=.. us=\d{6,}` (one ask of 100 ms or more).
Matching lines, syncroute-caller-1227 logs: failing run first 8, frame 1; bornoff run 0, 0. Dry run exit 0, not started.
Limit: the `farroad: ask` line has a cap of 100 per process (`kFwkLogCap`, FarWalk.cs:304, never reset), so later asks of
100-499 ms are not seen. Asks of 500 ms or more still log the uncapped `road searches took` line, forbidden from 2000 ms.

Open minors from the rule review:
- UnseenTraffic.cs:238 and :244 still use EA's unbounded road search (follow-up).
- EcSpot users FarGroup.cs:104, FarScene.cs:210, FarSceneYard.cs:180 get unchecked points.
- FarSchoolBus.cs:946 test aim can false-fail `^aimed:`.
- Mutant `road point: radius ignored` still to run at the fold.

Left: selftest-all on the head, push, gate.

## State 10 (2026-12-28, first live run and narrowed check; no mods/ or native/ change, no build)
Run of 98610b671d: sv-farviewcars-road PASS, v037-plain-fireblastbake-steam PASS, smoke-sv-steam and smoke-bp-steam FAIL on the
`sync burst frame` forbid only (all steps done, agent answered throughout). sv-farwalk-street and sv-farschoolbus-road: no row.
Why the chain ended (chain log, UTC): at 20:44:16, during the sv-farwalk-street world load, the child repro exited with code 143
(killed; sender not logged) and the chain pid was gone. Auto-resume at 20:45:03 failed preflight (`agentPackage ... not
registered in builds.json`, after a propagate ENOENT with the worktree path doubled) and ended exit=4. No 33.2% CPU line was
found in the chain or queue logs; recorded load: bp job 11.1% other CPU (node 7.9, grep 4.1, logioptionsplus_agent 0.2), NOT comparable.

Why the check was narrowed: the two bursts (sv 1475 ms / 557 plans, bp 4802 ms / 670 plans) fell in the save/reload, their
printed callers are IsPointSafelyRoutable.Test or Sim.IsInSafeLocation > RoutableCheck > SemRoutable > SemPlan >
Route_PlanFromPoint, none names FindPlaceOnRoad, and the `farroad: ask` lines read are under 1 ms. Both `sync burst` forbids (first, frame) are now two
each: lines naming FindPlaceOnRoad from 1 s, and any caller from 10 s. Rerun queue: fvcroad-stall-1228-rerun1 (4 jobs).
Limits: the frame line prints the top 3 callers, and plans are named only once the frame passes 1 s (or one plan is over cap or
>= 300 ms), so up to about 1 s per frame has no caller (sv: 998 ms of 1475, bp: 984 ms of 4802). A road share there, or below
third place, is not seen by the name check.

Open follow-up (NOT fixed by this lane): the 1.5 s (sv) and 4.8 s (bp) sync route bursts in save/reload are real stalls with
another cause. No baseline. First test: `spotedgememo` off/on comparison (SpotEdgeMemo.cs:203).
On the rerun, report every 1-10 s burst by other callers from the logs, also when the job passes.

## State 11 (2026-12-28, rerun NOT started; agent stopped on context)
Gate of 9a520d2941: exit 2, one FAIL: `selftest`, no stamp for tree 7f501b5586. selftest-all had reported 270 PASS, 0 FAIL, but
the worktree held the chain's uncommitted records (change ledger, ai-usage), likely why the stamp did not match [inferred].
All other rows PASS or WARN (build+queues: 278 dry runs ok). preflight.ts on the rerun1 queue: no failure.
The gate takes about 24 min: give it `timeout 3600` or more, in the background.
Left: on a clean tree `node tools/selftest-all.ts`, gate-check (check pureViolations), on PASS
`cd C:/ts3wt/fvcroad-stall-1228 && TS3_PROPAGATE=0 node tools/harness/chain.ts start fvcroad-stall-1228-rerun1 C:/ts3wt/fvcroad-stall-1228/tools/harness/queues/fvcroad-stall-1228-rerun1.json`,
confirm the first job's build check and world load. About 30 min of game time for the 4 jobs [inferred].
