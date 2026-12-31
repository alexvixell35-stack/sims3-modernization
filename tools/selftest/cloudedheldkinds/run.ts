// Offline self-check of the service kinds that may leave a far lot (mods/ts3fixes/src/CloudedOtherSimsHeld*.cs). Windows (.NET Framework csc).
//   node tools/selftest/cloudedheldkinds/run.ts [--mutate]
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const core = readFileSync(join(SRC, 'CloudedOtherSimsHeldCore.cs'), 'utf8'), game = readFileSync(join(SRC, 'CloudedOtherSimsHeld.cs'), 'utf8');

function rules(src: string, tag: string): { ok: boolean; text: string } {
  const f = join(out, `cloudedheldkinds-core-${tag}.cs`), exe = join(out, `cloudedheldkinds-${tag}.exe`);
  writeFileSync(f, src);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'HeldKindsTest.cs'), f], { stdio: 'inherit' });
  try { return { ok: true, text: execFileSync(exe, [], { encoding: 'utf8' }) }; } catch (e: any) { return { ok: false, text: String(e.stdout ?? '') }; }
}

// game side, by source: the household test and the second state read stand before every exit, each kind has its own EA exit
const SHAPE: [string, string][] = [
  ['household first', 'if (CqHousehold(s, out hh)) return false;'],
  ['state read again', 'OsHeldWhy(kind, s, lot, sit) != null) return false;'],
  ['worker and lot', 'if ((sit.Worker != s && !caught) || sit.Lot != lot) return'],
  ['no active household holds', 'active == null || lot.EffectiveHousehold == active || lot.Household == active'],
  ['unknown social class holds', 'HeldSimsCore.Social(!known,'],
  ['burglar on the lot', 'p.WasBurglarOnLotWhenCalled || OsBurglarOn(lot)'],
  ['burglar, repo man hold', 'kind == HeldSimsCore.kBurglar || kind == HeldSimsCore.kRepo) return "not decided"'],
  ['mummy holds', 'kind == HeldSimsCore.kMummy) return "'], ['vehicle holds', 'kind == HeldSimsCore.kVehicle) return "'],
  ['every teen household', 'if (CqHousehold(t, out hh)) { household = true; break; }'],
  ['caller household', '(none || p.RequestingSim != null) && CqHousehold(p.RequestingSim, out hh)'],
  ['every teen seen', 'if (!TownieUnseen(t, null)) seen = true;'],
  ['officer seen, in car', 'bool seen = !TownieUnseen(p.Worker, null), inCar = p.Worker.Parent != null;'],
  ['teen in car', 'if (t.Parent != null) inCar = true;'],
  ['clock restarts', 'if (household || seen) { sOsPtSince.Remove(p); since = now; }'],
  ['no curfew mark on a prankster', 'if (!(bool)sOsPrankster.GetValue(p))'],
  ['teens end', 'p.Teens.Count > 0) return OsPoliceEnd(p, s, lot);'],
  ['ended this step', 'ended == SimClock.ElapsedTime(TimeUnit.Minutes)) return true;'],
  ['resort fix asked', 'OsResortFix(ref ready);'], ['resort off without the fix', 'bool ready = false;'],
  ['resort no active household holds', 'bool owns = active == null || lot.EffectiveHousehold == active ||'],
  ['resort exact class', 'sit.GetType() == typeof(ResortWorkerSituation) ? state : null'],
  ['resort came back per Sim', 'kind == HeldSimsCore.kResort ? "/" + s.SimDescription.SimDescriptionId'],
  ['resort exit in own task', 'Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(sit.SetToLeave));'],
  ['performer exit', 'kind == HeldSimsCore.kPerformer) sit.SetToLeave();'],
  ['reaper exit', 'kind == HeldSimsCore.kReaper) sit.EndService();'],
  ['social, police exit', 'kind == HeldSimsCore.kSocial || kind == HeldSimsCore.kPolice) sit.Exit();'],
];
// EA's order: list copied, topic and buff while the call still runs, clean-up, go-home
const ORDER = ['Sim[] teens = p.Teens.ToArray();', 'ActiveTopic.AddToSim(t, "Caught After Curfew");', 't.BuffManager.AddElement(', '            p.Exit();', '!Sim.MakeSimGoHome(t, false)'];
const ordered = (s: string) => ORDER.every((t, i) => s.includes(t) && (i === 0 || s.indexOf(t) > s.indexOf(ORDER[i - 1])));
const shape = (s: string) => [...SHAPE.filter(([, t]) => !s.includes(t)).map(([n]) => n), ...(ordered(s) ? [] : ['police end order'])];
const missing = shape(game), base = rules(core, 'base');
if (!base.ok || missing.length) { console.error(`FAIL ${base.text}${missing.join(', ')}`); process.exit(1); }
console.log('cloudedheldkinds: ok');

