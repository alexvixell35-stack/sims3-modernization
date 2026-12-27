// Scan a saved copy for names of our own DLLs. FAIL = any type of ours that is not a known hook frame (TYPES, expected 0).
// FRAMES = classes of our method swaps (docs/data/swap-stack-audit.csv): the game writes the declaring type of every method on the
// stack of a sleeping Sim, so a modded save holds them; they hold no object of ours (docs/1016). Listed, never a FAIL.
//   node tools/harness/save-names.ts <save folder or file> [--src mods/ts3fixes/src,mods/ts3agent/src] [--method Name,Name]
//   --baseline <save>: names that this (vanilla, no mod) save also holds are EA names and are not counted
//   node tools/harness/save-names.ts --self-check
// Reads only. A save is a folder of DBPF packages (`<name>.sims3`) and raw files, as save-matrix.ts snapshot() reads them: every
// resource is read after RefPack decompression (compressed === 0xffff), a non-DBPF file is read whole. Names are looked up as
// whole identifiers in 8-bit text (the way a .NET binary serializer writes type names) and in UTF-16LE.
// TYPES = namespace names plus class/struct/enum/interface names found in the source of our DLLs (ts3fixes, ts3agent).
// METHODS = names of our hook methods (every method named *Hook in the source, plus --method): the same frames, listed only. A
// method is never written without its declaring type, and that one is checked.
// The game writes a type with its namespace (`Ts3Fixes.Fixes+GoHomeHook`, read in a modded save of 2026-12-03), so a name EA also
// uses (COMMON, EA_SAME) is skipped bare and still found with our namespace in front.
// mutant: ["hook methods not collected","for (const m of t.matchAll(/\\b([A-Za-z_]\\w*Hook)\\s*\\(/g)) if (m[1].length >= 6) methods.add(m[1]);",""]
// mutant: ["class names not collected","if (m[1].length >= 6 && !COMMON.has(m[1]) && !EA_SAME.has(m[1])) types.add(m[1]);","if (false) types.add(m[1]);"]
// mutant: ["common names collected","&& !COMMON.has(m[1])",""]
// mutant: ["EA names collected","&& !EA_SAME.has(m[1])",""]
// mutant: ["UTF-16 not scanned","const texts = [buf.toString('latin1'), buf.toString('utf16le'), buf.subarray(1).toString('utf16le')];","const texts = [buf.toString('latin1')];"]
// mutant: ["audit column wrong","l.split(/[.,]/)[0].trim()","l.split(/[.,]/)[1].trim()"]
// mutant: ["any Fixes nested class a frame","return !!m && (m[1] === undefined || frames.has(m[1]));","return !!m;"]
// mutant: ["our namespace not a frame","name === 'Ts3Fixes' ||",""]
// mutant: ["non-DBPF read as DBPF","if (pkg.toString('latin1', 0, 4) !== 'DBPF') { yield [file, pkg]; return; }",""]
// mutant: ["whole name not counted","for (const w of new Set([...m[0].split('.'), m[0]]))","for (const w of new Set([...m[0].split('.')]))"]
// mutant: ["retired hook classes forgotten","...RETIRED]","]"]
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { readIndex, refpack } from '../extract-assemblies.ts';

const AUDIT = join(import.meta.dirname, '..', '..', 'docs', 'data', 'swap-stack-audit.csv');
const COMMON = new Set(['Definition', 'Singleton', 'Fixes', 'Instantiator', 'Tuning', 'Program', 'Helper', 'Logic', 'Check', 'Checks', 'Util', 'Args', 'Handlers']);
// EA's own: the type Sims3.Gameplay.Objects.Decorations.Mirror and fields named Mirror (TaskId, CASMode); the field Station of the police
// situations (SimArrestSituation and others). Read in the metadata of the 1.69 assemblies.
const EA_SAME = new Set(['Mirror', 'Station']);
const OURS = /(?<![\w.+])(?:Ts3Fixes|Ts3Agent)\b[\w.]*(?:\+\w+)*/g;
export interface Names { types: Set<string>; methods: Set<string> }

