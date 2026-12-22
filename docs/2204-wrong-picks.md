# 2204. Two EA picks take any Sim on the lot: the hug potion partner and the window shooer (hugpotionpartner, peepshoopick, 2026-12-22)

Status: built from code, NOT RUN in game. Switches `hugpotionpartner` (tuning `kHugPotionPartner`) and `peepshoopick`
(tuning `kPeepShooPick`), both default ON because they restore EA's intended behavior. Source
`mods/ts3fixes/src/WrongPicks.cs`, check `Fixes.WrongPicksCheck run|result` (`WrongPicksChecks.cs`). Counters 29672-29679.

## What EA's code does

### Hug potion partner (store cauldron)

- [verified, decompiled `Sims3.Store.Objects.MagicCauldronRegency.CurioslyCompulsiveStore.BuffInstanceCurioslyCompulsive.PotionCallback`]
  the Warm Fuzzy potion repeats a callback (skipped while the drinker sleeps or works) that draws the hug partner at random
  from `Queries.GetObjects<Sim>(drinker.LotCurrent)`: every Sim on the lot, the drinker included, pets, babies and
  toddlers. The only guard is "more than one Sim on the lot". The drinker is then pushed EA's `"Friendly Hug"` social on
  the drawn Sim, and the drawn Sim is pushed the cauldron's `CauldronWaitForHug` (it waits up to an hour for the hug).
- [verified, EA's social data for `Friendly Hug`] the social takes a human child or older on both sides (`AGE x` and `y`
  = C, T, Y, A, E).
- So a draw of the drinker (it queues a hug on itself and waits for it), a pet, a baby or a toddler cannot give the hug,
  and the drawn Sim stands waiting for an hour.

### Window shooer

- [verified, decompiled `Windows.LookInWindow.Run`] a Sim peeping through a window may be shooed
  (`kProbabilityOfSomeoneShooingAway`, 0.75). EA checks that the window's lot has a household, then pushes
  `RunTowardsPeepingSimAndShooAway` at user-directed priority on `list[0]` of `Lot.GetSims()` (every Sim on the lot, the
  peeper taken out): whoever is first, a guest, the maid, a toddler, a baby or a pet.
- [verified] the tunable's own comment says the shooer is "a sim (from the intruded household)"; the shoo plays an
  adult-rig animation (`a_neutral_shoo_x`, teen and older); the shoo's `Definition.Test` answers true for anyone, so
  nothing filters the pick. `RunTowardsPeepingSimAndShooAway` is private and only `LookInWindow` pushes it.

## Fix

Two method-body swaps with original stubs, each installed only when its switch is on at load:

- `hugpotionpartner`, `BuffInstanceCurioslyCompulsive.PotionCallback`: for a Warm Fuzzy callback that reaches EA's draw
  (drinker awake, not at work, on a lot with more than one Sim), the draw takes only humans child or older other than
  the drinker. EA's random pick (`RandomUtil`), EA's two pushes (same definitions, priorities and flags) and EA's 30 %
  notice (EA's `LocalizeString`, reflection) follow. With nobody left, nobody is pushed. Every other potion runs EA's body.
- `peepshoopick`, `Windows.RunTowardsPeepingSimAndShooAway.Definition.Test` (reached when EA queues the push, the queue
  tests what it adds): a Sim who is not a human teen or older member of the lot's household (on the lot, not the peeper),
  or a sleeping member while an awake one is there, is refused; the same interaction (EA's priority and flags) is pushed
  on the awake teen-or-older member nearest the peeper. With no such member nobody comes (EA's own path when the lot
  holds nobody else). A refused Sim never had the push queued, so nothing it was doing is cut. Our own push re-enters the
  Test once and passes.

- No EA tuning value changes. No player order is blocked or redirected: both pushes are EA's script pushes, only the Sim
  they go to changes. The shoo may now go to a played household Sim, as EA's own pick could and as EA's comment says.
- Applies to every Sim: who gets a pushed interaction is not a route, teleport, fake or save change.
- With the runtime switch off after load the hooks only count the case and keep EA's pick.
- Choice beyond EA's code, kept small: among household members an awake one is preferred over a sleeper, and the nearest
  to the peeper is taken (EA's `list[0]` had no order). A sleeping member is still refused only when an awake one exists.

## Counters

| slot | meaning |
|---|---|
| 29672 | hug would: a Warm Fuzzy draw holding the drinker or a Sim the hug refuses, runtime switch off (EA's draw; the drinker is always in EA's list, so every draw counts) |
| 29673 | hug draws made from the filtered list (switch on) |
| 29674 | of 29673, nobody left (nobody pushed) |
| 29675 | shoo would: a shooer this rule refuses, runtime switch off (EA's pick kept) |
| 29676 | shooer replaced (refused, a household member pushed) |
| 29677 | shooer refused with nobody to push |
| 29678 | errors |
| 29679 | spare |

## Forced repro

`wrongpicks-force` (tools/harness/repros.json), queue `tools/harness/queues/force-wrongpicks-1222.json`, agent step
`wrongpicks_force` (`ForceWrongPicksHandlers.cs`). No cauldron and no peeping is needed:

- setup: the active Sim (A, awake, on its home lot) and two new Sims of a non-active household made on A's lot (as
  `spawn_sims` makes them; `remove_sims` takes them away): S (a guest) and P (the peeper). The trigger refuses to run
  when S is not on A's lot (gate).
- trigger: a new `BuffInstanceCurioslyCompulsive` with A and Warm Fuzzy, EA's `PotionCallback` called by reflection; then
  EA's exact push from `LookInWindow.Run` with S as `list[0]`: the shoo of P added to S's queue at user-directed
  priority. The step records who holds `CauldronWaitForHug` right after the callback, before the shoo push, and then
  who holds the shoo. Order matters: the shoo is user-directed, and EA's `InteractionQueue.RemoveLowerPriorityInteractions`
  drops a lower-priority wait at once when the shoo lands on the hug partner. With `peepshoopick` on, the shoo goes to the
  nearest household member, who can be the partner the hug drew. The first run (2026-12-22) read the partner after the
  shoo and saw "partner none" in the on arm for that reason (hug fixed +1, errors 0); the fix's push was there.
- off arm (both switches off at runtime): `verdict: BROKEN`, hug would 29672 and shoo would 29675 up, the shoo stays on S.
- on arm: `verdict: FIXED`, hug fixed 29673 up and nobody-left 29674 not, with a human child-or-older partner other than A, shooer replaced 29676 up
  and the shoo held by a teen-or-older member of A's household.
- errors 29678 stay 0; the queue also requires the `settings on` line to name both tunings.

Not covered: the off arm's random draw may still pick a valid Sim, so the off arm proves the counter, not a visible wrong
hug; 29672 against 29674 in normal play shows how often the draw had a bad candidate.

## Overlap

- No other ts3fixes switch swaps either method. docs/data/mod-method-diff.csv lists neither (simler90's core mod does
  not patch them as far as that list shows).

## Larger worlds

One lot scan per Warm Fuzzy callback (every few Sim minutes while the buff lasts); one household scan per shoo push.
