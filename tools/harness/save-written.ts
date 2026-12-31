// Proof on disk that a save_game step wrote its save (docs/handoff/save-step-1213.md). The agent's answer and its async_log line only
// say the request ran: EA refuses a save while a popup is open, our save guard refuses one through EA's error dialog, and the game
// script has no directory access. A save counts as written when Saves/<name>.sims3 holds an .nhd newer than the step with bytes in it,
// and the two files the game writes after it (1a5tf1l3.dat, then Meta.data; docs/15 steps 9-12) are new too.
//   const s = startSave(io);  const r = await ag('save_game', { name });  const v = await s.finish(r, { name });   v.error = not written
//   saveAndCheck(io, name)    the three lines above, for the scripts that save once
//   missingSave(file)         why a load_save of this file cannot work ('' = it can)
// { expectRefused: true }: the save must be refused by the game or our guard and no file of its folder may have changed. A popup that
// kept the save from starting is not that refusal, so it fails there too.
//   node tools/harness/save-written.ts --self-check
import { existsSync, readdirSync, statSync } from 'node:fs';
import { homedir } from 'node:os';
import { join } from 'node:path';

// mutant: ["old file counts as written", "f.mtime >= t0 - SLACK_MS && changed(", "changed("]
// mutant: ["unchanged file counts as written", "&& changed(before.get(n), f)", ""]
// mutant: ["empty .nhd accepted", "if (!nhd[1].size)", "if (false)"]
// mutant: ["missing end files accepted", "const late = END_FILES.filter(n => !fresh(n));", "const late: string[] = [];"]
// mutant: ["growing file accepted", "if (!why && mark === lastMark)", "if (!why)"]
// mutant: ["refusal with a changed file passes", "if (diff.length) return", "if (false) return"]
// mutant: ["popup counts as the expected refusal", "if (!reached) return", "if (false) return"]
// mutant: ["written although a refusal was expected", "if (o.expectRefused) return end({ error: `${name} was written", "if (false) return end({ error: `${name} was written"]
// mutant: ["an older save's answer is read", "Number(sr.result.age_ms) <= now() - t0 + SLACK_MS", "true"]
// mutant: ["progress dialog read as a refusal", "pd?.result?.dialog?.buttons?.length", "pd"]
// mutant: ["wrong name not named", "if (other) why +=", "if (false) why +="]
// mutant: ["missing save loads", "if (!existsSync(d)) return", "if (false) return"]
export type SaveIo = { ag: (cmd: string, args?: any) => Promise<any>; sleep?: (ms: number) => Promise<unknown>; now?: () => number; log?: (line: string) => void; dir?: string };
export type SaveOpts = { name?: string; expectRefused?: boolean; maxS?: number; guard?: () => Promise<string | void> };
export type SaveCheck = { name: string; error?: string; line: string; spentMs: number };
type FileMark = { mtime: number; size: number };
type Folder = Map<string, FileMark>;

