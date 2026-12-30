# Clouding gap2: festival, claims-tied, far-away (2026-12-19)

Branch `bugfix/clouding-gap2-hollow-1219` from `2b1feb34cb`. Logs: queue `clouding-gap-combined-1219`, 09:47 to 10:10 UTC. No game run and no build on this branch.

**One shared cause [verified: log + `RcRouteClear`, CloudedRecloud.cs:830]:** the re-cloud answered `a tied Sim routes to the lot: sim=X route=near (retry)`. This is the `clouddesimtied` guard: a pregnant NPC, or one tied to the household, keeps its interaction and body. `recloud_free` did not know this text, so it neither cleared nor retried it. `claims-tied-0957` logs Justine Keaton as `why=pregnant`. Why Skip Javeed is tied is not logged.

| job | verdict | what happened |
|---|---|---|
| gap2-festival | hollow, harness | One ask, then hollow at once. The Sim was Justine Keaton and the answer was not the party one, so a weekday without a party would not have helped. |
| gap2-claims-tied | hollow, harness | The tied check passed (`romance:1`, body True). In the control the tied Sim was taken as expected, but the lot stayed in because Skip Javeed routed near it. The step accepted that refusal, so the check printed WRONG. |
| gap2-far-away | hollow, harness | Five of six asks were refused for Justine Keaton or Skip Javeed. The one lot that went out (`0x6C11001AE960E9F0`) was paged in again by `guard-E3` before the count, so away was 0. |

**Fix:** `recloud_free` cancels the tied NPC's queue with the existing agent command `cancel_interactions`, then asks again until `maxS`. It reads `household_where` first: a household name, or an unknown household, ends hollow without a cancel. `far-away-sv` uses `recloud_free` for its six re-clouds. No fix code changed.

**Rerun:** `tools/harness/queues/clouding-gap2-hollow-rerun1-1219.json` (four jobs, with the vanilla arm). Same kit and agent as the combined run; no rebuild.

**Open**
- far-away: the `guard-E3` page-in can happen again (an EA timing event, no agent command prevents it). Then that home is back, and the gate needs enough residents from the other homes.
- far-away: which EA object and caller hit the guard is not known; the guard line does not name them. The raw `guard act=... by=...` line was not read, because the job log is only in `C:/ts3wt/clouding-combined-1219`, which was off limits.
- A cancelled NPC can start a new route before the next ask; the step cancels again, and ends hollow at `maxS`.
- A party Sim can still block the festival lot; that path is unchanged.
- selftest-all was not run.

## far-away: page-in trigger and lot ids

**Trigger.** Entry E3 is `GameObject.ParentToSlot` or `UnParent` on an object of a lot whose sliced drop is still running (phase D) [verified, `ModGuard.cs` `MgSlotHook`, `ModGuardCore.Act`]. Act answers flush: the drop ends and `CbFirst` pages the lot in. Camera, Sim distance and the must-load scan do not use this path.
- Correct by design (docs/402, table row E3): the caller needs the live object. Paging in is the safe answer, not a fault, if the caller was EA or another mod.
- In this job the caller is [inferred] EA: the same line in two other recent Sunset Valley lots reads `by=ea phase=D`. If the raw line says `by=mod`, look at our own caller.
- One known fault has the same look: an E3 from inside a tombstoned destroy (triage-bigpark-alarm-1213.md), fixed with `sMgDying`. If `guard act=tombstone entry=E5` stands just before the E3 line, check that fix first.

**Lot ids** (docs/data/clouded-holders-matrix-1206.csv; home name from recloud-auto-tests-1212.md):

| id | result |
|---|---|
| 0x6C11001C82372890, 0x6C11001AE960E9F0, 0x6C11001B58EF05C0, 0x6C11001CBF267060 | Sunset Valley, NPC home |
| 0x6C11001BCDB06290 | Villa Alto, the home of the active household. Never usable; `RcOut` did not take it out. |
| 0xB128002ADF784A80 | France, a tomb community lot. Not in Sunset Valley. |

So only four of six asks could work. The two wrong ids are now `0x6C11001B93EA37D0` (110 objects) and `0x6C11001C941BF980` (128), the two smallest NPC homes in the matrix; both have a `recloud out` line in an earlier log. A smaller lot also has a shorter drop, so less time for the guard to hit.

Not checked: the number of residents per home, and that they can be away. `takes=0 claims=0` in the job proves neither.
