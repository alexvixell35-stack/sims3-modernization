# 2315. Fixes that NRaas Traveler skips

Switch `travelertwins`, on by default. Code: `mods/ts3fixes/src/TravelerTwins.cs`.

## What the player sees

With NRaas Traveler installed, some of our fixes for trips and moves do nothing, although they are on. Example: a Sim has a birthday on a trip.
Back home the bed still belongs to the old body, so the Sim has no bed. `tripgrowbed` (docs/12248) repairs that, but not with Traveler.

## Cause

Traveler has its own copies of three game methods and calls those (`GameStatesEx`). A hook on the game's method is never reached.

| game method | fixes on it |
|---|---|
| `GameStates.PostTravelingFixUp` | `tripgrowbed`, the last step of `tripgrowpreg` |
| `GameStates.ReturnFromVacationWorld` | `packcamp`, `partytripend` (open pull requests) |
| `GameStates.MoveToNewWorld` | `moveboardpockets`, `moveroommate` (open pull request) |

## Fix

Traveler's call goes to the game's method, with all hooks on it. The innermost hook then runs Traveler's body instead of EA's. What Traveler
does stays the same, and the fixes around it run. A fix that is added to one of these methods later works with Traveler without extra code.

The innermost hook has to be put on first, so `ApplyTravelerTwins` stands among the first calls of `Fixes.Apply`. Traveler's own methods are
hooked with the other mod methods, as soon as the mod is loaded.

Traveler's way home does nothing while another family is played. In that case its body runs alone, without our fixes.

Without Traveler only the innermost hook is there, and it calls EA's body.

## Test

`travelertwins-trip`, Steam 1.67, Traveler 90 and simler90's core loaded. Two real trips to France in one game. Each time a young adult of the
household becomes an adult there and goes home.

| switch | the bed at home |
|---|---|
| off | belongs to a body that is gone |
| on | belongs to her |

Not tested: the other two methods with a fix on them. No fix in this branch sits on them; the fixes named above are in other pull requests.
Other game methods that Traveler copies are not routed this way.
