// Offline self-check of the docs/888 rules (mods/ts3fixes/src/ExitClipCore.cs with HhSharedCore) with a
// mutation review: each hand mutant of the decision code must make the check fail.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/exitclip/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'exitclip');
mkdirSync(out, { recursive: true });
const cores = ['ExitClipCore.cs', 'HhSharedCore.cs'];

function build(mutate?: { from: string; to: string }): number {
  const files = [join(import.meta.dirname, 'ExitClipTest.cs')];
  for (const c of cores) {
    let text = readFileSync(join(SRC, c), 'utf8');
    if (mutate && c === 'ExitClipCore.cs') {
      if (!text.includes(mutate.from)) throw new Error(`mutant source not found: ${mutate.from}`);
      text = text.replace(mutate.from, mutate.to);
    }
    const p = join(out, (mutate ? 'm-' : '') + c);
    writeFileSync(p, text);
    files.push(p);
  }
  const exe = join(out, `exitclip${mutate ? '-mutant' : ''}.exe`);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, ...files], { stdio: 'pipe' });
  try { execFileSync(exe, [], { stdio: mutate ? 'pipe' : 'inherit' }); return 0; } catch { return 1; }
}

let bad = build() === 0 ? 0 : 1;
const mutants: { from: string; to: string; what: string }[] = [
  { from: 'return site == kSiteShower || site == kSiteSpace; }', to: 'return site == kSiteShower || site == kSiteSpace || site == kSiteBed; }', what: 'WaitSite: a bed polled as a wait site' },
  { from: 'return site == kSiteBed || site == kSiteRocker; }', to: 'return site == kSiteBed || site == kSiteRocker || site == kSiteShower; }', what: 'PushSite: a shower taken as a push site' },
  { from: 'return hasSim && usesObject && checkForSims && !ignoresObject && plainOptions && !exitSlotFlag;', to: 'return hasSim && checkForSims && !ignoresObject && plainOptions && !exitSlotFlag;', what: 'ExitTest: a Sim not using the object (a walker asking about the slot)' },
  { from: 'return hasSim && usesObject && checkForSims && !ignoresObject && plainOptions && !exitSlotFlag;', to: 'return hasSim && usesObject && !ignoresObject && plainOptions && !exitSlotFlag;', what: 'ExitTest: a test that does not count Sims' },
  { from: 'return hasSim && usesObject && checkForSims && !ignoresObject && plainOptions && !exitSlotFlag;', to: 'return hasSim && usesObject && checkForSims && plainOptions && !exitSlotFlag;', what: 'ExitTest: a test with an ignored object' },
  { from: 'return hasSim && usesObject && checkForSims && !ignoresObject && plainOptions && !exitSlotFlag;', to: 'return hasSim && usesObject && checkForSims && !ignoresObject && !exitSlotFlag;', what: 'ExitTest: route options' },
  { from: 'return hasSim && usesObject && checkForSims && !ignoresObject && plainOptions && !exitSlotFlag;', to: 'return hasSim && usesObject && checkForSims && !ignoresObject && plainOptions;', what: 'ExitTest: exit-slot tests' },
  { from: 'return scope == HhSharedCore.kGo; }', to: 'return scope == HhSharedCore.kGo || scope == HhSharedCore.kExempt; }', what: 'Acts: household without the hh switch' },
  { from: 'return scope == HhSharedCore.kGo; }', to: 'return scope != HhSharedCore.kNone; }', what: 'Acts: switch off' },
  { from: 'return blockedBySimOnly && blockers > 0 && small == 0 && !pairOwned;', to: 'return blockers > 0 && small == 0 && !pairOwned;', what: 'Clippable: an object or a wall clipped' },
  { from: 'return blockedBySimOnly && blockers > 0 && small == 0 && !pairOwned;', to: 'return blockedBySimOnly && small == 0 && !pairOwned;', what: 'Clippable: nobody found' },
  { from: 'return blockedBySimOnly && blockers > 0 && small == 0 && !pairOwned;', to: 'return blockedBySimOnly && blockers > 0 && !pairOwned;', what: 'Clippable: a toddler stood on' },
  { from: 'return blockedBySimOnly && blockers > 0 && small == 0 && !pairOwned;', to: 'return blockedBySimOnly && blockers > 0 && small == 0;', what: 'Clippable: a showertogether pair taken over' },
  { from: 'if (!acts || !clippable) return kKeep;\n            if (elapsedMs', to: 'if (!clippable) return kKeep;\n            if (elapsedMs', what: 'WaitStep: out of scope acts' },
  { from: 'if (!acts || !clippable) return kKeep;\n            if (elapsedMs', to: 'if (!acts) return kKeep;\n            if (elapsedMs', what: 'WaitStep: not clippable acts' },
  { from: 'if (elapsedMs >= graceMs) return kClip;', to: 'if (elapsedMs >= 0) return kClip;', what: 'WaitStep: no grace' },
  { from: 'if (elapsedMs >= graceMs) return kClip;', to: 'if (elapsedMs > graceMs) return kClip;', what: 'WaitStep: grace edge' },
  { from: 'if (elapsedMs >= graceMs) return kClip;', to: 'if (elapsedMs >= 2500) return kClip;', what: 'WaitStep: the NPC grace (npcclipgrace) ignored' },
  { from: 'return sinceRepushMs >= kRepushMs ? kRepush : kWait;', to: 'return kWait;', what: 'WaitStep: EA push never made again' },
  { from: 'return sinceRepushMs >= kRepushMs ? kRepush : kWait;', to: 'return kRepush;', what: 'WaitStep: push on every poll' },
  { from: 'if (gapMs < 0 || gapMs > kGapResetMs) return 0;', to: 'if (gapMs < 0) return 0;', what: 'Elapsed: a pause counts as waited time' },
  { from: 'if (gapMs < 0 || gapMs > kGapResetMs) return 0;', to: 'if (gapMs > kGapResetMs) return 0;', what: 'Elapsed: tick wrap' },
  { from: 'if (gapMs < 0 || gapMs > kGapResetMs) return 0;', to: 'if (gapMs < 0 || gapMs >= kGapResetMs) return 0;', what: 'Elapsed: gap edge' },
  { from: 'if (clear) return kKeep;\n            if (!bySimOnly', to: 'if (!bySimOnly', what: 'PushStart: a grace with nothing in the way' },
  { from: 'if (!bySimOnly || small > 0 || otherSideFree) return kKeep;', to: 'if (!bySimOnly || small > 0) return kKeep;', what: 'PushStart: EA other bed side skipped' },
  { from: 'if (!bySimOnly || small > 0 || otherSideFree) return kKeep;', to: 'if (small > 0 || otherSideFree) return kKeep;', what: 'PushStart: object' },
  { from: 'if (!bySimOnly || small > 0 || otherSideFree) return kKeep;', to: 'if (!bySimOnly || otherSideFree) return kKeep;', what: 'PushStart: child' },
  { from: 'if (!inside || !acts) return 0;', to: 'if (!acts) return 0;', what: 'PushMode: a Sim not in the object' },
  { from: 'if (!inside || !acts) return 0;', to: 'if (!inside) return 0;', what: 'PushMode: out of scope loses EA wait' },
  { from: 'return waitOn && exitFootprint && !pairOwned ? 1 : 0;', to: 'return exitFootprint && !pairOwned ? 1 : 0;', what: 'PushMode: wait switch off' },
  { from: 'return waitOn && exitFootprint && !pairOwned ? 1 : 0;', to: 'return waitOn && !pairOwned ? 1 : 0;', what: 'PushMode: another footprint of the shower' },
  { from: 'return waitOn && exitFootprint && !pairOwned ? 1 : 0;', to: 'return waitOn && exitFootprint ? 1 : 0;', what: 'PushMode: pair' },
  { from: 'return pushOn && !hasExitReason ? 2 : 0;', to: 'return !hasExitReason ? 2 : 0;', what: 'PushMode: push switch off' },
  { from: 'return pushOn && !hasExitReason ? 2 : 0;', to: 'return pushOn ? 2 : 0;', what: 'PushMode: cancelled leaver' },
  { from: 'if (cancelled) return kKeep;', to: '', what: 'PushEnd: a cancelled leaver let out' },
  { from: 'if (nowClear) return kRepush;', to: '', what: 'PushEnd: a cleared slot clipped' },
  { from: 'return clippable ? kClip : kKeep;', to: 'return kClip;', what: 'PushEnd: clip whatever is there' },
  { from: 'return sameObject && sameSlot && ageMs >= 0 && ageMs <= kGrantMs; }', to: 'return sameSlot && ageMs >= 0 && ageMs <= kGrantMs; }', what: 'GrantLive: another object' },
  { from: 'return sameObject && sameSlot && ageMs >= 0 && ageMs <= kGrantMs; }', to: 'return sameObject && ageMs >= 0 && ageMs <= kGrantMs; }', what: 'GrantLive: another slot' },
  { from: 'return sameObject && sameSlot && ageMs >= 0 && ageMs <= kGrantMs; }', to: 'return sameObject && sameSlot && ageMs >= 0; }', what: 'GrantLive: never stale' },
  { from: 'return sameObject && sameSlot && ageMs >= 0 && ageMs <= kGrantMs; }', to: 'return sameObject && sameSlot && ageMs <= kGrantMs; }', what: 'GrantLive: tick wrap' },
  { from: 'return hasBlocker && queuedAfterThis == 0; }', to: 'return hasBlocker; }', what: 'StepOff: a queued order pushed back' },
  { from: 'return hasBlocker && queuedAfterThis == 0; }', to: 'return queuedAfterThis == 0; }', what: 'StepOff: no blocker' },
];
let killed = 0;
for (const m of mutants) {
  const survived = build(m) === 0;
  if (survived) { bad++; console.log(`SURVIVED: ${m.what}`); } else killed++;
}
console.log(`exitclip mutations killed ${killed}/${mutants.length}`);
process.exit(bad === 0 ? 0 : 1);
