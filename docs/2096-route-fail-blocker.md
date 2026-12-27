# 2096: the route failure at the edge of a platform

Switch `routefailblocker` (`kRouteFailBlocker`, default on). File `RouteFailBlocker.cs`.

## What a player saw

A Sim was told to sleep in a bed that stands on a platform (a floor one step high). The Sim did not get on the platform and showed no route failure either. In the log every plan ends with `FailedBecauseNoPathToDestination`, blocker `Object 0x1ABAFF0A715F434F`, place `5.3,0.1,14.2`, while the Sim is at `390.7,12.5,270.7`. After the failed "Go Here" the Sim starts a walk of 21 m to the lot's entry.

## Why

- A failed plan names the footprint in the way: `RoutePlanResult.mBlockerObjectId` and `mBlockerLocation`.
- A footprint that blocks only some walkers is filed under its owner's id with all bits turned (docs/107 §3.1). `0x1ABAFF0A715F434F` turned is `0xE54500F58EA0BCB0`, an id of that save. #1033 found the same ids on the same kind of lot.
- Its place is counted from the lot's corner, not from the world's.
- `SimRoutingComponent.DoRouteFailureBehavior` [verified, decompiled] takes both as they are. No object has that id, so `GetRouteFailPath` falls back on the place. That point lies in the corner of the map, on the world lot. EA then takes the branch for "something on another lot is in the way": `Lot.PlanToLot`, a walk to the lot's entry, and only then `PlayRouteFailure`.
- An order given during that walk ends it with `ExitReason.CancelExternal`, and `ShouldPlayRouteFail` then says no: no reaction at all.

## Fix

Before EA's code reads the result: an id that no object has, but whose turned form is an object, is replaced by that object's id, and the place by that object's position. EA then does what it does for every other obstacle: a few steps towards it, then the route failure. Everything else is left alone, also an id that is unknown in both forms.

The route itself is not changed. A Sim who has no way onto the platform still has none.

Nothing is stored in the save. A failed route costs one or two object look-ups more, a good one nothing.

Counter: [63012] ids turned back.

## Test

Repro `routefailblocker-force` (Bridgeport, 2026-12-27): EA's own `DoRoute` with a failed plan whose blocker is a bed at home, given as in the log above. "Plain" is the control: the same bed with its own id and place.

| case | switch off | switch on |
|---|---|---|
| turned id | the Sim first walks to the lot's entry; route failure after 23 Sim minutes, 20.6 m from the bed: BROKEN | route failure after 1 Sim minute, 2.8 m from the bed: FIXED |
| plain id (control) | after 1 minute, 2.8 m | the same |
