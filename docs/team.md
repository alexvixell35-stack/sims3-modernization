# Team routing: who owns what

Moved out of memory 2026-12-21 (lane L3). Private facts (handles, logins, channels, shares) are in `docs/team-private.md`, which the public sync strips.

### apex-radiance-coordination

_Apex Radiance (loinyx) owns engine/visuals/lookups/allocator/memory; we own routing/script/Mono; fixes in their areas go to them as PRs_

2026-10-22: Rodney posted https://github.com/loinyx/Sims3-ApexRadiance/issues/32 (from the maintainer account) splitting ownership. Apex owns lighting/visuals, resource and file lookups, object id index, texture/cache/save compression, CAS sort, allocator (FastMemory), Room to Save, lot streaming. We own routing and sim-thread stutter, script-side (C#) stutter, Mono offload.

**Why:** avoid duplicate work and hook conflicts with a fast-moving single-maintainer project (45 releases in 24 days).
**How to apply:** don't build our own docs/08 H3 lookup index, docs/20/21 caches, [IdCache] or [Alloc]; any fix we find in their areas goes to them as a PR, not a competing hook; our shared-site modules must stand down when Apex is loaded (docs/148 §7); re-run tools/harness/queues/apex-compat.json against their latest release before each of our releases; check their memory docs before resuming the CC memory study (`cc-memory-plan-parked`). The issue cites docs/148, which still has to reach the public repo (`public-repo-publishing`).

2026-10-22 (Rodney): standing OK to push commits to fork branch harness/ingame-tests and edit PR #33's description without showing him first. Still: no secrets, no personal paths, public-text rules; validated changes only. Does not cover new PRs, issues or comments.

2026-10-23 (Rodney): PR #33 review answered: accept the maintainer's no-live-feature-switch position (four-start ABBA stays); the runner goes INTO Apex Radiance's repo, not kept in ours (our test methods differ and our metrics will diverge); docs shipped with it so they can run and extend it alone. One reply comment approved for that PR #33 round.

2026-10-23 07:15 PHT (Rodney "Ok"): approved one new issue or PR on Apex Radiance for crash 0x567121 (EA SequenceController pop on empty list, docs/173), ONLY if the reruns (crash567-rerun.json) confirm it is the game's own bug, not triggered by our switches. Content: crash, disassembly, the empty-list-check patch, repro. Public text policy; no other new issues/PRs.

2026-10-24 (Rodney): update PR #33 with our newer test methods (self check that the feature under test is on, repro-arm fix for agent commands, later the noise fix), held to the maintainer's 2026-10-22 review standards (tester-machine safety: lock + restore-pending marker, per-entry restore with retries, save and Apex file backups; off AND on variants prove their state by the feature's own On:/Started: lines; fail patterns; TOML header matching; exit codes; docs/workflow.md; public text policy: no dates, run names or outside file references; selftest.ps1 cases per change, public_text_check.py clean; live check posted). Do NOT touch or push until our v0.1.5 release is published (less noise). No local clone of the fork was found on 2026-10-24: clone fresh into the scratchpad when starting.

2026-10-26 (Rodney): after the memory research finds the Error 12 cause, offer the memory test harness (stress cycles, marks, memory report) to Apex through PR #33 if it is still unmerged, so Apex sees we built it with them, not against them. Same review standards as PR #33; their allocator/cache areas stay theirs. Not before the research is done (`memory-tool-release-gate`).

