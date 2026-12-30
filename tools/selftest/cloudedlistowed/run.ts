// Offline self-check of the owed lot list (native -3 at load): the block is cut out of mods/ts3fixes/src/CloudedBorn.cs and run
// against a model of native op 32; the wiring is checked in the source. Windows (.NET Framework csc).
//   node tools/selftest/cloudedlistowed/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const src = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const fail = (m: string): never => { console.log('FAIL cloudedlistowed: ' + m); process.exit(1); };

const born = src('CloudedBorn.cs');
const from = born.indexOf('        // ---- the owed lot list'), to = born.indexOf('        // ---- end of the owed lot list ----');
if (from < 0 || to < 0) fail('the owed list block is not in CloudedBorn.cs');
const wired: [string, string][] = [
  ['the load notes an owed list', 'sCbListOwed = n == -3;'],
  ['the load runs the list steps', 'CbListOpened(n, t);'],
  ['the task tries it', 'CbListStep(now);'],
  ['world quit ends it', 'sCbHold = false; sCbListOwed = false;'],
  ['the -3 notice', 'if (n == -3 && !CbListBadTell()) SgNotice("The list of clouded lots could not be opened'],
  ['the -3 notice says to reload', 'Do not build on them until this save is loaded again.'],
  ['a new load tells the damaged list again', 'sCbListNextUs = 0; sCbListBadTold = false;'],
];
for (const [what, s] of wired) if (!born.includes(s)) fail(what);
for (const s of ['SgStaleTell();', 'CiResWorld(n > 0);', 'CbAdvKeysLoad(n);', 'BuWorldLoaded(n);', 'PatchCounters()[6008]++'])
  if (born.split(s).length !== 2 || born.indexOf(s) < from || born.indexOf(s) > to) fail('one call, in CbListOpened: ' + s);
if (born.includes('n == -4')) fail('native no longer answers -4');
const bar = src('CloudedSaveBarrier.cs'), retry = bar.indexOf('CbListRetry();');
if (retry < 0 || retry > bar.indexOf('SaveFreeze(kind);')) fail('a save tries the owed list first');

const man = src('CloudedSaveManifest.cs'), tf = man.indexOf('        static void SgManifestTell()');
const tell = man.slice(tf, man.indexOf('\n        }\n', tf) + 11);
if (tf < 0 || !tell.includes('CbListSaveFailed(res)')) fail('the save tells through CbListSaveFailed');

