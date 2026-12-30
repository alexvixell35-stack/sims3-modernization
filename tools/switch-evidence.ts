// Switch evidence (rules-to-code L5): does a switch have proof (a PASS run) on a build, and does that proof still count.
//   node tools/switch-evidence.ts judge <feature> --queue <name|results.md|jsonl> --build <builds.json name> [--runs file.json] [--write]
//   node tools/switch-evidence.ts carry <feature> --to <rev> [--from <build name|rev>] [--write]
//   node tools/switch-evidence.ts sync [--write]            verified-switches.json status from the records (never downgrades, never touches blocked)
//   node tools/switch-evidence.ts check [--strict] [--diff <base>..<head>]
//   node tools/switch-evidence.ts --self-test
// Gain kinds (feature map tools/harness/feature-repros.json, field "gain"; design .claude/rules-to-code-design-1221.md item A):
//   counter {counter: "name>=N,name<=0", min, offZero}  every on-run meets it, off-runs have the >= counters at 0
//   crash   {repro, cleanRuns=2}                         repro fails with the switch off at least once, passes cleanRuns times on
//   memory  {metric, minDelta | floor:"auto"}            ABBA pairs {on,off} in the metric (lower is better), >=2 pairs, same sign, beyond the floor
//   timing  {metric, minDeltaPct}                        same, in percent of the off median
//   offload {metric, maxLossPct=2}                       no loss above maxLossPct, and runs.moved true (the proof counter shows the work moved)
//   none    {why}                                        never auto proven
// Numbers for counter/crash/memory/timing come from `--runs file.json`: {"runs":[{"arm":"on|off","counters":{},"result":"pass|fail|crash"}],
// "pairs":[{"on":n,"off":n}],"moved":true}; the queue itself must be all PASS (verdict.ts, not HOLLOW). Records go to docs/data/evidence/<feature>.json.
// check: FAIL = map feature without gain, verified-switches id without map feature, default-off tunable that is neither mapped nor in
// docs/data/evidence/uncovered-baseline.json (ratchet), verified status with a not-proven record. WARN = incomplete gain, verified without record.
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import assert from 'node:assert/strict';
import { changedFeatures, changedLines, type Feature, type FeatureMap } from './release-check.ts';
import { cleanGitEnv } from './git-env.ts';

const ROOT = resolve(import.meta.dirname, '..');
const MAP = join(ROOT, 'tools', 'harness', 'feature-repros.json');
const VERIFIED = join(ROOT, 'docs', 'data', 'verified-switches.json');
const EVDIR = join(ROOT, 'docs', 'data', 'evidence');
const BASELINE = join(EVDIR, 'uncovered-baseline.json');
// read-only calls only, cached: sync asks for the same range once per switch, and a git process costs 100+ ms on Windows
const gitSeen = new Map<string, string>();
const git = (...a: string[]) => {
  const k = a.join('\0');
  let out = gitSeen.get(k);
  if (out === undefined) gitSeen.set(k, out = execFileSync('git', ['-C', ROOT, ...a], { windowsHide: true, encoding: 'utf8', maxBuffer: 256 << 20 }));
  return out;
};

export type Gain = { kind: 'counter' | 'crash' | 'memory' | 'timing' | 'offload' | 'none'; counter?: string; min?: number; offZero?: boolean; repro?: string;
  cleanRuns?: number; metric?: string; minDelta?: number; floor?: string; minDeltaPct?: number; maxLossPct?: number; why?: string; inferred?: boolean };
export type Run = { arm: 'on' | 'off'; counters?: Record<string, number>; result?: 'pass' | 'fail' | 'crash' };
export type Runs = { runs?: Run[]; pairs?: { on: number; off: number }[]; moved?: boolean };
export type Carried = { from: string; to: string; at: string; check: string };
export type Record_ = { feature: string; kind: string; result: 'proven' | 'not-proven' | 'hollow'; why: string; build?: string; commit?: string; queue?: string; time: string; numbers?: unknown; carried?: Carried[] };

// ---------------------------------------------------------------- gain declaration
const NEED: Record<Gain['kind'], string[]> = { counter: ['counter'], crash: ['repro'], memory: ['metric'], timing: ['metric'], offload: ['metric'], none: ['why'] };
// mutant: ["unknown gain kind passes", "if (!NEED[g.kind]) return [`unknown gain kind", "if (false) return [`unknown gain kind"]
// mutant: ["missing gain field passes", ".filter(k => !(g as any)[k])", ".filter(k => false)"]
export function gainProblems(g: Gain | undefined): string[] {
  if (!g) return ['no gain'];
  if (!NEED[g.kind]) return [`unknown gain kind ${g.kind}`];
  return NEED[g.kind].filter(k => !(g as any)[k]).map(k => `gain.${k} missing`);
}

