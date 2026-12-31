# Clouded lots, package FV: homeless service visitor (`FakeMetaAutonomy`)

2026-12-28. Base `9f2184928`, branch `feature/clouded-homeless-visit-1228`. Design: `clouded-movers-design-1228.md`
section 6 (branch `docs/clouded-movers-design-1228`).

**State: the game side is written (`CloudedOtherSimsVisitor.cs`) but nothing calls it until the join below. It follows
`kCloudedOtherSims` (default off). No game run, no push.**

## Gates: Steam 1.67 against EA 1.69

[verified] Same IL in both versions, apart from the order of `Tunable` attributes on fields: all of `FakeMetaAutonomy`
and `FakeMetaAutonomySituation`; `Service.FindLotForServiceNPCToDisappearInto`, `CheckForAssignment`,
`FindAssignmentOnLot`, `OnAssignmentFinished`, `RemoveAssignment`; `Situation.Exit` and `CleanUp`;
`ServiceSituation.CleanUp`. Lines below are `Sims3GameplaySystems.il` of 1.69.

1. **First pick** [verified]. `FindAssignment` (2268873) takes one random lot from its list and calls
   `FindAssignmentOnLot` (404439), which asks the virtual `NeedsAssignment(lot)` before anything else. For
   `FakeMetaAutonomy` that method (2269045) is only `return true`. When it answers false: `FindAssignment` returns
   false, no body, no situation.
   - No clouded lot is picked instead, and no loop: `CheckForAssignment` calls itself again only while `AssignAnother`
     is set, and clears it first.
   - An empty list in EA's own code also returns false (IL_0110-0130).
2. **Second pick** [verified]. `FindLotForServiceNPCToDisappearInto` (403078-403157) returns null on an empty list. All
   three callers (visitor `Leave.Init` 2269764, newspaper and mail carrier `Leave.OnServiceDone` in
   `Sims3GameplayObjects.il` 767800 and 769616) test for null and then call `Exit()`. No loop, no other lot.
   The method has no parameter for the caller, so a hook covers all three services.
3. **EA's exit** [verified]. `Situation.Exit` runs `CleanUp`. `OnAssignmentFinished` queues `DestroyMyself` only when
   the Sim's household is `Household.NpcHousehold` and its death type is 0; otherwise the body stays.
   `ServiceSituation.CleanUp` can also call `ResetParentingHierarchy`, `FadeOut` or `Sim.MakeSimGoHome`. The branch
   conditions before IL_005f were not read, nor whether `FadeOut` or `MakeSimGoHome` can sleep.

## What this changes in the design

- **Do not wrap `FindAssignment`.** `CreateSim` runs inside it, so a hook that calls the original would have our name on
  the stack while a body is made. Hook `FakeMetaAutonomy.NeedsAssignment` instead: it returns before `CreateSim`, and
  the hook does not need the original. The class is not public: get the type by name.
  Cost: a refused random pick is a lost turn, so visits get rarer when most lots are far.
- **Replace `FindLotForServiceNPCToDisappearInto`** with EA's own six tests plus the filter, list and random pick in one
  frame, no call to the original. EA's tests in order: not `current`, not the world lot, `IsResidentialLot`, not
  `IsNeighborOfPlayer`, not `IsActive`, not `IsPlayerHomeLot`. Empty list: null.
- **Never call `Exit()` from our own frame** until gate 3 is closed. Start it with a `OneShotFunction` whose delegate is
  bound to EA's method on the situation object, as `CloudedOtherSimsRoleHours.cs` (branch
  `feature/clouded-held-rh-1228`) does for `EndRole`.
- One more condition than the design has: EA's exit must remove the body (`Household.NpcHousehold`, death type 0).
  Else hold.

## Last reads (EA 1.69 lines)

- **NeedsAssignment can be hooked** [verified by reading]. Its body is `ldc.i4.1; ret`, which is none of the shapes the game inlines
  (`Fixes.InlineShape`, docs/293), and its only call is a `callvirt` (404454). `Patch` refuses inlined shapes itself.
  ServiceFix.cs hooks the same method of Maid and Burglar.
