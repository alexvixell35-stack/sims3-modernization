# 12790. A family that looks after its animals (2027-01-02)

Status: first game run on 2 January 2027 (run multi-29d, Sunset Valley). `eatbeforesleep` and `horsedighungry` passed with the switch off and on. `petlonely` and `petbowlneeded` were not tested in it, because their checks stopped while setting up; with the repaired checks they PASSED the same day, off and on (run multi-29e). Source `mods/ts3fixes/src/PetCare.cs`, checks in `PetCareChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petlonely` | on | 126100-126108: lonely pets somebody could have talked to (off) / people sent (on) / errors / nobody free / talks after which the pet's Social had risen / own requests lost after failed walks (off) / requests answered by the person (on) / people the game's own test refused / orders that came to nothing, after which the person may be asked sooner |
| `eatbeforesleep` | on | 126110-126113: sleeps the fix would hold back (off) / held back (on) / errors / given up after an hour without a meal |
| `petbowlneeded` | on | 126120-126122: offers the fix would raise (off) / raised (on) / errors |
| `horsedighungry` | on | 126130-126132: offers the fix would lower (off) / lowered (on) / errors |

## What happens

- **Lonely pets.** In 3 of 5 comparable long runs the social worker took the family's animals. In the run read most closely a dog's Social fell from about zero to -100 in 19 hours without a rise; hunger was never near its limit. At -90 the warning comes, four hours later the animals go. Nothing in the game links a lonely pet, or the warning, with the free will of the family: the warning is meant for the player. So most of this is a gap in the design, not a broken line.
- **The pet's own request** (`Sim.PetInitateSocial`) fills no Social itself. The person must take it up, and the person's talk brings 25. To ask, the pet has to walk up to the person. `PetFollow.LoopDelegate` counts three failed walks in a row, and then only stops taking the exit reason away. Not every failed walk leaves one, so the pet may go on trying for up to 60 minutes, and the request never reaches the person. The long run shows such failed walks, several for the same pair.
- **Sleep before food.** From 22 to 6 o'clock an animal wants to sleep although its energy is still above -60; at other hours that wish is zero until energy is at about -60. So this is about the night. A dog with hunger between -36 and -60 wants a full bowl more (about 400) than the sleep (200), but the game picks at random among the best choices and a long way to the bowl counts against it, so it sometimes goes to bed hungry. For a horse at about -36 the sleep clearly wins (grazing about 31 against 200). The sleep ends only when energy is full. These are numbers from the shipped tuning, not measured in game. An animal with energy at -60 or lower sleeps first, as before.
- **The bowl.** `PetBowl.FillBowl` and `HayBale.ScatterHay` offer a need that never changes and have no scoring function. A starving animal counts as much as a full one.
- **Digging.** A horse is offered 100 hunger for digging and gets none. In one long run 20 digging choices stood against 25 of grazing.

## The fix

- `petlonely`: every 10 minutes of the game, played family only. The loneliest pet on the home lot with Social at -61 or lower gets one person of the family, who talks to it with the game's own `Sim.TalkToPet` and the priority of free will. Any other order goes first.
  - Who: a child or older, on the lot, awake, not at work, not burning or in labour, no need below -60, liking for the pet not below -20, free will on. The game's own test of the talk must let him: a loner who is no friend of the pet, or a Plumbot without the chip for it, is passed over and the next nearest goes. Nothing to do counts before one thing of his own free will, which he finishes first. An order of the player, a talk, feeding, or a pet that is asking him already: not him.
  - Which pet: not asleep, eating, talking, ridden or on an order of the player. Nothing while a fire burns at home.
  - Never pestering: one person at a time, one try per pet and hour (counted only when somebody was sent, and not for an order that never began), three hours of rest for the pet after a talk that helped, two hours for the person. An order that has not begun after 30 minutes is taken back. Then the person rests only 20 minutes and the pet not at all; after a talk that ended without helping, the person rests 30 minutes.
  - After the third failed walk of the pet's own request the request ends and, when its Social is below 0, the person comes to the pet, under the same rules.
- `eatbeforesleep`: a scoring function on the six long sleeps of animals. 0 for a grown pet or horse on its home lot with hunger at -35 or lower, energy above -60 and food ready: a full bowl nobody uses; for a horse grass, a hay pile or its stall. Naps stay as they are. After an hour without a meal the animal may sleep and is left alone for three hours. Nobody is woken.
- `petbowlneeded`: times 3 for filling a bowl when a cat or dog of the home is at hunger -35 or lower and no bowl there has food. The same for scattering hay and a grown horse, without a pile and without a free stall at home. Not for a person with a need below -60.
- `horsedighungry`: times 0.25 for a grown horse of a home with hunger at -35 or lower. Only the horse's own idea is weighed, not the player's order.

Orders of the player are never weighed by scoring functions. A function that is on a row already is kept and asked first.

Three fixes are on `Sim.PetFollow.LoopDelegate`, and they work in either order: `petcompany` (docs/12788) touches only the pet's plain following. `smallways` (docs/12784) ends every following after the third failed walk, a pet's own request too. With both, either of them ends the request, but only `petlonely` sends the person. The one that runs second finds the request ended already, so the counters 125893 and 125894 of `smallways` may miss these requests.

`petlierest` (docs/12774) and the choices of docs/12787 use other rows.

Not covered: another animal of the family as company when nobody is free (docs/12797 adds that, and wakes a very lonely pet). Waking people at night. Whether the nearest person can walk to the pet is found out by the walk. How full the bowls were in the long runs was never logged, so the gain of `petbowlneeded` is a guess, as is that of `horsedighungry`.

