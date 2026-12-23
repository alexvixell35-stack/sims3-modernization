---
name: ts3-track
description: Switch game test tracks cleanly (stop chain scripts and queue.ts, clear stale job-running/main.lock/holds/tail watchers, start the next chain) and open/close a build window. Use for "switch track", "stop the chain", "start chain X instead", "build window", "what is running", stale hold or job-running.
---
# Test track switch

From any checkout (works on the main checkout's `probe-out/queue`), Node >= 22.18:

```
node tools/harness/chain.ts start|status|stop <name> ...      # start a chain of queues detached (docs/283 §9); track.ts status lists it as chain-<name>.ts and stop/switch kill it
node tools/harness/track.ts status                         # hold, job (pid alive?), TS3W.exe, chains, queues, main.lock, tail watchers; flags STALE
node tools/harness/track.ts stop --after-job               # hold, wait for the running job, stop chains + queue.ts, clean, release hold
node tools/harness/track.ts reap-watchers [--older-than-h 6]  # kill leaked tail/grep (older than N h) by pid, prints the count; follow logs with watch.ts, never tail -F
node tools/harness/waitfor.ts list | reap [--dry-run]         # managed waits (docs/1009): table of live waits; kill waits with a dead owner or past deadline + orphan sleep/shell loops
node tools/harness/track.ts stop                           # same now: also kills the job's tree and TS3W.exe
node tools/harness/track.ts switch probe-out/queue/<chain>.sh [--after-job]   # stop, then start it detached (out: probe-out/queue/<chain>.out)
node tools/harness/track.ts marker "<text>"                # inside a chain: line in the .out + probe-out/queue/<chain>.markers (handover lines)
node tools/harness/track.ts wait-marker <chain> "<text>"   # block until that marker; exit 3 when the chain is gone without it (never grep the .out)
node tools/harness/track.ts build-window <reason>          # hold "build-window: <reason>", wait for the job to end, "ok to build"
node tools/harness/track.ts build-done                     # release the hold, only if it is a build-window hold
```

Prefer `--after-job` while a job runs (no lost run). After a hard `stop` that killed TS3W.exe, check the Game\Bin pair before the next run. `build-done` leaves other holds (Rodney's) alone; `stop` kills only chains/queues/job/game owned by the calling checkout (others and unknown-owner ones are listed; `--all` kills them) and releases any hold it may, so read `status` first. hold, job-running and main.lock are always the main checkout's (also from a worktree); from a worktree `stop`/`build-done`/`hold.ts off` release only a hold that worktree set, else `--force-hold` (`hold.ts off --force`). Report the output as is.
