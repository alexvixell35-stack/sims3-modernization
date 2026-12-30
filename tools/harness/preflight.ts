// Pre-run check of a queue against the builds it pins (2026-12-04: ~65% of the day's FAIL/hollow jobs were harness bugs: required
// log regexes written from source that no longer matched how the pinned build words the line, and builds pinned before a fix).
// Deterministic, no game, no model review:
//   a. log rules: every extraAsi.logRequire (atlas.log) and job logRequire (ts3native.log) regex must be able to match one line the
//      pinned binaries can write. Sources: the build's log-formats.json manifest when present (next to the asi), else the asi's
//      ASCII/UTF-8 strings (printf formats) and the pinned packages' managed #US strings (C# literals, "{0}" formats, concatenation
//      fragments). Regex and line language are intersected as NFAs (regex-intersect.ts). Required rule with no match = FAIL; one
//      that matches only by running its words through a %s / {n} value = WARN; forbid rule with no possible match = WARN (a
//      silent no-op) unless listed in preflightGone (queue or job: regexes of messages expected to be gone).
//      preflightExternal (queue or job): regexes of lines another module writes into the log (Apex Radiance); WARN not checkable, never FAIL.
//   b. pins: extraAsi.sha256 against the file, every modSet set.json files[].sha256 against the package; the asi's and the
//      package's build commits (version line "commit <sha>", Atlas >= 0.3.21+commit stamp) must agree.
//   c. atlasRequires (queue or job): Atlas commits the build must contain. Proof: the commit stamp in the asi / package /
//      manifest (git merge-base --is-ancestor in the Atlas repo), else commits named in the modSet set.json note; a build stamp
//      older than the commit's author date = FAIL; otherwise unproven = WARN.
// Exit 1 on FAIL. queue.ts (--dry-run and at start) and chain.ts (start, and before each queue it runs) call preflight().
//   node tools/harness/preflight.ts <queue.json> [--cwd <repo root>] [--all] [--json]
//   node tools/harness/preflight.ts --self-check
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { csFormatToRegex, escapeRe, isCsFormat, lineNfa, literalWords, minWildLetters, printfToRegex, ruleAnchor, ruleLetters, ruleNfa, rulePairs, ruleWords, Unsupported, WILD } from './regex-intersect.ts';
import { s3saImages } from '../extract-assemblies.ts';
import { agentDbProblem, isGateQueue, loadDb, packageTuning, type Build } from '../builds.ts';
import { rewindExeState } from './queue-rewind.ts';
import { EXE as REWIND_EXE } from './rewind-smoke.ts';
import { offlineFails } from './precheck.ts';
import { cleanGitEnv } from '../git-env.ts';

const HERE = import.meta.dirname, ROOT = resolve(HERE, '..', '..');
export type Level = 'OK' | 'WARN' | 'FAIL';
export type Row = { job: string; level: Level; what: string };
export const PREFLIGHT_EXIT = 4; // queue.ts exit code when preflight refuses the queue (chain.ts logs FAIL-preflight)

// ---- strings of a build ----
type Src = { file: string; kind: 'native' | 'managed'; strings: string[] };
const cache = new Map<string, Src>();
const sha = (f: string) => createHash('sha256').update(readFileSync(f)).digest('hex');
// printable runs (tab, 0x20-0x7E, UTF-8 bytes) of >= 4 chars, decoded as UTF-8 (ts3native / atlas write "§" as C2 A7)
export function nativeStrings(buf: Buffer): string[] {
  const out: string[] = []; let s = -1;
  for (let i = 0; i <= buf.length; i++) {
    const b = i < buf.length ? buf[i] : 0, ok = b === 9 || (b >= 0x20 && b !== 0x7f);
    if (ok && s < 0) s = i; else if (!ok && s >= 0) { if (i - s >= 4) out.push(buf.toString('utf8', s, i)); s = -1; }
  }
  return out;
}
// #US heap of a .NET image: every user string (C# literal; constants are folded by csc)
export function userStrings(img: Buffer): string[] {
  const pe = img.readUInt32LE(0x3c), nSec = img.readUInt16LE(pe + 6), opt = pe + 24, secs = opt + img.readUInt16LE(pe + 20);
  const off = (rva: number) => { for (let i = 0; i < nSec; i++) { const s = secs + i * 40, va = img.readUInt32LE(s + 12); if (rva >= va && rva < va + Math.max(img.readUInt32LE(s + 8), img.readUInt32LE(s + 16))) return rva - va + img.readUInt32LE(s + 20); } throw new Error(`rva 0x${rva.toString(16)} in no section`); };
  const md = off(img.readUInt32LE(off(img.readUInt32LE(opt + 96 + 14 * 8)) + 8));
  let p = md + 16 + img.readUInt32LE(md + 12) + 2; const n = img.readUInt16LE(p); p += 2;
  let us = 0, usLen = 0;
  for (let i = 0; i < n; i++) {
    const o = img.readUInt32LE(p), size = img.readUInt32LE(p + 4), e = img.indexOf(0, p + 8), name = img.toString('latin1', p + 8, e);
    if (name === '#US') { us = md + o; usLen = size; }
    p = p + 8 + ((e - (p + 8) + 4) & ~3);
  }
  const out: string[] = [];
  for (let q = us + 1; q < us + usLen;) {
    const b = img[q]; let len: number, hl: number;
    if (!(b & 0x80)) { len = b; hl = 1; } else if ((b & 0xc0) === 0x80) { len = ((b & 0x3f) << 8) | img[q + 1]; hl = 2; } else { len = ((b & 0x1f) << 24) | (img[q + 1] << 16) | (img[q + 2] << 8) | img[q + 3]; hl = 4; }
    if (!len) { q += hl; continue; }
    out.push(img.toString('utf16le', q + hl, q + hl + len - 1));
    q += hl + len;
  }
  return out;
}
// unguarded on purpose: every caller reads a pinned build, unreadable must fail (node's message names the file)
function source(file: string, kind: 'native' | 'managed'): Src {
  const st = statSync(file), k = `${kind}:${file}:${st.size}:${st.mtimeMs}`; let s = cache.get(k);
  if (!s) {
    // managed lines reach atlas.log through IcAtlasLog, which writes every char outside 0x20-0x7E as '_'
    const strings = kind === 'native' ? nativeStrings(readFileSync(file)) : s3saImages(file).flatMap(i => i.img ? userStrings(i.img) : []).map(x => x.replace(/[^\x20-\x7e]/g, '_'));
    cache.set(k, s = { file, kind, strings });
  }
  return s;
}

