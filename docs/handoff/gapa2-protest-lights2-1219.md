# Handoff: gapa2 protestpage MISMATCH + holidaylights HOLLOW (clouding-gap-a2-rerun1-1219)

Branch bugfix/gapa2-protest-lights2-1219 from dev bugfix/gapa2-timeportal-1219 @24563313b. Worktree C:\ts3wt\gapa2-protest-lights2-1219.
Logs: C:\ts3wt\gapa2-lights-protest-1219\probe-out\queue\clouding-gap-a2-rerun1-1219-2026-12-19-gapa2-{holidaylights-1640,protestpage-1649}-ts3native.log
No code changed yet. Triage done, fixes below are not written.

## protestpage: verdict our compare (census), not save junk
- Lot 0x6C11003475C24E60 "Buena Vista Resort", community SmallPark (log 1271, 2046), not household; organizer NPC Lenny Shutter (3659).
- Page-in by our hook at protest start (3736-3740: unpin why=protest start, pagein-native objects=70 vanilla=69, protest lot paged=1).
- Then fp at=pagein objects=71 (4176) and differs ... extra Podium,ProtestBanner (4177, objdiff 4180: ids 0xFFD200F6798698A0/B0, src=native+script, new ids, not world-file ids).
- Podium "Salutary_Speakers?_Podium" + signBannerProtestStandard are EA's ImprovedProtestSituation props, placed by the
  situation after the page-in (the lot was born, so they could not exist before). Vanilla would place them on a loaded lot too.
- Fix (mod code, needs EA 1.69 build): the born compare (CloudedBorn.cs, the "differs" / objdiff judge) must not count
  objects created after the page-in by a running situation on the lot. Smallest: skip extra objects whose id is newer than
  the page-in mark AND whose class is in the protest prop set (Podium, ProtestBanner) while an ImprovedProtestSituation names
  the lot; log them as "situation-props n=2" instead. Not hidden in the queue regex.

## holidaylights: verdict hollow repro (legit freeze cancel), harness fix
- lights-set lot=0xF59000345CBEAE40 "Founders Keep" (3779), RcOut sliced, freeze begun, then
  "recloud: frozen cancel lot=0xF59000345CBEAE40 step=pre-write ms=7401.0 ... why=household" (3796).
- why=household = FpoFCancel with "run"/"queue" (a household-scope actor ran/queued on a lot object, CloudedVenues.cs:296/306)
  or FarLotExempt true (CloudedFrozenPageOut.cs:565). The log does not name the actor (no "frozen linked" line). Active
  household Angelista lives on Air Spray, not this lot. Correct household behaviour, not a bug.
- Ga2LightsOut uses RcOutList directly (CloudedGapsA2.cs:91-97): no sRcJob, so the cancel answer is lost and the repro waits 60 s blind.
- Harness fix (no mod build):
  1. walk-target.ts keepVars: accept a regex path "/re/" on a string answer (group 1), with self-check cases.
  2. repros.json clouded-timed-lights: step 13 keep {lot: "/lot=(0x[0-9A-F]{16})/"}; replace steps 15-17 with
     recloud_free {path: Ts3Fixes.Fixes.CloudedBornCheck, op: "recloud:{{lot}}", accept: "^recloud: recloud out lot={{lot}} ", maxS: 180}.
  3. recloud-free.ts: "recloud: REFUSED frozen lot cancelled (X)" -> wait 2 s, ask again until maxS, then
     "hollow: frozen lot cancelled (X) N asks"; mutant + self-check case.
- Open: which household reader cancels (add a DiagLine with actor name in FpoFCancel if it repeats).

## Then
Rerun queue tools/harness/queues/clouding-gap-a2-rerun3-1219.json (2 jobs). Package gapa2-timeportal-1219-ea169 only if
the protest fix is not in; with it: new EA 1.69 build (TS3_REF_DIR=game-copy/assemblies-ea169, builds.ts add). fix-ledger,
docs/405 pre-mortem, regexCases, dry run, selftest-all --base 75a37317a, gate, chain --after gapa2-timeportal-1219.

## 12-20 night pass 2 (stopped at the context cap; no code written, design ready)
Task 1 design (protest props out of the born compare):
- [verified, IL ea169 Sims3GameplaySystems] `ImprovedProtestSituation.StoreSetupObjects(Jig fromSetup, List<IGameObject> objects)`
  sets private `mSetupJig`, private `mObjects`, `mPodium = mObjects[0] as IPodium`; public getters `SetupJig`, `Podium`;
  `DestroySetupObjects()` removes them. Called by `StartImprovedProtest` (slots kPodiumSlot, kBannerSlot, kBarrelSlot1/2).
  Lot lookup: public static `ImprovedProtestSituation.FindProtest(Lot)` (already used in CloudedGapsA2.cs:125, Batch590Logic.cs:73).
