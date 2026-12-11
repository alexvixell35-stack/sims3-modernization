// Offline self-check of the groupwaitbound rules (mods/ts3fixes/src/GroupWaitCore.cs, docs/602), with hand mutants:
// each mutant changes one rule in a copy of the core and the test must then fail.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/groupwait/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'GroupWaitTest.cs');
const core = join(ROOT, 'mods', 'ts3fixes', 'src', 'GroupWaitCore.cs');
const exe = join(out, 'groupwait-test.exe');
const build = (src: string, to: string) => execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${to}`, test, src], { stdio: 'inherit' });
build(core, exe);
execFileSync(exe, [], { stdio: 'inherit' });

const MUTANTS: [string, string, string][] = [
  ['drop without grace', 'return now - goneSince >= grace;', 'return true;'],
  ['drop grace off by one', 'return now - goneSince >= grace;', 'return now - goneSince >= grace - 1;'],
  ['drop clock not reset', 'if (!gone) { goneSince = -1; return false; }', 'if (!gone) { return false; }'],
  ['drop a live follower', 'if (!gone) { goneSince = -1; return false; }', 'if (!gone) { goneSince = -1; return now > 50000; }'],
  ['held without grace', 'return now - from >= grace;', 'return true;'],
  ['held grace off by one', 'return now - from >= grace;', 'return now - from >= grace - 1;'],
  ['held clock not reset', 'if (!cond) { from = -1; return false; }', 'if (!cond) { return false; }'],
  ['held never', 'return now - from >= grace;', 'return false;'],
  ['mummy multiplier ignored', 'return slow ? minutes * mult : minutes;', 'return minutes;'],
  ['multiplier always', 'return slow ? minutes * mult : minutes;', 'return minutes * mult;'],
  ['ends a stopped situation', 'if (!running) return kDone;', ''],
  ['no slack', 'sinceStamp >= eaTimeout + slack', 'sinceStamp >= eaTimeout'],
  ['slack off by one', 'sinceStamp >= eaTimeout + slack', 'sinceStamp > eaTimeout + slack'],
  ['overdue with unknown EA limit', 'if (eaTimeout > 0 && sinceStamp', 'if (sinceStamp'],
  ['never overdue', 'return kOverdue;', 'return kWait;'],
  ['cap from zero not first seen', 'now - firstSeen >= cap', 'now >= cap'],
  ['cap off by one', 'now - firstSeen >= cap', 'now - firstSeen > cap'],
  ['cap 0 ends at once', 'if (cap > 0 && now', 'if (now'],
  ['cap before overdue', 'return kOverdue;\n            if (cap > 0 && now - firstSeen >= cap) return kCap;', 'return kOverdue;'],
  ['clear while queued', 'if (left <= 0 || inQueues > 0) { since = -1; return false; }', 'if (left <= 0) { since = -1; return false; }'],
  ['clear a zero count', 'if (left <= 0 || inQueues > 0) { since = -1; return false; }', 'if (inQueues > 0) { since = -1; return false; }'],
  ['clear clock not reset', 'if (left <= 0 || inQueues > 0) { since = -1; return false; }', 'if (left <= 0 || inQueues > 0) { return false; }'],
  ['clear without grace', 'return now - since >= grace;', 'return true;'],
  ['clear grace off by one', 'return now - since >= grace;', 'return now - since > grace;'],
  ['player group on the base switch', 'return playerInGroup ? (on && hhOn) : on;', 'return on;'],
  ['hh without the base', 'return playerInGroup ? (on && hhOn) : on;', 'return playerInGroup ? hhOn : on;'],
  ['hh alone covers NPC groups', 'return playerInGroup ? (on && hhOn) : on;', 'return playerInGroup ? (on && hhOn) : (on || hhOn);'],
  ['scope inverted', 'return playerInGroup ? (on && hhOn) : on;', 'return playerInGroup ? on : (on && hhOn);'],
];
const text = readFileSync(core, 'utf8').replace(/\r\n/g, '\n');
let killed = 0;
for (const [name, from, to] of MUTANTS) {
  if (!text.includes(from)) { console.error(`mutant '${name}': source text not found`); process.exit(1); }
  const src = join(out, 'groupwait-mutant.cs'), mexe = join(out, 'groupwait-mutant.exe');
  writeFileSync(src, text.replace(from, to));
  build(src, mexe);
  let failed = false;
  try { execFileSync(mexe, [], { stdio: 'pipe' }); } catch { failed = true; }
  if (!failed) { console.error(`mutant '${name}' SURVIVED`); process.exit(1); }
  killed++;
}
console.log(`groupwait selftest: ${killed} mutants killed`);
