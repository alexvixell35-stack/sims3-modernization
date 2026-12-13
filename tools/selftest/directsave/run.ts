// Offline self-check of the direct Sim save (mods/ts3fixes/src/DirectSave*.cs, docs/1004): the pure rules, the game side by text,
// and source mutants of both that must FAIL. Windows (.NET Framework csc).
//   node tools/selftest/directsave/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('DirectSaveCore.cs'), game = rd('DirectSave.cs'), ud = rd('UnloadDesim.cs'), ds = rd('DesimSave.cs'), sb = rd('CloudedSaveBarrier.cs');

function run(src: string, tag: string): boolean {
  const f = join(out, `directsave${tag}.cs`), exe = join(out, `directsave-test${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(f, src);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'DirectSaveTest.cs'), f, join(SRC, 'UnloadDesimCore.cs'), join(SRC, 'CloudedCore.cs')], { stdio }); // a mutant that does not compile is no kill
  try { execFileSync(exe, [], { stdio, timeout: 20000 }); return true; } catch { return false; }
}

// what is wrong with the game side
function shape(g: string, u: string, d: string, s: string): string[] {
  const tick = g.slice(g.indexOf('static void DvTick()')), load = g.slice(g.indexOf('static void DvLoad()'), g.indexOf('static void DvTick()'));
  const c: [string, boolean][] = [
    ['off by default', /kDirectSimSave = false;/.test(rd('Instantiator.cs')) && /"directsimsave"/.test(g)],
    ['alarms leave memory in the barrier finally', /finally\s*\{\s*try \{ DvClear\(\); \}/.test(s)],
    ['a refused save clears too', /DvClear\(\); SaveThaw\(\);/.test(s)],
    ['recheck right before the write', /DvRecheck\(\) \? write\(\)/.test(s)],
    ['the rule of every arm is DsDecide (household, selected, unknown scope)', /sDv\.Arm\(ids, delegate\(ulong id\) \{ return DsDecide\(desc\[id\]\); \}/.test(g)],
    ['the load asks the shared predicate', /LoadRule\(IsPlayerDesc\(d\), DsHasSim\(d\)/.test(load)],
    ['load: claimed before the alarm goes', load.indexOf('DsClaim(d, null);') > 0 && load.indexOf('DsClaim(d, null);') < load.indexOf('am.RemoveAlarm(')],
    ['load and tick build no Sim', !/Instantiate\(|DsMake\(|UdRsMake\(/.test(load + tick)],
    ['the reinstate skips them', /if \(sDvHold\.Contains\(d\)\) continue;/.test(u) && u.indexOf('if (sDvHold.Contains(d)) continue;') < u.indexOf('if (UdRsMake(d, home, 1)) made++')],
    ['load pass before the reinstate', u.indexOf('DvLoad();') > 0 && u.indexOf('DvLoad();') < u.indexOf('try { UdReinstate(); }')],
    ['far record as FarTake makes it', /sFt4Desc\[id\] = d; sUhNoPh\[id\] = true;\s+sFt4\.Held\(id,/.test(tick)],
    ['one that cannot be held waits for its home', /r == DV\.kHoldLater\) UdReinstateLater\(d, DsHome\(d\)\)/.test(tick)],
    ['an early build is counted', /sDvHold\.Contains\(d\)\) sDvBuilt\+\+/.test(d)],
    ['Sims built during the save are counted', /DsHasSim\(d\)\) built\+\+/.test(g)],
    ['what is armed needs no Sim', /far\.RemoveAll\([^]{0,80}sDv\.Ids\.Contains/.test(d) && /gone\.RemoveAll\([^]{0,80}sDv\.Ids\.Contains/.test(d)],
    ['items: switch off by default', /kDirectSimItems = false;/.test(rd('Instantiator.cs')) && /ShortcutOn\("directsimitems"\)/.test(g)],
    ['items: the sort asks', /DV\.ItemsBlock\(sUdStash\.ContainsKey\(id\), DvItemsOn\(\), DvFamily\(d\) != null\)/.test(g)],
    ['items: granted noted before the own items come back, only for a Sim just made', /bool had = [^;]*CreatedSim != null;\s+Sim s = PosOrig/.test(u) && /!had\) DvGrant\([^]{0,140}UdRestore\(s\)/.test(u)],
    ['items: household, selected, unknown scope never noted', /DvItemsOn\(\) && !IsPlayerDesc\(d\) && [^;]*sDvGranted\[/.test(g)],
    ['items: an old note goes first', /sDvGranted\.Remove\(d\.SimDescriptionId\);\s+if/.test(g)],
    ['items: starter copies are not stashed', /!DirectSaveCore\.ItemStash\(DvItemsOn\(\), DvGranted\([^;]*continue;/.test(u)],
    ['items: only a starter copy goes', /DirectSaveCore\.ItemDropCopy\(DvItemsOn\(\), DvGranted\([^;]*items\.Contains\(x\)\)/.test(u)],
    ['items: only from the family inventory', /\|\| !fam\.Contains\(o\)\) continue;/.test(u) && /if \(fam\.TryToRemove\(o\)\)/.test(u)],
    ['items: a used starter copy is the Sim\'s own (same inventory entry, not in use)', /FindItemListNotInUse\(o\.GetType\(\), null, null\)\) if \(it\.Object == o\) return l\.Contains\(it\);\s+return false;/.test(g) && /sDvGranted\[[^;]*FindItemListNotInUse\(typeof\(Sims3\.Gameplay\.Abstracts\.GameObject\), null, null\);/.test(g)],
    ['items: the restore only touches a Sim just made', /if \(s != null && !had && sUdStash\.Count > 0\) UdRestore\(s\);/.test(u)],
    ['items: past the NPC purge', /DvItemsOn\(\) \? s\.Inventory\.TryToAddTemporary\(o\)/.test(u)],
    ['items: switch off leaves a purgeable item in the family inventory', /if \(!DvItemsOn\(\) && !UnloadDesimCore\.ItemBack\(/.test(u)],
    ['items: no item data in the file', !/mInventoryItemsWhileInPassport/.test(g + u + d)],
    ['items: notes go with the world', /sUdStash\.Clear\(\); sDvGranted\.Clear\(\);/.test(u)],
  ];
  return c.filter(x => !x[1]).map(x => x[0]);
}

if (!run(core, '')) process.exit(1);
const sh = shape(game, ud, ds, sb);
if (sh.length) { console.log('FAIL shape: ' + sh.join('; ')); process.exit(1); }
console.log('directsave source shape ok');

// mutant: ["recheck before the write not asked","/DvRecheck\\(\\) \\? write\\(\\)/.test(s)","true"]
// mutant: ["family inventory not asked","/\\|\\| !fam\\.Contains\\(o\\)\\) continue;/.test(u)","true"]
// mutant: ["household exemption of the granted note not asked","/DvItemsOn\\(\\) && !IsPlayerDesc\\(d\\) && [^;]*sDvGranted\\[/.test(g)","true"]
const mutants: [string, 'core' | 'game' | 'ud' | 'ds' | 'sb', string, string][] = [
  ['alarm left behind: clear keeps it', 'core', 'try { remove(id); if (!armed(id)) Ids.Remove(id); }', 'try { Ids.Remove(id); }'],
  ['alarm left behind: failed add', 'core', 'remove(id); Ids.Remove(id); Why[kError]++;', 'Ids.Remove(id); Why[kError]++;'],
  ['alarm left behind: one throw stops the rest', 'core', 'catch (System.Exception) { }', 'catch (System.Exception) { break; }'],
  ['alarm left behind: a failed removal is forgotten', 'core', 'if (!armed(id)) Ids.Remove(id);', 'Ids.Remove(id);'],
  ['alarm left behind: barrier', 'sb', 'try { DvClear(); }', 'try { }'],
  ['household Sim armed', 'core', 'if (rule(id) != UnloadDesimCore.kRsYes) continue;', ''],
  ['household Sim: became the player\'s before the write', 'core', 'if (yes && armed(id)) continue;', 'if (armed(id)) continue;'],
  ['household Sim taken at the load', 'core', 'if (player) return kLeave;', ''],
  ['household Sim: load without the predicate', 'game', 'LoadRule(IsPlayerDesc(d),', 'LoadRule(false,'],
  ['household Sim held far', 'core', 'if (decide == UnloadDesimCore.kRsScope) return kHoldEa;', ''],
  ['duplicate: same NPC twice', 'core', 'if (seen.Contains(id) || Ids.Contains(id)) continue;', ''],
  ['duplicate: armed and made', 'core', 'ids.RemoveAll(delegate(ulong id) { return Ids.Contains(id); });', ''],
  ['duplicate: alarm though the Sim is there', 'core', 'if (hasSim) return kDrop;', ''],
  ['duplicate: armed and made, game side', 'ds', 'gone.RemoveAll(', 'all.RemoveAll('],
  ['missed NPC: lost alarm not made', 'core', 'if (yes) make.Add(id);', ''],
  ['missed NPC: not rechecked', 'sb', 'DvRecheck() ? write()', 'true ? write()'],
  ['missed NPC: alarm gone before the claim', 'game', 'DsClaim(d, null);', ''],
  ['missed NPC: unholdable one dropped', 'game', 'if (r == DV.kHoldLater) UdReinstateLater(d, DsHome(d));', ''],
  ['missed NPC: dropped at the load', 'core', 'return gone ? kDrop : kTake;', 'return kDrop;'],
  ['missed NPC: the far model never came', 'core', ': late ? kHoldLater : kHoldWait', ': kHoldWait'],
  ['held NPC built at the load: reinstate', 'ud', 'if (sDvHold.Contains(d)) continue;', ''],
  ['held NPC built at the load: tick', 'game', 'sFt4.Held(id, SimClock.CurrentTicks);', 'DsMake(d, 1);'],
  ['held NPC built at the load: not far-held', 'core', 'farOn ? kHoldFar :', 'farOn ? kHoldLater :'],
  ['held NPC built at the load: no waiting for the far model', 'core', 'late ? kHoldLater : kHoldWait', 'kHoldLater'],
];
mutants.push(['a Sim built during the save is not counted', 'game', 'if (d != null && DsHasSim(d)) built++;', '']);
mutants.push(
  ['item lost: the NPC purge', 'ud', 's.Inventory.TryToAddTemporary(o)', 's.Inventory.TryToAdd(o)'],
  ['item lost: no family inventory', 'core', '!(on && family)', '!on'],
  ['item lost: a copy not just granted', 'core', '!mine && (!on || granted)', '!mine'],
  ['item lost: the own item', 'core', '!mine && (!on || granted)', '(!on || granted)'],
  ['item lost: a Sim already there is noted as granted', 'ud', 's != null && !had) DvGrant', 's != null) DvGrant'],
  ['item lost: noted after the own items are back', 'ud', 'if (s != null && !had) DvGrant((SimDescription)(object)this, s);', ''],
  ['item lost: a used starter copy counts as fresh', 'game', 'return l.Contains(it);', 'return true;'],
  ['item lost: one in use counts as fresh', 'game', 'return l.Contains(it);\n            return false;', 'return l.Contains(it);\n            return true;'],
  ['item lost: restore into a Sim already there', 'ud', 's != null && !had && sUdStash', 's != null && sUdStash'],
  ['item lost: the purge rule with the switch off', 'ud', 'if (!DvItemsOn() && !UnloadDesimCore.ItemBack(s.IsNPC, o is INonPurgeableFromNPCInventory)) continue;', ''],
  ['item duplicated: starter copies pile up', 'core', 'return !(on && granted);', 'return true;'],
  ['item duplicated: the copy stays', 'ud', 'DirectSaveCore.ItemDropCopy(DvItemsOn(),', 'DirectSaveCore.ItemDropCopy(false,'],
  ['item duplicated: still in the family inventory', 'ud', 'if (fam.TryToRemove(o))', 'if (true)'],
  ['item used or sold meanwhile', 'ud', '|| !fam.Contains(o)) continue;', ') continue;'],
  ['household Sim\'s item touched', 'game', 'DvItemsOn() && !IsPlayerDesc(d) &&', 'DvItemsOn() &&'],
  ['items with the switch off', 'core', '!(on && family)', '!family'],
);
let killed = 0;
for (const [name, where, from, to] of mutants) {
  const t = { core, game, ud, ds, sb };
  if (!t[where].includes(from)) { console.log('FAIL mutation anchor missing: ' + name); process.exit(1); }
  t[where] = t[where].replace(from, () => to);
  if (where === 'core' ? run(t.core, '-mut') : !shape(t.game, t.ud, t.ds, t.sb).length) console.log('FAIL mutant survived: ' + name); else killed++;
}
console.log(`directsave mutations killed ${killed}/${mutants.length}`);
process.exit(killed === mutants.length ? 0 : 1);
