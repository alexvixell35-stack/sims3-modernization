// Wiring pin of the save-step (docs/handoff/save-step-1213.md): every harness tool that saves or loads goes through tools/harness/save-written.ts
// (saveAndCheck / startSave for a save, missingSave for a load), so a save that is not on disk is a failure, not a "saved" line.
// The behaviour of each tool is run against a fake game by tools/harness/repro-wiring-selftest.ts; this one pins the source of the six
// tools the fold changed, so a later edit that sends save_game or load_save on its own again fails here.
//   node tools/selftest/savewiring/run.ts
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const H = join(resolve(import.meta.dirname, '..', '..'), 'harness');
const src = (f: string) => readFileSync(join(H, f), 'utf8').replace(/\r/g, '');
const sends = (c: string) => new RegExp(`\\b(ag|agent)\\('${c}'`);

// tool -> the save-written.ts helpers it must import
const WIRED: Record<string, string[]> = {
  'age-save.ts': ['saveAndCheck'],
  'new-save.ts': ['saveAndCheck'],
  'repro-save.ts': ['saveAndCheck'],
  'quit-cycle.ts': ['saveAndCheck'],
  'profile-world.ts': ['startSave', 'missingSave'],
  'cycle.ts': ['missingSave'],
};

export function check(name: string, raw: string, helpers: string[]): string[] {
  const text = raw.replace(/^\s*\/\/.*$/gm, ''); // comment lines do not count
  const bad: string[] = [];
  const imp = /import\s*\{([^}]*)\}\s*from\s*'\.\/save-written\.ts'/.exec(text)?.[1] ?? '';
  for (const h of helpers) if (!new RegExp(`\\b${h}\\b`).test(imp)) bad.push(`${name}: does not import ${h} from save-written.ts`);
  if (sends('save_game').test(text)) bad.push(`${name}: sends save_game on its own`);
  const at = text.search(sends('load_save'));
  if (at >= 0 && !text.slice(0, at).includes('missingSave(')) bad.push(`${name}: sends load_save before any missingSave check`);
  return bad;
}

for (const [f, helpers] of Object.entries(WIRED)) assert.deepEqual(check(f, src(f), helpers), [], `${f} is wired through save-written.ts`);
// the checker itself: a tool that dropped the helper or sends the command raw is named
assert.equal(check('x.ts', "import { saveAndCheck } from './save-written.ts';", ['saveAndCheck']).length, 0);
assert.equal(check('x.ts', "import { startSave } from './save-written.ts';", ['saveAndCheck']).length, 1);
assert.equal(check('x.ts', "import { saveAndCheck } from './save-written.ts'; await agent('save_game', {});", ['saveAndCheck']).length, 1);
assert.equal(check('x.ts', "await ag('load_save', {}); missingSave(x)", []).length, 1);
console.log('savewiring ok (6 tools)');

// Save As test path (save-join-saveas-sv): the agent passes forceSaveAs, and every click on EA's two dialogs names its dialog.
const cs = readFileSync(join(H, '..', '..', 'mods/ts3agent/src/plugin/Handlers/ControlHandlers.cs'), 'utf8');
assert.ok(cs.includes('a.Bool("save_as", false)') && cs.includes('asNew, task, saveAs)') && cs.includes('om.SaveGame(!task, asNew, saveAs)'), 'save_game save_as is not wired');
const steps: any[] = JSON.parse(src('repros.json')).find((e: any) => e.id === 'save-join-saveas-sv').steps;
const at = steps.findIndex(s => s.args?.save_as);
const clicks = steps.slice(at, at + 6).filter(s => s.cmd === 'auto_dialog');
assert.ok(at > 0 && clicks.length === 2 && clicks.every(s => s.args.key), 'Save As answers must name their dialog');
