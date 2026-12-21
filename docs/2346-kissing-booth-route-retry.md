# 2346: kissing-booth attendant gives up after one failed walk (kissretry)

Status: built from code, default off, **not yet run in game**. Switches `kissretry` (non-household) and `kissretryhh` (household, selected and unknown-scope Sims), tunings `kKissRetry` / `kKissRetryHousehold`. Counters 12705-12709, in the angles-E block 12700-12759 reserved by hand (`kCounterSlots` 12760). Found by the angles-C/D sweeps (shape `inverted-retry-loop`, branch `tools/ea-shapes-1221d`); built in the angles-E sweep of 2026-12-21.

## 1. EA code [verified, decompiled]

`KissingBooth+AttendToKissingBooth.Run` walks the attendant to the booth's routing slot inside a do/while loop meant for 3 tries. A counter starts at 3. Each pass lowers it and routes to `RoutingSlot_1`, and a failed route waits 90 ticks. The loop condition is "route succeeded and counter above 0".

The condition is inverted. The loop repeats while the route succeeds, and it stops after the first failure (after the 90-tick wait), so the two retries never happen. On that failure EA undoes what Run set (the selectable-attendant field and the booth footprint) and returns false.

EA's evident intent: up to 3 tries, with a 90-tick wait after each failed one.

## 2. Fix

Run is wrapped. When EA's Run returns false in the shape of that route failure, EA's Run is run again, up to 3 tries in all. The shape is:

- the Sim is not cancelled (`HasExitReason`);
- the Sim is not in the booth posture;
- no Sim attends the booth.

Each failed try has already waited 90 ticks inside EA's loop. Each new try runs EA's preamble again, so a Sim that took the booth in the meantime is respected. Every other path is EA's. The retries walk; there is no teleport. Household, selected and unknown-scope attendants need `kissretryhh`. With only `kissretry` on, they are counted (12708) and left to EA.

Not changed: on success EA's loop routes again up to twice. Those routes are no-ops at the slot.

Counters:

- 12705 retries (NPC), 12706 retries (household);
- 12707 Runs that succeeded on a retry;
- 12708 household left to EA;
- 12709 errors.

Check: `KissRetryCheck run|result` gives decision rows with controls, off BROKEN / on FIXED. It is exempt from a forced repro in `fix-repro-check`, because it needs a walk that fails once and then succeeds.

## 3. Siblings

The angles-E retry-loop rule found no other inverted loops in the decompiled gameplay code. Its "counter in the condition never changed" form found only loops whose bound moves through a method call; the hang-prone ones are already handled by `futuredescendantsize0`.
