// Which hooks of a branch sit on a method that a gameplay core mod replaces, and does the branch's document say so (docs/11902)?
// Such a hook meets another body than EA's on many players' games: a copy of EA's body loses what the mod does more, a correction
// of EA's result is made twice. Input: docs/data/swap-stack-audit.csv (every Patch of ts3fixes, kept complete by its own gate) and
// docs/data/mod-method-diff.csv (docs/218: names and hashes of the methods the mod changes, no code).
//
//   node tools/static/coremod-check.ts [--repo <dir>] [--base <rev>] [--list] [<rev>...]
//     no <rev>: the working tree. Reported are the hooks that <base> (default upstream/main) does not have.
//     --list   every hook on a changed method, the base's too, and no gate (exit 0)
//   node tools/static/coremod-check.ts --self-check
// A target whose type is computed at run time is listed as "look by hand", never a FAIL.
//
// FAIL (exit 1) for a hook on a changed method when no document changed by the branch has a section that names the method and the
// core mod, or when such a sentence says that the mod does not change it. Methods are matched by type and name, not by overload:
// a hook on another overload is listed too; one line in the document settles it.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const argv = process.argv.slice(2);
const val = (n: string, d: string) => { const i = argv.indexOf(n); return i >= 0 ? argv.splice(i, 2)[1] : d; };
const REPO = resolve(val('--repo', join(import.meta.dirname, '..', '..')));
const BASE = val('--base', 'upstream/main');
const MOD = /simler90|core[- ]mod/i;
const DENY = /\b(does not|doesn't|do not|did not|never)\s+(change|patch|replace|touch|modify|rewrite)|\b(is|are) not (changed|patched|replaced|touched|modified)|\bunchanged (in|by)\b|\bpatches only\b/i;

export function csv(text: string): string[][] {
  const rows: string[][] = []; let row: string[] = [], cell = '', q = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (q) { if (c === '"') { if (text[i + 1] === '"') { cell += '"'; i++; } else q = false; } else cell += c; }
    else if (c === '"') q = true;
    else if (c === ',') { row.push(cell); cell = ''; }
    else if (c === '\n') { row.push(cell.replace(/\r$/, '')); rows.push(row); row = []; cell = ''; }
    else cell += c;
  }
  if (cell || row.length) { row.push(cell); rows.push(row); }
  return rows;
}
// "Sims3.X.Outer+Inner" and "Outer.Inner" -> "Outer.Inner"; the last names decide
const tail = (t: string) => t.replace(/\+/g, '.').split('.');
export const sameType = (full: string, short: string) => { const a = tail(full), b = tail(short); return b.every((x, i) => a[a.length - b.length + i] === x); };
const bare = (m: string) => m.replace(/\(.*$/s, '');

export type Hook = { hook: string; target: string; method: string; file: string };
const hooksOf = (t: string): Hook[] => csv(t).slice(1).filter((r) => r.length > 4).map((r) => ({ hook: r[0], target: r[1], method: r[2], file: r[3] }));
const key = (h: Hook) => `${h.hook}|${h.method}`;

// a target written as a field (sKrType): the type its source line reads, nested names joined to their outer type
// (typeof(Bar.MakeDrinks).GetNestedType("Definition") -> Bar.MakeDrinks.Definition). A lone "Definition" fits hundreds of types: no match.
export function namesOf(target: string, src: string): string[] {
  let t = target;
  if (/^[sk][A-Z]\w*$/.test(target) || !/^[A-Z][\w.+]*$/.test(target)) {
    const id = target.replace(/[^\w].*$/s, ''), m = new RegExp(`\\b${id}\\s*=([^;]*);`).exec(src);
    const e = m ? m[1] : target;
    const outer = /typeof\(([\w.]+)\)(?!\.(Assembly|Module))/.exec(e)?.[1];
    t = [outer, ...[...e.matchAll(/"([\w.+]+)"/g)].map((x) => x[1])].filter(Boolean).join('.');
  }
  return !t || t === 'Definition' || /^s[A-Z]/.test(t) ? [] : [t];
}

// a document's sections, by heading
export const sections = (doc: string) => doc.split(/\n(?=#{1,6} )/);
// "no code of ... used" says nothing about the overlap
const DISCLAIM = /\b(no|not|nothing|never|neither)\b.*\b(code|used|read|copied|consulted)\b/i;
export function verdict(docs: string[], method: string): 'ok' | 'missing' | 'denied' {
  const name = new RegExp(`(^|[^\\w])${method.replace(/[.$]/g, '\\$&')}([^\\w]|$)`);
  let ok = false;
  for (const d of docs) for (const s of sections(d)) {
    if (!name.test(s)) continue;
    const said = s.replace(/\n(?!\s*[-*|\d]|\n)\s*/g, ' ').split(/(?<=[.;])\s+|\n/).filter((l) => MOD.test(l) && !DISCLAIM.test(l));
    // a denial counts when it names the method, or names none ("it does not patch this method")
    if (said.some((l) => DENY.test(l) && (name.test(l) || !/`\w+/.test(l)))) return 'denied';
    if (said.length) ok = true;
  }
  return ok ? 'ok' : 'missing';
}

if (argv.includes('--self-check')) {
  assert.deepEqual(csv('a,b\n"x,1","q""r"\r\n'), [['a', 'b'], ['x,1', 'q"r']]);
  assert(sameType('Sims3.G.Outer+Inner', 'Outer.Inner') && sameType('Sims3.G.Phone', 'Phone') && !sameType('Sims3.G.SmartPhone', 'Phone'));
  assert.deepEqual(namesOf('sKr', 'static readonly Type sKr = A.GetType("Sims3.G.Kill");'), ['Sims3.G.Kill']);
  assert.deepEqual(namesOf('Phone', ''), ['Phone']);
  assert.deepEqual(namesOf('sBar', 'static readonly Type sBar = typeof(Bar.MakeDrinks).GetNestedType("Definition", kAll);'), ['Bar.MakeDrinks.Definition']);
  assert.deepEqual(namesOf('Definition', ''), []);
  assert.deepEqual(namesOf('sKs', 'Type sKs = typeof(Lot).Assembly.GetType("Sims3.G.Kill");'), ['Sims3.G.Kill']);
  assert.equal(verdict(['# 1\nPhone.FindIt\n## Overlap\nA gameplay core mod replaces `Phone.FindIt`, too.'], 'FindIt'), 'ok');
  assert.equal(verdict(['# 1\n`FindIt` is hooked.\n## Overlap\nNo core mod code used.'], 'FindIt'), 'missing');
  assert.equal(verdict(['## Overlap\nThe core mod (simler90) does not change `FindIt`.'], 'FindIt'), 'denied');
  assert.equal(verdict(['# 1\n`FindIt` is hooked.\n\n- No simler90 code read.'], 'FindIt'), 'missing');
  assert.equal(verdict(['# 1\n`FindIt` is hooked.\nsimler90 does not patch this method.'], 'FindIt'), 'denied');
  assert.equal(verdict(['# 1\nThe core mod replaces `FindIt`. The core mod does not change `Run`.'], 'FindIt'), 'ok');
  assert.equal(verdict(['## Overlap\nThe core mod changes `FindIt`. It does not change `Other`.'], 'FindIt'), 'ok');
  assert.equal(verdict(['## Overlap\nThe core mod changes `FindItAll`.'], 'FindIt'), 'missing');
  console.log('coremod-check self-check: PASS');
  process.exit(0);
}

const git = (...a: string[]) => execFileSync('git', a, { cwd: REPO, encoding: 'utf8', maxBuffer: 256 << 20, windowsHide: true });
const read = (rev: string | null, f: string) => { try { return rev ? git('show', `${rev}:${f}`) : existsSync(join(REPO, f)) ? readFileSync(join(REPO, f), 'utf8') : ''; } catch { return ''; } };
const list = argv.includes('--list');
const revs: (string | null)[] = argv.filter((a) => !a.startsWith('--'));
if (!revs.length) revs.push(null);
const changed = csv(read(null, 'docs/data/mod-method-diff.csv') || read(BASE, 'docs/data/mod-method-diff.csv')).slice(1).filter((r) => /simler90/.test(r[0]) && r[6] === 'yes').map((r) => ({ type: r[2], method: bare(r[3]), id: `${r[2]}::${bare(r[3])}` }));
assert(changed.length, 'mod-method-diff.csv has no row of the core mod');
const AUDIT = 'docs/data/swap-stack-audit.csv';
const old = new Set(list ? [] : hooksOf(read(BASE, AUDIT)).map(key));
let bad = 0;
for (const rev of revs) {
  const hits: { h: Hook; id: string }[] = [], look: Hook[] = [];
  for (const h of hooksOf(read(rev, AUDIT))) {
    if (old.has(key(h))) continue;
    const by = changed.filter((c) => c.method === h.method);
    if (!by.length) continue;
    const names = namesOf(h.target, read(rev, `mods/ts3fixes/src/${h.file}`));
    if (!names.length) { look.push(h); continue; }
    const c = by.find((x) => names.some((n) => sameType(x.type, n)));
    if (c) hits.push({ h, id: c.id });
  }
  const mb = list ? '' : git('merge-base', BASE, rev ?? 'HEAD').trim();
  const files = list ? [] : [...git('diff', '--name-only', mb, ...(rev ? [rev] : []), '--', 'docs').split('\n'), ...(rev ? [] : git('ls-files', '-o', '--exclude-standard', 'docs').split('\n'))];
  const docs = [...new Set(files)].filter((f) => /^docs\/\d+.*\.md$/.test(f)).map((f) => read(rev, f));
  let n = 0;
  for (const { h, id } of hits) {
    const v = list ? 'ok' : verdict(docs, h.method);
    if (v !== 'ok') { bad++; n++; }
    console.log(`${list ? 'HOOK' : v === 'ok' ? 'ok  ' : 'FAIL'} ${id}  ${h.hook} (${h.file})${v === 'missing' ? ': no document of this branch says what happens beside the core mod' : v === 'denied' ? ': the document says the core mod does not change it, it does' : ''}`);
  }
  if (look.length) console.log(`look by hand, target computed at run time: ${look.map((h) => `${h.hook} (${h.target}.${h.method})`).join(', ')}`);
  console.log(`coremod-check ${rev ?? 'working tree'}: ${hits.length} hooks on methods the core mod changes, ${n} FAIL`);
}
process.exit(bad ? 1 : 0);
