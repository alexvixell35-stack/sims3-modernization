# Handoff gapb-liveness-farwake4-1220 (2026-12-20, EA laptop)

Branch `bugfix/gapb-liveness-farwake4-1220` from dev `bugfix/gapa2-protest-lights4-1220` @ceb755bc1, merged `bugfix/gapb-liveness-farwake3-1219` @6a51a8553 (PLAN.md and docs/405 conflicts union-merged). Worktree `C:\ts3wt\gapb-liveness-farwake4-1220`, no game-copy junction yet. Stopped at the context cap: triage done, no fix yet.

Source run: queue clouding-gap-b-rerun3-1219 (logs in `C:\ts3wt\gapb-liveness-farwake3-1219\probe-out\queue\`), build 6a51a8553, ts3fixes f68aec24, noise high (other apps 55-77 % of game CPUs).

## gapb-liveness: hollow repro (force step), not a fix failure
- FpIdle works now: `farsim: hour far=0 held=20 goFar=34` (ts3native.log:4619), later `far=7 held=24 goFar=56` (:6103).
- The natural floor already woke before the force: step 17 reply `liveness now: checks 322 short 116 wakeT4 2 wakeT3 0 push 2 ... vDraws 12` (job log line 34), ts3native.log:6308 `wakeT4 2 ... pending 1`.
- Then `floor-force: REFUSED no T4 record to arm (t4 22, viewers 5)`: LgForcePick (mods/ts3fixes/src/Liveness.cs:174-185) found no record that passes LgT4 (off screen, past R_far, placeholder, not an unload take) + not pending + LgIdle (Liveness.cs:306, FM state FarHome/FarVenue or LgIdleEa). The idle ones were taken by the natural floor (target 60, step 12). Which filter refused the other 20 is not logged: unproven.
- Step 19 (`wakeT[34] [1-9]` and `vDraws [1-9]`) was already met naturally; visit-force (step 18) uses the same LgForcePick and would refuse the same way.
- Proposed repro fix (tools/harness/repros.json far-gapb-liveness-sv steps 17/18): accept `^floor-force: (ok |REFUSED no T4 record to arm )` and `^visit-force: (ok armed |REFUSED no T4 record to arm )`; step 19 stays the proof (wake counter > 0, else hollow). Better (code, test-only op, needs EA build): LgForce's refusal names the per-filter counts (lgT4 null / pending / busy / ForceMay) so the next HOLLOW is diagnosable.
- Second FAIL `lot-limit: load lot=0x6C11001BCDB063E0 ms=15256 limit-ms=15000 end=finished` (ts3native.log:5143) and `ms=15001` (:6041): sliced page-in path=limit 15.0-15.3 s under high machine noise; machine/noise unless it repeats on a quiet machine. Rule in tools/harness/queue.ts:1670 stays.

## gapb-farwake: hollow repro, cause not proven
- Reply: `clouded-desim: farnpc lot=0xF5900033F6B25900 none accepted after 9 visitors, last visitor=Wogan Hemlock (a role, situation or service refers to the lot)`. Run 2 on lot 0xF5900033F11ED680 refused `a household lives here`; run 1 passed there (`sim=Johnny Jones placed=on-lot visitor=Lenny Shutter`).
- UhPlaceNpcVisit (mods/ts3fixes/src/FarTake.cs:310-336) keeps only the last reason and drops UhPlaceNpc's own reply `r`. The refusal is kScriptRefers, which is lot-level (CloudedCensus.cs:76 CldScriptRefs: a Situation with Lot == lot, a role-giving object on the lot, or CldServiceRefers). No game time passes inside the call, so a visitor SetPosition cannot plausibly create it: suspect the resident placement in UhPlaceNpc (Instantiate or move) or a service request, i.e. all 9 tries refused for the same lot-level reason [inferred].
- Proposed fix (test-only op, EA build): in UhPlaceNpcVisit check UhHomeRefusal(lot) once after UhPlaceNpc and before any visitor; if refused, reply `farnpc ... resident placement refused (<why>) <r>` and (bounded) re-pick another NPC home via RcPickNpc with sRcNpcPrepared cleared; keep r in every reply; count tries correctly (`tries` reads 9 for 8). Household/unknown-scope guards (UhHomeRefusal, UhEligible, TownieUnseen) unchanged.

## Done (2026-12-20 night, second agent)
- Merge + marker fix squashed into one merge commit cdbf2b821 (parents ceb755bc1, 6a51a8553); `git grep '^<<<<<<<\|^>>>>>>>'` empty.
- Fix b4d388035: LgForcePick per-filter counts (`lgT4 n pending n busy n forceMay n`) + `natural wakeT4 N` / `natural vDraws N` on the REFUSED reply; repro far-gapb-liveness-sv steps 18/19 accept the refusal only when the natural counter >= 1 (regexCases added). UhPlaceNpcVisit re-asks UhHomeRefusal after UhPlaceNpc, re-picks up to 3 homes, keeps placement `r` in replies, counts visitor reasons, tries count fixed; success reply text unchanged (regex `on=True$`). Selftests liveness, unloaddesim, farrepro, faron, desimrefs, farsimbuffs pass; liveness + householdexempt sites.json pins updated.
- EA build `ts3fixes.package.gapb-liveness-farwake4-1220-ea169` sha256 1c626224ab6513a0e5416377bf4403f0ccffaf1a121e6e54dbddcbab7f114d49 at `C:\ts3wt\_builds\gapb-liveness-farwake4-1220\`, refs-resolve-check vs assemblies-ea169 0/0/0/0, in builds.json. game-copy junction created in the worktree (remove only via cleanup.ts).

## Not done (next agent)
- Copy the package to `game-copy/ts3fixes.package.gapb-liveness-farwake4-1220-ea169` (check how farwake3 got there; builds.ts add did not copy).
- Queue `tools/harness/queues/clouding-gap-b-rerun4-1220.json`: copy rerun3, gateBranch `bugfix/gapb-liveness-farwake4-1220`, fixesPackage + pinReason to the new build, note; until.progress not found in queue.ts by that name (grep the brief's meaning); dry run exit 0.
- fix-ledger, docs/405 entry, PLAN.md line; householdexempt FAILs on inherited `CloudedGapsA2.cs: if (sGa2LightsTried.ContainsKey(l.LotId) || FarLotExempt(l)) continue;` (parent line, not ours).
- selftest-all (base ceb755bc1), gate-check, push, chain after the tail, autoshare, rc4-ea-handoff line, PR #3 note.
