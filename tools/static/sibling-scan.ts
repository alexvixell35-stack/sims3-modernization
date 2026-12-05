// Sibling scan (docs/901 §4.5, brief B5; results docs/905): runs tools/static/sibling-rules.semgrep.yml (one rule per fix
// shape, written from the EA methods three proven switches patch) over the decompiled gameplay assemblies, names each hit
// by its enclosing EA type and method, drops methods ts3fixes already patches (swap-stack-audit.ts sourcePatches, the
// managed side; tools/hook-sites.ts lists native exe addresses only and names no script method), checks recall on the
// seeds and ranks the rest. Reads only; results stay outside git (game-copy/analysis/sibling-scan by default).
//   node tools/static/sibling-scan.ts [--decompiled <dir>] [--out <dir>] [--leadq <lead-queue.ts>] [--runs <ts3-runs>] [--top 40]
//   node tools/static/sibling-scan.ts --self-check      parser + patched-set checks; seed recall too when the decompile is there
// Rank: score = rule weight x (1 + 2 if hot + 1 per extra rule on the same method); hot = the hit's class or method is a
// name in a log lead (tools/harness/lead-queue.ts joinStatic, B1's `hot` mark), when --leadq points at that module.
// Out: <out>/sibling-hits.tsv (rank, rule, sibling-of, class.method, file:line, hot) and <out>/sibling-queue.txt in the
// scan-queue format (`semgrep|<rule>|<path>|<method>\t<score>\t<line>\t<date>\tsibling-of:<switches>`).
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { homedir, tmpdir } from 'node:os';
import { join, relative, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import assert from 'node:assert/strict';
import { sourcePatches } from '../swap-stack-audit.ts';

const ROOT = resolve(import.meta.dirname, '..', '..');
const RULES = join(ROOT, 'tools', 'static', 'sibling-rules.semgrep.yml');
const WEIGHT: Record<string, number> = { 'sib-turn-queue-head': 3, 'sib-cleanup-skips-base': 3, 'sib-repick-no-fail-memo': 3, 'sib-pick-free-no-claim': 2, 'sib-world-scan-in-test': 2 };

// Enclosing type chain and member per line of decompiled C# (ilspycmd style: braces on their own lines).
const KW = /^(if|else|for|foreach|while|do|switch|case|return|new|using|lock|catch|try|finally|get|set|add|remove|throw|base|this|checked|unchecked|fixed)\b/;
export function enclosing(text: string): { type: string; member: string }[] {
  const L = text.split('\n'), out: { type: string; member: string }[] = [];
  const stack: { kind: 'type' | 'member' | 'block'; name: string }[] = [];
  let pending: { kind: 'type' | 'member'; name: string } | null = null;
  for (const raw of L) {
    const l = raw.trim();
    const t = /\b(?:class|struct|interface)\s+(\w+)/.exec(l.replace(/"[^"]*"/g, '""'));
    if (t && !l.endsWith(';')) pending = { kind: 'type', name: t[1] };
    else if (!KW.test(l) && !l.endsWith(';')) {
      const m = /^(?:\[[^\]]*\]\s*)*(?:[\w<>[\],.?]+\s+)+(\w+)\s*(?:\(|$)/.exec(l) ?? /^(?:[\w<>[\],.?]+\s+)+(\w+)\s*\{?$/.exec(l);
      if (m && !/[=;]/.test(l.split('(')[0])) pending = { kind: 'member', name: m[1] };
    }
    const types = stack.filter(s => s.kind === 'type').map(s => s.name);
    const mem = [...stack].reverse().find(s => s.kind === 'member');
    out.push({ type: types.join('+'), member: mem?.name ?? '' });
    for (const ch of l.replace(/"(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*'/g, '""')) {
      if (ch === '{') { stack.push(pending ?? { kind: 'block', name: '' }); pending = null; }
      else if (ch === '}') stack.pop();
    }
  }
  return out;
}

// Methods ts3fixes patches, as innermost-type + method (a nested target `A+B` and a namespaced `N.A.B` both end in B).
const inner = (t: string) => t.split(/[+.]/).pop()!;
export function patchedSet(srcDir: string): Set<string> {
  const s = new Set<string>(), text = new Map<string, string>();
  for (const p of sourcePatches(srcDir)) {
    let t = p.target;
    if (/^s\w+$|^[a-z]\w*$/.test(t)) {  // a Type held in a static field: `sXType = typeof(A).GetNestedType("B", ...)`
      const src = text.get(p.file) ?? readFileSync(join(srcDir, p.file), 'utf8'); text.set(p.file, src);
      const m = new RegExp(`\\b${t}\\s*=\\s*typeof\\(([\\w.]+)\\)(?:\\.GetNestedType\\("(\\w+)")?`).exec(src);
      if (m) t = m[2] ?? m[1];
    }
    s.add(`${inner(t)}.${p.method}`);
  }
  return s;
}

type Hit = { rule: string; path: string; line: number; type: string; member: string; key: string; seeds: string[]; score: number; hot: boolean };
const runSemgrep = (targets: string[]) => {
  const sg = process.env.SEMGREP ?? join(homedir(), '.local', 'share', 'venvs', 'ts3', 'bin', 'semgrep');
  return JSON.parse(execFileSync('nice', ['-n', '10', sg, '--config', RULES, '--metrics=off', '--no-git-ignore', '-j', '2', '--max-memory', '2500', '--timeout', '120', '--max-target-bytes', '0', '--json', '--quiet', ...targets],
    { encoding: 'utf8', maxBuffer: 1 << 28, stdio: ['ignore', 'pipe', 'ignore'] }));
};
// Runs of whole top-level members (depth 1 inside the file's one type) of about `size` lines: [first, last] 0-based.
export function memberChunks(text: string, size = 300): [number, number][] {
  const L = text.split('\n'), out: [number, number][] = [];
  let d = 0, start = -1;
  for (let i = 0; i < L.length; i++) {
    const before = d;
    for (const ch of L[i].replace(/"(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*'/g, '""')) { if (ch === '{') d++; else if (ch === '}') d--; }
    if (before === 1 && start < 0 && L[i].trim()) start = i;
    if (start >= 0 && d === 1 && (i - start + 1 >= size)) { out.push([start, i]); start = -1; }
    if (start >= 0 && d === 0) { if (i - 1 >= start) out.push([start, i - 1]); start = -1; }
  }
  if (start >= 0) out.push([start, L.length - 1]);
  return out;
}
const spans = (j: any): any[] => (j.errors ?? []).flatMap((e: any) => e.spans ?? (Array.isArray(e.type) ? e.type[1] ?? [] : []));
// semgrep's C# parser gives up on large parts of some files (PartialParsing; Sim.cs loses 46k of 64k lines). Those files
// are scanned again as member chunks wrapped in a dummy class, so one construct it cannot parse loses one chunk only;
// hits map back to the original lines. Returns the results and the lines still lost.
function semgrep(targets: string[], tmp: string): { results: any[]; lines: number; files: number } {
  const first = runSemgrep(targets), partial = new Set<string>();
  for (const sp of spans(first)) partial.add(sp.file ?? sp.path);
  const results = first.results.filter((r: any) => !partial.has(r.path)), map = new Map<string, { path: string; off: number }>();
  const cdir = join(tmp, 'chunks'); rmSync(cdir, { recursive: true, force: true }); mkdirSync(cdir, { recursive: true });
  let n = 0;
  for (const f of partial) {
    const text = readFileSync(f, 'utf8'), L = text.split('\n');
    for (const [a, b] of memberChunks(text)) {
      const c = join(cdir, `${n++}.cs`);
      writeFileSync(c, 'class SiblingChunk\n{\n' + L.slice(a, b + 1).join('\n') + '\n}\n'); map.set(c, { path: f, off: a - 2 });
    }
  }
  let lost = 0;
  if (map.size) {
    const second = runSemgrep([cdir]);
    for (const r of second.results) { const m = map.get(r.path)!; results.push({ ...r, path: m.path, start: { ...r.start, line: r.start.line + m.off }, end: { ...r.end, line: r.end.line + m.off } }); }
    for (const sp of spans(second)) lost += sp.end.line - sp.start.line + 1;
  }
  rmSync(cdir, { recursive: true, force: true });
  return { results, lines: lost, files: partial.size };
}
// seed metadata of each rule: "<switch> <Type+Nested>.<Method>" -> innermost type + method
type Seed = { sw: string; key: string; outer: string };
function ruleSeeds(): Map<string, Seed[]> {
  const m = new Map<string, Seed[]>(); let id = '';
  for (const l of readFileSync(RULES, 'utf8').split('\n')) {
    const r = /^\s+- id: (\S+)/.exec(l); if (r) { id = r[1]; m.set(id, []); continue; }
    const s = /^\s+- (\w+) ([\w+.]+)\.(\w+)$/.exec(l); if (s && id) m.get(id)!.push({ sw: s[1], key: `${inner(s[2])}.${s[3]}`, outer: s[2].split(/[+.]/)[0] });
  }
  return m;
}
function hits(results: any[]): Hit[] {
  const cache = new Map<string, { type: string; member: string }[]>(), seeds = ruleSeeds();
  return results.map(r => {
    const path = r.path as string, line = r.start.line as number, end = r.end.line as number, rule = (r.check_id as string).split('.').pop()!;
    if (!cache.has(path)) cache.set(path, enclosing(readFileSync(path, 'utf8')));
    const e = cache.get(path)![end - 1];  // the end line: a whole-method match starts on the declaration, outside the member
    return { rule, path, line, type: e.type, member: e.member, key: `${inner(e.type || '?')}.${e.member}`, seeds: (seeds.get(rule) ?? []).map(s => s.sw), score: 0, hot: false };
  });
}
// recall: each seed method holds a hit of its rule
export function recall(hs: Hit[], seeds: Map<string, Seed[]>): { rule: string; sw: string; key: string; ok: boolean }[] {
  return [...seeds].flatMap(([rule, ss]) => ss.map(s => ({ rule, sw: s.sw, key: s.key, ok: hs.some(h => h.rule === rule && h.key === s.key) })));
}

async function main() {
  const { values } = parseArgs({ options: { decompiled: { type: 'string' }, out: { type: 'string' }, leadq: { type: 'string' }, runs: { type: 'string' }, top: { type: 'string' } } });
  const dec = resolve(values.decompiled ?? join(ROOT, 'game-copy', 'decompiled')), out = resolve(values.out ?? join(ROOT, 'game-copy', 'analysis', 'sibling-scan'));
  const dirs = ['Sims3GameplaySystems', 'Sims3GameplayObjects'].map(d => join(dec, d)).filter(existsSync);
  if (!dirs.length) throw new Error(`no decompiled gameplay assemblies under ${dec} (ilspycmd, docs/557)`);
  const tmp = mkdtempSync(join(tmpdir(), 'sibling-')), sg = semgrep(dirs, tmp); rmSync(tmp, { recursive: true, force: true });
  console.log(`semgrep: ${sg.files} files only partly parsed, rescanned in member chunks; ${sg.lines} lines still unparsed`);
  const all = hits(sg.results), rec = recall(all, ruleSeeds()), patched = patchedSet(join(ROOT, 'mods', 'ts3fixes', 'src'));
  for (const r of rec) console.log(`${r.ok ? 'seed ok ' : 'SEED MISS'} ${r.rule} ${r.sw} ${r.key}`);
  // one row per method and rule; methods we patch (seeds included) dropped
  // also dropped: the seeds themselves and DEBUG_ cheat interactions
  const seedKeys = new Set([...ruleSeeds().values()].flat().map(s => s.key)), byKey = new Map<string, Hit>();
  for (const h of all) if (!patched.has(h.key) && !seedKeys.has(h.key) && !/DEBUG_/i.test(h.type) && !byKey.has(`${h.rule}|${h.path}|${h.key}`)) byKey.set(`${h.rule}|${h.path}|${h.key}`, h);
  const kept = [...byKey.values()], rulesOn = new Map<string, number>();
  for (const h of kept) rulesOn.set(`${h.path}|${h.key}`, (rulesOn.get(`${h.path}|${h.key}`) ?? 0) + 1);
  if (values.leadq) {  // B1's hot mark: the hit's class or method names a log lead
    const lq = await import(resolve(values.leadq)), lg = await import(join(resolve(values.leadq), '..', 'log-issues.ts'));
    const runsDir = values.runs ?? join(homedir(), 'dev', 'ts3-runs'), runs = lg.loadRuns(runsDir), lh = new Set<string>();
    const modeOf = new Map<string, string>(runs.map((r: any) => [r.name, r.mode]));
    const leads = lq.leads(lq.census(runs, lh), lq.knownWords(ROOT), {}, [1, 1, 1], lq.hitchLeads(runsDir, modeOf, lh).leads);
    const sh = kept.map(h => ({ key: h.key, rule: h.rule, cls: inner(h.type), method: h.member, score: 0 }));
    lq.joinStatic(leads, sh);
    sh.forEach((s: any, i: number) => { kept[i].hot = !!s.hot; });
  }
  for (const h of kept) h.score = (WEIGHT[h.rule] ?? 1) * (1 + (h.hot ? 2 : 0) + (rulesOn.get(`${h.path}|${h.key}`)! - 1));
  // ties: round robin over the rules (the n-th hit of each rule before the n+1-th of any), so the top 20 spans the shapes
  kept.sort((a, b) => b.score - a.score || a.key.localeCompare(b.key));
  const nth = new Map<Hit, number>(), seen = new Map<string, number>();
  for (const h of kept) { const k = `${h.score}|${h.rule}`; seen.set(k, (seen.get(k) ?? 0) + 1); nth.set(h, seen.get(k)!); }
  kept.sort((a, b) => b.score - a.score || nth.get(a)! - nth.get(b)! || a.rule.localeCompare(b.rule));
  mkdirSync(out, { recursive: true });
  const rel = (p: string) => relative(dec, p);
  writeFileSync(join(out, 'sibling-hits.tsv'), ['rank\tscore\trule\tsibling-of\tmethod\tfile:line\thot', ...kept.map((h, i) => `${i + 1}\t${h.score}\t${h.rule}\t${h.seeds.join(',')}\t${h.type}.${h.member}\t${rel(h.path)}:${h.line}\t${h.hot ? 'hot' : ''}`)].join('\n') + '\n');
  const day = new Date().toISOString().slice(0, 10);
  writeFileSync(join(out, 'sibling-queue.txt'), kept.map(h => `semgrep|${h.rule}|${rel(h.path)}|${h.member}\t${h.score}\t${h.line}\t${day}\tsibling-of:${h.seeds.join(',')}`).join('\n') + '\n');
  const per = Object.keys(WEIGHT).map(r => `${r} ${all.filter(h => h.rule === r).length} raw / ${kept.filter(h => h.rule === r).length} kept`).join('; ');
  console.log(`${all.length} raw hits, ${kept.length} after dedupe and dropping ${patched.size} patched methods (${kept.filter(h => h.hot).length} hot); ${per}`);
  console.log(`recall ${rec.filter(r => r.ok).length}/${rec.length} seeds; top ${values.top ?? 40}:`);
  for (const [i, h] of kept.slice(0, Number(values.top ?? 40)).entries()) console.log(`${i + 1}\t${h.score}\t${h.rule}\t${h.type}.${h.member}\t${rel(h.path)}:${h.line}${h.hot ? '\thot' : ''}`);
  if (rec.some(r => !r.ok)) process.exitCode = 1;
}

function selfCheck() {
  const cs = ['namespace N;', 'public class A : B', '{', '\tprivate sealed class Inner : Interaction<Sim, A>', '\t{',
    '\t\tpublic override void Cleanup()', '\t\t{', '\t\t\tif (x)', '\t\t\t{', '\t\t\t\tq.Dequeue();', '\t\t\t}', '\t\t}', '\t}',
    '\tpublic static Lot GetNearestLot(Vector3 p, List<Lot> ignore)', '\t{', '\t\tstring s = "class Fake {";', '\t\treturn null;', '\t}', '}'].join('\n');
  const e = enclosing(cs);
  assert.deepEqual(e[9], { type: 'A+Inner', member: 'Cleanup' }, 'nested type + member');
  assert.deepEqual(e[16], { type: 'A', member: 'GetNearestLot' }, 'member after a nested type closes; braces in strings ignored');
  const p = patchedSet(join(ROOT, 'mods', 'ts3fixes', 'src'));
  for (const k of ['StandOn.Cleanup', 'OpenWithAnimation.Cleanup', 'Clear.Cleanup', 'Mopping.Run', 'LotManager.GetNearestLot', 'SkatingRink.CanSimExitNow'])
    assert.ok(p.has(k), `patched set has ${k} (seed methods are patched, so they never count as new hits)`);
  const seeds = ruleSeeds();
  assert.equal(seeds.size, 5, 'five rules'); for (const [r, s] of seeds) assert.equal(s.length, 3, `${r}: three seeds`);
  const dec = join(ROOT, 'game-copy', 'decompiled');
  if (!existsSync(join(dec, 'Sims3GameplaySystems'))) { console.log('sibling-scan self-check ok (no decompile here: seed recall skipped)'); return; }
  // only the files that declare a seed's outer type (the full run takes about a minute)
  const dirs = ['Sims3GameplaySystems', 'Sims3GameplayObjects'].map(d => join(dec, d)).filter(existsSync), outer = [...new Set([...seeds.values()].flat().map(s => s.outer))];
  const files = execFileSync('grep', ['-rlE', '--include=*.cs', `(class|struct) (${outer.join('|')})\\b`, ...dirs], { encoding: 'utf8' }).trim().split('\n');
  const tmp = mkdtempSync(join(tmpdir(), 'sibling-')), rec = recall(hits(semgrep(files, tmp).results), seeds); rmSync(tmp, { recursive: true, force: true });
  for (const r of rec) assert.ok(r.ok, `${r.rule} matches its seed ${r.sw} ${r.key}`);
  console.log(`sibling-scan self-check ok, seed recall ${rec.length}/${rec.length}`);
}

if (process.argv.includes('--self-check')) selfCheck(); else await main();
