# 2602. Afraid of the Dark trait exclusions (afraiddarkocc, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `afraiddarkocc` (tuning `kAfraidDarkOcc`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/AfraidDarkOcc.cs`, check `Fixes.AfraidDarkOccCheck run|result`
(`AfraidDarkOccChecks.cs`).

**This switch wires up a tunable EA tuned but never read.** With it on, Coward vampires and werewolves no longer get the
Afraid of the Dark moodlet.

## What EA left unwired

- [verified, decompiled `Sims3.Gameplay.Controllers.LunarCycleManager`] `kDisableAfraidOfDarkTraitList` is a private
  tunable with the comment "Tunable list of traits that prevents a sim from getting the afraid of the dark buff". Code
  default: Brave, Daredevil.
- [verified, extracted tuning, not committed] the shipped tuning sets it to Brave, Daredevil, VampireHiddenTrait,
  LycanthropyWerewolf (Supernatural's night creatures).
- [verified, whole-tree search of the decompiled assemblies and an IL sweep] nothing reads the field.
- [verified] the buff's two sources are `SimUpdate`'s outdoor environment check and its room light check; both test only
  `HasTrait(Coward)`. `BuffAfraidOfTheDark.ShouldAdd` tests only SomeoneToWatchOverMe with a PromiseToProtect Sim nearby,
  and OneWithNature. So a Coward vampire or werewolf in the dark gets the moodlet.

## Fix

A swap of `BuffAfraidOfTheDark.ShouldAdd` with an original stub. After EA's answer, when it is true, the hook returns false
if the Sim has a trait in EA's list (read at use from the tuned field; no EA tuning value changes).

- Coverage [verified, decompiled `BuffManager.AddBuff`]: `ShouldAdd` runs before the buff is added and before an existing
  instance is refreshed, so every source is covered. A Sim who already has the buff (an older save) is not refreshed and
  the moodlet runs out on EA's own timeout.
- Brave and Daredevil conflict with Coward, so in practice only vampires and werewolves change.
- Player orders: untouched (a buff gate only).
- Scope: all Sims, household included (a tunable restored; not a teleport, a fake or a save change; CLAUDE.md, docs/1024).
- Cost: the hook goes in only when the switch is on at load; it runs only when EA's own gate says yes.
- Unbounded worlds: per-Sim work only.

## Counters

| Slot | Meaning |
|------|---------|
| 13720 | buff refused for a listed trait, NPC |
| 13721 | the same, household or selected Sim |
| 13722 | errors, or the list could not be read (EA's answer kept) |
| 14340 | would: switch off at run time (hook in), EA let the buff onto a Sim with a listed trait |

## Proof status

Built 2026-12-21 from code, not yet run in game. Forced repro `afraiddarkocc-force`, queue
`tools/harness/queues/force-afraiddarkocc-1221.json`. The agent step `afraiddarkocc_force` adds AfraidOfTheDark through
`BuffManager.AddElement` to a Sim with a listed trait. Off: the Sim gets the buff, would 14340 counts. On: the hook refuses
it, fixed 13720/13721 count. Errors 13722 stay 0.