const SLACK_MS = 2000, POLL_MS = 2000, DIALOG_MS = 10_000, SETTLE_MS = 30_000;
const END_FILES = ['1a5tf1l3.dat', 'meta.data'];
export const savesDir = (): string => join(process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3'), 'Saves');
const bare = (n: string) => n.replace(/\.sims3$/i, '');
const changed = (a: FileMark | undefined, b: FileMark) => !a || a.mtime !== b.mtime || a.size !== b.size;

function readFolder(dir: string): Folder {
  const out: Folder = new Map();
  let names: string[] = [];
  try { names = readdirSync(dir); } catch { return out; } // missing, or just being replaced by the game
  for (const n of names) try { const s = statSync(join(dir, n)); out.set(n.toLowerCase(), { mtime: s.mtimeMs, size: s.size }); } catch { /* gone between the two calls */ }
  return out;
}
const readSaves = (dir: string) => new Map((existsSync(dir) ? readdirSync(dir) : []).filter(n => /\.sims3$/i.test(n)).map(n => [bare(n).toLowerCase(), readFolder(join(dir, n))] as const));

// '' = the folder holds a whole save made since t0, else what is missing (pure)
export function notWritten(before: Folder, now: Folder, t0: number): string {
  if (!now.size) return 'no save folder';
  const fresh = (n: string) => { const f = now.get(n); return !!f && f.mtime >= t0 - SLACK_MS && changed(before.get(n), f); };
  const nhds = [...now].filter(([n]) => n.endsWith('.nhd')).sort((a, b) => b[1].mtime - a[1].mtime);
  if (!nhds.length) return 'the save folder has no .nhd';
  const nhd = nhds.find(([n]) => fresh(n));
  if (!nhd) return `old file: ${nhds[0][0]} was last written ${Math.round((t0 - nhds[0][1].mtime) / 1000)} s before the step`;
  if (!nhd[1].size) return `half-written: ${nhd[0]} is empty`;
  const late = END_FILES.filter(n => !fresh(n));
  return late.length ? `half-written: ${late.join(' and ')} not written` : '';
}

export function missingSave(file: string, dir = savesDir()): string {
  const d = join(dir, `${bare(String(file))}.sims3`);
  if (!existsSync(d)) return `no save ${bare(String(file))}.sims3 in the Saves folder`;
  return statSync(d).isDirectory() && ![...readFolder(d).keys()].some(n => n.endsWith('.nhd')) ? `save ${bare(String(file))}.sims3 has no .nhd` : '';
}

export function startSave(io: SaveIo) {
  const now = io.now ?? Date.now, sleep = io.sleep ?? ((ms: number) => new Promise(r => setTimeout(r, ms))), dir = io.dir ?? savesDir();
  const before = readSaves(dir), t0 = now();
  const ask = async (cmd: string) => { try { return await io.ag(cmd); } catch (e) { return { ok: false, error: String(e) }; } };
  return { finish: async (r: any, o: SaveOpts = {}): Promise<SaveCheck> => {
    const t1 = now(), name = bare(String(o.name ?? r?.result?.saving ?? '')), was = before.get(name.toLowerCase()) ?? new Map() as Folder;
    const folder = () => readFolder(join(dir, `${name}.sims3`));
    const end = (v: { error?: string; line?: string }): SaveCheck => ({ name, error: v.error, line: `save check ${name || '(no name)'}: ${v.error ? `NOT OK: ${v.error}` : v.line}`, spentMs: now() - t1 });
    // reached: the game itself (or our guard) got as far as deciding on this save
    const refused = (why: string, reached: boolean): SaveCheck => {
      if (o.expectRefused) {
        if (!reached) return end({ error: `expected a refusal by the game, but the save never started: ${why}` });
        const cur = folder(), diff = [...new Set([...was.keys(), ...cur.keys()])].filter(n => !cur.has(n) || changed(was.get(n), cur.get(n)!));
        if (diff.length) return end({ error: `refused, but the save folder changed: ${diff.join(', ')}` });
        return end({ line: `refused as expected, save folder unchanged (${why})` });
      }
      const other = [...readSaves(dir)].find(([n, f]) => n !== name.toLowerCase() && !notWritten(before.get(n) ?? new Map(), f, t0))?.[0];
      if (other) why += `; another save was written: ${other}`;
      return end({ error: `${name} was not written: ${why}` });
    };
    // a lost answer is not a refusal: the save may already run, the disk tells. "still pending" = the request was never sent
    if (r && !r.ok && !/no reply|timeout|timed out|aborted/i.test(String(r?.error ?? ''))) return refused(String(r?.error ?? 'no answer'), false);
    if (!name) return end({ error: 'the save has no name and the agent named none' });
    let lastMark = '', wholeAt = 0, dialogAt = 0, idle = 0;
    for (;;) {
      const sr = await ask('save_result'), gs = await ask('game_state');
      // after the answers: a file written between the two reads must not look missing next to a finished save
      const cur = folder(), why = notWritten(was, cur, t0), mark = JSON.stringify([...cur]);
      const own = sr?.ok && bare(String(sr.result?.name ?? '')).toLowerCase() === name.toLowerCase() && Number(sr.result.age_ms) <= now() - t0 + SLACK_MS ? sr.result : null;
      const oldAgent = /unknown command/.test(String(sr?.error ?? ''));
      // an agent without save_result: three polls in a row without a save in progress, 10 s after the request
      idle = gs?.ok && gs.result?.save_in_progress === false ? idle + 1 : 0;
      const over = own ? own.state === 'ok' || own.state === 'error' : oldAgent && idle >= 3 && now() - t1 >= 10_000;
      if (!why && mark === lastMark) {
        wholeAt ||= now();
        // the disk is the proof; an agent that never says "done" (world unloading right after the save) only delays it
        if (over || oldAgent && idle || now() - wholeAt >= SETTLE_MS) {
          if (o.expectRefused) return end({ error: `${name} was written, but the step expects a refusal` });
          const [n, f] = [...cur].filter(([k]) => k.endsWith('.nhd')).sort((a, b) => b[1].mtime - a[1].mtime)[0];
          return end({ line: `written, ${n} ${(f.size / 1048576).toFixed(1)} MB, ${((f.mtime - t0) / 1000).toFixed(1)} s after the step` });
        }
      } else if (why) {
        wholeAt = 0;
        if (over) return refused(own?.error ? `${own.error}; ${why}` : `the game ended the save; ${why}`, !own?.popup);
        // a dialog with a button holds the save: EA's "cannot save" or the error dialog of a refused save (its progress dialog has none)
        const pd = gs?.ok && gs.result?.modal && own?.state !== 'waiting' ? await ask('pending_dialogs') : null;
        if (pd?.result?.dialog?.buttons?.length) {
          dialogAt ||= now();
          if (now() - dialogAt >= DIALOG_MS) return refused(`a dialog holds it: "${(pd.result.dialog.text ?? []).join(' | ').slice(0, 200)}"; ${why}`, true);
        } else if (gs?.ok) dialogAt = 0;
      }
      lastMark = mark;
      const stop = await o.guard?.();
      if (stop) return refused(stop, false);
      if (now() - t1 >= (o.maxS ?? 300) * 1000) return refused(`timeout after ${o.maxS ?? 300} s; ${why || 'the file still changes'}`, false);
      await sleep(POLL_MS);
    }
  } };
}

export async function saveAndCheck(io: SaveIo, name: string, o: SaveOpts = {}): Promise<SaveCheck> {
  const s = startSave(io);
  let r: any; try { r = await io.ag('save_game', { name }); } catch (e) { r = { ok: false, error: String(e) }; }
  const v = await s.finish(r, { ...o, name });
  (io.log ?? console.log)(v.line);
  return v;
}

if (process.argv[1]?.endsWith('save-written.ts') && process.argv[2] === '--self-check') {
  const assert = (await import('node:assert/strict')).default;
  const { mkdirSync, mkdtempSync, rmSync, utimesSync, writeFileSync } = await import('node:fs');
  const { tmpdir } = await import('node:os');
  const root = mkdtempSync(join(tmpdir(), 'save-written-'));
  let n = 0;
  // one case: a fake Saves folder, a virtual clock and an agent that answers from `at(seconds since the step)`
  type Case = { old?: boolean; name?: string; reply?: any; at: (s: number, put: (file: string, size: number, name?: string, ageS?: number) => void) => { result?: any; inProgress?: boolean; dialog?: string[] | null; silent?: boolean }; o?: SaveOpts };
  const run = async (c: Case) => {
    const dir = join(root, String(++n)), start = 1.8e12; let t = 0; // a fixed clock: the check never reads the real one
    const put = (file: string, size: number, name = 'Foo', ageS = 0) => {
      const d = join(dir, `${name}.sims3`); mkdirSync(d, { recursive: true });
      writeFileSync(join(d, file), 'x'.repeat(size)); const w = new Date(start + t - ageS * 1000); utimesSync(join(d, file), w, w);
    };
    mkdirSync(dir);
    if (c.old) for (const f of ['SV.nhd', '1a5tf1l3.dat', 'Meta.data']) put(f, 9, 'Foo', 3600);
    let sent = false;
    const ag = async (cmd: string) => {
      if (cmd === 'save_game') { sent = true; return c.reply ?? { ok: true, result: { saving: 'Foo' } }; }
      assert.ok(sent);
      const a = c.at(t / 1000, put);
      if (a.silent) throw new Error('no answer');
      if (cmd === 'save_result') return a.result ? { ok: true, result: { name: 'Foo', age_ms: t, popup: false, error: null, ...a.result } } : { ok: false, error: "McpException: unknown command 'save_result'" };
      if (cmd === 'game_state') return { ok: true, result: { save_in_progress: !!a.inProgress, modal: !!a.dialog } };
      return { ok: true, result: { open: !!a.dialog, dialog: { text: ['Save failed'], buttons: a.dialog ?? [] } } };
    };
    const v = await saveAndCheck({ ag, dir, now: () => start + t, sleep: async ms => { t += ms; }, log: () => {} }, c.name ?? 'Foo', c.o);
    return { ...v, t: t / 1000 };
  };
  const once = (from: number, f: () => void) => { let done = false; return (s: number) => { if (!done && s >= from) { done = true; f(); } }; };
  const writer = (from: number, files: [string, number][], name?: string) => { let w: ReturnType<typeof once> | undefined; return (s: number, put: any) => (w ??= once(from, () => files.forEach(([f, z]) => put(f, z, name))))(s); };
  const ALL: [string, number][] = [['SV.nhd', 50], ['1a5tf1l3.dat', 2], ['Meta.data', 3]];
  const bad = async (c: Case, re: RegExp) => { const v = await run(c); assert.match(String(v.error), re); return v; };
  const good = async (c: Case, re: RegExp) => { const v = await run(c); assert.equal(v.error, undefined); assert.match(v.line, re); return v; };
  try {
    const st = (state: string, x: object = {}) => ({ result: { state, ...x } });
    const REF = { expectRefused: true };
    // written: a new save, over an old one, with an older agent, and with an agent that falls silent after the save
    { const w = writer(6, ALL); await good({ at: (s, p) => { w(s, p); return s < 6 ? { ...st('saving'), inProgress: true } : st('ok'); } }, /written, sv\.nhd/); }
    { const w = writer(6, ALL); const v = await good({ old: true, at: (s, p) => { w(s, p); return s < 6 ? { silent: true } : st('ok'); } }, /written/); assert.ok(v.spentMs >= 6000 && v.t < 15); }
    { const w = writer(6, ALL); await good({ old: true, at: (s, p) => { w(s, p); return { inProgress: s < 6 }; } }, /written/); }
    { const w = writer(6, ALL); await good({ reply: { ok: false, error: "no reply to 'save_game' (game paused, loading or blocked?)" }, at: (s, p) => { w(s, p); return { silent: true }; } }, /written/); }
    // the progress dialog has no button: it never reads as a refusal
    { const w = writer(40, ALL); await good({ at: (s, p) => { w(s, p); return s < 40 ? { ...st('saving'), inProgress: true, dialog: [] } : st('ok'); } }, /written/); }
    // refused: popup (the agent waits, then gives up), request refused, guard dialog open, guard dialog already closed
    await bad({ at: s => s < 45 ? { ...st('waiting'), dialog: ['OK'], inProgress: true } : st('error', { popup: true, error: 'a popup stayed open for 45 s' }) }, /not written: a popup stayed open.*no save folder/);
    await bad({ reply: { ok: false, error: 'the game cannot save right now' }, at: () => ({}) }, /cannot save right now/);
    { const v = await bad({ old: true, at: () => ({ ...st('saving'), dialog: ['OK'], inProgress: true }) }, /a dialog holds it: "Save failed"; old file/); assert.ok(v.t <= 14); }
    await bad({ old: true, at: () => st('ok') }, /the game ended the save; old file: sv\.nhd was last written 3600 s before/);
    await bad({ old: true, at: () => ({}) }, /the game ended the save; old file/); // older agent
    // the answer of an earlier save of the same name is not this one's
    { const w = writer(20, ALL); await good({ old: true, at: (s, p) => { w(s, p); return s < 20 ? st('error', { age_ms: 900_000 }) : st('ok'); } }, /written/); }
    // same size and time as before the step: not written, even inside the clock slack
    { const f: Folder = new Map(ALL.map(([k, z]) => [k.toLowerCase(), { mtime: 1000, size: z }])); assert.match(notWritten(f, f, 1500), /old file/); assert.equal(notWritten(new Map(), f, 1500), ''); }
    // touched but old (a copy keeps its time)
    { const f: Folder = new Map(ALL.map(([k, z]) => [k.toLowerCase(), { mtime: 1000, size: z }])); assert.match(notWritten(new Map(), f, 60_000), /old file/); }
    // half-written: no end files, an empty .nhd, a file that still grows
    { const w = writer(2, [['SV.nhd', 50]]); await bad({ at: (s, p) => { w(s, p); return s < 8 ? st('saving') : st('ok'); } }, /half-written: 1a5tf1l3\.dat and meta\.data not written/); }
    { const w = writer(2, [['SV.nhd', 0], ...ALL.slice(1)]); await bad({ at: (s, p) => { w(s, p); return s < 8 ? st('saving') : st('ok'); } }, /sv\.nhd is empty/); }
    { const v = await bad({ o: { maxS: 60 }, at: (s, p) => { ALL.forEach(([f, z]) => p(f, z + Math.round(s))); return st('ok'); } }, /timeout after 60 s; the file still changes/); assert.ok(v.t >= 60); }
    // wrong name, timeout, the caller's guard
    { const w = writer(4, ALL, 'Bar'); await bad({ at: (s, p) => { w(s, p); return s < 6 ? st('saving') : st('ok'); } }, /Foo was not written: .*another save was written: bar/); }
    await bad({ o: { maxS: 30 }, at: () => ({ ...st('saving'), inProgress: true }) }, /timeout after 30 s; no save folder/);
    await bad({ o: { guard: async () => 'game died' }, at: () => ({ silent: true }) }, /game died/);
    // expectRefused: unchanged = ok (dialog still open, or closed); popup, a written or a touched folder = not ok
    await good({ old: true, o: REF, at: () => ({ ...st('saving'), dialog: ['OK'], inProgress: true }) }, /refused as expected, save folder unchanged/);
    await good({ o: REF, at: () => st('error', { error: 'refused' }) }, /refused as expected/);
    await bad({ old: true, o: REF, at: () => st('error', { popup: true, error: 'a popup stayed open' }) }, /never started: a popup/);
    await bad({ o: REF, reply: { ok: false, error: 'the game cannot save right now' }, at: () => ({}) }, /never started/);
    { const w = writer(4, ALL); await bad({ old: true, o: REF, at: (s, p) => { w(s, p); return s < 4 ? st('saving') : st('ok'); } }, /was written, but the step expects a refusal/); }
    { const w = writer(4, [['SV.nhd', 1]]); await bad({ old: true, o: REF, at: (s, p) => { w(s, p); return s < 6 ? st('saving') : st('error', { error: 'x' }); } }, /save folder changed: sv\.nhd/); }
    // load_save
    { const d = join(root, 'load'); mkdirSync(join(d, 'Empty.sims3'), { recursive: true }); mkdirSync(join(d, 'Full.sims3')); writeFileSync(join(d, 'Full.sims3', 'SV.nhd'), 'x');
      assert.match(missingSave('Gone.sims3', d), /no save Gone\.sims3/); assert.match(missingSave('Empty', d), /has no \.nhd/); assert.equal(missingSave('Full.sims3', d), ''); if (process.platform === 'win32') assert.equal(missingSave('full', d), ''); } // a folder name is case-blind on Windows only
  } finally { rmSync(root, { recursive: true, force: true, maxRetries: 5 }); }
  console.log('save-written self-check ok');
}
