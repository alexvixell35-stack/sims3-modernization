// docs/12392 package M: rides, the unicorn's despawn and the ties that hold. Windows (.NET Framework csc).
//   node tools/selftest/othersims-mover/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('CloudedOtherSimsMoverCore.cs'), mover = rd('CloudedOtherSimsMover.cs'), tied = rd('CloudedOtherSimsTied.cs');
const rules = (text: string, tag: string): boolean => {
  const c = join(out, `othersims-mover-core${tag}.cs`), exe = join(out, `othersims-mover-test${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'MoverTest.cs'), c, join(SRC, 'CloudedOtherSimsCore.cs')], { stdio });
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
let bad = 0;
const check = (name: string, ok: boolean) => { if (!ok) { bad++; console.log('FAIL ' + name); } };
const code = (t: string) => t.replace(/\/\/.*$/gm, '');
// the game side: [what, file text, exact text it must hold]; --mutate removes each text once and the check must see it
type Row = [string, string];
const inMover: Row[] = [
  ['first pool id', 'ulong first = has ? pool.SimDescriptionIds[0] : 0;'], ['compared with this Sim', 'first == s.SimDescription.SimDescriptionId'],
  ['this body', 'd != null && d.CreatedSim == s'], ['empty pool', 'pool.SimDescriptionIds.Count > 0'],
  ['asked again before the despawn', 'if (type != OtherSimsCore.kUnicorn || OsUnicornNo(s) != null) return false;'],
  ['ridden', 'kRider) return OsHold('], ['carrying', 'kCarrier) return OsHold('], ['vehicle', 'kVehicle) return OsHold('],
  ['parent vehicle', 's.Parent is Vehicle'], ['vehicle posture', 's.Posture is SittingInVehicle'], ['getting in', 'rc.RoutingParent is Vehicle'],
  ['riding posture', 's.IsInRidingPosture'], ['on a horse', 'on.SimDescription.IsHorse'], ['carried', 'rides, on != null, out type'],
  ['a ride answers', ': OsHold(type, why);\n            return why != null;'], ['the unicorn refusal holds', 'if (no != null) return OsHold(type, no);'],
  ['homeless holds', 'return OsHold(type, "not proven that EA makes the body again");'], ['the despawn counts as started', 'UnicornPool.DespawnNPCUnicorn();\n            return true;'],
];
const inTied: Row[] = [
  ['ride first', 'if (OsRideHold(s, lot, out a)) return a;'], ['a throw holds', 'catch (Exception) { tie = OtherSimsMoverCore.Tie(true,'],
  ['no household holds', 'if (d == null || hh == null) return OtherSimsMoverCore.Tie(true,'], ['a tie holds', 'if (tie != null) return OsHold('],
  ['linked', 'HhLinkedNpc(s, s.CurrentInteraction), OsInSituation(s), TieGuest(s, d, hh), TiePhone(hh)'],
  ['queued, opportunity, pregnant', 'OsQueuedOnHousehold(s), FqOppTie(hh, s), OsPregHolds(d))'],
  ['own service job', 'SituationHolds(x == job, x is GroupInteractionSituation)) return true;'], ['naming situation', 'return job == null && DhKeeps(s);'], ['queue target', 't != s && IsPlayerSim(t)) return true;'],
  ['the situations are read', 'foreach (Situation x in s.Autonomy.SituationComponent.Situations)'], ['a null situation is skipped', 'if (x != null && OtherSimsMoverCore.SituationHolds('],
  ['the queue is read', 'foreach (InteractionInstance i in s.InteractionQueue.InteractionList)'], ['the queue target', 'Sim t = i == null ? null : i.Target as Sim;'],
  ['a null target is skipped', 'if (t != null && t != s && IsPlayerSim(t)) return true;'], ['no tie passes', 'a.Act = OtherSimsCore.kPass; a.Why = "no tie";'],
];
const source = (m: string, t: string): string[] => [
  ...inMover.filter(r => !code(m).includes(r[1])).map(r => r[0]), ...inTied.filter(r => !code(t).includes(r[1])).map(r => r[0]),
  ...(/FadeOut\(|\.Destroy\(|SetObjectToReset|SharedFamilyInventory/.test(code(m) + code(t)) ? ['a fade, destroy or reset of ours'] : []),
  // a leave answer: the unicorn's alone, and never in the tie test
  ...((code(m).match(/OtherSimsCore\.kLeave/g) ?? []).length !== 1 || /kLeave/.test(code(t)) ? ['a leave besides the unicorn'] : []),
  ...(/UdTie|UdTied|RvTied|TieRomance|FsExcl|AreRomantic|Relationship|Coworkers|\.Boss/.test(code(t)) ? ['a relationship holds'] : []),
];
check('rules', rules(core, ''));
for (const f of source(mover, tied)) check('source: ' + f, false);
// the old callers keep the wide test
check('UdTieWhy keeps the wide test', rd('FarSimRebuild.cs').includes('return UD.TieWhy(OsPregHolds(d), TieRomance(d), TieGuest(s, d, hh), TiePhone(hh));'));
check('UdOdd unchanged', rd('UnloadDesim.cs').includes('FqOppTie(Household.ActiveHousehold, s) || UdTied(s) || DhKeeps(s)'));
if (process.argv.includes('--mutate')) {
  const lines = core.split('\n').map((l, i) => ({ l, i })).filter(x => /^ {12}if \(.*\) return /.test(x.l));
  for (const { l, i } of lines) check('SURVIVED without: ' + l.trim(), !rules(core.split('\n').filter((_, k) => k !== i).join('\n'), '-m'));
  for (const [n, t] of inMover) check('SURVIVED without: ' + n, source(mover.replace(t, ''), tied).length > 0);
  for (const [n, t] of inTied) check('SURVIVED without: ' + n, source(mover, tied.replace(t, '')).length > 0);
  check('SURVIVED: romance holds', source(mover, tied.replace('TiePhone(hh),', 'TiePhone(hh) || TieRomance(d),')).length > 0);
  check('SURVIVED: own fade', source(mover.replace('UnicornPool.DespawnNPCUnicorn();', 's.FadeOut();'), tied).length > 0);
  console.log(`othersims-mover mutations: ${lines.length + inMover.length + inTied.length + 2} tried`);
}
console.log(bad ? `othersims-mover: ${bad} FAIL` : 'othersims-mover ok');
process.exit(bad ? 1 : 0);
