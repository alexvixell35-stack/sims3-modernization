// Repro saves: when a run ends with stuck Sims, save the game so a fix can be tested by loading that save instead of
// waiting for the problem to happen again. TS3 resets every Sim on load (interactions and queues are not saved), but
// positions are, so problems tied to a place (a bad spot, a blocked doorway) come back when the Sims retry from there.
// Writes Saves/Repro-<tag>-<HHMM>.sims3 and probe-out/repro/<same name>.json (who was stuck, where, doing what).
import { mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { saveAndCheck } from './save-written.ts';

type Ag = (cmd: string, args?: object) => Promise<any>;
const ROOT = resolve(import.meta.dirname, '..', '..');

export async function reproSave(ag: Ag, tag: string, stuck: object[]): Promise<string | null> {
  if (!stuck.length) return null;
  const name = `Repro-${tag}-${new Date().toISOString().slice(11, 16).replace(':', '')}`;
  await ag('autopilot', { enabled: false }); // it would unpause the save
  await ag('set_speed', { speed: 'pause' });
  const v = await saveAndCheck({ ag }, name);
  // mutant: ["failed save returns a name", "if (v.error) {", "if (false) {"]
  if (v.error) { await ag('autopilot', { enabled: true }); console.log(`repro save ${name} not written: ${v.error}`); return null; }
  mkdirSync(join(ROOT, 'probe-out', 'repro'), { recursive: true });
  writeFileSync(join(ROOT, 'probe-out', 'repro', `${name}.json`), JSON.stringify({ save: name, tag, stuck }, null, 1));
  await ag('autopilot', { enabled: true });
  console.log(`repro save: ${name} (${stuck.length} stuck Sims listed in probe-out/repro/${name}.json)`);
  return name;
}
