# gap2 rerun5 triage (2026-12-20, lenovo, agent stopped at context cap)

Chain gap2-rerun5-1220 (branch bugfix/gap2-rerun5-1220 @482f3ea59). verdict.ts (TS3_REPO=C:/ts3wt/gap2-rerun5-1220, arg `clouding-gap2-rerun5-1220`):
0 PASS, 2 HOLLOW, 2 FAIL. No existing fix on PR #3 (last gap2 post 7883482139, raw result) or on dev branches (newest gap2 branch = this one).
destroy-gate has never passed (reruns 1-5). Nothing fixed yet, no rerun queue written, no gate/push/chain/post.

## gap2-destroy-gate: hollow repro (verdict says FAIL: step failed)
Evidence (job ts3native.log 4300-4302, job log step 18/19):
- `clouded-household: npccar sim=Jamie Jolina cars=1 home=0x6C11001CBF267060`
- `clouded-desim: car-off sim=Jamie Jolina car=CarSedan` / `clouded-desim: fade sim=Jamie Jolina kind=Human/YoungAdult stash=6`
- `step sim_where {"sim":"picked:1"}: ... "sim":"Artie Page"` (picked:1 swapped after the fade)
- `npc_home_recloud: Jamie Jolina refused (household, selectable or no own home lot)` (CreatedSim gone)
Cause: repro step 15 clouds the visitor's home BEFORE the walk; CloudedHousehold.HpNpcCars (NpcCarDrop: home clouded, generated NPC
car, unseen, not on active lot, not near selected) drops the car and fades the visitor on the way (designed far-Sim behaviour, not a bug).
So the visitor never stands on the far lot. Fix options (repro/agent only, no mod change):
1. `choose` skips picks with a GeneratedOwnableForNpc car (ReproHandlers.cs NpcHomeRecloud choose loop), or
2. drop repro step 15 (home stays loaded during the walk; step 19 clouds it on the far lot), then check the npccar fade does not hit
   in the 30 s before recloud-here (step 19 waitS 30 -> 0-5), or teleport the visitor to the far lot (setup_sims lot far) instead of goto.
Option 2 with teleport is closest to TESTING.md (teleport and force).

## gap2-festival: hollow repro + 1 forbidden lot-limit line
- First 0:00 jump: kick=1 clears in 25 s. Second 0:00 jump re-arms: `season=2 target=5 kick=1 venue=SummerFestival` and the kick never
  clears in 120 s. The second jump itself causes the pending notice the wait refuses (rerun3 added it).
- Forbidden: ts3native.log 3748 `lot-limit: queued-take-out lot=0x7D6F001A00D62480 ms=61332 limit-ms=60000 end=refused` (Central Park).
  Preceded by many `recloud refused lot=0x7D6F001A00D62480: a tied Sim routes to the lot: sim=Claire Ursine route=near (retry)`:
  Claire Ursine's route ties the festival lot re-cloud for > 60 s. NOT yet classified: check whether Claire is household/tied by
  design (then the forbid regex or the repro must allow it) or a homewake/claim loop of ours (then our bug).
- Not yet read: why kick stays 1 after the second jump (festival-due/kick lines; maybe the kick waits for the re-cloud that Claire blocks).

## gap2-claims-tied: FAIL, not triaged
`far repro check: WRONG: Erin Kennedy body True, lot loaded False, taken False, lots kept +1 (pregnant:2,...,romance:1,...)` at
`tied-control expect fixed` (08:23:50). Control half: Erin not taken because the home is kept for pregnant:2/romance:1 ties, i.e. the
control picked a tied home again (repro), unless the take should happen regardless. Read the job log steps before 08:23:50.

## gap2-far-away: hollow repro, not triaged
`liveaway: op REFUSED no candidate whose home is out (candidates 14)` after the venue bring succeeded (venue=1). The visit bring needs a
candidate whose home is out; the earlier recloud_free skipped homes (`situation_clear refused: lot: unknown scope (no household)`,
`paged back in: must-load: near the camera`). Repro must cloud a home that stays out (camera away) before `away visit`.

## unloaddesimhomewake (counter 9587)
No job of this queue proves it yet (claims-tied failed before its expect). Not ON-ready.

## Left
Fix the four repros on a new bugfix branch from 482f3ea59, rerun queue clouding-gap2-rerun6-1220.json, dry-run, selftest-all under
C:\ts3wt\_selftest-logs\heavy-turn.lock (detached waiter, no "gate-check" in its command line), gate --base 482f3ea59, push to dev,
chain --after the live tail (was recskip-fix3-1220 at 16:43), autoshare, PR #3 post.
