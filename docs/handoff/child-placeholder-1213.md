# Handoff: ChildPlaceholder on a home that clouds (2026-12-13, first agent, stopped at the context cap)

## Fourth agent (2026-12-13): A, B, C built, Steam compile green, NOT RUN. Section D is open
- **A** (63f751425): `CloudedAlarmCarryCore.StartupMade` (callback, target, kind, not cleared, not taken) and `SameTime` (one-time: due time; repeating: period, for
  whole days also the hour and day in it; within a minute). `AcStartupMade` looks at the owner's timers; `taken` is keyed by the Timer object.
  A one-time alarm that a startup makes with another due time now stays beside the carried one, as EA's save + load would keep both [inferred].
- **B** (39ea91c39): `CslAlarmPark` parks Global in both load orders (`ParkGlobal`: Global now, or the world lot's manager). Back by `ParkedBack`: at its saved time once the
  object has a proxy, at the latest at `CslFinish`. `CslAlMgr` looks the manager up again. Component and helper callbacks of a held object are parked too
  (`CslHeldTarget`); a helper with a Sim or an interaction is left to EA. Not settled, not needed: which load order is real. Proof in a run: `alarms parked N managers M global G`
  with G > 0, `global alarms back lot=`, and `global-far 0` in the `parked` line at the end.
- **C** (2d45b428e): `RunningAnswer`. Correction to section C below: the old line held `, retry)`, not `(retry)`, so `SaveAllCore.After` answered 1 and the lot
  waited 600 s from the first refusal; it was not asked every 30 s. Now 30 s rounds for 120 s, then 600 s.
- General repair of damaged saves (sauna, imaginary doll): not built, PLAN row. Their start methods and handle fields are not in this file and EA code was not to be read.
- Tests: `cloudedalarmcarry` and `csldeferredcatchup` green. Mutants: `CloudedAlarmCarryCore.cs` 37 of 42 killed, 5 equivalent (three unused constant
  values, two `>` as `>=` on equal operands). The shell files (`CloudedAlarmCarry.cs`, `CloudedSaveLoad.cs`, `ChildPlaceholderAlarm.cs`) have source-text asserts only:
  16 of 16 hand-picked mutants of the new lines in the first two killed. A full `mutate-clouding.ts` run over these three hit its 300 s limit: no result.
- Compile in this worktree (no game-copy junction): set `TS3_REF_DIR` to the main checkout's `game-copy/assemblies`.
- Left: all of section D below, the full selftest and the gate.

## Third agent (2026-12-13, stopped at the context cap): analysis only, NO code changed, nothing compiled or run. NOT ready to fold
Read this first; the lists below are older. "Left" items 3 and 4 of the second agent are answered here.

### A. Double arming: EA's startup never arms a second one for these classes, but our rule has a real bug
Read in EA's code [verified]: alarm type and startup. The player effect is [inferred] from what the callback does.

| Object | Yielding alarm | Armed again by EA's startup | Without our carry |
|---|---|---|---|
| WashingMachine | cycle end, shake: AlwaysPersisted | no | the wash never ends |
| BonehildaCoffin | 5-minute check: AlwaysPersisted, repeating | no | Bonehilda does not come out until she is awakened |
| Scarecrow | animation: DeleteOnReset, while watched | no | the scarecrow stops moving |
| Sprinkler | watering: Global, DeleteOnReset, repeating | no (only its two NeverPersisted day alarms) | a running sprinkler waters nothing until switched off and on |
| Spirit | move: AlwaysPersisted, repeating | no | the spirit stays in one place |
| ImaginaryDoll | daily: AlwaysPersisted | only with an invalid handle, so no | no potion opportunity, no reminder |
| BabyDragon | sleep: AlwaysPersisted | no | it never falls asleep or wakes up |
| IceCreamMaker | ready: DeleteOnReset | no | the ice cream is never ready |
| SaunaClassic | proximity: AlwaysPersisted, repeating | only with an invalid handle, so no | no sauna buffs |
| ChildPlaceholder | caregiver check: AlwaysPersisted | no | the child never comes back |
| CrystalBall | opportunity: DeleteOnReset, helper target | startup not read | the gift does not come |
| MagicMirror, TattooChair, Shark | short steps of an interaction or attack, DeleteOnReset | MagicMirror no, the others not read | nothing lasting |
| ElectroDanceSphere | text adventure: Global, AlwaysPersisted | no | not read further (owner not read) |
| WhackASupernatural, GypsyCaravan, Mausoleum | Global, owner is the Sim | - | never captured by us, never lost |
| Jukebox, PortableMp3Player | NeverPersisted | - | a save loses it too |

The handle field comes back with the object, so EA's handle guard holds. Saves damaged by older builds are repaired for ChildPlaceholder only;
the other classes keep a handle without an alarm (the sauna and the doll never recover by themselves). Decide: PLAN row or a general repair.

**Bug [verified by reading]:** `AcArmed` / `AcArmedTarget` compare the callback method only and also see the timers `AcApply` has just put back. So the second
alarm with the same callback on one owner is skipped and counted as `startup`, which hides it from `alarms unequal`. Hit: CrystalBall's repeated
penalties (same method, several delays), and weekly alarms, where one handle holds one timer per weekday.
Fix to build, one rule, no name list:
- Core: `StartupMade(bool sameMethod, bool sameTarget, bool closure, int liveData, int carriedData, bool taken)` = same method, same target (a closure is cloned,
  so for it the method is enough), same kind (`data & 0xD8`: repeating 0x80, yielding 0x40, type 0x18), not cleared (0x20), not `taken`.
- `AcApply`: one `taken` set by reference (`CslRefEq`), keyed by the Timer object, not by the handle. A restored timer goes in; a startup timer that
  matched a carried one goes in too, so it answers for one carried alarm only.
- `CphRearm` also calls `AcArmed(mgr, owner, method)`: keep that form for it. `tools/selftest/cloudedalarmcarry/run.ts` asserts the old call texts: update.

### B. Deferred lots at save-load: Global alarms are skipped
- `CslAlarmPark` skips a manager that is `AlarmManager.Global` [verified]. `AlarmManager.Simulate` removes a due timer whose target has no proxy, repeating
  ones too [verified]. So a Global alarm of a held object (running sprinkler, sprinkler LTR) is lost once due. Not seen in a run.
- Not settled: whether Global is already the loaded world lot's manager when `CslHold` runs. EA sets it in the `ObjectGroupsPostLoad` event; native decides
  the order with `EndLoadObjects`. If it is not yet, today's code parks that manager as an ordinary lot and gives it back at `CslFinish`. Write the fix so both orders work.
- Fix to build: park Global too, with the held target kept in `CslAl` and `Deferred=false`. Give it back in `CslAlarmBack` as soon as its target has a proxy
  (`CslBound(target) == kYes`), always with model=false (the catch-up reads the lot manager only), else at `CslFinish`. Resolve the manager as
  `AlarmManager.Global` at that moment. Save snapshot and re-park use the same list. `tools/selftest/csldeferredcatchup/run.ts` line 30 asserts the skip: turn it around.
- Same gap: a callback on a component or helper of a held object (`AcAnchor`) is not parked; EA then calls it on an object that is not there [inferred].

### C. Long-sleeping callback: no bound today
`AcRunning` answers "(retry)", `SaveAllCore.After` counts from the start of each ask, so the lot is asked every 30 s without end [verified].
Fix to build: remember per lot when `AcRunning` first refused (clear it in `AcWorldReset` and when it finds nothing). After 120 s real time leave "(retry)" out of the
answer: the trigger then waits its normal 600 s (`RecloudTriggerCore.kCooldownS`). The callback is never cut. Add the owner's type name to the line.

### D. Not started
NEVER_LOG lines and cases; `npc_records`, `npc-ledger.ts`, agent package; mutants of the managed files; Steam compile; selftests; fix ledger; docs/51; PLAN;
objtime doc (§4.4 with the table above, lines 23, 80, 94, 125, static review, pre-mortem); builds.json with --no-repin; `kCloudedDesimReturn` default.
Mutants of `tools/harness/queue.ts` are NOT run (a game run is live): run them after it. Full selftest and gate wait for the two merge agents.
No process of this agent is still running.

## State after the second agent (2026-12-13, stopped at the context cap): code built, NOT finished
Done: To do 1 and 2 and the log lines of 3. Steam compile green, `cloudedalarmcarry` selftest green. No game run, no mutants, no full selftest.
- Carry: `CloudedAlarmCarryCore.Capture` / `CaptureAll` take yielding alarms; `Replays` keeps their own due time; the yielding bit goes back with the timer.
- Why they were skipped (80947b4b2, 2026-12-09): "a yielding alarm needs its Sim's task". Wrong: EA runs it in a task of its own
  (`InvokeYieldingAlarm`) and saves it [verified in code]. What holds: the catch-up may not fire one, so it does not.
- Running callback: `AcRunning` refuses the page-out (retry) while a yielding callback of a paged object is pending or running. While the lot is
  out the timer exists only in our memory, and it is put back in `RcFinish`. Risk: a callback that sleeps for long holds its lot in; the log line names it.
- Repair: `ChildPlaceholderAlarm.cs`, at world start, re-cloud page-in and deferred page-in, through EA's `StartAlarm`. Household is included on purpose
  (the header says why). It needs clouding on: with cloudedborn off a damaged save is not repaired.
- Log: `clouded-alarmcarry: alarms unequal` and `childplaceholder: resident child without body and without placeholder`.
  In the old harness logs read, all 17 carry lines with these fields had owner-gone=0 target-skip=0.

Left, in this order:
1. `NEVER_LOG` in `tools/harness/queue.ts`: add both lines with regexCases. Not there yet, so today they fail no job.
2. Mutants of `CloudedAlarmCarryCore.cs` (inline `// mutant:` lines), then `gate-check.ts --record-mutation`.
3. Table of other persisted yielding alarms: extend `tools/clouded-mutation-census.ts` (`AlarmWillYield` sites joined to their `AddAlarm` type). A plain
   search found sites in WashingMachine, BonehildaCoffin, Scarecrow, Sprinkler (Global), Spirit, ImaginaryDoll, MagicMirror, Jukebox, TattooChair, Shark,
   GypsyCaravan, Mausoleum, and store: BabyDragon, CrystalBall, IceCreamMaker, SaunaClassic. Their alarm types, startups (double arm) and
   player effect are NOT read. Repair of already damaged saves exists only for ChildPlaceholder; decide per class from EA's startup.
4. Save-load: `CslAlarmPark` skips `AlarmManager.Global`. A Global alarm of an object on a deferred lot may be dropped by EA at its fire
   (target without proxy) [inferred]. Check it, then fix or add a PLAN row.
5. To do 5 (`npc_records`, `npc-ledger.ts`, own agent package).
6. `kCloudedDesimReturn`: False in `Instantiator.cs:732` and in `tools/setup/build-fixes.ts:366`. Not checked: whether the 1212e packages turn it on
   (`builds.json`), its own tests, open faults. Default unchanged.
7. docs/clouded-mutations-objtime.md: new §4.4 (the code points to it), correct lines 23, 80, 94, 125; static review; pre-mortem; fix ledger; docs/51; PLAN;
   builds.json registration (only a local `build/` package now); queue; full selftest (held back for two merge agents); gate-check.

The trace by the first agent follows; its "no code changed" line is about that commit.

Branch `bugfix/child-placeholder-1213` from `merge/integration-1212e-fold2` @ce6be834d. Only this file is committed: **no code changed,
nothing compiled, no selftest run, no game run.** The trace is done, the fix is designed, not written.

## Cause [verified by reading our code and EA's code, not seen in a run]
- `CaregiverRoutingMonitor.ChildPlaceholder` makes the child again only from its own 5-minute alarm (`CheckForCaregiver`, AlwaysPersisted).
  `StartAlarm` marks that alarm as yielding (`AlarmWillYield`, timer data bit 0x40). Nothing restarts it after a load or a page-in.
- Our alarm carry leaves yielding alarms out: `CloudedAlarmCarryCore.Capture` and `CaptureAll` end with `&& !yieldRequired`
  (`mods/ts3fixes/src/CloudedAlarmCarryCore.cs:16` and `:29`). The page-out's drop clears the lot's timers, `AcApply` has nothing to put back.
- So the placeholder comes back with its description (token `kTokDescription`, `SimDescription.Find`) but without its alarm.
- EA saves yielding alarms (`AlarmManager.Write` tests only `Persisted`). docs/clouded-mutations-objtime.md line 80 (F6, "none without a
  Sim on the lot" [inferred]) and line 94 ("a save + load keeps ... not yielding") are wrong: correct both.

## Table
| Case | What happens now | Child lost? |
|---|---|---|
| Home re-clouds with a placeholder on it, pages in later | no pin, no refusal: an ordinary lot object, paged with its description; its alarm is dropped | **yes, for good**: no body until the household becomes active, moves, or the social worker takes the child |
| Older resident returns to the out home (real, `Instantiate` / go home) | `BeforeEnter` pages the home in first, then as the row above | yes, same cause |
| Older resident returns by de-sim return | `DrOne` pages the home in or waits, then makes the adult there; no alarm | yes, same cause |
| Older resident returns far | no body while the home is out; made at home after the page-in; no alarm | yes, same cause [far part inferred] |
| Toddler had a body when the home went out | `ClearArea` fades it, claim in `sDs`; the return makes it. `kCloudedDesimReturn` is `false` in `Instantiator.cs:732`: without it nothing in play returns it | not at all with the switch on; off: until a save or load [inferred] |
| Save while the home is re-clouded | `DisposeSaveHook` pages it in first: placeholder written, without its alarm | yes, and the save keeps the damage |
| Load with the home deferred (save-load) | `CslAlarmPark` parks by callback target, yielding ones too, `CslAlarmBack` puts them back in `CbFinish`; description in the same object graph | not at all (if the save was sound) |
| New game, home born out | a world file holds no placeholder [inferred] | not by this cause |
| Claim and placeholder for the same child | `UdAway` finds the placeholder: the return waits (`kRetAway`) for EA's alarm | only through the same cause |
| Home goes out within about one sim-minute after EA began the swap | the placeholder may page out before `StartAlarm` ran [inferred, narrow] | yes, if it happens |

- Neglect: `Household.SetSocialWorkerTrigger` tests `IsActive`, so it does not start for an NPC household [verified]. Other service requests come
  from `Urnstone` and `ScientificSample`, not from a child being alone [seen in a search, callers not all read].
- Babies: the same path (`ToddlerOrBelow` = baby or toddler) [verified]. Small pets: not handled this way, their young are `Child` age [inferred].

## To do
1. Carry yielding alarms: drop the `yieldRequired` parameter from `Capture` / `CaptureAll` and the `yield` local in `AcScan`
   (`CloudedAlarmCarry.cs`). Keep the 0x40 bit in `r.Data` (it is already copied). In `AcApply`, `rep` must be false for a yielding alarm:
   `CxRun` never fires one (`CloudedCatchUp.cs:256`), so it keeps its own time and EA fires it once when late. This also returns the
   alarms of other classes (washing machine, scarecrow, Bonehilda's coffin): read their startup for a double arm (`AcArmed` covers the same callback).
   Scope stays `AcScopeOk` (active household and unknown scope capture nothing). Switches are already ON, no new one needed.
2. Re-arm guard, for saves our earlier builds damaged and for the narrow race: for each NPC `ChildPlaceholder` (`IsPlayerDesc` = skip) whose `mAlarm`
   has no live timer in its lot's manager or Global: set `mAlarm` invalid, call `StartAlarm`, log one line. Call it in `RcFinish` after `AcApply`,
   in `CbFinish` after `CslAlarmBack`, and once at world start (`UdTick`, next to `UdReinstate`). Counter slots through `tools/registry.ts`, if any.
3. Detection: at the page-out (next to `AcCapture`) note each NPC baby or toddler living there (`KoLivesAt`) with a placeholder or a claim; at the end of
   `RcFinish` log `resident child without body and without placeholder sim=... home=0x...` when there is no body, placeholder, claim, return entry
   or away reason. Do not scan the whole world: EA also leaves children without a body (daycare, residents a save holds without a Sim).
   Add the text to `NEVER_LOG` (`tools/harness/queue.ts:1605`) with a case and the source-text assert; do not run queue.ts mutants while a game runs.
4. Tests: `tools/selftest/cloudedalarmcarry` (cases "yielding alarm not carried" and "wide: yielding never" turn around), full input table, mutants,
   `gate-check.ts --record-mutation`.
5. `NpcRecordsHandlers.NrRow`: `child_placeholder: true` from a `ChildPlaceholder` with this description (not the base class, far-Sim uses it).
   `npc-ledger.ts` `check`: such a resident passes with a note; no body and no placeholder stays a FAIL. Own agent package name, no repin.
6. Steam compile, touched selftests, fix ledger, docs/51, PLAN row, docs/clouded-mutations-objtime.md. The full selftest was held back for two merge agents.
7. Open: does 1212d have the same filter? Expected yes (the carry is older than both) [inferred], not checked:
   `git show dev/merge/integration-1212d:mods/ts3fixes/src/CloudedAlarmCarryCore.cs`.

No process of this agent is still running.

## State after the third agent (2026-12-13 PHT 09:35): D done, ready to fold except the held-back runs
Done: NEVER_LOG lines with cases (queue.ts --self-check ok); `npc_records` `child_placeholder` + `npc-ledger.ts` note (self-check PASS, mutant line added); agent package `ts3agent.package.child-placeholder-1213` (cad511a4, not repinned); mutants (Core 37/42, shell 1/12, ChildPlaceholderAlarm.cs not compilable offline); fix ledger, docs/51 §993, objtime §4.4, PLAN row, builds.json.
`kCloudedDesimReturn`: stays False. 1212e `-main/-on/-noauto/-homes/-homeskeep` set it True, standard False, the release list has no entry; no game run of desim-return-1212 yet, so PLAN row, no flip.
Ready to fold: YES for the code. Missing at the fold: full selftest-all + gate-check, `queue.ts` mutants (after the live run), one Steam ts3fixes package registration, the game run.
