// VIP rooms, assigned towers and missed days of a resort that is out (docs/handoff/resort-guests-1230.md): rules and wiring.
//   node tools/selftest/resortguests/run.ts            rules + wiring
//   node tools/selftest/resortguests/run.ts --mutate   each mutation of a scratch copy (core or wiring) must FAIL
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), OUT = join(ROOT, 'build', 'selftest');
mkdirSync(OUT, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('ResortGuestCore.cs');

function run(src: string, tag: string): boolean {
  const c = join(OUT, `resortguests-core${tag}.cs`), exe = join(OUT, `resortguests${tag}.exe`);
  writeFileSync(c, src);
  // a mutant that does not compile throws here: it must not count as killed
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'ResortGuestTest.cs'), join(SRC, 'ResortStaffCore.cs'), c], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);
}

// one row = file, text that must be there once; its mutant is the file without that text
const WIRE: [string, string, string][] = [
  ['hooks applied', 'CloudedResort.cs', 'ApplyCloudedResortGuests();'],
  ['door removal asks for our drop by id', 'CloudedResortGuests.cs', 'if (!ResortGuestCore.KeepDoor(RgOn(), sRsf.KeepOnDispose(doorId.Value))) { RemoveOrig(doorId); return; }'],
  ['refresh asks before EA\'s body and before viproomrefresh', 'VipRoomRefresh.cs', 'try { if (RgSkipRefresh(rm)) return; }'],
  ['refresh reads the switch and the lot', 'CloudedResortGuests.cs', 'if (!ResortGuestCore.SkipRefresh(RgOn(), CbOut(lot) || owed)) return false;'],
  ['refresh waits for a door still to come back', 'CloudedResortGuests.cs', 'owed |= ResortGuestCore.DoorOwed(room.DoorIds, d => sRsf.KeepOnDispose(d.Value), d => d.ObjectFromId<CommonDoor>() != null);'],
  ['pairs reach the rooms and towers before the staff switch', 'CloudedResortStaff.cs', 'RgMove(from, to);   // CloudedResortGuests.cs, own switch\n            if (!RsfOn()) return;'],
  ['remap reads the switch', 'CloudedResortGuests.cs', 'static void RgMove(ulong from, ulong to)\n        {\n            if (!RgOn()) return;'],
  ['live door or tower of the same lot keeps its id', 'CloudedResortGuests.cs', '!ResortGuestCore.MayMove(true, liveLot == lot)'],
  ['doors follow', 'CloudedResortGuests.cs', 'ResortGuestCore.MoveDoor(room.DoorIds, old, now)) n++;'],
  ['towers follow', 'CloudedResortGuests.cs', 'n += RgMoveTowers(rm, old, now);'],
  ['only the tower with the old id', 'CloudedResortGuests.cs', '!old.Equals(f.GetValue(info))) continue;'],
  ['page-in repairs before the staff records are asked', 'CloudedResortStaff.cs', 'RgPageIn(lot, whole);   // CloudedResortGuests.cs, own switch\n            List<ulong> ids = sRsf.In('],
  ['repair reads the switch and whole', 'CloudedResortGuests.cs', 'if (!ResortGuestCore.MayRepair(RgOn(), whole)) return;'],
  ['a re-clouded lot repairs its rooms after a whole page-in', 'CloudedRecloud.cs', 'if (k.Rc == 0 && why == null && lot != null) RgPageIn(k.Id, true);'],
  ['unread check-ins change nothing', 'CloudedResortGuests.cs', 'if (checkedIn == null || rm.VIPRooms == null) return;'],
  ['the check-in record decides', 'CloudedResortGuests.cs', 'bool here = holder != 0 && checkedIn.Contains(holder);'],
  ['no name on the lock of a holder who left', 'CloudedResortGuests.cs', 'SimDescription desc = here ? SimDescription.Find(holder) : null;'],
  ['exemption by description', 'CloudedResortGuests.cs', 'RoomExempt(holder, room.GuestIds, v => IsPlayerDesc(SimDescription.Find(v)));'],
  ['guest list', 'CloudedResortGuests.cs', 'if (ResortGuestCore.ClearGuests(here, exempt)) room.ClearGuestList();'],
  ['lock left alone', 'CloudedResortGuests.cs', 'if (ResortGuestCore.LockOwner(here, desc != null) != ResortGuestCore.kLeave)'],
  ['one door whose lock throws stops nothing else', 'CloudedResortGuests.cs', 'try { door.SetLockTypeAndOwner(CommonDoor.tLock.VIPRoom, desc); sRgLocks++; }'],
  ['prune asks for the door', 'CloudedResortGuests.cs', 'ResortGuestCore.Prune(room.DoorIds, exempt, d => d.ObjectFromId<CommonDoor>() != null);'],
  ['room removal', 'CloudedResortGuests.cs', 'bool drop = ResortGuestCore.DropRoom(exempt, room.DoorIds.Count);'],
  ['missed days before the one daily update', 'CloudedResort.cs', 'RgMissedDays(rm, n);   // CloudedResortGuests.cs, own switch\n                ((RzVoidFn)Bind('],
  ['missed days: switch, active and destroyed owners', 'CloudedResortGuests.cs', 'DaysToAdd(RgOn(), missed, act != null, hh == act, hh == null || hh.HasBeenDestroyed);'],
  ['days added to the counter', 'CloudedResortGuests.cs', 'f.SetValue(e.Value, (int)f.GetValue(e.Value) + add);'],
];
const MUT: [string, string, string][] = [
  ['every removal held back', 'on && ourDrop', 'on'],
  ['switch off still keeps doors', 'on && ourDrop', 'ourDrop'],
  ['refresh never runs', 'on && lotOut', 'on'],
  ['switch off still skips the refresh', 'on && lotOut', 'lotOut'],
  ['a sold door holds the refresh back', 'noted(d) && !found(d)', '!found(d)'],
  ['a returned door holds the refresh back', 'noted(d) && !found(d)', 'noted(d)'],
  ['no door ever owed', 'return true;\n            return false;\n        }\n\n        // An object came back', 'return false;\n            return false;\n        }\n\n        // An object came back'],
  ['live object of the resort loses its reference', 'on && !oldLiveHere', 'on'],
  ['remap ignores the switch', 'on && !oldLiveHere', '!oldLiveHere'],
  ['remap miss touches the list', 'if (i < 0) return false;', 'if (i < 0) i = 0;'],
  ['door listed twice', 'if (doors.Contains(to)) doors.RemoveAt(i); else doors[i] = to;', 'doors[i] = to;'],
  ['door only dropped', 'else doors[i] = to;', 'else doors.RemoveAt(i);'],
  ['incomplete page-in repairs', 'on && whole', 'on'],
  ['repair ignores the switch', 'on && whole', 'whole'],
  ['expired holder keeps the lock', '!checkedIn ? kNobody : descFound', 'descFound'],
  ['unknown holder loses the lock', 'descFound ? kHolder : kLeave', 'descFound ? kHolder : kNobody'],
  ['holder not exempt', 'if (holder != 0 && player(holder)) return true;', ''],
  ['empty holder asked', 'holder != 0 && player(holder)', 'player(holder)'],
  ['guests not exempt', 'if (g != 0 && player(g)) return true;', ';'],
  ['empty guest slot asked', 'g != 0 && player(g)', 'player(g)'],
  ['guests of a checked-in holder cleared', '!checkedIn && !exempt', '!exempt'],
  ['household guest list cleared', '!checkedIn && !exempt', '!checkedIn'],
  ['household doors pruned', 'exempt ? 0 : doors', 'doors'],
  ['found doors pruned', 'd => !found(d)', 'd => found(d)'],
  ['household room removed', '!exempt && doorsLeft == 0', 'doorsLeft == 0'],
  ['room with doors removed', '!exempt && doorsLeft == 0', '!exempt'],
  ['last day counted twice', 'missed - 1 : 0', 'missed : 0'],
  ['no missed day takes one off', ' && missed > 1 ?', ' ?'],
  ['days ignore the switch', 'on && activeKnown', 'activeKnown'],
  ['days with no active household', 'on && activeKnown', 'on'],
  ['active owner gets days', ' && !ownerActive', ''],
  ['destroyed owner gets days', ' && !ownerGone', ''],
];

let bad = 0;
if (!run(core, '')) bad++;
const files: Record<string, string> = Object.fromEntries([...new Set(WIRE.map(w => w[1]))].map(f => [f, rd(f)]));
const wired = (f: Record<string, string>) => WIRE.filter(([, file, text]) => f[file].split(text).length !== 2);
for (const [n] of wired(files)) { bad++; console.log(`FAIL wiring: ${n}`); }
if (process.argv.includes('--mutate')) {
  let killed = 0;
  MUT.forEach(([n, a, b], i) => { if (isKilled(n, () => run(once(core, a, b), `-m${i}`))) killed++; else bad++; });
  for (const [n, f, text] of WIRE) if (wired({ ...files, [f]: files[f].replace(text, '') }).length) killed++; else { bad++; console.log(`SURVIVED ${n}`); }
  console.log(`mutants killed ${killed} of ${MUT.length + WIRE.length}`);
}
console.log(bad ? `FAIL resortguests ${bad}` : 'PASS resortguests');
process.exit(bad ? 1 : 0);
