# 2136. ShowStage Chat With Audience cooldown lost with the performer (stagechatcooldown, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `stagechatcooldown` (tuning `kStageChatCooldown`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/StageChatCooldown.cs`, check `Fixes.StageChatCooldownCheck run|result`
(`StageChatCooldownChecks.cs`). Found by the 2026-12-22 "leaks" sweep (state on a long-lived owner that only an alarm on a
shorter-lived Sim object undoes); same shape as `conventioncooldown` and `simalarmstale` (docs/2410), which did not list ShowStage.

## EA's code

- [verified, decompiled `ShowStage+ChatWithAudience`] The stage holds the cooldown state: `SimChatCoolDownAlarm` (a handle) and
  `SimChatCount` (chats left). `Run` arms the 15-minute cooldown (`kChatWithAudienceCoolDown`) only when the handle is invalid.
  While it is set, each chat takes one off the count, and a chat at a count of 0 or less fails (performance progress down, negative
  show reaction).
- [verified] The alarm is added to `AlarmManager.Global` with the performer (`Actor`) as owner and `AlwaysPersisted`. Its callback
  `ChatCoolDownFinished` is the only code that sets the handle invalid and the count back to `kNumChatWithAudience` (2), apart
  from the stage's own `Dispose`.
- [verified, decompiled `AlarmManager`] the manager drops every alarm of a disposed owner. When the performer's Sim object goes
  within the 15 minutes (an NPC performer goes home and despawns, a household is rebuilt after a trip), the stage keeps the handle
  for good, and it is saved with the stage. The count then only goes down: after it runs out, every Chat With Audience on that
  stage fails, for every performer, for ever.
- [verified] Second defect, same members: the count field starts at 0, not at `kNumChatWithAudience`. On a new stage the first
  chat gives `kPerformanceIncChat * 0/2` (no progress) and a second chat within 15 minutes fails, until the first cooldown has run
  once. EA's callback shows the intended starting value: a full count with no cooldown running.

## Fix

A swap of `ShowStage+ChatWithAudience.Run` (method-body swap with an original stub). Before EA's body:

- a set handle under which `AlarmManager.Global` keeps no `ChatCoolDownFinished` timer for this stage is treated as a finished
  cooldown: handle invalid and count `kNumChatWithAudience`, the result of EA's own callback (counter 28620);
- an invalid handle with a count of 0 or less gets the full count (counter 28621).

Then EA's `Run` runs unchanged (it arms a new cooldown under the current performer). A pending timer, or an alarm table that
cannot be read, keeps EA's state. The handle is written directly, never through `RemoveAlarm` (the number could belong to another
alarm). The stage is a world object, not Sim data, so there is no household variant. No EA tuning value changes. Player orders:
the fix only repairs the stage's counters before the player's or the NPC's chat runs; it never blocks or redirects one.

- Cost: the hook goes in only when the switch is on at load; per chat one dictionary lookup under the handle.
- Unbounded worlds: per-stage state, nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 28620 | stale handle repaired |
| 28621 | zero count repaired (new stage) |
| 28622 | would: either case seen with the runtime switch off (EA's state kept) |
| 28623 | errors (EA's state kept) |

## Proof status

Forced repro `stagechatcooldown-force`, queue `tools/harness/queues/force-stagechatcooldown-1222.json`. The agent
step `stagechatcooldown_force` makes a ShowStage by its key if the town has none (the buy catalogue does not list it; undo
removes it), gives it a dead cooldown handle and one chat left, then calls EA's own
`ChatWithAudience.Run` for an NPC with no performance career (EA's body returns false at its career check, before any animation
or use of the cooldown). Off must show `would` 28622 up and the handle still set; on `fixed` 28620 up, handle invalid and 2
chats left; errors 28623 at 0. `StageChatCooldownCheck result` logs that line. Built from code, not yet run in game.
