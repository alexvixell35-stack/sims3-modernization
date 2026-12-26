# 4404. Each social tested twice per Sim click (socialtestmemo, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `socialtestmemo` (tuning `kSocialTestMemo`), default ON (performance,
same answers). Source `mods/ts3fixes/src/SocialTestMemo.cs`, check `Fixes.SocialTestMemoCheck run|result`.

## Cost

- [verified, decompiled] a click on a Sim: `Sim.GetAllInteractionsForActor` -> `SocialComponent.GetAllInteractionsForSim`
  -> `GetUnfilteredSocials` -> `AddSocials` runs the full `SocialInteractionA.Definition.Test` for each social candidate
  (base Test, `CanSocializeWith`, `ActionData.Test`, the tooltip retest on failure). `PieMenu.TestAndBringUpPieMenu` then
  runs the same Test again on every returned pair.
- The two calls have the same pair object, actor, target, user-directed priority and `autonomous = false`, with no yield
  between them. Only the click Hit differs, and [verified, `InteractionDefinitionUtilities`] the Test chain reads the Hit
  only for Terrain targets or a target with no `LotCurrent`; a Sim always has one.
- [inferred] social lists run to dozens of candidates, so the social part of a Sim click is roughly halved.

## Fix

Two swaps, installed only when the switch is on at load:

- `GameObject.OnPick` (the click that builds and shows a pie menu) opens a memo when the clicked object is a Sim and drops
  it when the click returns. The memo cannot outlive one pie build; nested opens share it.
- `SocialInteractionA.Definition.Test` (seated, mounted and long-range variants inherit it): inside the scope, for a
  user-directed Test on a Sim target, the first Test of a pair object stores its result and its own greyed-out tooltip; a
  later Test of the same pair object by the same actor returns them. A Test that got a tooltip carried in (AddSocials'
  shared callback, docs/4400) is not stored, because its own tooltip cannot be told apart.

Results: the same answers as EA for every pair (the repro checks this). Autonomy is untouched (autonomous Tests are never
stored or answered). Player-queued interactions are not touched. Scope: the active Sim's pie menu.

Unbounded worlds: per-click work only, keyed by the click's own pair objects.

## Counters

| Slot | Meaning |
|------|---------|
| 40040 | repeat Test answered from the memo, NPC actor (pie actors are household Sims, so normally 0) |
| 40041 | repeat Test answered from the memo, household or selected actor |
| 40042 | errors (the probe also adds memo answers that differ from a fresh Test) |
| 40043 | would: switch off, a repeat Test of the same social pair within one pie build |

## Proof status

Forced repro `socialtestmemo-force`, queue `tools/harness/queues/force-socialtestmemo-1222.json`. The agent calls
`Fixes.SocialTestMemoProbe(active Sim, NPC)`: EA's `GetAllInteractionsForActor` and the pie menu's Test of each pair,
inside the memo scope the OnPick hook opens, then every social pair tested again outside the scope. Off: `would` 40043
rises (BROKEN). On: `fixed` 40041 rises and mismatches are 0 (FIXED). Errors 40042 at 0. A timing number needs the
`pie-menu-cost` repro (docs/302) with a Sim target; not part of this job. Built from code, not yet run in game.

Save safety: the memo and its entries are read and written only in `StmLook` and `StmStore`, which have returned before or start after EA's Test; the hook's frame holds the pair, the result and the scope's number (`waitinglocals`). An answer is stored only in the pie build it began in, as before.
