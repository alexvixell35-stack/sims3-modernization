# Clouded situations (package P2): handoff, 2026-12-28

Branch `feature/clouded-situations-1228` from `9f2184928`. Design: `docs/handoff/clouded-events-design-1228.md`, section 2.
State: steps 1 to 3 done. Switch `cloudedossituations` (`kCloudedOsSituations`, off, also needs `kCloudedOtherSims`) is asked by
`DhKeeps` through `OsSitMayGo`; table selftest in place; both versions compile. Not run in the game.

## Built

`mods/ts3fixes/src/CloudedOtherSimsSituations.cs`, class `OsSituationCore` (pure):

- `Group(name, ea)`: `kUnread` (default), `kFree` (A), `kHouseParty` (B), `kNpcParty` (C), `kService` (D), `kFarEvent` (E), `kChat`.
- `BodyMayGo(name, ea)`: true only for a class whose gate is read. `HoldWhy(name)`: `situation:<type>`.
- Other builders add rows to the name lists. A mod's class and an unknown name hold.

The names come from a list of the 135 non-nested classes (9 nested ones besides) derived from `Situation` in the two gameplay assemblies; the list is the
same on 1.67 and 1.69 [verified, counted from the IL].

## Gate 1 (what happens when the body goes), group A

Own members and child states `OnParticipantDeleted`, `CleanUp`, `OnExit`, `OnReset`, `Dispose` (and the grouping helper
`ParticpantExited`) were compared: 76 members, no difference between 1.67 and 1.69 [verified; opcodes, call targets and
fields, not constants].

| Class | Read so far | Act |
|---|---|---|
| `GenericPrivacySituation` | `SyncTarget` gone = `Exit`, else taken off three lists; `CleanUp` drops roles and the room rule after a lot null test. No result (S:2546060, S:2546444, S:2544247) [verified] | may go |
| `PaperBoySituation` | paper boy gone = `Exit`; `CleanUp` tests for null (S:2547157, S:2547227) [verified]. Open: who starts the next one (`sSituation` is static); if nobody, the delivery ends for good | hold |
| `InviteToLotSituation` | either Sim gone = `Exit`. `HangingOut.CleanUp` uses `SimA` and `SimB` `.SocialComponent` without a null test (S:2413407, S:2413711) [verified]. Open: is the component still there when `Sim.Dispose` notifies (S:304185) | hold |
| `GoHereWithSituation` | calls `HandleGoHereFailure` for a failed Sim, and notifies every follower when leader or owner goes (S:2800799); `GoToPointState` can push `GetOutOfVehicle` and call `Vehicle.GetOut` after a yielding-context check (S:2797867) [verified]. Open: does the failure helper move other Sims (it has a teleport target field); the rest of `OnParticipantDeleted` | hold |
| `VisitSituation` | `CleanUp` sets motives and roles of guest and hosts (S:2253723). Open: `OnParticipantRemoved` (S:2250622), the end of `CleanUp` | hold |
| `GroupingSituation` | `OnParticipantDeleted` = `ParticpantExited`, then `ExitingGroupingSituation` (S:2089238, S:2089254). Open: both bodies, `RemoveAndReplaceLeader`, `OnParticipantRemoved` | hold |
| `BusyCrowd` | not read | hold |
| `PrivacySituation` | base class; `CleanUp` read, no own participant-deleted | hold (as a class of its own) |

`Sim.Dispose` has already dropped the posture and the idle manager when it notifies the situations; the interaction queue
goes after them (S:304100-304230) [verified].
Gate 2 (who creates each class without a selectable Sim): not started. Gate 4 (`NpcParty.OnSimGoingHome`): not started.
Not in the table on purpose, they hold as unread: the nested classes, for example `ShowerPrivacySituation`,
`ToiletSituation`, `WooHooPrivacySituation` (derived from `GenericPrivacySituation`), `MakeoverSituation`.

## Findings that change the wiring

1. The place that keeps the body and its lot is `DhKeeps` (`DesimRefs.cs`, switch `desimsitkeep`): every path that removes an
   NPC body asks it, and any running situation other than a chat holds. The gate for group A belongs in its loop, before
   the walk: skip a root when the switch is on, `BodyMayGo` is true and the household test below says nobody.
2. `RecloudCore.NpcSituationOk` must not simply be replaced by the table, as the design has it: it decides whether EA's
   cancel is sent, which is another question than whether the body may go. It also has no switch.
3. The household test must cover the whole chain (root and `Child`, at most 16) and Sims anywhere in the world:
   (a) no household, selected or unknown-scope Sim has the root or a child in `Autonomy.SituationComponent.Situations`;
   (b) no field, list or map of the chain names one, as a `Sim`, a `SimDescription` or an interaction's actor or target.
   `DH.Scrub` with `DhNames` sees no `SimDescription` and swallows a field it cannot read; here unreadable must mean hold.
   Test it with `CqHousehold` / `CqHouseholdDesc`.

