# 11703. Small mixed fixes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallMixed.cs`, checks in `SmallMixedChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Count for `gnomescan`.** From the code: one question to the engine per object that is weighed, and `GetWeightedRandomObject` and `GetWeightedRandomDecorativeSlot` weigh every valid object of the lot. An earlier census (docs/370) has 95 to 136 objects per lot in Sunset Valley, so about a hundred questions per move of one gnome. What they cost in time is **not measured**: no game run was allowed for this branch. The repro prints the objects weighed, the questions and the milliseconds for ten choices in both arms, and in normal play the counters 104204 (questions asked) and 104205 (questions saved) give the number per night. If the first run shows less than a millisecond per move, the switch is not worth its place and can go.

### Three questions about EA's design

Decided by the rule "EA's evident intent first; no new feature without a text of EA's; no invented numbers". All three stay as they are:

- **The Sim finder makes a new townie when nobody fits.** EA wrote that on purpose: a method of its own (`CreateTownieForVisit`) builds the Sim with the wanted sex, age, sign and traits, and the message says that he was found. "The nearest match" would answer another question than the player asked.
- **The theatre trip teaches all four instruments.** The comment in the shipped tuning says so: `kFieldTripUnknownSkillWeighting` 0.2, "weighting to improve in an instrument skill the sim doesn't know, vs 1.0 for a skill the sim does know". Unknown instruments are meant to come up.
- **Five tickets for every round of skating.** Shipped `kNumFestivalTicketsForSkating` 5, "Number of festival tickets a selectable sim gets for skating". A shortest time would be a number of ours.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `fridgegrill` | on | 104180 / 104181 / 104182 | a group meal from the fridge may choose the grill |
| `watchskatersnull` | on | 104183 / 104184 / 104185 | watching a rink where nobody skates yet no longer ends in an error |
| `skateexit` | on | 104186 / 104187 / 104188 | a skater whose way round cannot be planned takes the nearest exit |
| `hologhost` | on | 104189 / 104190 / 104191 | a hologram guest whose projection failed goes home instead of staying invisible |
| `beeperagain` | on | 104192 / 104193 / 104194 | the pager of a doctor can go off a second time |
| `towerslot` | on | 104195 / 104196 / 104197 | a place on the look-out tower is free again after "Hang Out" was broken off |
| `laptopback` | on | 104198 / 104199 / 104200 | the laptop goes back to the Sim when using it was broken off |
| `vgnomegone` | off | 104201 / 104202 / 104203 | a gnome that was taken apart is gone |
| `gnomescan` | on | 104204 / 104205 / 104206 | a magic gnome looks once per move for the favourite things of the others |

104207-104239 are spare.

## fridgegrill

- Cause: the meal chooses its appliance before it stores its size, and the grill asks for the size "group".
- When: Hamburgers, hot dogs, tofu dogs, veggie burgers, fish and chips, salmon, steak and cheesesteak always go to the stove, however fine the grill is. With only a grill it works, by the last way out. A meal ordered at the grill itself is not concerned.
- Fix: EA's constructor asks for the name of the dish right after it has stored the size. At that point EA's own choice of the appliance runs once more for group meals, with the same input. It throws evenly between stove and grill, as written. Burnt grills are left out by EA's own test. Single portions, meals ordered at an appliance, and lots without a grill are not touched.

## watchskatersnull

- Cause: the picture for the balloon is taken from the skater he looks at, and there is none while all of them are still arriving or changing their shoes. For animals in the same class EA asks first.
- When: A crowd at the rink: the first skater arrives, the watchers get an error and are reset. A balloon comes every 5 minutes; in one of four it shows a skater (shipped 0.25).
- Fix: When a balloon is due and no skater can be found, the watcher shows the general balloon "watch skaters", which EA's animals show in the same case, and EA's step finds nothing due.

## skateexit

