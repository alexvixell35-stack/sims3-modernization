// GC-6 / M6 (docs/376 §4, §11.5): offline behaviour scan of S3SA assemblies (store DCCache packages, Mods folder) for the clouded
// generic-object classifier. Extracts every S3SA assembly of the packages, decompiles it with ilspycmd into a scratch folder (one file
// per type), and counts per class the registry calls of docs/376 §2: alarms (B1), event listeners (B3), world-event subscriptions
// (B4), simulator tasks (B5), reaction broadcasters (B9) and the OnStartup override (H4) with the alarms it adds. The bucket is the
// text prediction of CloudedCore.BehaviourOf for the class [inferred: a text match, not the live fact collector].
//   node tools/clouded-asm-behaviour.ts --packages <file|dir>[,<file|dir>...] [--out docs/data/clouded-asm-behaviour.csv] [--scratch <dir>]
//   node tools/clouded-asm-behaviour.ts --src <decompiled dir> [--out ...]     (already decompiled, no extraction)
//   node tools/clouded-asm-behaviour.ts --self-check
// The csv feeds `node tools/clouded-world-scan.ts --behaviour <csv>` (a behaviour column per lot for its uncovered classes).
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { basename, join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { s3saImages } from './extract-assemblies.ts';

export type Beh = { cls: string; asm: string; alarms: number; startupAlarms: number; listeners: number; worldEvents: number; tasks: number; reactions: number; startup: boolean; bucket: string };
export const ALARM_RE = /\.(AddAlarm\w*|AddAlarmDay|AddAlarmRepeating)\s*\(/g;
export const LISTENER_RE = /\bEventTracker\.Instance\.AddListener\s*\(|\bAddListener\s*\(\s*(?:new\s+\w*Listener|[\w.]+\s*,)/g;
export const WORLD_EVENT_RE = /\bWorld\.(On\w+Handler|On\w+)\s*\+=/g;
export const TASK_RE = /\bSimulator\.AddObject\s*\(/g;
export const REACTION_RE = /\bnew\s+ReactionBroadcaster\s*\(/g;
const count = (s: string, re: RegExp) => (s.match(re) ?? []).length;

// body of `override void OnStartup()` by brace matching ('' when none)
export function startupBody(src: string): string {
  const m = /override\s+void\s+OnStartup\s*\(\s*\)\s*\{/.exec(src);
  if (!m) return '';
  let d = 1, i = m.index + m[0].length;
  for (; i < src.length && d; i++) { if (src[i] === '{') d++; else if (src[i] === '}') d--; }
  return src.slice(m.index + m[0].length, i - 1);
}
// first match wins (docs/376 §3 order, LISTENER, TASK, TIMED, STATIC); alarms only inside OnStartup are re-added by the page-in's own startup = STATIC
export function bucketOf(b: Omit<Beh, 'bucket' | 'cls' | 'asm'>): string {
  if (b.listeners || b.worldEvents) return 'LISTENER';
  if (b.tasks) return 'TASK';
  if (b.alarms - b.startupAlarms > 0) return 'TIMED';
  if (b.startup || b.reactions || b.startupAlarms) return 'STATIC';
  return 'INERT';
}
export function behaviourOfSource(src: string, asm = ''): Beh | null {
  const m = /^\s*(?:public |internal )?(?:abstract |sealed |static )*(?:partial )?class (\w+)/m.exec(src);
  if (!m) return null;
  const sb = startupBody(src), x = { alarms: count(src, ALARM_RE), startupAlarms: count(sb, ALARM_RE), listeners: count(src, LISTENER_RE), worldEvents: count(src, WORLD_EVENT_RE),
    tasks: count(src, TASK_RE), reactions: count(src, REACTION_RE), startup: /override\s+void\s+OnStartup\b/.test(src) };
  return { cls: m[1], asm, ...x, bucket: bucketOf(x) };
}
export const CSV_HEAD = 'class,asm,bucket,alarms,startup_alarms,listeners,world_events,tasks,reactions,onstartup';
export const csvRow = (b: Beh) => [b.cls, b.asm, b.bucket, b.alarms, b.startupAlarms, b.listeners, b.worldEvents, b.tasks, b.reactions, b.startup ? 1 : 0].join(',');
export function parseCsv(text: string): Map<string, Beh> {
  const out = new Map<string, Beh>();
  for (const l of text.split(/\r?\n/).slice(1)) {
    const c = l.split(','); if (c.length < 10) continue;
    const b: Beh = { cls: c[0], asm: c[1], bucket: c[2], alarms: +c[3], startupAlarms: +c[4], listeners: +c[5], worldEvents: +c[6], tasks: +c[7], reactions: +c[8], startup: c[9] === '1' };
    const p = out.get(b.cls);   // same simple name in two assemblies: keep the stricter bucket
    if (!p || RANK.indexOf(b.bucket) < RANK.indexOf(p.bucket)) out.set(b.cls, b);
  }
  return out;
}
const RANK = ['LISTENER', 'TASK', 'TIMED', 'STATIC', 'INERT'];

function walk(dir: string, out: string[], re: RegExp) {
  for (const n of readdirSync(dir)) { const p = join(dir, n), s = statSync(p); if (s.isDirectory()) walk(p, out, re); else if (re.test(n)) out.push(p); }
}
function scanSrcDir(dir: string, asm: string, into: Beh[]) {
  const fs: string[] = []; walk(dir, fs, /\.cs$/i);
  for (const f of fs) { const b = behaviourOfSource(readFileSync(f, 'utf8'), asm); if (b) into.push(b); }
}
function selfCheck() {
  const src = `namespace X;\npublic class Oven : GameObject, IFoo\n{\n  public override void OnStartup()\n  {\n    AlarmManager.AddAlarmDay(5f, DaysOfTheWeek.All, Tick, "t", AlarmType.AlwaysPersisted, this);\n    if (a) { b(); }\n  }\n  void Other() { }\n}\n`;
  const a = behaviourOfSource(src, 'S')!;
  assert.deepEqual([a.cls, a.alarms, a.startupAlarms, a.bucket, a.startup], ['Oven', 1, 1, 'STATIC', true]);
  assert.equal(startupBody(src).includes('Other'), false);
  const t = behaviourOfSource(src.replace('void Other() { }', 'void Other() { mAlarm = AlarmManager.AddAlarm(1f, TimeUnit.Hours, Tick, "x", AlarmType.DeleteOnReset, this); }'))!;
  assert.deepEqual([t.alarms, t.startupAlarms, t.bucket], [2, 1, 'TIMED']);
  assert.equal(behaviourOfSource('public class A { void F() { EventTracker.Instance.AddListener(new ScriptEventListener(EventTypeId.kAteMeal, h)); } }')!.bucket, 'LISTENER');
  assert.equal(behaviourOfSource('public class A { void F() { World.OnObjectPlacedInLotEventHandler += H; } }')!.bucket, 'LISTENER');
  assert.equal(behaviourOfSource('public class A { void F() { Simulator.AddObject(new Function(T)); } }')!.bucket, 'TASK');
  assert.equal(behaviourOfSource('public sealed class A { void F() { } }')!.bucket, 'INERT');
  assert.equal(behaviourOfSource('public class A { void F() { r = new ReactionBroadcaster(this, p, c); } }')!.bucket, 'STATIC');
  assert.equal(behaviourOfSource('no class here'), null);
  assert.equal(behaviourOfSource('public class A { void F() { World.OnWorldLoadFinishedEventHandler -= H; } }')!.worldEvents, 0, 'unsubscribe is not a subscription');
  const csv = [CSV_HEAD, csvRow(a), csvRow({ ...t, asm: 'T' }), csvRow({ ...t, asm: 'T2', cls: 'Oven' })].join('\n');
  const m = parseCsv(csv);
  assert.equal(m.size, 1); assert.equal(m.get('Oven')!.bucket, 'TIMED');   // stricter wins
  console.log('clouded-asm-behaviour selfcheck: PASS');
}

if (import.meta.main) {
  const { values: a } = parseArgs({ options: { packages: { type: 'string' }, src: { type: 'string' }, out: { type: 'string' }, scratch: { type: 'string' }, 'self-check': { type: 'boolean' }, ilspy: { type: 'string' } } });
  if (a['self-check']) { selfCheck(); process.exit(0); }
  const all: Beh[] = [];
  if (a.src) scanSrcDir(resolve(a.src), basename(a.src), all);
  else if (a.packages) {
    const root = resolve(a.scratch ?? join(import.meta.dirname, '..', 'probe-out', 'asm-behaviour'));
    const ilspy = a.ilspy ?? join(homedir(), '.dotnet', 'tools', 'ilspycmd.exe');
    if (!existsSync(ilspy)) throw new Error(`ilspycmd not found at ${ilspy}: dotnet tool install -g ilspycmd`);
    const pk: string[] = [];
    for (const p of a.packages.split(',')) { const q = resolve(p); if (statSync(q).isDirectory()) walk(q, pk, /\.(package|dbc)$/i); else pk.push(q); }
    let n = 0;
    for (const f of pk) for (const im of s3saImages(f)) {
      if (!im.img) continue;
      const tag = `${basename(f).replace(/\W+/g, '_')}_${im.inst.toString(16)}`, dll = join(root, 'dll', tag + '.dll'), dst = join(root, 'src', tag);
      mkdirSync(join(root, 'dll'), { recursive: true }); mkdirSync(dst, { recursive: true });
      writeFileSync(dll, im.img);
      try { execFileSync(ilspy, ['-p', '-o', dst, dll], { stdio: 'ignore', timeout: 300000, windowsHide: true }); } catch (e) { console.log(`ilspy failed: ${tag}: ${String(e).slice(0, 120)}`); continue; }
      scanSrcDir(dst, tag, all); n++;
    }
    console.log(`packages ${pk.length}, assemblies decompiled ${n}`);
  } else { console.error('usage: --packages <files|dirs> | --src <decompiled dir> [--out csv] | --self-check'); process.exit(2); }
  const byBucket = new Map<string, number>(); all.forEach(b => byBucket.set(b.bucket, (byBucket.get(b.bucket) ?? 0) + 1));
  console.log(`classes ${all.length}: ${[...byBucket].map(([k, v]) => `${k} ${v}`).join(', ')}`);
  if (a.out) writeFileSync(a.out, [CSV_HEAD, ...all.map(csvRow)].join('\n') + '\n');
}
