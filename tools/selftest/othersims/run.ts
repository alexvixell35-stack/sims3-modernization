// docs/12392 package S: types, holds, exits and the switches. Windows (.NET Framework csc).
//   node tools/selftest/othersims/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('CloudedOtherSimsCore.cs');
const ins = rd('Instantiator.cs');
const rules = (text: string, tag: string, test = 'OtherTest.cs'): boolean => {
  const c = join(out, `othersims-core${tag}.cs`), exe = join(out, `othersims-test${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, test), c], { stdio });
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
let bad = 0;
const check = (name: string, ok: boolean) => { if (!ok) { bad++; console.log('FAIL ' + name); } };
check('rules', rules(core, ''));
// marker lines of run-mutants.ts hold code text: the source checks read the code without them
const code = (t: string) => t.split('\n').filter(l => !/^\s*\/\/ mutant:/.test(l)).join('\n');
// the running events: scope walk and table (docs/handoff/clouded-situations-1228.md)
const sit = rd('CloudedOtherSimsSituations.cs'), scope = rd('CloudedOtherSimsSituationScope.cs');
const sitRules = (text: string, tag: string): boolean => {
  const c = join(out, `othersims-sit${tag}.cs`), exe = join(out, `othersims-sit-test${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  execFileSync(CSC, ['/nologo', '/nowarn:414,169,649', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'SituationGroupTest.cs'), c, join(SRC, 'DesimRefsCore.cs')], { stdio });
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
check('situations: scope and table', sitRules(sit, ''));
const scopeWiring: [string, string][] = [   // [what, the exact line]; with --mutate each line is also taken out
  ['a Sim is asked', 'if (s != null) return CqHousehold(s, out why) ? SC.kHold : SC.kPass;'],
  ['a description is asked', 'if (d != null) return CqHouseholdDesc(d, out why) ? SC.kHold : SC.kPass;'],
  ['a Sim of another world holds', 'if (o is IMiniSimDescription) return SC.kHold;'],
  ['the household itself holds', 'if (h != null) return Household.ActiveHousehold == null || h == Household.ActiveHousehold || h == GameStates.TravelHousehold ? SC.kHold : SC.kPass;'],
  ['a number of a description', 'if (n.Id is ulong) { d = SimDescription.Find((ulong)n.Id); return d != null && !CqHouseholdDesc(d, out why) ? SC.kPass : SC.kHold; }'],
  ['a number of another kind holds', 'if (!(n.Id is ObjectGuid)) return SC.kHold;'],
  ['a number of a Sim', 'return s != null && !CqHousehold(s, out why) ? SC.kPass : SC.kHold;'],
  ['woohoo: wait for its end', 'if (why == null && t.Name == "WooHooPrivacySituation") why = OsSitWooHoo(root, s);'],
  ['woohoo: the Sim asked about', 'bool busy = OsSitInWooHoo(s);'],
  ['woohoo: the others the event names', 'for (Situation c = root; c != null && !busy; c = c.Child) busy = SC.Named(c, ask) != null;'],
  ['woohoo: waits', 'if (!OsSituationCore.WooHooWaitOver(since, now)) return "woohoo";'],
  ['woohoo: a stuck wait is logged', 'if (!float.IsNegativeInfinity(since)) ShortcutLog("other-sims: WooHooPrivacySituation act=go why=woohoo-wait-over");'],
  ['a visit loses its guest first', 'if (v != null && !OsSituationCore.VisitMayGo(s == v.Guest, v.Guest == null || v.Guest.HasBeenDestroyed)) why = "guest-first";'],
  ['npc party: the order before the body goes', 'if (p != null) why = OsSitNpcParty(p, s);'],
  ['npc party: the pure order', 'int step = OsSituationCore.NpcPartyStep(s == p.Host, OsSitLive(p.Host), p.SomeGuestsHaveArrived, p.Guests.Contains(s));'],
  ['npc party: once per guest', 'if (sOsSitLeft.TryGetValue(s, out was) && was == p) return "npcparty-leaving";'],
  ['npc party: household asked again, only a guest is removed', 'if (!s.HasBeenDestroyed && !CqHousehold(s, out why) && Situation.sAllSituations.Contains(p) && p.Guests.Contains(s)) p.RemoveGuest(s, false);'],
  ['go-here-with: order and marks before the body goes', 'if (g != null) why = OsSitGoHere(g, s);'],
  ['go-here-with: followers first', 'if (!OsSituationCore.GoHereMayGo(s == g.Leader, s == g.Owner, g.Owner != g.Leader && OsSitLive(g.Owner), followers)) return "followers-first";'],
  ['go-here-with: the mark EA tests', 'if (!done.ContainsKey(x.ObjectId)) done.Add(x.ObjectId, true);'],
  ['npc party: a failed step holds', 'return "npcparty-leaving";\n            }\n            catch (Exception x) { return "failed:" + x.GetType().Name; }'],
  ['go-here-with: a failed step holds', 'return null;\n            }\n            catch (Exception x) { return "failed:" + x.GetType().Name; }'],
  ['a gone marked Sim is asked by description', 'if (s != null && s.HasBeenDestroyed && sOsSitWentSim.TryGetValue(s, out went)) return OsSitWent(went);'],
  ['a gone marked id is asked by description', 'if (s == null && sOsSitWentId.TryGetValue((ObjectGuid)n.Id, out went)) return OsSitWent(went);'],
  ['a gone household Sim holds', 'return d != null && !CqHouseholdDesc(d, out why) ? SC.kPass : SC.kHold;\n        }'],
  ['one walk per decision', 'if (!sOsSitWalked.TryGetValue(root, out why)) sOsSitWalked[root] = why = OsSitWalk(root);'],
  ['an old walk is dropped', 'if (!OsSituationCore.WalkReuse(tick == sOsSitTick, now - sOsSitAt)) { sOsSitWalked.Clear(); sOsSitTick = tick; sOsSitAt = now; }'],
  ['another event holds', 'if (x != null) return chain.Contains(x) ? SC.kPass : SC.kHold;'],
  ['actor and target of an interaction', 'if (OsSitSide(i.InstanceActor, chain) || OsSitSide(i.Target, chain)) return SC.kHold;'],
  ['chain too long holds', 'if (chain.Count >= SC.kChain) return "unreadable:chain";'],
  ['every part of the chain is read', 'foreach (Situation c in chain)\n                {\n                    string r = SC.Named(c, ask);\n                    if (r != null) return '],
  ['Sims anywhere in the world', 'foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())'],
  ['an unread list asks the Sim', 'if ((on || !read) && SC.SimHolds(CqHousehold(s, out why), read, on)) return '],
  ['a throw holds', 'catch (Exception x) { return "unreadable:" + x.GetType().Name; }'],
];
for (const [n, l] of scopeWiring) check('situation scope: ' + n, scope.split(l).length === 2);
check('cloudedossituations ships off', ins.includes('bool kCloudedOsSituations = false;') && readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8').includes('<kCloudedOsSituations value="False" />'));
check('cloudedossituations mapped', rd('Fixes.cs').includes('case "cloudedossituations": return Instantiator.kCloudedOsSituations;'));
check('cloudedossituations: switch asked first', /static bool OsSitMayGo\(Situation root, Sim s\)\s*\{\s*if \(!\(Instantiator\.kCloudedOtherSims && ShortcutOn\("cloudedossituations"\)\)\) return false;/.test(scope));
check('cloudedossituations: table, then household; a reason holds', scope.includes('string why = OsSituationCore.BodyMayGo(t.Name, ea) ? OsSitHousehold(root) : OsSituationCore.HoldWhy(t.Name);') && scope.includes('if (why == null) return true;'));
check('cloudedossituations: asked only for an event that names the Sim', /root is GroupInteractionSituation, n > 0\)\) continue;\s*if \(OsSitMayGo\(root, s\)\) continue;[^\n]*\s*return DhKept\(s, now, root\.GetType\(\)\.Name\);/.test(rd('DesimRefs.cs')));
const visit = rd('OsVisitCore.cs');
check('visit rules', rules(visit, '-v', 'OsVisitTest.cs'));
const g = code(rd('CloudedOtherSims.cs'));
for (const k of ['kCloudedOtherSims', 'kCloudedOtherSimsOwnPass', 'kCloudedScopeLog']) check(k + ' ships off', ins.includes(`bool ${k} = false;`));
check('household first in OsAsk', /OsAskBody\(Sim s[^\n]*\n\s*\{\n\s*string why;\n\s*if \(CqHousehold\(s, out why\)\) return OsHold/.test(g));
check('household again in OsLeave', /bool OsLeave\([^\n]*\n\s*\{\n\s*string why;\n\s*if \(CqHousehold\(s, out why\)\) \{[^\n]*household-touched[^\n]*return false; \}/.test(g));
check('slot rule in OsLeave', g.includes('else if (OsInSlot(s, OsCarriers('));
check('exit noted before it starts', g.indexOf('sOsLeaving[lot.LotId] = OsNow();') < g.indexOf('OsTiedLeave(s, lot) :'));
for (const f of [ins, readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8')]) check('butler held by default, other services not', /kCloudedOtherSimsHold( = | value=)"genie,tied\.pregnant,service\.butler,vehicle,rider,carrier,homeless,tourist,staff\.rolehours,service\.FakeMetaAutonomy,staff,paparazzi,deer,raccoon,ghost,unicorn,service\.Maid,service\.PizzaDelivery,service\.Babysitter,service\.Repairman,service\.Firefighter,service\.Burglar,service\.Repoman,mummy"/.test(f));
// an unproven Sim type keeps holding its lot: each is lifted by name after its game job passes
const unproven = ['tied.pregnant', 'staff', 'paparazzi', 'deer', 'raccoon', 'ghost', 'unicorn', 'service.Maid', 'service.PizzaDelivery', 'service.Babysitter', 'service.Repairman', 'service.Firefighter', 'service.Burglar', 'service.Repoman', 'mummy'];
const notHeld = (f: string) => { const l = (/kCloudedOtherSimsHold(?: = | value=)"([^"]*)"/.exec(f)?.[1] ?? '').split(','); return unproven.filter(n => !l.includes(n)); };
for (const f of [ins, readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8')]) {
  check('held by default: ' + notHeld(f).join(','), notHeld(f).length === 0);
  if (process.argv.includes('--mutate')) for (const n of unproven) check('SURVIVED without hold ' + n, notHeld(f.replace(new RegExp(`(kCloudedOtherSimsHold(?: = | value=)"[^"]*),${n}(?=[,"])`), '$1')).includes(n));
}
check('both hold tests ask by kind and log the entry', g.split('"held back: " + ').length === 3 && g.split('= OsHeldBy(s, ').length === 3 && !g.includes('OtherSimsCore.HeldBack('));
check('kind from the running situation', g.includes('sub = ss.Service.ServiceType.ToString();') && g.includes('return OtherSimsCore.HeldBy(type, sub, Instantiator.kCloudedOtherSimsHold);'));
check('leaving check for the trigger: free = null, reason ends in (retry), a throw refuses', /string OsLeavingHolds\(Lot lot\)\n\s*\{\n\s*try \{ return OsLeavingHolds\(lot\.LotId\) \? "[^"]*\(retry\)" : null; \}\n\s*catch \(Exception x\) \{ return [^\n]* \(retry\)"; \}/.test(g));
const vis = rd('CloudedOtherSimsVisitors.cs');
check('visitors ship on', ins.includes('bool kCloudedOsVisitors = true;') && readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8').includes('<kCloudedOsVisitors value="True" />'));
check('visitor switch first', /out OsAnswer a\)\n\s*\{\n[^\n]*\n\s*if \(!Instantiator\.kCloudedOsVisitors\) return false;/.test(vis));
check('visitor household before handles', vis.indexOf('CqHousehold(s, out why)') > 0 && vis.indexOf('CqHousehold(s, out why)') < vis.indexOf('string missing = OsVisitHandlesMissing();'));
check('visitor writes: the D exit and the two settle exits', !/SetState|SetToLeave\(|SetValue/.test(vis) && vis.split('.Exit(').length === 4 && /if \(plan == OsVisitCore\.kNudgeD[^\n]*\n\s*\{[^}]*\.Exit\(\);/.test(vis));
check('repo settle: scope again, then one call of EA\'s RescheduleRepossessionThenLeave', /OsVisitScope\(lot\) != OsVisitCore\.kScopeOther \|\| lot\.Household == Household\.ActiveHousehold\)\s*\{[^}]*return; \}[^\n]*\n[^\n]*SituationExited[^\n]*\n\s*\(\(MethodInfo\)OsVisitHandle\(typeof\(RepomanSituation\), "RescheduleRepossessionThenLeave"\)\)\.Invoke\(ss, null\);/.test(vis) && vis.split('"RescheduleRepossessionThenLeave")).Invoke(').length === 2);
check('settle tests scope before any write', vis.indexOf('OsVisitScope(lot) != OsVisitCore.kScopeOther') > 0 && vis.indexOf('OsVisitScope(lot) != OsVisitCore.kScopeOther') < vis.indexOf('m.Verdict = OsVisitCore.Verdict('));
check('settle never calls EA goods methods', !/"(ReturnStolenGoods|DealWithStolenGoods)"/.test(vis));
check('held visitor kind: no watch, no settle', /string held = OsHeldBy\(s, OtherSimsCore\.kService\);\n\s*if \(held != null\) [^\n]*\n\s*else OsVisitWatch\(/.test(vis) && vis.split('OsVisitWatch(s,').length === 2);
check('the pass never clouds', !/RcQueue|RcBegin|RtNow\(/.test(g));
check('off: the step does nothing', g.includes('if (!Instantiator.kCloudedOtherSims) return;'));
// the game side lines that hold a Sim: removing or changing one lets a Sim go or frees the lot too early
const holds: [string, string][] = [
  ['a throw in the ask holds', 'catch (Exception x) { a = OsHold(OtherSimsCore.kNotMine, "threw " + x.GetType().Name); }'],
  ['off holds', 'if (!Instantiator.kCloudedOtherSims) return OsHold(type, "off");'],
  ['a leaving Sim holds', 'foreach (OsExit e in sOsExits) if (e.S == s) return OsHold(e.Type, "leaving");'],
  ['held back before the rule', 'if (by != null) return OsHold(type, "held back: " + by + ", " + a.Why);'], ['held back after the rule', 'if (why != null) return OsHold(a.Type, "held back: " + why + ", " + a.Why);'],
  ['seen holds before the rule', 'if (by == null && !TownieUnseen(s, null)) return OsHold(type, "seen");'], ['seen holds after the rule', 'if (!TownieUnseen(s, null)) return OsHold(a.Type, "seen");'],
  ['ghost type read', 'FindServiceSituationInvolving(s) != null, OsIsGhost(d), d.IsGenie'], ['ghost asked by its rule', 'type == OtherSimsCore.kGhost ? OsGhostAsk(s, lot, type) :'],
  ['ghost not asked by the mummy or vehicle rule', 'type != OtherSimsCore.kGhost && OsHeldAsk('], ['ghost leaves by its rule', 'a.Type == OtherSimsCore.kGhost ? OsGhostLeave(s, lot)'],
  ['tomb mummy type read', '(!special && hh.LotHome == null)), d.IsTombMummy);'], ['mummy asked by its rule', 'type == OtherSimsCore.kMummy ? OsMummyAsk() :'],
  ['mummy not asked as a service kind', 'type != OtherSimsCore.kMummy && type != OtherSimsCore.kGhost'], ['mummy leaves by the row take', 'a.Type == OtherSimsCore.kMummy ? MuTake(s, lot, out no)'],
  ['slot holds in the ask', 'if (OsInSlot(s, carriers)) return OsHold(a.Type, "slot");'],
  ['a failed exit holds its Sim', 'if (sOsFailed.ContainsKey(s.SimDescription.SimDescriptionId + "/" + lot.LotId)) return OsHold(a.Type, "an exit failed here");'],
  ['staff kind', 'else if (type == OtherSimsCore.kStaff && s.SimDescription.AssignedRole != null) sub = s.SimDescription.AssignedRole.Type.ToString();'],
  ['only a leave answer leaves', 'if (a.Act != OtherSimsCore.kLeave || !Instantiator.kCloudedOtherSims) no = "not asked to leave";'],
  ['one household Sim holds the lot', 'if (CqHousehold(s, out why)) { household++; break; }'], ['a pass counts as a hold', 'if (a.Act != OtherSimsCore.kLeave) hold++;'],
  ['a throw in the exit is a failure', 'catch (Exception x) { ok = false; no = "threw " + x.GetType().Name; }'],
  ['newcomers asked before the exits', 'if (!OsMayClear(lot, RtScan(all), OsCarriers(all), go, null)) return;'],
  ['a waiting exit keeps the lot', 'if (r == OtherSimsCore.kExitWait) { sOsLeaving[e.L.LotId] = OsNow(); continue; }'],
  ['a timed-out exit holds its Sim', 'if (r == OtherSimsCore.kExitTimeout) sOsFailed[e.Id + "/" + e.L.LotId] = true;'],
  ['a carrier is in a slot', 'static bool OsInSlot(Sim s, Dictionary<Sim, bool> carriers) { return s.Parent != null || carriers.ContainsKey(s); }'],
];
const holdsMissing = (t: string) => holds.filter(r => !t.includes(r[1])).map(r => r[0]);
for (const n of holdsMissing(g)) check('source: ' + n, false);
if (process.argv.includes('--mutate')) {
  for (const [n, t] of holds) check('SURVIVED without: ' + n, holdsMissing(g.replace(t, '')).length > 0);
  const lines = core.split('\n').map((l, i) => ({ l, i })).filter(x => /^ {12,16}if \(.*\) return /.test(x.l) && !/IsNullOrEmpty\(holdList\)/.test(x.l));
  for (const { l, i } of lines) check('SURVIVED without: ' + l.trim(), !rules(core.split('\n').filter((_, k) => k !== i).join('\n'), '-m'));
  console.log(`othersims mutations: ${lines.length + holds.length} tried`);
  const muts: [string, string][] = [   // the scope walk
    ["DesimRefsCore.FieldsOf(o.GetType())", "o.GetType().GetFields()"],
    ['catch (Exception x) { r = "unreadable:" + x.GetType().Name; }', 'catch (Exception) { r = null; }'],
    ['catch (Exception x) { return "unreadable:" + x.GetType().Name; }', 'catch (Exception) { return null; }'],
    ['if (--left < 0) return "too-much";', ''], ['if (--left < 0)', 'if (--left <= 0)'],
    ['if (a != kWalk) return "household";', 'if (a == kHold) return "household";'], ['if (a != kWalk) return "household";', ''],
    ['if (a == kPass) return null;', ''],
    ['if (depth >= kDepth) return "too-deep";', 'if (depth >= kDepth) return null;'], ['depth >= kDepth', 'depth > kDepth'],
    ['foreach (Delegate x in g.GetInvocationList())', 'foreach (Delegate x in new Delegate[] { g.GetInvocationList()[0] })'],
    ['if (g != null)', 'if (g == v && false)'], ['if (d != null)', 'if (false)'], ['if (l != null)', 'if (false)'],
    ['(r = Value(e.Key, ask, depth + 1, ref left)) != null || ', ''], [' || (r = Value(e.Value, ask, depth + 1, ref left)) != null', ''],
    ['return Fields(v, ask, depth + 1, ref left);', 'return null;'],
    ['return household && (!listRead || onList);', 'return household && onList;'], ['return household && (!listRead || onList);', 'return household && !listRead;'],
    ['return household && (!listRead || onList);', 'return !listRead || onList;'], ['return household && (!listRead || onList);', 'return household;'],
    // Sims named by number
    ['"BroughtOverPetId", ', ''], ['"mRelationshipDictionary", ', ''], ['"mExcellentGroupieId", ', ''], ['"mNPCLeavingResult",', ''],
    ['"mFailureHandledSims", ', ''], ['"mOpportunityPushedSims", ', ''], [', "mTimeForSimToLeave" }', ' }'],
    ['if (id is ulong && (ulong)id == 0UL) return null;', ''], ['return ask(new IdRef(id)) == kPass ? null : "id";', 'return null;'],
    ['(r = Id(x.Key, ask, ref left)) != null || ', ''], [' || (r = Value(x.Value, ask, depth + 1, ref left)) != null', ''],
    // the table
    ['return sameTick && ageUs >= 0 && ageUs < kWalkReuseUs;', 'return true;'], ['return sameTick && ageUs >= 0 && ageUs < kWalkReuseUs;', 'return ageUs >= 0 && ageUs < kWalkReuseUs;'],
    ['return sameTick && ageUs >= 0 && ageUs < kWalkReuseUs;', 'return sameTick && ageUs < kWalkReuseUs;'], ['return sameTick && ageUs >= 0 && ageUs < kWalkReuseUs;', 'return sameTick && ageUs >= 0;'],
    ['if (isLeader) return !ownerLive && !followerLive;', ''], ['return !ownerLive && !followerLive;', 'return !followerLive;'], ['return !ownerLive && !followerLive;', 'return !ownerLive;'],
    ['return !isOwner || !followerLive;', 'return true;'], ['return !isOwner || !followerLive;', 'return !followerLive;'], ['"GroupingSituation", "GoHereWithSituation" };', '"GroupingSituation" };'],
    ['if (!hostBody || !arrived) return kNpcHold;', ''], ['!hostBody || !arrived', '!arrived'], ['!hostBody || !arrived', '!hostBody'],
    ['if (isHost) return kNpcHost;', ''], ['return isGuest ? kNpcLeave : kNpcGo;', 'return kNpcGo;'], ['return isGuest ? kNpcLeave : kNpcGo;', 'return kNpcLeave;'],
    ['if (History(o.GetType(), f.Name)) continue;', ''], ['if (field != "mOpportunityPushedSims") return false;', ''],
    ['if (t.Name == "NpcParty") return true;', 'return true;'], ['for (; t != null; t = t.BaseType)', 'for (int i = 0; i < 1 && t != null; i++, t = t.BaseType)'],
    ['"WooHooPrivacySituation", "NpcParty", ', '"WooHooPrivacySituation", '],
    ['return isGuest || guestGone;', 'return true;'], ['return isGuest || guestGone;', 'return isGuest;'], ['return isGuest || guestGone;', 'return guestGone;'],
    ['return ea && In(sFreeRead, name);', 'return In(sFreeRead, name);'], ['return ea && In(sFreeRead, name);', 'return ea;'],
    ['return ea && In(sFreeRead, name);', 'return ea && In(sFree, name);'], ['if (!ea) return kUnread;', ''],
    ['if (In(sFree, name)) return kFree;', ''], ['if (In(sHouseParty, name)) return kHouseParty;', ''], ['if (In(sNpcParty, name)) return kNpcParty;', ''],
    ['if (In(sService, name)) return kService;', ''], ['if (In(sFarEvent, name)) return kFarEvent;', ''], ['if (In(sChat, name)) return kChat;', ''],
    ['return type != null && (type.Contains("WooHoo") || type.Contains("TryForBaby"));', 'return type != null && type.Contains("WooHoo");'],
    ['return type != null && (type.Contains("WooHoo") || type.Contains("TryForBaby"));', 'return type != null && type.Contains("TryForBaby");'],
    ['return now - since >= kWooHooWaitHours;', 'return false;'], ['return now - since >= kWooHooWaitHours;', 'return true;'],
    ['"HouseParty", ', ''], ['"BusyCrowd", "PaperBoySituation",', '"PaperBoySituation",'], ['"GenericPrivacySituation", "InviteToLotSituation", ', '"GenericPrivacySituation", '], ['"WeddingParty", ', ''], ['"situation:" + ', '"" + '],
  ];
  for (const [a, b] of muts) {
    if (sit.split(a).length !== 2) { check('mutation text not found once: ' + a, false); continue; }
    check(`SURVIVED: ${a} => ${b}`, !sitRules(sit.replace(a, () => b), '-m'));
  }
  console.log(`situation mutations: ${muts.length} tried`);
  // [from, to]: each change must fail the visit test
  const visitMutants: [string, string][] = [
    ['return isActive ? kScopeOwn : kScopeOther;', 'return isActive ? kScopeOther : kScopeOwn;'],
    ['!lotHousehold || !activeKnown', '!lotHousehold'],
    ['if (householdSimThere) return kScopeGuest;', ''],
    ['if (v.Scope != kScopeOther) return', 'if (v.Scope == kScopeUnknown) return'],
    ['return v.Stuck ? kHold : kLive;', 'return kLive;'],
    ['if (!v.Stuck || !v.QueueEmpty) return kLive;', 'if (!v.Stuck) return kLive;'],
    ['return v.Nudged ? kHold : kNudgeD;', 'return kNudgeD;'],
    ['return v.StealRunning && !v.Stuck ? kHold : kSettleRepo;', 'return kSettleRepo;'],
    ['return v.StealRunning && !v.Stuck ? kHold : kSettleRepo;', 'return v.StealRunning ? kHold : kSettleRepo;'],
    ['if (occultOrPet) return kOccultRoll;', ''],
    ['if (child == kLeaveOk || child == kLeaveFailed || child == kWaitApprehended || child == kWaitByCar) return kFinishLeave;', ''],
    ['return child == kLeaveOk ? kKeeps : kReturns;', 'return kKeeps;'],
    ['return ranAway() ? kReturns :', 'return ranAway() ? kKeeps :'],
    ['return officerWins() ? kReturns : kKeeps;', 'return officerWins() ? kKeeps : kReturns;'],
    ['try { if (!give(goods[0])) return false; }', 'try { give(goods[0]); }'],
    ['goods.RemoveAt(0);\n            }', 'goods.RemoveAt(goods.Count - 1);\n            }'],
    ['if (goodsLeft > 0) return kStepGoods;\n            if (!officer) return kStepBurglarExit;', 'if (!officer) return kStepBurglarExit;\n            if (goodsLeft > 0) return kStepGoods;'],
    ['return officerIsThis && !curfew && teens == 0 ? kStepPoliceExit : kStepHold;', 'return kStepBurglarExit;'],
    ['if (a.Clumsy != t.Clumsy) return t.Clumsy;', 'if (a.Clumsy != t.Clumsy) return a.Clumsy;'],
    ['if (a.BodyBuilder != t.BodyBuilder) return a.BodyBuilder;', 'if (a.BodyBuilder != t.BodyBuilder) return t.BodyBuilder;'],
    ['if (a.Martial != t.Martial) return a.Martial;', ''],
    ['double p = 0.5 +', 'double p = (a.Martial ? 0.2 : 0) + 0.5 +'],
    ['return roll(p);', 'roll(p); return roll(p);'],
    ['if (missing != null) return "no handle " + missing;', ''],
    ['if (scope == kScopeOther) return "other household";', ''],
    ['return scope == kScopeOwn ? "household lot" : "unknown household";', 'return "household lot";'],
    ['if (scope == kScopeGuest) return "household Sim there";', ''],
  ];
  visitMutants.forEach(([from, to], n) => {
    check(`visit mutant ${n} not applied`, visit.includes(from));
    check(`SURVIVED visit mutant ${n}: ${from}`, !rules(visit.replace(from, to), '-vm', 'OsVisitTest.cs'));
  });
  console.log(`osvisit mutations: ${visitMutants.length} tried`);
}
console.log(bad ? `othersims: ${bad} FAIL` : 'othersims ok');
process.exit(bad ? 1 : 0);
