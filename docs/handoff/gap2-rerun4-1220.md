# gap2 rerun4: agent 6 stopped at context cap (gate fix committed + rebuilt; selftest RUNNING, NOT pushed, no chain)

## Agent 6 done
- 88b6ed5cd: `CloudedCatchUpCoop.cs:190` (catchupplace harness op) now `Fixes.Bind` (swap-stack-audit gate); docs/405 §23 + PLAN.md line.
  Other raw CreateDelegate in mods/: all static/null-target, or `// bind-ok` in ts3agent. swap-stack-audit --self-check ok.
- adf2db545: EA ts3fixes `gap2-rerun4b-1220-ea169` (sha256 f5247b00454f2b91..., tuning equal to gap2-rerun4-1220-ea169), refs-resolve-check
  0/0/0/0 vs assemblies-ea169, builds.json row, queue clouding-gap2-rerun4-1220 fixesPackage x4 repinned; dry run exit 0 (same WARNs).
- PR #3 posted (issuecomment-7877003346): rc4 f9dbb491f NOT affected (file and op absent there; kCloudedCatchUp False in its tuning).
- selftest-all --base 75a37317a: 147 PASS, 0 FAIL, EXIT 0 (log C:/ts3wt/_selftest-logs/selftest-gap2-rerun4-1220c.log).
- Alive chains 07:55 (pids verified as chain.ts): rc4b-rest2 -> buffgrid-rounds -> recskip-fix -> gapb2-rerun3 -> gapb-rerun4 ->
  worldquit-reset -> gapa2-timestatue2 -> savematrix-slot3-1220 = TAIL (re-check before start).

## Still to do (agent 7)
1. gate-check --base 75a37317a (no commits during), push dev HEAD:bugfix/gap2-rerun4-1220, ls-remote.
2. Chain `TS3_PROPAGATE=0 node tools/harness/chain.ts start gap2-rerun4-1220 --after <tail> C:/ts3wt/gap2-rerun4-1220/tools/harness/queues/clouding-gap2-rerun4-1220.json`
   from this worktree; fork check; `node C:/ts3wt/_selftest-logs/chain-autoshare-gap2r4.ts --self-check`, then detached with the chain pid;
   rc4-ea-handoff.md (C:/ts3wt/_selftest-logs) top line; PR #3 note (rerun3 raw results + why autoshare never posted, triage, held-Sim
   bug + switch ON after PASS, far-away risk, position).

---

# gap2 rerun4: agent 5 stopped at context cap (squashed, mutants done; NOT selftested, NOT pushed, no chain)

## Agent 5 done
- Squashed: 3dd3dc9f9 (🐛 code + docs), 6708d0180 (🔧 builds/repros/queue), 968058878 (✅ unloaddesim --mutate +5 mutants).
  builds.json gap2-rerun4-1220-ea169 commit fields = 3dd3dc9f9; package shas re-hashed in game-copy, match (d19d4364 / a65802c8).
  Queue dry run exit 0 after squash (WARNs only for run-time-joined log lines).
- Mutants: run-mutants.ts REFUSES lanes (needs TS3_SELFTEST_FULL=1, merger only), so used `node tools/selftest/unloaddesim/run.ts
  --mutate`: 114/114 killed incl. the 5 new (home wake switch/home-out, HomeRefusal active/pick/keepers). Agent ReproHandlers choose:
  no offline harness (game types only); covered by the in-game destroy-gate job (reply key `would`).
- gap2-rerun3 autoshare never posted: `CHAIN ERROR UNKNOWN: unknown error, mkdir '\\LAPTOP-M15\ts3-exchange\2026-12-20-gap2-rerun3-ea-1219-logs'`
  (share unreachable then; copyLogs threw before the gh post). Raw rerun3 (from its .out): 0 PASS, 2 HOLLOW (destroy-gate: recloud refused,
  household lives here (kept Justine Keaton); festival: festival notice pending), 1 FAIL (claims-tied: step failed). verdict.ts on its
  queue now says VOID (results rows not in that worktree).
- Autoshare ready: C:/ts3wt/_selftest-logs/chain-autoshare-gap2r4.ts (folder 2026-12-20-gap2-rerun4-ea-1220-logs, marker gap2r4),
  share copy failure now non-fatal (post still goes). Not started.
- Alive chain tail at 07:1x: worldquit-reset-1220 (pid 2632). rc4b-rest2 slot goes after rc4b-smoke (not the tail).

