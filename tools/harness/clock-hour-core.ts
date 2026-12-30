// The stepping rules of clock_hour (mods/ts3agent/src/plugin/ClockHourCore.cs, the code the game runs), offline.
//   node tools/harness/clock-hour-core.ts --self-check   (tools/selftest/clockhour/ClockHourTest.cs)
import { execFileSync, CSC } from '../selftest/csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

// mutant: ["self-check flag refused", "!== '--self-check'", "=== '--self-check'"]
const ROOT = resolve(import.meta.dirname, '..', '..');
if (process.argv[2] !== '--self-check') { console.error('usage: clock-hour-core.ts --self-check'); process.exit(2); }
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'clockhour-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(ROOT, 'tools', 'selftest', 'clockhour', 'ClockHourTest.cs'), join(ROOT, 'mods', 'ts3agent', 'src', 'plugin', 'ClockHourCore.cs')], { windowsHide: true, stdio: 'inherit' });
execFileSync(exe, [], { windowsHide: true, stdio: 'inherit' });
