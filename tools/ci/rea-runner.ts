// R7 Part C (docs/1022 §5): static facts from the build laptop's analysis projects on request, for agents that cannot have the
// binaries. Facts only: addresses, names, counts, sizes, signatures and hashes; never decompiled code, IL bodies or byte dumps.
// Request: a file on a redemptor/* branch, tools/ci/rea-requests/<id>.json (read as data with git cat-file, never checked out):
//   { "id": "<id = file name>", "queries": [ { "type": "xrefs", "edition": "steam167", "args": ["0x00FB2CD0"] }, ... ] }   (1-10 queries)
// Types: xrefs <addr|symbol>, callers <addr>, callees <addr>, function-bounds <addr>, string-refs <text>, bytes-hash <addr> <len>
// (FNV-1a 32), il-members <type>, il-callers <method>. Editions: steam167, ea169, retail167.
// bytes-hash is no byte oracle: len 16-4096, no two windows of one request overlap, a window that overlaps one hashed before (any
// request, any edition) is refused unless it is the very same window, and at most HASH_PER_DAY new windows per UTC day
// (rea-state.json keeps the windows; one hash per byte ever, so no sliding window can rebuild bytes one at a time).
// Native queries run tools/ghidra/Facts.java (one headless run per request and edition, read-only project); il-* read the
// managed call-graph index of tools/managed-callgraph.ts build. One "From <host> build: REA facts" comment per request
// (id + content hash), same busy guard and off switch as the poller. Runs outside the Sandbox: its inputs are validated parameters
// passed through a file (never a command line), and the script it runs comes from this install, not from the branch.
//   node tools/ci/rea-runner.ts tick                 one pending request at most
//   node tools/ci/rea-runner.ts --dry-run <request.json> [--config <file>]   validate and print the plan (no Ghidra, no post)
//   node tools/ci/rea-runner.ts --self-check
// mutant: ["address regex unanchored", "ADDR = /^0x[0-9A-Fa-f]{1,8}$/", "ADDR = /0x[0-9A-Fa-f]{1,8}/"]
// mutant: ["address range off", "n >= 0x400000 && n <= 0x3ffffff", "n >= 0"]
// mutant: ["symbol allows parens", "SYMBOL = /^[A-Za-z_][A-Za-z0-9_]{0,63}(?:::[A-Za-z_][A-Za-z0-9_]{0,63}){0,3}$/", "SYMBOL = /^[A-Za-z_][A-Za-z0-9_():]{0,63}$/"]
// mutant: ["text allows quotes", "TEXT = /^[A-Za-z0-9 _.,:!?'()\\[\\]\\/#%+=*-]{3,64}$/", "TEXT = /^[^\\t\\n]{3,64}$/"]
// mutant: ["length cap off", "Number(s) <= 4096", "true"]
// mutant: ["unknown type accepted", "if (!spec)", "if (false)"]
// mutant: ["query count cap off", "q.length > 10", "false"]
// mutant: ["id not tied to file", "o.id !== fileId", "false"]
// mutant: ["post-filter: braces pass", "/[{};]/", "/[\\u0000]/"]
// mutant: ["post-filter: IL opcodes pass", "|ldarg|ldloc|stloc|ldfld|stfld|ldsfld|stsfld|callvirt|newobj|ldstr|ldc\\\\.i4|brtrue|brfalse|ldnull|castclass|isinst|ret\\\\b", "|zzzz"]
// mutant: ["post-filter: x86 operands pass", "(?:e[abcd]x|e[sd]i|e[bs]p|[abcd][lh]|dword|word|byte|ptr|\\[)", "(?:zzzz)"]
// mutant: ["field check off", "if (!cols.every((c, i) => FIELD[spec.cols[i]].test(c)))", "if (false)"]
// mutant: ["request size cap off", "if (Buffer.byteLength(text) > REQ_MAX_BYTES)", "if (false)"]
// mutant: ["hash minimum length off", "Number(s) >= HASH_MIN_LEN && ", ""]
// mutant: ["overlapping windows in one request accepted", "if (ws.some((w, k) => k !== j && w[0] < ws[j][1] && ws[j][0] < w[1]))", "if (false)"]
// mutant: ["overlap with an earlier window accepted", "if (prev.some(w => w[0] < b && a < w[1] && !(w[0] === a && w[1] === b)))", "if (false)"]
// mutant: ["daily hash cap off", "if (n >= HASH_PER_DAY)", "if (false)"]
// mutant: ["hash gate not applied", "answer(v.req, { ...e, workDir }, gate.refused)", "answer(v.req, { ...e, workDir })"]
// mutant: ["mirror git from PATH", "run(git, ['-C', mirror, 'ls-tree'", "run('git', ['-C', mirror, 'ls-tree'"]
import assert from 'node:assert/strict';
import { spawnSyncTree } from '../proctree.ts';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { absPathOk, branchOk, busyNow, type Config, fetchHeads, hostOf, prefixOk, type Head, parseConfig, type Post, postComment, type Proc, type Run, safeLine, SHA, ciToken } from './ci-common.ts';

