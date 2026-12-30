// Regex freshness (docs/1011 §2.1 rules 3 and 4, package 7): a test-audit.ts plugin, no game, no model, prints nothing itself.
//   regex-version  a logRequire key naming `ts3native <ver>` must name the version of the job's pinned asi in builds.json of the base ref
//                  (12-12: a queue pinned a new set, its version read-back still named the old one; the chain stopped at the first job)
//   regex-anchor   a `^word` logRequire / logForbid key where no source string starts with word but a logger writes "<tag>: word..."
//                  (12-12: `^stonepin` against lines that all carry "ts3fixes: "; preflight treats native lines as any-prefix, so it passed)
//   regex-cases    (queues not yet started only: 3443 hits on 1244 old queues were noise, 12-12) every logRequire / logForbid / apexLog* / extraAsi key has a regexCases entry (job or queue level) with match + noMatch
//                  lines (queue.ts parse already refuses this at write; here it is reported with the others, and at register / start)
//   shortcut-only  (queues not yet started only) a required line whose only source in mods/ts3fixes/src is ShortcutLog: it reaches
//                  ts3native.log only with DsTrace on, so the rule fails a good build
//   node tools/harness/audit/regex-freshness.ts --self-check | --mutate
// Self-contained on purpose (node builtins only): the mutant runner copies this file to a temp dir.
import { execFileSync } from 'node:child_process';
import { existsSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import type { AuditCtx, Finding } from './types.ts';
// mutant: ["audit() dead (docs/1014 #9; check: node tools/harness/test-audit.ts --self-check)","return ctx.queues.flatMap(q => [...versionFindings(","return [].flatMap((q: any) => [...versionFindings("]

const jobsOf = (q: any): any[] => (Array.isArray(q) ? q : Array.isArray(q?.jobs) ? q.jobs : []);
const plain = (re: string) => re.replace(/\\\./g, '.').replace(/\[\.\]/g, '.'); // `\.` and `[.]` both spell a dot (repin.ts writes both forms)

// ---- rule regex-version ----
export function versionFindings(qname: string, q: any, versionOf: (asi: string) => string | undefined): Finding[] {
  const out: Finding[] = [];
  for (const j of jobsOf(q)) {
    if (typeof j?.asi !== 'string' || j.asi === 'tested') continue; // "tested" runs the source build: its version moves with the source
    const pinned = versionOf(j.asi);
    if (!pinned) continue; // unregistered pin: a different rule (6)
    for (const re of Object.keys(j.logRequire ?? {})) {
      for (const m of plain(re).matchAll(/ts3native (\d+\.\d+\.\d+[\w-]*)/g)) {
        if (m[1] !== pinned) out.push({ rule: 'regex-version', kind: 'violation', queue: qname,
          msg: `${j.id}: logRequire /${re}/ names ts3native ${m[1]} but ${j.asi} is ${pinned} | fix: node tools/harness/repin.ts <build set of ${j.asi.split('/').pop()}>` });
      }
    }
  }
  return out;
}

// ---- rule regex-anchor ----
// tails: Map<word, tag> = first word of every `<tag>: <rest>` source string; starts: first words of all source strings
export type Lits = { tails: Map<string, string>; starts: Set<string> };
const firstWord = (s: string) => /^[\w-]+/.exec(s)?.[0] ?? '';
// diag: literals handed to DiagLine / DiagList; the native side writes them as "ts3fixes: <literal>" (userdiag.cpp UdOtherLine), so they are tails, never starts
export function litsOf(strings: string[], diag: string[] = []): Lits {
  const tails = new Map<string, string>(), starts = new Set<string>();
  for (const s of diag) { const w = firstWord(s); if (w && !tails.has(w)) tails.set(w, 'ts3fixes'); }
  const dset = new Set(diag);
  for (const s of strings) {
    if (dset.has(s)) continue; // the same literal is also in the plain list
    const w = /^[\w-]+(?=[ :]|$)/.exec(s)?.[0] ?? ''; if (w && /^[\w-]+[ :]/.test(s)) starts.add(w); // a bare "word" literal (ini key, name) is not a log line start
    const m = /^([\w-]+): (.*)$/s.exec(s); if (m) { const t = firstWord(m[2]); if (t && !tails.has(t)) tails.set(t, m[1]); }
  }
  return { tails, starts };
}
// leading literal word of an anchored regex ("^stonepin \\d+" -> "stonepin"); '' when it does not start with a plain word
export const anchorWord = (re: string) => /^\^([A-Za-z][\w-]{3,})(?=[ :]|$)/.exec(re)?.[1] ?? '';
export function anchorFindings(qname: string, q: any, lits: Lits): Finding[] {
  const out: Finding[] = [];
  for (const j of jobsOf(q)) for (const kind of ['logRequire', 'logForbid'] as const) for (const re of Object.keys(j?.[kind] ?? {})) {
    const w = anchorWord(re), tag = w ? lits.tails.get(w) : undefined;
    if (w && tag && !lits.starts.has(w)) out.push({ rule: 'regex-anchor', kind: 'violation', queue: qname,
      msg: `${j.id}: ${kind} /${re}/ is anchored but every "${w}" line carries the prefix "${tag}: " | fix: /^${tag}: ${re.slice(1)}/` });
  }
  return out;
}
function sourceStrings(repo: string): { plain: string[]; diag: string[] } {
  const out: string[] = [], diag: string[] = [];
  const walk = (dir: string, ext: RegExp) => {
    if (!existsSync(dir)) return;
    for (const e of readdirSync(dir)) {
      if (/^(bin|obj|build|out|node_modules)$/.test(e)) continue;
      const p = join(dir, e), st = statSync(p);
      if (st.isDirectory()) walk(p, ext);
      else if (ext.test(e)) {
        const src = readFileSync(p, 'utf8');
        for (const m of src.matchAll(/"((?:[^"\\\r\n]|\\.)*)"/g)) out.push(m[1].replace(/\\(["\\])/g, '$1'));
        if (p.endsWith('.cs')) for (const m of src.matchAll(/\bDiag(?:Line|List)\(\s*"((?:[^"\\\r\n]|\\.)*)"/g)) diag.push(m[1].replace(/\\(["\\])/g, '$1'));
      }
    }
  };
  walk(join(repo, 'mods', 'ts3fixes'), /\.cs$/);
  walk(join(repo, 'native', 'ts3native'), /\.(cpp|cc|h|hpp)$/);
  return { plain: out, diag };
}

