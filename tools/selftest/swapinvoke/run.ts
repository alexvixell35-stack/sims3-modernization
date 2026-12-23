// Static check of mods/ts3fixes/src: no MethodInfo.Invoke with a target on a method ts3fixes swaps (Fixes.Patch).
// Mono's InternalInvoke checks the target against the swapped-in hook class and throws "TargetException: Unable to invoke
// an invalid target" (RefTable.cs; repros bp-eafixes-check prefdup and bp-deadrefs-check aging, 2026-10-30). Call such a
// method compiled, or through Delegate.CreateDelegate(type, target, method) (EaFixes.cs PrefRemoveFn).
// Matched by method name, whatever the lookup type: an interface MethodInfo (IAlarmOption.PerformAlarm) dispatches to the
// swapped class method too (OverwatchSpread.cs sOwPerform). Scope: MethodInfos looked up as `<expr>.GetMethod("M"` or
// through the B12M(type, "M", ...) helper (Batch590Logic.cs; v0.3.2's harvestextras reset was Batch593 sHeJournal, a
// B12M lookup) and invoked by the same variable name; Invoke(null, ...) passes. Also the two forms without a variable
// (docs/12296): `GetMethod("M", ...).Invoke(target` in one expression (CloudedTomb.cs), and a helper that looks up the name in
// its string parameter and invokes it, called with "M" (CloudedSpecial.cs SpCall). A lookup line marked `// swapinvoke-ok: <why>`
// (reviewed: the swapped method of that name is on an unrelated type) passes.
//   node tools/selftest/swapinvoke/run.ts
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

// index of the bracket that closes the one at `open` (string literals skipped); -1 = none
function closing(text: string, open: number): number {
  let depth = 0;
  for (let i = open; i < text.length; i++) {
    const c = text[i];
    if (c === '"') { for (i++; i < text.length && text[i] !== '"'; i++) if (text[i] === '\\') i++; continue; }
    if (c === '(' || c === '{') depth++;
    else if ((c === ')' || c === '}') && --depth === 0) return i;
  }
  return -1;
}

const lineOf = (text: string, i: number) => text.slice(0, i).split('\n').length;
const reviewed = (text: string, i: number) => {   // `// swapinvoke-ok: <why>` on the line of text[i]
  const end = text.indexOf('\n', i);
  return text.slice(i, end < 0 ? undefined : end).includes('swapinvoke-ok');
};

