# 12772. New hair at a birthday: one search with pauses (2027-01-02)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HairSlices.cs`, check `HairSlicesChecks.cs`. No tuning file changes, nothing new in a save. Two faults of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `hairslices` | on | 125490-125493: lists that took a walk in one go (off) / lists picked from the one walk (on) / errors / two tasks made the same list |

## What happens

When a Sim has a birthday and the worn hair does not fit the new age, `OutfitUtils.FindReplacementHairPart` looks for another one, for everyday wear, formal wear, sleepwear and so on. It asks `GetCachedParts`, which keeps each answer for the session. Each outfit category is a question of its own, and each new question walks through every piece of clothing and hair of all packs without a pause. In a log of a test run this was six pictures in a row of 120 to 129 ms.

The game has a second version of `GetCachedParts` with a time limit, which sleeps in between. Genetics uses it, the birthday does not.

That second version has a weak line. It sleeps, and then stores its answer with `Add` without looking again. When two tasks ask for the same new list at the same time, the later one throws, and the Sim it was making is not finished. This is read from the code and was never seen in a log.

## The fix

- On a new question the version with the time limit is asked once for the age, gender, species and body type with no outfit category. Every category is then picked from that list in the same order and stored where the game keeps its lists. The rules of both versions are the same except for pelt layers, and those are left to the game.
- It pauses after 20 ms when the caller may sleep. In Create A Sim, and for a caller that may not sleep, there is no pause, but still only one walk.
- When another task has stored the same list meanwhile, that list is taken. This holds for every caller of the version with the time limit.
- A birthday asks for every worn kind of part that does not fit the new age (hair, clothes, shoes, socks, jewellery), and for all of them again in each outfit category. So the lists without a category for the kind of Sim that asks are always kept. When there are more than 32, the oldest ones of other ages, genders and species go first. All go when the town is left.

The random pick is made by the game as before, from the same list.

Not covered: the first walk of each age, gender and body type still takes its 0.1 s, but spread over several pictures. The work on the outfits themselves is not touched.

## Test

`hairslices-force` first lets the game's own walk run twice and times the second one, so that loading the parts is not counted. Then it takes the lists for a teenage girl's hair out of the game's store and asks for them again in six outfit categories. A second task counts the pictures meanwhile, which gives the pauses and the longest time without a picture. With the switch on that time must be at most half of that of the game's own walk; the best of up to three tries counts, because something else in the town may hold up a picture. With the switch on, twelve kinds of parts are then asked for in two outfit categories, in the order of a birthday: all twelve lists must still be there for the second round, and it must take less than half the time of the first. Then 42 lists (child, teen and elder, both genders, and tops) are compared part by part with the game's own walk, one part is picked through the game's own `FindReplacementPartForGender`, and two tasks ask for the same new list at once. At the end the store is as it was.
