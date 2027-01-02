// Offline self-check of the game-independent part of autonomyfailcooldown (mods/ts3fixes/src/AutonomyFailCooldownCore.cs).
// Windows (.NET Framework csc).
//   node tools/selftest/autonomyfailcooldown/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');

// Source guard: autonomyfailcooldownimm off leaves NPCs as before 2026-12-05. In AutonomyFailCooldown.cs the immediate-offer
// rule has one entry, AfcRow.ImmGate with the switch as its NPC argument (the C# test checks the gate's table), and the
// rule's other code is the `if (imm != null)` block below it: no `imm`, FollowUpEnd or AfcImmOffer anywhere else.
{
  const code = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'AutonomyFailCooldown.cs'), 'utf8').split(/\r?\n/).map(l => l.replace(/\/\/.*$/, '').trimEnd());
  const decl = code.findIndex(l => l.includes('AfcPusher imm = AfcRow.ImmGate(i.Autonomous, i.Hidden, ShortcutOn("autonomyfailcooldownimm")) ? AfcImmOffer(i.InteractionDefinition, a) : null;'));
  const close = code.findIndex((l, n) => n > decl + 1 && l === '                }');
  const stray = code.map((l, n) => ({ l, n })).filter(x => (x.n < decl || x.n > close)
    && (/\bimm\b/.test(x.l) || x.l.includes('FollowUpEnd(') || x.l.includes('AfcImmOffer(') && !x.l.includes('static AfcPusher AfcImmOffer(')));
  if (decl < 0 || close < 0 || code[decl + 1].trim() !== 'if (imm != null)' || stray.length > 0) {
    console.error('autonomyfailcooldown source guard FAILED: the immediate-offer rule must be entered only through AfcRow.ImmGate'
      + stray.map(x => `\n  line ${x.n + 1}: ${x.l.trim()}`).join(''));
    process.exit(1);
  }
}
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'autonomyfailcooldown-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'AutonomyFailCooldownTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'AutonomyFailCooldownCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CoolFreeCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
// coolfree (CoolFree.cs, docs/12806): asked only where an offer is about to be refused; the obstacle is noted before the plan result; the block's note is taken at its start
const src = (name: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', name), 'utf8').replace(/\r/g, '');
if (!/if \(!cool\) return false;\n\s*if \(CfrFree\(/.test(src('AutonomyFailCooldown.cs')) || !/if \(!one && !all\) return;\n\s*CfrStart\(/.test(src('AutonomyFailCooldown.cs'))
  || !/if \(!ok\) CfrPlan\(sim, res\);.*\n\s*AfcPlan\(/.test(src('RouteFailLog.cs'))) throw new Error('coolfree: not wired into autonomyfailcooldown');
// a block made before the build/buy sync would be thrown away; the sights hold orders of the old world; the version of the door list alone is no reason (a shower counts it up)
if (!/CfrSync\(\);.*\n\s*List<AfcRow> rows = null;\n\s*if \(!sAfcRows/.test(src('AutonomyFailCooldown.cs')) || !/void AfcClear\(\) \{.*sCfrSight\.Clear\(\);/.test(src('AutonomyFailCooldown.cs'))
  || !/if \(version != n\.Seen\).*\n\s*\{\n\s*doors = CfrDoors\(l\);/.test(src('CoolFree.cs'))) throw new Error('coolfree: sync, clear or door comparison missing');
