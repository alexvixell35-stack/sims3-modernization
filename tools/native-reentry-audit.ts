// Native re-entry audit (docs/405 §1 / §7): which ts3fixes hooks run inside an EA native event or callback (World.On* statics,
// route callbacks, synchronous SACS events), and does every heavy lot sink they reach sit behind the kCloudedNativeEventDefer gate?
//   (1) entry handlers from the managed call graph (game-copy/analysis/callgraph/index.json): every World.On* static,
//       LotManager.OnRoutingEvent*Handler, EventQueue.OnNativeEvent; forward closure (depth 9), delegate invokes expanded to the
//       delegates stored in the fields the dispatcher reads (dlg -> add_/set_ accessor or the registering method's own field write);
//       intersected with the swap rows of docs/data/swap-stack-audit.csv.
//   (2) from each reached hook, a name-level call graph of mods/ts3fixes/src to the heavy set (CbPageIn, SpiBeforeSync, ... ).
//   (3) a chain PASSes when its entry dispatcher is one of the gate swaps (ApplyCloudedNativeEventTuned) and the path to the
//       sink passes a method that asks NevDefers(); else FAIL. Names and file:line only, never decompiled text.
// Usage: node tools/native-reentry-audit.ts [--json] [--index <index.json>] [--src <dir>] [--swaps <csv>] [--depth 9]
//        node tools/native-reentry-audit.ts --self-check   (fixture graph + regex cases; no game copy needed)
// Exit 1 on any ungated chain. shortcut: the source graph is by method name (overloads and same-named methods merge, so it
// over-reports reachable sinks, never under-reports); upgrade to a Roslyn pass if the FAIL list gets noisy.
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..');
const arg = (n: string, d: string) => { const i = process.argv.indexOf(n); return i > 0 && process.argv[i + 1] ? process.argv[i + 1] : d; };

export const HEAVY = ['CbPageIn', 'SpiBeforeSync', 'SpiSliceRest', 'PageInSlice', 'ClSlFlush', 'RcSliceFlush', 'RcSliceFlushLot', 'RcSliceFlushAny',
  'RcOut', 'FpoBegin', 'Destroy', 'DestroyObject', 'CreateObject'];