- Cause: when the way round the ice cannot be planned the skater leaves at once, and the exit is -1 because nobody has chosen one yet.
- When: A chair or a snowman on the ice: error and reset, with the skates still on.
- Fix: Without an exit EA's own `JoinExitQueue` chooses one (the one with fewer in the line) before the rink is left; `FinishedWaitingAtExit`, a few lines on, takes the Sim out of that line again.

## hologhost

- Cause: the guest is made invisible first and shown at the end of the projection. When no spot is found or the walk fails or is cancelled, only the helper object is cleaned up.
- When: The player cancels "Project Hologram" during the walk: a friend from another world stands on the lot for the whole visit, unseen, and can be found only by his name.
- Fix: When the action ends, a guest exists and his part of the projection was never queued: he becomes visible and goes home with `MakeSimGoHome`, EA's end of such a visit. The situation ends by itself when nobody is left. Nobody is deleted.

## beeperagain

- Cause: the next call is drawn while the doctor still counts as "in an emergency", so "hours until work" is 0 and every call is refused.
- When: Shipped 0.1: "This is the chance the beeper goes off a second time after the first, and each time after that". It never happens.
- Fix: The two marks are cleared just before the draw; EA clears them two lines later anyway. The chance and the hours are EA's.

## towerslot

- Cause: "Play On" frees the place in its clean-up, "Hang Out" only at the end of its normal way.
- When: A Sim is reset or called away up there: one of the four places is gone, for good.
- Fix: After "Hang Out", however it ends, the clean-up that "Play On" uses frees the place, when this Sim still holds one.

## laptopback

- Cause: the laptop is taken out of the inventory and put back at the end of the normal way only.
- When: The Sim is reset on a lawn of the campus: the laptop floats there, and the Sim has none.
- Fix: When the action ends and the laptop is in no inventory, it is switched off and put back into the inventory of the Sim, as at EA's normal end.

## vgnomegone

- Cause: the parts are made and the gnome is taken out of the inventory, but not destroyed.
- When: Each gnome of Into the Future that is taken apart goes on living outside the world, with its alarms.
- Fix: After the parts were made the gnome is destroyed. **Off by default:** it deletes an object of the player, and the rule is that such things stay off until a run with saving and loading has shown that nothing else hangs on it.

## gnomescan

- Cause: for every object that is weighed the engine is asked again for all gnomes of the lot.
- When: At night (shipped 21 to 4) each gnome moves about once. On a lot with N objects one move asks N times, all in one step of the game.
- Fix: For the length of one move the favourite things of all gnomes of the lot are fetched once; each object is then weighed by EA's rule with EA's values. The result is the same. Subclasses add their own part on top as before.

## Overlap

- simler90's core mod changes none of the methods hooked here (docs/data/mod-method-diff.csv: in `Medical` it changes `IsValidTarget` and `VictimTest`, in cooking the microwave).
- `foodfix`, `fridgeff` and `fridgeshare` of this mod hook other methods of cooking. #1371 changes how often the gnomes' alarm rings, not what a move costs. #1766 changes the clinic.
- `rinkexit`, `skateloop` and `skateoccult` hook other methods of the rink.

## Looked at and left alone

- **The other users of `.Minute` for a time span** (jungle gym, snowman, half-pipe, meteor, poker): the spans are shorter than an hour, so the result is right.
- **The training posts** never clear their list of helper objects: it is only used as "ignore these on the way", and old entries name nothing. Harmless.
- **Coffee with another Sim's name:** the menu writes the favourite drink into a shared place. Only the name on the cup can be wrong, when a second Sim's menu is opened while the first one walks. Not worth a hook.
- **The rink counts nobody in the line while the ice is empty** (`GetTotalNumberOfSkaters`; the pond counts them): it only matters before the first skater is on the ice. Left.
- **Events sent at every step** (trampoline, stuffed animal) and **spins tested with a new object per menu** (rink): no sign that they cost anything; no census shows them.
- Swept the whole tree for "a field that the constructor reads before it sets it": only the meal.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
