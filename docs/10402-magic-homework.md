# 10402. Homework finished by magic (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MagicHomework.cs`, checks in `MagicHomeworkChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `magichomework` | on | 91120 / 91121 / 91122 | homework that a witch teen finishes by magic counts as finished |

91123-91179 are spare.

## magichomework

- Cause: the magic sets the progress to exactly 100, and EA reports finished homework only when the progress goes over 100.
- When: From half of the homework on a witch teen finishes it by magic in one of two sessions (EA's chance is 0.5). The wish "Do Homework" then stays open, and a punished teen gets no credit.
- Fix: right after EA's step that finishes the homework by magic, EA's event is sent once, and for the teen's own homework EA's credit for a punishment is given, as at the end of homework done by hand. Homework finished before is not reported again.

## Overlap

- The magic cauldron of the Store reports its finished homework itself and does not go through this method.
- `homeworkwithcount` (docs/9702) hooks two other methods of the same file. A teen who finishes by magic does it alone, so nothing is counted twice.
- simler90's core mod does not replace `Homework.UpdateProgress`.

## Looked at and left alone

- The chance (0.5) and the "Singed" moodlet are EA's design.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
