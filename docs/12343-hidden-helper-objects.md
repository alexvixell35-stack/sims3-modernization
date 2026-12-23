# Invisible helper objects that EA never removes (2026-12-23, built, NOT RUN)

Before a Sim walks to a free place, EA puts an invisible object ("jig") there: it finds and marks the spot. The order that made it removes it at its end. Three places never do. `HiddenHelpers.cs`, slots 117751-117759 (would / fixed / errors), all ON, read per call.

| switch | where | how often |
|---|---|---|
| `plannerwatchjig` | `AcademicBusinessPlanner.RouteToWatch` (University Life) gives the helper into `out var _`; `WatchPresentation` never learns of it | one per watcher; the presentation asks every Sim in range |
| `wormholejig` | `StasisChamber.WormholeSelf.Run` (Store) keeps it in a local variable only | one per jump |
| `stormjig` | `MeteorShower.MeteorShowerLightningCallback` (Into the Future) uses it for one search | one per bolt |

**What the player notices:** nothing directly. The objects pile up on the lot and are saved. Each has a footprint that only a route with its own key may end in (`SocialJig.OnStartup`); that it gets in the way of other Sims is likely but not shown.

## Fix

- `plannerwatchjig`: at the end of the watch order, also after a cancel, a reset or a failed route, the helpers that name this Sim (`SocialJig.SimA`) are destroyed, as EA's TV does in its clean-up. Class, object key, no second Sim, no parent, not the second place of a social: all must fit.
- `wormholejig`: EA doesn't write the Sim's name into this helper. Our hook on `SocialJigOnePerson.RouteToJigA` does it, only while his running order is the wormhole; the end of the order removes the helper.
- `stormjig`: the helper goes right after the search. The two other callers of the same search remove theirs and are left alone.
- No static of ours lives over a yield, so a save in the middle of an order loses nothing.

## Old saves

- **Presentations:** once after each load a helper is removed if it names a Sim who stands with an empty queue. Every registration of a Sim found in EA's code is made for an order in his own queue, so such a helper has no user. A busy Sim's stays; his next presentation takes it along. A helper whose Sim is gone stays.
- **Wormhole and bolts:** old ones name nobody and look like the helpers of a ghost hunt or a pool edge in use. They stay.

## Read and not built

- **Teens or children alone through the time portal** (`TimePortal.PushArriveInteraction` would leave them invisible): not reachable. The shipped tuning allows Travel and Travel With to young adults and older only, in both directions, and the Sim who starts it always travels. The end of a trip that sends a family home by itself does not start a trip out of the future. If the only adult dies or is taken away there, nobody can use the portal, so no arrival happens either. A mod that lets teens travel would reach it.
- **A bought horse stays invisible when the buyer is reset** (`EquestrianCenter.BuyHorse`): in code nothing shows the horse then. But EA's order keeps the horse in a local variable; which horse it was could only be guessed from the family's newest. Resetting the horse shows it.
- **Regency cauldron** (`MagicCauldronRegency`, teleport potion): its menu test makes a helper on every look and never removes it. The test calls its base class in the middle, so there is no small hook for it.
- Other places a script listed (pool edge, platform, boat, lifeguard, ghost hunter, TV, instruments) remove or manage theirs, as far as read. Box stall, bug collector and photo jigs were not followed.

## Tests

`plannerwatchjig-force`, `stormjig-force`, `wormholejig-force` (queue `hiddenhelpers-1223`): each counts the helper objects before and after, off = BROKEN, on = FIXED, with a control. `hiddenhelpers-saveload` (own queue): a leftover and a watcher over a real save and load. Wormhole: the map window is answered by the test, and without Store content the order breaks off after the walk.