const code = `using System;
using System.Collections.Generic;
static class P
{
    static int sSgManifest, sLate, sLateCalls, sListTold, sCopyTold, sAnswer, sBad, sBadTold, sCalls, sNotices, sRes, sKeys, sStale, sUrns, sVenue, sTags;
    static bool sSaveBarrier, sSaving;
    static long sCbBornT0;
    static int[] sCounters = new int[7000];
    static class CloudedIc { public static int Count() { return 0; } public static ulong Id(int i) { return 0; }
        public static int Carry(int op, uint a, uint b) { if (op == 36) { sLateCalls++; return sLate; } if (op == 37) return sBad; if (op != 32) throw new Exception("op " + op); sCalls++; return sAnswer; } }
    static class GameStates { public static bool IsNewGame; }
    static class SimClock { public static long CurrentTicks = 77; }
    static bool SaveInProgress() { return sSaving; }
    static int[] PatchCounters() { return sCounters; }
    static void SgStaleTell() { sStale++; }
    static void BuWorldLoaded(int n) { if (n > 0) sUrns++; }
    static void CbVenueLate() { sVenue++; }
    static void MtListLate() { sTags++; if (sThrow > 0) { sThrow--; throw new Exception("step"); } }
    static int sThrow;
    static Dictionary<int, int> sBuParked = new Dictionary<int, int>();
    static void CiResWorld(bool b) { sRes++; }
    static void CbAdvKeysLoad(int n) { sKeys++; }
    static void SgNotice(string s) { sNotices++; if (s.Contains("could not be stored")) sListTold++; if (s.Contains("is damaged and cannot be read")) sBadTold++; if (s.Contains("A full copy of your earlier save was made first.")) sCopyTold++; }
    static string SgLotNames(List<ulong> l) { return ""; }
    static void SgThrew(int a, string b, Exception x) { throw x; }
    static class CloudedSaveManifestCore { public static string Notice(int r, string lots) { return "manifest"; } }
    static void ShortcutLog(string s) { if (!s.Contains("list retry")) throw new Exception(s); }
${born.slice(from, to)}
${tell}    static void Need(bool ok, string what) { if (!ok) { Console.WriteLine("FAIL cloudedlistowed: " + what); Environment.Exit(1); } }
    static void Load(bool owed, int answer) { sCbListOwed = owed; sCbListNextUs = 0; sAnswer = answer; sCbListGot = sCbListTries = sThrow = 0; sBuParked.Clear(); sCalls = sNotices = sRes = sKeys = sStale = sUrns = sVenue = sTags = 0; sCounters[6008] = 0; }
    static bool Ran(int k) { return sStale == k && sRes == k && sKeys == k && sUrns == k && sVenue == k && sTags == k && sCounters[6008] == k; }
    static void Main()
    {
        Load(false, 3); CbListStep(1); CbListRetry();
        Need(sCalls == 0, "nothing owed, nothing asked");
        Load(true, -3); CbListStep(5); CbListStep(1000000); CbListStep(2000004);
        Need(sCalls == 1, "one try in 2 s");
        CbListStep(2000005);
        Need(sCalls == 2 && sCbListOwed && sRes == 0 && sKeys == 0 && sNotices == 0, "still owed: nothing opened or said");
        sAnswer = 4; CbListStep(4000005);
        Need(!sCbListOwed && sRes == 1 && sKeys == 1 && sNotices == 1, "read late: opened and told");
        CbListStep(9000000); CbListRetry();
        Need(sCalls == 3 && sNotices == 1, "told once");
        Load(true, -3); CbListRetry();
        Need(sCalls == 1 && sCbListOwed, "a save while owed tries at once and goes on");
        sAnswer = 2; CbListRetry(); CbListStep(9000000);
        Need(sCalls == 2 && sNotices == 1, "read at a save: not asked or told again");
        Load(true, 0); CbListRetry();
        Need(!sCbListOwed && sRes == 1 && sNotices == 0, "no lots came back: no notice");
        Need(sUrns + sVenue + sTags + sCounters[6008] == 0, "no lots came back: no lot step");
        Load(true, 4); CbListStep(1); CbListStep(9000000); CbListRetry();
        Need(Ran(1) && sNotices == 1, "late read: every step once, and no other notice");
        Load(true, 4); sThrow = 1; CbListRetry(); sAnswer = 0; sBuParked[1] = 1;
        Need(sCbListOwed && sNotices == 0, "a step threw: still owed");
        CbListRetry();
        Need(!sCbListOwed && sCalls == 1 && sVenue == 2 && sTags == 2 && sNotices == 1, "the steps run again with the first answer");
        Need(sUrns == 1, "parked urns are not reset by the second run");
        Load(true, 4); sThrow = 99; CbListRetry(); CbListRetry(); CbListRetry(); CbListRetry();
        Need(!sCbListOwed && sTags == 3, "a step that always throws is given up after 3 tries");
        Load(true, 4); sSaveBarrier = true; CbListStep(1); sSaveBarrier = false; sSaving = true; CbListStep(9000000);
        Need(sCalls == 0 && Ran(0), "no read while a save is written");
        sSaving = false; CbListStep(9000001);
        Need(Ran(1), "read after the save");
        Load(true, 4); sSaveBarrier = true; CbListRetry(); sSaveBarrier = false;
        Need(Ran(1), "the save's own try reads at its start");
        Load(true, -3); sCbListLate = false; sListTold = 0; sSgManifest = -2; sLate = -1; SgManifestTell(); SgManifestTell();
        Need(sNotices == 1 && sListTold == 1, "owed and mark not written: one notice, the marker one");
        sLateCalls = 0; CbListStep(1); CbListStep(1000000);
        Need(sLateCalls == 1, "a pending write is tried once in 2 s");
        CbListStep(2000001);
        Need(sLateCalls == 2 && sCbListLate, "still failing: tried again");
        sLate = 1; CbListStep(4000001); CbListStep(9000000);
        Need(sLateCalls == 3 && !sCbListLate && sNotices == 1, "written: no more tries, nothing more said");
        Load(false, 0); sListTold = 0; sSgManifest = -3; sLate = 0; SgManifestTell();
        Need(sNotices == 1 && sListTold == 0, "list not written: the manifest notice alone");
        sLateCalls = 0; CbListStep(1); CbListStep(9000000);
        Need(sLateCalls == 1 && sCalls == 0, "nothing waits: stop, no list read");
        Load(true, -3); sBad = 0; CbListRetry();
        Need(sNotices == 0, "held: the damaged text is not said");
        sBad = 1; CbListRetry(); CbListRetry();
        Need(sNotices == 1 && sBadTold == 1 && sCbListOwed, "damaged: told once, still owed");
        sBad = -1; sCbListBadTold = false; Need(!CbListBadTell(), "an older native: the held text stands");
        sBad = 0;
        Load(false, 0); sSgManifest = -1; SgManifestTell();
        Need(sNotices == 1 && !sCbListLate, "refused save: nothing pending");
        Load(true, -3); sCopyTold = sListTold = 0; sSgManifest = -2; SgManifestTell();
        Need(sListTold == 1 && sCopyTold == 0, "owed, no copy made: none claimed");
        Load(true, -3); sListTold = 0; sSgManifest = -3; SgManifestTell();
        Need(sNotices == 1 && sListTold == 1 && sCopyTold == 1, "owed and a full copy made: the marker notice says so");
        Console.WriteLine("PASS cloudedlistowed");
    }
}
`;
const cs = join(out, 'cloudedlistowed.cs'), exe = join(out, 'cloudedlistowed-test.exe');
writeFileSync(cs, code);
execFileSync(CSC, ['/nologo', '/nowarn:0649,0169,0414', '/platform:x86', '/langversion:5', `/out:${exe}`, cs], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
