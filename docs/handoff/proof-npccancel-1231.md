# proof-npccancel-1231: NPC walk cancel proof job (not run)

Queue `tools/harness/queues/proof-npccancel-1231-ea.json`, one job `sv-proof-npccancel` (repro `proof-npccancel-recloud-sv`, about 25 min, estimate only).

Order: camera away, drain with Jamie at home (occupied lot waits), trigger off, Jamie to the library, `sim_go_home`, on + `now`, then the cancel.

| outcome | verdict |
|---|---|
| Jamie not routing at fire, no round reached her lot, or a `blocked` line for her | HOLLOW |
| she walked, the round reached her lot, neither `cancelled` nor `blocked` | FAIL |
| `cancelled`, home out, she goes home again and pages it in | PASS |

Her home as only or first candidate rests on the drain taking every other ready lot (inferred); the `pre-refused|start lot=<hers>` wait shows the round got to it. The 300 s home-out wait covers the 30 s retry cooldown (inferred).

## Far route: proof job removed
Its `end folded` line could not prove a saved take-out; the line is removed from `CloudedRecloud.cs` (**rebuild the ts3fixes package at the fold**). The walk-hold comparison `recloud-walk-stale-forced-{control,fix}-sv` is in repros.json but only in `queues/drafts/recloud-walk-stale-forced-1229-ea.json.draft`: no release or clouding-on queue runs it.

## Audit fixes applied (2026-12-31)
NPC job: routing check moved before `recloud-auto:on` with a wait; new checks that the drain logged nothing for her lot and that no other lot used the round's cancel.

Walk-hold comparison: now `queues/recloud-walk-stale-forced-1231-ea.json` (draft deleted; no release queue runs it). Route is a long visit to another lot; `walk-status` prints `far=` (stale checks after release that read the selected Sim's route end far; counts only after `walk-hold`). Control also needs a stale line with a route-end change. Old pins: the fold repins (ts3fixes needs this branch).

Regex lint: `^log_match: none$` (absence check) is now allowed in fixes-require.ts (test-only tool change). A stale regexCases key of `proof-j3-recloud-sv` was renamed.

Inferred: the long visit is still under way at the stale check (the `far=` step voids it otherwise); `sameMaxS` 300 on the held-walk wait is long enough; the drain leaves her home first.

## Second audit list applied (2026-12-31)
- NPC job: the round wait accepts only `start` or a `pre-refused` for `npc cancel`, `a Sim is on` or `a planned route`; any other refusal times out as HOLLOW. A PASS proves only a CANCELLED clouding; the refused half is still unproven.
- Walk pair: it counts only as a pair (a fix PASS beside a HOLLOW control proves nothing). It is a forced stress test. Before reading `stale=1` in the fix arm as a failure of the switch, read the `recloud: stale lot=` line: an NPC arriving gives the same result.
- Walk arms end at `recloud-status` (the save is made before the switch is set; reload and `roundtrip` cut), `npcpick` cut, drain waits for `queued=0 running=0` only, missing setup reads HOLLOW.
- fixes-require.ts: `^log_match: none$` is excepted for `mustMatch` only, not for `until`.

## Lint gap
`reproRegexErrors` (fixes-require.ts) does catch a log_match wait that can never match, but only `fix-repro-check.ts` (selftest-all) and `pr-preflight.ts` call it; `queue.ts --dry-run` and test-audit do not. Smallest fix, not done: call it in the dry run for the repros the queue names.

## Checks
- test-audit `--at write` and `--at start`: exit 0 (P rows: repro-sim-wait, pending-ledger; start also 4 flake candidates).
- queue dry run: exit 0, reach 0 errors. WARN: cancel line format joins run-time pieces. WARN: pinned `ts3fixes.package.proof-npccancel-1231-ea169` is older than the source change.
- After the audit fixes: ts3fixes package build, selftests recloud and recloudtrigger exit 0; fix-repro-check ok; test-audit write/start and dry run of both queues exit 0.
- No selftest-all, gate, push or game run.

## Open
- RUN FIRST: repin to a build set from one commit; asi/ini/agent are clfinal1231d-ea169 and this branch has newer native changes.
- Drain is a fixed 8 min wait.
- Fix ledger / PLAN.md not updated. Scratch files `proof-npccancel-1231*` in the worktree root are untracked.
