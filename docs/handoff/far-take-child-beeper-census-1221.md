# Handoff: far take children / beeper, census build (2026-12-21)

Branch `feature/far-take-child-beeper-design-1221`. Stopped at the context cap before any code. Nothing runs.
Decisions recorded in docs/1041 §16 (incl. Rodney's changed answer 2: classmate friends taken with wake on demand).

## Build (census only, no behaviour change)
Switch `farcost` (OFF by `SwDefault` default; do not add to any shipped ini). New files:
- `mods/ts3fixes/src/FarCbCensusCore.cs` (pure): grade drift (`Drift(prevPerf, prevDay, perf, day)`, skip delta < 0.05 day,
  sums n / signed / abs), fire-without-Sim exact match (`LawEnforcement.ReportsCallback` + the three `School` work-day
  handlers; read their names in `game-copy/il-ea169/cls/Career.il`, School inherits them), saturating int add for us sums.
  Test `tools/selftest/farcbcensus/{run.ts,FarCbCensusTest.cs}` (template: `tools/selftest/levelpin/run.ts`), add to
  `tools/selftest-all.ts` list next to `farcareer` (line ~281).
- `mods/ts3fixes/src/FarCbCensus.cs` (partial Fixes):
  - op `cloudedborn farcbcensus` (dispatch next to `farcensus`, `CloudedBorn.cs:2910`), returns `REFUSED farcost off`
    when off. Walk as `UhCensus` (`FarTake.cs:455`); for an NPC whose `CensusWhy` is `age` and who is a human Child,
    re-ask `UD.CensusWhy` with ageOk = `FwOccultOk(d)`; if `eligible`, count child-take plus flags (independent):
    classmate (`d.CareerManager.School.Coworkers` holds an `IsPlayerDesc` desc and `Relationship.Get(..)` AreFriends),
    schoolModded (`School.GetType() != typeof(School)`), daycare (any active-household desc `Occupation is Daycare`),
    service (`Services.AllServices` any `IsAnySimActiveOnLot(d.LotHome)`). For `career`: re-ask with careerOk true,
    count Medical / LawEnforcement and page-running (reflection `Occupation.mIsSpecialWorkTime` (family) and
    `mPunishForMissingWork` (private on Medical / LawEnforcement)).
  - wake estimate: household children with a School; sum of far-eligible classmate friends in their Coworkers; walk
    `AlarmManager.Global` queue as `FhsCount` (`FarHoldSims.cs:283`, needs `sFhsRead`) for owners = candidate desc or
    Sim, due within 24 sim hours, counted by `FhsCbName`, split list / wake; top 8 names in the line.
  - grade: live NPC children with School, `Performance` per id stored at first call; second call prints perDay.
  - cost (switch on only): wrap `Ft4Frame` call (`FarSimShadow.cs:256`), `FcTick()` (`UnloadDesim.cs:537`),
    `FhsDue(this)` (`FarHold.cs:62`), body of `FcSettle` (`FarCareer.cs:241`) with `CbNowUs()`; counters 9651-9654
    (us), 9655 settle calls, 9656 cost frames; held sum/max (`sFt4.Count`) in statics; line gives ms/s over real time
    since the first measured frame.
- Registry: 9651-9656 used by the census (rest of 9617-9656 stays reserved, design). Update docs/registry.md row.

## Then
1. Build EA 1.69 (managed build scripts), register `fixes.far-child-beeper-census-1221` with `--lineage`.
2. repros.json `far-census-sv` + Bridgeport twin: set `farcost` 1, recloud NPC homes (ts3agent), `farcbcensus`,
   idle 10 min at speed 3, `farcbcensus` again, `farcensus`; regexCases for each regex.
3. Queue `far-child-beeper-census-1221` (RUN FIRST, `gateBranch`, `gateWaived` test-only), dry-run, chain `--after`
   the newest `probe-out/queue/chain-*.log` with autoshare.
4. Static check: player phone / visit invites reach the far drop (docs/1041 §16.1 last row).
5. selftest-all (incremental), gate-check `--base` = last gated sha of this branch (not master), push, PR #3 comment.
Teen-elder lane not needed for the census; the take build rebases on it later.

## Added 12-21 (Rodney): reflect-failed
Census counts slot 9624 per failed field lookup and logs `farcbcensus: reflect failed <Class>.<field>` once per field
per session (HashSet of "Class.field"). Covers every row of docs/1041 §16.2 (also the existing `sFhs*` and
`mSimDescription` lookups: check them for null at census time). Goal 0; a miss gets a managed fallback, no native.
So census counters: 9624 reflect failed, 9651-9656 cost (handoff above).

## Progress 12-21 (agent 2, stopped at the context cap)
Done and committed: `mods/ts3fixes/src/FarCbCensusCore.cs` (Drift + DriftSum, Mean, NoSim, AddSat, MsPerS; one mutant line),
`tools/selftest/farcbcensus/{run.ts,FarCbCensusTest.cs}` (21 checks OK), listed in `tools/selftest-all.ts` after farcareer.
Not done: `FarCbCensus.cs` (runtime op), the cost wraps, Fixes.cs dispatch, repros, queue, build, gate, chain, PR comment,
§16.1 invite row. Facts read for the next agent (1.69 IL, `game-copy/il-ea169/cls`, main checkout; the worktree has no game-copy):
- Fire-without-Sim names as `FhsCbName` prints them [verified]: `LawEnforcement.ReportsCallback`;
  school (owner = delegate Target `is School`): `Occupation.RegularWorkDayTwoHourBeforeStartAlarmHandler`,
  `Career.RegularWorkDayStartAlarmHandler`, `Career.RegularWorkDayEndAlarmHandler` (School / SchoolElementary override none;
  Medical and LawEnforcement override only the end handler). `NoSim(cb, delegateTarget is School)`.
- `Daycare` = `Sims3.Gameplay.ActiveCareer.ActiveCareers.Daycare`; `Service.IsAnySimActiveOnLot(Lot)` is an instance
  method (`foreach (Service s in Services.AllServices)`); `Relationship.Get(a, b, false)` then `AreFriends()`
  (`Sims3.Gameplay.Socializing`); `Occupation.Performance` float; day = `SimClock.ElapsedTime(TimeUnit.Days)`.
- Fields [verified]: `Occupation.mIsSpecialWorkTime` family; `Medical` / `LawEnforcement` `mPunishForMissingWork`,
  `mBeeper` private. Page running (B1) = either flag set. Medical emergency handle (B6): name still not read, log as such.
- Switch: `ShortcutOn("farcost")`, unknown names fall to `SwDefault` default false (`Fixes.cs:3700`); cache per
  `FarSwGen()` like `FhParkOn` (`FarHold.cs:124`). Cost wrap plan: `long t0 = CcOn() ? CbNowUs() : -1;` around
  `Ft4Frame(now)` (9651, +9656 frames, held sum/max from `sFt4.Count`), `FcTick()` (9652), `FhsDue(this)` (9653);
  `FcSettle` renamed `FcSettleRun` behind a wrapper (9654 us, 9655 calls; nested inside FcTick, say so in the line).
  Sums via `FarCbCensusCore.AddSat`. Reflect-failed (9624): count once per distinct "Class.field" per session (HashSet).
- Repro templates in `tools/harness/repros.json`: SV new game = `far-eventcrowd-sv` steps 1-13 (menu, load_world,
  picker_play, autonomy off, FarSimShadow start, farstate); BP = `far-smoke-only-bp` (save `Baseline-BP`). Re-cloud an
  NPC home: `CloudedBornCheck` `recloud-npc`. Census call: `reflect_call` `Ts3Fixes.Fixes.CloudedBornCheck` `farcbcensus`.

## REA check results (doc 1041 §17, committed with this WIP)
83/83 reflected members exist in both editions. Corrections: `School.OnHomeworkCheck` is NRaas (Hook A matches the NRaas
type); `Occupation.Coworkers` is a public field; `Sim.ChildStart/EndCurfewHour` are static properties; Medical emergency
handle = `Medical.mMedicalEmergencyAlarm` (private AlarmHandle, add to the reflect-failed list). Daycare pick still not found.
**C4 design change:** `FriendsAfterSchool` takes only a classmate on the same lot as the household child, so a wake at home
fails; the take build wakes the far classmate friend and places it on the school lot (NPC placement). Census: count how
often a far classmate friend would have been in that pool (= the classmate-friend wake count above, per school day).

## Progress 12-21 (agent 3, stopped at the context cap)
Done (WIP commit, compiled with `node tools/setup/build-fixes.ts --tag fixes.far-child-beeper-census-1221`, Steam refs; selftest farcbcensus 23 OK):
- **Core fix:** School overrides all three work-day handlers (`School.il` 1.69 [verified]) and EA binds them with `ldvirtftn`,
  so the delegate reports `School.<name>`, not `Occupation.` / `Career.` as agent 2 wrote. `NoSim` now matches the method
  name for a School owner (any declaring type, also NRaas subclasses); 2 new checks, mutant line updated.
- `mods/ts3fixes/src/FarCbCensus.cs`: switch cache `FcbOn()` (farcost, per `FarSwGen`), `FcbStart/FcbAdd/FcbFrame` cost timers,
  reflect-failed `FcbField/FcbFail` (slot 9624, once per "Class.field", log `farcbcensus: reflect failed <key>`), op
  `FcbCensus()` (one line `farcbcensus: child=.. | career .. | wake .. | alarms24h .. top .. | grade .. | cost .. | reflect failed=N`).
  schoolModded = School type from another assembly (School is abstract, so `GetType() != typeof(School)` was always true).
- Wraps: `FarSimShadow.cs` Ft4Frame, `UnloadDesim.cs` FcTick, `FarHold.cs` FhsDue, `FarCareer.cs` FcSettle -> wrapper + `FcSettleRun`.
- Dispatch: `CloudedBorn.cs` next to `farcensus` (`farcbcensus`, works with born off).
- game-copy junction created in the worktree (remove only via cleanup.ts / worktree-clean.ts).
Left (unchanged list): EA 1.69 build (check build-fixes.ts edition flag) + register `--lineage`, repros.json `far-census-sv` /
BP twin with regexCases (line regex `farcbcensus: child=\d+`, refusal `REFUSED farcost off`), RUN FIRST queue + dry-run,
docs/registry.md row (9624 + 9651-9656 used), PLAN.md + fix ledger, selftest-all incremental (not run on this head),
gate-check `--base 2df4eb106`, chain `--after`, autoshare, PR #3 comment, §16.1 invite row (not started).

## Progress 12-21 (agent 4, stopped at the context cap)
Done (this commit):
- EA 1.69 build `ts3fixes.package.far-child-beeper-census-1221-ea169` (sha256 a45b965a7a5d537a..., tuning a2304b2e0b8e, src 3ac832ede),
  staged in game-copy, builds.json, registered lineage `feature-far-take-child-beeper-design-1221` (0 queues repinned).
  Build: `TS3_REF_DIR` / `TS3_BUILD_DIR` must be absolute paths (csc runs in the src folder).
- repros.json `far-cb-census-sv` (prefix of far-eventcrowd-sv) and `far-cb-census-bp` (Baseline-BP): refusal read-back while off,
  patch farcost on, census (stored), soft recloud-npc, 10 min ultra, census (perDay, cost frames >= 1), farcensus twice=0; regexCases each.
- Queue `tools/harness/queues/far-child-beeper-census-1221.json` (RUN FIRST, gateBranch, gateWaived test-only; asi/ini/agent as
  far-claims-tied-rerun12); dry run clean (52 ok, 0 warn, reach 0 errors).
- docs/registry.md row 9617-9656 updated.
Left: PLAN.md resume line + fix-ledger row (`tools/agent-merge.cjs` / ledger tool), selftest-all incremental (not run on this head),
`gate-check --base 2df4eb106`, chain `--after` every pending `probe-out/queue/chain-*` + one autoshare
(pattern `C:\ts3wt\_selftest-logs\start-slot4-1221g.cjs`), PR #3 comment. §16.1 invite row: other agent.
