# 901. Holistic fix pipeline: from one bug per agent to bug families, a lead queue and shared proof

Written 2026-12-03 (UTC). Research and plan, plus one tool (`tools/harness/lead-queue.ts`) run over the existing logs.
No game run was made for this doc. Nothing here changes the game.
Tags: [measured] from logs or tool output named beside it, [verified] read in the repo, [inferred] reasoning,
[web] from another project's public write-up ([web, snippet] = search snippet only, primary page not read).

The player's ask: "look at the data and what we've done and figure out a more holistic approach to fixing more things based
on other projects with AI". Up to now the loop was: an agent picks one lead, builds one switch, runs one off/on game.

## 0. Summary

1. **We do not lack tools, we lack a funnel.** The repo already has a log census (`log-issues.ts`), a static scan queue
   (`night-scan.sh`), a repro library (1,238 entries), a story fuzzer, stuck scanners and hitch reports. Nothing joins them,
   nothing records which leads are closed, and each agent re-discovers its lead by hand. [verified]
2. **Leads cluster into few families.** 6,297 issue keys from 1,134 logs fall into 14 families; five of them hold 80% of the
   keys (§1.3). Our PRs fixed these one interaction at a time (about 220 fix PRs, §1.1). [measured]
3. **Effort and evidence do not match.** Boats/water got 14 PRs and now has 8 open keys; dead references, unreachable
   targets (locked portal / no path) and lot entry are in far more player logs and have few shared fixes. [measured]
4. **The game slot is the scarce resource and two thirds of it is not measuring.** In 274 h of game time over 23 days,
   measured windows were 33%; the rest is start, load, settle, snapshots, close, crashes and failed starts (§1.4). [measured]
5. **Other AI projects converge on one shape** (§2): a scored queue picked by a script, a cheap machine-checked verdict,
   dedupe by signature and by "fixed by the same patch", sibling search after every success, and a permanent regression set.
6. **Plan** (§3-§5): a lead queue with states, seven bug families each with one shared fix surface, run-end invariant checks
   that ride on every run, signature buckets for script errors, sibling rules mined from our own fixes, and a shared slot
   spool. First five builds are written as briefs in §6.

## 1. Inventory

### 1.1 What we built [measured: `gh pr list --author alexvixell35-stack --state all`, 2026-12-03]

375 PRs: 19 merged, 53 open, 303 closed (upstream takes most work through local-master syncs, so closed is not rejected;
not checked per PR [inferred]). By title keyword:

| Area | PRs | Shape of the work |
|---|---|---|
| Harness, tools, docs | 131 | agent steps, queue, reports, repros |
| Script errors and EA logic batches (docs/580-593, 587, 588) | 48 | sweep batches of 17-65 switches each |
| Household facilities and household routing (fridge, sink, bath, bed, seats, stairs, doors, lines) | 48 | one switch per object or wait |
| Native route speed, locks, hitches | 35 | memos, RO clones, job yields |
| Memory, leaks, dead references | 29 | sweeps per holder type |
| Unseen NPC shortcuts (visits, rabbit holes, trips, safe spots) | 23 | one switch per trip kind |
| Mono JIT / offload research | 20 | closed research line |
| Boats, water, skating, surfing | 14 | one switch per stuck place |
| Crash guards | 12 | one guard per crash signature |
| Emergencies and services | 8 | firefighter fixes mostly |
| Pets | 7 | petrelax, petfireplan, petlock, petfloor |

Totals in the tree: 1,223 switches (1,110 ts3fixes, 116 native), 242 of them exempt from the every-fix-has-a-repro rule
(`fix-repro-check.ts`); 1,238 repro entries, of which 70 watch for stuck Sims and 37 watch a counter; 8 known EA script
error signatures (`known-script-errors.json`). [measured]

The recurring fix shapes in those PRs (each appears 5 times or more in the titles) [measured from titles, inferred as shapes]:

- **"EA never ends X"**: outfit waits, chess stage, skating loop, surf line, rink exit, stale line head, horseshoe solo,
  firefighter leftovers, stand-and-wait at a locked room, sync waits.
- **"A Sim re-plans a route that cannot succeed"**: bouncer memo, boat no-path memo, NoPathMemo, pet loops, burnt tiles,
  mop unreachable, velvet rope, ladder foot.
- **"A dead object or Sim is still held"**: deadrefsweep phases 9-13, follower lists, bake sale seller, dating profile.
- **"A whole-world scan where a lot or a list would do"**: PushHeld, hover train test, rabbit hole import, nearest lot.
- **"Two Sims want one thing"**: fridge, sink, mop claim, seat clash, platters, elevators, rabbit hole doors.

Each shape is a rule we can search for instead of waiting to trip over the next instance (§4.5).

### 1.2 Where hitch time goes [measured: 528 `sNNN-report.md` files, 1,902 hitches >= 300 ms, 1,339 s]

| Cause | Hitches | Seconds | Share |
|---|---|---|---|
| Sim-thread CPU inside one frame | 1,088 | 936 | 70% |
| Wait for a route job | 310 | 157 | 12% |
| Sampled, no split | 155 | 87 | 6% |
| Sync route plan | 142 | 62 | 5% |
| Lock wait (incl. lock 918) | 121 | 49 | 4% |
| GC | 31 | 25 | 2% |

Top callers inside the sim-CPU frames: `System.Object.GetType` 109 s (32 hitches), `Assembly.GetTypes` 73 s (28),
`World_FindGoodLocation` 62 s (141), `Query_GetObjects` 50 s (127), `Route_PlanFromPoint` with a cut stack 41 s (71),
`Simulator_LoadXmlAsDocument` 19 s (8), `GameUtils.IsInstalled` 20 s (3).

