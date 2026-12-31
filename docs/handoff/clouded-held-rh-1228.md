# Package RH: role Sims in role hours, tourist, bartender (handoff)

2026-12-28. Branch `feature/clouded-held-rh-1228` from `6e82d30a5`. Design: round 2 handoff `clouded-held-sims-1228.md`
section 1 (branch `docs/clouded-held-sims-1228`). Everything OFF. Nothing was run in the game.
S = `Sims3GameplaySystems.il` of EA 1.69; [verified] = read there by this builder.

## Correction to the design (found at gate 1)

`Role.RemoveSimFromRole` is **not virtual** (S:656698 `public hidebysig instance void`) and has no override
[verified: one definition in the assembly]. The four "overrides" of design 1.1 are the callback `KillSim()` of
`TimeTravelerRole`, `RoleTourist`, `RoleExplorer` and `FutureHobo`, which their `EndRole` takes off
`GameStates.PreReturnHome` before it calls the base. So the run-time test `DeclaringType != typeof(Role)` of design
1.3 would never be true.

## The five gates (design 1.6)

1. **No sleep in the pass, `RemoveSimFromRole`, `EndRole`: FAILED.** `docs/data/swap-stack-audit.csv` lists
   `RemoveSimFromRole > RoleSpecialMerchant.EndRole > .. > Simulator.Sleep`, and the outfit switch in the base
   `EndRole` can sleep too. Answer in code: `EndRole` runs in EA's own `OneShotFunction`, never under our frame. The
   planned hooks on the pass and on `RemoveSimFromRole` are not made. One hook is enough: the getter
   `Role.get_IsTryingToStartRole`, whose only EA caller is the pass (S:2621391) [verified in both assemblies]. True
   there skips only "no body in role hours"; `IsSimGood` and the giver test stay EA's. A getter does not sleep.
2. **Lot of `StartRole`:** null predicate, any lot that is not world, reserved, apartment or dormitory (S:1254632), so
   it can pick a clouded lot [verified]. Passes only with package R's `StartRole` hook. No second hook here: R's flag
   comes in as `startSafe`; without it every role type holds. The 13 role overrides of `StartRole` that were grepped
   have no `Instantiate` or lot pick of their own [verified].
3. **`RoleManager.Load`:** removes all roles only on `IsNewGame` (S:2620975). PASS [verified].
4. **Null body at load:** PASS (read note, section A).
5. **`OneShotFunction` in a save:** `[Persistable]`, `ISaveScriptObjectStack`. PASS by reading; no save was made.

## Types

| Hold name | State |
|---|---|
| `rolehours` | built: staff, paparazzi, pianist and other active roles |
| `bartender` | built, same rule, own name (`Bartender`, `BaristaBarTender`) |
| `tourist` | built: EA's go-home, which ends the visit. Held if it has a home here |
| `roletravel` (explorer, time traveler, future hobo) | HELD: EA's `KillSim` on the trip home must still find them; their `StartRole` was not read |
| `RoleSpecialMerchant`, animals | HELD |

## The post's lot is clouded: is the giver still `InWorld`?

Yes, by reading; no game run has shown it.
- EA drops a role whose giver is not `InWorld` (S:2621379-2621408) [verified]. `InWorld` is flag 4 of the object (S:78604);
  `RemoveFromWorld` clears it [verified]. `ShoppingRegister.Dispose` and `BaristaBar.Dispose` even remove the role
  themselves (O:45361, O:1244680; O = `Sims3GameplayObjects.il`), so a destroyed giver would lose the role at once [verified].
- Our clouding does not destroy givers: every `IRoleGiver` on a community lot is a pin (`CloudedCore.cs` 1702, `CldHookPin`).
  Such a lot stays whole, or goes out with the giver as a kept object (`CbKeepCloud`, `KeepRoleKind`; `RkPlan` for
  a re-cloud) [verified in our code]. EA gives no roles to givers off community lots (docs/370 section 48).
- That no other page-out path skips the pin was not traced [inferred]. A game run must show it: role count and
  `InWorld` of each giver before and after a page-out.

So a role is kept with no guard of ours and nothing of ours in a save. What was missing is the way back: the post was filled
again at once, on a lot nobody sees. Now a Sim may leave the lot of its own post, and no body is made while that lot is
out. When the lot is back the post is filled in the next round. If the lot never goes out, the Sim rests 240 minutes first.

**Shared helper:** `Fixes.OsPostLotOut(IRoleGiver)` in `CloudedOtherSimsRoleHours.cs`: true = the post stands on a clouded lot.
Part R's keep rule needs no change. At the join R calls it in its `StartRole` hook, before EA's body: when it is true,
no save is running and `kCloudedOtherSims` is on, R skips the start; `OsRhStartAll` asks again when the lot is back. R must do this only for types
that `OsRhOn` opens, because `OsRhStartAll` brings back no others. R's `OsLotOut(Lot)` is the same test for a lot; keep one.

## Hold list (syntax of the shared part)

An entry holds; there is no `+name` any more. The default list gained `tourist,staff.rolehours`, so both stay closed even
with `kCloudedOtherSims` on. To open role hours, remove `staff.rolehours`. `staff.Bartender` and `staff.BaristaBarTender` hold
bartenders alone, in and outside their hours. `roletravel`, special merchants and animals are held in code.
Paparazzi obey `staff.rolehours` here and the type entry `paparazzi` in the shared part.

## What the join must add (nothing of this is wired yet)

1. `CloudedOtherSimsRole.cs`, `OsRoleAsk`: when the role is active (in role hours) or is a tourist, before R's own
   answer: `return OsRhAsk(s, lot, type, sOsRoleHooked);`. Not for `NPCAnimal`.
2. `OsRoleLeave`: under the same condition `return OsRhLeave(s, lot, type);`.
3. `OsStep`: first line, before the switch test: `OsRhStep();`.
4. `OsReset`: `OsRhReset();`.
5. The step before a save: `OsRhBeforeSave();`.
6. R reads `role.IsTryingToStartRole`; our getter hook answers true only for a role without a body, so R's ask is not affected.
7. After a load `sOsRhStartSafe` is false until the first `OsRhAsk`. Set it where R's hook goes in
   (`sOsRhStartSafe = sOsRoleHooked;`), or the first manager pass can remove a role.

## Open: a load without the mod

Rodney, 2026-12-28 (through the coordinator): no standing exceptions, a load without the mod should not lose a role.
NOT solved here; design work is in `C:\ts3wt\clouded-movers-design-1228`. The interim part stands alone in
`OsRhBeforeSave`: it asks for EA's own start for every role without a body, so the save should hold EA's pending start.
What is left: a role whose giver is not in the world, or a save path that misses the call. The design's answer
replaces that one function.

## Not done

No game run, queue, build registration, selftest-all, gate or push. `docs/51`, `PLAN.md` and `docs/index.md` are not edited.

Checks: compiled for 1.67 (exit 0) and 1.69 (exit 0). `node tools/selftest/othersims-rolehours/run.ts --mutate`: 64 mutants, 0 survived.
The intermediate commits of this branch were not compiled one by one, only the last code state.

EA's private members are reached by reflection (`mSim`, `mStartRoleOneShot`, `StartRoleAlarmHandler`); if one is missing every type
holds. `Delegate.CreateDelegate(typeof(Function), role, "EndRole")` on the game's Mono is [inferred]: check it first in a game run.
