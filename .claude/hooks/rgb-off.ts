// Lights off at SessionStart/SubagentStart: AWCC/alienfx-gui relight the keys; night runs are in a dark room. TS3_LIGHTS=on skips.
//   node .claude/hooks/rgb-off.ts --self-check      (decision only, never touches the lights)
import { strict as assert } from 'node:assert';
import { spawn } from 'node:child_process';
import { existsSync } from 'node:fs';
import { join } from 'node:path';

const turnOff = (platform: string, lights: string | undefined, installed: boolean) => platform === 'win32' && lights !== 'on' && installed;

if (process.argv.includes('--self-check')) {
  assert.equal(turnOff('win32', undefined, true), true, 'default: off');
  assert.equal(turnOff('win32', 'on', true), false, 'TS3_LIGHTS=on skips');
  assert.equal(turnOff('win32', undefined, false), false, 'no AlienFX Tools: nothing to start');
  assert.equal(turnOff('linux', undefined, true), false, 'Windows only');
  console.log('rgb-off self-check ok');
  process.exit(0);
}

const exe = join(process.env.LOCALAPPDATA ?? '', 'AlienFX Tools', 'alienfx-cli.exe');
try {
  if (turnOff(process.platform, process.env.TS3_LIGHTS, existsSync(exe))) {
    spawn(exe, ['lowlevel', 'setall=0,0,0', 'setdim=0'], { detached: true, stdio: 'ignore', windowsHide: true }).on('error', () => {}).unref();
  }
} catch { /* never fail a session */ }
process.exit(0);
