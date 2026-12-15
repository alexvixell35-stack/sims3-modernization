// memAtLoad (queue job key, default off): the memory breakdown at world load, read from the job's ts3native.log copy. No game
// op of its own: [MemDiag] Light (default on) already writes `diag: mem #N load ...` at world load (docs/190, native/ts3native/memdiag.cpp),
// before any timing window; tools/mem-report.ts parseLine reads it. This file only turns that line + the clouding lines into a
// per-category row (queue.ts writes it to the job row, a verdict line and probe-out/memload/<queue>__<job>.json).
//   node tools/harness/mem-at-load.ts <ts3native.log>     print the row for one log
//   node tools/harness/mem-at-load.ts --self-check
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import assert from 'node:assert/strict';
import { parseLine, type Sample } from '../mem-report.ts';

export const MEMLOAD_DIR = join(resolve(import.meta.dirname, '..', '..'), 'probe-out', 'memload');
// ts3fixes lines of the clouding state at load (queue logs): `cloudedborn: world <type> born lots N switch True ...`,
// `cloudedborn: proxy lot=0x.. objects=N ...` (held objects per clouded lot), `clouded: born version 1 Born=1 ...` (native switch)
export const RE_BORN_LOTS = /cloudedborn: world \S+ born lots (\d+) switch (True|False)/;
export const RE_PROXY = /cloudedborn: proxy lot=0x[0-9A-Fa-f]+ objects=(\d+)/;
export const RE_BORN_SW = /clouded: born version \d+ Born=(\d)/;

export type Cats = { images: number | null; boehm: number | null; boehmFree: number | null; eaHeapCom: number | null; eaHeapFree: number | null; resourceCache: number | null;
  stacks: number | null; mapped: number | null; mimalloc: number | null; other: number | null };
export type MemLoad = { n: number; t: number | null; commit: number | null; priv: number | null; big: number | null; free: number | null; cats: Cats;
  unattributed: string[]; cloud: { on: boolean; lots: number | null; heldObjects: number; proxies: number }; line: string };

const v = (s: Sample, k: string) => (typeof s.v[k] === 'number' ? s.v[k] as number : null);
// the LAST `load` sample of the log = the world the job ends up in (a two-load repro such as memload-bp: the first visit writes the
// clouded skip list, the second load is the born / clouded one)
export function parseMemAtLoad(text: string): MemLoad | null {
  const lines = text.split(/\r?\n/);
  let s: Sample | null = null, line = '';
  for (const l of lines) { const p = parseLine(l); if (p && p.tag === 'load') { s = p; line = l.trim(); } }
  if (!s) return null;
  const priv = v(s, 'wPriv') ?? v(s, 'priv'), commit = v(s, 'wCom');
  const eaCom = v(s, 'eaCom'), eaRes = v(s, 'eaRes');
  const cats: Cats = { images: v(s, 'img'), boehm: v(s, 'gcHeap'), boehmFree: v(s, 'gcFree'), eaHeapCom: eaCom, eaHeapFree: eaCom !== null && eaRes !== null ? eaRes - eaCom : null,
    resourceCache: v(s, 'rc'), stacks: v(s, 'stkRes'), mapped: v(s, 'map'), mimalloc: v(s, 'miRes'), other: null };
  cats.other = v(s, 'rest'); // the tool's own remainder (docs/190 `rest`), not a sum of the categories (they overlap)
  // rc is cache bytes and can live outside TS3W's address space under DXVK (memdiag.cpp header), so categories may overlap
  const unattributed = ['images by module (only the img total is in diag: mem)', 'per-category free blocks other than EA heap and Boehm'];
  let lots: number | null = null, held = 0, proxies = 0, born = 0;
  for (const l of lines) {
    let m = RE_BORN_LOTS.exec(l); if (m) { lots = Number(m[1]); held = 0; proxies = 0; born = m[2] === 'True' ? 1 : 0; continue; } // a new world load: counts restart
    m = RE_PROXY.exec(l); if (m) { proxies++; held += Number(m[1]); continue; }
    m = RE_BORN_SW.exec(l); if (m) born = Number(m[1]);
  }
  return { n: s.n, t: s.t ?? null, commit, priv, big: v(s, 'big'), free: v(s, 'free'), cats, unattributed, cloud: { on: born === 1, lots, heldObjects: held, proxies }, line };
}

const mb = (x: number | null) => (x === null ? '?' : `${Math.round(x)} MB`);
export function memLine(m: MemLoad): string {
  const top = Object.entries(m.cats).filter(([k, x]) => x !== null && k !== 'boehmFree' && k !== 'eaHeapFree').sort((a, b) => (b[1] as number) - (a[1] as number)).slice(0, 4)
    .map(([k, x]) => `${k} ${mb(x)}`).join(', ');
  const c = m.cloud;
  return `mem@load: commit ${mb(m.commit)}, private ${mb(m.priv)}, largest free ${mb(m.big)}, top: ${top}; clouding ${c.on ? 'ON' : 'OFF'}${c.lots !== null ? `, ${c.lots} clouded lots` : ''}${c.proxies ? `, ${c.heldObjects} held objects in ${c.proxies} proxies` : ''}`;
}

