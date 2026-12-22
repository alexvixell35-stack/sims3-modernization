# 11203. Days without school, and the curfew (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SchoolDaysOff.cs`, checks in `SchoolDaysOffChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Shipped values [verified, tuning XML]:

- `kTeenStartCurfewHour` 23 and `kTeenEndCurfewHour` 6: "Hour of day when teen curfew starts", "ends".
- `kAfterschoolActivityLength` 2: "How long after school activities last in hours".
- `kHoursBeforeAutonomyPushesToGoWork` 1: the trip counts as one hour while EA has no history for the job.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `snownobus` | on | 99050 / 99051 / 99052 | a snow day without a school bus: the notice comes and nobody is sent to school |
| `clubdayoff` | on | 99053 / 99054 / 99055 | the panel does not say "missing the after-school activity" on a holiday or a day off |
| `latejobcurfew` | on | 99056 / 99057 / 99058 | a job with late hours frees a teen from the curfew only while at work or on the way |

99059-99069 are spare.

## snownobus

- Cause: the snow day notice sits inside the branch for children with a bus. The other branch does not look at the snow and plans the trip to school.
- When: A family without a carpool on a snow day: no notice, no sound, no snow day event, and at the usual time the child is sent to a school that refuses him.
- Fix: the child without a bus gets EA's two lines for a snow day (notice with sound, event), and the plan for the trip is dropped. The Sims who see the notice are the same as with a bus: only the played family.

## clubdayoff

- Cause: the text asks for the weekday and the hour. Only a snow day is left out.
- When: On Snowflake Day, a day of vacation or a sick day the panel of a child with a club says from 15:00 to 17:00 that he is missing it. Text only.
- Fix: on a holiday, and on a day EA itself counts as off (vacation, unpaid leave), the panel shows the ordinary text, "hours until school". EA has the same way out for the day of a field trip, and the fix uses it. EA forgets the day off at the end of school, so the fix notes it there; after a load in these two hours only holidays are known.

## latejobcurfew

- Cause: EA wants a teen at work not to break the curfew, but asks only whether the hours of the job touch it, not whether he is at work.
- When: A teen with an evening job is never out after curfew: no moodlet, no police, not on days off either.
- Fix: EA's own question is asked once more without the job. The job still counts while the teen is at work, on the way there, and after the shift for as long as EA's own average trip for this job takes. At home, at a friend's, with a parent or on the way home nothing changes.

## Overlap

- `snowdayoff` (#1119) hooks the same two school alarms and takes the day off; it says nothing to the player and leaves the alarm for the trip. Both work together in any order: each calls the original and looks at EA's flag afterwards.
- `recitalbus` (#1440) and the school PRs #1802 / #1814 answer whether a Sim has a club on a day. `clubdayoff` only asks, it does not hook that method.
- docs/data/mod-method-diff.csv: simler90's core mod changes none of these methods. Its players see the same.

## Looked at and left alone

- A sick day has no mark of its own in EA's code: it counts here only when EA books it as a day off.
- Rain at a park without a front door sends the family home one by one: EA's choice, left as it is.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
