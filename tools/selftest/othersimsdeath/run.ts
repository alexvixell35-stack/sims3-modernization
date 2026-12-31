// Offline self-check of how a death on a far lot is ended (mods/ts3fixes/src/CloudedOtherSimsDeathCore.cs). Windows (.NET Framework csc).
//   node tools/selftest/othersimsdeath/run.ts [--mutate]
import { execFileSync, CSC } from '../csc-shim.ts';
import { decodeAll, loadStandalone, resolveMethodToken, rva } from '../../managed-callgraph.ts';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const FINALIZE = '23dff89ca0280f13';
const ROOT = resolve(import.meta.dirname, '..', '..', '..'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const core = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedOtherSimsDeathCore.cs'), 'utf8');

function rules(src: string, tag: string): { ok: boolean; text: string } {
  const f = join(out, `othersimsdeath-core-${tag}.cs`), exe = join(out, `othersimsdeath-${tag}.exe`);
  writeFileSync(f, src);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'DeathTest.cs'), f], { stdio: 'inherit' });
  try { return { ok: true, text: execFileSync(exe, [], { encoding: 'utf8' }) }; } catch (e: any) { return { ok: false, text: String(e.stdout ?? '') }; }
}

const base = rules(core, 'base');
if (!base.ok) { console.error(`FAIL ${base.text}`); process.exit(1); }
// case D was written against EA's ReapSoul.FinalizeDeath call list (docs/handoff/clouded-death-1228.md); a hash, not EA's code
const GAME = join(resolve(ROOT, execFileSync('git', ['-C', ROOT, 'rev-parse', '--git-common-dir'], { encoding: 'utf8' }).trim()), '..', 'game-copy');
for (const d of ['assemblies', 'assemblies-ea169']) {
  const dll = join(GAME, d, 'Sims3GameplaySystems.dll');
  if (!existsSync(dll)) { console.log(`othersimsdeath: ${d} FinalizeDeath skipped (no game assemblies)`); continue; }
  const a = loadStandalone(dll, 'Sims3GameplaySystems');
  const m = a.methods.find(m => m.name === 'FinalizeDeath' && m.type.name === 'ReapSoul' && m.rva);
  if (!m) { console.error(`FAIL ${d}: ReapSoul.FinalizeDeath not found`); process.exit(1); }
  const p = rva(a, m.rva), tiny = (a.buf[p] & 3) === 2;
  const at = tiny ? p + 1 : p + (a.buf.readUInt16LE(p) >> 12) * 4, len = tiny ? a.buf[p] >> 2 : a.buf.readUInt32LE(p + 4);
  const calls = decodeAll(a.buf.subarray(at, at + len), 0, len).ins.filter(i => [0x28, 0x6f, 0x73].includes(i.op))
    .map(i => { const t: any = resolveMethodToken(a, i.tok); return t.m ? `${t.m.type.name}.${t.m.name}` : String(t.stub?.id ?? t.stub); });
  const sum = createHash('sha256').update(calls.join('\n')).digest('hex').slice(0, 16);
  if (sum !== FINALIZE) { console.error(`FAIL ${d}: ReapSoul.FinalizeDeath calls changed (${calls.length}, ${sum}):\n${calls.join('\n')}`); process.exit(1); }
  console.log(`othersimsdeath: ${d} FinalizeDeath ${calls.length} calls ok`);
}

// what the game side must keep doing (not compiled here: read from the source)
const wiring = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedOtherSimsDeath.cs'), 'utf8').replace(/\r/g, '');
const WIRED: [string, RegExp][] = [
  ['household Sim on the lot keeps it', /if \(CqHousehold\(s, out why\)\) return false;/],
  ['dying Sim asked for the plan', /i\.Exempt = CqHousehold\(s, out why\);/],
  ['asked again before the first step', /if \(CqHousehold\(s, out why\)\) \{ [^\n]*return false; \}[^\n]*\n\s*sOsDeathActs\[id\] = 1;[\s\S]*?OsDeathRun\(o,/],
  ['urn of a household Sim left alone', /w\.D\.CreatedSim == null && !CqHouseholdDesc\(w\.D, out why\)\) OsGraveRule/],
  ['death goes on', /case OsDeathCore\.kNoCancel: kill\.CancelDeath = false;/],
  ['saved Sim gets its life back', /case OsDeathCore\.kResetSim: kill\.CancelDeath = true; s\.SetObjectToReset\(\);/],
  ['progress 8 after EA cleanup', /case OsDeathCore\.kDone: OsSetProgress\(ri, 8\);/],
  ['never a second end', /if \(ri != null && final\) OsSetProgress\(ri, 8\);/],
  ['undone only before the point of no return', /if \(!final\) \{ kill\.CancelDeath = was; if \(grave != null\) grave\.Destroy\(\); \}/],
  ['grave before the state machine', /sOsCreateGrave\.Invoke\(ri, null\)\) throw[\s\S]*?sOsReapSmc\.SetValue\(ri, gs\.SMCDeath\);/],
  ['pet roll leaves no savior', /finally \{ if \(rolled\) gs\.PetSavior = null; \}/],
  ['service ended by the core rule', /ReaperMayLeave\(ours, dying > 0, reaping, fading\)\)[\s\S]{0,200}gs\.EndService\(\);/],
  ['style 19 read', /i\.Style19 = \(int\)d\.DeathStyle == 19 /],
  ['style 19 rescue set up', /GhostSetup\(s, false\);\s*OsSetProgress\(scene, 5\);/],
];
const broken = (src: string) => WIRED.filter(([, r]) => !r.test(src)).map(([n]) => n);
if (broken(wiring).length) { console.error(`FAIL wiring: ${broken(wiring).join(', ')}`); process.exit(1); }
console.log('othersimsdeath: ok');

