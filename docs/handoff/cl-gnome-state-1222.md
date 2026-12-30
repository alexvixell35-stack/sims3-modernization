# Handoff: gnome state difference on re-cloud (hhaway mv), 2026-12-22

Branch `bugfix/cl-gnome-state-1222` from 799ebf9a3f. Built and run in game: chain `gnome-mv-1222`, job `mv-hh-sweep-rc1219d2`, 2026-12-22: PASS on 9 lots, 1 skipped (a household lives there); lot 0x08F3004CBB58CD90 now reads `state=equal`.
The fix makes the check ignore the random pose fields (`mCanKick`, `mCurrentModelName`) of magic gnomes; it does not restore the pose, so a gnome may stand in another pose after a re-cloud. Not covered: saving while clouded, reload from disk, household lots.
Result table: docs/data/results/2026-12-22-queue-clouded-sweep-mv-gnome-1222.md. The sections below are the history of the lane.

## Finding
- [verified, log] Job mv of `clouded-sweep-venues-hhaway-rerun2-1220`, lot 0x08F3004CBB58CD90, `recloud in` line in its ts3native.log:
  `census=equal objects=235/235 ... pose=equal state=differs fields=2297 n=4 [MagicGnomeBase.mCanKick x2, MagicGnomeBase.mCurrentModelName x2]`. That is the full list; the sweep row was cut at 160 characters.
- [verified, decompile] `MagicGnome.OnStartup` calls `ChangePose(GetRandomMagicGnomePose())`; `ChangePose` sets exactly these two fields. `GameObject.Init` calls `OnStartup` for `postLoad` too, so a vanilla save and load picks a new pose as well.
- [inferred] The two objects are `MagicGnome` or a subclass: the log names the declaring class, not the object class. Of the classes read, only this one changes the pose at startup.
- A gnome on a clouded lot can therefore stand in another pose after each re-cloud, not only after a load. No save data beyond the pose changes. Not restored, same rule as docs/370 §186.

## Build used by the job
- Pinned `ts3fixes.package.cl-recloud-keepnear-1220b-steam167` (registry sha256 = file on disk, built at 0aa9d3d09c). `mods/ts3fixes/src` is identical at 0aa9d3d09c and 799ebf9a3f, so STALE-PIN hid no fix of this lane. No separate read-back of the loaded ts3fixes package was found.
- No commit on any ref changes `mCanKick` or `mCurrentModelName` handling in `mods` or `tools`.

## Queue PASS against verdict MISMATCH
- `recloudInOk` (clouded-sweep.ts) checks census and pose only, not `state=`. `verdict.ts` `misLine` flags `state=differs`. The verdict is right that a difference exists; the pass stands because the difference is EA's random pose.
- Open: a real `state=differs` still passes the sweep; only verdict.ts shows it.

## Change
- `RecloudCore.RerolledAtStartup`: the two fields are not captured on `MagicGnome` and its subclasses. Other magic gnomes and all other gnome fields still count.
- The sweep row keeps 400 characters instead of 160.
- Ran: RecloudTest compiled and run once, the 2 new mutants, clouded-sweep self-check. Full selftest and gate: not run.

## Next
1. After the clouding fold: `node tools/selftest-all.ts` and the gate on this branch.
2. Build and register ts3fixes (`--lineage cl-recloud-keepnear`), rerun mv only; expect `state=equal` on this lot. No rerun queue is written: it needs the build name.
3. `propagate.ts add` not run. The fix needs a fold: no queued branch has it.

## Second session (2026-12-22): built, queue written, NOT gated
- Package `ts3fixes.package.cl-gnome-state-1222-steam167` built from 8b7bebe37f, in game-copy and registered (sha256 02f3051b8459...). The worktree now has a `game-copy` junction: remove it only with cleanup.ts or worktree-clean.ts.
- Queue `tools/harness/queues/clouded-sweep-mv-gnome-1222.json` (mv only): dry run exit 0, 31 ok. test-audit `--at start` output was not seen.
- `builds.ts add` stamped lineage cl-recloud-keepnear, so test-audit calls the rerun2 and rerun3 queues superseded on this branch. They must not be repinned here: rerun3 belongs to bugfix/cl-recloud-keepnear-1220.
- Not run: selftest-all, gate-check. Next: consider merging bugfix/cl-recloud-keepnear-1220 @892cf31310 (it fixes the rerun3 regexCases audit row), then `node tools/selftest-all.ts`, then the main checkout's gate-check with `--base bugfix/rc1219d-fpidle-1219` (the base of this line; plain master compares 2072 files), then the chain.

## Third session (2026-12-22): keepnear merged, finished hhaway queues frozen
- Merged bugfix/cl-recloud-keepnear-1220 @193a62e88d (harness, queue and docs only: no mod source changed, so package cl-gnome-state-1222 stays valid).
- Queues hhaway rerun2 and rerun3 have run and now carry `"repin": false`, like rerun1. This replaces the "must not be repinned here" line above. Their results (rerun2: 6 PASS and hs FAIL; rerun3: hs PASS) belong to the old ts3fixes build cl-recloud-keepnear-1220b, not to cl-gnome-state-1222.
- Gate warning "side" on 961b81347c: nothing was lost. The dropped parent 4993f45c84 is a single commit, and aab64072c6 (already in the first parent) is the same patch rebased. Every line it added is in aab64072c6; the ones missing at HEAD were changed by later commits on this line.
