// Preload for gate-check.ts dry-runs (node --import <this> tools/harness/queue.ts <q> --dry-run): remembers preflight.ts matchRule verdicts on disk.
// matchRule ("can this log regex match a line of the pinned build") is ~85% of a dry-run and a pure function of its arguments and code, so the key
// holds all of it: the regex, the relaxed flag, every candidate string of the pinned build, and the text of the LANE's own preflight.ts with its
// relative imports. Nothing else of a dry-run is cached: builds present, pins, saves, worlds, repros and git state are read again every time.
// Any doubt (preflight.ts worded differently, unreadable cache line, no TS3_DRYRUN_MEMO) = the rule is computed as before.
//   node tools/harness/dryrun-memo.ts --self-check
import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { appendFileSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const sha = (s: string) => createHash('sha256').update(s).digest('hex');
const SIG = 'export function matchRule(re: string, cands: Cand[], relaxed = false, budget?: number, prefilter = true)';   // preflight.ts's line, to the letter: a changed signature switches the memo off (the self-check then fails)
type Raw = (re: string, cands: object[], relaxed: boolean, budget?: number) => { v: string; why?: string };

// text of a file and of every relative import below it
export function codeText(file: string, seen = new Set<string>()): string {
  if (seen.has(file)) return ''; seen.add(file);
  let t: string; try { t = readFileSync(file, 'utf8'); } catch { return ''; }   // an import inside a string literal (hide-spawns templates) names no file: skip it
  return t + [...t.matchAll(/\b(?:from|import)\s*\(?\s*['"](\.[^'"]+)['"]/g)].map(m => codeText(resolve(dirname(file), m[1]), seen)).join('\n');
}

export function memoizer(dir: string, code: string) {
  const files = new WeakMap<object[], { path: string; known: Map<string, any> }>();
  const open = (cands: object[]) => {
    let f = files.get(cands);
    if (!f) {
      f = { path: join(dir, sha(`${process.version}\0${sha(code)}\0${JSON.stringify(cands)}`).slice(0, 40) + '.jsonl'), known: new Map() };
      let t = ''; try { t = readFileSync(f.path, 'utf8'); } catch { /* first run */ }
      for (const l of t.split('\n')) try { const x = JSON.parse(l); if (typeof x.r?.v === 'string' && typeof x.re === 'string') f.known.set(`${!!x.relaxed}\0${x.budget ?? ''}\0${x.re}`, x.r); } catch { /* torn line: computed again */ }
      files.set(cands, f);
    }
    return f;
  };
  return (raw: Raw, re: string, cands: object[], relaxed: boolean, budget?: number) => {   // budget changes the verdict: part of the key
    const f = open(cands), k = `${!!relaxed}\0${budget ?? ''}\0${re}`, hit = f.known.get(k);
    if (hit) return hit;
    const r = raw(re, cands, relaxed, budget);
    f.known.set(k, r);
    try { mkdirSync(dir, { recursive: true }); appendFileSync(f.path, `\n${JSON.stringify({ re, relaxed: !!relaxed, budget, r })}\n`); } catch { /* cache only */ }
    return r;
  };
}

export function transform(src: string): string | undefined {
  if (src.split(SIG).length !== 2) return undefined;
  return src.replace(SIG, SIG.replace('export function matchRule', 'function matchRule__raw')) +
    `\n${SIG}: { v: Verdict; why?: string } { return (globalThis as any).__ts3DryRunMemo(matchRule__raw, re, cands, relaxed, budget); }\n`;
}

function install(dir: string) {
  registerHooks({
    load(url, ctx, next) {
      const r = next(url, ctx);
      if (!/\/tools\/harness\/preflight\.ts$/.test(url)) return r;
      try {
        const src = transform(String(r.source ?? ''));
        if (!src) return r;
        (globalThis as any).__ts3DryRunMemo = memoizer(dir, codeText(fileURLToPath(url)));
        return { ...r, source: src };
      } catch { return r; }
    },
  });
}

function selfCheck() {
  const ok = (c: boolean, w: string) => { if (!c) { console.error(`dryrun-memo self-check FAILED: ${w}`); process.exit(1); } };
  const d = mkdtempSync(join(tmpdir(), 'dryrun-memo-'));
  try {
    let n = 0; const raw: Raw = (re, c, relaxed) => { n++; return { v: `${re}/${c.length}/${relaxed}/${n}` }; };
    const a = [{ text: 'a' }], b = [{ text: 'b' }], first = memoizer(d, 'code')(raw, 'x', a, false).v;
    const calls = (f: () => unknown) => { const was = n; f(); return n - was; };
    ok(memoizer(d, 'code')(raw, 'x', [{ text: 'a' }], false).v === first && n === 1, 'same input in a new process = hit, same verdict');
    ok(calls(() => memoizer(d, 'code')(raw, 'x', b, false)) === 1, 'changed build strings = computed');
    ok(calls(() => memoizer(d, 'code2')(raw, 'x', a, false)) === 1, 'changed preflight code = computed');
    ok(calls(() => memoizer(d, 'code')(raw, 'y', a, false)) === 1, 'changed regex = computed');
    ok(calls(() => memoizer(d, 'code')(raw, 'x', a, true)) === 1, 'changed relaxed flag = computed');
    ok(calls(() => memoizer(d, 'code')(raw, 'x', a, true, 1)) === 1 && calls(() => memoizer(d, 'code')(raw, 'x', a, true, 1)) === 0, 'changed budget = computed, then a hit');
    const m = memoizer(d, 'code'); ok(calls(() => { m(raw, 'z', a, false); m(raw, 'z', b, false); }) === 2, 'two builds in one process stay apart');
    ok(calls(() => { try { m(() => { n++; throw new Error('x'); }, 'boom', a, false); } catch { /* expected */ } m(raw, 'boom', a, false); }) === 2, 'a throw is not cached');
    writeFileSync(join(d, 'i.ts'), "import './j.ts';\nimport { x } from './k.ts';"); writeFileSync(join(d, 'j.ts'), 'JJ'); writeFileSync(join(d, 'k.ts'), "import { y } from './j.ts'; KK");
    ok(/JJ/.test(codeText(join(d, 'i.ts'))) && /KK/.test(codeText(join(d, 'i.ts'))), 'code text holds the imports');
    ok(transform('export function other() {}') === undefined, 'unknown preflight.ts is left alone');
    // end to end: a copy of the real preflight.ts, verdicts with and without the memo are the same, and the second run is all hits
    const here = import.meta.dirname, probe = join(d, 'p.mjs'), cache = join(d, 'c');
    writeFileSync(probe, `const { matchRule } = await import(${JSON.stringify(pathToFileURL(join(here, 'preflight.ts')).href)});
const c = [{ text: 'load %s done in %d ms', lineRe: 'load \\\\w+ done in \\\\d+ ms', managed: false }];
console.log(JSON.stringify(['^load \\\\w+ done', 'never there', '(', 'load x'].map(r => matchRule(r, c))));`);
    const run = (memo: boolean) => spawnSync(process.execPath, [...(memo ? ['--import', import.meta.url] : []), probe], { encoding: 'utf8', windowsHide: true, env: { ...process.env, TS3_DRYRUN_MEMO: cache } }).stdout;
    const plain = run(false), cold = run(true), lines = () => readFileSync(join(cache, cacheFile()), 'utf8').length, cacheFile = () => readdirSync(cache)[0];
    ok(/strict/.test(plain) && /none/.test(plain) && plain === cold, `memo verdicts equal the plain ones: ${plain} / ${cold}`);
    const size = lines(); ok(run(true) === plain && lines() === size, 'second run hits');
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('dryrun-memo self-check ok');
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) { if (process.argv.includes('--self-check')) selfCheck(); }
else if (process.env.TS3_DRYRUN_MEMO) install(process.env.TS3_DRYRUN_MEMO);
// mutants for gate-check --run-mutants (check: its --self-check)
// mutant: ["imports not in the key","return t + [...t.matchAll(","return t + [...''.matchAll("]
// mutant: ["build strings not in the key","\\0${JSON.stringify(cands)}`","`"]
// mutant: ["preflight code not in the key","\\0${sha(code)}\\0","\\0"]
// mutant: ["relaxed not in the key","k = `${!!relaxed}\\0","k = `\\0"]
// mutant: ["budget not in the key","k = `${!!relaxed}\\0${budget ?? ''}\\0","k = `${!!relaxed}\\0\\0"]
// mutant: ["never a hit","if (hit) return hit;",""]
// mutant: ["unknown preflight.ts rewritten","if (src.split(SIG).length !== 2) return undefined;",""]
