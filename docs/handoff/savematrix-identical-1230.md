# save matrix `identical` FAIL on SV and IP (2026-12-30)

- Job: save-matrix-separate-save-1227-ea-rerun1-1228, SV and IP. Verdict: harness bug (verified).
- Kept saves: the closing off save differs from the on save in nothing, only from the first off save. The paused world changed once between off and on and stayed.
- SV types cf84ec98, 06b981ed, 046a7235, 4d1a5589 (one lot); IP 05ed1226, 4d1a5589 (one lot). What moved is not named.
- Cause: the fix 812bd97c3b (bugfix/savematrix-identical-1224) was never merged. Ported here onto merge/clouding-final-1229. `save-matrix --self-check` ok; selftest-all and game not run.
- Those saves had no lot out (save-report carried=0 pagedin=0): they say nothing about the separate save path, for or against.
- A bracket cannot tell a one-way effect of switching the fixes on from world drift (only routeasync and discourage were toggled).
- Next: fold this branch before the final save matrix runs.
