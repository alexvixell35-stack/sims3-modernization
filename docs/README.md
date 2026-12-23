# Docs: start here

A short map of `docs/`. The full list is [index.md](index.md) (one line per doc, very large: grep it, do not read it whole) and the generated [index-by-area.md](index-by-area.md). To find a doc, search instead of browsing:

```
node tools/docs-find.ts <words>                    top 5 docs by title, file name, index line, headings
node tools/docs-find.ts --addr 0x82EDB0            docs that mention an address
node tools/docs-find.ts --switch "[RouteAsync] JobYield"
```

## Where the current state lives

- `STATUS.md` (repo root of the maintainer's main checkout, gitignored, under 200 lines): what is running, open lanes, the next tasks. The orchestrator keeps it current. Template: [STATUS-template.md](STATUS-template.md).
- `PLAN.md` (repo root): the long log, newest entry first, and the "Where things stand" / "Next tasks" sections. Source of truth for contributors without a `STATUS.md`. It is over 1 MB: grep it, or read only its top.
- [handoff/](handoff/): one file per lane, written by an agent that stops before its lane is done. The next agent on that lane starts there.
- [archive/](archive/README.md): finished handoffs and old plan text, kept for search and for the cleanup tool. Nothing here is current.

## Read first

| Doc | What it is |
|---|---|
| [../CLAUDE.md](../CLAUDE.md), [../AGENTS.md](../AGENTS.md) | Constraints, tooling, agent rules |
| [../CONTRIBUTING.md](../CONTRIBUTING.md), [REQUIREMENTS.md](REQUIREMENTS.md) | How to contribute and what you need |
| [04-re-findings.md](04-re-findings.md) | Verified reverse engineering findings |
| [51-inference-ledger.md](51-inference-ledger.md) | Claims still inferred, and how each gets checked |
| [registry.md](registry.md) | Counter slots and doc numbers two PRs must never both take |
| [23-ideas-and-roadmap.md](23-ideas-and-roadmap.md) | Ideas and the long-term roadmap |
| [adr/](adr/README.md) | Decision log: why the project does what it does |

## Guides by task

| Task | Doc |
|---|---|
| Build our components | [BUILD.md](BUILD.md), [HOW-WE-BUILD.md](HOW-WE-BUILD.md) |
| Measure a change | [TESTING.md](TESTING.md), [TESTING-AND-BUG-HUNTING.md](TESTING-AND-BUG-HUNTING.md) |
| Ship a release | [RELEASE.md](RELEASE.md), [release-notes/](release-notes/), [PLAYERS.md](PLAYERS.md) |
| Answer a player | [FAQ.md](FAQ.md), [COMPATIBILITY.md](COMPATIBILITY.md) |
| Memory and Error 12 | [MEMORY-RESEARCH.md](MEMORY-RESEARCH.md), [66-address-space-budget.md](66-address-space-budget.md) |
| Reverse engineering reference | [re/](re/README.md): symbols, structs, patch points, dead ends |
| Toggle REA / Chrome tools for this project (no AI) | `node tools/claude-tools.ts status \| rea on\|off \| chrome on\|off`; saved REA entry in gitignored `.claude/local/rea-server.json`; `--self-check` |

## Folders

| Folder | What goes there |
|---|---|
| `NNN-*.md` (top level) | One doc per topic. Numbers come from `node tools/registry.ts reserve doc` (ranges in [registry.md](registry.md) "Contributor ranges"); each new doc gets its line in [index.md](index.md) |
| [data/](data/) | Measured results, CSV and JSON tables, the change ledger. `data/results/` holds one file per run report |
| [handoff/](handoff/) | Open lanes only (see above) |
| [archive/](archive/README.md) | Finished handoffs, old plan text |
| [adr/](adr/README.md), [re/](re/README.md), [release-notes/](release-notes/), [img/](img/) | Decisions, RE reference, release notes, pictures |

## Tool setup (moved from CLAUDE.md, 2026-12-20)

- REA loads only inside the `ts3-static-re` and `ts3-crash-triage` agents (inline `mcpServers` in `.claude/agents/`, paths from env vars `REA_MJS`, `REA_GHIDRA_DIR`, `REA_JAVA_HOME` in the gitignored `.claude/settings.local.json`). Chrome is listed under this project's `disabledMcpServers` in `~/.claude.json`. Turn back on: `/mcp` toggle, or move the `rea` entry back into the project's `mcpServers` in `~/.claude.json`.
- Baseline: Older measurements (README numbers, docs/05) were taken on the DXVK baseline.
