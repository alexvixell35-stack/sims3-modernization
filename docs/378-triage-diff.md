# 378. No-AI triage of failed clouded jobs (triage-diff)

2026-12-06, harness tooling only, no game run. Rodney 12-06: cut triage cycles and tokens with "scripts that do the comparisons".
Branch `feature/triage-diff-1206`.

## 1. What it does

`node tools/harness/triage-diff.ts <queue | queue .jsonl | job .log> [--job id] [--since utc] [--lots] [--last] [--append]`

For every failed row of the queue jsonl (`probe-out/queue/<queue>-<date>.jsonl`) it reads:
- the row's `verdict` lines (full, not the cut results-md row) and its `build` commit;
- the job's `ts3native.log` (row `nativeLog`; `ts3fixes: + ` pieces joined);
- the job log slice between the row's `time` and `end` (UTC timestamps), for step answers such as `ERROR speed must be ...`.

Every failed check is one item: a `SOFT FAIL` / `FAIL` line, or one `log /re/` part of an events-not-fired or forbidden line.
Each item and each differing lot is matched against `docs/data/triage-known-causes.json` (first match wins):

| verdict | meaning | job outcome |
|---|---|---|
| `known` | a bug with fix commit(s) `fix` | KNOWN while at least one listed commit is not an ancestor of the row's build (`git merge-base --is-ancestor`); all in the build = UNKNOWN (regression or new cause) |
| `expected` | ruled EA behaviour (WeatherStone spawn on a born lot) | EXPECTED |
| `collateral` | echo of another failed check (roundtrip events/forbidden lines, game-2 lines never logged after an earlier stop) | follows a primary item; alone = UNKNOWN |
| `byLots` | round trip / page-in differs | explained when every differing lot it covers is |

Lots: every lot with a `roundtrip-diff`, `cloudedborn: differs`, `reload-in census=differs`, `pagein ... census=differs` or
`recloud: FAIL` line, plus lots named only in the round trip answer (their lines lost to the log cap). Table columns: lot,
judged-by (`save` / `pagein` / `row`), counts (`objects`, `held`, `native`, `sims`), class diff (`+/-Class xN`, leveldiff), class.

Output per failed row: at most 10 summary lines (grouped by cause, with "fixed in X, not in build Y"); for UNKNOWN rows the
unexplained lots and the 20 most relevant raw lines. Exit 0 = all KNOWN/EXPECTED, 2 = UNKNOWN present, 1 = input error.

## 2. Hook

`chain.ts` runs it after every queue that ends non-zero (not after a preflight FAIL): newest jsonl of the queue's worktree, rows
since the queue started, `--append` to `probe-out/queue/triage-<queue>.md`; the chain log gets
`triage <queue>: all KNOWN/EXPECTED | UNKNOWN present (agent) -> <md>`. The main session reads that file and spawns an agent only
for UNKNOWN rows. `verdict.ts` stays read-only (its self-test forbids writes), so the hook lives in chain.ts.

## 3. Catalog

`docs/data/triage-known-causes.json`, 24 entries from the 2026-12-05/06 clouded-integ-1205c triage (docs/370 §80-§87, docs/376 §11,
docs/51 §677-§679, fix commits 6b53d70d2 .. c3e00b4e0, eac45eadd). Each entry has real lines from those runs as `cases.match`
(`cases.when` for its `when` fact, `cases.noMatch` where a near miss exists). New cause: add an entry with its real line and fix
commit; the self-check proves the line classifies as that entry.

## 4. Acceptance on the 2026-12-05/06 runs [verified, counted]

16 failed rows (c1205c 13:53..20:50, c11 21:21, c12 22:20; c1205c 13:15 had no row, 19:33 passed).

- 12 of 16 rows come out fully KNOWN with the cause and fix the triage named: sv-smoke 13:53 / 14:35 (re-cloud refused, hollow),
  15:17 (row baseline), 16:13 (PhoneSmart, inventory MaxInt, re-cloud row, ToyBox toys), 17:17 (Held count), 18:02 (paged save
  census, toys), 18:50 (mark-world regex, log cap, tomb TargetException), rhaway-prosports (yield), rhaway-sp (set_speed),
  sv-lane-d (status left after Play), c11 (Sim-held TrashPile), c12 (stale rewind-spike.exe).
