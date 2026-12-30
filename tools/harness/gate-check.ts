// Build lane quality gate (AGENTS.md "Build lane quality gate", Rodney 2026-12-10): no lane is folded or live-run without it.
//   node tools/harness/gate-check.ts --branch <b> [--base <fold head, default master>] [--json] [--no-stamp] [--full-timing: fold / merge-to-master / release gate]
//   node tools/harness/gate-check.ts --record-mutation <file> --killed N [--survived N] [--equivalent "a,b"]   (after running the file's mutants)
//   node tools/harness/gate-check.ts --run-mutants <file> [--check "<cmd>"]   runs the file's `// mutant: ["name","from","to"]` lines and writes the record itself (tools/harness/run-mutants.ts)
//   node tools/harness/gate-check.ts --self-check
// A --record-mutation record is hand-entered (no ran: true), which FAILs a --full-timing gate (fold, merge to master, release); --run-mutants records pass.
// Exit 0 pass (WARNs allowed), 2 fail. A pass writes probe-out/gate/<branch>.json {sha}; queue.ts reads it for a queue's "gateBranch".
// Checks (diff = base...branch):
//  1 selftest   probe-out/selftest/<head sha>.json written by tools/selftest-all.ts (0 FAIL, full run); no stamp for the head = stale
//              a lane stamp with TIMING deferred passes; --full-timing (or a master/main/release/fold/merge branch) needs TIMING run
//              a carried stamp (selftest-all.ts --carry, docs/1015 F1) passes lane, fold and merge gates; a --full-timing gate against
//              master/main (the merge to master) or on master/main/release/* needs a fresh full stamp (freshStamp); a scoped-TIMING stamp
//              (timingCarriedFrom, docs/1015 §11: all non-TIMING fresh, unreached TIMING carried) counts as fresh
//  2 mutation   each new/changed core file (mods/*/src/*Core.cs, tools/**/*.ts logic) has a selftest touching it and a stamp
//               probe-out/mutation/<blob sha>.json (record-mutation): killed >= 1, survived 0 unless listed in "equivalent"; a .ts with an inline
//               record needs ran: true under --full-timing (docs/1014 #4; a word match on "mutants" no longer counts)
//  3 docs       a changed docs/*.md has "pre-mortem" and "static review"; code changed => PLAN.md and docs/data/fix-ledger.jsonl touched
//  4 build      native/ or mods/ changed => builds.json gains a row naming the lane; each changed queue passes `queue.ts --dry-run` (parse also
//               enforces regexCases for every logRequire/logForbid regex)
//    Dry-runs: at most 4 at once, low priority; dryrun-memo.ts keeps the slow log-regex verdicts by content (probe-out/gate-memo).
//    Runs from any checkout: everything is read from <b>, the dry-runs run in the worktree that has <b> checked out, with its own queue.ts.
//    A lane built on an unmerged fold passes --base <fold head>: against master every queue of the fold counts as changed.
//  6 pushed     docs/1015 F4: the branch tip equals the dev remote's (ls-remote with $PERSONAL_GITHUB_TOKEN when set, else the
//               fetched refs/remotes/dev/<b>); WARN on a lane, FAIL with --full-timing. Also WARNs when the keyed-json merge driver is unset.
//  7 also-changed  WARN (docs/1015 F7, gap 15): other unmerged dev branches, committed in the last 3 days, that change the same tools/ files
//  8 side       WARN (docs/1015 F5, gap 4): a merge commit in base..branch whose result for a file both parents changed equals one
//               parent exactly (the other side's change dropped); a body line 'Side: <file>: <reason>' silences that file
//  5 household  WARN (L8 FAIL left out at fold 2026-12-21: 8 of 40 recent master commits would FAIL, mostly false hits, docs/1044 pending; rules-to-code L8, tools/hh-lint.ts): added teleport/fake/save line in .cs/.cpp without IsPlayerSim/HhExempt/HouseholdExempt within 30 lines, or an exemption beside a cap/skip/throttle kind; `hh-allow: <reason>` silences
//  7 review     ts3-rule-reviewer PASS stamp for the head (probe-out/gate/<sha>.review.json, .claude/hooks/rule-review-stamp.ts); WARN on a lane, FAIL with --full-timing
//  9 lenovo     WARN, print only: count and names of queues/lenovo/ (their packages are not on this machine, no dry-run here); never PASS
import { execFileSync, spawn, spawnSync } from 'node:child_process';
import { constants, setPriority, tmpdir } from 'node:os';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { basename, dirname, join, resolve } from 'node:path';
import { stripTypeScriptTypes } from 'node:module';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { parseArgs } from 'node:util';
import { acquireHeavy, armMaxHours, claimSingle, sharedDir, needsFullTiming, parseMaxHours, releaseAll, timingDeferredProblem } from '../selftest-lock.ts';
import { guardExit, killTree, track } from '../proctree.ts';
import { isSteamGame } from './game-exe.ts';
import { lintHousehold } from '../hh-lint.ts';
import { fetchStore, inputsHash, publish, readStored, recordStale } from './mutation-store.ts';
import { inflightDir, mutantGateRefusal, parseMutants, runMutantsCli, textHash } from './run-mutants.ts';
import { cleanGitEnv } from '../git-env.ts';
import { errorLine, redact } from './live-read.ts';

type Status = 'PASS' | 'FAIL' | 'WARN' | 'WAIVED';
type Row = { check: string; status: Status; detail: string[] };
export type Change = { status: string; path: string };
export type Ctx = {
  head: string; tree: string; slug: string; changes: Change[];
  fullTiming?: boolean;                                    // fold / merge-to-master / release gate: a stamp with TIMING deferred FAILs
  freshStamp?: boolean;                                    // merge-to-master / release gate: a carried stamp FAILs (docs/1015 F1)
  read: (p: string) => string | undefined;                 // file content at the branch head
  added: (p: string) => { line: number; text: string }[];  // added lines of the diff, new-file numbering
  blob: (p: string) => string;
  inputs?: (p: string) => string | undefined;             // hash of what the file's selftest reads (mutation-store inputsHash); stale record = rerun
  stamp: (kind: 'selftest' | 'mutation' | 'gate', key: string) => any | undefined;
  buildsAdded: string[];
  dryRun: (queue: string) => { ok: boolean; out: string };
  queuesToRun?: () => string[];                            // scoped dry-run set (see selectQueues); default: the changed queues
  saveLog?: (queue: string, out: string) => string;           // keeps a failed dry-run's whole output, returns where
  skipped?: () => { path: string; edition: string }[];     // selected queues of the other edition: listed as SKIP, never dry-run here
  prefetch?: (qs: string[]) => Promise<void>;              // runs the dry-runs in parallel into dryRun's cache
  selftestText: () => string;                              // all tools/selftest/** text, for "has a selftest touching it"
  audit: () => { status: number | null; out: string };     // test-audit.ts --at gate on the branch worktree (gateAudit)
};

