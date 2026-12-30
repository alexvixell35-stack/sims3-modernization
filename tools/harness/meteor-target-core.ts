// The pure rules of the test-only meteor_lot command (mods/ts3agent/src/plugin/MeteorTargetCore.cs), offline, plus the package rule
// that meteor_lot is in no release file (docs/1036).
//   node tools/harness/meteor-target-core.ts --self-check   tools/selftest/meteortarget/MeteorTargetTest.cs, then the release-file check
import { execFileSync, CSC } from '../selftest/csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..');
if (process.argv[2] !== '--self-check') { console.error('usage: meteor-target-core.ts --self-check'); process.exit(2); }
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'meteortarget-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(ROOT, 'tools', 'selftest', 'meteortarget', 'MeteorTargetTest.cs'), join(ROOT, 'mods', 'ts3agent', 'src', 'plugin', 'MeteorTargetCore.cs')], { windowsHide: true, stdio: 'inherit' });
execFileSync(exe, [], { windowsHide: true, stdio: 'inherit' });

// meteor_lot lives only in the test agent, its doc, queues, repros and checks: never in ts3fixes, ts3native, release/ or a release tool
const files = execFileSync('git', ['grep', '-l', 'meteor_lot'], { cwd: ROOT, encoding: 'utf8', windowsHide: true }).split('\n').filter(Boolean);
const bad = files.filter((f) => /^(mods\/ts3fixes|mods\/ts3native|native|release|tools\/release)/.test(f) || /release-.*\.(ts|json)$/.test(f));
if (bad.length) { console.error('FAIL: meteor_lot in a release file: ' + bad.join(', ')); process.exit(1); }
console.log('meteor_lot release-file check ok (' + files.length + ' files mention it, none in a release path)');
