# 9902. Clogged toilets, late accidents, the sink for the hands and a Vegetarian's plate (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/EverydayNeeds.cs`, checks in `EverydayNeedsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

How EA does it:

- `Toilet.UseToilet.Definition.Test` is `return true`. `FlushToilet` on a clogged toilet adds a puddle every time. A urinal cannot break.
- `Motive.MotiveDistress` queues `BladderFailure` as not autonomous. EA's own neighbour is right: `BuffExhausted.PassOut` asks for its moodlet again before it runs.
- `Toilet.FindClosestSink`: nearest in the room, else nearest on the lot. Shipped chance to wash hands: Neat 100, others 0 (the 90 in the code is only a default).
- `EatHeldFood.Run`, the branch for a meal that ends early. Shipped bladder ranges: Has To Pee -61 to -90, Really Has To Pee -91 to -100.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `clogavoid` | on | 86040 / 86041 / 86042 | a Sim goes to a working toilet before a clogged one |
| `accidentrecheck` | on | 86043 / 86044 / 86045 | no accident for a Sim who made it to the toilet |
| `handsinkpick` | on | 86046 / 86047 / 86048 | hands are washed at a sink that works, is free and is near |
| `vegputdown` | on | 86049 / 86050 / 86051 | a Vegetarian who stops eating puts the plate down |

86052-86059 are spare.

## clogavoid

- Cause: EA never asks whether a toilet is clogged when a Sim chooses one by himself; shower, bath, sink and the all-in-one bathroom all refuse when broken.
- When: Every home with a second toilet and a clog in the near one. The family goes on using it, and every flush adds a puddle. The player sends them to the other one by hand.
- Fix: a Sim who chooses by himself does not take a clogged toilet while another one on the lot works that he may go to (the all-in-one bathroom counts). One in use counts too, because he can wait for it. With Really Has To Pee he may take the clogged one, unless a working one is free in the same room: better that than an accident. When nothing else works on the lot, he uses the clogged one as before. An order of the player is never touched. The store toilet (`UberToilet`) has the same fault and the same fix.

## accidentrecheck

- Cause: at -100 the accident is put into the queue; a Sim who sits down in that moment finishes on the toilet and has the accident afterwards, with a full bladder bar.
- When: The bar runs out while the Sim sits down or while the seat goes up. He gets up relieved and wets himself: a puddle, Embarrassed, and everybody reacts.
- Fix: EA tests every action in the queue again before it starts. The test of the accident asks about the bladder only for an action the Sim chose himself, which an accident never is. It is asked here too: when the bladder is in none of the ranges that give a moodlet, the waiting accident is dropped. A Terrified Sim may wet himself with any bladder; that is a scare and stays as EA has it.

## handsinkpick

- Cause: the sink after the toilet is the nearest one in the room, else on the lot in a straight line, whether or not it works, is in use, or is one floor up.
- When: Every Neat Sim after every visit (the shipped chance is 100 for Neat Sims and 0 for others). With a broken sink no hands are washed, although a second one stands beside it; a sink in the room above counts as three metres away.
- Fix: the sinks are taken in this order: the same room, then the same floor, then the lot, and in each of them a free one before one in use. A broken sink, and a sink in a locked room or in a room somebody uses in private, is left out. When no sink works, EA's pick stands and no hands are washed. Toilet, urinal and the store toilet all ask the same method.

## vegputdown

- Cause: when a meal ends early EA asks "a Vegetarian? then the meat check, else put the plate down", so a Vegetarian never puts it down.
- When: Cancel the meal of a Vegetarian who eats standing, or let something more important end it: he goes on with the plate in his hand.
- Fix: after the meat check EA's own "put down what you hold" follows, pushed the same way as for everybody else, when the plate is still in the hand and nothing puts it down already.

## Overlap

- `facilityplan` (docs/577) offers a Sim in a queue another toilet and leaves broken ones out; `clogavoid` acts before he chooses. `showershare` and `facilityplan` look for a waiting accident in the queue; they see the same.
- `sinkfree` (docs/686 section 40) picks a sink for dishes; no method is swapped by both.
- docs/data/mod-method-diff.csv: simler90's core mod replaces `EatHeldFood.Run`. `vegputdown` sits in the meat check that this method calls, not in the method itself, and does nothing when something puts the plate down already. It works with and without that mod, and a player with it sees the same. The other three methods are not replaced by it.

## Looked at and left alone

- Cats, dogs and horses: their accident uses the same action as an ordinary visit outdoors, so the test cannot tell the two apart. Left as it is.
- The chance to wash hands, and that others never do: EA's tuning.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
