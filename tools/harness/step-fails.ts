// step-fails.ts (docs/12318): the steps of ts3fixes' Fixes.Apply / ApplyTuned that threw at start-up, from the agent's `patches`
// answer (.applied), and which of them belong to the switches a repro tests. Test: node tools/selftest/stepguard/run.ts
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const STEP = /^Fixes\.([\w.]+): step failed /, STOPPED = /^Fixes\.Apply stopped: /;

export const stepFails = (applied: unknown): string[] =>
  (Array.isArray(applied) ? applied.map(String) : []).filter(l => STEP.test(l) || STOPPED.test(l));

/** The switches a repro sets: its `patches` steps and cleanup, its `switches`, and --set. */
export function reproSwitches(r: any, set = ''): string[] {
  const out = new Set<string>(set.split(',').map(x => x.split('=')[0].trim()).filter(Boolean));
  for (const s of [...(r.steps ?? []), ...(r.cleanup ?? [])]) if (s?.cmd === 'patches') for (const k of Object.keys(s.args ?? {})) out.add(k);
  if (Array.isArray(r.switches)) for (const s of r.switches) out.add(String(s).split('=')[0]);
  else if (r.switches && typeof r.switches === 'object') for (const k of Object.keys(r.switches)) out.add(k);
  return [...out];
}

/** The failed steps that may hold one of these switches: the step's line in Fixes.cs or the file with its body or hook class
 *  names it. A step whose file is not found, and Apply stopped as a whole, count for every switch: unknown is no verdict. */
export function ownFails(fails: string[], switches: string[], srcDir: string): string[] {
  if (!fails.length || !switches.length) return fails.filter(l => STOPPED.test(l));
  const files = readdirSync(srcDir).filter(f => f.endsWith('.cs')).map(f => ({ f, text: readFileSync(join(srcDir, f), 'utf8') }));
  const fixes = (files.find(x => x.f === 'Fixes.cs')?.text ?? '').split('\n');
  return fails.filter(l => {
    const step = STEP.exec(l)?.[1];
    if (!step) return true;
    const line = fixes[Number(/\(Fixes\.cs line (\d+)/.exec(l)?.[1]) - 1] ?? '';
    const heads = step.startsWith('Patch.') ? [...line.matchAll(/typeof\((\w+)\), "\w+Hook"/g)].map(m => new RegExp(`\\bclass ${m[1]}\\b`)) : [new RegExp(`\\bstatic \\w+ ${step}\\(`)];
    const own = files.filter(x => heads.some(h => h.test(x.text)));
    if (!own.length || own.some(x => x.f === 'Fixes.cs')) return true;
    return switches.some(s => new RegExp(`\\b${s}\\b`).test(line) || own.some(x => x.text.includes(`"${s}"`)));
  });
}
