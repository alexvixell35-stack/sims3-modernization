# Queue archive 2026-12-19 (bugfix/clouding-gap-tests-1219)

Old queues that failed the gate (`gate-check.ts --branch bugfix/clouding-gap-tests-1219 --base merge/rc1219d-prep-1219`, build+queues row) and predate the rc1219d candidate. Rodney allowed archiving old failing queues that are no longer needed (2026-12-19). Same rule and layout as docs/data/queue-archive-1212.md: moved to `tools/harness/queues/archive/`.
Checked 2026-12-19 [verified]: `node tools/harness/verdict.ts <queue>` finds no result rows for either queue in this checkout or the main checkout (TS3_REPO set), so 0 of their jobs ever ran; their agent package is missing in `game-copy/`; no backlog or chain script names them.

| queue | class | new folder | jobs with a result | proof |
|---|---|---|---|---|
| world-census-ep-fix2f-rerun1-1209-ea | EA | archive/ | 0/2 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2f). Its question (Al Simhara census and sweep, 12-09 build fix2f) is asked again on the rc1219d pin by job egypt-gap-sweep-rc1219d of clouded-sweep-egypt-rc1219d-1219. That job is Steam 1.67; the EA 1.69 edition of Egypt is not re-asked there [inferred: no EA Egypt job in the candidate's queues was checked] |
| world-egypt-spawnref-fix2i-1209-ea | EA | archive/ | 0/3 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2i-on). Egypt sweep part covered by the same rc1219d Egypt job; the Egypt save round trip job (clouded-integ-egypt) has no counterpart in the gap queues |

Not archived: `ea-pins-keep-1211-1208zf` (0 of 6 jobs ran). Its keep kinds vehicle, role set and gangway are asked again by the gap queue (tb vehicle + urnstone, ol role set, ip gangway), but kind "named warp" (job egypt-pins-keep-warp) is not: the Egypt gap job has no `keepkind` requirement and no `Clouded.KeepObjects`. It cannot be recorded as superseded.
