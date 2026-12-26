# 5007: pregmoodunsub, a cleared pregnancy unsubscribes its mood sample (2026-12-22)

Status: built from code, not yet run in game. Switch `pregmoodunsub` (tuning `kPregMoodUnsub`), **default ON** (cleanup
EA forgot, no gameplay change). Counters 43670-43679. Files: `mods/ts3fixes/src/PregMoodUnsub.cs`,
`PregMoodUnsubChecks.cs`, agent step `pregmoodunsub_force`, repro `pregmoodunsub-force`, queue
`tools/harness/queues/force-pregmoodunsub-1222.json`.

## Cause [verified, decompiled 1.67]

- `Pregnancy.Initialize` and `Continue` subscribe `MoodManager_MoodChanged` to `mMom.MoodManager.MoodChanged`. This is the
  mood sample behind the baby's traits.
- Only `GetAverageMoodForBirth` (at the birth) unsubscribes it.
- `ClearPregnancyData` handles an aborted pregnancy (Dispose, travel merge, story progression, mods). It removes the
  alarms, buffs and walk style and nulls `SimDescription.Pregnancy`, but leaves the handler in place.
- So the dead `Pregnancy` and everything it references stay reachable from the mom while she is instantiated, and it
  samples on every mood change. Each later pregnancy adds one more.

## Fix

After EA's `ClearPregnancyData`, the same handler (this `Pregnancy`'s `MoodManager_MoodChanged`) is removed from the mom's
`MoodChanged`, as EA removes it at the birth. The delegate is made through `Fixes.Bind`. The baby's mood score is
unaffected: a cleared pregnancy has no birth.

Overlap: simler90 does not replace `ClearPregnancyData` or `Initialize` (UPDATE242 method diff).

## Counters

| slot | meaning |
|---|---|
| 43670 | handler removed (on) |
| 43671 | would: runtime switch off, a cleared pregnancy still subscribed |
| 43672 | errors |

## Proof status

Not run in game yet. Forced repro `pregmoodunsub-force`: EA's `Pregnancy.Start` runs on an NPC woman, then EA's
`SimDescription.ClearPregnancyData` clears it. The step then reads her `MoodChanged` invocation list for that `Pregnancy`
object. Off: still subscribed, would +1, BROKEN. On: removed, fixed +1, FIXED.
