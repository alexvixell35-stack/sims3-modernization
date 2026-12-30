# lostsim-static-1222: static check of repairlostsim (head 97f1829e3a)

Nothing run, no code changed. V = seen in code, I = inferred. EA names are from Sims3GameplaySystems unless noted; ours are in mods/ts3fixes/src.

## Must fix
1. `DsCutDescription` (DesimSave.cs) is unsafe: drop it (Q1).
2. A build that fails in `Sim.OnStartup` leaves a queued Dispose that later unlinks the good Sim (Q2, outfit).
3. PlayedHouseholds.cs:56 needs `IsNewGame && !IsTravelling` (Q3).
4. An unaccepted `sealis` line leaves the "yes" of `ask 1` standing (Q4).
5. The stamp is only a clock value; two towns can share it (Q4).
6. The spot step of `DsRepair` runs EA route tests before `sNoYield++` (Q2).

## Q1 stale body
- V `Sim.HasBeenDestroyed` (Sim.cs:46179) reads `mSimDescription.CreatedSim` unguarded. After the cut, EA's own "is it dead" test throws. With the description kept and the link on the new body it answers true, as wanted.
- V EA's Dispose (Sim.cs:56427) never clears the field; only OnCreation (51938) and OnLoad (52098) do, for a moment.
- V Unguarded: HasBeenDestroyed, TraitManager, SkillManager, CareerManager, OccultManager, Occupation, School, IsHuman, IsPet, IsFemale, Name, FullName. Guarded: Household, LotHome, IsSelectable.

| Path on the old body | Result after the cut |
|---|---|
| second Dispose (engine drain, V-631-10) | V throws at `Occupation` (46675 -> 46239); skips trait listeners, EventTracker, services, alarms, lots, base.Dispose |
| Destroy (54797) | V throws at `SimDescription.IsGhost`, before base.Destroy |
| DoReset (54629) | V throws at its first line |
| AutonomyManager.cs:153 | V throws, if the old Autonomy is still queued |
| TraitListener.cs:121 | V throws instead of removing itself |
| InteractionQueue.cs:40, 623, 1125; InteractionInstance.cs:2139 | V throws when actor or target is the old body |
| GameObject.cs:3534, 3543 | V throws inside ANOTHER object's Dispose, if it still lists the old Sim |
| save write | I the null is written without error; leftover references throw after the load |

- V by statement order: if our first Dispose threw midway (it is swallowed), the second can never finish, so services, lots and alarms keep the old Sim. The SimDescription is not written by that throw. Not checked: what the native drain does with the exception.
- V Only leaving out the cut is not enough: a second Dispose unlinks the new Sim and removes the trait listeners it now uses.
- Smallest safe fix: `before.Proxy.Dispose()` (fall back to `before.Dispose()` if Proxy is null), then `d.CreatedSim = null`. V `ScriptProxy.Dispose` (ScriptCore/ScriptProxy.cs:138) always drops its target, so the later drain does nothing. V IScriptProxy is IDisposable. I the drain uses its own id list.
- Undo after `link`: leave `CreatedSim` null. V a link to a disposed Sim is not an EA state.

## Q2 other steps
- Gate V: attempt 2 only, and only without a live world object. I a real body that lost its link would get a second one, as in today's DsMake.
- Spot V: EA's own fallback (Service.cs:1111, SimDescription.cs:4714). Writes no Sim data.
- Link V: the same writes as EA's Dispose.
- Outfit V: another valid key is an EA state and leaves mDefaultOutfitKey alone. The Sim wears that outfit until it changes.
  - Bug: V OnStartup (52933) does `CreatedSim = null; Destroy()`; V-631-10 says Dispose comes at the next drain; that Dispose nulls `CreatedSim` again. A later build in the same tick is then unlinked. Same hole between DsMake tries and after the undo's Destroy.
  - Fix: let the drain run after each failed build, and once more after success, then test `DsHasSim` again. Skip the plain rebuild when neither spot nor link was repaired.
- Reset V: only sets a flag on the new body. DoReset clears short-term action memory, IsAtWork and position; no lasting data.

## Q3 travelled towns
- V Repairs still work: `DsRepair` and its callers never read `sPlayedComplete`; only ClearNpc.cs:116 (removal) and the stamp do. So the rule is only conservative.
- Hole V: GameStates.cs:2808-2816 sets IsNewGame also while travelling, so the first visit to a travel world accepts any set with mark 1 without a stamp check, and later saves stamp it.

## Q4 stamp
- Holds V: save-as, renamed, copied (no old sidecar under the new name), quit without saving, failed save, cut file. Late key change: the old file gets a wrong stamp, safe side.
- I the clock at load equals the clock at save; if not, nothing is removed.
- Does not hold: same key and same clock. V `PlayedKey` maps every non-ASCII character to `_`, so names of equal length collide; a town replaced under the same name collides too. V new towns start at a fixed day and hour, so paused early saves have equal clocks.
- Fix: also compare the save-file mark played.cpp already has (`ClSavedMark` / `ClLoadedMark`). `ClLoadedMark` uses up the noted path: ask once, share with `ownsame`.
- Must-fix 4 V: `PlLine` does not clear `g_plAnswer` on an unknown line (older ts3native, clock 0 or negative). Clear it, and in script require yes for `now` and no for `now + 1`.
- Not checked: whether GetCurrentSaveGameInfo still names the previous save when a new town starts in the same session; then `add 1` would mark the old town's file.