## Test

`petlonely-force`, `eatbeforesleep-force`, `petbowlneeded-force` and `horsedighungry-force`, Sunset Valley. Each makes its own people and animals in the played family on the home lot.

### First game run, 2 January 2027 (multi-29d)

| Check | Result |
|---|---|
| `eatbeforesleep-force` | passed: off, the sleep of the dog and the horse counts as in the game; on, x0 with hunger -50 and food ready, and x1 after an hour without a meal, with an empty bowl, without hunger and when very tired |
| `horsedighungry-force` | passed: off x1, on x0.25 at hunger -50 and x1 at hunger 50 |
| `petlonely-force` | stopped with the switch off: "a woman is not free again (1, 0)". Says nothing about the fix. |
| `petbowlneeded-force` | stopped while making the hay bale, before the bowl was looked at. Says nothing about the fix. |

- `petlonely-force`. Known from the answer and the code: the woman who was not free is the first one, who never had an order of the check; the one released from her order was free again. The first had one thing of free will in her queue, and the check waited only for the second. What that thing was is not known. The check now waits until both women, the cat and the horse have nothing to do, before the start and after the order. What does not end by itself it takes away and writes to the log by name. If a woman is still not free, the answer names what she does, and the verdict stays SETUP.
- `petbowlneeded-force`. Known from the game's files: the key 0x98AD3B is `hayStorage` of Pets, an object without a script, which cannot be made this way. The check now makes the square hay bale of the base game (`hayBaleSquare`). If no bale can be made or placed, it says why, and the bowl is tested all the same. The number for the hay is printed and does not decide the verdict.

The fixes themselves were not changed.

## Second run (2027-01-02, multi-29e)

Sunset Valley, in one game together with other pull requests. Verdicts off BROKEN, on FIXED, no errors counted.

| Switch | Off | On |
|---|---|---|
| `petlonely` | Nobody comes to a lonely cat or horse, and a request that failed three times is lost | A free woman talks to each of them and their Social rises. Somebody asleep, busy with your order or in need is left alone |
| `petbowlneeded` | Filling the bowl counts the same for a full and a hungry dog | Three times as much with a hungry dog and an empty bowl, the same for hay |

## Somebody who never got to the pet (2027-01-02, run once in game, check repaired, not yet run again)

A fault of this fix, not of the game. Source `PetCareAgain.cs`, no new switch. Mutation run: skipped.

- **Before.** The two hours of rest began when the person was sent, for every pet of the family. Somebody who stayed busy with her own things, or whose walk failed, was left out as if she had talked. An order that had not begun was held for an hour, and as only one is out at a time, all other lonely pets waited too.
- **Seen.** In one long run a person was sent twice and never began (60 and 70 minutes, the pet's Social fell from -67 to -70 and from -61 to -64). Both times the next line of the log says that nobody could be sent, and that she was resting from the last talk. The others slept or were too dirty.
- **Now.** An order that has not begun is given up at the first look after 30 minutes. She rests 20 minutes, and the pet may be looked at again at once, by somebody else. A talk that began and did not help, or a failed walk: 30 minutes for her, the pet keeps its hour. Rests only ever get shorter. A talk that runs is never taken back.
- **The player.** A talk you take out of the queue yourself keeps the whole two hours. Your orders go first as before.
- **Not covered.** The loneliest pet stays first in line, and that is often the one just given up. With one free person who stays busy, a second lonely pet may still wait, as before. A failed walk is not remembered for the pair of person and pet, so the same person may be sent to the same pet again after the pet's hour. A person who stays busy for hours has the talk in the queue for 30 of every 50 minutes or so.

Check `petlonelyagain-force`, any world with Pets. The switch is on in both arms; the arm "old" uses the rules from before. One woman with an endless thing of her own (simulated) and a cat with Social held at -65, at normal speed with the game's own clock.

| Arm | Expected |
|---|---|
| old | the order is still held after 31 minutes, given up after an hour, and 21 minutes later nobody is sent: BROKEN |
| now | given up after 31 minutes, and 21 minutes later she is sent again: FIXED |

The check has one cat, so it does not show a second pet getting its turn. In both arms: a talk taken away by the player and a talk that helped leave the long rest, and a talk that runs is kept although the order is 40 minutes old (simulated by setting back its time).

### First game run, 2 January 2027 (multi-30a)

| Arm | Result |
|---|---|
| old | BROKEN as expected: held after 31 minutes, given up after 61, nobody sent 21 minutes later, 120 minutes of rest after a talk that ended early |
| now | stopped before the scene: "she or the cat is not free". Says nothing about the fix. |

- **Known from the answer and the code.** Before each part the check waited until both women and the animals were free. The second woman takes no part here, so the fix's own rule answers "not free" for her even with an empty queue. The wait could never succeed and always ran its full 900 rounds (about 30 seconds). The first woman was free at the last look of that wait (round 770). Then somebody began an ordinary talk with her, and it was still running at round 900. The idle animations in the answer are the game's own and end by themselves.
- **Not known.** Who talked to her. The test people lived with the played family of the town on its full lot, not with the new family of the test, and that family had its free will.
- **Repaired in the check.** It waits only for those who take part. Everybody else on the lot has no free will while the scene runs (simulated, given back afterwards). When she is disturbed during her long wait, the scene starts again, twice at most. An answer without a verdict names the family, the lot, the places, and who began a talk.

The rules of the fix and the conditions for BROKEN and FIXED were not changed.