// ---------------------------------------------------------------- judges (pure)
// mutant: ["median off by one", "return s.length % 2 ? s[m] :", "return s.length % 2 ? s[m - 1] :"]
const median = (a: number[]) => { const s = [...a].sort((x, y) => x - y), m = s.length >> 1; return s.length % 2 ? s[m] : (s[m - 1] + s[m]) / 2; };
// mutant: ["counter >= off by one", "m[2] === '>=' ? v >= x", "m[2] === '>=' ? v > x"]
// mutant: ["counter <= inverted", ": m[2] === '<=' ? v <= x", ": m[2] === '<=' ? v >= x"]
// mutant: ["bad clause accepted", "if (!m) throw new Error(`bad counter clause", "if (!m) continue; if (false) throw new Error(`bad counter clause"]
export function evalRequire(expr: string, c: Record<string, number>, n = 1): { ok: boolean; zeroable: string[] } {
  let ok = true; const zeroable: string[] = [];
  for (const cl of expr.replace(/\{n\}/g, String(n)).split(',')) {
    const m = /^\s*(\w+)\s*(>=|<=|==|>|<)\s*(-?\d+(?:\.\d+)?)\s*$/.exec(cl);
    if (!m) throw new Error(`bad counter clause "${cl}"`);
    const v = c[m[1]] ?? 0, x = Number(m[3]);
    if (m[2] === '>=') zeroable.push(m[1]);
    if (!(m[2] === '>=' ? v >= x : m[2] === '<=' ? v <= x : m[2] === '==' ? v === x : m[2] === '>' ? v > x : v < x)) ok = false;
  }
  return { ok, zeroable };
}
export type Judged = { result: 'proven' | 'not-proven'; why: string };
// mutant: ["incomplete gain judged", "if (bad.length) return { result: 'not-proven', why: `gain incomplete", "if (false) return { result: 'not-proven', why: `gain incomplete"]
// mutant: ["gain kind none proven", "if (g.kind === 'none') return no(", "if (false) return no("]
// mutant: ["no on-run proven", "if (!on.length) return no('no on-run');", "if (false) return no('no on-run');"]
// mutant: ["on-run counters not checked", "if (!evalRequire(g.counter!, x.counters ?? {}, g.min ?? 1).ok) return", "if (false) return"]
// mutant: ["offZero ignored", "if (g.offZero) for", "if (false) for"]
// mutant: ["crash never-bit inverted", "if (!off.some(x => x.result !== 'pass'))", "if (off.some(x => x.result !== 'pass'))"]
// mutant: ["crash cleanRuns off by one", "if (on.length < need ||", "if (on.length < need - 1 ||"]
// mutant: ["crash failing on-run allowed", "|| on.some(x => x.result !== 'pass')) return no(`need", ") return no(`need"]
// mutant: ["one ABBA pair enough", "if (pairs.length < 2)", "if (pairs.length < 1)"]
// mutant: ["offload moved not needed", "if (!r.moved) return no(", "if (false) return no("]
// mutant: ["offload loss inverted", "return loss <= (g.maxLossPct ?? 2) ?", "return loss > (g.maxLossPct ?? 2) ?"]
// mutant: ["offload loss boundary off by one", "return loss <= (g.maxLossPct ?? 2) ?", "return loss < (g.maxLossPct ?? 2) ?"]
// mutant: ["same sign not needed", "if (!d.every(x => x < 0))", "if (!d.some(x => x < 0))"]
// mutant: ["zero delta counts as a gain", "if (!d.every(x => x < 0))", "if (!d.every(x => x <= 0))"]
// mutant: ["memory minDelta ignored", "g.kind === 'memory' ? (g.minDelta ?? (", "g.kind === 'memory' ? (undefined ?? ("]
// mutant: ["timing minDeltaPct ignored", "(g.minDeltaPct ?? 0) * median(offs) / 100 || 2 * spread", "2 * spread"]
// mutant: ["memory without floor judged", "if (floor === undefined) return no(", "if (false) return no("]
// mutant: ["floor boundary off by one", "return -md > floor ?", "return -md >= floor ?"]
// mutant: ["delta sign inverted", "return -md > floor ?", "return md > floor ?"]
export function judgeGain(g: Gain, r: Runs): Judged {
  const bad = gainProblems(g); if (bad.length) return { result: 'not-proven', why: `gain incomplete: ${bad.join(', ')}` };
  const no = (why: string): Judged => ({ result: 'not-proven', why });
  if (g.kind === 'none') return no(`gain kind none: ${g.why}`);
  if (g.kind === 'counter') {
    const on = (r.runs ?? []).filter(x => x.arm === 'on'), off = (r.runs ?? []).filter(x => x.arm === 'off');
    if (!on.length) return no('no on-run');
    for (const x of on) if (!evalRequire(g.counter!, x.counters ?? {}, g.min ?? 1).ok) return no(`on-run misses ${g.counter}`);
    if (g.offZero) for (const x of off) { const { zeroable } = evalRequire(g.counter!, x.counters ?? {}, g.min ?? 1); if (zeroable.some(k => (x.counters?.[k] ?? 0) !== 0)) return no('off-run counter not 0'); }
    return { result: 'proven', why: `${on.length} on-runs meet ${g.counter}` };
  }
  if (g.kind === 'crash') {
    const on = (r.runs ?? []).filter(x => x.arm === 'on'), off = (r.runs ?? []).filter(x => x.arm === 'off'), need = g.cleanRuns ?? 2;
    if (!off.some(x => x.result !== 'pass')) return no('repro never failed with the switch off (no proof it bites)');
    if (on.length < need || on.some(x => x.result !== 'pass')) return no(`need ${need} clean on-runs, all pass`);
    return { result: 'proven', why: `off fails, ${on.length} clean on-runs` };
  }
  const pairs = r.pairs ?? [];
  if (pairs.length < 2) return no('need at least 2 ABBA pairs');
  const d = pairs.map(p => p.on - p.off), offs = pairs.map(p => p.off), spread = Math.max(...offs) - Math.min(...offs), md = median(d);
  if (g.kind === 'offload') {
    if (!r.moved) return no('proof counter does not show the work moved');
    const loss = (md / median(offs)) * 100;
    return loss <= (g.maxLossPct ?? 2) ? { result: 'proven', why: `loss ${loss.toFixed(2)}% <= ${g.maxLossPct ?? 2}%` } : no(`loss ${loss.toFixed(2)}% above ${g.maxLossPct ?? 2}%`);
  }
  if (!d.every(x => x < 0)) return no('pairs do not all improve (same sign needed)');
  const floor = g.kind === 'memory' ? (g.minDelta ?? (g.floor === 'auto' ? 2 * spread : undefined)) : (g.minDeltaPct ?? 0) * median(offs) / 100 || 2 * spread;
  if (floor === undefined) return no('memory gain needs minDelta or floor:auto');
  return -md > floor ? { result: 'proven', why: `median delta ${md.toFixed(2)} beyond floor ${floor.toFixed(2)}` } : no(`median delta ${md.toFixed(2)} within floor ${floor.toFixed(2)}`);
}

