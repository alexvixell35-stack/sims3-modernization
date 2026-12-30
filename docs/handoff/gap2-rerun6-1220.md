# gap2 rerun6 lane (2026-12-20, lenovo): handoff at context cap

Branch bugfix/gap2-rerun6-1220 from 057729b37 (rerun5 triage handoff), worktree C:\ts3wt\gap2-rerun6-1220.
Job logs: C:\ts3wt\gap2-rerun5-1220\probe-out\queue\clouding-gap2-rerun5-1220-2026-12-20-gap2-*.
Earlier triage: docs/handoff/gap2-rerun5-triage-1220.md (same branch history).

## Done in this lane
- gap2-destroy-gate (hollow repro, 5th): repro clouded-destroy-gate-run-sv step 17 `sim_visit_lot how=goto` replaced by
  `setup_sims {sims:[picked:1], near:"@far", lot:"far", autonomy:false}` (EA Teleport Me Here). Cause: the walk makes EA spawn a
  generated NPC car (GetVehicleForSim); with the home clouded at step 15, HpNpcCars (CloudedHousehold.cs, designed GC-12 cleanup,
  NpcCarDrop needs a GeneratedOwnableForNpc car in inventory) drops it and fades the visitor (`clouded-household: npccar sim=Jamie
  Jolina`), then step 20 refuses. No walk = no generated car = no fade. Repros-only change, no mod or agent change, no build.
  Unproven: Teleport Me Here onto the far lot's centre point (a building there may misplace the Sim; step 18 sim_where shows it,
  step 20 refuses if the Sim is not on a lot outside the household).

## festival (classified, NOT fixed yet)
- Cause of HOLLOW: kick pending = marker season != EA's target for today (CloudedFestivalLots.cs FlHarness, CloudedFestivalCore
  KickPending). Each 0:00 jump moves to a day with a new target, so the second 0:00 jump (steps 13, 23, 29, added rerun4) itself
  re-arms kick=1 (`season=2 target=5 kick=1 venue=SummerFestival` at hour 0.60) and EA swaps the set only at its 3:00 alarm; the
  120 s wait at normal speed reached hour 2.20 only. First jump cleared at 0.56 because that day's target already matched after the
  step-10 4:00 pass. So the second jump is the wrong fix.
- Proposed fix (repro only): drop the second 0:00 jumps (steps 13, 23, 29) and instead, when step 12/22/28 state shows kick=1, wait
  for kick=0 with maxS covering the 3:00 alarm at normal speed (~0.8 game h per real min: from 0:00 that is ~240 s, set maxS 300,
  sameMaxS 280), OR set_speed ultra during that wait then back to normal. Check before choosing: case 3 (steps 32-33) needs the
  re-cloud before a 3:00 pass; if the wait ends after 3:00, step 33 `hour 4` must still pass a 3:00 (does test_env hour go to the next
  day when the hour is already past? read TestEnv in mods/ts3agent before relying on it).
