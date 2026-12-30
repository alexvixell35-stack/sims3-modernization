// Unsavable hook frames (docs/1016, docs/1041, docs/51 section 873): a hook that sleeps (calls the replaced game method, which waits)
// sits on the Sim's script stack while the game saves. A value of our own class, a compiler closure, a delegate or an enumerator
// in that frame (local, argument or evaluation-stack value live across the call) cannot be persisted: the Sim's whole save fails.
// This reads the built Ts3Fixes.dll (IL local signatures with compiler temporaries, parameter types, and a simulated evaluation
// stack at every call) and DISCOVERS the methods to check: every caller of a *Orig method, plus every method of ours that calls
// one of those (transitively), because their frames sit below it on the same stack.
// Usage: node tools/waiting-hook-locals.ts <Ts3Fixes.dll> [--allow <waiting-hooks.txt>] [--discover]
//   allow lines: allow <method id prefix> <type> # one-line proof that this method cannot be saved asleep with such a value (reason required)
//   `<type> x2`: one line for that many closure classes of ONE method; any other number of classes FAILs
//   --discover: print every checked method with its findings
//   node tools/waiting-hook-locals.ts --self-check
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { baseName, callSig, decodeAll, fieldTokType, loadStandalone, methodLocals, rva, tokenText, type Asm, type FullIns, type Method } from './managed-callgraph.ts';

const arg = (n: string, d: string) => { const i = process.argv.indexOf(n); return i > 0 ? process.argv[i + 1] : d; };

