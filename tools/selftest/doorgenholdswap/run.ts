// Offline self-check of doorgenholdswap (mods/ts3fixes/src/DoorGenSwapCore.cs, docs/899): a lot's portal handlers are read by
// method identity, so our own swap of Sim.OnPortalPathPlan (portalask) holds no lot while a mod's handler, a mod's swap and
// an unknown privacy body still hold it whole; with five hand mutants. Then source rules: default off, one shared helper.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/doorgenholdswap/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'doorgenholdswap-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'DoorGenHoldSwapTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'DoorGenSwapCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

const src = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'latin1');
const fail = (m: string) => { console.error('FAIL ' + m); process.exit(1); };
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kDoorGenHoldSwap value="False" />')) fail('kDoorGenHoldSwap is not False in build-fixes.ts TUNING_XML');
if (!/public static bool kDoorGenHoldSwap = false;/.test(src('Instantiator.cs'))) fail('kDoorGenHoldSwap default is not false in Instantiator.cs');
const dg = src('DoorGen.cs'), dsh = src('DoorShare.cs'), fx = src('Fixes.cs');
// one helper: the class-and-name read of a handler lives in DgHandlerKind only, and both users go through it
const body = (s: string, head: string) => { const i = s.indexOf(head); if (i < 0) fail('missing ' + head); const j = s.indexOf('\n        }', i); return s.slice(i, j); };
const kind = body(dg, 'static int DgHandlerKind(Delegate h)');
const rest = dg.replace(kind, '');
if (/Method\.DeclaringType\s*==\s*typeof\((Sim|PrivacySituation)\)/.test(rest) || /m\.DeclaringType\s*==\s*typeof\((Sim|PrivacySituation)\)/.test(rest)) fail('DoorGen.cs tests a handler class outside DgHandlerKind');
if (!/int kind = DgHandlerKind\(h\);/.test(body(dg, 'static bool DoorGenHold(Lot lot)'))) fail('DoorGenHold does not use DgHandlerKind');
if (!/DgOnlySimHandler\(h\)/.test(body(dsh, 'static bool DshLotPure(Lot lot)'))) fail('DshLotPure does not use DgOnlySimHandler');
if (!/if \(!sDgSwapOn\) return DshOnly\(list, sDshSimHandler\);/.test(dg)) fail('DgOnlySimHandler: the switch-off path is not DshOnly');
if (!/sCleanAtSwap\.ContainsKey\(v\)/.test(kind) || !/hook == typeof\(PaPlanHook\)/.test(kind)) fail('DgHandlerKind: our swap must be PaPlanHook on a method clean at the swap (r5-doors F5)');
if (!/if \(onIt\.Count == 1 && cleanAtSwap\) sCleanAtSwap\[/.test(fx) || !/bool cleanAtSwap = t\.DeclaringType == target;/.test(fx)) fail('Patch does not record clean-at-swap');
if (!/if \(DoorGenHold\(lot\)\) DoorGenBumpLot\(DoorShareCore\.kSrcLotHandler, lot\);  \/\/ r5-doors F7/.test(dg)) fail('DoorGenPoll resends a hold without the lot bump (r5-doors F7)');
if (!/if \(sDoorGenOn && sDgMustMissing\.Length != 0\)/.test(dg) || (dg.match(/DgMust\("/g) || []).length !== 8) fail('doorgen arms without its 8 must-have hooks (r5-doors F2)');
if (!/if \(!sDoorGenOn \|\| handle == 0 \|\| proxy == null\) return;/.test(dsh)) fail('the class op is not sent whenever doorgen is on (r5-doors F3)');
if (!/L3Ok\(m\)/.test(kind) || !/OwnSwap\(m\)/.test(kind)) fail('DgHandlerKind does not tell our swap from a mod\'s');
// installed only when the tuning is True at load, from ApplyTuned; read once per world with doorgen
const ap = body(dg, 'static void ApplyDoorGenHoldSwap()');
if (!/^\s*static void ApplyDoorGenHoldSwap\(\)\s*\{\s*if \(!Instantiator\.kDoorGenHoldSwap\) return;/.test(ap)) fail('ApplyDoorGenHoldSwap is not gated on the tuning first');
const tuned = fx.slice(fx.indexOf('internal static void ApplyTuned(string when)'));
if (!/ApplyDoorGenHoldSwap\(\);/.test(tuned) || /ApplyDoorGenHoldSwap\(\);/.test(fx.slice(0, fx.indexOf('internal static void ApplyTuned(string when)')))) fail('ApplyDoorGenHoldSwap is not called from ApplyTuned only');
if (!/sDgSwapOn = sDgSwapReady && ShortcutOn\("doorgenholdswap"\);/.test(body(dg, 'public static void DoorGenWorldLoad()'))) fail('the switch is not read at DoorGenWorldLoad');
// the third reader: DoorMirror's one-handler flag ([DoorFast])
const dm = src('DoorMirror.cs');
if (!/DgHandlerKind\(list\[0\]\) == DoorGenSwapCore\.kEaSim\) info\.Flags \|= LotInfo\.kOneHandler;/.test(dm)) fail('DoorMirror one-handler flag does not use DgHandlerKind');
// sibling rule (docs/899 §4): no file but DoorGen.cs decides whose portal handler a delegate is from its class or name
import { readdirSync } from 'node:fs';
for (const f of readdirSync(join(ROOT, 'mods', 'ts3fixes', 'src')).filter(x => x.endsWith('.cs') && x !== 'DoorGen.cs')) {
  const t = src(f);
  for (const ln of t.split('\n')) {
    if (/Method\.(DeclaringType|Name)\s*[=!]=/.test(ln) && /OnPortalPathPlan/.test(ln)) fail(f + ' tests a portal handler by class or name: use DgHandlerKind');
  }
  // the readers assume nobody of ours swaps the privacy handler or a CommonDoor-family IsAllowedThrough (DshCommonRule, DoorMirror AllowedOwner read its class)
  if (/Patch\(typeof\(PrivacySituation\), "OnPortalPathPlan"/.test(t)) fail(f + ' swaps PrivacySituation.OnPortalPathPlan: review docs/899 §4 first');
  const m = /Patch\(typeof\((\w+)\), "IsAllowedThrough"/.exec(t);
  if (m && m[1] !== 'ElevatorDoors') fail(f + ' swaps ' + m[1] + '.IsAllowedThrough: DshCommonRule / DoorMirror read that method\'s class (docs/899 §4)');
}
if (!/case "doorgenholdswap": return Instantiator\.kDoorGenHoldSwap;/.test(fx)) fail('ShortcutOn has no doorgenholdswap case');
const slots = Number(/const int kCounterSlots = (\d+);/.exec(fx)![1]);
if (slots < 9260) fail('kCounterSlots ' + slots + ' does not cover 9250-9259');
console.log('doorgenholdswap source rules ok (default off, one helper, tuned gate, counters 9250-9259)');
