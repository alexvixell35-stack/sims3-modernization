# Handoff: per-object keep, rabbit-hole and role-giver lots (2026-12-05)

Branch `gaps/rh-roleskip-1205` (worktree `.claude/worktrees/rh-skip-1205`, from `gaps/e-classifier-1205` + merge of
`gaps/f-desim-stub-1205`). Design, static table and offline numbers: docs/370 §56. Built, not run, queue NOT ARMED.

Done:
- Native gate on the create call at 0xC71067 (`ClCreateGate`, `[Clouded] KeepObjects=1`), keep-row flag 16, `k <lot> <object>`
  cloud rows, page-in twins; native selftest `selftest.exe --clouded` PASS.
- Managed `kCloudedKeepObjects`: `CbKeepCloud` (mark), `CloudedCore.KeepKind` / `KeepPlan` / `KeepNeedsOthers` (api 11),
  live scan never de-sims a keep lot; role-giver pins on community lots only (§48 input).
- Selftests + mutations (cloudedcensus 13/13), world scan columns `would_born_keep` / `reason_keep` / `kept_objects`.
- Builds `native.clouded-rhskip-1205`, `ts3fixes.clouded-rhskip-1205` staged in game-copy; queue `clouded-rhskip-1205.json`
  (SV + BP, repros `clouded-rhskip-sv` / `-bp`), dry-run clean.

Left:
1. Queue fixture: the work / school steps are optional (new-game household may have no job). Add a forced job (career join
   op) and a forced visit to a born keep venue with staff (a CloudedBornCheck op that picks a keep lot), then make them required.
2. World scan: apply `KeepNeedsOthers` and the §48 community-only role-giver rule (numbers in §56.3 are an upper bound).
3. Re-cloud (gaps/f2) must reuse the keep set and never destroy a kept rabbit hole (K3).
4. docs/51 rows at merge (§56.4 list).
5. Full native selftest (build.cmd) failed twice on the unseenfbc timing assert (line 503) while game chains ran; rerun on a
   quiet machine.

Decisions for Rodney: arm `clouded-rhskip-1205`; accept no load-time gain (records cannot be skipped, only fewer live objects);
role-giver lots page in as soon as staff head to the giver (exact, smaller gain).
