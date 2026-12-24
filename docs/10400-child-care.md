# 10400. Daily life with babies and toddlers (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ChildCare.cs` and `ToddlerBed.cs` (`floortocrib`), checks in `...Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `infantexitfair` | on | 91000 / 91001 / 91002 | a baby or toddler ends what an adult chose himself only when that adult can do something for it now |
| `letthemsleep` | on | 91003 / 91004 / 91005 | nobody plays with, teaches or reads to a sleeping baby or toddler by free will |
| `servefoodhungry` | on | 91006 / 91007 / 91008 | food is served at the high chair by how hungry the toddler is |
| `cribchoice` | on | 91009 / 91010 / 91011 | the crib or high chair: a free one nobody is heading for first, the same floor first, and the next one when the way fails |
| `toddlerbookgone` | on | 91012 / 91013 / 91014 | reading to a toddler ends when somebody else took the book |
| `nokidsfast` | on | 91015 / 91016 / 91017 | a Sim without small children is told so without building a list |
| `floortocrib` | on | 91020 / 91021 / 91022 | a toddler asleep on the floor at home is carried to a free crib and sleeps on there |

91018 and 91019 are the shadow count of `nokidsfast`. 91023-91059 are spare.

## infantexitfair

- Cause: EA ends a self-chosen activity from Hygiene -60 on so that the Sim goes and helps, but its own score for a diaper change stays 0 until Hygiene is below -98.
- When: A potty-trained toddler is between the two marks for about eight hours. While it is awake, everybody who turns on the TV or takes a book by free will stops at once, picks something else and stops again.
- Fix: when a diaper change is the only thing the child could need, EA's answer counts only once EA's own score for changing the diaper is above 0. Hunger, loneliness and a crying child call the adults exactly as in EA's game, and so does a full diaper. A Plumbot without the Robo-Nanny Chip, whom EA lets do nothing for small children, is not called at all. EA's marks (-60, -98) are read, never changed.

## letthemsleep

- Cause: EA refuses these by free will while the child sleeps on an order of the player (the order ranks higher). A child that fell asleep by itself sleeps with the lowest priority, and there EA refuses a social only when the two already stand together; picking the child up or taking it out of the crib comes before that and does not ask.
- When: A Family-Oriented parent takes the sleeping toddler out of the crib to teach it to talk. When the sleep ranks higher the parent stands at the crib for half an hour and gives up.
- Fix: an adult's own choice no longer includes these while the child sleeps: cuddle, play, tickle, toss in the air, the claw, teach to talk, teach to walk, steal candy, the hug and peek-a-boo of children, and reading from the bookcase (which takes the nearest toddler that is awake). If the child falls asleep while the adult is on the way, the adult leaves it in the crib. Putting a sleeping child into a crib, care, going home with the child, fire, and every order of the player stay as they are.

## servefoodhungry

- Cause: the score of "Serve Food" takes its target for a Sim; it is the high chair, so the answer is always 1.
- When: With a food processor and a finished meal in the house a full toddler is served again and again, throws the food and dirties the chair; a very hungry one scores no higher than a full one.
- Fix: for a target that is a high chair EA's own function for the chair is asked, the one the two other ways of feeding there use. A full toddler is not served, a hungry one as eagerly as with baby food.

## cribchoice

- Cause: the nearest free crib or chair in a straight line is taken; floors, locked doors and other Sims on their way do not count, and one failed walk ends the action.
- When: Two parents with twins go to the same crib, and the second one stands there with the baby in the arms.
- Fix: among the free ones, those that no other Sim has in his queue come first, then the same floor, then EA's distance. When the Sim cannot get there he tries the next one, once. With one crib nothing changes. A crib or chair the player clicked himself stays as ordered; for the order "Put in Crib" on the child EA picks the crib, so the better one is taken there too.

## toddlerbookgone

- Cause: when the book cannot be taken out EA ends the action but goes on with the next line.
- When: Two Sims are told to read the same book: the second one pulls it out of the hands of the first.
- Fix: the Sim waits for the bookcase as in EA's game, then looks whether the picked book is still there; if not, the action ends. A Sim's own choice picks the book at the shelf, so it is not affected.

## nokidsfast

- Cause: at every step of every self-chosen activity EA builds a list of the small children a Sim is responsible for, for townies without children too.
- When: All Sims who do something for fun, all the time.
- Fix: a Sim who has no small child of his own, none in the household, no childcare job and no part in a daycare gets one shared empty list. For everybody else EA's method runs. The answer is the same; the repro compares each quick answer with EA's list for the whole town (counters 91018 same, 91019 different). The gain is not measured. Expect little: the quick look goes over the same few relatives, and saves the new list and the slower loops.

