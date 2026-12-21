// Linux: run The Sims 3 under Proton's new WoW64 mode (64-bit Wine, 32-bit game) from an existing 32-bit Wine install, so
// the game's 4 GB holds no Linux libraries, heaps or thread stacks (docs/2108, docs/902 §5). The old prefix is only read;
// the game folder and the user folder are linked, not copied. Rollback = delete what this wrote.
//   node tools/setup/proton-wow64.ts setup --game <dir> [--proton <dir>] [--prefix <dir>] [--launcher <file>] [--desktop WxH|none] [--dry-run]
//        <dir> = the install folder that holds game/prefix (the 32-bit prefix), as a Wine package with a `start` script has.
//        --proton: the Proton 11+ folder (default: newest "Proton 1x*" under the Steam library); --prefix: the new prefix
//        (default <dir>/game/prefix-wow64); --launcher: the start script to write (default <dir>/start-wow64).
//        New 64-bit prefix (WINEARCH=wow64 wineboot), then from the old prefix: the game folder and every other non-system
//        drive_c folder (links), the user folder (link + the same Personal registry value, so the game finds the same
//        Documents folder), the game's registry keys (imported 32-bit, Wow6432Node), Wine DLL overrides and driver
//        values, and every native 32-bit DLL in system32 (DXVK, d3dx9, OpenAL: copied into syswow64). Proton's own vkd3d
//        DLLs are copied in too (wined3d needs them; the proton script normally does this, the launcher here runs
//        Proton's wine directly so the game keeps its own launch folder and HOME).
//   node tools/setup/proton-wow64.ts rollback --game <dir> [--prefix <dir>] [--launcher <file>]
//        delete the launcher and the new prefix (only the ones this wrote: marker file). The old prefix was never
//        changed, so the old `start` works as before.
//   --dry-run on any command: print every step, change nothing.
//   node tools/setup/proton-wow64.ts --self-check
// Linux only by nature (Proton). Refuses while TS3W.exe runs. Nothing is downloaded and nothing is bundled: every file comes
// from the user's own game install, old prefix and Proton.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { closeSync, copyFileSync, existsSync, lstatSync, mkdirSync, openSync, readdirSync, readFileSync, readSync, realpathSync, rmSync, statSync, symlinkSync, writeFileSync } from 'node:fs';
import { homedir, tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';

const MARK = '.proton-wow64.json';
// drive_c entries that belong to the prefix itself, never linked
const SYSTEM_ENTRIES = new Set(['windows', 'users', 'program files', 'program files (x86)', 'programdata']);
// registry keys brought over (key paths as in Wine's .reg files, relative to the hive)
export const HKLM_KEYS = [/^Software\\Electronic Arts(\\|$)/i, /^Software\\Sims[^\\]*(\\|$)/i, /^Software\\Microsoft\\DirectX$/i];
export const HKCU_KEYS = [/^Software\\Wine\\DllOverrides$/i, /^Software\\Wine\\Direct3D$/i, /^Software\\Wine\\AppDefaults(\\|$)/i,
  /^Software\\Wine\\X11 Driver$/i, /^Software\\Wine\\Drivers$/i, /^Software\\Electronic Arts(\\|$)/i];
const USF = 'Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\User Shell Folders';

const say = (s: string) => console.log(`proton-wow64: ${s}`);
const die = (s: string): never => { console.error(`proton-wow64: ${s}`); process.exit(1); };

// ---- Wine registry files (system.reg / user.reg, "WINE REGISTRY Version 2") ----
export type RegKey = { path: string; lines: string[] };
// decode a key name or string as Wine writes it: \\ \" \n \r \t \0 \xH..H (1-4 hex digits)
export function wineUnescape(s: string): string {
  let out = '';
  for (let i = 0; i < s.length; i++) {
    if (s[i] !== '\\' || i + 1 >= s.length) { out += s[i]; continue; }
    const c = s[++i];
    if (c === 'x') { const m = /^[0-9a-fA-F]{1,4}/.exec(s.slice(i + 1))!; out += String.fromCharCode(parseInt(m[0], 16)); i += m[0].length; }
    else out += ({ n: '\n', r: '\r', t: '\t', '0': '\0' } as Record<string, string>)[c] ?? c;
  }
  return out;
}
const regEscape = (s: string) => s.replace(/\\/g, '\\\\').replace(/"/g, '\\"');
// keys of a Wine .reg file; value lines kept raw (continuations joined), metadata lines (#time, #class) dropped
export function parseWineReg(text: string): RegKey[] {
  const keys: RegKey[] = []; let cur: RegKey | null = null; let pend = '';
  for (const raw of text.split(/\r?\n/)) {
    const line = pend ? pend + raw.trim() : raw; pend = '';
    if (cur && /\\$/.test(line) && !/^\[/.test(line)) { pend = line.slice(0, -1).trimEnd(); continue; }
    const k = /^\[(.*)\](?:\s+\d+)?\s*$/.exec(line);
    if (k) { cur = { path: wineUnescape(k[1]), lines: [] }; keys.push(cur); continue; }
    if (!cur || !line.trim() || line.startsWith('#') || line.startsWith(';')) continue;
    cur.lines.push(line.trim());
  }
  return keys;
}
const hexBytes = (b: Buffer) => [...b].map(x => x.toString(16).padStart(2, '0')).join(',');
// one Wine value line -> regedit 5.00 line (UTF-16 file): str(2)/str(7) become hex(2)/hex(7) in UTF-16LE
export function valueLine(line: string): string | null {
  const m = /^(@|"(?:[^"\\]|\\.)*")=(.*)$/.exec(line);
  if (!m) return null;
  const name = m[1] === '@' ? '@' : `"${regEscape(wineUnescape(m[1].slice(1, -1)))}"`;
  const v = m[2];
  const s = /^"((?:[^"\\]|\\.)*)"$/.exec(v);
  if (s) return `${name}="${regEscape(wineUnescape(s[1]))}"`;
  const t = /^str\((\d+)\):"((?:[^"\\]|\\.)*)"$/.exec(v);
  if (t) return `${name}=hex(${t[1]}):${hexBytes(Buffer.from(wineUnescape(t[2]) + '\0', 'utf16le'))}`;
  if (/^(dword:[0-9a-fA-F]{8}|hex(\([0-9a-fA-F]+\))?:[0-9a-fA-F,]*)$/.test(v)) return `${name}=${v}`;
  return null;
}
export function regExport(keys: RegKey[], root: string, want: RegExp[]): { text: string; n: number } {
  const out = ['Windows Registry Editor Version 5.00', ''];
  let n = 0;
  for (const k of keys) {
    if (!want.some(r => r.test(k.path))) continue;
    out.push(`[${root}\\${k.path}]`);
    for (const l of k.lines) { const v = valueLine(l); if (v) { out.push(v); n++; } }
    out.push('');
  }
  return { text: out.join('\r\n') + '\r\n', n };
}
export function regValue(keys: RegKey[], path: string, name: string): string | null {
  const k = keys.find(x => x.path.toLowerCase() === path.toLowerCase());
  for (const l of k?.lines ?? []) {
    const m = /^"((?:[^"\\]|\\.)*)"=(?:str\(\d+\):)?"((?:[^"\\]|\\.)*)"$/.exec(l);
    if (m && wineUnescape(m[1]).toLowerCase() === name.toLowerCase()) return wineUnescape(m[2]);
  }
  return null;
}

// the values of one key, decoded (string values only)
export function regValues(keys: RegKey[], path: string): [string, string][] {
  const k = keys.find(x => x.path.toLowerCase() === path.toLowerCase()), out: [string, string][] = [];
  for (const l of k?.lines ?? []) {
    const m = /^"((?:[^"\\]|\\.)*)"="((?:[^"\\]|\\.)*)"$/.exec(l);
    if (m) out.push([wineUnescape(m[1]), wineUnescape(m[2])]);
  }
  return out;
}
// DLL overrides that force native with no builtin fallback while no native copy exists (missing, broken link, or a Wine
// builtin/placeholder in the old system32 and none in the game folder): these get "builtin" in the new prefix. A Wine
// package can ship such a pair (d3dcompiler_47 = native, its file a link to the repacker's disk); the DLL then fails to
// load, and so does anything that imports it (ApexRadiance.asi imports D3DCOMPILER_47.dll; docs/2108 §1).
export function overrideFallbacks(overrides: [string, string][], hasNative: (dll: string) => boolean): string[] {
  return overrides.filter(([n, v]) => v.trim().toLowerCase() === 'native' && !hasNative(n.replace(/^\*/, '').toLowerCase())).map(([n]) => n);
}

// ---- files ----
// a Wine builtin or placeholder PE: the signature Wine writes after the DOS header
export function isWineBuiltin(head: Buffer): boolean {
  const s = head.toString('latin1');
  return s.includes('Wine builtin DLL') || s.includes('Wine placeholder DLL');
}
function head(f: string): Buffer { const b = Buffer.alloc(256); const fd = openSync(f, 'r'); try { readSync(fd, b, 0, 256, 0); } finally { closeSync(fd); } return b; }
const exists = (p: string) => { try { lstatSync(p); return true; } catch { return false; } };
// a TS3W.exe running in one of these prefixes (a process whose WINEPREFIX cannot be read counts as one)
const ts3Running = (prefixes: string[]) => {
  let pids: string[] = [];
  try { pids = execFileSync('pgrep', ['-f', '^[A-Za-z]:.*TS3W\\.exe'], { encoding: 'utf8' }).trim().split('\n').filter(p => p && Number(p) !== process.pid); } catch { return false; }
  return pids.some(p => {
    try {
      const wp = /(?:^|\0)WINEPREFIX=([^\0]*)/.exec(readFileSync(`/proc/${p}/environ`, 'latin1'))?.[1];
      return !wp || prefixes.includes(realpathSync(wp));
    } catch { return existsSync(`/proc/${p}`); }
  });
};
function findBin(driveC: string): string | null {
  const walk = (d: string, depth: number): string | null => {
    if (existsSync(join(d, 'TS3W.exe'))) return d;
    if (depth >= 4) return null;
    let ents: string[] = []; try { ents = readdirSync(d); } catch { return null; }
    for (const e of ents) {
      if (depth === 0 && SYSTEM_ENTRIES.has(e.toLowerCase()) && !/^program files/i.test(e)) continue;
      const p = join(d, e); try { if (!statSync(p).isDirectory()) continue; } catch { continue; }
      const r = walk(p, depth + 1); if (r) return r;
    }
    return null;
  };
  return walk(driveC, 0);
}
function defaultProton(): string | null {
  const lib = join(homedir(), '.local', 'share', 'Steam', 'steamapps', 'common');
  let ents: string[] = []; try { ents = readdirSync(lib); } catch { return null; }
  const ok = ents.filter(e => /^Proton (1[1-9]|[2-9]\d)/.test(e) && existsSync(join(lib, e, 'files', 'bin', 'wine'))).sort((a, b) => b.localeCompare(a, 'en', { numeric: true }));
  return ok.length ? join(lib, ok[0]) : null;
}

type Ctx = { game: string; old: string; prefix: string; launcher: string; proton: string; dry: boolean };
function wine(c: Ctx, args: string[], arch64 = true) {
  const env = { ...process.env, WINEPREFIX: c.prefix, WINEARCH: 'wow64', WINEDEBUG: '-all', WINEDLLOVERRIDES: 'mscoree,mshtml=' };
  const exe = join(c.proton, 'files', 'bin', 'wine');
  if (c.dry) { say(`dry: wine ${args.join(' ')}`); return; }
  execFileSync(exe, arch64 ? args : ['C:\\windows\\syswow64\\' + args[0], ...args.slice(1)], { env, stdio: ['ignore', 'ignore', 'inherit'] });
  execFileSync(join(c.proton, 'files', 'bin', 'wineserver'), ['-w'], { env });
}
const act = (c: Ctx, what: string, f: () => void) => { say(what); if (!c.dry) f(); };

function setup(c: Ctx, desktop: string) {
  const oc = join(c.old, 'drive_c');
  if (!existsSync(join(c.old, 'system.reg')) || !existsSync(oc)) die(`no Wine prefix at ${c.old}`);
  const sys = readFileSync(join(c.old, 'system.reg'), 'utf8'), usr = readFileSync(join(c.old, 'user.reg'), 'utf8');
  if (!/^#arch=win32$/m.test(sys)) say('WARN the old prefix is not marked #arch=win32; continuing (only read from it)');
  if (exists(c.prefix)) die(`${c.prefix} exists (rollback first, or pick --prefix)`);
  for (const sub of ['files/bin/wine', 'files/lib/vkd3d/i386-windows', 'files/lib/vkd3d/x86_64-windows']) if (!existsSync(join(c.proton, sub))) die(`${c.proton}: no ${sub} (Proton 11 or newer needed)`);
  const bin = findBin(oc) ?? die(`no TS3W.exe under ${oc}`);
  say(`old prefix ${c.old}, game ${bin}, Proton ${c.proton}`);

  act(c, `new 64-bit prefix ${c.prefix} (WINEARCH=wow64 wineboot -i)`, () => mkdirSync(c.prefix, { recursive: true }));
  wine(c, ['wineboot', '-i']);
  act(c, 'marker', () => writeFileSync(join(c.prefix, MARK), JSON.stringify({ by: 'tools/setup/proton-wow64.ts', old: c.old, proton: c.proton, launcher: c.launcher }, null, 1)));
  const nc = join(c.prefix, 'drive_c');

  // game and other non-system folders: links into the old drive_c
  for (const e of readdirSync(oc)) {
    const low = e.toLowerCase();
    if (low === 'program files') {
      for (const pe of readdirSync(join(oc, e))) if (!exists(join(nc, 'Program Files', pe))) act(c, `link Program Files/${pe}`, () => symlinkSync(join(oc, e, pe), join(nc, 'Program Files', pe)));
      continue;
    }
    if (SYSTEM_ENTRIES.has(low) || exists(join(nc, e))) continue;
    act(c, `link ${e}`, () => symlinkSync(join(oc, e), join(nc, e)));
  }

  // user folder: Public/Documents/Electronic Arts, and the same Personal value as the old prefix
  const pubEA = join(oc, 'users', 'Public', 'Documents', 'Electronic Arts');
  if (existsSync(pubEA)) act(c, 'link users/Public/Documents/Electronic Arts', () => { mkdirSync(join(nc, 'users', 'Public', 'Documents'), { recursive: true }); if (!exists(join(nc, 'users', 'Public', 'Documents', 'Electronic Arts'))) symlinkSync(pubEA, join(nc, 'users', 'Public', 'Documents', 'Electronic Arts')); });
  const uk = parseWineReg(usr);
  const personal = regValue(uk, USF, 'Personal');
  const personalAbs = regValue(uk, 'Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Shell Folders', 'Personal');
  if (personal && /^%USERPROFILE%\\[^\\]+$/i.test(personal)) {
    const leaf = personal.split('\\')[1];
    const oldUser = /^C:\\users\\([^\\]+)\\/i.exec(personalAbs ?? '')?.[1];
    const oldDocs = oldUser ? join(oc, 'users', oldUser, leaf) : null;
    const oldEA = oldDocs && existsSync(join(oldDocs, 'Electronic Arts')) ? realpathSync(join(oldDocs, 'Electronic Arts')) : null;
    act(c, `Personal = ${personal} (as the old prefix)${oldEA ? `, Electronic Arts linked to ${oldEA}` : ', not present: the game uses Public Documents'}`, () => {
      const nu = readdirSync(join(nc, 'users')).find(u => u !== 'Public') ?? die('new prefix has no user folder');
      const nd = join(nc, 'users', nu, leaf);
      if (oldEA) { mkdirSync(nd, { recursive: true }); if (!exists(join(nd, 'Electronic Arts'))) symlinkSync(oldEA, join(nd, 'Electronic Arts')); }
      else if (exists(nd) && !readdirSync(nd).length) rmSync(nd, { recursive: true });
    });
    wine(c, ['reg', 'add', `HKCU\\${USF}`, '/v', 'Personal', '/t', 'REG_EXPAND_SZ', '/d', personal, '/f']);
  } else say(`WARN old Personal value ${JSON.stringify(personal)} is not %USERPROFILE%\\<folder>: left at the Proton default; check where the game's user folder lands`);

  // registry: game keys 32-bit (syswow64 regedit -> Wow6432Node), Wine settings for the user
  const tmp = join(tmpdir(), `proton-wow64-${process.pid}`); mkdirSync(tmp, { recursive: true });
  const lm = regExport(parseWineReg(sys), 'HKEY_LOCAL_MACHINE', HKLM_KEYS), cu = regExport(uk, 'HKEY_CURRENT_USER', HKCU_KEYS);
  for (const [n, r, arch64] of [['hklm', lm, false], ['hkcu', cu, true]] as const) {
    const f = join(tmp, `${n}.reg`);
    writeFileSync(f, Buffer.concat([Buffer.from([0xff, 0xfe]), Buffer.from(r.text, 'utf16le')]));
    say(`registry ${n}: ${r.n} values${arch64 ? '' : ' (32-bit view)'}`);
    wine(c, ['regedit.exe', '/S', 'Z:' + f.replace(/\//g, '\\')], arch64);
  }
  rmSync(tmp, { recursive: true, force: true });
  // the X11 driver, as the i386 package uses (the tested setup; docs/902 §5: a WoW64 Wine that picked Wayland crashed)
  if (!regValue(uk, 'Software\\Wine\\Drivers', 'Graphics')) wine(c, ['reg', 'add', 'HKCU\\Software\\Wine\\Drivers', '/v', 'Graphics', '/d', 'x11', '/f']);

  // native 32-bit DLLs of the old system32 (DXVK, d3dx9, OpenAL, ...) -> syswow64, over Wine builtins only
  const os32 = join(oc, 'windows', 'system32'), sw = join(nc, 'windows', 'syswow64');
  let nat = 0;
  for (const e of readdirSync(os32)) {
    if (!/\.dll$/i.test(e)) continue;
    const src = join(os32, e); let st; try { st = statSync(src); } catch { continue; } // broken links
    if (!st.isFile() || isWineBuiltin(head(src))) continue;
    const dst = join(sw, e);
    if (existsSync(dst) && !isWineBuiltin(head(dst))) continue;
    nat++; if (!c.dry) copyFileSync(src, dst);
  }
  say(`native 32-bit DLLs copied into syswow64: ${nat}`);
  // overrides that force a native DLL nobody has: builtin instead, logged
  const nativeIn = (dir: string, dll: string) => {
    try {
      const f = readdirSync(dir).find(e => e.toLowerCase() === dll + '.dll');
      return !!f && statSync(join(dir, f)).isFile() && !isWineBuiltin(head(join(dir, f)));
    } catch { return false; }
  };
  const fb = overrideFallbacks(regValues(uk, 'Software\\Wine\\DllOverrides'), d => nativeIn(os32, d) || nativeIn(bin, d));
  for (const n of fb) wine(c, ['reg', 'add', 'HKCU\\Software\\Wine\\DllOverrides', '/v', n, '/d', 'builtin', '/f']);
  say(fb.length ? `overrides set to builtin (native forced, no native file in the old prefix or the game folder): ${fb.join(', ')}` : 'overrides: every forced native DLL is present');
  for (const [a, d] of [['i386-windows', sw], ['x86_64-windows', join(nc, 'windows', 'system32')]] as const) {
    const s = join(c.proton, 'files', 'lib', 'vkd3d', a);
    for (const e of readdirSync(s)) if (!existsSync(join(d, e))) act(c, `vkd3d ${a}/${e}`, () => copyFileSync(join(s, e), join(d, e)));
  }

  // launcher: Proton's wine in WoW64 mode, the package's HOME, the game's own folder
  const rel = 'C:\\' + bin.slice(oc.length + 1).replace(/\//g, '\\');
  const run = desktop === 'none' ? `"$WINE" "${rel}\\TS3W.exe" "$@"` : `"$WINE" explorer /desktop=Game,${desktop} "${rel}\\TS3W.exe" "$@"`;
  const sh = ['#!/bin/bash', '# The Sims 3 under Proton WoW64; written by tools/setup/proton-wow64.ts (docs/2108). Undo: node tools/setup/proton-wow64.ts rollback',
    'DIR="$(dirname "$(readlink -f "${BASH_SOURCE[0]}")")"', 'ulimit -n 1048576',
    'export WINEESYNC=1 WINEFSYNC=1 WINE_LARGE_ADDRESS_AWARE=1 DXVK_LOG_LEVEL=none WINEARCH=wow64',
    `export WINEPREFIX=${JSON.stringify(c.prefix)}`, `WINE=${JSON.stringify(join(c.proton, 'files', 'bin', 'wine'))}`,
    '[ -d "$DIR/game/home" ] && export RHOME="$HOME" HOME="$DIR/game/home"',
    `cd "$WINEPREFIX/drive_c/${bin.slice(oc.length + 1)}" || exit 1`, `exec ${run}`, ''].join('\n');
  act(c, `launcher ${c.launcher}`, () => writeFileSync(c.launcher, sh, { mode: 0o755 }));
  say('done. Start the game with the launcher; the old start script still uses the old prefix.');
}


function rollback(c: Ctx) {
  if (existsSync(c.launcher) && readFileSync(c.launcher, 'utf8').includes('tools/setup/proton-wow64.ts')) act(c, `remove ${c.launcher}`, () => rmSync(c.launcher));
  if (!existsSync(join(c.prefix, MARK))) { say(`${c.prefix}: not written by this tool (no ${MARK}), left alone`); return; }
  // the links point into the old prefix: rmSync removes links, never their targets
  act(c, `remove ${c.prefix}`, () => rmSync(c.prefix, { recursive: true, force: true }));
}

function selfCheck() {
  assert.equal(wineUnescape('a\\\\b\\"c\\x00e9d\\x41'), 'a\\b"c\u00e9dA');
  const reg = ['WINE REGISTRY Version 2', ';; All keys relative to \\\\Machine', '#arch=win32', '',
    '[Software\\\\Electronic Arts\\\\Sims(Steam)\\\\The Sims 3] 1700000000', '#time=1d9', '"Install Dir"="C:\\\\The Sims 3"', '"Locale"="en-US"',
    '"N"=dword:00000002', '', '[Software\\\\Wine\\\\Fonts] 1', '"x"="y"', '',
    '[Software\\\\Sims\\\\The Sims 3] 1', '@="z"', '"M"=hex(7):41,00,00,00,\\', '  00,00', ''].join('\n');
  const keys = parseWineReg(reg);
  assert.equal(keys.length, 3);
  assert.equal(keys[0].path, 'Software\\Electronic Arts\\Sims(Steam)\\The Sims 3');
  assert.deepEqual(keys[2].lines, ['@="z"', '"M"=hex(7):41,00,00,00,00,00']);
  const ex = regExport(keys, 'HKEY_LOCAL_MACHINE', HKLM_KEYS);
  assert.equal(ex.n, 5);
  assert.ok(ex.text.includes('[HKEY_LOCAL_MACHINE\\Software\\Electronic Arts\\Sims(Steam)\\The Sims 3]\r\n"Install Dir"="C:\\\\The Sims 3"'));
  assert.ok(!ex.text.includes('Fonts'));
  assert.equal(valueLine('"Personal"=str(2):"%USERPROFILE%\\\\D"'), '"Personal"=hex(2):25,00,55,00,53,00,45,00,52,00,50,00,52,00,4f,00,46,00,49,00,4c,00,45,00,25,00,5c,00,44,00,00,00');
  assert.equal(valueLine('"a"=weird'), null);
  const uk = parseWineReg(`[${USF.replace(/\\/g, '\\\\')}] 1\n"Personal"=str(2):"%USERPROFILE%\\\\Documents_Multilocale"\n`);
  assert.equal(regValue(uk, USF, 'personal'), '%USERPROFILE%\\Documents_Multilocale');
  assert.ok(HKCU_KEYS.some(r => r.test('Software\\Wine\\DllOverrides')) && !HKCU_KEYS.some(r => r.test('Software\\Wine\\Drivers\\winepulse.drv')));
  assert.ok(HKLM_KEYS.some(r => r.test('Software\\Sims(Steam)\\The Sims 3')) && !HKLM_KEYS.some(r => r.test('Software\\Microsoft\\DirectX\\x')));
  const pe = Buffer.alloc(256); pe.write('MZ'); pe.write('Wine builtin DLL', 0x40, 'latin1');
  assert.ok(isWineBuiltin(pe) && !isWineBuiltin(Buffer.from('MZ\0\0This program cannot be run in DOS mode')));
  const ov = parseWineReg('[Software\\\\Wine\\\\DllOverrides] 1\n"*d3d9"="native"\n"d3dcompiler_47"="native"\n"wininet"="native,builtin"\n"d3dx9_31"="native"\n"x"=dword:00000001\n');
  const vals = regValues(ov, 'Software\\Wine\\DllOverrides');
  assert.deepEqual(vals.map(v => v[0]), ['*d3d9', 'd3dcompiler_47', 'wininet', 'd3dx9_31']);
  assert.deepEqual(overrideFallbacks(vals, d => d === 'd3d9' || d === 'd3dx9_31'), ['d3dcompiler_47']);  // native,builtin is left alone
  assert.deepEqual(overrideFallbacks(vals, () => true), []);
  console.log('proton-wow64 self-check OK');
}

const { values: v, positionals: pos } = parseArgs({ allowPositionals: true, options: {
  game: { type: 'string' }, proton: { type: 'string' }, prefix: { type: 'string' }, launcher: { type: 'string' },
  desktop: { type: 'string' }, 'dry-run': { type: 'boolean' }, 'self-check': { type: 'boolean' } } });
if (v['self-check']) { selfCheck(); process.exit(0); }
const cmd = pos[0];
if (!['setup', 'rollback'].includes(cmd ?? '')) die('usage: setup | rollback --game <dir> [--dry-run] (see the header)');
if (process.platform !== 'linux') die('Linux only (Proton)');
const game = resolve(v.game ?? die('--game <install folder with game/prefix> is required'));
const ctx: Ctx = {
  game, old: realpathSync(join(game, 'game', 'prefix')), prefix: resolve(v.prefix ?? join(game, 'game', 'prefix-wow64')),
  launcher: resolve(v.launcher ?? join(game, 'start-wow64')), proton: resolve(v.proton ?? defaultProton() ?? die('no Proton 11+ found; pass --proton')),
  dry: !!v['dry-run'],
};
if (ctx.prefix === ctx.old) die('--prefix is the old prefix');
if (!ctx.dry && ts3Running([ctx.old, ctx.prefix])) die('TS3W.exe is running in this install: quit the game first');
if (cmd === 'setup') {
  let desk = v.desktop;
  if (!desk) { const st = existsSync(join(game, 'start')) ? readFileSync(join(game, 'start'), 'utf8') : ''; desk = /WINDOWED="yes"/.test(st) ? /RESOLUTION="(\d+x\d+)"/.exec(st)?.[1] ?? 'none' : 'none'; }
  if (!/^(none|\d+x\d+)$/.test(desk)) die('--desktop WxH or none');
  setup(ctx, desk);
} else rollback(ctx);
