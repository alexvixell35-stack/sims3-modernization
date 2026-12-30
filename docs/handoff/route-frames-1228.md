# Handoff: route-frames-1228 (branch bugfix/route-frames-1228, base 64374c362)

Analysis and design only: no product code, no build, no game run. Line numbers are those of 64374c362.

## 1. Proof: REAL

The plan hooks of `RouteBackoffHook` sleep in `Simulator.Sleep(0)` while a ts3native job runs. Every frame below that sleep is on the Sim's saved stack, and several hold a struct of ours.

| Method | Own type in the frame | Where |
|---|---|---|
| `PlanHook`, `ReplanHook`, `PlanFromPointHook`, `ReplanFromPointHook` | local `RouteSrcCall src` | RouteBackoff.cs:35, 484, 518, 571 (approx. for the last two) |
| `UfPlan` | locals `UfLast last`, `UfSplit outerSplit`, `UfSplit mine`, `UrLearn ln` | UnseenFallback.cs:1196 |
| `UfPlanBody` | argument `ref UfLast` (only when it sleeps itself, under UfPre / UfArrive / UfLeave or a second plan) | UnseenFallback.cs:1257 |
| `PlanBackoffBody` | locals `BackoffKey key`, `BackoffEntry e` | RouteBackoff.cs:146 |
| `PlanFailRepeat` (only with `failrepeat`) | locals `BackoffKey key`, `FailEntry e` | RouteBackoff.cs:110 |
| `AsyncWait` | local `UfSplit su` | RouteBackoff.cs:302 |
| `StepAside(string)` | local `StepAsideLoop l` | RouteBackoff.cs:666 |

- The table is read from the source [verified]. The compiler's hidden temporaries were not listed from the IL; the builder must do that.
- `PlanBackoff`, `ReplanAsync`, `PlanFromPointAsync(Body)`, `ReplanFromPointAsync` hold only game types, primitives and `List<Door>` [verified, source].
- What the save stores: per method its declaring type, name, parameter types and IL checksum; per frame the offsets, `this`, arguments, locals and evaluation stack (docs/1016 section 2). A struct local is written with its type name and fields, also when it holds only zeros [inferred: BackoffKey is in saves although most plans record nothing]. The type name lands in the class table of the script state (OBJS).

**Real saves** [measured, offline]: a read-only scan of the OBJS class table of the saves in `game-copy/harness-saves` and `Documents\...\Saves` (334 script-state resources parsed, 0 errors; some saves are copies or series of one run, so this is not a rate per save made).

| Name in the class table | Resources |
|---|---|
| `RouteBackoffHook` (method reference) | 66 |
| `RouteSrcCall` | 59 |
| `UfLast`, `UfSplit`, `UrLearn` | 56 each |
| `UfLast` by reference | 44 |
| `BackoffKey`, `BackoffEntry` | 16 each |
| `RouteProfile` | 4 |
| `StepAsideLoop` | 1 (TripReturn-1228-A-home) |
| `FailEntry`, `UfFill`, `SaveRun` | 0 |

Examples: AgeUpAbort-BP-v037c, AgeUpAlarm-BP-v037c, AgeUpAbort-BP-1224, CloudedSL-sv, Matrix-SunsetValley-travel-home-1. The `v037c` names point to a v0.3.7 candidate [inferred from the file name; the build that wrote them was not checked].

**How it was first seen, flake?** By the static inventory of 2026-12-28 (`_strict1228/inventory.md`, "Known, not analysed"), not by a failing test, so there is no flake to explain. No earlier mention of these type names in a save was found in docs, PLAN.md or tools. The scan above is the first evidence from saves, and it is a file content, not a timing result.

**On by default in v0.3.7?** Yes. The v0.3.7 source has the same locals in the same methods [verified]. `backoff`, `jobyield`, `unseenfbplan` are on, `asyncroute` / `asyncreplan` are always on in ts3fixes (ts3native decides), `failrepeat` is off [verified]. `RouteSrcCall`, `UfLast`, `UfSplit`, `UrLearn` are locals whatever their switches say.

Scan script (not in git): `C:\ts3wt\_scratch-route1228\scan.ts <saves dir>...`, on top of `tools/save-objs.ts` and `srm3-scan.ts`.

## 2. Effect

| Load with | Result |
|---|---|
| the same mod version | the frame resolves and the plan goes on [verified for hook frames in general, docs/1016 section 2]. The native job is gone, so the poll ends by the ready answer or the cap [inferred] |
| no mod | the frame's method is missing: that task is dropped, the Sim is reset once, its running and queued interactions are lost, the save loads [verified 2026-11-06 for our frames in general; not run for these types] |
| a newer version, body changed, no kept copy | the same single reset [verified for hook frames in general] |
| a newer version, same checksum but other locals | the frame could resume with wrong locals: the checksum covers opcodes only. `tools/selftest/oldframes` guards this |
| a newer version without the struct type | not known. Avoid it: keep the types declared |

