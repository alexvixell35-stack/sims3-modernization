// One-screen verdict of a finished queue (or chain) by our rules, so no agent has to read results to learn "passed" (AGENTS.md
// "Token discipline" (2)/(4)). READ-ONLY and SUGGESTIONS ONLY: the only output is stdout; it never edits an ini, a queue, builds.json
// or verified-switches and never merges (the self-test asserts the script has no write call outside the self-test).
//   node tools/harness/verdict.ts <results.md | queue name | chain name> [--json]
//   node tools/harness/verdict.ts --self-test      (also runs the golden set, tools/harness/fixtures/verdict/*.json)
// Per job (last row of the queue jsonl, probe-out/queue/<queue>-<date>.jsonl):
//   PASS      queue.ts verdict PASS, and the proof fired
//   FAIL      verdict FAIL, crash, timeout, new script errors (classify() of run-verdict.ts)
//   HOLLOW    nothing proven: a "hollow" verdict line; every work counter of a switch family the job names stayed 0 (fixActivity of the
//             row, or the `mark ... fixes:` lines of the job log for `--fixes-report fam`); a repro line "rule not met" / "0 events";
//             proof counters of fixesRequire / nativeRequire at 0; a single-repro job without its "repro events fired" line.
//             A family named by the job is a counter prefix before "_" (error / fail / refused counters do not count as work).
//   VOID      cancelled, noisy machine, refused or errored before the game ran, job has no row
//   MISMATCH  a mismatch counter (...mismatch, dfMisA, autshadow_a1..a3) or verdict line above 0: a shadow compare found a difference
// Suggestion: PASS -> "suggest ON", FAIL / MISMATCH -> "suggest OFF", HOLLOW / VOID -> "RERUN"; a measuring job (id has "profile", no
// switch under test) gets none. Several switches in one job are judged one by one (verdict lines "PASS: <switch>-check: ..." and counter
// families). `needs agent: yes` for FAIL, MISMATCH, HOLLOW, VOID with errors and anything unclear; no only for PASS and plain VOID.
// A chain name reads probe-out/queue/chain-<name>.json (a list of queue names, or { queues: [...] }; chain.ts writes it).
// Inputs are searched in TS3_REPO, this checkout, the main checkout and the other worktrees (results stay in the worktree that ran).
import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { basename, dirname, join, resolve } from 'node:path';
import { classify, jsonlRowsChecked } from './run-verdict.ts';
import { STEREO_STATE, sweepRows } from './clouded-sweep.ts';
import { PRE_RE } from './precheck.ts';

const HERE = join(import.meta.dirname, '..', '..');
const mainRoot = (() => { try { return dirname(execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { windowsHide: true, cwd: HERE, encoding: 'utf8', timeout: 15000 }).trim()); } catch { return HERE; } })();
const worktreeRoots = () => { const d = join(mainRoot, '.claude', 'worktrees'); return existsSync(d) ? readdirSync(d).map(x => join(d, x)).filter(x => existsSync(join(x, 'probe-out', 'queue'))) : []; };
const baseRoots = () => [...new Set([process.env.TS3_REPO, HERE, mainRoot, ...worktreeRoots()].filter((x): x is string => !!x).map(x => resolve(x)))];

// real hollow verdicts of the repro runners ("FAIL: hollow repro: ...", also inside SOFT FAIL / soft failures), HOLLOW-PRE, a HOLLOW line, a failed precondition "else HOLLOW"
export const HOLLOW_LINE = /\bhollow repro\b|(^|: )HOLLOW\b|\bHOLLOW-PRE\b|\[precondition: [^\]]*else HOLLOW/;
export type Kind = 'PASS' | 'FAIL' | 'HOLLOW' | 'VOID' | 'MISMATCH';
export type SwitchV = { sw: string; kind: Kind; why: string; unclear?: boolean };
export type JobVerdict = { queue: string; job: string; kind: Kind; suggest: string; switch: string; why: string; unclear?: boolean; voidErr?: boolean; measuring?: boolean; switches: SwitchV[]; sweep?: string[]; stale?: boolean; pre?: boolean };
export const SUGGEST: Record<Kind, string> = { PASS: 'suggest ON', FAIL: 'suggest OFF', MISMATCH: 'suggest OFF', HOLLOW: 'RERUN', VOID: 'RERUN' };
// mutant: ["lower bound zero counts", "Number(m[3]) >= (m[2] === '>' ? 0 : 1)", "Number(m[3]) >= 0"]
// mutant: ["timeout not a fail", "row.crashed || row.timedOut || (row.pass === true", "row.crashed || (row.pass === true"]
// mutant: ["stale asi accepted", "typeof job?.asi === 'string' && !same(job.asi, row.asi)", "typeof job?.asi === 'string' && same(job.asi, row.asi)"]
// mutant: ["mismatch counter zero counts", "misKey(k) && v > 0", "misKey(k) && v >= 0"]
// mutant: ["noise hides real fail", "if (noise && real.length)", "if (real.length)"]
// mutant: ["unmoved counter at zero passes", "!(v > 0)).map", "!(v >= 0)).map"]
// mutant: ["one calls counter is enough", "names.every(n => CALLS.test(n))", "names.some(n => CALLS.test(n))"]
// mutant: ["no verdict lines unclear dropped", "'no verdict lines', { unclear: true, switches }", "'no verdict lines', { switches }"]
const RANK: Kind[] = ['MISMATCH', 'FAIL', 'HOLLOW', 'VOID', 'PASS'];

// counters (name -> delta) of a row: /native deltas plus ts3fixes activity (after - before, as fixes:<name>)
export function deltas(row: any): Record<string, number> {
  const out: Record<string, number> = {};
  for (const [k, v] of Object.entries(row?.counters?.delta ?? {})) if (typeof v === 'number') out[k] = v;
  for (const [k, v] of Object.entries(row?.fixActivity?.counters ?? {})) { const c = v as any; if (typeof c?.after === 'number' && typeof c?.before === 'number') out[`fixes:${k}`] = c.after - c.before; }
  return out;
}
// "name>=1,name<5000" -> names with a lower bound (a counter that must move)
export const proofNames = (rule: unknown): string[] =>
  typeof rule !== 'string' ? [] : rule.split(',').map(s => /^\s*(@?[\w.]+)\s*(>=|>|=>)\s*(-?\d+)/.exec(s)).filter((m): m is RegExpExecArray => !!m && Number(m[3]) >= (m[2] === '>' ? 0 : 1)).map(m => m[1]);
