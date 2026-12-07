// Puts the game into a known state, in two halves so the probe server can run as its own long-lived process:
//   node tools/harness/cycle.ts --restart        detach probe, close game, install our packages, clear script cache
//   python tools/probe/ts3probe.py serve --launch   (start separately; it must outlive this script)
//   node tools/harness/cycle.ts --save X.sims3   wait for the agent, load the save, end in live mode
//   node tools/harness/cycle.ts --save X.sims3 --direct   the probe started the game with -worldFile:"X.sims3" (queue job key
//     launch "direct", Apex Radiance's launcher path): no main menu and no load_save, only the wait for that world (same
//     timeouts and guards), then the save read back from game_state and one "direct load:" line (load-split.ts DIRECT_LOAD_RE);
//     FAIL when the game sits at the main menu instead
//   node tools/harness/cycle.ts --switch [--save X.sims3]   queue rewindMulti (docs/270 §49.4): the game is in a world of this
//     process; out to the main menu and EA's settle, then (with --save) the same load as above, without the menu start waits
// Windows-only by nature (TS3W.exe, taskkill).
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { copyFileSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { focusGame, giveFocusBack } from './focus-game.ts';
import { captureHang, hangDir, launchGuard, stallGuard } from './game-alive.ts';
import { BIN, GAME_EXE, killLeftovers } from './game-exe.ts';
import { defaultSpec, problems, vanilla } from './vanilla.ts';
import { atMenu, directLoadLine, loadSplitLine, monoJitMode, peakPrivateMB, s3ssHidesDialog, sameSave } from './load-split.ts';
import { untilMainMenu, untilMenuSettled } from './repro-loop.ts';

const { values } = parseArgs({ options: { save: { type: 'string' }, restart: { type: 'boolean' }, direct: { type: 'boolean' }, switch: { type: 'boolean' }, port: { type: 'string', default: '47891' } } });
const direct = !!values.direct;
const ROOT = resolve(import.meta.dirname, '..', '..');
const USER_DIR = process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3');
const base = `http://127.0.0.1:${values.port}`;
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));
const stamp = () => new Date().toISOString().slice(11, 19);
const log = (m: string) => console.log(`${stamp()} ${m}`);

// connect-level failures (ETIMEDOUT / ECONNREFUSED) mean the request never reached ts3probe, so a retry cannot send it twice;
// timing-v030-1120 smoke rerun 2026-11-20: the probe did not accept for ~21 s at the menu right after "agent answering", job FAILed
export const connectFailed = (e: any) => ['ETIMEDOUT', 'ECONNREFUSED'].includes(e?.cause?.code);
async function get(path: string, timeoutMs = 30000): Promise<any> {
  for (let i = 0; ; i++) {
    try {
      const r = await fetch(`${base}/${path}`, { signal: AbortSignal.timeout(timeoutMs) });
      return r.json();
    } catch (e: any) {
      if (i >= 2 || !connectFailed(e)) throw e;
      log(`probe connect ${e.cause.code} on /${path.split('?')[0]}: retry ${i + 1} of 2 in 5 s`);
      await sleep(5000);
    }
  }
}
async function agent(cmd: string, args?: object): Promise<any> {
  const q = new URLSearchParams({ cmd, timeout: '5000' });
  if (args) q.set('args', JSON.stringify(args));
  return get(`agent?${q}`);
}
// guard: fail-fast check (game-alive.ts stallGuard), run outside check() so its verdict is not swallowed. Default: progress
// checked every 30 s, two misses fail (docs/236 #18); null only where no progress can be seen (the game closing).
async function until(what: string, limitS: number, check: () => Promise<boolean>, everyMs = 1000, guard: (() => Promise<string>) | null = stallGuard(what, { port: Number(values.port) })): Promise<void> {
  const t0 = Date.now();
  while (!(await check().catch(() => false))) {
    if (Date.now() - t0 > limitS * 1000) throw new Error(`${what}: not reached within ${limitS} s`);
    const why = await guard?.();
    if (why) throw new Error(why);
    await sleep(everyMs);
  }
  log(`${what} after ${Math.round((Date.now() - t0) / 1000)} s`);
}
const gameRunning = () => execFileSync('tasklist', ['/NH', '/FI', `IMAGENAME eq ${GAME_EXE}`], { windowsHide: true }).toString().includes(GAME_EXE);

