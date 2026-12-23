# v0.3.4 release merge-back (2026-12-11)

Branch `merge/v034-1211`, worktree `.claude/worktrees/merge-v034-1211`. Release-merge exemption past gate-check (Rodney 12-11; fix-ledger row 2026-12-11T15:30).

Done:
- Merged release/v034-prep (80d15a192), release/v034-rc (already in prep), bugfix/rc-final-1211 (bb2be5dc4); check-log-paths.ts kept in selftest-all.
- Merged dev master in steps with rerere off: 1fe613189 (af212ebc8), f84bd91cb (d69dc51df), 52c2fbcd4 (b5321feb3, ledger + reservations union), registry fix a59ec69c5 (ff; `registry.ts check` 0 problems), 17f1ded23 (395eeb856, gate-check --self-check ok), 6ddf84577 (selftest compile retry).
- repros.json: one memload-bp entry before the sweep-* block.
- Release-only files checked against the pre-master merge: none reverted.
- Publish dry-run on the merge branch: 38 files, +2383/-82 vs public main (no large deletions).
- Public PRs: #583/#584/#496 closed (in v0.3.4); 28 sync PRs closed as superseded. Still open (content not in main): #977, #978, #983, #985, #997.
- PLAN.md note: register the EA zip as ts3native.asi.rel034 when Lenovo posts it.

Left:
1. `node tools/selftest-all.ts --changed` on the head of merge/v034-1211 must be GREEN (earlier runs: only lock-wait TIMEOUTs and the ESM compile flake that 6ddf84577 fixes).
2. If dev master moved again: `git -c rerere.enabled=false merge` it, rerun step 1.
3. When `track.ts status` shows no running job: `git -C <main checkout> merge --ff-only merge/v034-1211` (main checkout stays on master), then push master to dev with the token credential helper (never force).
4. One-line note on dev PR #3 ending with "🤖 Assisted with AI together with @rodneypantonial".
5. `node tools/agent-merge.cjs finish` for release/v034-prep, release/v034-rc, bugfix/rc-final-1211 and bugfix/registry-v034-1211; report non-zero exits.
