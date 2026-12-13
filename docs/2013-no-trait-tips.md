# docs/2013: no trait tips (`notraittips`)

Player request (2026-12-13): an old save still shows notices like "Lydell is an Evil Sim, which means he gets Fiendishly Delighted when misfortune and tragedy strike nearby Sims. (Hover over any trait in the Simology panel to see more benefits.)". These are hints for a new player, and someone who installs this mod no longer needs them.

## What the game does [verified, decompiled `Sims3GameplaySystems`, EA 1.67 and simler90's core alike]

- `TraitTipsManager.ShowTraitTip(ulong traitID, Sim actor)` shows the tip of one trait when the actor is the active Sim, the trait is not in `sDisplayedTraitTips`, and `sTraitTipDisplay` has text for it. It then adds the trait to `sDisplayedTraitTips`.
- `sDisplayedTraitTips` is `[PersistableStatic(true)]`, so EA shows each trait's tip once per save. `sTraitTipDisplay` (the tip texts, filled from the trait data at start-up by `AddTraitTip`) is `[Persistable(false)]`.
- The counting overload `ShowTraitTip(ulong, Sim, TraitTipCounterIndex, int)` counts triggers in `sTraitTipTriggerCount` (40 kinds: evil slumbers, showers, meals cooked, ...) and calls the first one when the count is reached.
- So the tips do not repeat, but there are about 40 of them, and a long save keeps showing new ones as new traits and triggers come up.

## Fix

`NoTraitTips.cs` swaps `TraitTipsManager.ShowTraitTip(ulong, Sim)`. While `notraittips` is on, the hook returns at once: no notice, and the trait is **not** added to `sDisplayedTraitTips`. A save made with the switch on is the same as one where the tip never triggered, and switching it off brings EA's tips back. The counting overload still counts (EA's saved counters), then calls the swapped method. The switch is read on every call, no counters.

Default: **ON proposed**. It changes only what the player sees, nothing in the simulation or the save; the maintainers decide the release default.

## Check

Repro `notraittips-check` (Baseline-SV, one load, no rewind needed, because nothing random is involved):
1. After load, `sTraitTipDisplay` has the Natural Cook tip (`13271263770231522448`, the id FridgeShare.cs uses); otherwise the check is hollow.
2. The id is taken out of `sDisplayedTraitTips`.
3. On: `ShowTraitTip(id, selected Sim)`, then `HasTraitTipBeenDisplayed(id)` must be false.
4. Off: the same call, then it must be true (EA's notice shows).

Result: see the PR.

## Not covered

Other repeating notices (NPC party reminders that arrive hours late, and more): a survey is in progress, separate PRs.
