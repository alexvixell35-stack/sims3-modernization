# p5b-race-1230: 0xC0000005 of TestP5b run alone

Result: skipped test setup, not a product race (a). Product code unchanged.

## Cause [verified, symbolized crash runs with a temporary `--p5b` shortcut]
TestP5b leaned on state that earlier tests leave behind. Run alone, in the order hit:

| Missing | Crash | Where the product sets it before use |
|---|---|---|
| `g_qpf` | divide by zero, `UsSince` in `P5bOpen` (p5b.cpp:196) | `StartWorker` / budget init, ts3native.cpp (`QueryPerformanceFrequency`) |
| `g_p4Heap`, `g_p4Buf` | AV, `HeapAlloc(NULL)` from `P4Alloc` (p4.cpp:570), worker thread | p4.cpp:1598-1600, before `g_p4On = 1` (:1626) |
| `g_fpVt` | call to 0, `P4FakeListFree`, main thread | test fake only |
| `g_hostPtr` | AV read 0x011EE514, `CanYield` in `WaitAsyncDone` (ts3native.cpp:5657), main thread | the game's own global, always mapped in TS3W |

The last one is why it was flaky [inferred]: `CanYield` is called only when a destroy finds the job running, and 0x011EE514 is mapped in the
selftest process only by chance. In a full run an earlier test leaves `g_hostPtr` pointing at its own fake (printed: 0x20D14238).

Fix: TestP5b sets all of it (p5b-test.h).

## Runs
- TestP5b alone, fixed: 20/20 idle (before the last comment-only state; same code).
- Control with only TestP4..TestP5 in front (old test): 1/20; those tests also need earlier state (TestP4 reads 0x011D9128,
  p4.cpp:1297), so a partial prefix is no valid control. The control that works is the full selftest.

## Not done
- 20 full-selftest passes under load (about 2.5 min each idle).
- Hand-applied product breaks against `assert(probed == 3)` / `inJ[0][C_STEER] == 0` (p5b-test.h ~:460-482). Candidates:
  `P5bAllowed` (p5b.cpp:127) without the `t_steerRet` steer row; `P5bGate` returning `P5B_NO` for G12, then for G0.
- played-test.h:201, the 5 s wait on a sharing violation: not looked at.

Shortcut used (not committed): in `main`, `if (!strcmp(argv[1], "--p5b")) return TestP5b(), 0;` plus an unhandled-exception filter with dbghelp
(`/DELAYLOAD:dbghelp.dll`, else the heapcall test's "dbghelp not loaded" assert fails). Scratch files `native/ts3native/p5b-race-1230-*` and
`out-p5b*` in the worktree are untracked.

## P5c job hang at p5c-test.h:195 under load: NOT settled
- Watchdog now prints worker step, two EIP samples, worker and sim CPU time, reports every 5 s, fails at 60 s, logs a
  late finish. Symbolize EIPs with `selftest.map` (build with `/MAP`). Worker steps: 1 lock, 2 PlanLockedHook, 10-13 the
  P5c clone run (11 = door ask), 3 tail, 4 done.
- [verified] Mutant (job 7005 never set J_DONE): 12 reports, assert at 60 s (worker step 4, window 0).
- Load runs (6 below-normal loaders, test below normal, 8 CPUs, other work on the PC): 25 finished, 19 pass, 0 watchdog
  hits, no job over 5 s. 3 failures at the FreeLock TIMING_ASSERT (now prints its numbers), 3 at p5fault-test.h:120 (twice)
  and :130 (2 s escalation checks, plain asserts).
- [inferred] Old failure state (job running, window 1, owner 0, waiters 0) = worker inside the clone run; the P5c fake plan
  has no wait there, so CPU starvation is likely. No printed CPU time from a real hit yet.
- Next hit decides: step 11 with near-zero CPU gain and unchanged EIP = waiting (race); CPU growing or late finish = starvation.

## Second pass (2026-12-30, read only; stopped on the context cap, no runs, no code change)
Shipped state [verified, clouding-final-1229 native/ts3native/ts3native.ini:2026-2107]: `[RouteSnap]` Mode=0, ReleaseLock=0,
ReleaseGates=0, FreeLock=0, so P5, P5b and P5c are off for players. Opt-in only: tools/release-features.ts `routesnap` turns
them on; its comment says CI keeps [RouteSnap] out of the release defaults (release workflow itself not read).

P5c hang state (job running, window 1, owner 0, waiters 0): window 1 = worker between `P5bOpen` (p5b.cpp:181) and `P5bRetake`.
- [verified] `P5bOpen` wait on g_p5bIn: bounded (kP5bInWaitUs). `P4Arm` in P5: waitNr false, no loop. `P5bSpin`: QPC bound.
  `P5bFakeDoor`: no wait; `g_p4PoolsEnterJob` = NULL in the P5b fake setup (p5b-test.h:198), so no SRW there.
- [inferred] `P5bRetake` loop and a door ask: with owner 0 the try succeeds, and the ask retakes first (window 0).
- Not read: `P4CloneAcquire` for the test provider and the rest of `P4RunClone`, `k.auMode` (AskLent keeps window 1 in an ask),
  whether p5c-test.h changes the pool hooks. So proof by exclusion is NOT complete.

p5fault-test.h:120 / :130 [inferred, test weakness]: `P5fJob` holds the lent lock only if the test thread happens to see
`g_p5bWin && g_p5bBody` during the 20 ms clone run; starved, it never holds, so watchdog (:120) / escalation (:130) is not
counted. A holder preempted past 4000 ms would also break :120-121. Proposed fix: repeat the job until `held` (bounded, 20
tries) and keep the asserts; mutants: watchdog increment p5b.cpp:231, escalation p5b.cpp:237. Not done.

Next: finish the three unread points, then the load repro (step 3 of the brief). Chains 157 and 162 were running at 07:51 PHT.

## Third pass (2026-12-30, tests changed, commit 41f5f2eb5)
- Packages [verified by reading the ini inside each zip]: preview-clouding-1229 (Steam), v0.3.7 (Steam and EA 1.69), v0.3.3-exp.20261203 all have [RouteSnap] Enabled=1, Mode=0, ReleaseLock=0, ReleaseGates=0, FreeLock=0: P5, P5b, P5c off. verified-switches.json touches only DoorMemoX (blocked). The release workflow is build.yml and ships the repo ini.
- Done: p5fault retry (20 tries), 60 s P5b watchdog, FreeLock not judged under 0.8 cpu/wall.
- Mutants: watchdog count removed fails p5fault-test.h:126, escalation count removed fails :141, phase 2 waits x20 fails p5c-test.h:409 (judged, cpu/wall 0.92/0.97). A first x20 run was not judged (0.78/0.67) and passed.
- Load: 20/20 TestP5b-only runs (uncommitted --p5b shortcut; 6 below-normal loaders, 8 CPUs), no failed run, so no watchdog hit. Output of passing runs was not kept, so not-judged and LATE counts under load are unknown.
- One full selftest.exe: ok; FreeLock not judged there (0.67/0.96, other work on the PC).
- **OPEN**: the P5c job hang under load, opt-in routesnap only. Unread: P4CloneAcquire with the test provider and the rest of P4RunClone, auMode AskLent, P5c pool hooks.