if (process.argv.includes('--mutate')) {
  const W: [string, string][] = [
    ['if (CqHousehold(s, out why)) return false;', ''], ['i.Exempt = CqHousehold(s, out why);', 'i.Exempt = false;'],
    ['if (CqHousehold(s, out why)) { OsDeathSay', 'if (false) { OsDeathSay'], [' && !CqHouseholdDesc(w.D, out why)', ''],
    ['kill.CancelDeath = false; break;', 'break;'], ['kill.CancelDeath = true; s.SetObjectToReset()', 's.SetObjectToReset()'], ['kill.CancelDeath = true;', 'kill.CancelDeath = false;'],
    ['case OsDeathCore.kDone: OsSetProgress(ri, 8)', 'case OsDeathCore.kDone: OsSetProgress(ri, 5)'], ['if (ri != null && final) OsSetProgress', 'if (false) OsSetProgress'],
    ['if (!final) {', 'if (true) {'], ['|| !(bool)sOsCreateGrave.Invoke(ri, null)', ''], ['if (rolled) gs.PetSavior = null;', ''],
    ['gs.EndService();', ''], ['ReaperMayLeave(ours, dying > 0,', 'ReaperMayLeave(ours, false,'], ['DeathStyle == 19 ', 'DeathStyle == 1 '], ['OsSetProgress(scene, 5);', ''],
  ];
  const weak = W.filter(([a, b], i) => { if (!wiring.includes(a)) throw new Error(`wiring mutant ${i}: text not found: ${a}`); return !broken(wiring.replace(a, () => b)).length; });
  console.log(`wiring mutants: ${W.length - weak.length} killed, ${weak.length} alive ${weak.map(m => m[0]).join(' | ')}`);
  if (weak.length) process.exit(1);
}

if (process.argv.includes('--mutate')) {
  const M: [string, string][] = [
    ['if (i.Exempt)', 'if (false)'], ['if (!i.Dying)', 'if (false)'], ['if (i.Ended)', 'if (false)'],
    ['if (i.PassesSinceAct >= 2)', 'if (false)'], ['if (i.PassesSinceAct > 0)', 'if (false)'], ['if (i.Special)', 'if (false)'],
    ['if (i.Reaping)', 'if (false)'], ['if (i.Reaping && StyleLives(i)', 'if (false && StyleLives(i)'], ['if (i.Reaping && StyleLives(i)', 'if (StyleLives(i)'],
    ['i.Progress <= 2', 'true'], ['if (!i.Grave)', 'if (false)'], ['kNoCancel, kStyleLives, ', 'kNoCancel, '], ['if (i.ReaperBusy)', 'if (false)'], ['i.Reaper && i.Smc;', 'i.Reaper;'],
    ['if (!ea && i.Pet)', 'if (false)'], ['if (!ea && i.Pet)', 'if (i.Pet)'],
    ['if (!ea && UnluckyLives(i))', 'if (false)'], ['if (!ea && UnluckyLives(i))', 'if (UnluckyLives(i))'], ['i.Unlucky && !i.OldAge', 'i.Unlucky'],
    ['if (StyleLives(i))', 'if (false)'], ['i.Style19 && !i.Style19Trait', 'i.Style19'],
    ['if (!ea && i.Flower)', 'if (false)'], ['if (!ea && i.Flower)', 'if (i.Flower)'], ['if (i.PetSaved)', 'if (false)'], ['if (i.Home)', 'if (false)'],
    // the CancelDeath write in each way, the progress-8 write, the flower, the pet's flag
    ['"scene running", kNoCancel, ', '"scene running", '], ['"reaper on the lot", kNoCancel, ', '"reaper on the lot", '],
    ['"no reaper, home lot", kNoCancel, ', '"no reaper, home lot", '], ['"no reaper", kNoCancel, ', '"no reaper", '],
    ['kEaCleanup, kDone)', 'kEaCleanup)'], ['kPrepare, kEaCleanup', 'kEaCleanup'], ['kUseFlower, kResetSim)', 'kResetSim)'], ['kPetFlag, kResetSim)', 'kResetSim)'],
    ['kDestroy, kMausoleum)', 'kDestroy)'], ['kGrave, kPlace, ', 'kGrave, '],
    ['i.PetSaved = false;', ''], ['act == kCleanup ||', ''], ['|| act == kDirect', ''], ['&& i.Reaper && !U', '&& !U'], ['&& !UnluckyLives(i) &&', '&&'], ['&& !i.Flower;', ';'],
    ['actedHere && ', ''], ['!anyDying && ', ''], ['!anyReaping && ', ''], [' && !graveFading;', ';'],
    ['dying > 0 || ', ''], ['anyReaping || graveFading;', 'graveFading;'], ['anyReaping || graveFading;', 'anyReaping;'],
  ];
  let killed = 0; const alive: string[] = [];
  M.forEach(([a, b], i) => {
    if (!core.includes(a)) throw new Error(`mutant ${i}: text not found: ${a}`);
    if (rules(core.replace(a, () => b), `m${i}`).ok) alive.push(`${a} -> ${b}`); else killed++;
  });
  console.log(`mutants: ${killed} killed, ${alive.length} alive ${alive.join(' | ')}`);
  if (alive.length) process.exit(1);
}
