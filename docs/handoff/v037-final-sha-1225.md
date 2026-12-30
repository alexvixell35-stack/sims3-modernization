# v0.3.7 final sha (untracked on purpose: do not commit before the gate)

Head: 91e96e8451 on merge/v037-final-1224, pushed to dev. Set v037-1226 (both editions), no rebuild. No file changed since.
Pins checked 12-25: ts3fixes 9f55462e, ts3agent 46c988cb, asi Steam 85afa983 / EA cabba682, ini Steam 40c526f6 / EA e8a360d6.
No background runs alive. No smoke started, nothing sent to the Lenovo.

## Done
- Lenovo's queue.ts guard fix dc2106f7f9 (dev/bugfix/held-job-save-reload-guard-1225): NOT taken. Neither queue closes and
  restarts the game inside a job (v036-smoke load_save is in-game; no profile.repros list, matrix or rewind).
- Full selftest on 91e96e8451: 634 PASS, 0 FAIL, exit 0 (probe-out/selftest-full-v037-1226.log).
- Gate vs c3c16155c9: GATE FAIL, exit 2 (probe-out/gate-v037-1226.log). Rows: mutation FAIL (waived by owner, note for this
  head not written), build+queues FAIL (below). All other rows PASS; WARN household/also-changed/side as before.
  Last GATE PASS: b01da7f9fb (probe-out/v037-gate7.log).

## build+queues failures (queue metadata, no product code)
1. 16 queues "superseded": still pin v037-1225-steam167, lineage release-v037 is at v037-1226-steam167:
   force-{firebravepanic,fireinsurecar,fireownedlot,firesafe,foreigndead,fridgemultnohome,ghostjobload,ridehomeveh,
   schoolbusskip,takeallrefused,teenjobcarpool}-1222, force-pr1029-1221, force-pr850-1221, repro-regrolenull-1221,
   townmatch-1223, v037-savematrix-1225.
   `node tools/harness/repin.ts v037-1226-steam167 --queues <comma list>` exit 0 but did "0 OK, 0 skip, 0 fail"
   (probe-out/repin-1226.log): nothing repinned, reason not looked into (check --queues format, jobs with pinReason,
   gate leg 4 repinned pr1029 by hand).
2. In scope because repro age-up-abort-check changed (8e7f8ed6c5 / 91e96e8451): age-up-abort, deadrefs-ageup,
   small-fixes-1108 lack queue-level "rewind" (fix: "rewind": "auto"); bundle-1105, bundle-1105b also pin unregistered
   .imp1105/.imp1105b files (present in game-copy/). Options: `builds.ts add` them (dry-run message), or move the two
   dead queues to queues/archive with "rewind": false (precedent: fold-smoke-1211). Dry-run output: probe-out/dry-*.txt.
   Dry-run with env TS3_AUDIT_BASE=c3c16155c9.

## Next, in order
1. Fix the above in one commit, dry-run each, push.
2. TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full   (run_in_background, ~9 min; commit nothing while it runs)
3. Waiver note for the new head (mutation row only; format at gate-check.ts applyWaiver, branch merge/v037-final-1224):
   copy the form of `git notes --ref=waivers show b01da7f9fb`.
4. node tools/harness/gate-check.ts --branch merge/v037-final-1224 --base c3c16155c9 --full-timing   (~15-25 min)
5. node tools/harness/send-to-lenovo.ts --file game-copy/ts3native.asi.v037-1226-ea169 (and .ini, ts3fixes.package,
   ts3agent.package) --name v037-1226-ea --why "v0.3.7 EA run v037-ea-1224, sha <final sha>"
6. From this worktree: TS3_PROPAGATE=0 node tools/harness/chain.ts start <name> <abs path>/tools/harness/queues/v037-steam-plain-smoke-1225.json
   Publish later as in docs/handoff/v037-fold-1224.md with the v037-1226 names.

## Open (older)
- Age-up job proves the deferred flag is cleared, not a real later instantiation. Do not copy Lenovo job 671fc34a4 yet.
- EA queue order: fireblastbake and age-up jobs run after the smoke job.
- Proof packages (-famappreciate, -onaging, ...) lack the age-up fix; use for this release not checked.
- v037-steam-smoke-1224.json (-on) still in the tree, stale.
- ScriptError xmls of the b01da7f9fb smoke unread.

## Result 12-25 14:35 PHT (supersedes the above)
- Final sha f04aabd04b (queue metadata only), pushed. Full selftest 629 PASS, 0 FAIL (probe-out/selftest-full-v037-f04a.log).
- Gate vs c3c16155c9: GATE PASS, mutation WAIVED, WARN household / also-changed / side (probe-out/gate-v037-f04a.log).
  side: 71bcb434e9 docs/release-notes/v0.3.7.md drops the other parent's change: check before publishing.
- Sent to the Lenovo: 4 files v037-1226-ea169, name 2026-12-25-v037-1226-ea.
- Chain v037-smoke-f04a-1225 started 14:34 PHT (pid 43708). Not merged into master, not published.
- Next: read the smoke verdict, then the EA result of v037-ea-1224.
- 14:41 PHT: smoke job v037-plain-smoke-bp-steam running (queue pid 9616, TS3W 15744). Left running on purpose.
  This handoff commit is docs only; the gated and built sha stays f04aabd04b.
- Uncommitted on purpose: change-ledger and results files the running queue is writing.
- My background shells: none.