// ---------------------------------------------------------------- store
export const loadMap = (): FeatureMap => JSON.parse(readFileSync(MAP, 'utf8'));
export const recPath = (f: string, dir = EVDIR) => join(dir, `${f}.json`);
export function loadRecord(f: string, dir = EVDIR): Record_ | undefined { const p = recPath(f, dir); return existsSync(p) ? JSON.parse(readFileSync(p, 'utf8')) : undefined; }
function saveRecord(r: Record_, dir = EVDIR) { mkdirSync(dir, { recursive: true }); writeFileSync(recPath(r.feature, dir), JSON.stringify(r, null, 2) + '\n'); }
const buildOf = (name: string) => (JSON.parse(readFileSync(join(ROOT, 'docs', 'data', 'builds.json'), 'utf8')).builds as any[]).find(b => b.name === name);

// ---------------------------------------------------------------- carry (item B)
export type CarryIn = { map: FeatureMap; feature: string; files: string[]; added: string[]; sharedLines: string[]; depFiles: string[]; sameCommit?: boolean; sameDigest?: boolean };
export type CarryOut = { verdict: 'CARRY' | 'CARRIED-WITH-DEP-CHANGE' | 'NO-CARRY'; why: string };
// mutant: ["carry with no map entry", "if (!f) return { verdict: 'NO-CARRY', why: 'no map entry", "if (false) return { verdict: 'NO-CARRY', why: 'no map entry"]
// mutant: ["carry with no gain", "if (gainProblems(f.gain as Gain | undefined).includes('no gain')) return", "if (false) return"]
// mutant: ["same commit always", "if (i.sameCommit) return", "if (true) return"]
// mutant: ["digest carries native features", "if (i.sameDigest && !f.native?.length && f.paths", "if (i.sameDigest && f.paths"]
// mutant: ["digest carries any path", "&& f.paths.every(p => p.startsWith('mods/ts3fixes/'))) return", ") return"]
// mutant: ["carry when feature code changed", "if (hit) return { verdict: 'NO-CARRY'", "if (false) return { verdict: 'NO-CARRY'"]
// mutant: ["shared lines ignored", "changedFeatures(i.map, i.files, i.sharedLines)", "changedFeatures(i.map, i.files, [])"]
// mutant: ["added files ignored", "if (add.length) return", "if (false) return"]
// mutant: ["missing deps check", "if (dep.length) return { verdict: 'CARRIED-WITH-DEP-CHANGE'", "if (false) return { verdict: 'CARRIED-WITH-DEP-CHANGE'"]
export function carryCheck(i: CarryIn): CarryOut {
  const f = i.map.features[i.feature];
  if (!f) return { verdict: 'NO-CARRY', why: 'no map entry (fail closed)' };
  if (gainProblems(f.gain as Gain | undefined).includes('no gain')) return { verdict: 'NO-CARRY', why: 'no gain declaration (fail closed)' };
  if (i.sameCommit) return { verdict: 'CARRY', why: 'same commit' };
  if (i.sameDigest && !f.native?.length && f.paths.every(p => p.startsWith('mods/ts3fixes/'))) return { verdict: 'CARRY', why: 'same ts3fixes srcDigest' };
  const hit = changedFeatures(i.map, i.files, i.sharedLines).get(i.feature);
  if (hit) return { verdict: 'NO-CARRY', why: `changed: ${hit}` };
  const stems = f.paths.map(p => p.replace(/\.[^./]+$/, ''));
  const add = i.added.filter(a => stems.some(s => a.startsWith(s)));
  if (add.length) return { verdict: 'NO-CARRY', why: `added: ${add.join(', ')}` };
  const dep = i.depFiles.filter(d => ((f as any).deps ?? []).includes(d));
  if (dep.length) return { verdict: 'CARRIED-WITH-DEP-CHANGE', why: `dep changed: ${dep.join(', ')} (one smoke job needed)` };
  return { verdict: 'CARRY', why: 'paths 0 lines, shared 0 matching lines, nothing added' };
}
function resolveRevOrBuild(x: string): { rev: string; digest?: string; name: string } {
  const b = buildOf(x);
  if (b) { if (!b.commit) throw new Error(`build ${x} has no commit`); return { rev: b.commit, digest: b.srcDigest, name: x }; }
  return { rev: x, name: x };
}
// mutant: ["carryRange drops deps", "sharedLines, depFiles: files,", "sharedLines, depFiles: [],"]
// mutant: ["carryRange same commit always", "sameCommit: A === B", "sameCommit: true"]
// mutant: ["digest match without digests", "sameDigest: !!a.digest && a.digest === b.digest", "sameDigest: a.digest === b.digest"]
export function carryRange(map: FeatureMap, feature: string, from: string, to: string): CarryOut {
  const a = resolveRevOrBuild(from), b = resolveRevOrBuild(to), [A, B] = git('rev-parse', a.rev, b.rev).split('\n');
  const range = `${A}..${B}`, status = git('diff', '--name-status', range).split('\n').filter(Boolean).map(l => l.split('\t'));
  const files = status.map(s => s.at(-1)!), added = status.filter(s => s[0] === 'A').map(s => s[1]);   // a rename lists the new path
  const sharedLines = changedLines(git('diff', '-U0', range, '--', ...map.shared));
  return carryCheck({ map, feature, files, added, sharedLines, depFiles: files, sameCommit: A === B, sameDigest: !!a.digest && a.digest === b.digest });
}

