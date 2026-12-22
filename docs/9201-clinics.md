# 9201. Clinics, house calls and lectures (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Clinics.cs`, checks in `ClinicsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Two player sources describe `clinicclosing`: the Medicine page of The Sims Wiki and a thread on nraas.net (search summaries only, not opened; reports, not facts). The code path was read end to end.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `clinicclosing` | on | 79060 / 79061 / 79062 | patients still waiting when a clinic closes do not count against the doctor |
| `clinicagain` | on | 79063 / 79064 / 79065 | a clinic whose trip was cancelled can be held after all |
| `clinicend` | on | 79066 / 79067 / 79068 | a clinic ends on time, also when the doctor was reset |
| `clinicquit` | on | 79069 / 79070 / 79071 | quitting, being fired or retiring during a clinic or an emergency ends it cleanly |
| `housecallstale` | on | 79072 / 79073 / 79074 | a house call does not go to a patient who died, moved or belongs to another call |
| `housecallpatient` | on | 79075 / 79076 / 79077 | a house call picks a patient who is at home and awake |
| `housecallhold` | on | 79078 / 79079 / 79080 | the patient waits again after a break while the doctor is on the way or there |
| `lecturecount` | on | 79081 / 79082 / 79083 | a lecture that runs over the end of the day counts once |
| `lecturehour` | on | 79084 / 79085 / 79086 | the lectures of the day are counted at the end of the shift the teacher has now |
| `autographload` | on | 79087 / 79088 / 79089 | a game saved during an autograph session loads without an error |
| `autographclosing` | on | 79090 / 79091 / 79092 | fans still waiting when an autograph session closes are not turned down |

79093-79119 are spare.

## clinicclosing

- Cause: at closing time the clinic tells the waiting patients to go in the same way in which a patient gives up, and each one takes performance and friendship from the doctor.
- When: The clinic fills its own queue up to eight patients, so at closing time there is always one. The message says "fantastic job" and gives 14 points; a minute later the queue takes 25 to 40 points for vaccinations and 75 to 120 for a free clinic.
- Fix: once the clinic is closed, the waiting patients just leave. A patient who gives up during the clinic still counts, with EA's values.

## clinicagain

- Cause: the clinic is opened when the doctor sets off, and closed for good when the trip fails for any reason; the job stays open and counts as begun, so nothing opens the clinic again.
- When: The doctor is hungry and the player cancels the trip. The next trip to the job leads to an empty lot: no patients, no way to finish, and while the doctor waits there the job never runs out.
- Fix: when the clinic closed before the doctor arrived, the job goes back to "accepted, not begun". "Go to the job" then opens it again with EA's own code. Loaded saves with such a job are repaired ten minutes after the load.

## clinicend

- Cause: the timer of the clinic belongs to the doctor and is deleted when the doctor is reset.
- When: The doctor gets stuck and is reset: the clinic goes on day and night, because a job does not run out while its Sim is there.
- Fix: a second timer that does not belong to the doctor closes the clinic a few minutes after EA's time, if EA's timer has not. For a clinic that was open at a save, the full time starts again at the load.

## clinicquit

- Cause: the end of a clinic gives points to the career of the doctor without a look whether there is still one.
- When: A doctor quits, retires or changes the career while a clinic is open: a script error, and the rest of leaving is left out: other jobs stay, the beeper stays, the old career goes on listening. After a change, the points would go to the new career.
- Fix: without a medical career there are no points, only the message. The same holds for a doctor who quits during a medical emergency on a lot.

## housecallstale

- Cause: the career remembers one patient and one address, and only a finished exam clears them.
- When: The patient of an unfinished house call dies, moves out or is deleted: the next call and every follow-up by phone still want this Sim, and the phone ends with a script error each time. A second booking keeps the patient of the first one at the new address.
- Fix: patient and address are checked before they are used, and each call uses its own address. When nobody lives there any more, a follow-up by phone goes to anybody in town, as the first call does.

## housecallpatient

- Cause: the search leaves out Sims at school, but not Sims at work, and it accepts adult pets.
- When: The doctor drives to the house and waits for somebody who is on shift until the evening, while the rest of the family is at home.
- Fix: EA's own list of valid patients, but the best kind first: awake at home, then at home, then somewhere else, then at work. Pets are left out. When all residents are equal, EA's random pick stays.

## housecallhold

- Cause: the patient is told to wait at the mailbox once, for three hours; when a need ends this wait, nothing holds the patient any more.
- When: The patient goes in for a snack, then to the park. The doctor stands at an empty house.
- Fix: every ten minutes, while the doctor is on the way or on the lot: a patient who has nothing to do, or has left the lot on her own, gets EA's own wait again. A need at home, a social with the doctor and any order come first.

## lecturecount

- Cause: the count of the day is set back to zero at the end of the shift, but the running lecture compares with the count it started from.
- When: A teacher who lectures until the end of the shift gets the lectures of the tone counted a second time, one per step of the clock.
- Fix: the running lecture goes on from where it was; what was counted is not counted again.

## lecturehour

- Cause: the alarm that closes the day of lectures is set once, at the first level, and never moved.
- When: Levels 1 to 4 end at 14:00, levels 5 to 7 at 15:00, level 10 at 11:00. A teacher promoted to level 5 has the day of lectures closed an hour before the end of each shift, inside a running lecture.
- Fix: the alarm moves with the shift when the level changes.

## autographload

- Cause: the session walks through two lists after a load that exist only once a fan has come and once a fan was interrupted.
- When: Save during an autograph session, load: a script error, and whatever else waits for the same moment of the load behind it is left out.
- Fix: the two lists are made before EA walks through them.

## autographclosing

- Cause: the same code as in the clinics: at closing time every fan in the queue counts as turned down.
- When: A writer or star ends a good session, and everybody still in the queue loses 50 points of friendship and throws a tantrum.
- Fix: as for the clinics.

## Overlap

- simler90's core mod replaces `Medical.IsValidTarget` (it leaves out pets, too) and `Medical.VictimTest`. Neither is swapped here; the picker calls whichever version is installed.
- docs/8802 (`housecallload`) gives the follow-up exam back after a load; it swaps other methods. Merge in any order.
- docs/9200 (`jobtagoffhours`) lets a house call start after the shift; `jobendnote` says so when a house call finds nobody.
- `BringRandomSimsToSession` is swapped in SeasonFix1214.cs; not touched here.

## Looked at and left alone

- Patients who leave because the doctor takes longer than 45 to 75 minutes to arrive count as refused. The comment on this tuning only says that they are "released to autonomy", but the penalty is in the code of the wait itself, so it is left.
- A cancelled trip pays the 10 of the task. Harmless.
- `FilmCareerSituation` counts Sims who were on the lot already as if they had been sent for, and so invites a few too many. Harmless.
- Film auditions and movie promotions do not close when the trip fails: checked, clean.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
