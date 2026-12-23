# Handoff: gap E, CloudedHooks classifier (2026-12-05)

Branch `gaps/e-classifier-1205` (worktree `.claude/worktrees/gaps-e-1205`). Details: docs/370 §41 (§41.7-§41.10 gape2, §41.11
gape3), docs/51 V-660-19..26, I-660-28..36.

Done (gape3): data-keyed readers per object (`CbReadKeyed`), unsettled data objects adopted by position, sweep limited to page-in
data objects (ours / foreign sets), `cloudedborn: pairing ... path=` line, thread check of the 9 sites (sim thread, safe), Potion /
SculptingStation / SlidingBookcase replays + pins lifted, census selftest updated (stale mutant anchor fixed). Builds
`native.clouded-gape3-1205` + `ts3fixes.clouded-gape3-1205` registered; queue `clouded-all-gape3-1205` dry-run clean, not armed.

Left:
1. Run `clouded-all-gape3-1205` (correctness). Watch `wbd-adopted`, `old-instance`, `kept-foreign`, `data-keyed readers ran`.
2. After a run shows `path=defer` and no `unpaired`: drop `sCbArch` / `CbDropArchTwins` / re-key and the Mark op 5 pre-count.
3. TraitChip / TreasureChestEP10 / Wildflower: record world-start chip owner ids and household-switch / winter event times in the
   StartupComplete hook, then replay exactly and lift (each stays PIN until then).
4. Wildflower spring growth places flowers on community lots that may still be paged out (all born community lots, not one pin).
5. Lever 1 (`gaps/lever1-venues-1205`): cherry-pick its untyped-community-lot fix once committed (none at 8e82c5155).
