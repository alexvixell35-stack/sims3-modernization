// Hook methods that can sleep on a saved Sim stack keep their source as in the last release (docs/1016 §14.2, EA request
// 2026-12-14): the game matches a saved frame by the method's IL checksum (docs/242 §2), so a changed body restarts every Sim
// asleep in it once, on the first load after the update. No game files needed: the source at HEAD against `git show <base>:<path>`.
// Source equality is a proxy for IL equality (same compiler and options); a body that only changes whitespace or comments passes.
//   node tools/selftest/hookbodies/run.ts [--base=<ref>] [--self-check] [--verbose]   (--verbose: the new methods and the names without a body)   (default base: the v0.3.5 tag, else release/v035-final-6 on origin or dev, else its commit 06fe70f0b4)
// Methods: every hook entry method the patch table names (`typeof(Hook), "Method", "Stub")` in mods/ts3fixes/src, the stub
// included), and every method of the hooks that can sleep on a stack: Fixes.sSmAllowed in SaveStackHooks.cs plus EXTRA below.
// A changed method FAILs unless the class keeps the base body under another name (`PlanHook_v034`: normalized source equal but for
// the name, per overload; SsRemap lands the old frame there by checksum, docs/1021-old-hook-bodies.md) or allow.txt lists
// it (`Class.Method[@ref]  reason`). A const the body names with another value is a changed body (inlined operand). Local types
// (the checksum skips locals): a struct of ours that the locals use changed its fields, or an allowed body declares other local
// types: FAIL unless `Class.Method#locals` is allowed. A method new since the base passes. A missing base ref FAILs, except
// with CI set (a shallow clone): then one SKIP line.
// Kept copies: every `X_v0AB` must equal X at the tag v0.A.B. A plain git merge can match the copy with the live X of the other
// branch and put a change into the copy, without a conflict: the change is then in the tree and never runs. Compared with the tags, so
// this part also runs on GitHub (CI set: a missing tag is fetched), on the merge result of a PR and on main after each merge. Mutants: marker lines below, default check.
import { execFileSync } from 'node:child_process';
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = 'mods/ts3fixes/src';
const ALLOW = join(import.meta.dirname, 'allow.txt');
// v0.3.5's release branch: on the public clone, else on the dev remote, else its commit
const DEFAULT_BASES = ['v0.3.5', 'origin/release/v035-final-6', 'dev/release/v035-final-6', '06fe70f0b4'];  // the v0.3.5 players have (final-6, hash 0140b3c5; final-3 was not shipped)
// The first of them this clone has; none: the first, so the message names it.
// mutant: ["only the first default base tried", "refs.find(has) ??", "refs.slice(0, 1).find(has) ??"]
export function pickBase(refs: string[], has: (ref: string) => boolean): string { return refs.find(has) ?? refs[0]; }
// hooks that can sleep on a stack but are not on sSmAllowed (docs/1016 §14.3, the EA request of 2026-12-14)
export const EXTRA = ['GoHomeHook', 'VirtualHomeHook', 'RouteBackoffHook', 'BuRouteHook'];

// mutant: ["comments kept", "out += ' '.repeat(j - i); i = j; continue;  // line comment", "out += s.slice(i, j); i = j; continue;"]
// mutant: ["strings blanked", "out += keepStrings ? s.slice(i, e) : ' '.repeat(e - i);", "out += ' '.repeat(e - i);"]
// mutant: ["whitespace kept", "out += ' '; i = j;", "out += s.slice(i, j); i = j;"]
// mutant: ["string spaces collapsed", "if (e > 0) { out += s.slice(i, e); i = e; continue; }", ""]
// mutant: ["nested member taken", "if (c.depth[m.index] !== inner) continue;", ""]
// mutant: ["a call taken for a declaration", "if (code[k] !== '{') continue;", ""]
// mutant: ["changed body passes", "const lost = was.filter(d => !now.includes(d));", "const lost: string[] = [];"]
// mutant: ["allow list ignored", "const why = allow.get(key);", "const why = undefined;"]
// mutant: ["new method fails", "if (!was.length) { out.added.push(key); continue; }", "if (!was.length) { out.changed.push(key); continue; }"]
// mutant: ["kept copy ignored", "if (kept.every(k => k != null)) out.kept", "if (false) out.kept"]
// mutant: ["one kept overload enough", "kept.every(k => k != null)", "kept.some(k => k != null)"]
// mutant: ["kept name not swapped back", "d.replace(m + '(', () => name + '(') === decl", "d === decl"]
// mutant: ["const change ignored", "if (consts.length) {", "if (false) {"]
// mutant: ["local const counted", "if (depth[open + m.index!] !== depth[open] + 1) continue;", ""]
// mutant: ["const of another class", "if (has(c + '.' + id)) return c + '.' + id;", "for (const k of [...base.values.keys(), ...head.values.keys()]) if (k.endsWith('.' + id)) return k;"]
// mutant: ["enclosing class not searched", "for (const p of [...(base.parents.get(c) ?? []), ...(head.parents.get(c) ?? [])]) { const r = find(p, id, seen); if (r) return r; }", ""]
// mutant: ["qualified const not read", "if (has(parts[i] + '.' + parts[i + 1])) keys.push(parts[i] + '.' + parts[i + 1]);", ";"]
// mutant: ["struct change ignored", "if (structSig(sb, t) !== structSig(sh, t)) bad.push", "if (false) bad.push"]
// mutant: ["allowed body's local types not compared", "if (a !== b) bad.push(`local types", "if (false) bad.push(`local types"]
// mutant: ["locals allow ignored", "const lw = allow.get(key + '#locals');", "const lw = undefined;"]
// mutant: ["declarators counted once", "else if (d === 0 && ch === ',') n++;", ""]
// mutant: ["parameters read as locals", "body = code.slice(code.indexOf('{'))", "body = code"]
// mutant: ["keywords read as types", "if (KW.test(m[2]) || KW.test(m[3])) continue;", ""]
// mutant: ["struct field types not followed", "if (t) todo.push(", "if (false) todo.push("]
// mutant: ["static field counted in a struct", "if (f && !/\\b(static|const)\\b/.test(f) && !f.includes('('))", "if (f && !f.includes('('))"]
// mutant: ["allow line of another base", "if (r[2] === undefined || r[2] === ref) m.set", "m.set"]
// mutant: ["only entry methods", "for (const c of sleepers) for (const n of methodNames(classes.get(c)!)) want(c, n);", ""]
// mutant: ["modifiers not compared", "let st = m.index; while (st > 0 && !';{}'.includes(code[st - 1])) st--;", "let st = m.index;"]
// mutant: ["stub not compared", "if (m[3]) want(m[1], m[3]);", ""]
// mutant: ["edited copy passes", "if (!was.includes(d.replace(m + '(', () => t[1] + '('))) bad.push", "if (false) bad.push"]
// mutant: ["last suffix not taken off alone", "/^(\\w+)_v0(\\d)(\\d)$/", "/^(\\w+?)_v0(\\d)(\\d)/"]
// mutant: ["sSmAllowed not read", "for (const t of allowed[1].matchAll(/typeof\\((\\w+)\\)/g)) sleepers.add(t[1]);", ";"]

