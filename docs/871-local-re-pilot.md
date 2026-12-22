# 871. Local LLM for small reverse-engineering tasks (pilot)

Goal: lower Opus cost on small RE tasks (name a function, summarise it, list params and side effects) while keeping correctness. A local model drafts, a free validator rejects invented facts, Opus only reviews. Pilot run 2026-12-01 on the dev laptop (RTX 3070 Laptop 8 GB, 32 GB RAM, game idle). Tags: [verified] = measured here, [inferred] = estimate.

**Verdict (2026-12-01): `qwen3:30b-a3b` is NOT adopted for naming or summarising. Kept: packet exporter (`tools/ghidra/PacketExport.java`, `CallGraphExport.java`), validator, context map, runner (`--model auto`, `--merge` to rerun bigger models on contributor GPUs), scorer. The same packets + validator can feed direct Opus/Sonnet RE runs (packets instead of tool calls, invented addresses and quotes rejected for free).**

## 1. Pieces (all in `tools/local-re/` plus `tools/ghidra/PacketExport.java`)

| Piece | What it does |
|---|---|
| `PacketExport.java` | Ghidra headless, read-only: one JSON packet per function (decompiled C, disassembly, callers and callees with their non-default names, referenced strings, `[reg+off]` offsets). The function's own name is never written. Capped near 6k tokens. |
| `prep.ts` | Picks the ground-truth set from `tools/ghidra/symbols/ts3w-1.67.symbols.csv` (function rows whose comment says `verified: decompil...`, 48-1600 bytes, round-robin over name prefixes), writes `truth.json` (never sent to the model), blind `work/*.json` and one mechanical area brief per prefix. Brief lines that name a held-out function or its address are dropped. |
| `run.ts` | Runner (Ollama HTTP, no deps), validator retry, `--merge`, `--selftest`. |
| `validate.ts` | Free validator: schema, confidence 0..1, every hex literal and `FUN_` name must occur in the packet (hex or decimal), every evidence item must be a quoted packet line or a packet address. One retry with the rejection reasons. |
| `score.ts` | Name rubric, hallucination rates, Opus cost estimate. |
| `models.json` | VRAM tier table for `--model auto` (guidance). |

EA content stays local: packets and `truth.json` live in `probe-out/local-re/` (ignored). Only the result rows (name, summary, addresses, evidence) are shareable.

## 2. Run it on your machine

1. Docker with GPU: `docker run --rm --gpus all nvidia/cuda:12.4.1-base-ubuntu22.04 nvidia-smi -L` must list your GPU (Docker Desktop + WSL2 on Windows; nvidia-container-toolkit on Linux). No GPU works too, slowly.
2. `docker run -d --name ollama-re --gpus all --restart=no -v ollama-re-models:/root/.ollama -p 127.0.0.1:11434:11434 ollama/ollama:0.12.11` (or a local Ollama install; set `OLLAMA_HOST` if not the default).
3. Choose a model: `node tools/local-re/run.ts --model auto --out x.jsonl` prints the tier pick for your VRAM and its download size, and exits with code 2 if it is not present. Download only with `--pull`, or `docker exec ollama-re ollama pull <tag>`. `LOCAL_RE_MODEL` or `--model <tag>` overrides. The 200-function set uses the baseline `qwen3:30b-a3b` for comparison.
4. Export packets from your own game copy (Steam 1.67 TS3W.exe in a Ghidra project, see `tools/ghidra/run-headless.sh`): put the candidate addresses in a file (one `0xADDR` per line; the pilot used every verified-decompiled function row of the symbols csv), then run `PacketExport.java <outDir> <addrFile>` with `-scriptPath tools/ghidra`. Then `node tools/local-re/prep.ts --packets <outDir> --out probe-out/local-re` (same seed, same 200 on the same exe).
5. Run: `node tools/local-re/run.ts --work probe-out/local-re/work --out results-<you>.jsonl --label <machine> --build ts3w-1.67 [--model ...] [--num-ctx 10240] [--no-game-check]`. Resumable (skips finished addresses). The game check only runs where `tools/harness/track.ts` exists (our machine): it waits while a job, chain or queue is active; `--exit-on-busy` stops instead.
6. Send the `results-<you>.jsonl` (no packets). Merge: `node tools/local-re/run.ts --merge a.jsonl b.jsonl --out merged.json` keys rows by exe build id + address + model + quant + machine, so tiers compare on the same 200. Score with `node tools/local-re/score.ts merged.json` (filter rows per model first).

Settings via env or flags: `OLLAMA_HOST`, `LOCAL_RE_MODEL`, `LOCAL_RE_CTX` (`--num-ctx`), `LOCAL_RE_TEMP` (`--temp`), `LOCAL_RE_LABEL` (`--label`).

## 3. Model size by VRAM (guidance, not measured except the 30B-A3B row)

