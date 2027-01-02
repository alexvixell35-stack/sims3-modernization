# 12772. New hair and clothes at a birthday: fewer searches, with pauses (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-28b). Source `mods/ts3fixes/src/HairSlices.cs`, check `HairSlicesChecks.cs`. No tuning file changes, nothing new in a save. Two faults of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `hairslices` | on | 125490-125493: lists that took a walk in one go (off) / lists picked from the one walk (on) / errors / two tasks made the same list |

## What happens

When a Sim has a birthday, `OutfitUtils.MakePartsAgeAppropriate` goes through every kind of part she wears (hair, clothes, shoes, socks, jewellery, ...) and looks for another one wherever the old one does not fit the new age. It does that again for everyday wear, formal wear, sleepwear and so on. Each time `FindReplacementHairPart` (the name says hair, but it serves all kinds) asks `GetCachedParts`, which keeps each answer for the session. Each pair of kind and outfit category is a question of its own, and each new question walks through every piece of clothing and hair of all packs.

What it costs:

- One walk took 7 to 9 ms in the first run of the check (2 Jan 2027, off arm: 9 ms for the first list, 37 ms for five more). An earlier version of this page said 0.12 s for one walk. That was wrong.
- The 0.12 s come from the log of a long run: six pictures in a row of 120 to 129 ms, about 0.6 s apart, each inside one `MakeAgeAppropriate` step. That is one picture per outfit, not per walk. The step does not sleep, so all its walks fall into one picture. In two samples a walk was just beginning after 96 and 98 ms, which does not fit one long walk.
- It is not the first reading of the parts. The six pictures cost the same each time, and the time went to the processor, not to waiting. The game puts all parts into memory when it starts.
- Not every slow picture of a birthday is walking. The logs of two long runs hold 18 samples from birthdays: 12 in the walk (6 in each run) and 6 in the work on colours and patterns, all in the second run. Of those 6, one is in `MakeAgeAppropriate` itself (`AddMissingParts`) and five come after it (`InjectHairColor`, `InjectPatterns`). None of that work is touched here. How many walks a real outfit needs is not measured yet; the check notes it now.
- Two of the 12 walk samples were a pet's birthday (pictures of 139 and 144 ms). `MakePartsAgeAppropriatePet` asks the same method, but only for horses (mane, tail, hooves, tack and so on), so a foal that grows up is helped by the same fix. Dogs and cats look for ears and tail another way and never ask here.

The game has a second version of `GetCachedParts` with a time limit, which sleeps in between. Genetics uses it, the birthday does not. That limit alone would not help: it is counted from the start of each walk, and a walk of 9 ms never reaches it.

That second version also has a weak line. It sleeps, and then stores its answer with `Add` without looking again. When two tasks ask for the same new list at the same time, the later one throws, and the Sim it was making is not finished. The first run of the check showed this: one task got its list, the other one threw. It was never seen in the log of a normal game, and with walks this short it needs a walk that is slow enough to sleep.

## The fix

- On a new question the version with the time limit is asked once for the age, gender, species and body type with no outfit category. Every category is then picked from that list in the same order and stored where the game keeps its lists. So the second and every later outfit needs no walk for a kind that the first one asked for. The rules of both versions are the same except for pelt layers, and those are left to the game.
- After each walk there is one pause when the caller may sleep, so the walks of the first outfit are spread over as many pictures. A walk that takes longer than 20 ms pauses inside as well. In Create A Sim, and for a caller that may not sleep, there is no pause, but still only one walk per kind.
- When another task has stored the same list meanwhile, that list is taken. This holds for every caller of the version with the time limit.
- The lists without a category for the kind of Sim that asks are always kept. When there are more than 32, the oldest ones of other ages, genders and species go first. All go when the town is left.

Repaired: the pause after each walk. Before, only the time limit paused, which a walk never reached, so the first outfit still did all its walks in one picture (repaired 2 Jan 2027, passed in the next run the same day).

The random pick is made by the game as before, from the same list.

Not covered: the rest of the work on an outfit (colours, patterns, missing parts), and the ears, tails and coats of dogs and cats.

## Test

`hairslices-force` asks for twelve kinds of parts for a teenage boy, one after the other without a pause, as the game does for one outfit. First with the game's own walk, twice; the second time is the measure. The first time is only a cold reading when nothing in this game has searched before, because every walk reads all parts whatever it looks for. In a shared game start that is unlikely, and in the second arm it is never so. Two equal numbers therefore say nothing about a cold reading; what speaks against one are the six equally long pictures above. Then two outfits through the hooked method. A second task counts the pictures meanwhile, which gives the pauses and the longest time without a picture. Off: no pause, and the second outfit costs as much as the first. On: a pause after each walk, all twelve lists still there for the second outfit, which takes less than half the time of the game's own, and the longest time without a picture is at most half of the game's. The best of up to three tries counts, because something else in the town may hold up a picture. If the game's own twelve walks take less than 40 ms, the answer is SETUP.

Then a child of our own, without a home, goes through the game's real step from child to teen in two outfits. The number of new lists, the time and the pauses are noted, not judged. After that 42 lists (child, teen and elder, both genders, and tops) are compared part by part with the game's own walk, one part is picked through the game's own `FindReplacementPartForGender`, and two tasks ask for the same new list at once. At the end the lists that the check took out are put back, and the new ones it made for teenagers are removed. Lists that the game makes while it dresses the child stay, as after any new child. The check does not time a horse.

## Result (2027-01-02, run multi-28b)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `hairslices` | One outfit with 12 kinds of parts: 100 ms with no pause, the second outfit 99 ms; longest time without a picture 110 ms. Of two tasks that ask for the same new list one ends with an error | First outfit spread over 12 pauses, second outfit 2 ms; longest time without a picture 45 ms (34 ms is normal here). Both tasks get the list. 42 lists with 4087 parts are the same as the game makes |

Forced: the outfits were asked for by the check. The game's own birthday of a child, two outfits: longest time without a picture 67 ms before, 47 ms now. The first outfit takes longer in all (about 0.4 s instead of 0.1 s), because it is done in small steps. Colours and patterns still cost what they did.
