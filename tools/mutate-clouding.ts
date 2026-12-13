// Small mutation tester for the clouding modules (docs/393). Mutates one source file at a time, runs the selftests that
// compile that file (tools/selftest/<dir>/run.ts), and counts a mutant killed when any of them fails.
//   node tools/mutate-clouding.ts [--tree <repo root>] [--n 8] [--op drop-hh-branch] [--maxtests k] [--only <regex on file>] [--out <json>]   run (mutates files in --tree in place, restores them)
//   node tools/mutate-clouding.ts --self-check
// Mutants: comparison flip, && / || swap, return true/false flip, off-by-one on an int literal in a condition, household /
// selected-Sim / exempt branch dropped (condition replaced by false). A mutant that does not compile is not counted.
// Sample: seeded shuffle (same mutants every run), at least min(5, available) per file.
import { execFileSync } from 'node:child_process';
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';

export type Mutant = { line: number; op: string; text: string };
const OPS: [string, RegExp, (m: RegExpExecArray) => string][] = [
  ['cmp==', /(?<![=!<>])==(?!=)/, () => '!='],
  ['cmp!=', /!=(?!=)/, () => '=='],
  ['cmp<', /(?<![<-])<(?![<=])(?=\s)/, () => '<='],
  ['cmp>', /(?<![>-])>(?![>=])(?=\s)/, () => '>='],
  ['cmp<=', /<=/, () => '<'],
  ['cmp>=', /(?<!=)>=/, () => '>'],
  ['and-or', /&&/, () => '||'],
  ['or-and', /\|\|/, () => '&&'],
  ['ret-true', /return true;/, () => 'return false;'],
  ['ret-false', /return false;/, () => 'return true;'],
  ['off-by-one', /(?<=[<>=]\s*)(\d+)(?=\s*[\)&|;])/, m => String(Number(m[1]) + 1)],
];
const HH = /household|selected|exempt|IsActive|IsHuman|unknown/i;

export function mutants(src: string): Mutant[] {
  const out: Mutant[] = [];
  src.split(/\r?\n/).forEach((l, i) => {
    const code = l.replace(/\/\/.*$/, '');
    if (!code.trim() || /^\s*(\/\*|\*)/.test(l) || /"[^"]*"/.test(code) && !/^\s*(if|return|while)/.test(code.trim())) return;
    for (const [op, re, f] of OPS) {
      const m = re.exec(code);
      if (m) out.push({ line: i, op, text: code.slice(0, m.index) + f(m) + code.slice(m.index + m[0].length) + l.slice(code.length) });
    }
    const d = /^(\s*(?:\}\s*else\s*)?if\s*\()(.*)(\)\s*(?:\{.*)?)$/.exec(code);
    if (d && HH.test(d[2])) out.push({ line: i, op: 'drop-hh-branch', text: d[1] + 'false' + d[3] + l.slice(code.length) });
  });
  return out;
}

function rng(seed: number) { return () => (seed = (seed * 1664525 + 1013904223) >>> 0) / 4294967296; }
export function sample<T>(a: T[], n: number, seed: number): T[] {
  const r = rng(seed), b = a.slice();
  for (let i = b.length - 1; i > 0; i--) { const j = Math.floor(r() * (i + 1)); [b[i], b[j]] = [b[j], b[i]]; }
  // one per operator first so the sample spreads over the kinds, then the rest
  const seen = new Set<string>(), first: T[] = [], rest: T[] = [];
  for (const x of b) { const k = (x as any).op; (seen.has(k) ? rest : first).push(x); seen.add(k); }
  return [...first, ...rest].slice(0, n);
}

function selfCheck() {
  const ok = (c: boolean, w: string) => { if (!c) { console.error(`self-check FAILED: ${w}`); process.exit(1); } };
  const m = mutants('if (a == b && n < 3) return true;\nif (isHousehold(s)) { x(); }\n// if (a == b)\nint k = 5;');
  ok(m.some(x => x.op === 'cmp==' && x.text.includes('a != b')), 'flip ==');
  ok(m.some(x => x.op === 'and-or'), 'and-or');
  ok(m.some(x => x.op === 'off-by-one' && x.text.includes('n < 4')), 'off-by-one');
  ok(m.some(x => x.op === 'drop-hh-branch' && x.text.includes('if (false)')), 'drop hh');
  ok(!m.some(x => x.line === 2), 'comment skipped');
  ok(JSON.stringify(sample([1, 2, 3, 4].map(i => ({ op: 'a' + (i % 2) })), 3, 1)) === JSON.stringify(sample([1, 2, 3, 4].map(i => ({ op: 'a' + (i % 2) })), 3, 1)), 'deterministic');
  console.log('mutate-clouding self-check ok');
}

