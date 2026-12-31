// Clouded lots, package FV: homeless service visitor rules. Windows (.NET Framework csc).
//   node tools/selftest/othersims-visitor/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const core = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedOtherSimsVisitorCore.cs'), 'utf8').replace(/\r\n/g, '\n');
const rules = (text: string, tag: string): boolean => {
  const c = join(out, `othersims-visitor-core${tag}.cs`), exe = join(out, `othersims-visitor${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'VisitorTest.cs'), c], { stdio });   // a mutant that does not compile throws: never a kill
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
// the game side, by its text without comments: what the source must and must not contain
const game = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedOtherSimsVisitor.cs'), 'utf8').replace(/\r\n/g, '\n').replace(/\/\/.*$/gm, '');
const part = (t: string, from: string, to: string): string => { const a = t.indexOf(from), b = t.indexOf(to, a + 1); return a < 0 || b < 0 ? '' : t.slice(a, b); };
const inOrder = (t: string, ...w: string[]): boolean => { let p = -1; return w.every((x) => (p = t.indexOf(x, p + 1)) >= 0); };
const wired = (t: string): boolean => {
  const needs = part(t, 'static bool OsFvNeeds(', 'public class OsFvFindHook'), find = part(t, 'public class OsFvFindHook', 'static bool OsFvAllowed('),
    hold = part(t, 'static string OsFvHold(', 'internal static bool OsFvLeave('), leave = t.slice(t.indexOf('internal static bool OsFvLeave('));
  return t.split('Orig(').length === 4   // the two stubs, one call: FindHook switched off or held
    && !/\.Exit\(|CreateSim|FindAssignmentOnLot|FadeOut|Destroy\(|MakeSimGoHome/.test(t)
    && t.includes('"NeedsHook", "NeedsOrig")') && t.includes('"FindHook", "FindOrig")') && t.includes('typeof(FakeMetaAutonomySituation)')
    && t.includes('HeldBy(OtherSimsCore.kService, "FakeMetaAutonomy", Instantiator.kCloudedOtherSimsHold) != null')
    && t.includes('LotAllowed(TgState(lot) == TpGateCore.kLoaded, far, !RtSeen(lot), !FarLotExempt(lot))')
    && /catch \(Exception x\) \{[^}]*return true; \}/.test(part(t, 'public class OsFvNeedsHook', 'static bool OsFvNeeds('))
    && inOrder(needs, 'if (!Instantiator.kCloudedOtherSims || OsFvHeld()) return true;', 'if (v.Allowed(lot)) return true;', 'sOsFvTries = 0', 'FmsEaLot(l) && v.Allowed(l)', 'if (OtherSimsVisitorCore.DrawAgain(any, sOsFvTries))', 'sOsFvTries++', 'svc.AssignAnother = true', 'return false;')
    && inOrder(find, 'if (!Instantiator.kCloudedOtherSims || OsFvHeld()) return FindOrig(current);', 'v = new OsFvView()', 'lot == current ||', 'lot.IsWorldLot ||', '!lot.IsResidentialLot ||', 'lot.IsNeighborOfPlayer() ||', 'lot.IsActive ||', 'lot.IsPlayerHomeLot) continue;', 'v == null || OsFvAllowed(v, lot)', 'list.Count == 0 ? null')
    && inOrder(hold, 'if (CqHousehold(s, out why)) return', 'FindServiceSituationInvolving', 'ss.Worker != s', '== Household.NpcHousehold && d.DeathStyle == SimDescription.DeathType.None', '!TownieUnseen(s, null), s.Parent != null, sOsFvNeeds && sOsFvFind, removes', 'sOsFvAsked.ContainsKey(ss)')
    && inOrder(leave, 'if (OsFvHold(s) != null) return false;', 'sOsFvAsked[ss] = true;', 'sOsFvLast =', 'Simulator.AddObject(new OneShotFunction(new Function(ss.Exit)))');
};
let bad = 0;
const check = (ok: boolean, what: string) => { if (!ok) { bad++; console.log(`FAIL ${what}`); } };
check(rules(core, ''), 'rules');
check(wired(game), 'game side');
if (process.argv.includes('--mutate')) {
  const swap: [string, string][] = core.split('\n').filter((l) => /^ {12}if \(/.test(l)).map((l) => [l, '']);
  swap.push(['far && unseen && cloudable', 'unseen && cloudable'], ['far && unseen && cloudable', 'far && cloudable'], ['far && unseen && cloudable', 'far && unseen'],
    ['minutesSince >= 0 && ', ''], ['minutesSince < kExitGapMin', 'minutesSince <= kExitGapMin'], ['minutesSince >= 0', 'minutesSince > 0'], ['kExitGapMin = 60', 'kExitGapMin = 59'],
    ['return any && tries', 'return tries'], ['tries < kDraws', 'tries <= kDraws'], ['any && tries < kDraws', 'any']);
  swap.forEach(([a, b], k) => { check(core.includes(a), `mutation text missing: ${a}`); check(!rules(core.replace(a, b), `-m${k}`), `mutant survived: ${a.trim()} -> ${b}`); });
  const cut: [string, string][] = [
    ['if (v.Allowed(lot)) return true;', 'if (NeedsOrig(lot)) return true;'], ['if (!Instantiator.kCloudedOtherSims || OsFvHeld()) return true;', ''], ['if (v.Allowed(lot)) return true;', ''], ['FmsEaLot(l) && ', ''], ['svc.AssignAnother = true;', ''], ['sOsFvTries++;', ''],
    ['if (!Instantiator.kCloudedOtherSims || OsFvHeld()) return FindOrig(current);', ''], ['|| OsFvHeld()) return true', ') return true'], ['|| OsFvHeld()) return FindOrig', ') return FindOrig'], ['"FakeMetaAutonomy", Instantiator', 'null, Instantiator'], ['lot == current || ', ''], ['lot.IsNeighborOfPlayer() || ', ''], ['lot.IsPlayerHomeLot) continue', 'false) continue'], ['v == null || OsFvAllowed(v, lot)', 'true'],
    ['if (CqHousehold(s, out why)) return "household:" + why;', ''], [' || ss.Worker != s', ''], ['== Household.NpcHousehold', '!= null'], [' && d.DeathStyle == SimDescription.DeathType.None', ''],
    ['sOsFvNeeds && sOsFvFind, removes', 'true, removes'], ['sOsFvAsked.ContainsKey(ss)', 'false'], ['if (OsFvHold(s) != null) return false;', ''], ['sOsFvAsked[ss] = true;', ''],
    ['Simulator.AddObject(new OneShotFunction(new Function(ss.Exit)));', 'ss.Exit();'], ['!RtSeen(lot)', 'true'], ['!FarLotExempt(lot)', 'true'], ['return true; }\n            }\n            public bool NeedsOrig', 'return false; }\n            }\n            public bool NeedsOrig']];
  for (const [a, b] of cut) { check(game.includes(a), `game mutation text missing: ${a}`); check(!wired(game.replace(a, b)), `game mutant survived: ${a} -> ${b}`); }
  console.log(`mutants: ${swap.length} rules, ${cut.length} game side`);
}
console.log(bad ? `othersims-visitor: ${bad} FAIL` : 'othersims-visitor: ok');
process.exit(bad ? 1 : 0);
