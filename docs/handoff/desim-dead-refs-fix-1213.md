# Desim dead references: root-cause fix (handoff, 2026-12-13)

Branch `bugfix/desim-dead-refs-1213e` (worktree `.claude/worktrees/desim-dead-refs-fix-1213`), based on dev `merge/integration-1212e`
bfdae93f4 (the grave fix is in). It replaces `bugfix/desim-dead-refs-fix-1213` (713df3db0), which stays on dev untouched: that branch
carried `bugfix/far-household-1212`, this one does not (see "far-household"). Finding: `docs/handoff/desim-dead-refs-1212.md` on
`bugfix/desim-dead-refs-1212`. Nothing here ran in the game.

## Confirmed cause

- [verified, IL of Steam 1.67 and EA 1.69] `Situation.sAllSituations` is not saved. The load constructor adds a root situation to it and
  registers `PostLoad`; `PostLoad` takes the situation off the list again when `mbSituationExited` is set. `Situation.Exit` sets the flag
  and clears no Sim field. `Sim.Dispose` tells only the situations on that list.
- [verified, save parser on a harness save of Sunset Valley] All 3 WelcomeWagonSituation and 4 HouseParty records have
  `mbSituationExited=1`. Only the script object group roster and their own child state name them: exited situations that EA's world file
  ships and every save carries on.
- [verified, IL + the same save] `AlarmManager.OnDispose` walks an index of alarms by owner. 40 of 158 ActiveTimerNode records have a Sim
  in `mOwner` and no alarm owner, so EA's dispose never finds them.
- More verified IL facts and seven inferred lines, each with the log line that would confirm it: docs/51 §850.

## Policy (accepted 2026-12-13)

- Situations EA has already exited, and old saves: cleared.
- Situations that still run: never written. `desimsitkeep` keeps the body instead.
- Household, selected and unknown-scope Sims: only counted. This also holds for an entry whose other side is such a Sim (a dictionary
  key or value, a pair partner, the actor or target of an interaction).

## What is built

| Part | Where |
| --- | --- |
| Rules, the field walk, the detection line text (pure) | `mods/ts3fixes/src/DesimRefsCore.cs` |
| Scrub at the fade, pass after EA's dispose, clean once per load, keep rule, detection, census op | `mods/ts3fixes/src/DesimRefs.cs` |
| Call sites | `UnloadDesim.cs` (UdFade, UdOdd, UdTick, UdReset), `FarTake.cs`, `FarSimT4.cs`, `CloudedBorn.cs` (op `desimrefs`) |
| Switches | `kDesimRefs` (`desimrefs`), `kDesimSitKeep` (`desimsitkeep`), both on by default since 2026-12-13 |
| Counters | 9345-9354 (registry `fixes-9345`, reserved): sims, fade, timer-ends, gone, load, household-left, kept-bodies, no-roster, errors, dead (gauge) |
| Selftest | `tools/selftest/desimrefs/`: rule, walk and line cases, 24 source pins, 26 mutants (marker lines in the core file) |
| Repros | `tools/harness/repros.json`, 4 entries `clouded-desim-refs-*` |

With `desimrefs` on:
1. At the fade (every path of ours that removes an NPC body): the Sim leaves every stored situation (off EA's list, or exited) and its
   ownerless wish timers are ended with EA's `RemoveAlarm`. Running situations are only read and remembered.
2. After EA's dispose of that body: the stored situations are walked again, and the remembered ones that have exited since (EA exits a
   party whose host goes and leaves `Host` set). One that still runs is not written.
3. Once per load, on the first live frame with an active household: destroyed NPC objects leave the stored situations and ownerless
   timers. This cleans old saves. Nothing is written into the save.
4. `desimsitkeep` (own switch): an NPC that a running situation other than a conversation group names keeps its body.

## 1. Detection line

After EA's dispose of a body our code removed, every holder field (situation field or wish timer) that still names it writes one line.
It is written with `desimrefs` on or off, read only, and only after one of our own body removals:

`desimrefs: DEADREF fix=<0|1> scope=<npc|household> state=<running|stored|timer> type=<class that declares the field> field=<field> n=<entries> sim=<name>`

- `fix` = `desimrefs` was on. `state=running`: the situation is on EA's list and not exited. `scope=household`: the Sim's description
  belonged to the household, the selected Sim or an unknown scope by then; nothing was cleared.
- At most 60 lines per world load. Text: `DesimRefsCore.DeadRefLine`, pinned by 3 selftest cases and 3 mutants.
- The same holders show in the census (`reflect_call Ts3Fixes.Fixes.CloudedBornCheck ["desimrefs"]`), which also sees old saves.

**Rule text for `queue.ts` (not edited here; for the owner of `NEVER_LOG`):**

```
  'desimrefs: DEADREF ': 0,   // a body our code removed is still named by a situation field or a wish timer (DesimRefsCore.DeadRefLine)
```

- Add it to `NEVER_LOG`, so every job without its own `logForbid` checks it. regexCases: must match
  `ts3fixes: desimrefs: DEADREF fix=1 scope=npc state=stored type=HostedSituation field=Host n=1 sim=A B`; must not match
  `ts3fixes: desimrefs: scrub sim=A B at=gone refs=1 timers=0 household-left=0` and `ts3fixes: desimrefs: census dead=0 household-left=0`.