const DELEGATE_RE = /(^|[<,.])(Predicate|Func|Action|Comparison|Converter|EventHandler|MulticastDelegate|Delegate)(`\d+)?(<|$|,)/;
const OURS_RE = /Ts3Fixes\.[^<>,\[\]\s&*]+/g;
/**
 * Type rule (docs/51 section 873, PersistedClass.Init + Persist.GetPersistedTypeCode): a CLASS of ours has no [Persistable] and no
 * IPersistable, so the game refuses it; a compiler closure/iterator class, a delegate and an enumerator are refused here too; a
 * generic or array whose argument is refused is refused. Our ENUMS pass (value type: Init sets mPersistable); our STRUCTS pass the game
 * but are refused here (a save must hold no type of ours).
 * Without an assembly every type of ours counts as bad. Returns the reason or ''.
 */
export function badType(t: string, a?: Asm, seen = new Set<string>()): string {
  // EA's route goal has no [Persistable] and no interface (EA 1.69 = Steam 1.67): refused like a class of ours (docs/1016 §20).
  if (/(^|\.)RadialRangeDestination\b/.test(t)) return 'game class that cannot be saved';
  // A struct List/Dictionary enumerator is saved as a struct: only its type arguments decide (docs/handoff/sleepers-triage-1225.md).
  const em = /^System\.Collections\.Generic\.(?:List`1|Dictionary`2)\+Enumerator<(.*)>$/.exec(t);
  if (em) return badType(em[1], a, seen);
  // A closure class passes when its declaring type has exactly one (same doc, SAVE RULES) and every field passes.
  const cl = /^(.*\+)<>c__DisplayClass[0-9a-f_]+$/.exec(t);
  if (cl && a) {
    const td = a.types.find((x) => x.full === t);
    const n = a.types.filter((x) => x.full.startsWith(cl[1] + '<') && !x.full.slice(cl[1].length).includes('+')).length;  // PersistedClass.Init counts every nested class named "<...", iterators too
    if (td && n === 1 && td.fields.every((f) => f.flags & 0x10 || !badType(fieldTokTypeOf(a, f), a, seen))) return '';
  }
  if (/<>c__DisplayClass|<>c__Iterator|CS\$<>8__locals|<>c\b|<[A-Za-z0-9_]+>d__\d+/.test(t)) return 'closure';
  if (DELEGATE_RE.test(t)) return 'delegate';
  if (/Enumerator/.test(t)) return 'enumerator';
  for (const n of t.match(OURS_RE) ?? []) {
    if (!a) return 'own type';
    const td = a.types.find((x) => x.full === n);
    if (!td) return 'own type (unresolved)';
    const b = baseName(td);
    if (b === 'System.Enum') continue;
    if (b !== 'System.ValueType') { if (shell(a, td)) continue; return 'own class'; }
    return 'own struct';  // written into the save by type name (I-873-2): no type of ours in a save (docs/1016 §20)
  }
  return '';
}
import { resolveFieldToken } from './managed-callgraph.ts';
const fieldTokTypeOf = (a: Asm, f: { id: string; asm: Asm }): string => {
  // a Field row's token is 0x04000000 | (index in a.fields)+1
  return resolveFieldToken(a, 0x04000000 | (a.fields.indexOf(f as never) + 1)).type;
};
/** Hook shell (docs/51 section 873 I-873-5): our class derived (through our own classes) from a game class. The swap puts the game object in its place, so its instances are game objects at run time. */
function shell(a: Asm, td: import('./managed-callgraph.ts').TypeDef): boolean {
  if (td.methods.some((m) => isOrigName(m.name))) return true; // swap host: its *Orig stub is replaced by the game method, so its instance is the game object
  for (let t: typeof td | undefined = td, n = 0; t && n < 20; n++) { const b = baseName(t); if (b === 'System.Object' || b === '') return false; const nx = a.types.find((x) => x.full === b); if (!nx) return !/^System\./.test(b); t = nx; }
  return false;
}
/** Kept for callers of the old API: true when the type is refused with no assembly at hand. */
export const badLocal = (t: string): boolean => !!badType(t);

export type Finding = { kind: 'local' | 'arg' | 'stack' | 'this'; type: string; why: string; at?: number };
export type Report = { m: Method; findings: Finding[] };

function body(a: Asm, m: Method): { b: Buffer; p0: number; start: number; len: number } | undefined {
  if (!m.rva || (m.flags & 0x400) || (m.impl & 0x1000) || (m.flags & 0x2000)) return undefined;
  const b = a.buf, p0 = rva(a, m.rva);
  if ((b[p0] & 3) === 2) return { b, p0, start: p0 + 1, len: b[p0] >> 2 };
  return { b, p0, start: p0 + (b.readUInt16LE(p0) >> 12) * 4, len: b.readUInt32LE(p0 + 4) };
}
const isOrigName = (n: string) => /Orig$|^O$/.test(n); // O: the stub of every slot class (CloudedRhGateSlots.cs)
const isCallOp = (op: number) => op === 0x28 || op === 0x6f;
/** Methods whose IL calls a stub (named *Orig, or exactly O). */
export function callersOfOrig(a: Asm): Method[] {
  const out: Method[] = [];
  for (const m of a.methods) {
    const d = body(a, m); if (!d) continue;
    if (decodeAll(d.b, d.start, d.len).ins.some((x) => isCallOp(x.op) && /::(?:[A-Za-z0-9_]*Orig|O)\(/.test(tokenText(a, x.tok)))) out.push(m);
  }
  return out;
}
/** Seeds (callers of *Orig, never an Orig stub itself) plus every method of ours that calls a member of the set, transitively. */
export function discoverSet(a: Asm): Method[] {
  const callees = new Map<Method, Set<Method>>();
  for (const m of a.methods) {
    const d = body(a, m); if (!d) continue; const s = new Set<Method>();
    for (const x of decodeAll(d.b, d.start, d.len).ins) {
      if (!isCallOp(x.op)) continue;
      const tt = x.tok >>> 24;
      if (tt === 0x06) s.add(a.methods[(x.tok & 0xffffff) - 1]);
    }
    callees.set(m, s);
  }
  // A route plan can sleep too, without any *Orig in the frame (SemPlan, docs/1016 §20).
  const planners = a.methods.filter((m) => { const d = body(a, m); return !!d && decodeAll(d.b, d.start, d.len).ins.some((x) => isCallOp(x.op) && /Sims3\.SimIFace\.Route::PlanFromPoint\(|Gameplay\.Actors\.Sim::IsPointInLotSafelyRoutable\(/.test(tokenText(a, x.tok))); });
  // DiagRoutable plans sync (RouteBackoff refuses its START), so neither it nor its callers sleep in it.
  const syncOnly = (m: Method) => m.name === 'DiagRoutable';
  const set = new Set([...callersOfOrig(a), ...planners].filter((m) => !isOrigName(m.name) && !syncOnly(m)));
  for (let grew = true; grew;) {
    grew = false;
    for (const [m, s] of callees) if (!set.has(m) && !isOrigName(m.name) && [...s].some((c) => set.has(c))) { set.add(m); grew = true; }
  }
  for (const m of sleepHelpers(a, set)) set.add(m);
  return [...set];
}
const isSleep = (t: string) => /Simulator::Sleep\(/.test(t);
/** Helpers that sleep on behalf of a hook (docs/1016 19.2): called (directly, on the same stack) from the set and reaching
 *  Simulator::Sleep. A delegate body counts only where its creator also calls one of our methods that runs delegates: a delegate
 *  handed to a new task sleeps on that task's stack, not on the hook's. Limit: a game method that sleeps inside is not seen here. */
export function sleepHelpers(a: Asm, set: Set<Method>): Method[] {
  const calls = new Map<Method, Method[]>(), ftns = new Map<Method, Method[]>(); const sleeps = new Set<Method>(), runners = new Set<Method>();
  for (const m of a.methods) {
    const d = body(a, m); if (!d || isOrigName(m.name)) continue; const c: Method[] = [], f: Method[] = [];
    for (const x of decodeAll(d.b, d.start, d.len).ins) {
      const ftn = x.op === 0xfe06 || x.op === 0xfe07;
      if (!isCallOp(x.op) && !ftn) continue;
      const t = tokenText(a, x.tok);
      if (isSleep(t)) sleeps.add(m);
      if (/(Fn|Func|Action|Predicate|Delegate|Handler)(`\d+)?(<.*>)?::Invoke\(/.test(t)) runners.add(m);
      if (x.tok >>> 24 === 0x06) (ftn ? f : c).push(a.methods[(x.tok & 0xffffff) - 1]);
    }
    calls.set(m, c); ftns.set(m, f);
  }
  const inline = (m: Method): Method[] => [...(calls.get(m) ?? []), ...((calls.get(m) ?? []).some((c) => runners.has(c)) ? ftns.get(m) ?? [] : [])];
  for (let grew = true; grew;) {
    grew = false;
    for (const m of calls.keys()) if (!sleeps.has(m) && inline(m).some((c) => sleeps.has(c))) { sleeps.add(m); grew = true; }
  }
  const reached = new Set<Method>(set); const q = [...set];
  while (q.length) for (const c of inline(q.pop()!)) if (!reached.has(c)) { reached.add(c); q.push(c); }
  return [...reached].filter((m) => sleeps.has(m) && !set.has(m));
}