- **The one-shot** [verified by reading]. EA binds a `Function` to `Situation.Exit` and starts it as a one-shot itself (1148167,
  `SneakOntoLotSituation`). `OneShotFunction` and `Situation` are `[Persistable]`, and the one-shot is an `ISaveScriptObjectStack`.
  That a save made in that moment loads again is [inferred]; no save was made.
- **EA's exit may sleep or not, it does not matter**: it runs in EA's one-shot, not under our frame. `ServiceSituation.CleanUp`
  (395453-395619) fades the body when `mDestroyWorkerOnExit` is set and the Sim has no virtual home, else `MakeSimGoHome`.
- `Situation.Exit` (383612) has no guard against a second run, so the exit is started once per visit. Left over: EA ends the
  visit itself between our start and the one-shot's run; a throw there is swallowed by `OneShotFunction`. [inferred harmless]

## How it works

- **Hook 1, NeedsAssignment.** An allowed lot: EA's answer, true. A refused lot: false, and when a lot that EA may pick is
  allowed, `AssignAnother = true`. EA's `CheckForAssignment` (404339-404346) then clears the flag and draws again in the same turn.
  EA's draw is even, so each allowed lot has the same chance as the others. No sleep, no body before the answer.
- **How much rarer.** At most 8 extra draws per turn, because each costs EA's lot scan. With a share p of the lots allowed, a
  turn is lost with (1-p)^9: p = 1/2 0.2 %, 1/5 13 %, 1/10 39 %, 1/20 63 %. EA asks again at this service's next turn, so
  a lost turn is a delay. No allowed lot: no visitor.
- `fakemetaseen` (on in `Fixes.cs` since 12-10, docs/854) already picks among seen lots only. With it on, the filter refuses only a lot
  that is not loaded; it then draws from the same seen lots, up to 8 times.
- **Hook 2, FindLotForServiceNPCToDisappearInto.** EA's six tests in EA's order, then the filter. On an empty list null, and all
  three callers exit on the spot. That includes the newspaper and mail carriers: with no allowed lot they
  end where they stand, possibly in view. To watch in the game test.
- **Exit.** Household question first, asked again right before the act. Holds: household, not a visitor, seen, slot, filter not
  applied, not a living Sim of the NPC household, exit already started and still here, one exit an hour.
- A throw in a filter gives EA's answer. An unknown family position counts as near.

## Tests

- othersims-visitor `--mutate`: ok, 18 rule mutants and 23 mutants of the game side, 0 survived. The game side is checked by its text, not run.
- othersims: ok. othersims-mover is not on this base (it belongs to another package). householdexempt: ok, 136 of 136 mutants killed; the four new scope sites are listed in `sites.json` (shared file, edited).
- Compiled against 1.67 and 1.69 references, no errors (scratch compile, not the repo's build script).

## For the join (shared files, not edited)

- `Fixes.cs`, next to `ApplyFakeMetaSeen();` (line 560): `ApplyOsFv();`
- `CloudedOtherSims.cs`, in `OsReset`: `OsFvReset();`
- `CloudedOtherSimsService.cs` (package V's version, branch `feature/clouded-other-v-1228`), first lines:
  - `OsServiceAsk`, after `ss` is read: `if (OsFvIs(ss)) return OsFvAsk(s, lot);`
  - `OsServiceLeave`: `if (OsFvIs(ServiceSituation.FindServiceSituationInvolving(s))) return OsFvLeave(s, lot);`
- `tools/selftest-all.ts`, `tools/selftest-pure.txt`: a row for othersims-visitor. `PLAN.md`: a row for FV. docs/51: the inferred
  lines above.
- Hold list `kCloudedOtherSimsHold`: `service.<name>` for this Sim until the game proof. The name is EA's `ServiceType` with value 32
  as `ToString()` prints it; that is `FakeMetaAutonomy` (EA 1.69, 797708). The default list does not have it: the join adds `service.FakeMetaAutonomy`.

## Next

After the join: a queue with a visitor forced onto a lot that is then left. Expect one exit, the next visitor on a near lot, no second
exit within the hour, 0 script errors; one save right after the exit, loaded again; and a mail carrier with no allowed lot.
