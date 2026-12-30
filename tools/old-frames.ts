// Can a frame saved by a released Ts3Fixes resume in a wrong or incompatible body of this one? (docs/1021-old-hook-bodies.md;
// used by tools/selftest/hookbodies). Compares built DLLs, not sources. A frame resumes in the method of its name with the same IL
// checksum, else (SsRemap) in the only method of ours with that checksum. The checksum covers opcodes only: callees, local types
// and evaluation-stack types may differ.
//   node tools/old-frames.ts <base ref>      (needs TS3_REF_DIR or game-copy/assemblies)
import { execFileSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { methodSums } from './il-checksum.ts';
import { loadStandalone, methodLocals, type Index } from './managed-callgraph.ts';
import { callSites, stableType } from './waiting-hook-locals.ts';
import { analyze, type Cls } from './waiting-hook-sleep.ts';

const ROOT = resolve(import.meta.dirname, '..');
export const REF_DIR = process.env.TS3_REF_DIR ?? join(ROOT, 'game-copy', 'assemblies');
// the game's call graph (node tools/managed-callgraph.ts --index): which released frames can be on a saved stack
export const INDEX = join(REF_DIR, '..', 'analysis', 'callgraph', 'index.json');

// id: full signature; key: Class.Method (the allow.txt name); frame: what a saved frame holds, by slot
export type M = { id: string; key: string; type: string; name: string; sig: string; sum: number; sleep: Cls; locals: string; stack: string; callees: string };
// diff: only what differs, the part an allow line of tools/selftest/oldframes pins
export type Frames = { fail: { key: string; why: string; id: string; diff: string }[]; dropped: M[]; same: number; refused: number[] };

// The method a saved frame of `b` goes on in: its own name, else the only method of ours with the checksum; null = the frame drops.
// mutant: ["own name with another checksum taken", " && h.sum === b.sum);", ");"]
// mutant: ["own name not preferred", "if (own) return own;", ""]
// mutant: ["first of two twins taken", "twins.length === 1 ? twins[0] : null", "twins[0] ?? null"]
export function landing(b: M, head: M[]): M | null {
  const own = head.find(h => h.id === b.id && h.sum === b.sum);
  if (own) return own;
  const twins = head.filter(h => h.sum === b.sum);
  return twins.length === 1 ? twins[0] : null;
}

// The changed elements of two lists, each with its count; lists of another length in full.
// mutant: ["lists of other length compared by element", "if (x.length !== y.length)", "if (false)"]
function delta(a: string, b: string): string {
  const x = a.split(','), y = b.split(',');
  if (x.length !== y.length) return `[${a}]>[${b}]`;
  const n = new Map<string, number>();
  x.forEach((v, i) => { if (v !== y[i]) { const k = `${v}>${y[i]}`; n.set(k, (n.get(k) ?? 0) + 1); } });
  return [...n].map(([k, c]) => `${k} x${c}`).join(' ');
}

// mutant: ["never-sleeping frames compared", "if (b.sleep === 'no') continue;", ""]
// mutant: ["kept release body not recognised", ".replace(/_v\\d+(?=>|$)/, '')", ""]
// mutant: ["changed locals pass", "if (h.locals !== b.locals)", "if (false)"]
// mutant: ["changed stack passes", "if (h.stack !== b.stack)", "if (false)"]
// mutant: ["changed callees pass", "if (h.callees !== b.callees)", "if (false)"]
// SsSumTable.Refused (SsRemapCore.cs): released sums savedstacks does not hand to any method of ours
export function refusedSums(src = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'SsRemapCore.cs'), 'utf8')): number[] {
  const list = /uint\[\] Refused = \{([^}]*)\}/.exec(src);
  if (!list) throw new Error('SsRemapCore.cs: no Refused list');
  return [...list[1].replace(/\/\/[^\n]*/g, '').matchAll(/0x[0-9a-f]+/gi)].map(m => Number(m[0]));
}

