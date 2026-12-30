# Travel save writes graves without their dead Sim (2026-12-13)

Branch `bugfix/travel-save-graves-1213` off dev `merge/integration-1212e` @bfdae93f4. Not folded. NOT RUN in the game.

## Verdict: real, and wider than the claim
Our page-out sets `Urnstone.DeadSimsDescription` null on a grave that stays live and holds the Sim in memory (`sCiUrns`). Only `RcFinish` gives it back. EA's write can come first in three states:

| State of the lot at the write | Saves it hits | How likely |
|---|---|---|
| Loaded whole, its check still waiting | travel and town move; a normal save only after a late retry | **the common one**, see below |
| Half loaded (`loaded only in part`) | travel and town move (after 30 s of retries) | rare, needs a page-in fault |
| Fully out, the grave kept live | travel and town move (after 30 s of retries) | rare, same |

Why the first one happens [verified, source]: `CloudedCore.SaveDrainMore` never waits in a travel save. `RcSavePageInOne` finishes the check only of a lot it pages in itself; a lot whose row already ended (state -1) takes the `recloud save keep` branch and returns. So a lot that came in shortly before the trip is written before `RcFinish`.

Seen in the logs [verified]: 17 runs on this laptop (1208z builds, logs of 12-11 and 12-12) wrote a travel save. In 8 of them a re-clouded lot was in with its check waiting (`recloud save keep ... state=-1`, then `save-flush travel pending=N frames=0 left=N`). None of those lots had a grave, so the loss itself is not in a log: that a grave lot behaves the same is [inferred] from the code.
A normal save with a check left was not seen in any log [verified]; the path is read from the code only: `SgRetry` pages a lot in through `CbPageIn` at every second try, and later settle passes wait only until the replay, not until the check ends.

## What the player loses
- Held Sims are in no save. The grave of the old town is written empty: no name, no ghost, and EA drops the dead Sim's relationships at the next load (docs/handoff/recloud-grave-desc-1213.md, "Saves already written with the loss").
- After arrival nothing can repair it: the world quit drops the held Sims (`CiUrnsWorldQuit`), correctly, they belong to the old town. At the return the old town is loaded from that file and the grave stays empty.
- Household graves are not hit: a grave whose dead Sim belongs to or knows a household, selected or unknown-scope Sim refuses the page-out.

## Fix
`SgGraves` (`CloudedSaveGuard.cs`), called at the start of `SgRefuse`, which runs right before EA's write:
- lot in, check waiting: the dead Sims go back, whatever the kind of save;
- lot out or half loaded: only when the save is written anyway (travel, town move). A refused save keeps the hold.

Once per release: `RcFinish` finds nothing left later. Only graves: a career finds its building again at the load by itself (comment at `CiAttach`). The fix has no switch, like sec. 226: it only returns what our page-out took.
None of the Alienware-owned functions is changed.

Log, one line per lot: `save-guard: graves given back before the write lot=0x... out=0|1`. If a Sim has no live grave: `save-guard: ERROR graves lot=0x... a dead Sim has no live urn and is in no save`.

## Still open
1. **A grave that is only in the page** (not kept live) of a lot that is out at a travel save: no live object can take the Sim. Named by the ERROR line, not fixed. `kCloudedTravelHold` (default off) would cancel such a trip out.
2. **Kept items, same cause**: checked and fixed on `bugfix/travel-save-kept-items-1213` (docs/handoff/travel-save-kept-items-1213.md). They are not saved loose, as this file first said; the real loss there is the carried object alarms.

## Checks
- Failing test first: 6 of the new cases in `tools/selftest/saveguard` failed without the fix. Now 152 of 152.
- Selftests `saveguard`, `cloudedidentity`, `recloud`, `savebarrier`: rc 0.
- ts3fixes compiles against Steam 1.67 and EA 1.69 (scratch builds, not registered).
- Mutants of `CloudedSaveGuard.cs`: 121 of 121 killed, 7 of them new; file clean afterwards.

## Left
- Full `node tools/selftest-all.ts`, after the game chain. Fold into 1212e by the owner of the fold.
- Game proof comes with the next normal travel run that has a grave lot: look for the line above, then `deadrel` after the return. No queue written.

## Pre-mortem
- The Sim goes back before the page-in's script start has run (travel only): the ghost alarm or the grave's look may throw. The Sim is set first and the throw is caught, the next load redoes both.
- An urn that came in under a new id: the pairs are read first for a loaded lot, not for one that is out. The ERROR line names it.
- A town move whose write EA fails: the lot stays out with its Sims back on the live graves. The later page-in finds nothing held.
