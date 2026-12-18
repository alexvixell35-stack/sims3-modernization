# 2097. Zombie flag without a buff, and the leaked zombie-dance stereo (`zombieflagsync`, `zombiestereoleak`)

**Status:** built from code 2026-12-18, default off, NOT RUN in game. Branch `fix/zombiefixes`. Counters 10025-10030 (reservation `fixes-10025`, taken with `registry.ts reserve fixes --at` past the full blocks; 9970-9999 belong to other branches). Selftest: `tools/selftest/zombiefixes`.

## 1. What players see

- **Zombie for good.** A townie that rose as a zombie at a full moon later visits looking human, but the game still treats it as a zombie for good. It is offered only zombie-allowed socials and cannot be romanced or woohoo'd (`Lot.CanWoohoo`, `SocialTest`). Mermadic Kelp refuses it. A full moon never picks it again (`LunarCycleManager.IsZombifiable`). No buff is left to time out and no cure clears it.
- **Stereo leak.** On a lot with three or more zombies and no free routable outdoor tile (a built-up, small or apartment lot), the game creates a new out-of-world stereo every 3 sim-minutes and never deletes it. The stereos pile up in the save.

## 2. Cause [verified, decompiled]

- `SimDescription.IsZombie` is a persisted flag. Its only writers are `BuffZombie.OnAddition` / `BuffPermaZombie.OnAddition` (which set it true) and their `OnRemoval` (which sets it false). The buffs live on the Sim's `BuffManager`. When the Sim object is destroyed (a townie sent home or culled), its buffs are dropped and `OnRemoval` never runs. Only `StoreBuffsForTravel` calls `RemoveAllElements`, and neither zombie buff has the `Travel` flag, so travel ends the zombie state the EA way. Nothing on `SimDescription.Instantiate` compares the flag with the buffs.
- `Lot.AddZombieDanceStereo` (from `Lot.UpdateNumZombiesOnLot`, every `kSearchForZombieInterval`) creates `StereoCheapContemporary` out of world. When `GlobalFunctions.PlaceObjectOnLot` fails, its else branch only calls `RemoveFromWorld()` on an object that was never in the world, with no `Destroy()`. Nothing records the stereo, so the next interval tries again.

## 3. Fix (default off)

- **`zombieflagsync` (`kZombieFlagSync`).** After `OccultManager.SetupForInstantiatedSim`, which runs only from `SimDescription.Instantiate` (never the load path), a Sim that has `IsZombie` but neither the Zombie nor the PermaZombie buff, and no zombie buff waiting in `TravelBuffs`, gets `IsZombie = false`. That is what the buffs' `OnRemoval` does to the flag. The switch covers Sims the player does not control.
- **`zombieflagsynchh` (`kZombieFlagSyncHh`).** Household, selected and unknown-scope Sims (`IsPlayerSim`). This is a separate switch because clearing the flag changes save data (the CLAUDE.md household rule).
- **`zombiestereoleak` (`kZombieStereoLeak`).** Before `Lot.AddZombieDanceStereo` the hook notes every `Stereo` id. Afterwards it destroys any stereo that is new and is not in the world, in an inventory or on a parent: that is the one EA created and could not place. A placed stereo, and every stereo that existed before the call, is never touched. EA's retry every interval stays as it is; no cooldown is added (that would be tuning).
- Each hook installs only when its switch is True at load. The runtime switch decides per call, and with the switch off the hooks only count "would". Rules are in `ZombieFixesCore.cs`.

## 4. Mod overlap

NRaas `ResetSimTask` (shared NRaas code) sets `IsZombie = false` when it resets a resident Sim. That is a different trigger (a reset, not instantiation), and no code was copied. With both installed, the flag is cleared by whichever runs first. No overlap is known for the stereo.

## 5. Repro (not run)

- **zombieflagsync:** On a full-moon night, or with `BuffManager.AddElement(BuffNames.Zombie)` on a walk-by townie, call `Destroy()` on the Sim, then `SimDescription.Instantiate` it again. With the switch off, `IsZombie` is still true and the buff count is 0 (counter 10026 goes up). With it on, the flag is false (10025).
- **zombiestereoleak:** On a lot whose outdoor tiles are all built over or blocked, bring three zombies onto the lot. With the switch off, the count of `Stereo` objects that are out of world and have no inventory or parent rises by one every 3 sim-minutes (10029). With it on, it stays flat (10028).

## 6. Proof status

Built, not run in game. The self-test checks the rules, the wiring and 10 hand mutants. The ts3fixes and ts3agent packages build.
