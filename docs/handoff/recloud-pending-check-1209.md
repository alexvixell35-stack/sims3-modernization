# Handoff: re-cloud waits for the lot's page-in check (docs/370 §172), 2026-12-09

Stopped at the 200k-context hand-off. Both commits are WIP. No game run.

## State
- Steam `bugfix/clouded-recloud-pending-check-1209` (worktree s3m-recloudpend, off b854ee960): fe22ec491. `RcOut` refuses a lot whose page-in check is queued (`recloud refused lot=0x...: page-in check in flight (retry)`). RcStep retries this for up to 60 s. Every re-cloud op reaches `RcOut`, and it is the only `OutBegin` call site. No switch. The recloud selftest catches all 3 new wiring mutants. docs/370 §172, docs/51 I-OBJT-6, index, PLAN.
- EA `bugfix/ea-alarmcarry-fix3-1209` (worktree s3m-ea-ac3, off fix2 f843228bf, has `enableintrotutorial`): the same code in 7a3194294, plus repro `clouded-recloudpend-st` and queue `clouded-alarmcarry-store-fix3-1209-ea`:
  - job 1: the f5ad32545 ST repro;
  - job 2: `st-clouded-recloudpend-1209-ea`, the forced pending-check arm.
- EA set `clouded-1208l-ea169-sp-fix2-ac2`: ts3fixes sha256 26e8febd6313..., tuning 72d9980ba04b...; asi, ini and agent are the fix2-ac bytes. Registered in builds.json (uncommitted in s3m-ea-ac3): asi and ts3fixes. The ini and agent `builds.ts add` failed: they need the right `--kind`.
- Dry-run on ea-laptop with the ea launch: 49 ok and 52 ok, 0 fail.

## Selftest status
- Steam: compile 565 ok; self-checks 491 PASS, 0 FAIL, 2 TIMEOUT (cloudedidentity, kitbench). The timeouts came from a second selftest running in parallel; they were not rerun alone.
- EA: compile 563 ok. The self-check run was cut (exit 127 while running in parallel; the rerun was stopped at the hand-off).

## Left
1. Register the ini and agent of the set (`builds.ts add ... --kind ini|ts3agent`).
2. Rebuild ts3fixes after the commit or set `pinReason`: queue.ts WARNs "fixesPackage older than the last ts3fixes source change". The source is the same; the package was built before the commit.
3. Run selftest-all alone in both trees; rerun cloudedidentity and kitbench on Steam.
4. Drop the WIP labels and push.
5. Run the queue on the EA laptop. A job 2 without the refusal line did not fire: rerun it, it is not a pass.
