# Clouded lots, package BU: a butler on a far, unseen lot

Branch `feature/clouded-butler-1228`, base 9f2184928. **Rules, row handling and game side are written; nothing was compiled or run after 87dd182e0, and nothing calls the game side.**
The butler still holds the lot (`service.butler` is in `kCloudedOtherSimsHold`).
Design: `clouded-movers-design-1228.md` section 5. S = `Sims3GameplaySystems.il`, O = `Sims3GameplayObjects.il`, EA 1.69.

## EA reads, and three corrections to the design

1. **The request must come after `Exit()`, not before.** [verified] `MakeServiceRequest(lot, true, InvalidObjectGuid)` returns without a
   change while a butler is assigned to the lot (S:402706-402813). Design 5.2 puts it before the exit; there it would do nothing
   and the family would lose its butler. Order: row, bed, `Exit()`, check that no Sim is assigned, request, check that it is open.
2. **The bed is lost without our help.** [verified] A bed's owner is the Sim body, not the description (`BedData.set_Owner(Sim)`,
   O:143414). `Exit()` does not release it; only SetToLeave, SetToJobDone and SetToFire call `UnsetButlerBed` (S:2429431, 2429633,
   2429645, 2429658). So: call `UnsetButlerBed()` before `Exit()`, keep the bed's object id in the row, and at the return claim it
   as EA's own bed interaction does (O:153030-153126: `ClaimOwnership(sim, bedData)`), only if nobody owns it by then.
3. **Pay is weekly, and unpaid days are lost without our help.** [verified] `OnArriveOnLot` sets `mDateLastPaid` to today and starts a
   7-day alarm (S:2429496-2429533); the charge is cost x days since that date / 7 (S:2429543-2429557). No charge at the order or at the
   arrival. A butler who leaves on day 4 would never be paid for these days. Keep the days owed in the row; after the arrival (not at
   the assignment, EA overwrites the date) set `mDateLastPaid` back by them. Days away cost nothing.
4. Service pass: `CheckForAssignment` -> `FindAssignment` (active household's lot first, then all lots) -> `FindAssignmentOnLot` ->
   `NeedsAssignment` (S:404306-404600). [verified] A non-recurrent request is closed inside the assignment. Not read: who calls the
   pass and how often, and whether we may call it from our step.
5. Same butler: [verified] when `AlwaysTryToSendSameSim` is true EA takes the Sim from its own `mPreferredServiceNpc` (household id ->
   description, S:405200-405240), if he is free. So no patch of the pool pick is needed: write the entry at the leave and let a
   prefix on `get_AlwaysTryToSendSameSim` answer yes for the butler service while a row waits. Whether this field is written into
   the save is not read [inferred yes, like `mLotsRequested`].
6. `CleanUp` destroys the body only for a worker of the service NPC household without a VirtualLotHome (S:395500-395619). [verified]
   With one he goes home as a live body: hold him.
7. 1.67 against 1.69: 21 methods compared by text (Butler, ButlerSituation, Service, ServiceSituation.CleanUp and
   OnParticipantDeleted, Situation.Exit), all the same. [verified] `Service.RemoveAssignment` was not in the list.

## Built (none compiled or run since 87dd182e0)

- `CloudedOtherSimsButlerCore.cs`: rules, plus `NewPaidDate` (never later than EA's date).
- `CloudedOtherSimsButlerRow.cs`: `OsBuWrite`, `OsBuRead` (owner `butler`, key = lot, values family, butler, bed, days owed).
- `CloudedOtherSimsButler.cs`: ask, leave, return step, the two hooks.
- `tools/selftest/othersims-butler/run.ts [--mutate]` with `RowStub.cs` (stand-in for the row store).

## Join (this branch does not compile alone)

- `feature/clouded-sim-rows-1228` @d6446dcc8 gives `RowsReady`, `RowPut`, `RowGet`, `RowRemove`, `RowKeys`, `RowState`.
- Apply list in `Fixes.cs`: `OsBuPatch();`.
- `CloudedOtherSimsService.cs`, first lines: `OsServiceAsk`: `if (OsBuIs(s)) return OsBuAsk(s, lot);`; `OsServiceLeave`:
  `if (OsBuIs(s)) return OsBuLeave(s, lot);`.
- `OsStep`: `OsBuStep();` **before** the `kCloudedOtherSims` test. `OsReset`: `OsBuReset();`.
- After the checks: take `service.butler` out of `kCloudedOtherSimsHold`.

## When something fails

- Before the row reads back as `Ok` (rows not ready, keys unknown, put refused, hooks or a member missing): he stays, lot loaded.
- A throw after the row (bed, preferred Sim, `Exit`): the exit times out in `OsPollExits`, lot loaded; the next return step
  claims the bed again and keeps the older pay date.
- Request not opened (still assigned, or a throw): `kRepair` asks again every round once the lot is loaded.
- Row skipped as damaged, or lost (older backup, save without the mod), after he left: it is not in `RowKeys`, so nothing is
  repaired. EA's open request (in the save [inferred]) still brings a butler; bed claim and unpaid days are lost, and it may be
  another Sim. If the request had also failed, the family has no butler until they hire one.
- `RowGet` not `Ok` for a listed row: the step waits; the hook keeps EA from assigning to the lot while it is out.
- Not covered: a butler fired after his arrival and before the next round (10 s): the row is paired or, if the situation is
  already gone, `kRepair` hires him again.

## Inferred, open checks

- `Exit()` unassigns and destroys the body inline or soon; `lot.Household` and `GetObject` of the bed work on a returned lot;
  a set alarm handle means arrived; `BedData.Owner`, `Household.IsServiceNpcHousehold`, `SimDescription.VirtualLotHome`,
  `Bed.ClaimOwnership` compile as used (read in the IL by name, not all signatures).
- The private getter `get_AlwaysTryToSendSameSim` may be inlined by Mono: then another butler can come back.
- Not read: who runs `CheckForAssignment` and how often; `TriggerLesson(118)` at the arrival (tutorial on a far lot?).
- Run: `othersims-butler/run.ts --mutate`, `othersims`, `othersims-mover`, `householdexempt`; compile 1.67 and 1.69 after the join;
  then repro and queue (leave, save and load while he is gone, return), docs/51, docs/12392, PLAN.md, registration, gate, push.
