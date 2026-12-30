// Offline self-check of the far-Sim timed moodlet rule (mods/ts3fixes/src/FarBuffCore.cs, docs/handoff/far-buff-rule-1212.md), with
// the real FS-16 table (FarSimT4Core.cs) for "put back once at every rebuild", plus the source lines that tie them to EA's calls.
// Windows (.NET Framework csc).
//   node tools/selftest/farsimbuffs/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import assert from 'node:assert/strict';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimbuffs-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FarSimBuffsTest.cs'),
  join(SRC, 'FarBuffCore.cs'), join(SRC, 'FarSimT4Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

const src = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/^\s*\/\/ mutant:.*$/gm, '').replace(/\s+/g, ' ');   // the markers quote the code
const has = (text: string, part: string, why: string) => assert.ok(text.includes(part), why);
const b = src('FarBuff.cs'), t4 = src('FarSimT4.cs'), take = src('FarTake.cs');
has(b, 'k[kFb + 3] += back.Count; if (FB.LogDue(now, sFbLogAt)) { sFbLogAt = now; DiagLine(FB.AppliedLine(k[kFb + 3])); }', 'proof line after the put-back, shipped logger');
has(b, 'return FB.Refuse(FbClass(s), sFbAs >= 0 ? sFbAs == 1 : ShortcutOn("farsimbuffs"));', 'the refusal is the core rule with the switch (farcensus may ask it both ways)');
has(b, 'FB.One(b.TimeoutCount, (o & 4) == 0, (o & 1) != 0, (o & 2) != 0)', 'unreadable, end and other effects reach the core');
has(b, 'b.mBuff == null ? 4 :', 'a moodlet with no class counts as unreadable');
has(b, 'b.mBuff.AttemptAutoSolve && b.mBuff.SolveCommodity != CommodityKind.None) o |= 2;', 'a moodlet whose put-back queues an auto-solve action is refused');
has(b, 'catch (Exception) { r = 4;', 'a failed read counts as unreadable');
for (const [m, root] of [['OnTimeout', 'Buff'], ['OnRemoval', 'Buff'], ['OnAddition', 'Buff'], ['OnPostAddition', 'Buff'], ['OnTimeOutUpdated', 'BuffInstance'], ['Dispose', 'BuffInstance']])
  has(b, `FbOverrides(t, typeof(${root}), "${m}"`, `${root}.${m} is checked`);
has(b, 'if (!ShortcutOn("farsimbuffs")) return null;', 'switch off: nothing is carried');
has(b, 'if (!sFbHeld.TryGetValue(id, out l)) return; sFbHeld.Remove(id); FbBack(d, l);', 'the record goes before the put-back: never twice');
has(b, 'if (s.BuffManager.HasElement(r.B.Guid)) continue;', 'a moodlet the new Sim has already is not added');
has(b, 'd.TravelBuffs = back; s.BuffManager.LoadBuffsFromTravel(d);', 'EA\'s travel path puts them back');
assert.ok(!/\.AddElement|kGotBuff|\.OnAddition\(|\.OnPostAddition\(/.test(b), 'no normal add: it sends kGotBuff and runs the start effects');
has(src('FarSimShadow.cs'), 'case FarSimShadowCore.FTimedBuff: return FbRefuse(s);', 'the shadow asks the rule');
has(t4, 'FbForget(id, sFt4Desc.TryGetValue(id, out d) ? d : null);', 'every end of a hold puts them back');
assert.ok(t4.indexOf('FbForget(id, ') < t4.indexOf('sFt4Desc.Remove(id)'), 'put back before the description is dropped');
assert.ok(t4.indexOf('List<FbRec> buffs = FbTake(s);') > 0 && t4.indexOf('List<FbRec> buffs = FbTake(s);') < t4.indexOf('s.Destroy();'), 'taken before EA\'s dispose removes them');
has(take, 't.Buffs = FbTake(s);', 'the unload take carries them');
has(take, 'FbBack(t.D, t.Buffs);', 'EA built the Sim during the fade: put back there');
has(take, 'if (t.Buffs != null) sFbHeld[t.Id] = t.Buffs;', 'else they wait in the hold');
has(take, 'sFbHeld.Clear();', 'nothing crosses a world load');
console.log('farsimbuffs: core, hold table and hook lines ok');
