# 12605. The beginner DJ's music and coworkers on one side (2026-12-29)

Status: proven in game 2026-12-29 (forced run solo-2265a). Source `mods/ts3fixes/src/DjColleague.cs`, checks in `DjColleagueChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `djrandom` | on | 120906-120908 |
| `colleagueknown` | on | 120909-120911 |

## djrandom

`DJTurntable.GetRandomGenre` draws one of the kinds of music the DJ has unlocked. If it is the one playing it takes the next, and wraps around: `if (num == mCurrentGenre && ++num >= num2 - 1) num = 0`. The wrap comes one too early; it should be `>= num2`. With the shipped levels (0, 0, 2, 4) a DJ of level 0 or 1 has two kinds. While the first plays, a draw of the first becomes the second, which counts as too far, and so the first again: every other time the music stays the same. With more kinds nothing repeats, only the odds are uneven.

The same function chooses what a guest asks the DJ for (`SetMakeANewMusicRequest`). A wish for the kind already playing is no wish, so half of those requests did not happen.

Fix: with two kinds or more one of the others is drawn, each as likely as the next.

## colleagueknown

`Occupation.HaveCoworkerRelation(actor, target)` first asks whether the target is on the actor's list, and then `target.Occupation.Coworkers.Contains(target)`: the target on the target's own list. It should ask for the actor. The lists are not the same on both sides: `Career.AddCoworker` puts the chosen Sim on the owner's list only.

Who asks: the constructor of `Relationship` (coworkers know each other's job from the start) and `InformationLearnedAboutSim` (no notice about the job of a coworker). So the job of a coworker could be unknown, and was then announced as news, depending on whose list it was on. Relationships that exist already are not changed.

Fix: after EA's own answer "no" the target's list is asked for the actor.

## Result (solo-2265a, Sunset Valley, simler90's core)

| Test | Switch off | Switch on |
|---|---|---|
| A beginner DJ, 300 draws for each kind of music playing | the first kind comes again, BROKEN | always the other one, FIXED |
| A master DJ, the same | none repeats | none repeats, all others drawn |
| Coworker noted on the other Sim's list only | not a coworker, BROKEN | a coworker, FIXED |
| On nobody's list | not a coworker | not a coworker |

Errors 0.

The DJ booth of the test stands nowhere and plays no sound: tested is the choice of the music. Who is on whose list was set by the test.
