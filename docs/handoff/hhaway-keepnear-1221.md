# hhaway keepnear: re-cloud no longer refused by a Sim only near the lot (2026-12-21)

Branch `bugfix/cl-recloud-keepnear-1220`. Lineage: built on `bugfix/cl-venues-hhaway-1220` (clouding line), not on master: master has none of the clouding code (`UdTied`, `DhKeeps`, hhAway sweep), so the fix cannot sit on master alone. It folds with the clouding branches.

## What the branch did
- 48a98b699c: `CloudedRecloud.cs` RcRouteClear: a desimsitkeep (K2) Sim only near the lot (`!x.Reach`) no longer returns "a Sim a running situation names routes to the lot ... (retry)"; it continues (RouteStep clears near Sims, nothing is cancelled or faded). Cause: NPC grouping-situation members walking past refused every lot of the hhAway venue sweep (as-hh-proof HOLLOW, 0 of 3 re-clouded).
- 0aa9d3d09c: the same for `UdTied` (clouddesimtied) Sims (13 lots refused in rerun1); `clouded-sweep.ts` counts alarm-reaches-outside and WeatherStone refusals as by design (`refusedSkip`); camera step passes the lot name.
- Queues rerun1 (done, 6 of 8 hollow) and rerun2 (6 hollow jobs).

## Changed on 2026-12-21
- Built `ts3fixes.package.cl-recloud-keepnear-1220b-steam167` at 0aa9d3d09c (rerun2 pinned it, was unbuilt); registered in `docs/data/builds.json` (lineage `cl-recloud-keepnear`, sha256 1d64e42ed75f...; asi/ini/agent = rc1219d2-fpidle-1219-steam167).
- rerun2 queue: job 1 = the as-hh proof (smoke, stopQueueOnFail) pinned to 1220b, then the 6 sweeps. Dry-run green.

## Switches and exemptions
No new switch. Both branches sit inside existing gated paths: `UdTied` needs kCloudedDesimTied, `DhKeeps` needs the desimsitkeep switch, the whole re-cloud needs kCloudedRecloud. Defaults unchanged. Teleports, fakes, save changes: none added. The change only skips a refusal; household routers are decided earlier by `RouteStep` (kRtRefuse) and keep refusing; `x.Reach` (a Sim whose route reaches the lot) still refuses. Not a household-dependent path: applies to all Sims.

## Static review
[verified] by diff: only the two `if` lines changed; `Reach` true keeps the old return text byte for byte. A near Sim reaching `continue` skips the `RtOurs` refusal and the cancel/fade (`wait++`), the same as the existing RtCrossOn near-only skip. The desimrefs shape check pins the new text; a `// mutant:` marker covers the keeper line.

## Pre-mortem
- A near keeper later turns toward the lot after the re-cloud decision: the lot is cloud-gated by the same RouteStep path on the next trigger and body/route states are untouched (no cancel), so the Sim reaches a clouded lot like any near walker; census=equal and pose=equal in the sweep catch a divergence.
- A tied Sim's interaction targets an object on the lot: that is `Reach`, still refused.
- Sweep hollow stays on `mh` (kHangout lot refused 6 of 6: 1 tied near, 5 alarm outside); may remain HOLLOW, not a regression.

## Test queue
`tools/harness/queues/clouded-sweep-venues-hhaway-rerun2-1220.json` (correctness only, ~55 min: proof 5 min first, then as/mh/st/mv/lp/hs). NOT started; the main session chains it after collide-rest rerun5.

## Open
- fix reaches: needs fold (lineage cl-venues-hhaway -> clouding fold). Queues of other branches pinned to older ts3fixes lack it.
- Selftest and gate results: see the commit message / report.