function testsFor(tree: string): Record<string, string[]> { // file -> selftest dirs that compile it
  const map: Record<string, string[]> = {};
  const base = join(tree, 'tools', 'selftest');
  for (const d of readdirSync(base)) {
    const run = join(base, d, 'run.ts');
    if (!existsSync(run)) continue;
    const txt = readdirSync(join(base, d)).map(f => readFileSync(join(base, d, f), 'utf8')).join('\n');
    for (const m of txt.matchAll(/['"`]([A-Za-z0-9]+\.cs)['"`]/g)) if (existsSync(join(tree, 'mods', 'ts3fixes', 'src', m[1]))) (map[m[1]] ??= []).includes(d) || map[m[1]].push(d);
  }
  return map;
}

function runTest(tree: string, d: string): { ok: boolean; invalid: boolean } {
  try { execFileSync(process.execPath, [join(tree, 'tools', 'selftest', d, 'run.ts')], { stdio: 'pipe', encoding: 'utf8', timeout: 300000, windowsHide: true }); return { ok: true, invalid: false }; }
  catch (e: any) { return { ok: false, invalid: e.code === 'ETIMEDOUT' || /error CS\d+/.test(String(e.stdout) + String(e.stderr)) }; } // a timeout (loaded machine, hung mutant) counts as neither kill nor survivor
}

const isMain = /mutate-clouding\.ts$/.test(process.argv[1] ?? '');
if (!isMain) { /* imported by mutate-clouding-native.ts */ }
else if (process.argv.includes('--self-check')) selfCheck();
else {
  const { values: v } = parseArgs({ options: { tree: { type: 'string' }, n: { type: 'string' }, maxtests: { type: 'string' }, op: { type: 'string' }, only: { type: 'string' }, out: { type: 'string' } } });
  const tree = resolve(v.tree ?? '.'), N = Number(v.n ?? 8);
  const map = testsFor(tree), res: any[] = [], baseOk = new Map<string, boolean>();
  const healthy = (d: string) => baseOk.get(d) ?? (baseOk.set(d, runTest(tree, d).ok), baseOk.get(d)!);
  const files = Object.keys(map).filter(f => /^(Clouded|FarSim|TripStage|UnloadDesim|Recloud|CarTrip|BoatTrip|FieldTripAdult|UnseenVisitTrip|NraasCompat)/.test(f) && (!v.only || new RegExp(v.only).test(f))).sort();
  for (const f of files) {
    const p = join(tree, 'mods', 'ts3fixes', 'src', f), orig = readFileSync(p, 'utf8');
    const eol = orig.includes('\r\n') ? '\r\n' : '\n', lines = orig.split(/\r?\n/);
    const tests = map[f];
    const base = tests.filter(d => !healthy(d)); // tests failing unmutated are unusable
    const PRIO = ['cloudedcensus', 'cloudedidentity', 'recloud'];  // files shared by many tests: the heavy, assert-rich ones first, then cut to --maxtests (a lower bound on the kill rate)
    const use = tests.filter(d => !base.includes(d)).sort((a, b) => (PRIO.indexOf(a) < 0 ? 99 : PRIO.indexOf(a)) - (PRIO.indexOf(b) < 0 ? 99 : PRIO.indexOf(b))).slice(0, Number(v.maxtests ?? 99));
    const r: any = { file: f, tests: use, brokenTests: base, killed: 0, survived: 0, invalid: 0, survivors: [] as string[] };
    if (!use.length) { res.push(r); continue; }
    const all = mutants(orig).filter(m => !v.op || m.op === v.op);
    try {
      let done = 0;
      for (const m of sample(all, N * 3, 12345)) {
        if (done >= N) break;
        const l2 = lines.slice(); l2[m.line] = m.text;
        writeFileSync(p, l2.join(eol));
        let killed = false, invalid = false;
        for (const d of use) { const t = runTest(tree, d); if (!t.ok) { if (t.invalid) invalid = true; else killed = true; break; } }
        if (invalid && !killed) { r.invalid++; continue; }
        done++;
        if (killed) r.killed++; else { r.survived++; r.survivors.push(`${m.line + 1}:${m.op}: ${lines[m.line].trim().slice(0, 90)}`); }
      }
    } finally { writeFileSync(p, orig); }
    console.log(`${f}: ${r.killed}/${r.killed + r.survived} killed (${r.invalid} invalid, tests ${use.join(',')})`);
    res.push(r);
  }
  if (v.out) writeFileSync(v.out, JSON.stringify(res, null, 1));
}