## floortocrib

- Cause: EA lets adults carry a sleeping baby to a free crib, but its score for a sleeping toddler is 0 (a little more only when the adult himself is tired), and the code that picks a toddler up refuses to touch a sleeping one unless the player orders it.
- When: A toddler that is completely exhausted lies down where it stands and sleeps there all night, next to an empty crib.
- Fix: such a toddler gets the score EA gives a baby (1), so adults and teens of the household who are free may choose to put it to bed. "Free" means: awake, no order of the player in the queue, no need that EA calls urgent, no child in the arms. It counts only at home, not on a trip, for a toddler that went to sleep on the floor by itself and is not very hungry.

  The Sim first looks for a free crib with a way to it and then walks to the toddler. Only when he stands there is it picked up, and it is awake while he carries it, as in EA's game with a baby. If no crib is free or there is no way to one, nobody touches it. There is one try per sleep.

  In the crib EA puts a child to sleep only when it is still tired, and one that has slept a while on the floor is not. It gets the same sleep there from this fix (EA's action, EA's priority), so it always sleeps on. If somebody takes the crib in the meantime, `cribchoice` leads to the next one; without one the toddler stays awake in the Sim's arms, as in EA's game.

  `floortocrib-force` is SIMULATED: it asks EA's score and EA's refusal of the pick-up directly, with a real toddler asleep on the floor and a rested
  adult beside it. The walk, the carrying and the sleep in the crib are not measured by it.

## Overlap

- `babyoneclaim` (docs/9600, `fix/babynights1222`) hooks `Motives.IsSimLeavingInfantUnattended` as `infantexitfair` does. Both only turn a "yes" into a "no", each for its own reason, so they work alone, together and in any order. `infantexitpair-force` asks the same three questions with all four switch settings.
- `babyneedfirst` (same branch) hooks the curve that `infantexitfair` and `servefoodhungry` read. It changes babies on the floor only from a score above 0 to 1, so "is there a score at all" stays the same.
- `floortocrib` and `babyneedfirst` hook the same score, `floortocrib` and `cribchoice` the same two actions on the way to the crib. The first pair acts on toddlers asleep and babies awake; of the second pair `floortocrib` lies outside and names the crib it has checked. With `babyoneclaim` only one Sim goes; without it a second one may walk along for nothing.
- simler90's core mod rewrites `Sim.get_BabiesAndToddlersIAmCurrentlyResponsibleFor` (same calls, other branches) and skips children in `Motives.FunExitCheck`. With `nokidsfast` its version still answers for every Sim who has a small child. None of the other methods is replaced there.

## More to measure

Three more repros: `infantexitpair-force` (see Overlap) and `cribnext-force` (simulated: a crib is picked, the way there counts as failed, nobody walks; off: nothing follows, on: the way to the other crib is queued; that EA ends the action after one failed way is read in its code), `floorstay-force` (on only: all cribs in use, then no way to any crib; the toddler must still be in the same sleep on the floor).

## Looked at and left alone

- **A full diaper** makes a baby cry in the room only. EA has a loud cry for the whole lot for it too, but nothing starts it. Left as it is: more nights with everybody awake.
- Energy and brain power never end an activity (EA's marks are at -101).
- The score of a hungry child starts at -36, the call at -35: one point, left alone.
- The eight other scoring functions whose target type differs from what they read (dance, book, food, arcade, pet guard) look harmless; not read line by line.
- Swings, walkers and playpens of the Store ask themselves whether the child sleeps.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

## Install order of the score hooks (2026-12-23)

`ScoringFunctionsForBabiesAndToddlers.ServeFoodMultiplier` (servefoodhungry) and `PutBabyOrToddlerInCrib` (floortocrib, and babyneedfirst of
docs/9600) are `[ScoringFunction]`s. EA's `Autonomy.FindAllScoringFunctions` binds every such method to a delegate during the start-up event
[verified, decompiled], and EA's handler for that event runs before ours. From `ApplyTuned` `Patch` refused these hooks as "already compiled":
servefoodhungry did nothing, and nobody chose by himself to carry a toddler asleep on the floor to a crib. The three hooks now go in
from `Apply` and are armed from `ApplyTuned` when their switch is on. Not run in game since this change; the applied log must say `ok` for
both methods (three lines).
