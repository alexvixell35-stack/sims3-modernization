// Offline self-check of the game-independent part of autonomyfailcooldown (mods/ts3fixes/src/AutonomyFailCooldownCore.cs).
// Windows (.NET Framework csc).
//   node tools/selftest/autonomyfailcooldown/run.ts
import { execFileSync } from 'node:child_process';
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
const CSC = 'C:/Windows/Microsoft.NET/Framework/v4.0.30319/csc.exe';
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'autonomyfailcooldown-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'AutonomyFailCooldownTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'AutonomyFailCooldownCore.cs')], { windowsHide: true, stdio: 'inherit' });
execFileSync(exe, [], { windowsHide: true, stdio: 'inherit' });
