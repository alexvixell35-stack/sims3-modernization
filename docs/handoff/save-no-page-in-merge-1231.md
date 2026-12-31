# Handoff: save without page-in, first real merge (2026-12-31)

Branch `feature/save-no-page-in-1226`, not pushed. Read docs/1060 §11.16 and §12.

- Done: `tools/save-page-merge.ts` answers kind 2 statics from the save; self-check passes. One real page merged.
- Scratch (never commit): `C:\\ts3wt\\save-no-page-in-1226-scratch` (copies of page and saves; `dbg.ts` prints the chosen static records).
- Sample source: `probe-out/workday-repro-1213/20261227T025235-*` in the worktree; page in the user folder `ts3native/lw/clouded/SunsetValley/ffd201f6b69d5ed0` (copy only).
- Not run: selftest-all, gate-check (not allowed in this job); independent reader; game load.
- Next: §12 step 1.
