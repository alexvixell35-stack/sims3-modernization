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
// the core's own `// mutant:` lines (gate-check --run-mutants) repeat code texts: masked while a mutant of this list is applied, as
// tools/harness/run-mutants.ts does, so an anchor is found in the code and never in a marker
const MARK = /^\s*\/\/ mutant: /;
const marks: string[] = [];
const masked = text.split('\n').map(l => MARK.test(l) ? `\u0000M${marks.push(l) - 1}\u0000` : l).join('\n');
const unmask = (t: string) => t.replace(/\u0000M(\d+)\u0000/g, (_, i) => marks[+i]);
const mutants: [string, string, string][] = [
  ['Why order: travel before exempt', 'if (exempt) return kWhyExempt;\n            if (travel) return kWhyTravel;', 'if (travel) return kWhyTravel;\n            if (exempt) return kWhyExempt;'],
  ['Why: exempt ignored', 'if (exempt) return kWhyExempt;', ''],
  ['Why: touched ignored', 'if (touched) return kWhyTouched;', ''],
  ['Refuse >= to >', 'tries >= kRetries', 'tries > kRetries'],
  ['Refuse ignores stillOut', 'return stillOut && tries', 'return tries'],
  ['Redo: travel', 'return !travel && result != 0 && RedoAllowed', 'return result != 0 && RedoAllowed'],
  ['Redo: nothing carried', 'return carried > 0 && nativeKnown', 'return carried >= 0 && nativeKnown'],
  ['Redo: good save', '!travel && result != 0 && RedoAllowed', '!travel && RedoAllowed'],
  ['Redo: the old rule (EA\'s own failure redone)', 'return carried > 0 && nativeKnown && nativeCarryBroken;', 'return carried > 0;'],
  ['Redo: unknown native answer trusted', 'carried > 0 && nativeKnown && nativeCarryBroken', 'carried > 0 && nativeCarryBroken'],
  ['Redo: any known answer redoes', 'nativeKnown && nativeCarryBroken;', 'nativeKnown;'],
  ['Redo: answer 0 read as broke', 'RedoAllowed(carried, broke == 1, BrokeKnown(broke))', 'RedoAllowed(carried, broke >= 0, BrokeKnown(broke))'],
  ['BrokeKnown: -1 known', 'return answer == 0 || answer == 1;', 'return answer != 0 || answer == 0;'],
  ['RedoRefused: nothing carried counted', 'return !travel && carried > 0 && result != 0 && !Redo', 'return !travel && result != 0 && !Redo'],
  ['RedoRefused: good save counted', 'carried > 0 && result != 0 && !Redo', 'carried > 0 && !Redo'],
  ['RedoRefused: travel counted', 'return !travel && carried > 0 && result != 0 && !Redo', 'return carried > 0 && result != 0 && !Redo'],
  ['SlotReal: placeholder written', 'return slot >= 0;', 'return true;'],
  ['refused line: native answer dropped', '" native=" + BrokeName(broke)', '""'],
  ['BrokeName: EA and unknown alike', 'answer == 0 ? "ea" : "unknown"', '"unknown"'],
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
  if (!masked.includes(from)) { fail(`mutant anchor missing: ${name}`); return; }
  const mut = join(out, `CloudedCarryCore.mut${i}.cs`);
  writeFileSync(mut, unmask(masked.replace(from, to)));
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
const sb = readFileSync(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8').replace(/\r\n/g, '\n');   // CRLF checkouts: the pins use LF
for (const s of ['if (!CloudedCarryCore.Redo(travel, carried, r, broke)) return r;', 'if (!untouched) return r;', 'CloudedIc.PageInCost(101) == 1',
  'sCarryRedo = true;', 'finally { sCarryRedo = false; }',
  'CloudedCarryCore.RedoWrite(CslDeferCount()) ? write() : first;', 'carried = sCarry.Count;'])
  if (sb.split(s).length !== 2) fail('save barrier: missing ' + s);
// docs/1001 §10 (lane U3): the redo asks native whether OUR carry write broke, read before CarryReset; a refusal is counted and
// logged once per save; an older native's answer (-1) or a throw never redoes
const redoPins: [string, string][] = [
  ['if (CloudedCarryCore.RedoRefused(travel, carried, r, broke)) { CarryRedoRefuse(r, carried, broke); return r; }', 'a refused redo must be counted and logged, then return EA\'s result'],
  ['broke = carried > 0 ? CarryBroke() : -1;', 'the native answer must be read for a save that carried lots'],
  ['broke = carried > 0 ? CarryBroke() : -1;\n                if (!SaveGate.Shared()) CarryReset();', 'the native answer must be read before CarryReset'],
];
for (const [s, why] of redoPins) if (sb.split(s).length !== 2) fail('save barrier: ' + why);
const redoIdx = sb.indexOf('static uint SbRunTwice('), refIdx = sb.indexOf('CloudedCarryCore.RedoRefused(', redoIdx), doIdx = sb.indexOf('CloudedCarryCore.Redo(travel', redoIdx);
if (!(redoIdx > 0 && refIdx > redoIdx && doIdx > refIdx)) fail('save barrier: SbRunTwice must refuse before it redoes');
const cbPins: [string, string][] = [
  ['static int CarryBroke() { try { return CslNative() && CloudedIc.Version() >= CloudedCarryCore.kIcVersion ? CloudedIc.Carry(CloudedCarryCore.kBrokeOp, 0, 0) : -1; } catch (Exception) { return -1; } }', 'CarryBroke must answer -1 (no redo) without a carry native or on a throw'],
  ['int slot = CloudedCarryCore.kSlotRedoRefused;', 'the refused-redo counter must use its own slot constant'],
  ['if (CloudedCarryCore.SlotReal(slot)) PatchCounters()[slot]++;', 'the refused-redo counter must write only a real slot'],
  ['string l = CloudedCarryCore.RedoRefusedLine(r, carried, broke, sCarryRedoRefused);', 'the refused redo must be logged'],
];
for (const [s, why] of cbPins) if (c.split(s).length !== 2) fail(why);
// source mutants of the redo pins: each must be seen to go
const sbOk = (t: string) => redoPins.every(([x]) => t.split(x).length === 2);
for (const [s] of redoPins) if (sbOk(sb.replace(s, ''))) fail('source mutant survived: ' + s); else { killed++; console.log('mutant killed: source ' + s.split('\n')[0].slice(0, 80)); }
if (!c.includes('w.AddGroup(g);') || !c.includes('sCarryPreSave.Invoke(g, null);')) fail('CarryEmit must save the group as SaveObjectGroup does');
process.exit(bad ? 1 : 0);
