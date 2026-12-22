# 2120: EA's on-load repair of missing sit parts writes into a copy (sitpartrepair)

Status: built from code, default **ON** (EA-intent fix), **not yet run in game**. Switch `sitpartrepair`, tuning `kSitPartRepair`; one switch for the two siblings (bathtub, sittable fountain). Counters 28508-28510 (28511 spare, reservation `fixes-28508`, `kCounterSlots` 28512). Found by the 2026-12-22 value-semantics sweep (callers that write to the result of a copy-returning getter).

## 1. EA code [verified, decompiled]

- `Bathtub.OnLoad` and `FountainSittable.OnLoad` hold the same repair: when the object's `SittableComponent` has a part list with `Count == 0`, add the object's sit parts (`sittable.PartDataList.Add(part.Area, part)`; 2 parts for a tub, 6 for a fountain).
- `SittableComponent` is a `PartComponent<SitData>`. Its `new Dictionary<PartArea, T> PartDataList` getter builds a **new** dictionary from the stored `mPartDataList` on every read.
- So `Count` reads the stored list, but every `Add` fills a temporary copy. The stored list stays empty: the repair is a no-op on every load.
- The component's constructor also sets `part.Container = owner`. The repair skips that, and `PersistPostLoad`, which would set it, iterates the same copy.
- `Sit.Definition.Test` refuses a sittable whose part list is empty (`MultiSeatObject.CanSetTrap` too). A tub edge or fountain rim in that state can never be sat on.
- `ChairSectional` writes through the base class's `PartComponent.PartDataList` (the stored dictionary) and is fine.

## 2. What is not known

The code bug is certain. How often a save carries a sittable component with an empty part list is **not** known from code [inferred: EA wrote the repair for saves made before these objects had sit parts]. The hook counts every such object at load (28508 with the switch off, 28509 repaired), so normal runs show the rate. With no such object the fix does nothing.

## 3. Fix

`SitPartRepair.cs` swaps both `OnLoad` methods. Before EA's body, the hook checks EA's own condition on the stored list (`((PartComponent)sittable).PartDataList`). When it holds, it adds the object's own parts to the stored list and sets `Container`:

- bathtub: `GetSitData()`, EA's own method that `OnStartup` builds the component from (a `ShowerTub` overrides it, so each tub gets its own parts; EA's repair names the base fields);
- fountain: the six `sitPart0`..`sitPart5` fields, as EA's repair lists them.

EA's body then runs and finds the list filled. No tuning value changes. An error leaves EA's path.

Gameplay change: a tub or fountain that could not be sat on after a load can be sat on again. All Sims.

The hooks install only when `kSitPartRepair` is True at load. The runtime switch decides per call.

## 4. Counters

- 28508: objects loaded with an empty part list, switch off (EA's no-op kept).
- 28509: objects repaired.
- 28510: errors.

## 5. Checks

- Offline: `node tools/selftest/sitpartrepair/run.ts` (EA's condition, copy against stored list, wiring by source text, 7 mutants).
- Forced repro `sitpartrepair-force` (queue `tools/harness/queues/repro-sitpartrepair-1222.json`): the agent step `sitpartrepair_force` empties a free bathtub's stored part list, calls EA's `OnLoad()`, counts the stored parts and puts the original entries back, all in one call. Off: would 28508 up, 0 parts. On: fixed 28509 up, 2 parts. Errors 0. `kind: "fountain"` runs the same on a sittable fountain. Built, not yet run in game.

## 6. Unbounded worlds

The hook runs once per bathtub or sittable fountain at load, with one dictionary count each. It scales with the objects loaded, not with the world size.

## 7. Overlap

No NRaas, zoezoe or other third-party code was used. simler90's core mod does not replace `Bathtub`, `FountainSittable` or `PartComponent`.
