# 2546. Prom "Seal the Deal" takes the date from their steady partner with no break-up (promsteal, 2026-12-21)

Status: built from code, NOT RUN in game. Switches `promsteal` (tuning `kPromSteal`) and its household twin `promstealhh`
(`kPromStealHousehold`), both default off. Source `mods/ts3fixes/src/PromSteal.cs`, check `Fixes.PromStealCheck run|result`
(`PromStealChecks.cs`). Generations.

## Cause

- [verified, decompiled `PromSituation.ExecuteEventForActor`, case `SealTheDeal`] EA asks the player through an
  `AcceptCancelDialog` whether the actor goes steady with the prom date. On accept: `UpdateLiking`,
  `actor.SimDescription.SetPartner(promDate)` and the `MakeCommitment` bit on the new pair.
- [verified] the weight gate `HasNoDateOrDateIsNotPartner` checks the actor only (no partner, or already the date's
  partner). `SocialTest.TestAskToProm` has no partner test, so the date may be going steady with a third Sim.
- [verified, `SimDescription.SetPartner`] it calls `ClearPartner()` on the date's existing partner and nothing else. The
  old pair keeps `MakeCommitment` (the date now has two going-steady LTRs), the old partner keeps the engagement buffs,
  romance topic and mini partner id, gets no Betrayed reaction, and no `kBreakUp` event is sent.

## Fix

A swap of `PromSituation.ExecuteEventForActor` notes, before EA's body, the date's other partner for a `SealTheDeal`
event. EA's body runs unchanged, dialog included. If the player accepted (the actor's `Partner` is now the date), the old
pair gets EA's own off-screen break-up, the one `RomanceVisibilityState` uses when it cannot push the Break Up social:

1. `Relationship.SetInteractionBitsAfterBreakup()` on the old pair (`MakeCommitment` / `Propose` to `BreakUp`);
2. `SocialCallback.BreakUpDescriptions(date, old, isMarriage: false)` (betrayal, shocked reaction, `kBreakUp` event);
3. EA's `BreakUpCleanUp` on the old partner (its pointer was already cleared by `SetPartner`, so the shared step inside
   `BreakUpDescriptions` no longer matches), and the date's mini partner id only if it still names the old partner;
4. `UpdateLTR` for the old pair.

The player's choice is never blocked or changed: declining, and every other event, is EA's code unchanged. The alternative
(a zero weight when the date has another partner) would remove a choice EA offers, so it was not built.

Scope: the old pair only. If either of its Sims is household or selected, `promstealhh` is needed too.

## Overlap

- simler90 core UPDATE242 changes `PromSituation.HasNoDateOrDateIsNotPartner` (adds a long-distance partner test), not
  `ExecuteEventForActor`; with it installed the event may fire less often, and this fix is unchanged.
- `deadpartnerid` (docs/2545) is the other stale-mini-id fix; this one zeroes the date's id only when it names the old
  partner.

## Counters

| Slot | Meaning |
|------|---------|
| 13450 | break-ups, NPC old pair |
| 13451 | break-ups, household old pair |
| 13452 | household cases left as EA has them (`promstealhh` off) |
| 13453 | errors |

## Proof status

Not run in game. Offline: build and the repo self-checks. Forced repro to run later: teens P (household), N and M. Make N-M
Partner, start a prom with P and N as dates (`PromSituation.mDates` by reflection), auto-accept the dialog and call
`ExecuteEventForActor(SealTheDeal, P)`. Off: M's `Partner` null, M-N LTR still Partner with `MakeCommitment`. On: M-N has
`BreakUp`, its LTR is EA's break-up state, and 13450 counts 1.

The hooked method can yield (the modal dialog); the swap keeps EA's IL in the stub for the saved-stack remap
(`docs/data/swap-stack-audit.csv`).
