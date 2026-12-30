# far-tpgate-1212 (P2 of far-sim-on-1212d)

Causes of bp-tpgate-far, per run:
- 12-07: hollow, the pick was far-excluded (why=excl). Fixed 74993c5ea.
- 12-08 rerun1: harness, farheld read the wrong registry. Fixed 200c45ad6.
- 12-08 rerun2: our bug, take inside R_far rebuilt next frame. Fixed 25a3482e8, ab7808572. The wake rule is proven by the sibling job bp-clouded-desimfar 12-08 ("Kai Leiko rebuilt before approach"), not by the rerun2 log.
- 12-12 bp-fargate-open-tpgate: regex without farpick (fixed 904a3c50e). Its log also shows "pagein-for sim=Wayne Bumble why=heading (born)" then "npc-refused via=run": the born scan paged the lot in before H1. Fixed here (TgTripQueued).

Not compiled, no selftest, mutant or dry run done. Todo: compile, tpgate + unloaddesim + householdexempt selftests with --mutate, then rerun.
Also here: far-fallback names the exclusion; the tpgate repro allows natural far declines.

Smoke draft: far-smoke-1212.queue-draft.json (repro clouded-desimfar-save-farfirst-bp, PIN-TBD, not dry-run). It does not yet count the whole town nor check missing or duplicated Sims after the reload; add an npc_ledger step.
Far-Sim without clouding: farsim-fs16-placeholder, -level and -save passed on 12-06 (farstack-pr-1206, Bridgeport).
