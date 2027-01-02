# 12783. Pets pick a place they can get to (2027-01-02)

Status: the puddles behind shut doors (section "Puddles behind a shut door") are built; the first game run (multi-29t) stopped in the off arm of both checks at SETUP, the checks are repaired and have to run again. The rest: three game runs on 2 January 2027 (multi-29c and multi-29e, Sunset Valley). `petpond-force` passed in the first and was not part of the second. `petcircle-force` passed in the second, after it was rebuilt. `petpuddle-force` and `petrug-force` stopped in the off arm there; repaired, both PASSED in the third run (multi-29f). Source `mods/ts3fixes/src/PetPlaces.cs`, checks `PetPlacesChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petpuddle` | on | 125840-125847: the game's first puddle is not the nearest, or has no way (off) / sent to one with a way (on) / errors / not asked again yet / another than the game's first / plans without a way / offers to play refused / searches that left shut rooms out (125848, 125849 spare) |
| `petrug` | on | 125850-125854: a rug with its middle taken (off) / sent to a place (on) / errors / not the middle / offers refused (125855-125859 spare) |
| `petcircle` | on | 125860-125863: the game's circle has no way (off) / another run instead (on) / errors / of these roaming (125864-125869 spare) |
| `petpond` | on | 125870-125877: no way (off) / at the water (on) / errors / plans without a way / more of the bank / nowhere / another spot than the game's / offers rested (125878, 125879 spare) |

## What the game does

- **Puddle** (`Sim.PetPuddleInteraction.Run`, drinking and playing): it takes the first puddle of the engine's list that has nothing standing on it. Distance and way are not looked at. People who splash sort by distance and plan up to three.
- **Rug** (`Sim.PetPlayOnCarpet`): the offer asks only whether a rug is in the room. The cat then walks to the exact middle of one, which is under the table in most dining rooms.
- **Circle** (`GameObject.CreateCircularPath`, called by `RunAround`): a big dog's circle has a radius of 4.3 m and five points besides the dog's own place. Each point may move 2 m, and a point without a way is left out. So a wall or the edge of the lot on one side does no harm, and the first version of this fix, which chose a side, repaired nothing. Cats and little dogs have three points, the cat's on a circle of 2.4 m. Only when all points fail, in a room the pet cannot leave, does the order end with a failed walk.
- **Pond** (`Sim.DrinkFromPondAutonomously`, `Terrain.DrinkFromPondHelper.RouteToDrinkLocation`): the first spot of the lot's water, six places on the bank around it, one plan. When it fails, the same spot is tried the next time.

## The fix

- `petpuddle`: the puddles are sorted by distance and up to three are planned, one per tick. Puppies and kittens do not try a puddle a storey away. When none has a way, the pet does not plan again for 10 minutes, unless a puddle it could get to comes or goes, and playing in a puddle is not offered to it for that time. Other pets are not affected. The game runs this order beside the queue, where the pet still carries the reason its last order ended with; that one does not stop the search. The pet stops when it is called away, leaves the lot or gets another order.
- `petrug`: the middle if the cat can stand there, else a free place half way to an edge or towards a corner, else the next rug, else the carpet as the game searches it. The offer asks the same and keeps the answer for 10 minutes per room and kind of pet. In a room without a rug everything stays the game's (and `carpetfailmemo`'s).
- `petcircle`: only when the game's own circle has no way. Then the same circle is planned at half the size, and if that fails too the pet roams, as it does in half of its runs anyway. Every circle the game finds stays as it is. The plans that fail are still made first.
- `petpond`: up to three spots of the lot's water, nearest first, then once 24 places around the nearest. An animal that stands at the water drinks there. When all of that fails, drinking is not offered to this animal on this lot for 3 hours. Another animal there, which may stand on the right side of the fence, is still offered it.
- The short memories end when a door or gate of the lot is set, moved, locked or unlocked.

