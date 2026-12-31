// New game from the main menu with only listed dialogs clicked (repro step "listedDialogs": true; copied from save-matrix.ts --new-game
// of bugfix/savematrix-newgame-port-1226). Returns null in live mode, else why it stopped. shortcut: two copies until the branches fold.
import { answerListed, NEW_GAME_DIALOGS } from './listed-dialogs.ts';

export async function newGame(file: string, io: { ag: (c: string, a?: object) => Promise<any>; sleep: (ms: number) => Promise<unknown>; now: () => number; log: (m: string) => void }): Promise<string | null> {
  let bad = '', menu = false, silent = ''; // silent: the newest reply was missing or slow
  const ag = async (c: string, a?: object) => {
    const t0 = io.now(), r = await io.ag(c, a), s = Math.round((io.now() - t0) / 1000);
    silent = r?.ok === false ? `no answer from ${c}: ${r.error}` : s >= 10 ? `late answer: ${c} took ${s} s` : '';
    return r;
  };
  const fail = (what: string) => bad || (silent ? `${what} (${silent})` : what);
  const answer = async () => {
    const r = await answerListed({ ag, log: io.log });
    bad = r.bad;
    if (r.clicked === NEW_GAME_DIALOGS[0]) menu = true;
  };
  const until = async (what: string, maxS: number, probe: () => Promise<boolean>) => {
    for (const t0 = io.now(); io.now() - t0 < maxS * 1000; await io.sleep(5000)) {
      await ag('dialog_expect', { seconds: 900 }); // no accept: the in-game autopilot leaves every dialog to this loop
      await answer();
      if (bad) return false;
      if (await probe()) { io.log(`new-game: ${what}`); return true; }
    }
    return false;
  };
  const picker = async (...keys: string[]) => { const r = (await ag('picker_state')).result; return keys.every(k => r?.[k] === true); };
  await ag('autopilot', { dialogs: false }); // the in-game autopilot clicks unknown dialogs: off for the whole job
  if (!await until('menu', 330, async () => menu)) return fail('no main menu');
  await ag('load_world', { file, state: 'PlayFlow' }); // the answer can be lost to the load: the picker state decides
  if (!await until('family picker', 600, () => picker('controller', 'model_ready'))) return fail(`no family picker for ${file}`);
  await ag('picker_play');
  if (!await until('live', 300, () => picker('live', 'target_active'))) return fail('picker_play did not reach live mode');
  await ag('dialog_expect', { seconds: 0 });
  return null;
}

if (process.argv[1]?.endsWith('new-game.ts') && process.argv.includes('--self-check')) {
  const assert = (await import('node:assert')).strict;
  // the dialog `title` shows once `at` was sent; before it, the Mod Scripts notice
  const run = async (title: string, at: string) => {
    let shown = 'Mod Scripts Found', t = 0; const cmds: string[] = [];
    const why = await newGame('X.world', { now: () => t, sleep: async ms => { t += ms; }, log: () => {}, ag: async c => {
      cmds.push(c);
      if (c === at) shown = title;
      if (c === 'pending_dialogs') return { result: shown ? { open: true, dialog: { text: [shown], buttons: ['OK'] } } : { open: false } };
      if (c === 'auto_dialog') { const was = shown; shown = ''; return { result: { title: was, clicked: 'OK' } }; }
      return { result: c === 'picker_state' ? { controller: true, model_ready: true, live: true, target_active: true } : {} };
    } });
    return { why, clicks: cmds.filter(c => c === 'auto_dialog').length, cmds };
  };
  const ok = await run('Check Out Your Smart Phone!', 'picker_play');
  assert.equal(ok.why, null);
  assert.equal(ok.clicks, 2, 'both listed titles clicked');
  assert.equal(ok.cmds[0], 'autopilot');
  for (const [at, loaded] of [['autopilot', false], ['load_world', true], ['picker_play', true]] as const) {
    const bad = await run('Delete save?', at);
    assert.match(bad.why!, /^unknown dialog "Delete save\?"/, at);
    assert.equal(bad.clicks, at === 'autopilot' ? 0 : 1, `${at}: unknown dialog not clicked`);
    assert.equal(bad.cmds.includes('load_world'), loaded, at);
  }
  console.log('new-game self-check: PASS');
}
