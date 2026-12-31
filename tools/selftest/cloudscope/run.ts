// docs/12392 package S: the household test for the clouding question. Windows (.NET Framework csc).
//   node tools/selftest/cloudscope/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('CloudedScopeCore.cs');
const rules = (text: string, tag: string): boolean => {
  const c = join(out, `cloudscope-core${tag}.cs`), exe = join(out, `cloudscope-test${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'ScopeTest.cs'), c], { stdio });
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
let bad = 0;
const check = (name: string, ok: boolean) => { if (!ok) { bad++; console.log('FAIL ' + name); } };
check('rules', rules(core, ''));
import { createHash } from 'node:crypto';
// marker lines of run-mutants.ts hold code text: the source checks read the code without them
const code = (t: string) => t.split('\n').filter(l => !/^\s*\/\/ mutant:/.test(l)).join('\n');
const g = code(rd('CloudedScope.cs'));
check('PlayerSims.cs unchanged', createHash('sha256').update(rd('PlayerSims.cs')).digest('hex') === '35d19013796956e91504189cc766e1ba8c1e04c064064e7c79dd59b111605a37');
check('no IsPlayerSim call', !/IsPlayerSim\(/.test(g));
check('a failed read is household', (g.match(/catch \(Exception\) \{ code = CloudScopeCore.kThrew; \}/g) ?? []).length === 2);
check('the NPC household owns no ghost and no lamp genie', g.includes('(dead || genie) && hh == Household.NpcHousehold'));
check('the memo counts for the same active household only', g.includes('sCqWas.TryGetValue(id, out was) && was == act'));
check('another household empties the memo', g.includes('else if (!none) sCqWas.Remove(id);'));
// the game side of the household test: each line holds a Sim as the player's; removing or changing one lets a Sim go
const scope: [string, string][] = [
  ['selected or selectable', '(s == PlumbBob.SelectedActor || (d != null && s.IsSelectable))'],
  ['selected answered before the household', 'if (!live || act == null || selected || d == null)'],
  ['the travel household is the active one', 'bool same = hh != null && (hh == act || hh == GameStates.TravelHousehold);'],
  ['no household is asked further', 'bool none = hh == null || (!same && (dead || genie) && hh == Household.NpcHousehold);'],
  ['kin asked', 'bool kin = !wasHh && CqKin(d, act);'], ['household link asked', 'bool linked = !wasHh && !kin && s != null && HhLinkedNpc(s, s.CurrentInteraction);'],
  ['record asked', 'bool record = !wasHh && !kin && !linked && CqRecord(d, dead, genie);'],
  ['partner', 'if (CqIn(d.Partner, act)) return true;'], ['spouse', 'if (g.Spouse != null && CqIn(g.Spouse.SimDescription, act)) return true;'],
  ['parents, children, siblings', 'return CqAnyIn(g.Parents, act) || CqAnyIn(g.Children, act) || CqAnyIn(g.GetSiblings(), act);'],
  ['no body is gone', 'if (s == null || s.HasBeenDestroyed) code = CloudScopeCore.kGone;'],
  ['dead by state or death style', 'bool dead = d.IsDead || d.DeathStyle != SimDescription.DeathType.None, genie = d.IsGenie;'],
  ['the memo is written', 'sCqWas[id] = act;'], ['a Sim without a body is asked the same way', 'code = CqCode(d, d == null ? null : d.CreatedSim);'],
  ['grave owner', 'return CloudScopeCore.Record(dead, u != null, u != null && u.PlayerMoveable, u != null && BuOwnId(u.mOriginalHouseholdId), genie);'],
];
const scopeMissing = (t: string) => scope.filter(r => !t.includes(r[1])).map(r => r[0]);
for (const n of scopeMissing(g)) check('source: ' + n, false);
if (process.argv.includes('--mutate')) {
  for (const [n, t] of scope) check('SURVIVED without: ' + n, scopeMissing(g.replace(t, '')).length > 0);
  const lines = core.split('\n').map((l, i) => ({ l, i })).filter(x => /^ {12}if \(.*\) return /.test(x.l) && !/IsNullOrEmpty/.test(x.l));
  for (const { l, i } of lines) check('SURVIVED without: ' + l.trim(), !rules(core.split('\n').filter((_, k) => k !== i).join('\n'), '-m'));
  console.log(`cloudscope mutations: ${lines.length + scope.length} tried`);
}
console.log(bad ? `cloudscope: ${bad} FAIL` : 'cloudscope ok');
process.exit(bad ? 1 : 0);
