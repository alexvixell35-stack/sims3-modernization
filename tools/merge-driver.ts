// Git merge driver for keyed JSON row files (docs/1015 F3): docs/data/builds.json (rows by "name", saveDb format: one row per
// line) and tools/harness/repros.json (rows by "id", JSON.stringify(rows, null, 2)). A row-wise 3-way merge: a row changed on one
// side only takes that side; a row added on either side is kept (never drops a key from either side, so a deletion does not
// carry: delete by hand after the merge); a row both sides changed differently is a conflict (markers around the two rows, exit 1).
// Refuses (falls back to git merge-file, exit 1 when it conflicts) when any side is not in its file's exact format: a reformatted
// file is a line-count blow-up (builds.json at ~850k lines, 12-12), not a merge.
//   setup (per clone; cleanup.ts gate does it):  git config merge.keyed-json.driver "node tools/merge-driver.ts %O %A %B %P"
//   .gitattributes:  docs/data/builds.json merge=keyed-json   tools/harness/repros.json merge=keyed-json
//   node tools/merge-driver.ts <base> <ours> <theirs> [<path>]   the result is written to <ours>
//   node tools/merge-driver.ts --self-check
import { readFileSync, writeFileSync, mkdtempSync, rmSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { join } from 'node:path';
import { tmpdir } from 'node:os';

type Row = Record<string, unknown>;
type Fmt = { key: string; rows: (t: string) => Row[]; text: (rows: Row[]) => string };
// the two formats, exactly as their writers emit them (builds.ts saveDb; repros.json by JSON.stringify(rows, null, 2) + '\n')
const BUILDS: Fmt = { key: 'name', rows: t => JSON.parse(t).builds, text: r => `{ "builds": [\n${r.map(b => `  ${JSON.stringify(b)}`).join(',\n')}\n] }\n` };
const ARRAY: Fmt = { key: 'id', rows: t => JSON.parse(t), text: r => JSON.stringify(r, null, 2) + '\n' };
export const CONFIG = 'node tools/merge-driver.ts %O %A %B %P';

const lf = (t: string) => t.replace(/\r\n/g, '\n');
// the format a text is in, or why it is in none (then the merge refuses)
export function formatOf(t: string): Fmt | string {
  const s = lf(t);
  let j: unknown;
  try { j = JSON.parse(s); } catch (e) { return `not JSON (${(e as Error).message.slice(0, 60)})`; }
  const f = Array.isArray(j) ? ARRAY : j && typeof j === 'object' && Array.isArray((j as Row).builds) ? BUILDS : undefined;
  if (!f) return 'neither {"builds":[...]} nor an array of rows';
  const rows = f.rows(s);
  const keys = rows.map(r => r?.[f.key]);
  // mutant: ["key guard off", "if (keys.some(k => typeof k !== 'string'))", "if (false)"]
  if (keys.some(k => typeof k !== 'string')) return `a row without a string "${f.key}"`;
  if (new Set(keys).size !== keys.length) return `duplicate "${f.key}"`;
  // mutant: ["format guard off", "if (f.text(rows) !== s)", "if (false)"]
  if (f.text(rows) !== s) return `not in its writer's format (${s.split('\n').length} lines, expected ${f.text(rows).split('\n').length}): reformatted`;
  return f;
}

// row-wise 3-way merge; ours' order, each theirs-only row placed after its nearest preceding theirs row already in the result
export function mergeRows(base: Row[], ours: Row[], theirs: Row[], key: string): { rows: Row[]; conflicts: { ours: Row; theirs: Row }[] } {
  const by = (rs: Row[]) => new Map(rs.map(r => [r[key] as string, r]));
  const B = by(base), T = by(theirs), O = by(ours);
  const same = (a: Row | undefined, b: Row | undefined) => JSON.stringify(a) === JSON.stringify(b);
  const conflicts: { ours: Row; theirs: Row }[] = [];
  const out: Row[] = ours.map(o => {
    const k = o[key] as string, t = T.get(k), b = B.get(k);
    // mutant: ["theirs change dropped", "if (!t || same(o, t) || same(t, b)) return o;", "if (true) return o;"]
    if (!t || same(o, t) || same(t, b)) return o;
    // mutant: ["ours change dropped", "if (same(o, b)) return t;", "if (b) return t;"]
    if (same(o, b)) return t;
    conflicts.push({ ours: o, theirs: t }); return o;
  });
  let prev: string | undefined;
  for (const t of theirs) {
    const k = t[key] as string;
    // mutant: ["theirs-only rows dropped", "if (!O.has(k)) {", "if (false) {"]
    if (!O.has(k)) {
      const at = prev === undefined ? -1 : out.findIndex(r => r[key] === prev);
      out.splice(at < 0 ? (prev === undefined ? 0 : out.length) : at + 1, 0, t);
    }
    prev = k;
  }
  return { rows: out, conflicts };
}

// the merged text, with conflict markers around each row both sides changed; ok false when there is one
export function mergeText(base: string, ours: string, theirs: string): { ok: true; text: string } | { ok: false; text?: string; why: string } {
  const fb = formatOf(base), fo = formatOf(ours), ft = formatOf(theirs);
  for (const [side, f] of [['base', fb], ['ours', fo], ['theirs', ft]] as const) if (typeof f === 'string') return { ok: false, why: `${side}: ${f}` };
  const f = fo as Fmt;
  if (fb !== f || ft !== f) return { ok: false, why: 'the three sides are in different formats' };
  const r = mergeRows(f.rows(lf(base)), f.rows(lf(ours)), f.rows(lf(theirs)), f.key);
  const mine = f.text(r.rows).split('\n'), out = [...mine];
  // each conflict: the lines where ours and theirs differ for that row (theirs serialised in place, so the comma stays), last
  // conflict first so the earlier line numbers stay valid
  const spans = r.conflicts.map(c => {
    const other = f.text(r.rows.map(x => x === c.ours ? c.theirs : x)).split('\n');
    let i = 0; while (i < mine.length && mine[i] === other[i]) i++;
    let j = 0; while (j < mine.length - i && j < other.length - i && mine[mine.length - 1 - j] === other[other.length - 1 - j]) j++;
    return { i, n: mine.length - j - i, theirs: other.slice(i, other.length - j) };
  }).sort((x, y) => y.i - x.i);
  for (const s of spans) out.splice(s.i, s.n, '<<<<<<< ours', ...mine.slice(s.i, s.i + s.n), '=======', ...s.theirs, '>>>>>>> theirs');
  const text = out.join('\n');
  // no separate line-count guard: every side passed formatOf (its line count is its writer's), and the result is written by the same writer
  return r.conflicts.length ? { ok: false, text, why: `${r.conflicts.length} row(s) changed on both sides: ${r.conflicts.map(c => c.ours[f.key]).join(', ')}` } : { ok: true, text };
}

function main(argv: string[]) {
  const [O, A, B, P = A] = argv;
  if (!O || !A || !B) { console.error('usage: node tools/merge-driver.ts <base> <ours> <theirs> [<path>] | --self-check'); return 2; }
  const ours = readFileSync(A, 'utf8');
  const r = mergeText(readFileSync(O, 'utf8'), ours, readFileSync(B, 'utf8'));
  const eol = (t: string) => ours.includes('\r\n') ? t.replace(/\n/g, '\r\n') : t;
  if (r.ok) { writeFileSync(A, eol(r.text)); return 0; }
  if (r.text !== undefined) { writeFileSync(A, eol(r.text)); console.error(`merge-driver: ${P}: CONFLICT ${r.why}`); return 1; }
  // refused: plain text merge of the original sides (conflict markers on overlap), so a reformat is never merged row-wise
  console.error(`merge-driver: ${P}: keyed merge refused (${r.why}); text merge instead`);
  try { execFileSync('git', ['merge-file', '-L', 'ours', '-L', 'base', '-L', 'theirs', A, O, B], { windowsHide: true, stdio: 'ignore' }); return 0; } catch { return 1; }
}

function selfCheck() {
  let fails = 0;
  const ok = (c: boolean, what: string) => { if (!c) { fails++; console.error(`self-check FAILED: ${what}`); } };
  const b = (...rs: [string, number][]) => BUILDS.text(rs.map(([name, v]) => ({ name, v })));
  const base = b(['a', 1], ['b', 1], ['c', 1]);
  // ours changes a, adds x after b; theirs changes c, adds y after a; both keep b
  const m = mergeText(base, b(['a', 2], ['b', 1], ['x', 1], ['c', 1]), b(['a', 1], ['y', 1], ['b', 1], ['c', 3]));
  ok(m.ok && m.text === b(['a', 2], ['y', 1], ['b', 1], ['x', 1], ['c', 3]), `one-sided changes and both adds kept in place: ${m.text}`);
  // a row one side deleted stays (never drops a key); a row both sides changed the same way is no conflict
  const d = mergeText(base, b(['a', 5], ['c', 1]), b(['a', 5], ['b', 1], ['c', 1]));
  ok(d.ok && d.text === b(['a', 5], ['b', 1], ['c', 1]), `delete does not carry, equal change merges: ${d.text}`);
  const d2 = mergeText(base, b(['a', 1], ['b', 1], ['c', 1]), b(['a', 1], ['c', 1]));
  ok(d2.ok && d2.text === base, 'theirs delete does not carry');
  // both changed b: conflict with markers around the one row, the rest merged
  const c = mergeText(base, b(['a', 2], ['b', 2], ['c', 1]), b(['a', 1], ['b', 3], ['c', 3]));
  ok(!c.ok && !!c.text && /b/.test(c.ok ? '' : c.why) && c.text.includes('<<<<<<< ours\n  {"name":"b","v":2},\n=======\n  {"name":"b","v":3},\n>>>>>>> theirs') && c.text.includes('{"name":"c","v":3}'), `conflict markers on the one row: ${c.text}`);
  // format guards: a reformat (pretty-printed builds), a duplicate key, a row without its key, mixed formats all refuse
  const pretty = JSON.stringify({ builds: [{ name: 'a', v: 1 }] }, null, 2) + '\n';
  ok(typeof formatOf(pretty) === 'string' && /reformatted/.test(formatOf(pretty) as string), 'reformatted builds.json refused');
  ok(typeof formatOf(b(['a', 1], ['a', 2])) === 'string', 'duplicate key refused');
  ok(typeof formatOf('[\n  {\n    "x": 1\n  }\n]\n') === 'string', 'row without id refused');
  ok(typeof formatOf('{"a":1}') === 'string' && typeof formatOf('nope') === 'string', 'not a row file refused');
  ok(formatOf(b(['a', 1]).replace(/\n/g, '\r\n')) === BUILDS, 'CRLF of the right format accepted');
  const arr = (...rs: [string, number][]) => ARRAY.text(rs.map(([id, v]) => ({ id, v })));
  ok(!mergeText(base, base, arr(['a', 1])).ok, 'mixed formats refused');
  ok(formatOf(arr(['a', 1])) === ARRAY && typeof formatOf(JSON.stringify([{ id: 'a' }])) === 'string', 'repros format: 2-space only');
  const r = mergeText(arr(['a', 1], ['b', 1]), arr(['a', 2], ['b', 1]), arr(['a', 1], ['b', 1], ['z', 1]));
  ok(r.ok && r.text === arr(['a', 2], ['b', 1], ['z', 1]), `repros rows by id: ${r.text}`);
  const two = mergeText(base, b(['a', 2], ['b', 2], ['c', 1]), b(['a', 3], ['b', 3], ['c', 1]));
  ok(!two.ok && two.text?.split('<<<<<<< ours').length === 3 && two.text.includes('=======\n  {"name":"a","v":3},\n>>>>>>> theirs\n<<<<<<< ours\n  {"name":"b","v":2},'), `two conflicts, each marked: ${two.text}`);
  const rc = mergeText(arr(['a', 1]), arr(['a', 2]), arr(['a', 3]));
  ok(!rc.ok && !!rc.text && rc.text.includes('<<<<<<< ours\n    "v": 2\n=======\n    "v": 3\n>>>>>>> theirs'), `repros conflict narrowed to the changed lines: ${rc.text}`);
  // end to end through main and git merge-file: a refused merge leaves a text merge; CRLF ours stays CRLF
  const dir = mkdtempSync(join(tmpdir(), 'merge-driver-'));
  try {
    const w = (n: string, t: string) => { writeFileSync(join(dir, n), t); return join(dir, n); };
    const o = w('o', base), a = w('a', b(['a', 2], ['b', 1], ['c', 1]).replace(/\n/g, '\r\n')), t = w('t', b(['a', 1], ['b', 1], ['c', 3]));
    ok(main([o, a, t, 'docs/data/builds.json']) === 0 && readFileSync(a, 'utf8') === b(['a', 2], ['b', 1], ['c', 3]).replace(/\n/g, '\r\n'), 'main merges and keeps CRLF');
    const a2 = w('a2', pretty), t2 = w('t2', b(['a', 2]));
    ok(main([w('o2', b(['a', 1])), a2, t2]) === 1 && readFileSync(a2, 'utf8').includes('<<<<<<<'), 'refused merge falls back to a text merge with markers');
  } finally { rmSync(dir, { recursive: true, force: true }); }
  if (fails) process.exit(1);
  console.log('merge-driver self-check ok');
}

if (import.meta.main ?? process.argv[1]?.replaceAll('\\', '/').endsWith('tools/merge-driver.ts')) {
  if (process.argv.includes('--self-check')) selfCheck();
  else process.exit(main(process.argv.slice(2)));
}