// ---- evaluation stack simulation ------------------------------------------------------------
type Eff = { pop: number; push: string[] } | 'stop';
function effect(a: Asm, m: Method, locals: string[], ps: string[], x: FullIns, st: string[]): Eff {
  const op = x.op, T = '?';
  const tokType = () => tokenText(a, x.tok);
  const arg = (i: number) => (m.flags & 0x10 ? ps[i] : i === 0 ? '<this>' : ps[i - 1]) ?? T;
  if (op >= 0x02 && op <= 0x05) return { pop: 0, push: [arg(op - 2)] };
  if (op >= 0x06 && op <= 0x09) return { pop: 0, push: [locals[op - 6] ?? T] };
  if (op >= 0x0a && op <= 0x0d) return { pop: 1, push: [] };
  if (op === 0x0e) return { pop: 0, push: [arg(x.v)] };
  if (op === 0x11) return { pop: 0, push: [locals[x.v] ?? T] };
  if (op === 0xfe09) return { pop: 0, push: [arg(x.v)] };
  if (op === 0xfe0c) return { pop: 0, push: [locals[x.v] ?? T] };
  if (op === 0x0f || op === 0x12 || op === 0xfe0a || op === 0xfe0d || (op >= 0x14 && op <= 0x23) || op === 0x72 || op === 0xd0 || op === 0xfe06 || op === 0xfe1c || op === 0x7e || op === 0x7f)
    return { pop: 0, push: [op === 0x7e ? fieldTokType(a, x.tok) : op === 0x14 ? 'null' : T] };
  if (op === 0x10 || op === 0x13 || op === 0xfe0b || op === 0xfe0e || op === 0x26 || op === 0x2c || op === 0x2d || op === 0x39 || op === 0x3a || op === 0x45 || op === 0x80 || op === 0xfe15) return { pop: 1, push: [] };
  if (op === 0x25) return { pop: 1, push: [st[st.length - 1] ?? T, st[st.length - 1] ?? T] };
  if (op === 0x28 || op === 0x6f || op === 0x73 || op === 0x29) {
    const s = callSig(a, x.tok); const n = s.params.length + (op === 0x73 || !s.hasThis ? 0 : 1) + (op === 0x29 ? 1 : 0);
    const ret = op === 0x73 ? s.owner : s.ret;
    return { pop: n, push: ret === 'void' ? [] : [ret] };
  }
  if (op === 0x2a) return 'stop';
  if (op === 0x2b || op === 0x38 || op === 0xdc || op === 0xdd || op === 0xde || op === 0x27 || op === 0xfe1a || op === 0xfe11) return op === 0x2b || op === 0x38 || op === 0xdd || op === 0xde ? { pop: 0, push: [] } : 'stop';
  if ((op >= 0x2e && op <= 0x37) || (op >= 0x3b && op <= 0x44) || (op >= 0x51 && op <= 0x56) || op === 0x70 || op === 0x7d || op === 0x81 || op === 0xdf) return { pop: 2, push: [] };
  if (op >= 0x9b && op <= 0xa2 || op === 0xa4 || op === 0xfe17 || op === 0xfe18) return { pop: 3, push: [] };
  if (op === 0x71 || op === 0x74 || op === 0x75 || op === 0xa5 || op === 0x8c) return { pop: 1, push: [op === 0x8c || op === 0x71 || op === 0xa5 ? tokType() : op === 0x74 ? tokType() : T] };
  if (op === 0x8d) return { pop: 1, push: [tokType() + '[]'] };
  if (op === 0x7b) return { pop: 1, push: [fieldTokType(a, x.tok)] };
  if (op === 0x7c || op === 0x79 || op === 0x8e || op === 0xc2 || op === 0xfe07 || op === 0xfe0f || op === 0xfe1d) return { pop: 1, push: [T] };
  if (op === 0x8f || (op >= 0x90 && op <= 0x9a) || op === 0xa3) return { pop: 2, push: [op === 0x9a ? T : T] };
  if (op === 0xfe16 || op === 0xfe12 || op === 0xfe13 || op === 0xfe14 || op === 0xfe1e) return { pop: 0, push: [] };
  if ((op >= 0x58 && op <= 0x64) || (op >= 0xd6 && op <= 0xdb) || (op >= 0xfe01 && op <= 0xfe05)) return { pop: 2, push: [T] };
  if (op === 0x00 || op === 0x01) return { pop: 0, push: [] };
  if ((op >= 0x46 && op <= 0x50) || op === 0x65 || op === 0x66 || (op >= 0x67 && op <= 0x6e) || op === 0x76 || (op >= 0x82 && op <= 0x8b) || (op >= 0xb3 && op <= 0xba) || op === 0xc3 || (op >= 0xd1 && op <= 0xd5) || op === 0xe0) return { pop: 1, push: [T] };
  if (op === 0x7a) return 'stop';
  return { pop: 0, push: [] };
}
/** Join of two stack slot types: the union of their '|' parts, each once. Appending a whole union as one part never converges around a loop (the string outgrows V8). */
export const joinType = (a: string, b: string): string => [...new Set([...a.split('|'), ...b.split('|')])].join('|');
export type Site = { at: number; callee: string; calleeName: string; consumed: number; stack: string[]; ret: string };
/** Evaluation stack (rendered types, bottom first) before every call/callvirt of a method. Handlers are seeded with the exception. */
export function callSites(a: Asm, m: Method): Site[] {
  const d = body(a, m); if (!d) return [];
  const { b, p0, start, len } = d;
  const locals = methodLocals(m), ps = m.params ? splitParams(m.params) : [];
  const { ins } = decodeAll(b, start, len);
  const idx = new Map(ins.map((x, i) => [x.at, i]));
  const state = new Map<number, string[]>(); const q: number[] = [];
  const put = (at: number, s: string[]) => {
    const cur = state.get(at);
    if (!cur) { state.set(at, s); q.push(at); return; }
    if (cur.length !== s.length) return;
    let ch = false; const n = cur.map((t, i) => { const j = joinType(t, s[i]); if (j !== t) ch = true; return j; });
    if (ch) { state.set(at, n); q.push(at); }
  };
  put(0, []);
  if ((b[p0] & 3) !== 2 && (b[p0] & 8)) { // exception clauses
    let p = start + len; p = (p + 3) & ~3; const kind = b[p]; const fat = (kind & 0x40) !== 0;
    const size = fat ? b[p + 1] | (b[p + 2] << 8) | (b[p + 3] << 16) : b[p + 1]; p += 4;
    const esz = fat ? 24 : 12;
    for (let e = p; e + esz <= p + size - 4 && e + esz <= b.length; e += esz) {
      const fl = fat ? b.readUInt32LE(e) : b.readUInt16LE(e);
      const ho = fat ? b.readUInt32LE(e + 12) : b.readUInt16LE(e + 6), co = fat ? b.readUInt32LE(e + 20) : b.readUInt32LE(e + 8);
      put(ho, fl === 0 || fl === 1 ? ['exception'] : []);
      if (fl === 1) put(co, ['exception']);
    }
  }
  for (let iter = 0; q.length && iter < 20000; iter++) {
    const at = q.shift()!; let i = idx.get(at); if (i === undefined) continue;
    const st = [...state.get(at)!];
    const x = ins[i]; const e = effect(a, m, locals, ps, x, st);
    if (e === 'stop') continue;
    st.length = Math.max(0, st.length - e.pop); st.push(...e.push);
    const op = x.op; const cond = (op >= 0x2c && op <= 0x37) || (op >= 0x39 && op <= 0x44);
    if ((op >= 0x2b && op <= 0x44)) { put(x.next + x.v, st); if (!cond && op !== 0x2b && op !== 0x38) { /* unreachable */ } if (op === 0x2b || op === 0x38) continue; }
    if (op === 0xdd || op === 0xde) { put(x.next + x.v, []); continue; }
    if (op === 0x45) { const n = b.readUInt32LE(start + x.at + 1); for (let k = 0; k < n; k++) put(x.next + b.readInt32LE(start + x.at + 5 + 4 * k) - 0, st); const t0 = x.next; void t0; }
    if (i + 1 < ins.length) put(ins[i + 1].at, st);
  }
  const out: Site[] = [];
  for (const x of ins) {
    if (!isCallOp(x.op)) continue; const st = state.get(x.at); if (!st) continue;
    const s = callSig(a, x.tok);
    out.push({ at: x.at, callee: tokenText(a, x.tok), calleeName: s.name, consumed: s.params.length + (s.hasThis ? 1 : 0), stack: st, ret: s.ret });
  }
  return out;
}
const splitParams = (s: string): string[] => { const o: string[] = []; let d = 0, st = 0; for (let i = 0; i <= s.length; i++) { const ch = s[i]; if (ch === '<' || ch === '(' || ch === '[') d++; else if (ch === '>' || ch === ')' || ch === ']') d--; else if ((ch === ',' && d === 0) || i === s.length) { o.push(s.slice(st, i)); st = i + 1; } } return o; };