// ---------------------------------------------------------------- check
export type Finding = { level: 'FAIL' | 'WARN'; msg: string };
// mutant: ["no gain only WARN", "if (p.includes('no gain')) F(`feature", "if (p.includes('no gain')) W(`feature"]
// mutant: ["map-less verified id passes", "if (!o.map.features[s.id]) { F(", "if (false) { F("]
// mutant: ["verified not-proven passes", "else if (r.result !== 'proven') F(", "else if (false) F("]
// mutant: ["baseline ratchet open", "if (!mapped.has(k) && !o.baseline.includes(k)) F(", "if (false) F("]
export function checkAll(o: { map: FeatureMap; verified: any[]; records: Record<string, Record_ | undefined>; defaultOff: string[]; baseline: string[] }): Finding[] {
  const out: Finding[] = [], F = (msg: string) => out.push({ level: 'FAIL', msg }), W = (msg: string) => out.push({ level: 'WARN', msg });
  for (const [id, f] of Object.entries(o.map.features)) {
    const p = gainProblems(f.gain as Gain | undefined);
    if (p.includes('no gain')) F(`feature ${id}: no gain declaration`); else if (p.length) W(`feature ${id}: ${p.join(', ')}`);
  }
  for (const s of o.verified) {
    if (!o.map.features[s.id]) { F(`verified-switches id ${s.id}: no feature map entry`); continue; }
    const r = o.records[s.id];
    if (s.status === 'verified') { if (!r) W(`${s.id}: verified with legacy evidence only (no record)`); else if (r.result !== 'proven') F(`${s.id}: status verified but record is ${r.result}`); }
  }
  const mapped = new Set<string>();
  for (const f of Object.values(o.map.features)) { for (const t of f.on?.tuning ?? []) mapped.add(t); for (const t of (f.match ?? '').match(/\bk[A-Z]\w*/g) ?? []) mapped.add(t); }
  for (const k of o.defaultOff) if (!mapped.has(k) && !o.baseline.includes(k)) F(`default-off switch ${k}: no feature map entry with a gain (add one, do not extend the baseline)`);
  return out;
}
export const defaultOffTunables = (inst: string) => [...inst.matchAll(/\[Tunable\]\s*public static bool (k\w+)\s*=\s*false;/g)].map(m => m[1]);

// contributor check (I1): switches a diff adds
export function addedSwitches(instDiff: string, iniDiff: string): string[] {
  const t = [...instDiff.matchAll(/^\+.*\[Tunable\]\s*public static bool (k\w+)\s*=\s*(?:true|false);/gm)].map(m => m[1]);
  const k = [...iniDiff.matchAll(/^\+\s*(\w+)\s*=/gm)].map(m => m[1]);
  return [...t, ...k];
}
// mutant: ["unproven new switch passes", "if (!r || r.result !== 'proven') out.push", "if (r && r.result !== 'proven') out.push"]
// mutant: ["unmapped new switch passes", "if (!hit) { out.push(", "if (!hit) { continue; out.push("]
export function diffNeeds(map: FeatureMap, names: string[], records: Record<string, Record_ | undefined>): string[] {
  const out: string[] = [];
  for (const n of names) {
    const hit = Object.entries(map.features).find(([, f]) => (f.on?.tuning ?? []).includes(n) || (f.match ?? '').split('|').some(p => p === n || new RegExp(p).test(`+${n}=`)));
    if (!hit) { out.push(`${n}: no feature map entry with a gain`); continue; }
    const r = records[hit[0]];
    if (!r || r.result !== 'proven') out.push(`${n} (${hit[0]}): no proven record; returned OFF, bring a repro run or counters`);
  }
  return out;
}

