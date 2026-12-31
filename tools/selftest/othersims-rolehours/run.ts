// Clouded lots, package RH: role Sims in role hours, tourist, bartender. Windows (.NET Framework csc).
//   node tools/selftest/othersims-rolehours/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('CloudedOtherSimsRoleHoursCore.cs'), game = rd('CloudedOtherSimsRoleHours.cs'), ea = rd('EaFixes.cs');
const rules = (text: string, tag: string): boolean => {
  const c = join(out, `othersims-rolehours-core${tag}.cs`), exe = join(out, `othersims-rolehours${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'RoleHoursTest.cs'), c, join(SRC, 'CloudedOtherSimsCore.cs')], { stdio });
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
// game side: text that must be there; each one is also its own mutant (text removed)
const need: string[] = [
  'if (r == null) return OsHold(type, "no role");',
  'if (!OtherSimsRoleHoursCore.Open(r.Type == Role.RoleType.Tourist, r.Type.ToString(), Instantiator.kCloudedOtherSimsHold)) return OsHold(',
  'if (OsRhAsk(s, lot, type, sOsRhStartSafe).Act != OtherSimsCore.kLeave) return false;',
  'new OneShotFunction((Function)Fixes.Bind(typeof(Function), r, BodyOn(r.GetType(), end)))',
  'if (sOsRhSim == null || sOsRhShot == null || sOsRhStart == null) startSafe = false;',
  'd.Household == null || d.Household == Household.ActiveHousehold) return true;',
  'CqHousehold(d.CreatedSim, out why)',
  '|| CloudScopeCore.Household(CqCode(OsRhSim(r), null))',
  'OsRhSim(r).CreatedSim != null || OsRhHousehold(r)) return;',
  'return g != null && lot != null && g.LotCurrent == lot;',
  'if (OsPostOn(r.RoleGivingObject, lot)) sOsRhOwnPost[r] = true; else sOsRhOwnPost.Remove(r);',
  'if (lotOut) sOsRhOwnPost.Remove(r);',
  'if (OtherSimsRoleHoursCore.PostWaits(lotOut, now)) return;',
  'try { OsRhStartOne(r, saving); }',
  'try { OsRhStartAll(true); }',
  'f != null && f.ObjectId.IsValid;',
  'if (start == OtherSimsRoleHoursCore.kSaveRearm) sOsRhShot.SetValue(r, null);',
  'if (saving && !OsRhShotLive(r)) { sOsRhSaveFailed++;',
  'start == OtherSimsRoleHoursCore.kSavePending ||',
  '(start == OtherSimsRoleHoursCore.kSaveRearm && !saving) ||',
  '(g != null && !sOsRhOwnPost.ContainsKey(r))',
  '(CbIndex(l.LotId) >= 0 || RcIsOut(l.LotId))',
  'TryingOrig() || OsRhKeeps(',
];
const code = (t: string) => t.replace(/\/\/.*$/gm, '');
const wrong = (t: string) => need.filter((x) => !t.includes(x))
  .concat(/RemoveSimFromRole\(|\.EndRole\(\)|\.StartRole\(\)|Instantiate\(|UdFade\(/.test(code(t)) ? ['a direct call that can sleep, remove the role or place a body'] : []);
let bad = 0;
const check = (ok: boolean, what: string) => { if (!ok) { bad++; console.log(`FAIL ${what}`); } };
check(rules(core, ''), 'rules');
for (const w of wrong(game)) check(false, `game side: ${w}`);
for (const f of [rd('Instantiator.cs'), readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8')]) check(/kCloudedOtherSimsHold[^\n]*"[^"\n]*tourist,staff\.rolehours[,"]/.test(f), 'role hours and tourist held by default');
check(ea.includes('"get_IsTryingToStartRole", typeof(OsRhTryingHook), "TryingHook", "TryingOrig")'), 'the Patch line');
if (process.argv.includes('--mutate')) {
  let n = 0;
  const kill = (red: boolean, what: string) => { n++; check(red, `mutant survived: ${what}`); };
  // every "if (...) return" of the rules off, every term of a "return a && b" and "a || b" dropped
  const lines = core.split('\n');
  lines.forEach((l, i) => {
    const put = (x: string, tag: string) => kill(!rules(lines.map((o, j) => (j === i ? x : o)).join('\n'), `-m${i}${tag}`), `line ${i + 1} ${x.trim()}`);
    const m = /^(\s*if \()(.*)(\) return .*;)$/.exec(l);
    if (m && !m[2].includes('IsNullOrEmpty')) {
      put(`${m[1]}false${m[3]}`, 'off');
      const t = m[2].split(' && ');
      if (t.length > 1) t.forEach((_, k) => put(m[1] + t.filter((_x, j) => j !== k).join(' && ') + m[3], `t${k}`));
    }
    const r = /^(\s*return )([^?"]*&&[^?"]*?)( \? .*)?;$/.exec(l);
    if (r && !r[2].includes('(')) { const t = r[2].split(' && '); t.forEach((_, k) => put(r[1] + t.filter((_x, j) => j !== k).join(' && ') + (r[3] ?? '') + ';', `r${k}`)); }
  });
  const swap: [string, string][] = [['lotOut && !backNow', 'lotOut'], ['lotOut && !backNow', '!backNow'], ['kTransitMin = 90', 'kTransitMin = 89'], ['kRestMin = 240', 'kRestMin = 239'], ['kHours, holdList) == null && ', '"none", holdList) == null && '], ['kStaff, roleType, holdList) == null', 'kStaff, null, holdList) == null'], ['if (tourist) return', 'if (false) return'],
    ['inHours && good', 'good'], ['good && giverOk', 'giverOk'], ['giverOk && (', '('], ['(hasGiver || ', '('], ['sinceLeave < 0 || ', ''], [' || sinceLeave >= kRestMin', ''],
    ['shotLive ? kSavePending : kSaveRearm', 'kSavePending'], ['shotLive ? kSavePending : kSaveRearm', 'kSaveRearm'], ['hasHome ? "has a home here" : ', ''], ['items ? "items" : ', ''], ['busy ? "busy" : ', '']];
  swap.forEach(([a, b], k) => { if (!core.includes(a)) check(false, `mutation text missing: ${a}`); else kill(!rules(core.replace(a, b), `-s${k}`), `${a} -> ${b}`); });
  for (const x of need) kill(wrong(game.replaceAll(x, '')).length > 0, x);
  console.log(`mutants: ${n}`);
}
console.log(bad ? `othersims-rolehours: ${bad} FAIL` : 'othersims-rolehours: ok');
process.exit(bad ? 1 : 0);
