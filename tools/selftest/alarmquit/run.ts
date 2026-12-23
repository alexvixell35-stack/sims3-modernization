// Offline self-check of the game-independent rules of alarmquitremove
// (mods/ts3fixes/src/AlarmQuitCore.cs, docs/909 §7) on a model of the game's alarm managers. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/alarmquit/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'alarmquit-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'AlarmQuitTest.cs'), src('AlarmQuitCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// Every static AlarmHandle of ours is handled at world quit (AqrOne in AlarmQuit.cs) or named here with the reason why not (docs/12236).
const EXEMPT: Record<string, string> = {
  sBswAlarm: 'BoxStallWait.cs: forgotten at world quit, removed only from the manager that issued it',
  sCtAlarm: 'CarTrip.cs: never removed; the starter compares the manager',
  sVwfAlarm: 'UnseenVisitTrip.cs: never removed; the starter compares the manager',
  sHrWatch: 'HiddenRoomChecks.cs: never removed; forgotten at world load',
  sEgStopAlarm: 'EpBatch1bLogic.cs: a one-shot; forgotten at world load, before anything removes it',
};
function findings(files: Map<string, string>): string[] {
  const quit = files.get('AlarmQuit.cs') ?? '', bad: string[] = [], seen = new Set<string>();
  for (const [name, text] of files)
    for (const m of text.matchAll(/^\s*(?:(?:public|internal|private|readonly)\s+)*static\s+(?:readonly\s+)?AlarmHandle\s+(\w+)\s*(?:=|;|,)/gm)) {
      seen.add(m[1]);
      const done = quit.includes(`AqrOne(on, am, ref ${m[1]})`);
      if (!done && !EXEMPT[m[1]]) bad.push(`${name}: ${m[1]} is neither removed at world quit (AlarmQuit.cs) nor exempt`);
      if (done && EXEMPT[m[1]]) bad.push(`${name}: ${m[1]} is removed at world quit and exempt`);
    }
  for (const k of Object.keys(EXEMPT)) if (!seen.has(k)) bad.push(`exempt ${k}: no such field`);
  return bad;
}
const dir = join(ROOT, 'mods', 'ts3fixes', 'src');
const files = new Map(readdirSync(dir).filter(f => f.endsWith('.cs')).map(f => [f, readFileSync(join(dir, f), 'utf8')] as const));
const bad = findings(files);
const quitText = files.get('AlarmQuit.cs')!;
const without = findings(new Map(files).set('AlarmQuit.cs', quitText.replace('AqrOne(on, am, ref sIusAlarm)', '0')));
if (!without.some(b => b.includes('sIusAlarm'))) bad.push('control: a handle taken out of AlarmQuit.cs is not found');
for (const b of bad) console.log('FAIL ' + b);
console.log(`${bad.length ? 'FAILED' : 'ok'}: alarm handles in the source, ${(quitText.match(/AqrOne\(on, am, ref /g) ?? []).length} removed at world quit, ${Object.keys(EXEMPT).length} exempt`);
if (bad.length) process.exit(1);
