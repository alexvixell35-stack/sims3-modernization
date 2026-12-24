# Invisible helper objects that EA never removes (2026-12-23, built, NOT RUN)

Before a Sim walks to a free place, EA puts an invisible object ("jig") there: it finds and marks the spot. The order that made it removes it at its end. Two places fixed here never do. `HiddenHelpers.cs`, slots 117751-117756 (would / fixed / errors), both ON, read per call.

| switch | where | how often |
|---|---|---|
| `plannerwatchjig` | `AcademicBusinessPlanner.RouteToWatch` (University Life) gives the helper into `out var _`; `WatchPresentation` never learns of it | one per watcher; the presentation asks every Sim in range |
| `wormholejig` | `StasisChamber.WormholeSelf.Run` (Store) keeps it in a local variable only | one per jump |

**What the player notices:** nothing directly. The objects pile up on the lot and are saved. Each has a footprint that only a route with its own key may end in (`SocialJig.OnStartup`); that it gets in the way of other Sims is likely but not shown.

## Fix

- `plannerwatchjig`: at the end of the watch order, also after a cancel, a reset or a failed route, the helpers that name this Sim (`SocialJig.SimA`) are destroyed, as EA's TV does in its clean-up. Class, object key, no second Sim, no parent, not the second place of a social: all must fit.
- `wormholejig`: EA doesn't write the Sim's name into this helper. Our hook on `SocialJigOnePerson.RouteToJigA` does it, only while his running order is the wormhole; the end of the order removes the helper.
- What tells them apart: EA hides the model of the planner's helper and only sets the opacity of the wormhole's to 0. Each order removes only its own kind, and never one in use. Each removal has its own error guard, so one bad object doesn't keep the others.
- No static of ours lives over a yield, so a save in the middle of an order loses nothing.

## Old saves

- **Presentations:** after each load, from the first Sim minute on, a helper is removed if it names a Sim who stands with an empty queue and no running order, has a hidden model and is not in use. Every registration of a Sim found in EA's code is made for an order in his own queue, so such a helper has no user there. A script mod that registers an idle Sim with the same hidden object outside any order would lose it; none is known. A busy Sim's stays for now: asked again every 15 Sim minutes, up to 24 times (our own numbers); his next presentation takes it along too. A check in the load event itself left every helper (seen in game, 2026-12-24), most likely because no Sim stands in his posture yet at that point. A helper whose Sim is gone stays.
- **Wormhole:** old ones name nobody and look like the helpers of a ghost hunt or a pool edge in use. They stay.

## Read and not built

- **Lightning bolts of a meteor shower** (`MeteorShower.MeteorShowerLightningCallback`): the same kind of leftover, one per bolt. Already fixed by `stormjigleak` in #1730 on the same two methods; a second fix built here first was taken out again.
- **Teens or children alone through the time portal** (`TimePortal.PushArriveInteraction` would leave them invisible): not reachable. The shipped tuning allows Travel and Travel With to young adults and older only, in both directions, and the Sim who starts it always travels. The end of a trip that sends a family home by itself does not start a trip out of the future. If the only adult dies or is taken away there, nobody can use the portal, so no arrival happens either. A mod that lets teens travel would reach it.
- **A bought horse stays invisible when the buyer is reset** (`EquestrianCenter.BuyHorse`): in code nothing shows the horse then. But EA's order keeps the horse in a local variable; which horse it was could only be guessed from the family's newest. Resetting the horse shows it.
- **Regency cauldron** (`MagicCauldronRegency`, teleport potion): its menu test makes a helper on every look and never removes it. The test calls its base class in the middle, so there is no small hook for it.
- Other places a script listed (pool edge, platform, boat, lifeguard, ghost hunter, TV, instruments) remove or manage theirs, as far as read. Box stall, bug collector and photo jigs were not followed.

## Tests

`plannerwatchjig-force`, `wormholejig-force` (queue `hiddenhelpers-1223`): each counts only the helper objects of its own Sim, two steps after the end; off = BROKEN, on = FIXED. Controls: helpers of the same Sim in other use (visible, hidden, second place of a social) must outlive the order and the look after a load. `hiddenhelpers-saveload` (own queue): a leftover and a watcher over a real save and load; a watcher whose order lives on must still have his helper, and a watcher who is busy with something else gives UNCLEAR, no verdict. Wormhole: the map window is answered by the test, and without Store content the order breaks off after the walk.
