// Regex intersection for tools/harness/preflight.ts: can a log rule (a JS regex, search semantics, no flags) match at least one line
// that a build can write? Both sides compile to character NFAs (exact range sets, no alphabet guess) and a product search says
// whether a common string exists. Supported: literals, escapes (\d \w \s and negations, \xHH, \uHHHH, \t ...), classes, ".",
// groups ((?:) and named), alternation, quantifiers (* + ? {n} {n,} {n,m}, lazy forms), ^ and $. Lookaround (always true) and
// backreferences (any text) are over-approximated: a wrong "can match" is possible, a wrong "cannot" is not. \b \B are taken as always true (an over-approximation: may say "can match" wrongly, never
// "cannot"). Lines never hold \r or \n.
//   node tools/harness/regex-intersect.ts --self-check
import assert from 'node:assert/strict';

export class Unsupported extends Error {}
type R = [number, number][];                 // sorted, disjoint, inclusive code-unit ranges
const MAX = 0xffff, NL: R = [[10, 10], [13, 13]];
const norm = (r: R): R => { const s = [...r].sort((a, b) => a[0] - b[0]), o: R = []; for (const [a, b] of s) { const l = o[o.length - 1]; if (l && a <= l[1] + 1) l[1] = Math.max(l[1], b); else o.push([a, b]); } return o; };
const neg = (r: R): R => { const o: R = []; let p = 0; for (const [a, b] of norm(r)) { if (a > p) o.push([p, a - 1]); p = b + 1; } if (p <= MAX) o.push([p, MAX]); return o; };
const minus = (a: R, b: R): R => neg(norm([...neg(a), ...b]));
const meets = (a: R, b: R) => { let i = 0, j = 0; while (i < a.length && j < b.length) { if (a[i][1] < b[j][0]) i++; else if (b[j][1] < a[i][0]) j++; else return true; } return false; };
const ch = (c: number): R => [[c, c]];
const DIGIT: R = [[48, 57]], WORD: R = norm([[48, 57], [65, 90], [95, 95], [97, 122]]);
const SPACE: R = norm([[9, 13], [32, 32], [160, 160], [0x1680, 0x1680], [0x2000, 0x200a], [0x2028, 0x2029], [0x202f, 0x202f], [0x205f, 0x205f], [0x3000, 0x3000], [0xfeff, 0xfeff]]);
const ANY: R = neg(NL);
// U+E000 in a line regex: one char of a %s / {n} value (a "wild" char: strict search never lets it stand for a rule letter)
export const WILD = '';

// AST
type Node = { t: 'set'; r: R; w?: 1 } | { t: 'seq'; k: Node[] } | { t: 'alt'; k: Node[] } | { t: 'rep'; k: Node; min: number; max: number } | { t: 'bol' } | { t: 'eol' } | { t: 'eps' };

