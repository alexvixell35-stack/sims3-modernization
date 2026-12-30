# simnotexture-steam-1224: handoff

Done: ifdefs removed (eafix.cpp, eafix-test.h), ini lines moved to ts3native.ini, EA_ADD entry dropped (EA inis differ from before by one comment line), docs 67 §34b / 68 / 273, changelog, PLAN, repro ea-sim-no-texture, queue tools/harness/queues/simnotexture-steam-1224.json. Retail rows for all 8 addresses exist in ts3addr-retail167.h.

Open:
1. DONE: Steam, retail and EA compile OK, native selftest passed (build.cmd, rc=0). Asi files in native/ts3native/out-sn, out-sn-retail, out-sn-ea (rerun: %TEMP%\sn-build.cmd).
2. DONE: game-copy/ts3native.{asi,ini}.simnotexture-steam-1224 parked and in builds.json (lineage simnotexture-steam-1224). EA ini key=value lines unchanged; Steam SimNoTexture=1, Atlas=0, Repro=0.
3. DONE: queue dry-run rc=0 (added "rewind": "auto"; the repro watch was kind "log", which repro.ts runs as a stuck check that would fail: now "none"). Not run, no gate-check. Start from inside the worktree: `TS3_PROPAGATE=0 node tools/harness/chain.ts start simnotexture-1224 <absolute path of the queue file>`, only after gate-check passes and `track.ts status` shows the game slot free
4. Reading the off arm: the row is CRASH and the queue exits non-zero (expectFail does not cover crashes). It passes only if the crash report shows an AV read of 0x14 at 0x5EBE31. Any other address, or a PASS row, is a failure.
5. repros.json: the ea-sim-no-texture entry was moved before the sweep-* block (that block must stay last; interaction-sweep-report self-check).

The worktree has a game-copy junction: remove the worktree only with tools/worktree-clean.ts.

## Build set renamed for the gate
The build+queues row wants a builds.json name containing `simnotexture-steam-1224`, so the set was renamed (same files, same sha256: asi 20417d70d927 at that time, now 512c2eb34a06, ini f1dd56a79af8; built from e33f6c2e92, native/ unchanged since). Queue repinned, dry-run rc=0. The chain name stays `simnotexture-1224`.

After this commit: `node tools/selftest-all.ts` in the worktree, then from the main checkout `node tools/harness/gate-check.ts --branch bugfix/simnotexture-steam-1224`. On GATE PASS and a free slot (`chain.ts status` / `track.ts status`), start the chain as in step 3. The result is not recorded here (a later commit would stale the selftest stamp); check `probe-out/chain-simnotexture-1224*` and `track.ts status`. ts3-rule-reviewer is still due before the fold.

## 2026-12-25 rerun

First run hollow (no repro steps). Fixed in e37fe31f87; asi is now `.simnotexture-steam-1224b` (ini and packages unchanged). Rerun chain `simnotexture-rerun3-1225`: off arm must be CRASH with the 0x5EBE31 AV; on arm must PASS. If `forced create failure` is still missing, the state-9 create at 0x5CFB7C is not reached by these steps.

## 2026-12-25 result (chain simnotexture-rerun3-1225, build 3f9dd9d27e, asi 512c2eb34a06): fix proven

Off arm (`simnotex-off-crash`), game died:

    ea fix: SimNoTextureRepro: forced create failure #1
    exception C0000005 at 0x005EBE31 (info 00000000 00000014)

On arm (`simnotex-on-world`): PASS, 0 new script errors:

    ea fix: SimNoTexture #1: request 339878D0 (size tier 0, second texture missing): first texture missing, composite skipped

verdict.ts counts the off arm as FAIL ("game died", "/native did not answer: run void"). Known FAIL by design: the
harness has no expected-crash mark (`expectFail` never covers a crash, `expectHang` is for hangs). Read it by the log
line above; any other crash address is a real failure.