if (process.argv.includes('--mutate')) {
  const M: [string, string][] = [
    ['state == "HangAroundBeforeLeaving`1"', 'state != null'], ['if (state == "ShowSituation")', 'if (false)'],
    ['if (!fixReady)', 'if (false)'], ['if (activeOwns)', 'if (false)'], ['state == "Working" ||', ''], ['|| state == "RouteToLot`2"', ''],
    ['if (state == "Working" || state == "RouteToLot`2")', 'if (true)'], ['if (state == "LeaveLot`1")', 'if (false)'],
    ['if (deathOnLot)', 'if (false)'],
    ['state == "Socializing" ||', ''], ['|| state == "UseVendingMachine"', ''], ['if (state == "Socializing" || state == "UseVendingMachine")', 'if (true)'],
    ['if (childAbuse)', 'if (false)'], ['if (activeLot)', 'if (false)'], ['state == "WaitToRoute" ||', ''], ['|| state == "RouteToLot"', ''],
    ['if (state == "WaitToRoute" || state == "RouteToLot")', 'if (true)'],
    ['teens > 0 ||', ''], ['|| curfew', ''], ['if (household)', 'if (false)'], ['if (seen)', 'if (false)'], ['if (inCar)', 'if (false)'], ['minutes >= limit', 'minutes > limit'],
    ['minutes >= limit ? null :', 'true ? null :'], ['teen ? teenPlan : null', 'null'], ['teen ? teenPlan : null', 'teenPlan'], ['if (burglar)', 'if (false)'], ['if (state == null) return', 'if (false) return'],
    ['state == "RoundUpTeens" ||', ''], ['state == "BringTeensHome" ||', ''], ['|| state == "LectureTeen"', ''], ['if (state == "Leave")', 'if (false)'],
    ['sinceMin >= 0 &&', ''], ['&& sinceMin < kBackMin', ''], ['"," + KindName(kind) + ","', 'KindName(kind)'], ['.ToLowerInvariant()', ''], ['.Replace(" ", "")', ''],
  ];
  let killed = 0; const alive: string[] = [];
  M.forEach(([a, b], i) => {
    if (!core.includes(a)) throw new Error(`mutant ${i}: text not found: ${a}`);
    if (rules(core.replace(a, () => b), `m${i}`).ok) alive.push(a); else killed++;
  });
  for (const [n, t] of SHAPE) if (shape(game.replace(t, '')).includes(n)) killed++; else alive.push(n);
  for (let i = 1; i < ORDER.length; i++) {   // swap neighbours
    const [a, b] = [ORDER[i - 1], ORDER[i]], sw = game.replace(a, () => '@@').replace(b, () => a).replace('@@', () => b);
    if (shape(sw).includes('police end order')) killed++; else alive.push(`order ${i}`);
  }
  console.log(`mutants: ${killed} killed, ${alive.length} alive ${alive.join(' | ')}`);
  if (alive.length) process.exit(1);
}
