// Offline self-check of moneytreejournal (docs/2223): the game-independent rule (mods/ts3fixes/src/MoneyTreeJournalCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/moneytreejournal/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'MoneyTreeJournalTest.cs');
const core = 'MoneyTreeJournalCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'moneytreejournal-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('MoneyTreeJournal.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kMoneyTreeJournal = true;')) fail('kMoneyTreeJournal must exist, default on');
if (!fixes.includes('case "moneytreejournal": return Instantiator.kMoneyTreeJournal;')) fail('moneytreejournal not wired');
if (!fixes.includes('ApplyMoneyTreeJournal();')) fail('ApplyMoneyTreeJournal must be called (from ApplyTuned)');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyMoneyTreeJournal();')) fail('the install must sit in ApplyTuned (tunings read)');
const apply = glue.slice(glue.indexOf('static void ApplyMoneyTreeJournal()'), glue.indexOf('static void MtjFix('));
if (!apply.includes('if (!Instantiator.kMoneyTreeJournal) return;')) fail('installed only when on at load');
const hook = glue.slice(glue.indexOf('public List<ObjectPicker.TabInfo> TabsHook()'), glue.indexOf('public List<ObjectPicker.TabInfo> TabsOrig()'));
if (!hook.includes('List<ObjectPicker.TabInfo> tabs = TabsOrig();')) fail('EA getter must run first');
if (!hook.includes('MtjFix((Gardening)(object)this, tabs, ShortcutOn("moneytreejournal"))')) fail('runtime switch must gate the change (off: would-fix count only)');
if (!/catch \(Exception\)\s*\{[^}]*kMtjErrors/.test(hook)) fail('an exception must leave EA\'s list');
const fix = glue.slice(glue.indexOf('static void MtjFix('), glue.indexOf('public class MtjHook'));
if (!fix.includes('if (rows.Count != MoneyTreeJournalCore.Rows(hasDef))')) fail('row count must match EA\'s before a row is touched');
if (!fix.includes('if (!MoneyTreeJournalCore.Needed(def.Name))')) fail('an English row stays as EA built it');
if (!fix.includes('EAText.GetMoneyString(value)') || !fix.includes('c.SortValue = value;')) fail('EA\'s money column and sort value');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kMoneyTreeJournal value="True" />')) fail('build-fixes.ts: must ship True');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ['translated name test kept', 'return shownName != kMoneyTree;', 'return false;'],
  ['rows without a definition counted', 'if (!hasDef[i]) continue;', ''],
  ['row off by one', 'if (keys[i] == kMoneyTree) return row;', 'if (keys[i] == kMoneyTree) return row + 1;'],
  ['list length unchecked', 'if (keys == null || hasDef == null || keys.Count != hasDef.Count) return -1;', 'if (keys == null || hasDef == null) return -1;'],
  ['case-insensitive', 'if (keys[i] == kMoneyTree) return row;', 'if (string.Equals(keys[i], kMoneyTree, System.StringComparison.OrdinalIgnoreCase)) return row;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const t = text.replace(/\r\n/g, '\n');
  if (!t.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'MoneyTreeJournalCore.mut.cs');
  writeFileSync(m, t.replace(from, to), 'utf8');
  const mexe = join(out, 'moneytreejournal-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
