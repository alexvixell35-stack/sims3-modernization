// Player baseline guard (Rodney 2026-12-05, docs/handoff/player-baseline-1205.md): the Sims 3 user folder and Bin are a real player
// setup and the test baseline. His settings, mods, CC, saves and installed worlds must be exactly as before after every queue.
// queue.ts calls this around a whole queue (not in a TS3_SMOKE_PARENT child):
//   start: a record left by a killed queue is restored first; then record() copies his config files and lists Mods (sha256 for
//          files < 64 MB, size + mtime above), Saves, Library and InstalledWorlds into <QUEUE_DIR>/player-before (manifest last);
//          stage() MOVES the test saves / test worlds the queue names from the harness stores (game-copy/harness-saves,
//          game-copy/harness-worlds) into Saves / InstalledWorlds, staged names written to the manifest before each move; a name
//          that already exists in his folder is never staged (his copy wins, logged).
//   end:   restore() puts back every config file whose bytes changed, moves every Saves / InstalledWorlds entry that was not there at
//          the start (staged ones and saves the jobs wrote) back into the store, never deletes anything, and compares Mods / Library /
//          Saves / InstalledWorlds with the start record. Config or move failures keep the record (the next queue start retries);
//          listing differences are reported (exit 1 of the queue) but do not block the next queue.
//   check(): compares his folder with the 12-05 snapshot (BASELINE_DIR: config copies + mods-manifest.tsv); informational, because
//          Rodney may change his own settings and mods later (the start record is the source of truth for the restore).
//   accept [--from-record <dir>]: makes the start record's config copies + Mods listing the new snapshot in BASELINE_DIR (mods-manifest.tsv
//          format; a Mods file's size comes from the record, or from the live file after its sha matches the record). The old snapshot
//          files go first to BASELINE_DIR/_prev-<yyyymmdd-hhmm>/ (nothing deleted). Refused while TS3W.exe or a queue.ts runs or a record
//          is pending, unless --from-record names a finished record (a copy of a start record dir: manifest.json + configs/).
//          Idle with no record pending (the normal case between queues): record() runs into a temp dir, accepts from it, deletes it.
//   node tools/harness/player-baseline.ts check | status | restore | accept   (restore: game must be closed)
//   node tools/harness/player-baseline.ts --self-check                 temp dirs only
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { appendFileSync, copyFileSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, renameSync, rmSync, statSync, utimesSync, writeFileSync, cpSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { homedir, tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { BIN, GAME_EXE } from './game-exe.ts';
import { MAIN_ROOT, QUEUE_DIR } from './hold.ts';
import { REWIND_ON } from './rewind-smoke.ts';
import { runsQueue } from './proc-role.ts';

export const USER = process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3');
export const BASELINE_DIR = process.env.TS3_PLAYER_BASELINE ?? 'D:/Sims3-backup/baseline-player-1205';
// Bin snapshots (tools/turbo-compat.ts) taken before this hold the old test Bin: never restored over the player baseline
export const BASELINE_AT = '2026-12-05T06:26:00Z';
export const RECORD_DIR = join(QUEUE_DIR, 'player-before');
export const SAVE_STORE = process.env.TS3_SAVE_STORE ?? join(MAIN_ROOT, 'game-copy', 'harness-saves');
export const WORLD_STORE = process.env.TS3_WORLD_STORE ?? join(MAIN_ROOT, 'game-copy', 'harness-worlds');
const BIN_CONFIGS = ['Default.ini', 'Sims3.ini', 'Sims3Launcher.ini', 'Sims3Performance.ini', 'bridge.conf', '.trex/bridge.conf', 'dxvk.conf', 'imgui.ini', 'ts3native.ini', 'ts3native-vram.ini'];
// [label = path inside the snapshot dir, absolute path]
export const configFiles = (user = USER, bin = BIN): [string, string][] => [['top/Options.ini', join(user, 'Options.ini')],
  ['Apex Radiance/ApexRadiance.toml', join(user, 'Apex Radiance', 'ApexRadiance.toml')], ['S3SS/S3SS.toml', join(user, 'S3SS', 'S3SS.toml')],
  ...BIN_CONFIGS.map(f => [`Bin/${f}`, join(bin, f)] as [string, string])];
// harness-managed Mods dirs with their own manifests (queue.ts ccSet / modSet), restored before this runs
const MODS_SKIP = /^Packages\/(cc-synth|mod-set)(\/|$)/i;
const BIG = 64 << 20;

const sha = (p: string) => createHash('sha256').update(readFileSync(p)).digest('hex');
const names = (d: string) => existsSync(d) ? readdirSync(d).sort() : [];
export function modsList(mods: string): Record<string, string> {
  const out: Record<string, string> = {};
  if (!existsSync(mods)) return out;
  for (const e of readdirSync(mods, { recursive: true, withFileTypes: true })) {
    if (!e.isFile()) continue;
    const p = join(e.parentPath, e.name), rel = p.slice(mods.length + 1).replace(/\\/g, '/');
    if (MODS_SKIP.test(rel)) continue;
    const s = statSync(p);
    out[rel] = s.size < BIG ? `sha ${sha(p)}` : `size ${s.size} mtime ${Math.round(s.mtimeMs)}`;
  }
  return out;
}
type Rec = { time: string; user: string; bin: string; configs: Record<string, string | null>; mods: Record<string, string>; saves: string[]; library: string[]; worlds: string[]; staged: { kind: 'saves' | 'worlds'; name: string }[] };
const mf = (dir: string) => join(dir, 'manifest.json');
export const pending = (dir = RECORD_DIR) => existsSync(mf(dir));
const load = (dir: string) => JSON.parse(readFileSync(mf(dir), 'utf8')) as Rec;
const save = (dir: string, r: Rec) => writeFileSync(mf(dir), JSON.stringify(r, null, 1));

export function record(dir = RECORD_DIR, user = USER, bin = BIN): string {
  if (pending(dir)) throw new Error(`player record of an unfinished queue exists: ${mf(dir)} (restore it first)`);
  rmSync(dir, { recursive: true, force: true }); mkdirSync(join(dir, 'configs'), { recursive: true });
  const configs: Record<string, string | null> = {};
  for (const [label, p] of configFiles(user, bin)) {
    if (!existsSync(p)) { configs[label] = null; continue; }
    const to = join(dir, 'configs', label); mkdirSync(dirname(to), { recursive: true }); copyFileSync(p, to);
    configs[label] = sha(to);
    if (sha(p) !== configs[label]) throw new Error(`player record: ${label} changed while copied`);
  }
  const r: Rec = { time: new Date().toISOString(), user, bin, configs, mods: modsList(join(user, 'Mods')), saves: names(join(user, 'Saves')),
    library: names(join(user, 'Library')), worlds: names(join(user, 'InstalledWorlds')), staged: [] };
  save(dir, r);
  return `player record: ${Object.values(configs).filter(Boolean).length} config files, ${Object.keys(r.mods).length} Mods files, ${r.saves.length} saves, ${r.worlds.length} worlds, ${r.library.length} Library files`;
}

// store entries (X.sims3 / X.world, never *.backup) whose base name is a whole token of the text (queue json + its repros)
export function wanted(text: string, store: string): string[] {
  const esc = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  return names(store).filter(n => /\.(sims3|world)$/i.test(n)).filter(n => {
    const base = n.replace(/\.(sims3|world)$/i, '');
    return new RegExp(`(^|[^\\w-])${esc(base)}(\\.(sims3|world))?(?![\\w-])`).test(text);
  });
}
const moveEntry = (from: string, to: string) => {
  mkdirSync(dirname(to), { recursive: true });
  try { renameSync(from, to); } catch (e: any) { if (e.code !== 'EXDEV') throw e; cpSync(from, to, { recursive: true }); rmSync(from, { recursive: true, force: true }); }
};
// moves wanted store entries in; returns log text
export function stage(kind: 'saves' | 'worlds', want: string[], store: string, dir = RECORD_DIR): string {
  const r = load(dir), dest = join(r.user, kind === 'saves' ? 'Saves' : 'InstalledWorlds'), mine = new Set(kind === 'saves' ? r.saves : r.worlds);
  const done: string[] = [], kept: string[] = [];
  for (const n of want) {
    if (mine.has(n) || existsSync(join(dest, n))) { kept.push(n); continue; }
    r.staged.push({ kind, name: n }); save(dir, r); // manifest before the move
    moveEntry(join(store, n), join(dest, n)); done.push(n);
  }
  return `staged ${kind}: ${done.join(', ') || 'none'}${kept.length ? `; already in the player folder, left as is: ${kept.join(', ')}` : ''}`;
}

export function restore(dir = RECORD_DIR, stores = { saves: SAVE_STORE, worlds: WORLD_STORE }): { line: string; problems: string[]; diffs: string[] } {
  const r = load(dir), problems: string[] = [], diffs: string[] = [], put: string[] = [], back: string[] = [];
  for (const [label, p] of configFiles(r.user, r.bin)) {
    const want = r.configs[label];
    if (!want) continue; // absent at the start: a file the game made is left alone
    if (existsSync(p) && sha(p) === want) continue;
    try { mkdirSync(dirname(p), { recursive: true }); copyFileSync(join(dir, 'configs', label), p); } catch (e) { problems.push(`${label}: ${String(e).split('\n')[0]}`); continue; }
    if (sha(p) !== want) problems.push(`${label}: read-back differs`); else put.push(label);
  }
  for (const kind of ['saves', 'worlds'] as const) {
    const live = join(r.user, kind === 'saves' ? 'Saves' : 'InstalledWorlds'), start = new Set(kind === 'saves' ? r.saves : r.worlds), store = stores[kind];
    for (const n of names(live)) {
      if (start.has(n)) continue;
      // a staged entry goes back to its store name; a new one too, unless the store holds that name (then out-<time>/)
      const to = existsSync(join(store, n)) ? join(store, `out-${r.time.replace(/[:.]/g, '')}`, n) : join(store, n);
      try { moveEntry(join(live, n), to); back.push(n); } catch (e) { problems.push(`${kind} ${n} not moved to ${store}: ${String(e).split('\n')[0]}`); }
    }
    for (const n of start) if (!existsSync(join(live, n))) problems.push(`${kind} ${n} of the player folder is GONE (record ${dir})`);
  }
  const mods = modsList(join(r.user, 'Mods'));
  for (const [rel, v] of Object.entries(r.mods)) if (mods[rel] !== v) diffs.push(`Mods/${rel} ${mods[rel] ? 'changed' : 'missing'}`);
  for (const rel of Object.keys(mods)) if (!(rel in r.mods)) diffs.push(`Mods/${rel} new`);
  const lib = names(join(r.user, 'Library'));
  for (const n of lib) if (!r.library.includes(n)) diffs.push(`Library/${n} new`);
  for (const n of r.library) if (!lib.includes(n)) diffs.push(`Library/${n} missing`);
  if (!problems.length) rmSync(dir, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 });
  const line = `player restore: ${put.length} config file(s) put back${put.length ? ` (${put.join(', ')})` : ''}, ${back.length} test save/world entr${back.length === 1 ? 'y' : 'ies'} moved to the stores${problems.length ? `; PROBLEMS (record kept): ${problems.join('; ')}` : ''}${diffs.length ? `; BASELINE DIFF ${diffs.length}: ${diffs.slice(0, 8).join(', ')}` : '; Mods + Library equal the start'}`;
  return { line, problems, diffs };
}

// Bin state player-rewind (docs/270 §41): the player Bin's own Apex 4.3.6 bridge pair already has rewind mode (bridge patch 0015,
// native/remix-bridge equal to our fork's), so the state is only `rewindMode = True` in both bridge.conf copies. Set by queue.ts
// after the player record (the record holds both confs), put back by restore() like every config: queue end, exit handler,
// chain.ts after each queue, the next queue start after a kill.
export const REWIND_MAX_KEPT_MB = 4096;
export const REWIND_CAP = /^[ \t]*rewindMaxKeptMB[ \t]*=/m;
export const REWIND_CONFS = ['bridge.conf', '.trex/bridge.conf'];
export const rewindPairWhy = (bin = BIN) => ['d3d9.dll', '.trex/NvRemixBridge.exe'].map(f => !existsSync(join(bin, f)) ? `no Bin ${f}` : readFileSync(join(bin, f)).includes('Bridge_Rewind') ? '' : `Bin ${f} has no rewind mode`).filter(Boolean).join(', ');
export function playerRewindOn(dir = RECORD_DIR): string {
  if (!pending(dir)) throw new Error('no player record (the guard records the Bin confs first)');
  const r = load(dir), why = rewindPairWhy(r.bin);
  if (why) throw new Error(why);
  const miss = REWIND_CONFS.filter(c => !r.configs[`Bin/${c}`]);
  if (miss.length) throw new Error(`the player record has no ${miss.map(c => `Bin/${c}`).join(', ')}, so it could not be put back (a guard of an older chain.ts?)`);
  for (const c of REWIND_CONFS) {
    const p = join(r.bin, c);
    if (!REWIND_ON.test(readFileSync(p, 'utf8'))) appendFileSync(p, '\r\nrewindMode = True\r\n');
    if (!REWIND_ON.test(readFileSync(p, 'utf8'))) throw new Error(`Bin ${c}: rewindMode = True not read back`);
    // a menu-prefix group snapshots at the main menu; the world load then pushed the 1 GB default over (12-06: every group fell back to fresh)
    if (!REWIND_CAP.test(readFileSync(p, 'utf8'))) appendFileSync(p, `\r\nrewindMaxKeptMB = ${REWIND_MAX_KEPT_MB}\r\n`);
    if (!REWIND_CAP.test(readFileSync(p, 'utf8'))) throw new Error(`Bin ${c}: rewindMaxKeptMB not read back`);
  }
  return 'Bin state player-rewind: rewindMode = True and rewindMaxKeptMB = 4096 in Bin\\bridge.conf and Bin\\.trex\\bridge.conf (the player\'s bridge pair; both put back at the queue end)';
}

// ts3probe.py mutes these 8 Options.ini keys before every launch (Rodney accepted it, 2026-12-10): never drift
const AUDIO_KEYS = /^\s*(voice|soundfx|ambient|music)(level|mute)\s*=/i;
export const noAudio = (b: Buffer, label: string) => /Options\.ini$/.test(label) ? Buffer.from(b.toString('latin1').split(/(?<=\n)/).filter(l => !AUDIO_KEYS.test(l)).join(''), 'latin1') : b;

// his folder vs the 12-05 snapshot: config bytes + mods-manifest.tsv (size<TAB>date<TAB>./rel); '' lines = equal
export function check(base = BASELINE_DIR, user = USER, bin = BIN): string[] {
  if (!existsSync(base)) return [`no baseline snapshot at ${base}`];
  const out: string[] = [];
  for (const [label, p] of configFiles(user, bin)) {
    const s = join(base, label);
    if (!existsSync(s)) continue;
    if (!existsSync(p)) out.push(`${label} missing`); else if (!noAudio(readFileSync(p), label).equals(noAudio(readFileSync(s), label))) out.push(`${label} differs from the snapshot`);
  }
  const mfst = join(base, 'mods-manifest.tsv');
  if (existsSync(mfst)) {
    const want = new Map(readFileSync(mfst, 'utf8').split(/\r?\n/).filter(Boolean).map(l => l.split('\t')).map(([size, , rel]) => [rel.replace(/^\.\//, ''), Number(size)] as [string, number]));
    const mods = join(user, 'Mods'), have = new Map<string, number>();
    if (existsSync(mods)) for (const e of readdirSync(mods, { recursive: true, withFileTypes: true })) if (e.isFile()) have.set(join(e.parentPath, e.name).slice(mods.length + 1).replace(/\\/g, '/'), statSync(join(e.parentPath, e.name)).size);
    for (const [rel, size] of want) if (have.get(rel) !== size) out.push(`Mods/${rel} ${have.has(rel) ? `size ${have.get(rel)} (snapshot ${size})` : 'missing'}`);
    for (const rel of have.keys()) if (!want.has(rel)) out.push(`Mods/${rel} not in the snapshot manifest`);
  }
  return out;
}
// "<image>|<command line>" lines of the game exe and of a node that really runs queue.ts (Linux ps: no image, the command line only)
// mutant: ["baseline busy: queue.ts named only", "runsQueue(l.replace(/^node\\.exe\\|/i, ''))", "/queue\\.ts/.test(l)"]
export const busyLines = (out: string, exe = GAME_EXE) => out.split(/\r?\n/).filter(l => l.toLowerCase().startsWith(exe.toLowerCase() + '|') || (process.platform !== 'win32' && l.includes(exe)) || runsQueue(l.replace(/^node\.exe\|/i, '')));
// mutant: ["only the Steam exe counts as the game", "$_.Name -eq '${exe}'", "$_.Name -eq 'TS3W.exe'"]
// 180 s: a PC at 100% CPU needs more than 30 s for the query (normally ~1 s). A failed query returns text, never '' (= not running).
const running = (exe = GAME_EXE, timeout = 180_000, exec: typeof execFileSync = execFileSync): string => { // the game or a queue.ts process, '' when none
  try {
    const out = process.platform === 'win32'
      ? exec('powershell', ['-NoProfile', '-Command', `Get-CimInstance Win32_Process | Where-Object { $_.Name -eq '${exe}' -or ($_.Name -eq 'node.exe' -and $_.CommandLine -match 'queue\\.ts') } | ForEach-Object { "$($_.Name)|$($_.CommandLine)" }`], { timeout, windowsHide: true }).toString()
      : exec('ps', ['-eo', 'args'], { timeout, windowsHide: true }).toString();
    return busyLines(out, exe).map(l => l.split('|')[0].slice(0, 200)).join('\n').trim();
  } catch (e) { return `process list failed: ${String(e).split('\n')[0]}`; }
};
const stamp = (d = new Date()) => { const p = (n: number) => String(n).padStart(2, '0'); return `${d.getFullYear()}${p(d.getMonth() + 1)}${p(d.getDate())}-${p(d.getHours())}${p(d.getMinutes())}`; };
// start record -> new snapshot; the old snapshot files move to _prev-<stamp>/ first. Returns a log line.
export function accept(fromRecord: string | undefined, base = BASELINE_DIR, o: { user?: string; bin?: string; busy?: string; now?: Date; recordDir?: string } = {}): string {
  if (!fromRecord) {
    const b = o.busy ?? running();
    if (b || pending(o.recordDir ?? RECORD_DIR)) throw new Error(`accept needs --from-record <finished record dir> while a queue or the game runs or a record is pending (${b ? b.replace(/\s+/g, ' ') : 'record pending'})`);
    // idle, no record: take a fresh one now, accept from it, drop it
    const tmp = mkdtempSync(join(tmpdir(), 'ts3-player-accept-'));
    try { record(join(tmp, 'rec'), o.user ?? USER, o.bin ?? BIN); return accept(join(tmp, 'rec'), base, o); } finally { rmSync(tmp, { recursive: true, force: true }); }
  }
  const dir = fromRecord;
  if (!existsSync(mf(dir))) throw new Error(`no start record at ${dir}`);
  const r = load(dir), mods = join(o.user ?? r.user, 'Mods'), rows: string[] = [];
  for (const [rel, v] of Object.entries(r.mods)) {
    const m = /^size (\d+) mtime (\d+)/.exec(v), live = join(mods, rel);
    if (m) { rows.push(`${m[1]}\t${new Date(Number(m[2])).toISOString().slice(0, 10)}\t./${rel}`); continue; }
    if (!existsSync(live) || `sha ${sha(live)}` !== v) throw new Error(`Mods/${rel} no longer equals the record: nothing accepted`);
    rows.push(`${statSync(live).size}\t${statSync(live).mtime.toISOString().slice(0, 10)}\t./${rel}`);
  }
  const labels = Object.entries(r.configs).filter(([, h]) => h).map(([l]) => l), prev = join(base, `_prev-${stamp(o.now)}`);
  mkdirSync(prev, { recursive: true });
  for (const l of [...labels, 'mods-manifest.tsv']) if (existsSync(join(base, l))) { mkdirSync(dirname(join(prev, l)), { recursive: true }); renameSync(join(base, l), join(prev, l)); }
  for (const l of labels) { mkdirSync(dirname(join(base, l)), { recursive: true }); copyFileSync(join(dir, 'configs', l), join(base, l)); }
  writeFileSync(join(base, 'mods-manifest.tsv'), rows.sort().join('\n') + '\n');
  return `accepted ${labels.length} config files + ${rows.length} Mods files as the baseline in ${base}; old ones in ${prev}`;
}
// around one queue (chain.ts for every queue it runs, whatever the worktree's queue.ts; queue.ts when started by hand):
// a killed run's record back first (throws when that fails), check line, record, stage what the queue file or its repros name
export function guardStart(queueFile: string, root: string, o = { dir: RECORD_DIR, stores: { saves: SAVE_STORE, worlds: WORLD_STORE }, user: USER, bin: BIN, base: BASELINE_DIR }): string[] {
  const { dir, stores } = o;
  const lines: string[] = [];
  if (pending(dir)) {
    const r = restore(dir, stores); lines.push(`${r.line} (an earlier queue was killed)`);
    if (r.problems.length) throw new Error(`player record of an earlier run could not be restored (${r.problems.join('; ')}): fix by hand, node tools/harness/player-baseline.ts restore`);
  }
  const q = readFileSync(queueFile, 'utf8');
  let repros: { id: string }[] = []; try { repros = JSON.parse(readFileSync(join(root, 'tools', 'harness', 'repros.json'), 'utf8')); } catch { /* no repros file */ }
  const text = q + JSON.stringify(repros.filter(r => q.includes(`"${r.id}"`)));
  lines.push(checkLine(o.base, o.user, o.bin), record(dir, o.user, o.bin), stage('saves', wanted(text, stores.saves), stores.saves, dir), stage('worlds', wanted(text, stores.worlds), stores.worlds, dir));
  return lines;
}
export const checkLine = (base = BASELINE_DIR, user = USER, bin = BIN) => { const c = check(base, user, bin); return `player baseline check vs ${base}: ${c.length ? `${c.length} difference(s): ${c.slice(0, 8).join(', ')}` : 'configs and Mods equal the snapshot'}`; };

function selfCheck() {
  const d = mkdtempSync(join(tmpdir(), 'ts3-player-')), user = join(d, 'user'), bin = join(d, 'bin'), rec = join(d, 'rec'), ss = join(d, 'ss'), ws = join(d, 'ws');
  const put = (p: string, s: string) => { mkdirSync(dirname(p), { recursive: true }); writeFileSync(p, s); };
  try {
    put(join(user, 'Options.ini'), 'fullscreen = 1'); put(join(user, 'S3SS', 'S3SS.toml'), 'a=1'); put(join(bin, 'dxvk.conf'), 'x');
    put(join(user, 'Mods', 'Packages', 'his.package'), 'cc'); put(join(user, 'Mods', 'Packages', 'cc-synth', 'gen.package'), 'g');
    put(join(user, 'Saves', 'Starlight Shores.sims3', 'Meta.data'), 'his'); put(join(user, 'InstalledWorlds', 'Riverview.world'), 'w');
    put(join(ss, 'Baseline-BP.sims3', 'Meta.data'), 'bp'); put(join(ss, 'Baseline-BP-fresh.sims3', 'Meta.data'), 'f'); put(join(ss, 'Baseline-BP.sims3.backup', 'Meta.data'), 'b');
    put(join(ss, 'Starlight Shores.sims3', 'Meta.data'), 'store copy'); put(join(ws, 'AtlasP0thin_4096.world'), 'a'); put(join(ws, 'AtlasPondSet_r00_01.world'), 'r');
    // token match: whole names only, extension optional, .backup never
    assert.deepEqual(wanted('{"save":"Baseline-BP","x":"Starlight Shores.sims3"}', ss), ['Baseline-BP.sims3', 'Starlight Shores.sims3']);
    assert.deepEqual(wanted('save Baseline-BP-fresh', ss), ['Baseline-BP-fresh.sims3'], 'Baseline-BP is not a token of Baseline-BP-fresh');
    assert.deepEqual(wanted('"file":"AtlasP0thin_4096.world" AtlasPondSet', ws), ['AtlasP0thin_4096.world'], 'AtlasPondSet is not AtlasPondSet_r00_01');
    assert.match(record(rec, user, bin), /3 config files, 1 Mods files, 1 saves, 1 worlds/);
    assert.throws(() => record(rec, user, bin), /unfinished queue/);
    assert.match(stage('saves', ['Baseline-BP.sims3', 'Starlight Shores.sims3'], ss, rec), /staged saves: Baseline-BP.sims3; already in the player folder, left as is: Starlight Shores.sims3/);
    assert.match(stage('worlds', ['AtlasP0thin_4096.world'], ws, rec), /staged worlds: AtlasP0thin_4096.world/);
    assert.ok(!existsSync(join(ss, 'Baseline-BP.sims3')) && existsSync(join(user, 'Saves', 'Baseline-BP.sims3', 'Meta.data')), 'staging moves');
    assert.equal(readFileSync(join(user, 'Saves', 'Starlight Shores.sims3', 'Meta.data'), 'utf8'), 'his', 'his save untouched');
    // a run: configs rewritten, a save written, a CC file gone, ts3agent left, a cc-synth file (own manifest) ignored
    put(join(user, 'Options.ini'), 'fullscreen = 0'); put(join(bin, 'dxvk.conf'), 'y'); put(join(user, 'Saves', 'Scratch.sims3', 'Meta.data'), 's');
    put(join(user, 'Mods', 'Packages', 'ts3agent.package'), 'a'); put(join(user, 'Mods', 'Packages', 'cc-synth', 'gen2.package'), 'g');
    const r = restore(rec, { saves: ss, worlds: ws });
    assert.deepEqual(r.problems, []);
    assert.deepEqual(r.diffs, ['Mods/Packages/ts3agent.package new']);
    assert.match(r.line, /2 config file\(s\) put back .*3 test save\/world entries moved/);
    assert.equal(readFileSync(join(user, 'Options.ini'), 'utf8'), 'fullscreen = 1'); assert.equal(readFileSync(join(bin, 'dxvk.conf'), 'utf8'), 'x');
    assert.ok(existsSync(join(ss, 'Baseline-BP.sims3', 'Meta.data')) && existsSync(join(ss, 'Scratch.sims3')) && existsSync(join(ws, 'AtlasP0thin_4096.world')), 'back in the stores');
    assert.deepEqual(names(join(user, 'Saves')), ['Starlight Shores.sims3']); assert.deepEqual(names(join(user, 'InstalledWorlds')), ['Riverview.world']);
    assert.ok(!pending(rec), 'record gone after a clean restore');
    // a name the store already holds goes to out-<time>/, never over the store copy
    record(rec, user, bin); put(join(user, 'Saves', 'Scratch.sims3', 'Meta.data'), 's2'); restore(rec, { saves: ss, worlds: ws });
    assert.equal(readFileSync(join(ss, 'Scratch.sims3', 'Meta.data'), 'utf8'), 's');
    assert.ok(names(ss).some(n => n.startsWith('out-')));
    // his save gone = problem, record kept
    record(rec, user, bin); rmSync(join(user, 'Saves', 'Starlight Shores.sims3'), { recursive: true });
    assert.match(restore(rec, { saves: ss, worlds: ws }).problems.join(), /Starlight Shores.sims3 of the player folder is GONE/); assert.ok(pending(rec));
    // big files: size + mtime
    rmSync(rec, { recursive: true }); const big = join(user, 'Mods', 'Packages', 'big.package'); put(big, ''); writeFileSync(big, Buffer.alloc(BIG)); utimesSync(big, 1, 1);
    assert.equal(modsList(join(user, 'Mods'))['Packages/big.package'], `size ${BIG} mtime 1000`);
    // guardStart: stages what the queue or its repros name, restores a killed record first
    rmSync(big); writeFileSync(join(d, 'q.json'), '{"jobs":[{"save":"menu","run":{"repro":"r1"}}]}'); put(join(d, 'root', 'tools', 'harness', 'repros.json'), '[{"id":"r1","save":"Baseline-BP","steps":[{"args":{"file":"AtlasP0thin_4096.world"}}]}]');
    const go = { dir: rec, stores: { saves: ss, worlds: ws }, user, bin, base: join(d, 'nobase') };
    assert.match(guardStart(join(d, 'q.json'), join(d, 'root'), go).join('|'), /no baseline snapshot.*\|player record: .*\|staged saves: Baseline-BP\.sims3\|staged worlds: AtlasP0thin_4096\.world$/);
    assert.match(guardStart(join(d, 'q.json'), join(d, 'root'), go)[0], /2 test save\/world entries moved .*an earlier queue was killed/, 'killed record restored first');
    assert.deepEqual(restore(rec, go.stores).problems, []);
    // check vs a snapshot dir
    const base = join(d, 'base'); put(join(base, 'top', 'Options.ini'), 'fullscreen = 1'); put(join(base, 'Bin', 'dxvk.conf'), 'other');
    writeFileSync(join(base, 'mods-manifest.tsv'), `2\t2026-12-05\t./Packages/his.package\n5\t2026-12-05\t./Packages/gone.package\n`);
    const c = check(base, user, bin);
    assert.ok(c.includes('Bin/dxvk.conf differs from the snapshot') && c.includes('Mods/Packages/gone.package missing') && c.includes('Mods/Packages/ts3agent.package not in the snapshot manifest') && !c.some(x => /Options|his\.package/.test(x)), c.join('; '));
    // Options.ini: the 8 audio keys never count as drift, every other key does
    const ob = join(d, 'obase'), ou = join(d, 'ouser'); put(join(ob, 'top', 'Options.ini'), 'fullscreen = 1\r\nmusiclevel = 255\r\nvoicemute = 0\r\n'); put(join(ou, 'Options.ini'), 'fullscreen = 1\r\nmusiclevel = 0\r\nvoicemute = 1\r\n');
    assert.deepEqual(check(ob, ou, join(d, 'nobin')).filter(x => /Options/.test(x)), [], 'audio-only change is not drift');
    put(join(ou, 'Options.ini'), 'fullscreen = 0\r\nmusiclevel = 0\r\nvoicemute = 1\r\n');
    assert.ok(check(ob, ou, join(d, 'nobin')).includes('top/Options.ini differs from the snapshot'), 'other key still drift');
    // Bin state player-rewind: both confs get rewindMode = True after the record, restore() puts the player's bytes back
    const b2 = join(d, 'bin2'), r2 = join(d, 'rec2'), conf = 'client.targetProcess = TS3W.exe\r\n# rewindMode = True\r\n';
    put(join(b2, 'bridge.conf'), conf); put(join(b2, 'd3d9.dll'), 'MZ..Bridge_Rewind..'); put(join(b2, '.trex', 'NvRemixBridge.exe'), 'MZ..Bridge_Rewind..');
    assert.throws(() => playerRewindOn(r2), /no player record/);
    record(r2, user, b2);
    assert.throws(() => playerRewindOn(r2), /no Bin\/\.trex\/bridge\.conf/, 'a conf the record lacks is never changed');
    restore(r2, { saves: ss, worlds: ws }); put(join(b2, '.trex', 'bridge.conf'), conf); put(join(b2, 'd3d9.dll'), 'MZ stock');
    record(r2, user, b2);
    assert.throws(() => playerRewindOn(r2), /Bin d3d9\.dll has no rewind mode/);
    put(join(b2, 'd3d9.dll'), 'MZ..Bridge_Rewind..');
    assert.match(playerRewindOn(r2), /^Bin state player-rewind/);
    assert.ok(REWIND_CONFS.every(c => REWIND_ON.test(readFileSync(join(b2, c), 'utf8'))), 'both confs on');
    assert.match(playerRewindOn(r2), /player-rewind/, 'twice: no second line');
    assert.equal(readFileSync(join(b2, 'bridge.conf'), 'utf8').match(/^rewindMode/gm)!.length, 1);
    assert.ok(REWIND_CONFS.every(c => /^rewindMaxKeptMB = 4096\r?$/m.test(readFileSync(join(b2, c), 'utf8'))) && readFileSync(join(b2, 'bridge.conf'), 'utf8').match(/^rewindMaxKeptMB/gm)!.length === 1, 'cap set once in both confs');
    const rr = restore(r2, { saves: ss, worlds: ws });
    assert.match(rr.line, /2 config file\(s\) put back \(Bin\/bridge\.conf, Bin\/\.trex\/bridge\.conf\)/);
    assert.ok(REWIND_CONFS.every(c => readFileSync(join(b2, c), 'utf8') === conf), 'player confs back byte for byte');
    // accept: record -> snapshot, old files kept in _prev-*, drift gone; busy refused without --from-record; a Mods file that moved refuses
    const ar = join(d, 'accrec'); rmSync(base, { recursive: true });
    put(join(base, 'top', 'Options.ini'), 'old'); put(join(base, 'mods-manifest.tsv'), '1\t2026-01-01\t./old.package\n');
    put(join(user, 'Mods', 'Packages', 'ts3agent.package'), 'agent'); put(join(user, 'Options.ini'), 'fullscreen = 0');
    record(ar, user, bin); assert.throws(() => accept(undefined, base, { user, busy: 'TS3W.exe' }), /--from-record/);
    { const own = process.platform === 'win32' ? 'powershell.exe' : 'ps'; const got = running(own); assert.ok(got.includes(own), `running() finds the process name it is given (here the query itself), not only TS3W.exe: got '${got}'`); }
    // stubbed query on a loaded PC: it answers after 60 s, so a shorter limit times out
    const slow = ((_c: string, _a: string[], p: { timeout: number }) => { if (p.timeout < 60_000) throw new Error('spawnSync ETIMEDOUT'); return Buffer.from('TS3W.exe|"C:/G/TS3W.exe"\n'); }) as unknown as typeof execFileSync;
    assert.notEqual(running('TS3W.exe', undefined, slow).match(/TS3W/), null, 'running() waits long enough for a loaded PC');
    assert.match(running('TS3W.exe', 1, slow), /^process list failed: .*ETIMEDOUT/, 'a timed-out query is not "not running"');
    assert.throws(() => accept(undefined, base, { user, busy: running('TS3W.exe', 1, slow) }), /--from-record/);
    assert.match(accept(ar, base, { user, now: new Date(2026, 11, 7, 6, 45) }), /accepted 3 config files \+ 2 Mods files .*_prev-20261207-0645/);
    assert.equal(readFileSync(join(base, 'top', 'Options.ini'), 'utf8'), 'fullscreen = 0'); assert.equal(readFileSync(join(base, '_prev-20261207-0645', 'top', 'Options.ini'), 'utf8'), 'old');
    assert.ok(existsSync(join(base, '_prev-20261207-0645', 'mods-manifest.tsv')));
    rmSync(join(user, 'Mods', 'Packages', 'cc-synth'), { recursive: true }); // check() has no MODS_SKIP
    assert.deepEqual(check(base, user, bin), [], 'check equals after accept');
    // idle accept without a record: fresh temp record, snapshot updated, temp dir gone, no record left behind
    put(join(user, 'Options.ini'), 'fullscreen = 2'); const tb = readdirSync(tmpdir()).filter(n => n.startsWith('ts3-player-accept-')).length;
    assert.match(accept(undefined, base, { user, bin, busy: "", recordDir: join(d, "none"), now: new Date(2026, 11, 7, 6, 46) }), /accepted 3 config files .*_prev-20261207-0646/);
    assert.equal(readFileSync(join(base, 'top', 'Options.ini'), 'utf8'), 'fullscreen = 2'); assert.equal(readdirSync(tmpdir()).filter(n => n.startsWith('ts3-player-accept-')).length, tb, 'temp record removed');
    put(join(user, 'Mods', 'Packages', 'his.package'), 'changed'); assert.throws(() => accept(ar, base, { user }), /no longer equals the record/);
    // killed queue: Bin conf still holds rewindMode, the pending record holds the player's conf without it; guardStart puts it back, then player-rewind turns on again
    record(r2, user, b2); put(join(b2, 'bridge.conf'), conf + 'rewindMode = True\r\n'); assert.ok(pending(r2));
    guardStart(join(d, 'q.json'), join(d, 'root'), { dir: r2, stores: { saves: ss, worlds: ws }, user, bin: b2, base: join(d, 'nobase') });
    assert.ok(!REWIND_ON.test(readFileSync(join(b2, 'bridge.conf'), 'utf8')), 'the restore put the conf back without rewindMode');
    assert.match(playerRewindOn(r2), /^Bin state player-rewind/); assert.ok(REWIND_ON.test(readFileSync(join(b2, 'bridge.conf'), 'utf8')), 'player-rewind on after the resume restore');
    restore(r2, { saves: ss, worlds: ws });
    assert.deepEqual(busyLines('node.exe|node tools/harness/queue.ts a.json\r\nnode.exe|node tools/harness/gate-check.ts --run-mutants tools/harness/queue.ts\r\nTS3W.exe|"C:/G/TS3W.exe" -w\r\nnode.exe|"C:\\n\\node.exe" tools/harness/lead-queue.ts\r\n', 'TS3W.exe').map(l => l.slice(0, 36)), ['node.exe|node tools/harness/queue.ts', 'TS3W.exe|"C:/G/TS3W.exe" -w']);
    console.log('player-baseline self-check: OK');
  } finally { rmSync(d, { recursive: true, force: true }); }
}

if (import.meta.main) {
  const cmd = process.argv[2];
  if (cmd === '--self-check') selfCheck();
  else if (cmd === 'check') { const c = check(); console.log(checkLine()); for (const l of c) console.log(`  ${l}`); process.exit(c.length ? 1 : 0); }
  else if (cmd === 'status') console.log(pending() ? `player record pending: ${mf(RECORD_DIR)} (a queue runs, or one was killed: restore with the game closed)` : 'no player record pending');
  else if (cmd === 'restore') { if (!pending()) { console.log('no player record pending'); process.exit(0); } const r = restore(); console.log(r.line); process.exit(r.problems.length ? 1 : 0); }
  else if (cmd === 'accept') { const i = process.argv.indexOf('--from-record'); try { console.log(accept(i > 0 ? process.argv[i + 1] : undefined)); } catch (e: any) { console.error(e.message); process.exit(1); } }
  else { console.error('usage: node tools/harness/player-baseline.ts check | status | restore | accept [--from-record <dir>] | --self-check'); process.exit(2); }
}
