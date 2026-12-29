# 12293: a cancelled clean, a visitor who leaves, a cancelled scratch

**Status:** built 2026-12-23; the three switches passed their forced tests in game on 2026-12-24, the sink on 2026-12-29. Source `mods/ts3fixes/src/DoneOnly.cs`, checks `DoneOnlyChecks.cs`,
repros `ForceDoneOnlyHandlers.cs`. No tuning value changes, no numbers of our own in the fixes except the one-tick look in `rabbitwoohoofx`
(below). Counters are would / fixed / errors. The hooks always go in at load and read their switch on each
call; with a switch off they run EA's own body and only count.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `cleanwishdone` | on | 116323 / 116324 / 116325 | a toilet or sink clean that was broken off does not fulfil the wish to clean it |
| `rabbitwoohoofx` | on | 116326 / 116327 / 116328 | a visitor who leaves a building does not switch off the WooHoo effect of a couple inside |
| `scratchwear` | on | 116329 / 116330 / 116331 | a scratch that was broken off does not wear the scratching post |

116332-116352 are spare.

## cleanwishdone

- Cause: `Toilet.Clean.Run` and `Sink.CleanSink.Run` send the event for the wishes "Clean Toilet" and "Clean Sink" at the end of the
  order, whether the loop finished or the Sim was called away. The wish is then paid for a toilet that is still dirty.
- Fix: each of the two `Run` methods is a copy of EA's body with only the line of the event changed. The event is sent when the clean
  finished (stage complete) or the object is clean after the loop (read right after EA's own stop of the cleaning). A time-out with the
  object still dirty sends nothing. Off: EA's body runs and a would-have-sent is counted.
- **Repaired 2026-12-29: with the switch on every clean of a sink failed at once** ("no body for Sink.RouteToSink", found in a long run with
  all open PRs together). Our copy looks up the sink's own `RouteToSink` with `Fixes.BodyOn`, which compared method objects. The game does not
  give the same object for a method kept since its start and for one looked up later, so the walk never found it. `BodyOn` now compares the
  method behind the object. In v0.3.7 only `wildlotskip` (off) used `BodyOn` that way.
- Order with `cleandefer`: our copy goes in before `cleandefer`'s hook on `Toilet.Clean.Run`, so that hook calls our body.
- **Lead, not built: the general wishes.** `CleanableComponent.CleanStop` sends `kCleanedObject` for every end of a clean, also a broken-off
  one. Shipped data listens to it: the wishes "Clean something" and "Clean $object", and a challenge of the set "Medical" ("Clean
  $Category", toilets, 5 times). So after this fix a cancelled clean of a toilet or sink still fulfils those two wishes. Fixing that
  needs a copy of `CleanStop`, and it would change the challenge too, which is outside "the wish" and whose players are not known (it
  came as a download). "Clean entire house" uses `kCleanedOrThrewAwayObject`, which `CleanStop` sends only for a clean object: fine.
  Other senders of `kCleanedObject` (litter box, bed, dishwasher, sink dishes and others) send it when the work is done; chocolate
  fountain, toy box and terrain were not read.
- Not searched: PRs without a local worktree for another hook on these methods. The shipped XML was searched in the extracted set only.

## rabbitwoohoofx

- Cause: the cleanup of a visit to a building (`VisitRabbitHoleBase<>.Cleanup`) always switches off the WooHoo effect of the building. When
  one Sim's visit is cleaned up (a reset, a cancel, a breaking-off) while a couple is WooHooing inside, the effect of the couple goes out.
- Fix: the 11 buildings' `TurnOffWooHooEffect` ask first. Only when the caller is such a cleanup, the effect is on, and a Sim in the use
  list of the building has a visit that is marked as WooHooing, the switch-off is held back. One tick later (`LoopTask`, `Sleep(0)`) the
  hook looks again: if nobody is WooHooing there any more it switches off, so no effect stays on for good. That one tick is our own
  choice, not an EA value. A normal end or a cancel of the couple does not come through that cleanup and stays as it is.
- The Sim whose visit is cleaned up may be one of the couple. On a reset EA leaves the visit as no longer current before the cleanup, so
  after a tick he does not count. The effect of a couple that is still inside stays and ends with their own end.
- The buildings: Arboretum, CityHall, EiffelTower, GypsyCaravan, Mausoleum, MilitaryBase, ScienceLab, ServoBotArena, StellarObservatory,
  Theatre, VaultOfAntiquity. The caravan's own WooHoo orders count as a couple.
- **Left out: the hotel tower (ResortTower).** Its switch-off only clears the field and stops no effect, so a hook changes nothing the
  player sees. A hook of another branch on it was seen (`towerpetals`).
- The EA types are generic, and our Patch cannot take generic types, so the cleanup itself is not hooked; the hook is on the
  non-generic overrides and tests the caller's frame.
- Off: the switch-off goes through; a would-have-held-back is counted in the later look.

## scratchwear

- Cause: `ScratchingPost.Scratch.Run` wears the post (`DecrementDurability`) after the loop, also when the cat was stopped.
- Fix: two hooks, no body copy and no state of ours. `DecrementDurability` waits while a Scratch is between its start and its end. The hook
  on `Run` calls EA's wear afterwards when `Run` returned true (the scratch ended its time). If the hook on `Run` is not in, the wear
  hook does nothing. The event of the scratch stays as it is.
- A save made during a scratch without our hook loses one wear: harmless.

## Saves

None of the three stores anything of its own; no static of ours holds a Sim, object or order (`sDnwPostIn` only says the hook is in).
A load in the middle of a clean: our copied `Run` bodies are in the table of `SavedStacks.cs` (read, with the precedent of another
copied `Run`); **a save test was not done.**

## Test

Repros `<switch>-force`, queues `force-<switch>-1223`; off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. A verdict "NOBUG" means the
setup did not give the case (for example the order never began). Both arms use the same Sims, object and place; undo with `keep` between the
arms and a plain undo at the end put everything back. A trigger starts a task and the repro polls `read` until it says done (at most 240 s).

- `cleanwishdone-force`: an NPC at home, a free toilet there made dirty, a real Clean order cancelled one Sim minute after it began, a
  listener on the toilet event for that Sim. Put back: the dirt level and the Sim's place; the Sim's needs are not. The sink has
  its own repro, below.
- `cleansinkdone-force`: the same with a sink (a kitchen sink first), and then a whole clean that is not cancelled: the sink must end
  clean and the event must be sent once, or neither arm gets a verdict.
  Ran 2026-12-29 (job solo-1984t): off BROKEN, on FIXED, errors 0; the whole clean ended with a clean sink, sent once, in both arms.
- `rabbitwoohoofx-force`: the first building with an effect (not the hotel tower, not the Eiffel tower). **The couple is staged, no
  real WooHoo**: a real visit is the current action of one NPC, the test sets "WooHooing" on it and puts him in the use list, and
  the cleanup of another NPC's visit that never ran is called. The off arm counts in the later look, so the repro waits a moment.
- `scratchwear-force`: a post from the catalog and a new cat near an NPC's lot centre, a real Scratch cancelled after one Sim minute,
  the wear read before and after. Both are removed at the end. Needs the pets pack.
- Not checked: that the save `Baseline-IP-Spring` has a building with an effect (the setup says so if not), and that the toilet Sim is
  allowed to clean (then "the order never began" is NOBUG, no false pass). The waiting times and the 1 Sim minute are our guesses.
