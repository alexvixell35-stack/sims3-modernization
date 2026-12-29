# 12603. Six more slips (2026-12-29)

Status: proven in game 2026-12-29 (forced run solo-2262a to d). Source `mods/ts3fixes/src/SixMore.cs`, checks in `SixMoreChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked; the tuned numbers are from the shipped XML. Mutation run: skipped. The method names came from the list in `docs/data/ilpatch-convert.csv`; the causes were read in EA's code and the fixes are our own.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `petinvestigate` | on | 120882-120884 |
| `wildtraits` | on | 120885-120887 |
| `tattootime` | on | 120888-120890 |
| `streaktime` | on | 120891-120893 |
| `gemrecord` | on | 120894-120896 |
| `buildcase` | on | 120897-120899 |

## petinvestigate

`Sim.CatDogInvestigate.Run` (Sim.cs:39666) has `if (Actor.RouteToObjectRadius(...)) return false;`: a pet that reached the thing gives up, and a pet that could not get there plays "Investigate" where it stands. Cats and dogs of all ages do this on their own. Fix: the test the right way round, the rest as in EA's method.

## wildtraits

The moodlet Going Wild takes three traits of the Sim and gives three others for its time. It draws with `TraitManager.GetRandomElement`, which draws from ALL traits, so also the hidden ones of a vampire, fairy, werewolf, simbot. At the end `AddElement` refuses hidden traits: the Sim has lost it for good. The same draw makes room for Evil after a death by the mummy's curse (`Urnstone`, `BuffMummysCurse`) and for the traits of a new simbot (that one draws again until the trait is not hidden).

Fix: the draw takes a visible trait when there is one. When Going Wild ends, a hidden trait it had taken before is given back too. What was lost earlier stays lost.

## tattootime

`Tattooing.GetTimeToTattoo` (:311) uses `Math.Max(0, skill)` for the lower bound and `Math.Min(0, skill)` for the upper one, so the upper bound is always the one of a beginner. Tuned: 15 to 25 minutes without skill, 8 to 12 at the top. Before: 8 to 25 at the top.

## streaktime

`Sim.Streak.StreakLoop` (:17749) has its end test twice: first with `kTimeToStreak` (tuned 60 minutes), then, before the next run, with `kTimeToDance` (30), which belongs to the dance at a stereo. So streaking always ends after half its time. After a dance `ClearExitReasons` also throws away the player's cancel.

Fix: our own loop with the first test only; a cancel during the dance ends the streaking. The two radii of the dance spot are passed in order, as #1412 does it; both can be merged.

## gemrecord

`Collecting.Collected` for a gem (:1722) writes the value of every new raw gem over `mostExpensiveCutValue`, which the journal shows as the best cut. `UpdateGemRecords` and the insects compare first. Fix: the better one is put back. What was lost earlier is not repaired.

## buildcase

"Build Independent Case" (law enforcement) asks `Skill.GetSuccessChance(0, 7, Logic)`. It divides whole numbers: 7 / Logic is 1 from Logic 4 on, so 100 %. The comment at the tuning says the chance grows in a straight line up to the maximum level.

| Logic | 1 | 2 | 3 | 4 | 5 | 6 | 7+ |
|---|---|---|---|---|---|---|---|
| Before | 14 | 33 | 50 | 100 | 100 | 100 | 100 |
| Now | 14 | 28 | 42 | 57 | 71 | 85 | 100 |

**The odds get worse for Logic 2 to 6.** Nothing else in the game's code calls this method.

A won case and a lost one also show the same text, and it is the one of a failure ("You are the laughing stock of your department!"). EA's string tables have no text for a won case. Fix: a won case shows EA's praise for undercover work on a case (string `0xb0efddbf370c3aa8`, translated in every language of the game); without that string nothing is shown.

## Result (solo-2262a to solo-2262d, Sunset Valley, simler90's core)

| | off | on |
|---|---|---|
| `petinvestigate`: a cat, four things to look at | went there and turned away | went there and looked |
| `wildtraits`: hidden traits after going wild (up to 12 times) | lost | all kept |
| `tattootime`: longest of 400 tattoos by a master | over the tuned limit | within it |
| `streaktime`: told to end at minute 29 / 45 / 61 | no / yes / yes | no / no / yes |
| `gemrecord`: a cut worth 5000, then a raw gem | the journal says less | 5000 |
| `buildcase`: chance at Logic 0 / 1 / 4 / 7 | 0 / 14 / 100 / 100 | 0 / 14 / 57 / 100 |
| `buildcase`: a case won | not checked | praise, better performance |
| errors | 0 | 0 |

The cat played its orders out over time; the other checks call EA's own methods directly. Not tested: a whole streaking run (a Sim sent streaking in an empty house stopped at once without the fix, the reason was not found) and a cancel during its dance, a whole tattoo or working day, death by the mummy's curse, a new simbot, and the game without simler90's core. The first runs failed for reasons in the checks: refused orders and a question window.