export function parse(src: string): Node {
  let i = 0;
  const peek = () => src[i], eat = () => src[i++];
  const BACKREF: R = [];
  const esc = (inClass: boolean): R => {
    const c = eat();
    if (c === undefined) throw new Unsupported('trailing backslash');
    switch (c) {
      case 'd': return DIGIT; case 'D': return neg(DIGIT); case 'w': return WORD; case 'W': return neg(WORD);
      case 's': return SPACE; case 'S': return neg(SPACE);
      case 't': return ch(9); case 'n': return ch(10); case 'r': return ch(13); case 'f': return ch(12); case 'v': return ch(11); case '0': return ch(0);
      case 'x': { const h = src.slice(i, i + 2); if (/^[0-9a-fA-F]{2}$/.test(h)) { i += 2; return ch(parseInt(h, 16)); } return ch(120); }
      case 'u': { const h = src.slice(i, i + 4); if (/^[0-9a-fA-F]{4}$/.test(h)) { i += 4; return ch(parseInt(h, 16)); } return ch(117); }
      case 'b': if (inClass) return ch(8); throw new Error('\\b'); // caught by atom: word boundary
      default:
        if (/[1-9]/.test(c) && !inClass) { while (/[0-9]/.test(peek() ?? '')) i++; return BACKREF; } // atom: any text (over-approximation)
        return ch(c.charCodeAt(0));
    }
  };
  const cls = (): R => {
    let negate = false; if (peek() === '^') { negate = true; i++; }
    const parts: R = []; let first = true;
    while (i < src.length && (peek() !== ']' || first && false)) {
      first = false;
      let lo: R;
      if (peek() === '\\') { i++; lo = esc(true); } else lo = ch(eat().charCodeAt(0));
      if (peek() === '-' && src[i + 1] !== ']' && src[i + 1] !== undefined && lo.length === 1 && lo[0][0] === lo[0][1]) {
        i++; let hi: R; if (peek() === '\\') { i++; hi = esc(true); } else hi = ch(eat().charCodeAt(0));
        if (hi.length !== 1 || hi[0][0] !== hi[0][1]) { parts.push(...lo, [45, 45], ...hi); continue; }
        if (hi[0][0] < lo[0][0]) throw new Unsupported('class range out of order');
        parts.push([lo[0][0], hi[0][0]]); continue;
      }
      parts.push(...lo);
    }
    if (eat() !== ']') throw new Unsupported('unterminated class');
    return negate ? neg(norm(parts)) : norm(parts);
  };
  const atom = (): Node | null => {
    const c = peek();
    if (c === '(') {
      i++;
      if (src.startsWith('?:', i)) i += 2;
      else if (src.startsWith('?<', i) && !src.startsWith('?<=', i) && !src.startsWith('?<!', i)) { const e = src.indexOf('>', i); if (e < 0) throw new Unsupported('bad group name'); i = e + 1; }
      else if (peek() === '?') { // lookaround: parsed, then taken as always true (over-approximation)
        const m = /^\?(=|!|<=|<!)/.exec(src.slice(i)); if (!m) throw new Unsupported(`group (${src.slice(i, i + 3)}`); i += m[0].length;
        alt(); if (eat() !== ')') throw new Unsupported('unbalanced ('); return { t: 'eps' };
      }
      const n = alt(); if (eat() !== ')') throw new Unsupported('unbalanced (');
      return n;
    }
    if (c === '[') { i++; return { t: 'set', r: cls() }; }
    if (c === '.') { i++; return { t: 'set', r: ANY }; }
    if (c === '^') { i++; return { t: 'bol' }; }
    if (c === '$') { i++; return { t: 'eol' }; }
    if (c === '\\') {
      i++;
      if (peek() === 'b' || peek() === 'B') { i++; return { t: 'eps' }; } // shortcut: \b \B always true (over-approximation)
      const r = esc(false);
      return r === BACKREF ? { t: 'rep', k: { t: 'set', r: ANY }, min: 0, max: Infinity } : { t: 'set', r };
    }
    if (c === '*' || c === '+' || c === '?') throw new Unsupported(`nothing to repeat at ${i}`);
    i++; return c === WILD ? { t: 'set', r: ANY, w: 1 } : { t: 'set', r: ch(c.charCodeAt(0)) };
  };
  const quant = (n: Node): Node => {
    for (;;) {
      const c = peek(); let min: number, max: number;
      if (c === '*') { min = 0; max = Infinity; i++; }
      else if (c === '+') { min = 1; max = Infinity; i++; }
      else if (c === '?') { min = 0; max = 1; i++; }
      else if (c === '{') {
        const m = /^\{(\d+)(,(\d*))?\}/.exec(src.slice(i)); if (!m) return n;
        min = +m[1]; max = m[2] ? (m[3] ? +m[3] : Infinity) : min; i += m[0].length;
      } else return n;
      if (peek() === '?') i++; // lazy: same language
      n = { t: 'rep', k: n, min, max };
    }
  };
  const seq = (): Node => { const k: Node[] = []; while (i < src.length && peek() !== '|' && peek() !== ')') { const a = atom(); if (a) k.push(quant(a)); } return { t: 'seq', k }; };
  const alt = (): Node => { const k = [seq()]; while (peek() === '|') { i++; k.push(seq()); } return k.length === 1 ? k[0] : { t: 'alt', k }; };
  const n = alt();
  if (i < src.length) throw new Unsupported(`unbalanced ) at ${i}`);
  return n;
}

