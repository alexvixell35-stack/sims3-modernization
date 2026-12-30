// Offline self-check of the game-independent part of playwaitguard (mods/ts3fixes/src/PlayWaitCore.cs) and the model of Play's
// wait for the chosen lot (PlayLotWaitTest.cs, with RecloudCore.cs). Windows (.NET Framework csc), or TS3_CSC (csc-shim).
//   node tools/selftest/playwait/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const src = (f: string) => join(ROOT, 'mods', 'ts3fixes', 'src', f);
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

// the lines of the Play path the model mirrors (PlayLotWaitTest.cs): a change here fails until the model is checked against it
const pins: [string, string[]][] = [
  ['PlayWait.cs', ['if (!load) return WaitForLotOrig(lotID, waitForSims, waitForObjects);',
    'if (!PwLotIn(lotID) && !GameStates.IsWorldShuttingDown) PwInFailed(lotID);',
    'if (sPwOff || !ShortcutOn("playwaitguard")) return WaitForLotOrig(lotID, waitForSims, waitForObjects);',
    'if (RcSlicing(id)) RcSliceFlushLot(lot, why);', 'CbFirst(lot, why);', 'if (CbIndex(id) >= 0) sCbAfterFlush.Defer(id, why);',
    'PwAsk(id, "play wait");\n            int last = System.Environment.TickCount, ms = 0, asked = 0;',  // selftest-pure-ok: source anchor text, not clock use
    'failed = !HpClouded(id) || CbBackedOff(id) || SgHold(id);',
    'PlayInStep st = PlayWaitCore.InStep(PwOut(id), failed, ms, CloudedLimits.kLoadMs);',
    'if (st == PlayInStep.Limit) LimitHit("play-load", id, ms, CloudedLimits.kLoadMs, "refused");', 'return st == PlayInStep.In;',
    'Simulator.Sleep(0);\n                if (GameStates.IsWorldShuttingDown) return false;\n                int now = System.Environment.TickCount;',  // selftest-pure-ok: source anchor text, not clock use
    'ms += PlayWaitCore.StepMs(unchecked(now - last)); last = now;', 'if (ms - asked >= 50) { asked = ms; PwAsk(id, "play wait"); }',
    'return HpClouded(id) || sSgPartial.ContainsKey(id) || sSgNoScript.ContainsKey(id);',
    // a live wait keeps its answer: only its own finally and world quit remove entries
    'static void PwReset() { sPwIn = false; sPwDone = false; }', 'internal static void PwWorldQuit() { sPwAnswers.Clear(); }',
    'finally { sPwAnswers.Remove(helper.Value); }']],
  // installed: at the first world load, before any Play
  ['Instantiator.cs', ['try { Fixes.PwWorldQuit(); }']],
  ['PlayTrace.cs', ['sPlayHooksTried = true;\n            PwApply();', 'ApplyPlayHooks();']],
  ['Instantiator.cs', ['World.OnWorldLoadFinishedEventHandler += delegate {', 'try { Fixes.StartPlayTrace(); } catch (Exception) { }']],
  // the live retry the model's LiveStep stands for
  ['CloudedBorn.cs', ['if (CbPageIn(id, why + " (after flush)")) { sCbAfterFlush.Done(id); return true; }', 'if (CbAfterFlushStep()) return;']],
];
for (const [f, lines] of pins) {
  const text = readFileSync(src(f), 'utf8').replace(/\r\n/g, '\n').split('\n').filter(l => !/^\s*\/\/\s*mutant:/.test(l)).join('\n');   // a marker is no code
  for (const l of lines) if (!text.includes(l)) { console.error(`playwait: ${f} no longer holds the line the lot-wait model mirrors: ${l}`); process.exit(1); }
}

const exe = join(out, 'playwait-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'PlayWaitTest.cs'),
  join(import.meta.dirname, 'PlayLotWaitTest.cs'), src('PlayWaitCore.cs'), src('RecloudCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit', timeout: 120000 });   // selftest-slow-ok: a hang is a FAIL  // selftest-pure-ok: the test exe is local and the 120 s cap only bounds a hang (a FAIL)
