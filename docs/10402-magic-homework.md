# 10402. Homework finished by magic (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MagicHomework.cs`, checks in `MagicHomeworkChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `magichomework` | on | 91120 / 91121 / 91122 | homework that a witch teen finishes by magic counts as finished |
| `magichomeworkreset` | on | 115490 / 115491 / 115492 | what a homework finished by magic leaves behind no longer finishes the next one at once |

91123-91179 are spare. Both switches share one swap, `Homework.UpdateProgress`; it is installed when one of them is on at load.

## magichomework

- Cause: the magic sets the progress to exactly 100, and EA reports finished homework only when the progress goes over 100.
- When: From half of the homework on a witch teen finishes it by magic in one of two sessions (EA's chance is 0.5). The wish "Do Homework" then stays open, and a punished teen gets no credit.
- Fix: right after EA's step that finishes the homework by magic, EA's event is sent once, and for the teen's own homework EA's credit for a punishment is given, as at the end of homework done by hand. Homework finished before is not reported again.

## magichomeworkreset

- Cause: when the magic works, EA marks the homework (`Homework.MagicallyComplete = true`, in `DoHomework.LoopDel`). Nothing in the
  game takes the mark off again. A pupil keeps the same homework object for the whole school; at the bell `School.FinishWorking` only
  sets its progress to 0 and `Cheated` to false. `UpdateProgress` sets a marked homework to 100 at once.
- When: every witch teen after the first homework finished by magic. From then on each homework is finished at its first step, with the
  end of the magic and its chance of "Singed". The same goes for a teen who is no witch any more, for a friend who does this homework,
  for copying into it, and in the study club. EA's own values (magic only from 50 % progress on, chance 0.5, both from the shipped
  tuning) show that this is not intended.
- Fix, two places in the same method:
  1. Right after EA has set a marked homework to 100, the mark is taken off. `DoHomework.Run` reads it for its magic ending before
     that call and never after it.
  2. Before EA adds progress, a mark on homework with less progress than EA's `kDonePercentage` (read from the game, shipped 50) is
     taken off, and the homework goes on at the normal pace.
- `magichomework` still sees the mark first, so its message is sent as before.

### Can a homework in progress be told from an old mark?

Yes, by the progress. EA sets the mark only from `kDonePercentage` on, and until the magic has ended nothing lowers the progress.
Only the bell, the start of the study club and the start of a day at a daycare set it anew.

| Marked homework | What it is | What happens |
|---|---|---|
| below `kDonePercentage` | an old mark, certain | taken off, homework takes its normal time |
| from `kDonePercentage` to below 100 | magic that was cut off before its end (an old mark would have gone to 100 at its first step) | left alone; EA finishes it at the next step, then the mark is taken off |
| 100 | finished, by magic today or with an old mark | left alone; the next homework starts at 0 and falls under the first row |

Not covered: with an old mark from before the fix, a teen who is called away before the first step of the next homework still gets EA's
magic ending once, with its chance of "Singed"; the homework itself is not finished by it. With a tuning mod that sets `kDonePercentage`
to 0, old marks cannot be told and stay until the next homework, which is finished at once one last time. A homework cut off
by a reset and finished at the next step ends with EA's normal ending, not with the magic one.

### Save and load

The mark is an ordinary field of the homework and is written to the save. The fix only sets it back to EA's own start value and adds
no data. A save with an old mark is repaired at the first step of the next homework, not at load. A save made in the middle of the
magic keeps the mark, and the homework is still finished by magic after loading. Without the mod the save stays valid: marks taken off
stay off, and EA's bug begins again with the next magic. Homework exported with a household never carries the mark
(`ExportContent` does not write it). None of this has been tried in a real save yet.

## Overlap

- `schoolresetday` (docs/9702) is the one that hooks `School.FinishWorking`; `magichomeworkreset` stays away from that method.

- The magic cauldron of the Store reports its finished homework itself and does not go through this method.
- `homeworkwithcount` (docs/9702) hooks two other methods of the same file. A teen who finishes by magic does it alone, so nothing is counted twice.
- simler90's core mod does not replace `Homework.UpdateProgress`.

## Looked at and left alone

- The chance (0.5) and the "Singed" moodlet are EA's design.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-magichomework-1222` and
`force-magichomeworkreset-1223`. The second one lets EA finish a homework by magic (control: that still works), sets the progress to 0
as the bell does and starts the next one, then does the same with an old mark; `School.FinishWorking` itself is not called. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
