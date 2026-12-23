# 2906: wish formation, seven switches (wishes/traits wave 12-22)

Status: built from code 2026-12-22, **not yet run in game**. Code: `mods/ts3fixes/src/WishFormation.cs`, forced cases
`WishFormationChecks.cs`. Counter slots 30530-30609 (30530-30563 used). Queue `tools/harness/queues/force-wishformation-1222.json`.

Builds on docs/619 and docs/623 (wish listener fixes on upstream) and on the wish engine census docs/924 (PR #1080, not merged):
this doc is its M4 "history" item plus the display-time dedup gap of §5.5 and the travel retest gap of §5.9. It does not touch
the listener dispatch cost (docs/924 M1).

Docs 2900-2929 and counter slots 30400-30799 are this build wave's (wishes/traits 12-22); this build uses docs/2906 and slots
30530-30609.

## How EA forms the wish panel (decompiled, verified)

- `DreamsAndPromisesManager.SelectDreamsToDisplay` picks new candidates by weight; `NodeIsAlreadyDisplayed` (EA's
  `IsNodeEquivalent`) runs only there, at the pick.
- `RefreshDisplayedDreams` (active manager only) shows the first three waiting nodes (`mDreamNodes`, oldest first) with no
  recheck; `Refresh` rebuilds the whole panel the same way.
- `RetestVisibleNodes` runs every 2 hours (global alarm `kDnPRetestVisibleNodes`) but only when the current world is the home
  world: in a travel world offered wishes are never rechecked.
- `RetestNode` answers: AutoSatisfy completes, NonVisible cancels (`CancelDream`), ThrowAway / NotSupported time the node out.
- Right-click dismissal is `DreamsAndPromisesModel.DreamRemoved` -> `RemoveActiveNode`; nothing remembers it.
- `SetupForNewSim` gives a young adult+ Sim without a lifetime wish `ChooseRandomLifetimeWish` silently.
- `Sim.NullSelectableSimManagers` drops the wish manager at a household switch; `SetupSelectableSimManagers` builds a fresh
  one (`CreateAndIntitForSim`), so promised wishes are gone. EA's travel path keeps them with `DnPExportData` +
  `CreateFromExportData`.

## The switches

Each is its own switch with counters fixed / would (switch off: EA's behaviour seen) / errors (+ one extra). Hooks go in only
when one of their switches is on at load. Household Sims get all of them (no teleport, fake or save change: docs/1024).

| switch | kind | default | why | slots |
|---|---|---|---|---|
| `wishpossiblenow` | EA-plausible | ON | a waiting wish goes through EA's own check (`Test`) before the panel shows it; EA's RetestNode answer is applied (throw away -> `RemoveActiveNode`, not visible -> `CancelDream`): no wish about a Sim who is gone, not contactable or the Sim itself | 30530 fixed, 30531 would, 30532 errors, 30533 tested |
| `wishrecentmemory` | beyond EA | ON | a wish (primitive + subject + number) shown in the last sim-day weighs half at the pick, a right-click dismissed one a quarter; per Sim, in memory only (12 per Sim, 200 Sims), cleared on a world change; never saved | 30535 fixed, 30536 would, 30537 errors, 30538 shown, 30539 dismissed |
| `wishdedupmeaning` | EA-plausible | ON | a waiting wish equivalent to a promised or shown one (EA's `IsNodeEquivalent`, or same primitive + number + Sim across Sim and OutOfWorldSim subjects) is cancelled with `CancelDream` before the panel takes it; EA's own parent exception in one tree is kept | 30540 fixed, 30541 would, 30542 errors |
| `wishretestaway` | EA-plausible | ON | in a travel world the 2-hour retest runs EA's `RetestNode` over offered, unpromised wishes; promised wishes are left alone (EA keeps them for home) | 30545 fixed, 30546 would, 30547 errors, 30548 dropped |
| `wishrelevance` | beyond EA | ON | a candidate that EA's own LinkedWishes table ties to the Sim's open lifetime wish (`IsHelperDream`, today used only for the fulfilment bonus) weighs 1.5 times at the pick; constant in our code, no EA tuning changed | 30550 fixed, 30551 would, 30552 errors |
| `wishltwpicker` | beyond EA | off | risk: a modal dialog. A young adult+ Sim that joins the active household without a lifetime wish gets EA's picker (`HudModel.ShowLifetimeWishDialog`, cancel keeps EA's random pick) from a later one-shot, only in live mode, only when no modal is open (`UIUtils.IsOkayToStartModalDialog`, `UIManager.mIsModal`), at most 12 tries; skipped when two or more Sims of one household get a random lifetime wish in one batch (a household switch or a new household, not a move-in) | 30555 fixed, 30556 would, 30557 errors, 30558 skipped |
| `wishkeepswitchhh` | beyond EA | off | risk: household-visible state kept across a switch. Promised wishes of an active-household Sim are exported with EA's `DnPExportData` when EA drops the manager and restored with EA's `CreateFromExportData` when the Sim is selectable again in the home world; the export lives in memory only (64 Sims), never on `SimDescription.DnPExportData` (saved), so no save change | 30560 fixed, 30561 would, 30562 errors, 30563 stored |

Overlap: `wishkeepswitchhh` covers ground NRaas DreamCatcher also covers (keeping wishes across a household switch). Nothing
was copied; with DreamCatcher installed leave it off.

No player order is touched: every pass runs on the wish panel's own refresh, pick or retest; nothing queues or cancels an
interaction.

## Efficiency

No efficiency change: the touched paths (panel refresh, pick, 2-hour retest) scan lists of at most ~10 nodes once per refresh,
not per tick; the wish engine's heartbeat cost is listener dispatch, which is docs/924 M1 (PR #1080).

## Proof

Forced repros `wishpossiblenow-force`, `wishdedupmeaning-force`, `wishrecentmemory-force`, `wishrelevance-force`,
`wishretestaway-force` (`tools/harness/repros.json`): `WishFormationForce(<switch>, "run")` builds the case on an NPC (never a
household, selectable or unknown-scope Sim) with a detached test manager and calls EA's own method, which our hook wraps; off =
verdict BROKEN + would > 0, on = FIXED + fixed > 0. `WishFormationForce("all", "rows")` checks the pure decisions (memory factor,
picker and keep rules). `wishltwpicker` and `wishkeepswitchhh` are exempt in `fix-repro-check.ts` (they act only on active-household
Sims, which test tooling does not touch; the picker is a modal).

Not yet run in game.

`wishltwpicker` asks once per Sim. The notes (who was asked, who waits, the alarm) are dropped when the world is left: another save, or an
earlier one, has the same Sims not asked yet. Read in the code, not run in game.