/** Findings of one method of the set: locals, arguments, `this` (our class not derived from a game class), stack values live across a call. */
export function inspect(a: Asm, m: Method, set: Set<Method>): Finding[] {
  const f: Finding[] = [];
  for (const t of new Set(methodLocals(m))) { const w = badType(t, a); if (w) f.push({ kind: 'local', type: t, why: w }); }
  for (const t of new Set(m.params ? splitParams(m.params) : [])) { const w = badType(t, a); if (w) f.push({ kind: 'arg', type: t, why: w }); }
  if (!(m.flags & 0x10) && !(m.type.flags & 0x20)) {
    const w = badType(m.type.full, a); if (w === 'own class' || w === 'closure') f.push({ kind: 'this', type: m.type.full, why: w });
  }
  const seen = new Set<string>();
  for (const s of callSites(a, m)) {
    const callee = s.calleeName;
    const toOrig = isOrigName(callee);
    const toSet = [...set].some((c) => c.id === s.callee || s.callee.startsWith(c.id));
    if (!toOrig && !toSet && !isSleep(s.callee)) continue;
    // an Orig call carries its arguments into the game frame too; a call to a set member only leaves the values below its arguments live
    const live = toOrig ? s.stack : s.stack.slice(0, Math.max(0, s.stack.length - s.consumed));
    for (const t of live) {
      if (t === '<this>' || seen.has(t)) continue; const w = badType(t, a); if (w) { seen.add(t); f.push({ kind: 'stack', type: t, why: w, at: s.at }); }
    }
  }
  return f;
}

