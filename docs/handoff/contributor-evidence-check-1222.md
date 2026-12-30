# Handoff: contributor evidence check (2026-12-22)

Branch `feature/contributor-evidence-check-1222`, no game run. The 14 findings of the first review (6 MAJOR, 8 MINOR) and the findings of the second review are done in `tools/pr-evidence.ts` and the docs; `--self-check` passes.
Open: rule review before the merge; mutation-row runs waived to 12-25 (approver not recorded).
PRs #1110 and #1111: zombieflagswap, zombiegohomehh and supervampelder are now MISSING because their Off/On lines do not give both slots in both arms.
Exit 3 (CHECK BY HAND) is normal for a PR with C# or C++ code, so the CI job prints a warning and stays green for those; exit 1 and 2 are red. The job is advisory.
