# 12303: a bed taken over, a WooHoo in someone else's bed, the partner's bed

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/BedTakeover.cs`, checks `BedTakeoverChecks.cs`,
repros `ForceBedTakeoverHandlers.cs`. No tuning value changes. Counters are would / fixed / errors. The hooks are always installed
(`BedSingle.ClaimOwnership`, `BedMultiPart.ClaimOwnership`, `SocialCallback.RunPostWoohoo(Sim, Sim, IBed)`) and read the switch per call.
They wrap the body that is installed, EA's or the one of another core mod.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `bedtakenover` | on | 116493 / 116494 / 116495 (116496 = of the fixed, at world load) | when a bed gets a new owner by Sleep, the old owner no longer has it as "his bed" |
| `woohoosleepowner` | on | 116497 / 116498 / 116499 | falling asleep after an autonomous WooHoo changes no ownership when somebody would lose a bed |
| `partnerbed` | on | 116500 / 116501 / 116502 | the partner who is given the other half of a double bed has that bed as his own |

116503-116522 are spare.

## bedtakenover

- Cause: the Sleep that claims a bed gives it to the new owner. The old owner's `Sim.Bed` still names it, although no part of the bed
  names him. "Set ownership" gives up the old owner first and leaves nothing behind; the claim does not.
- What the player sees: the old owner is counted as having a bed, so he does not look for another one and may go to bed nowhere.
- Fix: the old owner's entry is cleared, as "Set ownership" does. The two lines of EA's own give-up are done for him (the household
  handler, the entry). Once after each load, an entry that names a bed no part of which names the Sim is cleared (116496).
- Not touched: a double bed whose other half the old owner still owns; a butler who still owns the other half.

## woohoosleepowner

- Cause: after an autonomous WooHoo, EA appends a Sleep for both. That Sleep claims the bed, also when it is another Sim's bed or
  when the couple has a bed of their own. Only the partner's half is made not autonomous, so only the partner's Sleep claims.
- What the player sees: a couple who WooHoo in a third Sim's bed and fall asleep there take the bed from its owner and lose their own.
- Fix: for a Sleep that EA appended to an autonomous WooHoo (the group of the WooHoo is noted), the claim is skipped when the half is
  another's, the Sim owns a bed already, or the partner would lose one. If the half is his own and nobody loses, EA's claim runs.
- A WooHoo the player ordered keeps EA's behaviour. "Set ownership" by the player always wins: it runs in a task of its own
  and always claims, also for a Sim asleep after a WooHoo.
- A game saved between the WooHoo and falling asleep loses the note (inferred): that one Sleep claims as in EA's game.
- A couple without a bed still gets one after a WooHoo.

## partnerbed

- Cause: `BedMultiPart.ClaimOwnership` gives the partner the other half but does not set his `Sim.Bed`.
- What the player sees: the partner owns half a bed and is counted as having none.
- Fix: the partner's entry is set. With another core mod this is already fixed and ours finds nothing to do. An entry that names a
  bed he does not own counts as none.
- Shown by code only. EA's `ClaimOwnership` writes `Sim.Bed` for the new owner and for nobody else. simler90's core mod, which is in the
  test game, writes it for the partner too: there the off arm found the entry already set (would 0, 2026-12-24). To see EA's fault a
  player needs a game without that mod: one of a couple is ordered to sleep in a free double bed, and the partner later goes to
  sleep by himself in some other bed of the house.

## Saves

`Sim.Bed` is saved, so a stale entry from an old game stays after the load. The pass after each load clears it. A save test comes with
this change: `bedtakenover-saveload`. That the Sims keep their ids over a load in the same session is assumed, not seen; if not, the
line says NOBUG, which is no pass.

## Limits

- The test of `bedtakenover` measures the score and the autonomous test of the free bed, not an unprompted walk to bed.
- The WooHoo test leaves moodlets, relationship points and first-WooHoo marks behind: run it with rewind auto.
- Our own numbers: -60 energy and 30 polls in the repros; the evening hour 20 (more Sims at home).
- A tent claimed away from home overwrites `Sim.Bed` although the Sim still owns his bed at home (read in code, not touched).

## Test

Repros `<switch>-force`, queues `force-<switch>-1223`, off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. `partnerbed` has no
forced repro in the queue; the agent command `partnerbed_force` stays for a run by hand without simler90's core mod. In
`woohoosleepowner-force` the partner's Sleep is given by the test when EA's own choice after the WooHoo is not to sleep; the line then says SIMULATED. Save test: repro `bedtakenover-saveload`, queue `bedowner-save-1223`: the stale
entry is made with the switch off, saved, loaded with it off (BROKEN), then on (FIXED, 116496 up). The scratch save is deleted.
