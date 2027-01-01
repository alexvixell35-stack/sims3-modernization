# 12711. Shows, contests and deaths whose end goes wrong (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-01b and multi-01c). Source `mods/ts3fixes/src/ShowsEnd.cs`, test `ShowsEndChecks.cs`. No tuning file changes, nothing new in a save.
Six bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `showends` | on | 123340-123342: asked while a show hangs (off) / show ended (on) / errors |
| `filmseen` | on | 123350-123352: moodlets for a film not seen (off) / held back (on) / errors |
| `contestbuzzer` | on | 123360-123362: eaters without tickets (off) / with tickets (on) / errors |
| `showlamps` | on | 123370-123372: lamps left on "by hand" (off) / automatic again (on) / errors |
| `firebystander` | on | 123380-123382: dead Sims nobody comes for (off) / Death called (on) / errors |
| `deathwaits` | on | 123390-123392: graves thrown away too early and divers reaped twice (off) / put right (on) / errors |

## What happens

- **Concert or convention of your own Sim** (`ShowVenue.PerformConcert`, `HoldPsychicConvention`, `HoldGameConvention`): the building is put into that mode, the order waits, and its next line ends the mode. When the Sim is reset or removed in between, that line never runs. The theatre then shows no film or play again, and a new concert is refused because "there is one already". At the stadium the town's own concerts stop too. After a convention the job also keeps the mark "holds a convention", and with it the Sim is never missing at work. An ordinary cancel is fine.
- **Film** (`AttendShow.InRabbitHole`): the moodlet for a great or terrible film is given outside the test "was it seen to the end". The later holo theatre of Oasis Landing has the same line inside that test.
- **Eating contest** (`EatingContestStand`): a Sim who is still eating at the buzzer needs 60 minutes of eating to get the 5 tickets for taking part. The minutes are counted from a moment after the start, so they stay just below 60. Somebody who was sick gets the tickets.
- **Lamps** (`ShowStage`): a show switches all lamps of the lot off as if by hand. At the end it switches them on with "not by hand", but that call only ever sets the mark and never takes it back. So automatic lamps stay as they are from then on.
- **Firefighter emergency** (`FireFightingJob.CleanUpJob`): Death is held back for everybody on the lot while the job runs, so that he does not put out the fire. At the end he is called only when one of the Sims the job had trapped has died. A resident or visitor who died lies there for good.
- **Death under water** (`ReapSoulDiving.Run`): the dead Sim becomes a ghost only after drowning or a shark. After any other death, such as old age, Death finds the same Sim again as the next one to reap and makes another grave.
- **A stranger's grave** (`HandleNPCGrave`): away from home it is thrown away five minutes after the reaping, and the Sim's data with it, also while your Sim plays chess for that life or a pet pleads for it. Won or not, nobody can come back.

## The fix

- `showends`: when somebody asks for a concert or convention, and when the next film, show or concert of the town is due, a player's show that nobody in the building performs is ended with the game's own call. A performer counts from the moment he is inside, also after a load. This also repairs a save in which the building hangs already. With a convention, the mark in the job of everybody who does not hold one right now is cleared too.
- `filmseen`: no film moodlet when the order ended without the film being seen or finished.
- `contestbuzzer`: at the buzzer the time of a Sim who is still eating is set to the full length. The game's own code then gives the tickets. The contest also counts for the Sim's experience, which was skipped in the same place. Somebody who was called away before gets nothing, as before.
- `showlamps`: the lamps that were automatic before the show are automatic again afterwards, also when it was broken off; then they are also switched on, as at a normal end. `houselights` (docs/8604, another change) looks after the lamps that were set by hand. The two don't touch the same lamp, and each works without the other. The sentence there that the game leaves automatic lamps alone is not right.
- `firebystander`: after the job, when a dead Sim who is no ghost yet is on the lot and Death is not on his way, he is called with the game's own request. The grade of the job stays.
- `deathwaits`: under water the dead Sim is made a ghost before the reaping ends, as on land. The grave of a stranger waits, visible, until the match, the pet's pleading and the way back to life are over. Then it goes as before.

Not covered: a show that was running when you saved leaves automatic lamps as in the game. An automatic lamp that you switch by hand during a show is automatic afterwards. Bodies left by an older firefighter job stay until the next job on that lot. A mark "holds a convention" whose building no longer hangs stays until the Sim's next convention. The ghost of an elder is still not seen in Death's scene under water.

## Test

Six repros `<switch>-force` with Sims, a stage, a stand and a job of their own; no Sim of the family dies, and a theatre or stadium in which a concert or convention is on is left alone. A film or play of the town is put aside for the check, in the same call. `contestbuzzer` stops at the game's own question before the tickets, it does not count tickets. `firebystander` ends a made-up job, no real fire is fought. `showlamps` runs the game's lamp calls around its own show events, not a whole show.

## Result (2027-01-01, run multi-01b and multi-01c)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `showends` | After a concert the theatre and the stadium stay taken for the next performer, and the performer's job at a convention stops | Free again. A running concert is kept in both |
| `filmseen` | A Sim called out of the cinema still gets the moodlet of the film | Only those who saw it to the end |
| `contestbuzzer` | Who eats until the buzzer gets no tickets and the contest does not count | Tickets, and it counts. Who is called away gets none |
| `showlamps` | After a show an automatic lamp counts as set by hand | Automatic again, also after a show that was broken off. A lamp set by hand stays so |
| `firebystander` | A bystander who dies in a fire is not fetched by Death after the job | Death comes |
| `deathwaits` | An elder under water is to be reaped again at once, and the grave of a ghost in a chess match goes in the middle of it | Once. The grave stays until the match is over; another one goes |

Forced: the game's own code was called for each case. No whole show, contest or fire was played.
