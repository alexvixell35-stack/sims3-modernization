# Archive

Finished handoffs and old plan text. Nothing here is current: for the current state read `STATUS.md` (maintainer's checkout) or the top of `PLAN.md`. Files here stay searchable (`grep -r`, `node tools/docs-find.ts`) and still count for the cleanup tool.

## What moves here

- `handoff/`: a `docs/handoff/<lane>.md` whose lane is merged, dropped or replaced by a newer handoff. Move it with `git mv` so its history follows. If a lane turns out to be open after all, `git mv` it back.
- `PLAN-*.md` (not done yet): old `PLAN.md` sections, split off by date once the long log is trimmed.

## Rules for a move

1. **Links:** move a file only when no other file names its path (`git grep -F "handoff/<lane>"`), or update those links in the same commit. Other branches count too: a link that a branch still adds breaks when it merges.
2. **Cleanup tool:** `tools/harness/cleanup.ts` reads this folder like the rest of `docs/` (saves, dumps and probe outputs named here are kept), so a move never lets cleanup delete something a handoff names.
3. **Big moves wait for the integration merge:** `PLAN.md` and handoffs that open branches still edit or link to (`merge/integration-1212e` has 241 handoffs and its own 3.2 MB `PLAN.md`) move after that branch is merged, so the merge does not conflict.

## Moved so far

2026-12-14: 10 handoffs from 2026-12-03 to 2026-12-08 that no file outside `docs/handoff/` named, on master or on `merge/integration-1212e`, and that the integration branch carries unchanged: `chain-skip-fixed-1208`, `clouded-save-load-1204`, `gaps-a-catalogue-1205`, `gaps-c-audit-1205`, `gaps-d-worldscan-1205`, `gaps-f2-recloud-rc7-1205`, `holders-epA-b-1205`, `holders-epB-b2-1205`, `night-1203`, `release-v033-1203`.