// ---------------------------------------------------------------- cli
function records(map: FeatureMap) { return Object.fromEntries(Object.keys(map.features).map(f => [f, loadRecord(f)])); }
function arg(a: string[], k: string) { const i = a.indexOf(k); return i >= 0 ? a[i + 1] : undefined; }
// mutant: ["check exit flipped", "process.exit(fails || (a.includes('--strict') && f.length) ? 1 : 0);", "process.exit(fails || (a.includes('--strict') && f.length) ? 0 : 1);"]
// mutant: ["check --strict ignored", "(a.includes('--strict') && f.length)", "(false && f.length)"]
// mutant: ["carry with no record", "if (!rec || rec.result !== 'proven') { console.log(`NO-CARRY", "if (rec && rec.result !== 'proven') { console.log(`NO-CARRY"]
// mutant: ["carry with a not-proven record", "if (!rec || rec.result !== 'proven') { console.log(`NO-CARRY", "if (!rec) { console.log(`NO-CARRY"]
// mutant: ["NO-CARRY record exit 0", "'no proven record'}`); process.exit(1); }", "'no proven record'}`); process.exit(0); }"]
// mutant: ["carry exit flipped", "process.exit(c.verdict === 'NO-CARRY' ? 1 : 0);", "process.exit(c.verdict === 'NO-CARRY' ? 0 : 1);"]
// mutant: ["no-deps WARN dropped", "!(map.features[feat] as any)?.deps ? ' (WARN", "false ? ' (WARN"]
// mutant: ["carry writes a NO-CARRY", "if (c.verdict !== 'NO-CARRY' && rec && a.includes('--write'))", "if (rec && a.includes('--write'))"]
// mutant: ["sync takes a not-proven record", "if (!rec || rec.result !== 'proven' || s.status === 'blocked'", "if (!rec || s.status === 'blocked'"]
// mutant: ["sync touches blocked", "|| s.status === 'blocked' || s.status === 'verified') continue;", "|| s.status === 'verified') continue;"]
// mutant: ["sync not skipping records without build/commit", "if (!rec.build && !rec.commit) {", "if (false) {"]
// mutant: ["sync verifies NO-CARRY", "if (c.verdict === 'CARRY') { s.status = 'verified'", "if (true) { s.status = 'verified'"]
// mutant: ["sync verifies a dep change", "if (c.verdict === 'CARRY') { s.status = 'verified'", "if (c.verdict !== 'NO-CARRY') { s.status = 'verified'"]
// mutant: ["sync dry run writes", "if (a.includes('--write') && n) writeFileSync(VERIFIED", "if (n) writeFileSync(VERIFIED"]
async function main(a: string[]) {
  const cmd = a[0], map = loadMap();
  if (cmd === 'check') {
    const verified = JSON.parse(readFileSync(VERIFIED, 'utf8')).switches;
    const inst = readFileSync(join(ROOT, 'mods/ts3fixes/src/Instantiator.cs'), 'utf8');
    const baseline: string[] = existsSync(BASELINE) ? JSON.parse(readFileSync(BASELINE, 'utf8')).names : [];
    if (a.includes('--write-baseline')) {   // one-time ratchet seed: every default-off tunable not mapped yet; the list may only shrink
      const f0 = checkAll({ map, verified, records: {}, defaultOff: defaultOffTunables(inst), baseline: [] });
      const names = f0.flatMap(x => /^default-off switch (k\w+):/.exec(x.msg)?.[1] ?? []);
      mkdirSync(EVDIR, { recursive: true }); writeFileSync(BASELINE, JSON.stringify({ about: 'default-off tunables with no feature map gain yet (L5 ratchet): remove names as they get a map entry, never add', names }, null, 1) + '\n');
      console.log(`baseline: ${names.length} names`); return;
    }
    const f = checkAll({ map, verified, records: records(map), defaultOff: defaultOffTunables(inst), baseline });
    const diff = arg(a, '--diff');
    if (diff) {
      const need = diffNeeds(map, addedSwitches(git('diff', '-U0', diff, '--', 'mods/ts3fixes/src/Instantiator.cs'), git('diff', '-U0', diff, '--', 'native/ts3native/ts3native.ini')), records(map));
      for (const n of need) f.push({ level: 'FAIL', msg: `diff ${diff}: ${n}` });
    }
    for (const x of f) console.log(`${x.level} ${x.msg}`);
    const fails = f.filter(x => x.level === 'FAIL').length;
    console.log(`switch-evidence check: ${fails} FAIL, ${f.length - fails} WARN`);
    process.exit(fails || (a.includes('--strict') && f.length) ? 1 : 0);
  }
  if (cmd === 'judge') {
    const feat = a[1], f = map.features[feat], q = arg(a, '--queue'), build = arg(a, '--build');
    if (!f || !q || !build) { console.error('usage: judge <feature> --queue <q> --build <name> [--runs file.json] [--write]'); process.exit(2); }
    const v = await import('./harness/verdict.ts'), r = v.resolve3(q), jobs = r.queues.flatMap(x => v.verdictQueue(x.name, x.jsonl, x.queueJson, x.problem));
    const runs: Runs = arg(a, '--runs') ? JSON.parse(readFileSync(arg(a, '--runs')!, 'utf8')) : {};
    const hollow = jobs.some(j => j.kind === 'HOLLOW' || j.kind === 'VOID'), notPass = jobs.filter(j => j.kind !== 'PASS');
    const j: Judged = !jobs.length ? { result: 'not-proven', why: 'no jobs' } : hollow ? { result: 'not-proven', why: 'HOLLOW/VOID jobs' } : notPass.length ? { result: 'not-proven', why: `${notPass.length} job(s) not PASS` } : judgeGain(f.gain as Gain, runs);
    const rec: Record_ = { feature: feat, kind: (f.gain as Gain)?.kind, result: hollow ? 'hollow' : j.result, why: j.why, build, commit: buildOf(build)?.commit, queue: q, time: new Date().toISOString(), numbers: runs };
    console.log(JSON.stringify(rec, null, 1)); if (a.includes('--write')) saveRecord(rec);
    process.exit(0);
  }
  if (cmd === 'carry') {
    const feat = a[1], to = arg(a, '--to'), rec = loadRecord(feat), from = arg(a, '--from') ?? rec?.build;
    if (!to || !from) { console.error('usage: carry <feature> --to <rev> [--from <build|rev>] (no record: --from needed)'); process.exit(2); }
    if (!rec || rec.result !== 'proven') { console.log(`NO-CARRY ${feat}: ${rec ? `record is ${rec.result}` : 'no proven record'}`); process.exit(1); }
    const c = carryRange(map, feat, from, to); console.log(`${c.verdict} ${feat}: ${c.why}${c.verdict === 'CARRY' && !(map.features[feat] as any)?.deps ? ' (WARN: feature has no deps list, helper changes are not seen)' : ''}`);
    if (c.verdict !== 'NO-CARRY' && rec && a.includes('--write')) { rec.carried = [...(rec.carried ?? []), { from, to, at: new Date().toISOString(), check: c.why }]; saveRecord(rec); }
    process.exit(c.verdict === 'NO-CARRY' ? 1 : 0);
  }
  if (cmd === 'sync') {
    const doc = JSON.parse(readFileSync(VERIFIED, 'utf8')); let n = 0;
    for (const s of doc.switches) {
      const rec = loadRecord(s.id); if (!rec || rec.result !== 'proven' || s.status === 'blocked' || s.status === 'verified') continue;
      if (!rec.build && !rec.commit) { console.log(`${s.id}: record has no build or commit, cannot carry`); continue; }
      const c = carryRange(map, s.id, rec.build ?? rec.commit!, 'HEAD');
      console.log(`${s.id}: ${s.status} -> ${c.verdict === 'CARRY' ? 'verified' : 'unverified'} (${c.why})`);
      if (c.verdict === 'CARRY') { s.status = 'verified'; n++; }
    }
    if (a.includes('--write') && n) writeFileSync(VERIFIED, JSON.stringify(doc, null, 2) + '\n');
    console.log(`sync: ${n} to verified${a.includes('--write') ? ' (written)' : ' (dry run)'}`);
    return;
  }
  console.error('usage: switch-evidence.ts judge|carry|sync|check | --self-test'); process.exit(2);
}

