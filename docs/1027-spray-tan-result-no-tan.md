# 1027. Day Spa spray tan: success notice and pose with no tan (`spraytanresult`)

2026-12-19, decompiled, built from code, not run in game. Default off. Counters 10055-10058. Code:
`mods/ts3fixes/src/SprayTanResult.cs`, rule `SprayTanResultCore.cs`, self-check `tools/selftest/spraytanresult`.

## 1. Bug [verified, decompiled]

`DaySpa+GetSprayTanInRabbitHole.InRabbitHole` charges the Sim, runs the tanning stage (`DoLoop`) and sets `mTanType`
from `TanningBooth.ApplyTan` only inside `if (flag)`, when the stage completed. It returns early, before the stage, when
the Sim cannot pay. `RabbitHoleInteraction.Run` calls `AfterExitingRabbitHole` after every `InRabbitHole`, and that
method picks its notice and animation from `mTanType` alone. The field's default is `SprayTanType.Good` (the enum's
first value), so a cancelled or unpaid spray tan walks out with the "looks great" notice (`GetSprayTan:SuccessTNS`, or
the vampire / ghost line) and the admiring check-out-self animation, with no tan applied.

The sibling `TanningBooth+GetSprayTan.Run` shows its result only inside `if (flag2)` (stage completed): EA's intent.

## 2. Fix

With `spraytanresult` on (installed only when on at load):
- before EA's `InRabbitHole`, `mTanType` gets a "no tan yet" mark (a value outside the enum); `ApplyTan` overwrites it;
- `AfterExitingRabbitHole` with the mark still there skips EA's notice and animation and returns `true`, the result of
  `RabbitHoleInteraction.AfterExitingRabbitHole`, which this override replaces;
- a completed tan (good, bad, uneven, discoloured) is shown exactly as EA does;
- the switch turned off between the two: the mark goes back to EA's default and EA's body runs.

Applies to every Sim (an EA bug fix; no save data changes). The charge, the refund for a bad tan and the stage are EA's.
No mod overlap known: NRaas HybridSpace's `GetSprayTanEx` replaces the TanningBooth interaction, not this one.

## 3. Counters and check

[10055] notices skipped (no tan), [10056] would skip (switch off at run time), [10057] errors, [10058] tans shown by EA.
`Ts3Fixes.Fixes.SprayTanResultCheck run|result` (repro `spraytanresult-check`): the pure decision for a cancelled tan
(off: success notice, BROKEN; on: none, FIXED) with a completed tan as control.

Game repro (not run): any world with a Day Spa (or a combo spa), Get Spray Tan, cancel during the stage. Off: success
notice and pose; on: neither. Then a full spray tan: the same result notice on and off.