## Still to do (agent 6)
1. selftest-all --base 75a37317a (only when no other selftest-all/gate-check/run-mutants node runs; rc4b-rest2 gate first if waiting),
   gate-check, push (dev, bugfix/gap2-rerun4-1220), ls-remote.
2. Re-read alive chains; `TS3_PROPAGATE=0 node tools/harness/chain.ts start gap2-rerun4-1220 --after <tail>
   C:/ts3wt/gap2-rerun4-1220/tools/harness/queues/clouding-gap2-rerun4-1220.json` from this worktree; fork check; autoshare
   `node chain-autoshare-gap2r4.ts --self-check` then detached with the chain pid; rc4-ea-handoff.md top line; PR #3 note.

---

# gap2 rerun4: agent 4 stopped at context cap (third WIP commit; BUILT, queue dry run exit 0, NOT squashed, NOT pushed, no chain)

## Agent 4 done
- docs/405 §23, docs/51 §871 (I-871-1 home-wake claim inferred until 9584 > 0; I-871-2 far-away must-load), PLAN.md line, fix-ledger 4 lines
  (unloaddesimhomewake ON in the v0.3.6 release ini right after a PASS, rerun ~11:00-12:00 PHT).
- tools/setup/build-fixes.ts TUNING_XML: `<kUnloadDesimHomeWake value="False" />` (build refused without it).
- EA builds (TS3_REF_DIR=game-copy/assemblies-ea169, TS3_BUILD_DIR C:/ts3wt/_builds/gap2-rerun4-1220/{fixes,agent}), copied to game-copy:
  ts3fixes.package.gap2-rerun4-1220-ea169 sha d19d4364aaa0..., ts3agent.package.gap2-rerun4-1220-ea169 sha a65802c895e8...; builds.json
  (commit field d255febe8: repoint to the squashed commit). refs-resolve-check 0/0/0/0 (fixes vs ea169; agent plugin with `--game <agent build dir>` for the loader).
- Queue tools/harness/queues/clouding-gap2-rerun4-1220.json (4 jobs, gateBranch the lane, new fixes/agent pins, claims-tied logRequire
  read-back `wake-home=True/` + `far-wake-home` line, regexCases for both). repros.json far-claims-tied-sv wait step: sameMaxS 60 (dry run V rule).
  Dry run exit 0 (WARNs as rerun3: interpolated festival / far repro check lines).

## Still to do (agent 5)
1. run-mutants on UnloadDesimCore.cs (--check "node tools/selftest/unloaddesim/run.ts" or the file's own mutant comment) and agent ReproHandlers choose.
2. Squash the 3 WIP commits (49d3bc05b, d255febe8, this one) into clean commits; repoint builds.json commit fields.
3. selftest-all (base 75a37317a / 10d6fbf34; only when no other selftest-all/gate-check/run-mutants node runs), gate-check, push.
4. Chain after the real tail (read ALL probe-out/queue/chain-*.json in the main checkout), autoshare (unique folder, from
   chain-autoshare-gapbr4.ts), rc4-ea-handoff.md top line, PR #3 note (rerun3 raw results + why its autoshare never posted, triage,
   held-Sim bug + switch + ON-after-PASS timetable, far-away risk, rerun position).

---

# gap2 rerun4: agent 3 stopped at context cap (second WIP commit, NOT built, NOT pushed, no queue, no chain)

## Agent 3 done (uncompiled, untested)
- Agent ReproHandlers.cs NpcHomeRecloud choose: asks `recloud-would:0x<home>` per candidate (CbOp helper, reflection on
  Ts3Fixes.Fixes.CloudedBornCheck), skips refusals; old mod = old behaviour; none accepted = first refused candidate, reply key `would`.
- repros.json: clouded-destroy-gate-run-sv step 11 pick_sims 16. clouded-festival-sv: second 0:00 jump + bounded festival-state wait
  (copies of steps 13/14) inserted before case 2 (now steps 23/24) and before case 3 (after the 0:00 of old step 26).
  far-claims-tied-sv: patches step 3 `unloaddesimhomewake: true`; step 11 farstate read-back `wake-home=True/` (ShortcutOn prints True);
  new step 31 bounded wait (120 s, soft "ok") for `wake-home=True/[1-9]` before pause/check. far-away-sv: step 22 waitS 20 -> 0;
  new step 25 (soft "ok") re-asks the six homes (copy of step 15, maxS 120) right before the brings.