// NFA: edges with a range set (consume one char) or an epsilon kind (0 plain, 1 ^, 2 $)
export type Nfa = { start: number; accept: number; set: (R | null)[]; to: number[][]; eps: number[][]; epsKind: number[][]; lit: string[]; wild: boolean[] };
const REP_CAP = 64;
export function compile(n: Node): Nfa {
  const g: Nfa = { start: 0, accept: 0, set: [], to: [], eps: [], epsKind: [], lit: [], wild: [] };
  const st = () => { g.set.push(null); g.to.push([]); g.eps.push([]); g.epsKind.push([]); return g.set.length - 1; };
  const words = new Map<Node, string>(), letter = (k: Node) => k.t === 'set' && !k.w && k.r.length === 1 && k.r[0][0] === k.r[0][1] && /[A-Za-z]/.test(String.fromCharCode(k.r[0][0]));
  const e = (a: number, b: number, k = 0) => { g.eps[a].push(b); g.epsKind[a].push(k); };
  const build = (n: Node, a: number): number => { // returns the end state
    switch (n.t) {
      case 'set': { const b = st(); const m = minus(n.r, NL); if (m.length) { g.set[a] = null; const x = st(); e(a, x); g.set[x] = m; g.to[x].push(b); g.wild[x] = !!n.w; g.lit[x] = words.get(n) ?? ''; } return b; }
      case 'eps': { const b = st(); e(a, b); return b; }
      case 'bol': { const b = st(); e(a, b, 1); return b; }
      case 'eol': { const b = st(); e(a, b, 2); return b; }
      case 'seq': { // runs of literal letters: each char state remembers its word
        for (let i = 0; i < n.k.length;) { let j = i, w = ''; while (j < n.k.length && letter(n.k[j])) w += String.fromCharCode((n.k[j++] as any).r[0][0]); for (let q = i; q < j; q++) words.set(n.k[q], w); i = Math.max(j, i + 1); }
        let c = a; for (const k of n.k) c = build(k, c); return c; }
      case 'alt': { const b = st(); for (const k of n.k) { const s = st(); e(a, s); e(build(k, s), b); } return b; }
      case 'rep': {
        let c = a; const min = Math.min(n.min, REP_CAP);
        for (let r = 0; r < min; r++) c = build(n.k, c);
        if (n.max === Infinity || n.max > REP_CAP) { const s = st(), b = st(); e(c, s); e(build(n.k, s), s); e(s, b); return b; }
        const b = st(); e(c, b);
        for (let r = min; r < n.max; r++) { c = build(n.k, c); e(c, b); }
        return b;
      }
    }
  };
  g.start = st(); g.accept = build(n, g.start);
  return g;
}

// rule: search semantics (unanchored = any text around)
export const ruleNfa = (re: string) => compile({ t: 'seq', k: [{ t: 'rep', k: { t: 'set', r: ANY }, min: 0, max: Infinity }, parse(re), { t: 'rep', k: { t: 'set', r: ANY }, min: 0, max: Infinity }] });
// line language: a whole-line regex (no anchors needed: the whole string is the line)
export const lineNfa = (re: string) => compile(parse(re));

// Is there one string in both? a = rule (may hold ^ $), b = line language (anchors in it are ignored as plain epsilon).
// strict: the letters of a rule word that the line's literal text also holds (lineWords) may not come from a wild (%s / {n})
// char of the line: a rule that only matches by running its words through a %s is a moved string, not a match.
export function intersects(a: Nfa, b: Nfa, lineWords: Set<string> | null = null, budget = 2_000_000): boolean {
  const NB = b.set.length, seen = new Set<number>();
  const key = (x: number, y: number, started: number, ended: number) => ((x * NB + y) * 2 + started) * 2 + ended;
  const stack: number[] = [];
  const push = (x: number, y: number, s: number, en: number) => { const k = key(x, y, s, en); if (!seen.has(k)) { seen.add(k); stack.push(x, y, s, en); } };
  push(a.start, b.start, 0, 0);
  while (stack.length) {
    if (seen.size > budget) throw new Unsupported('search budget exceeded');
    const en = stack.pop()!, s = stack.pop()!, y = stack.pop()!, x = stack.pop()!;
    if (x === a.accept && y === b.accept) return true;
    a.eps[x].forEach((t, i) => { const k = a.epsKind[x][i]; if (k === 0) push(t, y, s, en); else if (k === 1) { if (!s) push(t, y, s, en); } else push(t, y, s, 1); });
    b.eps[y].forEach(t => push(x, t, s, en));
    if (en) continue;
    const ra = a.set[x], rb = b.set[y];
    if (ra && rb && meets(ra, rb) && !(lineWords && b.wild[y] && a.lit[x] && lineWords.has(a.lit[x]))) for (const ta of a.to[x]) for (const tb of b.to[y]) push(ta, tb, 1, 0);
  }
  return false;
}

