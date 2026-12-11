// Offline self-check of mods/ts3fixes/src/InvBuffSweepCore.cs with a mutation review: each hand mutant of the decision
// code must make the check fail. Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/invbuffsweep/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src', 'InvBuffSweepCore.cs');
const out = join(ROOT, 'build', 'selftest', 'invbuffsweep');
mkdirSync(out, { recursive: true });

function build(mutate?: { from: string; to: string }): number {
  let text = readFileSync(SRC, 'utf8');
  if (mutate) {
    if (!text.includes(mutate.from)) throw new Error(`mutant source not found: ${mutate.from}`);
    text = text.replace(mutate.from, mutate.to);
  }
  const p = join(out, (mutate ? 'm-' : '') + 'InvBuffSweepCore.cs');
  writeFileSync(p, text);
  const exe = join(out, `invbuffsweep${mutate ? '-mutant' : ''}.exe`);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'InvBuffSweepTest.cs'), p], { stdio: 'pipe' });
  try { execFileSync(exe, [], { stdio: mutate ? 'pipe' : 'inherit' }); return 0; } catch { return 1; }
}

let bad = build() === 0 ? 0 : 1;
const mutants: { from: string; to: string; what: string }[] = [
  { from: "if (live && !liveOurs) return kNone;", to: "", what: "Decide: other origin touched" },
  { from: "if (mode == kModeUnpause && !live) return kNone;", to: "", what: "Decide: DryingUp pending dropped (EA leaves it)" },
  { from: "bool held = live ? HoldsLive(mode, livePaused) : pending;", to: "bool held = live || pending;", what: "Decide: running buff touched" },
  { from: "bool held = live ? HoldsLive(mode, livePaused) : pending;", to: "bool held = live && HoldsLive(mode, livePaused);", what: "Decide: pending add never dropped" },
  { from: "if (present || near) return kKeep;", to: "if (present) return kKeep;", what: "Decide: near sunflower ignored" },
  { from: "if (present || near) return kKeep;", to: "if (near) return kKeep;", what: "Decide: item there ignored" },
  { from: "if (mode == kModeRemove || mode == kModeHeldRemove) return kDrop;", to: "if (mode == kModeHeldRemove) return kDrop;", what: "Decide: store buff unpaused instead of removed" },
  { from: "return live ? kUnpause : kDrop;", to: "return kDrop;", what: "Decide: live buff removed instead of unpaused" },
  { from: "return live ? kUnpause : kDrop;", to: "return kUnpause;", what: "Decide: pending add not dropped" },
  { from: "if (PerSource(mode)) return kNone;", to: "", what: "Decide: per-source rows decided whole" },
  { from: "if (!PerSource(mode) || !inInventory || !originOurs) return kNone;", to: "if (!PerSource(mode) || !originOurs) return kNone;", what: "DecideSource: broadcaster source released" },
  { from: "if (!PerSource(mode) || !inInventory || !originOurs) return kNone;", to: "if (!PerSource(mode) || !inInventory) return kNone;", what: "DecideSource: other origin released" },
  { from: "if (idPresent || unaccounted) return kKeep;", to: "if (idPresent) return kKeep;", what: "DecideSource: item under another id released" },
  { from: "if (idPresent || unaccounted) return kKeep;", to: "if (unaccounted) return kKeep;", what: "DecideSource: present object released" },
  { from: "return mode == kModeSrcRemove ? kDrop : kUnpause;", to: "return kUnpause;", what: "DecideSource: CozyFire unpaused instead of removed" },
  { from: "if (!on) return kScopeNone;", to: "", what: "Scope: hh acts without the base" },
  { from: "return livePaused || mode == kModeHeldRemove;", to: "return livePaused;", what: "HoldsLive: running Seeing Aces never removed" },
  { from: "return livePaused || mode == kModeHeldRemove;", to: "return true;", what: "HoldsLive: any running buff of a paused row touched" },
  { from: "if (mode == kModeRemove || mode == kModeHeldRemove) return kDrop;", to: "if (mode == kModeRemove) return kDrop;", what: "Decide: Seeing Aces unpaused instead of removed" },
  { from: "public const int kModeHeldRemove = 5;", to: "public const int kModeHeldRemove = 3;", what: "Decide: held-running mode collides with a per-source mode" },
  { from: "if (player) return hhOn ? kScopeGo : kScopeNone;", to: "", what: "Scope: household without hh" },
  { from: "if (player) return hhOn ? kScopeGo : kScopeNone;", to: "if (player) return kScopeNone;", what: "Scope: hh never acts" },
];
let killed = 0;
for (const m of mutants) {
  if (build(m) === 0) { bad = 1; console.log(`SURVIVED mutant: ${m.what}`); } else killed++;
}
console.log(`invbuffsweep: ${killed}/${mutants.length} mutants killed`);
process.exit(bad);
