// Offline self-check of the household-leftover rules (mods/ts3fixes/src/CloudedLeftoversCore.cs, docs/2016 part 3).
//   node tools/selftest/cloudedleftovers/run.ts [--quick]   (--quick: without the mutations)
import { execFileSync, CSC } from '../csc-shim.ts';
import { spawn } from 'node:child_process';
import { mkdirSync, writeFileSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const CORE = join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedLeftoversCore.cs');
const TEST = join(import.meta.dirname, 'LeftoversTest.cs');
const run = (core: string, exe: string, quiet: boolean) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, TEST, core], { windowsHide: true, stdio: quiet ? 'pipe' : 'inherit' });
  execFileSync(exe, [], { windowsHide: true, stdio: quiet ? 'pipe' : 'inherit' });
};
// the mutants run in SHARDS child processes (--shard=k): one csc per mutant in turn came close to the 120 s limit under load
const SHARDS = 4;
const shard = process.argv.find(a => a.startsWith('--shard='))?.slice(8);
if (shard === undefined) run(CORE, join(out, 'cloudedleftovers-test.exe'), false);

if (!process.argv.includes('--quick')) {
  const mutants: [string, string, string][] = [
    ['taken while unknown dropped', 'by == 0 || active', 'active'],
    ['active unknown drops the record', '|| active == 0 ||', '||'],
    ['any household taken is ours', '|| by == active;', '|| by != 0;'],
    ['grave ignored', 'if (grave) return kWhoHousehold;', ''],
    ['our owner lot not proof', 'activeKnown && ownerOurs) return kWhoHousehold;', 'activeKnown && ownerOurs && taken) return kWhoHousehold;'],
    ['any owner lot ours', 'activeKnown && ownerOurs)', 'activeKnown)'],
    ['taken not proof', 'if (taken) return kWhoHousehold;', ''],
    ['no owner is someone else', 'if (!ownerKnown) return kWhoUnknown;', 'if (!ownerKnown) return kWhoOther;'],
    ['active unknown is someone else', 'ownerHasHousehold && !activeKnown ? kWhoUnknown : kWhoOther', 'kWhoOther'],
    ['made is proof', 'return made || unknownOrigin ? kWhoUnknown : kWhoOther;', 'return made ? kWhoHousehold : unknownOrigin ? kWhoUnknown : kWhoOther;'],
    ['unknown origin is someone else', 'made || unknownOrigin ?', 'made ?'],
    ['names swapped', '"other" : "unknown"', '"unknown" : "other"'],
    ['unknown household acts', 'householdKnown && !home', '!home'],
    ['home acted on', '&& !home &&', '&&'],
    ['owned lot acted on', '!ownedByHousehold &&', ''],
    ['deeded lot acted on', '!deeded &&', ''],
    ['active lot acted on', '!active &&', ''],
    ['household Sim there', '!playerOn &&', ''],
    ['household Sim on the way', '&& !queued;', ';'],
    ['grave moved', 'grave || keepKind', 'keepKind'],
    ['vehicle moved', '|| keepKind ||', '||'],
    ['no owner proof needed', '!ownerOurs ||', ''],
    ['taken out of another inventory', '|| inInventory ||', '||'],
    ['holder moved', '|| holds ||', '||'],
    ['in use moved', '|| inUse)', ')'],
    ['trash sent home', 'if (trash) return kDelete;', ''],
    ['all things deleted', 'if (trash) return kDelete;', 'return kDelete;'],
    ['uncarriable returned', 'return carriable ? kReturn : kLeave;', 'return kReturn;'],
    ['leave ignored', 'acts[i] == kLeave || (', '('],
    ['room not asked first', '|| (acts[i] == kReturn && !canAdd(i))', ''],
    ['failed add counted', '!add(i) || !there(i)', '!there(i)'],
    ['return not verified', '!add(i) || !there(i)', '!add(i)'],
    ['failed return ignored', '{ if (!add(i) || !there(i)) return false; returned++; }', '{ if (add(i) && there(i)) returned++; }'],
    ['failed delete ignored', 'if (!destroy(i)) return false; deleted++;', 'destroy(i); deleted++;'],
    ['returns added twice', 'returned++; }', 'returned++; add(i); }'],
    ['deleted before the returns', 'returned = deleted = 0;', 'returned = deleted = 0; for (int i = 0; i < acts.Length; i++) if (acts[i] == kDelete) destroy(i);'],
  ];
  // the shells: what the core is fed, and where it acts
  const pins: [string, string][] = [
    ['CloudedLeftovers.cs', 'o != null && o != lot && (o.Household == ah || HhDeedHolds(ah, o.LotId)),'],
    ['CloudedLeftovers.cs', 'g is TrashPile || (food != null && (food.IsSpoiled || !food.HasFoodLeft())),'],
    ['CloudedLeftovers.cs', 'if (acts[n] == CloudedLeftoversCore.kLeave) return reason;'],
    ['CloudedLeftovers.cs', 'if (!write) return null;'],
    ['CloudedLeftovers.cs', 'if (!fam.Contains(g)) return false;'],
    ['CloudedOwnedHold.cs', 'held[id] = g;'],
    ['CloudedRecloud.cs', 'ohSeen.Write = true;'],
    ['CloudedHouseholdMade.cs', 'if (s != null ? UdPlayer(s) && s.Household == ah : HmOurShared(ah, owner)) HmRecord(item.ObjectId.Value);'],
    ['CloudedHouseholdMade.cs', 'ulong by = ah == null ? 0 : ah.HouseholdId;'],
    ['CloudedHouseholdMade.cs', 'if (!CoOn() || ah == null)'],
    ['CloudedHouseholdMade.cs', 'CloudedLeftoversCore.Ours(by, Household.ActiveHousehold == null ? 0 : Household.ActiveHousehold.HouseholdId)'],
    ['CloudedHouseholdMade.cs', 'ah.SharedFridgeInventory.Inventory.Owner == owner'],
  ];
  if (shard === undefined) for (const [f, s] of pins) if (!readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8').includes(s)) { console.log(`FAIL wiring: ${f}: ${s}`); process.exit(1); }
  const src = readFileSync(CORE, 'utf8');
  if (shard === undefined) {
    const codes = await Promise.all(Array.from({ length: SHARDS }, (_, k) => new Promise<number>(done =>
      spawn(process.execPath, [...process.execArgv, import.meta.filename, `--shard=${k}`], { stdio: 'inherit', windowsHide: true }).on('error', () => done(-1)).on('close', c => done(c ?? -1)))));
    if (codes.some(c => c !== 0)) { console.log('FAIL mutant shards exit ' + codes.join(',')); process.exit(1); }
    console.log(`cloudedleftovers mutants: ${mutants.length} killed, 0 survived`);
    process.exit(0);
  }
  let survived = 0;
  for (const [i, [name, a, b]] of mutants.entries()) {
    if (i % SHARDS !== Number(shard)) continue;
    if (!src.includes(a)) { console.log(`FAIL mutant anchor missing: ${name}`); process.exit(1); }
    const m = join(out, `cloudedleftovers-mutant${shard}.cs`);
    writeFileSync(m, src.replace(a, b));
    try { run(m, join(out, `cloudedleftovers-mutant${shard}.exe`), true); survived++; console.log(`FAIL mutant survived: ${name}`); } catch { /* killed */ }
  }
  console.log(`cloudedleftovers shard ${shard}: ${survived} survived`);
  if (survived) process.exit(1);
}
