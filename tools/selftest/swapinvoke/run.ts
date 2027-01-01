// Static check of mods/ts3fixes/src: no MethodInfo.Invoke with a target on a method ts3fixes swaps (Fixes.Patch).
// Mono's InternalInvoke checks the target against the swapped-in hook class and throws "TargetException: Unable to invoke
// an invalid target" (RefTable.cs; repros bp-eafixes-check prefdup and bp-deadrefs-check aging, 2026-10-30). Call such a
// method compiled, or through Delegate.CreateDelegate(type, target, method) (EaFixes.cs PrefRemoveFn).
// Matched by method name, whatever the lookup type: an interface MethodInfo (IAlarmOption.PerformAlarm) dispatches to the
// swapped class method too (OverwatchSpread.cs sOwPerform). Scope: MethodInfos looked up as `<expr>.GetMethod("M"` or
// through the B12M(type, "M", ...) helper (Batch590Logic.cs; v0.3.2's harvestextras reset was Batch593 sHeJournal, a
// B12M lookup) and invoked by the same variable name; Invoke(null, ...) passes. A lookup line marked `// swapinvoke-ok: <why>`
// (reviewed: the swapped method of that name is on an unrelated type) passes.
//   node tools/selftest/swapinvoke/run.ts
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

export function findSwapInvokes(files: Record<string, string>): string[] {
  const all = Object.values(files).join('\n');
  const patched = new Set<string>();
  for (const m of all.matchAll(/Patch\(\s*[^,"()]+(?:\([^()]*\))?,\s*"(\w+)"/g)) patched.add(m[1]);
  // a helper around Patch that takes a name first: SorPatch("lock list", typeof(CommonDoor), "SetHouseholdCallback", ...)
  for (const m of all.matchAll(/Patch\(\s*"[^"\n]*",(?:[^;"()]|\((?:[^()]|\([^()]*\))*\))+,\s*"(\w+)"/g)) patched.add(m[1]);
  const hits: string[] = [];
  for (const [name, text] of Object.entries(files)) {
    for (const m of text.matchAll(/(\w+)\s*=\s*(?:[^;=]|==)*?(?:\.GetMethod\(|\bB12M\([^,;]+,\s*)"(\w+)"/g)) {
      if (!patched.has(m[2])) continue;
      const end = text.indexOf('\n', m.index! + m[0].length);   // a reviewed lookup on a type the patch cannot reach: // swapinvoke-ok: <why> on that line
      if (text.slice(m.index!, end < 0 ? undefined : end).includes("swapinvoke-ok")) continue;
      const call = new RegExp(`\\b${m[1]}\\.Invoke\\((?!\\s*null\\b)`, 'g');
      for (const c of text.matchAll(call))
        hits.push(`${name}:${text.slice(0, c.index).split('\n').length}: ${m[1]}.Invoke on swapped ${m[2]}`);
    }
  }
  return hits;
}

// fixture: swapped method invoked with a target (hit), through an interface lookup (hit), with null (ok), unswapped (ok)
const fx = findSwapInvokes({
  'A.cs': 'Patch(typeof(Svc), "Remove", typeof(H), "RemoveHook", "RemoveOrig");\nPatch(typeof(Svc), "Stat", typeof(H), "S", "SO");\n'
    + 'Patch(alarmBase, "Perform", Type.EmptyTypes, typeof(H), "PH", "PO");',
  'B.cs': 'MethodInfo r = typeof(Svc).GetMethod("Remove", f);\nr.Invoke(s, args);\nMethodInfo t = typeof(Svc).GetMethod("Stat");\n'
    + 't.Invoke(null, args);\nMethodInfo u = typeof(Svc).GetMethod("Other"); u.Invoke(s, null);\n'
    + 'sP = alarm == null ? null : alarm.GetMethod("Perform", Type.EmptyTypes);\nelse sP.Invoke(option, null);',
  'C.cs': 'static readonly MethodInfo sJ = B12M(typeof(Svc), "Remove", typeof(int));\nsJ.Invoke(p, args);\n'
    + 'static readonly MethodInfo sK = B12M(typeof(Svc), "Other");\nsK.Invoke(p, null);',
});
const ok = fx.length === 3 && fx[0].startsWith('B.cs:2:') && fx[1].startsWith('B.cs:7:') && fx[2].startsWith('C.cs:2:');
console.assert(ok, 'fixture: ' + JSON.stringify(fx));
if (!ok) process.exit(1);

// fixture: swapped through a helper whose first argument is a name (hit)
const fh = findSwapInvokes({
  'E.cs': 'XyPatch("row", f == null ? null : typeof(Door), "Listen", null, typeof(H), "LH", "LO");\nXyPatch("two", Xy(typeof(Bed), null, "Sell"), "Test", null, typeof(H), "TH", "TO");',
  'F.cs': 'MethodInfo w = typeof(Door).GetMethod("Listen", f);\nw.Invoke(door, null);\nMethodInfo x = t.GetMethod("Test");\nx.Invoke(d, a);\nMethodInfo y = t.GetMethod("Sell");\ny.Invoke(d, a);',
});
const okH = fh.length === 2 && fh[0].startsWith('F.cs:2:') && fh[1].startsWith('F.cs:4:');
console.assert(okH, 'helper fixture: ' + JSON.stringify(fh));
if (!okH) process.exit(1);

const SRC = resolve(import.meta.dirname, '..', '..', '..', 'mods', 'ts3fixes', 'src');
const files: Record<string, string> = {};
for (const f of readdirSync(SRC)) if (f.endsWith('.cs')) files[f] = readFileSync(join(SRC, f), 'utf8');
const hits = findSwapInvokes(files);
for (const h of hits) console.log('FAIL ' + h);
if (hits.length) process.exit(1);
console.log(`swapinvoke ok: ${Object.keys(files).length} files, no reflection call on a swapped method`);
