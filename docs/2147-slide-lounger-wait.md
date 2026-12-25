# 2147: water slide and diving board wait for ever on a pool lounger nobody uses (slideloungerwait)

Status: built from code, default **ON** (user rule 2026-12-22 for water / swim / dive fixes), **not yet run in game**. Switch `slideloungerwait`, tuning `kSlideLoungerWait`. Counters 28640-28644 (block 28640-28647, `fixes-28640`, `kCounterSlots` 28648). Lead A1 of the 2026-12-22 water / beach code read.

## 1. EA code [verified, decompiled]

- `WaterSlide.GetStateAndConfigureSMCForSimEnteringPool` and `DivingBoard.GetStateAndConfigureSMCForSimEnteringPool` put the Sim in the state machine's `Idle` state at the top, then ask `Queries.GetObjectsIntersectingObject(ObjectId)`.
- While the answer holds any `PoolLounger`, EA cancels the `RelaxingPosture` of the Sims in that lounger's use list, sleeps 3 ticks and asks again. Only an answer with no lounger ends the loop.
- The loop has no timeout and no exit-reason test, and its flag is set for every lounger, used or not.
- A lounger can lie in a pool with nobody on it: `PoolLounger.RelaxingPosture.OnReset` leaves it in the world, `GetOutOfLounger` leaves it there when `TryToAddTemporary` fails, and EA's own `EnterRelaxing.Run` and `PickUp` handle a lounger that is in the world.

Effect: with such a lounger in the answer the Sim stands at the top for good. It holds the slide's use list and line, so other Sims wait `kTimeToWaitInLine` and fail. Only a reset frees it. A Sim that never leaves its lounger has the same effect.

EA's evident intent: wait until the Sims on loungers in the landing zone have got off.

## 2. Fix

Three swaps, installed at load:

- `WaterSlide` / `DivingBoard.GetStateAndConfigureSMCForSimEnteringPool`: mark the object for the time EA's method runs.
- `Sims3.Gameplay.Queries.GetObjectsIntersectingObject`: for a marked object only, apply the wait rule. Every other caller gets EA's answer (the method has five other call sites: both `TestRoutabilitySafety`, two lot markers).

Rule (`SlwqDecide`, ticks are simulator ticks, our constants, no EA tuning):

- no lounger in the answer: EA's answer;
- no lounger has had a Sim in its use list for 30 ticks (about 1 s): end the wait;
- the wait as a whole reached 1800 ticks (about 60 s): end the wait.

Ending the wait means the loungers are left out of the answer, so EA's own loop breaks and EA's `EnableFootprintAndPushSims` and slide follow. No EA method body is copied or skipped.

All Sims, household included: the fix ends a hang, and with no lounger the result is EA's.

Counters:

- 28640 waits ended with no Sim on the lounger;
- 28641 waits ended at the hard cap;
- 28642 would end with the switch off (once per wait);
- 28643 errors;
- 28644 waits that saw a lounger.

Check: `SlideLoungerWaitCheck run|result`. `result` logs one line to ts3native.log.

## 3. Forced repro

`slideloungerwait-force`, queue `tools/harness/queues/force-slideloungerwait-1222.json`. Agent step `slidelounger_force`, SIMULATED, one command, no Sim takes part:

1. A water slide (else a diving board) and a pool lounger with nobody on it, both made for the test when the world has none. The wait of the slide is opened as our hook does (`SlwqEnter`).
2. The hook's answer (`SlwqAnswer`) is asked for a stand-in query result that holds the lounger, then once more as if 31 ticks had passed.
3. Switch off: the lounger is still in the answer, so EA's loop would ask again for ever, 28642 is up: BROKEN. Switch on: it is left out, so EA's loop would end, 28640 is up: FIXED.

EA's loop itself runs only inside the slide animation. It is read in EA's code, not forced in game. Not yet run in game.

## 4. Where results differ from EA

- With an unused lounger in the landing zone the Sim slides and lands through it (a short, smooth clip) instead of standing at the top for ever.
- With a Sim that stays on its lounger for 60 s, the slider goes anyway and lands next to or through that Sim.

## 5. Works with, overlap

- `slidehang` (docs/686 §37) is the playground slide, another class.
- `poolsafelatch` (docs/2148) hooks `TestRoutabilitySafety` on the same two classes; no shared method.
- No NRaas, zoezoe or other third-party code was used. No known mod changes these methods.

## 6. Larger worlds

The table holds one entry per pool-entry call that is running; nothing scales with world size.