2026-11-08 Rodney: offer the EA package-lock ABBA fix ([PkgLock], docs/539 §13.9, pair pkglock-1108) to Apex once the pkg-abba repro proves hang + fix. Draft the offer (issue #32 comment or PR to their repo, per their preference) and show Rodney the exact text before posting.

2026-11-13 (Rodney "if not fixed we issue a report"): filed loinyx/Sims3-ApexRadiance#76, crash 1 of docs/259 §7.1 (light-blocker release, eip 0x69CF50, Apex 3.1.1, ts3native rc1111g loaded, not retested on 3.1.6). Apex 3.1.4+ ships ts3wrap.exe as "restart host" (experimental), credited to Dalexlol.

### bridge-64bit-apex-owns

_RTX Remix / 64-bit DXVK bridge (Dalexlol PR #316, docs/540) belongs to Apex Radiance, incl. installation; not in our repo or installer_

2026-11-09 (Rodney): "Apex has to own all of it including the installation." The x64 DXVK bridge (dxvk-remix bridge, Dalexlol PR #316 on the maintainer account/sims3-modernization, docs/540, patches 0001-0009, bridge.conf) is Apex Radiance's: code, build, install, shipping. We don't land it in our master, ship it, or install it from our tools.

**Why:** Apex owns engine/memory/renderer side (`apex-radiance-coordination`); avoid two projects shipping competing d3d9 layers.
**How to apply:** #316 was held from the 2026-11-09 Dalexlol merge batch. Handover to Apex (issue/PR on loinyx/Sims3-ApexRadiance) needs Rodney's OK and Dalexlol's consent (his work). Our part at most: compat test of our stack with the bridge. Supersedes the renderer half of `wrapper-64bit-design-next`.

2026-11-10: Rodney: Apex completed the handover. PR #316 closed with a thank-you comment; local branch pr-316 deleted.

2026-11-12 (Rodney): "We don't need to measure. Dalexlol already measured and closed it." The bridge's address-space gain counts as measured (Dalexlol, #316). Don't propose our own bridge memory measurement or our own renderer proxy; the renderer 64-bit item is done (Apex ships it in 3.0.0 as the optional RTX Remix bridge zip).

2026-11-15 exception (Rodney): bridge-side REWIND mode (docs/270 §12): we build, test and PR it ourselves to loinyx/Sims3-ApexRadiance (flag, default off). Loinyx is a graphics artist, not a dev, so we do the testing; he tests after his token reset. PR opens only after our bridge runs pass.

### dalexlol-tracks

_Dalexlol (the contributor account) owns 3 long-term tracks from round 5 (2026-10-31): save Compaction, old-save performance, EA crash fixes + overrun scan_

Rodney 2026-10-31 gave Dalexlol (GitHub the contributor account) these tracks to own, credited to him in changelog/release notes:
1. **Save Compaction** (docs/204): measure with `save-reload-memory.json` on a copy of his old save (kit5), set the threshold, finish the acting reload, full save matrix, PR. We review, build, run our own save matrix.
2. **Old-save performance:** growth sources (#108/#115), fixes (T1 = #115 makeover busy-wait), in-load `--ab` of every speed feature on his save (T2 = v0.2.5 throttles). Never ask for his save.
3. **EA crash fixes + targeted overrun scan** (after his #132/#136 world A* off-map neighbour find).

4. **Lot message pool trim** (Rodney 2026-11-08, "we let him build it"): docs/215 §6.1 (branch `docs/unknown-mem-owners`), write-up scratchpad `lot-message-pool.md`; free-slot count + `bp-travel-allocsites` first. Don't build it ourselves; we focus on hitches + Mono.

Not his: the player-tool / family-picker fix (ours, Rodney 10-31). Round-5 file: scratchpad `dalexlol-tasks-round5.md`. Kit5 (throttle builds + Compaction measurement) comes from our build window ~11-01/02.

**Why:** his setup (31 GB CC, day-406 save) is something our machine can't reproduce; round 2-4 saved ~15-25 h per round.
**How to apply:** route new work in these areas to him (pacing: test runs + at most one heavy or two medium tasks); don't start these ourselves. Related: `release-focus-sidetracks-to-dalexlol`, `big-saves-first`.

5. **Address-space fragmentation** (Rodney 2026-11-12: "I gave dalexlol the fragmentation tasks"): wrapper + auto-restart (docs/241), allocation placement/arenas (his #361 BigBlock, #364 StreamBuf; both moved to Apex 2026-11-12 as allocator code, see `dalexlol-allocator-to-apex`), GC/allocator long shots (docs/542). Don't propose fragmentation fixes as our own work; ours = leak fixes + compositor growth.

Rounds (from archived remind-dalexlol-round7): round 7 sent 2026-11-01 ~18:30 PHT (probe-out/dalexlol-round7-tasks.md), round 8 sent ~22:20 PHT (probe-out/dalexlol-round8-tasks.md). Priority for him since 11-27 (`modernization-to-dalexlol-week-1127`): far-Sim first (FX-1, FO/FS, FM-2..19), then docs/366 AP packages, GC options 1-4 last.

### dalexlol-allocator-to-apex

_2026-11-12 Rodney - Dalexlol's allocator PRs (#361 BigBlock, #364 StreamBuf) move to Apex; his leak fixes stay ours and merge_

2026-11-12 Rodney: merge all ready (non-draft) Dalexlol PRs into master, tests skipped. Exclude "allocator" work (#361 [BigBlock], #364 [StreamBuf]): it moves to Apex Radiance. Memory-leak fixes (dead Sim refs, UI/HUD handler leaks, wish/mood caches) stay with us: they are bad coding, not memory management. #339 (GC/allocator long-shot docs, draft) merges anyway as research. #350 trampoline pool (our own hook code blocks) merges.

**Why:** Apex owns the allocator (`apex-radiance-coordination`); leak fixes are script/engine bugs in our lane.
**How to apply:** route new allocator/arena/block-cache work to Apex; keep leak fixes. Drafts stay open unless Rodney says otherwise. Related: `dalexlol-tracks`.

2026-11-12: handover sent on Discord to Apex (#361, #364, stream growth, ts3wrap.exe #360/#363; #319 native/dxvk dropped, RTX bridge covers it) and wrapper answers md to Dalexlol. PRs stay open until Apex replies.

### ep-sp-fixes-to-dalexlol

_EP/SP census, sweeps and pack fixes are Dalexlol's track (2026-11-15); we focus on the Mono lane_

2026-11-15 Rodney: "The goal is to give him the tasks of the fixes for the ep/sp and we focus on mono lane."
Dalexlol owns the EP/SP census, the interaction sweeps (`sweep-packs-home/dest-1115`), the prep pass, and every pack fix (docs/267 F1 UfTeleport tomb/hidden-room goal, F2 TownieUnseen hidden rooms, fixes for sweep findings). Handoff: `docs/data/ep-census-handoff.md`.

**Why:** splits the work: his machine has every pack, ours stays on Mono.
**How to apply:**
- Don't build EP/SP fixes ourselves. Review, build and run his PRs under `contributor-results-on`.
- Exception: the snapshot/rewind test tool from his 11-14 notes is ours. Rodney wants it built first so tests run faster.
Related: `dalexlol-tracks`, `mono-parked`.

### dalexlol-builds-far-sim

_Dalexlol (GitHub the contributor account) builds the far-Sim state machine and has write access to private Boundless Atlas (2026-11-27)_

Rodney 2026-11-27: "We let him build it. We give him access to boundless atlass." Dalexlol builds the far-Sim/object state machine: FX-1 call surface, the s3 FO/FS models (docs/340) and Atlas FM-2..FM-19 (Atlas docs/060).

- Access: invited `the contributor account` with write access to `the maintainer account/boundless-atlas` (invite id 346705540). Atlas `main` is now protected: PR required (0 approvals), no force push, no deletion. Admins are not enforced, so our own merge flow still pushes main.
- Rodney 2026-11-27: "He gets full read access with atlas. Hes a contributor." So nothing in Atlas history is hidden from him; no history audit needed.
- **Why:** offloads the biggest Atlas package set to his agent and his usage, instead of waiting for our reset.
- **How to apply:**
  - Atlas-side plan text goes in the Atlas repo (private), never in public s3 docs.
  - His PRs follow our rules: default-off `[Far]` switches, household exemption, harness evidence, ts3-rule-reviewer before merge.
  - Our agents still own FX-1 review and the shared interfaces.
- Related: `dalexlol-tracks`, `far-sim-state-machine-rc`, `contributor-merge-evidence-only`.

### apex-area-experiments-first

_Experiments in Apex-owned areas (ResourceCache trim, allocators) are fine to build and test ourselves; propose to Apex only once a proven path exists_

Rodney 2026-10-26: "This is just an experiment and only propose them when we have a proven path forwards" (about a ResourceCache trim after cleanups, Apex Radiance's area).

**Why:** testing first avoids sending Apex unproven ideas; their-area work still ends up with them.
**How to apply:** build Apex-area experiments as off-by-default switches (stand down when Apex is installed), measure with the memory lines, and draft an Apex proposal only after the data shows a clear gain; the exact text still needs Rodney's OK before sending. Related: `apex-radiance-coordination`.

Rodney 2026-10-26 (later): "for the question about stepping over Apex Radiance territory, we solve it by issuing PRs in their repo instead of ours." Proven fixes in Apex areas (EA heap cores/allocator, resource cache, out-of-process CC/resources, memory tools) ship as PRs to loinyx/Sims3-ApexRadiance (fork branch), not as features in our release. Experiments may still start as off switches in ours; each new PR/issue text needs his OK before posting.
Rodney 2026-11-20: "even if it's apex work, we do it and push to apex" (many-mods investigation, docs/302): Apex-area gaps (CC/engine: package lists, thumbnails, resource/CAS/catalog cost) are OUR lane: build in our Apex fork, default off, prove with our harness, PR to Apex (STBL index was the first). Never park an item as "for Apex"; first check the newest Apex release so we don't duplicate.
Rodney 2026-10-26: "we will test the changes with our project for that though." Apex PR changes are tested with our harness (our queues, memory tools, tools/harness/apex-run.ts with Apex built from the PR branch) before and alongside the PR; results go in the PR as evidence.

### ea-feature-parity

_EA 1.69 must have every ts3native feature Steam has (mapped rows, not zeroed); Steam-ON gaps block a release_

Rodney 2026-12-03 (after the Lenovo EA smoke of v0.3.3 found [SwarmGuard] ON on Steam but zeroed on EA, and [YieldRefuseDiag] skipped on EA): "SwarmGuard, map it" then "We need feature parity".

**Why:** EA players should get the same fixes as Steam players. A feature zeroed on EA because a row was never mapped is a gap, not a known limit.

**How to apply:**
- Every ts3native feature gets EA 1.69 rows, including default-off ones, so EA testers can switch it on the same way.
- A feature that is ON on Steam but off on EA blocks the release.
- Each address is proven (static + masked-byte signature + live read-back on EA). An unproven row stays off with the reason recorded, and that is never a guess.
- Lenovo owns the EA mapping and live checks; Alienware merges.
- `tools/ini-sections.json` must be current for the parity audit to be trusted.
- This changes the older "EA laptop correctness only" scope (`editions-steam-ea`) for ts3native features.
- Related: `release-before-pr-merges`, `closed-exe-not-a-limit`.

### editions-steam-ea

_Both Steam TS3W.exe 1.67 and EA app TS3.exe 1.69 are supported since v0.2.8; EA laptop is a correctness lane only_

Since v0.2.8 (2026-11-06) releases ship for Steam (TS3W.exe 1.67) and EA app (TS3.exe 1.69) from one source; replaces the old Steam-only rule (archived in memory-archive/steam-only.md).

**Why:** Rodney has one Steam account; the second laptop (Lenovo, Core Ultra 7 155U, 32 GB single-channel, iGPU) runs the EA app build.

**How to apply:** EA laptop = correctness/smoke lane only (hybrid CPU needs P-core pinning; never timing). Mapping tools: tools/probe/dump-image.py, tools/sigmap.ts. Some ini switches differ per edition, see `v028-release-go`.

### no-steam-reproof-of-ea

_RULE 2026-12-14 - proven on one edition (EA or Steam) is enough; the other only tests edition-specific work_

Rodney, 2026-12-14 ~21:00 PHT: "From now on, do not prove on steam what is proven on ea Unless it's steam specific work. It looks like we are wasting time proving the bugfix works when it is the same behavior in steam and ea".

**Why:** the fix logic is the same source in both editions; on 12-14 the Alienware lost most of an evening on a Steam repeat of the timer tests the Lenovo was already running on EA.

**How to apply:**
- Before queueing a Steam job for a fix: proven or planned on EA? Then no Steam job, no Steam twin queue, no Duet task for one.
- Steam specific (my reading, not Rodney's words): 1.67 addresses and native hooks that differ, Steam-only packages or switches, a fault seen only on Steam, and that the Steam build starts with the right version.
- This overrides the per-edition part of `save-change-test-matrix` and `ea-feature-parity` for proof runs; parity of the features themselves stays.
- Both directions. Rodney, same evening: "It works the other way. If proven on steam, no need to prove it on ea". So clouding proven on Steam is not repeated on EA; EA only gets EA-specific work (1.69 addresses and hooks, EA-only packages or faults) plus, my reading, its own gate and start test.

Related: `lenovo-release-alienware-clouding`, `both-laptops-busy`.

### lenovo-does-own-work

_Rodney 12-19 - Lenovo does its own builds, test runs, triage and fixes; no usage limit to plan around_

Rodney 2026-12-19: Lenovo runs tests, does its own builds, and triages and fixes its own test issues. The earlier rules that it only runs tests because its AI usage is short are withdrawn.

**Why:** the usage shortage that caused the tests-only split no longer applies.
**How to apply:** give Lenovo whole tasks (build, run, triage, fix) on PR #3 and don't pull its failures or builds back to Alienware by default. Packages it asks for are still sent at once: `send-lenovo-packages-preapproved`. Related: `both-laptops-busy`, `split-gate-checks-remote`.

### other-mod-bugs-upstream-pr

_Rodney 2026-11-14 — bugs in other mods (e.g. Tiny UI Fix): triage, upstream PR + tell the author, our own fix with stand-down until merged_

Standing rule for ALL other mods (Rodney 2026-11-14: "Make this a standing rule for other mod issues too"; in AGENTS.md Rules). For bugs players hit in another modder's mod (first case: just-harry's Tiny UI Fix, 12 open issues, PRs unmerged since 2026-03): triage the open issues, then for each real problem open a PR upstream and tell the author about the issues found. Ship our own fix on our side too, with stand-down code that turns ours off once their fix is merged/released (detect their version or the fixed method). "That way, they know fix is proven." (2026-11-14)

**Why:** the authors merge slowly; players need the fix now; a fix already running in our mod is proof for the upstream PR.

**How to apply:** check the license first (no license = PR only, never publish a modified copy). PR from the personal account (`GH_TOKEN="$PERSONAL_GITHUB_TOKEN"`), body ends with the AI line from CLAUDE.md. Our side fix follows the usual rules (switch, household untouched, repro) plus a stand-down check like the compat track (`compat-track`). Related: `prefer-own-fixes-over-s3pp`, `check-existing-fixes-first`.

### mod-audit-report-only

_Compat-set mods get a static code audit (leaks, crash/hang, save, perf); we report issue + sample fix, fixing their mod is not our job_

Rodney 2026-11-22: agents audit the other modders' mods in the compatibility set for leaks, code issues and possible crash causes. "It's not our responsibility to fix it. Just report issue, sample fix." A PR only where it is backed by static analysis plus self-tests or unit tests. Goal: "we can say we investigated them thoroughly."

**Why:** credibility for the MTS launch and the compat matrix, without taking on other mods' maintenance.
**How to apply:** private per-mod reports with snippets and sample diffs stay in probe-out (never commit or publish decompiled code); the public doc lists the findings in plain words only. Messages to authors are drafted and sent only with Rodney's OK. This narrows `other-mod-bugs-upstream-pr` for audit finds: no own-side fix unless players hit the bug. Related: `compat-track`, `nraas-source-boundary`.

### compat-resolution-policy

_Incompatible mod overlaps: use theirs if better (we stand down), ours wins at runtime if better; per-mod setting fixes go to Apex's setup installer as a PR_

Rodney 2026-11-22: "if there are incompatibilities, we try to use their fixes if they are better than ours and force replace them if ours are better. We also pr this to apex setup installer if it needs setting fixes to those offending mods."

**Why:** players should get the best fix for each area whatever mod set they run, without manual setup.
**How to apply:** per incompatible/caveat row (docs/328): compare on correctness, safety, cost, household rule, evidence. THEIRS-BETTER = our feature stands down when their mod is present. OURS-BETTER = our fix wins at runtime only; never edit, repack or redistribute their files. A per-mod user setting that turns off their conflicting part goes in docs/data/compat-installer-settings.json, then a PR to Apex's setup installer (the installer shows each change and lets the player decline). Opening the PR still needs Rodney's OK. Related: `compat-track`, `mod-conflict-tool-to-apex`, `other-mod-bugs-upstream-pr`, `mod-audit-report-only`.