| VRAM | Auto pick | Download | Notes |
|---|---|---|---|
| < 12 GB | `qwen3:14b` Q4_K_M | ~9 GB | Fits fully on 8-11 GB cards. A 32 GB RAM box can instead run the MoE below with CPU offload (what we did). |
| 12-23 GB | `qwen3:30b-a3b` Q4_K_M | ~19 GB | MoE, 3B active: fast per token even when partly offloaded. |
| 24-47 GB | `qwen3:32b` Q4_K_M | ~20 GB | Alternatives `qwen2.5-coder:32b-instruct-q5_K_M` (23 GB), `qwen3:32b-q8_0` (35 GB). Dense, slower per token than the MoE. |
| 48 GB+ | `qwen2.5:72b` Q4_K_M | ~47 GB | Alternatives `llama3.3:70b` (43 GB), `qwen3:235b-a22b` (142 GB, server class). |

No NVIDIA GPU: 32 GB RAM or more gets `qwen3:30b-a3b` on CPU, less gets `qwen3:14b`. Edit `tools/local-re/models.json`.

## 4. Setup facts [verified]

Docker Desktop 29.9.3 (WSL2), GPU passthrough works (`nvidia/cuda:12.4.1-base-ubuntu22.04 nvidia-smi -L` lists the RTX 3070 Laptop, 8 GB). `ollama/ollama:0.12.11` on `--gpus all`, `127.0.0.1:11434` only, `--restart=no`, volume `ollama-re-models`. Model `qwen3:30b-a3b`, digest `ad815644918f`, Q4_K_M, 30.5B parameters (MoE, ~3B active), 18 GB download. With the game closed Ollama placed it 74 % CPU / 26 % GPU (19 GB resident at `num_ctx` 10240; the WSL VM gave the container ~15.5 GB, so part stays in the Windows file cache). Speed: about 46-58 s per function end to end (median function ~3k prompt tokens, ~240 generated tokens, ~5 tokens/s generation). Throttled to this by 8 GB VRAM; bigger cards will be much faster. Total 200 functions: 155 min (arm A), 194 min (arm B).

## 5. Pilot design