Only orders the game gave by itself. A player's click on a pond goes the game's way, and so does a ridden horse. Locks count as before. Nobody is moved.

### Puddles behind a shut door

The first version of `petpuddle` made work of its own. In a run of 2 January 2027 a stray cat and a stray dog made at least 51 plans to puddles inside the house of the played family. No door lets a stray through before the household has greeted it (`CommonDoor.IsAllowedThrough`), so none of them could succeed. Three faults of ours:

- All three plans went to puddles in the same shut room, and a puddle outdoors that lay farther off was never tried.
- The order runs beside the queue. While it waited between two plans the pet looked idle, the game gave the same order again, and two or three searches ran side by side.
- "No way" was written down only after the last plan. Another order in between lost it, and any puddle that came or went ended it, also one in the shut room.

Now:

- One search at a time for a pet. A note marks it before the first plan and is taken back at the end; if the task is killed it runs out after 10 minutes.
- When a plan ends with "door shut for you" (`FailedBecauseDestinationPortalLocked`), the other puddles of that room are skipped. Other failures, such as chairs in the way, count for the one puddle only.
- The note keeps the shut rooms, also when another order ends the search or a puddle elsewhere was reached. A new puddle in such a room changes nothing, one in another room or outdoors is tried. A door that is locked, unlocked, set or moved ends the note as before.
- When a puddle with a way is found, an older "no way to any" is taken back. Before, that note could hold the pet off from a puddle it can reach, for 10 minutes at most, when the number of puddles fell back to the old one.
- A stray nobody let in gets no plan to a puddle in a room other than its own, and playing is not offered when only such puddles are left. Whether it was let in is asked each time, so a greeting counts at once.

No lock is loosened. For such a stray a room with an opening that is no door for the game is left out as well. The cost of the 51 plans was small, mostly 30 to 45 ms each at the end of that run.

Not covered:

- The offer to drink from a puddle stays while the 10 minutes run, because its test lies in a generic base class that is not swapped. Such an order then ends at once, without a plan; counter 125843 shows in a long run how often.
- The engine call for the spots of a lot's water is not read: whether one pond gives one spot or more is printed by the check. The 24 places are there for the case of one.
- The offer to drink from a pond still looks at the first spot only to tell a pond from a dry place.
- Circles with one to four points left: the pet runs a smaller round, which is how the game means it.
- A roaming run that finds no way.
- A pet whose own place has no way, as one of the two cats in the logs (see Test): the smaller circle and the roaming run most likely fail there too.

## Test

`petpuddle-force`: three puddles on the lawn of the home lot, the first of the game's list inside a ring of 24 chairs, an own cat before the ring. It gets the game's own order to play in a puddle, started beside the queue as the game does, with the reason of an earlier order still on it. Then only the shut puddle is left, and after one try the offer is asked. `petrug-force`: an own rug on the lawn with a chair on its middle, which stands for the table; then the whole rug is covered and the offer is asked. `petcircle-force`: a dog on the lawn is asked for 4 circles, which must have a way, then a ring of 24 chairs is put around it and 8 more are asked for. The ring stands for the shut room. Only the plans are looked at, the dog does not run them. Only the big dog's circle is judged. The same dog is then asked for 4 circles of a cat's size, and their reach and length are printed: half of a cat's circle is about 1.2 m with three points that may each move 2 m, and whether that gives a real run or a step on the spot is not measured yet (the full size gave a reach of 1.7 and 1.8 m and at least 2.7 m of way). `petpond-force`: a dog by the water of a community lot, with chairs on the places the game tries. The rest of 3 hours is set by hand there, and the offer is asked with and without it. That a second animal is still offered the water is not tested: the check has one dog.

Two more, not yet passed in game (see multi-29t below). Both keep the switch on and compare with the first version of the fix, which a flag of the check brings back, because the game itself never looks for a second puddle:

