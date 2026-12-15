// Offline self-check of the carry-save rules (mods/ts3fixes/src/CloudedCarryCore.cs, docs/1001) with mutants, plus source
// shape checks on CloudedCarry.cs (household exemption, unknown scope). Windows (.NET Framework csc).
//   node tools/selftest/cloudedcarry/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const core = join(SRC, 'CloudedCarryCore.cs');
const build = (name: string, coreFile: string) => {
  const exe = join(out, name);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'CloudedCarryTest.cs'), coreFile], { stdio: 'pipe' });
  return exe;
};
let bad = 0, killed = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };
execFileSync(build('cloudedcarry-test.exe', core), [], { stdio: 'inherit' });

const text = readFileSync(core, 'utf8').replace(/\r\n/g, '\n');   // autocrlf checkouts: the multi-line mutant anchors use LF
const mutants: [string, string, string][] = [
  ['Why order: travel before exempt', 'if (exempt) return kWhyExempt;\n            if (travel) return kWhyTravel;', 'if (travel) return kWhyTravel;\n            if (exempt) return kWhyExempt;'],
  ['Why: exempt ignored', 'if (exempt) return kWhyExempt;', ''],
  ['Why: touched ignored', 'if (touched) return kWhyTouched;', ''],
  ['Refuse >= to >', 'tries >= kRetries', 'tries > kRetries'],
  ['Refuse ignores stillOut', 'return stillOut && tries', 'return tries'],
  ['Redo: travel', 'return !travel && carried', 'return carried'],
  ['Redo: nothing carried', 'carried > 0 && result', 'carried >= 0 && result'],
  ['Redo: good save', 'carried > 0 && result != 0', 'carried > 0'],
  ['RedoWrite: a lot still out', 'return stillOut <= 0;', 'return true;'],
  ['LotT0 clamp dropped', '(saveClock < 0 || rowT0 <= saveClock)', 'true'],
  ['LotT0 > 0 to >= 0', 'rowT0 > 0 &&', 'rowT0 >= 0 &&'],
  ['RowT0 ignores carried', 'return carried && lotT0 > 0', 'return lotT0 > 0'],
  ['Days off by one day', '/ (24 * tph)', '/ (24 * tph) + 1'],
  ['Record: group unchecked', 'if (g < 0 || !heldGroup(g)) return kWhyNoMap;', ''],
  ['Record: index below 0 accepted', 'old < 0 ? kNotHeld : held(old, out cls)', 'held(old < 0 ? 256 : old, out cls)'],
  ['Record: not held accepted', 'if (kind == kNotHeld) return kWhyNoMap;', ''],
  ['Record: empty accepted', 'return i > 0 ? 0 : kWhyNoMap;', 'return 0;'],
  ['Record: no cap', 'return kWhyNoMap;\n        }\n\n        // may this', 'return 0;\n        }\n\n        // may this'],
  ['Record: class unchecked', 'if (cls == null || Hash(cls) != at(kAtClass, i)) return kWhyClass;', ''],
  ['Record: Sim carried', 'if (kind == kHeldSim) return kWhySims;', ''],
  ['Record: sleeper carried', 'if (s == kAsleep) return kWhySleeper;', ''],
  ['Record: missing entry used', 'if (s == kNoStack) return kWhyStack;', ''],
  ['Sleep: end off by one', 's >= entries.Length', 's > entries.Length'],
  ['Why: record reason ignored', 'return record;', 'return 0;'],
  ['AwakeOk: dead used', 'return !dead && ', 'return '],
  ['AwakeOk: Sim used', '!dead && !sim && ', '!dead && '],
  ['AwakeOk: no task used', 'taskRead && !asleep', '!asleep'],
  ['AwakeOk: asleep used', 'taskRead && !asleep', 'taskRead'],
  ['mismatch not refused', 'return version >= kIcVersion;', 'return version >= 14;'],
  ['Near: y ignored', 'dx * dx + dy * dy + dz * dz', 'dx * dx + dz * dz'],
  ['Near: <= to <', '<= tol * tol', '< tol * tol'],
  ['Near: tol sign unchecked', 'return tol >= 0 && ', 'return '],
  ['RowT0Bad: > to >=', 'row > loadClock; }', 'row >= loadClock; }'],
  ['RowT0Bad: unknown clock unchecked', 'return loadClock >= 0 && row', 'return row'],
];
mutants.forEach(([name, from, to], i) => {
  if (!text.includes(from)) { fail(`mutant anchor missing: ${name}`); return; }
  const mut = join(out, `CloudedCarryCore.mut${i}.cs`);
  writeFileSync(mut, text.replace(from, to));
  let red = false;
  try { execFileSync(build(`cloudedcarry-mut${i}.exe`, mut), [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) { killed++; console.log(`mutant killed: ${name}`); } else fail(`mutant survived: ${name}`);
});
console.log(`mutants killed ${killed}/${mutants.length}`);

// source shape: household home, household / selected Sim on the lot and unknown scope (no active household) never carried
const c = readFileSync(join(SRC, 'CloudedCarry.cs'), 'utf8');
if (/HouseholdExempt\(/.test(c)) fail('CarryExempt must not use HouseholdExempt: HouseholdToo lifts it, a save change is never lifted');
if (!c.includes('catch (Exception) { return true; }')) fail('CarryExempt must fail closed');
// re-emit (docs/1001 §7 item 2): the map is checked before the pick, the emitter mirrors SaveObjectGroup (event, PreSave, AddObject)
const shape: [string, string][] = [
  ['if (lot == null || hh == null || lot.Household == hh || hh.LotHome == lot) return true;', 'CarryExempt must exempt unknown scope and the household home'],
  ['if (IsPlayerSim(s)) return true;', 'CarryExempt must refuse a household, selected or unknown-scope Sim on the lot'],
  ['if (HhDeedHolds(hh, lot.LotId)) return true;', 'CarryExempt must refuse a property the household bought'],
  ['return CldHeld(lot, hh) != CloudedCore.kNo;', 'CarryExempt must refuse household-owned objects on the lot'],
  ['bool exempt = on && CarryExempt(lot);', 'the household exemption must be asked before the pick'],
  ['bool go = on && !exempt && !travel;', 'an exempt lot must not reach native'],
  ['int record = cache ? CarryRecord() : 0;', 'the record must be checked before the pick'],
  ['CarryFindAwake() == 0) record = CloudedCarryCore.kWhyNoAwake;', 'a missing shared entry must refuse before the pick'],
  ['catch (Exception x) { why = CloudedCarryCore.kWhyError;', 'an error at the pick must page the lot in'],
  ['Carry(2, Lo(id), Hi(id)) <= 0) why = CloudedCarryCore.kWhyMark;', 'a mark native refuses must page the lot in'],
  ['GetMethod("CarryEmit15"', 'the emitter name is the handshake with native ic 15'],
  ['CloudedCarryCore.IcOk(CloudedIc.Version())', 'CarryOn must refuse an older native'],
];
for (const [s, why] of shape) {
  if (c.split(s).length !== 2) fail(why);
}
const on = (s: string) => shape.every(([x]) => s.split(x).length === 2);
// source mutants: the shape check must see each one go
for (const [s] of shape) if (on(c.replace(s, ''))) fail('source mutant survived: ' + s); else { killed++; console.log('mutant killed: source ' + s); }
// the second write of a failed save: carry off, only then, and only with no lot out
if (c.split('CarryOn() { return !sCarryRedo && ').length !== 2) fail('CarryOn must be off during the second write');
const sb = readFileSync(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8');
for (const s of ['if (!CloudedCarryCore.Redo(travel, carried, r)) return r;', 'sCarryRedo = true;', 'finally { sCarryRedo = false; }',
  'CloudedCarryCore.RedoWrite(CslDeferCount()) ? write() : first;', 'carried = sCarry.Count;'])
  if (sb.split(s).length !== 2) fail('save barrier: missing ' + s);
if (!c.includes('w.AddGroup(g);') || !c.includes('sCarryPreSave.Invoke(g, null);')) fail('CarryEmit must save the group as SaveObjectGroup does');
process.exit(bad ? 1 : 0);
