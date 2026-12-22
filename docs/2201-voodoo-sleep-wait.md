# 2201. Voodoo doll Bind on a sleeping Sim: any exit reason and a cap end the wait (voodoosleepwait, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `voodoosleepwait` (tunings `kVoodooSleepWait`, `kVoodooSleepWaitMinutes`
= 5 sim-minutes), default ON: a stuck fix that restores EA's evident intent (a waiting Sim can be cancelled and does not
stand all night). Source `mods/ts3fixes/src/VoodooSleepWait.cs` (rule and counters) inside the existing `voodoobindwait`
hook (`EaBugs500.cs`, `E500BindHook`, docs/500); check `Fixes.VoodooSleepWaitCheck run|result`
(`VoodooSleepWaitChecks.cs`). Counters 29648-29651 (block `fixes-29600`, 29652-29655 spare).

## What EA's code does

- [verified, decompiled `Sims3.Store.Objects.VoodooDoll+Bind`] Bind / Rebind (a private nested interaction of the store
  voodoo doll; the picker offers every human teen or older on the lot, sleeping Sims included) ends `RunFromInventory`
  with a wait for the picked Sim: `Simulator.Sleep(0)` and `Actor.LoopIdle()` while the picked Sim `IsSleeping`. The
  loop reads no exit reason and has no time limit. After it, the bind social is queued on the caster.
- [verified, ExitReason enum] `voodoobindwait` (docs/500, ON since the 2026-12-10 import) already runs the same wait
  first in its hook and ends it on `ExitReason.Canceled` (`UserCanceled | CanceledByScript | CancelledByPosture`) or a
  destroyed sleeper. Every other exit reason (`HigherPriorityNext` when the player or EA pushes something ahead,
  `InterruptionRequested`, `PriorityOverride`, ...) is not read, and nothing bounds the wait.
- [verified] The curse, bless and other doll spells (`VoodooDollInteraction.RunFromInventory`) have no such wait; the lead
  that named them is wrong for those.

In play: binding a sleeping Sim keeps the caster idling next to the doll until the victim wakes (a whole night). A
queued action that should take over (HigherPriorityNext) does not end it; only a plain cancel does, and only with
`voodoobindwait` on.

## Fix

No second swap: the rule runs inside `voodoobindwait`'s existing hook of `VoodooDoll+Bind.RunFromInventory`. Each look
of the wait (before EA's `Sleep(0)` / `LoopIdle`), after `voodoobindwait`'s own test: any exit reason of the caster, or a
destroyed victim, or `kVoodooSleepWaitMinutes` sim-minutes since the wait began, ends it; the interaction returns
false, EA's own failure return (as its other early outs). A victim that wakes in time goes on into EA's body, whose loop
then passes at once. With `voodoobindwait` off and this switch on, the hook runs the wait with this rule alone (it also
ends on a cancel and a destroyed victim). With both off, EA's body runs and the hook counts "would".

- No EA tuning value changes. The cap is ours (`kVoodooSleepWaitMinutes`).
- No player order is blocked: the bind of a sleeping Sim still starts and still waits; it ends only on the caster's own
  exit reason (a cancel or the next pushed action) or the cap, as a refused bind ends. The player can bind again.
- Applies to every caster, household included (docs/1024: caps and EA bug fixes apply to all Sims; this is no teleport,
  fake or save change). Bind needs the picker, so the caster is in practice a player-directed Sim.
- Not built: the lead's "Improve" (a sleeping target greyed out). The sleeping Sim is a picker row, not the Test's
  target, so it would mean filtering EA's picker: it changes what the player may pick, beyond a small fix.

## Counters

| slot | meaning |
|---|---|
| 29648 | would: switch off, a Bind on a sleeping Sim this rule would end (once per wait; with `voodoobindwait` also off, every such Bind) |
| 29649 | waits ended by an exit reason `voodoobindwait` does not test (or by a cancel / gone victim with `voodoobindwait` off) |
| 29650 | waits ended at the cap |
| 29651 | errors |

`voodoobindwait`'s own counters (4020 ended on cancel or gone, 4021 waits on EA's body with it off) are unchanged.

## Saves made inside the old body (corrected 2026-12-22)

A Sim saved while waiting in Bind sleeps inside `E500BindHook.RunHook`. The released body is kept as `RunHook_v036`, so the game finds the saved frame again and the Sim goes on instead of being restarted.

## Repro and checks

- Forced repro `voodoosleepwait-force` (tools/harness/repros.json; agent step `voodoosleepwait_force`,
  `mods/ts3agent/src/plugin/Handlers/ForceVoodooSleepWaitHandlers.cs`), queue `tools/harness/queues/force-voodoosleepwait-1222.json`.
  The doll is store content the test game may not have, so the step calls the patched method on a Bind built by
  reflection (caster = the active Sim, pick = the nearest other awake human teen or older with its sleep flag set, no
  doll) while the caster holds a `HigherPriorityNext` exit reason. Off arm (both switches off): would 29648 up, verdict
  BROKEN; EA's body then returns at its doll null test, so the hang itself is not shown. On arm: the wait ends at its
  first look (29649 up), Bind returns false, verdict FIXED. Errors 0 in both.
- The cap is checked offline: `VoodooSleepWaitCheck run` (rule rows: exit reason or gone ends at once, under the cap
  waits, at the cap ends).
- Not run in game yet.