if (values.restart) {
  // stop cleanly: detaching first matters, killing a host mid-call can take the game down with it
  await get('detach', 10000).catch(() => {});
  if (gameRunning()) {
    try { execFileSync('taskkill', ['/F', '/IM', GAME_EXE], { windowsHide: true, stdio: 'ignore' }); } catch { /* already gone */ }
    await until('game closed', 60, async () => !gameRunning(), 1000, null);
  }
  if (vanilla()) { // TS3_VANILLA=1 (docs/236): no asi, ts3fixes or main-tree agent install; vanilla.ts install owns the Mods set
    const p = problems(defaultSpec());
    if (p.length) throw new Error(`vanilla state check failed: ${p.join('; ')}`);
    log('vanilla: state read back OK, nothing installed, script cache kept; now start: python tools/probe/ts3probe.py serve --launch');
  } else {
  // ts3native: install the source build when it differs (a stale asi broke the 2026-10-15 save matrix); the
  // installed ts3native.ini is left alone so per-run test settings survive. Build with native/ts3native/build.cmd.
  const asiNew = join(ROOT, 'native', 'ts3native', 'out', 'ts3native.asi'), asiBin = join(BIN, 'ts3native.asi');
  const sha = (p: string) => createHash('sha256').update(readFileSync(p)).digest('hex');
  if (existsSync(asiNew) && existsSync(asiBin) && sha(asiNew) !== sha(asiBin)) { copyFileSync(asiNew, asiBin); if (sha(asiNew) !== sha(asiBin)) throw new Error(`read-back: ${asiBin} differs from ${asiNew} after the copy`); log('ts3native.asi: installed the source build'); } // docs/236 #16
  // scriptCache holds compiled mods, so a stale one would run the old agent
  const pkgs = join(USER_DIR, 'Mods', 'Packages');
  mkdirSync(pkgs, { recursive: true });
  // rebuild first: a plugin change that was only hot-reloaded would otherwise be lost on relaunch
  // but keep an agent a chain or queue installed over the last build (build-agent.ts records its own package's sha256): the
  // rebuild from this checkout's source replaced chain-1116d's pinned b87 agent with master's (ilpatch-b87-rerun4, 2026-11-16)
  const agentPkg = join(ROOT, 'build', 'ts3agent.package'), agentBuilt = `${agentPkg}.built`;
  if (existsSync(agentPkg) && existsSync(agentBuilt) && sha(agentPkg) !== readFileSync(agentBuilt, 'utf8').trim())
    log(`build/ts3agent.package ${sha(agentPkg).slice(0, 12)} is not this checkout's last agent build: installed as is, not rebuilt`);
  else execFileSync(process.execPath, [join(ROOT, 'tools', 'harness', 'build-agent.ts')], { windowsHide: true, stdio: ['ignore', 'ignore', 'inherit'] });
  // the player mod with the fixes (mods/ts3fixes); the agent only reads and switches it
  execFileSync(process.execPath, [join(ROOT, 'tools', 'setup', 'build-fixes.ts')], { windowsHide: true, stdio: ['ignore', 'ignore', 'inherit'] });
  // the intro skip is built by nointro.ts, which no other step runs: a fresh worktree had none and every job failed at the
  // copy below (ENOENT, 2026-11-04)
  if (!existsSync(join(ROOT, 'build', 'ts3-nointro.package'))) execFileSync(process.execPath, [join(ROOT, 'tools', 'harness', 'nointro.ts')], { windowsHide: true, stdio: ['ignore', 'ignore', 'inherit'] });
  // the game does not notice changed script mods, but rebuilding the cache costs startup time: clear it only when the
  // agent source or the Mods folder changed (the old csc builds differ byte-wise every time, so hash the inputs)
  const stampFile = join(ROOT, 'probe-out', 'scriptcache.stamp');
  const listing = (dir: string): string[] => readdirSync(dir, { recursive: true }).map(String).sort()
    .map(n => { const st = statSync(join(dir, n)); return st.isFile() ? `${n}:${st.size}:${st.mtimeMs}` : ''; });
  const stamp = createHash('sha256').update(listing(join(ROOT, 'mods', 'ts3agent', 'src')).join('|'))
    .update(listing(join(ROOT, 'mods', 'ts3fixes', 'src')).join('|'))
    .update(listing(join(USER_DIR, 'Mods')).filter(n => !/^Packages[\\/](ts3agent|ts3-nointro|ts3fixes)\.package/.test(n)).join('|'))
    // the tuning XML (release defaults) lives in build-fixes.ts, not in mods/ts3fixes/src: on 2026-10-24 the whole v0.1.5
    // release check ran with an old package because only build-fixes.ts had changed
    .update(readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'))).digest('hex');
  // and the installed packages must be the built ones (never keep a stale copy): compare bytes, not only the stamp
  const same = (n: string) => existsSync(join(pkgs, n)) && readFileSync(join(pkgs, n)).equals(readFileSync(join(ROOT, 'build', n)));
  const unchanged = existsSync(stampFile) && readFileSync(stampFile, 'utf8') === stamp && same('ts3agent.package') && same('ts3fixes.package');
  if (!unchanged) {
    for (const p of ['ts3agent.package', 'ts3-nointro.package', 'ts3fixes.package']) { copyFileSync(join(ROOT, 'build', p), join(pkgs, p)); if (!same(p)) throw new Error(`read-back: Mods/Packages/${p} differs from build/${p} after the copy`); } // docs/236 #16
    rmSync(join(USER_DIR, 'scriptCache.package'), { force: true });
    mkdirSync(dirname(stampFile), { recursive: true });
    writeFileSync(stampFile, stamp);
  }
  log(`game closed, ${unchanged ? 'agent and mods unchanged, script cache kept' : 'packages installed, script cache cleared'}; now start: python tools/probe/ts3probe.py serve --launch`);
  }
}

// --switch: out of the world to the main menu (rewind-multi.ts toWorld: the agent keeps load_file after a quit, so not atMenu)
if (values.switch) {
  if (direct) throw new Error('--switch loads from the main menu: not with --direct');
  const m = await agent('main_menu');
  if (!m.ok) throw new Error(`switch: main_menu: ${m.error}`);
  await until('out of the world', 300, async () => { const g = await agent('game_state'); return g.ok && g.result?.in_world === false && !g.result?.shutting_down; }, 2000);
  const why = await untilMenuSettled(agent, { sleep, now: Date.now, log });
  if (why) throw new Error(`switch: ${why}`);
  if (!values.save) log('switch: at the main menu');
}
// load a save, ending in live mode (a save can come back in Edit Town, which pauses the clock)
if (values.save) {
  const tStart = Date.now(); // load split (docs/17 M1, docs/302 §6.3): the probe launches the game right before this process starts
  let tMenu = 0;
  // game start: the probe launches TS3W.exe; only "process gone for ~1 min" fails before the agent exists
  // and a launch stuck before the agent loads (flat committed MB, docs/236 round 4) fails in ~60-90 s: probe detached, the game and the
  // EA per-launch helpers killed (never the EA app), the reason named
  const startGuard = stallGuard('game start', { port: Number(values.port), liveOnly: true }), hang = launchGuard(Number(values.port));
  // TS3_AGENT_WAIT_S: many-mods saves with a cleared script cache can need more than 300 s at the menu (kit-ab-1121 rerun3)
  // direct: the world may load before the agent answers (the save loads from MainMenuState.Startup), so a loaded world counts too
  await until('agent answering', Number(process.env.TS3_AGENT_WAIT_S ?? 300), async () => (await agent('ping')).ok === true
    || (direct && (await get('agentstatus', 5000)).worldLoaded === true), 1000, async () => {
    const why = await startGuard();
    if (why) return why;
    const h = await hang();
    if (!h) return '';
    await get('detach', 10000).catch(() => {});
    return `${h}; killed: ${killLeftovers().join('; ') || 'nothing left running'}`;
  });
  // "Mod Scripts Found" (native, script mods present) opens at the menu seconds after the agent answers, but 110-150+ s
  // after it under [MonoJit] Mode=2 (2026-11-06: 1M verified calls before the menu). A load sent before the menu is lost: the
  // queued main-menu transition quits the fresh world. The menu guard fails a real stall; this cap only ends a menu without the dialog.
  // Accepting it during a load leaves the game stuck on the loading screen, so clear it first and wait for quiet.
  // direct: no menu to wait for (the load already runs); a dialog during the load is the world-load loop's accept below
  // TS3_MENU_DIALOG_WAIT_S (default 300): how long to wait for the warning before loading anyway. S3SS with 'Hide Dialogue' never
  // creates it (12-07: every fresh start on the test PC waited the 300 s since 11-07): then 5 s and EA's own main-menu state
  // (untilMainMenu below), unless MonoJit Mode=2 (the menu comes 110-150+ s late) or the mode does not parse.
  const readOr = (p: string) => { try { return readFileSync(p, 'utf8'); } catch { return ''; } }, mj = monoJitMode(readOr(join(BIN, 'ts3native.ini')));
  const hidden = existsSync(join(BIN, 'Sims3SettingsSetter.asi')) && s3ssHidesDialog(readOr(join(USER_DIR, 'S3SS', 'S3SS.toml'))) && Number.isFinite(mj) && mj !== 2;
  const dialogWaitMs = 1000 * Number(process.env.TS3_MENU_DIALOG_WAIT_S ?? (hidden ? 5 : 300));
  if (hidden && !direct && !values.switch) log(`S3SS StartupWarningDialogFix 'Hide Dialogue' is on: no "Mod Scripts Found" comes; menu wait ${dialogWaitMs / 1000} s, then until EA's main menu`);
  let quietSince = Date.now(), sawWarning = direct || !!values.switch; // --switch: the warning came at this process's first menu
  const t0 = Date.now(), menuGuard = stallGuard('main menu', { port: Number(values.port) });
  while (!direct && Date.now() - t0 < dialogWaitMs + 30000 && (!sawWarning ? Date.now() - t0 < dialogWaitMs : Date.now() - quietSince < 5000)) {
    const why = await menuGuard();
    if (why) throw new Error(why);
    const d = await agent('auto_dialog');
    if (d.ok && d.result.open) {
      log(`menu dialog "${d.result.title}" -> ${d.result.clicked}`);
      if (/mod scripts/i.test(d.result.title ?? '')) { if (!sawWarning) tMenu = Date.now(); sawWarning = true; }
      quietSince = Date.now();
    }
    await sleep(2000);
  }
  if (!sawWarning) log(`no "Mod Scripts Found" warning within ${dialogWaitMs / 1000} s; loading anyway${process.env.TS3_MENU_DIALOG_WAIT_S ? ' (TS3_MENU_DIALOG_WAIT_S)' : hidden ? ' (S3SS hides it)' : ''}`);
  if (hidden && !direct && !sawWarning) { const why = await untilMainMenu(agent, { sleep, now: Date.now, log }); if (why) throw new Error(why); }
  // in-game autopilot clears popups within a frame once in a world (load, Edit Town, live); speed left alone
  await agent('autopilot', { enabled: true, speed: 'none', dialogs: true });
  // On a slow first start (script cache just rebuilt) the reply can time out although the load started
  // (2026-10-16 bp-university-travel): check load_file before sending it again, so a load never starts twice.
  // queue job key agentArm: an agent watcher that must be on before the load (sim_gone_load)
  if (process.env.TS3_AGENT_ARM && direct) throw new Error(`agentArm ${process.env.TS3_AGENT_ARM}: needs the menu load (launch direct loads before the agent can arm)`);
  if (process.env.TS3_AGENT_ARM) {
    const arm = process.env.TS3_AGENT_ARM, a = await agent(arm, { arm: true, file: values.save });
    if (!a.ok) throw new Error(`agentArm ${arm}: ${a.error}`);
    log(`armed ${arm}`);
    // an arm reply with pending: true is menu work on a sim task (pkg_abba_repro, docs/539 §13.9.5): poll {status: true} until
    // done, under the stall guard (a hang there gets the hang capture and the "pkg-abba:" label)
    if (a.result?.pending) {
      let st: any = null;
      await until(`agentArm ${arm}`, 300, async () => (st = (await agent(arm, { status: true })).result)?.done === true);
      if (st?.error) throw new Error(`agentArm ${arm}: ${st.error}`);
      if (st?.want !== undefined && st.reads !== st.want) throw new Error(`agentArm ${arm}: ${st.reads} of ${st.want} reads`);
      log(`agentArm ${arm}: ${st?.reads} of ${st?.want} done`);
    }
  }
  const tLoad = direct ? tStart : Date.now(); // direct: the load starts with the game
  let r = direct ? { ok: true } : await agent('load_save', { file: values.save });
  const loadGuard = stallGuard('world load', { port: Number(values.port) }); // the agent is silent while loading: heartbeat, flag, commit, log
  // still pending: the last menu poll has no answer yet (sim busy), so this load_save was not sent
  for (let i = 0; !direct && !r.ok && /no reply|still pending/.test(r.error ?? '') && i < 24; i++) {
    await sleep(5000);
    const why = await loadGuard();
    if (why) throw new Error(why);
    const s = await agent('game_state');
    if (!s.ok) continue; // game still busy
    if (s.result.in_world || s.result.load_file) { log(`load_save: reply lost, load already started (${s.result.load_file})`); r = s; break; }
    log(`load_save: no reply and still at the menu; sending it again (${i + 1})`);
    r = await agent('load_save', { file: values.save });
  }
  if (!r.ok) throw new Error(`load_save: ${r.error}`);
  // The agent sets the mailbox's world-loaded flag in OnWorldLoadFinished; /agentstatus reads it without a round trip.
  // Dialogs once in the world are the autopilot's job; every 10 s also try a modal that blocks the load itself.
  // Load never started (2026-11-18, r1x set, 3 of 3): the sim ticks and the agent answers at the menu, so the stall guard sees no
  // hang and the job only ends at the 600 s cap with no capture. Once, 120 s after load_save, when game_state answers (a real load
  // keeps the sim busy) and is not in a world: the RunAsync result (async_log: did the transition run or throw), EA's state
  // machine (a pending NextState nobody takes, paused, shut down) and the hang capture (stacks, managed stack). Log only.
  let snapAt = Date.now() + 120000, snapped = false; // then one try per 30 s: no answer during a real load
  const snap = async (cmd: string, args?: object) => JSON.stringify(await agent(cmd, args).catch((e: unknown) => ({ error: String(e) }))).slice(0, 2000);
  let waits = 0, menuSince = 0, menuWhy = ''; // menuWhy goes out through the guard: until() swallows a throw in its check
  await agent('dialog_expect', { seconds: 60 }); // a modal blocking the load: the autopilot leaves it to the accept below (ts3agent 03e2bfe)
  await until('world loaded', 600, async () => {
    if ((await get('agentstatus', 5000)).worldLoaded === true) return true;
    if (!snapped && Date.now() > snapAt) {
      snapAt = Date.now() + 30000;
      const gs = await agent('game_state');
      if (gs.ok && gs.result?.in_world === false) {
        snapped = true;
        log(`load not started after 120 s, sim alive: game_state ${JSON.stringify(gs.result)}; async_log ${await snap('async_log')}; state machine ${await snap('reflect_get', { path: 'Sims3.Gameplay.GameStates.sSingleton.mStateMachine', depth: 3 })}; ${await captureHang(hangDir(), { port: Number(values.port) }).catch(e => `hang capture failed: ${e}`)}`);
      }
    }
    // direct: a game at the main menu for 60 s did not take -worldFile (Steam relaunched it without the switch, or the switch
    // was refused); never load_save as a fallback, the job tests the direct path
    if (direct && waits % 20 === 19) {
      const gs = await agent('game_state');
      menuSince = atMenu(gs) ? menuSince || Date.now() : 0;
      if (menuSince && Date.now() - menuSince > 60000) menuWhy = `direct load: the game is at the main menu, not in ${values.save} (-worldFile not taken; game_state ${JSON.stringify(gs.result)})`;
    }
    if (++waits % 20 === 0) { await agent('dialog_expect', { seconds: 60 }); const d = await agent('auto_dialog', { accept: true }); if (d.ok && d.result.open) log(`dialog "${d.result.title}" -> ${d.result.clicked}`); } // accept: a modal blocking the load we asked for (docs/236 #3)
    return false;
  }, 500, async () => menuWhy || loadGuard());
  // the load is done: end the window armed above (re-armed every 10 s while loading, so it ran ~60 s past the load), or a
  // modal right after the load (a mod's welcome) waits that long with nobody clicking it (2026-11-03)
  await agent('dialog_expect', { seconds: 0 });
  // Settle: dialogs and notifications keep appearing for a few seconds after a load (new lots, lots in the
  // world, tutorials). Poll every second until 2 s pass without one (at most 30 s), then clear the corner.
  {
    const t0 = Date.now();
    let quietSince = Date.now();
    while (Date.now() - quietSince < 2000 && Date.now() - t0 < 30000) { // the autopilot clears dialogs within a frame
      const ap = await agent('autopilot');
      for (const c of ap.ok ? ap.result.cleared : []) { log(`dialog ${String(c).slice(0, 80)}`); quietSince = Date.now(); }
      await sleep(1000);
    }
    await agent('quiet_ui', { memories_off: true });
    await agent('decline_requests');
  }
  // right after OnWorldLoadFinished game_state can still throw (world objects not set up); wait for a real answer
  let s: any;
  await until('world state', 60, async () => (s = await agent('game_state')).ok && /State$/.test(s.result?.sub_state ?? ''));
  if (s.result?.sub_state !== 'LiveModeState') {
    log(`in ${s.result?.sub_state}; entering live mode`);
    await agent('enter_live_mode');
    // leaving Edit Town asks "save your town before continuing?"; clear it or the switch never happens
    await until('live mode', 120, async () => {
      // accept-on-match (ts3agent 413f985): the agent answers the town-save prompt itself; its rule picks "just continue" (no save)
      await agent('dialog_expect', { seconds: 60, title: 'save your town before continuing', accept: true });
      const d = await agent('auto_dialog', { accept: true }); // the switch we asked for (docs/236 #3); fallback for older agents
      if (d.ok && d.result.open) log(`dialog "${d.result.title}" -> ${d.result.clicked}`);
      return (await agent('game_state')).result?.sub_state === 'LiveModeState';
    }, 1000, stallGuard('enter live mode', { port: Number(values.port) }));
  }
  // never leave the game in front (the game takes focus at launch): return it to the window saved by queue.ts
  const tLive = Date.now();
  if (direct) { // the save the game loaded, read back: another save (a relaunch with another switch) is a FAIL, never a PASS
    if (!sameSave(values.save, s.result?.load_file)) throw new Error(`direct load: in a world, but load_file ${s.result?.load_file ?? 'null'} is not ${values.save}`);
    log(directLoadLine(values.save, tStart, tLive, s.result.load_file));
  }
  log(loadSplitLine(tStart, tMenu, tLoad, tLive, peakPrivateMB(GAME_EXE.replace(/\.exe$/i, ''))));
  log(`ready: ${JSON.stringify((await agent('game_state')).result)}; focus: ${giveFocusBack()}; window ${focusGame() ? 'focused' : 'NOT focused'}`);
  // record the change set this run uses, so a later crash can be tied to it (crash-ledger.ts triage)
  log(execFileSync(process.execPath, [join(ROOT, 'tools', 'harness', 'crash-ledger.ts'), 'snapshot'], { windowsHide: true }).toString().trim());
}
