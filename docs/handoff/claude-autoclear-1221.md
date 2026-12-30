# claude-autoclear export (2026-12-21)

Branch feature/claude-autoclear-export-1221 off master 6f20c79b66. Rodney approved build and publish of
rodneypantonial/claude-autoclear (public, free name). Stop at ~110k tokens with this file current.

## Plan
- Source stays this repo. `tools/export-plugins.ts` (Node >= 22.18, no deps) builds the plugin repo from a src->dst map,
  reuses guard/scrub from tools/publish-public.ts, refuses on any hit, runs every --self-check, commits as PUBLIC_AUTHOR,
  pushes with the publish-public.ts token flow. Plugin repo never edited by hand.
- Layout: `.claude-plugin/marketplace.json` (name claude-autoclear) with plugins:
  1. session-handoff: hooks/hooks.json (SessionStart/Stop/PostToolUse -> auto-handoff.ts; PreToolUse Write|Edit|Bash|PowerShell
     -> handoff-size-guard.ts; Stop -> cache-cold-log.ts; `node "${CLAUDE_PLUGIN_ROOT}/hooks/<f>.ts"`), hooks/config.ts,
     skills/handoff/SKILL.md, auto-clear mod (check first whether a plugin can ship a mod; else README copy-in to ~/.claude/mods/).
  2. context-trim: skills/trim-context/SKILL.md + README "Keeping context small" (nothing Sims-specific).
  3. lean-agent: agents/lean.md from ts3-lean.md, generic.
- Optional `.claude/claude-autoclear.json`, defaults {tz: Intl, statusFile STATUS.md, statusCap 12288, liveCap 4096,
  statusSections [], mainWarn 120000, autoClearAt 140000, hardLimit 180000}. Applies to auto-handoff.ts pht(), handoff-size-guard.ts
  sections+caps (exported plugin: enforce only when config file exists), auto-clear.ts STATUS path and prompt.
  Source change here behind config, defaults = today's behaviour.
- README: requirements, marketplace add / install commands, config, cache-cold rule (read ratio < 0.75, 8776-turn backtest,
  1 h TTL, warm up to ~60 min idle), idle handoff at 52 min. LICENSE = public Sims repo's.
- Publish: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh repo create rodneypantonial/claude-autoclear --public` only after clean export
  and file list read. Push via export script.
- Sims side (same branch, no public sync): `^\.claude/mods/` in removeMatch of tools/public-strip.json, night-window in guard
  allowlist, chain-attention + ledger-row-stop listed, docs/CONTRIBUTING-AGENTS.md.
- Merge: ts3-rule-reviewer + gate; ff master if no TIMING chain (`chain.ts status v036-plant-vanilla-1221`).

## Done
- Plugin CAN ship a mod (claude-code-guide, 12-21): `modules` key in plugin hooks/hooks.json next to "hooks" wrapper, path relative ("./auto-clear.ts"), no CLAUDE_PLUGIN_ROOT in modules, needs Claude Code >= 2.1.287. Mod uses $.plugin.root for status-trim.ts/handoff-stats.ts/handoff-cost.json, so keep them beside hooks.json's parent layout (plugin root of the mod dir = mods/auto-clear; in the plugin repo copy them to the plugin root and the mod hooks dir to hooks/). marketplace.json: name, owner{name}, plugins[{name, source "./plugins/x", description}]. agents/, skills/ auto-discovered.
- .claude/hooks/config.ts (+ .claude/claude-autoclear.json here: tz Asia/Manila, tzLabel PHT, sections) ; handoff-size-guard.ts and auto-handoff.ts pht() read it; guard enforces only when config exists. auto-clear.ts reads autoClearAt/hardLimit/statusFile. Self-checks + claude plugin test (39 pass) green.

- tools/export-plugins.ts written; `--self-check` ok; dry export (no --push): 27 files, guard 0 hits, 6 checks ok. Hand-written plugin content in tools/plugin-claude-autoclear/ (marketplace.json, 3 plugin.json, hooks.json with hooks + modules, handoff + trim-context skills, lean agent, README, LICENSE). Source strings made generic (ts3/rodney/home paths in auto-handoff.ts and handoff-size-guard.ts self-checks).
- Layout test of the exported tree: `claude plugin test` was started on %TEMP%\ca-export\session-handoff (background); result NOT read yet (re-run if needed: build() from export-plugins.ts into a temp dir).

## Next (nothing of this is done)
1. Read the exported file list once more (docs/ references in comments are fine?); check claude plugin test result on the export dir.
2. Classify tools/export-plugins.ts in tools/selftest-pure.txt (or matching list) and add its --self-check; run `node tools/selftest-all.ts` (incremental), 0 FAIL.
3. Sims side: add `^\.claude/mods/` to removeMatch in tools/public-strip.json; allowlist night-window (orchestrator-guard imports it) plus chain-attention and ledger-row-stop in the guard path regex (tools/public-strip.json guard.paths "agent scratch folder"); docs/CONTRIBUTING-AGENTS.md pointing to the plugin; docs/index.md line; PLAN.md row. No public Sims sync.
4. `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh repo create rodneypantonial/claude-autoclear --public`, then `node tools/export-plugins.ts --push` (no short timeout). Verify install: /plugin marketplace add.
5. Register nothing in builds.json (no build). ts3-rule-reviewer + gate-check; ff master if `chain.ts status v036-plant-vanilla-1221` shows no TIMING.

## Static review (2026-12-21, ts3-rule-reviewer, [verified] by reading the diff and a dry export)
PASS at 899cf23300; three minors fixed in the next commit (unmeasured price wording in README and trim-context skill, a private path in a hook comment that ships). Export: guard 0 hits, 6 checks ok, `claude plugin test` 39/39 on the exported session-handoff tree.

## Pre-mortem list (pre-mortem)
- A later source edit leaks a project word into a shipped file: export refuses on any guard or BANNED hit and names file and kind, never the text.
- Hooks change behaviour in the Sims repo: config defaults equal the old values; the size guard enforces only when .claude/claude-autoclear.json exists.
- Public repo drifts from source: it is regenerated only by tools/export-plugins.ts --push; hand edits are overwritten.
- README numbers read as a promise: they are labeled one user, one month, 1 h cache only; no savings claim.