export function parseAllow(txt: string): { allow: { id: string; type: string; reason: string; n?: number }[]; errors: string[] } {
  const allow: { id: string; type: string; reason: string; n?: number }[] = [], errors: string[] = [];
  for (const raw of txt.split(/\r?\n/)) {
    const hash = raw.indexOf('#'); const l = (hash < 0 ? raw : raw.slice(0, hash)).trim(); if (!l) continue;
    const reason = hash < 0 ? '' : raw.slice(hash + 1).trim();
    const m = /^allow\s+(\S+)\s+(\S+)(?:\s+x([1-9]\d*))?$/.exec(l);
    if (!m) { errors.push(`bad line (only "allow <method prefix> <type> # proof" lines; the hand list of hooks is gone, hooks are discovered): ${raw.trim()}`); continue; }
    if (reason.length < 12) errors.push(`allow ${m[1]} ${m[2]}: a one-line proof is required after #`);
    allow.push({ id: m[1], type: m[2], reason, n: m[3] ? Number(m[3]) : undefined });
  }
  return { allow, errors };
}
/** The compiler numbers closure classes per module (<>c__DisplayClass395), so the number moves whenever other code changes: match closures by outer class + method, not by number. */
export const stableType = (t: string) => t.replace(/<>c__DisplayClass[0-9a-f]+(_\d+)?/g, '<>c__DisplayClass*');
/** A method id also carries the lambda's own number (>b__5ab), which shifts with it. */
const stableId = (id: string) => stableType(id).replace(/>b__[0-9a-f]+(_\d+)?/g, '>b__*');
export type Result = { checked: Method[]; violations: string[]; allowed: string[]; known: string[]; bad: Set<string> };
/** Discovery + type rule + allow list. A violation is a finding no allow line covers; an allow line that matches nothing is one too. */
export function check(a: Asm, allowTxt: string, baseline?: Set<string>): Result {
  const { allow, errors } = parseAllow(allowTxt); const violations = [...errors], allowed: string[] = [], known: string[] = [], bad = new Set<string>();
  const set = discoverSet(a); const sset = new Set(set); const used = new Set<number>();
  const found = set.map((m) => ({ m, fs: inspect(a, m, sset) }));
  const covers = (x: (typeof allow)[number], id: string) => stableId(id).startsWith(stableId(x.id));
  // A line that names compiler-numbered things must still mean one method and one type, else it allows nothing.
  const ambiguous = new Set<number>();
  allow.forEach((x, k) => {
    if (x.n === undefined && !/<>c__DisplayClass|>b__/.test(x.id + x.type)) return;
    const ids = set.filter((m) => covers(x, m.id)).map((m) => m.id);
    const types = new Set(found.filter((e) => covers(x, e.m.id)).flatMap((e) => e.fs.map((f) => f.type).filter((t) => stableType(t) === stableType(x.type))));
    if (x.n === undefined ? ids.length > 1 || types.size > 1 : ids.length !== 1 || types.size !== x.n) { ambiguous.add(k); violations.push(`allow ${x.id} ${x.type}${x.n ? ' x' + x.n : ''}: ambiguous, matches ${ids.length} method(s) and ${types.size} type(s): ${[...ids, ...types].join(', ')}`); }
  });
  for (const { m, fs } of found) for (const f of fs) {
    const k = allow.findIndex((x, i) => !ambiguous.has(i) && covers(x, m.id) && stableType(x.type) === stableType(f.type));
    const line = `${m.id}: ${f.kind} ${f.type} (${f.why})`;
    if (k >= 0) { used.add(k); allowed.push(line); } else { bad.add(m.id); if (baseline?.has(m.id)) known.push(line); else violations.push(line); }
  }
  allow.forEach((x, k) => { if (!used.has(k) && !ambiguous.has(k)) violations.push(`allow ${x.id} ${x.type}: matches nothing (stale, remove it)`); });
  // a fixed method left in the baseline would let a type of ours back in unseen
  for (const id of baseline ?? []) if (!bad.has(id)) violations.push(`known offender ${id}: no finding (stale, remove it)`);
  return { checked: set, violations, allowed, known, bad };
}