// ---- line languages ----
// a format line: native = any prefix (module tag) + the printf format; managed = a String.Format string with any prefix/suffix
type Cand = { text: string; lineRe: string; managed: boolean };
function candidates(srcs: Src[], manifest: Manifest | null): Cand[] {
  if (manifest) return manifest.formats.map(f => {
    const body = f.kind === 'printf' || !f.kind ? printfToRegex(f.format) : isCsFormat(f.format) ? csFormatToRegex(f.format) : escapeRe(f.format);
    // mutant: ["manifest regex ignored", "lineRe: f.regex ?? (f.prefix", "lineRe: (f.prefix"]
    // a manifest regex is the whole line, anchored, and starts with the prefix itself: with the prefix in front again it matched no line
    return { text: f.format, lineRe: f.regex ?? (f.prefix ? escapeRe(f.prefix) : WILD + '*') + body, managed: !!f.partial || f.kind === 'concat' };
  });
  return srcs.flatMap(s => s.strings.map(t => s.kind === 'native' ? { text: t, lineRe: WILD + '*' + printfToRegex(t), managed: false }
    : { text: t, lineRe: isCsFormat(t) ? csFormatToRegex(t) : escapeRe(t), managed: true }));
}
// one NFA per build string: every rule whose words it holds asks again (a settings read-back queue has hundreds of rules)
const lineNfas = new WeakMap<Cand, ReturnType<typeof lineNfa>>();
const nfaOf = (c: Cand) => lineNfas.get(c) ?? lineNfas.set(c, lineNfa(c.lineRe)).get(c)!;
const hasWord = (t: string, words: string[]) => !words.length || words.some(w => t.includes(w));
// value between concatenated managed fragments: a short token (number, name, id); WILD-marked so strict search never lets it
// stand for a word the fragments spell out
const VALUE = `${WILD}*`;
const COVER = 0.6, COVER_FAIL = 0.75; // share of the rule's letters a match may take from values ("none", a path, a set name): above COVER = WARN, above COVER_FAIL = FAIL
type Verdict = 'strict' | 'loose' | 'none' | 'unsupported';
const texts = new WeakMap<Cand[], string>(), textOf = (c: Cand[]) => { let t = texts.get(c); if (t === undefined) texts.set(c, t = c.map(x => x.text).join('\n')); return t; };
// relaxed: concatenation without the one-string anchor gate (a line joined at run time from pieces, "p1: RESULT " + "PASS drop " + n);
// used only to lower a FAIL to WARN, never to pass a rule
// Mutants (node tools/harness/run-mutants.ts tools/harness/preflight.ts):
// mutant: ["over-budget joined search passes without the pieces","if (r.v !== 'none' && pieceCover(re, bin) >= PIECE_COVER) return","if (r.v !== 'none') return"]
// mutant: ["over-budget joined search is a no-match","if (r.v !== 'none' && pieceCover","if ((r.v === 'strict' || r.v === 'loose') && pieceCover"]
// mutant: ["a word in no build string passes","if (gone.some(w => /^[a-z]+$/.test(w))) return { v: 'none'","if (false) return { v: 'none'"]
// mutant: ["a match through values only is strict","return best <= COVER * total ? { v: 'strict' }","return best <= total ? { v: 'strict' }"]
// Prefilter for the joined search (a settings read-back rule pulls thousands of pieces in through "on"): the few strings that
// hold most of the rule's words, per word, plus the letterless glue. Fewer pieces can only raise the cover, so a strict result
// on them is strict on the whole pool; anything else runs the full search, so no verdict depends on the choice made here.
const SEEDS = 4;
export function seedFrags(words: string[], pool: Cand[], cands: Cand[]): Cand[] {
  const held = new Map(pool.filter(c => c.managed).map(c => [c, words.filter(w => c.text.includes(w)).length]));
  const rank = [...held.keys()].sort((a, b) => held.get(b)! - held.get(a)! || a.text.length - b.text.length);
  const out = new Set(cands.filter(c => c.managed && c.text.length <= 3 && !/[A-Za-z]/.test(c.text)));
  for (const w of words) { let n = 0; for (const c of rank) if (c.text.includes(w)) { out.add(c); if (++n === SEEDS) break; } }
  return [...out];
}
const joined = (frags: Cand[]) => lineNfa(`(?:${[...new Set(frags.map(c => `(?:${c.lineRe})`)), VALUE].join('|')})*`);
export function matchRule(re: string, cands: Cand[], relaxed = false, budget?: number, prefilter = true): { v: Verdict; why?: string } {
  let r; try { r = ruleNfa(re); } catch (e) { return { v: 'unsupported', why: (e as Error).message }; }
  const words = ruleWords(re), pool = cands.filter(c => hasWord(c.text, words));
  // a lower-case rule word that no string of the build holds was removed or reworded ("Rd registry census"); CamelCase and
  // upper-case words may be runtime values (set, world, type names) and only lower the verdict to loose below
  const all = textOf(cands), gone = words.filter(w => !all.includes(w));
  if (gone.some(w => /^[a-z]+$/.test(w))) return { v: 'none', why: `no build string holds "${gone.filter(w => /^[a-z]+$/.test(w)).join('", "')}"` };
  // Coverage: the fewest rule-literal letters a common line must take from %s / {n} values (minWildLetters). A generic
  // "atlas:rebase %s" logger can spell any line; a real format spells most of the rule itself. The module tag in front
  // ("atlas:rebase ", written by the module's logger, not the format) is not counted.
  const tagLetters = (/^\^?(\w+:[\w-]+) /.exec(re)?.[1].match(/[A-Za-z]/g) ?? []).length;
  const total = Math.max(1, ruleLetters(re) - tagLetters);
  // managed concatenation: fragments in any order can spell nearly anything, so the rule's longest run of literal words must
  // sit inside one managed string.
  const anchor = ruleAnchor(re), mayJoin = relaxed || !anchor || cands.some(c => c.managed && c.text.includes(anchor));
  if (prefilter && mayJoin) {
    const seed = seedFrags(words, pool, cands);
    // mutant: ["a loose seed result ends the search","if (k - tagLetters <= COVER * total) return { v: 'strict' };","if (k < Infinity) return { v: 'strict' };"]
    if (seed.length) try {
      const k = minWildLetters(r, joined(seed), null, budget);
      if (k - tagLetters <= COVER * total) return { v: 'strict' };
    } catch (e) { if (!(e instanceof Unsupported)) throw e; }   // the full search decides
  }
  let best = Infinity;
  try {
    for (const c of pool.filter(c => !c.managed || isCsFormat(c.text))) {
      const k = minWildLetters(r, nfaOf(c), null, budget); if (k < Infinity) best = Math.min(best, Math.max(0, k - tagLetters));
      if (best === 0) break;
    }
    // managed concatenation: (fragment | value)*, fragments = pool strings plus short glue (", ", ")", " ").
    const frags = [...pool, ...cands.filter(c => c.managed && c.text.length <= 3)].filter(c => c.managed);
    if (best > 0 && frags.length && mayJoin) {
      const k = minWildLetters(r, joined(frags), null, budget); if (k < Infinity) best = Math.min(best, Math.max(0, k - tagLetters));   // the module tag comes from the logger here too
    }
  } catch (e) { if (e instanceof Unsupported) return { v: 'unsupported', why: e.message }; throw e; }
  if (process.env.PREFLIGHT_DEBUG) console.error(`cover ${best}/${total} /${re}/`);
  const why = `${best} of ${total} rule letters only from %s/{n} values`;
  return best <= COVER * total ? { v: 'strict' } : best <= COVER_FAIL * total ? { v: 'loose', why } : { v: 'none', why: best < Infinity ? why : undefined };
}