- What it means per package: both switches on = no line expected at all. `desimrefs` off = the line shows the fault itself (`fix=0`),
  so a job that removes NPC bodies with the fix off fails; that is intended. `desimrefs` on and `desimsitkeep` off = `state=running`
  lines are possible (I-850-4).
- A control job that must show the fault uses `neverLogControl: { "desimrefs: DEADREF ": "<why>" }` plus the key in `logRequire`.
- Old packages (before 6d9fd38f2) never write the line: for them the rule is silent, not a pass.

## 2. How many NPC homes `desimsitkeep` would keep loaded

Estimate [inferred]: at most 8 at a time in a typical moment (largest seen bound 18), likely 0 to 3.

How it was counted, from the `ts3native.log` copies under `probe-out` of the main checkout and all 27 worktrees:
- `picnicexit: ... N situations in all` prints the size of `Situation.sAllSituations`: 50 samples in 10 runs (Sunset Valley 12, Isla
  Paradiso 34, two other worlds 4). Median 8, 90th percentile 12, largest 18, smallest 1. One kept body holds at most one lot, and a
  kept body needs a running situation, so this is the upper bound.
- `cloudedsaveload: mark ... a role, situation or service refers to the lot N`: 23 samples, median 1, largest 3. These lots stay loaded
  today already, so a party's or a service's own lot is no new cost.
- 60 runs removed 559 NPC bodies from 223 lots. No run logged whether a removed Sim was in a running situation.

What the logs cannot tell:
- Which situation types were running (a bathroom or visit situation counts the same as a party), and whether they named NPCs or the
  household.
- Whether a named NPC stood on, or was heading to, a home the clouding wanted to unload. Only then does a kept body keep a lot.
- How long a kept body lasts. Bathroom and visit situations end within sim minutes.
- Anything about `desimsitkeep` itself: it never ran.

The first run with the switch on answers it: each kept body logs `desimrefs: kept sim=<name> situation=<type> lot=0x<id> home=<0|1>`
once per load, and counter 9351 counts them. Count the distinct `lot=` values with `home=1`.

## 3. Remaining holders, one by one

| Holder | Decision | Reason |
| --- | --- | --- |
| Wishes outside alarms (wish nodes not behind an alarm) | Nothing to build | [verified, EA 1.69 IL, docs/51 §850] A wish node is held by the Sim's own wish manager, by other nodes of that manager, by alarm callbacks and by short-lived objects. The manager's only holder is `Sim.mDreamsAndPromisesManager`, which `Sim.Dispose` clears. So no saved object outside alarms holds a removed NPC's wish node. |
| Wish timer alarm with an owner | Nothing to build | [verified] EA's `AlarmManager.OnDispose` ends it. A leftover would show as a `state=timer` line. |
| Relationships | Nothing to build | [verified, EA 1.69 IL] `Relationship` holds descriptions, never a Sim object, and a de-sim keeps the description. `SocialComponent.Dispose` removes the Sim from other Sims' social maps. `mLastTalkingTo` that does not point back is covered by `deadrefsweep` phase 5 (on by default). |
| Household lists and the other docs/205 §2.1 holders | Nothing to build | `deadrefsweep` (on by default since 2026-11-18) covers them for destroyed Sim objects. |
| Running situations of a class with no `OnParticipantDeleted` | Built: `desimsitkeep` | Policy: the body is kept. With the switch off the detection line names them (I-850-4). |
| Entries that involve a household Sim (other side of a map entry or pair, interaction party) | Built (must) | Found by the second review: such an entry was dropped. It now stays and is counted. |
| Any other saved holder | Not built | 1,408 instance fields of EA's script DLLs can name a Sim; they were not read one by one. Basis for leaving them: one NRaas ErrorTrap scan after a reload named only `Wagon`, `Host` and `mOwner` for 6 dead Sims (I-850-7). A new holder shows by itself: with ErrorTrap as a `Destroyed Object Found: Sims3.Gameplay.Actors.Sim` report (fails jobs with `scriptErrorsMax` 0; its `etderef:` line names the holder), without it as `deadsimcount` counters [2088] and [2089]. A generic heap walk would be a new feature, not a must. |

## 4. far-household

