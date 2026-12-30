# oldframes: release bases (2026-12-28)

Done: BASES v0.3.5-v0.3.7 (every difference) plus OLD v0.2.5-v0.2.12 and v0.3.0-v0.3.4 (only landings in another method,
allow.txt `@old`). Five more sums in SsSumTable.Refused: RoutableHook, VehicleLegHook.PerformActionHook, StartErrorTrapSims and
its lambda, DoorGenHouseholdHook.AddHook. Removing 0xfb4e1505 makes oldframes FAIL [verified]. oldframes and ssremap pass.
The other landings are the same body renamed, moved or extracted (reasons in allow.txt).

Three refused sums are also the sum of a present target (BoatLegHook.PerformActionHook, CallCensusWorldLoad, DoorGen
RemoveHook). EA's lookup matches name plus checksum and asks the table only for entries without a handle. A sleeping hook is
saved as (hook class, GAME method name) (SwapMethod keeps the target's name, docs/242 section 1), so a refused sum loses the
task unless the class has or inherits that name, for saves of the current release too. Fixed: DoorGenHouseholdHook.Remove and
VnScan.GetFarthestLot (copies of the hook bodies, never installed). oldframes checks every refused sum for this; the older
refusals had no further hook gap (BoatLegHook inherits PerformAction). The FcTick lambda (0x4add9a7c) is exempt in the check.
0x02ccead1 and the others match no game stub sum in the scan.

Open:
1. v0.1.x and v0.2.0-v0.2.4 not compared (scan ran before the build fix). OLD releases: locals and stack differences of a
   same-name landing are not checked.
2. Stub comparison: many released sums equal a game method sum (1.67 and 1.69, STUB section of the scratch log
   C:\ts3wt\.rv-tmp\oldframes-bases-1228-scan2.log). Only hooked targets are stubs at run time; that filter is not done.
   Refused only guards AddOwn: a stub hit cannot be refused without also changing Find (which would drop EA's own stubbed
   frames). The game-method comparison is not in run.ts.
3. The save writes a lambda as `<Method>`; Read matches by StartsWith and returns null on two matches [verified, decompiled].
   Fixes+<>c__DisplayClass* holds <FcTick>b__433 (0x4add9a7c, refused) and b__434: b__433 would drop on every reload if saved.
   FcTick runs from CbStep (plain CbTask, not saved) and agent commands [inferred], so no change. SrTestHold has one lambda: no.
   Wider: about 214 sleep-capable lambdas share a saved name; those whose sum is not unique among ours and stubs also drop
   (not analysed).
