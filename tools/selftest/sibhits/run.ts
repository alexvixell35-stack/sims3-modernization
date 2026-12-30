// Offline self-check of the sibling-hit decisions (mods/ts3fixes/src/SibHitsCore.cs, docs/967): household gate, TV disc
// listener drop, fryer target skip, lineswitchaio switch choice and tracking. Second part (sibhitssrc, docs/967 §6.1): the
// fertilitybuff hook as source text (SibHits.cs ShFbHook, ShFbListen, ShFbOffspring, the counter constants and records) with
// PlayerSims.cs IsPlayerSim / IsPlayerDesc / HouseholdExempt / HouseholdLift, run with the game stand-ins of SibHitsSrcTest.cs:
// buffstate on = AddOrig for every scope; buffstate off = EA's body for household, selected and unknown-scope Sims (HouseholdToo
// does not lift it), our per-Sim path for NPCs; the own-offspring removal; the after-load case.
// Mutants: marker lines at the end of SibHits.cs (their header gives the gate-check --run-mutants command with this check).
// Windows (.NET Framework csc); on Linux through csc-shim with TS3_CSC set.
//   node tools/selftest/sibhits/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { ROOT, SRC, read, block, line, sub } from '../src-extract.ts';

const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'sibhits-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SibHitsTest.cs'), join(SRC, 'SibHitsCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// sibhitssrc: the fertilitybuff hook from the source
const s = read('SibHits.cs'), ps = read('PlayerSims.cs');
let hook = block(s, /public class ShFbHook\b/, 'ShFbHook');
hook = sub(hook, /public void AddOrig\(BuffManager bm, BuffInstance bi, bool travelReaddition\) \{ \}/,
  'public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { EaAdd(bm); }', 'AddOrig');
const ds = read('DesimSave.cs');
const parts: string[] = [
  line(ds, /^[ \t]*static Household sDsDeselected;.*$/m, 'sDsDeselected'),
  line(ds, /^[ \t]*static Household DsActive\(\).*$/m, 'DsActive'),
  line(s, /^[ \t]*const int kShWsFreed = .*$/m, 'kShFb constants'),
  line(s, /^[ \t]*const int kShFbPlayerEa = .*$/m, 'kShFbPlayerEa'),
  line(s, /^[ \t]*static readonly Dictionary<ulong, bool> sFbRec = .*$/m, 'sFbRec'),
  line(s, /^[ \t]*static EventListener sFbListener;.*$/m, 'sFbListener'),
  line(s, /^[ \t]*static object sFbTracker;.*$/m, 'sFbTracker'),
  block(s, /static void ShFbListen\(\)/, 'ShFbListen'),
  block(s, /static ListenerAction ShFbOffspring\(Event e\)/, 'ShFbOffspring'),
  hook,
  block(ps, /public static bool IsPlayerSim\(Sim s\)/, 'IsPlayerSim'),
  block(ps, /public static bool HouseholdExempt\(Sim s\)/, 'HouseholdExempt'),
  block(ps, /public static bool HouseholdLift\(Sim s\)/, 'HouseholdLift'),
  block(ps, /public static bool IsPlayerDesc\(SimDescription d\)/, 'IsPlayerDesc'),
  block(ps, /static bool PlayerDescRead\(SimDescription d\)/, 'PlayerDescRead'),
];
const dir = join(out, 'sibhitssrc');
mkdirSync(dir, { recursive: true });
const extracted = join(dir, 'Extracted.cs');
writeFileSync(extracted, 'using System;\nusing System.Collections.Generic;\nnamespace Ts3Fixes\n{\npublic static partial class Fixes\n{\n' + parts.join('\n') + '}\n}\n');
const exe2 = join(dir, 'sibhitssrc-test.exe');
try {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', '/nowarn:169,414,649,219,168', `/out:${exe2}`,
    join(import.meta.dirname, 'SibHitsSrcTest.cs'), extracted, join(SRC, 'SibHitsCore.cs'), join(SRC, 'PlayerScopeCore.cs')], { stdio: 'inherit' });
} catch { console.log('sibhitssrc: COMPILE FAIL'); process.exit(1); }
try { execFileSync(exe2, [], { stdio: 'inherit' }); } catch { process.exit(1); }