- Registry row 9584 already present (WIP 1). Switch decision (orchestrator): `unloaddesimhomewake` default OFF in code until this
  rerun PASSes, then ON in the next release ini (ship-on rule); write that in docs/405 §23 + fix-ledger. No question to Rodney.

## Still to do (agent 4)
1. docs/405 §23 (rerun4: destroy-gate would-check, festival case 2/3 waits, claims-tied home-wake fix 9584, far-away gate/refresh),
   docs/51 entry (claims-tied cause [verified] by log, far-away page-in source [inferred]), PLAN.md line, fix-ledger 4 lines.
2. EA builds ts3fixes + agent (TS3_REF_DIR + TS3_BUILD_DIR ABSOLUTE, game-copy/assemblies-ea169; junction if missing), builds.ts add,
   refs-resolve-check; queue clouding-gap2-rerun4-1220.json (4 jobs, gateBranch bugfix/gap2-rerun4-1220, copy from rerun3 +
   faraway-rerun2, new pins), regexCases, dry run exit 0; run-mutants (UnloadDesimCore, agent choose) with the right --check.
3. Squash both WIP commits into proper commits; selftest-all (base 75a37317a / 10d6fbf34), gate-check, push, chain, autoshare
   (unique folder), rc4-ea-handoff.md top line, PR #3 note (gap2-rerun3 raw results + why its autoshare never posted, triage,
   held-Sim no-wake bug + switch, rerun position).

---

# gap2 rerun4 (2026-12-20): handoff, agent 2 stopped at context cap (WIP commit on the lane)

## Agent 2 done (WIP commit, NOT built, NOT pushed, no queue, no chain)
- **recloud-would:<lot>** (CloudedRecloud.cs RcHarnessOp): read-only, answers `recloud: would lot=0x.. accept|refuse <why>` from the
  shared predicate `RcHomeRefusal(lot, hh)` = RcPickOk (RecloudDecide + object pins, festival) then UdOn+UdKeepers (household,
  selected, unknown scope, pregnant tie); RcRankNpc now calls the same predicate (no behaviour change: same order, keepers only
  read when the pick accepts). Pure answer `UnloadDesimCore.HomeRefusal` + 7 selftest cases (tools/selftest/unloaddesim) pass.
- **claims-tied = our bug (coordinator rule)**: a clouding take (sUhNoPh, no placeholder) wakes only on approach (clouding radius)
  or an EA alarm (FarSimT4.cs Ft4Frame / line 199), never when its home pages in. Fix: switch `unloaddesimhomewake` (default OFF,
  Instantiator.kUnloadDesimHomeWake, Fixes.cs, FarTake.cs switch line + status `wake-home=on/N`, agent PatchHandlers name list):
  Ft4Frame wakes a held clouding take whose home is in (CbIndex<0) as a KNear wake (paced one a real second, FrbWaits unseen spot);
  counter 9584 (fixes-9584 reserved), log `clouded-desim: far-wake-home sim=..`; core `UnloadDesimCore.HomeInWake` + 5 selftest
  cases. Household / unknown scope: MustWake already wakes them at once (IsPlayerDesc), never held. Mutant comments added.
  TODO: docs/registry.md row for 9584 (registry.ts wrote the reservation only), docs/405 §23, docs/51 entry, PLAN.md line.
- Triage of claims-tied/far-away: C:\ts3wt\_selftest-logs\gap2r4-triage-claims-faraway.md (other agent). far-away fix = repros.json
  only: step 22 waitS 20 -> 0 (gate read at once) + keep forced homes out until the brings (see triage file); optional recloud-would
  pre-check in its forced re-cloud picks.

## Still to do (next agent)
1. Agent ReproHandlers.cs NpcHomeRecloud choose (~line 800): ask `recloud-would:<hex>` per candidate home, skip refusals (unknown
   op = old mod: old behaviour; none ok: first candidate + "would" reason in reply). repro clouded-destroy-gate-run-sv step 11
   pick_sims 8 -> 16. Same for far-away forced re-clouds if they pick homes the same way.
2. gap2-festival case 2: after step 22 the second 0:00 jump + bounded festival-state wait as steps 13/14 (also before step 28).
3. claims-tied repro: before npc_ledger check far-claims-tied, bounded wait for `far-wake-home` (or counter 9584 > 0); queue turns
   `unloaddesimhomewake` on for that job and reads it back (`wake-home=on`).
