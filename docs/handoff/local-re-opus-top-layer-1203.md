# Plan: local-model RE with an Opus top layer (start after the Thu 12-03 14:00 PHT reset)

Rodney 2026-12-01: lower Opus cost for reverse engineering while keeping correctness. A local Qwen model writes first-pass names and summaries for many small functions; Opus writes only the top layer of context and reviews what the model flags. Planned for the reset after 12-03; nothing here starts before it.

## Inputs (already there)

- **Pilot:**
  - Branch `feature/local-re-pilot-1201`, worktree `s3m-local-re-1201`.
  - Tools `tools/local-re/{prep,run,validate,score}.ts` and `models.json` (`--model auto` by VRAM).
  - Ghidra `tools/ghidra/PacketExport.java` and `CallGraphExport.java`.
  - Pilot doc: `docs/<n>-local-re-pilot.md`, written by the pilot. Fill in its number.
  - Unmerged until the pilot is reviewed.
- **Pilot data** (`probe-out/local-re/`, ignored):
  - 410 packets and the 200-function answer key `truth.json`;
  - baseline results `results-alienware.jsonl` (qwen3:30b-a3b Q4_K_M, RTX 3070 8 GB, ~47 s/fn);
  - arm B (breadth-first context from existing data, no new Opus work) and `context-map.json`.
- **Context sources:**
  - `tools/ghidra/symbols/ts3w-1.67.symbols.csv` (~13.6k names), `ts3w-1.67.mainthread.csv`;
  - 121 class briefs in `probe-out/local-re/briefs/` (318 KB);
  - docs/04 (verified) and docs/51 (ledger).
- **Model server:** Docker container `ollama-re` (`ollama/ollama:0.12.11`, port bound to 127.0.0.1, model volume kept).

## Pilot result (2026-12-01, docs/871): qwen3:30b-a3b NOT adopted

| | Arm A | Arm B |
|---|---|---|
| Name accuracy (exact, near, or same) | 49% | 48.5% |
| Name accuracy including "close" | 75.5% | 77.5% |
| Summary accuracy (n=50) | 56% | 51% |
| Hallucination after validator | 2% | 3% |

- Confidence is ~0.88 whether right or wrong, so it can't pick rows to skip.
- Opus review cost is 0.79 of direct; the 0.14 figure assumed confidence-based skipping, which doesn't work here.
- Richer neighbour context and OpenBarrio context gave no gain.
- No coverage band reaches 90%.

The partial-map phases below stay as a design, but no threshold was measured.

**Decision at the reset:** do not start step 2 (Opus top layer) for this model.
1. Rerun the same 200 on bigger models on contributor GPUs (24 GB+: dense 32B at Q5/Q8, 70B-class) against the same bars, plus a Sonnet-as-reviewer check.
2. Only a model that passes goes on to steps 2-4.
3. Meanwhile keep the free parts: packet exporter, validator and context map. They make direct Opus/Sonnet RE runs cheaper.

## Step 0: decide from the pilot (before any Opus spend, ~15 min)

Read the pilot doc table, baseline vs arm B.

| Arm B result | Next |
|---|---|
| >= 90% name/summary accuracy after the validator, and review cost < 50% of direct | Skip step 2 (Opus top layer); go to step 3 with arm B context |
| < 90%, misses cluster in a few subsystems | Step 2 only for those subsystems |
| < 90% spread everywhere | Step 2 in full |
| Hallucination after the validator > 5%, or confidence not calibrated | Stop: fix the prompt and validator first, rerun 50 functions |

## Step 1: merge the pilot tooling (Sonnet, ~30 min)

- Run ts3-rule-reviewer: no EA or decompiled code and no packets in git, no personal paths.
- Merge `feature/local-re-pilot-1201`. Update PLAN.md and the docs/index.md line.

## Step 2: Opus top layer (Opus, ~10-20 agent runs, estimated 5-10% of a week; stop at the usage cap)