// ---- rule regex-cases ----
export function casesFindings(qname: string, q: any): Finding[] {
  const out: Finding[] = [], top = (!Array.isArray(q) && q?.regexCases) || {};
  for (const j of jobsOf(q)) {
    const cases = { ...top, ...(j?.regexCases ?? {}) };
    const keys = [...Object.keys(j?.logRequire ?? {}), ...Object.keys(j?.logForbid ?? {}), ...Object.keys(j?.apexLogRequire ?? {}), ...Object.keys(j?.apexLogForbid ?? {}),
      ...Object.keys(j?.extraAsi?.logRequire ?? {}), ...Object.keys(j?.extraAsi?.logForbid ?? {})];
    for (const re of new Set(keys)) {
      const c = cases[re];
      if (!c || !Array.isArray(c.match) || !c.match.length || !Array.isArray(c.noMatch) || !c.noMatch.length)
        out.push({ rule: 'regex-cases', kind: 'violation', queue: qname, msg: `${j.id}: /${re}/ has no regexCases entry with match and noMatch lines from real log lines | fix: add it to regexCases` });
    }
  }
  return out;
}

// ---- rule shortcut-only ----
// shortcut: literal match on the regex's fixed head (12+ chars), no C# parse; a line split before that or logged through a wrapper is missed
const LIT = /"((?:[^"\\\r\n]|\\.)*)"/g;
const litsIn = (s: string) => [...s.matchAll(LIT)].map(m => m[1].replace(/\\(["\\])/g, '$1'));
export function shortcutLits(sources: string[]): { only: string[]; other: string[] } {
  const only: string[] = [], other: string[] = [];
  for (let src of sources) {
    src = src.replace(/^\s*\/\/.*$/gm, '');
    const cut: [number, number][] = [];
    for (const m of src.matchAll(/(?<!void )\bShortcutLog\(((?:"(?:[^"\\\r\n]|\\.)*"|[^";])*)\);/g)) {
      const id = /^\s*([A-Za-z_]\w*)\s*$/.exec(m[1])?.[1];
      if (!id) { cut.push([m.index, m.index + m[0].length]); continue; }
      // ShortcutLog(l): the literals are where l was built, unless l also goes to another logger next to it
      if (new RegExp(`\\b(?!ShortcutLog\\b)\\w*(?:Line|Log)\\(\\s*${id}\\s*\\)`).test(src.slice(Math.max(0, m.index - 200), m.index + 200))) continue;
      const built = [...src.slice(0, m.index).matchAll(new RegExp(`\\b${id} = (?:"(?:[^"\\\r\n]|\\.)*"|[^";])*;`, 'g'))].pop();
      if (built && m.index - built.index < 1000) cut.push([built.index, built.index + built[0].length]);
    }
    let at = 0, rest = '';
    for (const [a, b] of cut.sort((x, y) => x[0] - y[0])) { only.push(...litsIn(src.slice(a, b))); rest += src.slice(at, a) + '\n'; at = b; }
    other.push(...litsIn(rest + src.slice(at)));
  }
  return { only, other };
}
export const headOf = (re: string) => re.replace(/^\^/, '').replace(/^ts3fixes: /, '').replace(/\\([.()[\]])/g, '\x00$1')
  .split(/(?<!\x00)[.()[\]]|[\\*+?{|$^]/)[0].replace(/\x00/g, '');
export function shortcutFindings(qname: string, q: any, l: { only: string[]; other: string[] }): Finding[] {
  const out: Finding[] = [];
  for (const j of jobsOf(q)) for (const [re, n] of Object.entries(j?.logRequire ?? {})) {
    const h = headOf(re), best = (lits: string[]) => lits.reduce((b, s) => Math.max(b, s.includes(h) ? h.length : s.length >= 12 && h.startsWith(s) ? s.length : 0), 0); // the closest literal wins
    if (n && h.length >= 12 && best(l.only) && best(l.only) > best(l.other)) out.push({ rule: 'shortcut-only', kind: 'violation', queue: qname,
      msg: `${j.id}: logRequire /${re}/ is written only by ShortcutLog (needs DsTrace) | fix: require a DiagLine or native line, or drop the rule` });
  }
  return out;
}
function csSources(dir: string): string[] {
  return existsSync(dir) ? (readdirSync(dir, { recursive: true }) as string[]).filter(f => f.endsWith('.cs')).map(f => readFileSync(join(dir, f), 'utf8')) : [];
}

// ---- wiring ----
const cache = new Map<string, any>();
function buildsOf(repo: string, base: string): Map<string, string> {
  const k = `${repo}|${base}`; let m = cache.get(k);
  if (!m) {
    m = new Map<string, string>();
    let txt = '';
    try { txt = execFileSync('git', ['-C', repo, 'show', `${base}:docs/data/builds.json`], { encoding: 'utf8', windowsHide: true, maxBuffer: 1 << 28, stdio: ['ignore', 'pipe', 'ignore'] }); } catch { /* no such ref: read the file */ }
    if (!txt && existsSync(join(repo, 'docs/data/builds.json'))) txt = readFileSync(join(repo, 'docs/data/builds.json'), 'utf8');
    for (const b of txt ? JSON.parse(txt).builds ?? [] : []) if (b.version) m.set(b.name, b.version);
    cache.set(k, m);
  }
  return m;
}
export function audit(ctx: AuditCtx): Finding[] {
  const builds = buildsOf(ctx.repo, ctx.base);
  const versionOf = (asi: string) => builds.get(asi.split(/[\\/]/).pop()!);
  let lits = cache.get(`lits|${ctx.repo}`); if (!lits) cache.set(`lits|${ctx.repo}`, lits = (({ plain, diag }) => litsOf(plain, diag))(sourceStrings(ctx.repo)));
  let sc = cache.get(`sc|${ctx.repo}`); if (!sc) cache.set(`sc|${ctx.repo}`, sc = shortcutLits(csSources(join(ctx.repo, 'mods', 'ts3fixes', 'src'))));
  return ctx.queues.flatMap(q => [...versionFindings(q.name, q.json, versionOf), ...anchorFindings(q.name, q.json, lits), ...(ctx.started?.(q.name) ? [] : casesFindings(q.name, q.json)), ...(ctx.started?.(q.name) ? [] : shortcutFindings(q.name, q.json, sc))]);
}

// ---- self-check ----
function selfCheck(): void {
  const eq = (a: unknown, b: unknown, m: string) => { if (JSON.stringify(a) !== JSON.stringify(b)) { console.error(`FAIL ${m}: got ${JSON.stringify(a)}`); process.exit(1); } };
  const ver = (a: string) => ({ 'game-copy/ts3native.asi.master-1116b': '0.36.266-mb1116', 'game-copy/ts3native.asi.rc-v034-1211c': '0.36.338-rc1211b' } as Record<string, string>)[a];
  const job = (o: any) => ({ id: 'j', asi: 'game-copy/ts3native.asi.master-1116b', ...o });
  // version: match, stale (real 12-12 shape: new pin, old read-back), [.] form, tested, forbid, unregistered pin, sub-minor prefix, array queue
  eq(versionFindings('q', { jobs: [job({ logRequire: { '^ts3native 0.36.266-mb1116 ': 1 } })] }, ver), [], 'version ok');
  eq(versionFindings('q', { jobs: [job({ asi: 'game-copy/ts3native.asi.rc-v034-1211c', logRequire: { '^ts3native 0\\.36\\.265-m1116 ': 1 } })] }, ver).map(f => f.rule), ['regex-version'], 'version stale');
  eq(versionFindings('q', [job({ logRequire: { '^ts3native 0[.]36[.]265-m1116 ': 1 } })], ver).map(f => f.rule), ['regex-version'], 'version stale [.] form, array queue');
  eq(versionFindings('q', { jobs: [job({ logRequire: { '^ts3native 0\\.36\\.266-mb1116 ': 1 } })] }, ver), [], 'version ok escaped');
  eq(versionFindings('q', { jobs: [job({ asi: 'tested', logRequire: { '^ts3native 0.36.1 ': 1 } })] }, ver), [], 'tested skipped');
  eq(versionFindings('q', { jobs: [job({ logForbid: { '^ts3native 0.36.1 ': 0 } })] }, ver), [], 'forbid not checked');
  eq(versionFindings('q', { jobs: [job({ asi: 'game-copy/ts3native.asi.nope', logRequire: { '^ts3native 0.36.1 ': 1 } })] }, ver), [], 'unregistered pin skipped');
  eq(versionFindings('q', { jobs: [job({ logRequire: { '^ts3native 0.36.26 ': 1 } })] }, ver).length, 1, 'version prefix is stale');
  // anchor: the 12-12 shape (`^stonepin` vs "ts3fixes: stonepin ..."), prefixed regex ok, source line that starts the word ok
  const lits = litsOf(['ts3fixes: stonepin ledger %d', 'ts3fixes: caps lot ', 'ts3native %s %s', 'diag: x', 'plainline: %d', 'ts3fixes: plainline mirror']);
  eq(anchorFindings('q', { jobs: [job({ logRequire: { '^stonepin ledger \\d+': 1 } })] }, lits).map(f => f.rule), ['regex-anchor'], 'anchor stonepin');
  eq(anchorFindings('q', { jobs: [job({ logForbid: { '^caps lot': 0 } })] }, lits).length, 1, 'anchor forbid');
  eq(anchorFindings('q', { jobs: [job({ logRequire: { '^ts3fixes: stonepin ledger \\d+': 1 } })] }, lits), [], 'anchor prefixed ok');
  eq(anchorFindings('q', { jobs: [job({ logRequire: { 'stonepin ledger': 1 } })] }, lits), [], 'unanchored ok');
  eq(anchorFindings('q', { jobs: [job({ logRequire: { '^plainline: \\d+': 1 } })] }, lits), [], 'own-start word ok');
  eq(anchorFindings('q', { jobs: [job({ logRequire: { '^ts3native 0.36': 1 } })] }, lits), [], 'native line ok');
  eq(anchorFindings('q', { jobs: [job({ logRequire: { '^ab c': 1 } })] }, litsOf(['ts3fixes: ab c'])), [], 'short word ignored');
  eq(anchorWord('^stonepin ledger'), 'stonepin', 'word'); eq(anchorWord('^ts3fixes: x'), 'ts3fixes', 'word colon'); eq(anchorWord('^\\d+ x'), '', 'no word');
  eq(litsOf(['ts3fixes: stonepin a']).tails.get('stonepin'), 'ts3fixes', 'tail tag');
  // real emitter (docs/1014 item 8): DiagLine("stonepin ledger %d") is written by userdiag.cpp as "ts3fixes: stonepin ledger"; the literal has no prefix
  const dl = litsOf(['stonepin ledger %d', 'stonepin', 'caps (docs/321 lane 0)'], ['stonepin ledger %d', 'caps (docs/321 lane 0)']);
  eq(anchorFindings('q', { jobs: [job({ logRequire: { '^stonepin ledger \\d+': 1 } })] }, dl).map(f => f.rule), ['regex-anchor'], 'diag-line literal is a tail');
  eq(anchorFindings('q', { jobs: [job({ logRequire: { '^ts3fixes: stonepin ledger \\d+': 1 } })] }, dl), [], 'diag-line prefixed ok');
  eq(litsOf(['stonepin']).starts.has('stonepin'), false, 'bare literal is not a line start');
  const real = sourceStrings(join(import.meta.dirname, '..', '..', '..'));
  const rl = litsOf(real.plain, real.diag), rw = [...rl.tails.keys()].find(w => w.length >= 5 && !rl.starts.has(w) && rl.tails.get(w) === 'ts3fixes');
  eq(!!rw, true, 'real source: a DiagLine-only word exists');
  eq(anchorFindings('q', { jobs: [job({ logRequire: { ['^' + rw + ' x']: 1 } })] }, rl).map(f => f.rule), ['regex-anchor'], 'real source: ^' + rw + ' flagged');
  // cases: missing, empty noMatch, queue-level, job-level, apex, extraAsi
  const c1 = { match: ['a'], noMatch: ['b'] };
  eq(casesFindings('q', { jobs: [job({ logRequire: { x: 1 } })] }).length, 1, 'cases missing');
  eq(casesFindings('q', { regexCases: { x: { match: ['a'], noMatch: [] } }, jobs: [job({ logRequire: { x: 1 } })] }).length, 1, 'cases empty noMatch');
  eq(casesFindings('q', { regexCases: { x: c1 }, jobs: [job({ logRequire: { x: 1 } })] }), [], 'cases queue level');
  eq(casesFindings('q', { jobs: [job({ logForbid: { x: 0 }, regexCases: { x: c1 } })] }), [], 'cases job level');
  eq(casesFindings('q', { jobs: [job({ apexLogRequire: { x: 1 } })] }).length, 1, 'cases apex');
  eq(casesFindings('q', { jobs: [job({ extraAsi: { logForbid: { x: 0 } } })] }).length, 1, 'cases extraAsi');
  eq(casesFindings('q', [job({})]), [], 'cases none needed');
  // shortcut-only: direct call, variable, variable also sent to DiagLine, other source, forbid
  const sl = shortcutLits(['ShortcutLog("save-guard: only here lot=" + id);\nstring a = "save-guard: built only n=" + n;\nShortcutLog(a);\nstring b = "save-guard: both ways n=" + n;\nShortcutLog(b); DiagLine(b);\nShortcutLog("save-guard: also diag x"); DiagLine("save-guard: " + z); }\nDiagLine("save-guard: also diag x");']);
  const sf = (re: string, n = 1) => shortcutFindings('q', { jobs: [job({ logRequire: { [re]: n } })] }, sl).length;
  eq(sf('^ts3fixes: save-guard: only here lot=\\d+'), 1, 'shortcut direct'); eq(sf('save-guard: built only n=[0-9]'), 1, 'shortcut variable');
  eq(sf('save-guard: both ways n='), 0, 'shortcut and DiagLine same variable'); eq(sf('save-guard: also diag x'), 0, 'shortcut with other source');
  eq(sf('save-guard: only here lot=', 0), 0, 'shortcut zero count'); eq(headOf('a \\(b\\) c\\d'), 'a (b) c', 'head');
  // real shapes: this repo's own queues must be clean of anchor findings that need a source we do not have here (smoke: audit() runs)
  eq(Array.isArray(audit({ moment: 'write', queues: [], repo: join(import.meta.dirname, '..', '..', '..'), base: 'master' })), true, 'audit runs');
  const bare = { name: 'q', path: 'q.json', json: { jobs: [job({ asi: 'tested', logRequire: { zzqx: 1 } })] } }, root = join(import.meta.dirname, '..', '..', '..');
  eq(audit({ moment: 'write', queues: [bare], repo: root, base: 'master', started: () => false }).map(f => f.rule), ['regex-cases'], 'cases on a new queue');
  eq(audit({ moment: 'write', queues: [bare], repo: root, base: 'master', started: () => true }), [], 'cases skipped on a started queue');
  console.log('regex-freshness self-check: PASS');
}

// ---- mutants (selftest: each must fail the self-check) ----
const MUTANTS: [string, string, string][] = [
  ['version: any version passes', 'if (m[1] !== pinned)', 'if (false)'],
  ['version: [.] form not normalised', ".replace(/\\[\\.\\]/g, '.')", ''],
  ['version: escaped dot not normalised', "re.replace(/\\\\\\./g, '.')", 're'],
  ['version: unregistered pin reported', 'if (!pinned) continue;', ''],
  ['anchor: prefixed tail ignored', 'if (w && tag && !lits.starts.has(w))', 'if (false)'],
  ['anchor: word that starts a line also flagged', '&& !lits.starts.has(w)', ''],
  ['anchor: logForbid skipped', "['logRequire', 'logForbid'] as const", "['logRequire'] as const"],
  ['anchor: diag literals not tails', "for (const s of diag) {", "for (const s of []) {"],
  ['anchor: diag literal also counted as a start', 'if (dset.has(s)) continue;', ''],
  ['anchor: bare literal counts as a start', ' && /^[\\w-]+[ :]/.test(s)', ''],
  ['anchor: DiagList not scanned', 'Diag(?:Line|List)', 'DiagLine'],
  ['anchor: tail tag not recorded', 'if (t && !tails.has(t)) tails.set(t, m[1]);', ''],
  ['shortcut: nothing reported', 'if (n && h.length >= 12 && best(l.only) && best(l.only) > best(l.other))', 'if (false)'],
  ['shortcut: other source ignored', '> best(l.other)', '> 0'],
  ['shortcut: variable calls ignored', 'if (built && m.index - built.index < 1000)', 'if (false)'],
  ['cases: queue-level cases ignored', 'const cases = { ...top, ...(j?.regexCases ?? {}) };', 'const cases = { ...(j?.regexCases ?? {}) };'],
  ['cases: empty noMatch accepted', '|| !c.noMatch.length', ''],
  ['cases: apex keys skipped', '...Object.keys(j?.apexLogRequire ?? {}), ...Object.keys(j?.apexLogForbid ?? {}),', ''],
  ['cases: started queues checked too', '...(ctx.started?.(q.name) ? [] : casesFindings(q.name, q.json))', '...casesFindings(q.name, q.json)'],
  ['cases: extraAsi keys skipped', "...Object.keys(j?.extraAsi?.logRequire ?? {}), ...Object.keys(j?.extraAsi?.logForbid ?? {})]", ']'],
];
function mutate(): void {
  const file = fileURLToPath(import.meta.url), text = readFileSync(file, 'utf8'), cut = text.indexOf('\n// ---- mutants'), head = text.slice(0, cut);
  const dir = mkdtempSync(join(tmpdir(), 'regexfresh-mut-')); let bad = 0;
  try {
    MUTANTS.forEach(([name, from, to], i) => {
      if (!head.includes(from)) { console.log(`MUTATION ${i + 1} NOT APPLIED (text moved): ${name}`); bad++; return; }
      const f = join(dir, `m${i + 1}.ts`);
      writeFileSync(f, head.replace(from, () => to) + "\nif (process.argv.includes('--self-check')) selfCheck();\n");
      writeFileSync(join(dir, 'types.ts'), 'export {};\n');
      let failed = false;
      try { execFileSync(process.execPath, [f, '--self-check'], { stdio: 'pipe', windowsHide: true }); } catch { failed = true; }
      if (!failed) { console.log(`mutation ${i + 1} (${name}): SURVIVED`); bad++; }
    });
  } finally { rmSync(dir, { recursive: true, force: true }); }
  if (bad) { console.log(`regex-freshness mutants: ${bad} not caught`); process.exit(1); }
  console.log(`regex-freshness mutants: ${MUTANTS.length} of ${MUTANTS.length} caught`);
}
if (import.meta.main) {
  if (process.argv.includes('--self-check')) selfCheck();
  else if (process.argv.includes('--mutate')) mutate();
  else console.log('regex-freshness: plugin of tools/harness/test-audit.ts; use --self-check or --mutate');
}