export function compareFrames(base: M[], head: M[], refused: number[] = refusedSums()): Frames {
  const out: Frames = { fail: [], dropped: [], same: 0, refused: [] };
  for (const b of base) {
    if (b.sleep === 'no') continue;  // no call under it can sleep: never on a saved stack
    const h = landing(b, head);
    if (!h) {
      out.dropped.push(b);
      // a refused sum two of our methods share (a hook body and its copy under the game's name) still has a frame to keep out
      if (refused.includes(b.sum >>> 0) && head.some(x => x.sum === b.sum)) out.refused.push(b.sum >>> 0);
      continue;
    }
    const why: string[] = [];
    // a released body kept as <Method>_v<release> in the same class is where the frame is meant to go
    const plain = (n: string) => n.replace(/_v\d+(?=>|$)/, '').replace(/b__[0-9a-f]+$/, 'b__');  // a lambda's number moves with unrelated code
    const meant = h.type === b.type && h.sig === b.sig && plain(h.name) === plain(b.name);
    if (!meant && refused.includes(b.sum >>> 0)) { out.dropped.push(b); out.refused.push(b.sum >>> 0); continue; }
    if (!meant) why.push(`resumes in another method, ${h.id}`);
    if (h.locals !== b.locals) why.push(`locals [${b.locals}] -> [${h.locals}]`);
    if (h.stack !== b.stack) why.push(`stack under a call [${b.stack}] -> [${h.stack}]`);
    if (h.callees !== b.callees) why.push(`callees [${b.callees}] -> [${h.callees}]`);
    const diff = [meant ? '' : `resumes ${h.id}`, ...(['locals', 'stack', 'callees'] as const).map(k => h[k] === b[k] ? '' : `${k} ${delta(b[k], h[k])}`)].filter(Boolean).join('; ');
    if (why.length) out.fail.push({ key: b.key, id: b.id, diff, why: `(can sleep: ${b.sleep}) ` + why.join('; ') }); else out.same++;
  }
  return out;
}

export function methodsOf(dll: string, ix: Index): M[] {
  const a = loadStandalone(dll, 'Ts3Fixes'), sums = methodSums(dll, 'Ts3Fixes');
  const methods = a.methods.filter(m => m.rva);
  if (methods.length !== sums.length) throw new Error(`${dll}: method tables differ`);
  const { ownCls } = analyze(a, ix);
  return methods.flatMap((m, i) => {
    if (/Orig$|^O$/.test(m.name)) return [];  // a stub runs the game's IL in the game, not this body
    const sites = callSites(a, m), type = stableType(m.type.full);
    return [{
      id: stableType(m.id), type, name: m.name, sig: `${m.flags & 0x10 ? 'static' : 'this'} (${m.params}) ${m.ret}`, sum: sums[i].sum, sleep: ownCls(m).cls,
      key: type.split(/[.+]/).pop() + '.' + m.name, 
      locals: stableType(methodLocals(m).join(',')),
      // the arguments of a call move to the callee's frame: only what lies under them stays in this one
      stack: stableType(sites.map(s => s.stack.slice(0, Math.max(0, s.stack.length - s.consumed)).join(' ')).join('|')),
      callees: stableType(sites.map(s => s.calleeName + ':' + s.ret).join(',')),
    }];
  });
}

// Build of a ref's mod with that ref's own build script, cached by commit; ref null: the working tree.
export function buildRef(ref: string | null): string {
  const git = (...a: string[]) => String(execFileSync('git', a, { cwd: ROOT, windowsHide: true, maxBuffer: 1 << 29 }));
  const top = join(ROOT, 'build', 'oldframes', ref ? git('rev-parse', ref + '^{commit}').trim() : 'head');
  const dll = join(top, 'out', 'Ts3Fixes.dll');
  if (ref && existsSync(dll)) return dll;
  const old = join(top, 'src', 'build', 'Ts3Fixes.dll');  // releases before TS3_BUILD_DIR
  if (ref && existsSync(old)) return old;
  let src = ROOT;
  if (ref) {
    src = join(top, 'src');
    mkdirSync(src, { recursive: true });
    git('archive', '-o', join(top, 'src.tar'), ref, 'tools', 'mods');
    execFileSync('tar', ['-xf', join('..', 'src.tar')], { cwd: src, windowsHide: true });
  }
  // releases before TS3_REF_DIR read the game DLLs from their own tree: a copy (never a junction) under build/
  if (ref && !readFileSync(join(src, 'tools', 'setup', 'build-fixes.ts'), 'utf8').includes('TS3_REF_DIR')) cpSync(REF_DIR, join(src, 'game-copy', 'assemblies'), { recursive: true });
  execFileSync('node', [join(src, 'tools', 'setup', 'build-fixes.ts')], { cwd: src, windowsHide: true, stdio: 'pipe', maxBuffer: 1 << 28, env: { ...process.env, TS3_BUILD_DIR: join(top, 'out'), TS3_REF_DIR: REF_DIR } });
  return ref && !existsSync(dll) ? old : dll;
}

if (process.argv[1]?.endsWith('old-frames.ts')) {
  const ix = JSON.parse(readFileSync(INDEX, 'utf8')) as Index;
  const base = methodsOf(buildRef(process.argv[2]), ix);
  const r = compareFrames(base, methodsOf(buildRef(null), ix));
  for (const f of r.fail) console.log(`${f.key}\t${f.why.slice(0, 900)}`);
  console.log(`${r.same} same, ${r.fail.length} FAIL, ${r.dropped.length} dropped`);
}