- Forbidden line `lot-limit: queued-take-out lot=0x7D6F001A00D62480 ms=61332 limit-ms=60000 end=refused` (ts3native.log 3748):
  preceded by 7x `recloud refused ...: a tied Sim routes to the lot: sim=Claire Ursine route=near (retry)` (lines 3207-3602) and
  `ufplan ... Claire Ursine own task` (3019). Not yet classified: check Claire Ursine's scope (household/NPC) in the job's -repro.jsonl
  or native.json. If she is an NPC routing to Central Park, the refusal is the designed tied-route gate and the end=refused take-out
  after 60 s is the lot-limit ceiling working (correct refusal: allow it in this job's forbid list or end her visit in recloud_free).
  If the limit should never be reached by a retrying tied route, it is ours (CloudedRecloud lot-limit). Evidence needed first.

## claims-tied (FAIL) and far-away (HOLLOW): not triaged beyond docs/handoff/gap2-rerun5-triage-1220.md
- claims-tied: `far repro check: WRONG: Erin Kennedy body True, lot loaded False, taken False, lots kept +1 (pregnant:2,...,romance:1)`
  at tied-control (08:23:50). Read steps before it in clouding-gap2-rerun5-1220-2026-12-20-gap2-claims-tied.log: likely the control
  half picked a tied home again (repro).
- far-away: `liveaway: op REFUSED no candidate whose home is out (candidates 14)`; recloud_free homes paged back in (`must-load: near
  the camera`) or refused (`unknown scope (no household)`). Repro must keep the camera away / cloud a home that stays out before
  `away visit`.

## Remaining steps (in order)
1. Finish festival + claims-tied + far-away repro fixes in repros.json (and mods/ts3agent only if needed: then build
   game-copy/ts3agent.package.gap2-rerun6-1220-ea169 and repin agentPackage).
2. Rerun queue tools/harness/queues/clouding-gap2-rerun6-1220.json: copy clouding-gap2-rerun5-1220.json, gateBranch
   bugfix/gap2-rerun6-1220, note prefixed "Rerun 6 ...", same ts3fixes/asi/ini pins (no mod change so far). If the festival
   lot-limit line is judged a correct refusal, adjust that job's logForbid (with regexCases on a real matching and non-matching line).
   `node tools/harness/queue.ts tools/harness/queues/clouding-gap2-rerun6-1220.json --dry-run`.
3. Commit; selftest-all as a detached waiter on C:\ts3wt\_selftest-logs\heavy-turn.lock (no "gate-check" in its command line).
4. gate-check --base 057729b37 (or 482f3ea59 as the rerun5 code parent); push to dev with the PERSONAL_GITHUB_TOKEN helper.
5. Chain gap2-rerun6-1220 --after the live tail (track.ts status: was chain-recskip-fix3-1220 pid 13420 at 16:43), from this
   worktree with TS3_PROPAGATE=0; autoshare with the chain pid; one PR #3 line.
unloaddesimhomewake stays OFF (no job reached its check).

## festival (fixed in repro, 2026-12-20 evening)
- Wait fix (repros.json clouded-festival-sv only): after each second 0:00 jump (old steps 14, 24, 30) a new `test_env hour 3` step
  (AddOneHour from ~0:36 lands ~3:36, past EA's 3:00 swap); the following kick=0/window=0 wait keeps maxS 120 / sameMaxS 96, new hollow
  text. regexCases noMatch gained the real rerun5 line `season=2 target=5 kick=1 ... hour=0.60`. fix-repro-check: the only failure is
  pre-existing far-claims-tied-sv (`regexCases /^clouded-desim: far state on=True / is no mustMatch`), not touched here.
- Unproven: (a) EA's kick at 3:00 may re-arm the FestivalTNS notice (rerun4 hollow cause); recloud_free then refuses with
  "festival notice pending" (fails fast, readable). (b) Case 3: step `season spring, hour 4` now starts at ~3:36, so it passes no 3:00;
  the fix arm still sees kick pending (target = current season after ForceRequestSeason, CloudedFestivalCore.TargetSeason) and replays
  it at page-in, but the vanilla arm (clouded-festival-vanilla-sv, unchanged) would no longer match if it gets the same change.
- lot-limit line classified: correct refusal, not household. Evidence: ts3native.log 2372 `cloudedborn: ep-venue recloud queued=1`
  (the mod's own ep-venue re-cloud at Play, before any harness recloud), 3207-3602 `recloud refused ... a tied Sim routes to the lot:
  sim=Claire Ursine route=near (retry)`, 3748 `lot-limit: queued-take-out ... ms=61332 limit-ms=60000 end=refused`. Claire is not
  household/selected/unknown: RcAddRouter sets Household = UdPlayer (household, selected, unknown) and such a router returns
  "(household: ...)" before the tied check (CloudedRecloud.cs 790, 834-838); active household is Alto. The 60 s ceiling ended the op,
  lot stays loaded (vanilla).
- NOT fixed: repros.json cannot allow a NEVER_LOG line. The only exemption is the queue job's neverLogControl, which also demands the
  line in logRequire (a control). Needs a harness decision (e.g. a job-level allow with reason and no logRequire, in queue.ts, with
  regexCases), or the rerun FAILs again whenever the ep-venue re-cloud meets a tied NPC route for 60 s.

## 2026-12-20 night: claims-tied + far-away repro fixes (WIP commit, context cap; not built, not game-run)
- claims-tied: FarReproChecks.cs `tied-clear-arm` now also CancelAllInteractions + SetPosition(lot.EntryPoint()) and answers
  `... why=none on lot <bool>` (armed only when LotCurrent == the lot). New mode `tied-where` (sim_where cannot name a runtime-picked
  NPC: Util.FindSim takes a name, picked:N, household:N or an id only) inserted as a step after the household_where before the control
  re-cloud, mustMatch `^where: .+ on lot True lot=`. regexCases updated. fix-repro-check failure on far-claims-tied-sv (stale key
  `^clouded-desim: far state on=True `, also failed on parent 057729b37 [verified]) fixed: key renamed to the step-12 regex
  `... wake-home=True/[0-9]+`, plus a case for the until regex ` wake-home=True/[1-9][0-9]*`. fix-repro-check ok.
- far-away: copy of `away-arm` inserted before the nine re-clouds (new step 16); two extra re-clouds with the home list rotated
  (start 4 of 9 before the visit bring, start 7 of 9 before the host bring); old step 29 stays before the venue bring.
  Risk: away-arm picks by hour; the venue at step 16 may differ from the one re-armed at step 26 (both move the camera away from home).

## Remaining steps (next agent)
1. festival lot-limit allow (queue.ts, harness change on this branch, merge only between game runs). Plan: job key `neverLogAllow:
   { "<NEVER_LOG key>": { "line": "<regex, group 1 = lot>", "cause": "<regex, $1 = escaped lot>", "why": "<reason>" } }` in JOB_KEYS
   (queue.ts 548) + validation next to neverLogControlBad (1719; key must be a NEVER_LOG key, why >= 10 chars, both regexes compile,
   line has a group) + neverLogVerdict (1728, caller 5256) drops, for that key only, lines matching `line` whose `cause` (lot filled in)
   appears earlier in the log. Festival job value: key `lot-limit: (?!needed-load )\S+ lot=0x\w+ `, line
   `lot-limit: queued-take-out lot=(0x[0-9A-F]{16}) ms=\d+ limit-ms=60000 end=refused$`, cause
   `recloud refused lot=$1: a tied Sim routes to the lot: sim=.+ route=\S+ \(retry\)`. Real lines: rerun5 festival ts3native.log 3207
   and 3748 (C:\ts3wt\gap2-rerun5-1220\probe-out\queue\...gap2-festival-0808-ts3native.log). regexCases on the job + a queue.ts
   self-check case (allowed with cause; FAIL without cause, FAIL for end=finished, FAIL for another job without the key) + mutant lines.
2. Build ts3fixes test package for EA (FarReproChecks changed), builds.json `ts3fixes.gap2-rerun6-1220` + sha256; queue
   clouding-gap2-rerun6-1220.json from rerun5 (gateBranch bugfix/gap2-rerun6-1220, "Rerun 6" note, repin fixesPackage), dry run.
3. selftest-all + gate-check --base 057729b37 as detached waiter on C:\ts3wt\_selftest-logs\heavy-turn.lock; GATE PASS: push dev
   (PERSONAL_GITHUB_TOKEN helper), TS3_PROPAGATE=0 chain.ts start gap2-rerun6-1220 --after <live tail per track.ts>, autoshare, one PR #3
   line "From lenovo:". unloaddesimhomewake stays OFF by default.

## 2026-12-20 finisher: done
- queue.ts neverLogAllow (job key, neverLogAllowBad validation, neverLogVerdict per-key filter, jobRegexKeys in fixes-require.ts so
  regexCases must cover line + cause, self-check block on real rerun5 lines, 2 mutants): `queue.ts --self-check` ok.
- Same-venue away-arm: FarReproChecks.cs `sFnrAwayLot` keeps the first away-arm venue while EA still wants >= 1 Sim there.
- Build ts3fixes.package.gap2-rerun6-1220-ea169 sha 58ed194fc498... (TS3_REF_DIR=game-copy/assemblies-ea169), refs-resolve-check
  0/0/0/0 vs ea169, builds.json row. ts3agent unchanged since 057729b37: queue keeps ts3agent.package.gap2-rerun5-1220-ea169.
- Queue tools/harness/queues/clouding-gap2-rerun6-1220.json (from rerun5, new gateBranch/fixesPackage, festival neverLogAllow +
  queue regexCases), dry run exit 0 (WARNs as rerun5: interpolated lines).
- Left: selftest-all + gate --base 057729b37 via the heavy-turn waiter, push, chain after the live tail, autoshare, PR #3 line.
- Waiter C:/ts3wt/_selftest-logs/turn-gap2r6.cjs (detached, log turn-gap2r6.out) runs selftest-all + gate on its heavy-turn, then push, chain after the live tail, autoshare (autoshare-gap2-rerun6-1220), PR #3 line. BLOCKED lines in its log need an agent.