// ---- required rule verdict ----
// strict = OK; a %s/{n}-only match = WARN. No match in the line formats: a line built at run time (a manifest `partial` format, or
// managed pieces joined in code: "p1: RESULT " + r, "Fog tile " + name + ": stage " + StageName(s)) cannot be checked = WARN,
// but only when every lower-case rule word is in the build's own strings; a word no string holds ("Rd registry census") = FAIL.
export type Partial = { where: string; segs: unknown[] };
export function requireLevel(re: string, cands: Cand[], bin: Cand[], partials: Partial[] = [], lf: LF | null = null, relaxedBudget?: number): { level: Level; why: string } {
  const m = matchRule(re, cands);
  if (m.v === 'strict') return { level: 'OK', why: '' };
  if (m.v === 'loose') return { level: 'WARN', why: 'matches only through a %s/{n} value (moved or reworded string?)' };
  if (m.v === 'unsupported') return { level: 'WARN', why: `not checked (${m.why})` };
  const fail = { level: 'FAIL' as Level, why: `matches no format in the pinned build${m.why ? ` (${m.why})` : ''}` };
  const r = matchRule(re, bin, true, relaxedBudget);
  if (process.env.PREFLIGHT_DEBUG) console.error(`relaxed ${r.v} (${r.why ?? ''}) /${re}/`);
  if (r.v === 'none' && r.why?.startsWith('no build string')) return { ...fail, why: `matches no format in the pinned build (${r.why})` };
  const p = lf ? partials.find(x => { try { return lf.ruleMatches(re, x.segs); } catch { return false; } }) : undefined;
  if (p) return { level: 'WARN', why: `matches only a run-time-built (partial) format ${p.where}: not checkable` };
  // relaxed search over budget (a long line of many joined pieces, "far repro check: " + r) is not a "no match": the pieces decide alone
  if (r.v !== 'none' && pieceCover(re, bin) >= PIECE_COVER) return { level: 'WARN', why: r.v === 'unsupported' ? `matches no whole format; pieces the build joins at run time hold it, the joined search was not run (${r.why}): not checkable` : 'matches no whole format, only string pieces the build joins at run time: not checkable' };
  return fail;
}
// share of the rule's adjacent word pairs a joined line explains: one build string holds the pair as written ("PASS drop"), or the
// pair sits on a join: a build string that is a piece of the rule's own text ends at the first word and another starts at the
// second, one of them 2+ words ("atlas:save bracket SaveGame " + "ok"; "p1: RESULT " + "PASS drop "). Generic one-word fragments
// ("registry ", "census", "types") can spell a dead line word by word but explain few pairs ("Rd registry census: N root types
// with positions": 1 of 8). Fog tile x,z: stage general = 1 of 2 ("Fog tile" held; ": stage " + "general" both one word).
const PIECE_COVER = 0.5;
const WORD = /[A-Za-z0-9]*[A-Za-z][A-Za-z0-9]*/g, nWords = (s: string) => (s.match(WORD) ?? []).length;
const textSets = new WeakMap<Cand[], string[]>();
// offsets in run where piece s occurs with its last word ending at a (end) or its first word starting at b (start)
function pieceAt(run: string, s: string, at: number, end: boolean): boolean {
  const ws = [...s.matchAll(WORD)]; if (!ws.length) return false;
  const off = end ? ws[ws.length - 1].index + ws[ws.length - 1][0].length : ws[0].index;
  const i = at - off; return i >= 0 && run.startsWith(s, i);
}
export function pieceCover(re: string, bin: Cand[]): number {
  const pairs = rulePairs(re);
  if (!pairs.length) return 1;
  let texts = textSets.get(bin); if (!texts) textSets.set(bin, texts = [...new Set(bin.map(c => c.text))].filter(t => /[A-Za-z]/.test(t)));
  const all = textOf(bin), byRun = new Map<string, string[]>();
  const ok = pairs.filter(p => {
    if (all.includes(p.text)) return true;
    let ps = byRun.get(p.run); if (!ps) byRun.set(p.run, ps = texts!.filter(t => p.run.includes(t)));
    const l = ps.filter(s => pieceAt(p.run, s, p.a, true)), r = ps.filter(s => pieceAt(p.run, s, p.b, false));
    return l.length > 0 && r.length > 0 && [...l, ...r].some(s => nWords(s) >= 2);
  });
  if (process.env.PREFLIGHT_DEBUG) console.error(`pieces ${ok.length}/${pairs.length} /${re}/ missing ${pairs.filter(p => !ok.includes(p)).map(p => JSON.stringify(p.text)).join(' ')}`);
  return ok.length / pairs.length;
}

// ---- Atlas manifest matcher: boundless-atlas tools/log-formats.ts (ruleMatches, segsOf), reused, not re-implemented ----
type LF = { ruleMatches(rule: string, segs: unknown[]): boolean; segsOf(e: unknown): unknown[] };
const lfCache = new Map<string, LF | null>();
export function atlasMatcher(repo: string, ref?: string): LF | null {
  const k = `${repo}|${ref ?? ''}`; if (lfCache.has(k)) return lfCache.get(k)!;
  let mod: LF | null = null;
  try {
    // the working-tree copy, else the file at the manifest's commit / origin/main (an older checkout); copied as .mts so Node
    // loads it as ESM without a package.json
    const wt = join(repo, 'tools', 'log-formats.ts');
    let src = existsSync(wt) ? readFileSync(wt, 'utf8') : null;
    for (const r of [ref, 'origin/main', 'main']) if (!src && r) src = git(repo, ['show', `${r}:tools/log-formats.ts`]);
    if (src && /export function ruleMatches/.test(src)) {
      const f = join(tmpdir(), `preflight-log-formats-${createHash('sha256').update(src).digest('hex').slice(0, 12)}.mts`);
      if (!existsSync(f)) writeFileSync(f, src);
      mod = createRequire(import.meta.url)(f);
    }
  } catch { mod = null; }
  lfCache.set(k, mod); return mod;
}

// ---- manifest (boundless-atlas docs/handoff/log-formats-manifest-1204.md): log-formats.json next to atlas.asi ----
type Manifest = { commit?: string; built?: string; formats: { id?: string; file?: string; kind?: string; prefix?: string; format: string; regex?: string; partial?: boolean }[] };
function readManifest(asi: string): Manifest | null {
  const f = join(dirname(asi), 'log-formats.json');
  if (!existsSync(f)) return null;
  const m = JSON.parse(readFileSync(f, 'utf8'));
  if (!Array.isArray(m?.formats)) throw new Error(`${f}: no formats list`);
  return m;
}

