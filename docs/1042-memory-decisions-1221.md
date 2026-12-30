# 1042 Memory purge 2026-12-21: judgment rules and decision records moved out of memory

Status: moved (rules-to-code lane L3, phase A). Memory now holds handoffs only (`.claude/hooks/memory-guard.ts`). Each entry below was a memory file; text kept as written, dates are the ones in the entry. Rules the agents apply are also one line in the agent definition that needs them (`.claude/agents/`) or in AGENTS.md. Inference status: these are maintainer decisions and workflow rules, not code facts; claims inside them keep their original verified/inferred marks.

## 1. Judgment rules (48 entries)

### thank-contributors

_When merging or closing a contributor's PR on the public repo, post a short thank-you comment_

Rodney 2026-11-01: "After closing and merging PRs, say thank you."

**Why:** contributors (Dalexlol) give a lot of unpaid work; acknowledgement keeps them motivated.

**How to apply:** every merged or closed contributor PR gets one short comment, e.g. merged: "Merged, thank you!"; imported by hand: "Imported into main in sync #N (renumbered X->Y), thank you!". Covered by this standing approval; longer or different texts still need Rodney's OK. Related: `dalexlol-tracks`, `public-repo-publishing`.

### nraas-source-boundary

_NRaas source (game-copy/nraas-src) may be read and cited to improve RE; never copy their code; native engine work is ours alone_

NRaas source (github.com/Chain-Reaction/NRaas, no license file; local clone `game-copy/nraas-src`, ignored) may be read and cited to improve our reverse-engineering process. Never copy their code into our repo. Their `Sims3/` folder holds EA's unprotected script DLLs: never commit or copy.

**Why:** Rodney 2026-10-24: "fine to read it and cite it... we don't need their actual code. We are touching native processes and that is not part of nraas. So we have clear boundaries."

**How to apply:** use NRaas as reference for EA script behaviour, known script bugs (ErrorTrap fix catalog), IC usage context; cite file/class names with the repo URL. Native routing/locks/Mono work is ours; NRaas has nothing there. Log finds in docs/24 (`online-references`).

### public-measurements-baseline-vs-latest

_Public README/release measurements show only baseline vs latest release; drop older versions, keep it short and easy to read_

When updating measurements in the public repo for the latest release, remove old measurements and compare only baseline vs latest. Keep it easy to read; trim unnecessary details.

**Why:** Rodney 2026-11-05: version-by-version history and detail make the numbers hard for players to read.

**How to apply:** ts3-release-wrapup and any README/CHANGELOG/PLAYERS numbers pass: one baseline vs latest table, plain labels. Keep evidence honest (noise, not-timed notes stay, in one short line). Full data stays in docs/data/results. Related: `launch-readiness-before-promotion`, `hitch-metrics-target`.

### launch-readiness-before-promotion

_No promotion (MTS, Nexus, Reddit, forums, SEO) until the fixes land with undeniable measured gains and every likely criticism is already answered (compat matrix, FAQ)_

Rodney 2026-10-29: posting/sharing the mod on MTS, Nexus, Steam/EA forum threads, Reddit and SEO work (repo description/topics) waits. First finish the fixes so the gains are undeniable, and have answers ready for every criticism people can raise: compatibility matrix, "conflicts with NRaas/S3SS/S3PP?", "is it safe for saves?", "what does it change?", "measured how?", "antivirus flag?", performance claims with method.

**Update 2026-12-12:** Rodney waived this gate for MTS only: post v0.3.4 to MTS now, clouding comes in a later update. Rodney submitted it the same day as MTS user queeryme; it is in the moderation queue (usually within 72 h, answer by MTS PM; requested changes are due within 4 days). Listing text: branch feature/mts-v034-kit-1212, with the `[size]` tags removed in the submitted copy (MTS does not render them). Rodney wants no other mods named as known conflicts in the listing. v0.3.4 went live on Nexus Mods the same day, on Rodney's OK: https://www.nexusmods.com/thesims3/mods/337 (user queeryme; tagged AI-Generated for content and media, MIT as custom permissions, one main file per edition, manual download only, not opted in to mod rewards). Later releases need both the MTS and the Nexus page updated. Reddit, forums and SEO still wait.

**Why:** online critics already said the mod isn't checked against other mods; a public launch should land once, with evidence.

**How to apply:** keep a launch-readiness checklist in PLAN.md; don't draft public posts or SEO changes unless Rodney asks; route effort to fixes, measurements and the answer docs (compat page, FAQ, method page). Related: `compat-track`, `mono-parked`, `throttle-priority`, `hitch-metrics-target`.

### fix-before-naming-cause

_Ship and verify our fix before publicly naming another mod as a crash cause or posting its mitigation_

Rodney 2026-11-09 (float-5 = S3SS 1.6.3 streamingSettings stale write): "We issue a fix first and verify it works. Then we name the cause and mitigation."

**Why:** public claims about another mod must be backed by a working, verified fix on our side; avoids blaming before proof.

**How to apply:** public messages (Discord, README, release notes, upstream issues) stay neutral ("a crash around world changes, fixed") until our guard is built and verified in game; only then name the third-party cause and the workaround. Upstream reports still need his OK. Related: `release-fri-1113`, `verify-before-ownership`.

### split-work-with-handoffs

_2026-11-08 Rodney: split any splittable work into small fresh-context agent pieces linked by a handoff file; cheaper and more accurate_

Rodney 2026-11-08: "Make sure we do splits of the work if it can be split with handoffs so we can work cheaper and more accurately." (Follows his asks to split compiler call exits and the 26 tier-2 rows.)

Repeated 2026-11-13: "Make sure they are built on separate agents. And any big build is separate into multiple agents with handoffs." Default split for a JIT/native piece: (1) build + guards + host gates, (2) bench, (3) queue prep + flip; each stage a fresh agent reading the handoff. One piece per agent, never two pieces in one brief.

**Why:** agents get less accurate as context grows; small fresh-context pieces cost less and make fewer mistakes.

**How to apply:** before launching any build/RE/design lane, cut it into pieces of ~1 agent-build each (one logical change, own branch or worktree). First piece (or the orchestrator) writes a handoff file in the repo (e.g. `docs/data/<topic>-handoff.md`: pieces, owners, order, dependencies, facts found, open questions); every agent reads it first and appends its status and findings before it ends. Run independent pieces in parallel, dependent ones in sequence on the merged base. Easy pieces go to sonnet, hard ones to Opus (`sonnet-for-mechanical-agents`). Don't split when pieces would edit the same lines (e.g. same emitter function) or the whole job is under ~30 min. Lane count still follows usage (`usage-budget-pacing`, `token-discipline`). Related: `orchestrator-delegates`.

2026-11-17: "make them do handoffs and stop the agent if they're not actively running and just waiting for their turn." Agents never idle-wait for a chain, another lane or a merge: commit WIP, write the handoff (wp doc), end with a report; a fresh agent resumes. Waiting on own active build/test is fine; >~20 min idle = handoff and stop. Rule is in scratchpad wp-brief.md "No idle waiting".

### token-discipline

_Always - one task per fresh agent with a handoff, no agent waits on game jobs (chain.ts/verdict.ts), Sonnet for mechanical work, one final report, short main session_

Rodney 2026-11-30, after a token audit: "Build them all now. Make it a rule in sims 3 modernization to always do this."

The 11-27..11-30 audit (185 transcripts, weighted ~575M tokens):
- 91% sub-agents, 86% Opus;
- **75% of the cost came from turns with over 150k context**, 69% was cache reads;
- 16% from one-line notification acks, 7% from polling;
- the top consumers were long-lived agents resumed for 12-22 h (Mono JIT lane 7.5%, Atlas triage 6.6%, Atlas repin 5.4%) and the 86 h main session (9%).

**Why:** every turn of a long agent re-reads its whole context, so waiting and acknowledging cost more than the work itself.

**How to apply** (AGENTS.md Rules "Token discipline", CLAUDE.md Working style; commit 2026-11-30):
1. **One task per agent.** The agent writes a handoff and ends; the next step is a fresh agent. Past ~120k context: handoff and stop. Never keep resuming one lane agent all day.
2. **No agent waits on a game job.** `tools/harness/chain.ts` runs the queues; `tools/harness/verdict.ts` reads results; spawn an agent only for FAIL, HOLLOW or a judgment call. Agents send one final report, with no progress notices and no wait loops.
3. **Sonnet** for repin, rebase, merge, queue writing, build + register, docs and chain setup. **Opus** only for RE, root cause, design and adversarial review.
4. **Scripts before agents:** `chain.ts`, the `queue.ts` preflight (junction + pinned build files), `repin.ts`, `verdict.ts`.
5. **The main session stays short:** hand off and restart daily.

Related: `orchestrator-delegates`, `sonnet-for-mechanical-agents`, `non-ai-tests-past-cap`, `usage-budget-pacing`.

Folded from the archived token-lean-debug (routing debug phase, 2026-10-19): one batched fix agent per build round gets every issue the last runs showed (not one agent per issue); get more run data per build before spawning; prefer offline tests (K-tests) to find copy bugs before game runs.

**Update 2026-12-20 (Rodney):** "We use lean agents with almost zero context on haiku or sonnet with minimal context for small jobs like reading or stuff that the main orchestrator is blocked to do." Use agent type `ts3-lean`: `model: haiku` for plain lookups and status checks, its default Sonnet for code reading and small fixes. The task text gives the files with line ranges, the facts and the report format. Heavier types (46-50k tokens at start) only for triage, builds, RE and merges.

**Update 2026-12-07 (Rodney):** "for builds, we limit each sub agent to 250K tokens each. if they reach that limit, they do a hand off to another agent." Build agents get a 250K-token budget (replaces the ~120k stop for builds). Near it they commit and push what they have, write a handoff (branch @ commit, done, left, next step, risks) into the backlog or design doc, and report "HANDOFF". The main session then starts a fresh agent from that handoff. Every build brief states this limit.

### unbounded-plan-small-packages

_Unbounded-world plans are split into small scoped work packages with handoffs (parallel agents); missing facts become static/test packages in the plan_

Rodney 2026-11-23: split the unbounded designs and plan "into small parts with handoff. That way, an agent or multiple agents can work on it at the same time. And that each agent work is small and scoped. If we need more info by testing or static work, we do those too included in the plan. For now it will just be plans, what we already built and whatever testing we can do without using ai."

**Why:** parallel agents, small reviewable steps, no big lanes stalling on unknowns.
**How to apply:** docs/332 work packages (ID, inputs, outputs, done check, depends-on, parallel-with, estimate), handoff template per package; research gaps become their own packages. Until Rodney says build: plans, inventory of what exists, and no-agent test runs of existing builds only. Related: `split-work-with-handoffs`, `large-worlds-enable-goal`, `far-model-compute-everything`.

### sonnet-for-mechanical-agents

_Agents for mechanical tasks run on Sonnet (model: sonnet), not Opus; judgment work stays on the default model_

Rodney 2026-10-31: made token lever #1 a rule: mechanical agent tasks use `model: "sonnet"` (often with `effort: "lower"`).

Mechanical = the brief fully specifies the steps and the result is self-checking: queue JSON edits, renumbering docs/ledger/counters for merges, PR rebases with known conflicts, running a named build/selftest and reporting, log/counter extraction with a given grep, doc index lines, memory/PLAN.md updates from given facts, public sync dry runs.

Not mechanical (stay on the default model): crash/FAIL triage, RE/static analysis, new designs, native hook code, deciding verdicts from mixed data.

**Why:** weekly usage is tight until the Thu 11-05 1:59 PM PHT reset; Opus agents on rote work burn the budget.

**How to apply:** at every Agent launch decide mechanical or not; if mechanical pass `model: "sonnet"`. If a Sonnet agent fails or returns doubtful output, re-check it yourself before relaunching it on Opus. Related: `usage-budget-pacing`, `token-discipline`, `orchestrator-delegates`.

2026-11-05 (Rodney): confirmed rule: difficult tasks (merges with crash-fix risk, triage, RE, design) go to Opus agents (omit model, session default is Opus); easy tasks (tests, mechanical edits, lookups, queue runs) use model: sonnet.

2026-11-26 (Rodney): Fable usage at 97%, and he resets it at 99% himself.
- From now on, default to Opus for hard work and Sonnet for mechanical work.
- Start a new Fable agent only when absolutely necessary, such as deep native RE on a first-run crash that Opus can't crack.
- The Fable lanes that are already running finish as they are.
2026-11-26 after the reset (Rodney): "Fable only for hard work that blocks us."
- Opus is the default for builds, fixes, design and static work.
- Sonnet for mechanical work.
- Use Fable only when a blocker can't be cracked by Opus.
2026-11-26 (Rodney): triage never starts on Fable.
- Opus or Sonnet do triage.
- Fable only after 3 triage rounds on the same failure have found no cause.

### decide-as-recommended

_Rodney 12-08: when a clouding decision is needed, take the recommended option; if no recommendation, defer it and move on to the next world_

Rodney 2026-12-08 (loop prompt): "if decisions are needed, do as recommended but if we can't just defer decisions and test/fix the next world."

**Why:** world testing must not stall on open questions.

2026-12-10: test-only tooling has its own broader rule: `test-tooling-autonomy`.

**How to apply:** take the recommended option and record it (handoff or morning-decisions.md). Unresolvable decisions go to probe-out/queue/morning-decisions.md, and the loop continues with the next world. Related: `night-defer-decisions`, `tests-prove-by-world-runs`.

### loop-cost-lc-build-go

_ts3fixes loop-cost LC-1..7 (docs/333): research second pass first, then build all as recommended without asking_

Rodney 2026-11-23: answer docs/333 open questions in a second research pass first, then "No need for my ok. Do as recommended when the second pass of research is done. Build them all as needed." Measurement-only builds/queues also need no OK.

**Why:** better design decisions from facts; no extra approval round.
**How to apply:** after the pass, start LC builder lanes (2+2 lanes rule; switches built off, then ON once correctness passes and timing shows no regression, per the unbounded-scaling exception in `clear-gain-on-by-default`; household exemption) in the revised order from docs/333; queue correctness then timing as usual; report results. Off-thread variant dropped (docs/333: sim-thread-only icalls). Related: `offload-goal`, `measure-before-build`.

### resume-parked-needs-work

_Apex items only: items parked only because they \"need more work\" get resumed by agents; agent cost is not a constraint; Fable OK_

Apex tasks only (Rodney 2026-11-17). Parked Apex items whose park reason is "needs more work / design / RE / fix" are not parked: keep agents working on them (Rodney 2026-11-17: "we don't mind the agent costs. Use fable as necessary"). Items stopped by Rodney's explicit decision or a measured no-gain stay parked until he reopens them (list them for him instead).

**Why:** Rodney wants every avenue pushed; "more work" is not a reason to stop.
**How to apply:** each loop tick, check the parked inventory (scratchpad parked-inventory.md or rebuild it) and start agents on class-A items without asking; usage-budget pacing no longer limits agent count. Related: `salvage-dropped-ideas`, `apex-dev-speed-first`.

### forward-other-project-work

_Rodney 12-06: requests for another project (e.g. Teralexis) go to that project's Claude session via SendMessage, not done here_

Rodney 2026-12-06: "if we already have work, we send it to other agent via communication api for claude as necessary."

**Why:** he sometimes types a request for another project into this session (12-06: a Teralexis /glpprogress redirect). Doing it here mixes contexts and edits another session's working tree.

**How to apply:** when a message belongs to another project, don't edit that repo. Run ListAgents, find the live session for it (e.g. "Teralexis Alienware"), and SendMessage the request verbatim plus any useful pointers (file/line). Tell him it was forwarded. If no live session exists, say so and ask.

### no-mod-data-in-saves

_Our mods never store extra data inside save files; use simple readable sidecar files so removing the mod keeps saves compatible_

Rodney 2026-10-30: "For extra data, we try not to touch saves. We store that in simple readable files so that if they remove our mod, it will still be compatible." Triggered by the save-cleanup played-household set, which an agent had put in the save via `[PersistableStatic]`.

**Why:** players remove or update mods; data in the save from a removed assembly risks load failures or bloat, and a readable file can be inspected and deleted.

**How to apply:** no `[PersistableStatic]`, persisted fields or custom objects in saves from ts3fixes/ts3native; keep per-save state in a sidecar text file keyed per save (handle Save As), missing/corrupt file = empty state, never a crash. Related: `save-change-test-matrix`.

### clean-up-our-damage-on-load

_2026-11-07 Rodney: when our bug left bad state in players' saves, the fix also ships a load-time cleanup; a fix alone isn't enough_

If we are the cause of bad state that stays in a save or world, ship a load-time cleanup with the fix.

