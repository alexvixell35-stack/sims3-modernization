# Re-cloud fades: role Sims, genies and imaginary friends keep their body

2026-12-22, branch `bugfix/fold-fade-odd-1222` off `feature/fold-clear-npc-1222` (74f372aa5d). Built, not run in the game.

## Fault [read in our code, not seen in the game]
`UdOdd` keeps role Sims, genies and imaginary friends out of the clear of a lot. Two callers of `UdFade` did not ask that rule:
the route fade (`RcRouteClear`, CloudedRecloud.cs) and the object-user fade (`FpoResetScan`, CloudedFrozenPageOut.cs).
`UdRsDecide`, `DrReturnable` and `DsDecide` all refuse to make such a Sim's body again, so the fade lost it.

Role Sims reach both: the router list and the object-user list take every Sim. No comment or doc says that was on purpose.

## Fix
`UdNoReturn(Sim)` holds the role / genie / friend test (unreadable = keeps its body). `UdOdd` uses it, and both callers ask it at
the fade step. EA's cancel still comes first (docs/1039), so a Sim that stops within 2 s does not hold the lot.

- Route: "a role Sim, genie or imaginary friend routes to the lot: ... (retry)". A Sim only near the lot never holds it.
- Object user: "a role Sim, genie or imaginary friend uses X: ... (retry)". An unseen user is still reset off the object, body kept.

- Route walk unreadable or over its cap: "... has an unreadable route (counts as every lot): ... (retry)", its own text.

The lot stays loaded and the job ends (no " in flight"). `(retry)` makes the after-save queue (`ScStep`) and the EP-venue queue (`EvrStep`)
ask again for 60 s, and the stone step up to 8 times.

**Why `(retry)` stays.** Without it nothing asks a stone lot again before the next load (only `StRcTry` feeds it), nor an NPC home
before the next save (`kCloudedRecloudHomes` is off, so the in-play trigger skips homes). Only lots without a home have the trigger.
Instead the cancel is kept: `RcHand` and `RcBegin` clear the op's own record, so each rerun cancelled the Sim again, about 20 times
in 60 s. `sRcKeptCancel` holds the time of the cancel for 10 minutes (`RecloudCore.CancelKept`), and a rerun that still
finds the Sim routing there, or seen on the object, refuses before it cancels anyone.
The walk-off (`UdTick`) asks `UdNoReturn` too, on the frame the body would go.

The other four `UdFade` calls are unchanged. The clear, the car drop and the walk-off come through `UdOdd`.
An urn ghost can be faded without it (`CiGhostOut` from the urn census); its urn makes the ghost again, so that is left alone [inferred].
Homeless townies are unchanged: EA destroys their bodies itself (docs/324).

## Static review
The refusal returns before the page row is written, like the tied and situation refusals next to it. No new switch, no save data,
no household path: household, selected and unknown-scope Sims are refused earlier, as before.

## Pre-mortem
- A role Sim that keeps routing to a lot, or stays seen on an object, holds that lot in until a later ask.
- An ask within 10 minutes of its cancel does not cancel it again, so a new route of that Sim to another lot is waited for, not cancelled.
- An ordinary NPC that routes to a lot where a role Sim is seen on an object can still be cancelled at each rerun: routes are cleared before the object users are read.
- A walker that got a role stays out with its body, like a tied walker.

## A game test must show
1. A genie or imaginary friend (not household) routing to a far lot during a forced re-cloud: `recloud route-cancel`, then either the lot clouds or the refusal line; never `recloud route-fade` for it; one `route-cancel` for it in 10 minutes, also across the reruns after a save; body alive.
2. The same with the Sim seen on an object of the lot (frozen page-out): never `recloud frozen user-fade` for it.
3. An ordinary NPC in both spots is still faded and comes back; `scriptErrorsMax: 0`.

## Tests
Green: `build-fixes.ts` compile, selftests unloaddesim, desimrefs, recloud, frozenpageout, householdexempt. The first pin in unloaddesim fails with
either caller put back. Not run: `selftest-all.ts` (it stops first: `tools/selftest/clearnpc/run.ts` of the parent branch is not listed in
`tools/selftest-pure.txt`), gate-check, game.
