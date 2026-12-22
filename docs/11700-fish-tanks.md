# 11700. Fish tanks and fish bowls (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FishTankFixes.cs`, checks in `FishTankFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `tankstockfish` | on | 104000 / 104001 / 104002 | a fish of the player that no longer fits into the tank goes back to the Sim |
| `tankdeadhungry` | on | 104003 / 104004 / 104005 | a dead fish in the tank is not hungry and does not die again in place of a living one |
| `tankfeedonce` | on | 104006 / 104007 / 104008 | nobody feeds a tank by his own choice that is fed already, is not his, or is being fed |
| `feedallgoeson` | on | 104009 / 104010 / 104011 | "Feed All Fish" goes on after one container that cannot be reached |
| `bowldeadskip` | on | 104012 / 104013 / 104014 | feeding goes past a bowl with a dead fish, and an empty bowl calls nobody |
| `tankwatchend` | on | 104015 / 104016 / 104017 | the end of watching a tank does EA's shared clean-up too |

104018-104059 are spare.

## tankstockfish

- Cause: the Sim's fish is taken out of the inventory and the answer of the tank is not looked at. When the tank is full the fish is in no inventory and nowhere in the world.
- When: Four fish in the tank, two free places: the player picks "buy 2" and a fish of his own. The list counts "buy 2" as one of the two rows. The bought pair fills the tank, and the own fish, perhaps the Deathfish, is gone. The same when somebody else stocks the tank while this Sim walks to it. Shipped: `kMaximumNumberOfFish` 6, `kFishAvailableForPurchaseAmount` 2 ("The amount of fish that are usually bought at once").
- Fix: The Sim's own fish among the chosen ones are noted before EA's method. A fish that is afterwards neither in the tank nor in an inventory goes back to the Sim. EA charges bought fish only when they went in, so nothing else changes.

## tankdeadhungry

- Cause: a fish that starves stays marked as hungry. The three questions "is somebody hungry", "who starves next" and "who dies of the dirt" do not leave the dead out.
- When: After the first starved fish the same one "dies" again every three days (shipped `kIntervalToKillHungryFish` 4400 minutes) with the reactions of who watches, and the others can never starve. Everybody is called to feed at 7:00, 16:30 and 20:00 although all living fish are fed, and "Feed All Fish" stays on the menu.
- Fix: Before the tank is asked who is hungry or who starves next, "hungry" is taken off the dead fish; feeding never did that for them. This also repairs tanks in saves. When a filthy tank kills a fish and dead ones are in it, EA's random choice is made among the living, with EA's own `Kill`.

## tankfeedonce

- Cause: the test of "Feed" only asks whether there is a fish. EA's own test for fish bowls also asks whether they were fed, whose household it is and whether somebody is on the way.
- When: The call at feeding time reaches 32 m through all walls (shipped `PulseRadius` 32), so the whole family and the guests walk to the tank one after the other and pour food into it.
- Fix: The three questions of EA's test for bowls (`FeedAutonomously` in `FishBowlBase`) for a Sim's own choice only: something is hungry, the tank belongs to the household of the Sim, and nobody else is feeding this tank. An order of the player is not touched.

## feedallgoeson

- Cause: the order feeds the nearest hungry container, then the next one, and ends at the first that fails.
- When: One bowl stands behind a chair or somebody blocks the tank for a moment: all others stay hungry and the player does not hear of it.
- Fix: The same loop as EA's, each container tried once, nearest first. One that fails is passed over. The order ends at once when the player cancels it or something else stops the Sim. EA's message "all fed" appears only when all were fed.

## bowldeadskip

- Cause: the search for the next bowl does not ask whether the fish lives, and the test of the next action then refuses the dead one, so the round ends. The call at feeding time is started for a bowl without a living fish too; nobody can answer it, so nothing ever ends it.
- When: Three bowls on a shelf, the fish in the middle has died: the third one starves too. An empty bowl keeps asking every Sim near it for the rest of the time the lot is loaded.
- Fix: When EA's search returns a bowl with a dead fish, the nearest unfed one with a living fish is taken. The call at feeding time is not started for a bowl without a living fish.

## tankwatchend

- Cause: the clean-up of "Watch" takes the Sim off the tank's own list and leaves out the shared clean-up that every other action does.
- When: The Sim's head stays turned to the tank until the next action that looks at something. After a reset the Sim also stays on the tank's list of users, so "in use" never ends.
- Fix: After EA's `Cleanup` of "Watch" the shared one of its base class runs, as in all other actions.

## Overlap

- simler90's core mod changes none of the methods hooked here (docs/data/mod-method-diff.csv lists no FishTank, FishBowlBase or Fish method). The hooks run EA's body, or whatever body is installed, and look at the state it leaves, so nothing is corrected twice.
- #1717 (`containergiveback`) returns the contents of destroyed containers; it does not touch the tank.
- `lookatsback` (#1759) puts the head right after any action; `tankwatchend` gives this one action EA's own clean-up. Both can be on.

## Looked at and left alone

- Searched the whole tree for "taken out of an inventory, then put into something without looking at the answer": 46 places. Besides the tank only the cases for metals, gems, potions and insects and "add all books" of the shelf do it, and their inventories have no limit. Clean.
- `DigitalFishTank` makes its fish itself, has no hunger, and takes none from the Sim: clean.
- The two bought fish that find no place are created and never shown or paid for. EA makes them before it asks; they are only lost memory.
- "The list counts a pair as one row": the picker has no way to weigh rows. With the fish given back it does no harm.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