## Household test (step 1)

- `OsScopeCore` (pure, `CloudedOtherSimsSituations.cs`): reads every field of an event, private and base ones, lists, arrays,
  maps, pairs, helper objects and delegate targets. Unreadable, deeper than 5 or more than 2000 objects = holds, with the field in the reason.
- `OsSitHousehold(root)` (`CloudedOtherSimsSituationScope.cs`): null = nobody of the household, else the reason. It reads the chain (at
  most 16), then the event list of every Sim in the world. It asks `CqHousehold` / `CqHouseholdDesc`; a Sim of another world, another event
  and the active or travelling household hold.
- Limit: a Sim named only by a number (description or object id) is not seen. The read of a class must say it has no such field.
- Tests: `SituationGroupTest.cs`, called by `tools/selftest/othersims/run.ts`, mutations with `--mutate` (run it in the background).

## Step 4 (2026-12-28): written, only partly checked

Done: numbered Sims resolved in the scope walk (`sIdFields`; unresolved holds, 0 names nobody, stricter than the reads doc), rows
InviteToLot, PaperBoy, BusyCrowd, Privacy and its five kinds, Visit (guest before hosts) and Grouping (`BorrowHorseSituation` has no
row, so it holds). World walk: before, one per ask that reached a "may go" row (N Sims of an event = N walks of every Sim); now one per
situation root per sim tick, at most 100 ms old [the tick being fixed within one decision is inferred; not measured].

## Step 5 (2026-12-28): GoHereWith, code and selftest cases only, nothing compiled or run

Row added. `OsSitGoHere`: followers go first, the owner next, the leader last (`followers-first` otherwise). Before a body may go it puts the
object ids of leader, owner and followers into EA's `mFailureHandledSims`, so EA's failure step fades and teleports nobody. A missing map or any
throw holds (`failed:<exception>`). A body that went stays named by the event, and its id no longer resolves: leader, owner and followers marked
this session are then asked by Sim description, household test included. After a load such an event holds (safe, lot stays loaded).

Not verified:
- [inferred] a disposed `Sim` is still found as a dictionary key (`sOsSitWentSim`). If not, it holds.
- [inferred] `CqHouseholdDesc` gives a de-simmed NPC a non-household answer.
- [inferred] a destroyed Sim the event names that was never marked (failed before, or gone before the first ask) holds it: gone counts as household.
- [inferred] a mark left on a follower whose body then stays only means EA never fades that NPC for this failure.

## Open checks (one list, in run order; nothing below has run for steps 5 to 7)

1. Compile 1.67 and 1.69 (new: `using Sims3.Gameplay.Objects.Vehicles`, `Leader`, `Owner`, `Followers`, private `mFailureHandledSims` by
   reflection; `NpcParty.Host`, `Guests`, `SomeGuestsHaveArrived`, `RemoveGuest(Sim, bool)`).
2. `othersims --mutate` (passed on the first commit only).
3. `desimrefs`, `farview`, `unloaddesim`, `householdexempt` (all `--mutate`). `householdexempt` may want rows for the household lines in
   `CloudedOtherSimsSituationScope.cs` (`OsSitWent`, the NpcParty removal task).
4. Then the switch default: `cloudedossituations` to on (join list).
5. `selftest-all`, lane gate, build registration (the merger or the join owns these).
6. Game: go-here-with (failed follower not faded or teleported; followers, owner, leader all go; a run without the write must fail).
7. Game: WooHoo (holds during, goes after).
8. Game: NPC party (guests leave the party, one liking change each, bodies go, host after the party ends; an arm with `MakeSimGoHome` only
   must fail).

## Step 6 (2026-12-28): WooHooPrivacy, code and selftest cases only, nothing compiled or run

Row added. After the household test, `OsSitWooHoo` holds (`why=woohoo`) while the asked Sim or any Sim the event names has a current
interaction whose type name contains `WooHoo` or `TryForBaby`. Bound: EA ends the interaction; if it has not 3 sim-hours after the first
ask, the body goes and `other-sims: WooHooPrivacySituation act=go why=woohoo-wait-over` is logged once (only non-household Sims can lose
that result). The wait is per session.

Reads (1.69 IL; 1.67 not compared for these):
- Results [verified, call list of bed `WooHoo.Run`]: moodlets, try-for-baby (`Pregnancy.ShouldImpregnate`), relationship STC update and
  `RunPostWoohoo` sit after the animation requests inside `Run`; no `DoLoop` before them on the master path. Shower: same, then
  `SetFirstWooHoo`. Hot tub: moodlets before its cuddle `DoLoop`, `SetFirstWooHoo` after it.
