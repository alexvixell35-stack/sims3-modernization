// Offline self-check of the Move-dialog refusal on a clouded lot (docs/handoff/clouded-home-movein-1227.md): the shipped CloudedMoveIn.cs and
// MovingShowHook compiled against stubs + wiring by source text + control (no hook) + mutants. Windows (.NET Framework csc).
// node tools/selftest/cloudedmovein/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const fail = (m: string): never => { console.log('FAIL ' + m); process.exit(1); };
const rd = (f: string) => readFileSync(f, 'utf8').replace(/\r\n/g, '\n');
const born = rd(join(SRC, 'CloudedBorn.cs')), shipped = rd(join(SRC, 'CloudedMoveIn.cs'));
const test = rd(join(import.meta.dirname, 'CloudedMoveInTest.cs'));

const patch = born.indexOf('"Apply", Type.EmptyTypes, typeof(CmiModelHook), "ApplyHook", "CmiApplyOrig"');
if (patch < 0) fail('GameplayMovingModel.Apply patch');
if (!born.includes('"Apply", Type.EmptyTypes, typeof(CmiModelHook), "EditTownHook", "CmiEditTownOrig"')) fail('GameEntryMovingModel.Apply patch');
const ET = 'public void CmiEditTownOrig() { }';
const fixes = rd(join(SRC, 'Fixes.cs'));
const mf = fixes.indexOf('ApplyMoveFix();'), cb = fixes.indexOf('ApplyCloudedBorn();');
if (!(mf > 0 && cb > mf)) fail('the Apply patch must come after ApplyMoveFix, so a refused move skips its work too');

const from = born.indexOf('public static bool MovingShowHook(IMovingModel model)');
const hook = born.slice(from, born.indexOf('\n            }\n', from) + 15);
if (from < 0 || !hook.includes('CmiShown')) fail('MovingShowHook');

const APPLY = 'public void CmiApplyOrig() { }';
// what the patch does: CmiApplyOrig receives EA's body
const build = (src: string, show: string, name: string, stdio: 'inherit' | 'ignore') => {
  if (!src.includes(APPLY)) fail('CmiApplyOrig anchor');
  const s = join(out, name + '.cs'), t = join(out, name + '.test.cs'), exe = join(out, name + '.exe');
  if (!src.includes(ET)) fail('CmiEditTownOrig anchor');
  writeFileSync(s, src.replace(APPLY, 'public void CmiApplyOrig() { Fixes.FakeApply(this); }').replace(ET, 'public void CmiEditTownOrig() { Fixes.FakeApply(this); }'));
  writeFileSync(t, test.replace('/*SHOWHOOK*/', () => show));
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, t, s], { stdio });
  return exe;
};
const run = (exe: string, stdio: 'inherit' | 'ignore') => execFileSync(exe, [], { stdio, timeout: 300000 });
run(build(shipped, hook, 'cloudedmovein-test', 'inherit'), 'inherit');

// a mutant must compile (a compile error throws out of here) and then fail a case
const dies = (src: string, show: string, name: string) => {
  const exe = build(src, show, name, 'ignore');
  try { run(exe, 'ignore'); return false; } catch { return true; }
};
const mutate = (text: string, a: string, b: string, name: string) => text.includes(a) ? text.replace(a, () => b) : fail('mutant anchor missing: ' + name);

// control: EA's Apply without the hook must fail the cases
const HOOK = 'if (mTargetLot != null && !CmiLotIn(mTargetLot))';
if (!dies(mutate(shipped, HOOK, 'if (false)', 'control'), hook, 'cloudedmovein-control')) fail('control without the fix passed');

const ETIF = 'public void EditTownHook()\n            {\n                if (mTargetLot != null && !CmiLotIn(mTargetLot))';
if (!dies(mutate(shipped, ETIF, ETIF.replace('mTargetLot != null && !CmiLotIn(mTargetLot)', 'false'), 'et control'), hook, 'cloudedmovein-control')) fail('Edit Town control without the fix passed');
const et = (a: string, b: string): [string, string] => { const from = shipped.slice(shipped.indexOf('public void EditTownHook()')); return [from, from.replace(a, b)]; };

