# 8503. Blog and smartphone apps (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PhoneFixes.cs`, checks in `PhoneFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `blogtravel` | on | 72090 / 72091 / 72092 | a blog begun or sold on a trip is the same blog at home |
| `askcooldown` | on | 72093 / 72094 / 72095 | "Ask followers" waits per Sim, not for the whole town and not across saves |
| `selfphotostuck` | on | 72096 / 72097 / 72098 | the Sim stops posing when the picture could not be taken |
| `groupsrefresh` | on | 72099 / 72100 / 72101 | the social groups app shows the same members for a day, as tuned |

72102-72119 are spare.

## blogtravel

- Cause: MergeTravelData copies title, followers, posts and photos, but not the type of the blog, and "has a blog" is the type; which types reached five stars is neither written for the trip nor merged.
- When: Begin a blog at the university and come home: followers and title are there, and every blog action says there is no blog. Sell one there, and at home it is back with no posts.
- Fix: after EA's merge the type of the blog is taken from the trip as well, like all other blog data. Which types have reached five stars travels with the Sim under a key of its own and is joined with what he had at home, so nothing is lost. A trip file without that key reads as before.

## askcooldown

- Cause: the time until the next use is a field of the one shared definition of "Ask followers for help with school" and of "Ask followers for more donations".
- When: Two students in one house: when one has asked, the option is greyed out for the other for one to two hours. Load an earlier save in the same session: it can stay greyed out for days.
- Fix: each Sim has his own waiting time, with EA's length. When a Sim looks at the option, his own time is put where EA's test reads it, so test and text stay EA's. A world load begins with no waiting times; EA does not save them either. A time further away than the longest wait of that order (`kMaxMinsBeforeWeCanAskAgain`) can only come from another save and counts as no wait.
- One switch: #1741 had a second one for the same defect, `followercooldown`. It is taken out there; its rule for a time from another save is the one above.

## selfphotostuck

- Cause: TakeSelfPhoto waits until the pose is taken off the phone; MakeSelfPhotoOneShot does that only after a picture that worked, for a selectable Sim, and on the first phone in the pocket.
- When: The picture fails, the poser is an NPC, or he carries two phones: he stands with the phone in his hand until he is cancelled.
- Fix: once the picture task is over and the pose is still set, the pose data of this phone is reset with EA's own `ResetPhotoData`, as after a picture that worked.

## groupsrefresh

- Cause: the app compares the clock with the time of the last choice (kDaysToWaitToUpdateSims, 1 day), and nothing ever sets that time; an empty place in a small group also counts as a name that is gone.
- When: From the second day on the nine members change every time the app is opened, so the Sim you wanted to call is gone.
- Fix: the time is set when the members are chosen, and an empty place no longer forces a new choice. A name that no longer exists still does, and so does EA's test for the Sim who holds the phone.

## Overlap

- simler90's core mod changes `SocialNetworkingSkill.MergeTravelData`, `ExportContent`, `ImportContent` and `DecayFollowers` and fixes the blog type and the types done as well (docs/data/mod-method-diff.csv). The swaps stack: `blogtravel` runs after that code, finds the right values, and does nothing. Players with that mod see no difference, and the counters stay at 0 there. In our test install, which has the mod, the off arm of `blogtravel-force` can therefore end as NOBUG; run it without the mod.
- simler90's core mod also has its own fix in `PhoneSmart.MakeSelfPhotoOneShot`. `selfphotostuck` looks at the phone afterwards and acts only when a pose is still set. The same note for the off arm.
- #1202 (`blogrelisten`) starts the listeners of a saved blog again, and #1498 (`smartapphand`) handles the phone in the hand; both touch other methods.

## Looked at and left alone

- `CaptureTheMoment` loses its handset when the Sim is reset, like the Mind Melder phone of docs/8502. The handset is a local variable of `Run` and nothing names its owner: follow-up.
- The Sim finder, video, resume, study, repair and photo menu apps were read to the end: no further fault. The two random traits the Sim finder adds to its search are cleared by the dialog.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `askcooldown-force` also puts a wait of three days on the Sim himself, as a save with a later clock would leave it (would 2 / fixed 2); it needs no other switch off.