- A body taken mid-way gets none of the later results [inferred: script abort not read].
- `Sim.Posture` returns `mPosture` and nothing else, so null when unset [verified]; the carried-Sim branch of `RemoveFollower` is skipped.

Open: the event's fields name both WooHooers (ctor passes actor and target to the base; the storing field is not read) [inferred];
`CurrentInteraction` on the partner is the linked WooHoo instance [inferred]; a WooHoo in a bed with built-in privacy makes no situation
and is not covered by this row; game check: holds during, goes after.

## How a reads result becomes a row

The reads agent answers per class, for 1.67 and 1.69: what happens when the body goes (no result lost, no other Sim moved, no
throw), who starts the next one, and which fields name a Sim only by a number. All good: add the name to `sFreeRead` (it must
already be in a group list) and to the expected list of the table test. Anything open: no row, the class holds as
`situation:<type>`. A class that needs EA's own end first (group C) is not a row; it needs code.

## Join

Switch: `cloudedossituations` is off; clouding switches of this release are on by default, so the join turns it on after checks 1 to 3 pass
(`Instantiator.cs`, `tools/setup/build-fixes.ts`, the `ships off` row of `tools/selftest/othersims/run.ts`).

Nothing to call. Shared files changed by one line each: `DesimRefs.cs` (`DhKeeps`), `Fixes.cs` (switch case), `Instantiator.cs` and
`tools/setup/build-fixes.ts` (tunable), `householdexempt/sites.json` (rows).

## NpcParty: reads for its builder (1.69 IL; 1.67 not compared for these)

- Who starts one [verified, all call sites in the gameplay assemblies]: `ScheduleTodaysParty`, a once-a-day alarm set in `PostWorldLoad`
  (not on vacation; skips when an EP9 user party is booked; random chance per weekday), and the cheat `tryStartNpcParty`.
- No new party at once [verified]: `ReadyNpcPartyHostAndGuests` returns false while `sNpcParty` is set, and after `CleanUp` clears it the
  next start is the next daily alarm. So ending one far party does not loop.
- Keys of `mOpportunityPushedSims` are Sim description ids of **selectable** guests (offer cooldown) [verified, the filling loop tests
  `IsSelectable`; that all adds come from that list is inferred]. The scope walk resolves them, so a party that ever offered a household
  guest the opportunity holds for good, also after that guest went home. The builder must treat these keys as history, not presence
  (skip the field for `NpcParty`, with the guest list and `Host` still tested).

Build list:
1. Pure order: host has a body, `SomeGuestsHaveArrived` true, else hold; NPC guests first, host last.
2. Managed: per NPC guest with a body `RemoveGuest(guest, false)`, then the body may go; host after the party is gone.
3. Scope walk: leave `mOpportunityPushedSims` out for `NpcParty` and its subclasses only.
4. Rows: the 11 names into `sFreeRead` only together with 1 to 3 (they stay group `kNpcParty`).
5. Selftest: order cases, a household key that no longer holds, a household guest or host that still does; mutation with `MakeSimGoHome`
   only must fail in game.

## Step 7 (2026-12-28): NpcParty, code and selftest cases only, nothing compiled or run

The 11 names are in `sFreeRead`. Order (`NpcPartyStep`): nothing before `SomeGuestsHaveArrived` or while the host has no body; a guest is taken
off with `RemoveGuest(guest, false)` on a script task (that ask holds, `npcparty-leaving`; once per guest, household asked again in the task),
and its body may go on the next ask; the host holds (`npcparty-host`) until no party names it. The scope walk skips
`mOpportunityPushedSims` for `NpcParty` and subclasses only. A failed or thrown removal holds.

Not verified:
- [inferred] `RemoveGuest(guest, false)` applies the liking change and takes the Sim out of `Guests`; it may yield (AptLeave.cs says so).
- [inferred] `DhKeeps` finds a guest through a Sim field of the event (`GuestDescriptions` are descriptions, which its walk does not see). A
  guest it does not find goes without `RemoveGuest`.
- [inferred] a guest taken off whose body then stays (another reason holds it) is only off the party.
- [inferred] the party ends by its own end time once the guests are gone; until then the host keeps the lot.
- The wait counter 1741 (`SfWait`) is shared with AptLeave's removal task.

## The two NPC party lanes (read at fev-join-1228 a5b754469, `FarEventNpcParty.cs`)

No party is handled twice. The far events lane only brings the guests of a started party with `SomeGuestsHaveArrived` false (no household guest
or host; one try per party); it never holds, resumes or ends a party. This package acts only when `SomeGuestsHaveArrived` is true. So far events
owns a party before arrival, this package after it. After a removal here the far event record still lists the guest; `r.Tried` and
`SomeGuestsHaveArrived` stop a second bring [verified in that file; that EA never resets the flag is inferred].
