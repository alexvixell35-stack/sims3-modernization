# 12668. Two fixes that did not find the handler they should remove (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2379a). Sources `mods/ts3fixes/src/LotCallbacks80.cs` (docs/611), `TreasureSpawn74.cs` (docs/607), `PregMoodUnsub.cs`; checks `HandlerMissChecks.cs`. No new switch, no new counter, no tuning file changes, nothing in a save. Our own bugs, both switches are on by default. Mutation run: skipped.

## What was measured

Two trips to France and back, list by list (runs tl-trip5 and tl-trip6, a build with all handlers printed):

- A delegate made when the game starts (in our `Apply`) does not equal one made later for the same method. Only the `MethodInfo` object in it differs. `Delegate.Remove` and `==` on two `MethodInfo` objects then find nothing.
- Delegates made in play stay equal: after 190 seconds, 19 collections and two world changes. So the game's own `-=` works, this is only about things kept from the start. What replaces the object during the start is not known.
- `World.mOnPortalLocked_Delegate` held our door handler once at home, twice in France, three times back home, with `lotmgrcallbacks` on.

## What was wrong

| Switch | Fault | Effect |
|---|---|---|
| `lotmgrcallbacks` | For two of its six lists (`OnPortalLockedCallback`, `ObjectGroupSaving`) it asked the event to remove a delegate made at the start. Nothing was removed, but counted as removed | Every question of the route planner about a door was answered once more after each world load. The group save looked up its lot once more (read in code, not measured) |
| `tspawninvdup` | It compared `Delegate.Method` with a `MethodInfo` kept from the start. No copy was ever found | The fix did nothing: taking a tomb treasure fired its trigger two or three times |
| `pregmoodunsub` | The same comparison, but its `MethodInfo` is fetched later | Works today; changed so that it does not depend on that |

## The repair

- `lotmgrcallbacks` removes the entries of the list itself, and counts what is really gone.
- The other two compare `MethodHandle.Value`.

The rule for our code: never remove or look for a handler with something kept from `Apply`. Take the entry out of the list, or compare method handles.

## Looked at and left alone

`HtForget` and `NcForget` (build mode) are in their list twice, never more. The second call returns at once. `GameStates.TravelComplete` keeps the 515 treasures of France after the way home (`TreasureComponent.Dispose` skips the removal while a world closes). They hold 4 KB in all, measured with forced collections.

## Test

`lotmgrcallbacks-force` and `tspawninvdup-force` drive the live lists. The older `lotmgrcallbacks-check` and `tspawninvdup-check` only test a model and could not see this.

## Result (2026-12-31, runs solo-2379a and tl-trip8)

Sunset Valley, simler90's core installed. All checks passed, no errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `lotmgrcallbacks` | Forced: one more world load, copies of the door question | 2 | 1 |
| `lotmgrcallbacks` | Forced: the same for the group save | 2 | 1 |
| `tspawninvdup` | Forced: how often a treasure place hears that its treasure is taken, after the load, the arrival and one more step | 1, 2, 3 | 1, 1, 1 |

A real trip to France and back, both switches on, against the same trip before this repair:

| | Before | Now |
|---|---|---|
| Copies of the door question at home, in France, back home | 1, 2, 3 | 1, 1, 1 |
| Extra treasure handlers removed | not measured | 335 |

No treasure was picked up on the trip, so a trap or door that switches back was not seen in play.