- Set: 200 functions of TS3W.exe 1.67 whose names and purpose are verified in `ts3w-1.67.symbols.csv` (353 candidates of 48-1600 bytes, round robin over 121 name prefixes, seeded). Packets are blind (own name removed). Four of the 200 baseline packets still contain the target's name as a substring of a neighbour name (EAMessageServer_AddHandler, EAMessageServer_Post, InputService_SetMouseFrozen, FootprintSet_Insert): a known 2 % contamination in both arms, not removed.
- Arm A (baseline): packet + mechanical area brief (not Opus-written; 121 prefixes make most briefs thin). Disassembly is cut to the first 1800 characters in the prompt to save time.
- Arm B (richer context, `buildB.ts`, `CallGraphExport.java`, `coverage.ts`): arm A plus one-line role of every depth-1 caller and callee from `context-map.json` (16,763 addresses from our symbols, the main-thread list, doc lines in docs/04, docs/51 and docs/index.md, plus 5,627 local-only OpenBarrio/merged names), depth-2 callee names, names of the target stripped (unverified placeholder names such as `X__h2` are dropped, they are derived from a parent that may be the target). OpenBarrio names (GPL names, local only under game-copy/, never committed; project https://github.com/OpenBarrio/OpenBarrio, GPL-3.0; docs cite counts and this URL only) reached 94 of 200 packets (`ob_context` in each result row).
- Scoring (`score.ts`): name = exact (same word list) or near (word-set Jaccard >= 0.5) automatically, the remaining 116-126 pairs judged by hand as same / close / wrong. "Name accuracy" below counts exact + near + judged same; "close" (right object, related action) is listed apart. Summary accuracy = 50 random functions (same 50 in both arms) judged by hand against the doc comment: 1 / 0.5 / 0. The judgments are mine from names and doc text, coarse, one scorer.

## 6. Results [verified, one run each, temperature 0.1, seed 871]

| | Arm A baseline | Arm B richer context |
|---|---|---|
| Valid answers after validator | 196/200 (98.0 %) | 194/200 (97.0 %) |
| Hallucination first try (invented address/quote) | 7.0 % | 8.0 % |
| Hallucination after validator + 1 retry (no valid answer) | 2.0 % | 3.0 % |
| Retried | 7.0 % | 8.0 % |
| Name accuracy (exact + near + same) | 98/200 = 49 % | 97/200 = 48.5 % |
| Name accuracy incl. "close" | 151/200 = 75.5 % | 155/200 = 77.5 % |
| Summary accuracy (50 sample, weighted) | 28/50 = 56 % (18 fully right) | 25.5/50 = 51 % |
| Mean confidence reported | 0.88 | 0.89 |
| s per function | 46.4 | 58.2 |
| Prompt / generated tokens (200 fn) | 606k / 47k | 672k / 49k |
| Name accuracy with OpenBarrio context / without (94 / 106 functions) | 48 % / 50 % | 49 % / 48 % |

Reading: richer context did not help this model (differences are within scorer noise) and costs 25 % more time. The validator removes invented numbers and quotes, but a wrong meaning passes it. Common failure modes: names the right subsystem with a neighbouring verb (`QuadCellPos_Parent` -> `quadcellpos_update`), generic summaries ("updates a structure based on conditions"), and mislabeling by a nearby area name (`PassMaps_SetCellClass` -> water grid).

## 7. Partial map / phases (neighbour coverage)

Coverage = share of a function's depth-1 callers and callees that have a name and a one-line role in `context-map.json` (target excluded). Stored per result row as `neighbor_coverage`, `coverage_band` (`score.ts --coverage coverage.json --annotate`). Mean confidence per band is flat (0.87-0.89 in every band), accuracy does not rise with coverage.

| Band | n | A name acc | A summary acc (n) | A halluc after validator | A mean conf | B name acc | B summary acc (n) | B halluc after validator | B mean conf |
|---|---|---|---|---|---|---|---|---|---|
| no neighbours | 5 | 60 % | n/a | 0 % | 0.88 | 60 % | n/a | 0 % | 0.88 |
| 0-30 % | 15 | 60 % | 60 % (5) | 6.7 % | 0.89 | 60 % | 30 % (5) | 6.7 % | 0.89 |
| 30-70 % | 66 | 48.5 % | 50 % (15) | 1.5 % | 0.88 | 48.5 % | 47 % (15) | 0 % | 0.89 |
| 70 %+ | 114 | 47.4 % | 58 % (30) | 1.8 % | 0.87 | 46.5 % | 57 % (30) | 4.4 % | 0.89 |

No band reaches 90 %; no threshold exists in this data, and confidence does not track coverage or correctness (it sits near 0.88 whether the name is right, 0.88-0.90, or wrong). Bands are confounded: well-covered functions are in the big routing/UI subsystems whose names are hard, the thin bands are tiny (n = 5 and 15). Conclusion: a partial map cannot be phased on this model; do not use the model's own confidence to pick which answers Opus can skip.

## 8. Leaves-first propagation (report only, not built)

Of the 200 targets 36 have no callees, 164 have callees; only 1 of the 185 callee references without a known role is itself one of the 200 (call layers inside the set: 170 / 24 / 3 / 1 / 1 / 1). Feeding validated answers bottom-up would therefore help 1 function of this set; the other 184 neighbours would first have to be run, validated and reviewed. Risk: a wrong name or summary fed upward becomes "known context" for every caller (only about half of the names here have the same meaning, a quarter are close, a quarter wrong), so only answers that passed the validator and an Opus or human review may ever be written to the context map, tagged `model-reviewed` and kept separate from `verified`.

## 9. Opus review cost estimate [inferred from measured token counts]

Output tokens weighted 5x input. Direct (Opus produces the same JSON from the packets): 565k packet tokens in + 70k out = 915k units. Review of local answers when confidence cannot select what to skip, so every packet is re-read: 565k packets + 70k answers + 24k instructions in, 12k verdict tokens out = 720k units, **0.79 of direct**. `score.ts` also prints 0.14, which is the review cost only if just the 4 low-confidence or invalid rows were re-read; that is not valid because confidence is uncalibrated. Local compute: about 2.6-3.2 h of laptop time per 200 functions, no Opus tokens.

## 10. Recommendation

Do not adopt local `qwen3:30b-a3b` (8 GB GPU, Q4) for naming or summarising functions: name accuracy 49 % (75 % with "close") and summary accuracy about 50 % are far below the 90 % bar, and the review cost is 0.79 of direct, above the 0.5 bar. Adopt these parts: the deterministic packet exporter, the free validator (it cut invented addresses and quotes from 7-8 % to 2-3 %) and the context map, they also make Opus runs cheaper (packets instead of tool calls). The local model might serve narrower task classes (classify a function into a subsystem, flag candidates, extract strings and offsets) that need to be scored the same way first. Open questions for stronger hardware (section 3 tiers): the same 200 can be re-run with a dense 32B or 70B model; success needs name accuracy >= 90 % after the validator and review cost < 0.5. Not measured here: other models, a larger `num_ctx`, thinking mode (`think: false` was used), few-shot examples, Opus-written briefs.

## 11. Files

`tools/local-re/{run,prep,validate,score,coverage,buildB}.ts`, `tools/local-re/models.json`, `tools/ghidra/{PacketExport,CallGraphExport}.java`. Selftests: `node tools/local-re/run.ts --selftest` (validator + model picker), `node tools/local-re/coverage.ts --selftest`, `node tools/local-re/score.ts x --selftest`. Local only (ignored): `probe-out/local-re/` (packets, truth, work, context-map, results, judgments).