// ---------------------------------------------------------------- self-test
function selfTest() {
  const ab = (on: number[], off: number[]) => ({ pairs: on.map((o, i) => ({ on: o, off: off[i] })) });
  // counter
  const c: Gain = { kind: 'counter', counter: 'asyncStarted>=20,fails<=0', offZero: true };
  const on = (x: Record<string, number>): Run => ({ arm: 'on', counters: x }), off = (x: Record<string, number>): Run => ({ arm: 'off', counters: x });
  assert.equal(judgeGain(c, { runs: [on({ asyncStarted: 25 }), off({})] }).result, 'proven');
  assert.equal(judgeGain(c, { runs: [on({ asyncStarted: 19 })] }).result, 'not-proven');          // mutant: >= off by one
  assert.equal(judgeGain(c, { runs: [on({ asyncStarted: 25, fails: 1 })] }).result, 'not-proven');
  assert.equal(judgeGain(c, { runs: [on({ asyncStarted: 25 }), off({ asyncStarted: 3 })] }).result, 'not-proven');   // offZero
  assert.equal(judgeGain(c, { runs: [off({})] }).result, 'not-proven');                             // no on-run
  assert.equal(judgeGain({ kind: 'counter', counter: 'saveCount>={n}', min: 3 }, { runs: [on({ saveCount: 3 })] }).result, 'proven');
  assert.throws(() => evalRequire('bad', {}));
  // crash
  const cr: Gain = { kind: 'crash', repro: 'r1' }, run = (arm: 'on' | 'off', result: Run['result']): Run => ({ arm, result });
  assert.equal(judgeGain(cr, { runs: [run('off', 'crash'), run('on', 'pass'), run('on', 'pass')] }).result, 'proven');
  assert.equal(judgeGain(cr, { runs: [run('off', 'pass'), run('on', 'pass'), run('on', 'pass')] }).result, 'not-proven');   // never bit
  assert.equal(judgeGain(cr, { runs: [run('off', 'crash'), run('on', 'pass')] }).result, 'not-proven');                      // too few
  assert.equal(judgeGain(cr, { runs: [run('off', 'fail'), run('on', 'pass'), run('on', 'fail')] }).result, 'not-proven');
  // memory / timing / offload
  const m: Gain = { kind: 'memory', metric: 'memAtLoad', floor: 'auto' };
  assert.equal(judgeGain(m, ab([90, 91, 90], [100, 101, 100])).result, 'proven');
  assert.equal(judgeGain(m, ab([99, 100], [100, 101])).result, 'not-proven');                      // inside 2x spread
  assert.equal(judgeGain(m, ab([90, 102], [100, 101])).result, 'not-proven');                      // sign flips
  assert.equal(judgeGain(m, ab([90], [100])).result, 'not-proven');                                // one pair
  assert.equal(judgeGain({ kind: 'memory', metric: 'x' }, ab([90, 91], [100, 100])).result, 'not-proven');   // no floor
  assert.equal(judgeGain({ kind: 'timing', metric: 'ms', minDeltaPct: 5 }, ab([90, 91], [100, 100])).result, 'proven');
  assert.equal(judgeGain({ kind: 'timing', metric: 'ms', minDeltaPct: 5 }, ab([97, 97], [100, 100])).result, 'not-proven');
  const o: Gain = { kind: 'offload', metric: 'ms' };
  assert.equal(judgeGain(o, { ...ab([101, 101], [100, 100]), moved: true }).result, 'proven');
  assert.equal(judgeGain(o, { ...ab([103, 103], [100, 100]), moved: true }).result, 'not-proven');
  assert.equal(judgeGain(o, ab([100, 100], [100, 100])).result, 'not-proven');                     // did not move
  assert.equal(judgeGain({ kind: 'none', why: 'x' }, {}).result, 'not-proven');
  assert.equal(judgeGain({ kind: 'timing' }, ab([1, 1], [9, 9])).result, 'not-proven');            // incomplete gain
  assert.deepEqual(gainProblems(undefined), ['no gain']);
  assert.deepEqual(gainProblems({ kind: 'crash' }), ['gain.repro missing']);
  // carry
  const map: FeatureMap = { releases: {}, shared: ['a/shared.cs'], groups: {}, features: {
    x: { what: 'x', paths: ['n/x.cpp'], match: 'kX\\b', rare: [], gain: { kind: 'counter', counter: 'c>=1' }, deps: ['n/helper.cpp'] } as any,
    nog: { what: 'n', paths: ['n/y.cpp'], rare: [] } as any,
    fx: { what: 'f', paths: ['mods/ts3fixes/src/F.cs'], match: 'kF', rare: [], gain: { kind: 'counter', counter: 'c>=1' } } as any } };
  const ci = (o: Partial<CarryIn>): CarryIn => ({ map, feature: 'x', files: [], added: [], sharedLines: [], depFiles: [], ...o });
  assert.equal(carryCheck(ci({})).verdict, 'CARRY');
  assert.equal(carryCheck(ci({ files: ['n/x.cpp'] })).verdict, 'NO-CARRY');
  assert.equal(carryCheck(ci({ files: ['n/other.cpp'], sharedLines: ['+ int kY;'] })).verdict, 'CARRY');
  assert.equal(carryCheck(ci({ sharedLines: ['+ bool kX = 1;'] })).verdict, 'NO-CARRY');
  assert.equal(carryCheck(ci({ added: ['n/x2.cpp'] })).verdict, 'NO-CARRY');                       // something added next to it
  assert.equal(carryCheck(ci({ files: ['n/helper.cpp'], depFiles: ['n/helper.cpp'] })).verdict, 'CARRIED-WITH-DEP-CHANGE');
  assert.equal(carryCheck(ci({ feature: 'nog' })).verdict, 'NO-CARRY');                            // no gain = fail closed
  assert.equal(carryCheck(ci({ feature: 'missing' })).verdict, 'NO-CARRY');
  assert.equal(carryCheck(ci({ files: ['n/x.cpp'], sameCommit: true })).verdict, 'CARRY');
  assert.equal(carryCheck(ci({ feature: 'fx', files: ['mods/ts3fixes/src/F.cs'], sameDigest: true })).verdict, 'CARRY');
  assert.equal(carryCheck(ci({ files: ['n/x.cpp'], sameDigest: true })).verdict, 'NO-CARRY');      // digest only covers pure ts3fixes features
  // check
  const rec = (result: Record_['result']): Record_ => ({ feature: 'x', kind: 'counter', result, why: '', time: '' });
  const chk = (o: any) => checkAll({ map, verified: [], records: {}, defaultOff: [], baseline: [], ...o });
  assert.ok(chk({}).some(f => f.level === 'FAIL' && /nog: no gain/.test(f.msg)));
  assert.ok(chk({ verified: [{ id: 'zz', status: 'unverified' }] }).some(f => /zz: no feature map/.test(f.msg)));
  assert.ok(chk({ verified: [{ id: 'x', status: 'verified' }] }).some(f => f.level === 'WARN' && /legacy/.test(f.msg)));
  assert.ok(chk({ verified: [{ id: 'x', status: 'verified' }], records: { x: rec('not-proven') } }).some(f => f.level === 'FAIL' && /record is not-proven/.test(f.msg)));
  assert.ok(!chk({ verified: [{ id: 'x', status: 'verified' }], records: { x: rec('proven') } }).some(f => /x:/.test(f.msg)));
  assert.ok(chk({ defaultOff: ['kNew'] }).some(f => f.level === 'FAIL' && /kNew/.test(f.msg)));
  assert.ok(!chk({ defaultOff: ['kNew'], baseline: ['kNew'] }).some(f => /kNew/.test(f.msg)));
  assert.ok(!chk({ defaultOff: ['kX'] }).some(f => /kX/.test(f.msg)));                            // covered through match
  assert.deepEqual(defaultOffTunables('[Tunable] public static bool kA = false;\n[Tunable] public static bool kB = true;'), ['kA']);
  // contributor diff
  assert.deepEqual(addedSwitches('+  [Tunable] public static bool kNew = false;\n-  [Tunable] public static bool kOld = false;', '+Foo=1\n-Bar=0'), ['kNew', 'Foo']);
  assert.equal(diffNeeds(map, ['kNew'], {}).length, 1);
  assert.match(diffNeeds(map, ['kX'], {})[0], /returned OFF/);
  assert.equal(diffNeeds(map, ['kX'], { x: rec('proven') }).length, 0);
  // boundaries and paths the mutation run (2026-12-21) found unguarded
  assert.deepEqual(gainProblems({ kind: 'bogus' as any }), ['unknown gain kind bogus']);
  assert.equal(judgeGain({ kind: 'none', why: 'x' }, ab([90, 90], [100, 100])).result, 'not-proven');      // none never proven, even with a gain in the numbers
  assert.equal(judgeGain(o, { ...ab([102, 102], [100, 100]), moved: true }).result, 'proven');            // a loss of exactly maxLossPct is allowed
  assert.equal(judgeGain(o, { ...ab([100, 103, 110], [100, 100, 100]), moved: true }).result, 'not-proven');   // odd count: median = middle delta (3%)
  assert.equal(judgeGain(m, ab([90, 100, 90], [100, 100, 100])).result, 'not-proven');                    // a 0 pair is no improvement
  assert.equal(judgeGain({ kind: 'memory', metric: 'x', minDelta: 5 }, ab([90, 91], [100, 100])).result, 'proven');
  assert.equal(judgeGain({ kind: 'memory', metric: 'x', minDelta: 10 }, ab([90, 90], [100, 100])).result, 'not-proven');   // at the floor is not beyond it
  const map2: FeatureMap = { ...map, features: { ...map.features, fxn: { what: 'g', paths: ['mods/ts3fixes/src/G.cs'], native: ['g'], rare: [], gain: { kind: 'counter', counter: 'c>=1' } } as any } };
  assert.equal(carryCheck({ ...ci({ files: ['mods/ts3fixes/src/G.cs'], sameDigest: true }), map: map2, feature: 'fxn' }).verdict, 'NO-CARRY');   // digest skips native parts
  assert.match(diffNeeds({ ...map, features: { x: map.features.x } }, ['kNew'], {})[0], /no feature map entry/);
  cliSelfTest();
  console.log('switch-evidence self-test ok');
}

