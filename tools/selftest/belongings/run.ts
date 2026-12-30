// Offline self-check: the belongings of NPCs our mod removes (mods/ts3fixes/src/StashBook.cs, docs/handoff/far-belongings-review-1213.md):
// the item book played through, the game side by text, and mutants of both that must FAIL. Windows (.NET Framework csc).
//   node tools/selftest/belongings/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const src: Record<string, string> = { book: rd('StashBook.cs'), ud: rd('UnloadDesim.cs'), ds: rd('DesimSave.cs'), dv: rd('Batch588bLogic.cs'), t4: rd('FarSimT4.cs'), fq: rd('FarSimSearch.cs') };

function run(book: string, tag: string): boolean {
  const f = join(out, `belongings${tag}.cs`), exe = join(out, `belongings-test${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(f, book);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'BelongingsTest.cs'), f], { stdio }); // a mutant that does not compile is no kill
  return testPasses(exe, tag, 20000);   // a start failure, crash or hang throws: no kill
}

// what is wrong with the game side
function shape(s: Record<string, string>): string[] {
  const keep = s.ud.slice(s.ud.indexOf('static int UdKeepState('), s.ud.indexOf('static void UdRestore(')), back = s.ud.slice(s.ud.indexOf('static void UdRestore('), s.ud.indexOf('static void UdRestore(') + 1400);
  const c: [string, boolean][] = [
    ['F2: into the Sim past EA\'s NPC purge', /bool Put\(object inv, object o\) \{ return \(\(Inventory\)inv\)\.TryToAddTemporary\(/.test(s.ud)],
    ['F2: no item is skipped on the way back', !/INonPurgeableFromNPCInventory|continue;/.test(back) && back.includes('sUdStash.Back(id, s.Inventory, sUdStashOps')],
    ['F2: only what EA just granted may be dropped', back.indexOf('fresh = s.Inventory.FindAll<IGameObject>(true)') > 0 && back.indexOf('fresh =') < back.indexOf('sUdStash.Back(') && back.includes('!fresh.Contains(x))')],
    ['F2: a put-back item is known by its inventory entry', s.ud.includes('if (it.Object == o) return it;')],
    ['F3: each moved item noted with the inventory it went to', /if \(fam\.TryToAdd\(o\)\) \{ n\+\+; sUdStash\.Note\(s\.SimDescription\.SimDescriptionId, s\.SimDescription, fam, o, sUdStashOps\); \}/.test(keep)],
    ['F3: asked before EA disposes a household', /try \{ UdHouseGone\(\(Household\)\(object\)this\); \} catch[^]*DisposeOrig\(\);/.test(s.dv)],
    ['F3: waiting items settle each frame and before a save', /sUdStash\.Loose > 0\) try \{ sUdStash\.Settle\(sUdStashOps, true\)/.test(s.ud) && s.ds.indexOf('sUdStash.Settle(sUdStashOps, true)') > 0 && s.ds.indexOf('sUdStash.Settle(sUdStashOps, true)') < s.ds.indexOf('HeldSaveScan();')],
    ['F1: the far demote keeps items and bed before EA destroys the Sim', /\n\s*UdKeepState\(s\);[^\n]*\n\s*FchAtTake\(d\); FbpAtTake\(d\);[^\n]*\n\s*s\.Destroy\(\); sFsSims\.Remove\(id\);/.test(s.t4)],
    ['F4: an accepted opportunity keeps the Sim, whatever the switch', /static bool FqOppTie\(Household act, Sim s\)\s*\{\s*if \(act == null\) return true;[^\n]*\n\s*foreach/.test(s.fq) && s.ud.includes('|| FqOppTie(Household.ActiveHousehold, s) ||')],
    ['F4: a suspended one too', s.fq.includes('o.TargetSimDescription == s.SimDescription ||')],
    ['F7: a Sim that no longer exists is EA\'s own flag', s.ud.includes('((SimDescription)who).IsValidDescription')],
  ];
  return c.filter(x => !x[1]).map(x => x[0]);
}

if (!run(src.book, '')) process.exit(1);
const sh = shape(src);
if (sh.length) { console.log('FAIL shape: ' + sh.join('; ')); process.exit(1); }
console.log('belongings source shape ok');

const mutants: [string, string, string, string][] = [
  ['F1: the demote destroys the inventory', 't4', 'UdKeepState(s);', ''],
  ['F1: the Sim destroyed before its items are kept', 't4', 'UdKeepState(s);', 's.Destroy(); UdKeepState(s);'],
  ['F2: entry not asked', 'book', 'return it.Entry != null && ops.Entry(it.From, it.O) == it.Entry;', 'return ops.Entry(it.From, it.O) != null;'],
  ['F2: the note stays', 'book', '            mRecs.Remove(id);\n            int n', '            int n'],
  ['F2: no room loses the item', 'book', 'if (back != null) ops.Put(back, it.O);', ''],
  ['F2: the purge', 'ud', 'TryToAddTemporary((IGameObject)o)', 'TryToAdd((IGameObject)o)'],
  ['F2: skip of purgeable items', 'ud', 'delegate(object o)\n                {', 'delegate(object o)\n                {\n                    if (s.IsNPC && !(o is INonPurgeableFromNPCInventory)) return;'],
  ['F2: an own item dropped as a copy', 'ud', '!fresh.Contains(x))', 'false)'],
  ['F3: taken from the household of now', 'book', 'if (it.From == null) mLoose--;', 'if (it.From == null) mLoose--; else it.From = ops.Family(r.Who);'],
  ['F3: lost with the old household', 'book', 'it.From = null; mLoose++;', 'return;'],
  ['F3: dissolve not asked', 'dv', 'try { UdHouseGone((Household)(object)this); } catch (Exception) { }', ''],
  ['F3: a deleted Sim\'s items pulled out', 'book', 'if (now == inv || !ops.Valid(r.Who)) continue;', 'if (now == inv) continue;'],
  ['F3: merge not followed', 'book', 'if (e != null) { it.From = now; it.Entry = e; continue; }', ''],
  ['F3: touched item pulled out', 'book', 'if (!Untouched(it, ops) || !ops.Take(inv, it.O)) continue;', 'if (!ops.Take(inv, it.O)) continue;'],
  ['F3: spare never used', 'book', '(late ? ops.Spare() : null)', 'null'],
  ['F3: spare too early', 'book', '(late ? ops.Spare() : null)', 'ops.Spare()'],
  ['F3: not settled before a save', 'ds', 'sUdStash.Settle(sUdStashOps, true); } catch (Exception x)', '} catch (Exception x)'],   // the settle before the save, not the one after it
  ['F4: the stub does not ask', 'ud', 'FqOppTie(Household.ActiveHousehold, s) || ', ''],
  ['F4: only with the search switch', 'fq', 'if (act == null) return true;', 'if (!ShortcutOn("farsimsearch")) return false;'],
  ['F4: suspended not seen', 'fq', 'o.TargetSimDescription == s.SimDescription || ', ''],
  ['F7: no purge', 'book', 'if (mRecs.Count >= kPurgeAt) Purge(ops);', ''],
  ['F7: the living purged', 'book', 'if (ops.Valid(r.Who) || ', 'if ('],
];
let killed = 0;
for (const [name, where, from, to] of mutants) {
  if (where === 'book') { if (isKilled(name, () => run(once(src.book, from, to), '-mut'))) killed++; continue; }
  const t = { ...src, [where]: once(src[where], from, to) };
  if (shape(t).length) killed++; else console.log('FAIL mutant survived: ' + name);
}
console.log(`belongings mutations killed ${killed}/${mutants.length}`);
process.exit(killed === mutants.length ? 0 : 1);