export const ENTRY_RE = /^(Sims3\.SimIFace\.World::On\w+\(|Sims3\.Gameplay\.Core\.LotManager::OnRoutingEvent\w*Handler\(|ScriptCore\.EventQueue::OnNativeEvent\()/;
export const ACCESSOR_RE = /::(add|set)_(\w+)\(/;
// C# method definition line (ts3fixes style): modifiers, return type, name, '(' ; not a call, not a control statement
export const DEF_RE = /^\s*(?:(?:public|private|internal|protected|static|override|virtual|new|sealed|unsafe|extern|abstract)\s+)+(?:[\w.<>\[\],? ]+?\s+)?(\w+)\s*\((?:[^;{]*$|.*\{)/;
export const CALL_RE = /(^|[^\w.]|\.)(\w+)\s*\(/g;   // group 1 '.' = member call (x.Destroy(): a sink, never expanded)
const KW = new Set(['if', 'for', 'foreach', 'while', 'switch', 'catch', 'using', 'lock', 'return', 'new', 'typeof', 'sizeof', 'default', 'nameof', 'base', 'this', 'checked', 'unchecked', 'fixed']);

type Rec = { k: string; a: number; c: number[]; fr?: number[]; fw?: number[] };
type Ix = { kinds: string[]; methods: Rec[]; fields?: string[] };
export type Swap = { hook: string; target: string; method: string; file: string };
export type SrcGraph = Map<string, { file: string; line: number; calls: Set<string>; heavyMember: Set<string>; gate: boolean }>;
export type Row = { entry: string; reached: string; hook: string; sink: string; path: string[]; entryGated: boolean; sinkGated: boolean; verdict: 'PASS' | 'FAIL' | 'REVIEWED' };
// hook > sink pairs read by hand (docs/405 §7.3): the sink is not lot / Sim work the gate exists for; any new pair FAILs
export const REVIEWED = new Map<string, string>([
  ['BDcHook.CleanupHook>Destroy', 'EpBatch1aLogic.cs: destroys the display case prop / jig the EA reset leaked (one object, no lot or Sim)'],
  ['InvNotYetHook.AddHook>Destroy', 'InvNotYet.cs: destroys the item EA failed to put in the inventory (one object, EA bug fix)'],
]);

// (1) EA closure: entry key -> set of method keys reached (depth-limited BFS; a cycle stops at the visited set)
// ov(gi) = override ids of a virtual (managed-callgraph overrideIds); virt / iface / cons edges enter them in the first ovHops hops
export function closure(ix: Ix, depth: number, ov?: (gi: number) => number[], ovHops = 4): Map<string, Set<string>> {
  const K = ix.kinds, M = ix.methods, subs = new Map<number, Set<number>>();   // field -> delegate targets stored there
  const accW = new Map<string, number[]>();                                      // accessor method key -> fields it writes
  M.forEach((m) => { if (ACCESSOR_RE.test(m.k)) accW.set(m.k, m.fw ?? []); });
  M.forEach((m) => {
    let pend: number[] = [];
    for (let x = 0; x < m.c.length; x += 2) {
      const t = m.c[x], kind = K[m.c[x + 1]], tk = M[t]?.k ?? '';
      if (kind === 'dlg') pend.push(t);
      else if (pend.length && (kind === 'call' || kind === 'cv') && accW.has(tk)) { for (const f of accW.get(tk)!) for (const d of pend) (subs.get(f) ?? subs.set(f, new Set()).get(f)!).add(d); pend = []; }
    }
    if (pend.length) for (const f of m.fw ?? []) for (const d of pend) (subs.get(f) ?? subs.set(f, new Set()).get(f)!).add(d);   // direct stfld / Combine + stsfld
  });
  const out = new Map<string, Set<string>>();
  M.forEach((m, i) => {
    if (!ENTRY_RE.test(m.k)) return;
    const seen = new Set<number>([i]); let front = [i];
    for (let d = 0; d < depth && front.length; d++) {
      const next: number[] = [];
      for (const q of front) {
        const r = M[q]; if (!r) continue;
        const add = (t: number) => { if (!seen.has(t)) { seen.add(t); next.push(t); } };
        let dinv = false;
        for (let x = 0; x < r.c.length; x += 2) {
          const kind = K[r.c[x + 1]];
          if (kind === 'dinv') dinv = true; else if (kind !== 'dlg') add(r.c[x]);
          if (ov && d < ovHops && (kind === 'virt' || kind === 'iface' || kind === 'cons')) for (const o of ov(r.c[x])) add(o);
        }
        if (dinv) for (const f of r.fr ?? []) for (const t of subs.get(f) ?? []) add(t);
      }
      front = next;
    }
    out.set(m.k, new Set([...seen].map((s) => M[s].k)));
  });
  return out;
}

// short "Type::Method" match of a swap row against a full key "Ns.Outer+Type::Method(args)"
export function swapHits(key: string, s: Swap): boolean {
  const m = /([\w+]+)::(\w+)\(/.exec(key.replace(/^.*\.(?=[\w+]+::)/, ''));
  if (!m || m[2] !== s.method) return false;
  const types = m[1].split('+');
  return types[types.length - 1] === s.target || m[1] === s.target;
}

// (2) ts3fixes source graph by method name
export function parseSrc(files: { file: string; text: string }[]): SrcGraph {
  const g: SrcGraph = new Map();
  for (const { file, text } of files) {
    const lines = text.split(/\r?\n/);
    for (let i = 0; i < lines.length; i++) {
      const d = DEF_RE.exec(lines[i]);
      if (!d || KW.has(d[1])) continue;
      let depth = 0, started = false, body = '';
      for (let j = i; j < lines.length; j++) {
        const l = j === i ? lines[j].slice(lines[j].indexOf(d[1]) + d[1].length) : lines[j];
        for (const ch of l) { if (ch === '{') { depth++; started = true; } else if (ch === '}') depth--; }
        body += l + '\n';
        if (started && depth <= 0) break;
        if (!started && /;\s*$/.test(l)) break;   // abstract / extern declaration
      }
      // unqualified calls are expanded (ts3fixes statics); member calls (dict.Add, obj.Destroy) only count as heavy sinks,
      // else every collection Add / Get would merge with a same-named ts3fixes method
      // by name (callees) and by file:name (a swap row's hook: the hook in its own file, not every same-named hook)
      for (const key of [d[1], file + ':' + d[1]]) {
        const e = g.get(key) ?? { file, line: i + 1, calls: new Set<string>(), heavyMember: new Set<string>(), gate: false };
        for (const c of body.matchAll(CALL_RE)) {
          if (KW.has(c[2]) || c[2] === d[1]) continue;
          if (c[1] !== '.') e.calls.add(c[2]); else if (HEAVY.includes(c[2])) e.heavyMember.add(c[2]);
        }
        if (/\bNevDefers\(\)/.test(body)) e.gate = true;
        g.set(key, e);
      }
    }
  }
  return g;
}

// every heavy sink reachable from `start` (depth-limited); sinkGated = some method on the path (sink included) asks NevDefers()
export function sinks(g: SrcGraph, start: string, depth: number): { sink: string; path: string[]; gated: boolean }[] {
  const out: { sink: string; path: string[]; gated: boolean }[] = [], best = new Map<string, boolean>();
  const walk = (n: string, path: string[], gated: boolean, d: number) => {
    const e = g.get(d === 0 ? start : n), gHere = gated || !!e?.gate;
    if (HEAVY.includes(n) && path.length > 1) {
      const k = n + '|' + gHere;
      if (!best.has(k)) { best.set(k, true); out.push({ sink: n, path, gated: gHere }); }
    }
    if (!e) return;
    for (const c of e.heavyMember) { const k = c + '|' + gHere; if (!best.has(k)) { best.set(k, true); out.push({ sink: c, path: [...path, '.' + c], gated: gHere }); } }
    if (d >= depth) return;
    for (const c of e.calls) if (!path.includes(c) && !/Orig$/.test(c)) walk(c, [...path, c], gHere, d + 1);   // a cycle stops at the path
  };
  walk(start, [start.replace(/^.*:/, '')], false, 0);
  return out;
}

export function gateTargets(src: string): Set<string> {
  const s = new Set<string>();
  const b = src.slice(src.indexOf('static void ApplyCloudedNativeEventTuned'), src.indexOf('static bool NevBind('));
  for (const m of b.matchAll(/NevBind\(typeof\(([\w.]+)\), "(\w+)"/g)) s.add(m[1].split('.').pop() + '::' + m[2]);
  return s;
}

export function audit(ix: Ix, swaps: Swap[], g: SrcGraph, gates: Set<string>, depth: number, ov?: (gi: number) => number[], ovHops = 4): Row[] {
  const rows: Row[] = [];
  for (const [entry, reached] of closure(ix, depth, ov, ovHops)) {
    const em = /([\w+]+)::(\w+)\(/.exec(entry.replace(/^.*\.(?=[\w+]+::)/, ''))!;
    const entryGated = gates.has(em[1].split('+').pop() + '::' + em[2]);
    for (const k of reached) for (const s of swaps) {
      if (!swapHits(k, s)) continue;
      const hook = s.hook.split('.').pop()!, start = g.has(s.file + ':' + hook) ? s.file + ':' + hook : hook;
      for (const r of sinks(g, start, depth)) rows.push({ entry, reached: k, hook: s.hook, sink: r.sink, path: r.path, entryGated, sinkGated: r.gated, verdict: entryGated && r.gated ? 'PASS' : REVIEWED.has(s.hook + '>' + r.sink) ? 'REVIEWED' : 'FAIL' });
    }
  }
  return rows;
}

function csvSwaps(text: string): Swap[] {
  const [head, ...rows] = text.split(/\r?\n/).filter(Boolean);
  const h = head.split(',');
  return rows.map((r) => { const c = r.split(','); return { hook: c[h.indexOf('hook')], target: c[h.indexOf('target')], method: c[h.indexOf('method')], file: c[h.indexOf('file')] }; });
}

function selfCheck(): void {
  const eq = (a: unknown, b: unknown, m: string) => { if (JSON.stringify(a) !== JSON.stringify(b)) { console.error(`FAIL ${m}: want ${JSON.stringify(b)} got ${JSON.stringify(a)}`); process.exitCode = 1; } };
  // regex cases (project rule: every parser regex has cases)
  eq(DEF_RE.exec('        static bool CbPageIn(ulong id, string why)')?.[1], 'CbPageIn', 'def: static bool');
  eq(DEF_RE.exec('            public static void LotUpdHook(ulong o, ulong l, int lv, int r) { string p = 1; }')?.[1], 'LotUpdHook', 'def: one-line body');
  eq(DEF_RE.exec('            public void EqHook(uint t, uint st, uint id, string m) {')?.[1], 'EqHook', 'def: instance');
  eq(DEF_RE.exec('        public static Dictionary<ulong, bool> Map(int a)')?.[1], 'Map', 'def: generic return');
  eq(DEF_RE.exec('            if (CbPageIn(id, why)) return;'), null, 'def: call is not a def');
  eq(DEF_RE.exec('            CbPageIn(id, why);'), null, 'def: statement is not a def');
  eq(DEF_RE.exec('        static readonly int[] sX = new int[4];'), null, 'def: field is not a def');
  eq([...'a.Destroy(); CbPageIn (x); if (y) Foo(z);'.matchAll(CALL_RE)].map((m) => (m[1] === '.' ? '.' : '') + m[2]), ['.Destroy', 'CbPageIn', 'if', 'Foo'], 'call: names, member flag');
  eq([...'Fixes.CbPageIn(1); sD.Add(k);'.matchAll(CALL_RE)].map((m) => (m[1] === '.' ? '.' : '') + m[2]), ['.CbPageIn', '.Add'], 'call: qualified = member');
  eq(ACCESSOR_RE.exec('Sims3.SimIFace.World::add_OnObjectPendingDestructionEventHandler(System.EventHandler)')?.[2], 'OnObjectPendingDestructionEventHandler', 'accessor: add_');
  eq(ENTRY_RE.test('Sims3.SimIFace.World::OnObjectPendingDestruction(ulong,ulong)'), true, 'entry: World.On*');
  eq(ENTRY_RE.test('Sims3.Gameplay.Core.LotManager::OnRoutingEvent_ObstaclesEncountered_Handler(object,X)'), true, 'entry: obstacles handler');
  eq(ENTRY_RE.test('ScriptCore.EventQueue::OnNativeEvent(uint,uint,uint,string)'), true, 'entry: SACS');
  eq(ENTRY_RE.test('Sims3.Gameplay.Core.LotManager::OnWorldEvent(object,System.EventArgs)'), false, 'entry: LotManager.OnWorldEvent is a subscriber, not an entry');
  eq(swapHits('Sims3.Gameplay.Core.PlumbBob::OnObjectPendingDestruction(object,System.EventArgs)', { hook: 'H.X', target: 'PlumbBob', method: 'OnObjectPendingDestruction', file: '' }), true, 'swap: short type');
  eq(swapHits('Sims3.Gameplay.Situations.PaperBoySituation+Deliver::Go(object)', { hook: 'H.X', target: 'Deliver', method: 'Go', file: '' }), true, 'swap: nested type');
  eq(swapHits('Sims3.Gameplay.Core.PlumbBob::OnObjectPendingDestructionX(object)', { hook: 'H.X', target: 'PlumbBob', method: 'OnObjectPendingDestruction', file: '' }), false, 'swap: name prefix is no hit');
  // fixture graph: World.OnObjectPendingDestruction (dinv) -> PlumbBob.OnPD (subscribed via add_) and PaperBoy.OnPD (Combine + stsfld);
  // route handler -> Steering (override expanded by the cv edge) -> cycle back to the route handler
  const kinds = ['call', 'cv', 'virt', 'iface', 'ifaceN', 'newobj', 'dlg', 'dinv', 'cons'], C = 0, CV = 1, NEW = 5, DLG = 6, DINV = 7;
  const methods: Rec[] = [
    { k: 'Sims3.SimIFace.World::OnObjectPendingDestruction(ulong,ulong)', a: 1, c: [6, DINV], fr: [0] },          // 0
    { k: 'Sims3.Gameplay.Core.PlumbBob::OnPD(object,System.EventArgs)', a: 3, c: [] },                             // 1
    { k: 'Sims3.Gameplay.Situations.PaperBoy::OnPD(object,System.EventArgs)', a: 3, c: [] },                       // 2
    { k: 'Sims3.Gameplay.Core.PlumbBob::Startup()', a: 3, c: [1, DLG, 7, NEW, 5, C] },                             // 3
    { k: 'Sims3.Gameplay.Situations.PaperBoy::Init()', a: 3, c: [2, DLG, 7, NEW], fw: [0] },                       // 4
    { k: 'Sims3.SimIFace.World::add_OnPDEventHandler(System.EventHandler)', a: 1, c: [], fw: [0] },                // 5
    { k: 'System.EventHandler::Invoke(object,System.EventArgs)', a: 9, c: [] },                                    // 6
    { k: 'System.EventHandler::.ctor(object,IntPtr)', a: 9, c: [] },                                               // 7
    { k: 'Sims3.Gameplay.Core.LotManager::OnRoutingEventHandler(object,Sims3.SimIFace.World+OnRoutingEventArgs)', a: 3, c: [9, CV] }, // 8
    { k: 'Sims3.Gameplay.Routing.SteeringAdaptor::Handle(object)', a: 3, c: [8, C] },                              // 9
    { k: 'Sims3.Gameplay.Routing.Base::Go(object)', a: 3, c: [] },                                                 // 10
    { k: 'Sims3.Gameplay.Routing.Derived::Go(object)', a: 3, c: [] },                                              // 11
  ];
  methods[9].c.push(10, 2);   // virt edge to the declared Base::Go
  const ov = (gi: number) => (gi === 10 ? [11] : []);
  const ix: Ix = { kinds, methods, fields: ['Sims3.SimIFace.World::sOnPD'] };
  const cl = closure(ix, 9);
  eq([...cl.keys()].length, 2, 'closure: two entries (World static, route handler)');
  eq([...cl.get(methods[0].k)!].sort(), [methods[0].k, methods[1].k, methods[2].k].sort(), 'closure: dinv reaches both subscribers (accessor and direct field write), not Invoke');
  eq([...cl.get(methods[8].k)!].sort(), [methods[8].k, methods[9].k, methods[10].k].sort(), 'closure: route cycle stops, no override without ov');
  eq(closure(ix, 9, ov).get(methods[8].k)!.has(methods[11].k), true, 'closure: override entered within ovHops');
  eq(closure(ix, 9, ov, 1).get(methods[8].k)!.has(methods[11].k), false, 'closure: override not entered past ovHops');
  const src = [
    { file: 'A.cs', text: 'class F {\n        static void PlumbHook(object s) {\n            Mid(s);\n        }\n        static void Mid(object s) { if (x) Back(s); CbPageIn(1, "x"); }\n        static void Back(object s) { Mid(s); CbPageIn(2, "y"); }\n' +
      '        static bool CbPageIn(ulong id, string why)\n        {\n            bool nev = NevDefers();\n            if (!nev) SpiBeforeSync(id);\n            return true;\n        }\n' +
      '        static void BoyHook(object s) { DestroyObject(s); sList.Add(s); s.Destroy(); }\n        static void SteerHook2(object s) { SteerOrig(s); }\n        static void SteerOrig(object s) { CbPageIn(4, "w"); }\n        static void Add(object s) { CbPageIn(3, "z"); }\n        static void SteerHook(object s) { SteerHook(s); }\n}\n' },
  ];
  src.push({ file: 'B.cs', text: '        static void PlumbHook(object s) { s.Destroy(); }\n' });
  const g = parseSrc(src);
  eq(g.get('B.cs:PlumbHook')?.heavyMember.has('Destroy'), true, 'src: per-file entry');
  eq(g.get('A.cs:PlumbHook')?.heavyMember.has('Destroy'), false, 'src: a same-named hook in another file stays apart');
  eq(g.get('Mid')?.line, 5, 'src: def line');
  eq(g.get('CbPageIn')?.gate, true, 'src: gate seen');
  eq([...(g.get('PlumbHook')?.calls ?? [])], ['Mid'], 'src: calls');
  const swaps: Swap[] = [
    { hook: 'PbHook.PlumbHook', target: 'PlumbBob', method: 'OnPD', file: 'A.cs' },
    { hook: 'BoyH.BoyHook', target: 'PaperBoy', method: 'OnPD', file: 'A.cs' },
    { hook: 'St.SteerHook', target: 'SteeringAdaptor', method: 'Handle', file: 'A.cs' },
  ];
  const gates = gateTargets('static void ApplyCloudedNativeEventTuned() { NevBind(typeof(World), "OnObjectPendingDestruction", a); }\nstatic bool NevBind(');
  eq([...gates], ['World::OnObjectPendingDestruction'], 'gates: parsed');
  const rows = audit(ix, swaps, g, gates, 9);
  const v = rows.map((r) => `${r.hook}>${r.sink}:${r.verdict}`).sort();
  eq(v, ['BoyH.BoyHook>Destroy:FAIL', 'BoyH.BoyHook>DestroyObject:FAIL', 'PbHook.PlumbHook>CbPageIn:PASS', 'PbHook.PlumbHook>SpiBeforeSync:PASS'], 'audit: gated page-in PASS, ungated destroy FAIL, cycle without sink no row');
  eq(rows.find((r) => r.sink === 'CbPageIn')?.path, ['PlumbHook', 'Mid', 'Back', 'CbPageIn'], 'audit: path (source cycle Mid <-> Back stops at the path)');
  eq(sinks(g, 'CbPageIn', 9).map((s) => s.sink), ['SpiBeforeSync'], 'sinks: inside the gate method counts as gated');
  eq(sinks(g, 'CbPageIn', 9)[0].gated, true, 'sinks: gated flag');
  // an ungated entry (route handler not in the gate set) fails even with a gated sink
  const rows2 = audit(ix, [{ hook: 'X.PlumbHook', target: 'SteeringAdaptor', method: 'Handle', file: 'A.cs' }], g, gates, 9);
  eq(rows2.map((r) => r.verdict), ['FAIL', 'FAIL'], 'audit: entry without a gate swap FAILs');
  eq(sinks(g, 'SteerHook2', 9).length, 0, 'sinks: an *Orig stub (EA body) is not followed');
  REVIEWED.set('BoyH.BoyHook>Destroy', 'fixture');
  eq(audit(ix, swaps, g, gates, 9).filter((r) => r.hook === 'BoyH.BoyHook').map((r) => r.sink + ':' + r.verdict).sort(), ['Destroy:REVIEWED', 'DestroyObject:FAIL'], 'audit: reviewed pair, other sink still FAILs');
  REVIEWED.delete('BoyH.BoyHook>Destroy');
  if (!process.exitCode) console.log('native-reentry-audit self-check ok');
}

if (process.argv.includes('--self-check')) selfCheck();
else {
  const idx = arg('--index', join(ROOT, 'game-copy', 'analysis', 'callgraph', 'index.json'));
  if (!existsSync(idx)) { console.error(`no call-graph index at ${idx} (game-copy); run tools/managed-callgraph.ts first`); process.exit(2); }
  const srcDir = arg('--src', join(ROOT, 'mods', 'ts3fixes', 'src')), depth = Number(arg('--depth', '9'));
  const ix: Ix = JSON.parse(readFileSync(idx, 'utf8'));
  const swaps = csvSwaps(readFileSync(arg('--swaps', join(ROOT, 'docs', 'data', 'swap-stack-audit.csv')), 'utf8'));
  const files = readdirSync(srcDir).filter((f) => f.endsWith('.cs')).map((f) => ({ file: f, text: readFileSync(join(srcDir, f), 'latin1') }));
  const g = parseSrc(files);
  const venues = files.find((f) => f.file === 'CloudedVenues.cs')?.text ?? '';
  const ovHops = Number(arg('--ov-hops', '4'));
  const { overrideIds } = ovHops > 0 ? await import('./managed-callgraph.ts') : { overrideIds: undefined };
  const rows = audit(ix, swaps, g, gateTargets(venues), depth, overrideIds, ovHops);
  const fails = rows.filter((r) => r.verdict === 'FAIL');
  if (process.argv.includes('--json')) console.log(JSON.stringify({ rows, fails: fails.length }, null, 1));
  else {
    console.log('verdict | entry | reached | hook (file:line) | sink | entry gated | sink gated | path');
    for (const r of rows) { const e = g.get(r.hook.split('.').pop()!); console.log(`${r.verdict} | ${r.entry} | ${r.reached} | ${r.hook} (${e?.file}:${e?.line}) | ${r.sink} | ${r.entryGated} | ${r.sinkGated} | ${r.path.join(' > ')}`); }
    console.log(`native-reentry-audit: ${rows.length} chains, ${fails.length} FAIL, ${rows.filter((r) => r.verdict === 'REVIEWED').length} REVIEWED`);
  }
  if (fails.length) process.exit(1);
}