- 4 rows come out UNKNOWN, each with its triaged cause also found: ol-timeportal (no-reload row 5aecaee04; open: 2 `born
  mark-refused`, 3 new script errors, holder use-check), bp-publicroom (status left aa00672ac, WBD 60669b8a2, apartment marker
  60669b8a2; open: 14 `cloudedhooks: disagree`, holder use-check), mh-lane-d (no-reload row; open: step 12 `CloudedBornLeft` 1 after 1200 s, lot
  0xAE66005601EA9090 29/41, `cloudedhooks: disagree`), bp-lane-d (re-cloud candidates aa00672ac, 13 WBD lots 60669b8a2; open:
  TreePlumbPurple / TreeBamboo, two count-only lots, 0xF5900033F6B258B0 re-cloud row with both fixes in the build).
- 45 KNOWN/EXPECTED cause groups over the 16 rows, each matching the cause and fix commit today's triage found for that
  signature (hit rate 100% on triaged causes, 0 misclassified); 12 UNKNOWN groups, none of which had a triage. Rows needing an
  agent: 4 of 16 (was 16 of 16).

## 5. Limits

- `native.json` is not read (no check needed it today).
- Collateral is trusted once any primary item of the row is explained; a real second failure that only shows as a missing
  game-2 line is hidden behind it until the primary is fixed.
- Classes come from logged lines only: a diff whose per-lot lines were dropped by the log cap falls back to the answer's
  counts (no classes).

## 6. Triage pack (triage-pack.ts, 2026-12-09)

Agents get only the FAILING data: `node tools/harness/triage-pack.ts <queue|jsonl|job.log> [--job id] [--since utc] [--out file|dir] [--root checkout]`
writes one markdown pack per failed job (<= 8 KB, cut with a note beyond that); `--chain <name> --since <utc>` packs every failed
queue of a chain (state file chain-<name>.json) and prints one line per job: `<job> <class> <bytes> B <path>`. Exit 0 = nothing needs
an agent, 2 = some job has UNKNOWN or a read-back mismatch, 1 = input error.

Pack = verdict FAIL lines; triage-diff class per check (grouped by cause, "fixed in X, not in build Y"); for UNKNOWN only: the
unexplained lots (objdiff identity lines, matches removed), <= 20 raw lines, the job's NEW script errors grouped by exception + top 5
frames (known-script-errors.json matches ignored and counted); always: the read-back line; the candidate fix commits (causes' fixes,
fix-ledger rows whose `fixed` signature names the job, pending tips) with in-build yes/no/unknown; the paths of the full logs (job
log, ts3native.log, machine and autshadow jsonl) for a named gap only.

Classes: `known` / `expected` (no agent), `covered-pending` (no agent), `UNKNOWN` and `variant-collapse` (agent). **Read-back**: the row's
asi pin must be among the builds.json names of its sha (`buildCheck.asiDb`), the pinned fixes package among `fixesDb`, the fixes tuning
sha equal to the pinned one, `version` equal to the log version, and every ini key of the queue job read back with its value; any
mismatch = `VARIANT-COLLAPSE` (the arm did not run what the queue pinned).

**Pending branches** (`docs/data/triage-pending-fixes.json`): a fix pushed to a branch that the running chain's build does not contain.
Each entry (id, branch, tip, on verdict|lot, match regex, optional when, note, cases.match real lines) is treated like a known cause
fixed in `tip`: matching checks/lots become KNOWN "pending <branch>@<tip>" until the tip is an ancestor of the job's build, then they turn
UNKNOWN (regression). The merger updates the file at each fold (add on a fix push, delete when the tip is in the pinned build).

Hook: `chain.ts` runs `triage-diff.ts --append` and `triage-pack.ts` after every queue that ends non-zero (not a preflight FAIL); the chain log
gets `triage <queue>: no agent needed | AGENT for UNKNOWN: <job> <class> <pack>`. `TS3_TRIAGE=0` turns it off. The agent for exit 2 is
`.claude/agents/ts3-clouded-triage.md` (sonnet).

Real-run check 2026-12-09 on the clouded-cost-1208 chain, newest FAIL rows (read-only): see the commit message.
