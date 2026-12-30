# Handoff: gapb2 rerun1 triage (2026-12-20), branch bugfix/gapb2-rerun3-1220


## 2026-12-20 night, agent 4: gate fix
- Gate build+queues FAIL fixed: tools/harness/queues/desim-return-1212-far-sim-1213-ea169.json repinned (only this queue; jobs and rules kept) to the pins of clouding-gap-b2-rerun3-1220.json (asi/ini rc1219d-fold-1219-ea169, ts3fixes gapb-rerun2-1219-ea169, agent gapb2-rerun3-1220-ea169); version read-back `^ts3native 0\.36\.370-rc1219n ` + regexCases; dry run exit 0. desim-return-1212.json (Steam pins integration-1212d, no edition mark) got `"edition": "steam"`, so the EA gate lists it as SKIP instead of failing on its missing Steam agent. Not repinned on bugfix/gapa2-protest-lights4-1220 (noted on PR #3).
## 2026-12-20 night, agent 3 STOPPED at the context cap: remaining steps
- Committed 399507027 (build, queue, docs). selftest-all `--base 75a37317a` was started (log: the agent scratchpad, lost); RERUN it from this worktree (no external timeout), then `node tools/harness/gate-check.ts --branch bugfix/gapb2-rerun3-1220 --json` (no commits during).
- Push: `git -c credential.helper= -c 'credential.helper=!f() { echo username=x-access-token; echo "password=$PERSONAL_GITHUB_TOKEN"; }; f' push dev HEAD:bugfix/gapb2-rerun3-1220`, verify ls-remote.
- Chain: tail at 05:xx was gapa2-protest-lights4-1220 pid 27832 (alive, nothing waits on it); re-check, then from this worktree `TS3_PROPAGATE=0 node tools/harness/chain.ts start gapb2-rerun3-1220 --after <tail> tools/harness/queues/clouding-gap-b2-rerun3-1220.json`.
- Autoshare ready: C:/ts3wt/_selftest-logs/chain-autoshare-gapb2rerun3.ts (CHAIN gapb2-rerun3-1220, folder 2026-12-20-gapb2-rerun3-ea-1220-logs); `--self-check` once the chain json exists, then start detached with the chain pid; add the top line to C:\ts3wt\_selftest-logs\rc4-ea-handoff.md.
- PR #3 note: homeskeep = T4 placeholder, not NPC loss (agent flag + ledger fix + after-save check); generic-decay chocolatespoil = Store object not installed, soft kept; decay FAIL = lot-limit queued-take-out Central Park ms=84234, open; chain position.

## 2026-12-20 night, agent 3
- Built: `ts3agent.package.gapb2-rerun3-1220-ea169` sha256 ab652dbb09c71eeb57849bcb6da4f226b2be24168b9f00ee7e469c81214e7b6b (TS3_REF_DIR absolute = main game-copy/assemblies-ea169, TS3_BUILD_DIR=build/ea169), in game-copy and builds.json; refs-resolve-check 0/0/0/0 (plugin needs `--game build/ea169` too for its Ts3Agent refs). game-copy junction made in this worktree.
- Item 2 (generic-decay step 18 chocolatespoil `tried=0`): `tried` counts catalog products whose name holds "chocolate" (CpPlace, mods/ts3fixes/src/CloudedCatchUpCoop.cs). ChocolateFountain lives only in Sims3StoreObjects.dll: a Store object not installed here, so no product, no repro fix possible (not a lot/fridge issue). The step is already `soft: ok`; left as is (docs/51 I-870-2). The job's real FAIL was the never-allowed `lot-limit: queued-take-out lot=0x7D6F001A00D62480 ms=84234 limit-ms=60000 end=refused` (Central Park, not the picked lot; ts3native l.3255; refused retries `route cancel in flight 1` from an EA route-cancel of a near NPC). Not fixed here (different from rc1219-lotlimit-wait's held-time case); rerun may FAIL on it again.
- Queue tools/harness/queues/clouding-gap-b2-rerun3-1220.json: rerun1 + agent pin + gateBranch; dry run exit 0. docs/405 §21, docs/51 §870, fix-ledger, PLAN.