// docs/1001 §9, report only: per save the clouded lots carried / paged in (ts3fixes) and the address space before > worst > after ([UserDiag] SaveMemPeakMs)
export const RE_SAVE_REPORT = /(save-report: kind=.*|save: memory peak: .*)$/;
export const saveLines = (text: string, cap = 16): string[] => text.split(/\r?\n/).flatMap(l => RE_SAVE_REPORT.exec(l)?.[1] ?? []).slice(0, cap);

// writes probe-out/memload/<queue>__<job>.json; returns the row (null = no load sample in the log)
export function recordMemAtLoad(logFile: string, meta: { queue: string; job: string; asi?: string; save?: string; date?: string }, dir = MEMLOAD_DIR): (MemLoad & typeof meta & { file: string }) | null {
  if (!existsSync(logFile)) return null;
  const m = parseMemAtLoad(readFileSync(logFile, 'utf8'));
  if (!m) return null;
  mkdirSync(dir, { recursive: true });
  const file = join(dir, `${meta.queue}__${meta.job}.json`), row = { ...meta, ...m, file };
  writeFileSync(file, JSON.stringify(row, null, 1));
  return row;
}

if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  if (process.argv.includes('--self-check')) {
    const log = [
      'clouded: born version 1 Born=1 Verbose=0 KeepObjects=0: lot vtable ok',
      'ts3fixes: cloudedborn: world NonShipping born lots 12 switch True vacant True',
      'ts3fixes: cloudedborn: proxy lot=0xA88900350C4913E0 objects=24 record=0x00000040 pins=rabbit hole',
      'ts3fixes: cloudedborn: proxy lot=0xA88900350C4913E1 objects=6 record=0x00000040 pins=-',
      'diag: mem #1 load priv=1234 wPriv=1196 wCom=1551 free=2243 big=1847? img=163? map=214 stkRes=77.1 stkCom=9.6? miRes=192 miCom=7.4 eaDir=188? eaDirN=143? eaCom=560? eaRes=563? eaCoreN=200? rp=0.0 pl=0.0? sp=0.0? gcHeap=354? gcFree=126? gcN=207? rc=227? rcCold=9.5? rcBudget=200? rcN=73789? anim=0.2? rest=115? t=56',
      'diag: mem #2 load ev=travel,world-switch priv=1 wPriv=1 wCom=1 free=1 big=1 t=900'].join('\n');
    const m = parseMemAtLoad(log)!;
    assert.equal(m.n, 2, 'last load sample (the world the job ends in)');
    assert.equal(m.commit, 1); assert.equal(parseMemAtLoad(log.replace(/\ndiag: mem #2.*$/, ''))!.cats.eaHeapFree, 3);
    assert.equal(parseMemAtLoad(log.replace(/\ndiag: mem #2.*$/, ''))!.cats.other, 115);
    assert.deepEqual(m.cloud, { on: true, lots: 12, heldObjects: 30, proxies: 2 });
    assert.match(memLine(parseMemAtLoad(log.replace(/\ndiag: mem #2.*$/, ''))!), /^mem@load: commit 1551 MB, private 1196 MB, largest free 1847 MB, top: eaHeapCom 560 MB.*clouding ON, 12 clouded lots, 30 held objects in 2 proxies$/);
    assert.equal(parseMemAtLoad('nothing here'), null);
    assert.deepEqual(saveLines('ts3fixes: save-report: kind=game carried=3 pagedin=0 sims=40>40 r=0\r\nsave: memory at end #1: x\nsave: memory peak: free 3 > 1 > 2 MB'), ['save-report: kind=game carried=3 pagedin=0 sims=40>40 r=0', 'save: memory peak: free 3 > 1 > 2 MB']);
    const off = parseMemAtLoad(log.replace('Born=1', 'Born=0').replace('switch True', 'switch False'))!;
    assert.equal(off.cloud.on, false);
    for (const [re, y, n] of [[RE_BORN_LOTS, 'cloudedborn: world X born lots 3 switch False', 'cloudedborn: world X born lots x'], [RE_PROXY, 'cloudedborn: proxy lot=0xAB objects=9 r', 'cloudedborn: proxy lot=AB objects=9'], [RE_BORN_SW, 'clouded: born version 1 Born=0 V', 'clouded: born list x']] as const) {
      assert.ok(re.test(y), String(re)); assert.ok(!re.test(n), String(re));
    }
    console.log('mem-at-load self-check PASS');
  } else if (process.argv[2]) {
    const m = parseMemAtLoad(readFileSync(process.argv[2], 'utf8'));
    console.log(m ? `${memLine(m)}\n${JSON.stringify(m.cats)}` : 'no diag: mem load line');
  }
}
