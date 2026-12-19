# Sims 3 modernization

Make The Sims 3 run well on modern hardware: fewer crashes (Error 12, crash on save), less stutter, faster loads, and room for heavy mod setups. First collate what existing community fixes already do, then reverse engineer the game and build our own fixes (binary patches and DLL hooks) where those fall short.

## Setup this work targets
- The Sims 3, Steam edition, all expansions and stuff packs
- Windows 11
- Alienware m15 R6: Intel i7-11800H (8 cores / 16 threads, 11th gen, so no Alder Lake fix needed), 32 GB RAM, RTX 30-series laptop GPU
- Game exe: `<Steam library>\steamapps\common\The Sims 3\Game\Bin\TS3W.exe`

## Hard constraints
- **TS3W.exe is 32-bit.** With Large Address Aware it gets 4 GB of address space at most, no matter how much RAM is installed. We cannot raise that without a 64-bit rebuild; we can only waste less of it (smaller stacks, leaner caches and allocators, rendering and textures moved out of process via the RTX Remix bridge). Extra RAM still helps through the Windows file cache.
- The simulation (Mono script VM, interaction scheduler, pathfinding) is mostly single-threaded. Gains come from making the main thread cheaper per tick and moving side work to other cores, not from parallelizing the sim outright. Long-term goal: move all work that can safely leave the sim thread to other cores; offload changes are accepted with no gain or up to ~2% loss if stable (PLAN.md Goal, docs/23 #17).
- Always keep `TS3W.exe.orig`. Before testing a patch, back up from `Documents\Electronic Arts\The Sims 3\` the `Saves` folder, the top-level `.ini`/`.xml` files and `Mods`. Do not copy the whole folder (caches and thumbnails, ~24 GB). A full copy is needed only before testing a save-path patch. `node tools/harness/backup-docs.ts [--full]` does this (queue.ts and apex-run.ts run it at their start; never copy by hand).
- **Household exemptions only for teleports, fakes and save changes (Rodney 2026-12-17; replaces "Household Sims stay untouched").** Household and selected Sims, and Sims of unknown scope (they count as household), are exempt only from teleports, faked results and paths that change save data; each such site keeps an explicit household and selected-Sim exemption in code (`Fixes.IsPlayerSim` managed, the native scope test). Throttles, caps, deadlines, skips, relaxed or unseen routing, cached or worker-computed answers, go-live paths and EA bug fixes apply to all Sims, household included; crash guards keep a long hard ceiling. Gone-Sim and born-urn ownership rules still decide who counts as household where an exemption remains. The shared predicates (`HhExempt` native, `Fixes.HouseholdExempt` managed) stay in the code. `[Experimental] HouseholdToo` (ts3native.ini, default 0, docs/271) only ever lifted realistic sites, which no longer have an exemption, and it never applied to teleports, fakes or save changes, so it now changes nothing; its code is removed later. Audit and site table: docs/1024.

## Tooling decisions
- **Static analysis:** REA, Reverse Engineer Anything (https://github.com/morluto/rea), an MCP server and CLI that wraps Ghidra/IDA plus static .NET analysis. Use it with Ghidra on copies of TS3W.exe and the Mono script DLLs. It has no Windows runtime tracing.
- **REA and Claude in Chrome are off in main sessions here (context saving):** REA now loads only inside the `ts3-static-re` and `ts3-crash-triage` agents (inline `mcpServers` in `.claude/agents/`, paths from env vars `REA_MJS`, `REA_GHIDRA_DIR`, `REA_JAVA_HOME` in the gitignored `.claude/settings.local.json`). Chrome is listed under this project's `disabledMcpServers` in `~/.claude.json`. Turn back on: `/mcp` toggle, or move the `rea` entry back into the project's `mcpServers` in `~/.claude.json`.
- **Live profiling and debugging:** x64dbg (x32dbg for this 32-bit exe) or Frida.
- **DLL hook reference:** Sims 3 Settings Setter (https://github.com/sims3fiend/Sims3SettingsSetter), an ASI plugin with assembly patches for stacks, WorldCache, mimalloc, GC throttling, tick limiting and lot streaming. Study it before writing our own hooks and avoid duplicating what it already does.
- Baseline stack (since 2026-11-13): Apex Radiance with its RTX Remix bridge (64-bit renderer out of process; Apex owns its install) + S3SS, optionally the Sims 3 Performance Patch (Nexus mod 235). Every game test runs on Apex + bridge (Bin state `apex` via tools/turbo-compat.ts); plain DXVK x32 `d3d9.dll` is dropped from testing (since 2026-11-15), a DXVK-only failure is a known issue. Older measurements (README numbers, docs/05) were taken on the DXVK baseline.

## Status
- After a context reset, read `STATUS.md` first: repo root of the main checkout, gitignored, under 200 lines (what runs now, open lanes, what waits on Rodney, next tasks). The main session keeps it current and may edit it itself (orchestrator guard). If it is missing, copy `docs/STATUS-template.md` and fill it from the top of `PLAN.md`.
- `PLAN.md` ("Where things stand" and "Next tasks") stays the full log and the source of truth for contributors; it is over 1 MB, so grep it or read only its top. Priority: in-game stutter.

## Repository
- **Published on GitHub** for contributors (`README.md`, `AGENTS.md` for agent rules, branch and PR conventions). Never commit EA game files, decompiled code, saves, dumps or captures, and no personal paths, machine names or emails.
- `.gitignore` keeps EA game files (exe, dll, package), Ghidra/REA projects, dumps, traces and build output out of git. Keep game copies for analysis in `game-copy/`, which is ignored. Commit notes, findings, scripts and our own patch source only.

## Docs
- `docs/README.md`: start page (where state lives, what to read first, folders). Finished handoffs and old plan text go to `docs/archive/` (rules in `docs/archive/README.md`).
- `docs/index.md`: one line per doc (what it covers, key addresses, switches, queues). Grep it (or `docs/`) for a topic, address or switch, then read only the matching doc. New docs get their index line there, not here.
- Always relevant: `PLAN.md` (resume here), `docs/04-re-findings.md` (verified findings), `docs/51` (inference ledger), `docs/registry.md` (counter slots), `CONTRIBUTING.md`, `docs/23-ideas-and-roadmap.md`.

## Working style
- **The main agent is only the orchestrator:** it hands work off to sub-agents as much as possible (triage, static analysis, fixes, builds, merges, syncs, releases, queue and doc work) and does the work itself only when a sub-agent cannot (`AGENTS.md` Rules, "Main agent orchestrates").
- **Token discipline (always):** one task per fresh agent with a handoff (stop past ~120k context), no agent waits on a game job (`chain.ts` runs queues, `verdict.ts` reads them, agents only for FAIL/HOLLOW), Sonnet for mechanical work and Opus only for RE/root cause/design, one final report per agent (`AGENTS.md` Rules, "Token discipline").
- Rodney wants every avenue tried, including binary patches and DLL hooks.
- Mark claims as verified, community-reported, or inferred, and confirm inferred ones in the disassembly or by measurement.
- Change one thing at a time and compare against the baseline table.
- When a new, potentially better design exists for a feature, test it first; drop pending timing runs of older designs once the new one shows big gains (keep the old design only as a ladder baseline arm).
- Before any timing queue over ~1 h, a short smoke job must prove the measurement works (per-arm split, heavy tools off, switch values read back); queue.ts runs it automatically.
- Effort estimates (task tables, designs, docs) are wall-clock time for Claude with agents and Rodney's help, in the smallest fitting unit: minutes, hours, or days only for work that really takes 24 h or more. Base them on measured pace (an agent build is ~10-60 min, a live job ~8-15 min) and list game runs and clean nights separately. Older docs that say "N d" used a much coarser unit (0.5 d was often ~30 min of work).
