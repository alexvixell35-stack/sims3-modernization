// Sweep of every household / selected-Sim / unknown-scope check in the clouding, far-Sim, unload-desim and trip shells
// (mods/ts3fixes/src: Clouded*, FarSim*, UnloadDesim*, DesimRefs, EventCrowd, Liveness, *Trip*; *Core.cs and FarSimModel.cs are pure and tested by their own
// selftests). A site = a code line (string literals and // comments stripped) that names a scope predicate or tests a
// household / selected / exempt / player fact in a condition. Used by run.ts (every site must be in sites.json) and by hand:
//   node tools/selftest/householdexempt/sweep.ts            prints file:line: text of every site
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

export const SRC = join(resolve(import.meta.dirname, '..', '..', '..'), 'mods', 'ts3fixes', 'src');
export const FILES = /^(Clouded|FarSim|UnloadDesim|DesimReturn|DesimRefs|EventCrowd|Liveness)\w*\.cs$|^\w*Trip\w*\.cs$/;
const PURE = /Core\.cs$|^FarSimModel\.cs$|Checks\.cs$/;
const PRED = /IsPlayerSim\(|IsNpcSim\(|IsPlayerDesc\(|HouseholdExempt\(|HouseholdLift\(|UdPlayer\(|CiPlayer\(|CiRelPlayer\(|RhAwayPlayer\(|DeadDescPlayer\(|RhScope\(|ActiveHousehold\b|CbScopeHousehold\(|IsSelectable|SelectedActor|ActiveActor|IsInActiveHousehold|HouseholdTooOn\(|ScopeExcl\(|UnknownScope|\bIsActive\b/;
const COND = /(\bif\s*\(|\bwhile\s*\(|\?|&&|\|\||\breturn\b).*(household|selected|exempt|player)/i;

export const norm = (l: string) => l.trim().replace(/\s+/g, ' ');
// code part of a line: no // comment, string and char literals emptied
export function code(l: string): string {
  return l.replace(/"(?:[^"\\]|\\.)*"/g, '""').replace(/'(?:[^'\\]|\\.)'/g, "''").replace(/\/\/.*$/, '');
}
export const isSite = (l: string) => { const c = code(l); return c.trim() !== '' && (PRED.test(c) || COND.test(c)); };

export type Site = { file: string; line: number; text: string };
export function sweep(src = SRC, read = (f: string) => readFileSync(join(src, f), 'latin1')): Site[] {
  const out: Site[] = [];
  for (const f of readdirSync(src).filter((f) => FILES.test(f) && !PURE.test(f)).sort()) {
    let inBlock = false;
    read(f).split(/\r?\n/).forEach((l, i) => {
      if (inBlock) { if (l.includes('*/')) inBlock = false; return; }
      if (/^\s*\/\*/.test(l) && !l.includes('*/')) { inBlock = true; return; }
      if (/^\s*(\/\/|\*)/.test(l)) return;
      if (isSite(l)) out.push({ file: f, line: i + 1, text: norm(l) });
    });
  }
  return out;
}

if (/sweep\.ts$/.test(process.argv[1] ?? '')) for (const s of sweep()) console.log(`${s.file}:${s.line}: ${s.text}`);
