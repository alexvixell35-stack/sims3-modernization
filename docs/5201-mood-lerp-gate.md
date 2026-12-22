# 5201. Mood lerp: feral event for every Sim, per-frame HUD rebuild, cut plumbbob fade (moodferalgate / moodlerpgate / plumbbobfade, 2026-12-22)

Status: built from code, NOT RUN in game. One swap of `MoodManager.UpdateMoodLerp(float, bool)` in
`mods/ts3fixes/src/MoodLerpGate.cs`, installed when one of its three switches is on at load; each switch works on its own at
runtime, and with all three off at runtime EA's own method runs (the counters only watch). All three **default ON**.
Counters 44810-44829 (block `fixes-44810`). Checks `Fixes.MoodFeralCheck`, `Fixes.MoodLerpGateCheck`,
`Fixes.PlumbbobFadeCheck` (`run|force|result`).

EA's lerp maths, the mean-spirited target offset, the trait-chip mood rule, the clamps, `RobotMoodChanged` and the order of
EA's steps are kept as EA wrote them. No tuning value changes (`kMoodBarLerpPerSimMinute`, `kPlumbbobMoodRanges`,
`kPlumbbobColorRanges`, `kPlumbbobColorChangeTime` and `LycanWerewolfFeralMoodMin` are read from EA).

## moodferalgate (tuning `kMoodFeralGate`)

- [verified, decompiled `UpdateMoodLerp`] when the mood is below `TraitTuning.LycanWerewolfFeralMoodMin` (-40) and the Sim has
  no What Just Happened buff, EA sends `EventTypeId.kMoodTransformation` and then calls `OccultWerewolf.ForceTransformation`,
  ignoring its result. There is no werewolf test before the event. It runs on every lerp: every frame for the active Sim,
  every `UpdateMood` for the others.
- [verified] `ForceTransformation` returns false at once for a non-werewolf, and also when a transformation is already
  queued; for a werewolf it builds a `TransformationToWerewolf` instance and runs its `Test`, which refuses wolf form
  (`BuffNames.Werewolf`), pregnancy and swimming.
- [verified] EA's two other senders of `kMoodTransformation` (`BuffStressed` and the full-moon path) send it only after a
  transformation was queued. The DnP primitive listening on it (203586872) therefore fires for any sad Sim, every lerp.
- Fix: only a werewolf in human form gets EA's `ForceTransformation`; the event goes out only when it returned true.
  Counters: 44810 would (switch off: event for a Sim that cannot transform), 44811 fixed (skipped), 44812 transformed.

## moodlerpgate (tuning `kMoodLerpGate`)

- [verified, decompiled `SimUpdate`] the active Sim's `UpdateMoodLerp(dt, shouldUpdateUI: true)` runs every frame. EA fires
  `MoodChanged` unconditionally. For the selected Sim the HUD's `SimInfo.OnMoodChanged` runs
  `HudModel.UpdateSimInfo(MoodChange)`, which rebuilds the occult info, celebrity, the mean-trait penalty and the six motive
  rows (UI value and arrow), and fires `SimMotivesChanged`. `World.UpdateMoodState` is also sent every frame.
- [verified] the motive bars are refreshed only through this event (`SimUpdateContext.MotivesChange` has no user), so a gate
  on the mood value alone would freeze the bars.
- Fix: `MoodChanged` goes out when the mood value, a UI mood axis, or a motive's `UIValue` / `UIArrow` of that Sim moved since
  the last send, when the Sim changed, or once a sim minute. The comparison walks the motive dictionary without allocating.
  `World.UpdateMoodState` goes out when the mood, band, in-world state or Sim changed, or once a sim minute.
  Counters: 44814 would (switch off: sent with nothing changed), 44815 fixed (skipped), 44816 sent, 44817 mood state skipped.
- Side effect [verified code]: `BeingRiddenPosture.OnHorseMoodChanged` rolls a throw chance per `MoodChanged` of the ridden
  horse; while the selected Sim is a ridden horse with a steady mood it now rolls on changes and once a sim minute instead of
  every frame (EA's throw rate was tied to frame rate; docs/2038). Pregnancy's subscriber reads only whole values.

## plumbbobfade (tuning `kPlumbbobFade`)

- [verified, decompiled `UpdatePlumbbobColorTransition`] on a band change EA sends the new colour with the tuned
  `kPlumbbobColorChangeTime` (0.5 s); on every other frame it sends the same colour with a 0 s `SetColorTint`.
- [inferred, visual not measured] the next frame's 0 s tint ends the 0.5 s fade at once, so EA's tuned fade never plays.
- Fix: the 0 s re-send only when the Sim, ensorcelled state, in-world state or band changed since the last send; a band
  change still sends EA's fade. Counters: 44818 would (switch off: 0 s tint re-sent), 44819 fixed, 44820 fades started.

## Overlap

- `motivelerpnocopy` (PR #1480) swaps `Motives.UpdateMotiveLerp`, a different method; both run in SimUpdate's active-Sim
  loop and stay compatible as separate switches.
- `BMtHook` (Batch589bLogic.cs) wraps `MoodManager.UpdateMood`, the caller of this lerp for non-active Sims; no conflict.

## Forced repros (not yet run)

| Repro / queue | Force | Off | On |
|---|---|---|---|
| `moodferalgate-force` / `force-moodferalgate-1222` | NPC human, not a werewolf, axes set to a settled -60 (restored), one lerp | would +1, BROKEN | fixed +1, FIXED |
| `moodlerpgate-force` / `force-moodlerpgate-1222` | selected Sim: one settle lerp, then 5 lerps of 0.001 sim minute | would +5, BROKEN | fixed +5, FIXED |
| `plumbbobfade-force` / `force-plumbbobfade-1222` | same, same-band frames | would +5, BROKEN | fixed +5, FIXED |