- **Subsystem map, about 30-50 nodes.** Group the 121 class briefs and the symbol prefixes into subsystems: routing, Mono VM, GC, resource or package, render bridge, sim tick, UI, audio, save. Each node gets:
  - role (3-5 lines);
  - main structs with verified offsets;
  - entry points and threads;
  - naming conventions;
  - links to the docs that prove it.

  Mark every line verified or inferred, following the docs/51 rule.
- **Class role check.** Read each of the 121 briefs. Fix or flag wrong roles and add the class's place in its subsystem.
- **Output:** `probe-out/local-re/top-layer/<subsystem>.md` plus `context-map.json` fields `subsystem` and `role_source=opus`. Commit only our own wording, no decompiled code.
- **One subsystem per fresh agent**, with a handoff, under 120k context. Lanes go in order of RE need: far-Sim tick (docs/340 Phase R), Boehm GC entry points (bdwgc 8.x port), routing.

## Step 3: rerun with the top layer (local, no AI cost, ~2.5 h per 200 functions on the 3070)

- **Arm C** = arm B context plus the step 2 subsystem node, on the same 200 functions. Score with the same rubric; table A/B/C in the pilot doc.
- **Adopt** when arm C (or B) is >= 90% correct after the validator and the Opus review cost is < 50% of Opus doing it directly.
- **Runs only when `node tools/harness/track.ts status` is idle;** it pauses itself when a game job starts. No timing queue while it runs (CPU load).

## Phases: partial map, grown outward (Rodney 2026-12-01)

The map never needs to cover every function. Accuracy depends on how much of each function's neighborhood is covered, not on whole-game coverage.

- **Coverage score:** each function's coverage score is the share of its depth-1 callers and callees that have a known name and summary in `context-map.json`. The pilot scores accuracy in bands 0-30% / 30-70% / 70%+ for the baseline and arm B. The measured band where accuracy reaches >= 90% sets the **coverage threshold** (the working guess until measured is 70%).
- **One phase = one complete area:** a subsystem or call tree, started from verified anchors (docs/04, hook sites).
  1. Map the area's functions.
  2. Give the boundary ring (the functions just outside) a name and one line only.
  3. Process only functions at or above the coverage threshold. The rest wait for a later phase.
  4. The next phase grows outward from the reviewed area.
- **Confidence from coverage:** below-threshold functions get a lower confidence cap and a higher Opus review rate (all of them under 30%).
- **Boundary ring needs review:** a wrong one-line summary there misleads every function inside, so ring rows get the same review as everything else. Only reviewed rows feed the next phase.
- **Claim per row:** "accurate in mapped areas, unknown outside", backed by the coverage score.

## Step 4: production use (after adoption)

- **Scope:** first-pass naming and summaries for the RE lanes:
  - far-Sim tick loop and lazy instantiation (docs/340 Phase R);
  - Boehm GC 38 entry points (GC option 4);
  - docs/51 ledger first passes.
- **Bottom-up feeding:** go leaves first, so each function's callees already have summaries. Only rows that passed the validator **and** an Opus review may feed upward, so errors don't spread. Each row carries model, quant, machine and status.
- **Opus reviews:**
  - all rows with confidence < threshold (set from the calibration in step 3);
  - all conflicts with docs;
  - a 10% random sample;
  - every row a hook or patch will rely on (a disassembly check stays mandatory).
- **Docs status:** results enter docs as "inferred (local model, reviewed)". Only disassembly or measurement makes them verified.
- **Never** for crash root causes, hook safety or designs: those stay Opus.

## Step 5: contributors (optional)

- Dalexlol and loinyx have stronger GPUs. They run the same pipeline on their own game copy (`--model auto`, `--pull` explicit) and send only the result JSON (names, summaries, addresses). Combine with `run.ts --merge`.
- Compare tiers on the same 200 functions first: dense 32B at higher quantization, and 70B-class on 24 GB+ cards.

## Costs and limits

- **Opus per-function for all ~13.6k functions:** about 40-55M tokens. Rejected.
- **Opus top layer:** about 1.5-3M tokens, estimated 5-10% of a week. Review cost is measured in step 3.
- **Laptop load:** the model uses 74% CPU / 26% GPU on 8 GB VRAM and blocks timing runs while it runs.