4. Steps 3-5 of the original brief: EA builds ts3fixes + agent, builds.ts add (note lane), refs-resolve-check, queue
   clouding-gap2-rerun4-1220.json (4 jobs), fix-ledger, docs, regexCases, dry run; selftest-all, gate-check, push, chain, autoshare,
   rc4-ea-handoff.md top line, PR #3 note (incl. gap2-rerun3 raw results + why its autoshare never posted + the 9584 fix).

---


Lane `bugfix/gap2-rerun4-1220`, worktree `C:\ts3wt\gap2-rerun4-1220` (game-copy junction made), from dev
`bugfix/gapb-liveness-farwake4-1220` @10d6fbf34; merged dev gap2-rerun3-1219 (already in) and gap2-faraway2-1219 (docs/405
conflict resolved: faraway section renumbered 22). Nothing built, nothing pushed, no queue, no chain, no PR #3 post yet.
Input logs: `C:\ts3wt\gap2-rerun3-1219\probe-out\queue` (queue clouding-gap2-rerun3-1219, build 834bfa153) and
`C:\ts3wt\gap2-faraway2-1219\probe-out\queue` (clouding-gap2-faraway-rerun2-1219, build f0b8c6969); triage-pack-*.md there.

## Triage so far
- **gap2-destroy-gate: hollow repro.** Agent choose skipped pregnant Justine but took Marty Keaton (same household):
  job log 33 `npc_home_recloud ... {"homeId":"0x6C11001B8B52BB30","chosen":"Marty Keaton"}`, ts3native 3695
  `farrebuild: tied lot=0x6C11001B8B52BB30 sim=Justine Keaton why=pregnant`, 3697 `recloud refused ...: a household lives here
  (desim kept: keep Justine Keaton; )`. Guard correct. Fix to write (ask the mod, no guessing): ts3fixes read-only harness op
  `recloud-would:<hex>` in RcHarness (CloudedRecloud.cs ~2681, next to recloud-instate) answering ok / refuse+why from the SAME pair
  RcRankNpc uses (CloudedRecloud.cs:3017-3019: `RcWouldRefuse(lot)` then `UdOn() && UdKeepers(lot, out kr)`); agent
  ReproHandlers.cs NpcHomeRecloud choose (line ~800) calls it per candidate home and skips refusals (unknown op = old mod: keep
  current behaviour; none ok: first candidate + "would" reason in the reply so the recloud step names it). repro
  clouded-destroy-gate-run-sv step 11 pick_sims count 8 -> 16. Needs ts3fixes + agent EA builds.
- **gap2-festival: hollow repro.** Case 1 now works (job log 37 `recloud out lot=0x7D6F001A00D62480`, preload off step OK).
  Case 2 (step 23): winter kick ran at 4:00 (log 44: `season=5 ... venue=ConstructionFestival hour=4.93`), clock to 0:00, route
  blockers cleared, then `festival notice pending (markers=1 sub=kEP8_Festival)` (CloudedFestivalCore.Hold, guard correct).
  Fix to write: after step 22 add the same second 0:00 jump + festival-state wait as steps 13/14 (EA's re-armed FestivalTNS notice
  passes), likely also before step 28. Repro only.
- **gap2-claims-tied: FAIL "step failed", NOT classified yet (ours until proven).** Step npc_ledger check far-claims-tied:
  `1 difference(s): Gobias Koffi (held): record but no Sim, home 6C11001A7D98EA10`. Grep ts3native (claims-tied-2202) for Gobias
  Koffi / 6C11001A7D98EA10 (desim/farrebuild/desimreturn) to see whether our desim dropped a held record (our bug) or the ledger
  check is wrong.
- **gap2-far-away: not looked at.** Job log FAIL: `fewer than 3 NPCs are away with a home that is out`; grep the -2215
  ts3native.log for `recloud refused|recloud in-why|desim kept|native begin` to list the refusal reasons per home.

## Then
Queue `tools/harness/queues/clouding-gap2-rerun4-1220.json` (4 jobs, gateBranch this lane, copy pins from rerun3 + faraway-rerun2,
new ts3fixes/agent tags if built), builds.json, fix-ledger, docs/405 section 23, regexCases, dry run; selftest-all, gate-check,
push, chain after the real tail (`worldquit-reset-1220` at 06:25), autoshare (also say why gap2-rerun3's autoshare never posted:
check C:/ts3wt/_selftest-logs/chain-autoshare-gap2rerun3.ts and its log), rc4-ea-handoff.md top line, PR #3 note.