These are structs, so they do not make the task unsavable (docs/handoff/sleepers-triage-1225.md, SAVE RULES). The harm is our names in the save plus the one reset, which the method reference causes anyway. No crash and no lasting loss was found; after the reset the next save no longer has the frame [inferred].

## 3. Design

Rule, as in 64374c362: struct work goes into helpers that return before anything sleeps; the sleeping frame keeps primitives and game types. The frame's own values stay in the frame, not in a static table: a static table is empty after a load, a primitive local comes back with the save. No heap allocation, no new switch, every feature stays on.

### Group A: the planning path

1. **RouteSrcCall** (RouteSources.cs:74). `RouteSrcBegin(this, kind, p, out int bucket, out uint t0, out Vector3 goal)` and `RouteSrcEnd(this, bucket, kind, t0, goal, ok)`. Callers: the four hooks. The frozen `PlanHook_v034` keeps the old overloads (one-line forwarders).
2. **UfLast** (UnseenFallback.cs:55). Six locals in `UfPlan` (`int why; bool marked, cut, viewerOnly; Sim lsim; string src`), passed to `UfPlanBody` as six `ref` arguments. A by-ref own struct is saved today (44 hits), so a by-ref primitive should be too [inferred: check in the game test]. `UfSlowPlanLog`, `UfSplitLog`, `PlanWaitNote`, `SpotWaitNote` run after the last sleep: build a `UfLast` inside one helper there.
3. **UfSplit, UrLearn in UfPlan.** Everything after the `finally` that uses `mine`, `ln` or `last` moves into one non-sleeping helper `UfPlanEnd(...)`. `outerSplit` (a plan inside another plan's callback, rare) goes into a static `Dictionary<ulong, UfSplit>` keyed by task and plan depth, written only when there is an outer entry; missing after a load = no outer entry (log data only). First check that nothing in the moved block sleeps.
4. **PlanBackoffBody / PlanFailRepeat.** Helpers `BackoffAsk` (looks up, answers with the failure type) and `BackoffNote` (rebuilds the key from the kept `Vector3 dest` and object id, writes the entry). The entry fields are all overwritten when written, so the old value need not be kept. Same pair for `failrepeat`; keep `at` and `t0`. Take `dest` before the plan, as now.
5. **AsyncWait.** `UfSplitWait(splitTask, t0, polls, maxPoll)` after the loop.
6. **StepAside(string).** Flatten `StepAsideLoop` to int/bool locals with static, non-sleeping step functions in StepAsideCore.cs. Keep the three closing messages (over, cap, drop on an exception) exactly; `StepAsideNote` takes ticks and end.

### Group B: our callers above a plan that sleeps

`PlanFromPoint` also sleeps (spotasync, routableasync), so frames above it are saved too. In the inventory these are "unclear", and `RouteProfile` was found in 4 resources: `SafeSpot` (SpotCtx), `ProfileOf`, `SpvHoldFor`, `SpotVerdict`, `UfVerdict`, `SemRoutable` and `RoutableCheck` (RouteProfile, VerdictKey), `FarthestHook` (RouteProfile, closure), `UbGate`, `BplSpot` (FloatBits). Not analysed here. Without group B the save can still name `RouteProfile` or `VerdictKey` in some plans. The builder judges each one (value live at a sleep, yes or no) and fixes the yes cases in the same way, or lists them for Rodney.

### Old v0.3.7 saves

Recommended: no `_v037` copies. A Sim that was planning at the save restarts once (accepted by Rodney), and the old names leave at the next save. Each changed method needs its line in `tools/selftest/hookbodies/allow.txt` and, where asked, `oldframes`. Copies would avoid that restart, but add about ten frozen bodies with the old locals. Either way:
- Keep the struct types declared.
- The new body's checksum must differ from the v0.3.7 body's. If one is equal with other locals, change the body, never allow it.
- Existing `_v034` / `_v035` / `_v036` copies stay frozen.

### Household and selected Sims

The change moves code only. Keep the order of scope checks (`SafeUfWhy`, `SafeUfWhyCut`, goal and birth rules), the counters and every early exit. Review the diff for this line by line.

### Reach and offline checks

- Files: RouteBackoff.cs, RouteSources.cs, UnseenFallback.cs, StepAsideCore.cs; group B: Fixes.cs, SpotEdgeMemo.cs, FewerPlans.cs, CandidateLoops.cs, UnseenBoat.cs, BoatPlace.cs. Other callers of `UfPlan`: BoatTrip.cs:436.
- Switches to run through: asyncroute, asyncreplan, asyncreplanforeign, jobyield, jobyieldready, readyowndone, backoff, failrepeat, unseenfbplan, ufplansplit, spotwaitattr, routesrc, boattrip.
- Selftests, singly: stepaside (update to the flat form), unseenfb, waitinglocals, hookbodies, oldframes, ssremap, savestacka, saveaudit, replanlog; compile on 1.67 and 1.69, refs 0 unresolved.
- `waitinglocals` accepts plain structs, so it does **not** catch this fault. Add a strict list: the methods of group A may have no `Ts3Fixes` type among locals, arguments or compiler temporaries. It must fail on the base build.
- Cost: compare the IL of the hot path (hooks, UfPlan, PlanBackoffBody, AsyncWait) before and after: no new `newobj` / `box` / `newarr`, and instruction and call counts per plan listed. The only additions should be a few calls per plan and none per poll, except the StepAside step call that exists today.

### Game test

One queue, two arms, same start save, `srm3-savefail-fix` style (30 saves under new names in one load, busy world): arm C = v0.3.7, arm F = the fix. Then the offline scan of every save.

- Control C must contain `RouteSrcCall` in at least one save, else the test is HOLLOW.
- F must contain `RouteBackoffHook` in at least one save (proof that a Sim was asleep in a plan at a save), else HOLLOW, and none of the group A names in any save. Group B names: 0, or only those listed as open.
- F must start from a save without our names (made without the mod), or old frames blur the result.
- Load one hit of F (same mod), one hit of C with F, one hit of F without the mod. Each loads; count reset Sims; save again and scan: no old names.
- Smoke first: 5 saves of arm C, stop if none hits; then raise the number of planning Sims or trigger the save from the agent while a plan waits.

### What stays in the save after the fix

The method references of our hooks on a sleeping stack: class `RouteBackoffHook` with the method names, checksum and parameter types, plus game types, primitives and strings in the frame. So the save still names our mod while a Sim is planning, and a load without the mod still resets that Sim once. This lane does not change that.

## Open
- IL list of locals and compiler temporaries of the group A methods (one attempt gave empty lists, a mistake in the call, not evidence).
- Group B verdicts.
- Which build wrote the `v037c` saves.
- No docs/51 entry was added.

## Group A implementation (builder, 2026-12-28)

Changed: RouteSources.cs (scalar RouteSrcBegin/End overloads), RouteBackoff.cs (four hooks, BackoffAsk/BackoffNote, FailRepeatAsk/FailRepeatNote, UfSplitWaited, flat StepAside), StepAsideCore.cs (static Capped/FinalOp), UnseenFallback.cs (UfPlan + UfPlanEnd, UfSplitPush/Pop, UfPlanBody publishes through statics via UfOut, no by-ref primitives).
State: waitinglocals PASS (build/rf/waitinglocals-after.log; before: waitinglocals-before.log). 1.67 and EA-ref builds exit 0, refs 0 unresolved (build/rf/build167.log, build169.log). oldframes FAIL on CbTask.Simulate v0.3.5 and v0.3.6 (not a file of this change; base not rerun). hookbodies FAIL: RouteBackoffHook.StepAsideNote and UfPlan bodies differ from v0.3.5 and the released bodies are not kept (build/rf/hookbodies.log). saveaudit PASS. Not started: householdexempt, stepaside, unseenfb, IL cost numbers, allow.txt lines.

## Group B implementation (builder, 2026-12-28)

Rows 2, 3 (SemRoutable, RoutableCheck): merged 98b2edfac; the auto-merge mixed the routable-check flag, fixed in the same form as 93f02764d on merge/clouding-release-1228 (FewerPlans, UnseenFallback, EpBatch4Logic kept RouteHook body).
Rows 1, 4, 5: SafeSpot uses SpotCtxPush/Pop, BplSpot uses BplBits, FarthestHook only tests the switch and calls FarthestSorted. Known limit: FarthestSorted (farthestsorted, OFF) still holds our types across its plans.
waitinglocals strict list covers the five and fails on the 73326d37b sources (build/rf/waitinglocals-before-b.log). A RoutableCacheHook parameter is excepted (the value is the game's Sim).
hookbodies: restart-once allow lines for groups A and B (Rodney 2026-12-28).
oldframes CbTask.Simulate: not rerun or changed here; merge/clouding-release-1228 (7d65f3255) carries the CbTask old-frame lines. No line added.
Open: merge into the release branch (expect overlap in allow.txt, FewerPlans, UnseenFallback, EpBatch4Logic, waitinglocals lists, PLAN.md); no game run.