if (process.argv[1]?.endsWith('waiting-hook-locals.ts')) {
  if (process.argv.includes('--self-check')) {
    const ok = (c: boolean, w: string) => { if (!c) { console.error('FAIL ' + w); process.exit(1); } };
    ok(badLocal('Ts3Fixes.Fixes+ScRun'), 'own class'); ok(badLocal('Ts3Fixes.Fixes+<>c__DisplayClass3'), 'closure');
    ok(badLocal('System.Predicate<Sims3.Gameplay.GameObject>'), 'delegate'); ok(badLocal('System.Collections.Generic.List<Sims3.Gameplay.Sim>+Enumerator'), 'enumerator');
    ok(badLocal('System.Collections.Generic.List<Ts3Fixes.X>'), 'generic of ours');
    ok(!badLocal('Sims3.Gameplay.Sim') && !badLocal('bool') && !badLocal('Sims3.SimIFace.DateAndTime') && !badLocal('System.Collections.Generic.List<Sims3.Gameplay.Sim>'), 'plain types');
    const p = parseAllow('# c\nallow A::B T # a proof that is long enough\nallow A::C T\njunk\n');
    ok(p.allow.length === 2 && p.errors.length === 2, 'parse');
    ok(joinType('a|b', 'b|a') === 'a|b' && joinType('a|b', 'b|c') === 'a|b|c' && joinType('a', 'b') === 'a|b', 'join of unions');
    console.log('waiting-hook-locals self-check ok'); process.exit(0);
  }
  const dll = process.argv[2];
  if (!dll || !existsSync(dll)) { console.error('usage: waiting-hook-locals.ts <Ts3Fixes.dll> [--allow f] [--discover]'); process.exit(2); }
  const a = loadStandalone(dll, 'Ts3Fixes');
  const bl = process.argv.includes('--baseline') ? new Set(readFileSync(arg('--baseline', ''), 'utf8').split(/\r?\n/).filter((l) => l && !l.startsWith('#'))) : undefined;
  const r = check(a, readFileSync(arg('--allow', arg('--list', 'tools/selftest/waitinglocals/waiting-hooks.txt')), 'utf8'), bl);
  if (process.argv.includes('--write-baseline')) { writeFileSync(arg('--write-baseline', ''), '# Methods with an open save-stack finding (tools/waiting-hook-locals.ts). New methods are not allowed here; remove a line when the method is fixed or allow-listed with a proof.\n' + [...r.bad].sort().join('\n') + '\n'); }
  if (process.argv.includes('--discover')) { const set = new Set(r.checked); for (const m of r.checked) { const f = inspect(a, m, set); console.log(`${f.length ? 'BAD ' : 'ok  '}${m.id}${f.length ? '  <- ' + f.map((x) => x.kind + ' ' + x.type).join(' | ') : ''}`); } }
  for (const x of r.violations) console.log('FAIL ' + x);
  for (const x of r.allowed) console.log('allowed ' + x);
  console.log(`${r.checked.length} method(s) checked, ${r.violations.length} violation(s), ${r.known.length} known (baseline), ${r.allowed.length} allowed`);
  process.exit(r.violations.length ? 1 : 0);
}
// mutant: ["own class allowed","/Ts3Fixes\\.[^<>","/Ts3FixesX\\.[^<>"]
// mutant: ["short proof accepted","reason.length < 12","reason.length < 0"]
// mutant: ["comments kept","raw.slice(0, hash)","raw"]
// mutant: ["delegate allowed", "(Predicate|Func|", "(PredicateX|Func|"]
// mutant: ["enumerator allowed", "/Enumerator/.test(t)", "/EnumeratorX/.test(t)"]
// mutant: ["union appended whole", "...b.split('|')])]", "b])]"]
