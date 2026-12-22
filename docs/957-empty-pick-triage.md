# 957: EMPTYPICK triage, and emptypick2 (empty random picks EA null-checks)

2026-12-05. Builds on PR #945 (docs/986, branch `post/oldsib-1205`), whose `EMPTYPICK` rule found 796 EA picks
(`RandomUtil.GetRandomObjectFromList(X)` or `X[0]`) on lists the method never tests for empty. This doc triages all of
them with tooling, fixes the confirmed reachable ones whose intended behaviour EA wrote down, and lists the rest.
Status: built from code, compile-checked (Roslyn csc against the game DLLs), offline selftest 17/17; **not yet run in
game**. Switches `emptypick2` / `emptypick2hh`, default off. Counters 7480-7488.

## 1. The bug shape [verified, decompiled]

`RandomUtil.GetRandomObjectFromList` (list, IList and `params E[]` overloads, RandomUtil.cs:123-170) throws
`ArgumentException("The list is empty.")` on an empty list; on a null list it throws `NullReferenceException`.
`array[0]` on an empty array throws `IndexOutOfRangeException`. Where EA tests the picked value for null right after,
EA expected "nothing" to come back as null: that branch never runs, and the exception resets the Sim (in an interaction)
or is logged as a script error (in an alarm callback). prankditchempty (docs/582 §2) fixed one such site.

## 2. Triage tooling [measured]

`tools/static/sib-shapes` (OldShapes.cs, `EpClass`) now tags every EMPTYPICK hit with
`[src=..;ctx=..;guard=..;tier=..]`, and also reports picks straight from a call (`GetRandomObjectFromList(F(..))`,
`Enum.GetValues` excluded):

- `src`: `filtered` (new list filled by `Add` under a condition), `query` (a call that returns what the world holds, a
  copy of another collection, or a list a call fills), `removed` (the method removes from X first), `runtime` (a field
  the type adds to and removes from), `param`, `call`: can be empty at runtime. `tuning` (k-/Tuning fields, readonly
  fields never shrunk), `split`, `lazy` (`Lazy.Add` + a null test: null or non-empty), `shape` (X is also indexed at a
  literal > 0: fixed-shape data), `copy` (anything else): practically never empty.