// Fewest rule-literal letters a common string must take from wild (%s / {n}) chars of the line (0-1 BFS); Infinity = no common
// string. lineWords blocks as in intersects. A rule that only matches by spelling most of its text through a %s is a moved string.
export function minWildLetters(a: Nfa, b: Nfa, lineWords: Set<string> | null = null, budget = 2_000_000): number {
  const NB = b.set.length, dist = new Map<number, number>();
  const key = (x: number, y: number, s: number, en: number) => ((x * NB + y) * 2 + s) * 2 + en;
  let front: number[] = [], back: number[] = [];
  const relax = (x: number, y: number, s: number, en: number, d: number, q: number[]) => { const k = key(x, y, s, en), o = dist.get(k); if (o === undefined || d < o) { dist.set(k, d); q.push(x, y, s, en, d); } };
  relax(a.start, b.start, 0, 0, 0, front);
  // the current cost layer is a stack (depth first): same minimum, and a 0-cost match is found without walking the whole layer
  while (front.length || back.length) {
    if (dist.size > budget) throw new Unsupported('search budget exceeded');
    if (!front.length) { front = back; back = []; }
    const d = front.pop()!, en = front.pop()!, s = front.pop()!, y = front.pop()!, x = front.pop()!;
    if (dist.get(key(x, y, s, en))! < d) continue;
    if (x === a.accept && y === b.accept) return d;
    a.eps[x].forEach((t, i) => { const k = a.epsKind[x][i]; if (k === 0) relax(t, y, s, en, d, front); else if (k === 1) { if (!s) relax(t, y, s, en, d, front); } else relax(t, y, s, 1, d, front); });
    b.eps[y].forEach(t => relax(x, t, s, en, d, front));
    if (en) continue;
    const ra = a.set[x], rb = b.set[y];
    if (!ra || !rb || !meets(ra, rb) || (lineWords && b.wild[y] && a.lit[x] && lineWords.has(a.lit[x]))) continue;
    const c = b.wild[y] && a.lit[x] ? 1 : 0;
    for (const ta of a.to[x]) for (const tb of b.to[y]) relax(ta, tb, 1, 0, d + c, c ? back : front);
  }
  return Infinity;
}

