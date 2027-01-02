# 11802. Radio interviews, items put down for a spell, random remote viewing, pool bar light (2026-12-22)

Status: `convertputback` run in game 2 January 2027 (see the end), the others: see the pull request. Source `mods/ts3fixes/src/RadioWand.cs`, checks in `RadioWandChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Shipped values.** `ConductInterview`: `kRadioPersonalityBump` 9 ("received when interaction is completed without giving offense"), `kChanceOfTakingOffense` 15 ("Chance that interviewee will be offended by a question"), `kInterviewLoops` 4. None is changed.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `radiointerview` | on | 105060 / 105061 / 105062 | a good interview makes the radio station popular, a failed one does not |
| `convertputback` | on | 105063 / 105064 / 105065 | an item from the pocket goes back there when the conversion spell breaks off or fails |
| `remoteviewvalid` | on | 105066 / 105067 / 105068 | a random remote viewing looks at a Sim whom the menu would offer |
| `poolbarlight` | on | 105069 / 105070 / 105071 | the pool bar's light stays on after the bartender when it was on before him |

105072-105089 are spare.

## radiointerview

- Cause: the bump in popularity is given when the interview did NOT end well. The shipped comment on the value (9) says "Radio Personality bump received when interaction is completed without giving offense".
- When: The guest slaps the reporter, or the player cancels: popularity +9. Four good answers: nothing. The advertising money follows the popularity.
- Fix: the bump after a failed interview is left out, and the same bump (EA's number times EA's multiplier) is given after a good one. The news report and the advertisements of the same station are right and run unchanged.

## convertputback

- Cause: an item from the pocket is put down first. If the order is cancelled, something is in the way or the spell fails, the method ends and the item stays where it lies.
- When: A witch converts something from her inventory on a community lot and the spell fails or is cancelled: the item is left behind.
- Fix: when the spell has not succeeded, the item goes back into the pocket it came from, if it still lies on the same lot and nobody else uses it. A fish is put into a bowl for the spell: the fish itself goes back and the bowl made for the spell is removed. If the old fish is gone already, an equal one (kind, weight, angler, name) goes back in its place; if that cannot be made, the bowl goes back with the fish in it. If somebody has taken the fish out of the bowl meanwhile, nothing is given back, so that there are never two. A disaster (the spell goes badly wrong) uses the item up by EA's rule, a fish like anything else: nothing goes back. A spell that works runs as before. Nothing changes for an item that lay on the ground already.

## remoteviewvalid

- Cause: the random draw takes any Sim in the world, ten times at most, and then keeps the last one. The menu for a chosen Sim leaves out teens and younger, the dying and dead, and Sims on the same lot.
- When: Remote viewing of a random Sim "learns" something about a toddler, a child or somebody in the next room.
- Fix: if the Sim drawn is one the menu would not offer, another one is drawn among all Sims it would offer. The test is the one of the menu; pets that are grown up pass it there too. If there is nobody, EA's choice stays.

## poolbarlight

- Cause: a bartender turns the light on when he comes and always turns it off when he leaves.
- When: The player has turned the light on, a bartender comes and goes: it is off.
- Fix: the bar remembers that the light was on when the bartender came. When he leaves and nobody has turned it off, it stays on. After loading a save in the middle of a shift EA's rule holds once.

## Overlap

- `convertfishkeep` (pull request 1641, branch fix/witchspells, docs/6300) hooks the same method. When the put-down of a fish fails, whoever comes first puts the fish back, and the other then sees it in the pocket. When the bowl has been put down, `convertfishkeep` destroys the old fish. See the next section.
- `studyitemback` (branch fix/uniscience1222) already does the same for "Analyze" and the skeletons, so that lead needed nothing here.
- The missing base clean-up of the radio station is covered by `SibFix` in the mod.
- simler90's core mod changes only `PlaceInInventory` of the radio station and none of the hooked methods.

## Together with pull request 1641 (`convertfishkeep`), 2 January 2027

- The clash: a destroyed object still looks alive until the script gives way (`HasBeenDestroyed` stays false). If this hook ran around the other one, it put the dying fish into the pocket and removed the bowl with the living fish: the player lost both.
- Now the hook gives way once (`Simulator.Sleep(0)`) before it looks, only for a fish that got a bowl and only when both switches are on. Then it knows:
  - this hook runs around `convertfishkeep`: the old fish is gone, an equal one goes into the pocket, the bowl is removed. The fish in the bowl is no full replacement, since EA always makes it with the lowest weight and a random name;
  - this hook runs inside it: the old fish is alive and goes back itself; `convertfishkeep` then sees it in the pocket and does nothing.
- Leaving the bowl on the ground was the simpler way. It was not taken: on a community lot the fish would stay behind, which is what `convertputback` is for.
- A disaster uses up the fish in every case. Before, this hook looked at the old fish when the bowl was gone: alone or inside `convertfishkeep` the fish came back, around it not. Now it stops first. The sign is the puff of smoke of the spell (`mPoofEffect`), which a failed spell makes only in a disaster, or a bowl that is destroyed.
- Without pull request 1641 the switch name is unknown and reads as off: no wait, the old fish goes back itself as before.
- The other things the spell takes from the pocket (ingredients, seeds and plants, rocks, gems and metals, poisoned apples, terrariums) are put down themselves, without a copy. `convertfishkeep` acts on fish only, so nothing clashes there.
- One thing is lost in the first case: the note that a fish was born in a tank (text in its tooltip only).
- The case needs both pull requests in one build. Repro `convertputback-fish-force`; in a build with this pull request alone it shows the fish without `convertfishkeep`. In the build with both, `same fish False` with `convertfishkeep on True` in the on arm proves the clash path (the old fish destroyed, an equal one made); `same fish True` means that this hook ran inside the other. The repro does not cast a disaster. Not run in the game.

## Looked at and left alone

- "Sabotage failed" after a cancelled sabotage (science station, brain machine): true as it stands, the sabotage did fail.
- `SketchBook` and `StuffedAnimal`, the other users of the same put-down: right.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`; `convertputback-fish-force` is the same step with a fish. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

## Another save in the same session

The list of bars whose light was on before the bartender came is emptied when the world is left. Before, a bar noted in one game could keep its light on in another save loaded afterwards. Read in the code, not tried in the game.

## Run of 2 January 2027, multi-29n: together with the fixes it clashed with

Sunset Valley, off and on.

| A witch's spell on a heavy, named fish fails, build with #1641 | Off | On |
|---|---|---|
| Fish in the pocket | 0 | 1, with its weight |
| Bowls left on the ground | 1 | 0 |

The fish that came back was an equal new one ("same fish False"), so the clash itself was met and solved. The older test `convertputback-force` passed in the same game.