// The end of a string or char literal that starts at i, else -1.
function literalEnd(s: string, i: number): number {
  const c = s[i];
  if (c === '@' && s[i + 1] === '"') {
    let j = i + 2;
    while (j < s.length) { if (s[j] === '"') { if (s[j + 1] === '"') { j += 2; continue; } return j + 1; } j++; }
    return j;
  }
  if (c !== '"' && c !== "'") return -1;
  let j = i + 1;
  while (j < s.length) { if (s[j] === '\\') { j += 2; continue; } if (s[j] === c || s[j] === '\n') return j + 1; j++; }
  return j;
}

// Comments blanked (same length, line breaks kept); with keepStrings false also string and char literals, for structure.
export function mask(s: string, keepStrings: boolean): string {
  let out = '', i = 0;
  while (i < s.length) {
    const c = s[i], d = s[i + 1];
    if (c === '/' && d === '/') { let j = s.indexOf('\n', i); if (j < 0) j = s.length; out += ' '.repeat(j - i); i = j; continue;  // line comment
    }
    if (c === '/' && d === '*') { let j = s.indexOf('*/', i + 2); j = j < 0 ? s.length : j + 2; out += s.slice(i, j).replace(/[^\n]/g, ' '); i = j; continue; }
    const e = literalEnd(s, i);
    if (e > 0) { out += keepStrings ? s.slice(i, e) : ' '.repeat(e - i); i = e; continue; }
    out += c; i++;
  }
  return out;
}

function depths(code: string): Int32Array {
  const d = new Int32Array(code.length + 1);
  let n = 0;
  for (let i = 0; i < code.length; i++) { d[i] = n; if (code[i] === '{') n++; else if (code[i] === '}') n--; }
  d[code.length] = n;
  return d;
}
function close(code: string, open: number): number { let d = 0; for (let i = open; i < code.length; i++) { if (code[i] === '{') d++; else if (code[i] === '}' && --d === 0) return i; } return -1; }

// Text with comments blanked: whitespace runs to one space, none next to punctuation; string literals stay as they are.
export function normalize(s: string): string {
  let out = '', i = 0;
  while (i < s.length) {
    const e = literalEnd(s, i);
    if (e > 0) { out += s.slice(i, e); i = e; continue; }
    if (/\s/.test(s[i])) {
      let j = i; while (j < s.length && /\s/.test(s[j])) j++;
      const prev = out[out.length - 1], next = s[j];
      if (prev !== undefined && next !== undefined && /\w/.test(prev) && /\w/.test(next)) { out += ' '; i = j; }
      else i = j;
      continue;
    }
    out += s[i]; i++;
  }
  return out;
}