- `petpuddle-rooms-force`: the cat of the family outdoors, three puddles in a room whose doors are locked, one farther off on the lawn. Counted are the plans without a way: one order; two orders in the same tick; a new puddle in the locked room; a new one on the lawn; another order between two plans (a walk to the lawn: SETUP when the queue does not take it or the search goes on all the same); an old "no way" note that must be taken back. For the new version only: a "busy" note nobody takes back, which must hold at once and be over after 11 minutes; and a search that is killed, after which the cat must be free again within 11 minutes. Whether the game stops a task that ends itself is not known; when the search goes on, the check says "kill had no effect" and SETUP.
- `petpuddle-stray-force`: a stray cat nobody let in, three puddles indoors, two orders in the same tick, then one more puddle on the lawn, then the stray is let in. At each of the three stages our own rule is asked directly whether the pet is held off. The offer of the game is asked as well, but the tuning may refuse a stray made by hand; then the line says "offer not tested" and the offer counts as no proof.

Both need a home with a closed room that has free floor for three puddles, and say SETUP with the reasons when there is none.

What the first run showed, and what was changed:

- `petpuddle-force`: "no free place at the entry of the home lot". Only one place was looked at, the entry. Now up to 24 places all over the lot are tried, and a SETUP answer counts the reasons. Why the entry was not free is not known.
- `petrug-force`: the middle was taken and the edge free, as wanted, but the game reports carpet on the ground of that lot. Where there is carpet the game throws dice between rug and carpet, so the check stopped. Now the dice always give the rug for that one order, in both arms. Where the carpet came from was not known then: from the floor of that lot, or from the test's own rug, if the game counts a rug as carpet (that function is native). The check now reads the share in the cat's room before and after the rug is laid. Carpet before the rug: a covered rug is rightly still offered, and that part is not judged. None before and some after: the rug itself counts as carpet. Then the on arm says UNCLEAR, because `petrug` takes the offer for good wherever that share is above 0, would at first still offer a covered rug (it rests for 10 minutes only after an order that found no place), and needs another test for carpet. The check also prints whether the game's own search for a place on carpet still finds one when the rug is covered, which would be that test.
- `petcircle-force`: 12 of 12 circles were fine with two bad sides of four, and 4 of 4 in a small room with an open door. The logs of earlier game runs show the real case at least five times, each time indoors: all five points failed from one place twice for a puppy and once for a dog, all three points twice for a cat. At the place of one of the cats even the plan to its own spot failed, and other cats there found no roaming run either, so the fix may not help there. The other failed plans of `RunAround` there are single points, which the game leaves out, and legs of roaming runs.

What the second run showed, and what was changed:

- `petcircle-force` passed. Before the ring 4 of 4 circles had a way. Inside it none of 8 had one with the switch off; with the switch on all 8 had one, all at half the size, reaching 1.2 m with at least 2.3 m of way. The roaming run was not needed, so that part is not shown.
- `petpuddle-force`, switch off: BROKEN, as wanted. The cat was sent to the shut puddle, did not get there, and the puddle was still offered. The check failed on counter 125840, which stood at 0. It counted only when the game's first puddle is not the nearest, and in this test the shut one is the nearest on purpose. Now it also counts a first puddle without a way. That costs one plan, only with the switch off. If the pet is gone or on another lot after that plan, the order ends there.
- `petrug-force`, switch off: UNCLEAR. The cat got no goal, on the rug or off it: the check stopped at "no place chosen", which it says only when it never saw an order to walk to a place in the queue, where it looks every tick. The log shows no failed walk of the cat for this order either, but it does not list every good one. The raised chance had no part in it: it makes the rug sure, and for a rug the game always names the middle. Right after the puddle test ended, the log shows the first Sims reacting to a fire, and it still burned during the rug test; in the circle test the next pet, on the same lot, reacted to it too. Near a fire the game refuses every order below the priority of a fire. That this is what happened to the cat is very likely, but the answer of the game's test was not printed. Now the fires of the home lot are put out before the two tests, a fire that comes later ends them as SETUP, and the rug check prints the game's answer, whether the queue took the order, whether it ran, and where the cat and the rug are. In the puddle test a fire is looked for before each verdict on a missing choice as well: the queue refuses the walk near one.
- Open for `petrug`: the fix and its off counter 125850 ask the game's quick point test (`Route.IsPointRoutable`), while the check proves with a route plan that the middle is taken. What the quick test says under the chair has not been printed yet. In the second run two of the eight other places had no way (a time portal was named as the blocker). If the quick test calls such a place free, the cat can still be sent there. The check now prints both answers for the middle and for the eight places; the verdict does not use them. If they differ, the fix needs a plan as its last test, as `petpuddle` has.
- The carpet is the lot's own: the share was 0.034 before the rug lay there and 0.034 after. The rug does not count as carpet, so the offer of a covered rug stays not judged on this lot.

