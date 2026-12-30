# gap2-faraway2-1219 handoff (WIP, context cap)

Lane: branch `bugfix/gap2-faraway2-1219`, worktree `C:\ts3wt\gap2-faraway2-1219`, from dev `bugfix/gap2-rerun3-1219` @5709de38e.
No game-copy junction made yet. Nothing built, nothing pushed, no queue, no chain.

## Triage of clouding-gap2-faraway-rerun1-1219 gap2-far-away (build c61fd8150, EA 1.69)
Verdict: hollow repro. The refusals are not the main cause: every home that goes out pages back in within seconds,
so `away takes=` falls 1 -> 0 (ts3native.log lines 6790, 6815).

Per forced re-cloud (job log lines 30-38, ts3native.log 6540-6830):
- 0x6C11001C82372890: tied Sim / running situation route (Skip Javeed, River McIrish); situation_clear refused "lot: unknown scope (no household)"; skipped (correct, household rule).
- 0x6C11001AE960E9F0: out, then `recloud: guard act=flush entry=E3 by=ea phase=D`, `pagein-after-flush ... why=guard-E3`, back in. `desimreturn: made sim=Lisa Bunch lot=0x6C11001AE960E9F0`.
- 0x6C11001B93EA37D0: out, then `frozen cancel ... why=pagein preload`, `sliced-pagein: preload lot=0x6C11001B93EA37D0 dist=0`, back in. Preload ring.
- 0x6C11001C941BF980: `recloud refused ...: a household lives here` (plain rule 14, residents at home; second pass got the same answer at line 4560).
- 0x6C11001B58EF05C0, 0x6C11001CBF267060: `native begin -7 (lot untouched)` after `desim kept: desim in flight 1` refusals; desimreturn then made their residents again (Sam Sekemoto).
- Second-pass re-clouds earlier also paged back in: `pagein must-load: residential (story progression needs it)`, `a Sim refers to the lot`.

## Done here (uncommitted -> WIP commit)
- repros.json far-away-sv: `CloudedPreloadCheck off` step before the first recloud_free (existing harness op, as in other repros). Covers the B93EA37D0 cause only.

## Open (next agent)
1. Why a home that is out pages back in with `must-load: residential` / `a Sim refers to the lot` / guard-E3, and whether `clouddesimreturn=true` in step 3 brings the residents back (desimreturn back=18..19 during the window). Check the far-eventcrowd-sv prefix and docs/handoff/far-liveness-f2-1213.md for how homes were meant to stay out; candidate: clouddesimreturn off for the forced window, or an `away-arm` ask right after each out. Never weaken household or unknown-scope rules.
2. "native begin -7": grep ts3native for the code meaning (likely slot/lot state); confirm before rotating past it.
3. Then: queue `tools/harness/queues/clouding-gap2-faraway-rerun2-1219.json` (gateBranch this lane, package gapa2-protest-lights3-1219-ea169, agent gap2-rerun3-1219-ea169), builds.json note, fix-ledger, docs/405, regexCases, dry run, selftest-all --base 75a37317a (only when no selftest/gate-check/run-mutants node runs), gate-check, push dev, chain after the real tail, autoshare from C:/ts3wt/_selftest-logs/chain-autoshare-gap2rerun3.ts, PR #3 note.

## 12-20 night: open questions answered (static, no build, context cap again)
(a) Out homes paging back in = protective design, not our bug [code; per-instance Sim not checked]. `CbScanBody`
(mods/ts3fixes/src/CloudedBorn.cs:2659-2705) re-decides every out lot once a second; `residential` / `a Sim refers to the lot`
are lifted only by `UdLive` (UnloadDesim.cs:561) -> `ClearArea(lot, "born", clouded=true)`. With clouddesimreturn on, an NPC
on the out lot answers false "on the clouded lot" (UnloadDesim.cs:120) and an NPC heading there answers kPageIn
(UnloadDesim.cs:113); the must-load loop then pages in (CloudedBorn.cs:2786-2793). `guard act=flush entry=E3 by=ea` = EA itself
touched the lot (flush, then pagein-after-flush). So the repro must pick homes whose residents are neither on nor heading to them.
(b) `native begin -7` = native/ts3native/clouded.cpp:2282: a page-in in flight (g_clReq), lot already in the clouded set, or the set
full. B58EF05C0 at ts3native.log 6722 was live (140 objects walked), so a page-in in flight (AE960E9F0's guard-E3 page-in at
6552/6568) [inferred]. Transient: a later retry clears it.
(c) Yes, desimreturn remakes residents of refused homes: `DrHomeBusy` (DesimReturn.cs:87-92) covers a lot only while `sRcJob`
names it; after the refused job ends (log 6722-6728: refused, then `desimreturn: made sim=Sam Sekemoto`). Do NOT turn it off:
claims are away candidates only when DrOn (EventCrowd.cs:225; far-liveness-f2-1213.md:18) and it ships ON; the repro read-back
expects on=1.
Repro fix to do (next agent): in recloud_free for far-away-sv, retry a home on "desim in flight" / "native begin -7" within the
same step (now retries=1, waited 3 s) instead of moving on, and prefer homes with no resident live outside (ClearArea answers
true). Then the queue/ledger/doc/selftest/gate/push/chain list of "Open" item 3 above.

## 12-20 night, agent 3: repro fix written (WIP commit, context cap)
- Merged local `bugfix/gap2-rerun3-1219` @834bfa153 (pregnant skip, festival preload off, agent gap2-rerun3-1219-ea169 queue). dev fetch
  needs the PERSONAL_GITHUB_TOKEN credential helper (plain fetch: "Repository not found").
- tools/harness/recloud-free.ts: `TRANSIENT` (`native begin -7 ` / `desim kept: desim in flight N`) asks the same home again after 3 s,
  3 tries, then rotates; new arg `settleS`: after `recloud out lot=X`, wait, and a new `recloud in-why lot=X` line rotates to the next
  home (each home once; all tried = last answer to accept, as before). Shared `rotate()` also serves the refused-clear skip.
  Self-check cases on real lines (job log 37, ts3native 3404/5262) + non-matching (far in flight, route cancel in flight, -3). PASS.
- repros.json far-away-sv: 6 recloud_free steps `settleS: 15`, `maxS: 240` (step max 600).
- Resident-location pick NOT done statically: no agent op maps the hex lot ObjectId to residents' current lot (list_sims has lot
  name only, no home); the settle check is the empirical stand-in. No agent C# change -> reuse agent gap2-rerun3-1219-ea169.
Next: game-copy junction; queue clouding-gap2-faraway-rerun2-1219.json (copy clouding-gap2-rerun3-1219.json pins: package
gapa2-protest-lights3-1219-ea169, agent gap2-rerun3-1219-ea169; gateBranch bugfix/gap2-faraway2-1219; job gap2-far-away), fix-ledger,
docs/405 line, dry run; then selftest-all --base 75a37317a, gate-check, push, chain, autoshare, PR #3 note (Open item 3).