**Why:** Rodney 2026-11-07 on the stove/fridge ghost footprints (our DeferFootprint2 + DestroyParkDx lost EA's removal). Players' kitchens would stay blocked after only stopping new ghosts.

**How to apply:** own ini key, off returns old behaviour, per-item log line and counter. Prove it count-only first, and that it touches only dead entries; no save format change per `no-mod-data-in-saves`.

### no-gaps-exact-fixes

_Fast paths must be exact by construction; hook every bypass writer, no "a later walk catches it" gaps_

Rodney 2026-11-23 on LC-5 `deadrefslimuse` (17 unhooked EA `ActorsUsingMe.Add` sites, stale entries left for the 24 h walk): "Fix the gap. we don't want gaps."

**Why:** a fast path that is only eventually correct is not acceptable even when it still beats vanilla.
**How to apply:** every index/delta/slim path hooks all writers (direct EA sites included) so verify-miss is 0 by construction; skip a site only with static proof it cannot run; add a self-check that fails on a new unhooked writer. Report remaining gaps as blockers, not caveats. Related: `no-leaks-in-new-builds`, `household-exemptions-narrowed`.

### no-stopgap-refusals

_Rodney 2026-12-04: Atlas slide/rebase work only - no stopgaps that refuse a known case; fix every case so the slide is as complete as possible_

Rodney 2026-12-04: "We don't do stopgaps since that causes refusals. We fix them all." He scoped it right after: "This rule will only be for the slide atlas task for now. That way the slide work will be as complete as we can make it."

**Why:** a refusal turns the slide off exactly where it's needed. The slide has to work on real, busy worlds.

**How to apply:**
- Scope is the Atlas slide work and, since 2026-12-04 ("apply the rule to paging too"), P1 lot paging (page-out/in, loadA, the stream reader). That covers the rebase gate, slides, window restore, SplitRender and HoldMain, and paging. Elsewhere, refusal safety nets follow the normal rules.
- In the slide work, a gap found in triage gets a real fix that handles the case. Never add a refusal or skip as the planned answer.
- Refusals stay only as safety nets for truly unknown or damaged state.
- Slide agent briefs say "no refusal stopgaps; fix the real case".
- Related: `no-gaps-exact-fixes`, `large-worlds-enable-goal`.

### comprehensive-fixes-coverage

_Rodney 12-09: no smallest fixes; build comprehensive fixes covering every path, with code coverage and mutation coverage_

Rodney 2026-12-09, about the career-vs-clouded-workplace gaps: "No smallest fix. Do comprehensive fix, code coverage and mutation coverage."

**Why:** narrow fixes left sibling paths broken (the careers bug: the parking fix covered load only, then the carpool path deleted Sims).

**How to apply:** when a gap is found, the fix covers every related path: all entry points, household/NPC/far-Sim, load and play time, EP variants. Briefs ask for selftests with branch coverage of the new code plus a mutation check (mutants killed) and report both numbers. Don't ask agents for the "smallest fix". Related: `no-gaps-exact-fixes`, `fix-ea-bugs-too`.

### find-all-gaps-before-testing

_Rodney 2026-12-05 ~06:00 PHT: before a feature's next game test, find and fix every knowledge gap statically (holder catalogue, inferred claims); test only when nothing more can be thought of_

Rodney 2026-12-05 ~06:00 PHT, after clouded load took ~20 rerun rounds (one failure per run, scope growing with each pin lift): "Start both now. Also find all knowledge gaps and fix them. Only then we test it when we found everything we can think."

**Why:** each game round costs 30-45 min and shows only the first failure. Most of tonight's failures (stairs/pool build-manager twins, dock houseboats, hidden native objects, spawn-op bugs, count asymmetries) could have been found statically before the run.

**How to apply:**
- Before a feature's next correctness run, do a gap pass:
  - list every inferred or unknown claim (docs/51, the design doc, code TODOs);
  - build the static catalogue of what EA creates or re-creates on the path (for example everything `Lot_FinishLoad` builds);
  - scan the world files for lot kinds not yet covered;
  - fix or explicitly resolve each gap.
- Make repros collect every difference in one run (log classes, don't stop at the first soft failure).
- A game test is armed only when the gap list has no open item we can resolve statically. Exceptions: items that genuinely need runtime data. Those get a single diagnostic run, not a fix-and-hope loop.
- Related: `holder-checklist-before-live-runs`, `measure-before-build`, `clouded-load-in-modernization`.

### fix-all-census-bugs-current-build

_12-17 Rodney - every bug the census of the current build shows gets fixed for the RC, not only lane bugs_

2026-12-17: Rodney: "for our other bugs based on the census of current build, we fix them too." Scope of RC 12-19 fixes = all census/recloud mismatches and related failures of the current build, plus the play bugs already in lanes (A1/A2/B1/B2/C1/C2).

**Why:** RC must not ship known census losses; see `lots-never-back-empty`, `no-gaps-exact-fixes`.
**How to apply:** survey all current-build census rows (bugfix/rc1219-census-survey handoff), one fix lane per uncovered cause group, repros split with Lenovo.

### closed-exe-not-a-limit

_Never call something impossible because TS3W.exe is closed; we patch methods in memory, so design how_

Rodney 2026-11-26, on a design saying a live coordinate rebase "can't be done in the closed exe": "It doesn't mean it can't be done in closed exe. We are patching in memory the methods so it can definitely be done."

**Why:** detours, data writes and replacement functions in memory make engine behaviour changeable. "Closed source" is an effort cost, not a wall.
**How to apply:**
- Agents and designs never conclude "not possible (closed exe)".
- They design the patch route instead: the hook sites, a holder census, the effort and the risk.
- Real limits are only hard ones, such as the 32-bit address space or vanilla save compatibility.
- When a design doc says "impossible", challenge it.

Related: `outside-claims-investigate`, `large-worlds-enable-goal`.

### outside-claims-investigate

_Claims from other modders/projects (e.g. OpenTS3) are hypotheses - verify in RE and find a way around, never accept as limits_

Rodney 2026-11-26, on TeaObvious's (OpenTS3) large-world limits: "we don't treat his report as 'truth' we investigate them and find a way around it."

**Why:** outside limits often come from a different design (OpenTS3 is a 64-bit rebuild with its own dense format). Real EA limits may still have workarounds.
**How to apply:**
- Turn each outside claim into a verification task: static RE plus file evidence.
- Give each a verdict: verified, refuted or partly true.
- For real limits, design a way around it.
- Never write "not possible" in plans on someone else's word.
- Applies to community fixes too; see `check-existing-fixes-first`.

Related: `large-worlds-enable-goal`, `opents3-timeline-contact`, `verify-before-ownership`.

### salvage-dropped-ideas

_Rejected/dropped ideas (ours and Apex-side) get agents to salvage them with more thought and risk mitigation; patents are not a constraint_

Rejected or dropped ideas are not final: task agents to salvage them (exact failure cause, mitigations, cost, role, proof test) before parking. Applies to Apex-area work (GI, AO, readbacks, pick deferral) and our own designs.
Patent risk is not a design constraint (Rodney 2026-11-17: open source, unpaid; "we can use whatever we want").

Also (2026-11-17): for every failed Apex attempt, task agents with deep ONLINE prior-art research (papers, engines, mods, repos) for a solution and apply it to Apex; judge by performance AND image quality/realism.

**Why:** Rodney wants every avenue tried; a rejection usually names one fixable failure mode.
**How to apply:** when research/triage rejects a technique, spawn a salvage pass (docs ...-salvage-*.md) and fold viable ones into the staged plan as setting/fallback/detail layer. Don't drop LPV etc. over patents. Related: `apex-area-experiments-first`, `fix-ea-bugs-too`.

### clouded-teleport-gate

_Rodney 12-07: our unseen-NPC teleports never land on a clouded lot; refuse (walk vanilla) now, hand to far-Sim later; no page-in for teleports_

Rodney 2026-12-07 ~23:50 PHT: unseen NPC teleports (unseenfbteleport, unseen-direct, trip shortcuts, etc.) can place a Sim directly on a lot, bypassing the clouded destination page-in hooks (only H8 backstops). He chose far-Sim over paging in: "maybe we don't need it if we just farsim the sim", then "build it now".

**How to apply:** one shared gate on every teleport/placement site of ours: landing on a clouded (or Loading) lot is refused and the Sim walks EA's route (vanilla; arrival pages the lot in). Behind `unloaddesimfar`: hand the unseen NPC to far-Sim instead, lot stays clouded; far decline = refuse. No page-in-before-teleport build. Branch feature/clouded-teleport-gate-1207. Related: `npc-homes-cloud-with-desim-stub`, `far-sim-plausible-not-accurate`, `unseen-routing-relaxed`.

**Update ~00:00 PHT 12-08 (Rodney: "can't we just directly fade out the sim"):** far-Sim arm skips teleport AND route: unseen NPC starting a trip to a clouded/Loading lot is faded out (stub UdFade) and taken into far-Sim at route start, no Route.Plan. Visible at start: walk vanilla. Far off/declines: refuse-teleport gate, walk vanilla.

**Update 12-08 (Rodney):** lot already paging in (Loading) = hold the teleport until Loaded, then place inside (no race). Long hard ceiling, then walk vanilla; never strand. Fully clouded lots keep fade/far or refuse.

**Update 12-08 (Rodney):** lot paging out (Unloading) = hold the unseen NPC until page-out completes, then clouded rule (fade + far-Sim). Waiting Sim never blocks the page-out. Same ceiling + log.

**Built 12-08:** feature/clouded-teleport-gate-1207 @da373cfeb, 25 sites via TgRefuse/TgState, hold ceiling 60 s unpaused. Rodney: no switch needed (gate acts only on clouded lots); far-Sim travel time 1-120 sim-min OK; queue clouded-tpgate-1207 joins the chain after r2c.

### clouded-spawns-gate

_Rodney 12-07: insects/gems (collectible spawns) on clouded lots are cleared and blocked from spawning until the lot is generated (paged in)_

Rodney 2026-12-07: "For insects and gems, my idea is to clear those spawns and prevent them from spawning in until the lot has been generated".

Rodney also: "clear them before lot is clouded". Order on every cloud path: clear spawns, then mark/census, then page out, so the mark never holds spawns.

Design: before a lot clouds, clear the on-ground objects in any `ObjectSpawner.mObjectSet` that sit inside it (insects/InsectJig, gems, metals, other collectibles). Block spawner creates whose position falls inside a clouded lot, including street, world and neighbouring-lot spawners. At page-in, the existing spawner catch-up (`kCloudedSpawnerCatchUp`) spawns fresh.

Scope (12-07, docs/370 §105):
- Class A: every `ObjectSpawner.mObjectSet` member; skip `InUse` and household-referenced ones.
- Class B, Rodney approved: trash, pet vomit/litter, oil puddles, fire ash/rubble, leaf piles, snowmen, hay piles, garden weeds, meteors and their rocks. Not newspapers.
- Class C, never: spirits, WA treasure points, swarm jigs, interaction/situation jigs, mail/gifts, festival props.

**Why:** a clouded lot is terrain only. Spawns there are invisible and only make the round trip differ (OL InsectJig, docs/370 §104), and blocking them also saves objects.

**How to apply:**
- Only spawned on-ground objects. Never anything in an inventory or one a Sim holds or carries.
- Household lots never cloud, so household play is unchanged; still use `Fixes.HouseholdExempt` on any Sim-linked spawn.
- Behind a switch. The census then needs no spawn exclusion on clouded lots.
- Related: `clouded-load-in-modernization`, `born-paged-relaxed-saves`, `no-gaps-exact-fixes`.

### cloud-all-lot-sizes

_Rodney 12-07: clouding and re-clouding must work on every lot size; big lots get a fast (sliced) path, never a size cap_

Rodney 2026-12-07: "we should allow clouding/reclouding on all lots, not just small ones. so for large lots, we need to find a way to make it performant anyways".

Trigger: the spawn gate repro's re-cloud of SV lot 0x7D6F001A00D62480 (726 objects) failed with "FAIL drop … left=56".

**Why:** the goal is that every lot on every world can cloud (`load-unload-all-lots-goal`). A size cap would leave the heaviest lots, the ones worth the most memory, always loaded.

**How to apply:**
- Never fix a big-lot failure by picking a smaller lot or by adding a size or object-count cap.
- Make the drop and page-in incremental (time-sliced across ticks, resumable, lot held in a clouding state), exact, and with no long hitch.
- Measure per-tick cost on 500+ object lots.
- Related: `no-gaps-exact-fixes`, `no-stopgap-refusals`.

### static-before-bisect

_before any live bisect or rerun to find which fix/switch causes a regression, triage the existing run data statically first_

Before a time-consuming live bisect (switch halves, reruns) to find which fix causes a regression, first triage the data the runs already wrote: per-slice native counter deltas (`<tag>-ab-native.jsonl`), the hitch records (byEntry, route phases, rtMaxKey, tasks from/to), ts3native log lines (sync plan / route phases / tripwires / fallbacks), and the switches' design docs (which switch can change what the failing path sees vs which only answer read-only). Rule out suspects from that (e.g. 2026-10-23: RouteEarlyOut cleared by eoActed=0 in every slice), then bisect only what is left, ideally one switch.

**Why:** Rodney 2026-10-23: static analysis of existing data rules out causes much faster than game runs (a bisect step is ~30 min of clean machine time).

**How to apply:** when an A/B shows a regression, delegate a read-only static triage (agent, light CPU, safe during timing runs) with the event times and files; queue live bisects only for the suspects it cannot clear. Related: `moved-waits-loop`, `crash-cause-before-fix`, `measure-before-build`.

Rodney 2026-12-07: a test arm that removes NRaas, CC or other mods to narrow a cause down counts as bisecting too ("We don't bisect. Can't we find it via RE and more logs?"). Use static RE and targeted logging instead.

### bisect-helper-not-gate

_Crash bisects are a side bet to speed things up; logging/detectors are the main path to the cause_

Rodney 2026-11-09 (float-5): "we don't mind if bisect can't find it. we'll find it sooner or later with our logging anyways. we're just doing the bisect to improve our chances". Earlier: "continue bisecting and adding guards ... together".

**Why:** bisect arms often all crash (no clear split); detectors at each new crash site name the culprit eventually.

**How to apply:** run bisect arms on the newest detector build so every run also collects logging; each new crash site gets a detector/guard build right away; don't stall or over-plan when the bisect is inconclusive. Related: `crash-cause-before-fix`, `stress-repro-until-break`.

### stress-repro-until-break

_Crash/bug cause hunts stress our build with the repro until it breaks (stop at first hit, culprit logged) or clears at a cap; no feature-off or mod-off arms_

Rodney 2026-11-08 (dancefloor-diag): "we don't do 'off' runs where we test without our mod. We just need to see it fail anyways and catch the culprit. We just stress it with our repro until it breaks or clears. That way we have a shorter run."

**Why:** off arms multiply run time and still don't name the culprit; diagnostics at the moment of failure do.

**How to apply:** one job on the build under suspicion with diagnostics on, repro in a stress loop; job stops at the first failure and captures the culprit state, or ends "clears" after a stated cap. Only after a clear/unknown result consider narrower runs. Related: `crash-cause-before-fix`, `static-before-bisect`, `repro-actions`.

### player-report-loop

_Player bug reports: ask for a detailed description, add logging, send a test build, read their logs, repeat; never bisect first_

For issues reported by players (MTS, Discord, GitHub), never start with a bisect (features off one by one, version swaps). Loop instead: (1) ask for the most detailed description they can give (steps, what they saw, last working version, setup) plus `Game\Bin\ts3native.log` and ScriptError files; (2) add light, budgeted logging at the paths the description points to; (3) build a test zip (release layout + README: install, what to send back) for them to run; (4) read their log, narrow, add logging or a fix candidate, repeat. Reproduce in our own game in parallel when possible. A setting/version swap is fine later only to confirm a cause the logs point to. Rule is in AGENTS.md Rules.

**Why:** Rodney 2026-10-29, after the v0.2.4 Play arrow hang was found this way (player logs over 0.2.4/0.2.5 test builds + our TaskCountHook trace). Same as our own bug triage loop, done by hand with the player.

**How to apply:** for every player report, draft the detailed-description request first (Rodney sends it), then logging + test build. Related: `crash-cause-before-fix`, `static-before-bisect`.

2026-11-07 (Rodney): instead of asking the player questions, add logs that answer them; test builds carry the logging.

### verify-before-ownership

_Player bugs: never conclude \"not our bug\" from circumstantial evidence; add logs and verify with certainty first_

Rodney 2026-10-31 (family-picker report): "We don't assume its not our bug. We add logs and verify with certainty."
**Why:** circumstantial signs (other mods, non-Steam exe, persists after uninstall) are not proof; a wrong "not ours" verdict loses players and hides our bugs.
**How to apply:** treat our code as suspect #1; ship a diag build that logs entry/exit/refusal on every call site of the failing path plus every hook of ours running there; give an ownership verdict only from those logs. Replies ask for data, never blame other mods or the exe. Related: `player-report-loop`, `crash-cause-before-fix`.

### reporter-kits-fixes-only

_Player/reporter kits carry real fixes only: no shadow/check-only arms, no OFF arm, no player bisecting; give causes only after the fix works_

Kits for players who report problems (Eli, Mihai) carry the actual fixes, ON every session (Rodney 2026-11-22):
- never a shadow / check-only arm (Mihai k4s was replaced by k4 with commodmapfast ON);
- no "our mod OFF" arm and no bisecting by the player (Eli e7b/e7c -> e7d, one arm);
- logging stays silent (PC check, drill-down); the player does nothing extra;
- Discord messages: thanks + kit + steps only; no judgements or causes until we have fixed their game.

**Why:** Mihai gave up on 2026-11-22 after several kit rounds (k1-k4, A/B arms, shadow); testers are not our harness.
**How to apply:** A/B, shadow and bisect work happens on our machine (`bundle-testing`, `player-report-loop`); before sending a kit, diff its inis/tuning against the release and confirm no shadow/audit-only or OFF arm.

### player-fix-kit-before-pr

_Player-report fixes go to the player in a kit first; no public PR (Apex fork or upstream) until the player's logs confirm the fix_

Fixes for a player report ship to that player in a fix kit (fix ON plus light logging) first. No public PR to Apex, no upstream issue, no mod-author contact until the player's logs confirm the fix works and show the cause. Only then ask Rodney about any PR.

**Why:** Rodney 2026-11-27 (Em xoxo pause): "No public pr. We send the kit to em xoxo first with the fix." This overrides `apex-prs-post-without-asking` for player-report fixes.

**How to apply:** keep fork branches local; send Rodney the kit path, sha256 and a player draft that names no cause. See `reporter-kits-fixes-only`, `fix-before-naming-cause`.

### player-crash-jumps-queue

_Player crash reports (Steam, worked on Alienware) get the game slot ahead of every other test chain once their repro/fix queue lands_

Rodney 2026-11-27, on the Elix crash on exit: "We work on elix crash here in steam alienware. Also, we prioritize it ahead of other test chains when it lands."

**Why:** player-facing crashes outrank internal Atlas/perf testing.

**How to apply:** when a player-report repro or fix-check queue is ready, run it at the next queue boundary. Hold the running chain cleanly (ts3-track, no name kills) and resume it after. Steam reports are worked on Alienware; EA-edition ones go to Lenovo (`lenovo-owns-player-reports`). If static triage + our repro can't find the cause (players run many mods), send the player a diagnostics kit: logging only (module load/unload order, teardown/callback trace, mod listing), no fix arms or bisect, per `reporter-kits-fixes-only`. Related: `player-report-loop`, `crash-cause-before-fix`.

### fix-ea-bugs-too

_Crashes and bugs that are EA's own (not caused by our features) still get fixes from us, behind a default-off switch_

Rodney 2026-10-30: "Even if it's not our features, we implement fixes." When triage shows a crash or bug is EA's (e.g. contributor reports #98/#99: raw-pointer lifetime races), we still build the fix, the same way as our own: switch default off, counters, selftest, repro, then release on after it proves safe.

**Why:** players blame the mod stack, not EA; fixing EA's crashes is part of making TS3 run well.

**How to apply:** triage verdict "EA's bug" is not the end; it becomes a fix task. Related: `crash-cause-before-fix`, `player-report-loop`.

### check-existing-fixes-first

_Before building (or merging) a fix, check online and the NRaas source that it isn't already fixed by a community mod_

Rodney 2026-11-01: "Check online too if those fixes exist already online. Before we fix something we need to be sure it's not already fixed."

**Why:** duplicating an existing community fix wastes work and can conflict (e.g. NRaas ErrorTrap already handles parts of the bake sale table: `DerefBakeSaleTable` clears `mSeller`, `CheckBakeSaleTable` refreshes demand).

**How to apply:** for every new fix (ours or a contributor's): (1) web search (EA forums, ModTheSims, Steam, NRaas, Sims 3 community fix lists, docs/01 and docs/24); (2) grep the local NRaas source (`game-copy/nraas-src`, read-only, cite never copy); (3) if a mod covers it, test our fix with that mod installed and say whether ours adds anything or conflicts. Log finds in docs/24 per `online-references`. Related: `prefer-own-fixes-over-s3pp`, `nraas-source-boundary`.

### throttles-judged-by-ms

_throttle and Mono-lane switches are judged by summed ms/s counters per arm, not hitches or it/s; small gains add up as a bundle_

Throttle switches (unseenbroadcast, unseenmotives, unseenenv, wakepark, wakepoll, ...) and all Mono/offload lanes are judged by ms/s of sim-thread work per arm from counters (script tick, hooked-call time, route ms/s, pose ms/s), and by their summed bundle gain; not by hitch counts, p99 or it/s.

**Why:** Rodney 2026-11-02: "The hitches/s should not be a measure for them since they give really small gains anyways but if we add them together, we can get better ms/s. They were not made for hitches like all of our mono lanes." it/s swings ±15-20% between runs and hides 1-5 ms/s gains.
**How to apply:** A/Bs for these lanes need per-arm ms/s counters (per-slice files); run a bundle arm (all on vs all off) plus per-switch arms; a switch ships when its ms/s gain is consistent across orders/worlds and correctness checks (stuck, needs) pass; hitches only as a no-regression guard. Related: `hitch-metrics-target` applies to hitch fixes, not these lanes.

### throttles-park-rule

_script throttles (unseenbroadcast/unseenmotives/unseenenv/wakepark/wakepoll) get one more fix+measure round, then are parked if no clean ms/s gain_

2026-11-02 (Rodney): the unseen script throttles get ONE more round: per-switch A/Bs (throttle-ms, BP+IP, judged by per-arm ms/s + routes/s) and, if one switch causes the extra routing (+10-14% routes/s with the bundle on), one cheap fix of that switch (e.g. unseenmotives catch-up interval / skip Sims near a need threshold) and a re-measure. If that round shows no clean, order-consistent ms/s gain, park the throttles (off, no further development).

**Why:** bundle A/Bs 11-02 were ~0 ms/s net (+8.5 / -9.9 by order), script time not reduced, routes/s up in both orders; gains in the lane come from U-A1, root-motion Mode 1, the unseen table instead.
**How to apply:** after the per-switch results, propose at most one fix; after its re-measure, decide park vs ship. Related: `throttles-judged-by-ms`.

2026-11-02 decision (Rodney): PARKED (off, no further development): unseenmotives (only ~2% of motive calls are unseen Sims), unseenbroadcast (skips many but cheap pulses, ~0 ms/s), unseenenv, wakepoll. wakepark: decided by its own per-switch A/B in throttle-ms (pose saving vs extra routes).
2026-11-02 final: wakepark per-switch BP -2.0 ms/s, IP -5.0 (route -14 / locomotion +11 swing = noise, script +1.5) -> no clear gain -> wakepark PARKED too. All five script throttles parked.

### compiler-static-measure

_Mono compiler work is judged statically, not by ms/s; no stop rules on small gains, they add up_

Mono compiler tasks are measured statically, not with ms/s or timing A/Bs. No ms/s stop rules (docs/207 §8.5 "under ~3 ms/s", docs/223 "S1 under ~5 ms/s"): the compiler keeps going.

**Why:** Rodney 2026-11-06: ms/s is subjective for this lane; individual gains are very small but add up.

**How to apply:** report static numbers per step (methods and IL compiled, exits, instructions per opcode vs the interpreter, coverage weighted by call counts). Correctness gates stay (verify mode, IL-hash guard, corpus, crash runs). Related: `throttles-judged-by-ms` does not apply to the compiler lane, only throttles and off-thread.

2026-11-07 (Rodney): per-method compiler checks live in the host: IL branch coverage bar (100% or listed reason), real-argument replay, old vs new bench x calls/s (modelled). Game = one `jit-batch` per batch before release, BP/IP/SV only; no per-method game runs.

2026-11-08 (Rodney): "we don't need to measure each gain but bundle them all together. The same class of tasks can be tested together if that makes sense." So: no per-piece census/bench/gain numbers; host correctness gates (corpus verify, replay) still per piece. Game: one bundle job set with all new compiler switches on vs off (BP/IP/SV), not per-switch arms; same-class pieces (e.g. all opcode templates, all compile-list additions) share one test pass. Per-switch arms only after a bundle regression (`timing-trim-1106`).

2026-11-08 (Rodney, approved): bundle risk is cut by capture + emulation: fresh game capture with the bundle's compile list, host replay of it with all switches on (0 mismatch gate), bisect failures offline per switch with the replay; coverage report lists compiled methods with no captured input = rare paths, and only those (plus timing/GC/thread effects) get targeted game tests. Goal: less game time, same quality.

### memory-gains-any-size

_Memory/address-space fixes (e.g. save Compaction) are worth building for any measurable gain; no percentage bar like the ms/s stop rules_

Rodney 2026-10-30, on the save-reload Compaction go rule (docs/204, was 60% go / 30% stop): "The 30% rule doesn't apply here. Even a 10% memory returned is a big gain for saves since it's memory. It means the player can keep playing until the maximum possible is reached and not just because of inefficient allocation."

**Why:** address space decides when Error 12 ends a session; any MB returned extends play toward the true limit.

**How to apply:** for memory/address-space work, go on any measurable gain (outside noise); stop only when nothing is returned or the cost exceeds the return. Speed (ms/s) work keeps its own stop rules. Related: `memory-goals-2026-10-26`, `flag-memory-ideas-no-error12`.

### offload-goal

_Long-term goal is moving work off the sim thread; offload steps OK with no gain or <=~2% loss if stable_

Rodney (2026-10-14): long-term goal = move everything that can leave the single sim-thread core to other cores, even when it gives no gain or costs ~1-2% today, so longer saves and more content scale. Major redesign, long-term track (PLAN.md Goal, docs/23 #17).

**Why:** the one busy core is the scaling limit; per-tick speedups alone can't fix long-save growth.

**How to apply:** judge offload changes by sim-thread ms/s moved off plus stability (no crashes, no new stuck Sims, same results), not iterations/s alone; don't reject one for a <=~2% loss. Over ~2% needs a win-back plan. Stability still gates releases (`bundle-testing`, `public-repo-publishing`).

2026-10-19 (Rodney): even ~20 ms saved per iteration is worth shipping; gains add up. Don't drop a stable offload step because its gain looks small next to the total; ship stable steps that save measurable sim time.

2026-10-30 (Rodney): throttles and offload complement each other: throttles only cover off-screen Sims; when the screen fills with visible Sims (busy venue, party, crowd in view), the off-thread work carries the load. So offload is judged mainly on crowded-visible scenes, not on average play, and tests for it need a crowd-in-view repro.

### measure-before-build

_After v0.1.5: measure the real limit first (sim-thread budget, route job phases), then a scoped breadth map, then build only targets with a measured gain path_

Rodney 2026-10-22: routing work was guessing because the real limit (the route worker's +0x918 hold, wait conserved per caller) was never measured; three builds (unseen throttle, RO fixes, cell A* cache) were dead ends a single measurement would have stopped.

**Why:** avoid chasing goals that are hard to verify statically.
**How to apply:** for every new perf design, state the measured ms/s it attacks, why that time can actually disappear (not just move to the next waiter), and a cheap probe/counter that confirms the gain before building. Measurements run at night on a quiet laptop; breadth map scoped to sim thread + route worker first, not the whole exe. Related: `release-v020-plan`, `noisy-machine`.

2026-10-23 (Rodney): plans follow the new test method: discover in natural play / story fuzzer, force the cause in a repro loop, fix + verify + loop A/B in minutes, moved-waits loop, release via release-check. Old fixed night pairs and natural-play A/Bs are superseded (PLAN.md 'PLAN RETARGETED').

### newest-design-first

_When a new, potentially better design exists for a feature, test it first; drop testing of older designs if the new one already shows big gains_

Rodney 2026-10-25: "if a new potentially better design is made for the same feature, we test that first and ignore prior designs if new one has big gains already. That way we don't waste time testing."

Context: hours of timing runs went to the original P6 (and P5c) while the docs/189 redesign was already built.

**Why:** testing a design about to be replaced wastes game time.
**How to apply:** when a redesign lands, reorder queues so its tests run first; pause or drop pending timing runs of the old design. Keep the old design only as the baseline arm a ladder needs. If the new design shows big gains, don't spend more runs on the old one; if it doesn't, the old-design data can still help find why. Correctness/crash runs of shared code still count. Related: `measurement-smoke-before-timing`, `validate-and-fix-over-ab`.

### light-key-logging-in-builds

_Every new build logs key stages, decisions, refusals and faults so failures are easy to locate; light, no per-frame/per-object spam_

Every build (s3 and Atlas) logs the key parts so a failure is easy to locate, without making the logging heavy (Rodney, 2026-11-26).

**Why:** without these lines a failed game job is slow to triage; heavy logging distorts the timing runs.

**How to apply:** put this in every build brief.
- One line per stage change, decision, refusal or fallback, with an area tag, a reason code and the ids involved.
- Always log errors and faults, with the step they happened in.
- Use counters plus a summary line or status output instead of per-frame or per-object lines.
- Rate-limit repeated lines.
- Put detailed tracing behind `Verbose=0`.
- A startup line gives the version, the switch values read back, and the shape-check result.
- The queue's logRequire and logForbid cover the key lines.

Related: `keep-crash-logging`, `measurement-tool-cost`, `bug-diag-lifecycle`.

### keep-crash-logging

_Crash hunts assume several causes; never remove earlier detectors/logging between rounds_

Rodney 2026-10-26 (crash S): "we assume there are multiple causes and we don't remove prior logging so if ever something new is a cause or if there are multiple causes, we catch them all."

**Why:** a fix for one cause can hide a second; dropped detectors lose the evidence.
**How to apply:** each triage round adds detectors on top of the previous ones (crash S: mono fault line, GcRootCheck root check + frame audit + descriptor watch + tail watch, GcThreadCheck, CrashForensics.Light, ArenaGuard counters); only cost problems (e.g. a watch stalling GC) justify making a detector cheaper, never removing it. Related: `crash-cause-before-fix`, `stop-tests-on-obvious-errors`.

### bug-diag-lifecycle

_Diagnostics for an open bug stay on in all our test runs; removed from release once fixed; if it won't repro, ship them in release for player reports after a static safety review only (no test runs of the diag itself)_

Rodney 2026-11-08 (DanceFloor dancefloorlistdiag): keep the bug's diagnostics on in other test runs so a natural hit elsewhere still names the culprit if the stress repro didn't. Once fixed, the diagnostic logging does not ship in the release. If it can't be reproduced, keep it in the release build so players can report the crash, but it must not slow the game or create memory issues.

**Why:** natural hits are rare (DanceFloor ~2 in 89 sessions); every hit without diagnostics is wasted.

**How to apply:** test ini/queues enable the diag switch by default while the bug is open. Release decision: fixed = diag off/removed from release ini; unreproduced = ship on after a static review only (Rodney 2026-11-08: no timing/soak runs to test the diagnostics, they cost too much time): read the code to confirm it is cheap on the hot path, buffers and log size are capped, no unbounded growth, nothing it does can throw or change game state; make it as safe as we can, plus a clear player log/report path. Related: `keep-crash-logging`, `stress-repro-until-break`, `player-report-loop`.

### no-leaks-in-new-builds

_Every new index/cache/map/subscriber list must be leak-free, size-counted and checked in its correctness queue_

Rodney 2026-11-23 (LC-5/LC-6/CP lanes): "make sure whatever we build doesn't have memory leaks."

**Why:** TS3W.exe is 32-bit (4 GB max); long sessions and big worlds (unbounded goal) turn small leaks into Error 12 / crashes.
**How to apply:** in every build prompt require: entries dropped on destroy / let-go, reset on world quit, travel and load, no strong refs to destroyed objects or Sims (ids or prune), size bounded by live objects; size + high-water counters; a queue check that size stays <= live and flat across travel/save-reload; selftests with destroy churn and repeated load/quit. Related: `memory-goals-2026-10-26`, `unbounded-plan-small-packages`.

### pause-cas-gating

_New periodic/event code must not do sim-state work while paused, in CAS, Buy/Build, Edit Town, load screens or main menu; tested per build_

Rodney 2026-11-23: "make sure we handle gaps with paused game or create a sim so that the state machine is not running when game is actually paused."

**Why:** per-frame tasks and native hooks keep firing while the sim is paused or in CAS/build mode; work there can change state the player expects frozen, or race EA's mode code.
**How to apply:** every build prompt: gate sliced passes, polls and sweeps on the shared paused/non-live helper; only deferred bookkeeping allowed (queue ids, drain after unpause); "skipped while paused" counters; queue step pausing ~60 s + CAS + Buy/Build with counters asserted flat and queued work drained after. Related: `no-gaps-exact-fixes`, `no-leaks-in-new-builds`.

**Exception 2026-12-07 (Rodney), for clouded page-in only:** "They should load in during a pause but only update the display when pause ends. That way we get work done when user pauses the game itself." During a player pause (game speed paused, not CAS, Build/Buy, Edit Town or menus), the sliced page-in (P1/P2) and the preload ring (P4) keep working, using the idle frame budget. The loaded lot stays hidden, with no footprint and no NPC use, until unpause; it is revealed in the first unpaused frame. Other sim-state work stays gated as before.

## 2. Decision records (64 entries, newest design wins where two disagree)

### atlas-requires-apex-modernization

_Boundless Atlas sits on top of Apex + Modernization; no fallback paths without them, a dependency gate instead_

Rodney 2026-11-26: "Atlas should sit on top of apex and modernization so it shouldn't have fallback."

**Why:** Atlas builds on both: Apex's 64-bit wrapper hosts the out-of-process region store, and Modernization supplies ts3native/ts3fixes (far-Sim FSM, `IsSimThread`, MemDiag). Fallback paths would double the design and test work.
**How to apply:**
- Atlas designs never include a no-Apex or no-Modernization fallback.
- At startup, a dependency gate checks versions. When the gate fails, Atlas stands down completely with a log line and a notice to the player; it never runs half-enabled.
- If the wrapper dies mid-session, paging stops and saves that would lose paged data are refused.
- The no-mod save rule still holds: the `.sims3` stays vanilla-loadable (see `no-mod-data-in-saves`).

Related: `large-worlds-enable-goal`, `wrapper-64bit-design-next`, `far-sim-state-machine-rc`.

- 2026-11-26: the Atlas installer turns ON Apex's restart host (`ts3wrap.exe`) and logs it; uninstall restores the old setting.
- The out-of-process store (Atlas docs/025): Rodney 11-26 says build it anyway, since even 30 MB saved counts (see `memory-gains-any-size`). It saves 1-30 MB, up to ~55 MB in bursts. The work moved out is page read, CRC, decode and page verification.

### big-saves-first

_Gains that matter are on big long-history saves (most players), not fresh BP saves; prioritize work that scales with save age_

Rodney 2026-10-31: "We don't mind BP gains for fresh saves. What matters is the big saves with long history and most players have that."
**Why:** the game is old; real players run long-history saves. Dalexlol's #108/#115: on a day-406 save script time per sim-minute is 35-60% higher, but autonomy search is NOT; growth is in SimUpdate, Lot.Simulate, object queries, inventory scans, NRaas code (+ makeover alarm busy-wait).
**How to apply:** rank work by gain on old saves: interpreter speed (call path, P1 compiler; mintcall-ab decides P1) and old-save growth targets (#115) above more autonomy coverage (go-live ships, then autonomy coverage stops). Report gains for an old save, not only BP/IP fresh saves; do NOT ask Dalexlol for his save (Rodney 10-31); instead, when his tasks are free, ask him to run our new builds on his own old save and report the numbers: in-load A/B (`--ab` switches, both arms in one load) so his noisy machine still gives valid on/off ratios, plus #108-style ms per sim-minute. Supersedes the "big-save test last" ordering in `mono-big-save-test-later`. Related: `release-focus-sidetracks-to-dalexlol`, `hitch-metrics-target`.

### born-paged-relaxed-saves

_Atlas born-paged far lots - Rodney chose to relax the \"save complete without Atlas\" rule for ALL saves (11-26)_

Decision 2026-11-26 (Rodney, after a plain explanation of born-paged): **"Relax for all saves."**

Any save, the main world's included, may hold skipped (born-paged) far lots as empty lots, with their contents kept in Atlas page files. A save loaded without Atlas then shows those far lots empty.

**Why:** with the old rule, born-paged gave about 0 s net per round trip. Every skipped lot had to be created before each save, and travel saves can't be refused (Atlas docs/035). Rodney chose the real load-time gain.

**How to apply:**
- Born-paged (docs/035 BP packages) is reopened. Skipped lots may be saved empty.
- This still holds: household lots, the active lot, and lots near household or selected Sims are never skipped. Unknown counts as household.
- Page files become save data that must survive. Carry them with Apex PR #159 (save companions) and the Atlas page-retention rules (docs/027 rule 6).
- NPC households on skipped lots, and EA story progression moving into "empty" lots, need explicit handling.
- Revisits need the save-stream rewrite tool.
- This replaces "complete without Atlas" only for born-paged lots. `no-mod-data-in-saves` still holds: no Atlas data goes inside `.sims3`.

Related: `far-sim-state-machine-rc`, `large-worlds-enable-goal`.

### carry-save-catchup-split

_Save without page-in (docs/418): LAZY chosen 12-11. Carry clouded lot records unchanged; catch up at the next page-in from EA's saved alarm times_

Rodney chose LAZY on 2026-12-11. It replaces his earlier split design (data edits at save plus sidecar creations, ~45-50 h).

The design: at a normal save, a clouded lot's cached records are carried through EA's writer unchanged. Only the per-save index fields are patched (docs/418 §9). Nothing is caught up at save. At the next page-in after a load, the lot catches up the whole gap. T0 is derived from EA's own saved alarm times or the page-out clock, using the deferred catch-up mechanism (feature/clouded-deferred-catchup-1211). With the mod off, the lot loads stale but valid: EA fires each overdue alarm once.

**Why:** ~17-18 h instead of ~45-50 h, it reuses the deferred catch-up work, it covers every lot (no "nothing due" limit), and it needs no plant or pumpkin native layout RE.

**How to apply:** the lane is feature/clouded-carry-save-1211. A lot with a missing or invalid cache falls back to page-in at save, then `save-retry-then-refuse`. Ids stay reserved while clouded (bugfix/clouded-saveload-reserve-ids-1211). Related: `no-mod-data-in-saves`, `catchup-plausible-not-exact`.

### catchup-plausible-not-exact

_Rodney 12-10: uncloud catch-up targets a realistic end state cheaply; no full replay, no exactness, not every item_

Rodney 2026-12-10, on the fishing-spot catch-up replaying every missed fire at page-in: "We don't need to catch up everything or even have exactness on the end state. What is important is that after catch-up the lot state ends up something realistic", and it must be performant.

**Why:** a clouded lot is unseen, so its history is invisible. Only the state at page-in shows. Exact replay costs time at page-in (hitches) for no visible gain.

**How to apply:**
- Catch-up designs compute a plausible end state directly: closed-form from the elapsed time, the current phase of cyclic timers, accumulators clamped to vanilla ranges, sampled stochastic refills. No per-fire replay.
- Skip items whose state is unobservable or corrects itself.
- Run inside the sliced page-in budget, or lazily on first observe.
- Tests check plausibility (vanilla ranges, no impossible combinations), not equality with vanilla.
- Exactness rules still hold for page-out/page-in itself (`exact-pagein-first`); this rule is only about time catch-up.
- Household lots never cloud, so they are unaffected (`household-exemptions-narrowed`).
- Same spirit as `far-sim-plausible-not-accurate`.

**Negative-state damping (Rodney 12-10):** catch-up must not propagate negative states too far. A lot that was on fire must not burn down at catch-up. If a negative state really existed at page-out (fire, broken, dirty, dead plant, spoiled food, a pest), keep it with modest leeway; never extrapolate it to extremes (destroyed lot, every object broken, all plants dead). Negative accumulators: damp or cap below the vanilla max. Self-resolving hazards (fire, flood): assume a plausible resolution happened (extinguished; scorch marks or a little damage at most). New negative events that began while clouded: rare, mild, capped.

**Burning lots (Rodney 12-10):** clouding a burning lot is ALLOWED, never refused or deferred for fire. Atlas must be able to page any lot out. Firefighters not arriving is fine, since clouded lots are unseen. At page-in, catch-up resolves the fire plausibly (kCloudedCatchUpFireDamp: extinguish, mild aftermath at most).

### clouded-load-in-modernization

_Rodney 2026-12-04: born-paged/clouded progressive lot loading moves into Modernization (any 2048 world); Atlas extends it; static inference of load gain is enough, no timing run_

Rodney 2026-12-04: "we don't need to time it, if it's inferred from static checks that it improves load time, that's enough. we can also implement it inside modernization too. that way, it's now part of modernization release, and it is just 'extended' on atlas release."

**Decision:**
- Clouded progressive world load becomes a Modernization feature for ordinary 2048 worlds. At world load, only the active and household lots (plus the ones EA's startup scripts require) load. Every other lot is born paged under fog and loads progressively per tick.
- Atlas extends the same code to slides and large worlds; it doesn't keep its own copy.
- The load-time gain may rest on static evidence. That's an explicit exception to `measure-before-build` and does not need a timing A/B. Correctness tests still apply.

**Widened 2026-12-04 (Rodney: "same for other speed ups we implemented, if they can be partly implemented in modernization, we implement them there and extend its logic in atlas"):** this applies to every Atlas speedup that works on ordinary worlds. Candidates include clouded budget/decode-ahead lot loading, the prefetch, the slack-budget background scheduler, the script-field registry and the route-around. The core goes into Modernization, and Atlas keeps only the large-world and slide extensions.

**Decided 2026-12-04 (Rodney, docs/370):**
- If the world file changed since the save, refill the paged lots from the current world file, the way EA treats a lot it has never seen.
- Vacant homes may load later, under fog. Real estate, move-in and Edit Town force them to load first.

**How to apply:**
- Port or share the Atlas parts: P1 paging, born-paged, loadA, fog stages, crossing gate and route-around (see `household-route-around-clouded-lots`).
- Ship it in Modernization behind a default-off switch until its correctness gates pass.
- `no-stopgap-refusals` applies to this paging code.
- This overrides `modernization-to-dalexlol-week-1127` for this feature only. Tell Rodney if Dalexlol's work overlaps it.

**Priority 2026-12-04 ~16:30 PHT (Rodney: "We fix clouded now priority it since this can come to modernization and get widely tested. That way, we get confidence in later designs and extensions of it"):** clouded load is the top build priority, ahead of the Atlas slide ladder. Its queues run first when ready, and the Atlas ladder fills the machine in between. Shipping it in Modernization gives wide player testing, which de-risks the Atlas extensions.

**Default ON once it works (Rodney 2026-12-04 ~23:30 PHT):** "After cloud and uncloud works as expected, we push it to origin and turn it on since it's now working." When both born clouding (rerun13 green) and re-cloud on demand (RC1 green) pass their correctness gates, merge them, push, publish via publish-public.ts, and set the switch default ON in ts3native.ini, verified-switches.json and the release defaults. Gates before ON:
- the round trip and save mid-fill come back `equal`;
- one more world beyond Sunset Valley is green (Bridgeport currently marks 0 lots, fix or explain);
- the unpinned world-query types are covered or proven harmless.

### clouded-sweep-and-rewind-1205

_Rodney 12-05: clouded tests move to one sweep job per world (cloud all, uncloud/re-cloud each lot, collect-all) and may use rewind with patched RTX Remix bridge + patched Apex on top of the player baseline_

On 2026-12-05 Rodney asked to save test time on clouded runs. He approved:
- **Per-world sweep repro:** one load per world. Born-cloud every lot, then uncloud each lot (census equal), re-cloud each lot, then the lane-specific checks. It records every lot's result as it goes (collect-all, crash-safe).
- **Replaces the per-lane queues after the merge round** (one build, all switches). Save-path tests and forced memory-tight tests stay as separate jobs.
- **Rewind:** allowed with the patched RTX Remix bridge and a patched Apex if needed, on top of his player baseline (Steam 1.67 + Apex 4.3.6 + his mods). The harness must restore the stock player Bin after the run (player-baseline.ts check/restore).

**Why:** about 61 jobs, each a fresh launch + load (about 4-5 min of overhead per job). The sweep brings that to about 20 loads.

**How to apply:** new clouded queues use the sweep plus rewind groups. Never leave the patched bridge in his game folder after a run.

Related: `player-setup-reset-1205`, `rewind-tool-first`, `use-rewind-always`, `load-unload-all-lots-goal`.

### clouded-visual-imposters

_Rodney 12-06: clouded lots draw their stored EA lot imposter (no clouds/fog for now); GIF recording off for now_

Rodney 2026-12-06: "We also decide to use lot imposters for clouding for now." Also: "Do not take gifs for now" (recordGif removed from queues).

The visual for a clouded lot is its stored EA lot imposter (docs/382), forced by a render-only veto at `0xAE6080` so a clouded lot never draws as active. No cloud or fog. The island-fog effect (`ep10HiddenIsland*`) is at most an optional page-in fade later, gated on EP10 because its textures may live there.

**Why:** imposters already load for every lot: ~0 MB and ~0 ms extra. `tools/imposter-count.ts` found 937 of 937 lots across 14 installed worlds with a stored imposter. Fog particles would cost per frame.

**How to apply:**
- Switch default off.
- Household lot, active lot, and a household Sim's destination are never vetoed.
- Compat check against S3SS `LotStreamingOptimizations` and Apex `LotLodStreaming`, which share the `0xC6C290`/`0xAC20E0` chain (docs/148 row 5).
- Add a clouded skip in ts3fixes `seasonimposter` if `RegenImposter` could bake an empty imposter.
- Boundless uses imposter paging, design only: `imposter-paging-boundless-design`. Related: `clouded-load-in-modernization`.

### clouding-cheap-native-static

_Rodney 12-08: clouding/unclouding must be cheap; native changes allowed for it; judge cost by static analysis (object counts, compares), no measurements_

Rodney 2026-12-08: "We allow native work to make it cheap." / "We need to do native changes for clouding so make sure it's cheap. No measurements. We settle with static analysis and just checking if objects are too many or compares are too many."

**Why:** script-side workarounds (e.g. the sliced re-cloud absorb walking ~12,700 outside objects every step, ~16 ms) cost stutter only because we avoided native hooks.

**How to apply:**
- Any clouding path that is O(world) per step, per tick or per lot, where native code could make it O(changed): build the native version. No stopgap.
- Judge cost statically: count the objects touched and the compares per step, per tick and per lot from the code. No timing runs and no M0 to prove it. The existing ms log lines stay as info only.
- Related: `closed-exe-not-a-limit`, `clouded-load-in-modernization`, `measure-before-build` (overridden for clouding cost).

**Update 12-08:** Rodney: "We build them all immediately for the performance fixes": every cost fix the audit (feature/clouding-cost-audit-1208) finds gets a build lane right away, without waiting.

**Update 12-08 (Rodney):** every native clouding cost change is guarded by the clouding switch itself (hooks inert when clouding is off). Each gets light cost log lines (counts, us) for later reading, but no dedicated timing runs: normal game tests measure it, noisy numbers are fine, rough estimates only. Static analysis showing an improvement is enough to build and ship.

**Update 12-08 (Rodney asked; agreed):** where static counts show >=10x fewer calls or visits, the only live check is that the new path ran (a hit-once log line or counter) plus the existing correctness checks (equal census/results). No cost numbers needed. Keep cost logs only where static is unsure: under 10x, or the new per-call work is itself big (index builds, ring scans).

**Update 12-08 (Rodney):** "build them all, do some tests on them to make sure they work in principle. Then merge them all and repin all tests." Flow: every cost lane gets built (no waiting on soft dependencies), then a short principle check per lane (selftests, plus one small game smoke that requires each lane hit line and census-equal), then one merger joins all lanes and repins every queue.

### compat-track

_Compatibility track (2026-10-29): compat-scan tool, all major routing mods statically checked with stand-down rules, top-100 mod matrix, public page_

Rodney 2026-10-29, after online criticism that the mod is not checked against other mods: build `tools/compat-scan.ts`, download every major routing mod and check it statically, and build a compatibility matrix of the top 100 non-routing mods; publish a compatibility page. Side work next to Mono + throttling (`mono-parked`, `throttle-priority`). Details: PLAN.md "Compatibility track".

Stand-down rule: whichever behaviour is better (measured, not assumed) stays on; the other stands down. Ours stands down by our own switch when their assembly/marker is present (logged, like Apex's ApexStandDown). Theirs stands down only by telling players how (compat page, compat-scan output, release notes); we never change their settings ourselves and never patch their code (Rodney 2026-10-29) (no-license NRaas/MTS code, `nraas-source-boundary`, `prefer-own-fixes-over-s3pp`).

**Why:** credibility with players; conflicts are a real risk because ts3fixes swaps method bodies other mods may also replace.

**How to apply:** mod downloads go to `game-copy/compat-mods/` (never committed), URL/version/license in docs/24 (`online-references`); MTS login downloads only through Rodney's Chrome.

2026-11-05 (Rodney): standing OK: whenever mod compatibility needs it, add harness behaviour checks and repros without asking. Page status moves to `in our test setup` only after an in-game PASS (queue compat-top).

### compositor-growth-goal

_2026-11-07 Rodney: stop ResourceCache compositor growth in process: bound it, reuse or recycle, release unused; static analysis first_

Rodney 2026-11-07, on the TXTC compositor growth (`0x033A1435`, `0x0341ACC9`, CAS SimBuilder `0x5E2C10`, issue #40): no move out of process. Keep growth bounded, reuse or recycle as much as possible, release what is no longer used. Static analysis first.

**Why:** steady EA ResourceCache growth, about 90% of entry growth; real gain roughly 30-70 MB per 35 min on Dalexlol's save, which adds up over long sessions.

Split, final 2026-11-07 ("Great about the split", after Dalexlol's #40 reply): we own the growth (`[CasTrim] Mode=3`, probes, CAS geometry and outfit map leads, `docs/539`); Dalexlol does the renderer side and runs the old-save check. This replaces the earlier "Dalexlol chases the rest".

**How to apply:** judge fixes by largest free block per `memory-goals-2026-10-26`. Household and visible Sims exempt per `household-exemptions-narrowed`. Dalexlol is also hunting the holder (see `dalexlol-tracks`), so check issue #40 before duplicating. Allocator-side work is Apex's area per `apex-radiance-coordination`.

### dalexlol-branch-keep-current

_2026-12-16 rule — Dalexlol's clouding test branch carries everything: far-Sim set, Redemptor fixes, all merged lanes; keep it current_

Rodney 2026-12-16: Dalexlol's test branch must include all our work — far-Sim set (he assumed it already did), latest Redemptor fixes (`redemptor/*` on the dev repo), every finished lane. "Merge all. Keep everything current."

Runs we ask him for: base game + EP/SP worlds only, never EA Store worlds (Rodney 12-16). Riverview is a Store world; drop it from his sweep lists.

**Why:** His runs are our main clouding evidence; a branch missing far-Sim gave a false gap (only 1 far-Sim+clouding run, FAIL).
**How to apply:** After each merge into the clouding integration branch, resync his branch (strip-list publish path) and say in the PR which sha/switch set it carries. Check far-Sim switches are ON in its shipped ini. Related: `redemptor-duet-builds`, `dalexlol-builds-far-sim`, `farsim-on-in-clouding-release`, `publish-strip-extra-leak-1213`.

### deterministic-harness-less-agents

_Rodney 12-12: make the test harness deterministic so agents have less to do with it; Fable plans, Opus builds, Fable reviews, then merge_

Rodney 2026-12-12: the harness should do its steps by script, the same way every time, so agents have less to do with it and harness failures go down further. Workflow Rodney asked for: a Fable agent plans the gaps, Opus agents implement, another Fable agent reviews the builds, then merge into the harness.

**Why:** that evening a refused queue was counted as done (chain.ts, exit 3), five queues in a row were hollow, and about ten agents ran out of context on landings, repins and gate preparation done by hand.

**How to apply:** for each harness change ask which manual agent step disappears. Extend existing tools, add no rules that only create agent work, and let scripts stop loudly with one next command when unsure. Related: `scripted-triage-fast-verify`, `token-discipline`, `prevent-flakes`.

### far-desc-store-decisions

_Atlas far-description store (docs/045) choices - inline load when paused, create minis, townies may move out, store in 64-bit host (Rodney 2026-11-27)_

Rodney 2026-11-27, on Atlas docs/045 §8 (far descriptions out of the Mono heap):
1. A lookup of a stored far Sim while paused, in CAS, build or mid-save loads it back inline. It only restores EA's object so the answer is vanilla; no sim time passes. The move-out itself stays gated.
2. Create EA's minis (cross-world records) for stored Sims and hook `MiniSimDescription.Find`.
3. Townie households may move out; service, role and special households stay resident.
4. The store lives in the 64-bit out-of-process host (docs/025) now, with the file store as fallback.
5. (Later, 11-27) Story progression's `Demographics.Collect`: precomputed shares per stored group (EA's own `Add` at eviction), added at Collect. Near-exact: float/clamp order may differ in the last bits; Rodney accepted that over loading everyone or pinning.

**Why:** vanilla-equal answers for household-facing code beat strict pause gating; the biggest heap saving with picks still over the full pool.

**How to apply:** far-desc builders follow these; `pause-cas-gating` still holds for moves. Related: `household-exemptions-narrowed`, `far-model-compute-everything`.

### far-model-compute-everything

_Far-object/far-Sim models: compute all far work (timers too, non-closed-form classes too); nothing left to tick or wake on its own, because it adds up on unbounded worlds_

Rodney 2026-11-23, on docs/331 far-object model: "we still compute those with timers instead of letting them go off on their own. For everything that doesn't compute, we compute them because they will eventually add up on unbounded worlds".

**Why:** any far work left live scales with world size and breaks the near-only cost goal (`large-worlds-enable-goal`).
**How to apply:** parked lots hold all timers and compute their effects (catch-up or seeded schedule); classes without a closed form get a seeded event-log model, materialised at promotion through EA's own code (Sim outcomes hand off to the far-Sim T3/T4 model). Exceptions only where impossible or unsafe, each with its reason and a later compute proposal. Household and unknown-scope rules unchanged (`household-exemptions-narrowed`).

### far-sim-plausible-not-accurate

_Far-Sim model only has to look like progress (states change over time); drift from EA is fine; gates check plausibility, not match rate_

Rodney 2026-12-05, after Dalexlol's FS-4 long runs (#795): far Sims do not need to match EA. They only need to "look like they are progressing": their states change over time. Drift from EA behavior is OK because players won't notice it.

**Why:** the player never sees EA's alternative timeline, only the Sim when it goes live (comes back into view).

**How to apply:** don't gate far-Sim stages (FS-5 and later) on match rates such as same lot %, place error or relationship drift against EA. Gate on plausibility instead:
- No impossible or visible-odd state at go-live, for example extreme needs, or a place that doesn't fit the time of day.
- States actually change over time.
- Features fire: visits must be above 0.
- Household counters stay at 0.

State on 12-05: we asked Dalexlol on #795 to build FX-1 as a ready (non-draft) PR, `[Far] Surface=0` default off, with in-game evidence. When it arrives, import it (evidence = it works in game; accuracy is not a gate); its goal is to replace our de-sim stubs. We own the plausibility checks.

Related: `dalexlol-builds-far-sim`, `far-model-compute-everything`, `far-sim-state-machine-rc`.

### far-sim-state-machine-rc

_Rodney 2026-11-26 - next RC = deterministic state machine for far Sims and objects, lazy instantiation, own large test world via CAW; full REA use, front-load Fable_

Rodney 2026-11-26 set the next release candidate's goals:
- **Deterministic state machine for far entities.** Far Sims and far objects (away from household Sims) get explicit, deterministic (seeded, replayable) state machines instead of EA's live loop. Household Sims and their surroundings stay vanilla (`household-exemptions-narrowed`).
- **Lazy instantiation.** Far objects (and far Sims where possible) are not instantiated until they come near the household. This saves memory and sim-thread time.
- **Our own large test world (WS-0).** We build it with the CAW tool installed on drive D (Create a World Tool folder). Analyze copies only. CAW is unparked as of today. This supersedes `no-large-world-tests-yet` once WS-0 exists.
- **Take full advantage of REA** for every claim.
- **Take full advantage of the Fable usage reset:** front-load Fable for design, REA mapping and hard code; Sonnet does the mechanical lanes.

**How to apply:** the plan doc (written by a Fable agent on 11-26, see docs/index.md "far sim state machine") is the source of truth. It reuses docs/324/331/332 packages. Related: `far-model-compute-everything`, `large-worlds-enable-goal`, `orchestrator-delegates`.

**Model policy (Rodney 11-26):** Opus and Sonnet are allowed, but Fable goes first for every task it can do, to make full use of each reset. REA itself needs no particular model; its lanes run on Fable because reading decompiled code is the hardest reasoning. Started 11-26, three REA lanes on Fable: CAW large world, far-Sim tick loop, lazy object instantiation. Each writes a doc plus a handoff in docs/handoffs/.
- Rodney 11-26: the initial waves spend Fable on tasks that really need it (REA, design, hard state-machine code). Mechanical work is not wave-1 filler. The "Boundless Atlas" name may appear in public docs.
- Rodney 11-26: the test world may be built from 4 downloaded MTS worlds (mostly flat), joined with stitched seams. Their files stay in game-copy/worlds/ and are never committed. A Fable agent is planning this in Atlas.
- ME-1 band rerun: Rodney said go (11-26) "when agents finish". When every agent is idle, hand it to a sub-agent: run tools/harness/queues/farmodel-bands-1123-m1123.json from the main checkout (~60 min game time, no build). Then run unseen-band-report.ts and nonsim-split-report.ts, update docs/322 §4 with measured edges, and keep the probe-out (the cleanup bug lost it last time). No new agents during the run.
- Handoff folder: the repo's existing one is docs/handoff/ (singular). Several 11-26 lanes wrote to docs/handoffs/. After the wave, a Sonnet chore moves them into docs/handoff/ and fixes docs/340 §11 and the references.
- Same post-wave Sonnet chore: docs/320 §7.6, docs/331 and docs/332 still say the side file sits "next to the save". Point them to docs/343 (outside the save folder, Rodney 11-26).
- Lazy-instantiation verdict (docs/344, 11-26):
  - Far Sims as SimDescription only: go, first (EA's own Destroy/Instantiate, household exempt).
  - Lazy objects: no-go on EA worlds. An object that was never created doesn't round-trip through a save (global script-state index), the managed half returns no memory, and the gain is ~22-50 MB per world. Only a default-off pilot on leaf decor in the WS-0 world.
  - Phases Z0-Z4.
- Rodney 11-26: "we are fine with a different save path". Far lots and objects may be paged out to files next to the .sims3, so lazy objects lower peak memory at save time too, which matters for 4096/8192 m worlds.
  - Home: Boundless Atlas (it changes the save format for big worlds). Builds on docs/320 §7.6 (<Save>.lw/), docs/343 (sidecar rules), docs/344 (the round-trip blocker: global script-state index 0x950280).
  - Rules still hold: never corrupt the .sims3; vanilla must still load; full save matrix (`save-change-test-matrix`).
  - Queued as the next Fable Atlas design package after the ME-1 band rerun.
- Post-wave triage items from ST-4/7a (docs/346):
  - `tools/harness/rewind-smoke.ts --self-check` fails at the native toy build step (selftest-all is not 0 FAIL).
  - Possible EA bug: a Sim's DeleteOnReset alarms survive a reset (I-614-1, 146 sites); fix-ea-bugs-too candidate.
  - The census script still lives in a scratchpad; promote it to tools/ with a self-test (ST-7b, Sonnet).
- Lesson (11-26): parallel doc lanes in the same checkout swept each other's staged files into their commits 3 times. Future briefs: commit with `git commit -m ... -- <own paths>` (pathspec commit; ignores other lanes' staged files), never a bare `git commit` after `git add`.
- CAW 4096 m test: Rodney 11-26 says an agent drives CAW (computer use, anthropic-skills:computer-use).
  - Order: after the ME-1 band rerun (the timing run needs a quiet machine).
  - Brief: use a copy of the CAW folder (not the D: install). Lift the size by PNG swap after the dialog, or by the 4-byte list edit in a copy of CAW.exe at file offset 0x16E70 (Atlas docs/005). Create 4096 m, save, close, reopen.
  - Record peak memory, errors and screenshots. Results go into Atlas docs/005 and a handoff.
- 11-26: Rodney OK `[Crash] HeapCall=1` default (log only); `HeapCallDump=0`.
- 11-26: CP-0 review found 12 lane commits ending `Claude-Session: ...` (harness attribution reminder). User rule wins: last line `Assisted with AI`, no session trailer. Every agent brief must say this explicitly.
- Post-wave Sonnet chores, added 11-26:
  - docs/346 §4.2, §4.3 and Q4 old totals: should be 92 global and 586 lot (docs/350 §1).
  - docs/index.md line 11 lost its backslashes (`ts3native\far\<key>`).
  - docs/351 handoff is in docs/handoffs/; move it with the others.
  - Triage: `kServiceLeave = true` in Instantiator.cs:370 against the header saying off; serviceleave restarts a live timeout after reset (docs/352 I-621-6).
- Lesson (11-26): agents share one session scratchpad, so FS lane ran another lane's mkqueue.cjs. Briefs: scratch files go in `<scratchpad>/<lane-name>/` only.
- FS-1..4 shadow open Qs, decided by orchestrator 11-26:
  - safe point: measure `noSafePoint` vs `goFar` first;
  - ini key to cover world load: yes, in the next native build;
  - story progression ON in the shadow queue (EA NPC life is the comparison).
- Game run order 11-26:
  1. P0 (Atlas)
  2. ME-1 band rerun
  3. chain-cp0-1126 (m1126b)
  4. farsim-shadow, after its merge
  5. M2a: `feature/m2a-lotpool-1126` @ 99f9c626d, worktree `<home>\IdeaProjects\s3m-m2a-lotpool-1126`, queue `m2a-lotpool-1126.json`
- The M2a runner agent itself runs `python -I tools/memory/ea-pool-census.py` at about minute 8 of each job (queue.ts has no timed hook) and saves the output into the job result folder.
- Ready to merge between game runs (they touch harness data):
  - `feature/farsim-shadow-1126` @ ee2beecce
  - `bugfix/sim-reset-alarms-1126` @ 723f326c7, with queue `sim-reset-alarms-correct-1126` (4 jobs, about 60 min; the live repro pays a repairman fee in-session)
- `farlight-farhold` and `simdesc-index` are still in fix or build.
- Merge-ready, add: `feature/farlight-farhold-1126` @ a1736fb17. Correctness queue: 11 jobs, about 150 min. Timing: ABBA, quiet machine.
  - It also changes queue.ts: agent pin check against builds.json, plus the `fixesReport` regex. Harness change, so merge between game runs.
- Merge all three ready branches in one window, then run their correctness queues after the CP-0 chain.
- simdesc-index @ cf472d671 (build c) is merge-ready while OFF.
  - ON gate: a ts3native `IsSimThread` internal call. The offload lanes run script code off the sim thread, so the worker-only test isn't enough.
  - Bundle IsSimThread into the next native build, with the farsim shadow world-load ini key, then repin.
- Band rerun fix: `bugfix/nonsim-lot-push-delta-1126` @ 03f3f5cdc (worktree .claude/worktrees/bugfix-nonsim-lot-push-delta-1126).
  - Cause: the `viewerpushdelta` path skipped `PushLots`.
  - Rerun queue: `farmodel-bands-1123-rerun1-1126.json` (m1126b + ts3fixes nslot1). Run it right after the CP-0 chain. Merge the branch in the next merge window.
- Game order now:
  1. CP-0 chain (running)
  2. bands rerun1
  3. merge window: farsim-shadow, sim-reset-alarms, farlight-farhold, simdesc-index, nonsim-lot-push, atlas-p0 once fixed
  4. their correctness queues
  5. M2a
  6. P0 on CAW worlds
  7. LC-4 timing, quiet machine
- 11-26 region design (Atlas docs/019):
  - Decision: split households across region worlds are ALLOWED. Sims left behind are frozen like EA travel.
  - Q7 (8 spread Sims, hard limit) is open; asked the design agent to compute it.
- atlas-p0 branch @ 6098f441b: review fixes done, merge-ready.
  - Queue `atlas-p0-caw-1126` has 3 jobs: cawflat (ready), thinu (ready), cawstitched (blocked on the CAW lots job).
  - Its `defaultIni` change affects all queues: it backs up Default.ini and reads the keys back.
- 11-26 seed-only far Sims (docs/361, option (a) go).
  - No-mod rule (Rodney): a world loaded without the mod puts Sims back in the main world, and relationships to far/seed-only Sims are removed if needed.
  - The .sims3 is always vanilla-safe by construction; region placement and stripped relationships live only in the sidecar.
  - S1 static check is running.
- 11-26 Rodney decisions:
  - Every Atlas world set has an EA-size main world (vanilla-loadable), and CAW tooling generates separate world files for the regions outside it. An edit-sync and repair-before-load design is running.
  - A left-behind household Sim in another region is FROZEN (no aging or needs) until fetched, and must stay exact.
- P1 probe fixed: Atlas 19fe1b9, s3m `feature/atlas-p1-probe-1126` @ df69bc94e, asi sha 338d1c0b….
  - Runs after the P0 merge (extraAsi).
  - Stage 4 after reload accepted.
  - Harness-only: hand saves are not blocked and the AtlasP1-SV save is left behind.
  - Heap core counts are not read yet: process-level memory lines only.
- 11-26 cell size, Rodney: "decide the best tradeoff" (512, 256 or 128).
  - Proposed: 128 m streaming cells for the near rings (D2/D3) and 512 m squares for the far rings (D0/D1). A lot belongs to the cell holding its centre.
  - The page-in-rate agent checks this against its numbers and updates docs/019.
- Native lane: `feature/native-simthread-heapcores-1126` @ ac7bee7f1 (ts3native 0.36.306-simhc1).
  - Contains IsSimThread, the main-heap reader (`[MemDiag] MainHeap=0`, export `ts3native_mainheap`) and the PortalFlagRefs chunk rebuild.
  - Queue `simhc-correct-1126`. Merge in the window; `agent.js` changed.
  - Decided: simdesc-index stays inert with an older asi. The Atlas probe reads the heap only at its "p1 mem" points, and the rate is revisited once `us=` is known.

**Deferred 2026-11-27 (Rodney: "We move that to next week after reset then"):** the first Atlas build ships without the far-sim state machine. Package 1 (design + census) is done: Atlas docs/060 on `design/far-state-machine-1127` @ `7071168`. Packages FM-2..FM-19 start next week, after the usage reset. Open question for Rodney before FM-2: the order of the 8 world-size-scaling rows (§9 Q3).

### farsim-on-in-clouding-release

_Rodney 2026-12-12 - far-Sim is turned ON in the clouding release (12-19); visitors, crowds, walkers are picked from far Sims_

Rodney 2026-12-12 (evening): "We turn on far sims. That's part of the release." The clouding release of 2026-12-19 ships with far-Sim ON. In 1212c it was still off (`kFarFirst=false`, `[Far] Surface=0`).

Same evening, on liveness: "We can just pick from the farsims that can go visit the camera or household."

Rodney 2026-12-13, after I asked to allow shipping without far Sims if unproven by Thursday: "We ship with far sim. Lenovo is testing it right now or if it isn't, we split the workload between workstations." So decided: do not propose dropping it again; if the Lenovo is not testing it, split the work over both laptops.

Rodney 2026-12-13: confirmed he allowed the Lenovo's waived gate for its far-Sim bug-finding run without saving (EA). Not stated for saving jobs, release evidence or folds; ask before widening it.

**Why:** residents of clouded homes must not disappear from the visible world; far-Sim holds them, and they go live out of sight when the household or camera would see them.

**How to apply:** build 1212d and later release candidates with the far-Sim set on, incl. liveness G1-G3; test it as the main case. Do not ship the fallback (homes with residents kept loaded) unless the far-Sim tests fail. Household, selected and unknown-scope Sims never become far Sims.

Related: `world-liveness-ratio`, `release-monday-1214`, `built-features-go-in-next-build`, `household-exemptions-narrowed`, `far-sim-plausible-not-accurate`.

### fix-bugs-along-the-way

_Rodney 2026-11-13 — fix bugs spotted in passing (queue rules, harness, docs), don't just note them_

Bugs found along the way get fixed, not just noted ("Fix bugs we see along the way", 2026-11-13, after an agent only noted a stray comma in a queue rule).

**Why:** noted-only bugs pile up and break later runs (e.g. startup-counter delta rules failed 4 queues).

**How to apply:** tell agents in every brief: test-setup/queue-json bugs fix directly (one commit each); tools/harness/*.ts only between queues (`no-harness-merge-during-runs`); code bugs go to a build lane with file:line. Report what was fixed.

### flag-memory-ideas-no-error12

_Before acting on any of Rodney's memory ideas, say plainly if it would not ease memory pressure (Error 12 = 32-bit address space), and why_

Rodney 2026-10-26: "Make it a rule, remind me if my ideas for memory doesn't help with memory pressure at all." Context: GC free-block decommit was built on his request, then stopped once it was clear it frees RAM only, not address space ("We only do things that help with error 12").

**Why:** Error 12 / memory crashes come from the 32-bit address space (largest free block, fragmentation), not physical RAM; ideas that only cut RAM, commit or working set waste build and test time.
**How to apply:** for every memory idea from Rodney, first check what it changes: address space reserved/freed, largest free block, fragmentation -> helps; RAM, commit, working set, paging only -> does not. If it does not help (or only marginally, or the effect is unknown), tell him before building, in one or two lines with the reason and, if one exists, the variant that would help. Related: `memory-goals-2026-10-26`.

### frozen-sliced-pageout

_12-09 Rodney: re-cloud page-out must freeze the lot AND stay sliced; design only, no build until he says_

Rodney 2026-12-09 ~20:10 PHT: exactness of page-out = freeze the lot before unload (nothing on it may change between census and last destroy), but keep slicing the page-out (docs/370 §114) to avoid hitches. Design now, NO build yet.

Agreed shape: far-Sim de-sims NPCs first (ends their interactions); cancel off-lot NPC users of lot objects; EA object reset of lot objects before the census (never household-used); alarm hold census..last slice; household/selected/unknown on or using the lot = lot waits. Dirty mark (household/selected entered or used, Build/Buy edit, household object placed; unknown = dirty) -> exact frozen path; clean lots -> reset to world file; later maybe last-save state if the save has readable per-lot chunks (RE open).

Design doc: docs/399-frozen-pageout.md on dev docs/frozen-pageout-design-1209 @fb1262be8 (ledger §753). Reset API `GameObject.SetObjectToReset()` (resets off-lot users too); 43/307 resets destroy objects, 5 re-arm alarms -> transient-state-only reset + exclusion list; save per-lot base = NO (script stream save-wide). Effort S1-S6 ~13-18 h agent build + ~1 h chain; native write split S7 5-8 h. 7 open decisions in doc (recommended first). Commit trailer has Claude-Session line (fix at merge, not force-push).
BP treedrop-b turned out NOT freeze-related (our double subtract).

**Why:** mid-slice activity changes object counts (spawngate-repro-sv-1207); freeze closes that class.
**How to apply:** design doc on docs/frozen-pageout-design-1209; ask Rodney before building. Related: `sim-blocked-unload-design`, `npc-homes-cloud-with-desim-stub`, `exact-pagein-first`, `far-sim-plausible-not-accurate`.

### generational-gc-1118

_11-18 Rodney: build a generational GC for TS3W's Mono/Boehm now; multi-agent with handoffs, Fable; hard problems = more RE, never route around_

Rodney 2026-11-18 ~20:10 PHT: "Implement the generational GC now. Build it with multiple agents with handoffs for large tasks that take many hours. Use Fable if necessary. Even if we encounter a difficult problem, don't go around it and just do more research on it or reverse engineering."

**Why:** GC is still a steady per-tick sim-thread cost (mark+stop 83% of gcgMs on BP, 11-18 smoke); Boehm already runs page-level mostly-generational via GetWriteWatch, but a real generational design could cut total GC work. docs/542 L3 had called precise/generational/moving "not feasible" — Rodney wants that re-examined, not accepted.

**How to apply:** handoff file probe-out/gengc-handoff-1118.md; doc docs/290-generational-gc.md. P0a (Boehm internals, Fable) + P0b (write-barrier store census, Fable) static first; then P1 design choice, P2+ builds behind `[GC] Generational=0`, exact (no game-result change), verify mode. No compiles 21:30-07:00 during timing chains. Don't park on difficulty: dig deeper (`mono-parked`, `offload-goal`, lane B mark helpers docs/287).

11-18 ~20:20 Rodney: "focus more on building and less testing for generational GC so we make full use of our remaining usage (66% now)". Research timeboxed to what the build needs; parallel build lanes from P0 briefs; tests = selftests + one correctness verify queue; timing later.

### generic-object-cloud-decisions

_Rodney's calls on docs/376 generic object clouding (store/CC/mod objects judged by behaviour); D2/D3 decided 12-05, D1/D4 still open_

docs/376 (12-05): the clouded mark judges each object by what it has registered (alarms, listeners, readers, static refs), not by which code library it comes from. This covers store objects, script CC and mods alike. Build lanes GC-1..GC-8.

Rodney's decisions, 2026-12-05:
- **D2:** broad "find all objects of type X" mod queries (NRaas has 41) keep missing clouded objects, as today. No page-in for them.
- **D3:** the GalleryShop midnight sale is caught up once when the lot loads back in, not loaded every midnight (random-equal, like the tomb treasure).
- **D1 (open):** he asked why we can't just disable alarms. Proposal: park every alarm while its lot is clouded and catch up at page-in; keep the lot loaded only when the alarm's callback touches things outside the lot.
- **D4, decided per scenario (12-05):**
  - **Urn on a clouded lot:** the ghost vanishes, the same as a ghost leaving anyway.
  - **NPC car on a clouded lot:** spawn a new car; when the NPC is off screen, remove both the NPC and the car.
  - **Opportunities:** don't offer ones that target a clouded lot.
  - **Wishes about clouded objects:** let them drop.
  - **NRaas lookups:** they keep missing clouded objects. When a lot loads in, NRaas's loop over it is spread across several ticks instead of one.
  - **Open (raised 12-05):** opportunities and wishes are household-facing, so check them against the household-untouched rule.

**General rule distilled from D2/D3/D4 (proposed 12-05, pending his OK): "clouded = away".** A clouded object counts as gone for now.
1. Readers get the game's own "not there" answer. Never load a lot in just to answer a reader.
2. Whatever depended on the object takes EA's existing fallback for a missing object (leave, respawn, drop, don't offer). No new behaviour is invented.
3. NPC leftovers a fallback creates (a spawned car, the NPC itself) are cleaned up once off screen.
4. Time on a clouded lot stands still: alarms are parked, then caught up once on return (random-equal).
5. When a lot does load back in, bulk readers (mods) walk it over several ticks, not one.
6. Holders, Rodney 12-05 (OK'd; replaces "pin"):
   - **Alarm:** try to end it cleanly (finish or cancel through EA's own path), then cloud.
   - **NPC Sim:** clear it safely (`sim-blocked-unload-design`).
   - **Household Sim holding a reference to a lot:** if the lot is near, hold it. If the lot is far and no plan goes there, "forget" the lot (drop the reference: the wish drops, the opportunity is not offered). A plan means a queued interaction, an accepted opportunity, a route or travel, a job or event at that lot. A planned lot is held or loaded in.
   - Rodney's additions (12-05): uncloud in time when a household Sim goes home, or does anything similar, so they never end up homeless. Uncloud when a household route or destination passes through the lot; this replaces route-around for household Sims only, NPCs still route around. Uncloud when the camera passes over or near the lot. If memory isn't tight, keep household-related lots loaded and forget them only under memory pressure.
   - Memory gate threshold, Rodney 12-05: largest free block of the address space below 320 MB (the same as Compaction's CpBigMB). Needs a new native op, so it works without Compaction enabled. The active household's home lot never clouds (this resolves the earlier contradiction).
   - This is an approved, narrow exception to the household-untouched rule: far and unplanned lots only.

12-05 evening, Rodney: "cover the remaining now and cloud them". The main session applied these defaults under the rule; he may override:
- Map tags with the object gone return EA's null.
- The home lot may unload when it is far and unplanned. The active household's home lot never clouds.
- Born-script saves record which lots really hold state.

Lanes started on branches off gaps/clouded-integ-1205b, all with counters from block 6000-6999:
- A: last held lots.
- B: re-cloud root causes.
- C: rabbit holes and NRaas.
- D: GC-9 alarms and catch-up.
- E: GC-10/12 household forget, NPC car, ghost.

Next wave: GC-11 (NRaas spread over ticks) and the scan reading DCCache.

Related: `random-equal-accepted`, `no-gaps-exact-fixes`, `load-unload-all-lots-goal`.

### holder-checklist-before-live-runs

_Rodney 2026-12-04: before each live slide/rebase/paging run, static analysis walks the position-holder checklist (physics, models, routes, footprints, statics, terrain, lots, ...) and preflight checks coverage_

Rodney 2026-12-04 ("We also do this too before each live run"): most real gaps found in live runs that night were a single position-holder kind that had been missed: one-way binade, unread statics, dropped column, objects straddling the window edge. Before each live run of slide, rebase or paging code:
1. Static analysis walks the Atlas holder checklist. For each kind (physics shapes, scene models, routes, footprints, script statics/fields, terrain tables, lots, world-lot trees, fog, …) it records: the writer, the shift/park code, the self-check, the live proof line, and the status.
2. Preflight checks that the pinned build logs each kind's proof line and that the queue requires it.
3. A holder kind with no coverage gets fixed (or gets an explicit "not in scope" note) before the run, not found in the run.

**Why:** a missed holder kind costs a full live run and a triage round. Static analysis finds them cheaper.

**How to apply:** this is part of every slide/rebase/paging queue arm. Related: `no-stopgap-refusals`, `measure-before-build`, `prevent-flakes`.

### houseboat-sailing-cloud-design

_Houseboat sailing clouding: we build it ourselves (12-11), target clouding release Thu 12-17; docs/394 §12 Q1-Q5 answered_

Design doc: docs/394-houseboat-sailing-cloud.md (dev feature/far-clouding-1208y-1211). Whole unit pages out; imposter moves along recorded waypoints (T3 native, no Apex change); arrival override + I-749-12 pairing; save hook.

History: 12-08 design only; 12-09 given to Dalexlol; **12-11 Rodney took it back — our agents build it, aim for clouding release Thu 12-17.**

**§12 answers (Rodney 12-11, all recommended):**
- Q1 save/household target mid-trip while seen: wait for dock (short cap), then snap to destination.
- Q2 hull: full detail.
- Q3 vanilla dock double-booking fix: its own EA-bug switch, default ON.
- Q4 docked visual first (§13 easy slice) — implied yes.
- Q5 far-sim T7 not built: own stand-in sail alarm with EA's odds until FX-1 lands.

**Design chosen 12-11 (Rodney): option B hybrid** — real hull stays live via keep row, deck + dock clouded, EA's autopilot sails/docks the hull, EA's per-frame link carries the deck imposter (prove with IP run H0 first); fallback C2 (deck page-in near camera). Stand-in object (C1) dropped. Helm sail entries: small ts3fixes entry on live hull pages in, waits ~5 s, hands to real helm (household/selected only). Double-booking fix also covers EA's player Move to Port (own EA-fix switch, ON).

**How to apply:** docked hbdock (§14) has never run live — prove it first (chain 28-hbdock); sailing tasks T0-T6, T8 ~10-14 builds + 7 runs. Household rules: `household-exemptions-narrowed`, `household-teleport-unseen-both-ends`, `no-mod-data-in-saves`. Related `clouded-visual-imposters`.

### imposter-paging-boundless-design

_Rodney 12-06: lot imposter paging is part of the boundless design; design now (Atlas doc), don't build yet_

Rodney 2026-12-06: "we add to design imposter paging for boundless, we design now but don't build it yet".

Background: EA lot imposters (s3 docs/382) cost ~0.33-0.41 MB each, with no pool or cap, and every rendered lot holds one. That's fine at 2048 m (~35 MB) and too much at 8192 m (~600 MB) or boundless. The plan is a view-ring resident set (cap ~150-300, ~50-120 MB) plus a shared cloud or tile picture beyond it.

**Why:** boundless memory has to stay bounded whatever the world size. Rodney's rule: clouds and visuals are shared assets, reused per lot, never a per-lot cost.

**How to apply:** design doc in the Atlas repo only. No build until clouding is green and Rodney says go. For 2048 worlds, clouded lots keep their stored imposter plus shared fog (docs/382 option c). Related: `clouded-load-in-modernization`, `large-worlds-enable-goal`, `atlas-parked-for-cloud-1205`.

### large-worlds-enable-goal

_Goal (Rodney 2026-11-22): make larger and unbounded (streamed) worlds possible; no bigger world shipped now; sidecar saves allowed_

Rodney 2026-11-22: "We do not do the increase of the world now. Our goal now is to make increase of the world or unbounded world possible. If it needs sidecar save files, we do them."

**Why:** enabling capability first (caps lifted, region streaming design), content later; performance items that scale with world size come first (docs/320 top 5).
**How to apply:** lane feature/large-worlds-1122 (caps in TS3W, synthetic world generator as test tool, streaming design in docs/320); sidecar save files are fine for region/unloaded state (`no-mod-data-in-saves` still holds: nothing inside .sims3). Household Sims are always simulated (`household-exemptions-narrowed`). Not an engine-size question but "can we implement it". OpenTS3 has no public plan for world size (check at contact, `opents3-timeline-contact`).

**Standing rule (Rodney 2026-11-22):** "our performance improvements now will have to take into account unbounded worlds" -> AGENTS.md Rules "Build for unbounded worlds" (no world-size constants, bounds read at use, region-keyed caches with invalidation, nearby-proportional work, sidecar state).

**Far-Sim model (Rodney 2026-11-22):** instead of plain caps for far NPCs, a deterministic seeded state machine (needs/schedule computed, snap on approach or visit; visitors and cars still real); stage 2 = far Sims as SimDescription only, re-instantiated through a spread queue with a per-frame budget. Design doc on feature/far-sim-model-1122, instantiation cost probe on feature/inst-probe-1122. Order: our own overflow fixes first (feature/unbounded-caps-1122, overflow audit feature/overflow-audit-1122).

**docs/324 decisions (Rodney 2026-11-22):** tiers 150/200/450 m (T3 ~300 m per world after calibration); NPC-NPC rel/skill/career drift by seed; override NRaas StoryProgression + Overwatch RecoverMissingSims at runtime (our guard/precedence, never copy NRaas code); duplicate-Sim builds guarded + verified; T2 ships as hand-off step even with no gain; T4 opt-in; model proposes visits too, EA-like, frequency falls with distance; hidden-Sim alarms wait until live; "looking" = Sim info, relationship panel, phone contacts, map selection.

**Scope (Rodney 2026-11-22, named 2026-11-23):** this repo = research + performance work that makes larger/unbounded worlds possible. Cap removal, streaming, the patched CAW (+ automated CAW test harness) and the world generator go to **Boundless Atlas** ("a mod and tools focusing on increasing the world size"): private repo the maintainer account/boundless-atlas (name may be public, Rodney 11-26), local ~/IdeaProjects/boundless-atlas (cf804eb). Baseline (Rodney 2026-11-23): Boundless Atlas tests on sims3-modernization builds + Apex Radiance; performance work larger worlds need goes to sims3-modernization; CAW bug fixes live in Boundless Atlas; it follows sims3-modernization standards. Push needs the personal token (repo-local credential helper set). No "Sims" in the repo name (EA trademark). Never use leaked EA source (CAW leak repo on GitHub); RE our own installed copy.

**Repo split, sharpened (Rodney 2026-11-26):** sims3-modernization takes only Sims 3 performance work. Boundless Atlas takes every CAW patch and every Sims 3 patch that isn't about performance. CAW RE docs live in Boundless Atlas; sims3-modernization keeps only the TS3W-side findings that matter for performance, plus a pointer to the Atlas doc.

### launcher-kits-via-github-ci

_Reporter test kits delivered through the Apex launcher, built by GitHub CI from kit/<issue#> branches as public prereleases; fix notices from issue labels; relay only maps login to issues_

Rodney 2026-12-02: kits should come from the launcher, not Discord, built "in ci and github as a branch" to avoid more infra; "It's fine for report kits to be public."

Design agreed (not built): branch `kit/<issue#>-<slug>` in the public sims3-modernization repo -> workflow `kit-build.yml` -> public prerelease `kit-<issue>-<n>` with zip + manifest.json (files, sha256, game edition/version, Apex version, switches ON, expiry) + ed25519 signature (key as Actions secret in an approval-gated environment; launcher pins the public key, refuses unsigned). Launcher (Apex PR, loinyx owns it), logged in: relay returns the player's report issue numbers -> GitHub Releases API -> install with backup/rollback, version gate, auto-remove on expiry or when the release contains the fix, "Send logs" tagged with kit id. Fix notices = issue labels `fix-in-kit` / `fix-in-experimental` / `fixed` + release milestone, read via public API with caching.

Rodney 12-02: "Kit should also be able to fix apex changes." Manifest gets an `apex` part: fork repo + ref/sha (e.g. a PR branch like bugfix/edit-mode-script-switch-1202) + base Apex release it sits on; kit-build.yml builds the asi from our fork on a hosted Windows runner (Apex build needs no EA files) and signs it with the rest. Launcher: while a kit with an Apex part is installed, hold Apex auto-update (InstallUpdatesOnPlay would overwrite the asi), show "test Apex build for report #N"; drop the kit and resume updates when an installed Apex release contains the PR's commit (or the PR is merged and released). Kit may carry Apex only, ours only, or both.

Design doc: docs/launcher-test-kits.md (uncommitted; sent to Rodney to forward to loinyx). Confirm = log-check counters reach `min` OR player presses "Works now" (no wait time); relay `POST /me/reports/<N>/feedback` -> `kit-works` / `kit-fails` label.
Rodney 12-02: "We build it after reset." Build our side (kit-build.yml, manifest+sign tool, self-hosted runner for kit branches, relay GET /me/reports + POST feedback) after the Thu 12-03 14:00 PHT reset; not before.

**Why:** no extra servers; kits public is fine (fixes are open source anyway); never private dev repo or Atlas.
**How to apply:** open items: ts3fixes build needs EA assemblies -> self-hosted runner on Alienware for our own kit-branch pushes only (never fork PRs) or reference stubs (check the no-EA-files rule); relay endpoint "my report issues" if missing; check relay-created issues carry no private player data; loinyx OK for Apex binaries in kits. Kit rules from `reporter-kits-fixes-only` still apply. Related: `send-logs-relay`, `player-fix-kit-before-pr`.

### layered-tile-pageout

_Rodney 2026-12-04: Atlas tile page-out is layered: far-Sim de-instantiates Sims, clouding pages out lots, then the tile pages only world-level holders; page-in is the reverse_

Rodney 2026-12-04 ~22:50 PHT: "If we can cloud and uncloud, that would simplify world page out right since we can cloud lots first then page out tiles when the tiles are now inactive? Same for far sims?" Then: "Record this to the design".

**Decision (Atlas design direction):** tile page-out runs in three layers.
1. **Sims → far-Sim state:** de-instantiate, with no routes, interactions or script references left in the tile.
2. **Lots → cloud:** re-cloud on demand (`recloud-on-demand`) pages lot objects into a page file. Only the lot shell stays.
3. **Tile:** pages only world-level holders: terrain tables, the road and sidewalk route graph, off-lot world objects (lamps, trees, fishing spots, spawners), effects, lot shells in the world-lot tree, fog.

Page-in runs the other way round: tile, then lots, then Sims.

**Why:** most holder kinds, and most of the risk, are lot objects and Sims. Clouding and far-Sim are built and tested on ordinary worlds in Modernization, with wide player testing (`clouded-load-in-modernization`). Atlas then only needs its own code for terrain, off-lot objects and lot shells.

**How to apply:**
- Order: save data-loss fix (docs/370 §19), then re-cloud on demand, then far-Sim (Dalexlol FX), then layered tile page-out.
- Until far-Sim lands, a tile pages out only when there are no Sims in it.
- A household or selected Sim in the tile or entering it keeps the tile active. Unknown counts as household.
- Off-lot world objects aren't covered by clouding, so they need their own holder handling (a "street cloud"). No refusal stopgaps (`no-stopgap-refusals`).
- Each layer keeps its own self-check and live proof line (`holder-checklist-before-live-runs`).
- Inferred design. Not proven in game yet.

### lenovo-owns-player-reports

_Player reports (esp. EA edition / Apex launch issues) are handed off to the Lenovo session; Alienware orchestrates and focuses on Atlas_

Rodney 2026-11-27, on the stuck-paused-after-Apex-load report: "We send this to lenovo agent since that has ea installed." Then: "We handoff to the lenovo agent everything about the report now. Make handoff clean though. That way alienware can orchestrate and focus on atlas."

**Why:** the Lenovo laptop has the EA edition (1.69) installed for repros; Alienware's lanes and game slot stay on Atlas.

**How to apply:** for a player report, do a quick intake only, then send Lenovo ("Modernization Lenovo" in ListAgents) one self-contained handoff:
- the report and its findings, marked verified or inferred;
- masked key log lines (Lenovo can't see Alienware files);
- the branches pushed to the fork;
- the next steps and the reply draft.

Exception, Rodney 2026-11-27 ("Elix crash is on steam."): Steam-edition reports stay on Alienware (Steam installed here); only EA-edition reports go to Lenovo. Check the log's `Game:` line first.

Stop the local report agents once the handoff is sent, and relay Lenovo's results to Rodney. Related: `player-report-loop`, `editions-steam-ea`, `orchestrator-delegates`.

### load-unload-all-lots-goal

_Rodney 2026-12-05 ~08:00 PHT goal: every lot on every world can be clouded (unloaded) and paged back in; hunt holders per world, fix each exactly instead of pinning_

Rodney 2026-12-05 ~08:00 PHT (/goal): "Same for other lots and worlds, find the holders. Goal is to be able to load and unload all lots." Earlier: "Find holders and fix it so we can cloud it" (Oasis Landing), and "Spin agents and static scans to find holders for all worlds".

**How to apply:**
- Every pin reason is a holder to remove: find what EA does with the lot while it's clouded, then fix it exactly with one of:
  - replay at page-in;
  - serve from the lot record or manifest;
  - keep single objects loaded (native per-object skip);
  - page in on demand (destination rule);
  - `UnloadDesim` for Sims (`sim-blocked-unload-design`).
- A pin stays only when nothing exact exists, with its reason logged.
- Master holder matrix: `docs/data/clouded-holders-matrix-1205.*`. Per-world holder tables: docs/370 §43–§48.
- Household Sims stay untouched (`household-exemptions-narrowed`). Whether a household's own home lot may unload while the household is away is Rodney's call; ask him before building it.
- Find all gaps statically before testing (`find-all-gaps-before-testing`).
- Related: `clouded-load-in-modernization`, `recloud-on-demand`, `npc-homes-cloud-with-desim-stub`.

**Rodney ~10:20 PHT:** "We cloud and uncloud tombs and festivals, dive sites, beach lots."
- These are no longer pins.
- Each gets an exact fix and supports both born-cloud and re-cloud.

### mod-conflict-tool-to-apex

_Mod-vs-mod conflict scanner (compat-scan --mod-vs-mod, no AI) gets PR'd to Apex Radiance when done_

Rodney 2026-11-19: build a deterministic mod conflict checker (CONFLICT = proven static overlaps; WARNING = two mods writing the same game area found by IL call scan, with "what could happen" text; INFO = in-mod descriptions, links printed not fetched). When done: "We PR the compatibility tool to Apex."

**Why:** players use Apex as their install/setup hub; conflict checks help every Apex user, not just ours.
**How to apply:** branch feature/mod-conflict-scan-1119; keep the scanner self-contained (ours-vs-mod part optional plug-in); after build + review open the PR on loinyx/Sims3-ApexRadiance via our fork, following their template (`fork-and-upstream-renderer`, `apex-radiance-coordination`). Port to their language if needed.

### mono-max-before-golive

_Do every Mono offload improvement (cut, overruns, more definitions) before the go-live dry run, so go-live is tested once; later Mono work = minor_

Rodney 2026-10-30: "We do as much as we can before the go-live dry run. That way we don't waste time testing the go-live over and over and we already did all we can possibly do for mono. If we still need to do more after that, then that will be just minor work."

**Why:** go-live runs are expensive (9-11 jobs, clean nights); testing it repeatedly per small improvement wastes time.

**How to apply:** order = cut cost rounds (mono-cost12/13, native/asm), overrun fix, more definitions (H11, tier-2 rows, docs/129 candidates where feasible), all proven in Mode R; only then docs/124 §14 go-live dry run. Don't schedule go-live early just because one gate passes. Related: `mono-parked`, `mono-big-save-test-later`.

2026-10-31 ~08:50 PHT (Rodney, reaffirmed after G7 + 2 golive-act jobs): stopped golive-act; coverage first (abort causes desirefn/row/rain ranked by scoring time lost, shared cuts, cost guard), go-live tested once at the end. "This will speed up development since we don't need to test go live many times." G7 dry PASS (over compared searches) and BP/IP acting PASS already banked.

2026-10-30 ~21:45 PHT (Rodney): Mono lands faster as a tight triage -> fix -> build -> test loop; stop other tests meanwhile. All non-Mono chains (deadrefs, eafixes, save cleanup, save-reload, compaction, D check, throttles, RecsUnlocked, unseen throttle A/B, SV fast-path pair, wake probe) are paused; they resume for the v0.2.5 freeze (Tue 11-03) or when the Mono loop waits on a build. Loop rule: one short BP job per round to triage fast, both worlds once it looks clean.

### moved-waits-loop

_fix loop for lock waits: small repro A/B, diff causes per arm, a cause that grows in the on arm = the wait moved; fix that next, repeat until the on arm is clean_

Rodney 2026-10-23: each fix gets a small forced-repro A/B; then check whether stutters follow it in the on arm (the wait moved to another lock taker). If so, fix that one too, in the same repro, and repeat. The loop is self-reinforcing until the real solution is found.

**Why:** single read-only fixes often only move the +0x918 wait to the next taker (docs/152, S2 alone, PlacementRO alone).
**How to apply:** read `hitch-ab --scenario` per-arm cause tables and the "moved waits" diff; every cause that grows in the on arm becomes the next target with that same repro as its test; combine fixes into one arm as they land. Related: `hitch-metrics-target`, `measure-before-build`.

### multi-window-decisions

_Atlas multi-window design (docs/049) - up to 5 household windows sized by memory; 6th split merge-else-switch; 512 m tier only under memory pressure (Rodney 2026-11-27)_

Rodney 2026-11-27, Atlas docs/049 (multi-window dynamic design):
- One live window per household location (pets, babies and toddlers count; unknown counts as household), at most 5. Sizes and render distance follow free memory; more splits mean smaller windows. 2048 m+ when everyone is together; the empty home keeps its lot resident, unrendered and fogged.
- Content is paged per 64 m square in circles around household Sims; terrain and routing stay on their own grids.
- **6th split:** merge the two nearest locations if the merged window fits in 2048 m, otherwise a world switch with EA's loading screen for the selected Sim's group.
- **512 m tier:** only under memory pressure; 1024 m normally. The trip-start wait (est. 4-35 s) is accepted then.
- Rabbit-hole Sims need only a small pocket, not a window.
- (Later 11-27) Only the camera window gets full detail; other locations are "sim-only" (keep sim data, drop render-only data). Cap raised to **8** locations; a 9th merges-else-switches.
- Shared EA RNG across windows accepted: vanilla odds, not draw-for-draw order (G-580).
- EA story progression runs in the household's slots; the far model computes the rest (G-579).

**Why:** memory-bounded play with several household places, never faking household results.

**How to apply:** MW packages follow these. Related: `long-route-household-window-decisions`, `household-exemptions-narrowed`, `large-worlds-enable-goal`.
- (11-27) Rebase window restore: roads and ponds outside the window are held in the sidecar and rebuilt on re-entry (G-622, was G-620). Test-only bypass of unmapped entries allowed under `StripProve=1` on generated test worlds only; entries leave the list only after a compare passes.

### npc-homes-cloud-with-desim-stub

_Rodney 2026-12-05 ~07:00 PHT: cloud NPC homes and lift the other far-Sim blockers now; de-instantiate non-household Sims on or heading to the lot (stub); far-Sim replaces the stub later_

Rodney 2026-12-05 ~07:00 PHT: "We cloud them and just de instantiate sims who are non households who wants to go to the lot or in the lot for now. Far sims will handle that later. Do the same for far sims blockers. We do a stub for now."

**Decision:**
- NPC homes can be born-clouded and re-clouded.
- Every mark or re-cloud rule that waits on far-Sim (NPC home, Sim on the lot, a Sim refers to the lot) uses a de-instantiation stub instead. It drops the non-household Sims on the lot or routing to it, and keeps each SimDescription and household.
- Dalexlol's far-Sim (FX) replaces the stub later.

**How to apply:**
- Household and selected Sims are never de-instantiated; unknown scope counts as household (`household-exemptions-narrowed`).
- A visible Sim never makes the lot wait (Rodney ~07:05 PHT): cancel its action, route it off-screen (reuse the walk-offscreen fix), de-instantiate it once unseen; the lot clouds at once. Ceiling: if it cannot leave the screen, use EA's own fade-out or leave path; never a pop in view (`seen-npc-2s-ceiling`, `unseen-sim-fallback`).
- A resident or visitor who later needs the lot (goes home, is picked up, is invited) pages the lot in before instantiating (the destination rule).
- Static audit first: every Household/SimDescription reference into lot objects (ownership, family inventory, assignments), replayed or paged in exactly.
- Behind a default-off switch, with the stub kept as a separate file so far-Sim can swap it out.
- Related: `layered-tile-pageout`, `recloud-on-demand`, `dalexlol-builds-far-sim`.

**Update 2026-12-07 (Rodney):** "check for open prs we can merge from dalexlol, including the farsims work and replace our stub with the farsim. the farsim should trigger first (de instantiate sim) before the lot is paged out. for other work of dalexlol, we merge them as necessary." So: import his open far-Sim PRs, and swap the de-instantiation stub for far-Sim on every unload path. Order on page-out: far-Sim takes the non-household Sims first (de-instantiate into the far model), and the lot pages out only after that. His other PRs are imported as needed, by the usual evidence rules (`contributor-merge-evidence-only`, `contributor-merge-only-if-on`).

### online-references

_everything useful found online (projects, formats, tools, threads) goes into docs/24-community-re-projects.md so features start from existing work_

Rodney 2026-10-24: "Add whatever we find online for our references. That way we lessen the time to develop features."

**Why:** reuse community findings (formats, tools, prior RE) instead of rediscovering them.
**How to apply:** after any web/GitHub search that turns up something usable, add a row (URL, what, activity/license, use for us, verified/reported) to docs/24 (section "Added <date>" or the project's own section) in the same session; respect licenses (no license = reference only, never copy code). Related: `apex-radiance-coordination`.

### progressive-routing-load

_Rodney 2026-12-04: design progressive routing load: household/active lot + view routing first, other route regions in rings after; measure cost first; aims at load time and fewer Atlas route holders_

Rodney 2026-12-04 ~23:05 PHT: "Same for routing, can we also design it so routing in lot gets loaded first? And other routes outside the in view gets loaded after? Maybe we can get more time there and also reduce atlas tasks?"

**Decision:** design progressive routing load, the same pattern as `street-cloud` and lot cloud.
- Load order: household, active and view routing first, then route regions in rings from near to far.
- Build off-thread where possible. Writes into EA's routing world stay on the sim thread.
- Household or selected Sim (unknown counts as household): force-load the target region synchronously before planning, so the result equals vanilla.
- NPCs: a short wait or route-around (`household-route-around-clouded-lots`).

**Why:** possible load-time gain (not measured), and Atlas could page route holders per tile instead of shifting them (`layered-tile-pageout`).

**How to apply:**
- Step 1 is static RE plus the load cost, written in docs/373 (branch `feature/progressive-routing-1204`). Add a load-profile phase if routing isn't measured yet.
- Go/no-go on the measured cost (`measure-before-build`). If the gain is small (< ~0.5 s), it's only worth building for Atlas and memory.

### project-skills

_harness scripts get thin project skills in the repo (.claude/skills/<name>/SKILL.md), loaded when a session starts in the project_

Rodney 2026-10-24: convert the harness tools into small md skills backed by the scripts; "they should live within the project and can be loaded when we start in the project."

**Why:** routine tasks (status, run verdicts, release wrap-up, agent merges, night runs) should be one command, not AI reading logs; agents find them too.
**How to apply:** `.claude/skills/<name>/SKILL.md` in the repo (tracked; .claude/worktrees and settings.local.json stay ignored): short description = when to use, the exact script command, safety steps (dry run, --yes only after OK, junction check). Scripts stay the source of truth. Planned: ts3-status, ts3-run-verdict, ts3-release-wrapup, ts3-agent-merge, ts3-night-run (write them once the scripts pass their self-checks). Checks the queue runs itself (build verification, noisy rerun, save hashes, activity) are code, not skills. Related: `online-references`.

### rabbithole-cloud-via-farsim

_Rabbit-hole lots (city hall, school, work) re-cloud by far-simming the non-household Sims inside; any household Sim inside keeps the lot_

Decided 2026-12-11 by Rodney: rabbit holes may be re-clouded when every Sim inside is non-household. Far-sim them first (Lane C far career step continues their day), then cloud. A household, selected or unknown-scope Sim inside keeps the lot. Rabbit-hole state that can't be carried keeps the lot (never cut).

Update 2026-12-11: full re-cloud destroys the rabbit hole and breaks careers (docs/370 §201, verified), so Rodney chose PARTIAL re-cloud: native keeps the rabbit-hole object and its jigs live and pages out the rest of the lot. No double shift pay.

**Why:** rabbit holes were missing from the re-cloud keep list; Rodney prefers far-sim over a blanket keep.

**How to apply:** lane feature/clouded-rabbithole-1211 (off Lane C), switch `[Clouded] RabbitHoleCloud` default OFF until live PASS. Related: `household-exemptions-narrowed`, `far-sim-plausible-not-accurate`, `world-liveness-ratio`.

### random-equal-accepted

_12-05 Rodney accepts random-equal treasure rolls (tomb treasure, B1, lever 3c); empty lots never cloud and are left out of lot counts_

On 2026-12-05 Rodney accepted random-equal rolls for clouded lots: tomb treasure, B1 and lever 3c. A re-rolled result with the same odds is fine, so the treasure-roll tomb pins get lifted.

He also set two rules for reporting what's left to cloud:
- Empty lots are never clouded. Leave them out of every count.
- Report what's "actually left" without the lots an active lane is already working on.

Venue types that the offline scan can't read (Sunset Valley and Riverview, record v32, `venue?`): pull them from existing logs if possible; otherwise cloud the lots without knowing the type (the venue lever loads any community lot back in before EA reads it). No extra harness work or game runs just to get the types.

**Why:** he wants the real remaining work, not raw matrix totals.

**How to apply:** when reporting cloud progress, give the total without empty lots, then what's cloudable, then what's in progress (with the lane), then what's left with no owner.

Related: `load-unload-all-lots-goal`, `clouded-load-in-modernization`.

### rc-chains-after-contributor-prs

_RC verification chains start only after qualifying Dalexlol PRs are merged into the RC merge branch_

Before preparing a release candidate for full verification, check Dalexlol's open PRs and merge the ones that qualify. Start the RC chains (release verify, the Lenovo EA half) only after that merge.

**Why:** Rodney 2026-11-24. A PR merged after the RC verify would change the build and force a second full verify.

**How to apply:** for each RC, run the ts3-contributor-pr check, import the qualifying PRs per `contributor-merge-only-if-on`, then rebuild the set, push it for Lenovo, and only then start the chain.

### recloud-distance-configurable

_Rodney 12-12: 370 m re-cloud distance configurable, default kept; clouding's real goal is Boundless Atlas, for now every lot must cloud and uncloud safely_

Rodney 2026-12-12: the distance to household Sims for automatic re-clouding (370 m) should be configurable. Clouding fewer lots in small worlds because of the distance is fine.

**Why:** the actual goal of clouding is the large worlds of Boundless Atlas. For the 12-19 release, what counts is that all lots we want to cloud can be clouded and unclouded safely, not the memory gain in small worlds.

**How to apply:** judge clouding tests by safety (identity after out/in cycles, save and reload), with memory numbers as information only. Do not lower the default to gain memory in EA worlds. Related: `load-unload-all-lots-goal`, `large-worlds-enable-goal`, `built-features-go-in-next-build`.

### recloud-on-demand

_Rodney 2026-12-04: clouded load also re-clouds (pages out) an already loaded lot on demand; built after the save data-loss fix; reuses Atlas P1 page-out_

Rodney 2026-12-04 ~22:40 PHT: "Another thing we implement is if a lot is already unclouded, we can cloud it on demand."

**Decision:** clouded load gets the reverse direction too. A loaded lot can be paged back out under fog, for example when memory is tight, when the household is far away, or when a test or tool asks for it. Its content goes to a page file, and it pages back in on approach, just like a born-clouded lot.

**How to apply:**
- Build it only after the save data-loss fix passes (docs/370 §19, rerun 12). Re-clouded lots hit the same save path and must come back exact.
- Reuse the Atlas P1 page-out code; don't build a second copy (`clouded-load-in-modernization`).
- A re-clouded lot keeps its current state, not the world file, so its page file is save data (`born-paged-relaxed-saves`). Nothing goes inside `.sims3` (`no-mod-data-in-saves`).
- Never re-cloud:
  - household lots, the active lot, or lots near household or selected Sims (unknown counts as household);
  - lots with Sims, objects in use, or open interactions.
- No refusal stopgaps (`no-stopgap-refusals`): handle every holder kind (`holder-checklist-before-live-runs`).
- Ships behind a default-off switch until the round trip (re-cloud, then page in, census equal) and save/reload both pass.

**Save rule (Rodney 2026-12-04 ~23:55 PHT, D3):** page in before save. Before EA writes the save, every re-clouded lot that differs from the world file is paged back in, so the save is complete without the mod. Lots unchanged since the world file may stay clouded (born manifest rule). NPC homes are never re-clouded until far-Sim exists.

### review-prs-after-build

_After Apex feature building finishes, Fable static-review every PR we opened (Apex + DXVK/Remix/bridge) for perf, races, deadlocks; add tests loinyx can run_

Rodney 2026-11-17: once the current build lanes finish (not before), run a static-analysis review with Fable on every PR we made for Apex's new features and on related repos (DXVK fork, RTX Remix / bridge upstream branches). Look for performance problems, race conditions, deadlocks, lock order, thread-affinity mistakes, leaks, broken fallbacks. Fix findings on the PR branch and add tests (offline harness checks, runner jobs) so Apex/loinyx can verify on their side; summarize in a PR comment.

**Why:** the PRs were built fast (dev speed first); a careful review pass catches concurrency/perf bugs before loinyx relies on them.
**How to apply:** one Fable agent per PR, after the lane that builds it reports done; queue in scratchpad wp-pending.md as GATED X-REVIEW. Related: `apex-dev-speed-first`, `fork-and-upstream-renderer`.

### rewind-tool-first

_Rodney 2026-11-15 - rewind tool is top priority; triage-fix cycle until it rewinds in game, then PR to origin + Apex at once; Mono rest/re-baseline wait_

Rodney (2026-11-15 ~23:00 PHT): "We focus on releasing rewind tool first so we put it on triage fix cycle till we're done. Then pr to origin and to apex immediately. We use that to test future runs. The goal here is to speed up our testing and fixes by making the tool first."

**Why:** rewind (snapshot + rewind of TS3W.exe with the patched RTX Remix bridge) cuts repro and test cycles; every later run benefits.
**How to apply:**
- Game slots go to the 5 rewind jobs (rewind-smoke-1115 bp-rewind-plan/plan-probe/strict, rewind-bridge-1115 bp-rewind-bridge-plan/apply, Bin state apex-rewind) until done. Mono rest and the re-baseline are parked (probe-out/queue/chain-night-rebaseline-norewind-rr2-1115.sh.parked).
- Cycle: run -> read refusals/fails at once -> fix agent (tool: tools/harness/rewind; bridge: Apex feature/bridge-rewind) -> merge into feature/rewind-1115 -> rebuild -> rerun via a copy of probe-out/queue/chain-rewind-rerun2-1115.sh (bridge pair hashes updated).
- Done = real snapshot + rewind verified equal in game on the patched bridge, game plays on, 2 clean runs. Then at once: PR feature/rewind-1115 to origin (our repo) and the draft PR to loinyx/Sims3-ApexRadiance (body tools/harness/rewind/bridge-patch/PR-BODY.md) — Rodney's go given.
- Bridge-only, never plain DXVK (`dxvk-best-effort`). Related: `bridge-64bit-apex-owns`, `decisions-1115-mono`.
- 2026-11-16 04:31 PHT: DONE. Clean runs = chain-rewind-rerun12/13-1115 (5/5 PASS each, 2 exact rewinds per apply job, ~0.5 s restore). Bridge pair Apex 956d61c (d3d9 9b834944…, NvRemixBridge 7b2d7a77…). PRs (origin publish + Apex draft) handed to a merger agent. Next: unpark Mono rest/jitfault/re-baseline (.parked script), make future runs use rewind. ai-pause-pct = 90 set 11-16 (Rodney "Rerun now" past the 80% guard).
- 11-15: no firewall rule for tests (Rodney: "Skip firewall. We just use offline mode"); network isolation = ts3native `[Rewind] Offline=1` in test/rewind queues. tools/harness/net-block.ts stays unused.

### routing-memory-out-of-process

_Routing clone memory plan (2026-10-25): slim only big gains first, then move the slim clone into a helper process_

**PARKED 2026-10-25 evening:** P6 stopped (no measured gain, docs/189 §17), P5/P6 ship off, so no clone is built in releases; slimming + move-out only matter if routesnap comes back.

Rodney 2026-10-25: "We do some slimming efforts but only for big gains. After that, we focus on moving the memory out. That way our slim memory can easily move since it's smaller."

The P5/P6 routing clone costs ~200 MB of the largest free block (docs/66 §7). Order:
1. Slimming: only items with a big measured/estimated gain (docs/66 §7 plan A1-A5); skip small ones.
2. Then move the slimmed clone + its A* jobs out of process: 32-bit helper loading TS3W.exe as a library (monohost pattern, docs/119), fed by the P5 replay record stream over a shared-memory ring, host calls over IPC, fallback to the game's planner on helper failure.
Door answers move into the helper too (Rodney 2026-10-25): native answers there, IPC to the sim only as fallback for doors the helper can't answer.
EA's own routing data stays in process (sim thread reads it every tick).

**Why:** frees address space in the 32-bit game; a smaller clone is easier to move.
**How to apply:** don't spend effort on small slimming wins; size slimming choices by how they ease the move-out. Related: `release-v020-plan`, `offload-goal`.

### save-offprocess-no-pagein

_12-11 Rodney: goal of carry-save + far-Sim save = save clouded lots and Sims off process, never page them in, so game memory stays low while saving (Error 12, Boundless Atlas)_

Rodney 2026-12-11: "The goal here is to move saving the lots and sims off process and never page them in so our memory stays low while saving."

Same night: "The helper would be the ts3wrapper" (ts3wrap.exe, Apex's 64-bit host; see `ts3wrap-store-atlas-work` and `wrapper-64bit-design-next`: 12-09 he put the ts3wrap memory store in Atlas, Apex owns ts3wrap).

Then: "Can we do it in process for now?" So build it in process first (stream one lot at a time), ts3wrap later.

**Why:** saving is where the 32-bit game runs out of address space (Error 12); Boundless Atlas makes worlds bigger, so a save that pages everything in cannot work.

**How to apply:** judge every save design by: lots paged in during a save = 0, Sims built = 0, extra game-process memory during a save. Speed is secondary. A fallback that pages lots in or makes many Sims at once misses the goal, so its share must go to about zero. Safety rules stand: `no-mod-data-in-saves`, `save-retry-then-refuse`, `save-change-test-matrix`. Related: `save-sims-without-building`, `carry-save-catchup-split`, `unbounded-plan-small-packages`.

### save-sims-without-building

_12-11 Rodney: write far-held (Sim-less) NPCs into the save without instantiating them; note all risks and solve each_

Rodney 2026-12-11, after being told it is the fastest but hardest way and that a mistake could damage saves: "Do it. Note the risks and solve all possible risks."

**Why:** the desimsave fix (make every Sim we removed before each save, bugfix/desimsave-1211) may slow saves; a save with a Sim-less NPC loses that NPC in the world (found in code 12-11, clouding build only).

Later the same night: "Finish the carry save and the far sim save. We need them for Boundless atlas later to prevent error 12". So memory during saves is the point, not only speed; don't stop it because the time gain is small. Chosen design (docs/1004, feature/direct-sim-save-1211): save one EA alarm per NPC that calls SendSimHome.

NPC carried items (12-11): "Ok family inventory then": real items stay in the NPC's family inventory while held and in the save, never as our own data; when the Sim is remade, move its items back and remove only EA's freshly granted starter copies.

**How to apply:** build it as the direct-write path, behind a switch, with the desimsave build-the-Sims path kept as the fallback. Keep a risk register with a solution and a test per risk. Saves must still load fully without our mod (`no-mod-data-in-saves`), household Sims untouched, retry then refuse (`save-retry-then-refuse`), save matrix (`save-change-test-matrix`). Related: `carry-save-catchup-split`, `npc-homes-cloud-with-desim-stub`.

### save-target-guard-scope

_Save/Sim target guards apply only to current tasks; saves of prior releases may be deleted on purpose_

The guards that refuse tests with missing saves, lots or Sims apply only to the tasks in hand: queues being started or armed now, and repros or queues a branch changes. Old, archived or finished queues never fail a gate, selftest or audit because their save is gone.

**Why:** Rodney, 2026-12-19: saves of prior releases may have been wiped to keep storage from bloating.

**How to apply:** Don't restore or remake old saves to satisfy a check. Inventory and repro conversion cover only saves and repros that current work uses. Branch feature/save-target-preflight-1219, docs/1037. Related: `night-loop-1219`

### saveload-cloud-decisions

_Rodney 12-08: save-load born clouding — NPC homes stay loaded for now; cloud list valid only for its exact save_

Rodney 2026-12-08 decided save-load born clouding (feature/saveload-born-cloud-1208, docs/370 §10.2, switches `[Clouded] SaveLoad` / `cloudedsaveload`, default OFF):
- NPC homes are NOT deferred on save load until far-Sim takeover is wired (`npc-homes-cloud-with-desim-stub`).
- The cloud list only applies to the exact save it was written with. Older saves of the same game load vanilla (all lots).
- Old bugfix/clouded-saveload-1204 deleted; tip kept as tag archive/clouded-saveload-1204.

**How to apply:** don't add NPC-home deferral or older-save matching to this lane without Rodney reopening it. Related: `no-mod-data-in-saves`, `clouded-load-in-modernization`.

### seasons-player-settings-change

_12-10 rule - clouding/catch-up/re-cloud season logic must handle players changing enabled seasons (and lengths) mid-game in Options_

2026-12-10 Rodney: players can change which seasons are enabled (and season length) in the game settings during play. All season-aware code (CbSeasonRecloud, catch-up across a season boundary, season jump, far-sim season effects, generic catch-up Plant/Decay families) must read the live season settings at use time, never a cached list from world load, and handle: a season disabled while lots are clouded, a season enabled, length changed, and a jump that skips disabled seasons.

Generalized 12-10: same rule for EVERY player-configurable game option our catch-up/far-sim/clouding code touches (aging on/off + lifespan, story progression toggles, weather types, moon phase/supernatural, free will, celebrity, ghosts, fertility, EP settings, and mod settings like NRaas): read live at use time, respect current value, handle mid-game change.

**Why:** a clouded lot paged in after a settings change could get a season that no longer exists (or miss one), giving wrong weather/plant/decay state or errors.

**How to apply:** every season lane gets a static check for cached season lists + a repro that changes season settings mid-game (approved test tooling, `test-tooling-autonomy`); see `catchup-plausible-not-exact`, `clouding-all-on-1210`.

### shortcut-verification

_How to verify each new teleport/trip shortcut: short live check with enough tries, no A/B or full profile, switch world if it doesn't fire_

Each new teleport (trip shortcut) type is verified with a short live check, not a full profile or an A/B run: `tools/harness/verify-shortcut.ts --name <type>` (x3, at most ~5 min, passes once it fired enough times with no stuck teleported Sim). It must actually be seen working before moving on: if the shortcut doesn't fire enough on the current save or world, try another world or lot until it does.

**Why:** Rodney, 2026-10-12: the first shortcut (go-home) was proven by a full profile, with 0 stuck Sims and loop checks in place, so further types only need empirical proof that they work ("we don't need A/B comparison for that anymore"), and long runs slow development.

**How to apply:** after building a shortcut type, restart, load a save where that trip happens, run verify-shortcut; on too few tries switch save/world (e.g. Bridgeport, Sunset Valley); only stop when it passes. Full profiles are for measuring overall gains later, not per type. See `stop-tests-on-obvious-errors`.

### sim-blocked-unload-design

_Rodney 2026-12-05 ~07:15 PHT: general design for every unload (lot cloud, re-cloud, street cloud, tile page-out, Atlas paging): non-household Sims never make it wait; cancel, walk off-screen, de-instantiate_

Rodney 2026-12-05 ~07:15 PHT: "Make this the design for all clouding and other unloading plans for atlas preparation, if sims are causing it to wait to unload, we do it that way."

**Design rule:**
- Applies to every unload or page-out path: born clouding, re-cloud, street cloud, layered tile page-out, Atlas paging and anything later.
- When non-household Sims block the unload (on the area, routing to it, or referring to it), the unload does not wait.
- Unseen Sim: de-instantiate it right away, keeping its SimDescription and household.
- Seen Sim:
  - cancel its action (EA's cancel path);
  - route it off-screen (reuse the walk-offscreen fix);
  - de-instantiate it once it is unseen.
  - Ceiling: if it can't leave the screen, use EA's own fade-out or leave path. Never pop a Sim in view.
- The area unloads at once.
- Destination rule: before such a Sim instantiates for the area or routes into it, the area pages in.
- This is a stub until far-Sim (Dalexlol FX) replaces it with real far-state. Keep it in one shared module that every unload path calls, so the swap happens in one place.

**How to apply:**
- Household and selected Sims are never touched; unknown scope counts as household (`household-exemptions-narrowed`).
- Default-off switch; self-test plus mutation per path.
- Record it in docs/370 (clouded), docs/372 (street cloud), and Atlas docs/071 (layered tile page-out).
- Related: `npc-homes-cloud-with-desim-stub`, `layered-tile-pageout`, `street-cloud`, `recloud-on-demand`.

### sliced-pagein-travel-window

_Rodney 12-07: page-in is sliced over ticks with the lot frozen; it uses a household Sim's travel time (no load all at once) and predictively preloads lots near the household_

Rodney 2026-12-07:
- "we need to be able to freeze them and mark them unusable even on multiple ticks until the whole lot has loaded"
- "If household sims goes there, it would still take time to get there right? We need to load between those times. Not at once. If they are near the lots anyways, we should predictively preload lots near our household anyways."

**Why:** big lots take too long to page in during one tick (hitch). Travel time and proximity give a window to spread the work.

**How to apply:**
- **Page-in:** sliced across ticks. The lot is held in a loading state: objects hidden, with no footprint and not interactable; spawn gate shut; switched on together in one tick at the end.
- **Household destination:** start the page-in when the route or interaction to that lot is known (route plan or queue time), and pace the per-tick budget from the ETA so it's done before arrival. Finish everything at once only as a last-resort fallback, if the Sim arrives early.
- **Predictive preload:** lots near household Sims (and the camera or active lot) page in sliced in the background, with hysteresis so lots don't thrash between in and out.
- Household results must stay equal to vanilla (`household-exemptions-narrowed`).
- Related: `cloud-all-lot-sizes`, `progressive-routing-load`, `household-route-around-clouded-lots`, `recloud-on-demand`.

**P4 decisions 2026-12-07 (Rodney, on feature/preload-ring-1207):** keep the preload ring OUTSIDE the born scan's 250 m instant page-in radius: it starts at 250+60 m (camera 250+80 m) and releases at 250+120 m, with a 120 s hold. Cloud caps per `[Clouded] Level`: light 45, normal 30, aggressive 15, off 0 (light = 45 is new, accepted).

### story-mod-farsim-compat-1207

_Rodney 12-07: online census of every story-progression-like mod (Tumblr, Nexus, MTS, GitHub); fix far-Sim and clouding on OUR side for compatibility_

Rodney 2026-12-07: "We do online census for them in tumbler, nexus, mts, github and find them all. And we fix our mod farsims and clouding for compatibility." "Them" means mods that work like NRaas StoryProgression: population, aging, move-in, story and NPC automation.

**How to apply:**
- Discovery is code-driven (search, then a mod list file), over Tumblr, Nexus, MTS and GitHub, with downloads only from public pages into an isolated scratch folder.
- Scan with the far-Sim compat scanner (feature/farsim-mod-compat-1207). Fixes go into our far-Sim and clouding code (shims, null-CreatedSim handling, on-demand page-in), not into their mods. Upstream PRs only where a mod has its own bug (`other-mod-bugs-upstream-pr`).
- Read and cite only, never copy (`nraas-source-boundary`). Never change Rodney's installed mods (`mod-audit-report-only`).
- Household Sims stay untouched.

Related: `dalexlol-builds-far-sim`, `compat-track`, `npc-homes-cloud-with-desim-stub`.

**Downloads, 12-07 (Rodney):** "for nexus and mts, we download via claude in chrome, <private domain> account." Nexus and MTS downloads (and MTS search, which needs a login) go through Claude in Chrome, using the <private domain> account already logged in there. Never type credentials. If it isn't logged in, stop and ask Rodney.

### stream-heavy-only

_Large-world memory - stream/page only what holds lots of memory; hard-to-stream cheap things stay instantiated_

Rodney 2026-11-26: "not to stream everything, we only need to stream most of it and not use too much memory. if something is too difficult to stream and it won't cost too much memory, we instantiate those instead. only focus on streaming large memory".

**Why:** full streaming of everything hits hard blockers (the save round-trip, global script index 0x950280, references) for little gain. The goal is to stay under the 32-bit 4 GB ceiling, not to reach zero residency.
**How to apply:**
- Rank each memory consumer by MB saved against streaming difficulty. Stream or page only the heavy rows needed to fit 4096/8192 m with a margin; leave cheap-but-hard ones resident.
- Applies to Atlas docs/007 (paged lots), docs/008 B6, docs/344 lazy instantiation, and docs/340 rows.
- Budget-table doc: agent 11-26.

Related: `large-worlds-enable-goal`, `far-sim-state-machine-rc`, `memory-gains-any-size`.

- 2026-11-26: Rodney rejected the sparse 8192 m proposal (Atlas docs/011: content budget of 2-3 towns, "filled 8192 dropped as goal"). **A filled 8192 m world (16 towns) stays a goal.** Research the path: out of process, region split, file-mapping windows, deeper streaming. Filled 4096 m targets: imposter cap and far Sims as description only.

### street-cloud

_Rodney 2026-12-04: build street cloud now: off-lot world objects (trees, shrubs, gems, spawners) load and unload progressively like lot cloud; view first, rings near to far, footprints first_

Rodney 2026-12-04 ~22:55 PHT: "Do Street cloud now and all tasks necessary to implement it. Same design as lot cloud, load nearest view first, and those offscreen gets loaded from nearest to farthest in a ring, off thread if possible, with the footprint existing first to avoid wrong routes. Or if footprint cant be loaded first for off screen, we load objects first before any sim gets loaded so routes can be correct."

**Decision:** street cloud ships in Modernization as layer 2b of the layered tile page-out (`layered-tile-pageout`, Atlas docs/071). Atlas then only needs terrain, the road route graph, lot shells, water, effects and fog.

**Design:**
- Load the camera view first, then rings from nearest to farthest.
- Off the sim thread: only decoding and prefetch. Object creation stays on the sim thread, sliced by a budget. (Inferred; to verify.)
- A footprint must exist before its object. If that's not possible: objects with a footprint load before any route is planned, and objects without one are deferred freely.
- Save goes through the lot-cloud save fix (docs/370 §19). Spawner and collectible state is saved exactly in the sidecar.
- Household rule: no unloaded object in a household or selected Sim's view or route. Unknown counts as household.

**How to apply:** step 1 is static RE + census + `docs/372-street-cloud.md` (branch `feature/street-cloud-1204`). Then the build packages, behind a default-off switch, with `no-stopgap-refusals` and `holder-checklist-before-live-runs`. Related: `clouded-load-in-modernization`, `recloud-on-demand`.

### stress-over-soaks-memory

_Memory work uses targeted stress tests (create/delete cycles, saturation) instead of long CC soaks_

Rodney 2026-10-26: "Drop both soaks. We focus on stress testing instead. They are more reliable in finding where the stress comes from." (the 45-min 1k/2k CC soaks were dropped before running).

**Why:** per-operation stress cycles with memory marks attribute growth to a cause; long natural soaks mix many causes.
**How to apply:** for memory/CC questions, design stress repros (place/delete, wear, Build/Buy cycles, lot cycles, travel/load cycles) with mem_mark per cycle; don't propose long natural soaks for memory unless Rodney asks. Related: `memory-goals-2026-10-26`.

### terrain-only-target

_Rodney 2026-12-05 ~08:20 PHT: a clouded lot must leave only basic terrain for Atlas; no kept objects. Build skip-without-create (not create-then-destroy); readers get answers from records or proxies_

Rodney 2026-12-05 ~08:20 PHT: "Wait and only build the skip-without-create version for rabbit hole. The goal was to have only basic terrain left for atlas to work on."

**Decision:**
- Option B. The per-object keep (`gaps/rh-roleskip-1205`: create every object, then destroy the ones we don't keep) is not armed and not extended (vehicles, shells).
- Build a native skip-without-create: a skipped object record is never instantiated. EA's missing-content record skip is the first lead.

**How to apply:**
- Target state of a clouded lot: terrain only, with no objects loaded, not even rabbit holes, role givers, vehicles or shells.
- Code that reads those objects (careers finding their rabbit hole, staff spawns, household car lookups, wish and shell checks) gets its answer from the lot record or manifest, or from a light non-object proxy. Failing that, the lot pages in early enough that the answer is exact.
- Keeping objects loaded is only an interim step, not the design.
- Related: `load-unload-all-lots-goal`, `stream-heavy-only`, `layered-tile-pageout`, `sim-blocked-unload-design`.

**Update (Rodney ~08:30 PHT):** "Arm the keep as it is, extend it to vehicles and shells, and look at EA's missing-content skip path for a real load-time gain. Same goal as above: be able to load and unload all objects in the world at will while keeping saves safe. This will make streaming possible and safe later."
- The keep comes back as a step on the way: armed, and extended to vehicles and shells.
- Skip-without-create and reader proxies stay the end state.
- Goal: load and unload any object in the world at will, with saves always safe. This is the foundation for streaming.

**Correction (Rodney ~08:35 PHT):** "I was wrong in understanding that. We don't arm it as it is. We unload them."
- The 08:30 update about the keep is withdrawn: the keep is not armed and not extended.
- Vehicles, parking spaces, shells and rabbit holes are unloaded with the rest of the lot.
- What stays from 08:30: load and unload any object at will, saves always safe, the streaming foundation, and work on the EA skip path.

**Save rule (Rodney ~09:15 PHT, S4 option A):** an opt-in switch pages every lot that is out back in before each save, then clouds them again after it. A save made with the switch on loads complete without the mod. It costs page-in time on every save. Copying the world-file bytes into the save is rejected: it isn't exact (docs/370 §53.1).

**Rabbit holes (Rodney ~09:25 PHT):** "Fix rabbit hole interactions and jobs so that they come in or get attached after a lot loads. We find the interfaces for all of them so we catch every scenario easier."
- Rabbit-hole lots may stay clouded during live mode, not only during world load.
- Every reader (jobs, school, careers going to work, shopping, rabbit-hole interactions, job lists, events) is caught at the interface or base-class level.
- Each reader then either waits and attaches after the lot loads, or triggers the page-in first.
- Rodney ~09:30 PHT: "Same for clouding, we make sure they keep their jobs and uncloud those lots as necessary if a visible sim needs to go to those lots. Sims wait until a lot gets unclouded if they really need to get to the job."
  - Re-cloud of a rabbit-hole lot keeps every job and school binding.
  - A seen Sim heading there pages the lot in.
  - A Sim that must get there (commute) waits until the lot is loaded; its job is never failed or penalized for our wait.
  - Pages in ahead of the commute, so the wait is normally 0.

**Object identity (Rodney ~10:00 PHT, "Do it"):** use stable IDs plus one central reattach list.
- Page-in recreates each object with its old `ObjectGuid` through EA's own save-load ID path, so every ID-based reference resolves again (saves, `GetObject(guid)`, lists).
- Direct in-memory references are released at page-out and reattached at page-in, in one central module driven by the holder catalogue.
- A new holder gets a catalogue entry, not its own reattach code.
- This is the base for Atlas object paging and streaming.

**Household job/school lots (Rodney ~10:10 PHT):** these may cloud too. They stay loaded or page in only while a household Sim is there or travelling there; page-in happens ahead of the commute, so the Sim leaves on time.
- While the lot is clouded, the ~50 per-frame readers of the job building get guarded answers. Household results must stay vanilla-equal.
- Non-household Sims: their job lots may cloud at any time (job held, de-sim stub).

**Born cemeteries (Rodney ~11:00 PHT, option B):** "do option b, for the risk, we find them and fix the gaps ourselves, we can always re-attach relationships later when we load the cemetery anyways."
- Urns on born lots are never created.
- Their dead-Sim `SimDescription`s are read from the urn records at world load.
- Relationships are re-attached when the cemetery pages in.
- We find and fix the gaps ourselves; the urn pin goes at mark too.
- **Ghosts (Rodney ~11:10 PHT):**
  - An urn's non-household ghost that is out no longer blocks the page-out.
  - Unseen ghost (even on the household home lot): cancel its ghostly actions, de-instantiate it via `UnloadDesim`, keep the description, then cloud the urn.
  - Seen ghost: wait until it is unseen; never pop it in view.
  - Household ghosts and household-scope urns stay untouched.

**Map tags and the mod-robust proxy pattern (Rodney ~11:25 PHT, "build C now"):** optimize for robustness against external mods; complexity is fine. Map tags use this pattern, and it is the preferred base for every other proxy:
- keep EA's own types, no new classes visible to mods;
- hold the stable ID, not the object;
- known EA readers are served from the record;
- any unknown caller (mods, unlisted code) triggers a synchronous page-in first, then gets the real object;
- log unknown callers by assembly name;
- reattach via the central list.

**Random state (Rodney ~12:10 PHT):** "We don't need to match exact for randoms. As long as they load unload with almost the same state or looks the same visually."
- Random-equal (EA's own draws and distribution, not vanilla's exact RNG sequence) is accepted for clouded objects. Applies to tomb treasure, spawner catch-up, vacation spawners, lever 3c served cost and B1.
- Deterministic state must still match exactly. Household-controlled outcomes stay vanilla-equal.
- No RNG-sequence matching work is needed.

### throttle-priority

_Throttling work is co-priority with Mono after the reset (2026-10-29): gain sim-thread ms/s in the next release, then move memory out of process_

Rodney 2026-10-29: throttling work is prioritized next to Mono (`mono-parked`). Goal: a measurable sim-thread ms/s gain in the next release. That gain opens the next path: moving memory out of process (docs/194 routing helper, docs/08; `routing-memory-out-of-process`).

Candidates: `[UnseenThrottle]` (docs/143, phase 1 built, queue `unseen-throttle-ab.json` not run), ts3fixes `unseenbroadcast` / `unseenenv` / `unseenmotives` (docs/144, queue `unseen-script-throttle-ab.json` not run, `unseenprobe` first), docs/129 candidates cheaper to throttle in place.

**Why:** the ms/s saved on the sim thread is the budget the out-of-process helper's per-job cost (+30-150 us) and later offloads spend.

**How to apply:** judge by ms/s (sim-budget report, docs/160) plus hitch metrics (`hitch-metrics-target`); everything outside Mono + throttling is side work.

### ts3wrap-store-atlas-work

_Rodney 12-09: out-of-process (ts3wrap/Apex OOP helper) memory store is NOT built in Modernization; it is Atlas work (far-Sim store off process)_

Rodney 2026-12-09, after the heap audit showed that in the current sets (Lots=none) none of our route heaps exist and only the far-Sim descriptions could move out: "We don't build it now. It should be atlas work to off process it."

**Why:** the only real client is the far-Sim description store, which grows with big worlds and Atlas; Modernization gains too little today.

**How to apply:** don't build the store or the ts3wrap/Apex OOP plugin for Modernization. The draft design doc 397 (worktree docs-ts3wrap-memory-store-1209, uncommitted; scratchpad ts3wrap-memory-store.md) moves to the Atlas repo as design input next to Atlas docs/025 + docs/045 (they already designed the host + far-desc store). It is not sent to Dalexlol unless Rodney asks. Its doc-397/ledger-747 reservations can be released. Facts worth keeping: ts3wrap.exe is AMD64 but not TS3W's parent (started by the Apex plugin with the game pid); Apex 4.3.5 ships an OOP helper (Local\ApexOopHelper-<pid>, 8x256 KB slots, ApexOop_Call; one timeout disables every Apex service). Related: `atlas-parked-for-cloud-1205`, `wrapper-64bit-design-next`.

### weatherstone-cloud-anyway

_12-11 Rodney - cloud the WeatherStone lot anyway; reject docs/924 \"keep it pinned\" recommendation_

2026-12-11: Lenovo's WeatherStone RE doc (dev branch docs/weatherstone-re-1211, docs/924) recommended pinning the WeatherStone lot forever and dropping our bind/pair code. Rodney chose "Cloud it anyway" (goal: cloud ALL lots, `load-unload-all-lots-goal`).

Mechanism chosen same day: keep the stone loaded in place via a keep row (docs/413), cloud the rest of the lot; no move, no proxy.

**Why:** the all-lots goal outranks a 1-lot-per-world exception; risk is to be designed away, not accepted.

**How to apply:** keep the WeatherStone bind/pair work; design clouding of that lot against docs/924's listed hazards (weather control, Seasons state) with household-exact behaviour; never treat "pin it" as the final answer for any lot class without asking Rodney.

### world-liveness-ratio

_Clouding and far-sim must keep the world as lively as vanilla (visitors, walkers, venue crowds): same ratio, not exact_

Rodney's requirement, 2026-12-11: far-simming the Sims on clouded lots must not make the world look empty. Sims must still visit the household, walk between lots, and fill venues and streets. It doesn't need to be exact, but the liveness ratio has to match vanilla.

2026-12-12: Rodney made this part of the goal for the clouding release (12-19) and for all our other builds too (throttles, offloads, far-Sim): liveness stays close to vanilla, and we must be able to show how we determine that. Same evening, scope narrowed by Rodney: "The liveness issue is only what the household sees or the camera sees." So judge visible signs (Sims near the camera, visitors and walkers the household meets, crowds where the household or camera is); the total number of live Sims in town is information, not a pass limit, and unseen NPCs may stay without a body as long as the visible world does not thin out. Later the same evening, on the pass limit: "11 to 14h is too much. Since it can vary, we just need at least some sims visible that players don't notice it." So no statistical proof of 90%: a short vanilla-vs-ours check that places which are busy in vanilla are not empty or noticeably thin with our build. "For festivals or events, of course we need more sims": festivals, parties and similar events need a real crowd (about what vanilla gets), not just a few visible Sims.

**Why:** the world looking empty is a visible regression the player notices, even if the simulation is correct.

**How to apply:**
- Every far-sim or clouding change keeps far or de-instantiated Sims eligible for EA's visit, walkby and venue pickers, going live at the edge (unseen) when picked.
- Measure liveness in game, ON vs OFF: visible NPCs near the camera, visitor arrivals at the household per sim-day, and venue occupancy.
- A change that blocks visits, such as holding taken visitors at their home, needs a liveness check first.

Related: `far-sim-plausible-not-accurate`, `golive-unseen-only-redesign`, `npc-homes-cloud-with-desim-stub`.
