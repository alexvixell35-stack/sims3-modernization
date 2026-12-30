# EA smoke 1220: reply for the EA laptop

Branch `bugfix/v036-rc4-ea-smoke-rule2-1220` (private dev remote), sha in the PR comment.

Cause: the v036-smoke buffgridtick rule accepted only one of the two designed 250 ms fallbacks and exactly `failed 1`.
`BuffGridTickCore.Changed` (drop stale, `rebuilt at once`) and `WatchStep` (`run by the watchdog`) both rebuild the grid;
docs/1040 lists the bound as "harmless, only a counter". Run 1 hit the watchdog, run 2 the drop-stale path.
Code unchanged, rc4 package unchanged (no rebuild, Steam not affected).

Rule now: `failed 0`, or `failed [1-9]\d*` with last error exactly `...250 ms; run by the watchdog` or `...250 ms; rebuilt at once`,
and still `cells bad 0`, `matches True`, reuse `failed 0`. Any other error text (no HudModel, update error, direct rebuild exception) still fails.

Rerun: take this branch's tools/harness/repros.json (or cherry-pick the one commit) onto test/ea-v036rc4b-1219, then rerun
only the smoke job of `v036-ea-v036rc4b-smoke-1220` after `rc4b-rest2-1220` (running after gapa2-protest-lights4-1220).
The step-count redesign proposed in 7876620663 is a code change, left for v0.3.7.
