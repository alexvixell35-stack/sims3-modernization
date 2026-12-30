// Offline self-check of kCloudedRetryRefs (mods/ts3fixes/src/CloudedRetryRefs*.cs). Windows (.NET Framework csc).
//   node tools/selftest/cloudedretryrefs/run.ts [--mutants]
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cloudedretryrefs-test.exe');
const src = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');

// the real save-kind rule of a lot without its scripts, lifted out of the guard
const cut = (f: string, re: RegExp) => { const m = src(f).match(re); if (!m) throw new Error(`${f}: ${re} not found`); return m[0]; };
const guard = `namespace Ts3Fixes { public sealed class SaveRun { public static SaveRun Cur = new SaveRun(); public bool sSgWrite; } // only what SgNoScriptRefuse reads
public static partial class CloudedSaveGuardCore {
${cut('CloudedSaveGuardCore.cs', /public const string [^;\n]*\bkGame = .*;/)}
${cut('CloudedSaveGuardCore.cs', /public static bool Quiet\(.*/)}
${cut('CloudedSaveGuardCore.cs', /public static bool NoScriptRefuses.*/)}
} public static partial class Fixes {
${cut('CloudedSaveGuard.cs', /const ulong kSgOutThrew = .*;/)}
${cut('CloudedSaveGuard.cs', /static bool IsThrowKey.*/)}
static int sSgAskThrew;
${cut('CloudedSaveGuard.cs', /static bool SgNoScriptRefuse\([\s\S]*?\n        }/)}
} }`;

function test(core: string, game: string, quiet = false): boolean {
  writeFileSync(join(out, 'rr-core.cs'), core);
  writeFileSync(join(out, 'rr-game.cs'), game);
  writeFileSync(join(out, 'rr-guard.cs'), guard);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', '/nowarn:0649', `/out:${exe}`,
    join(import.meta.dirname, 'RetryRefsTest.cs'), join(out, 'rr-core.cs'), join(out, 'rr-game.cs'), join(out, 'rr-guard.cs')], { stdio: 'pipe' });
  return testPasses(exe, quiet ? 'mutant' : '', 120_000);
}

const core = src('CloudedRetryRefsCore.cs'), game = src('CloudedRetryRefs.cs');
let bad = test(core, game) ? 0 : 1;

// wiring the stubs cannot run
const wired = (f: string, s: string) => { if (!src(f).includes(s)) { console.log(`FAIL ${f} lacks: ${s}`); bad++; } };
wired('CloudedReadSlice.cs', 'LrRead(this);\n                if (RsTake(this)) return;');
wired('CloudedReadSlice.cs', 'RsFinish("bind"); LrBind(index); return BindOrig(proxy, index);');
wired('CloudedReadSlice.cs', 'RsFinish("end"); LrEnd(); EndOrig();');
wired('CloudedReadSlice.cs', 'if (!LrDisposeSeeded(index)) DisposeOrig(index);');
wired('CloudedReadSlice.cs', 'sLrHooked = sRsHooked && ');
wired('CloudedBorn.cs', 'LrPageInEnd(id, rc, CloudedIc.LotCount(Lo(id), Hi(id)));');
wired('CloudedBorn.cs', 'SgShortReset(); SgSepReset(); LrReset();');
wired('CloudedReadSlice.cs', 'sLrStacksF != null && sLrLoadStackM != null && sLrRestoreM != null && Patch(');
wired('Instantiator.cs', '[Tunable] public static bool kCloudedRetryRefs = true;');

if (process.argv.includes('--mutants')) {
  const C: [string, string, string][] = [
    ['offset left in place', 'offsets[i >> 8][i & 255] = -1;', ''],
    ['task states kept', 'if (!keep(o)) { k.Tasks = true; continue; }', 'if (!keep(o)) k.Tasks = true;'],
    ['no count / length check', 'if (count != k.Count || bytes != k.Bytes)', 'if (false)'],
    ['no bound check', 'if (!ReferenceEquals(proxy(o), was))', 'if (false)'],
    ['no destroyed check', 'if (was != null && destroyed(o))', 'if (false)'],
    ['lost table accepted', 'if (k.Lost)', 'if (false)'],
    ['post-loaded twice', 'foreach (int i in seeded.Keys) tables[i >> 8][i & 255] = null;', ''],
  ];
  const G: [string, string, string][] = [
    ['dispose not guarded', 'sLrReader[(int)index] = null;\n            LrFail(sLrLot, "EA dropped', 'return false;\n            LrFail(sLrLot, "EA dropped'],
    ['live script bound again', '|| !bound ||', '|| bound ||'],
    ['no failure mark', 'SgNoScript(lot, "its retry', 'if (false) SgNoScript(lot, "its retry'],
    ['unseeded whole retry accepted', 'sLrSettled != id) LrFail(', 'sLrSettled != id && id == 0) LrFail('],
    ['only short kept', '!CloudedSaveGuardCore.Partial(rc, objects)', 'rc != CloudedSaveGuardCore.kRcShort'],
    ['no stack restore', 'try { LrStacks(seeded, tables); }', 'try { }'],
    ['live stacks restored again', 'else if (!e.Value &&', 'else if ('],
    ['held lot keeps the objects', 'if (SgHold(id)) { sLrSettled', 'if (sSgNoScript.ContainsKey(id)) { sLrSettled'],
    ['whole lot keeps the table', 'if (sLrKept.Remove(id))', 'if (sLrKept.ContainsKey(id))'],
    ['first-load disposal unmarked', 'sLrLost = true; return false;', 'return false;'],
    ['lost mark not stored', 'sLrLast.Lost = sLrLost; ', ''],
    ['quit keeps the table', 'sLrLast = null; sLrKept.Clear();', 'sLrLast = null;'],
    ['switch off keeps the table', 'LrReset(); return; }', 'return; }'],
    ['end throw passes', 'if (seeded != null) LrFail(sLrLot, "end threw', 'if (seeded == null) LrFail(sLrLot, "end threw'],
    ['unreadable task states pass', 'LrFail(sLrLot, "TaskStateCollection unreadable");', ';'],
  ];
  let killed = 0;
  for (const [list, isCore] of [[C, true], [G, false]] as const) for (const [name, a, b] of list) {
    const base = isCore ? core : game;
    if (!base.includes(a)) { console.log('FAIL mutant does not apply: ' + name); bad++; continue; }
    const m = base.replace(a, () => b);
    if (kill(name, () => test(isCore ? m : core, isCore ? game : m, true))) killed++; else bad++;
  }
  console.log(`mutants killed ${killed} of ${C.length + G.length}`);
}
console.log(bad === 0 ? 'cloudedretryrefs: PASS' : `cloudedretryrefs: ${bad} FAIL`);
process.exit(bad === 0 ? 0 : 1);
