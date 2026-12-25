# 12410: no wish about a Sim of an impossible age

Status 2026-12-25: decompiled, built, NOT RUN. Code: `mods/ts3fixes/src/WishTargetAge.cs`, called from `WlNode.TestHook` (`WishListenerFixes.cs`). Switch `wishtargetage`, default ON (EA bug). No tuning value and no wish tree changes.

A player got "Sing Karaoke With <baby>".

## Cause

`ActiveDreamNode.RunCheckFunction` tests the age of the wish's owner. Of the named Sim it tests only: not the owner, contactable, species, not dead. The age is left to each wish's check function:

- Every wish with `SocialCheckFunction` asks `ActionData.Test`, which knows the target ages. Fine, except for a Sim who has no body in town: then the age is skipped.
- Some test the age themselves (Play Catch, Play Tag, Invite Over, Start Snubbing, hot tub, stars).
- Others have no check function (karaoke, chess, slow dance, spells) or one that forgets an age. `CanGoOnDateCheckFunction` rejects a child but not a toddler or a baby.

The karaoke wish takes its Sim from "Meet" or "Be friends with" before it in the tree, and a toddler or a baby can be a friend.

## Rule

85 wishes by id (61 in the table by age, 24 through their social), 255 visible nodes in EA's trees.

| Ages the named Sim may have | Wishes | Source |
|---|---|---|
| child and older | karaoke, ranked chess, dominoes, horseshoes, Kubb, skating (2), water slide, treehouse play, photo booth, holo computer, styling, genie (2), calls (2), invited over by, invite to party | EA's test in that interaction |
| child and older | jam, flying disc, trampoline, ocean, Simfest duel, spell duel, be read to sleep by, do homework for me, "tell to" at a party (3) | our reading: the named Sim has to act himself; EA leaves it to that interaction's tuning |
| teen and older | training, slow dance, text, ping pong, UFO, spells (8), dates (6) | EA's test in the interaction; dates: EA's check without its gap |
| young adult and older | WooHoo in igloo, leaves, treehouse, tent, hay | EA's WooHoo social |
| teen | teach to drive, go to prom with | EA's test |
| child or teen | homework (3), tutor for school, see stop failing | only they have school and homework |
| toddler or child | read to sleep | EA's crib and bed tests |
| read from the loaded social data | 24 wishes a social fulfils without its own test (DNA sample, high five, serenades, spar, mind meld, ...), and every other wish for a social | `ActionData` |

"Have a great date" also keeps teens with teens, as EA's check does for the other dates.

## What happens to the wish

EA asks `ActiveDreamNode.Test` when it offers a wish and again every two hours for shown and promised ones. Only the answer "becomes active" is changed:

- **Too young**: `kBecomeActiveButNonVisible`, EA's own answer in its age tests. Not offered; a shown one goes at the retest. A wish with follow-ups stays in the tree unseen.
- **Too old**: `kThrowAway`.
- **Promised**: `kThrowAway`, as when the named Sim dies. The slot is freed. EA's other answer would leave it in the slot, because `CancelDream` does not touch promise slots.

EA retests in the home world only.

## Not covered

- Wishes about babies and toddlers (snuggle, teach, age up, have a child) have no rule here.
- "See <child> become a doctor", "graduate": possible later and meant as a hope. Left as they are.
- Possible with a baby or not settled by the code: portrait, photo, sculpture, favourite meal, perfect meal, name a star or drink, tricks, potions, alien boost and drain, heckle, clone, create a baby with, bring food or drink.
- Party guests: EA's rule that grown-ups invite children only of their own blood is not repeated.

## Our other fixes

None of them creates this case; it is in EA's code. The wish PRs #1080, #1462, #1463 and #1466 were searched for code that picks the named Sim or replaces the test: none does. `wishlikingempty` (docs/923) lets EA offer wishes with a liking condition that it never offered before, so it can raise the number of wishes that name a Sim. The other wish fixes in main (docs/923, docs/623) do not choose a named Sim.

## Proof

`TestHook_v036` keeps the released hook body for saves made inside it.

Queue `wishtargetage-1225`, repro `wishtargetage-force` (simulated). Counters 119871-119875: would, hidden, thrown away, promised, errors.