// CLI end to end in a throwaway git repo: carry / sync / check verdicts, exit codes and what they write. This file is copied into
// <tmp>/tools (so a mutant under test is the copy), release-check.ts is re-exported from the real tree; history c1 -> c2 changes
// n/x.cpp, the deps file n/helper.cpp and the ts3fixes file of fx. No clock: carry --write runs only on a NO-CARRY.
function cliSelfTest() {
  cleanGitEnv();
  const fs = process.getBuiltinModule('node:fs'), cp = process.getBuiltinModule('node:child_process'), os = process.getBuiltinModule('node:os'), url = process.getBuiltinModule('node:url');
  const T = fs.mkdtempSync(join(os.tmpdir(), 'swev-'));
  try {
    const w = (p: string, t: string) => { fs.mkdirSync(join(T, p, '..'), { recursive: true }); fs.writeFileSync(join(T, p), t); };
    const g = (...x: string[]) => cp.execFileSync('git', ['-C', T, '-c', 'user.name=t', '-c', 'user.email=t@example.invalid', '-c', 'core.autocrlf=false', '-c', 'init.defaultBranch=main', ...x], { encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] }).trim();
    w('package.json', '{"type":"module"}\n');
    w('tools/switch-evidence.ts', readFileSync(import.meta.filename, 'utf8'));
    w('tools/release-check.ts', `export * from ${JSON.stringify(url.pathToFileURL(join(ROOT, 'tools', 'release-check.ts')).href)};\n`);
    w('tools/git-env.ts', `export * from ${JSON.stringify(url.pathToFileURL(join(ROOT, 'tools', 'git-env.ts')).href)};\n`);
    for (const f of ['n/x.cpp', 'n/y.cpp', 'n/d.cpp', 'n/helper.cpp', 'n/q.cpp', 'n/nb.cpp', 'n/yb.cpp', 'n/norec.cpp', 'mods/ts3fixes/src/F.cs']) w(f, 'v1\n');
    g('init', '-q'); g('add', '-A'); g('commit', '-q', '-m', 'c1'); const c1 = g('rev-parse', 'HEAD');
    for (const f of ['n/x.cpp', 'n/helper.cpp', 'mods/ts3fixes/src/F.cs']) w(f, 'v2\n');
    g('commit', '-q', '-a', '-m', 'c2');
    const cnt = { kind: 'counter', counter: 'c>=1' }, feat = (p: string, extra = {}) => ({ what: p, paths: [`n/${p}.cpp`], rare: [], gain: cnt, ...extra });
    const fmap = { releases: {}, shared: [], groups: {}, features: { x: feat('x', { deps: ['n/helper.cpp'] }), y: feat('y'), d: feat('d', { deps: ['n/helper.cpp'] }), q: feat('q'), nb: feat('nb'),
      yb: feat('yb'), norec: feat('norec'), fx: { what: 'fx', paths: ['mods/ts3fixes/src/F.cs'], rare: [], gain: cnt }, inc: { what: 'i', paths: [], rare: [], gain: { kind: 'timing' } } } };
    w('tools/harness/feature-repros.json', JSON.stringify(fmap));
    w('docs/data/builds.json', JSON.stringify({ builds: [{ name: 'b1', commit: c1 }] }));
    const R = (f: string, result: string, extra: object = { build: 'b1' }) => w(`docs/data/evidence/${f}.json`, JSON.stringify({ feature: f, kind: 'counter', result, why: '', time: '', ...extra }));
    for (const f of ['x', 'y', 'd', 'fx', 'yb']) R(f, 'proven');
    R('q', 'not-proven'); R('nb', 'proven', {});
    w('docs/data/verified-switches.json', JSON.stringify({ switches: [...['x', 'y', 'd', 'fx', 'q', 'nb', 'norec'].map(id => ({ id, status: 'unverified' })), { id: 'yb', status: 'blocked' }] }));
    w('mods/ts3fixes/src/Instantiator.cs', '// no tunables\n');
    const cli = (...x: string[]) => { const r = cp.spawnSync(process.execPath, [join(T, 'tools', 'switch-evidence.ts'), ...x], { cwd: T, encoding: 'utf8', windowsHide: true }); return { code: r.status, out: `${r.stdout}${r.stderr}` }; };
    const has = (r: { code: number | null; out: string }, code: number, re: RegExp, what: string) => assert.ok(r.code === code && re.test(r.out), `${what}: exit ${r.code}: ${r.out.slice(-600)}`);
    // carry
    has(cli('carry', 'norec', '--to', 'HEAD', '--from', c1), 1, /^NO-CARRY norec: no proven record/m, 'carry with no record = NO-CARRY exit 1');
    has(cli('carry', 'q', '--to', 'HEAD'), 1, /^NO-CARRY q: record is not-proven/m, 'carry with a not-proven record = NO-CARRY exit 1');
    has(cli('carry', 'x', '--to', 'HEAD'), 1, /^NO-CARRY x: changed: n\/x\.cpp/m, 'feature code changed = NO-CARRY exit 1');
    has(cli('carry', 'y', '--to', 'HEAD'), 0, /^CARRY y: .*WARN: feature has no deps list/m, 'unchanged = CARRY exit 0, no deps list warned');
    has(cli('carry', 'd', '--to', 'HEAD'), 0, /^CARRIED-WITH-DEP-CHANGE d: dep changed: n\/helper\.cpp/m, 'deps file changed = CARRIED-WITH-DEP-CHANGE exit 0');
    has(cli('carry', 'fx', '--to', 'HEAD'), 1, /^NO-CARRY fx: changed/m, 'ts3fixes feature changed, builds without srcDigest = NO-CARRY');
    const X = join(T, 'docs/data/evidence/x.json'), x0 = readFileSync(X, 'utf8');
    has(cli('carry', 'x', '--to', 'HEAD', '--write'), 1, /^NO-CARRY x/m, 'carry --write on a NO-CARRY');
    assert.equal(readFileSync(X, 'utf8'), x0, 'a NO-CARRY never writes the record');
    // sync
    const V = join(T, 'docs/data/verified-switches.json'), v0 = readFileSync(V, 'utf8');
    has(cli('sync'), 0, /^sync: 1 to verified \(dry run\)/m, 'sync dry run');
    assert.equal(readFileSync(V, 'utf8'), v0, 'a dry-run sync does not write');
    const s = cli('sync', '--write');
    has(s, 0, /^nb: record has no build or commit, cannot carry/m, 'sync skips a record without build/commit');
    const st = Object.fromEntries(JSON.parse(readFileSync(V, 'utf8')).switches.map((x: any) => [x.id, x.status]));
    assert.deepEqual(st, { x: 'unverified', y: 'verified', d: 'unverified', fx: 'unverified', q: 'unverified', nb: 'unverified', norec: 'unverified', yb: 'blocked' }, `sync --write: ${s.out}`);
    // check
    has(cli('check'), 0, /^switch-evidence check: 0 FAIL, 1 WARN/m, 'check with WARNs only = exit 0');
    has(cli('check', '--strict'), 1, /^WARN feature inc: gain\.metric missing/m, 'check --strict with a WARN = exit 1');
    w('tools/harness/feature-repros.json', JSON.stringify({ ...fmap, features: { ...fmap.features, nog: { what: 'n', paths: [], rare: [] } } }));
    has(cli('check'), 1, /^FAIL feature nog: no gain declaration/m, 'check with a FAIL = exit 1');
  } finally { fs.rmSync(T, { recursive: true, force: true }); }
}

if (import.meta.main) { const a = process.argv.slice(2); if (a.includes('--self-test') || a.includes('--self-check')) selfTest(); else main(a); }
