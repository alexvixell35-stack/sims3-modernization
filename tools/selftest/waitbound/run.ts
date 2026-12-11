// Offline self-check of the docs/889 rules (mods/ts3fixes/src/WaitBoundCore.cs with FlagWaitCore / PenWaitCore) with a
// mutation review: each hand mutant of the decision code must make the check fail.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/waitbound/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'waitbound');
mkdirSync(out, { recursive: true });
const cores = ['WaitBoundCore.cs', 'FlagWaitCore.cs', 'PenWaitCore.cs'];

function build(mutate?: { from: string; to: string }): number {
  const files = [join(import.meta.dirname, 'WaitBoundTest.cs')];
  for (const c of cores) {
    let text = readFileSync(join(SRC, c), 'utf8');
    if (mutate && c === 'WaitBoundCore.cs') {
      if (!text.includes(mutate.from)) throw new Error(`mutant source not found: ${mutate.from}`);
      text = text.replace(mutate.from, mutate.to);
    }
    const p = join(out, (mutate ? 'm-' : '') + c);
    writeFileSync(p, text);
    files.push(p);
  }
  const exe = join(out, `waitbound${mutate ? '-mutant' : ''}.exe`);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, ...files], { stdio: 'pipe' });
  try { execFileSync(exe, [], { stdio: mutate ? 'pipe' : 'inherit' }); return 0; } catch { return 1; }
}

let bad = build() === 0 ? 0 : 1;
const mutants: { from: string; to: string; what: string }[] = [
  { from: 'return st == kSweetRequested || st == kSweetPlaying || st == kPendingExit; }', to: 'return st == kPendingExit; }', what: 'LeaveHeld: sweet-move wait not watched' },
  { from: 'if (st == kPendingExit) return kExited;', to: 'if (st == kPendingExit) return kPlaying;', what: 'LeaveWrite: PendingExit gets Playing' },
  { from: 'if (st == kSweetRequested || st == kSweetPlaying) return kPlaying;', to: 'if (st == kSweetRequested || st == kSweetPlaying) return kExited;', what: 'LeaveWrite: sweet move skips to Exited' },
  { from: 'return st == kReadyToPlay && listed > 1; }', to: 'return st == kReadyToPlay; }', what: 'JoinHeld: lone joiner counted (EA ends it)' },
  { from: 'return st == kPlaying || st == kSweetRequested || st == kSweetPlaying || st == kPendingExit; }', to: 'return st == kPlaying || st == kSweetRequested || st == kSweetPlaying || st == kPendingExit || st == kReadyToPlay; }', what: 'PlayLoopState: a waiting joiner counted as driving' },
  { from: 'return st == kPlaying || st == kSweetRequested || st == kSweetPlaying || st == kPendingExit; }', to: 'return st == kPlaying; }', what: 'PlayLoopState: a leaving first jammer no longer drives' },
  { from: 'if (leaving) return false;', to: '', what: 'Ghost: a registered leaver dropped' },
  { from: 'if (!simLive) return true;', to: 'if (!simLive) return false;', what: 'Ghost: destroyed Sim kept' },
  { from: 'if (st == kRouting || st == kWarmingUp || st == kRequestIdle || st == kUndefined) return false;', to: '', what: 'Ghost: gig set-up entries dropped' },
  { from: 'if (!runsOnInstrument) return true;', to: 'if (!runsOnInstrument) return false;', what: 'Ghost: reset Sim kept' },
  { from: 'if (LeaveHeld(st)) return false;', to: '', what: 'Ghost: resumed leaver dropped' },
  { from: 'return !instrumentPointsHere;', to: 'return false;', what: 'Ghost: other-jam entry kept' },
  { from: 'return !firstGhost && PlayLoopState(firstState); }', to: 'return PlayLoopState(firstState); }', what: 'Drives: ghost counted as driving' },
  { from: 'if (!selfFirst && firstGhost) return kActDropFirst;\n            return kActWrite;', to: 'return kActWrite;', what: 'LeaveAct: writes the leaver instead of dropping the dead entry' },
  { from: 'if (!selfFirst && firstGhost) return kActDropFirst;\n            if (selfFirst', to: 'if (selfFirst', what: 'JoinAct: dead entry left' },
  { from: 'if (selfFirst || verdict == FlagWaitCore.kCap) return kActSetPlaying;', to: 'return kActSetPlaying;', what: 'JoinAct: every joiner set playing' },
  { from: 'if (selfFirst || verdict == FlagWaitCore.kCap) return kActSetPlaying;', to: 'if (selfFirst) return kActSetPlaying;', what: 'JoinAct: no cap exit' },
  { from: 'return found && beingPutOut && !outfitReady; }', to: 'return found && !outfitReady; }', what: 'ExtinguishHeld: before BeingPutOut' },
  { from: 'return eaExtinguishMinutes + marginMinutes;', to: 'return marginMinutes;', what: 'ExtinguishCap: EA time dropped' },
  { from: 'return now < lastPass || now - lastPass > limitTicks; }', to: 'return now - lastPass > limitTicks; }', what: 'WatcherDead: clock going back missed' },
  { from: 'return now < lastPass || now - lastPass > limitTicks; }', to: 'return now < lastPass || now - lastPass >= 0; }', what: 'WatcherDead: always dead (two watchers)' },
  { from: 'return minutes >= 1f ? minutes : 1f; }', to: 'return minutes; }', what: 'JamCap: unguarded' },
];
let killed = 0;
for (const m of mutants) {
  const survived = build(m) === 0;
  if (survived) { bad++; console.log(`SURVIVED: ${m.what}`); } else killed++;
}
console.log(`waitbound mutations killed ${killed}/${mutants.length}`);
process.exit(bad === 0 ? 0 : 1);
