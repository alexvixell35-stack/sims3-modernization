// Offline self-check of the far-Sim repro verdicts (mods/ts3fixes/src/FarReproCore.cs, docs/handoff/far-newrepros-1212.md) and the
// source lines that tie the harness checks, the census and the F9 arm to them. Windows (.NET Framework csc).
//   node tools/selftest/farrepro/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import assert from 'node:assert/strict';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farrepro-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FarReproTest.cs'),
  join(SRC, 'FarReproCore.cs'), join(SRC, 'FarBuffCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

const src = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/^\s*\/\/ mutant:.*$/gm, '').replace(/\s+/g, ' ');
const has = (text: string, part: string, why: string) => assert.ok(text.includes(part), why);
const c = src('FarReproChecks.cs'), take = src('FarTake.cs'), buff = src('FarBuff.cs'), ds = src('DesimSave.cs');
// harness only: nothing but the check entry and the armed F9 note may reach this file
has(c, 'if (sFnrRace == 0 || sFnrPaused || d == null || d.Household == null || d.Household.HouseholdId != sFnrRace) return;', 'the F9 note returns at once unless a repro armed it');
has(ds, 'DsClaim(s.SimDescription, s); FnrRaceNote(s.SimDescription);', 'the F9 note sits after the claim, inside DsNote (NPC only: UdPlayer returned before)');
assert.ok(!/ShortcutOn\("farrepro|Patch\(/.test(c), 'no switch and no hook of its own');
// every pick refuses household, selected and unknown scope
has(c, 'IsPlayerSim(s), s.SimInRabbitHolePosture', 'the far pick asks the shared predicate');
has(c, '&& !IsPlayerDesc(s.SimDescription) && Ft4AgeOk(s.SimDescription)', 'the far pick asks the description scope too');
has(c, 'if (r.D == null || IsPlayerDesc(r.D) || r.D.CreatedSim != null || DrFar(r) || !DrReturnable(r.D)) continue;', 'the claim pick is NPC only');
has(c, 's.LotCurrent == lot && !UdPlayer(s) && !IsPlayerSim(s)', 'the tied pick is NPC only');
has(c, 'FnrRelBack(sFnrSim.SimDescription); sUhWokeFrom.Remove(sFnrId);', 'rerun13: the control counts only a home wake after the tie is cleared');
has(c, 'bool woke = mode == "tied-control" && sUhWokeFrom.TryGetValue(sFnrId, out wf) && wf == sFnrLot;', 'rerun13: only a home wake from the tied lot, only in the control');
assert.equal((src('FarSimT4.cs').match(/sUhWokeFrom\[id\] =/g) ?? []).length + (take.match(/sUhWokeFrom\[/g) ?? []).length + (c.match(/sUhWokeFrom\[/g) ?? []).length, 1, 'rerun13: sUhWokeFrom is written by the home wake only');
has(c, 'if (d != null && d.CreatedSim == null && !IsPlayerDesc(d)) l.Add(d);', 'party hosts offered are NPC only');
has(c, 'if (h == null || h == Household.ActiveHousehold || h.IsSpecialHousehold) return "WRONG', 'the switch target is never the active household');
has(c, 'if (sFt4.Has(id) || sDs.ContainsKey(id) || Fp.Parked(id) || sFbHeld.ContainsKey(id) || sEc.Has(id)) n++;', 'household-held reads every table');
// the end-effect moodlet comes from the harmless list only
has(c, 'if (want == FarBuffCore.kEnd && Array.IndexOf(safeEnd, t.Name) < 0) continue;', 'end-effect moodlets only from the safe list');
assert.ok(!/BuffStarving|BuffOnFire|BuffDrowning|BuffKnockedOut/.test(c), 'no deadly moodlet in the safe list');
// census: read-only, the switch is not flipped
has(buff, 'static bool FbRefuse(Sim s) { return FB.Refuse(FbClass(s), sFbAs >= 0 ? sFbAs == 1 : ShortcutOn("farsimbuffs")); }', 'the rule can be asked both ways without the switch');
has(take, 'sFbAs = buffsOn ? 0 : 1; try { xo = LgTakeExcl(s, d); } finally { sFbAs = -1; }', 'the other rule is asked for one call and always reset');
has(take, 'FarReproCore.CensusFar(cls, buffsOn, w == "eligible", farOther)', 'the census uses the core rule');
has(take, '"clouded-desim: far buffcensus far-old=" + farOld + " far-new=" + farNew + " buff-end=" + bEnd + " buff-other=" + bOther + " buff-carry=" + bCarry + " rule-on="', 'the census line');
has(take, 'const int kUhBuffCensus = 9365;', 'counters 9365-9369 (fixes-9365)');
assert.equal((src('FarBuff.cs').match(/sFbAs/g) ?? []).length + (take.match(/sFbAs/g) ?? []).length, 5, 'sFbAs is written only by the census');
has(c, 'string st = RcHarness("recloud-poll");', 'the refusal job reads the job answer, not the counters');
has(c, 'if (!FRC.HomeWakeMayAsk(HwKnownNow(), sHwKnown))', 'the known takes are checked before each guard ask');
has(c, 'if (sHwStuck < 0) sHwStuck = HwKnownNow();', 'held takes are stored at the first refusal');
has(take, 'HwReset();', 'a world reset clears the refusal job state');
has(c, 'bool forced = refused || sHwStuck >= 0;', 'a later re-cloud job does not undo a refusal already seen');
has(c, 'FRC.HomeWakeRelease(forced && lotIn,', 'the release is judged on the remembered refusal');
has(c, '" refused=" + (forced ? 1 : 0)', 'refused= prints the judged value');
has(c, 'return "WRONG: a take was released before the guard ask; " + st;', 'a take released early is a FAIL, not HOLLOW');
console.log('farrepro: core and source lines ok');