- Hook point: CbJudge (CloudedBorn.cs ~2369, after `CbLeftDuringWait(id, st)`): new `CbSitProps(lot, k, st)` drops from
  st.Ids/Classes/Lv (index-aligned, as CbLeftDuringWait adds them), st.Count--, then `st.Census = CloudedCore.ClassCensus(st.Classes)`;
  worth: subtract the object's worth the way CbStateMk adds it (check CbStateMk before writing). Returns "Podium,ProtestBanner" or "".
- "After the page-in": add `public Dictionary<ulong,bool> SitPre` to CbCheck (CloudedBorn.cs:1638), filled where `k.WbdPre` is
  (~1700) with the protest's owned ids (mObjects via reflection FieldInfo + SetupJig) at check start. Exclude only ids owned at judge,
  NOT in SitPre and NOT in the mark ids (sCiMark[id]). Pure helper in CloudedCore: `SitPropsOut(List<ulong> now, owned, pre, mark)`
  -> indexes to drop; selftest cases in tools/selftest/cloudedcensus/CloudedCensusTest.cs (owned+new excluded; same class not
  owned still differs; owned but in pre kept; owned but in mark kept) + `// mutant:` lines.
- Log: append ` situation-props=<classes>` to the `cloudedborn: pagein ...` line (2423) and the differs line when non-empty.
Task 2 (holidaylights) and 3 (build, queue rerun3, fix-ledger, docs/405, PLAN) not started. Handoff steps above still apply.
## 12-20 night pass 3: task 1 done (code, selftest, EA 1.69 build)
- CloudedBorn.cs: `CbSitOwned(lot)` (FindProtest -> SetupJig + private `mObjects` by FieldInfo; throws -> null = origin unknown),
  `CbCheck.SitPre` filled at check start (CbPageIn; sliced: `sCbSitPreAt` at the CloudedSliced.cs origin record, cleared with
  sCbWbdPreAt), `CbSitProps(lot, k, st)` in CbJudge after CbLeftDuringWait: ids from pure `CloudedCore.SitPropsOut` leave through
  CbSpawnOut (count + worth only for an id in the lot's list, same as spawns; census recomputed; st.Spawn restored).
  Log: ` situation-props=<classes>` on the `cloudedborn: pagein` and `differs` lines when non-empty. No switch: rides cloudedborn.
- Selftest: tools/selftest/cloudedcensus (5 checks: owned+new out; same-class not owned stays; owned at start stays; owned in mark
  stays; pre null none) + 4 `// mutant:` lines on SitPropsOut.
- Build `ts3fixes.package.gapa2-protest-lights2-1219-ea169` (EA 1.69 refs), refs-resolve-check vs assemblies-ea169: 0/0/0/0.
- Next: task 2 (holidaylights repro), then task 3 (queue rerun3 on this build, fix-ledger, docs/405, PLAN).
## 12-20 night pass 4: task 2 code + repro done (WIP, not built; stopped at the context cap)
- CloudedGapsA2.cs: `gapa2-lights-out` now begins a normal re-cloud job `recloud:0x<lot>` through `RcHarness` (RcBegin), answer
  `gapa2: lights-out lot=.. begun try=N` (else `answer=<refusal>`). New `gapa2-lights-poll`: `RcAnswerOf(job)`; `running` until the
  drop ends, then `lot=.. answer=<recloud answer>`. On `recloud: REFUSED frozen lot cancelled (household)` it records the lot, picks the
  next candidate (`Ga2LightsPick`: loaded NPC home, not TlHousehold, not FarLotExempt, no actor/resident HhLinkedNpc, empty lot first,
  tried lots skipped), DiagLines a new `lights-set ok` line and begins again; max `kGa2LightsTries`=5, then
  `lights-poll HOLLOW N homes refused: 0x.. (household cancel); ...`. Household guard (FpoFCancel / FarLotExempt) unchanged.
  lights-set answer text unchanged (regexes end at `recorded=1$`).
- repros.json clouded-timed-lights: step 15 mustMatch `begun try=`, step 16 (was 60 s wait) = poll until answer/HOLLOW/FAIL
  (everyS 3, maxS 900, sameMaxS 300), mustMatch `answer=recloud: recloud out lot=`; 3 regexCases from real lines; old step 17
  (recloud out log_match) kept.
- Not done (task 3): `node tools/setup/build-fixes.ts` with `TS3_REF_DIR=<main>/game-copy/assemblies-ea169` (worktree has no game-copy;
  pass-3 package was never copied to game-copy either), copy build/ts3fixes.package to
  main game-copy/ts3fixes.package.gapa2-protest-lights3-1219-ea169, `builds.ts add` (note lane gapa2-protest-lights2-1219),
  refs-resolve-check, queue clouding-gap-a2-rerun3-1219.json (jobs gapa2-holidaylights + gapa2-protestpage from
  clouding-gap-a2-1219.json, pins as rerun2: asi/ini rc1219d-fold-1219-ea169, agentPackage clouding-gaps-lenovo-1219-ea169, regexCases
  copied), dry run, fix-ledger rows, docs/405 pre-mortem + static review, PLAN line, selftest-all --base 75a37317a, gate,
  chain --after sweep3-ll-1219, autoshare. Also run the repros.json self-check (regexCases) before committing task 3.