// ---- commits ----
const COMMIT_RE = /\bcommit ([0-9a-f]{7,40})([-+]dirty)?\b/;
export const buildCommit = (strings: string[], first: RegExp) => { for (const s of strings) if (first.test(s)) { const m = COMMIT_RE.exec(s); if (m) return { sha: m[1], dirty: !!m[2] }; } return null; };
// "built Dec  4 2026 21:21:20" (__DATE__ __TIME__, local time of the build machine)
export const buildStamp = (strings: string[]) => { for (const s of strings) { const m = /^atlas \d+\.\d+\.\d+ .*built (\w{3} [ \d]\d \d{4}) (\d\d:\d\d:\d\d)/.exec(s); if (m) { const t = Date.parse(`${m[1].replace(/\s+/g, ' ')} ${m[2]}`); if (!isNaN(t)) return t; } } return null; };
function git(repo: string, args: string[]): string | null { try { return execFileSync('git', ['-C', repo, ...args], { windowsHide: true, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'], timeout: 20000 }).trim(); } catch { return null; } }
const isAncestor = (repo: string, a: string, b: string) => { try { execFileSync('git', ['-C', repo, 'merge-base', '--is-ancestor', a, b], { windowsHide: true, stdio: 'ignore', timeout: 20000 }); return true; } catch { return false; } };

// ---- paths ----
const mainRoot = (() => { const c = git(ROOT, ['rev-parse', '--path-format=absolute', '--git-common-dir']); return c ? dirname(c) : ROOT; })();
const repoOf = (f: string) => { for (let d = dirname(resolve(f)); ; d = dirname(d)) { if (existsSync(join(d, '.git'))) return d; if (dirname(d) === d) return ROOT; } };
const pathIn = (root: string, p: string) => { const a = resolve(root, p); if (existsSync(a) || !/^game-copy[\\/]/.test(p)) return a; const b = resolve(mainRoot, p); return existsSync(b) ? b : a; };
export const atlasRepo = () => process.env.ATLAS_REPO ?? resolve(mainRoot, '..', 'boundless-atlas');

const PIN_PATH_KEYS = ['asi', 'iniBase', 'fixesPackage', 'agentPackage', 'd3d9Dll', 'defaultIni', 'optionsIni', 's3ppIni'];
export type Opts = { cwd?: string; atlasRepo?: string; rewindExe?: boolean | 'stale'; db?: Build[] };
// a queue that rewinds (top.rewind not off, or a rewindGames job) with a missing or stale rewind-spike.exe: its snapshots refuse (chain c12 12-06)
export function rewindExeRow(q: any, jobs: any[], exe: boolean | 'stale'): Row | null {
  const used = (q.rewind && q.rewind !== 'off') || jobs.some(j => j.run?.rewindGames);
  return used && exe !== true ? { job: '(queue)', level: 'FAIL', what: `rewind-spike.exe ${exe === 'stale' ? 'older than its sources or built from other sources' : 'missing'}: run tools\harness\rewind\build.cmd` } : null;
}
// docs/370 §145 (Rodney 12-08): diagnostics that cost per page-in run in correctness queues only; a queue that measures ms (profile timing
// jobs, M0 / pagein-cost / timing queues, the -pc ts3fixes arm) refuses with one on
export const TIMING_OFF = ['kCloudedBornIdentity'];
export const measuresMs = (queueFile: string, j: any): boolean => (!!j.run?.profile && j.noiseCheck !== false) || j.measuresMs === true
  || /pagein-cost|(^|[-_])m0([-_.]|$)|timing/i.test(basename(queueFile)) || /-pc$/.test(String(j.fixesPackage ?? ''));
export function timingDiagProblem(timing: boolean, tuning: Record<string, unknown>): string | null {
  const on = TIMING_OFF.filter(k => tuning[k] === true || String(tuning[k]).toLowerCase() === 'true');
  return timing && on.length ? `timing queue with diagnostic ${on.join(', ')} on (docs/370 §145: correctness queues only)` : null;
}
// ts3fixes and ts3native must be of one pair (NativeGate.cs kPairMark, unseen.cpp code 40). Two files older than the mark: the asi
// must know every op ts3fixes' own commit has. shortcut: two unmarked files not in builds.json cannot be told apart, gone once no queue pins one
export type PairSide = { pair: string | null; ops: number[] | null; lineage?: string };
export function pairProblem(asi: PairSide, fixes: PairSide): string | null {
  if (asi.pair || fixes.pair) return asi.pair === fixes.pair ? null : `ts3fixes is pair ${fixes.pair ?? 'older than 2'}, ts3native is pair ${asi.pair ?? 'older than 2'}`;
  if (asi.ops && fixes.ops) { const gone = fixes.ops.filter(n => !asi.ops!.includes(n)); return gone.length ? `ts3native does not know op ${gone.join(', ')} of the ts3fixes build` : null; }
  return asi.lineage && fixes.lineage && asi.lineage !== fixes.lineage ? `lineage ${fixes.lineage} (ts3fixes) and ${asi.lineage} (ts3native), ops not readable` : null;
}
const pairSides = new Map<string, PairSide>();
function pairSide(file: string, kind: 'native' | 'managed', db: Build[]): PairSide {
  const got = pairSides.get(file); if (got) return got;
  let pair: string | null = null, ops: number[] | null = null;
  try { pair = source(file, kind).strings.map(s => /ts3n-pair=(\d+)/.exec(s)?.[1]).find(Boolean) ?? null; } catch { /* no strings: unmarked */ }
  const h = sha(file), b = db.find(x => x.sha256 === h) as any, commit = /^[0-9a-f]{7,40}/.exec(String(b?.commit ?? ''))?.[0];
  if (!pair && commit) try {
    const s = execFileSync('git', ['-C', import.meta.dirname, 'show', `${commit}:./../../native/ts3native/clouded-carry.inl`], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'], windowsHide: true });
    ops = [...new Set([...s.matchAll(/\bop == (\d+)/g)].map(m => +m[1]))];
  } catch { /* commit not here */ }
  const side = { pair, ops, lineage: b?.lineage }; pairSides.set(file, side); return side;
}
const tuningOf = new Map<string, Record<string, unknown> | null>();
const requireLevelRaw = requireLevel, matchRuleRaw = matchRule;
const candCache = new Map<string, [Cand[], Cand[] | null]>(), verdicts = new Map<string, Map<string, any>>(); // per process: pins are files on disk
export function preflight(queueFile: string, o: Opts = {}): Row[] {
  const q = JSON.parse(readFileSync(queueFile, 'utf8')), jobs: any[] = Array.isArray(q) ? q : q.jobs, top = Array.isArray(q) ? {} : q;
  const root = o.cwd ?? repoOf(queueFile), repo = o.atlasRepo ?? atlasRepo(), rows: Row[] = [];
  const rw = rewindExeRow(top, jobs, o.rewindExe ?? rewindExeState(REWIND_EXE)); if (rw) rows.push(rw);
  for (const j of jobs) {
    const add = (level: Level, what: string) => rows.push({ job: j.id, level, what });
    const gone: string[] = [...(top.preflightGone ?? []), ...(j.preflightGone ?? [])], ext: string[] = [...(top.preflightExternal ?? []), ...(j.preflightExternal ?? [])];
    // a2. every pinned file reachable from the queue's cwd (or, for game-copy/, from the main checkout: queue.ts relinks the junction at start)
    for (const k of PIN_PATH_KEYS) { const v = j[k] ?? (k === 'agentPackage' ? top.agentPackage : undefined); if (typeof v === 'string' && v && !(k === 'asi' && (v === 'tested' || (v === 'none' && (j.ourMods === false || top.vanilla === true)))) && !existsSync(pathIn(root, v))) add('FAIL', `pin: ${k} ${v} not reachable from ${root}`); }
    // a2b. docs/400 needs: a world fact the repo already knows refutes the job (WARN: queue.ts runs the job as N/A HOLLOW-PRE, the queue goes on)
    try { for (const f of offlineFails(j)) add('WARN', f); } catch (e) { add('WARN', `needs: ${(e as Error).message}`); }
    // a3. agentPackage against builds.json: the same refusal queue.ts's installAgent makes at the job (2026-12-06: dry-run passed, the job refused)
    { const ap = j.agentPackage ?? top.agentPackage;
      if (typeof ap === 'string' && ap && existsSync(pathIn(root, ap))) { const dbp = agentDbProblem(o.db ?? loadDb(), ap, createHash('sha256').update(readFileSync(pathIn(root, ap))).digest('hex'), isGateQueue(queueFile, top)); if (dbp.refuse) add('FAIL', `pin: agentPackage ${ap} ${dbp.text}`); } }
    // a4. §145: no per-page-in diagnostic in a queue that measures ms
    { const fp = j.fixesPackage;
      if (typeof fp === 'string' && fp && existsSync(pathIn(root, fp))) {
        const pp = pathIn(root, fp); if (!tuningOf.has(pp)) { try { tuningOf.set(pp, packageTuning(readFileSync(pp)).tuning); } catch { tuningOf.set(pp, null); } }
        const t = tuningOf.get(pp), p = t ? timingDiagProblem(measuresMs(queueFile, j), t) : null; if (p) add('FAIL', `pin: fixesPackage ${fp}: ${p}`); } }
    // a5. one pair number on both sides
    { const [ap, fp] = [j.asi, j.fixesPackage].map(p => typeof p === 'string' && p && p !== 'tested' && p !== 'none' && existsSync(pathIn(root, p)) ? pathIn(root, p) : null);
      if (ap && fp) { const db = o.db ?? loadDb(), p = pairProblem(pairSide(ap, 'native', db), pairSide(fp, 'managed', db)); // pairMismatch: the job's reason for testing what a mixed pair does in game
        const meant = !!j.pairMismatch && !!j.run?.repro?.startsWith('pair-mismatch-'); // intended only in the pair-mismatch repros, never a release job
        if (p) add(meant ? 'WARN' : 'FAIL', `pin: asi ${j.asi} and fixesPackage ${j.fixesPackage} do not match: ${p}${meant ? ' (pairMismatch: intended)' : j.pairMismatch ? ' (pairMismatch is for pair-mismatch- repros only)' : ''}`); } }
    // b. pins
    let atlasSrcs: Src[] = [], manifest: Manifest | null = null, asiStrings: string[] = [], pkgStrings: string[] = [];
    if (j.extraAsi?.asi) {
      const asi = pathIn(root, j.extraAsi.asi);
      if (!existsSync(asi)) add('FAIL', `pin: extraAsi ${j.extraAsi.asi} missing`);
      else {
        const h = sha(asi);
        if (j.extraAsi.sha256 && h !== j.extraAsi.sha256.toLowerCase()) add('FAIL', `pin: extraAsi ${j.extraAsi.asi} sha256 ${h.slice(0, 8)}, queue pins ${j.extraAsi.sha256.slice(0, 8)}`);
        else add('OK', `pin: extraAsi sha256 ${h.slice(0, 8)}${j.extraAsi.sha256 ? '' : ' (no pin in the queue)'}`);
        atlasSrcs.push(source(asi, 'native')); asiStrings = atlasSrcs[0].strings;
        try { manifest = readManifest(asi); } catch (e) { add('WARN', `manifest: ${(e as Error).message}`); }
      }
    }
    let setNote = '';
    if (j.modSet) {
      const dir = pathIn(root, j.modSet), sj = join(dir, 'set.json');
      if (!existsSync(sj)) add('FAIL', `pin: ${j.modSet}/set.json missing`);
      else {
        const s = JSON.parse(readFileSync(sj, 'utf8')); setNote = String(s.note ?? '');
        for (const f of s.files ?? []) {
          const p = join(dir, f.file);
          if (!existsSync(p)) { add('FAIL', `pin: ${j.modSet}/${f.file} missing`); continue; }
          const h = sha(p);
          if (f.sha256 && h !== String(f.sha256).toLowerCase()) add('FAIL', `pin: ${f.file} sha256 ${h.slice(0, 8)}, set.json pins ${String(f.sha256).slice(0, 8)}`);
          if (/\.package$/i.test(f.file) && (f.mod === 'atlas' || /atlas/i.test(f.file))) { const src = source(p, 'managed'); atlasSrcs.push(src); pkgStrings.push(...src.strings); }
        }
      }
    }
    // a. log rules
    const ruleSets: { log: string; req: Record<string, number>; forb: Record<string, number>; srcs: Src[]; manifest: Manifest | null }[] = [];
    if (j.extraAsi && atlasSrcs.length) ruleSets.push({ log: 'atlas.log', req: j.extraAsi.logRequire ?? {}, forb: j.extraAsi.logForbid ?? {}, srcs: atlasSrcs, manifest });
    if (j.logRequire || j.logForbid) {
      const ps = [j.asi, j.fixesPackage, j.agentPackage ?? top.agentPackage].filter((p: any) => typeof p === 'string' && p !== 'tested').map((p: string) => pathIn(root, p));
      const srcs = ps.filter(existsSync).map(p => source(p, /\.asi/i.test(basename(p)) ? 'native' : 'managed'));
      if (srcs.some(s => s.kind === 'native')) ruleSets.push({ log: 'ts3native.log', req: j.logRequire ?? {}, forb: j.logForbid ?? {}, srcs, manifest: null });
      else add('WARN', 'ts3native.log rules not checked (asi "tested" or missing)');
    }
    for (const rs of ruleSets) {
      // jobs pinning the same build share candidates and verdicts: 25 jobs x ~75 rules took >5 min, ~140 distinct rules ~30 s
      const ck = `${rs.log}|${rs.srcs.map(s => s.file).join('|')}`, memo = (verdicts.get(ck) ?? verdicts.set(ck, new Map()).get(ck))!;
      const cc = candCache.get(ck) ?? (candCache.set(ck, [candidates(rs.srcs, rs.manifest), rs.manifest ? candidates(rs.srcs, null) : null]).get(ck))!;
      const cands = cc[0], bin = cc[1] ?? cands;
      const requireLevel = (re: string, ...a: [Cand[], Cand[], Partial[], LF | null]) => memo.get('r' + re) ?? (memo.set('r' + re, requireLevelRaw(re, ...a)).get('r' + re));
      const matchRule = (re: string, c: Cand[]) => memo.get('m' + re) ?? (memo.set('m' + re, matchRuleRaw(re, c)).get('m' + re));
      const lf = rs.manifest?.formats.some(f => f.partial) ? (atlasMatcher(repo, rs.manifest.commit?.replace(/[-+]dirty$/, '')) ?? atlasMatcher(atlasRepo())) : null;
      const partials: Partial[] = lf ? rs.manifest!.formats.filter(f => f.partial).map(f => ({ where: `${f.file ?? '?'}:${(f as any).line ?? '?'}`, segs: lf.segsOf(f) })) : [];
      for (const [re, min] of Object.entries(rs.req)) {
        if (min <= 0) continue;
        if (ext.includes(re)) { add('WARN', `${rs.log} require /${re}/ is written by another module: not checkable`); continue; }
        const v = requireLevel(re, cands, bin, partials, lf);
        add(v.level, `${rs.log} require /${re}/${v.why ? ' ' + v.why : ''}`);
      }
      for (const re of Object.keys(rs.forb)) {
        if (ext.includes(re)) { add('WARN', `${rs.log} forbid /${re}/ is written by another module: not checkable`); continue; }
        const m = matchRule(re, cands), joined = m.v === 'none' && /run-time|joins at run time/.test(requireLevel(re, cands, bin, partials, lf).why);
        if (joined) add('OK', `${rs.log} forbid /${re}/ (can match a run-time-built line)`);
        else if (m.v !== 'strict' && m.v !== 'unsupported' && !gone.includes(re)) add('WARN', `${rs.log} forbid /${re}/ ${m.v === 'none' ? 'matches no format in the build' : 'matches only through a %s/{n} value'}: likely a silent no-op (preflightGone lists expected ones)`);
        else if (m.v === 'unsupported') add('WARN', `${rs.log} forbid /${re}/ not checked (${m.why})`);
        else add('OK', `${rs.log} forbid /${re}/`);
      }
    }
    // b. asi and package built from the same commit
    const asiC = buildCommit(asiStrings, /^atlas \d+\.\d+/), pkgC = buildCommit(pkgStrings, /^atlas:script pkg=/), manC = manifest?.commit ? { sha: manifest.commit.replace(/[-+]dirty$/, ''), dirty: /[-+]dirty$/.test(manifest.commit) } : null;
    if (asiC && pkgC && !(asiC.sha.startsWith(pkgC.sha) || pkgC.sha.startsWith(asiC.sha))) add('FAIL', `pin: atlas.asi commit ${asiC.sha} but atlas.package commit ${pkgC.sha}`);
    for (const [w, c] of [['atlas.asi', asiC], ['atlas.package', pkgC]] as const) if (c?.dirty) add('WARN', `pin: ${w} built from a dirty tree (${c.sha}-dirty)`);
    // c. required commits
    const req: string[] = [...(top.atlasRequires ?? []), ...(j.atlasRequires ?? [])];
    if (req.length) {
      const stamped = [asiC, pkgC, manC].filter(Boolean).map(c => c!.sha), noted = [...new Set(setNote.match(/\b[0-9a-f]{7,40}\b/g) ?? [])], stamp = buildStamp(asiStrings);
      for (const r of req) {
        if (git(repo, ['cat-file', '-e', `${r}^{commit}`]) === null) { add('WARN', `atlasRequires ${r}: not in ${repo} (git fetch?)`); continue; }
        if (stamped.length) { const bad = stamped.filter(s => !isAncestor(repo, r, s)); add(bad.length ? 'FAIL' : 'OK', `atlasRequires ${r}: ${bad.length ? `NOT in the build commit ${bad.join(', ')}` : `in the build commit ${stamped[0]}`}`); continue; }
        const via = noted.find(n => isAncestor(repo, r, n));
        if (via) { add('OK', `atlasRequires ${r}: in ${via} (set.json note; build has no commit stamp)`); continue; }
        const at = Number(git(repo, ['log', '-1', '--format=%at', r])) * 1000;
        if (stamp && at && at > stamp) add('FAIL', `atlasRequires ${r}: authored ${new Date(at).toISOString()} after the asi build stamp ${new Date(stamp).toISOString()}`);
        else add('WARN', `atlasRequires ${r}: not provable (no commit stamp, set.json note names ${noted.join(', ') || 'no commit'})`);
      }
    }
  }
  return rows;
}

export function report(rows: Row[], all = false): string[] {
  const out: string[] = [], jobs = [...new Set(rows.map(r => r.job))];
  for (const j of jobs) {
    const rs = rows.filter(r => r.job === j), n = (l: Level) => rs.filter(r => r.level === l).length;
    out.push(`${j}: ${n('FAIL') ? 'FAIL' : n('WARN') ? 'WARN' : 'OK'} (${n('OK')} ok, ${n('WARN')} warn, ${n('FAIL')} fail)`);
    for (const r of rs) if (all || r.level !== 'OK') out.push(`  ${r.level.padEnd(4)} ${r.what}`);
  }
  return out;
}
export const failed = (rows: Row[]) => rows.some(r => r.level === 'FAIL');

// ---- self-check: fixtures for a stale regex, a moved string, a wrong sha, a missing commit, a forbid with no match ----
function selfCheck() {
  cleanGitEnv();
  // §145: identity diag on = FAIL only in a queue that measures ms
  assert.ok(measuresMs('q/clouded-pagein-cost-1207-clouded-1207r1f.json', {}) && measuresMs('q/x.json', { fixesPackage: 'game-copy/ts3fixes.package.clouded-1207r1f-pc' }) && measuresMs('x.json', { run: { profile: '10m' } }));
  assert.ok(measuresMs('q/chain-m0.json', {}) && !measuresMs('q/clouded-bornscript-save-1207-clouded-1207r1f.json', { fixesPackage: 'game-copy/ts3fixes.package.clouded-1207r1f' }) && !measuresMs('x.json', { run: { profile: '10m' }, noiseCheck: false }));
  assert.ok(!measuresMs('q/clouded-pcgate-1207.json', { fixesPackage: 'game-copy/ts3fixes.package.x-pcx' }) && !measuresMs('q/m0re.json', {}), 'pc / m0 only as whole tokens');
  assert.match(timingDiagProblem(true, { kCloudedBornIdentity: true })!, /kCloudedBornIdentity on/); assert.equal(timingDiagProblem(false, { kCloudedBornIdentity: true }), null);
  assert.equal(timingDiagProblem(true, { kCloudedBornIdentity: false }), null); assert.equal(timingDiagProblem(true, {}), null); assert.ok(timingDiagProblem(true, { kCloudedBornIdentity: 'True' }));
  assert.equal(rewindExeRow({ rewind: 'auto' }, [], 'stale')?.level, 'FAIL'); assert.equal(rewindExeRow({}, [{ run: { rewindGames: {} } }], false)?.level, 'FAIL');
  assert.equal(rewindExeRow({ rewind: 'auto' }, [], true), null); assert.equal(rewindExeRow({}, [{}], 'stale'), null); assert.equal(rewindExeRow({ rewind: 'off' }, [], false), null);
  const d = mkdtempSync(join(tmpdir(), 'preflight-'));
  try {
    const asiBytes = Buffer.concat([Buffer.from([0, 1, 2]), Buffer.from('atlas 0.3.21 p1=%d built Dec  4 2026 10:00:00, %s link stamp 0x%08X, commit abc1234\0', 'latin1'),
      Buffer.from('atlas:rebase self-check: %s (%d checks, %d failed)\0x\0save bracket: SaveGame %s, travel start ok\0', 'latin1'),
      Buffer.from('precheck slide: dropped column items %d (parked objects\' items %d), unmapped holders %d%s%s\0', 'latin1'),
      Buffer.from('G map sites %d/%d\0Strip \xc2\xa78.8 ok\0', 'latin1')]);
    assert.ok(nativeStrings(asiBytes).includes('Strip §8.8 ok'), 'UTF-8 string');
    // Atlas PR #74 stamps: "+dirty" (and the older "-dirty"), none on older builds
    assert.deepEqual(buildCommit(['atlas:script pkg=3919ffa6 (script half loadA-5), commit 32596e6+dirty'], /^atlas:script pkg=/), { sha: '32596e6', dirty: true });
    assert.deepEqual(buildCommit(['atlas 0.3.21 p1=1 built x, TS3W.exe link stamp 0x4A5B6C7D, commit 19eb1df'], /^atlas \d/), { sha: '19eb1df', dirty: false });
    assert.equal(buildCommit(['atlas 0.3.21 p1=1 built x, TS3W.exe link stamp 0x4A5B6C7D'], /^atlas \d/), null);
    mkdirSync(join(d, 'b')); writeFileSync(join(d, 'b', 'atlas.asi'), asiBytes);
    const h = createHash('sha256').update(asiBytes).digest('hex');
    const job = (x: any) => ({ id: 'j', asi: 'tested', extraAsi: { asi: 'b/atlas.asi', sha256: h, ...x } });
    const run = (jobs: any[], top: any = {}) => preflight((writeFileSync(join(d, 'q.json'), JSON.stringify({ ...top, jobs })), join(d, 'q.json')), { cwd: d, atlasRepo: d });
    { const rr = preflight((writeFileSync(join(d, 'q2.json'), JSON.stringify({ agentPackage: 'game-copy/ts3agent.package.zz', jobs: [{ id: 'p', asi: 'tested' }] })), join(d, 'q2.json')), { cwd: d, atlasRepo: d });
      assert.ok(rr.some(r => r.level === 'FAIL' && /pin: agentPackage game-copy\/ts3agent\.package\.zz not reachable/.test(r.what)), 'unreachable pinned package refuses');
      assert.ok(!preflight((writeFileSync(join(d, 'q3.json'), JSON.stringify({ jobs: [{ id: 'n', asi: 'none', ourMods: false }] })), join(d, 'q3.json')), { cwd: d, atlasRepo: d }).some(r => /pin: asi/.test(r.what)), 'asi none is no file');
      assert.ok(preflight((writeFileSync(join(d, 'q4.json'), JSON.stringify({ jobs: [{ id: 'm', asi: 'game-copy/zz.asi' }] })), join(d, 'q4.json')), { cwd: d, atlasRepo: d }).some(r => r.level === 'FAIL' && /pin: asi game-copy\/zz\.asi/.test(r.what)), 'a missing asi still refuses'); }
    { const pin = (j: any) => preflight((writeFileSync(join(d, 'q3.json'), JSON.stringify({ jobs: [j] })), join(d, 'q3.json')), { cwd: d, atlasRepo: d }).some(r => r.level === 'FAIL' && /pin: asi none not reachable/.test(r.what));
      assert.ok(!pin({ id: 'c', asi: 'none', ourMods: false }), 'ourMods false asi none: no pin'); assert.ok(pin({ id: 'c', asi: 'none' }), 'asi none without ourMods false stays a pin'); }
    { const ag = join(d, 'ts3agent.package.zq'); writeFileSync(ag, 'agent-bytes'); const ah = createHash('sha256').update('agent-bytes').digest('hex');
      const qa = (db: Build[]) => preflight((writeFileSync(join(d, 'q3.json'), JSON.stringify({ agentPackage: 'ts3agent.package.zq', jobs: [{ id: 'p', asi: 'tested' }] })), join(d, 'q3.json')), { cwd: d, atlasRepo: d, db });
      const ent = (sha256: string) => [{ name: 'ts3agent.package.zq', kind: 'ts3agent', sha256, created: 'x' } as unknown as Build];
      assert.ok(qa(ent('0'.repeat(64))).some(r => r.level === 'FAIL' && /pin: agentPackage .* is not ts3agent\.package\.zq of builds\.json/.test(r.what)), 'sha mismatch vs builds.json FAILs');
      assert.ok(!qa(ent(ah)).some(r => /agentPackage/.test(r.what)), 'matching sha ok'); assert.ok(!qa([]).some(r => /agentPackage/.test(r.what)), 'unregistered only warns in queue.ts: no FAIL');
      for (const [f, top] of [['q5.json', { gateBranch: 'feature/x' }], ['release-q6.json', {}]] as const) {
        writeFileSync(join(d, f), JSON.stringify({ ...top, agentPackage: 'ts3agent.package.zq', jobs: [{ id: 'p', asi: 'tested' }] }));
        const bad = (db: Build[]) => preflight(join(d, f), { cwd: d, atlasRepo: d, db }).some(r => r.level === 'FAIL' && /pin: agentPackage .* not registered in builds\.json/.test(r.what));
        assert.ok(bad([]), `${f}: an unregistered agent refuses a gate or release queue`); assert.ok(!bad(ent(ah)), `${f}: registered ok`); } }
    { const s = (pair: string | null, ops: number[] | null = null, lineage?: string): PairSide => ({ pair, ops, lineage });
      assert.equal(pairProblem(s('2'), s('2')), null, 'one pair ok'); assert.ok(pairProblem(s('2'), s('3')), 'two pairs refuse');
      assert.ok(pairProblem(s(null), s('2')) && pairProblem(s('2'), s(null)), 'marked with unmarked refuses, both ways');
      assert.ok(pairProblem(s(null, [33]), s(null, [33, 34])), 'an op the asi lacks refuses'); assert.equal(pairProblem(s(null, [33, 34]), s(null, [33])), null, 'a newer asi with all ops ok');
      assert.ok(pairProblem(s(null, null, 'a'), s(null, null, 'b')), 'other lineage, ops unreadable refuses');
      writeFileSync(join(d, 'p1.asi'), Buffer.from('x\0this file is ts3n-pair=1: y\0', 'latin1')); writeFileSync(join(d, 'p2.asi'), Buffer.from('x\0this file is ts3n-pair=2: y\0', 'latin1'));
      assert.deepEqual([pairSide(join(d, 'p1.asi'), 'native', []).pair, pairSide(join(d, 'p2.asi'), 'native', []).pair], ['1', '2'], 'the mark is read');
      writeFileSync(join(d, 'fx.package'), 'no mark');
      assert.ok(run([{ id: 'j', asi: 'p2.asi', fixesPackage: 'fx.package' }]).some(r => r.level === 'FAIL' && /do not match: ts3fixes is pair older/.test(r.what)), 'the job refuses');
      const level = (repro: string) => run([{ id: 'j', asi: 'p2.asi', fixesPackage: 'fx.package', pairMismatch: 'mixed pair test', run: { repro } }]).find(r => /do not match/.test(r.what))?.level;
      assert.equal(level('pair-mismatch-save-twice'), 'WARN', 'an intended mismatch passes');
      assert.equal(level('release-verify'), 'FAIL', 'a normal job that carries the key is refused'); }
    const lv = (rows: Row[], what: RegExp) => rows.find(r => what.test(r.what))?.level;
    const r1 = run([job({ logRequire: {
      '^atlas 0\\.3\\.21 p1=\\d+ built .*, TS3W\\.exe link stamp 0x[0-9A-F]{8}$': 1,   // stale: commit field appended
      '^atlas 0\\.3\\.21 p1=\\d+ built .*, TS3W\\.exe link stamp 0x[0-9A-F]{8}, commit ': 1,
      '^atlas:rebase self-check: PASS \\(\\d+ checks, 0 failed\\)$': 1,
      'save bracket: SaveGame ok$': 1,                                                   // stale: ", travel start ok" appended
      'items \\d+, unmapped holders': 1,                                                 // moved string (only via %s)
      'G map sites 5/5': 1, 'Strip §8\\.8 ok': 1, 'Rd registry census': 1,                // census line removed
      'a(?x)': 1 }, logForbid: { '^atlas:rebase RESULT FAIL ': 0, '^atlas:rebase self-check: FAIL': 0, '^gone line': 0 } })], { preflightGone: ['^gone line'] });
    assert.equal(lv(r1, /link stamp 0x\[0-9A-F\]\{8\}\$/), 'FAIL', 'stale $ anchor');
    assert.equal(lv(r1, /, commit /), 'OK');
    assert.equal(lv(r1, /self-check: PASS/), 'OK');
    assert.equal(lv(r1, /SaveGame ok\$/), 'FAIL', 'stale regex');
    assert.equal(lv(r1, /unmapped holders/), 'FAIL', 'moved string: only a %s could spell it');
    assert.equal(lv(r1, /G map sites/), 'OK'); assert.equal(lv(r1, /Strip/), 'OK');
    assert.equal(lv(r1, /census/), 'FAIL', 'removed line');
    assert.equal(lv(r1, /\(\?x\)/), 'WARN', 'unparsed rule not checked');
    assert.equal(lv(r1, /RESULT FAIL/), 'WARN', 'forbid with no match');
    assert.equal(lv(r1, /self-check: FAIL/), 'OK', 'forbid that can match');
    assert.equal(lv(r1, /gone line/), 'OK', 'preflightGone');
    assert.equal(lv(r1, /pin: extraAsi/), 'OK');
    { const lr = { logRequire: { '^apex only line$': 1 }, logForbid: { '^apex only forbid$': 0 } };
      const e0 = run([job(lr)]), e1 = run([job(lr)], { preflightExternal: ['^apex only line$', '^apex only forbid$'] });
      assert.equal(lv(e0, /apex only line/), 'FAIL', 'a line no build writes fails'); assert.equal(lv(e1, /apex only line/), 'WARN', 'preflightExternal: not checkable'); assert.equal(lv(e1, /apex only forbid/), 'WARN'); }
    const r2 = run([{ ...job({}), extraAsi: { asi: 'b/atlas.asi', sha256: '0'.repeat(64) } }]);
    assert.equal(lv(r2, /pin: extraAsi/), 'FAIL', 'wrong sha'); assert.ok(failed(r2));
    // managed: concatenated fragments, a "{0}" format, '_' for non-ASCII
    const cands = candidates([{ file: 'p', kind: 'managed', strings: ['hub: slide check: window x [', ', ', '), Sims in the dropped column ', ' (household scope ', '), position unreadable ', 'rings script ready (rings-7)', 'load {0} done in {1} ms', 'docs _8'] }], null);
    assert.equal(matchRule('Sims in the dropped column \\d+ \\(household scope 0\\), position unreadable 0', cands).v, 'strict');
    assert.equal(matchRule('Sims in the dropped column \\d+ \\(household scope 0\\), refused \\d+', cands).v, 'none', 'stale managed');
    assert.equal(matchRule('rings script ready \\(rings-7\\)', cands).v, 'strict');
    assert.equal(matchRule('rings script ready \\(rings-6\\)', cands).v, 'none');
    // seed prefilter (2026-12-28): every verdict equals the unfiltered search, also with no usable literal or a piece no seed picks
    { const decoys = ['on A', 'on B', 'on C', 'on D'];   // shorter than the needed piece, so they take all of the word's seeds
      const pc = candidates([{ file: 'p', kind: 'managed', strings: [...decoys, 'ts3fixes: settings on: ', 'kFishFeeder', 'kOther', ', ', 'very long piece turned on here', 'ab: split run ', 'word done'] }], null);
      const rules = [String.raw`^ts3fixes: settings on: (.*, )?kFishFeeder(, |$)`, String.raw`^ts3fixes: settings on: (.*, )?kGone(, |$)`, 'settings (on|off): kOther',
        'kFishFeeder(, kOther)?$', 'split run word done', 'turned on here', '(?:kFishFeeder|kOther), ', String.raw`^\d+$`];
      for (const re of rules) for (const relaxed of [false, true]) assert.deepEqual(matchRule(re, pc, relaxed), matchRule(re, pc, relaxed, undefined, false), re);
      assert.equal(matchRule(rules[0], pc).v, 'strict'); assert.equal(matchRule('Zqv Xjw Qzz Kvb', pc).v, 'none', 'dead line stays dead'); assert.equal(matchRule('split run word done', pc, true).v, 'strict', 'literal spans two strings');
      assert.ok(!seedFrags(['on'], pc, pc).some(c => c.text.startsWith('very long')), 'the piece is outside the seeds');
      assert.equal(matchRule('turned on here', pc).v, 'strict', 'found by the full search'); }
    // manifest entry with prefix and regex (boundless-atlas log-formats.json): the regex alone is the line
    const whole = candidates([], { formats: [{ kind: 'native', prefix: 'atlas:mw native ', format: 'atlas:mw native %d (Track=%d), %d internal calls registered', regex: '^atlas:mw native -?\\d+ \\(Track=-?\\d+\\), -?\\d+ internal calls registered$' }] });
    assert.equal(matchRule('^atlas:mw native 6 \\(Track=1\\), 9 internal calls registered$', whole).v, 'strict', 'manifest regex is the whole line');
    assert.equal(matchRule('^atlas:mw native 6 \\(Track=1\\), 9 hooks$', whole).v, 'none', 'reworded manifest line');
    assert.equal(matchRule('^load \\w+ done in \\d+ ms$', cands).v, 'strict');
    // run-time-built lines: pieces joined in code = WARN, a word no build string holds = FAIL (2026-12-04 false FAILs)
    const pieces = candidates([{ file: 'p', kind: 'managed', strings: ['p1: RESULT ', 'PASS drop ', 'FAIL drop left ', 'Fog tile ', ': stage ', 'general', ' (lots pending '] }], null);
    assert.equal(requireLevel(String.raw`^p1: RESULT PASS drop [1-9]\d*$`, pieces, pieces).level, 'WARN', 'joined p1 RESULT line');
    assert.equal(requireLevel(String.raw`Fog tile -?\d+,-?\d+: stage general`, pieces, pieces).level, 'WARN', 'joined Fog tile line');
    assert.equal(requireLevel(String.raw`^atlas:rebase Rd registry census: \d+ root types with positions`, pieces, pieces).level, 'FAIL', 'dead census rule');
    assert.equal(requireLevel(String.raw`^p1: RESULT PASS drop [1-9]\d* refused$`, pieces, pieces).level, 'FAIL', 'word in no string');
    // relaxed search over its budget (2026-12-13 far-newrepros: 11 false FAILs): the pieces decide, a dead line stays FAIL
    assert.equal(matchRule(String.raw`^p1: RESULT PASS drop [1-9]\d*$`, pieces, true, 1).v, 'unsupported');
    { const v = requireLevel(String.raw`^p1: RESULT PASS drop [1-9]\d*$`, pieces, pieces, [], null, 1);
      assert.ok(v.level === 'WARN' && /^matches no whole format; pieces .*search budget exceeded/.test(v.why), 'over budget, pieces hold the line: WARN'); }
    assert.equal(requireLevel(String.raw`^atlas:rebase Rd registry census: \d+ root types with positions`, pieces, pieces, [], null, 1).level, 'FAIL', 'over budget, dead line: FAIL');
    // values between pieces ("ok") and generic one-word fragments: joins explain the first, not the second
    const frag = candidates([{ file: 'p', kind: 'managed', strings: ['atlas:save bracket SaveGame ', ', SaveTravel ', ', travel start ', 'ok',
      'Rd registry: type index ', 'registry ', 'census', 'root', ' types', 'with', 'positions', ', depth ', 'seen', ': ', ', ', 'atlas:rebase hub: '] }], null);
    assert.equal(requireLevel(String.raw`^atlas:save bracket SaveGame ok, SaveTravel ok, travel start ok$`, frag, frag).level, 'WARN', 'joined save bracket line');
    assert.equal(requireLevel(String.raw`^atlas:rebase Rd registry census: \d+ root types with positions, depth \d+, root types seen \d+, `, frag, frag).level, 'FAIL', 'dead census line from generic fragments');
    // manifest partial formats through boundless-atlas tools/log-formats.ts ruleMatches (skipped when that repo is absent)
    const lf = atlasMatcher(atlasRepo());
    if (!lf) console.log('preflight self-check: boundless-atlas tools/log-formats.ts not found, manifest partial cases skipped');
    else {
      const man = { commit: 'abc1234', formats: [
        { kind: 'managed', file: 'SaveBracket.cs', line: 84, format: 'atlas:save bracket SaveGame {sSaveGame}, SaveTravel {sSaveTravel}, travel start {sBoard}', partial: true },
        { kind: 'managed', file: 'Rebase.cs', line: 9, format: 'atlas:rebase {what}: {n} root types with positions, depth {d}', partial: true },   // shares the dead rule's tail
        { kind: 'printf', file: 'x.cpp', line: 1, format: 'G map sites %d/%d' }] };
      writeFileSync(join(d, 'b', 'log-formats.json'), JSON.stringify(man));
      const r4 = run([job({ logRequire: { '^atlas:save bracket SaveGame ok, SaveTravel ok, travel start ok$': 1, 'G map sites 5/5': 1, [String.raw`^atlas:rebase Rd registry census: \d+ root types with positions, depth \d+`]: 1 } })]);
      assert.equal(lv(r4, /save bracket SaveGame ok, SaveTravel/), 'WARN', 'partial-only rule: ' + JSON.stringify(r4));
      assert.match(r4.find(r => /SaveTravel/.test(r.what))!.what, /partial\) format SaveBracket\.cs:84/);
      assert.equal(lv(r4, /G map sites/), 'OK');
      assert.equal(lv(r4, /census/), 'FAIL', 'dead rule stays FAIL on a manifest build');
      rmSync(join(d, 'b', 'log-formats.json'));
    }
    // missing commit: a git repo with two commits, the build stamped with the first
    const g = join(d, 'atlas'); mkdirSync(g);
    const gx = (...a: string[]) => execFileSync('git', ['-C', g, '-c', 'user.name=t', '-c', 'user.email=t@t', ...a], { windowsHide: true, encoding: 'utf8' }).trim();
    gx('init', '-q'); writeFileSync(join(g, 'f'), '1'); gx('add', 'f'); gx('commit', '-qm', 'a'); const c1 = gx('rev-parse', '--short=7', 'HEAD');
    writeFileSync(join(g, 'f'), '2'); gx('commit', '-qam', 'b'); const c2 = gx('rev-parse', '--short=7', 'HEAD');
    writeFileSync(join(d, 'b', 'atlas.asi'), asiBytes.toString('latin1').replace('abc1234', c1), 'latin1');
    const h2 = sha(join(d, 'b', 'atlas.asi'));
    const r3 = preflight((writeFileSync(join(d, 'q.json'), JSON.stringify({ atlasRequires: [c2], jobs: [{ id: 'j', asi: 'tested', atlasRequires: [c1], extraAsi: { asi: 'b/atlas.asi', sha256: h2 } }] })), join(d, 'q.json')), { cwd: d, atlasRepo: g });
    assert.equal(lv(r3, new RegExp(`atlasRequires ${c2}`)), 'FAIL', 'missing commit');
    assert.equal(lv(r3, new RegExp(`atlasRequires ${c1}`)), 'OK', JSON.stringify(r3));
    assert.ok(report(r3).some(l => /^j: FAIL/.test(l)));
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('preflight self-check: ok');
}

if (process.argv[1]?.endsWith('preflight.ts')) {
  const { values, positionals } = parseArgs({ allowPositionals: true, options: { cwd: { type: 'string' }, all: { type: 'boolean' }, json: { type: 'boolean' }, 'self-check': { type: 'boolean' } } });
  if (values['self-check']) selfCheck();
  else {
    if (!positionals.length) { console.error('usage: node tools/harness/preflight.ts <queue.json>... [--cwd <repo root>] [--all] [--json]'); process.exit(2); }
    let bad = false;
    for (const f of positionals) {
      const rows = preflight(resolve(f), { cwd: values.cwd });
      bad ||= failed(rows);
      if (values.json) console.log(JSON.stringify({ queue: f, rows }));
      else { console.log(`preflight ${f}: ${failed(rows) ? 'FAIL' : 'ok'}`); for (const l of report(rows, values.all)) console.log(l); }
    }
    process.exit(bad ? 1 : 0);
  }
}