// GetMethod("M", ...)[.MakeGenericMethod(...)].Invoke(target, ...) in one expression
function chainedInvokes(name: string, text: string, patched: Set<string>): string[] {
  const hits: string[] = [];
  for (const m of text.matchAll(/(?:\.GetMethod|\bB12M)\((?:[^,;()]*(?:\([^()]*\))?,\s*)?"(\w+)"/g)) {
    if (!patched.has(m[1]) || reviewed(text, m.index!)) continue;
    let end = closing(text, text.indexOf('(', m.index!));
    const generic = end < 0 ? null : /^\s*\.MakeGenericMethod\(/.exec(text.slice(end + 1, end + 200));
    if (generic) end = closing(text, end + generic[0].length);
    if (end >= 0 && /^\s*\.Invoke\((?!\s*null\b)/.test(text.slice(end + 1, end + 200)))
      hits.push(`${name}:${lineOf(text, m.index!)}: chained Invoke on swapped ${m[1]}`);
  }
  return hits;
}

// helpers with a string parameter that they look up by GetMethod and invoke with a target
function invokingHelpers(files: Record<string, string>): Set<string> {
  const helpers = new Set<string>();
  for (const text of Object.values(files))
    for (const m of text.matchAll(/\b(\w+)\(([^()]*\bstring (\w+)[^()]*)\)\s*(?:\/\/[^\n]*\s*)?\{/g)) {
      const open = m.index! + m[0].length - 1, body = text.slice(open, closing(text, open) + 1);
      for (const p of m[2].matchAll(/\bstring (\w+)/g))
        if (new RegExp(`\\.GetMethod\\(\\s*${p[1]}\\b`).test(body) && /\.Invoke\((?!\s*null\b)/.test(body)) helpers.add(m[1]);
    }
  return helpers;
}

function helperInvokes(name: string, text: string, patched: Set<string>, helpers: Set<string>): string[] {
  const hits: string[] = [];
  for (const h of helpers)
    for (const c of text.matchAll(new RegExp(`\\b${h}\\(`, 'g'))) {
      if (reviewed(text, c.index!)) continue;
      const args = text.slice(c.index!, closing(text, c.index! + h.length) + 1);
      for (const s of args.matchAll(/"(\w+)"/g))
        if (patched.has(s[1])) hits.push(`${name}:${lineOf(text, c.index!)}: ${h} invokes swapped ${s[1]}`);
    }
  return hits;
}

export function findSwapInvokes(files: Record<string, string>): string[] {
  const all = Object.values(files).join('\n');
  const patched = new Set<string>();
  for (const m of all.matchAll(/Patch\(\s*[^,"()]+(?:\([^()]*\))?,\s*"(\w+)"/g)) patched.add(m[1]);
  const hits: string[] = [], helpers = invokingHelpers(files);
  for (const [name, text] of Object.entries(files)) {
    hits.push(...chainedInvokes(name, text, patched), ...helperInvokes(name, text, patched, helpers));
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

// fixture: swapped method invoked with a target (hit), through an interface lookup (hit), with null (ok), unswapped (ok);
// chained (hit; generic hit; static, unswapped, reviewed and lookup-only ok); by helper (hit; unswapped and a Bind helper ok)
const fx = findSwapInvokes({
  'A.cs': 'Patch(typeof(Svc), "Remove", typeof(H), "RemoveHook", "RemoveOrig");\nPatch(typeof(Svc), "Stat", typeof(H), "S", "SO");\n'
    + 'Patch(alarmBase, "Perform", Type.EmptyTypes, typeof(H), "PH", "PO");',
  'B.cs': 'MethodInfo r = typeof(Svc).GetMethod("Remove", f);\nr.Invoke(s, args);\nMethodInfo t = typeof(Svc).GetMethod("Stat");\n'
    + 't.Invoke(null, args);\nMethodInfo u = typeof(Svc).GetMethod("Other"); u.Invoke(s, null);\n'
    + 'sP = alarm == null ? null : alarm.GetMethod("Perform", Type.EmptyTypes);\nelse sP.Invoke(option, null);',
  'C.cs': 'static readonly MethodInfo sJ = B12M(typeof(Svc), "Remove", typeof(int));\nsJ.Invoke(p, args);\n'
    + 'static readonly MethodInfo sK = B12M(typeof(Svc), "Other");\nsK.Invoke(p, null);',
  'D.cs': 'typeof(Svc).GetMethod("Remove", f, null, new Type[] { typeof(int) }, null).Invoke(s, args);\n'
    + 'typeof(Svc).GetMethod("Stat").Invoke(null, args);\ntypeof(Svc).GetMethod("Other", f).Invoke(s, null);\n'
    + 'typeof(List).GetMethod("Remove").Invoke(l, args);  // swapinvoke-ok: a list\nif (typeof(Svc).GetMethod("Remove") != null) u.Invoke(s, null);\n'
    + 'typeof(Svc).GetMethod("Remove", f).MakeGenericMethod(typeof(int)).Invoke(s, null);',
  'E.cs': 'static bool Call(object o, Type t, string name)\n{\n    MethodInfo m = t.GetMethod(name, f);\n    if (m == null) { Log("{"); return false; }\n    m.Invoke(o, null); return true;\n}\n'
    + 'static void Safe(object o, string step) { ((Fn)Bind(typeof(Fn), o, typeof(Svc).GetMethod(step, f)))(); }\n'
    + 'Call(p, typeof(Svc), "Remove");\nCall(p, typeof(Svc), "Other");\nSafe(p, "Remove");',
});
const ok = fx.length === 6 && fx[0].startsWith('B.cs:2:') && fx[1].startsWith('B.cs:7:') && fx[2].startsWith('C.cs:2:')
  && fx[3].startsWith('D.cs:1:') && fx[4].startsWith('D.cs:6:') && fx[5].startsWith('E.cs:8:');
console.assert(ok, 'fixture: ' + JSON.stringify(fx));
if (!ok) process.exit(1);

const SRC = resolve(import.meta.dirname, '..', '..', '..', 'mods', 'ts3fixes', 'src');
const files: Record<string, string> = {};
for (const f of readdirSync(SRC)) if (f.endsWith('.cs')) files[f] = readFileSync(join(SRC, f), 'utf8');
const hits = findSwapInvokes(files);
for (const h of hits) console.log('FAIL ' + h);
if (hits.length) process.exit(1);
console.log(`swapinvoke ok: ${Object.keys(files).length} files, no reflection call on a swapped method`);