`petcircle-force` has one more step that proves nothing about these switches. It plans the walk of a dog to its ball the way the game does, at eight places, and after a failure once more with the ball ignored and once to the same point. It prints the answers, for a fault seen in the logs whose cause is open. In the second run there were five such places in each arm and no plan failed, so the fault was not seen.

## Run of 2 January 2027, multi-29f

Sunset Valley, in one game together with other pull requests. Verdicts off BROKEN, on FIXED, no errors counted.

| Switch | Off | On |
|---|---|---|
| `petpuddle` | The cat is sent to the shut puddle and does not get there; that puddle is offered again afterwards | It goes to another puddle and gets there; the shut one is not offered again |
| `petrug` | The cat is sent to the taken middle of the rug and does not get there | It goes to a free part of the rug and gets there |

The quick point test that the fix uses and a full route plan agreed on all places (6 of 8 free, the same 6 with a way). Still not judged: whether a fully covered rug is offered, because that lot has carpet of its own.

## Run of 2 January 2027, multi-29t

`petpuddle-force` passed again. `petpuddle-rooms-force` and `petpuddle-stray-force` stopped with SETUP in the arm with the first version, so the arm with the fix did not run. Both answers show the old faults: three plans into the same locked room and never the lawn; four and six plans for two orders at once; a stray with six plans and three more.

What was missing: one puddle did not count at the end of each check. What is known about it:

- Proven in the code: the count leaves out a puddle whose tile holds an object that is not a ceiling or wall thing (`IsPuddleValid`).
- Very likely, from the callers: a Sim on the tile does not count there. A pet that plays or drinks stands on the puddle while the game asks `IsPuddleValid` again and again, and `CanMopPuddle` needs a second search to find Sims. The list itself (`World.GetObjects`) is native and was not read.
- Rooms check: all four puddles were laid again five ticks before the count, so mopping or drying is unlikely and a thing on the tile fits. A guess: the invisible jig of a social. Two of the family had planned a pillow fight and another social one metre from the first puddle in the locked room. With that puddle out, the last look at the old note counted one puddle instead of two and said "not held off".
- Stray's check: nothing was laid again before the count, so the puddle was either mopped or had a thing on it. The log does not say which. Hardly the cat: the check cancels its order when it gets there, and the game dries a puddle only after play that ran to its end.

Repaired in the checks only, the fix is the same:

- Everybody else on the lot is held in place for the time of the check (own choosing off, orders cancelled) and let go afterwards. Orders they get meanwhile are cancelled before each part, which should also take away the jigs of their socials.
- Before each part the pet goes back to its place, exactly the puddles of that part are laid and others are dried. When one still does not count after eight tries, the answer is SETUP and names the puddle and the thing on it with the nearest Sim, or, for a dry one, who is near or mopping.
- After each part the check looks again. A puddle that is missing then is printed, and it only makes the answer SETUP when the arm did not show what it has to show.
- The count at the very end is gone. Puddles that lay on the lot before are dried instead of ending the check; only rain ends it.
- The parts that live on one 10-minute note are timed, and a slow game gives SETUP instead of BROKEN.
