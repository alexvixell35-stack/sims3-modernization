# Public preview/clouding-1219: handoff 4 (2026-12-19, PUSHED)

- Public branch `preview/clouding-1219` = 228ebdae0f (parent: public main b32674d3fd, unchanged). Source: ef90793354 on `preview-src/clouding-1219`.
- The two selftest FAILs are fixed in ef90793354: ten clouded entries sat after the sweep-* block in repros.json; the reprostep check still expected the line from before 67a6d63ea1.
- On ef90793354: incremental selftest 106 PASS, 0 FAIL, 44 TIMING deferred; gate-check PASS (base merge/rc1219d-prep-1219, not --full-timing). Publisher: public CI node job and private-pattern check ok.
- Privacy scan ran on tree 0a08100705; the pushed tree is c30c7f80ed, one line different (a test repo name in orchestrator-guard.ts, replaced by a new rule in `tools/public-strip-preview.json`).
- Dry runs in the clean public clone plus the zip files, on our own PC: ProSports, Egypt v2, Twinbrook, Isla Paradiso, Oasis Landing all exit 0.
- Not in the preview: the recloud-slot fix, PR 1166 (issue 1165: clouding does not start on the Steam Deck).

## Open
1. Rodney sends the go message. Nothing was posted.
2. Baseline doc: not started. Spec: `git show 7d93e735a1:docs/handoff/preview-clouding-1219.md`. Publish as a follow-up with `--append 228ebdae0f`.

Assisted with AI