`bugfix/far-household-1212` is not needed and is dropped from this fold.
- The code has no dependency on it: the only overlap was text (the `UdTick` line next to F9's `DsHouseholdTick`, the `UdReset` line
  with F5's car fields, and three selftest anchors). `DhTick` drops a Sim whose fade ended another way with or without F9.
- It belongs to `feature/far-sim-1212d` (it is an ancestor of bff4049bf), which is next in the fold order.
- When far-sim-1212d is folded, expect conflicts in exactly those places. Keep both sides: `DhTick` before `DsHouseholdTick` in
  `UdTick`, `DhReset()` and the car fields in `UdReset`. The `desimrefs` pins accept both shapes; `unloaddesim/run.ts` pins need the
  far-household version of commit 98821218a.

## Players without NRaas

- With NRaas ErrorTrap: it reports the objects one sim minute after a load and clears most references (it leaves `Host` and `mOwner`).
- Without NRaas [verified in IL, not game-tested]: an ownerless wish timer whose node has no instance ends itself at its first fire and
  never reads `mOwner` in that branch. The exited situations are never run. No crash path was found.
- [inferred, I-850-5] So the references are dead weight that every later save keeps, not a crash. The size per save was not measured.

## Checks run (all on this branch, 2026-12-13)

- ts3fixes compiles against EA 1.69 and Steam 1.67. Registered: `ts3fixes.package.desim-dead-refs-1213e-ea169` and
  `ts3fixes.package.desim-dead-refs-1213e` (both switches off). The two older `...-fix-1213` rows predate the detection line.
- `tools/selftest/desimrefs/run.ts`: OK, 24 pins, 26 mutants killed. Gate record by
  `gate-check.ts --run-mutants mods/ts3fixes/src/DesimRefsCore.cs`: 26 killed, 0 survived (a70de11171).
- `unloaddesim` OK (98 checks), `householdexempt` OK (inventory 502, 87 mutations killed).
- Second review (fresh reader, household rule): 4 must-fix findings, all fixed in 6d9fd38f2; see "Static review".
- Not run: `tools/selftest-all.ts` and `gate-check.ts --branch` (a game chain ran; see "Left"). Nothing ran in the game.

## Left, in order

1. After the game chain (`node tools/harness/chain.ts status far-1213c-evsmoke` from the main checkout says it is done):
   `node tools/selftest-all.ts`, then
   `node tools/harness/gate-check.ts --branch bugfix/desim-dead-refs-1213e --base dev/merge/integration-1212e`.
2. Fold: fetch `merge/integration-1212e`; if it moved past bfdae93f4, merge it into this branch first and rerun step 1. Then in a
   worktree of 1212e: `git merge --no-ff bugfix/desim-dead-refs-1213e`, push. Name the fold on PR #3.
3. The 1212e test packages get both switches on: add `kDesimRefs,kDesimSitKeep` to the `--on` list of the set build. The agent
   package must be built from the fold (`PatchHandlers.cs` names the two switches).
4. Hand the rule text of section 1 to the owner of `queue.ts`.
5. First far run on the fold: read `desimrefs: kept` lines for section 2, and any `DEADREF` line against docs/51 §850.

No own queue: `tools/harness/queues/desim-dead-refs-fix-1213.json` was removed. Its repro arm forced the fault with the fix off, which
normal runs now show through the detection line (rule of 2026-12-13), and its pins were placeholders for a set that was never built.
It is in git at 870f81af9 if a dedicated save-and-reload job is wanted later; the four repro entries stay in `repros.json`.

## Save-matrix cases this needs

The fix writes no data, but it changes what a save contains. Cases: (a) save and reload with the stub on and `desimrefs` on; (b) a save
written without the fix, loaded with it, then saved again and loaded with the mod removed; (c) a save written with the fix, loaded
without the mod; (d) save inside the fade minute (references stay until the next load clean); (e) travel and return with removed NPCs.

## Pre-mortem

- The roster is read through private ScriptCore fields by reflection. If that fails: `roster=no`, counter no-roster, and only situations
  reachable from EA's list and the Sims' own lists are walked. The fix is then partial, never wrong.
- The walk clears any field of a stored situation that names the Sim. An exited situation that some code still runs would see null.
  None found.
- The detection line can fail jobs that passed before: any far or de-sim job with `desimrefs` off in a world that ships exited
  situations (Sunset Valley does), once the rule is in `queue.ts`. Intended; the answer is the switch, not a waiver.
- `desimsitkeep` asks every running situation for each NPC on a lot that is about to unload. The cost was not measured.
- `desimsitkeep` keeps bodies and so keeps lots loaded: section 2 is an estimate, not a measurement.
- The wish timer list is cached for 5 s at the fade; an alarm that fired in between gets a `RemoveAlarm` on a dead handle, which EA ignores.
- The load clean waits for an active household; with none it cleans nothing.

## Static review

- First read (author): both switches default off; no save hook, no persistable field; the save barrier and deferred page-in code are
  not touched.
- Second read (fresh reader, 2026-12-13, against the household rule). Fixed: a dictionary entry or pair whose other side is a household
  Sim was dropped; an interaction with a household party was dropped; a situation whose root could not be read was treated as stored
  and written; one household site text was stale. Checked and left: `Sim.Dispose` does not clear the Sim's description (EA 1.69 IL), so
  the scope is still readable after the dispose; the read-only paths (detection, census, keep rule) write nothing; with both switches
  off the only work is the read-only detection after one of our own removals.

## Decisions for Rodney

1. The detection line also fires with `desimrefs` off (`fix=0`). As a `NEVER_LOG` rule it then fails every job that removes NPC bodies
   without the fix. Recommended: keep it that way and ship far and de-sim packages with `desimrefs` on.
2. `desimsitkeep` on by default in far packages: recommended yes (the policy needs it); read the first run's `kept` lines.
