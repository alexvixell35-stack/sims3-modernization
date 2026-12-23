# 6900. Alchemy: elixirs, station, clone and elixir shop (eight switches, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SnAlchemy.cs`, checks in `SnAlchemyChecks.cs`. Each fix has its own
switch, all ON: they repair EA bugs or finish what EA's own code does next to them. Swaps are installed, with original stubs, only when
on at load. No tuning value changes. All code claims are [verified, decompiled]; in-game effects are inferred from the code.

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `potionreset` | `kPotionReset` | 58000 / 58001 / 58002 |
| `elixirwhy` | `kElixirWhy` | 58003 / 58004 / 58005 |
| `spikecredit` | `kSpikeCredit` | 58006 / 58007 / 58008 |
| `alchsharexp` | `kAlchShareXp` | 58009 / 58010 / 58011 |
| `cloneopposite` | `kCloneOpposite` | 58012 / 58013 / 58014 |
| `masteralchbook` | `kMasterAlchBook` | 58015 / 58016 / 58017 |
| `alchspawnerfail` | `kAlchSpawnerFail` | 58018 / 58019 / 58020 |
| `alchcandlekeep` | `kAlchCandleKeep` | 58021 / 58022 / 58023 |

58024-58029 are spare.

## potionreset

Drink, Throw, Throw at Sim and Mix into Drink take the elixir out of the inventory (or move it out of the world) first and destroy it on
their last line. A reset in between leaves an object nobody can reach, and the elixir is gone. Mixing also leaves the new glass behind.
EA's later `BlowDewBubble.Cleanup` has the right rule: used means destroyed, otherwise back into the inventory. Fix: the same rule after a
cut-off run. "Used" is noted at EA's call to the consumption effect. Mixing runs EA's steps in our body, because the glass is a local.
docs/2170 (`invusereturn`) listed these methods as "used up by design" and does not hook them.

## elixirwhy

`CanSimConsumeAlchemyRecipe` calls the recipe's test function by reflection with a tooltip argument and never reads it back, and both
tests use the overload without a tooltip. The player only sees "cannot drink this". Fix: on a refusal the test function is asked again and
its reason replaces the general text. A text that is missing in the game's string tables is not used. Five of EA's keys are misspelled;
`lockeyremap` (docs/2202) repairs those, so the pregnant, too-young, vacation and recently-used texts need both fixes.

## spikecredit

For a mixed drink the drinker is both Actor and Target. `DoDrinkBehavior` credits zombies and healings to the elixir's maker in that case,
but "Sims cured", "turned supernatural" and the two events that wishes ("Turn Sim into ...", "Cure N Sims") listen for go to the drinker.
Fix: the maker gets them too. The drinker keeps what EA gives.

## alchsharexp

`OnDailyAlarm` shares each sold elixir's value between the household's self-employed alchemists, then `NotifySellBase` leads to
`AlchemyPotion.SoldFor`, which pays the maker the full value again. Both go to the same career XP and earnings; no other self-employed
career gets a share. Fix: the maker's second payment (`Skill.UpdateXpForEarningMoney`) is reduced by the share, so one sale counts once. The other household members keep
EA's share. This lowers a self-employed alchemist's career XP to what the sale is worth.

## cloneopposite

`MakeOpposite` removes a trait and adds a random conflicting one, ignoring that `AddElement` can refuse it (it clashes with another trait,
is hidden or does not fit). The clone then has fewer traits. `MakeOppositeDuringGameplay` puts the old trait back. Fix: another opposite
is tried, then the old trait returns. The trait itself is never picked as its own opposite. EA's age and occult tests from `RandomizeTraitsDuringGameplay` are asked too.

## masteralchbook, alchspawnerfail, alchcandlekeep

- `LearnARecipe` (books) does not check the challenges, research does. The last recipe from a book announces nothing until the next elixir.
- `CreateAndPlaceSpawner` ignores a failed placement. The insect and gem spawners stay outside the world, count for no lot, and every
  research session makes two more. The bot station has the same method. Fix: destroy it. The next session tries again.
  The first game run destroyed it and counted an error: `HasBeenDestroyed` is still false right after `Destroy()`, the simulator drops
  the object later. The counter is set by a task that waits for that (also in `potionreset`). Not yet run in game again.
- `Cleanup` of research and mixing puts out the station's candles and bubbles even when that Sim never arrived. Fix: not while somebody
  else uses the station, nor while the same Sim works there on an earlier order and only a waiting one is cancelled (this second case is
  not in the forced repro).

## Checked and not built

| Lead | Result |
|---|---|
| Stopped effects without a dispose (cauldron bubble and about 25 siblings) | False. `VisualEffect` has a finalizer that stops and destroys the native effect; `FinalizerTask` runs it. |
| Mix dialog searches both inventories for each recipe line | Not built. It is a one-time cost when the player opens the dialog, and `alchemyreserve` (docs/3700) changes what each search may return. |
| Clone placed inside the Sim when no place is found | Not a fault of that size: the clone stands on the jig's second slot, beside the Sim. |
| Alchemic Mastery opportunities | Clean: requirements, items, chain and reward read in the XML and in code. |

## Works with

- `alchemyreserve` (docs/3700) swaps the finder and the dialog, not these methods. `lockeyremap` supplies five of the texts.
- `salecredit` (docs/5900) replaces `AlchemyPotion.SoldFor`. `alchsharexp` does not touch that method and works with it.
- `traitoppositeself` (docs/2021) also replaces `MakeOpposite`. Install `cloneopposite` after it: its body has that rule too, and the hook
  that goes in last is the one that runs.

## What "fixed" counts

`fixed` goes up only after the hook has read the changed state back. When it is not there, `errors` goes up instead. Read back: the elixir is in the inventory or
destroyed, no trait slot was lost, EA's test announced the challenge, the spawner is gone. **Only tried:** `spikecredit` counts once both
skill calls and events went out; who hears an event cannot be read there. `elixirwhy`, `alchsharexp` and `alchcandlekeep` change an answer
or a number the hook hands on itself, so there is nothing to read back.

Repaired with this (2026-12-22): `potionreset` gave an NPC's elixir back with `Inventory.TryToAdd`. For an NPC that call destroys the
object and still returns true. It now uses EA's `TryToAddTemporary`, which keeps it.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force` (`ForceSnAlchemyHandlers.cs`). Off
must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `undo` takes every test change back.

Repro built, not yet run in game.