const mutants: [string, string, string][] = [
  ['et lot check dropped', ...et('if (mTargetLot != null && ', 'if (')],
  ['et temp household kept', ...et('OnCanceled();', '')],
  ['et Apply after drop', ...et('return;', '')],
  ['et no copy', ...et('CmiLetGo(mTargetLot);', '')],
  ['no wait', 'while (!GameStates.IsWorldShuttingDown && HlBorn(id)', 'while (false && HlBorn(id)'],
  ['limit 0.2 s', 'kCmiCeilingMs = 20000', 'kCmiCeilingMs = 2000'],
  ['limit 25 s', 'kCmiCeilingMs = 20000', 'kCmiCeilingMs = 25000'],
  ['notice at once', 'kCmiNoticeMs = 2000', 'kCmiNoticeMs = 0'],
  ['no loading notice', 'told = true; CmiSayLoading(lot);', 'told = true;'],
  ['loading notice repeats', 'told = true; CmiSayLoading(lot);', 'CmiSayLoading(lot);'],
  ['no step', 'if (unchecked(System.Environment.TickCount - last) < kCmiStepMs) continue;', ''],
  ['no page-in in the wait', 'CmiPage(id, "move dialog accept wait");', ''],
  ['wait ignores shutdown', 'while (!GameStates.IsWorldShuttingDown && ', 'while ('],
  ['shutdown accepted', 'return !GameStates.IsWorldShuttingDown && !HlBorn(id);', 'return !HlBorn(id);'],
  ['lot never missed', 'return !GameStates.IsWorldShuttingDown && !HlBorn(id);', 'return true;'],
  ['no early stop', ' && CmiFails(id) - f0 < 2', ''],
  ['stops on the first counted refusal', 'CmiFails(id) - f0 < 2', 'CmiFails(id) - f0 < 1'],
  ['old refusals counted', 'CmiFails(id) - f0 < 2', 'CmiFails(id) < 2'],
  ['dialog left open', 'ProgressDialog.Close();', ''],
  ['temp household kept', 'OnCanceled();   //', '//'],
  ['Apply after drop', 'return;\n                    }\n                    CmiLetGo(mTargetLot);\n                }\n                CmiApplyOrig();', '}\n                }\n                CmiApplyOrig();'],
  ['lot check dropped', HOOK, 'if (!CmiLotIn(mTargetLot))'],
  ['no copy', 'res = CloudedIc.Carry(19, 0, 0);', 'res = 1;'],
  ['failed copy claimed', 'res == 1 ?', 'res != 0 ?'],
  ['copy of no save', 'loaded.Length > 0 && ', ''],
  ['not accepted', 'sFsAccepted.Add(id);', ';'],
  ['no notice', 'FsNotice("The house at "', 'if (false) FsNotice("The house at "'],
  ['notice may expire', 'kLoadedNotCopied), true);', 'kLoadedNotCopied));'],
  ['copy claimed for a game never saved', 'loaded.Length == 0 ?', 'false ?'],
  ['copy throw escapes', 'catch (Exception x) { ShortcutLog("cloudedborn: move copy threw "', 'catch (ArgumentException x) { ShortcutLog("cloudedborn: move copy threw "'],
  ['refusal not remembered', 'sCmiRefused = this;\n                        return;\n                    }\n                    CmiLetGo', 'return;\n                    }\n                    CmiLetGo'],
  ['refusal not reported', 'return accepted && !refused;', 'return accepted;'],
  ['refusal for any model', '&& sCmiRefused == model;', ';'],
  ['flag never cleared', 'sCmiRefused = null;\n', '\n'],
  ['no address fallback', 'string name = string.IsNullOrEmpty(lot.Name) ? lot.Address : lot.Name;', 'string name = lot.Name;'],
  ['page-in throw escapes', 'try { HlPage(id, why); }\n            catch (Exception x)', 'try { HlPage(id, why); }\n            catch (ArgumentException x)'],
];
let killed = 0;
for (const [name, a, b] of mutants) {
  if (dies(mutate(shipped, a, b, name), hook, 'cloudedmovein-mutant')) killed++; else console.log('FAIL mutant survived: ' + name);
}
if (dies(shipped, mutate(hook, 'return CmiShown(MovingShowOrig(model), model);', 'return MovingShowOrig(model);', 'show hook'), 'cloudedmovein-mutant')) killed++; else console.log('FAIL mutant survived: show hook');
if (killed !== mutants.length + 1) process.exit(1);
console.log(`control fails without the fix; mutations killed ${killed}/${mutants.length + 1}`);