const MIS_KEY = /mismatch|diverg|(?:^|[_:])diffs?(?:$|_)|[a-z]Diffs?$|verify_?diff/i, MIS_KEY_CASE = /Mis(?!s)[A-Z0-9_]|^(?:fixes:)?autshadow_a[123]$/; // case-insensitive: wdMismatch, verify_diff, wdDiverge
export const misKey = (k: string) => MIS_KEY.test(k) || MIS_KEY_CASE.test(k);
// a verdict line that talks about mismatches / diffs / divergence with a count above 0. Zero phrases ("0 mismatches", "mismatches 0", "no mismatch")
// are removed first; a zero phrase followed by another positive clause ("0 mismatches in pass 1, 5 in pass 2") still counts.
const MIS_TERM = String.raw`(?:mismatch\w*|diverg\w*|\w*diffs?\b|\w*Diff\w*)`;
const MIS_LINE = new RegExp(MIS_TERM + String.raw`[^\n]{0,30}?(?<![A-Za-z0-9])[1-9]\d*|(?<![A-Za-z0-9.])[1-9]\d*\s+` + MIS_TERM, 'i');
const MIS_ZERO = new RegExp(String.raw`(?<![A-Za-z0-9.])0\s+` + MIS_TERM + '|' + MIS_TERM + String.raw`[:=]?\s*0\b|\bno\s+` + MIS_TERM, 'gi');
const MIS_LATER = /(?:^|[,;(]|\bthen\b|\bbut\b)\s*[1-9]\d*\s+(?:\w+\s+)?in\s+(?:pass|run|round|cycle|window|arm|step|load|slice)/i;
export const misLine = (l: string): boolean => {
  l = l.replace(STEREO_STATE, 'state=stereo-station');
  if (!new RegExp(MIS_TERM, 'i').test(l)) return false;
  const rest = l.replace(MIS_ZERO, ' ');
  return MIS_LINE.test(rest) || (rest !== l && MIS_LATER.test(rest));
};
// NOT_WORK: counters that rise when the switch is broken, not when it works; CALLS: a call counter only says the hook was reached, not that work was done
const NOT_WORK = /error|fail|refus|false|logged|noplan/i, CALLS = /(?:_|[a-z])calls?$/i;
const INFRA = /^(owchain|owspread|stuckcheck|stuckcheckasync|etspread|errortrap|ts3fixes)$/; // always-on background families
const norm = (s: string) => s.toLowerCase().replace(/[^a-z0-9]/g, '');
const NEVER_RAN = /refused before touching the game|asi missing|job refuses/;

// counter CHANGE per family (the change during the job, never the absolute value: rewind keeps counters cumulative, so before = after > 0 is no work):
// fixActivity after - before, else last - first of the \`mark <n> fixes: k=v ...\` lines of the job log (sr-pre vs sr-end; one mark = no change known)
export function familyCounters(row: any, log?: string): Map<string, Record<string, number>> {
  const out = new Map<string, Record<string, number>>(), put = (k: string, v: number) => {
    const f = k.split('_')[0]; if (!k.includes('_') || !Number.isFinite(v)) return;
    const o = out.get(f) ?? {}; o[k] = v; out.set(f, o);
  };
  const act = new Set<string>();
  for (const [k, c] of Object.entries(row?.fixActivity?.counters ?? {})) { const x = c as any; if (typeof x?.after === 'number' && typeof x?.before === 'number') { put(k, x.after - x.before); act.add(k); } }
  const seen = new Map<string, number[]>();
  for (const l of (log ?? '').split('\n')) if (/(?:^|\s)mark \S+ fixes: /.test(l)) for (const m of l.split(' fixes: ')[1].matchAll(/([A-Za-z0-9]+_[A-Za-z0-9_]+)=(-?\d+)/g)) seen.set(m[1], [...(seen.get(m[1]) ?? []), Number(m[2])]);
  for (const [k, v] of seen) if (!act.has(k) && v.length >= 2) put(k, v.at(-1)! - v[0]);
  return out;
}
// work done in a family: the sum of its work counters (errors / refusals and bare _calls counters do not count); calls only = 0, no counters = undefined
const workSum = (o: Record<string, number>) => { const w = Object.entries(o).filter(([k]) => !NOT_WORK.test(k) && !CALLS.test(k)); return w.length ? w.reduce((a, [, v]) => a + v, 0) : Object.keys(o).some(k => CALLS.test(k)) ? 0 : undefined; };

// switches whose counters have no name in the agent's patches answer: their repro reads them itself (value_mark / value_check) and the job log holds
// the changes. switch -> the marks that must have risen. A rerun appends to the same log, so only the part after the last profile start counts.
// mutant: ["earlier run in the log proves", ".split(/^.*\\bprofile-world\\.ts --tag .*$/m).at(-1)!, last =", ".split(/(?!)/m).at(-1)!, last ="]
// mutant: ["one risen mark is enough", "Math.min(...v as number[])", "Math.max(...v as number[])"]
// mutant: ["missing mark ignored", "v?.every(x => x !== undefined) ?", "v?.some(x => x !== undefined) ?"]
const STEP_PROOF: Record<string, string[]> = { readyowndone: ['asks', 'through', 'native'] }; // docs/664 §8: [6036], [6037], the native let-through line
export function stepProof(sw: string, log?: string): number | undefined {
  const run = (log ?? '').split(/^.*\bprofile-world\.ts --tag .*$/m).at(-1)!, last = new Map<string, number>();
  for (const m of run.matchAll(/ step value_check\b.*"name":"(\w+)",.*"change":(-?\d+)/g)) last.set(m[1], Number(m[2]));
  const v = STEP_PROOF[sw]?.map(n => last.get(n));
  return v?.every(x => x !== undefined) ? Math.min(...v as number[]) : undefined;
}

// the switches of one job, each judged: verdict lines "PASS: <switch>-check: ..." plus the counter families the job names
export function switchVerdicts(row: any, job: any, log?: string, hasProof = false): SwitchV[] {
  const lines: string[] = row?.verdict ?? [], jobText = norm(JSON.stringify(job ?? {}));
  const sw = new Map<string, SwitchV>();
  for (const l of lines) {
    const m = /^(PASS|FAIL)[^:]*: ([A-Za-z][\w.-]*?)(?:-check|-force)?: (.*)$/.exec(l);
    if (!m) continue;
    const hollow = /rule not met|\b0 events\b|\b0 of \d+ events/.test(m[3]);
    sw.set(m[2], { sw: m[2], kind: m[1] === 'FAIL' ? 'FAIL' : hollow ? 'HOLLOW' : 'PASS', why: hollow ? m[3].slice(0, 110) : '' });
  }
  const fams = familyCounters(row, log), reported = [...String(JSON.stringify(job?.run?.script ?? []).match(/--fixes-report","([^"]+)/)?.[1] ?? '').split(','), ...String(job?.run?.profile?.fixesReport ?? '').split(',')].filter(Boolean);
  for (const [f, o] of fams) {
    if (!(jobText.includes(norm(f)) || reported.includes(f)) || (INFRA.test(f) && !reported.includes(f))) continue;
    const sum = workSum(o);
    if (sum === undefined) continue;
    const key = [...sw.keys()].find(k => norm(k).includes(norm(f)) || norm(f).includes(norm(k))) ?? f, cur = sw.get(key);
    const hollow = sum === 0, why = hollow ? `family ${f}: work counters stayed 0${Object.keys(o).some(k => NOT_WORK.test(k) && o[k] > 0) ? ' (error counters rose)' : ''}${Object.keys(o).every(k => CALLS.test(k)) ? ' (only _calls counters)' : ''}` : '';
    if (!cur) sw.set(key, { sw: key, kind: hollow ? 'HOLLOW' : 'PASS', why });
    else if (cur.kind === 'PASS' && hollow) sw.set(key, { sw: key, kind: 'HOLLOW', why });
  }
  for (const f of reported) { const v = fams.has(f) ? undefined : stepProof(f, log); if (v !== undefined) sw.set(f, v > 0 ? { sw: f, kind: 'PASS', why: '' } : { sw: f, kind: 'HOLLOW', why: `${f}: a repro counter stayed 0` }); }
  // a family named by --fixes-report with no counter series at all (prefix differs from the switch name, one mark only, no fixActivity): cannot be judged
  for (const f of reported) if (!fams.has(f) && ![...sw.keys()].some(k => norm(k).includes(norm(f)) || norm(f).includes(norm(k))) && !hasProof)
    sw.set(f, { sw: f, kind: 'HOLLOW', why: `family ${f}: no counters found (prefix differs, or one mark only) and no proof counter maps it`, unclear: true });
  return [...sw.values()];
}

// proof value of a rule name: nativeRequire reads row.nativeDelta (queue.ts flatDelta; "@name" = the after value), fixesRequire the ts3fixes
// counter change; a repros window's own row counts too. undefined = the row does not carry the counter at all
function proofValue(n: string, row: any): number | undefined {
  const rows = [row, ...(row?.repros ?? [])], vals: number[] = [];
  for (const r of rows) {
    const d = deltas(r), v = n.startsWith('@') ? (r?.nativeDelta?.[n] ?? r?.counters?.after?.[n.slice(1)] ?? d[n.slice(1)]) : (r?.nativeDelta?.[n] ?? d[n] ?? d[`fixes:${n}`] ?? r?.counters?.delta?.[n.replace(/\.(\d+)$/, '_$1')]);
    if (typeof v === 'number') vals.push(v);
  }
  return vals.length ? Math.max(...vals) : undefined;
}
const BAD_LINE = /^(FAIL|STOP)\b|FAIL:|(?<!\b(?:no|0|without) )ERROR/, NOT_A_FAIL = /^(PASS|SOFT IGNORED |note:|REPORT:|first attempt|\(failed as expected\)|\(hung as expected\)|\(crashed as expected\))/;
// a hollow line names the case that never happened ("hollow repro: <text>", a "HOLLOW" tool verdict); a bare /hollow/i also hit
// world names ("Midnight Hollow.world") and switch names (deadsimhollow_sims)
export const EMPTY_SWEEP = /^summary: clouded-sweep .*: lots 0 PASS /;
// a repro's recap of its soft steps: it only repeats the SOFT FAIL lines ("FAIL: N stuck (+N soft ...)" is its own FAIL and stays)
const SOFT_RECAP = /FAIL: \d+ soft step failure\(s\):|\bsoft failures(?: before this stop)? \(\d+\):|: soft failures: /;
// queue.ts window head lines and its repro stop line name no failure: the child's own FAIL lines follow them
const HEAD = /^(FAIL: (?:[\w.-]+: |game \d+(?: (?:on|off))?: )?profile (?:\d+ min|stopped at |loop (?:cap|window end) reached)|STOP: \S+ failed: \d+ repros not run )/;
const quiet = (s: string) => /noisy machine|machine load|cancel/i.test(s);
const EXPLAINED = /noisy machine|machine load|NOT comparable|^FAIL: profile \d+ min|\brun void\b|child stopped|cancel|events not fired|log rules not checked/i; // FAIL lines a noise stop writes itself
const same = (a: unknown, b: unknown) => String(a).replace(/\\/g, '/') === String(b).replace(/\\/g, '/');

// one row (+ its queue job, + the job log text) -> verdict. Fail closed: anything unknown, missing, partial, stale or unparsed is unclear (needs agent), never PASS.
export function judge(queue: string, row: any, job?: any, log?: string): JobVerdict {
  const id = String(row?.job ?? job?.id ?? '?'), prof = job?.run?.profile ?? {};
  const sw0 = String(prof.ab ?? prof.fixesOn ?? (typeof prof.repro === 'string' ? prof.repro : '') ?? '') || id;
  const measuring = /profile/.test(id) && !prof.ab && !prof.fixesOn;
  const mk = (kind: Kind, why: string, x: Partial<JobVerdict> = {}): JobVerdict => ({ queue, job: id, kind, suggest: measuring && kind === 'PASS' ? 'none (measuring job)' : SUGGEST[kind], switch: sw0, why: why.slice(0, 160), measuring, switches: [], ...x });
  if (!row) return mk('VOID', 'no row: job not run (or the queue stopped before it)', { unclear: true });
  if (typeof job?.asi === 'string' && !same(job.asi, row.asi)) return mk('VOID', `stale row: it ran asi ${row.asi ?? '?'}, the queue pins ${job.asi}`, { unclear: true });
  const lines: string[] = [...(row.verdict ?? []), ...(row.error ? [String(row.error)] : [])];
  const d = deltas(row);
  const misKeys = Object.entries(d).filter(([k, v]) => misKey(k) && v > 0).map(([k, v]) => `${k}=${v}`);
  const misL = lines.find(l => misLine(l) && !/^PASS/.test(l) && !NOT_A_FAIL.test(l));
  if (misKeys.length || misL) return mk('MISMATCH', misKeys.length ? misKeys.join(', ') : misL!);
  if (row.error && /no display for D3D/.test(String(row.error))) return mk('VOID', `console inactive, no data: ${String(row.error).split('\n')[0]}`); // docs/236: RERUN, no triage (no voidErr, not unclear)
  if (row.error && NEVER_RAN.test(String(row.error))) return mk('VOID', `never reached the game: ${String(row.error).split('\n')[0]}`, { voidErr: true });
  // a crash, a timeout or a real FAIL line always wins, also over a noise / cancel / void line in the same row
  const failLines = lines.filter(l => BAD_LINE.test(l) && !NOT_A_FAIL.test(l));
  if (row.crashed || row.timedOut || (row.pass === true && failLines.length)) return mk('FAIL', [row.crashed && `crash${row.crash ? `: ${String(row.crash).split('\n')[0].slice(0, 120)}` : ''}`, row.timedOut && 'timed out', ...failLines].filter(Boolean).join('; '));
  // a forbidden line that appeared (queue.ts logForbid / apexLogForbid) is a wrong result seen, not a missing one: FAIL even in a hollow
  // run (queue.ts eventsLine turns only the "events not fired" miss of a hollow run into HOLLOW)
  // mutant: ["a hollow run hides a forbidden line", "if (forbidden.length) return mk('FAIL'", "if (false) return mk('FAIL'"]
  const forbidden = failLines.filter(l => /^FAIL: forbidden (apex )?log lines: /.test(l));
  if (forbidden.length) return mk('FAIL', forbidden.join('; '));
  // save-matrix's end-of-run row for a switch read back off is a real FAIL: a hollow case in the same run does not hide it
  // mutant: ["a hollow run hides a switch off at the end", "if (tunablesOff) return mk('FAIL'", "if (false) return mk('FAIL'"]
  const tunablesOff = lines.find(l => /^(reload \w+: )?tunables-end: FAIL\b/.test(l));
  if (tunablesOff) return mk('FAIL', tunablesOff);
  // save-matrix's reload case labelled FAIL (not HOLLOW) has a real failed check, e.g. of the OFF save, whose own line carries no FAIL word
  // mutant: ["a hollow run hides a failed save-off check","if (reloadFail) return mk('FAIL'","if (false) return mk('FAIL'"]
  const reloadFail = lines.find(l => /^(reload \w+: )?reload: FAIL\b/.test(l));
  if (reloadFail) return mk('FAIL', reloadFail);
  // the autopilot would not answer an unknown dialog (queue.ts mode guard stopped the job): nothing was tested, VOID with a look, not a switch FAIL
  const noRule = lines.find(l => /autopilot: dialog with no safe button/.test(l));
  if (noRule) return mk('VOID', noRule.replace(/^FAIL: /, ''), { voidErr: true });
  const base = classify(row);
  const emptySweep = lines.find(l => EMPTY_SWEEP.test(l));   // PASS with 0 lots compared nothing (china-rb / france-rb 12-18)
  const hollowLine = lines.find(l => HOLLOW_LINE.test(l) && !/^(\S+: )?PASS\b/.test(l)) ?? (emptySweep && `hollow repro: ${emptySweep.slice(0, 90)} (a sweep that compared no lot)`);
  // a soft step goes on after it fails: a hollow one does not hide a real FAIL of the same run
  // mutant: ["a soft hollow hides a real fail", "&& realBesideSoft.length) return", "&& false) return"]
  // mutant: ["a window head counts as a real fail", "&& !HEAD.test(l)", ""]
  // mutant: ["the soft recap counts as a real fail", "!SOFT_RECAP.test(l)", "true"]
  const realBesideSoft = failLines.filter(l => !HOLLOW_LINE.test(l) && !EXPLAINED.test(l) && !SOFT_RECAP.test(l) && !HEAD.test(l));
  if (hollowLine?.startsWith('SOFT FAIL ') && realBesideSoft.length) return mk('FAIL', realBesideSoft.join('; '));
  // precheck.ts (docs/400): the world cannot test the job (offline fact or in-game abort): hollow by harness choice, not a clouding FAIL, no agent
  // a hard hollow stays HOLLOW (an earlier soft miss often causes it), but the reason names the other failures; added after mk's 160 cut
  const hollow = (why: string, x: Partial<JobVerdict> = {}) => { const v = mk('HOLLOW', why, x); if (realBesideSoft.length) v.why += ` | also failed: ${realBesideSoft.join('; ').slice(0, 300)}`; return v; };
  if (hollowLine && PRE_RE.test(hollowLine)) return hollow(hollowLine.replace(/^(N\/A|FAIL): /, ''), { pre: true });
  if (hollowLine) return hollow(hollowLine);
  if (base.v === 'VOID') {
    const noise = lines.some(quiet), real = failLines.filter(l => !EXPLAINED.test(l));
    if (noise && real.length) return mk('FAIL', real.join('; ')); // noise does not hide a real FAIL
    return mk('VOID', base.why, { voidErr: (!!row.error && !quiet(String(row.error))) || (!noise && failLines.length > 0) }); // noise / cancel alone is plain VOID; other errors need a look
  }
  if (base.v === 'N/A') return mk('VOID', base.why || 'N/A: not applicable here', { unclear: !base.why });
  if (base.v === 'FAIL') return mk('FAIL', base.why, { unclear: !base.why || /^exit code \?$/.test(base.why) });
  // F10: our own guard kill or a cancel is never data: a row that would otherwise PASS is VOID (a real FAIL above stays FAIL)
  if (row.killed || row.cancelled) return mk('VOID', `killed or cancelled, not data: ${String(row.killed || row.cancelled).slice(0, 100)}`);
  // expectFail OFF arm (queue.ts expectedFail rewrote the failure into a PASS): it proves the repro separates the arms, never "suggest ON"
  if (job?.expectFail || lines.some(l => /^PASS: failed as expected \(expectFail\)/.test(l))) return mk('PASS', lines.find(l => /^PASS: failed as expected/.test(l)) ?? 'expectFail arm', { suggest: 'none (expectFail arm)' });
  // expectCrash arm (queue.ts expectedCrash): the wanted crash is its PASS, no switch to suggest
  if (job?.expectCrash || lines.some(l => /^PASS: REPRODUCED: crashed as expected/.test(l))) return mk('PASS', lines.find(l => /^PASS: REPRODUCED/.test(l)) ?? 'expectCrash arm', { suggest: 'none (expectCrash arm)' });
  // PASS: did the proof fire?
  const nat = [...proofNames(job?.nativeRequire), ...(prof.repros ?? []).flatMap((r: any) => proofNames(r?.nativeRequire))], names = [...proofNames(prof.fixesRequire), ...(prof.repros ?? []).flatMap((r: any) => proofNames(r?.fixesRequire)), ...nat];
  const natChecked = lines.some(l => /^PASS: repro events fired/.test(l)); // queue.ts checkRequire already failed a missing nativeRequire counter (row kept no nativeDelta)
  const switches = switchVerdicts(row, job, log, names.length > 0);
  const bad = switches.filter(s => s.kind !== 'PASS');
  if (bad.length) return mk(bad.some(s => s.kind === 'FAIL') ? 'FAIL' : 'HOLLOW', bad.map(s => `${s.sw}: ${s.why || s.kind}`).join('; '), { switches, unclear: bad.some(s => s.unclear) });
  const vals = names.map(n => [n, proofValue(n, row)] as const);
  // the row's fixActivity is a census subset (bookcarry_ended, dancefloorguard_calls absent in release-verify-v034-rc1211): profile-world's own
  // "PASS: fixes counters <rule>" line (job log or row) already checked the counter change, so it proves the names it lists
  const fixesOk = new Set([...lines, ...(log ?? '').split('\n')].flatMap(l => /PASS: fixes counters (.*)$/.exec(l)?.[1].split(/[,;]\s*/).map(t => t.replace(/\s*(>=|>|=>|<|<=|=).*$/, '').trim()) ?? []));
  const missing = vals.filter(([n, v]) => v === undefined && !(natChecked && nat.includes(n)) && !fixesOk.has(n)).map(([n]) => n);
  if (missing.length) return mk('HOLLOW', `proof counters missing from the row: ${missing.join(', ')}`, { switches, unclear: true });
  const still0 = vals.filter(([, v]) => v !== undefined && !(v > 0)).map(([n]) => n); // every proof term must move, not only one
  if (still0.length) return mk('HOLLOW', `proof counters did not move: ${still0.join(', ')}`, { switches });
  if (names.length && names.every(n => CALLS.test(n))) return mk('HOLLOW', `only _calls proof counters (a call is not work): ${names.join(', ')}`, { switches, unclear: true });
  // a switch under test (profile.ab / fixesOn) needs some proof: a proof counter, a "PASS: <sw>-check" line or a family counter that moved
  const under = String(prof.ab ?? prof.fixesOn ?? '').split(',').filter(Boolean);
  if (under.length && !names.length && !under.every(u => switches.some(x => norm(x.sw).includes(norm(u)) || norm(u).includes(norm(x.sw)))))
    return mk('HOLLOW', `switch ${under.join(',')}: no proof counter, check line or family counter maps to it`, { switches, unclear: true });
  if (typeof prof.repro === 'string' && prof.repro && !lines.some(l => /repro events fired/.test(l))) return mk('HOLLOW', `repro ${prof.repro}: no "repro events fired" line`, { switches });
  if (!lines.length) return mk('PASS', 'no verdict lines', { unclear: true, switches });
  return mk('PASS', lines.find(l => /^ts3fixes activity/.test(l)) ?? lines[0], { switches });
}

// ---- input resolution
export type Src = { name: string; jsonl?: string; queueJson?: any; problem?: string };
const parseMd = (f: string) => { const m = /^(\d{4}-\d\d-\d\d)-queue-([\w-]+?)(?:\.[A-Za-z0-9-]+)?\.md$/.exec(basename(f)); return m ? { date: m[1], name: m[2] } : undefined; };
// the results jsonl of a queue: exact date when given, else the newest date. Same-date files in several checkouts are ambiguous (problem set, no file)
// unless they are the same path: pass the .jsonl path to pick one. No any-date fallback when a date is asked for.
export function findJsonl(name: string, roots: string[], date?: string): { file?: string; problem?: string } {
  const re = new RegExp(`^${name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}-(\\d{4}-\\d\\d-\\d\\d)\\.jsonl$`);
  const hits = [...new Set(roots.map(r => resolve(r)))].flatMap(r => { const d = join(r, 'probe-out', 'queue'); return existsSync(d) ? readdirSync(d).filter(f => re.test(f)).map(f => ({ f: join(d, f), date: re.exec(f)![1] })) : []; })
    .filter(h => !date || h.date === date).sort((a, b) => a.date.localeCompare(b.date) || (a.f < b.f ? -1 : 1));
  if (!hits.length) return { problem: date ? `no ${name}-${date}.jsonl in any checkout (a different date is never used)` : undefined };
  const top = hits.filter(h => h.date === hits.at(-1)!.date);
  return top.length > 1 ? { problem: `ambiguous: ${top.length} same-date results files in several checkouts (${top.map(h => h.f).join(' | ')}); pass the .jsonl path` } : { file: top[0].f };
}
export const newestJsonl = (name: string, roots: string[], date?: string): string | undefined => findJsonl(name, roots, date).file;
// mutant: ["archived queue json not found", "['', 'archive', 'lenovo']) { const f", "['']) { const f"]
export function loadQueueJson(name: string, roots: string[]): any {
  // archive/, lenovo/: results of a moved queue keep their pin and counter rules
  for (const r of roots) for (const s of ['', 'archive', 'lenovo']) { const f = join(r, 'tools', 'harness', 'queues', s, `${name}.json`); if (existsSync(f)) try { return JSON.parse(readFileSync(f, 'utf8')); } catch { /* next */ } }
  return undefined;
}
export function chainQueues(name: string, roots: string[]): string[] | undefined {
  for (const r of roots) {
    const f = join(r, 'probe-out', 'queue', `chain-${name}.json`);
    if (!existsSync(f)) continue;
    const j = JSON.parse(readFileSync(f, 'utf8')), l = Array.isArray(j) ? j : (j.queues ?? j.jobs ?? []);
    // chain.ts writes the queue as a path (tools/harness/queues/<name>.json, maybe ?only=...): the results jsonl is named by <name> (12-12: every chain verdict was VOID)
    return l.map((x: any) => typeof x === 'string' ? x : x.queue ?? x.name).filter(Boolean).map((q: string) => basename(q.split('?')[0]).replace(/\.json$/, ''));
  }
  return undefined;
}
// the job log next to the jsonl: <queue>-<date>-<job>.log (its `mark <n> fixes:` lines)
const jobLog = (jsonl: string, queue: string, job: string) => {
  const date = /-(\d{4}-\d\d-\d\d)\.jsonl$/.exec(jsonl)?.[1], f = join(dirname(jsonl), `${queue}-${date}-${job}.log`);
  try { return existsSync(f) ? readFileSync(f, 'utf8') : undefined; } catch { return undefined; }
};
// queue.ts adds job ids at run time: <id>-retry / retriedAs (deadlock retry), <id>-kc / relaunchedAs (known cause), <id>-rerun / rerun (noisy machine).
// The row that points to a follow-up is superseded; the final attempt of the chain decides.
const nextId = (r: any): string | undefined => r?.retriedAs ?? r?.relaunchedAs ?? r?.rerun ?? undefined;
// STALE-PIN (F6 hole 4): chain.ts keeps q.propagate on each chain queue; a failed propagation means the queue ran on its old pin, so a FAIL there may be a fixed bug
export const STALE_RE = /BLOCKED|WARNING|conflict|missing/;
export function staleOf(queue: string, roots: string[]): string | undefined {
  let best: { start: string; why: string } | undefined;
  for (const r of roots) {
    const d = join(r, 'probe-out', 'queue'); if (!existsSync(d)) continue;
    for (const f of readdirSync(d).filter(x => /^chain-.*\.json$/.test(x))) {
      let j: any; try { j = JSON.parse(readFileSync(join(d, f), 'utf8')); } catch { continue; }
      for (const q of Array.isArray(j?.queues) ? j.queues : []) {
        if (typeof q?.queue !== 'string' || basename(q.queue.split('?')[0]).replace(/\.json$/, '') !== queue) continue;
        if (!best || String(q.start ?? '') >= best.start) best = { start: String(q.start ?? ''), why: STALE_RE.test(String(q.propagate ?? '')) ? String(q.propagate) : '' };
      }
    }
  }
  return best?.why || undefined;
}
// H1: a job with crashFix: true is "fixed" only after two PASS rows of the same asi sha; the verdict names the count
export function crashFixNote(jobId: string, rows: any[]): string {
  const ok = rows.filter(r => String(r.job) === jobId && r.pass === true && !r.crashed && !r.killed);
  const n = ok.length ? Math.max(...[...new Set(ok.map(r => String(r.asiSha ?? '')))].map(sh => ok.filter(r => String(r.asiSha ?? '') === sh).length)) : 0;
  return n >= 2 ? '' : `crash fix: ${n} of 2 clean runs, not fixed yet`;
}
export function verdictQueue(name: string, jsonl: string | undefined, qj: any, problem?: string, stale?: string): JobVerdict[] {
  const star = (why: string): JobVerdict => ({ queue: name, job: '*', kind: 'VOID', suggest: 'RERUN', switch: name, why, unclear: true, switches: [] });
  const { rows, bad } = jsonl ? jsonlRowsChecked(jsonl) : { rows: [] as any[], bad: 0 };
  const out: JobVerdict[] = problem ? [star(problem)] : [];
  if (!rows.length) return [...out, star('no results rows (queue not run, results file missing, or wrong checkout: set TS3_REPO)')];
  if (bad) out.push(star(`${bad} results line(s) did not parse (half-written jsonl?): rows may be missing`));
  if (!qj) out.push(star('queue json not found: cannot check for missing jobs or the pinned build'));
  const last = new Map<string, any>(); for (const r of rows) last.set(String(r.job), r);
  const jobs: any[] = qj ? (Array.isArray(qj) ? qj : qj.jobs ?? []) : [];
  const byId = new Map(jobs.map(j => [String(j.id), j]));
  const seen = new Set<string>(), finals = new Map<string, any>();
  for (const id of [...jobs.map(j => String(j.id)), ...last.keys()]) {
    if (seen.has(id)) continue;
    let cur = id, r = last.get(cur); seen.add(cur);
    for (let n = nextId(r); n; n = nextId(r)) { if (seen.has(n)) break; cur = n; seen.add(n); r = last.get(n); if (!r) break; }
    const def = { ...(byId.get(cur) ?? byId.get(id) ?? {}), id: cur };
    if (r && def.asi === undefined && byId.get(id)?.asi !== undefined) def.asi = byId.get(id).asi;
    if (r) finals.set(cur, r);
    const log = r && jsonl ? jobLog(jsonl, name, cur) : undefined, v = judge(name, r, def, log), sw = log ? sweepRows(log) : [];
    const cf = def.crashFix && v.kind === 'PASS' ? crashFixNote(cur, rows) : '';
    if (cf) { v.suggest = 'RERUN'; v.why = `${cf}; ${v.why}`.slice(0, 200); v.unclear = true; }
    if (stale) { v.stale = true; v.why = `STALE-PIN (propagate: ${stale.slice(0, 120)}; the queue ran on its old pin, a fix may be missing: propagate.ts status) ${v.why}`.slice(0, 400); if (v.kind !== 'PASS') v.unclear = true; }
    if (r?.report?.length) v.why = `${v.why} | ${r.report.join('; ')}`; // queue.ts logReport: report only, kind unchanged
    if (sw.length) v.sweep = sw; // clouded_sweep jobs (clouded-sweep.ts): the per-lot PASS / FAIL / SKIP table
    out.push(v);
  }
  const shas = new Map<string, Set<string>>(); // one pinned asi path, two shas = rebuilt mid-queue
  for (const r of finals.values()) if (r.asi && r.asiSha) shas.set(String(r.asi), (shas.get(String(r.asi)) ?? new Set()).add(String(r.asiSha)));
  for (const [a, set] of shas) if (set.size > 1) out.push(star(`mixed build: ${a} ran as ${set.size} different asi shas in one queue`));
  return out;
}
// no agent for PASS and plain VOID; FAIL, MISMATCH, HOLLOW, VOID with errors and anything unclear need one
export const needsAgent = (v: JobVerdict[]) => v.some(x => x.kind === 'FAIL' || x.kind === 'MISMATCH' || (x.kind === 'HOLLOW' && !x.pre) || x.unclear || (x.kind === 'VOID' && x.voidErr));

export function resolve3(arg: string): { name: string; queues: Src[] } {
  const roots = baseRoots();
  if (/\.jsonl$/i.test(arg)) { // explicit results file: no search, no ambiguity
    const f = resolve(arg), m = /^(.*)-\d{4}-\d\d-\d\d\.jsonl$/.exec(basename(f));
    if (!m) throw new Error(`${arg}: not a results jsonl (<queue>-<date>.jsonl)`);
    return { name: m[1], queues: [{ name: m[1], jsonl: f, queueJson: loadQueueJson(m[1], [resolve(dirname(f), '..', '..'), ...roots]) }] };
  }
  if (/\.md$/i.test(arg)) {
    const f = resolve(arg), p = parseMd(f);
    if (!p) throw new Error(`${arg}: not a results md (<date>-queue-<name>.md)`);
    const root = resolve(dirname(f), '..', '..', '..'), rs = [root, ...roots], own = findJsonl(p.name, [root], p.date), hit = own.file ? own : findJsonl(p.name, rs, p.date);
    return { name: p.name, queues: [{ name: p.name, jsonl: hit.file, problem: hit.problem, queueJson: loadQueueJson(p.name, rs) }] };
  }
  const names = chainQueues(arg, roots) ?? [arg];
  return { name: arg, queues: names.map(n => { const h = findJsonl(n, roots); return { name: n, jsonl: h.file, problem: h.problem, queueJson: loadQueueJson(n, roots) }; }) };
}

export function render(all: JobVerdict[]): string {
  const out: string[] = [];
  for (const v of all) {
    out.push(`${v.queue}/${v.job}: ${v.kind} -> ${v.suggest}${v.measuring || v.switches.length > 1 ? '' : ` [${v.switch}]`} ${v.why}`);
    if (v.switches.length > 1) for (const s of v.switches) out.push(`    ${s.sw}: ${s.kind} -> ${SUGGEST[s.kind]}${s.why ? ` (${s.why})` : ''}`);
    for (const l of v.sweep ?? []) out.push(`    ${l}`);
  }
  out.push(RANK.slice().reverse().map(k => `${all.filter(v => v.kind === k).length} ${k}`).join(', '), `needs agent: ${needsAgent(all) ? 'yes' : 'no'}`);
  return out.join('\n');
}

// ---- self-test: unit cases, then the golden set (real past rows, compacted; tools/harness/fixtures/verdict/*.json)
export const FIXTURES = join(import.meta.dirname, 'fixtures', 'verdict');
function selfTest() {
  const fs = process.getBuiltinModule('node:fs'), os = process.getBuiltinModule('node:os');
  // read-only: no write call in the code above this function (the only output is stdout)
  const src = readFileSync(import.meta.filename, 'utf8'), code = src.slice(0, src.indexOf('function selfTest()'));
  assert.doesNotMatch(code.replace(/^\s*\/\/.*$/gm, ''), /\b(write|append|rm|rename|copyFile|unlink|mkdir|truncate|chmod|symlink|cp|createWriteStream|copyFileSync|cpSync)\w*\s*\(|\bfs\.promises\b|\bwriteFile\w*\b|\bexecFileSync\(\s*'(?:gh|git)',\s*\[\s*'(?:commit|push|merge|add)'/, 'verdict.ts must stay read-only');
  const base = { job: 'a', exitCode: 0, pass: true, start: 'fresh' };
  const J = (row: any, job?: any, log?: string) => judge('q', { ...base, ...row }, job, log);
  assert.equal(J({ verdict: ['PASS: profile 10 min', 'ts3fixes activity: x 0->3', 'PASS: repro events fired'] }).kind, 'PASS');
  assert.equal(J({ verdict: ['PASS: profile 10 min'] }).suggest, 'suggest ON');
  assert.equal(J({ pass: false, crashed: true, crash: 'fault at 0x1', verdict: [] }).kind, 'FAIL');
  const ec = J({ pass: true, crashed: false, verdict: ['PASS: REPRODUCED: crashed as expected (expectCrash): x', '(crashed as expected) FAIL: game died'] });
  assert.ok(ec.kind === 'PASS' && ec.suggest === 'none (expectCrash arm)', JSON.stringify(ec));
  assert.equal(J({ pass: false, verdict: ['FAIL: 2 new script errors (max 0)'] }).suggest, 'suggest OFF');
  assert.equal(J({ pass: false, verdict: ['VOID: runInvalid: noisy machine (other CPU 14% >= 10%); noise high'] }).kind, 'VOID');
  assert.equal(J({ pass: false, error: 'asi missing: x (refused before touching the game)' }).voidErr, true);
  { const c = J({ pass: false, error: 'cycle.ts --restart exit 1: agentPackage pin 878787878787, but the ts3agent.package to run is fefefefefefe (refused before touching the game)' }); assert.deepEqual([c.kind, c.voidErr], ['VOID', true], 'agentPackage pin refusal never ran'); }
  assert.equal(judge('q', undefined, { id: 'z' }).kind, 'VOID');
  { const c = J({ pass: false, error: 'session disconnected from console (another user is active); no display for D3D; refused before the game started', verdict: ['VOID: console inactive, no data (rerun): x', 'FAIL: UNKNOWN: no ts3native.log copy'] }); assert.deepEqual([c.kind, c.suggest, !!c.voidErr, !!c.unclear, needsAgent([c])], ['VOID', SUGGEST.VOID, false, false, false], 'console refusal: RERUN, no triage'); }
  assert.equal(J({ na: true, verdict: ['N/A: vanilla'] }).kind, 'VOID');
  assert.equal(J({ pass: false, verdict: ['FAIL: hollow repro: the P4 internal calls were never registered'] }).kind, 'HOLLOW');
  { const h = 'SOFT FAIL step 18 reflect_call: FAIL: hollow repro: no lot', f = 'SOFT FAIL step 20 npc_ledger: FAIL: answer does not match /x/', sum = 'r: FAIL: 2 soft step failure(s): step 18 reflect_call: x | step 20 npc_ledger: y (expected: z)';
    const k = (verdict: string[], x: any = {}) => J({ pass: false, verdict, ...x }).kind;
    assert.equal(k([h, 'FAIL: 2 new script errors (max 0)']), 'FAIL', 'soft HOLLOW + hard FAIL');
    assert.equal(k([h, f, sum]), 'FAIL', 'soft HOLLOW + another soft FAIL');
    assert.equal(k([f, h]), 'FAIL', 'order does not matter');
    assert.equal(k([h, sum, 'soft failures (1): step 18 reflect_call: x', 'FAIL: prefix steps 0-19: soft failures: step 18 x']), 'HOLLOW', 'soft HOLLOW + its recaps');
    assert.equal(k([h, 'r: FAIL: 1 stuck (+1 soft step failure(s))']), 'FAIL', 'a FAIL with a soft count is its own FAIL');
    assert.equal(k(['FAIL: hollow repro: no lot']), 'HOLLOW', 'hard HOLLOW alone');
    const hard = 'FAIL: hollow repro: ' + 'n'.repeat(200), w = J({ pass: false, verdict: [f, hard] });
    assert.ok(w.kind === 'HOLLOW' && w.why.endsWith(` | also failed: ${f}`), 'hard HOLLOW names the soft failure');
    assert.doesNotMatch(J({ pass: false, verdict: [hard, sum] }).why, /also failed/);
    for (const head of ['FAIL: w1: profile 10 min, first window after load', 'FAIL: w1: profile stopped at 20 events after 15.3 min (x), cap 20 min, reused session (#1 since load)', 'FAIL: game 1: profile 10 min, first game after the load', 'FAIL: game 2 off: profile 10 min, after a rewind',
      'FAIL: profile stopped at 20 events after 15.3 min (x), cap 20 min, unseeded (rng-compare.ts)', 'FAIL: profile loop cap reached: 4 events after 20.1 min, rule not met, cap 20 min, seed 1 (rng-compare.ts)', 'STOP: w1 failed: 3 repros not run (daytime rule; x)'])
      assert.equal(k([head, h]), 'HOLLOW', head);
    assert.equal(k(['FAIL: w1: profile 10 min, first window after load', h, 'FAIL: w1: fixes on: x not read back']), 'FAIL', 'a real FAIL beside a head line');
    assert.equal(k([h, 'FAIL: w1: profile-world crashed']), 'FAIL', 'only the head forms are skipped');
    for (const x of [{ crashed: true }, { timedOut: true }]) assert.equal(k([h], x), 'FAIL');
    assert.equal(k([h, 'FAIL: forbidden log lines: log /x/ 1 lines (max 0)']), 'FAIL'); }
  // precheck.ts (docs/400): HOLLOW-PRE (in-game abort = FAIL row, offline = N/A row) is hollow + harness, no agent, never a FAIL
  { const a = J({ pass: false, verdict: ['FAIL: HOLLOW-PRE deferrableHomes>=1: got 0 (cloudedsaveload: mark source=save lots=0 vacant=0); child stopped'] }), b = J({ na: true, verdict: ['N/A: HOLLOW-PRE PRECHECK-FAIL wbData Sunset Valley.world: no world-builder data (x)'] });
    for (const v of [a, b]) { assert.equal(v.kind, 'HOLLOW'); assert.equal(v.pre, true); assert.ok(!needsAgent([v]), 'no agent for a pre-check abort'); assert.ok(!/^(FAIL|N[/]A): /.test(v.why)); }
    assert.ok(needsAgent([J({ pass: false, verdict: ['FAIL: hollow repro: x'] })]), 'an ordinary hollow still needs an agent'); }
  assert.ok(HOLLOW_LINE.test('FAIL: HOLLOW-PRE wbData: got 0 (x)'));
  // real lines: a world named Hollow or a deadsimhollow counter is not a hollow verdict (mh-clouded-sweep 2026-12-08)
  assert.ok(HOLLOW_LINE.test('step 13 reflect_call: hollow repro: no spawn') && HOLLOW_LINE.test('fartrace-pair: HOLLOW'));
  assert.ok(!HOLLOW_LINE.test('summary: clouded-sweep Midnight Hollow.world: lots 16 PASS 9 FAIL 0 SKIP 7 N/A 0 not-reached 0 budget ok rewound 0 rewind-fails 0 tainted-possible 0 rewind off'));
  assert.ok(!HOLLOW_LINE.test('PASS deadsim on: 3 trips, switches on read back, deadsimhollow_sims > 0'));
  assert.equal(J({ pass: true, verdict: ['summary: clouded-sweep China.world: lots 0 PASS 0 FAIL 0 SKIP 0 N/A 0 not-reached 0 budget ok rewind off'] }).kind, 'HOLLOW', '0-lot sweep is hollow');
  assert.equal(J({ pass: true, verdict: ['summary: clouded-sweep Midnight Hollow.world: lots 16 PASS 9 FAIL 0 SKIP 7 N/A 0 not-reached 0 budget ok'] }).kind, 'PASS');
  // queue.ts eventsLine: a hollow run's logRequire miss is HOLLOW; a real miss and a forbidden line stay FAIL, hollow or not
  assert.equal(J({ pass: false, verdict: ['FAIL: hollow repro: no Sim left the lot; x until [] not met in 60 s', 'HOLLOW: events not fired: log /^a/ 0 lines (want >= 1) (hollow run: FAIL: hollow repro: no Sim left the lot)'] }).kind, 'HOLLOW');
  assert.equal(J({ pass: false, na: true, verdict: ['N/A: repro step x: none spawned', 'HOLLOW: events not fired: log /^a/ 0 lines (want >= 1) (hollow run: N/A: repro step x: none spawned)'] }).kind, 'HOLLOW', 'N/A precheck + miss: HOLLOW, not FAIL');
  assert.equal(J({ pass: false, verdict: ['PASS: profile 10 min', 'FAIL: events not fired: log /^a/ 0 lines (want >= 1)'] }).kind, 'FAIL', 'a real miss stays FAIL');
  const fh = J({ pass: false, verdict: ['FAIL: hollow repro: h; x until [] not met in 60 s', 'HOLLOW: events not fired: log /^a/ 0 lines (want >= 1) (hollow run: FAIL: hollow repro: h)', 'FAIL: forbidden log lines: log /^HOUSEHOLD CHECK MISSED/ 2 lines (max 0)'] });
  assert.deepEqual([fh.kind, fh.why], ['FAIL', 'FAIL: forbidden log lines: log /^HOUSEHOLD CHECK MISSED/ 2 lines (max 0)'], 'a forbidden line is FAIL even in a hollow run');
  assert.equal(J({ pass: false, verdict: ['FAIL: hollow repro: h', 'tunables-end: FAIL'] }).kind, 'FAIL', 'a switch off at the end wins over hollow');
  assert.equal(J({ pass: false, verdict: ['reload: FAIL', 'case ran: FAIL: hollow repro: h'] }).kind, 'FAIL', 'a failed save-off check wins over hollow');
  assert.equal(J({ pass: false, verdict: ['reload: HOLLOW', 'case ran: FAIL: hollow repro: h'] }).kind, 'HOLLOW');
  assert.equal(J({ pass: false, verdict: ['FAIL: hollow repro: h', 'FAIL: forbidden apex log lines: apex log /x/ 1 lines (max 0)'] }).kind, 'FAIL');
  assert.equal(J({ pass: true, verdict: ['PASS: failed as expected (expectFail): FAIL: forbidden log lines: x', '(failed as expected) FAIL: forbidden log lines: x'] }, { id: 'a', expectFail: true }).kind, 'PASS', 'an expectFail arm keeps its PASS');
  assert.equal(J({ pass: true, verdict: ['marriage-move-off: PASS: steps done (expected: OFF ... FAIL/HOLLOW if the flag was never clear)'] }).kind, 'PASS', 'advice text with HOLLOW is not a hollow verdict');
  assert.equal(J({ pass: false, verdict: ['SOFT FAIL step 18 reflect_call: 16:49:28 FAIL: hollow repro: no lot'] }).kind, 'HOLLOW');
  assert.equal(J({ pass: false, verdict: ['repro x step list_sims [precondition: the Sims must exist, else HOLLOW (not a fix result)]'] }).kind, 'HOLLOW');
  const prof = (p: any) => ({ id: 'a', run: { profile: { minutes: 5, ...p } } });
  const zero = { fixActivity: { counters: { doormirror_builds: { before: 0, after: 0 }, other_x: { before: 0, after: 9 } } }, verdict: ['PASS: profile'] };
  assert.equal(J(zero, prof({ fixesRequire: 'doormirror_builds>=1' })).kind, 'HOLLOW');
  assert.equal(J(zero, prof({ fixesRequire: 'other_x>=1,doormirror_builds>=1' })).kind, 'HOLLOW'); // the named family doormirror never worked, even though other_x moved
  assert.equal(J(zero, prof({ fixesRequire: 'other_x<5000' })).kind, 'PASS'); // upper bound only: not a proof counter
  assert.deepEqual(proofNames('a>=0,b>=1,c>0,d>=-1,e<5'), ['b', 'c'], 'lower bounds: >= 1 or > 0 only');
  assert.equal(J({ timedOut: true, verdict: ['PASS: profile'] }).kind, 'FAIL', 'a timeout fails even when the queue said pass');
  assert.equal(J({ pass: true, verdict: ['SOFT IGNORED step 18 reflect_call: FAIL: repro step reflect_call answer does not match /x/: created=none'] }).kind, 'PASS', 'a soft:ok step failure is not a FAIL');
  assert.equal(J({ pass: true, verdict: ['FAIL: repro step reflect_call answer does not match'] }).kind, 'FAIL', 'a hard FAIL line still fails a pass row');
  const flat = { fixActivity: { counters: { zz_made: { before: 3, after: 3 }, yy_made: { before: 0, after: 2 }, yy_calls: { before: 0, after: 5 } } }, verdict: ['PASS: profile'] };
  assert.equal(J(flat, prof({ fixesRequire: 'zz_made>=1' })).kind, 'HOLLOW', 'counter unchanged (before = after): no proof');
  assert.equal(J({ counters: { delta: { zzmade: 0 } }, verdict: ['PASS: profile'] }, prof({ fixesRequire: 'zzmade>=1' })).kind, 'HOLLOW', 'proof counter present but 0: did not move');
  assert.equal(J(flat, prof({ fixesRequire: 'yy_calls>=1' })).kind, 'HOLLOW', 'only _calls proof counters');
  assert.equal(J(flat, prof({ fixesRequire: 'yy_calls>=1,yy_made>=1' })).kind, 'PASS', 'a work counter beside a calls counter is proof');
  // proof counter absent from the row's fixActivity, but profile-world printed its PASS line (bookcarry-crowd-check-rc1119, 12-11)
  const bc = { verdict: ['PASS: profile 12 min', 'PASS: repro events fired'] }, bcJob = prof({ repro: 'book-carry-check', fixesRequire: 'bookcarry_ended>=1' });
  assert.equal(J(bc, bcJob, '01:35:15 PASS: fixes counters bookcarry_ended>=1\n').kind, 'PASS');
  assert.equal(J(bc, bcJob, '01:35:15 PASS: fixes counters other_x>=1\n').kind, 'HOLLOW'); // a PASS line for another counter proves nothing
  assert.equal(J(bc, bcJob).kind, 'HOLLOW');
  assert.equal(J({ verdict: ['PASS: profile'] }, prof({ repro: 'doorfast' })).kind, 'HOLLOW');
  assert.equal(J({ verdict: ['PASS: profile', 'PASS: repro events fired'] }, prof({ repro: 'doorfast' })).kind, 'PASS');
  // switch families of the job: all-zero work counters (errors do not count) = HOLLOW, even when the queue said PASS
  const fam = { fixActivity: { counters: { barsvc_served: { before: 0, after: 0 }, barsvc_errors: { before: 0, after: 7 } } }, verdict: ['PASS: profile', 'PASS: repro events fired'] };
  const hf = J(fam, { id: 'a', run: { script: ['x.ts', '--fixes-report', 'barsvc'] } });
  assert.deepEqual([hf.kind, hf.suggest], ['HOLLOW', 'RERUN']); assert.match(hf.why, /barsvc: family barsvc: work counters stayed 0 \(error counters rose\)/);
  assert.equal(J(fam, { id: 'a', run: { script: ['x.ts'] } }).kind, 'PASS'); // job does not name the family
  const log = 'x mark sr-pre fixes: barsvc_served=0 barsvc_errors=22\nx mark sr-end fixes: barsvc_served=0 barsvc_errors=31\n';
  assert.equal(J({ verdict: ['PASS: x'] }, { id: 'a', run: { script: ['x.ts', '--fixes-report', 'etspread,barsvc'] } }, log).kind, 'HOLLOW');
  assert.equal(J({ verdict: ['PASS: x'] }, { id: 'a', run: { script: ['x.ts', '--fixes-report', 'barsvc'] } }, log.replace('served=0 barsvc_errors=31', 'served=4 barsvc_errors=31')).kind, 'PASS');
  // a switch without counter names: the value_check marks of its repro in the job log (readyowndone, run of 2026-12-13 17:30)
  const vc = (n: string, c: number) => `09:36:29 repro readyowndone-crowd step value_check: {"ok":true,"result":{"name":"${n}","value":1367,"change":${c}}}\n`;
  const start = 'x $ node profile-world.ts --tag q --minutes 9\n', on = vc('asks', 594) + vc('through', 380) + vc('native', 89);
  const ro = (l?: string) => J({ verdict: ['PASS: profile 9 min', 'PASS: repro events fired'] }, prof({ repro: 'readyowndone-crowd', fixesReport: 'readyowndone' }), l).kind;
  assert.equal(ro(start + vc('asks', 0) + vc('native', 0) + on), 'PASS', 'off arm 0, on arm risen');
  assert.equal(ro(start + vc('asks', 594) + vc('through', 380) + vc('native', 0)), 'HOLLOW', 'one mark stayed 0');
  assert.equal(ro(start + on + start + vc('asks', 594)), 'HOLLOW', 'marks of an earlier run in the same log prove nothing');
  assert.equal(ro(), 'HOLLOW', 'no log, no proof');
  assert.equal(stepProof('readyowndone', start + vc('asks', 594)), undefined, 'a mark that never came is unknown, not 0');
  // several switches in one job, judged one by one
  const multi = J({ verdict: ['PASS: aa-check: profile 2 min', 'PASS: bb-check: profile 2 min', 'PASS: cc-loop: loop cap reached: 0 events after 9 min, rule not met'] }, { id: 'a', run: {} });
  assert.deepEqual(multi.switches.map(s => `${s.sw}:${s.kind}`), ['aa:PASS', 'bb:PASS', 'cc-loop:HOLLOW']);
  assert.equal(multi.kind, 'HOLLOW');
  // MISMATCH: counters (dfMisA, Mode R lines, a fixes counter), not dfMissRec / "0 mismatches"
  const mis = J({ counters: { delta: { dfMisA: 2, dfMissRec: 108 } }, verdict: ['PASS: profile'] });
  assert.deepEqual([mis.kind, mis.suggest, mis.why], ['MISMATCH', 'suggest OFF', 'dfMisA=2']);
  assert.equal(J({ counters: { delta: { dfMisA: 0, dfMissRec: 108, dfMisB: 0 } }, verdict: ['PASS: profile', 'ts3fixes activity: a 0->1'] }).kind, 'PASS');
  assert.equal(J({ pass: false, verdict: ['FAIL: [AutShadow] Mode R mismatch: A1 3, A3 1 (must be 0)'] }).kind, 'MISMATCH');
  assert.equal(J({ verdict: ['PASS: 0 mismatches, 120 pairs'] }).kind, 'PASS');
  assert.equal(J({ pass: false, verdict: ['FAIL: world alt compare mismatches 0, events not fired'] }).kind, 'FAIL');
  assert.equal(J({ pass: false, verdict: ['FAIL: world alt compare: pairs 120, mismatches 3'] }).kind, 'MISMATCH');
  assert.equal(J({ fixActivity: { counters: { autshadow_a2: { before: 0, after: 4 } } }, verdict: ['PASS'] }).kind, 'MISMATCH');
  assert.equal(J({ fixActivity: { counters: { widget_mismatch: { before: 1, after: 1 } } }, verdict: ['PASS: x'] }).kind, 'PASS');
  // mismatch regexes: case-insensitive keys, diff / diverge forms, zero-then-positive lines (regexCases)
  const regexCases: [(s: string) => boolean, string[], string[]][] = [
    [misKey, ['wdMismatch', 'fixes:wd_mismatch', 'verify_diff', 'fixes:jit_verify_diff', 'wdDiff', 'wdDiverge', 'dfMisA', 'autshadow_a2'], ['dfMissRec', 'wd_missing', 'diffusion', 'jitRefused', 'unified']],
    [misLine, ['FAIL: world alt compare: pairs 120, mismatches 3', '0 mismatches in pass 1, 5 in pass 2', 'wdMismatch: 2', 'FAIL: 4 diverged runs', 'FAIL: verify diff 7', 'sweep 0x29BC0057C419A520 census=equal objects=88/88 pose=equal state=differs fields=892 n=5 [FirePit.mPlaced x5]', 'sweep 0x29BC0057C419A520 census=equal objects=88/88 pose=equal state=differs fields=892 n=3 [Stereo.mLastPlayedStation x2, FirePit.mPlaced x1]'], ['sweep 0x29BC0057C419A520 census=equal objects=88/88 same=0 kept=0/0 tokens=32348 byref=0 ms=299.2 passes=3 pose=equal state=differs fields=892 n=2 [Stereo.mLastPlayedStation x2]', '0 mismatches, 120 pairs', 'mismatches 0, events not fired', 'no mismatch found', 'FAIL: 0 diverge in 40 runs', 'FAIL: nothing happened']],
  ];
  regexCases.push([(s: string) => BAD_LINE.test(s) && !NOT_A_FAIL.test(s), ['FAIL: ERROR in log', 'ERROR: boom', 'STOP now', 'x FAIL: y'], ['repro PASS: no ERROR lines in ts3native.log', 'repro PASS: 0 ERROR, 3 warn', 'PASS: ok', 'checked without ERROR']]);
  for (const [fn, yes, no] of regexCases) { for (const y of yes) assert.equal(fn(y), true, y); for (const n of no) assert.equal(fn(n), false, n); }
  assert.equal(J({ pass: false, verdict: ['FAIL: shadow: 0 mismatches in pass 1, 5 in pass 2'] }).kind, 'MISMATCH');
  assert.equal(J({ counters: { delta: { wdMismatch: 2 } }, verdict: ['PASS: x'] }).kind, 'MISMATCH');
  // noise / cancel never hide a crash, a timeout or a real FAIL line
  assert.equal(J({ pass: false, crashed: true, verdict: ['VOID: runInvalid: noisy machine (x); noise high', 'FAIL: 3 new script errors (max 0)'] }).kind, 'FAIL');
  assert.equal(J({ pass: false, timedOut: true, error: 'cancelled', verdict: [] }).kind, 'FAIL');
  assert.equal(J({ pass: false, error: 'cancelled by user', verdict: ['FAIL: 2 new script errors (max 0)'] }).kind, 'FAIL');
  assert.equal(J({ pass: false, error: 'noisy machine early: x', verdict: ['FAIL: noisy machine early: x; child stopped'] }).voidErr, false);
  // hollow = the change during the job, not the absolute value
  assert.equal(J({ fixActivity: { counters: { doormirror_builds: { before: 5, after: 5 } } }, verdict: ['PASS: profile'] }, prof({ fixesRequire: 'doormirror_builds>=1' })).kind, 'HOLLOW');
  assert.equal(J({ verdict: ['PASS: x'], fixActivity: { counters: { a_one: { before: 0, after: 1 } } } }, prof({ fixesRequire: 'a_one>=1,b_two>=1' })).unclear, true); // b_two missing from the row
  // expectFail arm: never "suggest ON"
  assert.equal(J({ verdict: ['PASS: failed as expected (expectFail): FAIL: x'] }, { id: 'a', expectFail: true, run: {} }).suggest, 'none (expectFail arm)');
  // measuring job: PASS, no switch suggestion
  const me = J({ job: 'bp-lot-profile', verdict: ['PASS: profile 10 min', 'PASS: repro events fired'] }, { id: 'bp-lot-profile', run: { profile: { repro: 'et-lot-cycle' } } });
  assert.deepEqual([me.kind, me.suggest], ['PASS', 'none (measuring job)']);
  // needs agent: no for PASS and plain VOID; yes for FAIL / MISMATCH / HOLLOW / VOID with errors / unclear
  assert.equal(needsAgent([J({ verdict: ['PASS: a'] }), J({ pass: false, verdict: ['VOID: noisy machine'] })]), false);
  for (const r of [{ pass: false, exitCode: undefined, verdict: [] }, { verdict: [] }, { pass: false, crashed: true, crash: 'x', verdict: [] }, { counters: { delta: { dfMisB: 1 } } },
    { pass: false, verdict: ['FAIL: hollow repro: x'] }, { pass: false, error: 'asi missing: x (refused before touching the game)' }]) assert.equal(needsAgent([J(r)]), true, JSON.stringify(r));
  assert.match(render([J({ verdict: ['PASS: a'] })]), /needs agent: no$/);
  assert.doesNotMatch(render([J({ verdict: ['PASS: a'] })]), /-> ON\b/); // suggestions only
  assert.match(render([{ ...J({ verdict: ['summary: clouded-sweep X: lots 1 PASS 1'] }), sweep: ['0x00000000000000FF PASS census=equal'] }]), /\n {4}0x00000000000000FF PASS census=equal\n/); // clouded_sweep per-lot table
  assert.equal(J({ verdict: ['PASS: a'] }, prof({ ab: 'yieldbodies' })).switch, 'yieldbodies');
  assert.deepEqual(parseMd('x/2026-11-29-queue-doorfast-shadow-ip-1129.md'), { date: '2026-11-29', name: 'doorfast-shadow-ip-1129' });
  assert.deepEqual(parseMd('2026-11-29-queue-jit-yb-correct-1129.ea-laptop.md'), { date: '2026-11-29', name: 'jit-yb-correct-1129' });
  assert.equal(parseMd('notes.md'), undefined);
  // F10 killed / cancelled rows are VOID, never data; a real FAIL of a killed row stays FAIL
  assert.equal(J({ killed: 'fail-fast guard', verdict: ['PASS: a'] }).kind, 'VOID');
  assert.equal(J({ cancelled: true, verdict: ['PASS: a'] }).kind, 'VOID');
  { const w = 'autopilot: dialog with no safe button, nothing clicked (x)', c = J({ pass: false, killed: w, error: w, verdict: [`FAIL: ${w}; child stopped`] }); assert.deepEqual([c.kind, c.voidErr], ['VOID', true], 'unknown dialog: VOID, not a switch FAIL'); }
  assert.equal(J({ killed: '', verdict: ['PASS: a'] }).kind, 'PASS', 'empty killed = not killed');
  assert.equal(J({ pass: false, killed: 'guard', verdict: ['FAIL: 2 new script errors (max 0)'] }).kind, 'FAIL');
  // H1 crash fix: two clean runs of one asi sha
  const cr = (job: string, sha: string, x: any = {}) => ({ job, pass: true, asiSha: sha, ...x });
  assert.match(crashFixNote('a', [cr('a', 's1')]), /1 of 2 clean runs/); assert.match(crashFixNote('a', []), /0 of 2/);
  assert.match(crashFixNote('a', [cr('a', 's1'), cr('a', 's2')]), /1 of 2/, 'two runs on different builds do not count');
  assert.match(crashFixNote('a', [cr('a', 's1'), cr('a', 's1', { crashed: true })]), /1 of 2/);
  assert.equal(crashFixNote('a', [cr('a', 's1'), cr('a', 's1'), cr('b', 's1')]), '');
  // STALE-PIN: a chain queue whose propagate failed labels its jobs; a clean or missing propagate does not
  {
    const sd = fs.mkdtempSync(join(os.tmpdir(), 'verdict-stale-'));
    try {
      fs.mkdirSync(join(sd, 'probe-out', 'queue'), { recursive: true });
      const qq = (queue: string, propagate: string, start: string) => ({ queue, propagate, start, status: 'done' });
      fs.writeFileSync(join(sd, 'probe-out', 'queue', 'chain-c1.json'), JSON.stringify({ queues: [qq('tools/harness/queues/sa.json', 'WARNING propagate.ts failed (exit 1): queue runs on its existing pin', '2026-12-21 01:00:00'), qq('tools/harness/queues/sb.json', 'sb: merged abc123', '2026-12-21 02:00:00'), qq('tools/harness/queues/sc.json?--only=x', 'sc: BLOCKED abc: conflict', '2026-12-21 03:00:00')] }));
      fs.writeFileSync(join(sd, 'probe-out', 'queue', 'chain-c2.json'), '{not json');
      assert.match(staleOf('sa', [sd]) ?? '', /^WARNING propagate\.ts failed/); assert.equal(staleOf('sb', [sd]), undefined); assert.match(staleOf('sc', [sd]) ?? '', /BLOCKED/); assert.equal(staleOf('zz', [sd]), undefined);
      fs.writeFileSync(join(sd, 'probe-out', 'queue', 'chain-c3.json'), JSON.stringify({ queues: [qq('tools/harness/queues/sa.json', '', '2026-12-21 05:00:00')] }));
      assert.equal(staleOf('sa', [sd]), undefined, 'a newer clean run of the same queue wins');
      const jf = join(sd, 'sa-2026-12-21.jsonl'); fs.writeFileSync(jf, JSON.stringify({ job: 'a', pass: false, exitCode: 1, start: 1, verdict: ['FAIL: boom'] }) + '\n');
      const sv = verdictQueue('sa', jf, { jobs: [{ id: 'a' }] }, undefined, 'WARNING propagate.ts failed');
      assert.ok(sv.find(x => x.job === 'a' && x.stale && /^STALE-PIN/.test(x.why) && x.kind === 'FAIL'), JSON.stringify(sv));
      assert.ok(!verdictQueue('sa', jf, { jobs: [{ id: 'a' }] }).some(x => x.stale));
    } finally { fs.rmSync(sd, { recursive: true, force: true }); }
  }
  const t = fs.mkdtempSync(join(os.tmpdir(), 'verdict-'));
  try {
    for (const d of ['probe-out/queue', 'docs/data/results', 'tools/harness/queues']) fs.mkdirSync(join(t, d), { recursive: true });
    const rows = [{ job: 'a', pass: true, exitCode: 0, start: 1, verdict: ['PASS: x', 'ts3fixes activity: k 0->2'], report: ['proven kX', 'not proven kY'] }, { job: 'b', pass: false, exitCode: 1, start: 1, verdict: ['FAIL: boom'] }, { job: 'b', pass: true, exitCode: 0, start: 1, verdict: ['PASS: rerun'] }];
    fs.writeFileSync(join(t, 'probe-out/queue/qq-2026-11-29.jsonl'), rows.map(r => JSON.stringify(r)).join('\n') + '\n');
    fs.writeFileSync(join(t, 'probe-out/queue/qq-2026-11-28.jsonl'), '{"job":"a","pass":false,"verdict":["FAIL: old"]}\n');
    fs.writeFileSync(join(t, 'docs/data/results/2026-11-29-queue-qq.md'), '# q');
    fs.mkdirSync(join(t, 'tools/harness/queues/archive')); fs.writeFileSync(join(t, 'tools/harness/queues/archive/old.json'), '{"jobs":[{"id":"z"}]}');
    assert.equal(loadQueueJson('old', [t])?.jobs[0].id, 'z', 'an archived queue still gives its rules');
    fs.writeFileSync(join(t, 'tools/harness/queues/qq.json'), JSON.stringify({ jobs: [{ id: 'a' }, { id: 'b' }, { id: 'c' }] }));
    fs.writeFileSync(join(t, 'probe-out/queue/chain-nightx.json'), JSON.stringify({ queues: ['qq', 'qq2'] }));
    const r = resolve3(join(t, 'docs/data/results/2026-11-29-queue-qq.md'));
    const v = verdictQueue(r.name, r.queues[0].jsonl, r.queues[0].queueJson);
    assert.deepEqual(v.map(x => `${x.job}:${x.kind}`), ['a:PASS', 'b:PASS', 'c:VOID']); // last row per job; c has no row
    assert.ok(v[0].kind === 'PASS' && v[0].why.endsWith('| proven kX; not proven kY'), v[0].why); // logReport: present and missing line, kind unchanged
    assert.doesNotMatch(v[1].why, /proven/);
    assert.equal(newestJsonl('qq', [t]), join(t, 'probe-out/queue/qq-2026-11-29.jsonl'));
    assert.deepEqual(chainQueues('nightx', [t]), ['qq', 'qq2']);
    fs.writeFileSync(join(t, 'probe-out/queue/chain-nighty.json'), JSON.stringify({ queues: [{ spec: 'tools/harness/queues/qq.json?only=a', queue: 'tools/harness/queues/qq.json' }] }));
    assert.deepEqual(chainQueues('nighty', [t]), ['qq']); // chain.ts rows carry the queue path
    fs.writeFileSync(join(t, 'probe-out/queue/chain-pathx.json'), JSON.stringify({ queues: [{ queue: 'tools/harness/queues/qq.json' }, 'tools/harness/queues/qq2.json?only=a'] }));
    assert.deepEqual(chainQueues('pathx', [t]), ['qq', 'qq2']); // chain.ts stores queue paths
    assert.equal(chainQueues('nope', [t]), undefined);
    assert.equal(verdictQueue('qq2', undefined, undefined)[0].kind, 'VOID');
  } finally { fs.rmSync(t, { recursive: true, force: true }); }
  // golden set: real past rows, each with the verdict our rules must give (per job, per switch, needs agent)
  const files = readdirSync(FIXTURES).filter(f => f.endsWith('.json')).sort();
  assert.ok(files.length >= 10, `golden set: ${files.length} fixtures, want >= 10`);
  const gt = fs.mkdtempSync(join(os.tmpdir(), 'verdict-gold-'));
  try {
    for (const f of files) {
      const x = JSON.parse(readFileSync(join(FIXTURES, f), 'utf8')), e = x.expect;
      if (x.jsonlLines) { // queue level: rows + queue json through verdictQueue (chains, missing rows, bad lines, stale builds)
        const p = join(gt, `${x.queue}-2026-11-30.jsonl`);
        fs.writeFileSync(p, x.jsonlLines.map((l: any) => typeof l === 'string' ? l : JSON.stringify(l)).join('\n') + '\n');
        const v = verdictQueue(x.queue, p, x.queueJson);
        for (const [id, k] of Object.entries(e.jobs)) assert.equal(v.find(j => j.job === id)?.kind, k, `${f}: job ${id} (${v.map(j => j.job + ':' + j.kind).join(' ')})`);
        assert.equal(needsAgent(v), e.agent, `${f}: needs agent (${v.map(j => j.job + ':' + j.kind + ':' + j.why).join(' | ')})`);
        continue;
      }
      const v = judge(x.queue, x.row, x.job, x.log);
      assert.equal(v.kind, e.kind, `${f}: kind ${v.kind} (${v.why}), want ${e.kind}`);
      assert.equal(v.suggest, e.suggest, `${f}: suggest ${v.suggest}, want ${e.suggest}`);
      assert.equal(needsAgent([v]), e.agent, `${f}: needs agent`);
      for (const [sw, k] of Object.entries(e.switches ?? {})) assert.equal(v.switches.find(s => s.sw === sw || norm(s.sw).includes(norm(sw)))?.kind, k, `${f}: switch ${sw} (${JSON.stringify(v.switches)})`);
    }
  } finally { fs.rmSync(gt, { recursive: true, force: true }); }
  console.log(`verdict self-test: ok (golden set ${files.length} fixtures)`);
}

if (import.meta.main) {
  const args = process.argv.slice(2);
  if (args.includes('--self-test')) selfTest();
  else {
    const arg = args.find(a => !a.startsWith('--'));
    if (!arg) { console.error('usage: node tools/harness/verdict.ts <results.md | queue name | chain name> [--json]'); process.exit(2); }
    const r = resolve3(arg), all = r.queues.flatMap(q => verdictQueue(q.name, q.jsonl, q.queueJson, q.problem, staleOf(q.name, baseRoots())));
    console.log(args.includes('--json') ? JSON.stringify({ input: arg, jobs: all, needsAgent: needsAgent(all) }, null, 1) : render(all));
    // chain attention file (attention.ts): a chain read as clean (needs agent: no, no STALE-PIN job) is acknowledged; anything else stays open for a triage agent
    if (!/\.(md|jsonl)$/i.test(arg) && !needsAgent(all) && !all.some(v => v.stale)) spawnSync(process.execPath, [join(HERE, 'tools', 'harness', 'attention.ts'), 'ack', arg], { windowsHide: true, stdio: 'ignore', timeout: 15000 });
  }
}
