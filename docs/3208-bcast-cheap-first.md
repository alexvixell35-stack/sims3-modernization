# 3208: broadcaster pulse does cheap rejects before raycasts (bcastorder)

2026-12-22. Decompiled code only. Built, NOT RUN in game. Default ON. Counters 32880-32884 (block `fixes-32880`,
32885-32887 spare). Code: `mods/ts3fixes/src/BcastOrder.cs`, check `BcastOrderChecks.cs`, repro `bcastorder-force`,
queue `tools/harness/queues/force-bcastorder-1222.json`.

## Cause (lead C4)

`ReactionBroadcaster.GetInRadiusSims(pulseRadius)` runs on every fresh pulse of every broadcaster (`PulseSims` once the
previous set is used up). It first copies `SpeciesToEffect` into a new `List`. Then, for each Sim from the range query,
it evaluates the line-of-sight test (`Sim.CanSeeObject`: vision cone and `World.CanSeeObject`) and the could-see test
(`CouldSeeObject`: `World.CanSeeObject`) as plain statements [verified]. Only after both raycasts does it test:
- the broadcaster itself;
- the room-only test;
- `CanReact`;
- duplicates;
- `SittingInVehicle`;
- the distance.

So these Sims pay up to two raycasts for nothing:
- every Sim in another room of a room-only broadcaster (`AffectBroadcasterRoomOnly` defaults to true);
- every Sim that cannot react;
- the broadcasting Sim itself.

## Fix

The swap uses our own body for the base class. It keeps EA's range query, filters and insertion order (the query's).
The cheap tests run first and the raycasts last, and species is tested against the array with no copy. Every filter is
side-effect free (getters and raycasts), so the set and its order equal EA's.

**Chained to EA (`RadiusOrig`):**
- subclasses, such as `PoolRoomCheckBroadcaster`, which overrides `RoomCheck`;
- errors;
- the switch being off.

**AutOffload compatibility:** `AutOffload`'s `AutBcastHook` (autoffbcast, autoffbcastapply, autoffdry, bcposdry) also
swaps this method. `ApplyBcastOrder` is called right before `ApplyAutOffload`, so `AutBcastHook` wraps this swap and its
`RadiusOrig` gets the same set it got from EA. Its dry compare stays valid. The swap is installed always, in `Apply()` ahead of
`ApplyTuned` (where AutOffload installs), and the switch is read at run time (every 64 calls), so turning it off needs
no restart. It runs on the sim thread only.

## Not built

The exit-loop skip of lead C4 is not built. With `ReactOnRepeatedEntry=False`, every fresh scan calls the exit callback
again for every Sim ever pulsed that is now out of range. Skipping it needs a field in the persisted
`BroadcastTargetRecord` and changes how often exit callbacks (and exit interactions) run. That is a behaviour change in
saved data, so it is left for a separate, measured change.

## Switch and counters

| switch | tuning | default |
|---|---|---|
| `bcastorder` | `kBcastOrder` | ON (performance beyond EA; same set and order) |

| slot | counter |
|---|---|
| 32880 | bodies ours |
| 32881 | raycast pairs skipped |
| 32882 | would (switch off) |
| 32883 | chained (subclass) |
| 32884 | errors |

## Proof plan

The forced check builds a temporary base-class broadcaster on the active Sim:
- radius 30, room only, line of sight and could-see on, all pet species;
- a no-op enter callback;
- disposed afterwards.

It calls `GetInRadiusSims` 20 times with EA's body and 20 times with ours, times both, and compares the sets key by key
in order.

| arm | expected |
|---|---|
| off | `same set and order True ... BROKEN` |
| on | `same set and order True ... FIXED` (ours +20, skipped > 0) |

Not run in game yet.