- `ctx`: `debug` (Debug / Cheat / Test types), `load` (OnStartup, Parse*, Load*, static ctors), `play`.
- `guard`: `caught` (inside try/catch), `test` (the interaction's `Definition.Test` calls the same query), `srccount`
  (the source collection, e.g. `D` in `new List<T>(D.Keys)` or `GetSims()` / `GetSimsCount()`, is count-tested).
- `tier`: A = can be empty, in play, unguarded, and EA null-checks the pick (or uses `?.`); B = can be empty, in play,
  unguarded; C = can be empty but guarded, debug or load; D = practically never empty.

A second pass (scratch script, not committed: it quotes EA lines) reads each A/B/C list's declared element type:
`world` (Sims, lots, objects, slots) vs `data` (recipes, traits, strings, enums from tuning).

Rerun: `cd tools/static/sib-shapes && dotnet run -c Release -- <out.tsv> <game-copy>/decompiled`, then
`grep '^EMPTYPICK' <out.tsv> | grep -o 'tier=[A-D]' | sort | uniq -c`.

| | count |
|---|---|
| EMPTYPICK hits (796 of docs/986 + 26 picks straight from a call) | 822 |
| tier D (shape 307, copy 150, tuning 134, split 6, lazy 11 ...) | 608 |
| tier C (guard test 11 / srccount 16 / caught 9; debug 10; load 18; overlapping) | 36 |
| tier B | 161 (data 88, world 46, call 20, unknown type 7) |
| tier A (EA null-checks the pick) | 17 |
| hand-checked (all A, null-checked C/D, most `world` and `call` B) | about 55 |
| confirmed reachable in normal play and fixed here | 6 sites in 5 methods |
| mods/ (870 files): tier B 10, D 111 | 0 bugs of ours (one EA pick copied into the resort-buffet hook: lead 5) |

## 3. Fixed: `emptypick2` (EmptyPick2.cs) [built from code, not yet run in game]

| site | method | why the list can be empty at the pick | EA's null path (what the fix does) |
|---|---|---|---|
| 0 | `Violin.Serenade.PerformSetup` | autonomous: `Test` checks `FindPotentialRomanticSims(..).Count`, then the Sim walks to the violin and picks it up; the romantic Sims can leave | `if (TargetSim == null) return false` |
| 1 | `PingPongTable.PlayPingPong.Run` | autonomous / auto-solve: `Test` checks `GetPotentialPlayers` (another filter) before the walk; Run picks from `GetSimsOnLotWithSim` (excludes sleeping, pregnant, role Sims); the table's other game (Run ~494) tests `Count == 0` | `if (mSimY == null) return false` |
| 2 | `UnderwaterCave.WoohooInCave.Run` | autonomous: `Test` checks `GetPotentialLovers(..).Count` before the dive; the partner can leave | `if (mWoohooee == null) return false` |
| 3 | `PetBed.SnugglePetPicker.Run` | autonomous: `GetSnuggleTargets` returns **null** for none, so the pick throws NullReferenceException; pets move between Test and Run | `if (sim == null) return false` |
| 4 | `DrillHole.TriggerConvictEscape` | persisted alarm, armed only while the lot has a police station; `GetObjects<PoliceStation>()[0]` after the station is gone | `if (policeStation == null) return` |
| 5 | same method, last statement | `GetRandomObjectFromList(Queries.GetObjects<Hideout>())?.SetFreedConvictReward(..)` in a town without a criminal hideout; EA's `?.` shows the intent | no reward, method ends |

Mechanism (one shared decision, the prankditchempty pattern): each hook calls EA's original. On an exception,
`Ep2Shape` checks it is the one an empty pick of that site throws (`EmptyPick2Core.Matches`: empty-list
ArgumentException; plus NullReferenceException for the null-list site; IndexOutOfRangeException for `[0]`), the site's
list is re-read in the catch (no yield between throw and catch, so it is the same list) and must be empty, and
`EmptyPick2Core.Acts` must allow the actor. Then the hook does what EA's null branch does next; otherwise it rethrows
unchanged. Everything before the pick has run either way, exactly as on EA's null path.

- `emptypick2`: NPCs and the actorless convict alarm. `emptypick2hh`: household and selected Sims too (their outcome
  changes: the action is dropped instead of a reset).
- Counters: [7480] ended on EA's null path, [7481] left to EA (off or gate), [7482] errors re-reading the list,
  [7483-7488] per site 0-5. 7489-7519 spare.
- Harness: `EmptyPick2Check run|result` (repros.json `emptypick2-check`): the pure rule with controls, plus a live probe
  that the exceptions RandomUtil and an empty array index throw on the game's Mono match the site kinds.
- Selftest: `tools/selftest/emptypick2` (17 checks: exception shapes produced for real, gate, take/rethrow).
- No forced in-world repro yet: each site needs its list to empty between Test and Run (a partner leaving the lot,
  a police station removed under a drilled hole). No spool job dropped.

## 4. Not fixed, with reasons

### 4.1 Tier A not fixed

| site | reason |
|---|---|
| `Door.PrankDoorbellDitch.Run` | already fixed: prankditchempty |
| `FutureDescendantService.UpdateHouseholdHomeLot` (1860) | lead 1: empty only when Oasis Landing lacks EP11 park / cafeteria lots; the pick is inside a loop and EA's null branch continues the method (lot move-in), so a catch cannot resume it |
| `NectarMaker.PredictComboEffectiveness.Run` (757, `list[0]`) | Test requires a full nectar-maker inventory; empty only if emptied between Test and Run; EA's null branch continues the method (lead 3) |
| `PlayInSandJig.PlayInSand.GetBuriedObjectOrRandomReward` | guarded by `NumItemsStored > 0`; empty only when every stored item is in use; null branch continues (lead 4) |
| `BrainEnhancingMachinePro.RemoteViewingRandomSim.Run` | `Queries.GetObjects<Sim>()` contains the actor: never empty |
| `Teleporter.TeleportToRandomLot`, `StrayPets.StrayPetHelper` | every lot but tutorial / home: never empty in a real world |
| `ShoppingRegister.BuyAndEatFood`, `Recipe.CreateRandomFood` | EA recipe tuning: a meal time always has register recipes |
| `RoutineMachine.TeleportToPointDestination.PreTeleport` | copy of `validCommunityLots`, which the caller tested |
| `Sim.GetGroupTalkSpeechBalloonIcon` | the list gets `kGroupTalkNumRandomBalloons` nulls added: never empty |
| `AlienAbductionSituation..ctor` | both callers test `GetValidAlienVisitors().Count` first |

### 4.2 Tagged null-checked but guarded (C / D)

`Sim.GoShopping / GoToBookstore / GoToTheatre.Run` (Test checks the rabbit-hole count; empty only if the rabbit hole is
deleted between Test and Run), `RoutineMachine.TeleportToCommunityLot.PreTeleport` and `HotairBalloon.FlyTo.Run`
(Test calls the same query), `PetBed.SnugglePetPicker` (fixed, site 3), `PoliceBreakTeen/JuiceKeggerPartySituation` (guarded by
`GetSimsCount() > 0`), `Sim.OnSinging` (a singer always knows a composition), `RabbitholeFirefightingJob` (tuning list).

### 4.3 Tier B, world lists and picks from calls (hand-checked)

- Guarded by another test the walker does not see (no bug): Shark states (`GetSimsCount() > 0`), Career
  `ChooseBoss` / `AddCoworker` / `ChooseBossFromSet` and `OpportunityManager.FindOrCreateSimInCareer` (dictionary
  count), `Proprietor.DetermineSimFestWinner` (contestant count, winner always among them),
  `TrickOrTreatSituation.GetSimToVandalize` (callers use `TrickOrTreaters[0]` first), `Lifeguard.BeachSurvey`
  (null-or-non-empty list), `SkatingRink.PushRandomSimIntoInsideLane` (called only when the outside lane is full),
  `SocialWorkerPetAdoptionSituation` (count tested on the first branch, household adults on the second),
  `ResortBuffetTable` list of tables (count tested), `GemCuttingMachine` (dialog returns null or non-empty),
  `Sim_ReadToSleep_PickBook.Run` (Test with `running: true` finds the books).
- Never empty by construction: portal start slots (HorseJump, HoverTrainStation, Subway, NonAnimatedDoor: model slots),
  `RabbitHole.RouteOutside / RouteNearEntranceAndEnterRabbitHole` (proxy enter slots), `Cabinetry.OnForceRefresh`,
  CAS / UI code (`wornParts`, colour grids), `Sim.RandomPetStartle` (room objects include the actor),
  `SocialCallback.DaredevilWatchThis` (the social target is on the lot).
- Leads (reachable but rare, or EA wrote no null path to restore):
  1. `FutureDescendantService.UpdateHouseholdHomeLot` (above).
  2. `ParentsLeavingTownSituation.GetAnOwnerTeen`: `OnParticipantDeleted` removes the teen, then calls
     `ParentsNeedToReturn`, which picks from `mTeens` (now empty for a one-teen household) and uses the result without
     a null test. EA wrote no "no teen" path; a fix would have to invent one.
  3. `NectarMaker.PredictComboEffectiveness.Run`.
  4. `PlayInSand.GetBuriedObjectOrRandomReward`.
  5. `ResortBuffetTable.DineHere.Run` / `ConsumeMoreFood` (and our resort-buffet hook in EpBatch1aLogic.cs, which
     copies EA's call): pick a serving container from the table's food slots with no test; a table with no containers
     throws. EA has no null path (the pick goes straight into `PushAsContinuation`).
  6. `SocialWorkerAdoptionSituation.InstantiateNewKid.OnAdoptionDialogCompletion`: picks an adult on the lot after the
     dialog; only empty if every adult left during the dialog; the pick feeds the adoption interactions (no null path).
  7. `MailboxWall.MoveIn` (apartment with no assigned doors), `GhostHunter.GetRandomRoomWithHiddenGhost` (`mJigs`
     present but empty), `MovingSituation.CreateGoToLotWithFollowersInstance` (`MovingSims` emptied by deletions).

### 4.4 Tier B, data lists (88)

Recipes, traits, compositions, effects, colours, herbs, insects, gems, death types, TV channels: filled from EA tuning
that always has entries for the filters used (meal time, world, skill level). Not hand-read one by one; the element type
pass puts them here. Debug (10) and load-time (18) hits are out of scope.