const MAX_JOBS = 4, DRY_TIMEOUT_MS = 600_000;
const CODE = /^(mods\/|native\/|tools\/(?!harness\/queues\/|selftest\/))/;
export const isCore = (p: string) => /^mods\/[^/]+\/src\/[^/]*Core\.cs$/.test(p) || (/^tools\/.*\.ts$/.test(p) && !/^tools\/(selftest|harness\/queues)\//.test(p));
const isCode = (p: string) => CODE.test(p) && !/\.(md|json)$/.test(p);
const live = (c: Change) => !c.status.startsWith('D');

// mutant: ["carried stamp passes the master merge", "if (s.carriedFrom && c.freshStamp)", "if (false)"]
export const freshStampGate = (fullTiming: boolean, branch: string, base: string) => fullTiming && (/^(master|main)$/.test(base) || /^(master|main|release\/.+)$/.test(branch));
// mutant: ["fold gate needs fresh", "/^(master|main)$/.test(base) ||", "true ||"]
export function checkSelftest(c: Ctx): Row {
  let s = c.stamp('selftest', c.tree), inc = false;
  // 2026-12-18: the default selftest run is incremental (<tree>.incremental.json, scope + baseSha recorded). A lane / RC gate accepts it when there is no full stamp;
  // fold, master and release gates (fullTiming) never read it.
  // mutant: ["base = head accepted (empty diff)", "&& i.baseSha !== c.head) {", ") {"]
  // baseSha === head = `--base HEAD`: an empty diff selects nothing and proves nothing. partial is not required (a diff reaching every script is not partial).
  // mutant: ["fold gate reads the incremental stamp", "if (!s && !c.fullTiming) {", "if (!s) {"]
  if (!s && !c.fullTiming) { const i = c.stamp('selftest', `${c.tree}.incremental`); if (i?.scope === 'incremental' && /^[0-9a-f]{40}$/.test(i.baseSha ?? '') && i.baseSha !== c.head) { s = i; inc = true; } }
  if (!s) return { check: 'selftest', status: 'FAIL', detail: [`no probe-out/selftest/${c.tree.slice(0, 10)}${c.fullTiming ? '.json' : '(.incremental).json'} (tree of ${c.head.slice(0, 10)}): run ${c.fullTiming ? 'TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full --timing (main session only)' : 'node tools/selftest-all.ts (incremental)'} on exactly this content (an older tree = stale)`] };
  if (s.fail || s.timeout || s.unlisted || (s.partial && !inc) || s.pureViolations) return { check: 'selftest', status: 'FAIL', detail: [`stamp for head: ${JSON.stringify({ fail: s.fail, timeout: s.timeout, unlisted: s.unlisted, partial: s.partial, pureViolations: s.pureViolations })}`] };
  const deferredP = timingDeferredProblem(s);
  if (deferredP && c.fullTiming) return { check: 'selftest', status: 'FAIL', detail: [`${deferredP} (fold, merge-to-master and release gates need the full set)`] };
  if (s.carriedFrom && c.freshStamp) return { check: 'selftest', status: 'FAIL', detail: [`selftest stamp is carried from ${String(s.carriedFrom).slice(0, 10)} (${s.rerun?.length ?? '?'} rerun): the merge to master and release gates need a fresh full run: node tools/selftest-all.ts --timing`] };
  return { check: 'selftest', status: 'PASS', detail: [`${s.pass} PASS on tree ${c.tree.slice(0, 10)}${inc ? ` (incremental: ${s.selectedN ?? '?'} of ${s.totalN ?? '?'} checks vs base ${String(s.baseSha).slice(0, 10)})` : ''}${s.carriedFrom ? ` (carried from ${String(s.carriedFrom).slice(0, 10)}, ${s.rerun?.length ?? '?'} rerun)` : ''}${s.timingCarriedFrom ? `; TIMING scoped (${s.timingCarried?.length ?? '?'} carried from ${String(s.timingCarriedFrom).slice(0, 10)})` : ''}${deferredP ? `; TIMING deferred (${s.deferred?.length ?? '?'} checks, lane stamp: accepted)` : ''}`] };
}

// mutant: ["hand record passes full-timing", "if (m.ran !== true && c.fullTiming)", "if (m.selfReported && c.fullTiming)"]
// mutant: ["audit row dropped","checkHousehold(c), checkAudit(c), checkReview(c)]","checkHousehold(c)]"]
// mutant: ["audit violation passes","if (r.status === 0) return { check: 'test-audit'","if (r.status !== 1) return { check: 'test-audit'"]
// mutant: ["gate moment not passed","'--at', 'gate', '--base'","'--at', 'write', '--base'"]
// mutant: ["no record passes", "bad.push(`${p}: no mutation record", "ok.push(`${p}: no mutation record"]
// a .ts with nothing left once types and comments are stripped (audit/types.ts) has no logic to mutate
export const isTypeOnly = (src: string): boolean => { try { return stripTypeScriptTypes(src, { mode: 'strip' }).replace(/\/\*[\s\S]*?\*\/|\/\/[^\n]*/g, '').trim() === ''; } catch { return false; } };
export function checkMutation(c: Ctx): Row {
  // 2026-12-18 (Rodney): mutants run once, at fold and master (the ts3-merger agent); lane and RC gates need no mutation record
  // mutant: ["lane gate wants mutation records", "if (!c.fullTiming) return { check: 'mutation', status: 'PASS'", "if (false) return { check: 'mutation', status: 'PASS'"]
  if (!c.fullTiming) return { check: 'mutation', status: 'PASS', detail: ['not required on a lane / RC gate: mutants run once at fold and master'] };
  const bad: string[] = [], ok: string[] = [];
  const st = c.selftestText();
  for (const f of c.changes.filter(x => live(x) && isCore(x.path))) {
    const p = f.path, base = p.split('/').pop()!.replace(/\.(cs|ts)$/, ''), src = c.read(p) ?? '';
    // mutant: ["type-only exemption off", "if (p.endsWith('.ts') && isTypeOnly(src))", "if (false)"]
    if (p.endsWith('.ts') && isTypeOnly(src)) { ok.push(`${p} (type-only)`); continue; }
    const selfTest = p.endsWith('.ts') ? /self-check|self-test|--selftest/.test(src) || st.includes(base) : st.includes(base);
    if (!selfTest) { bad.push(`${p}: no selftest touches it`); continue; }
    let m = c.stamp('mutation', c.blob(p));
    // mutant: ["stale record accepted", "const why = m && recordStale(m, src, c.inputs?.(p));", "const why = undefined;"]
    const why = m && recordStale(m, src, c.inputs?.(p));
    if (why) { bad.push(`${p}: the mutation record is stale (${why}); rerun its mutants`); continue; }
    if (!m) { bad.push(`${p}: no mutation record for this version (run its mutants, then --record-mutation ${p} --killed N)`); continue; }
    const surv = (m.survived ?? 0) - (m.equivalent?.length ?? 0);
    if (m.ran !== true && c.fullTiming) bad.push(`${p}: mutation record was not written by a run (no ran: true); run node tools/harness/gate-check.ts --run-mutants ${p}`);
    else if (!(m.killed >= 1)) bad.push(`${p}: 0 killed mutants`);
    else if (surv > 0) bad.push(`${p}: ${surv} surviving mutant(s) not listed as equivalent`);
    else ok.push(`${p} (${m.killed} killed)`);
  }
  if (bad.length) return { check: 'mutation', status: 'FAIL', detail: bad };
  return { check: 'mutation', status: 'PASS', detail: ok.length ? ok : ['no core logic file changed'] };
}

export function checkDocs(c: Ctx): Row {
  const code = c.changes.some(x => live(x) && isCode(x.path));
  const miss: string[] = [];
  const docs = c.changes.filter(x => live(x) && /^docs\/[^/]+\.md$/.test(x.path) && !/^docs\/(index|registry)\.md$/.test(x.path));
  const txt = docs.map(d => c.read(d.path) ?? '').join('\n');
  if (code || docs.length) {
    if (!docs.length) miss.push('no design doc changed');
    if (!/pre-mortem/i.test(txt)) miss.push('no "pre-mortem" entry in the changed docs');
    if (!/static review/i.test(txt)) miss.push('no "static review" entry in the changed docs');
  }
  if (code) {
    if (!c.changes.some(x => x.path === 'PLAN.md')) miss.push('PLAN.md not touched');
    if (!c.changes.some(x => x.path === 'docs/data/fix-ledger.jsonl')) miss.push('docs/data/fix-ledger.jsonl not touched');
  }
  return { check: 'docs', status: miss.length ? 'FAIL' : 'PASS', detail: miss.length ? miss : [code ? 'doc has pre-mortem + static review; PLAN.md + ledger touched' : 'no code changed'] };
}

// Queues worth a dry-run for a branch: changed ones, plus ones naming a build the branch added/changed (builds.json) or a repro id it added/changed
// (repros.json). all = old behaviour for every queue (--all-queues). shortcut: repro.ts op changes are not matched (no per-op map), use --all-queues.
export function selectQueues(a: { changed: string[]; all: string[]; text: (q: string) => string; builds: string[]; repros: string[]; allQueues?: boolean }): string[] {
  if (a.allQueues) return [...a.all].sort();
  const sel = new Set(a.changed);
  const keys = [...a.builds.filter(Boolean), ...a.repros.filter(Boolean).map(r => `"${r}"`)];
  if (keys.length) for (const q of a.all) { const t = a.text(q); if (keys.some(k => t.includes(k))) sel.add(q); }
  return [...sel].sort();
}

// Changed queue files. A file byte-identical to the base's tip is not a change of this branch: with several merge bases (a lane that merged
// other branches) `git diff base...branch` picks one of them and lists every queue the base already holds.
export const changedQueues = (changes: Change[], oid: (p: string) => string | undefined, baseOid: (p: string) => string | undefined) =>
  changes.filter(x => live(x) && /^tools\/harness\/queues\/[^/]+\.json$/.test(x.path) && (!oid(x.path) || oid(x.path) !== baseOid(x.path))).map(x => x.path);

// A queue marked "edition": "steam" or "ea" pins packages that exist only on that edition's machine: the gate of the other edition leaves it out
// and lists it as SKIP (prove on one edition only: an EA proof counts for Steam and the other way round). No mark: the edition of its pinned
// game-copy files when all of them end in -steam167 or all in -ea169. No mark and mixed or no such pins = unknown = both (fail closed).
// mutant: ["pins ignored", "if (eds.size === 1) return eds.has('steam167') ? 'steam' : 'ea';", ""]
// mutant: ["mixed pins pick one", "if (eds.size === 1) return", "if (eds.size >= 1) return"]
export const queueEdition = (text: string | undefined): 'steam' | 'ea' | undefined => {
  let e: unknown; try { e = JSON.parse(text ?? '')?.edition; } catch { return undefined; /* the dry run reports a broken file */ }
  if (e === 'steam' || e === 'ea') return e;
  const eds = new Set([...(text ?? '').matchAll(/"game-copy\/[^"]*-(steam167|ea169)"/g)].map(m => m[1]));
  if (eds.size === 1) return eds.has('steam167') ? 'steam' : 'ea';
  return undefined;
};
// mutant: ["edition mark ignored", "return !e || (e === 'steam') === steam;", "return true;"]
// mutant: ["edition mark reversed", "(e === 'steam') === steam", "(e === 'steam') !== steam"]
export const forEdition = (text: string | undefined, steam = isSteamGame()): boolean => {
  const e = queueEdition(text);
  return !e || (e === 'steam') === steam;
};

// every item run once, at most `jobs` at a time
export async function runPool<T>(items: T[], jobs: number, one: (x: T) => Promise<void>): Promise<void> {
  let i = 0; await Promise.all(Array.from({ length: Math.max(1, Math.min(jobs || MAX_JOBS, MAX_JOBS, items.length)) }, async () => { while (i < items.length) await one(items[i++]); }));
}

// slot: a machine-wide heavy slot (selftest-lock.ts acquireHeavy) held around each worker; a worker's whole tree dies on timeout, exit and signals
export function dryRunner(wt: string, memo: string, timeoutMs = DRY_TIMEOUT_MS, script = 'tools/harness/queue.ts', slot?: () => Promise<() => void>, base?: string) {
  guardExit(releaseAll);
  const one = (q: string) => new Promise<{ ok: boolean; out: string }>(res => {
    const p = track(spawn(process.execPath, ['--import', pathToFileURL(join(import.meta.dirname, 'dryrun-memo.ts')).href, script, q, '--dry-run'], { cwd: wt, windowsHide: true, env: { ...process.env, TS3_DRYRUN_MEMO: memo, ...(base && { TS3_AUDIT_BASE: base }) } }));
    try { if (p.pid) setPriority(p.pid, constants.priority.PRIORITY_LOW); } catch { /* best effort */ }
    let out = '', late = false; p.stdout.on('data', d => out += d); p.stderr.on('data', d => out += d);
    const t = setTimeout(() => { late = true; killTree(p.pid!); }, timeoutMs);
    p.on('close', code => { clearTimeout(t); res({ ok: code === 0 && !late, out: late ? `${out}\ndry-run killed after ${timeoutMs / 1000} s` : out }); });
    p.on('error', e => { clearTimeout(t); res({ ok: false, out: String(e) }); });
  });
  return async (q: string) => { const rel = slot ? await slot() : () => {}; try { return await one(q); } finally { rel(); } };
}

export function checkBuild(c: Ctx): Row {
  const miss: string[] = [];
  const nat = c.changes.some(x => live(x) && /^(native\/|mods\/)/.test(x.path) && !/\.md$/.test(x.path));
  if (nat && !c.buildsAdded.some(l => l.includes(c.slug))) miss.push(`native/mods changed but docs/data/builds.json gained no row naming "${c.slug}" (<kind>.<lane>-<mmdd>)`);
  const qs = (c.queuesToRun ? c.queuesToRun() : c.changes.filter(x => live(x) && /^tools\/harness\/queues\/[^/]+\.json$/.test(x.path)).map(x => x.path)).map(path => ({ path }));
  const unread: string[] = [];
  for (const q of qs) { const r = c.dryRun(q.path); unread.push(...[...r.out.matchAll(/^dry-run: skipped (.+?): E[A-Z]+ /gm)].map(m => m[1])); if (!r.ok) miss.push(`${q.path}: --dry-run failed: ${errorLine(r.out)}${c.saveLog ? `; full output: ${c.saveLog(q.path, r.out)}` : ''}`); }
  const skip = (c.skipped?.() ?? []).map(s => `${s.path}: SKIP (other edition: ${s.edition})`);
  return { check: 'build+queues', status: miss.length ? 'FAIL' : 'PASS', detail: [...(miss.length ? miss : [`${nat ? 'builds.json row ok; ' : ''}${qs.length} queue(s) dry-run ok`]), ...(unread.length ? [`${unread.length} read(s) skipped in dry-run: ${[...new Set(unread)].join(', ')}`] : []), ...skip] };
}

// mutant: ["household detail drops the first site", "detail: bad.length ? bad.slice(0, 12)", "detail: bad.length ? bad.slice(1, 12)"]
// mutant: ["review row FAIL/WARN swapped", "status: c.fullTiming ? 'FAIL' : 'WARN'", "status: c.fullTiming ? 'WARN' : 'FAIL'"]
// mutant: ["review stamp for another sha passes", "s?.verdict === 'PASS' && s.sha === c.head", "s?.verdict === 'PASS'"]
// mutant: ["reviewer FAIL verdict passes", "if (s?.verdict === 'PASS' && s.sha", "if (s && s.sha"]
// mutant: ["review stamp key not the head", "c.stamp('gate', `${c.head}.review`)", "c.stamp('gate', `review`)"]
// mutant: ["review row dropped", "checkAudit(c), checkReview(c)]", "checkAudit(c)]"]
// 5 household (rules-to-code L8): WARN (FAIL left out, see header), via tools/hh-lint.ts (teleport/fake/save site without exemption; exemption creep onto other kinds)
export function checkHousehold(c: Ctx): Row {
  const bad: string[] = [];
  for (const f of c.changes.filter(x => live(x) && /^(mods|native)\/.*\.(cs|cpp|h)$/.test(x.path)))
    bad.push(...lintHousehold(f.path, (c.read(f.path) ?? '').split('\n'), c.added(f.path)));
  return { check: 'household', status: bad.length ? 'WARN' : 'PASS', detail: bad.length ? bad.slice(0, 12).concat(bad.length > 12 ? [`... ${bad.length - 12} more`] : []) : ['no unexempted teleport/fake/save site, no exemption creep'] };
}

// 7 review (rules-to-code L7): ts3-rule-reviewer stamp for the head (.claude/hooks/rule-review-stamp.ts writes probe-out/gate/<sha>.review.json)
export function checkReview(c: Ctx): Row {
  const s = c.stamp('gate', `${c.head}.review`);
  if (s?.verdict === 'PASS' && s.sha === c.head) return { check: 'review', status: 'PASS', detail: ['ts3-rule-reviewer PASS stamp for the head'] };
  const why = s ? `reviewer said ${s.verdict} for ${String(s.sha).slice(0, 10)}` : `no probe-out/gate/${c.head.slice(0, 10)}....review.json`;
  return { check: 'review', status: c.fullTiming ? 'FAIL' : 'WARN', detail: [`${why}: run ts3-rule-reviewer on this head (its last line VERDICT: PASS sha=<head>)${c.fullTiming ? '' : ' before the fold'}`] };
}

export function checkTip(head: string, tip: string, edits: string[]): Row {
  if (tip !== head) return { check: 'tip', status: 'FAIL', detail: [`the branch moved during the gate (${head.slice(0, 10)} to ${tip.slice(0, 10)}): run it again`] };
  return { check: 'tip', status: edits.length ? 'WARN' : 'PASS', detail: edits.length ? [`the worktree has uncommitted edits the dry-runs may have read: ${edits.slice(0, 5).join('; ')}`] : ['branch tip unchanged, worktree clean'] };
}

// docs/1015 F4: local tip vs the dev remote's tip (undefined = not on dev); how = where the remote tip came from
// mutant: ["pushed always", "if (remote === local) return", "if (true) return"]
// mutant: ["unpushed never fails", "status: fullTiming ? 'FAIL' : 'WARN'", "status: 'WARN'"]
export function checkPushed(branch: string, local: string, remote: string | undefined, how: string, fullTiming: boolean, driver: string | undefined): Row {
  const drv = driver ? [] : ['merge.keyed-json.driver is not set in this clone: builds.json / repros.json merge as text (node tools/harness/cleanup.ts gate sets it)'];
  if (remote === local) return { check: 'pushed', status: drv.length ? 'WARN' : 'PASS', detail: [`${branch} is on dev at ${local.slice(0, 10)} (${how})`, ...drv] };
  const what = remote ? `dev has ${remote.slice(0, 10)}, local ${local.slice(0, 10)}` : 'not on dev';
  return { check: 'pushed', status: fullTiming ? 'FAIL' : 'WARN', detail: [`${branch} ${what} (${how}): push it with the token helper (AGENTS.md); one disk must not hold the only copy`, ...drv] };
}

// docs/1015 F7: my changed tools files vs other unmerged dev branches' changed files
// mutant: ["also-changed blind", "const hit = o.files.filter(f => mine.has(f));", "const hit: string[] = [];"]
export function checkAlsoChanged(myFiles: string[], others: { branch: string; files: string[] }[]): Row {
  const mine = new Set(myFiles.filter(f => f.startsWith('tools/'))), warn: string[] = [];
  for (const o of others) {
    const hit = o.files.filter(f => mine.has(f));
    if (hit.length) warn.push(`${o.branch}: ${hit.slice(0, 4).join(', ')}${hit.length > 4 ? ` +${hit.length - 4}` : ''}`);
  }
  return { check: 'also-changed', status: warn.length ? 'WARN' : 'PASS', detail: warn.length ? ['other unmerged dev branches change the same tools files (who fixes what? merge or rebase on theirs first):', ...warn.slice(0, 10)] : [`no other unmerged dev branch of the last 3 days changes these ${mine.size} tools file(s)`] };
}

// docs/1015 F5: per merge commit, the files both parents changed since their merge base; result equal to one parent = that side taken
export type MergeFile = { path: string; base?: string; p1?: string; p2?: string; result?: string };
// mutant: ["side check blind", "if (f.result === f.p1 && f.p2 !== f.base) took = 'first';", "if (false) took = 'first';"]
// mutant: ["theirs side blind", "else if (f.result === f.p2 && f.p1 !== f.base) took = 'second';", "else if (false) took = 'second';"]
// mutant: ["Side: escape ignored", "if (took && !ok.has(f.path))", "if (took)"]
export function checkSide(merges: { sha: string; body: string; files: MergeFile[] }[]): Row {
  const warn: string[] = [];
  for (const m of merges) {
    const ok = new Set([...m.body.matchAll(/^Side: ([^:\n]+):\s*\S/gm)].map(x => x[1].trim()));
    for (const f of m.files) {
      if (f.p1 === f.p2) continue;   // both sides ended equal: nothing to take
      let took = '';
      if (f.result === f.p1 && f.p2 !== f.base) took = 'first';
      else if (f.result === f.p2 && f.p1 !== f.base) took = 'second';
      if (took && !ok.has(f.path)) warn.push(`${m.sha.slice(0, 10)} ${f.path}: result equals the ${took} parent, the other parent's change is dropped (3-way merge it, or add 'Side: ${f.path}: <reason>' to the commit body)`);
    }
  }
  return { check: 'side', status: warn.length ? 'WARN' : 'PASS', detail: warn.length ? warn.slice(0, 12) : [`${merges.length} merge commit(s): no file took one side`] };
}

// docs/1014 #5: the gate-moment audit rules (25 save matrix, 59 flake) run here; test-audit.ts --at gate exits 2 on a violation.
// This checkout's test-audit.ts audits the branch worktree (--repo): a branch made before --at gate existed is still audited.
export function gateAudit(repo: string, base: string, queues: string[], script = join(import.meta.dirname, 'test-audit.ts')) {
  const r = spawnSync(process.execPath, [script, '--at', 'gate', '--base', base, '--repo', repo, ...queues], { encoding: 'utf8', windowsHide: true, timeout: 300_000, maxBuffer: 64 << 20 });
  return { status: r.status, out: `${r.stdout ?? ''}${r.stderr ?? ''}` };
}
export function checkAudit(c: Ctx): Row {
  const r = c.audit(), ls = r.out.split('\n').filter(l => /^[VP] /.test(l)), v = ls.filter(l => l.startsWith('V '));
  if (r.status === 0) return { check: 'test-audit', status: 'PASS', detail: [`gate rules: ${v.length} violation(s), ${ls.length - v.length} proposal(s)`] };
  return { check: 'test-audit', status: 'FAIL', detail: r.status === 2 && v.length ? v : [`test-audit.ts --at gate did not finish (exit ${r.status}): ${r.out.trim().split('\n').slice(-2).join(' | ').slice(0, 220)}`] };
}
// docs/1015 (12-12): a killed --run-mutants run left mutated files in a worktree; a changed file whose content (head commit or
// worktree) equals a recorded mutant (mutation records' mutantHashes), or an open inflight journal, FAILs the gate
// mutant: ["mutant-left blind", "if (t !== undefined && hashes.has(textHash(t)))", "if (false)"]
export function checkMutantLeft(files: { path: string; texts: (string | undefined)[] }[], hashes: Set<string>, inflight: string[]): Row {
  const bad: string[] = inflight.map(f => `${f}: a --run-mutants run was killed mid-mutant (open journal); the next --run-mutants run repairs it`);
  for (const { path, texts } of files) for (const t of texts) if (t !== undefined && hashes.has(textHash(t))) { bad.push(`${path}: content equals a recorded mutant (a killed --run-mutants run?); git checkout/restore it`); break; }
  return { check: 'mutant-left', status: bad.length ? 'FAIL' : 'PASS', detail: bad.length ? bad.slice(0, 10) : [`${files.length} changed file(s): none is a recorded mutant`] };
}
export function mutantState(mutDir: string): { hashes: Set<string>; inflight: string[] } {
  const hashes = new Set<string>(), inflight: string[] = [];
  if (existsSync(mutDir)) for (const n of readdirSync(mutDir).filter(x => x.endsWith('.json'))) { try { for (const h of JSON.parse(readFileSync(join(mutDir, n), 'utf8')).mutantHashes ?? []) hashes.add(h); } catch { /* not a record */ } }
  const id = inflightDir(mutDir);
  if (existsSync(id)) for (const n of readdirSync(id).filter(x => x.endsWith('.json'))) { try { inflight.push(JSON.parse(readFileSync(join(id, n), 'utf8')).file); } catch { /* torn */ } }
  return { hashes, inflight };
}
export const runChecks = (c: Ctx): Row[] => [checkSelftest(c), checkMutation(c), checkDocs(c), checkBuild(c), checkHousehold(c), checkAudit(c), checkReview(c)];

// One-off waiver (Rodney 2026-12-24; same form as the second fold's of 12-22): the mutation row of this one fold, for the one head named in the note on refs/notes/waivers
// ({"check":"mutation","branch","sha","who","date","reason"}). A note sits outside the tree, so recording it does not move the head.
const WAIVER_BRANCH = 'merge/third-fold-1223';
// Only runs owed on these gate tools are waived: a survivor, or a finding on any other file, keeps the whole row FAIL.
const WAIVER_FILES = ['tools/harness/gate-check.ts', 'tools/pr-preflight.ts', 'tools/selftest-all.ts'];
// v0.3.7 merge only (Rodney 2026-12-27): files whose record is missing because of v0.3.7's own changes. Not listed, so still owed:
// files changed only by conflict resolution or gate-row fixes (BurntTileFloorCore, FarSceneCore, apply-tuning-gate, clock-hour-core).
const V037_BRANCH = 'merge/v037-into-master-1227';
const V037_FILES = [
  'mods/ts3fixes/src/AgeUpAbortCore.cs',
  'mods/ts3fixes/src/BartenderCountCore.cs',
  'mods/ts3fixes/src/BoobyTrapSnitchCore.cs',
  'mods/ts3fixes/src/CareerEventCore.cs',
  'mods/ts3fixes/src/CelFix1214Core.cs',
  'mods/ts3fixes/src/DaycareFix1215Core.cs',
  'mods/ts3fixes/src/DesignerCookMetricCore.cs',
  'mods/ts3fixes/src/DiscSkillThrowCore.cs',
  'mods/ts3fixes/src/EaCachesCore.cs',
  'mods/ts3fixes/src/FairyFix1215Core.cs',
  'mods/ts3fixes/src/FirewalkSkillCore.cs',
  'mods/ts3fixes/src/GhostHunterFix1215Core.cs',
  'mods/ts3fixes/src/GhostLifeCore.cs',
  'mods/ts3fixes/src/HouseboatNoDestCore.cs',
  'mods/ts3fixes/src/IdentitySerialCore.cs',
  'mods/ts3fixes/src/ImaginaryFriendFix1215Core.cs',
  'mods/ts3fixes/src/InUseSweepCore.cs',
  'mods/ts3fixes/src/JazzParamRemapCore.cs',
  'mods/ts3fixes/src/NullSimGuardCore.cs',
  'mods/ts3fixes/src/ObjFailMemoCore.cs',
  'mods/ts3fixes/src/OppFix1215Core.cs',
  'mods/ts3fixes/src/OutfitIdxSyncCore.cs',
  'mods/ts3fixes/src/OverwatchProbeCore.cs',
  'mods/ts3fixes/src/PanicDrownTimerCore.cs',
  'mods/ts3fixes/src/PerformerFix1216Core.cs',
  'mods/ts3fixes/src/PetSaveChessCore.cs',
  'mods/ts3fixes/src/RegRoleNullCore.cs',
  'mods/ts3fixes/src/ResortWorkerMotiveCore.cs',
  'mods/ts3fixes/src/SaveStaleFlag1216Core.cs',
  'mods/ts3fixes/src/SeasonsFix1215Core.cs',
  'mods/ts3fixes/src/ShowFix1215Core.cs',
  'mods/ts3fixes/src/SpellChanceCore.cs',
  'mods/ts3fixes/src/TraitWeightsCore.cs',
  'tools/check-docs-code.ts',
  'tools/ea-ini.ts',
  'tools/harness/build-agent.ts',
  'tools/harness/fix-repro-check.ts',
  'tools/harness/fixes-require.ts',
  'tools/harness/gate-check.ts',
  'tools/harness/queue.ts',
  'tools/harness/repro-loop.ts',
  'tools/harness/repro.ts',
  'tools/harness/rewind-smoke.ts',
  'tools/harness/save-matrix.ts',
  'tools/harness/setup-retry.ts',
  'tools/harness/walk-target.ts',
  'tools/selftest-all.ts',
  'tools/selftest-trace.ts',
  'tools/setup/build-fixes.ts',
  'tools/static/check-live-map.ts',
  'tools/swap-stack-audit.ts',
  'tools/waiting-hook-locals.ts',
  // Changed after the list above was made; approved by Rodney 2026-12-27 for this merge only: "Great merge it. Skip mutant"
  'tools/builds.ts',
  'tools/harness/audit/pins.ts',
  'tools/harness/test-audit.ts',
];
export function applyWaiver(rows: Row[], w: any, branch: string, head: string): Row[] {
  const files = branch === WAIVER_BRANCH ? WAIVER_FILES : branch === V037_BRANCH ? V037_FILES : [];
  const good = files.length > 0 && w?.check === 'mutation' && w.branch === branch && w.sha === head && w.who && w.date && w.reason;
  const file = (d: string) => d.split(': ')[0];
  const owed = (d: string) => files.includes(file(d)) && /: (no mutation record|the mutation record is stale)/.test(d);
  // mutant: ["waiver covers any file", "r.detail.every(owed)", "true"]
  return rows.map(r => good && r.check === 'mutation' && r.status === 'FAIL' && r.detail.every(owed) ? { check: r.check, status: 'WAIVED', detail: [`waived by ${w.who} on ${w.date}: ${w.reason}`, ...r.detail.map(d => `not run: ${file(d)}`)] } : r);
}
const waiverNote = (root: string, sha: string): any => { try { return JSON.parse(git(root, 'notes', '--ref=waivers', 'show', sha)); } catch { return undefined; } };


// ---------------------------------------------------------------- real repo wiring
const git = (cwd: string, ...a: string[]) => execFileSync('git', ['-C', cwd, ...a], { encoding: 'utf8', windowsHide: true, maxBuffer: 1 << 28 });
// N3 (docs/1015): a gate pass is also a git note on the gated commit (refs/notes/gates), outside the tree so it cannot change what it gates;
// probe-out stays per machine, the note travels with `git push dev refs/notes/gates` (ts3-merger.md pushes it with master).
// mutant: ["gate note on the wrong ref", "'notes', '--ref=gates', 'add'", "'notes', 'add'"]
export const noteGate = (root: string, sha: string, rec: object) => git(root, 'notes', '--ref=gates', 'add', '-f', '-m', JSON.stringify(rec), sha);
export const mainRoot = (cwd: string) => dirname(resolve(cwd, git(cwd, 'rev-parse', '--git-common-dir').trim()));
export const slugOf = (b: string) => b.replace(/^[^/]+\//, '');

function worktreeOf(root: string, branch: string): string | undefined {
  let cur = '';
  for (const l of git(root, 'worktree', 'list', '--porcelain').split('\n')) {
    if (l.startsWith('worktree ')) cur = l.slice(9);
    if (l === `branch refs/heads/${branch}`) return cur;
  }
}

let storeFetched: boolean | undefined;
function build(root: string, branch: string, base: string, allQueues = false, jobs = 4): Ctx {
  const main = mainRoot(root), head = git(root, 'rev-parse', branch).trim(), tree = git(root, 'rev-parse', `${branch}^{tree}`).trim();
  const changes = git(root, 'diff', '--name-status', '-M', `${base}...${branch}`).split('\n').filter(Boolean).map(l => { const p = l.split('\t'); return { status: p[0], path: p[p.length - 1] }; });
  const show = (p: string) => { try { return git(root, 'show', `${branch}:${p}`); } catch { return undefined; } };
  const diffCache = new Map<string, { line: number; text: string }[]>();
  const added = (p: string) => {
    if (!diffCache.has(p)) {
      const out: { line: number; text: string }[] = []; let n = 0;
      for (const l of git(root, 'diff', '-U0', `${base}...${branch}`, '--', p).split('\n')) {
        const h = /^@@ -\S+ \+(\d+)/.exec(l); if (h) { n = +h[1]; continue; }
        if (l.startsWith('+') && !l.startsWith('+++')) out.push({ line: n++, text: l.slice(1) });
      }
      diffCache.set(p, out);
    }
    return diffCache.get(p)!;
  };
  let st: string | undefined;
  const dry = new Map<string, { ok: boolean; out: string }>();
  const mb = git(root, 'merge-base', base, branch).trim();
  const at = (ref: string, p: string) => { try { return git(root, 'show', `${ref}:${p}`); } catch { return undefined; } };
  const arr = (t: string | undefined, k?: string): any[] => { try { const j = JSON.parse(t ?? 'null'); return (k ? j?.[k] : j) ?? []; } catch { return []; } };
  const changedBy = (p: string, k: string | undefined, key: string, addedOnly = false): string[] => {
    const old = new Map(arr(at(mb, p), k).map(x => [x[key], JSON.stringify(x)]));
    return arr(show(p), k).filter(x => addedOnly ? !old.has(x[key]) : old.get(x[key]) !== JSON.stringify(x)).map(x => x[key] as string);
  };
  const allQ = git(root, 'ls-tree', '--name-only', branch, 'tools/harness/queues/').split('\n').filter(x => /\.json$/.test(x));
  // one git process for all queue texts (1200+ separate git show calls cost ~1 min)
  let qt: Map<string, string> | undefined;
  const qtext = () => qt ??= (() => {
    const m = new Map<string, string>(); const buf = execFileSync('git', ['-C', root, 'cat-file', '--batch'], { windowsHide: true, input: allQ.map(q => `${branch}:${q}`).join('\n') + '\n', maxBuffer: 1 << 30 }); let o = 0;
    for (const q of allQ) { const nl = buf.indexOf(10, o), n = +buf.toString('latin1', o, nl).split(' ')[2]; m.set(q, buf.toString('latin1', nl + 1, nl + 1 + n)); o = nl + 1 + n + 1; }
    return m;
  })();
  const oids = (ref: string) => new Map(git(root, 'ls-tree', ref, 'tools/harness/queues/').split('\n').filter(Boolean).map(l => { const [m, p] = l.split('\t'); return [p, m.split(' ')[2]]; }));
  const ours = oids(branch), theirs = oids(base);
  const picked = selectQueues({ changed: changedQueues(changes, p => ours.get(p), p => theirs.get(p)), all: allQ, text: q => qtext().get(q) ?? '',
    builds: changedBy('docs/data/builds.json', 'builds', 'name', true), repros: changedBy('tools/harness/repros.json', undefined, 'id'), allQueues });
  const queues = picked.filter(q => forEdition(qtext().get(q))), skipped = picked.filter(q => !queues.includes(q)).map(path => ({ path, edition: queueEdition(qtext().get(path))! }));
  return {
    head, tree, slug: slugOf(branch), changes, read: show, added,
    blob: p => git(root, 'rev-parse', `${branch}:${p}`).trim(),
    // mutant: ["gate inputs never computed", "return w ? inputsHash(w, p) : undefined;", "return undefined;"]
    inputs: p => { const w = worktreeOf(root, branch); return w ? inputsHash(w, p) : undefined; },
    // local record first, then the shared store on the dev remote (fetched once, only when a mutation record is asked for)
    // mutant: ["store serves selftest stamps", "if (kind !== 'mutation') return undefined;", ""]
    stamp: (kind, key) => {
      try { return JSON.parse(readFileSync(join(main, 'probe-out', kind, `${key}.json`), 'utf8')); } catch { /* not local */ }
      if (kind !== 'mutation') return undefined;
      storeFetched ??= fetchStore(root);
      return storeFetched ? readStored(root, key) : undefined;
    },
    // a log that cannot be written must not hide the FAIL it belongs to
    saveLog: (q, out) => { const f = join(main, 'probe-out', 'gate', `${slugOf(branch)}.${basename(q, '.json')}.dryrun.log`); try { mkdirSync(dirname(f), { recursive: true }); writeFileSync(f, redact(out)); return f; } catch (e) { return `not saved (${(e as Error).message})`; } },
    buildsAdded: added('docs/data/builds.json').map(a => a.text),
    dryRun: q => dry.get(q) ?? { ok: false, out: `dry-run of ${q} not run (prefetch missing)` },
    queuesToRun: () => queues, skipped: () => skipped,
    prefetch: async qs => {
      const wt = worktreeOf(root, branch);
      if (!wt) { for (const q of qs) dry.set(q, { ok: false, out: `no worktree has ${branch} checked out: cannot dry-run ${q}` }); return; }
      const run = dryRunner(wt, join(main, 'probe-out', 'gate-memo'), DRY_TIMEOUT_MS, 'tools/harness/queue.ts', () => acquireHeavy(main, `gate-check ${slugOf(branch)}`), base);
      await runPool(qs, jobs, async q => { const t0 = Date.now(), r = await run(q); dry.set(q, r); if (Date.now() - t0 > 60_000) console.error(`slow dry-run ${Math.round((Date.now() - t0) / 1000)} s: ${q}`); });
    },
    audit: () => { const wt = worktreeOf(root, branch); return wt ? gateAudit(wt, base, allQ.filter(q => qtext().get(q)?.includes('"saveMatrix"')).map(q => join(wt, q))) : { status: null, out: `no worktree has ${branch} checked out: cannot run test-audit --at gate` }; },
    selftestText: () => st ??= git(root, 'grep', '-h', '-I', '', branch, '--', 'tools/selftest') ,
  };
}

// queues/lenovo/ is outside the dry-run selection: say so in every gate. No queue there = no row (never a PASS).
// mutant: ["lenovo row passes", "check: 'lenovo', status: 'WARN'", "check: 'lenovo', status: 'PASS'"]
// mutant: ["lenovo row dropped", "return q.length ? [{ check: 'lenovo'", "return q.length < 0 ? [{ check: 'lenovo'"]
// mutant: ["lenovo row without queues", "return q.length ? [{ check: 'lenovo'", "return q.length >= 0 ? [{ check: 'lenovo'"]
export function checkLenovo(paths: string[]): Row[] {
  const q = paths.filter(p => p.endsWith('.json')).map(p => p.replace(/^.*\/|\.json$/g, ''));
  return q.length ? [{ check: 'lenovo', status: 'WARN', detail: [`${q.length} queue(s) in queues/lenovo/ not checked on this machine: ${q.join(', ')}`] }] : [];
}

// the dev remote's tip of a branch: ls-remote with the token (never printed: the shell helper reads $PERSONAL_GITHUB_TOKEN), else the fetched ref
export function devTip(root: string, branch: string): { tip?: string; how: string } {
  if (!git(root, 'remote').split(/\s+/).includes('dev')) return { how: 'no dev remote' };
  if (process.env.PERSONAL_GITHUB_TOKEN) try {
    const out = execFileSync('git', ['-C', root, '-c', 'credential.helper=', '-c', 'credential.helper=!f(){ echo username=x-access-token; echo "password=$PERSONAL_GITHUB_TOKEN"; }; f', 'ls-remote', 'dev', `refs/heads/${branch}`], { encoding: 'utf8', windowsHide: true, timeout: 60_000, stdio: ['ignore', 'pipe', 'pipe'] });
    return { tip: out.split(/\s/)[0] || undefined, how: 'ls-remote' };
  } catch { /* offline: the fetched ref */ }
  try { return { tip: git(root, 'rev-parse', '--verify', '-q', `refs/remotes/dev/${branch}`).trim(), how: 'fetched ref, may be stale' }; } catch { return { how: 'fetched refs' }; }
}

// rows 6-9 (git only): pushed, also-changed, side, lenovo
function pipelineRows(root: string, branch: string, base: string, head: string, fullTiming: boolean, changes: Change[]): Row[] {
  let driver: string | undefined; try { driver = git(root, 'config', '--get', 'merge.keyed-json.driver').trim() || undefined; } catch { /* unset */ }
  const t = devTip(root, branch), rows = [checkPushed(branch, head, t.tip, t.how, fullTiming, driver)];
  const mine = changes.filter(live).map(x => x.path);
  const others: { branch: string; files: string[] }[] = [];
  if (mine.some(f => f.startsWith('tools/'))) {
    const since = Date.now() / 1000 - 3 * 86400;
    for (const l of git(root, 'for-each-ref', 'refs/remotes/dev', '--format=%(refname:short) %(committerdate:unix)').split('\n').filter(Boolean)) {
      const [ref, at] = l.split(' '), name = ref.replace(/^dev\//, '');
      if (+at < since || name === branch || name === 'HEAD' || name === 'master' || name === 'dev') continue;
      try { execFileSync('git', ['-C', root, 'merge-base', '--is-ancestor', ref, base], { stdio: 'ignore', windowsHide: true }); continue; } catch { /* unmerged */ }
      try { execFileSync('git', ['-C', root, 'merge-base', '--is-ancestor', ref, branch], { stdio: 'ignore', windowsHide: true }); continue; } catch { /* not in mine either */ }
      try { others.push({ branch: name, files: git(root, 'diff', '--name-only', `${base}...${ref}`).split('\n').filter(Boolean) }); } catch { /* unrelated history */ }
    }
  }
  rows.push(checkAlsoChanged(mine, others));
  const tree = new Map<string, Map<string, string>>();
  const blobs = (ref: string) => { let m = tree.get(ref); if (!m) { m = new Map(git(root, 'ls-tree', '-r', ref).split('\n').filter(Boolean).map(l => { const [meta, p] = l.split('\t'); return [p, meta.split(' ')[2]]; })); tree.set(ref, m); } return m; };
  const merges = git(root, 'rev-list', '--merges', `${base}..${branch}`).split('\n').filter(Boolean).map(sha => {
    const [, p1, p2] = git(root, 'rev-list', '--parents', '-n', '1', sha).trim().split(' ');
    let files: MergeFile[] = [];
    try {
      const mb = git(root, 'merge-base', p1, p2).trim(), ch = (r: string) => new Set(git(root, 'diff', '--name-only', mb, r).split('\n').filter(Boolean));
      const a = ch(p1), both = [...ch(p2)].filter(f => a.has(f));
      files = both.map(f => ({ path: f, base: blobs(mb).get(f), p1: blobs(p1).get(f), p2: blobs(p2).get(f), result: blobs(sha).get(f) }));
    } catch { /* no merge base */ }
    return { sha, body: git(root, 'log', '-1', '--format=%B', sha), files };
  });
  rows.push(checkSide(merges), ...checkLenovo(git(root, 'ls-tree', '--name-only', branch, 'tools/harness/queues/lenovo/').split('\n')));
  return rows;
}

function render(rows: Row[]): string {
  return rows.map(r => `${r.status.padEnd(4)} ${r.check.padEnd(13)} ${r.detail[0]}${r.detail.slice(1).map(d => `\n${' '.repeat(19)}${d}`).join('')}`).join('\n');
}

// ---------------------------------------------------------------- self-check
async function selfCheck() {
  cleanGitEnv();
  const ok = (c: boolean, w: string) => { if (!c) { console.error(`self-check FAILED: ${w}`); process.exit(1); } };
  const mk = (o: Partial<Ctx> = {}): Ctx => ({
    head: 'abc1234567', tree: 'tree1234567', slug: 'lane-1210', changes: [], read: () => '', added: () => [], blob: p => `blob-${p}`, stamp: () => undefined, buildsAdded: [],
    dryRun: () => ({ ok: true, out: '' }), selftestText: () => 'FooCore selftest', audit: () => ({ status: 0, out: '' }), ...o,
  });
  const ch = (...p: string[]): Change[] => p.map(path => ({ status: 'M', path }));
  // 1 selftest
  ok(checkSelftest(mk()).status === 'FAIL', 'no stamp fails');
  ok(checkSelftest(mk({ stamp: () => ({ pass: 90, fail: 1 }) })).status === 'FAIL', 'fail stamp fails');
  ok(checkSelftest(mk({ stamp: () => ({ pass: 80, fail: 0, partial: true, timing: 'run' }) })).status === 'FAIL', 'partial stamp (--changed / --only) refused');
  { const inc = { pass: 12, fail: 0, partial: true, scope: 'incremental', baseSha: 'a'.repeat(40), selectedN: 12, totalN: 626, timing: 'deferred', deferred: [] };
    const st = (o: object = inc) => (_k: string, key: string) => key === 'tree1234567.incremental' ? { ...o } : undefined;
    const lane = checkSelftest(mk({ stamp: st() }));
    ok(lane.status === 'PASS' && /incremental: 12 of 626/.test(lane.detail[0]), `lane / RC gate accepts an incremental stamp: ${lane.detail}`);
    ok(checkSelftest(mk({ stamp: st(), fullTiming: true })).status === 'FAIL', 'fold / master / release gate refuses it');
    ok(checkSelftest(mk({ stamp: st({ ...inc, partial: false, timing: 'run' }), fullTiming: true })).status === 'FAIL', 'fold / master / release gate refuses even a complete incremental stamp with TIMING run');
    ok(checkSelftest(mk({ stamp: st({ ...inc, partial: false }) })).status === 'PASS', 'incremental stamp that selected every script (not partial) passes');
    ok(checkSelftest(mk({ head: 'a'.repeat(40), stamp: st() })).status === 'FAIL', 'baseSha = head (--base HEAD, empty diff) refused');
    ok(checkSelftest(mk({ stamp: st({ ...inc, baseSha: undefined }) })).status === 'FAIL' && checkSelftest(mk({ stamp: st({ ...inc, fail: 1 }) })).status === 'FAIL' && checkSelftest(mk({ stamp: st({ ...inc, scope: undefined }) })).status === 'FAIL', 'incremental stamp without baseSha / with a FAIL / without scope refused'); }
  // TIMING deferred: a lane gate accepts it (and says so), a fold / merge / release gate (fullTiming) refuses it with the command to run
  const dst = () => ({ pass: 80, fail: 0, timing: 'deferred', deferred: ['tools/t.ts'] }), lane = checkSelftest(mk({ stamp: dst }));
  ok(lane.status === 'PASS' && /TIMING deferred \(1 checks, lane stamp: accepted\)/.test(lane.detail[0]), `lane accepts deferred: ${lane.detail}`);
  const full = checkSelftest(mk({ stamp: dst, fullTiming: true }));
  ok(full.status === 'FAIL' && full.detail[0].includes('selftest-all.ts --timing'), `fold gate refuses deferred: ${full.detail}`);
  ok(checkSelftest(mk({ stamp: () => ({ pass: 90, fail: 0, timing: 'run' }), fullTiming: true })).status === 'PASS', 'fold gate: full stamp passes');
  ok(checkSelftest(mk({ stamp: (k, key) => key === 'tree1234567' ? { pass: 90, fail: 0 } : undefined })).status === 'PASS', 'green stamp passes');
  // docs/1015 F1: a carried stamp passes lane and fold gates, not the merge to master / a release
  { const cst = () => ({ pass: 90, fail: 0, timing: 'run', carriedFrom: 'c0ffee12345', rerun: ['tools/a.ts'] });
    const ln = checkSelftest(mk({ stamp: cst })), fo = checkSelftest(mk({ stamp: cst, fullTiming: true })), ms = checkSelftest(mk({ stamp: cst, fullTiming: true, freshStamp: true }));
    ok(ln.status === 'PASS' && /carried from c0ffee1234, 1 rerun/.test(ln.detail[0]) && fo.status === 'PASS', `carried stamp: lane + fold gates pass: ${ln.detail} | ${fo.detail}`);
    ok(ms.status === 'FAIL' && /fresh full run/.test(ms.detail[0]), `carried stamp: master merge refuses: ${ms.detail}`);
    ok(checkSelftest(mk({ stamp: () => ({ pass: 90, fail: 0, timing: 'run' }), fullTiming: true, freshStamp: true })).status === 'PASS', 'fresh full stamp passes the master merge');
    // docs/1015 §11: scoped TIMING (every non-TIMING check fresh, unreached TIMING carried) passes every gate, named in the detail
    { const r = checkSelftest(mk({ stamp: () => ({ pass: 90, fail: 0, timing: 'run', timingCarriedFrom: 'beef001234ab', timingCarried: ['a', 'b'] }), fullTiming: true, freshStamp: true })); ok(r.status === 'PASS' && /TIMING scoped \(2 carried from beef001234\)/.test(r.detail[0]), `scoped TIMING stamp passes the master merge: ${r.detail}`); }
    ok(freshStampGate(true, 'feature/x-1212', 'master') && freshStampGate(true, 'release/1.2', 'fold/x') && !freshStampGate(true, 'feature/x', 'fold/clouding-1212') && !freshStampGate(false, 'feature/x', 'master') && !freshStampGate(true, 'fold/a', 'abc123'), 'freshStampGate: master base or release branch, full-timing only'); }
  ok(checkSelftest(mk({ stamp: () => ({ pass: 90, fail: 0, pureViolations: 1 }) })).status === 'FAIL', 'pure violation stamp fails');
  // 2 mutation
  ok(isCore('mods/ts3fixes/src/FooCore.cs') && isCore('tools/a.ts') && !isCore('tools/selftest/x/run.ts') && !isCore('mods/ts3fixes/src/Fixes.cs'), 'isCore');
  const core = ch('mods/ts3fixes/src/FooCore.cs');
  ok(checkMutation(mk({ fullTiming: true, changes: core })).status === 'FAIL', 'core without mutation record fails');
  ok(checkMutation(mk({ fullTiming: true, changes: core, selftestText: () => '' })).detail[0].includes('no selftest'), 'core without selftest');
  { const tp = (src: string) => checkMutation(mk({ fullTiming: true, changes: ch('tools/t.ts'), read: () => src, selftestText: () => '' }));
    ok(tp('// c\nexport type A = { a: number };\nimport type { B } from "./x.ts";\n').status === 'PASS' && tp('export type A = { a: number };').detail[0] === 'tools/t.ts (type-only)', 'type-only .ts needs no mutation record');
    ok(tp('export const a = 1;').status === 'FAIL' && tp('export type A = 1;\nexport const f = () => 1;').status === 'FAIL', 'a .ts with runtime code still needs one'); }
  const mut = (m: any) => mk({ fullTiming: true, changes: core, stamp: (k, key) => k === 'mutation' && key === 'blob-mods/ts3fixes/src/FooCore.cs' ? m : undefined });
  ok(checkMutation(mut({ ran: true, killed: 3, survived: 0 })).status === 'PASS', 'killed passes');
  { const c = mut({ ran: true, killed: 3, survived: 0, inputs: 'old' }); c.inputs = () => 'new'; const r = checkMutation(c); ok(r.status === 'FAIL' && /stale/.test(r.detail[0]), 'a record whose selftest inputs changed is stale');
    c.inputs = () => 'old'; ok(checkMutation(c).status === 'PASS', 'same inputs: record valid'); c.inputs = undefined; ok(checkMutation(c).status === 'PASS', 'inputs unknown: record kept');
    const d = mut({ ran: true, killed: 3, survived: 0, mutantCount: 4 }); ok(checkMutation(d).status === 'FAIL', 'a record for another mutant count is stale'); }
  { // --run-mutants-missing end to end on a temp repo; the store is a local bare repo as remote 'dev' (never the real remote)
    const d = mkdtempSync(join(tmpdir(), 'gate-missing-')), env0 = process.env.TS3_SELFTEST_FULL;
    try {
      const r = join(d, 'r'), bare = join(d, 'bare.git'), G = (...a: string[]) => git(r, ...a).trim();
      execFileSync('git', ['init', '-q', '--bare', bare], { windowsHide: true }); execFileSync('git', ['init', '-q', '-b', 'master', r], { windowsHide: true });
      G('config', 'user.email', 't@t'); G('config', 'user.name', 't'); G('remote', 'add', 'dev', bare); mkdirSync(join(r, 'tools', 'selftest'), { recursive: true });
      // stand-in for the default check (selftest-all --only <file>): passes while the file still says k = 1
      writeFileSync(join(r, 'tools', 'selftest-all.ts'), "import { readFileSync } from 'node:fs'; process.exit(/k = 1;/.test(readFileSync(process.argv[process.argv.indexOf('--only') + 1], 'utf8')) ? 0 : 1);\n");
      G('add', '.'); G('commit', '-qm', 'base'); G('checkout', '-qb', 'feature/t');
      const src = 'export const k = 1;\n// mutant: ["k", "k = 1", "k = 2"]\n';
      writeFileSync(join(r, 'tools', 'x.ts'), src); writeFileSync(join(r, 'tools', 'selftest', 'y.ts'), `${src}// y\n`); writeFileSync(join(r, 'tools', 'plain.ts'), 'export const p = 1;\n');
      G('add', '.'); G('commit', '-qm', 'x');
      const bx = G('rev-parse', 'HEAD:tools/x.ts'), by = G('rev-parse', 'HEAD:tools/selftest/y.ts'), md = join(r, 'probe-out', 'mutation');
      const rec = (b: string) => { try { return JSON.parse(readFileSync(join(md, `${b}.json`), 'utf8')); } catch { return undefined; } };
      const store = (b: string) => { try { return JSON.parse(execFileSync('git', ['--git-dir', bare, 'show', `refs/heads/records/mutation:${b}.json`], { encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] })); } catch { return undefined; } };
      const miss = () => { storeFetched = undefined; return runMissing(r, 'feature/t', 'master'); };
      delete process.env.TS3_SELFTEST_FULL; ok(miss() === 2 && !rec(bx), '--run-mutants-missing needs TS3_SELFTEST_FULL=1');
      process.env.TS3_SELFTEST_FULL = '1';
      ok(miss() === 0 && rec(bx)?.killed === 1 && rec(bx)?.mutantCount === 1 && /^[0-9a-f]{40}$/.test(rec(bx)?.inputs ?? ''), `no record: mutants run, local record with inputs (core file without markers skipped): ${JSON.stringify(rec(bx))}`);
      ok(store(bx)?.killed === 1 && store(bx)?.inputs === rec(bx).inputs, 'the record is published to the store');
      ok(!rec(by) && !store(by), 'a non-core file (tools/selftest/) is not run');
      rmSync(join(md, `${bx}.json`)); ok(miss() === 0 && !rec(bx), 'a valid record in the store only: not run again');
      writeFileSync(join(md, `${bx}.json`), JSON.stringify({ ...store(bx), mutantCount: 5 })); ok(miss() === 0 && rec(bx)?.mutantCount === 1, 'a stale local record: run again');
      storeFetched = undefined; const c = build(r, 'feature/t', 'master'); rmSync(join(md, `${bx}.json`));
      ok(c.stamp('mutation', bx)?.killed === 1 && c.stamp('selftest', bx) === undefined, 'the store answers mutation lookups only, never a selftest stamp');
      ok(c.inputs?.('tools/x.ts') === store(bx).inputs, 'the gate computes the same inputs hash the run recorded');
    } finally { if (env0 === undefined) delete process.env.TS3_SELFTEST_FULL; else process.env.TS3_SELFTEST_FULL = env0; storeFetched = undefined; rmSync(d, { recursive: true, force: true }); }
  }
  ok(checkMutation(mut({ ran: true, killed: 0, survived: 0 })).status === 'FAIL', '0 killed fails');
  ok(checkMutation(mut({ ran: true, killed: 3, survived: 1 })).status === 'FAIL', 'survivor fails');
  ok(checkMutation(mut({ ran: true, killed: 3, survived: 1, equivalent: ['m7'] })).status === 'PASS', 'equivalent survivor passes');
  { const c = mut({ killed: 0, survived: 0 }); c.fullTiming = false; ok(checkMutation(c).status === 'PASS' && /fold and master/.test(checkMutation(c).detail[0]), 'lane / RC gate: no mutation record needed'); }
  { const c = mut({ killed: 3, survived: 0, selfReported: true }); c.fullTiming = true; ok(checkMutation(c).status === 'FAIL' && /run-mutants/.test(checkMutation(c).detail[0]), 'hand-entered record FAILs a --full-timing gate'); c.stamp = (k: string) => k === 'mutation' ? { killed: 3, survived: 0, ran: true } : undefined; ok(checkMutation(c).status === 'PASS', 'a run record passes a --full-timing gate'); }
  ok(checkMutation(mk({ fullTiming: true, changes: ch('tools/x.ts'), read: () => 'const MUTANTS = []; --self-check' })).status === 'FAIL', 'a word match on mutants is no record');
  { const c = mut({ killed: 3, survived: 0 }); c.fullTiming = true; ok(checkMutation(c).status === 'FAIL', 'a record without ran: true FAILs a --full-timing gate'); }
  ok(checkMutation(mk({ fullTiming: true, changes: ch('docs/a.md') })).status === 'PASS', 'no core = pass');
  // 3 docs
  const good = 'Pre-Mortem: x\nStatic review: y';
  ok(checkDocs(mk({ changes: ch('mods/a/src/B.cs', 'docs/400-x.md', 'PLAN.md', 'docs/data/fix-ledger.jsonl'), read: p => p.startsWith('docs/') ? good : '' })).status === 'PASS', 'docs ok');
  ok(checkDocs(mk({ changes: ch('mods/a/src/B.cs', 'docs/400-x.md', 'PLAN.md', 'docs/data/fix-ledger.jsonl'), read: () => 'pre-mortem only' })).detail.join().includes('static review'), 'static review missing');
  ok(checkDocs(mk({ changes: ch('mods/a/src/B.cs', 'docs/400-x.md'), read: () => good })).detail.length === 2, 'PLAN + ledger missing');
  ok(checkDocs(mk({ changes: ch('mods/a/src/B.cs') })).status === 'FAIL', 'no doc fails');
  ok(checkDocs(mk({ changes: ch('README.md') })).status === 'PASS', 'no code, no docs passes');
  // 4 build + queues
  ok(checkBuild(mk({ changes: ch('native/ts3native/a.cpp') })).status === 'FAIL', 'build row missing');
  ok(checkBuild(mk({ changes: ch('native/ts3native/a.cpp'), buildsAdded: ['{"name":"asi.lane-1210"}'] })).status === 'PASS', 'build row present');
  ok(checkBuild(mk({ changes: ch('tools/harness/queues/q.json'), dryRun: () => ({ ok: false, out: 'regexCases has no case for /x/' }) })).status === 'FAIL', 'dry-run fail');
  ok(checkBuild(mk({ changes: ch('tools/harness/queues/q.json') })).status === 'PASS', 'dry-run ok');
  // 4b queue scope: changed + queues pinning a changed build / repro id; --all-queues = every queue
  const all = ['q/a.json', 'q/b.json', 'q/c.json', 'q/d.json'], txt: Record<string, string> = { 'q/a.json': 'x', 'q/b.json': 'game-copy/ts3native.asi.lane-1211', 'q/c.json': '{"repro":"my-repro"}', 'q/d.json': 'my-repro-longer' };
  const sel = (o: Partial<Parameters<typeof selectQueues>[0]> = {}) => selectQueues({ changed: ['q/a.json'], all, text: q => txt[q], builds: [], repros: [], ...o }).join();
  ok(sel() === 'q/a.json', 'scope: changed only');
  ok(sel({ builds: ['asi.lane-1211'] }) === 'q/a.json,q/b.json', 'scope: build pin');
  ok(sel({ repros: ['my-repro'] }) === 'q/a.json,q/c.json', 'scope: repro id matched quoted');
  ok(sel({ allQueues: true }) === all.join(), 'scope: --all-queues');
  ok(checkBuild(mk({ changes: ch('q/a.json'), queuesToRun: () => ['q/a.json', 'q/b.json'], dryRun: q => ({ ok: q !== 'q/b.json', out: 'bad' }) })).detail[0].startsWith('q/b.json'), 'scoped queue dry-run fails');
  // 4c base: a queue the base's tip already holds byte for byte is not this branch's change; a differing or new one is
  const cq = [...ch('tools/harness/queues/same.json', 'tools/harness/queues/edited.json', 'tools/harness/queues/new.json', 'PLAN.md'), { status: 'D', path: 'tools/harness/queues/gone.json' }];
  ok(changedQueues(cq, p => ({ same: '1', edited: '2', new: '3' } as any)[/(\w+)\.json/.exec(p)?.[1] ?? ''], p => ({ same: '1', edited: '1' } as any)[/(\w+)\.json/.exec(p)?.[1] ?? '']).map(p => p.slice(21)).join() === 'edited.json,new.json', 'queues changed against the base tip');
  // 4c2 edition mark: left out on the other edition only
  ok(forEdition('{"edition":"steam"}', true) && !forEdition('{"edition":"steam"}', false), 'a Steam queue: gate of Steam only');
  ok(forEdition('{"edition":"ea"}', false) && !forEdition('{"edition":"ea"}', true), 'an EA queue: gate of EA only');
  ok([true, false].every(s => forEdition('{"jobs":[]}', s) && forEdition('{"edition":"xx"}', s) && forEdition('{bad', s) && forEdition(undefined, s)), 'no or unknown mark: every gate');
  { const st = '{"agentPackage":"game-copy/ts3agent.package.x-steam167","jobs":[{"fixesPackage":"game-copy/ts3fixes.package.y-steam167"}]}', ea = '{"asi":"game-copy/ts3native.asi.x-ea169"}';
    ok(queueEdition(st) === 'steam' && queueEdition(ea) === 'ea', 'unmarked queue: edition of its pins');
    ok(!forEdition(st, false) && forEdition(ea, false), 'EA machine: Steam-pinned queue skipped, own-edition queue kept');
    ok(forEdition(st, true) && !forEdition(ea, true), 'Steam machine: the mirror');
    const mixed = '{"a":"game-copy/a-steam167","b":"game-copy/b-ea169"}';
    ok([true, false].every(s => forEdition(mixed, s) && forEdition('{"a":"game-copy/a-retail167"}', s)), 'mixed or unknown pins: every gate (fail closed)');
    ok(queueEdition('{"edition":"ea","a":"game-copy/a-steam167"}') === 'ea', 'the mark wins over pins');
    const row = checkBuild(mk({ queuesToRun: () => ['q/ea.json'], skipped: () => [{ path: 'q/st.json', edition: 'steam' }], dryRun: q => ({ ok: q === 'q/ea.json', out: '' }) }));
    ok(row.status === 'PASS' && row.detail.includes('q/st.json: SKIP (other edition: steam)') && row.detail[0].includes('1 queue(s) dry-run ok'), `skipped queue listed, own queue dry-run: ${row.detail}`);
    const bad = checkBuild(mk({ queuesToRun: () => ['q/ea.json'], skipped: () => [{ path: 'q/st.json', edition: 'steam' }], dryRun: () => ({ ok: false, out: 'x' }) }));
    ok(bad.status === 'FAIL' && bad.detail[0].startsWith('q/ea.json') && bad.detail.at(-1) === 'q/st.json: SKIP (other edition: steam)', 'own queue still fails, skip still listed'); }
  { const r = checkBuild(mk({ queuesToRun: () => ['q/a.json'], dryRun: () => ({ ok: true, out: 'dry-run: skipped saves listing: EBUSY x (busy)\r\ndry-run: skipped hash of save A: EPERM y (busy)\r\n' }) }));
    ok(r.status === 'PASS' && r.detail.includes('2 read(s) skipped in dry-run: saves listing, hash of save A'), `skipped reads shown: ${r.detail}`); }
  // 4d parallel run: every queue runs, at most 4 at once, and a failure keeps its own verdict
  const d = mkdtempSync(join(tmpdir(), 'gate-check-'));
  try {
    writeFileSync(join(d, 'q.ts'), "const q = process.argv[2]; if (q === 'hang') setInterval(() => {}, 1000); else setTimeout(() => { console.log('ran ' + q); process.exit(q.startsWith('bad') ? 2 : 0); }, q.startsWith('bad') ? 0 : 60);");
    const run = dryRunner(d, join(d, 'memo'), 60_000, 'q.ts'), names = ['a', 'bad1', 'b', 'c', 'd', 'bad2', 'e'], got = new Map<string, { ok: boolean; out: string }>(); let now = 0, peak = 0;
    await runPool(names, 9, async q => { peak = Math.max(peak, ++now); got.set(q, await run(q)); now--; });
    ok(got.size === 7 && names.every(q => got.get(q)!.out.includes(`ran ${q}`)), 'every queue ran with its own output');
    ok(peak <= 4 && peak > 1, `at most 4 at once (${peak})`);
    const row = checkBuild(mk({ queuesToRun: () => names, dryRun: q => got.get(q)! }));
    ok(row.status === 'FAIL' && row.detail.length === 2 && row.detail[0].startsWith('bad1:') && row.detail[1].startsWith('bad2:'), 'the two failing dry-runs, and only they, fail the row');
    const hung = await dryRunner(d, join(d, 'memo'), 1500, 'q.ts')('hang'); ok(!hung.ok && hung.out.includes('killed after'), 'a hung dry-run fails');
    // the dry-run audit judges against the gate's --base (env: an older lane's queue.ts ignores it); none given = unset
    writeFileSync(join(d, 'base.ts'), "console.log(`base=${process.env.TS3_AUDIT_BASE ?? 'unset'}`);");
    const seen = async (b?: string) => (await dryRunner(d, join(d, 'memo'), 60_000, 'base.ts', undefined, b)('q')).out.trim();
    ok(await seen('abc123') === 'base=abc123' && await seen() === 'base=unset', 'the gate base reaches the dry-run');
    // machine-wide cap: a slot of a dead pid is reclaimed, at most n workers at once whatever runs them, none left holding a slot
    mkdirSync(join(d, 'heavy'), { recursive: true }); writeFileSync(join(d, 'heavy', 'slot-0'), JSON.stringify({ pid: spawnSync(process.execPath, ['-e', '0'], { windowsHide: true }).pid, worktree: 'dead', start: new Date().toISOString() }));
    let n2 = 0, peak2 = 0; const capped = dryRunner(d, join(d, 'memo'), 60_000, 'q.ts', async () => { const rel = await acquireHeavy(d, 'sc', 20_000, { file: join(d, 'heavy'), n: 2, pollMs: 50 }); peak2 = Math.max(peak2, ++n2); return () => { n2--; rel(); }; });
    await runPool(['a', 'b', 'c', 'd', 'e'], 5, async q => { ok((await capped(q)).ok, 'capped run ok'); });
    ok(readdirSync(join(d, 'heavy')).filter(f => /^slot-\d+$/.test(f)).length === 0, 'every slot released after the runs: ' + readdirSync(join(d, 'heavy')).join());
    const live = await Promise.all([0, 1].map(() => acquireHeavy(d, 'sc', 2000, { file: join(d, 'heavy'), n: 2, pollMs: 20 })));
    const t0 = Date.now(); let denied = false; try { await acquireHeavy(d, 'sc', 300, { file: join(d, 'heavy'), n: 2, pollMs: 20, log: () => {} }); } catch (e: any) { denied = /lock timeout/.test(e.message); }
    ok(denied && Date.now() - t0 >= 250, 'a third worker waits for a slot (n = 2), then times out'); live.forEach(r => r());
    // a timed-out dry-run takes its whole tree: the worker's own child must be gone too
    writeFileSync(join(d, 'gc.ts'), 'setInterval(() => {}, 1000);'); writeFileSync(join(d, 'tree.ts'), "import { spawn } from 'node:child_process'; import { writeFileSync } from 'node:fs'; writeFileSync(process.argv[2], String(spawn(process.execPath, [process.argv[1].replace('tree.ts', 'gc.ts')], { stdio: 'ignore', windowsHide: true }).pid)); setInterval(() => {}, 1000);");
    const gcp = join(d, 'gc.pid'); await dryRunner(d, join(d, 'memo'), 2500, 'tree.ts')(gcp);
    let gp = 0; try { gp = +readFileSync(gcp, 'utf8'); } catch { /* not written */ }
    await new Promise(r => setTimeout(r, 500)); let up = false; try { process.kill(gp, 0); up = true; } catch { /* gone */ }
    ok(gp > 0 && !up, `a timed-out dry-run takes its grandchild along (pid ${gp} ${up ? 'alive' : 'gone'})`); ok(peak2 === 2, 'cap n=2: peak ' + peak2);
  } finally { rmSync(d, { recursive: true, force: true }); }
  { const r = mkdtempSync(join(tmpdir(), 'gate-note-')); try {
    git(r, 'init', '-q'); git(r, 'config', 'user.name', 't'); git(r, 'config', 'user.email', 't@t');   // notes need an identity too
    git(r, 'commit', '-q', '--allow-empty', '-m', 'x'); const h = git(r, 'rev-parse', 'HEAD').trim();
    noteGate(r, h, { branch: 'b', sha: h }); noteGate(r, h, { branch: 'b2', sha: h });
    ok(JSON.parse(git(r, 'notes', '--ref=gates', 'show', h)).branch === 'b2' && git(r, 'status', '--porcelain') === '', 'N3: gate note on refs/notes/gates, latest wins, tree unchanged');
  } finally { rmSync(r, { recursive: true, force: true }); } }
  ok(checkTip('a', 'b', []).status === 'FAIL' && checkTip('a', 'a', []).status === 'PASS' && checkTip('a', 'a', [' M x']).status === 'WARN', 'tip row');
  // 5 household
  const hh = (text: string, extra = '') => mk({ changes: ch('mods/a/src/B.cs'), read: () => `${extra}\n${text}`, added: () => [{ line: 2, text }] });
  ok(checkHousehold(hh('Teleport(sim, pos);')).status === 'WARN' && checkHousehold(hh('Teleport(sim, pos);')).detail[0].startsWith('mods/a/src/B.cs:2'), 'teleport without exempt WARNs (FAIL left out at fold)');
  ok(checkHousehold(hh('Teleport(sim, pos);', 'if (HhExempt(sim)) return;')).status === 'PASS', 'exempt nearby passes');
  ok(checkHousehold(hh('int cap = 5;')).status === 'PASS', 'a plain cap needs no exemption (12-17 rule)');
  ok(checkHousehold(hh('if (HhExempt(sim)) return;', 'int cap = 5;')).status === 'WARN', 'exemption next to a cap is creep');
  ok(checkHousehold(hh('// Teleport this')).status === 'PASS', 'comment ignored');
  ok(checkHousehold(hh('int x = 1;')).status === 'PASS', 'plain line ok');
  // 7 review stamp (rules-to-code L7)
  { const rv = (verdict: string, sha: string, fullTiming = false) => checkReview(mk({ fullTiming, stamp: (k, key) => k === 'gate' && key === 'HEADSHA.review' ? { verdict, sha } : undefined, head: 'HEADSHA' }));
    ok(rv('PASS', 'HEADSHA').status === 'PASS', 'review PASS stamp for the head passes');
    ok(rv('FAIL', 'HEADSHA').status === 'WARN' && rv('FAIL', 'HEADSHA', true).status === 'FAIL', 'reviewer FAIL: WARN on a lane, FAIL at the fold');
    ok(rv('PASS', 'OTHER', true).status === 'FAIL', 'stamp for another sha FAILs at the fold');
    ok(checkReview(mk({ fullTiming: false })).status === 'WARN' && checkReview(mk({ fullTiming: true })).status === 'FAIL', 'no stamp: WARN on a lane, FAIL at the fold'); }
  ok(runChecks(mk()).some(r => r.check === 'review') && runChecks(mk()).some(r => r.check === 'household'), 'review and household rows run (L7/L8 mutation kill, test-only)');
  ok(render(runChecks(mk())).split('\n').length >= 6, 'render rows');
  // one-off mutation waiver
  { const h = 'a'.repeat(40), b = WAIVER_BRANCH, w = { check: 'mutation', branch: b, sha: h, who: 'x', date: 'd', reason: 'r' };
    const m = WAIVER_FILES.map(f => `${f}: no mutation record`);
    const rows = (n: any, br = b, head = h, d = m) => applyWaiver([{ check: 'mutation', status: 'FAIL', detail: d }, { check: 'review', status: 'FAIL', detail: ['v'] }], n, br, head);
    const st = (n: any, br = b, head = h, d = m) => rows(n, br, head, d).map(r => r.status).join();
    ok(st(w) === 'WAIVED,FAIL', 'waived head accepted, the other failing row still FAILs');
    ok(WAIVER_FILES.every(f => rows(w)[0].detail.includes(`not run: ${f}`)), 'the waived files are named');
    ok(st(w, b, h, [...m, 'tools/x.ts: no mutation record']) === 'FAIL,FAIL', 'an extra file keeps the row FAIL');
    ok(st(w, b, h, [`${WAIVER_FILES[0]}: 1 surviving mutant(s)`]) === 'FAIL,FAIL', 'a survivor on a waived file keeps the row FAIL');
    ok(st(w, b, h, [`${WAIVER_FILES[0]}: the mutation record is stale (x)`]) === 'WAIVED,FAIL', 'a stale record is a run owed');
    ok(b === 'merge/third-fold-1223' && st({ ...w, branch: 'merge/second-fold-1223' }, 'merge/second-fold-1223') === 'FAIL,FAIL', 'only this fold: the second fold\'s waiver is over');
    ok(st(w, b, 'c'.repeat(40)) === 'FAIL,FAIL', 'other sha refused');
    ok(st(w, 'merge/other') === 'FAIL,FAIL' && st({ ...w, branch: 'merge/other' }, 'merge/other') === 'FAIL,FAIL', 'other branch refused');
    ok(st(undefined) === 'FAIL,FAIL' && st({ ...w, who: '' }) === 'FAIL,FAIL' && st({ ...w, check: 'review' }) === 'FAIL,FAIL', 'no note, unsigned note, other row: refused'); }
  { const h = 'a'.repeat(40), f = 'tools/harness/queue.ts';
    const st = (branch: string, path: string) => applyWaiver([{ check: 'mutation', status: 'FAIL', detail: [`${path}: no mutation record`] }], { check: 'mutation', branch, sha: h, who: 'x', date: 'd', reason: 'r' }, branch, h)[0].status;
    ok(st(V037_BRANCH, f) === 'WAIVED', 'v0.3.7 merge: a listed file is waived');
    ok(st(V037_BRANCH, 'mods/ts3fixes/src/FarSceneCore.cs') === 'FAIL', 'v0.3.7 merge: an unlisted file blocks');
    ok(st('merge/other', f) === 'FAIL', 'v0.3.7 merge: another branch with a listed file blocks'); }
  // mutant-left (docs/1015 12-12)
  ok(checkMutantLeft([{ path: 'a.ts', texts: ['x = 2\r\n', undefined] }], new Set([textHash('x = 2\n')]), []).status === 'FAIL', 'a file equal to a recorded mutant FAILs (CRLF-blind)');
  ok(checkMutantLeft([{ path: 'a.ts', texts: ['x = 1\n'] }], new Set([textHash('x = 2\n')]), []).status === 'PASS', 'other content passes');
  ok(checkMutantLeft([], new Set(), ['C:/w/a.ts']).status === 'FAIL', 'an open inflight journal FAILs');
  // F4 pushed
  ok(checkPushed('b', 'a1', 'a1', 'ls-remote', true, 'x').status === 'PASS', 'pushed tip passes');
  ok(checkPushed('b', 'a1', 'a1', 'ls-remote', false, undefined).status === 'WARN', 'unset merge driver warns');
  ok(checkPushed('b', 'a1', 'b2', 'ls-remote', false, 'x').status === 'WARN' && checkPushed('b', 'a1', undefined, 'ls-remote', true, 'x').status === 'FAIL', 'unpushed: WARN on a lane, FAIL with --full-timing');
  // F7 also-changed
  ok(checkAlsoChanged(['tools/a.ts', 'docs/x.md'], [{ branch: 'o1', files: ['tools/a.ts'] }, { branch: 'o2', files: ['docs/x.md', 'tools/b.ts'] }]).detail.join('|') === 'other unmerged dev branches change the same tools files (who fixes what? merge or rebase on theirs first):|o1: tools/a.ts', 'also-changed: tools files only, names the branch');
  ok(checkAlsoChanged(['tools/a.ts'], [{ branch: 'o', files: ['tools/b.ts'] }]).status === 'PASS', 'also-changed: disjoint passes');
  // F5 side
  const sd = (f: MergeFile, body = '') => checkSide([{ sha: 'abcdef0123', body, files: [f] }]);
  ok(sd({ path: 'x.cs', base: 'B', p1: 'O', p2: 'T', result: 'O' }).status === 'WARN' && /x\.cs: result equals the first parent/.test(sd({ path: 'x.cs', base: 'B', p1: 'O', p2: 'T', result: 'O' }).detail[0]), 'ours taken over a theirs change: WARN naming the file');
  ok(sd({ path: 'x.cs', base: 'B', p1: 'O', p2: 'T', result: 'T' }).status === 'WARN', 'theirs taken over an ours change: WARN');
  ok(sd({ path: 'x.cs', base: 'B', p1: 'O', p2: 'T', result: 'M' }).status === 'PASS', 'a real 3-way result passes');
  ok(sd({ path: 'x.cs', base: 'B', p1: 'O', p2: 'B', result: 'O' }).status === 'PASS' && sd({ path: 'x.cs', base: 'B', p1: 'O', p2: 'O', result: 'O' }).status === 'PASS', 'one-sided change or equal sides pass');
  ok(sd({ path: 'x.cs', base: 'B', p1: 'O', p2: 'T', result: 'O' }, 'merge\n\nSide: x.cs: theirs reverted upstream\n').status === 'PASS' && sd({ path: 'x.cs', base: 'B', p1: 'O', p2: 'T', result: 'O' }, 'Side: x.cs:\n').status === 'WARN', 'Side: line with a reason silences, without one it does not');
  // queues/lenovo/: one WARN with count and names, no row without queues
  { const r = checkLenovo(['tools/harness/queues/lenovo/a-1.json', 'tools/harness/queues/lenovo/README.md', 'tools/harness/queues/lenovo/b.json', '']);
    ok(r.length === 1 && r[0].status === 'WARN' && r[0].detail[0] === '2 queue(s) in queues/lenovo/ not checked on this machine: a-1, b', `lenovo row: ${JSON.stringify(r)}`);
    ok(checkLenovo(['tools/harness/queues/lenovo/README.md', '']).length === 0, 'no lenovo queue: no row'); }
  // test-audit --at gate row (docs/1014 #5): pure mapping, then the real script on a temp repo
  ok(checkAudit(mk({ audit: () => ({ status: 2, out: 'V save-matrix -: x\nP flake -: y\n' }) })).detail.join() === 'V save-matrix -: x', 'violation FAILs with its V line');
  ok(checkAudit(mk({ audit: () => ({ status: 0, out: 'P flake -: y\n' }) })).status === 'PASS', 'proposals pass');
  ok(checkAudit(mk({ audit: () => ({ status: 1, out: 'Error: boom' }) })).status === 'FAIL', 'a crash FAILs');
  ok(runChecks(mk({ audit: () => ({ status: 2, out: 'V a -: b' }) })).some(r => r.check === 'test-audit' && r.status === 'FAIL'), 'runChecks has the audit row');
  {
    const d = mkdtempSync(join(tmpdir(), 'gc-audit-')), g = (...a: string[]) => execFileSync('git', a, { cwd: d, encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] });
    const w = (p: string) => { mkdirSync(dirname(join(d, p)), { recursive: true }); writeFileSync(join(d, p), 'x\n'); g('add', '-A'); g('commit', '-qm', p); };
    try {
      g('init', '-q', '-b', 'master'); g('config', 'user.email', 'a@b.c'); g('config', 'user.name', 'a'); w('docs/a.md');
      g('checkout', '-qb', 'save'); w('native/ts3native/savewrite.cpp');
      const bad = gateAudit(d, 'master', []); ok(bad.status === 2 && /^V save-matrix /m.test(bad.out), `save path without a saveMatrix queue FAILs: ${bad.status} ${bad.out.slice(0, 200)}`);
      g('checkout', '-q', 'master'); g('checkout', '-qb', 'docs'); w('docs/b.md');
      const good = gateAudit(d, 'master', []); ok(good.status === 0, `no save path PASSes: ${good.status} ${good.out.slice(0, 200)}`);
    } finally { rmSync(d, { recursive: true, force: true }); }
  }
  console.log('gate-check self-check ok');
}

// --run-mutants-missing: mutants for the changed core files of <branch> that have no valid record (local or store), published to the store.
// At fold the merger then finds every record already there. Needs TS3_SELFTEST_FULL=1 like --run-mutants.
// mutant: ["--run-mutants-missing without the env gate", "if (refusal) { console.error(refusal); return 2; }", ""]
// mutant: ["non-core files mutated", ".filter(x => live(x) && isCore(x.path))", ".filter(x => live(x))"]
// mutant: ["file without markers run", "if (!parseMutants(src).mutants.length) continue;", ""]
// mutant: ["stale record kept", "if (have && !recordStale(have, src, inputs))", "if (have)"]
// mutant: ["missing record not run", "if (have && !recordStale(have, src, inputs))", "if (true)"]
// mutant: ["record without inputs", "false, { inputs, publish:", "false, { inputs: undefined, publish:"]
// mutant: ["record not published", "publish: (b, r) => publish(root, b, r) }));", "publish: undefined }));"]
function runMissing(root: string, branch: string, base: string): number {
  const refusal = mutantGateRefusal(process.env, false); if (refusal) { console.error(refusal); return 2; }
  const c = build(root, branch, base), wt = worktreeOf(root, branch);
  if (!wt) { console.error(`no worktree for ${branch}`); return 2; }
  let rc = 0;
  for (const f of c.changes.filter(x => live(x) && isCore(x.path))) {
    const src = c.read(f.path) ?? '';
    if (!parseMutants(src).mutants.length) continue;
    const have = c.stamp('mutation', c.blob(f.path)), inputs = inputsHash(wt, f.path);
    if (have && !recordStale(have, src, inputs)) { console.log(`${f.path}: record exists`); continue; }
    rc = Math.max(rc, runMutantsCli(wt, f.path, undefined, p => git(wt, 'hash-object', p).trim(), join(mainRoot(root), 'probe-out', 'mutation'), false, { inputs, publish: (b, r) => publish(root, b, r) }));
  }
  return rc;
}

// ---------------------------------------------------------------- main
async function main() {
  const { values: v } = parseArgs({ options: { 'run-mutants-missing': { type: 'boolean' }, branch: { type: 'string' }, base: { type: 'string' }, json: { type: 'boolean' }, 'no-stamp': { type: 'boolean' }, 'max-hours': { type: 'string' }, 'self-check': { type: 'boolean' }, 'all-queues': { type: 'boolean' }, 'full-timing': { type: 'boolean' }, jobs: { type: 'string' }, 'record-mutation': { type: 'string' }, 'run-mutants': { type: 'string' }, check: { type: 'string' }, killed: { type: 'string' }, survived: { type: 'string' }, equivalent: { type: 'string' } } });
  if (v['self-check']) return selfCheck();
  armMaxHours('gate-check', parseMaxHours(v['max-hours']));   // default 3 h wall clock, 0 = off
  const root = process.cwd();
  if (v['run-mutants'] && mutantGateRefusal(process.env, false)) { console.error(mutantGateRefusal(process.env, false)); process.exit(2); }
  if (v['run-mutants']) process.exit(runMutantsCli(root, v['run-mutants'], v.check, p => git(root, 'hash-object', p).trim(), join(mainRoot(root), 'probe-out', 'mutation')));
  if (v['record-mutation']) {
    const p = v['record-mutation'], blob = git(root, 'hash-object', p).trim(), dir = join(mainRoot(root), 'probe-out', 'mutation');
    mkdirSync(dir, { recursive: true });
    writeFileSync(join(dir, `${blob}.json`), JSON.stringify({ file: p, killed: +(v.killed ?? 0), survived: +(v.survived ?? 0), equivalent: (v.equivalent ?? '').split(',').filter(Boolean), selfReported: true, at: new Date().toISOString() }));
    console.log(`mutation record for ${p} (${blob.slice(0, 10)}): killed ${v.killed ?? 0}, survived ${v.survived ?? 0}`);
    return;
  }
  if (!v.branch) { console.error('usage: gate-check.ts --branch <b> [--base <ref>] [--json] [--all-queues] [--jobs N] [--full-timing] | --max-hours H (default 3, 0 = off) | --run-mutants <file> | --record-mutation <file> --killed N (hand-entered) | --self-check'); process.exit(2); }
  { // one gate-check per branch at a time: a second start is refused and names its holder
    const hrs = parseMaxHours(v['max-hours']), busy = claimSingle(sharedDir(root), `gate-check-${v.branch}`, { maxAgeMs: hrs > 0 ? (hrs + 1) * 3_600_000 : undefined, cmd: process.argv.slice(1).join(' ') + (process.env.GATE_LOG ? ` [log ${process.env.GATE_LOG}]` : '') });
    if (busy) { console.error(`gate-check: ${v.branch} already has a gate-check running (pid ${busy.holder.pid} since ${busy.holder.start}: ${busy.holder.cmd ?? '?'}). Wait for it or read its output; not starting a second one.`); process.exit(4); }
    guardExit(releaseAll);   // released on any exit, also a crash before the dry-runners arm it
  }
  const base = v.base ?? 'master';
  if (v['run-mutants-missing']) return process.exit(runMissing(root, v.branch, base));
  const c = build(root, v.branch, base, v['all-queues'], +(v.jobs ?? 4));
  c.fullTiming = !!v['full-timing'] || needsFullTiming(v.branch);
  c.freshStamp = freshStampGate(c.fullTiming, v.branch, base);
  const t0 = Date.now(), qs = c.queuesToRun!(), wt = worktreeOf(root, v.branch);
  // the dry-runs read the worktree, not the commit: an edit there means a FAIL or PASS for other content than the stamp names
  const dirty = () => wt ? git(wt, 'status', '--porcelain', '--untracked-files=no', '--', 'tools', 'mods', 'docs/data').split('\n').filter(Boolean) : [];
  const edits = dirty();
  await c.prefetch!(qs);
  const t1 = Date.now(), tip = git(root, 'rev-parse', v.branch).trim();
  let rows = runChecks(c);
  rows.push(checkTip(c.head, tip, [...new Set([...edits, ...dirty()])]));
  rows.push(...pipelineRows(root, v.branch, base, c.head, !!c.fullTiming, c.changes));
  { const ms = mutantState(join(mainRoot(root), 'probe-out', 'mutation')), rd = (p: string) => { try { return wt ? readFileSync(join(wt, p), 'utf8') : undefined; } catch { return undefined; } };
    rows.push(checkMutantLeft(c.changes.filter(x => !x.status.startsWith('D')).map(x => ({ path: x.path, texts: [c.read(x.path), rd(x.path)] })), ms.hashes, ms.inflight)); }
  console.error(`gate-check: ${qs.length} dry-run(s) ${Math.round((t1 - t0) / 1000)} s, other rows ${Math.round((Date.now() - t1) / 1000)} s`);
  rows = applyWaiver(rows, waiverNote(root, c.head), v.branch, c.head);
  const fail = rows.some(r => r.status === 'FAIL');
  if (v.json) console.log(JSON.stringify({ branch: v.branch, base, sha: c.head, pass: !fail, rows }, null, 1));
  else console.log(`gate-check ${v.branch} (${c.head.slice(0, 10)}) vs ${base}: ${c.changes.length} changed files\n${render(rows)}\nGATE ${fail ? 'FAIL' : 'PASS'}`);
  if (!fail && !v['no-stamp']) {
    const dir = join(mainRoot(root), 'probe-out', 'gate'); mkdirSync(dir, { recursive: true });
    const rec = { branch: v.branch, sha: c.head, base, fullTiming: !!c.fullTiming, at: new Date().toISOString() };
    writeFileSync(join(dir, `${v.branch.replace(/[\\/]/g, '__')}.json`), JSON.stringify(rec));
    try { noteGate(root, c.head, rec); } catch (e) { console.error(`gate-check: gate note not written: ${(e as Error).message.split('\n')[0]}`); }
  }
  process.exit(fail ? 2 : 0);
}

if (process.argv[1] && resolve(process.argv[1]) === resolve(fileURLToPath(import.meta.url))) main();
