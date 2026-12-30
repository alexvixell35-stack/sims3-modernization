// Offline self-check of the game-independent rules of the festival crowd
// (mods/ts3fixes/src/EventCrowdCore.cs, docs/handoff/event-crowds-1212.md section 5). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/eventcrowd/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'eventcrowd-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'EventCrowdTest.cs'), src('EventCrowdCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// game side, pinned by text (far-review-1212 M3): no candidate whose home would page in, asked in the one predicate all sources use
import { readFileSync } from 'node:fs';
import assert from 'node:assert/strict';
const ec = readFileSync(src('EventCrowd.cs'), 'utf8').replace(/\s+/g, ' ');
assert.ok(ec.includes('if (!EventCrowdCore.HomePagesIn(home != null, home != null && CbOut(home), home != null && CbIsProxy(home.LotId, CloudedReaderProxyCore.kPxVehicle))) return true; sEc.K[EventCrowdCore.EProxyHome]++; return false;'),
  'EcMay leaves out a Sim whose home is out as a vehicle proxy and counts it');
assert.ok(ec.includes('if (EventCrowdCore.Evicted(d.Household != null, home != null, home == null && EcInBin(d.Household))) { EcEvicted(d); return false; }') && ec.indexOf('EventCrowdCore.Evicted(') < ec.indexOf('if (!EventCrowdCore.HomePagesIn('),
  'K4: EcMay (the one predicate of the festival crowd and farsimaway) refuses a member of a household in the bin');
assert.ok(/static bool EcInBin\(Household h\) \{ foreach \(HouseholdContents c in Bin\.Singleton\.Households\) if \(c != null && c\.Household == h\) return true; return false; \}/.test(ec), 'K4: the bin is read through EA\'s own list; unreadable throws into EcMay\'s catch (never taken)');
assert.equal(ec.split('EcMay(').length - 1, 4, 'EcMay: its definition and the three description sources of EcCands');
console.log('eventcrowd: source pins ok');

// far-review M2 / return-table F3: with farrebuildunseen on, a take without a placeholder is built at the festival spot EcMake
// wrote, not at its home footpath. The rule itself (known spot, not on a lot that is out = own first): tools/selftest/unloaddesim.
const t4 = readFileSync(src('FarSimT4.cs'), 'utf8').replace(/\s+/g, ' ');
const make = ec.slice(ec.indexOf('static Sim EcMake('), ec.indexOf('static void EcPush('));
assert.ok(make.indexOf('sFt4Pos[id] = spot;') > 0 && make.indexOf('sFt4Pos[id] = spot;') < make.indexOf('Ft4Wake(d, -1);'), 'EcMake writes the festival spot before the wake');
assert.ok(t4.includes('FrbAt(d, at, Ft4OwnFirst(false, id, at), "far take", out spot)') && !t4.includes('FrbAt(d, at, false, "far take"'), 'the rebuild asks that spot first');
assert.ok(t4.includes('return UnloadDesimCore.TakeOwnFirst(placeholder, sFt4Pos.ContainsKey(id), sFt4Pos.ContainsKey(id) && CbOut(LotManager.GetLotAtPoint(at)));'), 'own first = known and not on a lot that is out');
console.log('eventcrowd: festival spot kept by the rebuild');
