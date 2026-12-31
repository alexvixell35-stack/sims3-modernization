// docs/handoff/clouded-held-g-1228.md: the rules for a pregnant NPC without a body. Windows (.NET Framework csc).
//   node tools/selftest/othersims-pregnant/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('CloudedOtherSimsPregnantCore.cs');
const test = join(out, 'othersims-pregnant-test.cs');
writeFileSync(test, String.raw`
using System;
using C = Ts3Fixes.OtherSimsPregnantCore;
static class T
{
    static int bad;
    static void Is(string what, object got, object want) { if (!Equals(got, want)) { bad++; Console.WriteLine("FAIL " + what + ": " + got + ", want " + want); } }
    static string K(int hour, bool pet = false) { return C.Keeps(false, false, false, pet, true, false, hour, C.kLead); }
    static int N(int hour, long want, bool pet = false) { bool logged = false, log; return C.Count(false, pet, false, hour, want, ref logged, out log); }
    static int Main()
    {
        for (int h = 0; h <= 71; h++)
        {
            bool near = h >= 19 && h <= 23 || h >= 65;
            Is("keeps at " + h, K(h), near ? "pregnant:near" : null);
            Is("late at " + h, C.Late(false, false, h, C.kLead), near);
            for (long w = 0; w < 200; w++)
            {
                int stop = h <= 23 ? 23 : 69, want = w <= h || h >= stop ? h : (int)Math.Min(w, stop);
                Is("count " + h + " to " + w, N(h, w), want);
                Is("pet count " + h + " to " + w, N(h, w, true), w <= h || h >= (h <= 23 ? 23 : 71) ? h : (int)Math.Min(w, h <= 23 ? 23 : 71));
            }
            bool petNear = h >= 19 && h <= 23 || h >= 67;
            Is("pet keeps at " + h, K(h, true), petNear ? "pregnant:near" : null);
            Is("pet late at " + h, C.Late(false, true, h, C.kLead), petNear);
        }
        Is("lead is a parameter", C.Keeps(false, false, false, false, true, false, 18, 5), "pregnant:near");
        Is("off", C.Keeps(true, false, false, false, true, false, 5, 4), "pregnant:off");
        Is("unknown", C.Keeps(false, true, false, false, true, false, 5, 4), "pregnant:unknown");
        Is("household", C.Keeps(false, false, true, false, true, false, 5, 4), "pregnant:household");
        Is("no return", C.Keeps(false, false, false, false, false, false, 5, 4), "pregnant:no return");
        Is("frozen", C.Keeps(false, false, false, false, true, true, 5, 4), "pregnant:frozen");
        Is("hour -1", K(-1), "pregnant:hour"); Is("hour 72", K(72), "pregnant:hour");
        Is("late household", C.Late(true, false, 22, 4), false); Is("late household pet", C.Late(true, true, 68, 4), false);

        bool logged = false, log;
        Is("count household", C.Count(true, false, false, 5, 40, ref logged, out log), 5); Is("log household", log, false);
        Is("count household pet", C.Count(true, true, false, 24, 90, ref logged, out log), 24); Is("log household pet", log, false);
        Is("count frozen", C.Count(false, false, true, 5, 40, ref logged, out log), 5); Is("log frozen", log, false);
        Is("count -1", N(-1, 9), -1);
        C.Count(false, false, false, 22, 23, ref logged, out log); Is("no log on reaching 23", log, false);
        C.Count(false, false, false, 23, 24, ref logged, out log); Is("log at the stop", log, true);
        C.Count(false, false, false, 23, 25, ref logged, out log); Is("log only once", log, false);

        Is("want", C.Want(1000, 10, 1000 + 60 * 3 + 59, 60), 13L);
        Is("anchor level", C.AnchorStays(10, 10), true); Is("anchor 1 behind", C.AnchorStays(10, 11), true);
        Is("anchor 2 behind", C.AnchorStays(10, 12), false); Is("anchor ahead", C.AnchorStays(11, 10), false);

        // away 50 minutes, home 50 minutes: EA's alarm never fires, the anchor alone moves her
        long at = 0; int hour = 0, aHour = 0; long aAt = 0;
        for (long now = 0; now < 60 * 18; now += 100)
        {
            if (!C.AnchorStays(hour, C.Want(aAt, aHour, now, 60))) { aAt = now; aHour = hour; }
            hour = N(hour, C.Want(aAt, aHour, now + 50, 60)); at = now + 50;
        }
        Is("ages over many short trips", (long)hour, at / 60);

        Is("late starts seen", C.MayStart(true, false), true); Is("early waits", C.MayStart(false, false), false); Is("early unseen", C.MayStart(false, true), true);
        Is("late loads her home", C.LoadsHome(true, false), true); Is("early does not", C.LoadsHome(false, false), false); Is("early as resident", C.LoadsHome(false, true), true);
        Is("tries below", C.Tries(false, 2, 5), 2); Is("tries at max", C.Tries(false, 5, 5), 4); Is("tries over", C.Tries(false, 9, 5), 4);
        Is("tries household", C.Tries(true, 5, 5), 5);
        return bad == 0 ? 0 : 1;
    }
}
`);
const rules = (text: string, tag: string): boolean => {
  const c = join(out, `othersims-pregnant-core${tag}.cs`), exe = join(out, `othersims-pregnant-test${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, test, c], { stdio }); // a mutant that does not compile stops the run
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
let bad = 0;
const check = (name: string, ok: boolean) => { if (!ok) { bad++; console.log('FAIL ' + name); } };
check('rules', rules(core, ''));
// the wiring: [what, file, start of the method, exact text it must hold]
type Row = [string, string, string, string];
const P = 'CloudedOtherSimsPregnant.cs', R = 'DesimReturn.cs', N = 'CloudedRecloudNpcCancel.cs';
const on = 'static bool OsPregOn(', keeps = 'static string OsPregKeeps(', count = 'static void OsPregCount(', tick = 'static void OsPregTick(', late = 'static bool OsPregLate(', tries = 'static int OsPregTries(';
const rows: Row[] = [
  ['OsTie asks', 'CloudedOtherSimsTied.cs', 'static string OsTie(', 'OsPregHolds(d)'], ['UdTieWhy asks', 'FarSimRebuild.cs', 'static int UdTieWhy(', 'OsPregHolds(d)'],
  ['npc cancel asks', N, '', 'pregnant = OsPregHolds(d);'], ['npc cancel: tied', N, '', 'tied = pregnant || guest'], ['npc cancel: blocked', N, '', 'role, pregnant || guest'],
  ['return: late', R, 'static int DrOne(', 'bool late = OsPregLate(d) || OppWaits(d);'], ['return: late does not wait for unseen', R, 'static int DrOne(', 'busy && ready && PG.MayStart(late, '],
  ['return: late loads her home', R, 'static int DrOne(', 'PG.LoadsHome(late, UD.RetLoadsHome('], ['return: tries', R, 'static int DrFail(', 'sDrTries[id] = n = OsPregTries(d, n + 1);'],
  ['return: counts first', R, 'static void DrTick()', 'DrHeld()) return;\n            sUdRsLaterUs = us;\n            OsPregTick();'], ['return: reset per world', R, 'static void DrReset()', 'sOsPreg.Clear();'],
  ['count before the return makes her', 'UnloadDesim.cs', 'static Sim UdRsInstantiate(', 'OsPregCount(d);\n            Sim s;\n            try {'], ['count before a save makes her', 'DesimSave.cs', 'static bool DsBuild(', 'OsPregCount(d);\n            Sim made'],
  ['switch', P, on, 'Instantiator.kCloudedOtherSims && '], ['hold name', P, on, 'HeldBy(OtherSimsCore.kTied, "pregnant", Instantiator.kCloudedOtherSimsHold) == null'], ['needs the return', P, on, ' && DrOn()'],
  ['a Sim who is not pregnant is not held', P, 'static bool OsPregHolds(', 'd.IsPregnant && '],
  ['keeps: off holds', P, keeps, 'if (!OsPregOn()) return PG.Keeps(true,'], ['keeps: scope', P, keeps, 'player = IsPlayerDesc(d)'], ['keeps: scope reaches the core', P, keeps, 'PG.Keeps(false, false, player, d.IsPet, DrReturnable(d), frozen, hour, PG.kLead)'],
  ['keeps: counted hour', P, keeps, 'hour = PG.Count(player, d.IsPet, frozen, hour, OsPregWant(a), ref logged, out log);'], ['keeps: a throw holds', P, keeps, 'catch (Exception) { return PG.Keeps(false, true,'],
  ['count: switch', P, count, 'if (!OsPregOn()) return;'], ['count: only without a body', P, count, ' || d.CreatedSim != null) return;'], ['count: anchor asked once per loss', P, count, '!a.Out && !PG.AnchorStays('],
  ['count: out', P, count, 'a.Out = true;'], ['count: scope', P, count, 'PG.Count(IsPlayerDesc(d), d.IsPet, OsPregFrozen(), hour,'], ['count: set only a new hour', P, count, 'if (next != hour) d.Pregnancy.SetHourOfPregnancy(next);'],
  ['tick: anew after frozen or off', P, tick, 'if (!OsPregOn() || OsPregFrozen()) { sOsPreg.Clear(); return; }'], ['tick: body seen', P, tick, 'if (a.D.CreatedSim != null) a.Out = false;'],
  ['tick: claims', P, tick, 'in sDs.Values) OsPregCount(r.D);'], ['tick: load entries', P, tick, 'in sUdRsLater) OsPregCount(e.Key);'],
  ['late: switch and pregnant', P, late, 'OsPregOn() && d.IsPregnant && '], ['late: scope', P, late, 'PG.Late(IsPlayerDesc(d), d.IsPet,'],
  ['tries: switch and pregnant', P, tries, 'OsPregOn() && d.IsPregnant ? '], ['tries: scope', P, tries, 'PG.Tries(IsPlayerDesc(d), tries, UD.kRetMaxTries)'],
  ['frozen: vacation', P, 'static bool OsPregFrozen(', 'GameUtils.IsOnVacation()'], ['frozen: university', P, 'static bool OsPregFrozen(', 'GameUtils.IsUniversityWorld()'],
];
const holds = (text: string, r: Row): boolean => {
  const at = text.indexOf(r[2]);
  if (at < 0) return false;
  const nl = text.indexOf('\n', at), one = r[2] !== '' && text.slice(at, nl).endsWith('}'); // a method on one line
  return text.slice(at, r[2] === '' ? text.length : one ? nl : text.indexOf('\n        }\n', at)).includes(r[3]);
};
for (const r of rows) check('wiring: ' + r[0], holds(rd(r[1]), r));
if (process.argv.includes('--mutate')) {
  // [rule, exact text (must be there once), replacement]
  const muts: [string, string, string][] = [
    ['deadline 23 later', 'kShow = 23', 'kShow = 24'], ['deadline 23 earlier', 'kShow = 23', 'kShow = 22'],
    ['deadline 69 later', 'kLabour = 69', 'kLabour = 70'], ['deadline 69 earlier', 'kLabour = 69', 'kLabour = 68'],
    ['pet deadline 71 later', 'kPetBirth = 71', 'kPetBirth = 72'], ['pet deadline 71 earlier', 'kPetBirth = 71', 'kPetBirth = 70'],
    ['pets have their own deadline', 'pet ? kPetBirth : kLabour', 'kLabour'], ['humans keep theirs', 'pet ? kPetBirth : kLabour', 'kPetBirth'],
    ['23 belongs to the first deadline', 'hour <= kShow ?', 'hour < kShow ?'],
    ['lead 3', 'kLead = 4', 'kLead = 3'], ['more than the lead', '- hour <= lead', '- hour < lead'],
    ['hour below 0', 'hour >= 0 && ', ''], ['hour 72', 'hour <= 71', 'hour <= 72'],
    ...core.split('\n').filter(l => /^ {12}if \(.*\) return "/.test(l)).map((l): [string, string, string] => ['hold ' + l.trim(), l, '']),
    ['whole hours since the anchor', '(now - anchorTicks) / ticksPerHour', '0'], ['anchor hour', 'return anchorHour + ', 'return '],
    ['anchor kept 1 behind', 'want - hour <= 1', 'want - hour < 1'], ['anchor anew 2 behind', 'want - hour <= 1', 'want - hour <= 2'],
    ['anchor anew when ahead', 'want >= hour && ', ''],
    ['count: household', 'if (player || frozen', 'if (frozen'], ['count: frozen', ' || frozen || ', ' || '],
    ['count: unreadable', '!Readable(hour) || want', 'want'], ['count: never back', ' || want <= hour) return', ') return'],
    ['count: the stop (72 limit)', 'return want > cap ? cap : (int)want', 'return (int)want'], ['count: past the stop', 'if (hour >= cap) return hour;', ''],
    ['log at the stop', 'log = !logged', 'log = false'], ['log once', 'logged = true;', ''], ['log only past the stop', 'if (want > cap) {', 'if (want >= cap) {'],
    ['late: household', 'return !player && Near', 'return Near'], ['late: hours', '!player && Near(hour, pet, lead)', '!player'],
    ['late does not wait for unseen', 'return late || unseen', 'return unseen'], ['early waits for unseen', 'return late || unseen', 'return true'],
    ['late loads her home', 'return late || asResident', 'return asResident'], ['home only late', 'return late || asResident', 'return true'], ['home as a resident', 'return late || asResident', 'return late'],
    ['never gives up', '? max - 1 : tries', '? max : tries'], ['tries: household', '!player && tries', 'tries'], ['tries over max', 'tries >= max', 'tries == max'],
  ];
  check('7 holds', muts.filter(m => m[0].startsWith('hold ')).length === 7);
  let killed = 0;
  for (const [name, from, to] of muts) {
    if (core.split(from).length !== 2) { check('mutation text not there once: ' + name, false); continue; }
    if (rules(core.replace(from, () => to), '-m')) check('SURVIVED: ' + name, false); else killed++;
  }
  for (const r of rows) {
    const t = rd(r[1]), i = t.indexOf(r[3], t.indexOf(r[2]));
    if (i < 0 || holds(t.slice(0, i) + t.slice(i + r[3].length), r)) check('SURVIVED without: ' + r[0], false); else killed++;
  }
  console.log(`othersims-pregnant mutations: ${killed} of ${muts.length + rows.length} killed`);
}
console.log(bad ? `othersims-pregnant: ${bad} FAIL` : 'othersims-pregnant ok');
process.exit(bad ? 1 : 0);