export function namesFromSource(texts: string[], extraMethods: string[] = []): Names {
  const types = new Set<string>(), methods = new Set<string>(extraMethods);
  for (const t of texts) {
    for (const m of t.matchAll(/\bnamespace\s+([A-Za-z_][\w.]*)/g)) { types.add(m[1]); for (const p of m[1].split('.')) if (p.length >= 6) types.add(p); }
    for (const m of t.matchAll(/\b(?:class|struct|enum|interface)\s+([A-Za-z_]\w*)/g)) if (m[1].length >= 6 && !COMMON.has(m[1]) && !EA_SAME.has(m[1])) types.add(m[1]);
    for (const m of t.matchAll(/\b([A-Za-z_]\w*Hook)\s*\(/g)) if (m[1].length >= 6) methods.add(m[1]);
  }
  return { types, methods };
}

// name -> number of whole-identifier hits in one buffer (8-bit and UTF-16LE at both alignments)
export function scanBuffer(buf: Buffer, wanted: Set<string>): Map<string, number> {
  const out = new Map<string, number>();
  const texts = [buf.toString('latin1'), buf.toString('utf16le'), buf.subarray(1).toString('utf16le')];
  for (const s of texts) for (const m of s.matchAll(/[A-Za-z_][A-Za-z0-9_.]{5,}/g)) {
    for (const w of new Set([...m[0].split('.'), m[0]])) if (wanted.has(w)) out.set(w, (out.get(w) ?? 0) + 1);
  }
  return out;
}

// the classes of our method swaps: first column of the audit, `Class.Method`
// hook classes no longer in the audit that saves by older versions still name (docs/1016: VnInst up to v0.3.4)
const RETIRED = ['VnInst'];
export const frameNames = (csv: string) => new Set([...csv.split('\n').slice(1).map(l => l.split(/[.,]/)[0].trim()).filter(Boolean), ...RETIRED]);
// a name as scanBuffer / qualified give it: a frame = our namespace, the class Fixes itself, or a hook class nested in it
export const isFrame = (name: string, frames: Set<string>) => {
  if (name === 'Ts3Fixes' || frames.has(name)) return true;
  if (/^(?:Ts3Fixes\.Fixes\+)?(?:VnInst|VnStart)$/.test(name)) return true;  // one hook, renamed after v0.3.4: old and new saves
  const m = name.match(/^Ts3Fixes\.Fixes(?:\+(\w+))?$/);
  return !!m && (m[1] === undefined || frames.has(m[1]));
};
// type names written with our namespace, whole
export function qualified(buf: Buffer): Map<string, number> {
  const out = new Map<string, number>();
  for (const s of [buf.toString('latin1'), buf.toString('utf16le'), buf.subarray(1).toString('utf16le')])
    for (const m of s.matchAll(OURS)) out.set(m[0], (out.get(m[0]) ?? 0) + 1);
  return out;
}

// every readable part of a save file: [label, bytes]
export function* parts(file: string, pkg: Buffer): Generator<[string, Buffer]> {
  if (pkg.toString('latin1', 0, 4) !== 'DBPF') { yield [file, pkg]; return; }
  const hex = (n: number) => n.toString(16).padStart(8, '0');
  for (const e of readIndex(pkg)) {
    const raw = pkg.subarray(e.offset, e.offset + e.fileSize);
    let b = raw; try { if (e.compressed === 0xffff) b = refpack(raw); } catch { /* an unreadable resource is scanned as stored */ }
    yield [`${file} ${hex(e.type)}:${hex(e.group)}:${e.inst.toString(16).padStart(16, '0')}`, b];
  }
}

export function scanSave(path: string, names: Names) {
  const files = statSync(path).isDirectory() ? readdirSync(path).map(f => join(path, f)) : [path];
  const hits: { kind: 'type' | 'method'; name: string; where: string; n: number }[] = [];
  for (const f of files) for (const [where, b] of parts(f.slice(-40), readFileSync(f))) {
    for (const [name, n] of qualified(b)) if (name.includes('.')) hits.push({ kind: 'type', name, where, n });
    for (const [kind, set] of [['type', names.types], ['method', names.methods]] as const)
      for (const [name, n] of scanBuffer(b, set)) hits.push({ kind, name, where, n });
  }
  return hits;
}

function sourceTexts(dirs: string[]): string[] {
  const out: string[] = [];
  const walk = (d: string) => { for (const e of readdirSync(d, { withFileTypes: true })) { const p = join(d, e.name); if (e.isDirectory()) walk(p); else if (p.endsWith('.cs')) out.push(readFileSync(p, 'utf8')); } };
  for (const d of dirs) if (existsSync(d)) walk(d);
  return out;
}

function selfCheck() {
  const n = namesFromSource(['namespace Ts3Fixes { class OrTestOrder {} static void ProcessHook() {} }']);
  assert.ok(n.types.has('OrTestOrder') && n.types.has('Ts3Fixes') && n.methods.has('ProcessHook'));
  const clean = Buffer.from('EA Sims3.Gameplay.Abstracts.Sim Definition Singleton ProcessCommand');
  assert.equal(scanBuffer(clean, n.types).size + scanBuffer(clean, n.methods).size, 0);
  const dirty = Buffer.concat([Buffer.from('xx Ts3Fixes.OrTestOrder yy ProcessHook zz'), Buffer.from('OrTestOrder', 'utf16le')]);
  const t = scanBuffer(dirty, n.types), m = scanBuffer(dirty, n.methods);
  assert.deepEqual([...t.keys()].sort(), ['OrTestOrder', 'Ts3Fixes']); assert.equal(t.get('OrTestOrder'), 2); assert.equal(m.get('ProcessHook'), 1);
  const fr = frameNames('hook,target\nGoHomeHook.Run,Sim\nVnInst.RunHook,InteractionInstance\n');
  const q = [...qualified(Buffer.from('a\0Ts3Fixes.Fixes+GoHomeHook\0Ts3Fixes.Fixes\0Ts3Fixes.Fixes+OrTestOrder+Definition\0Sims3.Gameplay.Objects.Decorations.Mirror\0Ts3Fixes.FarSurfaceCore+Mirror')).keys()];
  assert.deepEqual(q.filter(x => isFrame(x, fr)), ['Ts3Fixes.Fixes+GoHomeHook', 'Ts3Fixes.Fixes']);
  assert.deepEqual(q.filter(x => !isFrame(x, fr)), ['Ts3Fixes.Fixes+OrTestOrder+Definition', 'Ts3Fixes.FarSurfaceCore+Mirror']);
  assert.equal([...qualified(Buffer.from('Ts3Fixes.Fixes+RcLot', 'utf16le')).keys()].join(), 'Ts3Fixes.Fixes+RcLot');
  assert.ok(isFrame('VnInst', fr) && !isFrame('RcLot', fr) && !isFrame('Ts3Agent.Plugin', fr));
  const real = frameNames(readFileSync(AUDIT, 'utf8')); assert.ok(real.size > 500 && real.has('FvRouteHook') && real.has('VnInst') && isFrame('VnInst', real) && isFrame('Ts3Fixes.Fixes+VnStart', real) && !real.has('OrTestOrder'));
  assert.ok(isFrame('Ts3Fixes', fr) && !isFrame('Ts3Fixes.Fixes+RcLot', fr) && isFrame('Ts3Fixes.Fixes+VnStart', fr), 'only known hook classes are frames');
  const skip = namesFromSource(['class Mirror {} class Station {} class Definition {} class Keeper {}']).types;
  assert.ok(!skip.has('Mirror') && !skip.has('Station') && !skip.has('Definition') && skip.has('Keeper'), 'EA and common names are not ours');
  assert.equal(scanBuffer(Buffer.from('a Ts3Fixes.OrTestOrder b'), new Set(['Ts3Fixes.OrTestOrder'])).get('Ts3Fixes.OrTestOrder'), 1, 'a whole dotted name counts');
  assert.equal([...parts('f', dirty)].length, 1); // not DBPF: read whole
  console.log('save-names self-check ok (raw file and UTF-16 only; a DBPF resource goes through readIndex/refpack as in save-matrix.ts snapshot)');
}

if (import.meta.url === `file://${process.argv[1].replace(/\\/g, '/')}` || process.argv[1]?.endsWith('save-names.ts')) {
  const { values, positionals } = parseArgs({ allowPositionals: true, options: { src: { type: 'string', default: 'mods/ts3fixes/src,mods/ts3agent/src' }, method: { type: 'string', default: '' }, baseline: { type: 'string' }, 'self-check': { type: 'boolean' } } });
  if (values['self-check']) selfCheck();
  else if (!positionals[0]) { console.error('usage: save-names.ts <save folder or file> [--src dirs] [--method names] | --self-check'); process.exit(2); }
  else {
    const names = namesFromSource(sourceTexts(values.src!.split(',').map(d => resolve(d))), values.method ? values.method.split(',') : []);
    const base = values.baseline ? new Set(scanSave(resolve(values.baseline), names).map(h => h.name)) : new Set<string>();
    const hits = scanSave(resolve(positionals[0]), names).filter(h => !base.has(h.name));
    const frames = frameNames(readFileSync(AUDIT, 'utf8'));
    const bad = hits.filter(h => h.kind === 'type' && !isFrame(h.name, frames));
    const seen = (l: typeof hits) => { const n = [...new Set(l.map(h => h.name))]; return `${n.length} [${n.slice(0, 80).join(', ')}]`; };
    for (const h of bad.slice(0, 60)) console.log(`${h.kind} ${h.name} x${h.n} in ${h.where}`);
    console.log(`names checked: ${names.types.size} type/namespace, ${names.methods.size} method`);
    console.log(`FRAMES (known hook classes on saved Sim stacks, no FAIL): ${seen(hits.filter(h => h.kind === 'type' && isFrame(h.name, frames)))}`);
    console.log(`METHODS of those frames (no FAIL): ${seen(hits.filter(h => h.kind === 'method'))}`);
    console.log(`TYPES of ours besides them: ${seen(bad)}  ${bad.length ? 'FAIL (0 expected)' : 'PASS'}`);
    process.exit(bad.length ? 1 : 0);
  }
}
