# 5006: groupieclear, a group forgets its Excellent Groupie when that Sim leaves (2026-12-22)

Status: built from code, not yet run in game. Switch `groupieclear` (tuning `kGroupieClear`), **default ON** (restores
EA intent). Counters 43660-43669. Files: `mods/ts3fixes/src/GroupieClear.cs`, `GroupieClearChecks.cs`, agent step
`groupieclear_force`, repro `groupieclear-force`, queue `tools/harness/queues/force-groupieclear-1222.json`.

## Cause [verified, decompiled 1.67]

- `GroupingSituation`'s periodic group check sets `mExcellentGroupieId` to the first participant with the ExcellentGroupie
  trait, only while it is 0.
- While it is non-zero, `GetLeavingHappiness` loosens every member's unhappy-exit limits
  (`TraitTuning.ExcellentGroupie*` modifiers), and the end-of-group message names that Sim (`GroupEpicFailAppend` and
  siblings).
- Nothing clears it: not `OnParticipantRemoved`, `RemoveFromParticipantList` or the leader swap. After the groupie goes
  home, the rest of the group keeps the bonus, and the final message credits a Sim who left. Another Excellent Groupie
  in the group is never picked, because the check runs only while the id is 0.

## Fix

After EA's `OnParticipantRemoved`, which has already scored and shown the leaving Sim's own result, the id is set back to
0 when it is the leaving Sim's. EA's next group check then picks another Excellent Groupie in the group, if there is one.
Tuning values are untouched.

Overlap: simler90 replaces `StartGroupingSituation` and `DoesGroupingSituationExistForFamily`, not
`OnParticipantRemoved`; no conflict.

## Counters

| slot | meaning |
|---|---|
| 43660 | cleared (on) |
| 43661 | would: runtime switch off |
| 43662 | errors |

## Proof status

Not run in game yet. Forced repro `groupieclear-force`:
- The selected Sim groups with two NPCs through EA's `StartGroupingSituation`.
- The first NPC is set as the Excellent Groupie (the value the check sets for that trait).
- That NPC leaves through EA's `LeaveGroup` while the other stays.
- Off: the group still names the gone Sim, would +1, BROKEN.
- On: the id is 0, fixed +1, FIXED.

Cleanup ends the group.
