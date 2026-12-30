import assert from 'node:assert/strict';
import { resolve } from 'node:path';

// The dialog title check of save-matrix.ts --new-game jobs, shared with cycle.ts --strict-dialogs (their reload loads).
// --new-game <file.world> (queue save "menu"): the only dialogs it answers, by exact title: the menu's Mod Scripts notice and the
// new game's phone notice (the one new-game dialog with a button in old EA logs). Any other dialog with a button fails the job.
export const NEW_GAME_DIALOGS = ['Mod Scripts Found', 'Check Out Your Smart Phone!'];
// The one title check of a --new-game job, start to end. pending_dialogs reads without clicking; auto_dialog only for a listed title.
// mutant: ["any dialog title accepted","if (!NEW_GAME_DIALOGS.includes(title)) return","if (false) return"]
// mutant: ["closed dialog answered","if (!d?.open || !buttons.length","if (!buttons.length"]
// mutant: ["picker dialog ignored as nothing to click","&& !d.dialog?.picker_rows) return",") return"]
// mutant: ["replaced dialog passes","if (c?.title != null && c.title !== title) return","if (false) return"]
// mutant: ["autopilot rules left on","{ rules: false }","{ rules: true }"]
// mutant: ["strict titles never asked","startsWith('--new-game')) ? ['--strict-dialogs']","startsWith('--new-game')) ? []"]
export async function answerListed(io: { ag: (c: string, a?: object) => Promise<any>; log: (m: string) => void }): Promise<{ bad: string; clicked?: string }> {
  const d = (await io.ag('pending_dialogs')).result;
  const title = String(d?.dialog?.text?.[0] ?? ''), buttons: string[] = d?.dialog?.buttons ?? [];
  if (!d?.open || !buttons.length && !d.dialog?.picker_rows) return { bad: '' }; // "Loading..." has nothing to click
  if (!NEW_GAME_DIALOGS.includes(title)) return { bad: `unknown dialog "${title}" (buttons ${buttons.join(', ')}), not answered` };
  // auto_dialog takes no title, and dialog_expect {title} leaves every other dialog to the autopilot, so: no accept, no rules.
  // shortcut: a dialog that replaces this one between the two calls still gets its only button or safe word (the job then
  // fails naming it); closing that needs a title argument in ts3agent auto_dialog.
  const c = (await io.ag('auto_dialog', { rules: false })).result;
  io.log(`new-game: dialog "${title}" -> ${c?.clicked}`);
  if (c?.title != null && c.title !== title) return { bad: `unknown dialog "${c.title}" replaced "${title}", got ${c.clicked}` };
  return { bad: '', clicked: title };
}
// queue.ts: the flag for both reload loads of a --new-game matrix job; [] for every other job, so its commands do not change
export const strictArgs = (matrix: string[] = []) => matrix.some(a => a.startsWith('--new-game')) ? ['--strict-dialogs'] : [];

async function selfCheck() {
  // fake agent: one open dialog; auto_dialog reports the title it clicked, and every call is recorded
  const run = async (title: string, clickedTitle = title, buttons = ['OK']) => {
    const calls: string[] = [];
    const ag = async (c: string, a?: object) => {
      calls.push(c);
      if (c === 'auto_dialog') assert.equal((a as { rules?: boolean }).rules, false);
      return { result: c === 'pending_dialogs' ? { open: true, dialog: { text: [title], buttons } } : { clicked: 'OK', title: clickedTitle } };
    };
    return { ...await answerListed({ ag, log: () => {} }), calls };
  };
  for (const t of ['Mod Scripts Found', 'Check Out Your Smart Phone!'])
    assert.deepEqual(await run(t), { bad: '', clicked: t, calls: ['pending_dialogs', 'auto_dialog'] });
  // exact match only; a refused dialog is never clicked
  for (const t of ['Delete Save?', 'Mod Scripts Found!', 'Mod Scripts', 'mod scripts found', ' Mod Scripts Found', '']) {
    const r = await run(t);
    assert.ok(r.bad.includes(`unknown dialog "${t}"`), r.bad);
    assert.deepEqual(r.calls, ['pending_dialogs']);
  }
  assert.ok((await run('Mod Scripts Found', 'Delete Save?')).bad.includes('unknown dialog "Delete Save?" replaced'));
  assert.deepEqual(await run('Loading...', '', []), { bad: '', calls: ['pending_dialogs'] });
  // a closed dialog is left alone; a picker without buttons still needs a listed title
  const only = (result: object) => answerListed({ ag: async () => ({ result }), log: () => {} });
  assert.deepEqual(await only({ open: false, dialog: { text: ['Delete Save?'], buttons: ['OK'] } }), { bad: '' });
  assert.ok((await only({ open: true, dialog: { text: ['Pick'], picker_rows: 3 } })).bad.includes('unknown dialog "Pick"'));
  assert.deepEqual(strictArgs(['--new-game', 'x.world']), ['--strict-dialogs']);
  assert.deepEqual(strictArgs(), []);
  console.log('listed-dialogs self-check ok');
}
// only when run itself: save-matrix.ts --self-check imports this file with the same flag in argv
if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename) && process.argv.includes('--self-check')) await selfCheck();
