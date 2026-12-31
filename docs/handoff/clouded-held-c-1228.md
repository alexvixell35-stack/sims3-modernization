# Clouded lots, package C, first half: hired performer, resort staff, reaper, social worker, police

Branch `feature/clouded-held-c-1228`, base 6e82d30a5. Files: `CloudedOtherSimsHeldCore.cs` (rules, pure),
`CloudedOtherSimsHeld.cs` (game side), `tools/selftest/cloudedheldkinds/`. Not run in the game. Nothing calls it yet.
S = `Sims3GameplaySystems.il`, EA 1.69. The 1.67 IL was not compared.

## The two EA reads

1. **`ServiceSituation/LeaveLot`: the body goes, unseen or not, as far as the code shows.** [verified]
   - Init (S:394599): ChargeForService, then OnServiceDone. A resort worker (teen or older) with a resort tower on the
     lot gets the enter-tower interaction; everyone else `DriveAwayInServiceCar` (S:394749-394804).
   - Without a car it walks off the lot. Its `finally` (S:1724692-1724818) fades the Sim and calls RemoveFromWorld,
     also when the route failed. No test for a seen lot or a camera in it.
   - Route succeeded and route failed both call Exit. `ServiceSituation.CleanUp` (S:395500) then resets the slots and
     fades the body out, for a Sim of the service NPC household without a VirtualLotHome; one with it goes to MakeSimGoHome.
   - CleanUp calls the two-flag FadeOut, whose body was not read; that the second flag destroys the Sim is [inferred].
     Not read: the enter-tower interaction, and what happens if the leave interaction never starts. The shared
     30-minute limit then holds the lot.
2. **`ResortWorker.UnregisterObject`: yes, it loses the hired person.** [verified]
   - It ends the service and removes the whole WorkerInfo (S:2619894), `DesiredSimDescriptionID` included.
   - Callers: FindAssignmentForObject when the object is not found (S:2618819), and
     `ResortStaffedObjectComponent.Dispose` (S:1204405-1204445). RegisterObject later adds an empty record, and
     ValidateWorkersInternal fills it with the first hireable Sim.
   - Skipping FindAssignmentForObject for clouded lots is therefore not enough: Dispose does the same.
   - [inferred] Our page-out disposes the object's components, so a resort that clouds today with nobody on shift loses
     its hired staff already. No code of ours names ResortWorker's records. Check this before the resort rule is opened.

## Rules (`why` in the log line starts with the kind name)

| Kind (hold name) | Leaves | Holds |
|---|---|---|
| `performer` | state HangAroundBeforeLeaving: `SetToLeave()` | show running, every other state |
| `resortstaff` | never | read 2 failed; own resort has its own text |
| `reaper` | Socializing or UseVendingMachine: `EndService()` (sets EA's Leave state) | any Sim on the lot with KillSim queued; every other state |
| `socialworker` | adoption, pet adoption, pet put up, in WaitToRoute or RouteToLot: `Exit()` | child abuse in every state, active household's lot, no active household, every later state |
| `police` | `Exit()`; with teens: see "Police with teens" | burglar on the lot or when called, Leave, no state; with teens also: household or unknown teen or caller, seen, in a car, under 120 sim-minutes |
| `burglar`, `repoman` | never | decision pending |
| `mummy`, `vehicle` | never | always |

- Career performers, gigs, tips: not these situation classes. `OsHeldAsk` returns false; the slot must answer hold.
- Same kind back on the lot within 1440 sim-minutes of an exit: hold (`came back`). Needed for the reaper: his Leave state makes
  a new service request (S:1763949). A second officer or performer of another call is held for that day too.
- Switch: `kCloudedOtherSimsHeldKinds` lists all nine names. `kCloudedOtherSims` is off and `service` is in
  `kCloudedOtherSimsHold` as well: three locks. Take one name out after its game proof.

## Police with teens (package PT, branch `feature/clouded-police-teen-1228`)

EA's drive runs as it is. Only a drive still on the far, unseen lot after `kCloudedOtherSimsServiceLimitMin` (120 sim-minutes from
our first unseen ask) is ended: topic and buff, police `Exit()`, `Sim.MakeSimGoHome(teen, false)`. `police` stays in the hold list.

Gate reads (EA 1.69 lines; `PoliceSituation` with all nested classes and the other methods named here compared, same text in 1.67) [verified]:

1. Consequences of the arrival:
   - `OnTeenOutOfCar` (S:1166078), Generations installed: `Punishment.ApplyDeviantBehaviorToSim`, then go-home, then Leave. The
     punishment needs `Sim.CanBePunished` (S:317804), which is false for a Sim that is not selectable. No teen of ours gets one.
   - Leave (S:1164598-1164640) and LectureTeen (S:1166295): the caught-after-curfew buff on each teen, not for a prank pick-up. We give
     that buff, once. Nothing is written to a parent.
2. Prank caller: a curfew call is made for the active household's teens only (S:1161840). Script callers that request police with a
   Sim: `CallPolice`, `StinkBombReaction`, `PullPrankInSchool`. Whether an NPC runs the last two was not read; the rule does not
   depend on it, every teen and the caller are asked for household scope.
3. New: police `CleanUp` (S:1166499) destroys the car and takes nobody out; it only removes the situation from the teens. So the
   design's check after the exit is too late. A teen or officer in any slot holds before the exit (`teen in the car`).

- A caught teen is found as a service Sim of the same call and gets the call's answer; before, "worker or lot differs" would have
  held the lot forever. The first of them ends the call, the others answer "started" in the same step.
- Left open: a car stuck on the lot with a teen inside holds the lot. The vehicle package leaves police cars with teens out too.
- [inferred] What Destroy does natively to a Sim in a car slot; that `MakeSimGoHome` succeeds for a teen just released.
- The clock is in memory: a load starts it again.
- `householdexempt` fails since the base: the scope lines of packages S and C are not in its `sites.json`. This package adds
  four lines in `CloudedOtherSimsHeld.cs` (`OsPtWhy`). The join reviews and lists them all.

## The join must add

1. `OsServiceAsk` (CloudedOtherSimsService.cs), first lines: `OsAnswer h; if (OsHeldAsk(s, lot, out h)) return h;`
2. `OsServiceLeave`: `OsAnswer h; if (OsHeldAsk(s, lot, out h)) return OsHeldLeave(s, lot);`
3. Mummy and vehicle have no service situation, so step 1 never sees them. In `OsAskBody`, before the type dispatch:
   `if (type != OtherSimsCore.kService && OsHeldAsk(s, lot, out a)) return a;`. Without it a mummy falls to its other type.
4. `OsReset`: `OsHeldReset();`
5. The shared "held back" for `service` answers before step 1, so the kinds show in the log only once `service` is out of
   `kCloudedOtherSimsHold`.
6. `sOsFailed` is keyed by the shared type: one failed exit holds every service kind on that lot. Safe, only wide.

## Pre-mortem

- NPCLeavingMessage in the performer's SetToLeave was not read: a notice may show for an unseen lot.
- State names are compared as text. A renamed or modded state holds.
- Pet adoption, adoption, pet put up: the order of a household that is no longer active is lost, the child or pet is not.
- Police `Exit()` was not read for who calls the officer again; the `came back` hold covers a loop.
- The KillSim test covers Sims whose LotCurrent is the lot; a death that has no KillSim queued is not seen.

## Not done

Game proof and queues, build registration, selftest-all, gate, push, PLAN.md, index and ledger rows (laptop is measuring).
Second half: burglar and repo man after the decision.
