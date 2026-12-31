// docs/12392 package P: riders and carried children part by EA's own way, the rest holds. Windows (.NET Framework csc).
//   node tools/selftest/othersims-pairs/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('CloudedOtherSimsPairsCore.cs');
const files: Record<string, string> = { pairs: rd('CloudedOtherSimsPairs.cs'), main: rd('CloudedOtherSims.cs'), mover: rd('CloudedOtherSimsMover.cs'), vehicle: rd('CloudedOtherSimsVehicle.cs') };
const rules = (text: string, tag: string): boolean => {
  const c = join(out, `othersims-pairs-core${tag}.cs`), exe = join(out, `othersims-pairs-test${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'PairsTest.cs'), c, join(SRC, 'CloudedOtherSimsCore.cs')], { stdio });
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
let bad = 0;
const check = (name: string, ok: boolean) => { if (!ok) { bad++; console.log('FAIL ' + name); } };
const code = (t: string) => t.replace(/\/\/.*$/gm, '');
// the game side: [file, exact text it must hold]; --mutate removes each text once and the check must see it
const rows: [string, string][] = [
  ['pairs', 'if (CqHousehold(s, out h) || CqHousehold(on, out h)) return OsHold('],
  ['pairs', 'TownieUnseen(s, null) && TownieUnseen(on, null)'], ['pairs', 's.LotCurrent == lot'], ['pairs', 'OsPairQueued(s, on, kind),'],
  ['pairs', 'rides.Mount == on ?'], ['pairs', 'child.Parent == on ?'], ['pairs', 's.Posture is BeingCarriedPetPosture ? OtherSimsPairsCore.kPet'],
  ['pairs', 'HasInteractionOfType(Sim.Dismount.Singleton)'], ['pairs', 'HasInteractionOfType(BeingCarriedPosture.PushPutDownOnParent.Singleton)'], ['pairs', 'HasInteractionOfType(PutDownChild.Singleton)'],
  ['pairs', 'if (a.Act != OtherSimsCore.kPush) return;'], ['pairs', 'p.Pushed = OsMinutes(); p.Over = false;'], ['pairs', 'rides.PushRiderToDismount()'],
  ['pairs', 's.InteractionQueue.AddNext(s.Posture.GetStandingTransition())'], ['pairs', 'if (!ok) { p.Over = true; p.Pushed -= Instantiator.kCloudedOtherSimsLeaveMin; }'],
  ['pairs', 'if (r != OtherSimsCore.kExitTimeout && p.L != null) sOsLeaving[p.L.LotId] = OsNow();'], ['pairs', '"timeout, still together, the lot stays loaded"'],
  ['pairs', 'if (!together) sOsPairs.RemoveAt(i);'], ['pairs', 'p.L = p.S.LotCurrent; p.T0 = now;'],
  ['main', 'sOsPairs.Clear();'], ['main', 'OsPollPairs();'], ['main', 'if (a.Act == OtherSimsCore.kPush) return a;'],
  ['main', 'if (household > 0 && push != null) push.Clear();'], ['main', 'if (a.Act != OtherSimsCore.kLeave) hold++;'], ['main', 'if (!Instantiator.kCloudedOtherSims) return OsHold(type, "off");'],
  ['main', 'if (by != null) return OsHold(type, "held back: " + by + ", " + a.Why);'],
  ['main', 'if (why != null) return OsHold(a.Type, "held back: " + why + ", " + a.Why);'],
  ['vehicle', 'w != null && w.Driver == asked ? "driver, " : "passenger, "'], ['mover', 'a = OsVhAsk(v, s); return true;'], ['mover', 'type != OtherSimsCore.kVehicle && on != null ? OsPairAsk(s, lot, type) : OsHold(type, why)'],
];
const source = (f: Record<string, string>): string[] => [
  ...rows.filter(r => !code(f[r[0]]).includes(r[1])).map(r => r[1]),
  ...(/FadeOut\(|\.Destroy\(|SetObjectToReset|DoReset|Teleport|\.Shoo\(|UnParent/.test(code(f.pairs)) ? ['a fade, destroy, reset or move of ours'] : []),
];
check('rules', rules(core, ''));
for (const f of source(files)) check('source: ' + f, false);
if (process.argv.includes('--mutate')) {
  const conds = core.split('\n').map((l, i) => ({ l, i })).filter(x => /^ {12}if \(.*\) return /.test(x.l));
  for (const { l, i } of conds) check('SURVIVED without: ' + l.trim(), !rules(core.split('\n').filter((_, k) => k !== i).join('\n'), '-m'));
  const swaps: [string, string][] = [['together < rideMin', 'together <= rideMin'], ['sincePush < limitMin)', 'sincePush <= limitMin)'], ['sincePush < limitMin + retryMin', 'sincePush <= limitMin + retryMin'],
    ['kind == kRide && together', 'together'], ['sincePush >= 0 && sincePush < limitMin)', 'sincePush > 0 && sincePush < limitMin)']];
  for (const [a, b] of swaps) { check('swap text present: ' + a, core.includes(a)); check('SURVIVED: ' + b, !rules(core.replace(a, b), '-m')); }
  for (const [f, t] of rows) check('SURVIVED without: ' + t, source({ ...files, [f]: files[f].replace(t, '') }).length > 0);
  check('SURVIVED: own reset', source({ ...files, pairs: files.pairs.replace('rides.PushRiderToDismount()', 'rides.PushRiderToDismount() || s.SetObjectToReset()') }).length > 0);
  console.log(`othersims-pairs mutations: ${conds.length + swaps.length + rows.length + 1} tried`);
}
console.log(bad ? `othersims-pairs: ${bad} FAIL` : 'othersims-pairs ok');
process.exit(bad ? 1 : 0);
