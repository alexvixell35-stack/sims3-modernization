// Offline self-check of boatroutenull's rules (mods/ts3fixes/src/BoatRouteNullCore.cs): a disposed boat's entry answer
// and the NullReferenceException answered false (BoatRouteNull.cs, docs/2007 §1), with hand mutants.
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/boatroutenull/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'boatroutenull-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BoatRouteNullTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BoatRouteNullCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// wiring of the sites (docs/2007 §1, docs/2007 §2) by source text: every hook goes in only with the switch on at load, and
// each CreateRoute() site answers through the shared rule
import { readFileSync } from 'node:fs';
const src = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'BoatRouteNull.cs'), 'utf8');
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const apply = src.slice(src.indexOf('static void ApplyBoatRouteNull2()'), src.indexOf('const int kBrnCruise'));
if (!apply.includes('if (!ShortcutOn("boatroutenull")) return;')) fail('ApplyBoatRouteNull2 must arm nothing with the switch off');
for (const site of ['typeof(Boat.WaterskiDrive), "Run"', 'GetNestedType("GoCruising", System.Reflection.BindingFlags.NonPublic), "Run"', 'typeof(PositionBoatForAttack), "Run"'])
  if (apply.indexOf(site) < apply.indexOf('if (!ShortcutOn("boatroutenull")) return;')) fail('site missing or before the switch: ' + site);
const run = src.slice(src.indexOf('static bool BrnRun('), src.indexOf('public class BrnCruiseHook'));
if (!run.includes('BoatRouteNullCore.Entry(true, gone) == BoatRouteNullCore.kFail') || !run.includes('BoatRouteNullCore.Swallow(ShortcutOn("boatroutenull"), true,') || !run.includes(')) throw;'))
  fail('BrnRun: entry answer and NRE swallow through the shared rule, other exceptions rethrown');
if (!src.includes('lot != null ? lot.GetHouseboat() : null, g.InstanceActor as Sim, "Helm.GoCruising", kBrnCruise') || !src.includes('BrnRun(p.Target, p.Actor, "PositionBoatForAttack", kBrnKraken'))
  fail('GoCruising reads the helm lot\'s houseboat, PositionBoatForAttack its target boat');
if (!src.includes('const int kBrnCruise = 9652, kBrnKraken = 9653;')) fail('slots 9652-9653 (reservation fixes-9652)');
console.log('boatroutenull sites: wiring OK');