// A source file's classes: name -> [{ code (comments and strings blanked), text (comments blanked), depth, open, end }]
type Cls = { code: string; text: string; depth: Int32Array; open: number; end: number };
export function classesOf(src: string, into = new Map<string, Cls[]>()): Map<string, Cls[]> {
  const text = mask(src, true), code = mask(src, false), depth = depths(code);
  for (const m of code.matchAll(/\b(?:class|struct)\s+(\w+)[^{;()]*\{/g)) {
    const open = m.index! + m[0].length - 1, end = close(code, open);
    if (end < 0) continue;
    if (!into.has(m[1])) into.set(m[1], []);
    into.get(m[1])!.push({ code, text, depth, open, end });
  }
  return into;
}

// The member declarations named `name` directly in the class (not in a nested one), modifiers through body, normalized: one
// entry per overload.
export function methodDecls(cs: Cls[] | undefined, name: string): string[] {
  const found: string[] = [];
  if (!cs) return found;
  for (const c of cs) {
    const { code } = c, inner = c.depth[c.open] + 1;
    const re = new RegExp(`(?<![\\w.])${name}\\s*\\(`, 'g');
    re.lastIndex = c.open;
    for (let m = re.exec(code); m && m.index < c.end; m = re.exec(code)) {
      if (c.depth[m.index] !== inner) continue;
      let k = m.index + m[0].length, p = 1;
      while (k < code.length && p > 0) { if (code[k] === '(') p++; else if (code[k] === ')') p--; k++; }
      while (k < code.length && /\s/.test(code[k])) k++;
      if (code[k] !== '{') continue;
      let st = m.index; while (st > 0 && !';{}'.includes(code[st - 1])) st--;  // modifiers, return type and attributes too
      found.push(normalize(c.text.slice(st, close(code, k) + 1)));
    }
  }
  return found;
}
export function methodText(cs: Cls[] | undefined, name: string): string | null {
  const d = methodDecls(cs, name);
  return d.length ? d.join('\n') : null;
}

// The method of the class that keeps the released body `decl` of `name` under another name (the landing place of an old
// frame: SsRemap finds it by the IL checksum, docs/1021-old-hook-bodies.md): its normalized declaration equals `decl` but for the name.
export function keptAs(cs: Cls[] | undefined, name: string, decl: string): string | null {
  if (!cs) return null;
  for (const m of methodNames(cs)) {
    if (m === name) continue;
    for (const d of methodDecls(cs, m)) if (d.replace(m + '(', () => name + '(') === decl) return m;
  }
  return null;
}

// Kept copies that are not the released body their name says: `X_v036` against X at v0.3.6 (`release` gives a tag's classes).
export function dirtyCopies(head: Map<string, Cls[]>, release: (tag: string) => Map<string, Cls[]>): { bad: string[]; copies: number } {
  const bad: string[] = [];
  let copies = 0;
  for (const [c, cs] of head) for (const m of methodNames(cs)) {
    const t = /^(\w+)_v0(\d)(\d)$/.exec(m);
    if (!t) continue;
    const tag = `v0.${t[2]}.${t[3]}`, was = methodDecls(release(tag).get(c), t[1]);
    for (const d of methodDecls(cs, m)) { copies++; if (!was.includes(d.replace(m + '(', () => t[1] + '('))) bad.push(`${c}.${m} is not ${t[1]} of ${tag}`); }
  }
  return { bad, copies };
}

// Declared local variable types of one normalized declaration, in order, one entry per declarator (source level: no compiler
// temporaries, no foreach enumerators, `var` stays `var`, lambda parameters count as locals).
const KW = /^(return|throw|else|goto|case|new|await|yield|using|break|continue|do|in|is|as|typeof|sizeof|ref|out|params|lock|default|checked|unchecked|const|static|readonly|volatile)$/;
export function localTypes(decl: string): string[] {
  const code = normalize(mask(decl, false)), body = code.slice(code.indexOf('{'));
  const out: string[] = [];
  const re = /(^|[{};(])(?:const )?([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*(?:<[\w.,<>\[\] ]*>)?(?:\[,*\])*\??)(?: |(?<=[\]>?]))([A-Za-z_]\w*)(?=\s*(?:=|;|,|\bin\b|\)))/g;
  for (const m of body.matchAll(re)) {
    if (KW.test(m[2]) || KW.test(m[3])) continue;
    let n = 1, d = 0;
    const at = m.index! + m[0].length;
    if (/^\s*[=,]/.test(body.slice(at))) {
      for (let k = at; k < body.length; k++) {
        const ch = body[k];
        if ('({['.includes(ch)) d++; else if (')}]'.includes(ch)) { if (--d < 0) break; }
        else if (d === 0 && ch === ';') break; else if (d === 0 && ch === ',') n++;
      }
    }
    for (let i = 0; i < n; i++) out.push(m[2]);
  }
  return out;
}

// Value-type definitions of our sources: name -> instance fields in order (normalized); a changed size or layout of a struct a
// saved frame holds as a local is not in the IL checksum (EA 2026-12-14). Auto-properties and enums are not read.
export function structsOf(src: string, into = new Map<string, string[]>()): Map<string, string[]> {
  const code = mask(src, false);
  for (const m of code.matchAll(/\bstruct\s+(\w+)[^{;()]*\{/g)) {
    const open = m.index! + m[0].length - 1, end = close(code, open);
    if (end < 0) continue;
    const fields: string[] = [];
    let d = 0, seg = '';
    for (let k = open + 1; k < end; k++) {
      const ch = code[k];
      if (ch === '{') { d++; seg = ''; continue; }
      if (ch === '}') { d--; seg = ''; continue; }
      if (d > 0) continue;
      if (ch !== ';') { seg += ch; continue; }
      const f = normalize(seg); seg = '';
      if (f && !/\b(static|const)\b/.test(f) && !f.includes('(')) fields.push(f);
    }
    if (!into.has(m[1])) into.set(m[1], []);
    into.get(m[1])!.push(fields.join(';'));
  }
  return into;
}
function structSig(map: Map<string, string[]>, name: string): string { return (map.get(name) ?? []).slice().sort().join('|'); }
// Our structs a type string uses, and the structs their fields use, once each.
export function structsUsed(types: string[], map: Map<string, string[]>): string[] {
  const seen = new Set<string>(), todo = types.flatMap(t => t.match(/[A-Za-z_]\w*/g) ?? []);
  while (todo.length) {
    const n = todo.pop()!;
    if (seen.has(n) || !map.has(n)) continue;
    seen.add(n);
    for (const def of map.get(n)!) for (const f of def.split(';')) {  // a field's type, not its names
      const t = /^(?:(?:public|private|internal|protected|readonly|volatile|new|unsafe|fixed) )*([\w.]+(?:<[^>]*>)?)/.exec(f);
      if (t) todo.push(...(t[1].match(/[A-Za-z_]\w*/g) ?? []));
    }
  }
  return [...seen].sort();
}

// Named constants declared as class members: "Class.name" -> the values (partial classes and same-named classes merge), plus
// each class's enclosing classes. A const is inlined, so its value is an IL operand of every body that names it: a changed value
// changes that body's checksum although its source is the same. Enum members are not read.
export type Consts = { values: Map<string, Set<string>>; parents: Map<string, Set<string>> };
export function constsOf(src: string, into: Consts = { values: new Map(), parents: new Map() }): Consts {
  const code = mask(src, true), blank = mask(src, false), depth = depths(blank);
  const spans: [string, number, number][] = [];
  for (const m of blank.matchAll(/\b(?:class|struct)\s+(\w+)[^{;()]*\{/g)) {
    const open = m.index! + m[0].length - 1, end = close(blank, open);
    if (end > 0) spans.push([m[1], open, end]);
  }
  for (const [n, open, end] of spans) {
    if (!into.parents.has(n)) into.parents.set(n, new Set());
    for (const [p, o2, e2] of spans) if (o2 < open && end < e2 && depth[open] === depth[o2] + 1) into.parents.get(n)!.add(p);
    for (const m of code.slice(open, end).matchAll(/\bconst\s+[\w.<>\[\]?]+\s+([^;]+);/g)) {
      if (depth[open + m.index!] !== depth[open] + 1) continue;  // a local const is part of its body
      let d = 0, seg = '';
      const parts: string[] = [];
      for (const ch of m[1]) { if ('({['.includes(ch)) d++; else if (')}]'.includes(ch)) d--; if (ch === ',' && d === 0) { parts.push(seg); seg = ''; } else seg += ch; }
      parts.push(seg);
      for (const p of parts) {
        const r = /^\s*(\w+)\s*=\s*([\s\S]+)$/.exec(p);
        if (!r) continue;
        const k = n + '.' + r[1];
        if (!into.values.has(k)) into.values.set(k, new Set());
        into.values.get(k)!.add(normalize(r[2]));
      }
    }
  }
  return into;
}
// The consts a body of class `cls` names whose value differs between base and head (resolved through the enclosing classes).
export function constsChanged(decl: string, cls: string, base: Consts, head: Consts): string[] {
  const out = new Set<string>(), code = normalize(mask(decl, false));
  const has = (k: string) => base.values.has(k) || head.values.has(k);
  const find = (c: string, id: string, seen = new Set<string>()): string | null => {
    if (seen.has(c)) return null;
    seen.add(c);
    if (has(c + '.' + id)) return c + '.' + id;
    for (const p of [...(base.parents.get(c) ?? []), ...(head.parents.get(c) ?? [])]) { const r = find(p, id, seen); if (r) return r; }
    return null;
  };
  const keys: string[] = [];
  for (const m of code.matchAll(/(?<![\w.])[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*/g)) {
    const parts = m[0].split('.');
    const first = find(cls, parts[0]);
    if (first) keys.push(first);
    for (let i = 0; i + 1 < parts.length; i++) if (has(parts[i] + '.' + parts[i + 1])) keys.push(parts[i] + '.' + parts[i + 1]);
  }
  for (const k of keys) {
    const a = [...(base.values.get(k) ?? [])].sort().join('|'), b = [...(head.values.get(k) ?? [])].sort().join('|');
    if (a !== b) out.add(k);
  }
  return [...out].sort();
}

// Every method declared directly in the class.
export function methodNames(cs: Cls[]): string[] {
  const names = new Set<string>();
  for (const c of cs) {
    const inner = c.depth[c.open] + 1, re = /(?<![\w.])(\w+)\s*\([^()]*(?:\([^()]*\)[^()]*)*\)\s*\{/g;
    re.lastIndex = c.open;
    for (let m = re.exec(c.code); m && m.index < c.end; m = re.exec(c.code)) {
      if (c.depth[m.index] !== inner) continue;
      if (!/^(if|for|foreach|while|switch|catch|using|lock|fixed|return|new|base|this|get|set)$/.test(m[1])) names.add(m[1]);
    }
  }
  return [...names];
}

// The methods to compare: [class, method] pairs, from the sources at HEAD.
export function targets(files: string[], classes: Map<string, Cls[]>, extra: string[] = EXTRA): [string, string][] {
  const out: [string, string][] = [], seen = new Set<string>();
  const want = (c: string, n: string) => { const k = c + '.' + n; if (!seen.has(k)) { seen.add(k); out.push([c, n]); } };
  const sleepers = new Set(extra);
  for (const f of files) {
    const code = mask(f, true);
    for (const m of code.matchAll(/typeof\((\w+)\)\s*,\s*"(\w+)"\s*,\s*(?:"(\w+)"|null)\s*\)/g)) {
      want(m[1], m[2]);
      if (m[3]) want(m[1], m[3]);
    }
    const allowed = /static readonly Type\[\] sSmAllowed =\s*\{([\s\S]*?)\};/.exec(code);
    if (allowed) for (const t of allowed[1].matchAll(/typeof\((\w+)\)/g)) sleepers.add(t[1]);
  }
  for (const c of [...sleepers].sort()) if (!classes.has(c)) throw new Error(`hook class not found at HEAD: ${c}`);
  for (const c of sleepers) for (const n of methodNames(classes.get(c)!)) want(c, n);
  return out;
}

export type Verdict = { changed: string[]; allowed: string[]; kept: string[]; locals: string[]; added: string[]; missing: string[]; compared: number; why: Map<string, string> };
export type Extra = { structs?: [Map<string, string[]>, Map<string, string[]>]; consts?: [Consts, Consts] };
export function compare(list: [string, string][], head: Map<string, Cls[]>, base: Map<string, Cls[]>, allow: Map<string, string>, x: Extra = {}): Verdict {
  const out: Verdict = { changed: [], allowed: [], kept: [], locals: [], added: [], missing: [], compared: 0, why: new Map() };
  const none: Consts = { values: new Map(), parents: new Map() };
  const [sb, sh] = x.structs ?? [new Map(), new Map()], [kb, kh] = x.consts ?? [none, none];
  for (const [c, n] of list) {
    const key = c + '.' + n;
    const now = methodDecls(head.get(c), n), was = methodDecls(base.get(c), n);
    if (!now.length) { out.missing.push(key); continue; }  // named by the table, no body here (an indirect hook name)
    if (!was.length) { out.added.push(key); continue; }
    out.compared++;
    // an old frame lands on the same body under its name, or on the released body kept under another name (SsRemap, by checksum)
    const lost = was.filter(d => !now.includes(d));
    const consts = [...new Set(was.flatMap(d => constsChanged(d, c, kb, kh)))];
    const kept = lost.map(d => keptAs(head.get(c), n, d));
    let landsOnOld = true;
    const why = allow.get(key);
    if (consts.length) {
      landsOnOld = false;
      if (why) out.allowed.push(`${key} (${why})`); else { out.changed.push(key); out.why.set(key, `const ${consts.join(', ')} changed: the IL of the body changes too`); }
    } else if (lost.length) {
      if (kept.every(k => k != null)) out.kept.push(`${key} as ${[...new Set(kept)].join(', ')}`);
      else {
        landsOnOld = false;
        if (why) out.allowed.push(`${key} (${why})`); else out.changed.push(key);
      }
    }
    // local types: a frame keeps its locals; the checksum does not see a changed struct or (for an allowed body) local type
    if (out.changed.includes(key)) continue;
    const bad: string[] = [];
    const types = was.flatMap(localTypes);
    if (!landsOnOld) {
      const a = types.join(','), b = now.flatMap(localTypes).join(',');
      if (a !== b) bad.push(`local types [${a}] -> [${b}]`);
    }
    for (const t of structsUsed(landsOnOld ? types : [...types, ...now.flatMap(localTypes)], new Map([...sb, ...sh])))
      if (structSig(sb, t) !== structSig(sh, t)) bad.push(`struct ${t} {${structSig(sb, t)}} -> {${structSig(sh, t)}}`);
    if (bad.length) {
      const lw = allow.get(key + '#locals');
      if (lw) out.allowed.push(`${key}#locals (${lw})`); else { out.locals.push(key); out.why.set(key + '#locals', bad.join('; ')); }
    }
  }
  return out;
}

// allow.txt lines: `Class.Method[#locals][@<base ref>]  reason`; a line with @<ref> counts only against that --base, so a release's
// review does not hide a later change.
export function parseAllow(text: string, ref?: string): Map<string, string> {
  const m = new Map<string, string>();
  for (const line of text.split(/\r?\n/)) {
    const l = line.trim();
    if (!l || l.startsWith('#')) continue;
    const r = /^(\w+\.\w+(?:#locals)?)(?:@(\S+))?\s+(\S.*)$/.exec(l);
    if (!r) throw new Error(`allow.txt: need "Class.Method[#locals][@ref]  reason": ${l}`);
    if (r[2] === undefined || r[2] === ref) m.set(r[1], r[3]);
  }
  return m;
}

function git(args: string[], input?: string): string {
  return execFileSync('git', args, { cwd: ROOT, encoding: 'utf8', input, maxBuffer: 512 * 1024 * 1024, stdio: ['pipe', 'pipe', 'pipe'] });
}

function baseSources(ref: string): string[] {
  const paths = git(['ls-tree', '-r', '--name-only', ref, '--', SRC]).split('\n').filter(p => p.endsWith('.cs'));
  const raw = git(['cat-file', '--batch'], paths.map(p => `${ref}:${p}`).join('\n') + '\n');
  const out: string[] = [];
  let i = 0;
  const buf = Buffer.from(raw, 'utf8');  // [guess] the blobs are UTF-8 (the repo's .cs files are)
  // header "<sha> blob <size>\n", then size bytes, then "\n"
  let pos = 0;
  while (pos < buf.length && i < paths.length) {
    const nl = buf.indexOf(10, pos), head = buf.subarray(pos, nl).toString().split(' ');
    const size = Number(head[2]);
    out.push(buf.subarray(nl + 1, nl + 1 + size).toString('utf8'));
    pos = nl + 1 + size + 1; i++;
  }
  return out;
}

function selfCheck(): void {
  let n = 0;
  const ok = (c: boolean, what: string) => { n++; if (!c) throw new Error('self-check: ' + what); };
  const base = `namespace N { public static partial class Fixes {
    public class AHook : X {
      public bool Hook(int r) { if (r > 0) { return Orig(r); } return Say("}{ // not a comment"); } // tail
      public bool Orig(int r) { return false; }
      static readonly object sProbe = Orig(1);
      class Inner { bool Hook(int q) { return true; } }
    }
    public class BHook : Y { public void Hook() { int a = 1; } public void Orig() { } }
    public class CHook : Z { public void Hook() { } public void Orig() { int b = 0; } public void Other() { } }
    static void Install() { Patch(typeof(T), "M", null, typeof(AHook), "Hook", "Orig"); Patch(typeof(T), "N",
       typeof(BHook), "Hook", null); Patch(typeof(T), "O", null, typeof(CHook), "Hook", "Orig"); }
    static readonly Type[] sSmAllowed = { typeof(AHook) };
  } }`;
  const cls = (s: string) => classesOf(s);
  const same = (a: string, b: string) => methodText(cls(a).get('AHook'), 'Hook') === methodText(cls(b).get('AHook'), 'Hook');
  ok(mask('a // b\nc', false) === 'a     \nc', 'line comment blanked');
  ok(mask('x = "a//b";', true) === 'x = "a//b";', 'string kept');
  ok(mask('x = @"a""}"; y', false) === 'x =        ; y', 'verbatim string blanked');
  ok(mask('a /* b\n c */ d', false) === 'a     \n      d', 'block comment blanked');
  ok(methodText(cls(base).get('AHook'), 'Hook')!.includes('"}{ // not a comment"'), 'braces in a string');
  ok(!methodText(cls(base).get('AHook'), 'Hook')!.includes('\n'), 'nested class member not taken');
  ok(same(base, base.replace('if (r > 0) {', 'if(r>0)\n        {  /* why */')), 'whitespace and comments ignored');
  ok(!same(base, base.replace('not a comment', 'not a comment!')), 'string change seen');
  ok(!same(base, base.replace('return Orig(r); }', 'Log(); return Orig(r); }')), 'added line seen');
  ok(!same(base, base.replace('if (r > 0)', 'if (r >= 0)')), 'operator change seen');
  ok(normalize('return  a ;') === 'return a;', 'normalize');
  ok(normalize('int  x = "a  b" ;') === 'int x="a  b";', 'normalize keeps string spaces');
  ok(normalize('a\n\t b') === 'a b', 'normalize keeps word breaks');
  const keys = targets([base], cls(base), []).map(([c, m]) => c + '.' + m).sort().join(',');
  ok(keys === 'AHook.Hook,AHook.Orig,BHook.Hook,CHook.Hook,CHook.Orig', 'targets: ' + keys);
  ok(methodText(cls(base).get('AHook'), 'Orig') === 'public bool Orig(int r){return false;}', 'a call is no declaration: ' + methodText(cls(base).get('AHook'), 'Orig'));
  ok(targets([base], cls(base), ['BHook']).map(([c, m]) => c + '.' + m).sort().join(',') === 'AHook.Hook,AHook.Orig,BHook.Hook,BHook.Orig,CHook.Hook,CHook.Orig', 'extra hook: every method');
  let threw = false; try { targets([base], cls(base), ['NoHook']); } catch { threw = true; }
  ok(threw, 'a listed hook class that is not found fails');
  const both = (a: string, b: string, allow = new Map<string, string>()) => compare(targets([a], cls(a), []), cls(a), cls(b), allow);
  let v = both(base, base);
  ok(v.changed.length === 0 && v.compared === 5, 'unchanged: ' + JSON.stringify(v));
  v = both(base.replace('int a = 1;', 'int a = 2;'), base);
  ok(v.changed.join() === 'BHook.Hook', 'entry change: ' + v.changed);
  v = both(base.replace('int a = 1;', 'int a = 2;'), base, new Map([['BHook.Hook', 'reviewed']]));
  ok(v.changed.length === 0 && v.allowed.length === 1, 'allow list');
  v = both(base.replace('public bool Orig(int r) { return false; }', 'public bool Orig(int r) { return true; }'), base);
  ok(v.changed.join() === 'AHook.Orig', 'stub change');
  ok(both(base.replace('public bool Orig(int r)', 'public virtual bool Orig(int r)'), base).changed.join() === 'AHook.Orig', 'modifier change');
  v = both(base.replace('int b = 0;', 'int b = 1;'), base);
  ok(v.changed.join() === 'CHook.Orig', 'stub of an unlisted hook: ' + v.changed);
  const helper = base.replace('public bool Orig(int r)', 'int Rule(int r) { return 1; }\n      public bool Orig(int r)');
  v = both(helper.replace('return 1;', 'return 2;'), helper);
  ok(v.changed.join() === 'AHook.Rule', 'helper of a sleeping hook: ' + v.changed);
  v = both(helper, base);
  ok(v.changed.length === 0 && v.added.join() === 'AHook.Rule', 'new method passes');
  ok(parseAllow('# c\n\nA.B  why not\n').get('A.B') === 'why not', 'allow parse');
  ok(parseAllow('A.B@v1  r\nA.C  s\nA.D#locals@v1  t\n', 'v2').size === 1 && parseAllow('A.B@v1  r\nA.D#locals@v1  t\n', 'v1').get('A.D#locals') === 't', 'allow line for one base');
  // kept released body (docs/1021-old-hook-bodies.md): an edited body passes when the released one stays as another method
  const edited = base.replace('public bool Orig(int r) { return false; }', 'public bool Orig(int r) { return true; }');
  const keptSrc = edited.replace('public bool Orig(int r) { return true; }', 'public bool Orig(int r) { return true; }\n      public bool Orig_v1(int r) {  return false; } // kept');
  v = both(keptSrc, base);
  ok(v.changed.length === 0 && v.kept.join() === 'AHook.Orig as Orig_v1', 'kept body: ' + JSON.stringify(v));
  ok(both(keptSrc.replace('{  return false; } // kept', '{ return !true; }'), base).changed.join() === 'AHook.Orig', 'kept copy edited');
  ok(both(edited.replace('public void Orig() { int b = 0; }', 'public void Orig() { int b = 0; } public bool Orig_v1(int r) { return false; }'), base).changed.join() === 'AHook.Orig', 'kept in another class');
  ok(both(keptSrc.replace('public bool Orig_v1(int r)', 'public bool Orig_v1(long r)'), base).changed.join() === 'AHook.Orig', 'kept copy with other parameters');
  const ov = base.replace('public bool Orig(int r) { return false; }', 'public bool Orig(int r) { return false; } public bool Orig(int r, int q) { return q > r; }');
  ok(both(ov.replace('public bool Orig(int r, int q)', 'public bool Orig(int r, int q) { return q < r; } public bool Orig_v1(int r, int q)'), ov).kept.join() === 'AHook.Orig as Orig_v1', 'one overload changed, kept');
  ok(both(ov.replace('return q > r;', 'return q < r;').replace('return false; } public bool Orig(int r, int q)', 'return true; } public bool Orig_v1(int r) { return false; } public bool Orig(int r, int q)'), ov).changed.join() === 'AHook.Orig', 'two overloads changed, one kept');
  ok(both(ov, base).changed.length === 0, 'a new overload passes');
  // the copy itself: a merge that puts a change into it (live body as released) fails, for a copy of a copy too
  const dirty = (h: string) => dirtyCopies(cls(h), t => cls(t === 'v0.3.5' ? base : '')).bad.join();
  const copy = (body: string) => edited.replace('public bool Orig(int r) { return true; }', `public bool Orig(int r) { return true; }\n public bool Orig_v035(int r) { ${body} }`);
  ok(dirty(base) === '' && dirty(copy('return false; /* kept */')) === '', 'released copy: ' + dirty(copy('return false;')));
  ok(dirty(copy('Log(); return false;')) === 'AHook.Orig_v035 is not Orig of v0.3.5', 'change in the copy: ' + dirty(copy('Log(); return false;')));
  ok(dirty(copy('return false;').replace('_v035', '_v036')) === 'AHook.Orig_v036 is not Orig of v0.3.6', 'copy of another release');
  ok(dirtyCopies(cls(base.replace('Orig(int r) {', 'Orig_v034_v035(int r) {')), () => cls(base.replace('Orig(int r) {', 'Orig_v034(int r) {'))).bad.length === 0, 'copy of a copy');
  // locals
  ok(localTypes('void F(int p, Sim q){int[]c=P(q);ulong t=1,u=2;foreach(Foo f in l){}try{}catch(Exception e){}for(int i=0;;){}List<Bar>x=null;return t;}').join() === 'int[],ulong,ulong,Foo,Exception,int,List<Bar>', 'local types: ' + localTypes('void F(int p, Sim q){int[]c=P(q);ulong t=1,u=2;foreach(Foo f in l){}try{}catch(Exception e){}for(int i=0;;){}List<Bar>x=null;return t;}').join());
  ok(localTypes('void F(){bool a=G(1,2),b=H(new int[]{1,2});else r=3;}').join() === 'bool,bool', 'declarators and keywords: ' + localTypes('void F(){bool a=G(1,2),b=H(new int[]{1,2});else r=3;}').join());
  const st = `namespace N { public static partial class Fixes { struct S { public int A; static int Z; public T Tt; } struct T { public int X; } struct U { public int Q; }
    public class DHook : X { public void Hook() { S s; int n = 1; } public void Orig() { } }
    static void Install() { Patch(typeof(T), "P", null, typeof(DHook), "Hook", "Orig"); } } }`;
  const lv = (a: string, b: string, allow = new Map<string, string>()) => compare(targets([a], cls(a), []), cls(a), cls(b), allow, { structs: [structsOf(b), structsOf(a)] });
  ok(lv(st, st).locals.length === 0, 'same structs');
  ok(lv(st.replace('public int A;', 'public long A;'), st).locals.join() === 'DHook.Hook', 'struct field type changed');
  ok(lv(st.replace('public int X;', 'public int X, Y;'), st).locals.join() === 'DHook.Hook', 'nested struct changed');
  ok(lv(st.replace('static int Z;', 'static long Z;'), st).locals.length === 0, 'a static field is no layout');
  ok(lv(st.replace('public int Q;', 'public long Q;'), st).locals.length === 0, 'an unused struct changed');
  ok(lv(st.replace('public int A;', 'public long A;'), st, new Map([['DHook.Hook#locals', 'r']])).allowed.join() === 'DHook.Hook#locals (r)', 'locals allowed');
  v = lv(st.replace('int n = 1;', 'long n = 1;'), st, new Map([['DHook.Hook', 'same sum']]));
  ok(v.allowed.length === 1 && v.locals.join() === 'DHook.Hook', 'allowed body, other local types: ' + JSON.stringify(v));
  ok(lv(st.replace('int n = 1;', 'int n = 2;'), st, new Map([['DHook.Hook', 'r']])).locals.length === 0, 'allowed body, same local types');
  // consts: a changed value is a changed body
  const kc = `namespace N { public static partial class Fixes { const int kA = 1; public class Q { public const int kB = 2; }
    public class EHook : X { const int kL = 3; public int Hook() { const int kIn = 4; return kA + Q.kB + kL + kIn; } public int Orig() { return 0; } }
    static void Install() { Patch(typeof(T), "P", null, typeof(EHook), "Hook", "Orig"); } } }`;
  const kv = (a: string, b: string) => compare(targets([a], cls(a), []), cls(a), cls(b), new Map(), { consts: [constsOf(b), constsOf(a)] });
  ok(kv(kc, kc).changed.length === 0, 'consts same');
  for (const [from, to, what] of [['kA = 1', 'kA = 9', 'Fixes.kA'], ['kB = 2', 'kB = 9', 'Q.kB'], ['kL = 3', 'kL = 9', 'EHook.kL']]) {
    v = kv(kc.replace(from, to), kc);
    ok(v.changed.join() === 'EHook.Hook' && v.why.get('EHook.Hook')!.includes(what), 'const changed: ' + what + ' ' + JSON.stringify([...v.why]));
  }
  const other = (v: number) => kc.replace('public int Orig() { return 0; }', `public int Orig() { return 0; } public int Other() { const int kA = ${v}; return kA; }`);
  ok(kv(other(7), other(8)).changed.length === 0, 'a local const of another method');
  const unrelated = (v: number) => `class R { const int kA = ${v}; }\n` + kc;
  ok(kv(unrelated(5), unrelated(6)).changed.length === 0, 'a same-named const of an unrelated class');
  ok(pickBase(['a', 'b', 'c'], r => r !== 'a') === 'b' && pickBase(['a', 'b'], () => true) === 'a' && pickBase(['a', 'b'], () => false) === 'a', 'default base: first one present, else the first');
  console.log(`hookbodies self-check: ${n} cases PASS`);
}

function copyCheck(): void {
  const head = new Map<string, Cls[]>(), tags = new Map<string, Map<string, Cls[]>>();
  for (const f of readdirSync(join(ROOT, SRC))) if (f.endsWith('.cs')) classesOf(readFileSync(join(ROOT, SRC, f), 'utf8'), head);
  const release = (tag: string) => {
    let m = tags.get(tag);
    if (m) return m;
    if (!hasRef(tag) && process.env.CI) try { git(['fetch', '--quiet', '--depth=1', 'origin', `+refs/tags/${tag}:refs/tags/${tag}`]); } catch { /* named below */ }
    if (!hasRef(tag)) { console.log(`hookbodies: FAIL, tag ${tag} not found, needed for the kept copies (git fetch origin tag ${tag})`); process.exit(1); }
    m = new Map(); for (const f of baseSources(tag)) classesOf(f, m);
    tags.set(tag, m);
    return m;
  };
  const { bad, copies } = dirtyCopies(head, release);
  for (const b of bad) console.log(`hookbodies: FAIL kept copy ${b}: a kept copy never runs; a merge may have put a change of the live method here. Move it to the live method and put the released text back`);
  console.log(`hookbodies: ${bad.length ? 'FAIL' : 'PASS'}, ${copies} kept copies compared with their release (${[...tags.keys()].sort().join(', ')}), ${bad.length} edited`);
  if (bad.length) process.exit(1);
}

const args = process.argv.slice(2);
const baseArg = args.find(a => a.startsWith('--base='));
const hasRef = (r: string) => { try { git(['rev-parse', '--verify', '--quiet', r + '^{commit}']); return true; } catch { return false; } };
const ref = baseArg ? baseArg.slice(7) : pickBase(DEFAULT_BASES, hasRef);
selfCheck();
if (!args.includes('--self-check')) {
  const haveRef = hasRef(ref);  // before the tags below are fetched: the comparison with the base stays as it was in CI
  copyCheck();
  if (!haveRef) {
    if (process.env.CI) { console.log(`hookbodies: SKIP, base ${ref} not in this clone (CI)`); process.exit(0); }
    console.log(`hookbodies: FAIL, base ${ref} not found (fetch it, or give --base=<ref>)`); process.exit(1);
  }
  const files = readdirSync(join(ROOT, SRC)).filter(f => f.endsWith('.cs')).sort().map(f => readFileSync(join(ROOT, SRC, f), 'utf8'));
  const now = new Map<string, Cls[]>(), sh = new Map<string, string[]>(), kh: Consts = { values: new Map(), parents: new Map() };
  for (const f of files) { classesOf(f, now); structsOf(f, sh); constsOf(f, kh); }
  const was = new Map<string, Cls[]>(), sb = new Map<string, string[]>(), kb: Consts = { values: new Map(), parents: new Map() };
  for (const f of baseSources(ref)) { classesOf(f, was); structsOf(f, sb); constsOf(f, kb); }
  const list = targets(files, now);
  const v = compare(list, now, was, parseAllow(readFileSync(ALLOW, 'utf8'), ref), { structs: [sb, sh], consts: [kb, kh] });
  // a base that is not an ancestor: a method HEAD still has as at the merge base changed on the base's side only (merge it first)
  let fork: Map<string, Cls[]> | null = null;
  if (v.changed.length) {
    let ancestor = true;
    try { git(['merge-base', '--is-ancestor', ref, 'HEAD']); } catch { ancestor = false; }
    let mb = '';
    if (!ancestor) { try { mb = git(['merge-base', ref, 'HEAD']).trim(); } catch { mb = ''; } }  // a release tag on the public history has none
    if (mb) { fork = new Map(); for (const f of baseSources(mb)) classesOf(f, fork); }
  }
  for (const k of v.kept) console.log(`hookbodies: changed, released body kept: ${k}`);
  for (const k of v.allowed) console.log(`hookbodies: changed, allowed: ${k}`);
  for (const k of v.changed) {
    const [c, n] = k.split('.');
    const side = fork && methodText(fork.get(c), n) === methodText(now.get(c), n) ? ' (changed on the base side only: HEAD is as at the merge base; merging the base fixes it)' : '';
    const why = v.why.get(k) ?? `body differs from ${ref} and the released body is not kept`;
    console.log(`hookbodies: FAIL ${k}: ${why} (a Sim asleep in it restarts once on load; keep the released body as ${n}_v<release> or list it in allow.txt)${side}`);
  }
  for (const k of v.locals) console.log(`hookbodies: FAIL ${k}: local types differ from ${ref}: ${v.why.get(k + '#locals')} (a saved frame keeps its locals; the checksum does not see this; allow.txt ${k}#locals)`);
  if (args.includes('--verbose')) console.log(`hookbodies: new: ${v.added.join(', ') || 'none'}; named without a body: ${v.missing.join(', ') || 'none'}`);
  const fail = v.changed.length + v.locals.length;
  console.log(`hookbodies: ${fail ? 'FAIL' : 'PASS'}, ${v.compared} methods compared with ${ref}, ${v.changed.length} changed, ${v.kept.length} kept, ${v.allowed.length} allowed, ${v.locals.length} with other local types, ${v.added.length} new, ${v.missing.length} named without a body here`);
  if (fail) process.exit(1);
}
