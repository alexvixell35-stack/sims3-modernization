# Handoff: clouded other Sims, package V, service Sims on duty (2026-12-28)

Branch `feature/clouded-other-v-1228`. Files: `mods/ts3fixes/src/CloudedOtherSimsService.cs` (reads, exit),
`CloudedOtherSimsServiceCore.cs` (rule), `tools/selftest/othersims-service/`. Off with `kCloudedOtherSims`. Never run in the game.

## Exit
`situation.SetToLeave()`, not `EndService()` (docs/12392 rules 4.1/4.2 are wrong: `EndService` keeps the body).
[verified, decompiled 1.67; the situation classes are the same in 1.69 except attribute order in the firefighter one]
- `SetState(LeaveLot)` runs at once: message, `ChargeForService`, then `DriveAwayInServiceCar`; success or failure of the drive calls
  `Exit`. `CleanUp` fades the worker with destroy (`mDestroyWorkerOnExit` stays true); `OnAssignmentFinished` queues `DestroyMyself`.
- Money and message only when the lot's household is active (message also when none is): that lot is held, so no charge at all.
- Pizza has its own `Leave`: puts the box down first if not delivered. It lowers the autonomy lock, so it is never started twice.
- Firefighter: `ChargeForService` clears `HasBeenRequestedOnce` for the last listed firefighter; with a fire it goes back to work.

## Leave
Maid, repairman, pizza, babysitter, firefighter, by exact class. Log: `type=service ... why=<kind>: SetToLeave` or `<kind>: <reason>`.

## Hold
Every other class (butler, burglar, police, repo man, social worker, reaper, scenarios, mods): `service type`. Also: worker outside
the NPC household, no body or motives, dead, not on its lot, socializing, already leaving, the player's lot, a move-in scenario,
child on the lot (babysitter), fire or an open fire call (firefighter), pizza not delivered and no box.
- A request still open holds every type but the maid (EA clears it when the worker is made; NRaas Overwatch can keep it open, then a
  new worker comes at once). The maid has a calendar day test; the request stays open for the next day.
- Two maids hold: with one left, EA sends another to a dirty lot on the same day.

## Not built
Exit for workers outside the NPC household (`EndService` then `MakeSimGoHome`, see the reads-ce file): held.

## Open
- An early end loses the rest of a one-time job (repair, babysitting) on an NPC lot.
- Shared time limit is 30 sim-minutes and holds `service` as a whole on that lot after one failure, not one kind.
- Babysitter: children in care who are away from the lot do not hold.
- Rows for `othersims-service` in `tools/selftest-all.ts` (`CSC`) and `tools/selftest-pure.txt` (`PURE`), PLAN.md, build row, queue,
  docs/12392 correction, gate: at the fold. Game proof of all five exits.

## Test state
- With package S 9f2184928 merged: the C# compiles against 1.67 and 1.69 (csc only). `othersims-service --mutate` 42 mutations ok, `othersims` ok.
- `build-fixes.ts` did not finish here in 280 s (game chain on the laptop, cause not read): no package was built or registered.
- Not run: `selftest-all`, `waitinglocals`, gate, game.
