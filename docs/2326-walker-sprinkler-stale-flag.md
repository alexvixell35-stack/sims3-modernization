# 2326: toddler walker and sprinkler stay "busy" after a reset during the walk (staleflagclear)

Status: built from code, default ON since 2026-12-21, **not yet run in game**. Switches `staleflagclear` (non-household Sims) and `staleflagclearhh` (household, selected and unknown-scope Sims), tunings `kStaleFlagClear` / `kStaleFlagClearHousehold`. Counters 12645-12650, in the angles-D block 12640-12699 reserved by hand (`kCounterSlots` 12700). Found by the angles-D sweep of 2026-12-21 (shape `reset-unsafe-flag`, branch `tools/ea-shapes-1221d`).

## 1. EA code [verified, decompiled]

Both interactions set a saved "busy" flag on the object, then walk to it. They clear the flag on every early return and at the normal end. Neither has a `Cleanup` that clears it. The object's `DoReset` clears it, but during the walk the Sim is not on the object's use list, so a Sim reset or an exception there keeps the flag.

- `WalkerClassic+TakeOut.Run` (store toddler walker) returns when `mToddlerBeingPickedUp` is set, then sets it and routes to the walker (two route calls). It also queues `BeingPickedUp` on the toddler and plays the pick-up. Seven exits clear the flag. When the flag is kept:
  - Take Out's Test refuses the walker.
  - The toddler's Learn To Walk and Play are refused.
  - Live drag is refused.
  - A queued `BeingPickedUp` (not cancellable) loops `while (mToddlerBeingPickedUp) Sleep(1)`, so the toddler is stuck.
- `Sprinkler+UpgradeMakeAutoWater.Run` and `Sprinkler+Tinker.Run` set `IsBeingUpgraded` before `RouteToObjectRadius`, and every return clears it. When the flag is kept, Turn On's Test refuses the sprinkler, `CanBePlayedOn` is false, and the upgrade is refused.

EA's evident intent: every exit that EA wrote clears the flag. The only exits that keep it are a reset or an exception.

## 2. Fix

Each Run is wrapped in try/finally (no exception is caught). The flag's value is read when Run starts. If it was clear then, the flag belongs to this Run. If such a Run ends by any path with the flag still set, EA's release runs (`flag = false`). A flag that was already set when Run started (another Sim's) is left alone, as is a flag EA already released. The flags are saved object data, so household, selected and unknown-scope Sims need `staleflagclearhh`; with only `staleflagclear` on they are counted (12649) and left to EA. One shared helper (`SfcAfter`) serves all three hooks.

Counters:

- 12645 walker flags cleared (NPC), 12646 walker (household);
- 12647 sprinkler flags cleared (NPC), 12648 sprinkler (household);
- 12649 household left to EA;
- 12650 errors.

Check: `StaleFlagClearCheck run|result` (decision rows with controls, off BROKEN / on FIXED, and a live count of flagged walkers and sprinklers). Forced repro (not yet run in game): `repro_staleflag` (repros.json `staleflagclear-forced`) is one command that stops walk planning in EA's `UpgradeMakeAutoWater` after `Run` set the flag, restores everything and prints one line; both switches off must say `verdict: BROKEN`, on `verdict: FIXED`.

Not covered: a flag that was already saved stale before the switch is on (no save/load work).

## 3. Siblings

The `reset-unsafe-flag` rule (ea-shapes, branch `tools/ea-shapes-1221d`) gave 10 hits over all decompiled gameplay code:

- `ChocolateFountain` CleanOut: fixed in docs/2325.
- Walker and the two sprinkler interactions: fixed here.
- Not bugs:
  - `MoodLamp.mFairyUsingLamp`: cleared by the lamp's reset through `InitializeLamp`.
  - `InventionWorkbench.mIsMakingFrankensim`: kept on purpose so the invention can resume.
  - `LeafPile.mBeingBurned`: the pile burns.
  - `Backpack` / `Cane` / `Jetpack` `Using*`: equip toggles, not claims.

**Default ON (2026-12-21).** `staleflagclear`, `staleflagclearhh` now default to ON (`kStaleFlagClear`, `kStaleFlagClearHousehold` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.
