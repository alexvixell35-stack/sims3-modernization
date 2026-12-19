# 2146: a Plumbot's first lifetime wish never completes (`botltwdone`)

2026-12-19. ilspycmd (Sims3GameplaySystems 1.67) and the shipped game data, built, not run in game. Switches
`botltwdone` and `botltwdonehh`, both off. Counters 10800-10803 (block 10800-10849). Code:
`mods/ts3fixes/src/BotLtwDone.cs` and `BotLtwDoneCore.cs`. Self-check: `tools/selftest/botltwdone`. Repro:
`botltwdone-check`.

## Bug

- [verified, ilspycmd] `ActiveDreamNode.OnCompletion`, on a promised lifetime wish while the Sim has not completed one:
  sets `HasCompletedLifetimeWish`, calls `BuffManager.AddElement(Fulfilled, ...)` without checking the result, then
  calls `SetVeryFulfilledText` on `GetElement(Fulfilled)`. When the add was refused, that is null: the method throws
  before it removes the wish from its slot, fires the UI fulfil, gives the lifetime points, plays the popup, shows the
  lifetime-wish notice and sends `kPromisedDreamCompleted`. The exception also leaves the manager's update loop, so
  the other wishes completed in the same update are not finished either.
- [verified, ilspycmd] `BuffManager.AddBuff` refuses any buff to an `IsEP11Bot` Sim that has none of the buff's
  `NeededTraitList` traits. The list comes from the row's `NeededTraitForRobot`; an empty cell gives an empty list
  (`ParserFunctions.TryParseCommaSeparatedList`), which refuses every Plumbot.
- [verified, game data] The `Fulfilled` row of the shipped `Buffs` table (GameplayData.package; no delta package
  replaces it) has no `NeededTraitForRobot` cell. So a Plumbot is always refused Fulfilled.
- [verified, ilspycmd] EA meant Plumbots to get here: `HudModel.ShowLifetimeWishDialog` gives a bot with the Sentience
  Chip a lifetime wish, and `OnCompletion` has a bot branch for the lifetime-wish notice (trait chip 11).
- Result: a Plumbot that fulfils its lifetime wish gets a script error and no points; the wish stays in the lifetime
  slot. It can never be completed again or replaced (`HasCompletedLifetimeWish` is already set, so the store hides
  Change Lifetime Wish), and the Sim never gets the lifetime points for it.

## Fix (switch on)

Only for that case (promised lifetime wish, first one, the Sim is a Plumbot that EA's bot rule refuses Fulfilled):
before EA's body, the hook sets `HasCompletedLifetimeWish`, which EA was about to set anyway. EA's own body then takes
its regular-wish branch: the Fulfilled add fails quietly there, and the rest runs unchanged (slot, UI, points with
Wish Master, popup, event). After it, EA's lifetime-wish notice is shown under EA's own bot rule (trait chip 11, same
string). Not given: the very-fulfilled moodlet (EA's data refuses it to bots) and the lifetime sting (the regular
wish sting plays). Every other completion, and any exception in the hook's own check, runs EA's body unchanged.

Scope: lifetime wishes are only promised for household Sims, and the fix changes saved data (lifetime points, the
completion flag), so it needs `botltwdonehh` (`BotLtwDoneCore.Decide`, same rules as other `hh` pairs). Swapped only
when a switch is on at load (`ApplyTuned`). No save/load hook.

Counters: [10800] completed through the fix, [10801] exempt (household, `botltwdonehh` off), [10802] would (switches
off), [10803] errors.

## Overlap

NRaas Dreamer (`ActiveDreamNodeEx`) and StoryProgression (`ManagerSim`) carry the same unguarded call; with Dreamer
installed its replacement of the completion runs instead of EA's, and this hook does not reach it. No code taken from
either.

## Pre-mortem

- A future data change gives Fulfilled a robot trait: `BldRefused` reads the live table, so the bot then takes EA's
  path again.
- Other refusals (occult exclusion, a dying non-ghost) are not handled: the shipped row has no `DisallowedOccults`,
  and those cases were not found reachable; they keep EA's behaviour.
- The popup and audio say "wish", not "lifetime wish", for the fixed Plumbot completion.

## Check

`botltwdone-check` arms the switches and reads `Ts3Fixes.Fixes.BotLtwDoneCheck` back (hooks=1/1, errors=0). Live
case: a household Plumbot with the Sentience Chip and a promised lifetime wish, completed (e.g. `wish_complete`):
off, a script error from `OnCompletion`, `would` +1, no points; on (`botltwdonehh`), `done` +1, the slot clears and
the points are added.
