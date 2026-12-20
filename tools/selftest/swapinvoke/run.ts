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
  const hits: string[] = [];
  for (const [name, text] of Object.entries(files)) {
    for (const m of text.matchAll(/(\w+)\s*=\s*(?:[^;=]|==)*?(?:\.GetMethod\(|\bB12M\([^,;]+,\s*)"(\w+)"/g)) {
      if (!patched.has(m[2])) continue;
      const end = text.indexOf('\n', m.index! + m[0].length);   // a reviewed lookup on a type the patch cannot reach: // swapinvoke-ok: <why> on that line
      if (text.slice(m.index!, end < 0 ? undefined : end).includes("swapinvoke-ok")) continue;
      // every file: Fixes is one partial class, so a static MethodInfo looked up in one file is invoked from others
      // (AgeUpRecheck.cs invoked DeadRefs.cs's sCancelAging and threw TargetException at every call in game, soak 2026-12-19)
      const call = new RegExp(`\\b${m[1]}\\.Invoke\\((?!\\s*null\\b)`, 'g');
      // (static fields only, named sXxx by convention; a local such as m or destroy stays in its own file)
      for (const [cname, ctext] of (/^s[A-Z]/.test(m[1]) ? Object.entries(files) : [[name, text]]))
        for (const c of ctext.matchAll(call))
          hits.push(`${cname}:${ctext.slice(0, c.index).split('\n').length}: ${m[1]}.Invoke on swapped ${m[2]}`);
    }
  }
  return hits;
}

// fixture: swapped method invoked with a target (hit), through an interface lookup (hit), from another file (hit), with null (ok), unswapped (ok)
const fx = findSwapInvokes({
  'A.cs': 'Patch(typeof(Svc), "Remove", typeof(H), "RemoveHook", "RemoveOrig");\nPatch(typeof(Svc), "Stat", typeof(H), "S", "SO");\n'
    + 'Patch(alarmBase, "Perform", Type.EmptyTypes, typeof(H), "PH", "PO");',
  'B.cs': 'MethodInfo r = typeof(Svc).GetMethod("Remove", f);\nr.Invoke(s, args);\nMethodInfo t = typeof(Svc).GetMethod("Stat");\n'
    + 't.Invoke(null, args);\nMethodInfo u = typeof(Svc).GetMethod("Other"); u.Invoke(s, null);\n'
    + 'sP = alarm == null ? null : alarm.GetMethod("Perform", Type.EmptyTypes);\nelse sP.Invoke(option, null);',
  'C.cs': 'static readonly MethodInfo sJ = B12M(typeof(Svc), "Remove", typeof(int));\nsJ.Invoke(p, args);\n'
    + 'static readonly MethodInfo sK = B12M(typeof(Svc), "Other");\nsK.Invoke(p, null);\nstatic readonly MethodInfo sX = typeof(Svc).GetMethod("Remove");',
  'D.cs': 'void F() {\n  sX.Invoke(m, args);\n}',
});
const ok = fx.length === 4 && fx[0].startsWith('B.cs:2:') && fx[1].startsWith('B.cs:7:') && fx[2].startsWith('C.cs:2:') && fx[3].startsWith('D.cs:2:');
console.assert(ok, 'fixture: ' + JSON.stringify(fx));
if (!ok) process.exit(1);

const SRC = resolve(import.meta.dirname, '..', '..', '..', 'mods', 'ts3fixes', 'src');
const files: Record<string, string> = {};
for (const f of readdirSync(SRC)) if (f.endsWith('.cs')) files[f] = readFileSync(join(SRC, f), 'utf8');
const hits = findSwapInvokes(files);
for (const h of hits) console.log('FAIL ' + h);
if (hits.length) process.exit(1);
console.log(`swapinvoke ok: ${Object.keys(files).length} files, no reflection call on a swapped method`);