// ---------- request validation ----------
export const ADDR = /^0x[0-9A-Fa-f]{1,8}$/;
export const SYMBOL = /^[A-Za-z_][A-Za-z0-9_]{0,63}(?:::[A-Za-z_][A-Za-z0-9_]{0,63}){0,3}$/;
export const TEXT = /^[A-Za-z0-9 _.,:!?'()\[\]\/#%+=*-]{3,64}$/;
export const LEN = /^[1-9][0-9]{0,3}$/;
// Ns.Type, Ns.Outer+Nested, generic arity `1
export const TYPE = /^[A-Za-z_][A-Za-z0-9_]{0,63}(?:\.[A-Za-z_][A-Za-z0-9_]{0,63}){0,8}(?:\+[A-Za-z_][A-Za-z0-9_]{0,63}){0,3}(?:`[1-9])?$/;
// <Type>::<Name> with an optional parameter list as managed-callgraph ids write it: Ns.T::M(System.Int32,Ns.U&)
export const METHOD = new RegExp(`^${TYPE.source.slice(1, -1)}::(?:\\.ctor|\\.cctor|[A-Za-z_][A-Za-z0-9_]{0,63})(?:\`[1-9])?(?:\\([A-Za-z0-9_.,+\`\\[\\]&* ]{0,200}\\))?$`);
export const ID = /^[a-z0-9][a-z0-9-]{0,47}$/;
export const EDITIONS = ['steam167', 'ea169', 'retail167'] as const;
type Ed = typeof EDITIONS[number];
const addrOk = (s: string) => { if (!ADDR.test(s)) return false; const n = parseInt(s, 16); return n >= 0x400000 && n <= 0x3ffffff; };
export const HASH_MIN_LEN = 16, HASH_PER_DAY = 16;
const ARGS: Record<string, (s: string) => boolean> = {
  addr: addrOk, addrOrSymbol: s => addrOk(s) || (!s.startsWith('0x') && SYMBOL.test(s)), text: s => TEXT.test(s), len: s => LEN.test(s) && Number(s) >= HASH_MIN_LEN && Number(s) <= 4096,
  type: s => s.length <= 160 && TYPE.test(s), method: s => s.length <= 300 && METHOD.test(s),
};
// columns per type (tools/ghidra/Facts.java rows; managed rows from the index)
export const TYPES: Record<string, { args: string[]; native: boolean; cols: string[] }> = {
  xrefs: { args: ['addrOrSymbol'], native: true, cols: ['addr', 'reftype', 'name', 'addrOrDash'] },
  callers: { args: ['addr'], native: true, cols: ['addr', 'name', 'count'] },
  callees: { args: ['addr'], native: true, cols: ['addr', 'name'] },
  'function-bounds': { args: ['addr'], native: true, cols: ['addr', 'addr', 'count', 'name'] },
  'string-refs': { args: ['text'], native: true, cols: ['addr', 'addr', 'name', 'addrOrDash'] },
  'bytes-hash': { args: ['addr', 'len'], native: true, cols: ['addr', 'count', 'hash'] },
  'il-members': { args: ['type'], native: false, cols: ['sig'] },
  'il-callers': { args: ['method'], native: false, cols: ['sig', 'kind'] },
};
export const FIELD: Record<string, RegExp> = {
  addr: /^0x[0-9A-F]{8}$/, addrOrDash: /^(?:0x[0-9A-F]{8}|-)$/, reftype: /^[A-Z][A-Z_]{1,31}$/, count: /^\d{1,9}$/, hash: /^[0-9a-f]{8}$/,
  // Ghidra names: FUN_004e69d0, IC_x, thunk_FUN_x, operator new, ~Foo, Foo::bar, <EXTERNAL>::x; no braces, semicolons, parens or '='
  name: /^(?:-|[A-Za-z0-9_@$?:.<>~, -]{1,128})$/,
  sig: /^[A-Za-z0-9_.:+`<>, &*\[\]()-]{1,300}$/, kind: /^(?:call|cv|virt|iface|ifaceN|newobj|dlg|dinv|cons)$/,
};
export type Query = { type: string; edition: Ed; args: string[] };
export type Request = { id: string; queries: Query[] };
export const REQ_MAX_BYTES = 8192;
export function validateRequest(text: string, fileId: string): { ok: true; req: Request } | { ok: false; why: string } {
  if (Buffer.byteLength(text) > REQ_MAX_BYTES) return { ok: false, why: `request over ${REQ_MAX_BYTES} bytes` };
  let o: any; try { o = JSON.parse(text); } catch { return { ok: false, why: 'not JSON' }; }
  if (typeof o !== 'object' || o === null || Array.isArray(o) || Object.keys(o).sort().join() !== 'id,queries') return { ok: false, why: 'keys must be exactly id, queries' };
  if (typeof o.id !== 'string' || !ID.test(o.id) || o.id !== fileId) return { ok: false, why: 'id must match the file name ([a-z0-9-], 1-48)' };
  const q = o.queries;
  if (!Array.isArray(q) || q.length === 0 || q.length > 10) return { ok: false, why: '1-10 queries' };
  for (const [i, x] of q.entries()) {
    if (typeof x !== 'object' || x === null || Array.isArray(x) || Object.keys(x).sort().join() !== 'args,edition,type') return { ok: false, why: `query ${i + 1}: keys must be exactly type, edition, args` };
    const spec = TYPES[x.type];
    if (!spec) return { ok: false, why: `query ${i + 1}: unknown type` };
    if (!EDITIONS.includes(x.edition)) return { ok: false, why: `query ${i + 1}: edition must be steam167, ea169 or retail167` };
    if (!Array.isArray(x.args) || x.args.length !== spec.args.length || !x.args.every((a: unknown, j: number) => typeof a === 'string' && ARGS[spec.args[j]](a)))
      return { ok: false, why: `query ${i + 1}: ${x.type} takes ${spec.args.join(' ')} (strict patterns, docs/1022 §5)` };
  }
  // bytes-hash windows [addr, addr+len) of one request must not overlap (any edition: near-identical builds share bytes)
  const hq = q.map((x: Query, i: number) => ({ x, i })).filter(({ x }: { x: Query }) => x.type === 'bytes-hash'), ws = hq.map(({ x }: { x: Query }) => hashWindow(x));
  for (let j = 0; j < ws.length; j++) if (ws.some((w, k) => k !== j && w[0] < ws[j][1] && ws[j][0] < w[1])) return { ok: false, why: `query ${hq[j].i + 1}: bytes-hash windows of one request must not overlap` };
  return { ok: true, req: { id: o.id, queries: q.map((x: Query) => ({ type: x.type, edition: x.edition, args: [...x.args] })) } };
}

export const hashWindow = (q: Query): [number, number] => { const a = parseInt(q.args[0], 16); return [a, a + Number(q.args[1])]; };
// the windows hashed so far (rea-state.json) and today's count: which bytes-hash queries of a request may run
export type HashState = { windows: [number, number][]; day: string; n: number };
export function hashGate(req: Request, hs: HashState | undefined, now: number): { refused: Map<number, string>; next: HashState } {
  const day = new Date(now).toISOString().slice(0, 10), windows = [...(hs?.windows ?? [])];
  let n = hs?.day === day ? hs.n : 0;
  const refused = new Map<number, string>();
  req.queries.forEach((q, i) => {
    if (q.type !== 'bytes-hash') return;
    const [a, b] = hashWindow(q), prev = windows;
    if (prev.some(w => w[0] < b && a < w[1] && !(w[0] === a && w[1] === b))) { refused.set(i, 'refused: overlaps a window hashed before (one hash per byte, docs/1022 §5)'); return; }
    if (prev.some(w => w[0] === a && w[1] === b)) return;   // the very same window again: nothing new
    if (n >= HASH_PER_DAY) { refused.set(i, `refused: ${HASH_PER_DAY} new bytes-hash windows per day already answered`); return; }
    n++; windows.push([a, b]);
  });
  return { refused, next: { windows, day, n } };
}

// ---------- post-filter: anything that looks like code is not posted ----------
export const CODE_LIKE: RegExp[] = [
  /[{};]/,                                                            // braces, statements
  /\b(?:if|while|for|switch|return|goto|sizeof)\s*\(/,                // C control flow
  /\b\w+\s*(?:[-+*/|&^]?=(?!=)|\+\+|--)\s*\w/,                         // assignments
  /\(\s*(?:u?int\d*|char|short|long|float|double|void|bool|undefined\d?|DWORD|BYTE|code)\s*\*+\s*\)/,   // casts
  new RegExp('\\b(?:IL_[0-9a-f]{4}:?|ldarg|ldloc|stloc|ldfld|stfld|ldsfld|stsfld|callvirt|newobj|ldstr|ldc\\.i4|brtrue|brfalse|ldnull|castclass|isinst|ret\\b)', 'i'),    // IL
  /\b(?:mov|lea|push|pop|call|jmp|cmp|test|xor|add|sub|and|or|j[a-z]{1,3})\s+(?:e[abcd]x|e[sd]i|e[bs]p|[abcd][lh]|dword|word|byte|ptr|\[)/i,   // x86 with operands
  /(?:\b[0-9a-fA-F]{2}\s){8,}/,                                        // byte dumps
];
export const codeLike = (s: string) => CODE_LIKE.some(r => r.test(s));
export const REDACTED = 'redacted: needs a laptop agent';

// ---------- answers ----------
export type Answer = { q: Query; status: 'ok' | 'empty' | 'error' | 'unavailable' | 'redacted' | 'refused'; rows: string[][]; truncated: boolean; note?: string; dropped: number };
// Facts.java output -> rows per query number, each field checked against its column pattern
export function parseFacts(text: string, qs: { n: number; q: Query }[]): Map<number, Answer> {
  const m = new Map<number, Answer>(qs.map(({ n, q }) => [n, { q, status: 'error' as Answer['status'], rows: [], truncated: false, note: 'no answer from Ghidra', dropped: 0 }]));
  for (const line of text.split(/\r?\n/)) {
    const [tag, ns, ...cols] = line.split('\t'), a = m.get(Number(ns));
    if (!a) continue;
    const spec = TYPES[a.q.type];
    if (tag === 'Q') { a.status = 'empty'; a.note = undefined; }
    else if (tag === 'T') a.truncated = true;
    else if (tag === 'E') { a.status = 'error'; a.note = /^[a-z ]{1,60}$/.test(cols[0] ?? '') ? cols[0] : 'lookup failed'; }
    else if (tag === 'R') {
      if (cols.length !== spec.cols.length) { a.dropped++; continue; }
      if (!cols.every((c, i) => FIELD[spec.cols[i]].test(c))) { a.dropped++; continue; }
      a.rows.push(cols); a.status = 'ok';
    }
  }
  return m;
}
export type Index = { kinds: string[]; methods: { k: string; a: number; c: number[] }[] };
export function managedAnswer(q: Query, ix: Index): Answer {
  const spec = TYPES[q.type], rows: string[][] = [];
  if (q.type === 'il-members') { const p = `${q.args[0]}::`; for (const r of ix.methods) if (r.a >= 0 && r.k.startsWith(p)) rows.push([r.k]); }
  else {
    const t = q.args[0], targets = new Set<number>();
    ix.methods.forEach((r, i) => { if (r.k === t || (!t.includes('(') && r.k.startsWith(`${t}(`))) targets.add(i); });
    if (!targets.size) return { q, status: 'error', rows: [], truncated: false, note: 'no such method in the index', dropped: 0 };
    ix.methods.forEach(r => { for (let k = 0; k < r.c.length; k += 2) if (targets.has(r.c[k])) { rows.push([r.k, ix.kinds[r.c[k + 1]] ?? '?']); break; } });
  }
  let dropped = 0;
  const ok = rows.filter(r => r.every((c, i) => FIELD[spec.cols[i]].test(c)) || (dropped++, false));
  return { q, status: ok.length ? 'ok' : 'empty', rows: ok.slice(0, 200), truncated: ok.length > 200, dropped };
}

export type ReaEnv = {
  cfg: Config; workDir: string;
  headless: (edition: Ed, queryFile: string, outFile: string) => { code: number; out: string };
  loadIndex: (edition: Ed) => Index | null;
  write: (p: string, t: string) => void; read: (p: string) => string | null;
};
// refused: query numbers the hash gate refused; they are answered with the reason and never reach Ghidra
export function answer(req: Request, e: ReaEnv, refused = new Map<number, string>()): Answer[] {
  const res: Answer[] = req.queries.map((q, n) => refused.has(n) ? { q, status: 'refused', rows: [], truncated: false, note: refused.get(n), dropped: 0 } : { q, status: 'error', rows: [], truncated: false, dropped: 0 });
  const unavailable = (ed: Ed) => ed === 'ea169' ? 'needs Lenovo: no ea169 analysis project on this machine yet' : `not available here: no ${ed} analysis project`;
  for (const ed of EDITIONS) {
    const idx = req.queries.map((q, n) => ({ q, n })).filter(x => x.q.edition === ed && !refused.has(x.n));
    if (!idx.length) continue;
    const proj = e.cfg.rea?.editions[ed];
    const nat = idx.filter(x => TYPES[x.q.type].native), man = idx.filter(x => !TYPES[x.q.type].native);
    if (nat.length) {
      if (!proj || !e.cfg.rea) for (const x of nat) res[x.n] = { ...res[x.n], status: 'unavailable', note: unavailable(ed) };
      else {
        const qf = join(e.workDir, `${ed}-q.tsv`), of = join(e.workDir, `${ed}-out.tsv`);
        e.write(qf, nat.map(x => [x.n, x.q.type, ...x.q.args].join('\t')).join('\n') + '\n');
        const r = e.headless(ed, qf, of), m = parseFacts(r.code === 0 ? e.read(of) ?? '' : '', nat.map(x => ({ n: x.n, q: x.q })));
        for (const x of nat) res[x.n] = r.code === 0 ? m.get(x.n)! : { ...res[x.n], note: `Ghidra headless exit ${r.code}` };
      }
    }
    for (const x of man) {
      const ix = proj?.managedIndex ? e.loadIndex(ed) : null;
      res[x.n] = ix ? managedAnswer(x.q, ix) : { ...res[x.n], status: 'unavailable', note: proj ? 'no managed index set up for this edition' : unavailable(ed) };
    }
  }
  // second layer: a query whose rendered rows look like code is withheld whole
  for (const a of res) if (a.rows.length && a.rows.some(r => codeLike(r.join('  ')))) { a.status = 'redacted'; a.rows = []; a.note = REDACTED; }
  return res;
}
export function renderComment(req: Request, ans: Answer[], at: { sha: string; branch: string }, host = 'unnamed'): string {
  const L = [`**From ${host} build: REA facts \`${req.id}\`**`, '', `request at \`${at.sha.slice(0, 12)}\` on \`${safeLine(at.branch, 100)}\`; facts only (addresses, names, counts, signatures, hashes)`];
  ans.forEach((a, i) => {
    const head = `${i + 1}. \`${a.q.type} ${a.q.args.join(' ')}\` (${a.q.edition})`;
    if (a.status !== 'ok') { L.push('', `${head}: ${a.status === 'empty' ? 'no results' : a.note ?? a.status}`); return; }
    L.push('', `${head}: ${a.rows.length} row(s)${a.truncated ? ', truncated at 200' : ''}${a.dropped ? `, ${a.dropped} row(s) withheld (unexpected field)` : ''}${a.rows.length > 50 ? ', first 50 shown' : ''}`,
      '```', ...a.rows.slice(0, 50).map(r => r.map(c => safeLine(c, 300)).join('  ')), '```');
  });
  const body = L.join('\n');
  return body.length > 30000 ? `${body.slice(0, 29900)}\n\n(cut at 30000 characters)` : body;
}

// ---------- pending requests on the redemptor heads ----------
export const REQ_PATH = /^tools\/ci\/rea-requests\/([a-z0-9][a-z0-9-]{0,47})\.json$/;
export type Pending = { head: Head; path: string; id: string; text: string; key: string };
export function pendingRequests(run: Run, git: string, mirror: string, heads: Head[], done: Record<string, unknown>): Pending[] {
  const out: Pending[] = [];
  for (const h of heads) {
    if (!SHA.test(h.sha) || !branchOk(h.branch)) continue;
    const ls = run(git, ['-C', mirror, 'ls-tree', '-r', '--name-only', h.sha, '--', 'tools/ci/rea-requests/']);
    for (const p of ls.out.split('\n').map(s => s.trim()).filter(Boolean)) {
      const m = REQ_PATH.exec(p); if (!m) continue;
      const size = Number(run(git, ['-C', mirror, 'cat-file', '-s', `${h.sha}:${p}`]).out.trim());
      if (!(size > 0 && size <= REQ_MAX_BYTES)) continue;
      const text = run(git, ['-C', mirror, 'cat-file', 'blob', `${h.sha}:${p}`]).out;
      const key = `${m[1]}-${createHash('sha256').update(text).digest('hex').slice(0, 16)}`;
      if (!done[key] && !out.some(x => x.key === key)) out.push({ head: h, path: p, id: m[1], text, key });
    }
  }
  return out;
}

// ---------- one tick (shares the poller's off switch, busy guard and mirror) ----------
export type TickEnv = Omit<ReaEnv, 'workDir'> & {
  ciDir: string; queueDir: string; mainRoot: string; now: () => number; procs: () => Proc[]; harnessBusy: (d: string, p: Proc[], n: number) => string[];
  exists: (p: string) => boolean; list: (p: string) => string[]; mkdir: (p: string) => void; rm: (p: string) => void;
  run: Run; post: Post; token: () => string; log: (s: string) => void; heads?: () => Head[]; pid: number; alive: (pid: number) => boolean;
  me?: string;   // "domain\\user" (whoami) for the busy guard
};
export async function tick(e: TickEnv): Promise<string> {
  const say = (s: string) => { e.log(s); return s; };
  if (e.exists(join(e.ciDir, 'off'))) return say('rea off: probe-out/ci/off present');
  const busy = busyNow({ queueDir: e.queueDir, mainRoot: e.mainRoot, ciDir: e.ciDir, procs: e.procs(), now: e.now(), exists: e.exists, read: e.read, list: e.list, harnessBusy: e.harnessBusy, allowedUtcHours: e.cfg.allowedUtcHours, me: e.me });
  if (busy.length) return say(`rea busy: ${busy.join('; ')}`);
  // one runner at a time: a headless run can take 15 min and the scheduled task fires every 5
  const lock = join(e.ciDir, 'rea.lock'), held = Number(e.read(join(lock, 'pid')) ?? 0);
  if (held && e.alive(held)) return say(`rea skip: runner ${held} still working`);
  e.rm(lock); e.mkdir(lock); e.write(join(lock, 'pid'), String(e.pid));
  try { return await tickLocked(e, say); } finally { e.rm(lock); }
}
async function tickLocked(e: TickEnv, say: (s: string) => string): Promise<string> {
  const stFile = join(e.ciDir, 'rea-state.json');
  let st: { done: Record<string, { at: number; posted: boolean }>; hash?: HashState }; try { st = JSON.parse(e.read(stFile) ?? '{"done":{}}'); } catch { st = { done: {} }; }
  if (typeof st !== 'object' || st === null || typeof st.done !== 'object' || st.done === null) st = { done: {} };
  const mirror = join(e.ciDir, 'mirror.git');
  const heads = (e.heads ? e.heads() : fetchHeads(e.run, e.cfg.git, mirror, e.cfg.repo, e.token(), e.exists)).filter(h => prefixOk(e.cfg, h.branch));
  const todo = pendingRequests(e.run, e.cfg.git, mirror, heads, st.done);
  if (!todo.length) return say('rea idle: no new requests');
  const p = todo[0], v = validateRequest(p.text, p.id);
  let body: string;
  if (!v.ok) body = `**From ${hostOf(e.cfg)} build: REA facts \`${p.id}\`**\n\nrequest at \`${p.head.sha.slice(0, 12)}\` refused: ${safeLine(v.why, 200)}`;
  else {
    const workDir = join(e.ciDir, 'rea', p.key);
    if (!resolve(workDir).startsWith(resolve(e.ciDir))) throw new Error('work dir outside probe-out/ci');
    e.mkdir(workDir);
    // the hash gate's windows and count are saved before Ghidra runs, so a failed post never frees a window
    const gate = hashGate(v.req, st.hash, e.now());
    st.hash = gate.next; e.write(stFile, JSON.stringify(st, null, 1));
    try { body = renderComment(v.req, answer(v.req, { ...e, workDir }, gate.refused), p.head, hostOf(e.cfg)); } finally { e.rm(workDir); }
  }
  const r = await e.post(e.cfg.repo, e.cfg.pr, body, e.token()).catch(() => ({ ok: false, status: 0 }));
  if (!r.ok) return say(`rea: comment for ${p.id} not posted (HTTP ${r.status}); retried next tick`);
  st.done[p.key] = { at: e.now(), posted: true };
  e.write(stFile, JSON.stringify(st, null, 1));
  return say(`rea: answered ${p.id} from ${p.head.branch} ${p.head.sha.slice(0, 12)}`);
}

// ---------- self-check ----------
export async function selfCheck(): Promise<void> {
  // patterns: real values that must pass and near misses that must not
  for (const s of ['0x00FB2CD0', '0x4E69D0', '0x11dc484']) assert.ok(addrOk(s), s);
  for (const s of ['0xFB2CD0;', 'FB2CD0', '0x123456789', '0x3FF', '0x40000000', '0x', ' 0x4E69D0', '0x4E69D0\n']) assert.ok(!addrOk(s), JSON.stringify(s));
  for (const s of ['FUN_004e69d0', 'IC_Sim_Route', 'Sims3::World::Update']) assert.ok(ARGS.addrOrSymbol(s), s);
  for (const s of ['a(b)', 'x;y', '0xZZ', '::x', 'a b', 'x'.repeat(65)]) assert.ok(!ARGS.addrOrSymbol(s), s);
  for (const s of ['RoutingJob', 'Error 12: out of memory', 'scriptCache.package']) assert.ok(TEXT.test(s), s);
  for (const s of ['ab', 'a"b"c', 'x`whoami`', 'a\tb', 'a{b}', 'x'.repeat(65), 'a$b', 'a&b|c', 'a<b>']) assert.ok(!TEXT.test(s), s);
  assert.ok(ARGS.len('16') && ARGS.len('4096') && !ARGS.len('4097') && !ARGS.len('0') && !ARGS.len('016') && !ARGS.len('1e3'));
  for (const s of ['1', '4', '15']) assert.ok(!ARGS.len(s), `len ${s}: under the ${HASH_MIN_LEN}-byte minimum`);
  for (const s of ['Sims3.Gameplay.Actors.Sim', 'Sims3.Gameplay.Autonomy.AutonomyManager+Slot', 'System.Collections.Generic.List`1']) assert.ok(ARGS.type(s), s);
  for (const s of ['Sims3.Gameplay..Sim', 'Sim;Drop', 'a.b(c)', '1Sim']) assert.ok(!ARGS.type(s), s);
  for (const s of ['Sims3.Gameplay.Actors.Sim::get_IsSelectable', 'Sims3.Gameplay.Actors.Sim::.ctor', 'Ns.T::M(System.Int32,Ns.U&)', 'Ns.T+N::M`1(System.Collections.Generic.List`1[Ns.X])'])
    assert.ok(ARGS.method(s), s);
  for (const s of ['Ns.T::M(x);y', 'Ns.T.M', 'Ns.T::M{}', 'Ns.T::M(a) extra', 'Ns.T::']) assert.ok(!ARGS.method(s), s);
  assert.ok(ID.test('xrefs-fb2cd0') && !ID.test('X') && !ID.test('-a') && !ID.test('a/b'));
  // request validation
  const q = (o: object) => JSON.stringify({ id: 'r1', queries: [{ type: 'xrefs', edition: 'steam167', args: ['0x00FB2CD0'] }], ...o });
  const vr = validateRequest(q({}), 'r1'); assert.ok(vr.ok && vr.req.queries[0].args[0] === '0x00FB2CD0');
  const no = (t: string, why: RegExp, id = 'r1') => { const r = validateRequest(t, id); assert.ok(!r.ok && why.test(r.why), `${why} ${JSON.stringify(r)}`); };
  no(q({}), /file name/, 'r2');
  no(q({ extra: 1 }), /exactly id, queries/);
  no(q({ queries: [] }), /1-10/);
  no(q({ queries: Array(11).fill({ type: 'callers', edition: 'steam167', args: ['0x4E69D0'] }) }), /1-10/);
  no(q({ queries: [{ type: 'decompile', edition: 'steam167', args: ['0x4E69D0'] }] }), /unknown type/);
  no(q({ queries: [{ type: 'callers', edition: 'ps3', args: ['0x4E69D0'] }] }), /edition/);
  no(q({ queries: [{ type: 'callers', edition: 'steam167', args: ['0x4E69D0'], shell: 'x' }] }), /exactly type, edition, args/);
  no(q({ queries: [{ type: 'bytes-hash', edition: 'steam167', args: ['0x4E69D0'] }] }), /takes addr len/);
  no(q({ queries: [{ type: 'string-refs', edition: 'steam167', args: ['"; rm -rf'] }] }), /takes text/);
  no('{"id":', /not JSON/); no(q({ pad: 'x'.repeat(REQ_MAX_BYTES) }), /over 8192/);
  // bytes-hash: no byte oracle (review R7 must-fix 2)
  const bh = (addr: string, len: string, edition = 'steam167') => ({ type: 'bytes-hash', edition, args: [addr, len] });
  no(q({ queries: [bh('0x4E69D0', '4')] }), /takes addr len/);
  no(q({ queries: [bh('0x4E69D0', '16'), bh('0x4E69D1', '16')] }), /query 1: bytes-hash windows of one request must not overlap/);
  no(q({ queries: [bh('0x4E69D0', '16'), bh('0x4E69DF', '16', 'retail167')] }), /must not overlap/, 'r1');
  no(q({ queries: [bh('0x4E69D0', '16'), bh('0x4E69D0', '16')] }), /must not overlap/, 'r1');
  assert.ok(validateRequest(q({ queries: [bh('0x4E69D0', '16'), bh('0x4E69E0', '16'), { type: 'callers', edition: 'steam167', args: ['0x4E69D0'] }] }), 'r1').ok, 'adjacent windows are fine');
  const reqOf = (...qs: object[]) => (validateRequest(q({ queries: qs }), 'r1') as { req: Request }).req;
  const day1 = Date.UTC(2026, 11, 16, 3), g1 = hashGate(reqOf(bh('0x4E69D0', '16'), { type: 'callers', edition: 'steam167', args: ['0x4E69D0'] }), undefined, day1);
  assert.deepEqual([g1.refused.size, g1.next], [0, { windows: [[0x4E69D0, 0x4E69E0]], day: '2026-12-16', n: 1 }]);
  const g2 = hashGate(reqOf(bh('0x4E69D1', '16', 'retail167')), g1.next, day1);
  assert.match(g2.refused.get(0) ?? 'ran', /overlaps a window hashed before/, 'a window sliding by one byte, any edition');
  const g3 = hashGate(reqOf(bh('0x4E69D0', '16', 'ea169'), bh('0x500000', '64')), g2.next, day1);
  assert.equal(g3.refused.size, 0, 'the very same window (other edition) and a new one run');
  assert.equal(g3.next.n, 2, 'the same window again is not counted');
  let hs: HashState = { windows: [], day: '2026-12-16', n: 0 };
  for (let i = 0; i < HASH_PER_DAY; i++) { const g = hashGate(reqOf(bh(`0x${(0x600000 + i * 0x100).toString(16)}`, '16')), hs, day1); assert.equal(g.refused.size, 0); hs = g.next; }
  const capped = hashGate(reqOf(bh('0x700000', '16')), hs, day1);
  assert.match(capped.refused.get(0)!, /16 new bytes-hash windows per day/);
  assert.equal(hashGate(reqOf(bh('0x700000', '16')), hs, day1 + 86400000).refused.size, 0, 'a new UTC day');
  assert.equal(hashGate(reqOf(bh('0x600000', '16')), hs, day1).refused.size, 0, 'a known window at the cap: nothing new, runs');
  // post-filter: real code shapes are caught, real fact rows are not
  for (const s of ['if (x) {', 'iVar1 = *(int *)(param_1 + 4);', 'IL_0007: ldfld int32 Sims3.Gameplay.Actors.Sim::mFlags', 'callvirt instance bool X::Y()', 'mov eax, dword ptr [ecx+0x10]',
    'call ebx', 'struct Sim {', 'a; b', 'return (x);', 'x += 4', '8b 44 24 04 85 c0 74 0a 8b 0d', 'push ebp', 'ret']) assert.ok(codeLike(s), s);
  for (const s of ['0x004E69D0  UNCONDITIONAL_CALL  FUN_004e6000  0x004E6000', '0x00401000  FUN_00401000  3', 'Sims3.Gameplay.Actors.Sim::get_IsSelectable()  call', '0x004E69D0  16  a1b2c3d4',
    'Sims3.Gameplay.Actors.Sim::.ctor(System.UInt64)', 'operator new  0x00ABCDEF', 'thunk_FUN_00412345', 'Sims3.Gameplay.Core.Lot::RouteToFrontDoor(Sims3.Gameplay.Actors.Sim,Boolean)']) assert.ok(!codeLike(s), s);
  // Facts.java output -> rows; a malformed row is withheld, not posted
  const qs = [{ n: 0, q: { type: 'xrefs', edition: 'steam167' as Ed, args: ['0x00FB2CD0'] } }, { n: 1, q: { type: 'callers', edition: 'steam167' as Ed, args: ['0x004E69D0'] } }, { n: 2, q: { type: 'function-bounds', edition: 'steam167' as Ed, args: ['0x4E69D0'] } }];
  const facts = ['Q\t0\txrefs', 'R\t0\t0x004E69D0\tUNCONDITIONAL_CALL\tFUN_004e6000\t0x004E6000', 'R\t0\t0x004E69E0\tDATA\tmov eax, [ecx]\t0x004E6000', 'R\t0\t0x004E69F0\tDATA\t-\t-', 'T\t0',
    'Q\t1\tcallers', 'R\t1\t0x00401000\tFUN_00401000\t3', 'R\t1\t0x00401000\tFUN_00401000', 'Q\t2\tfunction-bounds', 'E\t2\tno function contains that address', 'R\t9\tstray'].join('\n');
  const pf = parseFacts(facts, qs);
  assert.deepEqual(pf.get(0)!.rows, [['0x004E69D0', 'UNCONDITIONAL_CALL', 'FUN_004e6000', '0x004E6000'], ['0x004E69F0', 'DATA', '-', '-']]);
  assert.equal(pf.get(0)!.dropped, 1); assert.equal(pf.get(0)!.truncated, true);
  assert.deepEqual(pf.get(1)!.rows, [['0x00401000', 'FUN_00401000', '3']]); assert.equal(pf.get(1)!.dropped, 1);
  assert.deepEqual([pf.get(2)!.status, pf.get(2)!.note], ['error', 'no function contains that address']);
  assert.equal(parseFacts('Q\t0\txrefs\nE\t0\t<script>x</script>', qs).get(0)!.note, 'lookup failed', 'error text is fixed words only');
  // managed queries from an index of managed-callgraph shape
  const ix: Index = { kinds: ['call', 'cv', 'virt'], methods: [
    { k: 'Ns.Sim::get_IsSelectable()', a: 0, c: [] }, { k: 'Ns.Sim::.ctor(System.UInt64)', a: 0, c: [] }, { k: 'Ns.Simulator::Tick()', a: 0, c: [0, 0] },
    { k: 'Ns.Lot::Route(Ns.Sim)', a: 1, c: [2, 1, 0, 2] }, { k: 'Ns.Sim::Evil(System.Int32);drop', a: 0, c: [0, 0] }, { k: 'Ext.Stub::x()', a: -1, c: [] }] };
  const im = managedAnswer({ type: 'il-members', edition: 'steam167', args: ['Ns.Sim'] }, ix);
  assert.deepEqual(im.rows, [['Ns.Sim::get_IsSelectable()'], ['Ns.Sim::.ctor(System.UInt64)']]); assert.equal(im.dropped, 1, 'a signature with ; is withheld');
  const ic = managedAnswer({ type: 'il-callers', edition: 'steam167', args: ['Ns.Sim::get_IsSelectable'] }, ix);
  assert.deepEqual(ic.rows, [['Ns.Simulator::Tick()', 'call'], ['Ns.Lot::Route(Ns.Sim)', 'virt']]); assert.equal(ic.dropped, 1);
  assert.equal(managedAnswer({ type: 'il-callers', edition: 'steam167', args: ['Ns.Sim::Nope'] }, ix).note, 'no such method in the index');
  // answer(): editions without projects, one headless run per edition, redaction of code-like rows
  const cfg = parseConfig(JSON.stringify({ repo: 'o/r', pr: 3, git: '/usr/bin/git', steamRefDir: '/s', toolsDir: '/t', tokenFile: '/k/t',
    rea: { headless: '/g/h.bat', editions: { steam167: { project: '/g/p', name: 'TS3', program: 'TS3W.exe', managedIndex: '/g/ix.json' } } } }), 'linux');
  const files = new Map<string, string>(); let headless = 0;
  const env: ReaEnv = { cfg, workDir: '/w', write: (p, t) => files.set(p, t), read: p => files.get(p) ?? null, loadIndex: () => ix,
    headless: (_ed, qf, of) => { headless++; const lines = files.get(qf)!.trim().split('\n'); files.set(of, lines.map(l => { const [n] = l.split('\t'); return `Q\t${n}\tx\nR\t${n}\t0x00401000\t${l.split('\t')[1] === 'xrefs' ? 'UNCONDITIONAL_CALL\tFUN_00401000\t0x00401000' : 'FUN_00401000\t2'}`; }).join('\n')); return { code: 0, out: '' }; } };
  const req: Request = { id: 'r1', queries: [{ type: 'callers', edition: 'steam167', args: ['0x4E69D0'] }, { type: 'callers', edition: 'ea169', args: ['0x4E69D0'] }, { type: 'callers', edition: 'retail167', args: ['0x4E69D0'] },
    { type: 'il-members', edition: 'steam167', args: ['Ns.Sim'] }, { type: 'il-members', edition: 'ea169', args: ['Ns.Sim'] }, { type: 'callees', edition: 'steam167', args: ['0x4E69D0'] }] };
  const ans = answer(req, env);
  assert.equal(headless, 1, 'one headless run for both steam167 native queries');
  assert.equal(files.get(join('/w', 'steam167-q.tsv')), '0\tcallers\t0x4E69D0\n5\tcallees\t0x4E69D0\n');
  assert.deepEqual(ans.map(a => a.status), ['ok', 'unavailable', 'unavailable', 'ok', 'unavailable', 'empty']);
  assert.match(ans[1].note!, /^needs Lenovo/); assert.match(ans[2].note!, /^not available here/);
  const red = answer({ id: 'r', queries: [{ type: 'il-members', edition: 'steam167', args: ['Ns.Sim'] }] }, { ...env, loadIndex: () => ({ kinds: ['call'], methods: [{ k: 'Ns.Sim::M(IL_0001 ldarg)', a: 0, c: [] }] }) });
  assert.deepEqual([red[0].status, red[0].note], ['redacted', REDACTED]);
  const bad = answer({ id: 'r', queries: [{ type: 'callers', edition: 'steam167', args: ['0x4E69D0'] }] }, { ...env, headless: () => ({ code: 1, out: 'x' }) });
  assert.deepEqual([bad[0].status, bad[0].note], ['error', 'Ghidra headless exit 1']);
  const body = renderComment(req, ans, { sha: 'a'.repeat(40), branch: 'redemptor/x' });
  assert.ok(body.startsWith('**From unnamed build: REA facts `r1`**') && body.includes('1. `callers 0x4E69D0` (steam167): 1 row(s)') && body.includes('0x00401000  FUN_00401000  2') && body.includes('needs Lenovo'));
  assert.equal((body.match(/```/g) ?? []).length % 2, 0);
  // pending requests from git output, then a whole tick with fakes
  const sha = 'a'.repeat(40), reqText = q({});
  const gitCmds = new Set<string>();
  const git: Run = (c, a) => (gitCmds.add(c), a).includes('ls-tree') ? { code: 0, out: 'tools/ci/rea-requests/r1.json\ntools/ci/rea-requests/README.md\ntools/ci/rea-requests/Bad Name.json\n' }
    : a.includes('-s') ? { code: 0, out: `${Buffer.byteLength(reqText)}\n` } : { code: 0, out: reqText };
  const heads = [{ branch: 'redemptor/a', sha, at: 1 }, { branch: 'redemptor/b', sha: 'b'.repeat(40), at: 2 }];
  const pend = pendingRequests(git, '/usr/bin/git', '/m', heads, {});
  assert.deepEqual([...gitCmds], ['/usr/bin/git'], 'git by the configured absolute path');
  assert.deepEqual(pend.map(p => p.id), ['r1'], 'same content on two heads = one request; other file names ignored');
  assert.ok(REQ_PATH.test('tools/ci/rea-requests/xrefs-fb2cd0.json') && !REQ_PATH.test('tools/ci/rea-requests/../x.json') && !REQ_PATH.test('tools/ci/rea-requests/A.json'));
  const posted: string[] = [], tfiles = new Map<string, string>();
  const tenv = (over: Partial<TickEnv> = {}): TickEnv => ({ ...env, cfg, ciDir: join('/r', 'probe-out', 'ci'), queueDir: join('/r', 'probe-out', 'queue'), mainRoot: '/r', now: () => 1, procs: () => [], harnessBusy: () => [],
    exists: p => p === join('/r', 'probe-out', 'queue', 'owners') || tfiles.has(p), list: () => [], mkdir: () => {}, rm: p => { for (const k of [...tfiles.keys()]) if (k === p || k.startsWith(p + sep)) tfiles.delete(k); }, write: (p, t) => { tfiles.set(p, t); files.set(p, t); }, read: p => tfiles.get(p) ?? files.get(p) ?? null,
    run: git, post: async (_r, _p, b) => { posted.push(b); return { ok: true, status: 201 }; }, token: () => 'ghp_' + 'x'.repeat(36), log: () => {}, heads: () => heads,
    pid: 5, alive: () => false, ...over });
  assert.equal(await tick(tenv()), 'rea: answered r1 from redemptor/a aaaaaaaaaaaa');
  assert.ok(posted[0].includes('REA facts `r1`') && posted[0].includes('FUN_00401000'));
  assert.equal(await tick(tenv()), 'rea idle: no new requests');
  assert.match(await tick(tenv({ harnessBusy: () => ['game pid 1'] })), /^rea busy: game pid 1/);
  tfiles.set(join('/r', 'probe-out', 'ci', 'off'), ''); assert.match(await tick(tenv()), /^rea off/); tfiles.delete(join('/r', 'probe-out', 'ci', 'off'));
  tfiles.set(join('/r', 'probe-out', 'ci', 'rea.lock', 'pid'), '7'); assert.equal(await tick(tenv({ alive: p => p === 7 })), 'rea skip: runner 7 still working');
  // a failed post is retried: nothing recorded as done
  tfiles.clear(); files.clear(); posted.length = 0;
  assert.match(await tick(tenv({ post: async () => ({ ok: false, status: 502 }) })), /not posted \(HTTP 502\)/);
  assert.match(await tick(tenv()), /^rea: answered r1/);
  // a refused request still gets its one comment, and nothing runs
  tfiles.clear(); files.clear(); posted.length = 0; headless = 0;
  const evil = JSON.stringify({ id: 'r1', queries: [{ type: 'string-refs', edition: 'steam167', args: ['a" & calc'] }] });
  const egit: Run = (_c, a) => a.includes('ls-tree') ? { code: 0, out: 'tools/ci/rea-requests/r1.json\n' } : a.includes('-s') ? { code: 0, out: `${evil.length}` } : { code: 0, out: evil };
  assert.match(await tick(tenv({ run: egit })), /^rea: answered r1/); assert.equal(headless, 0); assert.ok(posted[0].includes('refused: query 1: string-refs takes text'));
  // bytes-hash through whole ticks: the first window runs; a later request sliding it by one byte is answered "refused", never run
  tfiles.clear(); files.clear(); posted.length = 0; headless = 0;
  const hreq = (id: string, addr: string) => JSON.stringify({ id, queries: [{ type: 'bytes-hash', edition: 'steam167', args: [addr, '16'] }] });
  const hgit = (id: string, text: string): Run => (_c, a) => a.includes('ls-tree') ? { code: 0, out: `tools/ci/rea-requests/${id}.json\n` } : a.includes('-s') ? { code: 0, out: `${text.length}` } : { code: 0, out: text };
  const hashRows: TickEnv['headless'] = (_ed, qf, of) => { headless++; files.set(of, files.get(qf)!.trim().split('\n').map(l => `Q\t${l.split('\t')[0]}\tx\nR\t${l.split('\t')[0]}\t0x004E69D0\t16\ta1b2c3d4`).join('\n')); return { code: 0, out: '' }; };
  assert.match(await tick(tenv({ run: hgit('h1', hreq('h1', '0x4E69D0')), headless: hashRows })), /^rea: answered h1/);
  assert.ok(posted[0].includes('0x004E69D0  16  a1b2c3d4') && headless === 1, posted[0]);
  assert.match(await tick(tenv({ run: hgit('h2', hreq('h2', '0x4E69D1')), headless: hashRows })), /^rea: answered h2/);
  assert.equal(headless, 1, 'the sliding window never reached Ghidra'); assert.ok(posted[1].includes('refused: overlaps a window hashed before'), posted[1]);
  assert.deepEqual(JSON.parse(tfiles.get(join('/r', 'probe-out', 'ci', 'rea-state.json'))!).hash.windows, [[0x4E69D0, 0x4E69E0]]);
  console.log('rea-runner self-check ok');
}

// ---------- real environment ----------
function realTickEnv(cfg: Config, ciDir: string, queueDir: string, mainRoot: string, harnessBusy: TickEnv['harnessBusy'], procs: () => Proc[], me: string | undefined, run: Run, log: (s: string) => void): TickEnv {
  const scriptDir = resolve(import.meta.dirname, '..', 'ghidra');
  return {
    cfg, ciDir, queueDir, mainRoot, me, now: () => Date.now(), procs, harnessBusy, run, log, pid: process.pid,
    alive: pid => { try { process.kill(pid, 0); return true; } catch { return false; } },
    exists: existsSync, list: p => { try { return readdirSync(p); } catch { return []; } }, mkdir: p => mkdirSync(p, { recursive: true }), rm: p => rmSync(p, { recursive: true, force: true }),
    write: (p, t) => writeFileSync(p, t), read: p => { try { return readFileSync(p, 'utf8'); } catch { return null; } },
    post: postComment, token: () => ciToken(),
    loadIndex: ed => { const f = cfg.rea?.editions[ed]?.managedIndex; try { return f ? JSON.parse(readFileSync(f, 'utf8')) : null; } catch { return null; } },
    // analyzeHeadless is a .bat: run through cmd.exe with a fixed line. Every part is a config path (absPathOk: no quotes or shell
    // characters) or a plain name; request fields are only in the query file.
    headless: (ed, qf, of) => {
      const r = cfg.rea!, p = r.editions[ed]!;
      for (const x of [r.headless, p.project, scriptDir, qf, of]) if (!absPathOk(x)) return { code: 3, out: `path refused: ${x}` };
      const line = `"${r.headless}" "${p.project}" ${p.name} -process ${p.program} -noanalysis -readOnly -scriptPath "${scriptDir}" -postScript Facts.java "${qf}" "${of}"`;
      const s = spawnSyncTree('cmd.exe', ['/d', '/s', '/c', `"${line}"`], { verbatim: true, timeout: 15 * 60000, maxBuffer: 64 << 20 });   // the timeout ends cmd's java too
      return { code: s.status ?? 1, out: `${s.stdout ?? ''}${s.stderr ?? ''}` };
    },
  };
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const { values, positionals } = parseArgs({ allowPositionals: true, options: { 'self-check': { type: 'boolean' }, 'dry-run': { type: 'string' }, config: { type: 'string' } } });
  if (values['self-check']) await selfCheck();
  else if (values['dry-run']) {
    const f = values['dry-run'], id = f.replace(/\\/g, '/').split('/').pop()!.replace(/\.json$/, '');
    const v = validateRequest(readFileSync(f, 'utf8'), id);
    if (!v.ok) { console.log(`refused: ${v.why}`); process.exit(1); }
    let cfg: Config | undefined; try { cfg = values.config ? parseConfig(readFileSync(values.config, 'utf8'), process.platform) : undefined; } catch (x) { console.log(String(x)); }
    for (const q of v.req.queries) console.log(`${q.edition} ${q.type} ${q.args.join(' ')}: ${TYPES[q.type].native ? 'Ghidra Facts.java' : 'managed index'}${cfg && !cfg.rea?.editions[q.edition] ? ' (no project here: answered unavailable)' : ''}`);
  } else if (positionals[0] === 'tick') {
    if (process.platform !== 'win32') { console.error('tick runs on Windows only; use --dry-run <request.json>'); process.exit(3); }
    const { realPaths, realProcsWithOwners, runReal } = await import('./mod-poller.ts');
    const { queueDir: QUEUE_DIR, mainRoot: MAIN_ROOT, ciDir: CI_DIR } = realPaths();
    const { busyReasons } = await import('../harness/idle-watchdog.ts');
    const rp = await realProcsWithOwners();
    const cfg = parseConfig(readFileSync(values.config ?? join(CI_DIR, 'config.json'), 'utf8'));
    mkdirSync(CI_DIR, { recursive: true });
    const log = (s: string) => { const l = `${new Date().toISOString().slice(0, 19)}Z ${s}`; console.log(l); try { writeFileSync(join(CI_DIR, 'poller.log'), l + '\n', { flag: 'a' }); } catch { /* log only */ } };
    console.log(await tick(realTickEnv(cfg, CI_DIR, QUEUE_DIR, MAIN_ROOT, busyReasons, rp.procs, rp.me, runReal, log)));
  } else console.log('usage: node tools/ci/rea-runner.ts tick | --dry-run <request.json> | --self-check');
  void dirname;
}
