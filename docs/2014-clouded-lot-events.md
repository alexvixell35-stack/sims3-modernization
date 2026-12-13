# 2014. Clouded lot events for other mods (`cloudedlotevents`)

2026-12-13, branch `feature/clouded-lot-events-1213` (base: preview `31018a672`). Built; in-game check `cloudedlotevents-check` (queue `cev-1213a`).

## Why

Clouding creates a lot's objects after the world load (born lots) and removes them again later (re-cloud). A third-party
script mod only sees objects vanish and new ones appear. `CloudedModPlaced.cs` (docs/376 §11.12) already shows paged-in
objects to `World.OnObjectPlacedInLot` subscribers. A mod that keeps its own object list, or adds its interactions in a
world-load walk, has no way to learn that a lot went out or came back [inferred from the mod audit of 2026-12-13: about 45 of
one player's script mods walk objects only at world load].

Other lazy-load projects hit the same gap. Luanti has load hooks but no unload hook: its mods leak position caches, and the
request has been open since 2020 (luanti-org/luanti#10292) [verified on that issue page].

## What it adds (`CloudedLotEvents.cs`)

Public static class `Ts3Fixes.CloudedLots`:

| Member | When |
|---|---|
| `event Action<ulong> LotPagedOut` | a re-cloud drop ended clean (`RcSliceEnd`, success path); the lot's objects are gone |
| `event Action<ulong> LotPagedIn` | a page-in check finished (`CbFinish`, born and re-clouded lots alike); the objects are back and initialised, before `CloudedModPlaced` hands them out |
| `bool IsClouded(ulong lotId)` | true while the lot is out, paging in (`CbNotDone`) or being dropped (`RcSlicing`) |

- Both events are queued and raised on the next clouded tick (`LeStep`, before `MpStep`), outside the page-in check and the drop.
- Each handler runs in its own try/catch. A throw is logged (`first-throw=`) and never passed on.
- There is no "about to page out" event, on purpose. A handler that changed a frozen lot inside the drop would break its
  census (docs/399). Teardown callbacks that re-enter a loader are a known failure class (PaperMC/Paper#8947) [verified on that issue page].
- A failed drop raises nothing: the lot stays in.
- Memory only, nothing saved, no save format change. No Sim and no object is touched. Household rules are unaffected.
- Cost with no subscriber: one list add per page-in or drop, and no log line.

A mod binds by reflection, so it needs no reference to Ts3Fixes:

```csharp
Type t = Type.GetType("Ts3Fixes.CloudedLots, Ts3Fixes");
if (t != null) t.GetEvent("LotPagedIn").AddEventHandler(null, new Action<ulong>(OnLotIn));
```

Switch `cloudedlotevents` (`kCloudedLotEvents`, default ON as a clouding feature, needs `cloudedborn`). Off: nothing is queued and the events never fire.

Log line (only when a mod subscribed): `cloudedlotevents: paged-in|paged-out lot=0x.. handlers=N throws=T ms=X [first-throw=Type.Method: Exception]`.

## Check

Repro `cloudedlotevents-check`. It runs Sunset Valley twice (the second load is a born game) and uses the same re-cloud steps as `recloud-sv-move`.

1. `CloudedLotEventsCheck("arm")` subscribes two counting handlers before the born fill starts.
2. The born fill pages lots in: `in` grows.
3. A re-cloud drop, then `recloud-in`: `out` >= 1, then `in` grows again.
4. `bad=0` checks that `IsClouded` agrees with every event: an event for a lot that went out sees the lot out, and one for a lot that came back sees it in.

Not covered: no counters (the contributor counter ranges are full). Proof is by the check op's counts and the log lines.