## 2026-12-20 night, agent 2 (stopped at the context cap)
- DONE item 1 (homeskeep), committed, NOT built: agent npc_records sends `sim_placeholder` (an EA Sim.Placeholder for this exact SimDescriptionId on its home lot; mods/ts3agent/src/plugin/Handlers/NpcRecordsHandlers.cs). npc-ledger check `placeholder: true` accepts only that row flag (noted), never a blanket pass; self-check cases on the real line `Leighton Sekemoto (npc): record but no Sim, home 6C11001B58EF05C0` + 2 mutants; `node tools/harness/npc-ledger.ts --self-check` PASS. Repro clouded-desim-return-homeskeep-sv: step 32 `placeholder: true`; new step 48 = paused save_game (Ft4Flush rebuilds T4 holds, game stays paused) before the no-allowance check (now step 49).
- Agent package changed: an EA ts3agent build is needed (TS3_REF_DIR absolute, builds.ts add, refs-resolve-check) before the rerun; an old agent sends no sim_placeholder, so step 32 FAILs (not a hollow pass).
- Inferred, not verified: Queries.GetObjects<Sim.Placeholder>() finds T4 placeholders (Sim.Placeholder is a GameObject: Ft4 reads p.LotCurrent). The build proves it compiles; only the rerun proves the query sees them.
- TODO: item 2 generic-decay step 18 (`place item=chocolatespoil ... tried=0`) untriaged; item 3 (build, queue clouding-gap-b2-rerun3-1220.json, fix-ledger, docs, selftest-all, gate-check, push, chain, autoshare, PR #3 note) not started.

Stopped at the context cap. Worktree C:\ts3wt\gapb2-rerun3-1220 = dev/bugfix/gapa2-timestatue-1220 @432e3fe13 + merge of bugfix/gapb2-homeskeep-decay-1219. No game-copy junction yet, no build, no queue yet.

Logs: C:\ts3wt\gapb2-homeskeep-decay-1219\probe-out\queue\clouding-gap-b2-rerun1-1219-2026-12-19-gapb2-*.

## 1. gapb2-homeskeep FAIL: ledger artifact (far-Sim T4 hold), not a desim loss [inferred, strong]
- Check 20:52:09: `Leighton Sekemoto (npc): record but no Sim ...; Gus Hart ...; Molly French ...`.
- All three were back after the desim part: `desimreturn: made sim=Leighton Sekemoto` (ts3native l.3444); step 52 (20:51:07) `removed=8 back=7 other=1 gone=0 waiting=0`, live 64 of 68.
- They lost their Sim afterwards through the far-Sim T4 hold, not desim: ts3native l.5974 `desimrefs: scrub sim=Molly French at=fade` + `farcareer: detach sim=Molly French`, l.6000 `farcareer: detach sim=Gus Hart`, l.6158 `farcareer: detach sim=Leighton Sekemoto`; no new `clouded-desim: fade` / desimreturn removed count stays 8. Ft4Demote (mods/ts3fixes/src/FarSimT4.cs:310-348) makes an EA Sim.Placeholder, DhScrub, then s.Destroy(); golive rebuilds them (same log: `farsimt4: golive sim=Susan Wainwright ... held=50min`, `farcareer: reattach ... why=handback`).
- Ledger: tools/harness/npc-ledger.ts:113-115 accepts only EA's ChildPlaceholder for a missing body; a T4-held NPC counts as "record but no Sim".
- Still to do: (a) confirm with a `farsimt4` held read-back per name (Ft4 sFt4 holds the 3 ids) - add a `t4_placeholder` flag to npc_records in mods/ts3agent (or skip far T4 in this repro: patch the far-Sim T4 switch off for the check window, cleaner: the repro tests desimreturn, not far Sims); (b) then treat a T4 placeholder like child_placeholder at npc-ledger.ts:114 with a selftest case; (c) rerun queue clouding-gap-b2-rerun3-1220.json.
- Not a v0.3.6 blocker on this evidence; no PR #3 BLOCKER post made. Unproven: that each of the 3 comes back at golive / after save+load (no reload in this run after the hold).

## 2. gapb2-generic-decay FAIL (step 18, `place item=chocolatespoil ... created=none tried=0`): NOT triaged yet.