// printf format -> line regex (each conversion a typed wildcard). C++ string literal already decoded.
export function printfToRegex(f: string): string {
  const e = (s: string) => s.replace(/[\\^$.*+?()[\]{}|]/g, '\\$&');
  let out = '', last = 0;
  const re = /%([-+ #0]*)(\d+|\*)?(?:\.(\d+|\*))?(hh|h|ll|l|I64|I32|L|z|j|t|w)?([diuoxXfFeEgGaAcCsSpn%])/g;
  for (let m; (m = re.exec(f));) {
    out += e(f.slice(last, m.index)); last = re.lastIndex;
    const [, flags, width, , , conv] = m, pad = width ? ' *' : '', alt = flags.includes('#');
    out += conv === '%' ? '%' : conv === 'n' ? '' : pad + (({
      d: '[-+ ]?\\d+', i: '[-+ ]?\\d+', u: '\\d+', o: '[0-7]+', x: `${alt ? '(0x)?' : ''}[0-9a-f]+`, X: `${alt ? '(0X)?' : ''}[0-9A-F]+`,
      p: '[0-9A-Fa-f]+', c: WILD, C: WILD, s: WILD + '*', S: WILD + '*',
    } as Record<string, string>)[conv]
      ?? '[-+ ]?(\\d+(\\.\\d*)?([eE][-+]?\\d+)?|inf|nan|-?nan\\(ind\\)|1\\.#\\w+)'); // f F e E g G a A
  }
  return out + e(f.slice(last));
}
// C# composite format ("{0}", "{1,5:F2}", "{{"): a placeholder is any text
export const isCsFormat = (s: string) => /(^|[^{])\{\d+(,-?\d+)?(:[^{}]*)?\}/.test(s);
export function csFormatToRegex(f: string): string {
  const e = (s: string) => s.replace(/[\\^$.*+?()[\]{}|]/g, '\\$&');
  let out = '';
  for (let i = 0; i < f.length;) {
    if (f.startsWith('{{', i) || f.startsWith('}}', i)) { out += e(f[i]); i += 2; continue; }
    const m = /^\{\d+(,-?\d+)?(:[^{}]*)?\}/.exec(f.slice(i));
    if (m) { out += WILD + '*'; i += m[0].length; continue; }
    out += e(f[i]); i++;
  }
  return out;
}
export const escapeRe = (s: string) => s.replace(/[\\^$.*+?()[\]{}|]/g, '\\$&');

// letter words of a line regex's literal text (wild chars and escapes split words)
export const literalWords = (lineRe: string) => new Set(lineRe.replace(/\\./g, ' ').replace(/\[[^\]]*\]/g, ' ').match(/[A-Za-z]+/g) ?? []);
// letters-only words (>= 4) of the rule's literal text outside quantified parts: what a candidate string must share with it
export function ruleWords(re: string): string[] {
  let n: Node; try { n = parse(re); } catch { return []; }
  return [...new Set(literalRuns(n).flatMap(r => r.match(/[A-Za-z]{4,}/g) ?? []))];
}
function literalRuns(n: Node): string[] {
  const runs: string[] = []; let cur = '';
  const flush = () => { if (cur) runs.push(cur); cur = ''; };
  const walk = (n: Node, top: boolean) => {
    if (n.t === 'set' && top && n.r.length === 1 && n.r[0][0] === n.r[0][1]) { cur += String.fromCharCode(n.r[0][0]); return; }
    if (n.t === 'seq' && top) { for (const k of n.k) walk(k, true); return; }
    flush();
    if (n.t === 'seq') n.k.forEach(k => walk(k, false)); // alternatives / repeats: optional, not required
  };
  walk(n, true); flush();
  return runs;
}

// adjacent word pairs of the rule's required literal text, with the text between them ("RESULT PASS", "stage general"); module
// tag "x:y " skipped. preflight: a line joined at run time keeps most of its pairs inside single build strings.
// run = the literal run holding the pair; a / b = the run offsets where the first word ends and the second word starts
export type RulePair = { text: string; run: string; a: number; b: number };
export function rulePairs(re: string): RulePair[] {
  let runs: string[]; try { runs = literalRuns(parse(re)); } catch { return []; }
  const tag = /^\^?(\w+:[\w-]+ )/.exec(re)?.[1], skip = tag && runs[0]?.startsWith(tag) ? tag.length : 0;
  const out: RulePair[] = [];
  runs.forEach((r, k) => {
    const t = [...r.matchAll(/[A-Za-z0-9]*[A-Za-z][A-Za-z0-9]*/g)].filter(m => k || m.index >= skip);
    for (let i = 1; i < t.length; i++) out.push({ text: r.slice(t[i - 1].index, t[i].index + t[i][0].length), run: r, a: t[i - 1].index + t[i - 1][0].length, b: t[i].index });
  });
  return out;
}

// letters in the rule's required literal text (coverage denominator)
export const ruleLetters = (re: string) => { try { return literalRuns(parse(re)).join('').replace(/[^A-Za-z]/g, '').length; } catch { return 0; } };

// longest run of >= 2 literal words (letters and single spaces) in the rule's required text, module tag "x:y " skipped
export function ruleAnchor(re: string): string {
  let runs: string[]; try { runs = literalRuns(parse(re)); } catch { return ''; }
  const tag = /^\^?(\w+:[\w-]+ )/.exec(re)?.[1];
  if (tag && runs[0]?.startsWith(tag)) runs[0] = runs[0].slice(tag.length);
  let best = '';
  for (const r of runs) for (const seg of r.split(/[^A-Za-z ]+/)) { const t = seg.trim().replace(/ {2,}/g, ' '); if (/^[A-Za-z]+( [A-Za-z]+)+$/.test(t) && t.length > best.length) best = t; }
  return best;
}

function selfCheck() {
  const ok = (rule: string, line: string, strict = true) => intersects(ruleNfa(rule), lineNfa(line), strict ? literalWords(line) : null);
  assert.ok(ok('^atlas 0\\.3\\.21 p1=\\d+ built .*, TS3W\\.exe link stamp 0x[0-9A-F]{8}$', printfToRegex('atlas 0.3.21 p1=%d built Dec  4 2026 01:02:03, %s link stamp 0x%08X')));
  assert.ok(!ok('^atlas 0\\.3\\.21 p1=\\d+ built .*, TS3W\\.exe link stamp 0x[0-9A-F]{8}$', printfToRegex('atlas 0.3.21 p1=%d built Dec  4 2026 01:02:03, %s link stamp 0x%08X, commit 491628b')), 'appended field breaks a $ rule');
  assert.ok(ok('TileLocal=1 ', printfToRegex('paged lots: TileLocal=%d (docs)')));
  assert.ok(!ok('items \\d+, unmapped holders', printfToRegex('items %d (parked objects\' items %d, parked ids %d), unmapped holders %d%s%s')), 'moved string');
  assert.ok(ok('(SKIP|off) ', printfToRegex('atlas:rebase off (x)')));
  assert.ok(!ok('^atlas:rebase (SKIP|off) ', printfToRegex('atlas:rebase on')));
  assert.ok(ok('G map sites 13/13', printfToRegex('G map sites %d/%d')));
  assert.ok(!ok('^a$', 'ab') && ok('^a', 'ab') && ok('b$', 'ab') && !ok('a$', 'ab'));
  assert.ok(ok('x{2,3}y', 'xxxy') && !ok('^x{4}y', 'xxxy'));
  assert.ok(ok('[^a-c]z', '.*dz') && !ok('[^a-c]z', 'az'));
  assert.ok(ok('a\\.b', 'a\\.b') && !ok('a\\.b', 'axb'));
  assert.ok(ok('(?<n>ab)+c', 'ababc') && ok('§8', 'x §8\\.8'));
  assert.ok(ok('a(?=b)', 'ab') && ok('(\\d+)/\\1', '5/5') && ok('x(?!y)z', 'xz')); assert.throws(() => ruleNfa('a(?x)'), Unsupported);
  assert.ok(ok('items \\d+, unmapped holders', printfToRegex('items %d (x), unmapped holders %d%s'), false), 'loose: %s may hold it');
  assert.ok(ok('mode=on', printfToRegex('mode=%s')) && ok('mode=on', printfToRegex('mode=%s, on'), false) && !ok('mode=on', printfToRegex('mode=%s, on')));
  assert.deepEqual([...literalWords(printfToRegex('a.b 0x%08X %s'))], ['a', 'b', 'x']);
  assert.equal(csFormatToRegex('a {0} b {{c}} {1,5:F2}'), `a ${WILD}* b \\{c\\} ${WILD}*`);
  assert.ok(isCsFormat('x {0}') && !isCsFormat('x {{0}}') && !isCsFormat('x {a}'));
  assert.equal(printfToRegex('%5.2f%%'), ' *[-+ ]?(\\d+(\\.\\d*)?([eE][-+]?\\d+)?|inf|nan|-?nan\\(ind\\)|1\\.#\\w+)%');
  assert.deepEqual(ruleWords('^atlas:rebase self-check: PASS \\(\\d+ checks(, x)?'), ['atlas', 'rebase', 'self', 'check', 'PASS', 'checks']);
  assert.equal(ruleAnchor('^atlas:rebase Rd registry census: \d+ root types with positions'), 'root types with positions');
  assert.equal(ruleAnchor('a\d+b'), '');
  console.log('regex-intersect self-check: ok');
}
if (process.argv[1]?.endsWith('regex-intersect.ts') && process.argv.includes('--self-check')) selfCheck();
