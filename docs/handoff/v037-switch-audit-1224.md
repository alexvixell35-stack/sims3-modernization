# v0.3.7 per-switch audit (2026-12-24, at f35a525b0f; static only, no build, no run)

## a. Default ON, new or changed since v0.3.6
289 new bool tunables are ON, none flipped from OFF. All belong to a PR row in docs/release-notes/v0.3.7.md "How to turn
a fix off". Method: each PR's own new .cs files at HEAD against the public PR head (171 PRs identical, 8 differ, 5 add
no file, #1159 and #1255 not compared). Edits of shared files (Fixes.cs, Instantiator.cs) were not compared.

Evidence accepted: the author's in-game off/on runs with harness counters, on his own builds. The merged build has had
no run. The smoke queue has not run. Group 1 (73), group 3 (9), group 4 (3), group 5 (84), #1136, #1701, #1882: that
evidence stands per the notes and the PR bodies (#1136, #1701, #1882 read here; the others as recorded by Duet, not
re-read).

### Unproven in the current form
| PR | switches | evidence | why |
|---|---|---|---|
| #1885 | kFireinsurecar, kFireownedlot, kFirebravepanic, kFiresafe | none (PR jobs r22-new2b/e: no verdict; firesafe off NOBUG) | never passed; FamilyFire.cs rewritten by e0bd8dede7 |
| #1029 | kStartDup, kActiveActorNull | older form only | EaCaches.cs rewritten by e0bd8dede7 |
| #1487 | kTakeAllRefused | older form only | e0bd8dede7 (foreach to index) |
| #1571 | kGhostJobLoad | older form only | same |
| #1606 | kFridgeMultNoHome | older form only | same |
| #1763 | kRidehomeveh, kTeenjobcarpool, kSchoolbusskip | older form only | same (CarpoolRides.cs) |
| #2078 | kTownMatch, kTownJobs | older form: townmatch/townjobs-force off BROKEN, on FIXED (PR body) | TownMatch.cs edited by e0bd8dede7 |
| #850 | kBurntTileFloor | none for the new code | reviewed only |
| #1051 | kObjFailMemo, kPaparazziCooldown | none | reviewed only (attempt key changed) |
| #1255 | kInUseSweep, kInUseSweepHousehold | none | reviewed only |
| #1259 | kRegRoleNull | none | reviewed only |
| #1500 | kForeignDead | none | reviewed only |

Not counted: #1047 (test tool only), #1159 (log only), #2070 (VenueMemo clean-up, no switch; same answers by review).
The e0bd8dede7 edits are loop-form changes, so behaviour should match (inferred); the older-build rule does not apply
because the feature code changed.

#1358 kContainerGiveBack: treasure chest proven on a simulated chest (PR job r39-big01, at PR head 98bf2eede4). The
branch carries the older head af398d6770: fix code differs only by the missing Sandbox case (diff), so the chest result
carries over. Nectar rack, insect cabinet, toy box: no run. The sandbox PASS (r29) is for code we do not ship. The
branch's containergiveback-force step is the old one, which finds no chest to make: it needs the 98bf2eede4 test files.

## b. Jobs that would prove them
Queues exist in the branch; test steps are identical to the PR heads except #1358. All need repin to a new set and a
dry-run (not done). Estimate 8-15 min a job.

Steam, 18 jobs, about 2.5-4.5 h:
- force-fireinsurecar/-fireownedlot/-firebravepanic/-firesafe-1222 (4). Risk: these steps have never reached a verdict,
  expect harness work.
- force-pr1029-1221 (3 jobs), force-takeallrefused-1222, force-ghostjobload-1222, force-fridgemultnohome-1222,
  force-ridehomeveh-1222, force-teenjobcarpool-1222, force-schoolbusskip-1222, townmatch-1223 (2 jobs).
- force-pr850-1221, force-foreigndead-1222, repro-regrolenull-1221.
- force-containergiveback-1222 (1, with the newer test files).
- Then v037-steam-smoke-1224 (3 worlds, all on, about 30-45 min; add kContainerGiveBack to it).

No queue: #1051 (objfailmemo, paparazzicooldown), #1255 (inusesweep), nectar rack / insect cabinet / toy box. New repro
steps needed, or ship on review.

EA 1.69 (Lenovo), 2 jobs, about 20-40 min: start-and-play with everything on and the shower plan on the -ea169 set.
This shows the hooks load on EA; it does not prove each fix there.

## c. EA/Steam gaps
tools/ea-ini.ts, the address tables and native source (one version line) are unchanged since v0.3.6, so every gap below
was already in published v0.3.6. **None is new in v0.3.7.** Losses are read from names, ini comments and docs/index.md
(inferred unless marked); "feasible" means an EA address looks findable with the usual port method, not checked in the
decrypted exe.

| Key | EA player loses | kind | find on EA |
|---|---|---|---|
| DirWatchGuard | guard against EA's file-watch thread reading past its buffer (docs/890) | real crash fix | yes, one thread function; worth doing first |
| ModTimeHz | rate limit of a file-time diagnostic (docs/298); held at 0 until an EA run, not a missing address | diagnostic | no address work, one EA run |
| PlaceTestRO, EditPathRO, ConnRoomsRO | less routing-lock waiting between threads (docs/670); more hitches | real performance | likely, several sites each |
| FglProf | object-placement profiling | diagnostic | likely |
| FglFacing, FglMemo | faster good-location search (docs/671) | real performance | likely (FglFacing has many sites) |
| FglInside | bound on indoor search hitches (docs/682); default off on Steam per its doc | performance, likely no loss | likely |
| StallWatch, HangStack | freeze reports with stacks (docs/885) | diagnostic | likely |
| Crash2Diag.MaxLines | log lines of a diagnostic; its ini comment says it never changes the game | diagnostic | likely |

SimNoTexture=1 is the reverse: on in the EA ini only (Steam default 0), a crash fix EA players get (docs/67 §34).

## d. stairflow (StairFlow.cs:247, CS0184)
`this is PortalAnimateThroughAction` is always false to the compiler because SflRouteHook derives from FollowRouteAction,
so the entry half never runs, the same in v0.3.6. Players miss the smoother approach to straight stairs: a Sim still
walks, stops, stands and then climbs. The other half of stairflow is not affected by this line. Fix:
`(object)this is PortalAnimateThroughAction`, then an in-game off/on run with the stairflow counters, because it turns
on a path that has never run. Not for v0.3.7 without that run.
