# 12668. Two fixes that did not find the handler they should remove (2026-12-31)

Status: built from code, NOT RUN in game. Sources `mods/ts3fixes/src/LotCallbacks80.cs` (docs/611), `TreasureSpawn74.cs` (docs/607), `PregMoodUnsub.cs`; checks `HandlerMissChecks.cs`. No new switch, no new counter, no tuning file changes, nothing in a save. Our own bugs, both switches are on by default. Mutation run: skipped.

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
