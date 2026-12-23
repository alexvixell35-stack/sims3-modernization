// Test tree only: once per game load the mod's own list of installed and refused hooks (ts3fixes.applied) goes uncut into the phase
// folder of the load (applied.txt), and every repro prints how many hooks did not go in, with their names. Never fails a repro.
import { existsSync, readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { join } from 'node:path';
const OUT = /already compiled|REFUSED|PATCHED TWICE|MISSING|not patched|not found|null value|Exception/;
export const refused = (l: string[]): string[] => l.filter(x => !/: ok( |$)| patched$/.test(x) && OUT.test(x));
export async function appliedLog(ag: (c: string) => Promise<any>, say: (l: string) => void, runs = process.env.TS3_RUNS ?? join(homedir(), 'dev', 'ts3-runs')): Promise<void> {
  try {
    const d = readdirSync(runs).filter(x => /^phase-\d/.test(x)).map(x => join(runs, x)).sort((a, b) => statSync(b).mtimeMs - statSync(a).mtimeMs)[0];
    if (!d) return;
    const f = join(d, 'applied.txt');
    let l: string[];
    if (existsSync(f)) l = readFileSync(f, 'utf8').split('\n').filter(Boolean);
    else {
      const a = (await ag('patches'))?.result?.applied;
      if (!Array.isArray(a) || !a.length) { say('applied: no list from the mod'); return; }
      l = a.map(x => String(x).replace(/\s*\n\s*/g, ' ')); writeFileSync(f, l.join('\n') + '\n');
      say(`applied: first read of this load, ${l.length} lines -> ${f}`);
    }
    const no = refused(l);
    say(`applied: ${l.length} lines, hooks that did not go in: ${no.length}${no.length ? ': ' + no.map(x => x.slice(0, 110)).join(' | ').slice(0, 3000) : ''}`);
  } catch (e) { say(`applied: not read (${e})`); }
}
