# 2744. carrydrive: a household Sim that carries an object drives its own car

2026-12-22. Logic improvement from a code read, built, offline checks pass, NOT RUN in game. Switch `carrydrive`,
default ON (user decision 2026-12-22 for car and taxi logic). Counters 29940-29944. Forced repro `carrydrive-force`,
queue `tools/harness/queues/force-carrydrive-1222.json`.

## 1. EA today [verified, decompiled]

`Sim.GetVehicle`: `if (IsNPC || GetObjectInRightHand() == null) vehicle = GetOwnedAndUsableVehicle(...)`.
A household Sim with anything in the right hand skips every vehicle it owns. The next step hires a taxi, or a limo
from `kMinCelebrityLevelForLimo` up. The player sees a Sim call a taxi while the family car stands in the driveway,
whenever a plate, drink, book or other carried object is still in hand.

Signs that EA meant more:

- NPCs that carry something use their own cars (the `IsNPC ||` part).
- `GetInVehicleRouteAction.PerformAction` hides any right-hand object that is not a Sim after the Sim is seated, for
  every Sim and every vehicle. Today's taxi ride with a plate already goes through this.
- `Vehicle.PutIn` hides the driver's right-hand object; `Vehicle.GetOut(Sim)` gives it back (`RestoreItemsInHand`).
- `GetVehicle` holds two empty `if (GetObjectInRightHand() != null && vehicle is Car) { }` blocks.

## 2. The rule

`CarryDrive.cs`, in `VlGetVehicleHook` before EA's body. For a Sim that is not an NPC, with a right-hand object that is
not a Sim, whose running interaction did not select a vehicle:

1. EA's own `GetOwnedAndUsableVehicle(lot, bAddPending: true, bAllowBikes: false, bIgnoreCanDrive: false, allowUFO)` is asked.
2. A `Car` it returns is used. EA's body is skipped for this call.
3. Anything else falls through to EA's body (a non-car answer has its pending mark cleared first).

Kept as EA has it:

- a carried baby or toddler: EA's taxi (the driver pose would hold the child at the wheel);
- bicycles, brooms and motorcycles: `bAllowBikes` is false. EA has a put-away step for bicycles only, so only cars are taken;
- NPCs, Sims with empty hands, and an interaction's own vehicle;
- which car is picked: EA's search and order, EA's driving-age test, EA's reservation rules.

No tuning value is read or changed. No route, lock or player order changes: the Sim goes where it was told, in its own car.

One switch, no `hh` twin: the rule can only apply to household Sims (EA's NPC branch already does this), so there is no
NPC side to split off.

No new hook. `VlGetVehicleHook` (VehicleLeaks.cs) is always installed. The celeblimoworld branch edits the same lines
of that hook; the two merge by keeping both blocks (carrydrive first, then the limo guard around EA's body):

<!-- docs-code: ok -->
```csharp
Vehicle v;
int cyd = CydBefore((Sim)(object)this, lot, allowUFO, out v);
if (cyd != 2)
{
    bool lmw = LmwEnter((Sim)(object)this), lmwDone = false;
    v = null;
    try { v = GetOrig(lot, allowUFO); lmwDone = true; }
    finally { if (lmw) v = LmwLeave(v, lmwDone); }
    if (cyd == 1) CydWould(v);
}
```

A merge that keeps only one side drops carrydrive silently (the counters still exist, the call is gone). The forced
repro reports that as `verdict: UNWIRED` (seen 29943 did not move while the Sim held the newspaper).

## 3. Counters

| Slot | Meaning |
|---|---|
| 29940 | own car used by a carrying household Sim (fixed) |
| 29941 | carrying household Sims given a hired car with the switch off (would) |
| 29942 | errors |
| 29943 | carrying household Sims seen at GetVehicle |
| 29944 | rule on, EA's search found no usable car (EA's taxi follows) |

29941 is an upper bound: EA's own-vehicle search is not run on the off path, because it marks the vehicle as pending.
29943 answers the lead's open question (how often a household Sim leaves with something in hand) in normal play.
29945-29949 spare. The slots were written by hand under the registry lock: the contributor counter range is full.

## 4. Proof

Forced repro `carrydrive-force` (agent step `carrydrive_force`), one call per arm:

- the active Sim, queue cleared; a usable own car (a `CarUsed1` lent to the inventory when the household has none);
- a `Newspaper` parented to the right-hand slot; EA's real `sim.GetVehicle(lot, false)`;
- off: a hired car, `would` 29941 up, verdict BROKEN. On: the own car, `fixed` 29940 up, verdict FIXED. Errors 0;
- everything is undone after each call.

Harness check: `Ts3Fixes.Fixes.CarryDriveCheck("run" | "result")`.

First run (2026-12-22, Bridgeport, local test merge of all open PR heads): off arm, two loads, EA gave a hired taxi
with seen, would, fixed and errors all 0; on arm not reached. The hook sits on the right method (`Sim.GetVehicle(Lot,
bool)`, the call the repro and `GetInVehicleRouteAction` make). The test merge had resolved the expected conflict in
`VlGetVehicleHook.GetHook` by taking celeblimoworld's side, so its package had no `CydBefore` call at all. Rerun on a
build that keeps both blocks (above).

Needs one game run before it is called proven: the repro shows the vehicle choice, a watched ride should confirm the
carried object is hidden in the car and back in hand on arrival, as it is in a taxi today.

## 5. Siblings checked

- `Sim.GetBoatForGetInBoatRouteAction` has the same `IsNPC || GetObjectInRightHand() == null` test for own boats. Not
  changed here: boats are another builder's area. Listed as a lead.
- `CarOwnable` and `BoatMultipleOccupancy` handle a carried Sim on their own; untouched.

## 6. Larger worlds

No world-size assumption: one test per GetVehicle call of a carrying household Sim.
