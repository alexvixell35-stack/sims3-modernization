# 12662. Four small slips: the butler's bed, the school greeting, the exam cheer, the lottery statue (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2372a, solo-2372b). Sources `mods/ts3fixes/src/SmallSlips2.cs` and `SmallSlips2Checks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game, all rare and small. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `butlerbed` | on | 121470-121472: beds left to a butler who is gone (off) / free again (on) / errors |
| `schoolgreeting` | on | 121473-121475: records that lost a finished school (off) / kept it (on) / errors |
| `examcheer` | on | 121476-121478: cheers after an exam that was not passed (off) / not played (on) / errors |
| `lottostatue` | on | 121479-121481: awards to the Sim who has the statue (off) / left out (on) / errors |

## What happens

- **Butler's bed** (`ButlerSituation.UnsetButlerBed`): the player can give the live-in butler a bed. The game takes it back when he is dismissed, fired or done. When he dies, the job ends in `ServiceSituation.CleanUp` alone and the bed stays his. Nobody goes to sleep by himself in a single bed that has an owner, until the player sets a new one.
- **School greeting** (`BoardingSchool.SchedulePickUp`): the student gets a new record, and its constructor takes nothing over from the old one. A child who finished the military or the free school and goes to another school as a teen loses the greeting he learned there (Salute, Peace Sign; `SocialTest` reads the finished schools). Staying in the same school keeps the record.
- **Exam cheer** (`TakeTestInRabbitHole.AfterExitingRabbitHole`): the student cheers on the way out when he has the moodlet With Flying Colors. It lasts four hours. With two or more courses a day it can still be there from the first exam when the second one is broken off, ended by being caught cheating, or failed.
- **Lottery statue** (`PhilanthropistRecordData.OnWonLotto`): the statue is for a Sim who has donated enough and won the lottery. `OnDonated` leaves out the Sim who has it, `OnWonLotto` does not. Each further win brings the message and the visitor from the future again.

## The fix

- `butlerbed`: the end of every butler job takes the bed back, with the call the game uses. A butler who lives in the house by then keeps it.
- `schoolgreeting`: after an enrolment the new record gets the finished schools of the old one.
- `examcheer`: the game tells the course when an exam was passed. Only then the student cheers. Without the moodlet the game's own choice stays.
- `lottostatue`: `OnWonLotto` leaves out the Sim who has the statue. When another Sim got it in between, he can win it back.

`examcheer` shares `AcademicCourse.AdjustAcademicPerformanceForTest` with `termlenguard` (`TlCourseHook.TestHook`), whose hook lies over ours and always calls it.
`butlerbed` shares `ServiceSituation.CleanUp` with `serviceshowalarm` and `servicefadewalk`.

Not covered: beds and school records that were lost before the fix. A game saved and loaded in the moment between a passed exam and the way out shows the sad animation once.

## Test

- `butlerbed-force`: a made butler with a job and a bed is taken out of the world with the call that ends every death; then the owner of the bed is read. The death itself and the reaper are not played.
- `schoolgreeting-force`: the game's own enrolment, with Yes pressed in its question, for a pupil of the family; then the record is read and the enrolment taken back.
- `examcheer-force`: the selected Sim plays the way out three times: without the moodlet, after a passed exam, and with the moodlet of the first exam only. No exam is sat. Which animation it was is taken from the rule the game goes by; the length of each on the game clock is printed beside it. When one of them took no time, nothing was played and the check says SETUP. The length shows that an animation ran, not which one.
- `lottostatue-force`: the game's handler for a lottery win on a record of its own: nothing donated, enough donated, has it already, lost it to another. Awards are counted, not shown.

## Result (2026-12-31, runs solo-2372a and solo-2372b)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `butlerbed` | A butler with a bed is taken out as at the end of a death | The bed stays his | The bed is free |
| `schoolgreeting` | Finished the military and the free school, then enrolled in the art school | No finished school on record | Both on record |
| `examcheer` | First exam passed, next one broken off | Cheers | Is sad |
| `examcheer` | No moodlet; exam passed | Sad; cheers | The same |
| `lottostatue` | Lottery win, has the statue already | Given again | Not given |
| `lottostatue` | Nothing donated; donated enough; statue went to another Sim | 0; 1; 1 given | The same |

Forced: the check calls the game's own steps, no real death, exam or lottery. For the greetings the school record is read, not the menu. Not seen in a natural run.