Limits: these reports come mostly from Isla Paradiso and Sunset Valley route storms with fixes on, so route causes are
over-represented against a calm household. The two reflection rows are few, very long hitches; one stack names our own
`AutTuningHook.AddTuning`, so part of that time may be ours or a mod's, not EA's (settled in §8.2: EA's calls, at load screens).

**Correction (B4 static part, §8.2) [measured]:** the two reflection rows are load-screen frames, not play hitches. All 32
`Assembly.GetTypes` hitches (82.5 s) fall before the first `Handlers.LoadWorld` line (game start: EA's initializers walk every
assembly); 17 of the 26 matched `Object.GetType` hitches (113.9 s) fall inside a world load (every object's `OnStartup` /
`AddInteraction` runs `InteractionObjectPair.AddTuning`, whose EA body calls `GetType`), only 9 (6.8 s) in play. The
`AutTuningHook` frame is our pass-through header on that same EA method; it adds no `GetType` call. `route-stutter-report.ts` now
gives such frames the cause `load screen (startup | world load)`, and `lead-queue.ts` drops them (172 of 1,902 hitch rows).
So the sim-CPU callers left for F4 are `World_FindGoodLocation`, `Query_GetObjects` and the cut `Route_PlanFromPoint` stacks.

Reading (before the correction): four script-to-native calls and two reflection calls carry about 355 s of the 936 s. That is a short caller list,
and docs/872 (world-loop scaling, ours under issue #841) already owns the world-scan part.

### 1.3 Bug families in the logs [measured: `lead-queue.ts` over 729 fixes-on, 171 default and 234 player logs + 11 ErrorTrap reports]

6,297 issue keys after bucket hygiene (7,708 before: our own counters, by-design long interactions and keys that carried
Sim or lot names were dropped or merged). "Mentioned" = the key's main word occurs somewhere in docs/ or the ts3fixes
source (weak). Score = sum over open keys of (runs, player runs x3) x log10(events).

| # | Family | Keys | Open | Mentioned | Events | Most player logs for one key | Open score |
|---|---|---|---|---|---|---|---|
| 1 | dead-ref (dead references, census growth) | 1,210 | 930 | 280 | 4,959,145 | 179 | 21,205 |
| 2 | other (unclassified interactions) | 796 | 281 | 515 | 109,590 | 87 | 7,931 |
| 3 | facility (bed, bath, toilet, sink, fridge, seats, food) | 1,235 | 544 | 691 | 28,801 | 38 | 5,764 |
| 4 | script-exception (managed exceptions, resets, ErrorTrap) | 218 | 81 | 137 | 2,049 | 8 | 4,021 |
| 5 | door-privacy (locked portals, privacy) | 584 | 242 | 342 | 24,983 | 38 | 4,020 |
| 6 | engine-lock (sim thread waits on a native lock) | 781 | 177 | 604 | 45,606 | 53 | 3,535 |
| 7 | lot-entry (visits, rabbit holes, venues) | 276 | 52 | 224 | 89,216 | 129 | 2,429 |
| 8 | social-sync (socials, sync waits, paired activities) | 533 | 142 | 391 | 36,066 | 85 | 2,358 |
| 9 | stuck (holds, failure spam, reservations) | 345 | 254 | 91 | 9,863 | 111 | 2,234 |
| 10 | pets | 159 | 56 | 103 | 2,486 | 23 | 193 |
| 11 | emergency-service | 53 | 19 | 34 | 5,319 | 19 | 59 |
| 12 | water | 35 | 8 | 27 | 2,111 | 20 | 34 |
| 13 | vehicle | 41 | 9 | 32 | 781 | 40 | 26 |
| 14 | vertical (stairs, ladders, elevators) | 31 | 1 | 30 | 202 | 11 | 2 |

Open keys that appear in the most player logs:

| Player logs | Key | Events |
|---|---|---|
| 179 | `etderef` Fish held by `FishBowl.mFishInBowl` | 1,644 |
| 80 | `routejob` GoInsideAtStart target Lot: result 16 | 859 |
| 38 | `reserved` DestinationPortalLocked: ServingContainer_CleanUp target Plate | 1,052 |
| 35 | `reserved` blocked by a loveseat (PillowFight target Sim) | 89 |
| 35 | `routefail` Book_PutAway target BookGeneral: NoPathToDestination | 84 |
| 26 | `lock` package lock (waiter `0x004A94EC`, holder main from `0x004A8E22`), 16.3 s waited in all | 736 |
| 17 | `lock` routing-snapshot lock (waiter `0x0072BD3A`), 46.7 s waited in all | 617 |
| 17 | `reserved` blocked by Sim (SocialInteractionB target Sim) | 2,083 |
| 14 | `routefail` GetHomeworkForDoWith target Homework: NoPathToDestination | 225 |
| 8 | `errortrap` Destroyed Object Found: three door types (the WelcomeWagon `mFrontDoor` holder in `etderef`) | 24 |

Also: `owreset: Perform` and `owreset: InstantiateAtHome` (the NRaas Overwatch stuck-check reset, logged by ts3fixes) appear
in 631 and 582 runs. They are the most widespread reset signal we have; this pass found no per-cause split of them.

Limits [verified in the tool]: counts depend on which diagnostic lines exist and on which switches a run had on (a key that
is `on-only` may be a line only our switch writes). A key is a symptom, not a confirmed bug: the Fish row may be a harmless
stale field. Player logs come from one player's saves. The classifier is a first-match keyword list; `other` is still 13% of
keys. Families 10-14 are small in the logs: either they are fixed (water, vertical) or our diagnostics do not see them
(emergencies happen rarely in soaks). Brief B1 fixes the state and classifier gaps.

### 1.4 Where game-slot time goes [measured: 1,166 `phase-*` run dirs, 2026-11-10 to 12-03]

- 273.7 h of game time, median run 5.5 min, mean 14.1 min; 2 to 24 h of slot use per day.
- Load to live mode: median 67 s, 23.5 h in all (8.6%).
- Measured windows (first phase start to "measurement end", the 614 runs that log both): 91.4 h (33%).
- The other 58%: start, menu, settle, snapshots, close, restore, and runs with no window at all (552 runs: crashes, failed
  starts, script-only runs, early closes).
- Result lines seen: 184 QUIT, 53 CRASH, 11 HANG, 5 LOAD FAIL, 5 OK (only runs that print a RESULT line).
- Phase kinds: storm 572, idle 380, routine 114, socials 83, party 79, health 72.

Reading: most slot time serves one switch per run, and a run's log is read only for that switch. The same logs hold the
6,297 keys of §1.3, which nobody looked at when the run ended.

### 1.5 Static queue [measured: `~/dev/ts3-runs/scan-queue.txt`]

4,058 unverified static hits, 1,816 verified. Largest rules: IDisposable rules 1,145, always-true conditions 345,
unassigned fields 256, alarm field overwritten 186, VFX not stored 182, route result ignored 97, hidden left on exit 75,
sleep-wait with no exit 73, broadcaster overwrite 69, listener overwrite 57. The queue is ranked by rule, not by whether the
method ever shows up in a log, a census or a hitch. That is why reading it costs agent time for little yield.

## 2. What other projects do, and what transfers

Our limits: one handheld, one game at a time under Wine, no source, a scripted harness, Claude agents.

| Source | What they do | Transfers as |
|---|---|---|
| DARPA AIxCC finalists, SoK paper (arXiv 2602.07666) [web] | All seven systems run `candidate -> proof input -> validate -> dedupe -> patch -> re-validate`. Dedupe by stack and sanitizer signature, then by "one patch covers these proofs". Patch accuracy ranged 23-100%; stability and accuracy decided the ranking, not raw finding power. | No fix without a repro script. Dedupe leads by "which existing switch makes it vanish" before any agent reads code. Validate a fix against every repro of its family. |
| Team Atlanta ATLANTIS [web, snippet] | Checks every new proof input against already-built patches before spending patch effort. | Run each new repro once with the full proven set on. If it passes, record `fixed-by` and close. |
| Trail of Bits Buttercup [web, snippet] | Two-stage clustering: stack similarity first, then merge groups fixed by the same patch. | Signature first, shared fix second: exactly the family idea. |
| Google Naptime / Big Sleep, XBOW [web, snippet] | The verdict is machine-checked by a controller, never by the agent; findings carry "validated" or "informational". | Harness verdict files decide; agents cannot edit them (§4.7). Our "proven" / "not run" labels stay. |
| Anthropic zero-day write-up (red.anthropic.com, 2026) [web, snippet] | Focus on bug classes with a cheap oracle. | Prefer families whose proof is a counter or a log line (exceptions, resets, route-fail loops, dead refs) over "feels smoother". |
| Mozilla Socorro signatures [web, snippet] | Signature = top frames after skip lists (irrelevant frames), sentinel frames (start here) and prefix frames (extend). | Skip ErrorTrap, alarm, task and our hook wrapper frames; the signature is the first EA gameplay frames. Extends `known-script-errors.ts`. |
| Sentry grouping, Microsoft WER / ReBucket [web, snippet] | Group by in-app frames, then exception type, then message. Volatile text in the key causes "bucket spray". | Done in `lead-queue.ts` `canon()`: Sim names, lot names and clock times merged 7,708 keys into 6,297. |
| Meta SapFix / Getafix [web, snippet] | Cheapest strategy first: templates mined from past human fixes, then mutation. A fix must build, stop the crash and add no new crash. | A fix-template library mined from our own 1,223 switches (§4.5). A fix run also checks "no new key appeared" (§4.4). |
| Google AI patching of sanitizer bugs [web, snippet] | About 15% of bugs fixed automatically; validation is rebuild and re-run. | Expect a low hit rate per lead, so make the check cheap and batched, not the search clever. |
| Factorio desync tests, OpenTTD desync debugging [web, snippet] | State checksums at fixed ticks; replay from periodic saves and bisect; a debug mode validates caches. | A state digest at fixed sim-times, diffed off against on, as a generic regression detector (§4.4). Start repros from prepared scenario saves. A verify mode for every memo (many of ours have one). |
| Dolphin FifoCI [web, snippet] | Every change replays recorded logs of past bugs, unsolved ones too. | The repro library is the regression set; pack many repros into one load (`repro.ts run-many` exists). |
| Chris Lewis, one-shot decompilation with Claude, and the long-tail follow-up [web, both pages read] | A script, not the agent, picks the next function (a scorer trained on logged outcomes). One build-and-verify script with terse output. A give-up cap and a "difficult" list. Next task = "similar to one already solved". Hooks stop the agent from editing the verdict. Cheaper model for mechanical work. | The lead queue picks; an outcome log trains its score; a lead that fails twice goes to `difficult`; after each proven fix a sibling search finds the same EA shape elsewhere. |
| IRIS (LLM + CodeQL) [web, snippet] | LLM writes the rule specs, the analyser runs them, LLM filters; false discovery still about 85%. | Static hits are candidates only. Rank them by runtime evidence and confirm in the harness. |
| Copilot Autofix [web, snippet] | Re-runs the same query after the fix. | Re-run the semgrep rule on our patched method before any game run: a free pre-filter. |
| EA SEED curiosity agents, TITAN [web, snippet] | Exploration rewarded for new states; LLM reads logs as a second oracle. | The story fuzzer varied around known-bad scenes; an agent reads only the compact rider report, never raw logs. |
| NRaas ErrorTrap / Overwatch [web, snippet; source mirror in `game-copy/nraas-src`] | Logs what it corrected; the community rule is that only repeated identical errors matter. | Their correction lines are a free signature feed (already parsed as `errortrap`, `owreset`). |

Not sourced in this pass (no claim made): the unofficial patches for Skyrim, Oblivion, Fallout New Vegas and Bloodlines,
OpenMW, OpenRCT2, ScummVM, OSS-Fuzz-gen, LLM4Decompile, Wuji, Ubisoft CLEVER. Mods by zoezoe were not looked at and no idea
in this doc comes from them.

The eight patterns, ranked by fit:

1. Signature-bucket everything every run emits and rank by breadth, so the queue comes from data.
2. Pre-check a new lead against the existing switches; dedupe by "fixed by the same switch".
3. Batch validation: many switches per run, bisect only on a regression; validate against the family's repros.
4. A scored queue picked by script, with an outcome log, a give-up cap and a `difficult` list.
5. Sibling search after each proven fix; a fix-template library.
6. One verify entry point with a deterministic verdict; agents cannot edit it.
7. State-digest diff at fixed sim-times, off against on.
8. A permanent regression set started from prepared scenes.

## 3. The pipeline

```
 every game run, any agent ──► rider: invariants + census lines (§4.4)
 player logs, ErrorTrap files ─┐
 static scan queue ────────────┼─► lead-queue.ts: buckets ► families ► score ► state (§4.1-4.3)
 hitch reports ────────────────┘                     │
                                                      ▼
                     pre-check: does the proven set already fix it? (§4.2) ── yes ► state fixed-by, done
                                                      │ no
                                                      ▼
                     forced repro (30 s to 5 min), draft from stuck-scan / interaction sweep
                                                      │
                                                      ▼
                     fix at the FAMILY's shared surface (§5), default off, hh switch for household
                                                      │
                                                      ▼
                     slot spool: family repros + regression pack in one load (§4.6)
                                                      │
                                                      ▼
                     outcome row (tokens, runs, verdict) ► score weights; sibling rule ► static queue (§4.5, §4.8)
```

Rules that stay as they are: confirmed bugs only, no EA tuning, immersion first, household behaviour behind hh switches,
player orders never redirected, manual locks never bypassed, no save/load work, Mono GC is Rodney's, everything default off,
RE with tools only.

## 4. Pipeline improvements

Cost = wall-clock for one agent. Gain is stated against what we measured in §1.

### 4.1 Lead queue with families and states (built, v1; v2 in §8.1)

- **What.** `tools/harness/lead-queue.ts` (this branch): the `log-issues.ts` census per run mode, bucket hygiene, 14
  families, a score that weights player logs three times, `on-only` and `player` flags, and
  `tools/harness/lead-state.json` (`built`, `proven`, `no-gain`, `by-design`, `not-ours`, `claimed`). 19 s over all logs.
- **Gain.** An agent starts from a ranked family table instead of a hand-picked lead. Closed leads stay closed: today
  3,501 keys are only "mentioned" and 0 have a state.
- **Cost.** v1 done. v2 (brief B1): about 2 h, no game run.
- **Proof.** `--self-check`; the same command reproduces the tables in §1.3.

### 4.2 Pre-check and dedupe by fixing switch

- **What.** Per key, events per run in fixes-on runs against default runs. A key whose rate drops by 5x or more with fixes
  on gets `fixed-by: candidates` (the switches on in those runs); one repro run with the proven set confirms it. A key that
  only exists with fixes on is a regression candidate and goes to the top.
- **Gain.** Stops agents from fixing what a sibling switch already fixes, and finds our own regressions from logs we
  already have (729 fixes-on against 171 default runs).
- **Cost.** In B1 (about 30 min of it). Confirmation rides on the regression pack (§4.6).
- **Proof.** Known pairs come out right: `petfireplan` (11,498 to 12 route fails), `burnttilefloor`, `boattaximemo`.

### 4.3 Script-error and reset buckets with auto-repro

- **What.** Extend `known-script-errors.ts` from 8 hand-written signatures to buckets for every `ScriptError_*.xml`,
  ts3fixes exception line, `owreset` line and stall-watch stack: skip list (ErrorTrap, alarm, task, hook wrappers), signature
  = exception type + first three EA gameplay frames. For each bucket, a draft repro: the top frame's interaction class, pushed
  through the existing `interaction_sweep` step on a matching object.
- **Gain.** `owreset` alone is in 631 runs with no per-cause split. Script errors have the cheapest oracle there is: the
  error either fires or it does not.
- **Cost.** About 3 h tool work, then one 10-min sweep run per 20 buckets.
- **Proof.** Each bucket reproduced by its draft repro at least once (count reproduced / total); a fix shows 0 hits on the
  same repro.

### 4.4 Run-end invariants as a rider on every run

- **What.** One ts3agent step `invariants` and one harness hook that calls it before any run closes, whoever owns the run.
  Checks (read-only, one pass, not per tick): a Sim whose head interaction is older than its limit and is not in
  `stuck-rule.ts`; an object in use by a Sim that is gone or elsewhere; a line or reservation list that holds a destroyed or
  absent Sim; a Sim in a hidden room or outside the world; a routing Sim that has not moved; alarm, broadcaster and listener
  counts against the run start; destroyed objects still held (the `etderef` walk). Output: one JSON line per violation with
  Sim, interaction, object type, spot; `lead-queue.ts` reads it as kind `invariant`. Plus a compact state digest (per Sim:
  lot, interaction, queue length; counts per object class) at fixed sim-times for off-against-on diffs.
- **Gain.** Every one of the roughly 50 runs a day becomes a bug detector for free, instead of only the 72 `health` phases
  so far. Violations carry the scene needed for a forced repro (`stuck-scan.ts` already drafts those).
- **Cost.** About 3 h build, one 10-min run to prove. Per run: under 1 s at close.
- **Proof.** A seeded violation of each kind (test-only agent steps exist for stuck, box-in, hold) is reported; a clean
  idle run reports none beyond the by-design list.

### 4.5 Sibling rules: mine our own fixes into static rules

- **What.** For each of the five fix shapes in §1.1, one semgrep or ast-grep rule written from the EA code a proven fix
  patched (the rule must match that method: that is its self-test), run over the decompiled gameplay assemblies. Hits enter
  the queue as `sibling-of:<switch>`. Rank all static hits (the 4,058 too) by runtime evidence: the method or its class
  occurs in a lead key, a call census, a hitch caller or the usage rank (`tools/static/usage-rank.py`, `hot-rank`).
- **Gain.** Turns "EA never ends X" from about 10 separate finds into one search. Cuts the static queue to the part that runs.
- **Cost.** About 1 h per rule, 2 h for the ranking join. No game run until a hit is picked.
- **Proof.** Each rule finds the methods our existing switches patch (recall on known fixes); precision is reported from
  the first 20 hits checked with `ilspycmd`.

### 4.6 Slot spool: pack the game slot

- **What.** Agents stop holding `game.lock` for their own 25-minute run. They drop a job file (world, save, switches,
  repro ids, minutes, verdict rule) into a spool; one runner packs compatible jobs into one load: repros at least 150 m
  apart on the same save (`repro.ts run-many` rule), ABBA arms inside the load (`repro-loop.ts`), the family's regression
  repros and the invariant rider added to whatever load runs. Soaks stay for natural-play evidence only, and then with every
  unproven switch on in the second half (the player's "many tests per run" rule).
- **Gain.** Load is 8.6% and the measured share 33% today; packing three jobs per load removes two loads and two settles
  (about 3 min each) and, more important, the queueing between agents. Target: measured share above 50%.
- **Cost.** About 4 h (spool format, packer, runner on top of the s1100 script); one smoke run.
- **Proof.** The same script that produced §1.4 run over one week before and after.

### 4.7 One verify entry point, verdict files agents cannot edit

- **What.** `prove.sh <switch>`: build, self-checks, spool the switch's repro with off and on arms, print one line
  (`PROVEN off N / on M`, `NO GAIN`, `NOT REPRODUCED`, `VOID <reason>`). A Claude Code hook refuses agent edits to result
  files, `proven-fixes.txt` outside that script, and repro `expect` blocks in the same commit as the fix.
- **Gain.** Fewer wrong "proven" claims (AIxCC: accuracy beat capability), shorter agent reports.
- **Cost.** About 2 h.
- **Proof.** A deliberately broken fix yields `NO GAIN`; an agent edit to a result file is refused.

### 4.8 Outcome log, give-up cap, `difficult` list

- **What.** One JSONL row per lead worked: family, score at pick time, agent tokens, game minutes, verdict. Two repro
  attempts without a reproduction move the lead to `difficult` (state file) and the agent stops. Monthly, refit the score
  weights on proven-per-token.
- **Gain.** We learn which families pay. Today the cost per proven fix is unknown.
- **Cost.** About 1 h, in B1.
- **Proof.** Rows exist for every lead closed after the change.

## 5. Bug families, ranked, each with one shared fix surface

Ranked by player-log breadth, hitch seconds and how many open keys one shared fix can close. "Shared" names existing code
to build on; nothing here adds a parallel mechanism.

| # | Family (root cause) | Evidence | Shared fix surface | Expected gain | Cost | Proof |
|---|---|---|---|---|---|---|
| F1 | **Unreachable targets**: EA picks a target with no reachability test, the route fails, autonomy picks it again. Covers door-privacy, most of facility, lot-entry result 16, pets on floors, Book_PutAway, homework. | 2,095 keys, 143,000 events; rows 2, 3, 5 and 9 of the player table | One reach answer: `reachcache` (rooms a Sim cannot enter) + `NoPathMemo` / `npmhousehold` + `autonomyfailcooldown`, keyed by Sim rights and species and by door generation (`doorgen`), asked before the route plan. Household use behind the hh switches; player orders never filtered. | Closes route-fail loops as a class; fewer sync plans (5% of hitch time) and failure balloons | 6-8 h in three steps (census of who asks, shared key, wire the top 10 callers) | Route-fail and rfspam counts per family off / on in one storm + natural-play run; 0 new keys; no player-order redirect |
| F2 | **Dead references at the holder**: an object or Sim is destroyed and a field or list still holds it. | 1,210 keys; Fish bowl in 179 player logs; WelcomeWagon doors in ErrorTrap files | A holder table driven by the `etderef` census: (holder type, field) with the EA call that should clear it, fixed at the holder's destroy / replace path; `deadrefsweep` stays the safety net | Fewer ErrorTrap corrections and resets, less census growth | 4-6 h; first split harmless stale fields from real ones with `ilspycmd` | `etderef` lines per holder 0 with the switch on; leak_census flat over stress cycles |
| F3 | **Waits and activities EA never ends**. | 254 open stuck keys; `held > 120 sim-min` for Watch, Jam, Go to Lot, Visit; 73 `sleep-wait-no-exit` static hits; about 10 PRs of this shape | A sibling rule (§4.5) + the rider's interaction-age check to find them; one bounded-wait helper that ends through EA's own exit path, with the shared 2.5 s grace | Fewer frozen NPCs and Overwatch resets | 3 h rule and helper, then about 30 min per confirmed instance | Forced repro per instance: stuck off, ends on; `owreset` count per run |
| F4 | **Whole-world scans and placement searches on the sim thread**. | 355 s of 936 s sim-CPU hitch time in six callers | Caller census for `World_FindGoodLocation`, `Query_GetObjects`, `GetType` / `GetTypes`; fix the top callers with exact memos and lot-scoped lists (docs/872 AP items, `spatialcache`) | Up to a quarter of sim-CPU hitch seconds in route-storm runs | 2 h census (one 10-min run), then 1-2 h per caller | Hitch count and seconds by caller off / on, same storm seed |
| F5 | **Two Sims, one thing** (sync waits, blocked by Sim, seats, platters). | 533 social-sync keys; "blocked by Sim" 2,083 events | Already the docs/770 helpers: `nextplan` claims, `facilityplan`, `pairsnap`, `socialreach`. Work left: route the remaining callers through them and drop one-off switches that duplicate them | Fewer stand-and-wait Sims; fewer switches to maintain | 4 h audit + merges | Family repros pass with the merged set; switch count down |
| F6 | **Engine lock waits**. | package lock 16.3 s and routing-snapshot lock 46.7 s waited; 4% of hitch time | RO clones and snapshot reads (the lock 918 branches); the package lock (`0x004A94EC`) is a new lead: find what main loads while the sim thread waits | Small, but it is household-visible | 2 h RE with rea for the package lock | Lock-wait ms per run off / on |
| F7 | **Script errors and resets**. | 218 keys; `owreset` in 631 runs | §4.3 buckets; fixes are null guards and state repairs at the EA frame | Fewer resets in play | per bucket about 30 min | Bucket's repro: fires off, silent on |

Families with little open evidence (pets 56 open keys, emergencies 19, water 8, vehicles 9, vertical 1): no new hunt. They
get regression repros in the pack (§4.6) and are reopened only by a player report or a rider violation.

## 6. First five builds, as agent briefs

Each brief is self-contained. Common lines for all of them: work in an own worktree from `upstream/main`; confirmed bugs
only, no EA tuning; everything default off; household behaviour behind hh switches; no save/load work; RE only with rea /
ilspycmd / Roslyn / semgrep and read by hand only what they point at; never copy or re-create zoezoe's mods; game runs only
under `flock` on the shared game lock with run numbers from the range the orchestrator assigns; docs in 900-999; report in
15 lines or fewer; be frugal with tokens.

### B1. Lead queue v2 (no game run, about 2 h)

Goal: make `tools/harness/lead-queue.ts` the place every agent starts.
1. Seed `tools/harness/lead-state.json`: for each switch in `docs/registry.md` rows marked "proven in game" and each merged
   or closed PR title of ours, set the keys whose interaction or holder the fix names to `proven` / `built` with the PR as
   `ref`. Do it with a script that proposes rows; keep only exact name matches.
2. Add per-mode rate (events per run) and the `fixed-by` hint of docs/901 §4.2; print regression candidates first.
3. Read `~/dev/ts3-runs/scan-queue.txt` and the hitch `sNNN-report.md` caller tables as extra sources (kinds `static`,
   `hitch`); mark a static hit `hot` when its class or method occurs in any log key, census or hitch caller.
4. Shrink `other` below 5% of keys by adding family rules; add the outcome log (`docs/data/lead-outcomes.jsonl`) and the
   `difficult` state.
Proof: `--self-check`; before / after family table in the report; the three known pairs of §4.2 come out as `fixed-by`.

### B2. Run-end invariant rider (one 10-min run, about 3 h)

Goal: every run reports stuck, orphaned and dead-held state before it closes (docs/901 §4.4).
1. ts3agent step `invariants` (read-only, one pass): the seven checks of §4.4, reusing `sim_health`, `leak_census` and the
   `etderef` walk; plus `state_digest`.
2. Call it from the shared run script's close path and from `queue.ts` job end; write `invariants.jsonl` into the run dir.
3. `lead-queue.ts` reads it as kind `invariant`; `stuck-scan.ts` draft repros are attached to stuck rows.
Proof: seeded violations (existing test-only steps `box_in`, `hold_sims`, a stale line id) are each reported once; a
10-min idle run reports only by-design rows; the step costs under 1 s.

### B3. F1 reach answer, step 1: who asks and who fails (one storm run, about 3 h)

Goal: one table that says which EA callers plan routes to targets a Sim cannot reach, so the shared key is designed once.
1. `lead-queue.ts --family door-privacy`, `--family facility`, `--family lot-entry`: take the top 30 keys.
2. For each interaction class, `ilspycmd` the `Test` and the route call; classify: no reach test / test ignores locks /
   test ignores species / retries with no memo. Use the Roslyn walker for callers of the route calls.
3. Read `reachcache`, `NoPathMemo`, `npmhousehold`, `autonomyfailcooldown`, `petlock`: write the one key (Sim rights,
   species, target room, door generation) that all can share, and which switches would fold into it.
4. Build only a read-only census switch that counts, per caller, route fails the shared key would have predicted.
Proof: one 10-min storm: predicted / actual fails per caller. Design goes ahead only if prediction is above 80% with 0
wrong predictions for household Sims. Output: docs/9xx with the table and the build plan for step 2.

### B4. F4 caller census for the four hot calls (one storm run, about 2 h)

Goal: name the callers behind `World_FindGoodLocation`, `Query_GetObjects`, `Object.GetType` and `Assembly.GetTypes`
hitches (355 s in the reports).
1. Check first whether the `GetType` / `GetTypes` time is ours: the stack `AutTuningHook.AddTuning` is in the reports. If
   it is ours, fix that and stop.
2. Otherwise a ts3native census (default off): per call, managed caller (two frames) and ms, top 30 by total and by max.
3. Join with docs/872's AP table; list the callers not covered there.
Proof: the census totals match the hitch report rows within 20% on the same run; a ranked caller table in the doc. No fix
in this brief.

### B5. Sibling rules for the five fix shapes (no game run, about 4 h)

Goal: search for more instances of what we already fixed (docs/901 §4.5).
1. For each shape in §1.1 pick three proven switches; `ilspycmd` the EA methods they patch; write one semgrep or ast-grep
   rule per shape in `tools/static/` that matches all three.
2. Run over the decompiled gameplay assemblies; drop hits our switches already patch (`tools/hook-sites.ts`).
3. Rank with B1's `hot` mark; hand-check the top 20 with `ilspycmd`.
Proof: recall on our own fixes (rule matches its three seed methods); precision on the 20 checked hits; hits added to the
queue with `sibling-of`. Confirmed hits become leads for F1-F3; nothing is built here.

Next after these: §4.6 slot spool (when two or more agents wait on the lock daily), §4.3 script-error buckets, F2 holder
table.

## 8. Results of B1 and the B4 static part (2026-12-03, no game run)

### 8.1 Lead queue v2 [built, self-check; measured over the same run folder]

`tools/harness/lead-queue.ts` now:
- **Seeds states** (`--seed [--prs prs.json] [--write]`): a lead whose main name (interaction of a route / sync / hold key,
  holder field of a dead reference) is an exact name in a `docs/registry.md` row or one of our 377 upstream PR titles gets
  `proven` (registry row says "proven in game") or `built`, with the switch and PR as `ref`. Route leads also need the target
  type named, or for a Sim / Lot / Terrain target a fix about routing. Hub interactions (more than 12 keys, e.g.
  `SocialInteractionA/B`, `GoHome`) are never seeded: a fix that names them closes none of their keys. First pass: 46 rows
  (7 proven, 39 built), in `lead-state.json`. A looser first try proposed 432, 240 of them on the social hubs.
- **Rates and switch hints**: events per run per mode; `fixed-by?` and `suspect` per §4.2, from each run's `earlyfix.txt`,
  switches on in exactly the same runs merged into one column, diagnostic switches (`…log`, `…time`, `…probe`, `…census`) left
  out. 861 leads get a `fixed-by?` hint and 438 a suspect. The hints are confounded by run type: long fixes-on soaks carry
  the same switches (`npmfuzzy`, `doorshare`, `nearestlotlazy` recur), so a hint is a reason for one repro run, not a verdict.
  Three known pairs come out as `fixed-by?`, each with the lead named in the switch's registry row: `tpdoorrights` and the unseen
  walk-time hold on `GoToLot` (285 / 0 / 3 runs), `agingalarmcancel` (proven) and alarm growth on `HotTub4Seated` /
  `VisualStateChange.ChangeVisualState`, `autonomyinuseblock` (proven) and `Homework` inventory growth.
- **Hitch leads** (kind `hitch`, family `hitch`): the per-hitch rows of the 528 `sNNN-report.md` files, one row per log and
  time, load-screen frames dropped (§1.2 correction): 1,730 play hitches, 190 open caller keys.
- **Static join**: `scan-queue.txt` hits whose class or method is an exact name in a lead (interaction split at `_`, hitch
  frames as Class / Method) are attached to it as evidence and count as `hot`: 294 of 4,056.
- **Families**: `object-use`, `npc-roam`, `rising` and `hitch` added; food, laundry and urinal words to `facility`.
  `other` went from 796 of 6,297 keys (12.6%) to 42 of 6,721 (0.6%).
- **Outcome log** (`--outcome '{"lead": "...", "verdict": "...", "tokens": N, "game_min": N}'`, `docs/data/lead-outcomes.jsonl`):
  a verdict sets the lead's state; the second `no-repro` sets the new state `difficult`.
- **Lists**: "Regression candidates" first (`on-only`, or a suspect with the fixes-on rate >= 3x the default rate), then the
  top N open leads (`--leads 30`) with their evidence.

Family table after v2 (before: §1.3):

| # | Family | Keys | Open | Mentioned | Closed | Open score |
|---|---|---|---|---|---|---|
| 1 | dead-ref | 1,210 | 928 | 282 | 0 | 19,153 |
| 2 | facility | 1,369 | 574 | 791 | 4 | 5,882 |
| 3 | script-exception | 218 | 81 | 137 | 0 | 4,021 |
| 4 | door-privacy | 580 | 233 | 343 | 4 | 3,903 |
| 5 | engine-lock | 781 | 162 | 619 | 0 | 3,154 |
| 6 | object-use | 517 | 208 | 298 | 11 | 2,829 |
| 7 | social-sync | 533 | 150 | 370 | 13 | 2,517 |
| 8 | rising | 110 | 37 | 73 | 0 | 2,186 |
| 9 | stuck | 165 | 148 | 15 | 2 | 1,853 |
| 10 | npc-roam | 120 | 37 | 83 | 0 | 1,651 |
| 11 | lot-entry | 308 | 48 | 253 | 7 | 772 |
| 12 | hitch | 422 | 190 | 232 | 0 | 679 |
| 13 | pets | 191 | 77 | 114 | 0 | 252 |
| 14 | other | 42 | 23 | 19 | 0 | 64 |

Top 10 of the 30 open leads (all 30 with evidence: `docs/data/lead-queue-1203.md`):

| # | Lead | Family | Runs on / default / player | Note |
|---|---|---|---|---|
| 1 | `owreset: Perform` | script-exception | 500 / 127 / 4 | the Overwatch reset; per run 0.91 on vs 1.14 default |
| 2 | `owreset: InstantiateAtHome` | script-exception | 472 / 106 / 4 | same reset, other step |
| 3 | held > 120 sim-min: Sleep Until Fully Rested | facility | 486 / 9 / 0 | sim_health snapshots exist mostly in fixes-on soaks: check before calling it a regression |
| 4 | `DestinationPortalLocked: ServingContainer_CleanUp target Plate` | door-privacy | 159 / 29 / 38 | 2 static hits (reservation left on exit) |
| 5 | package lock `0x004A94EC` | engine-lock | 213 / 21 / 26 | F6 lead |
| 6 | held > 120 sim-min: Visit | stuck | 316 / 7 / 0 | as #3 |
| 7 | routing-snapshot lock `0x0072BD3A` | engine-lock | 154 / 52 / 17 | lock 918 branches |
| 8 | blocked by Sim (`SocialInteractionB`) | social-sync | 110 / 27 / 17 | F5 |
| 9 | `leak.broadcasters.total` growth | dead-ref | 68 / 73 / 0 | 5.3 per run on vs 21.2 default |
| 10 | held > 120 sim-min: Work out until fatigued | lot-entry | 187 / 5 / 0 | as #3 |

Limits: the seed rule trades recall for precision (46 rows; most proven fixes name a hub interaction or no EA name at all);
the switch hints are correlations; hitch reports exist almost only for fixes-on runs, so hitch leads carry no mode contrast.

### 8.2 B4 static part: is the `GetType` / `GetTypes` time ours? [measured: the 528 reports and the run logs they cite]

Method: each `script System.Object.GetType` / `System.Reflection.Assembly.GetTypes` hitch row of the reports (69 after
de-duplication by log and time, 212.4 s) was found in its `ts3native-full.log`; the sim thread's stall-watch script stacks in
its window name the managed callers; its position against `Handlers.LoadWorld` and the next `routesnap world event 7` line
gives the phase.

| Phase | `Assembly.GetTypes` | `Object.GetType` |
|---|---|---|
| Game start (before the first `Handlers.LoadWorld`) | 32 hitches, 82.5 s | 0 |
| World load | 0 | 17 hitches, 113.9 s (3 of them, 21.7 s, with our `AutTuningHook` frame on the stack) |
| Play | 0 | 9 hitches, 6.8 s (2, 1.3 s, with one of our frames) |
| Not found in its log | 0 | 9.0 s |

Callers, over every stall-watch script stack in 1,168 run logs:
- `Assembly.GetTypes`: 5,471 samples; 5,262 bare (no frame above it), 208 EA (`PersistStatic.GameplayInitialize` 167,
  `Autonomy.FindAllScoringFunctions` 15, `TuningControl.TuneAssemblies` 13, `StoryProgressionService.RegisterFactories` 9,
  `DonatableComponent.CreatePrototypes` 4), 1 ours (`Fixes.GuardSweep`, the autshadow world-load mod sweep).
- `Object.GetType`: 3,863 samples; 3,730 bare, 73 `InteractionObjectPair.TuningOrig < AutTuningHook.AddTuning`, 56 NRaas
  `InteractionInjectorList.Perform`, 2 ours (`UfLoopNote`).
- Bare `GetType` samples are 3.83% of all script-stack samples in the 665 logs that show autshadow frames and 4.07% in the 237
  that do not: the hook does not add `GetType` work.

Reading [verified with `ilspycmd` on `InteractionObjectPair.AddTuning`]: EA's body calls `InteractionDefinition.GetType()`
and `mTarget.GetType()` and looks both up in its static caches. Our `AutTuningHook` (autshadow tier-2 H9, test switch
`autt2tuning`, never on by default) swaps the method header: on the sim thread it reads one bool and calls the original body
(`TuningOrig`); only on the autonomy worker with the switch on does it run its own cache read. So the frames that name it are
EA's own `GetType` calls under our header, and the 9-12 s frames are world loads whose stall watch saw only the first ~0.7 s
(8 samples). Our share of the time is the pass-through frame per `AddTuning` call while autshadow is on [inferred: well under
1 s per load], plus the documented autshadow mod sweep at load (one 1.0 s frame, docs/128 §5.1). No fix is built: there is
nothing of ours to cache, and the load cost is EA's.

What one short run would prove (not run): a 10-min idle run with the patched `route-stutter-report.ts` shows the `GetType` /
`GetTypes` rows only under `load screen (…)`; for the hook's own cost, the same run with autshadow off vs on and the world-load
time from `Handlers.LoadWorld` to `routesnap world event 7` (expect equal within run-to-run noise).

## 7. What this does not claim

- The family scores rank symptoms. No row in §1.3 is a confirmed bug until its EA code is read and a repro shows it.
- The gain column in §5 is an estimate from counts in existing runs, not a measurement of a fix.
- The slot numbers come from run dirs that log time stamps; scripted runs outside `phase-*` are not counted.
- Web sources marked "snippet" were not read in full.
