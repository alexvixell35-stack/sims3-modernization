using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

// node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedSaveGuard.cs --check "node tools/selftest/saveguard/run.ts"
// mutant: ["a proven loss is not warned before a trip", "if (lost.Count > 0) SgNotice(", "if (false) SgNotice("]
// mutant: ["no scripts: not warned before a trip", "if (bare.Count > 0) SgNotice(", "if (false) SgNotice("]
// mutant: ["an unproven lot is warned as lost", "!e.Unproven && e.Kept == null", "e.Kept == null"]
// mutant: ["an unproven short page-in asks nothing", "else if (e.Unproven && (k.Rc == -21 || k.Unbound > 0)) SgUnsure(k.Id);", ""]
// mutant: ["an unproven lot keeps no bad mark", "SgMarkBad(id, true);   // unproven", ""]
// mutant: ["an unproven lot is copied for one save name only", "if (!u.Value.Contains(name)) due.Add", "if (u.Value.IndexOf('|') < 0) due.Add"]
// mutant: ["no copy for an unproven lot", "&& CbLive()) SgUnsureCopy(travel);", "&& CbLive()) { }"]
// mutant: ["stuck graves of a lot that is in are not short", "if (left && isIn && !sSgShort", "if (false && !sSgShort"]
// mutant: ["guard off lists plain rows", "if (sSgOff ? def : ", "if ("]
// mutant: ["carried lot listed as out", "sCarry.ContainsKey(id), def", "false, def"]
// mutant: ["no retry", "while (CloudedCore.SaveRetry(left,", "while (false && CloudedCore.SaveRetry(left,"]
// mutant: ["retry keeps the old count", "left = SgRetryLeft(); tries++;", "tries++;"]
// mutant: ["one way to page in only", "sRcLots.ContainsKey(id) && tries % 2 == 0", "sRcLots.ContainsKey(id)"]
// mutant: ["retried lot not noted for re-cloud", "if (CbIndex(id) < 0 && ScOn() && !paged.Contains(id)) paged.Add(id);", ""]
// mutant: ["a loss in play is not judged", "if ((k.Flags & CloudedCore.kFlagRefill)", "if (!sSaveBarrier || (k.Flags & CloudedCore.kFlagRefill)"]
// mutant: ["a loss in a save counts as one in play", "if (sSaveBarrier) return;", ""]
// mutant: ["a loss in play is not counted", "PatchCounters()[9335]++;", ""]
// mutant: ["a throwing short line makes the lot loaded", "catch (Exception x) { SgThrew(k.Id, \"short page-in line\", x); }", "catch (Exception) { return rc; }"]
// mutant: ["unreadable ids count as loaded", "catch (Exception y) { SgThrew(k.Id, \"page-in ids\", y); }", "catch (Exception) { return rc; }"]
// mutant: ["a throwing repaired line stops the page-in end", "catch (Exception x) { SgThrew(k.Id, \"repaired line\", x); }", "finally { }"]
// mutant: ["a short older load is accepted as whole", "if (rc == -21) SgMarkBad(id, true);", ""]
// mutant: ["a short older load refuses the save", "bool r = !e.Older && ", "bool r = "]
// mutant: ["an older page is judged by the newest census", "if (k.Older)", "if (false)"]
// mutant: ["no older page is not said", "sSgNoOlderTold[id] = true; SgNotice(CloudedSaveGuardCore.NoOlderNotice(SgOne(id)));", ""]
// mutant: ["the scan repairs a kept lot", "if (gate == CloudedSaveGuardCore.kRepairGo) { CbPageIn", "if (gate != 0) { CbPageIn"]
// mutant: ["a readable page is passed over", "0, 0, 0, 0) != -3)", "0, 0, 0, 0) == 99)"]
// mutant: ["a check that threw is never judged", "SgThrew(k.Id, \"check\", x); SgJudge(k, null, null, 0);", "SgThrew(k.Id, \"check\", x);"]
// mutant: ["a check that threw leaves graves empty", "SgJudge(k, null, null, 0); CiLotIn(k.Id, k.Rc); }", "SgJudge(k, null, null, 0); }"]
// mutant: ["partial load not kept out", "sSgPartial[k.Id] = 1;", ""]
// mutant: ["a short page-in counts as in", "int verdict = sSgOff ? rc : CloudedSaveGuardCore.kRcShort;", "int verdict = rc;"]
// mutant: ["every -21 is short", "if (!SgPageShort(e, null, 0)) return rc;", "SgPageShort(e, null, 0);"]
// mutant: ["an equal count is whole", "if (!(rc == 0 || rc == -21) || !sRcLots", "if (rc != -21 || !sRcLots"]
// mutant: ["an unreadable short lot counts as in", "&& !SgValid(o))) return rc;", "&& false)) return rc;"]
// mutant: ["an unreadable whole lot is short", "&& !SgValid(o))) return rc;", "&& true)) return rc;"]
// mutant: ["a refused page-in is judged", "if (!(rc == 0 || rc == -21) || !sRcLots", "if (!sRcLots"]
// mutant: ["a short page-in without a line", "ShortcutLog(l); DiagLine(l);   // FAIL page-in short", "// FAIL page-in short"]
// mutant: ["a short page-in is not counted", "PatchCounters()[9336]++;", ""]
// mutant: ["a repair is not told", "PatchCounters()[9337]++; ShortcutLog(r);", ""]
// mutant: ["a lot given up on is not told", "PatchCounters()[9338]++; ShortcutLog(g);", ""]
// mutant: ["retries without a ceiling", "if (n == CloudedSaveGuardCore.kShortLoads) sCbBackoff", "if (false) sCbBackoff"]
// mutant: ["loads are not counted", "sSgPartial[k.Id] = ++n;", "sSgPartial[k.Id] = n;"]
// mutant: ["no wait between retries", "sSgPartial.ContainsKey(id) && !sSaveBarrier && CbBackedOff(id)", "false"]
// mutant: ["a save waits for the retry time", " && !sSaveBarrier && CbBackedOff(id)", " && CbBackedOff(id)"]
// mutant: ["every lot waits for its retry time", "sSgPartial.ContainsKey(id) && !sSaveBarrier && CbBackedOff(id)", "!sSaveBarrier && CbBackedOff(id)"]
// mutant: ["the page's own objects are placeholders", "return sRcLots.TryGetValue(lot, out r) && r.Census.Exists(", "return sRcLots.TryGetValue(lot, out r) && !r.Census.Exists("]
// mutant: ["partial load has no entry", "SgJudge(k, null, null, 0);   // an entry", "// an entry"]
// mutant: ["guard off still blocks a partial lot", "if (sSgOff || !CloudedSaveGuardCore.Partial", "if (!CloudedSaveGuardCore.Partial"]
// mutant: ["partial lots kept over a world quit", "sSgPartial.Clear(); ", ""]
// mutant: ["a save check that throws refuses every save again", "SgCheckThrew(kSgOutThrew, \"out list\", x); return new List<ulong>();", "return null;"]
// mutant: ["a save check that works again is not forgotten", "List<ulong> r = SgOut(); SgCheckOk(kSgOutThrew); return r;", "return SgOut();"]
// mutant: ["a throw drops the refusal already found", "kind) | sSgRefused;", "kind);"]
// mutant: ["a check that keeps throwing is silent", "SgNotice(CloudedSaveGuardCore.kCheckThrewAgain);", ""]
// mutant: ["a throwing short check reaches EA", "return SgChecked(kSgShortThrew, \"short check\", travel, kind, delegate { return SgRefuseRun(travel, kind); });", "return SgRefuseRun(travel, kind);"]
// mutant: ["page in first keeps the short retry", "sSgMove || Instantiator.kCloudedSavePageInFirst, unchecked", "sSgMove, unchecked"]
// mutant: ["a half loaded lot is waited for without the native skip", "SgOut().FindAll(id => !SgHold(id)).Count", "SgOut().Count"]
// mutant: ["a half loaded lot is never tried again", "&& CloudedIc.Reserve(15, 0, 0) != 1", ""]
// mutant: ["every lot waits without the native skip", "sSgPartial.ContainsKey(id) && CloudedIc.Reserve", "CloudedIc.Reserve"]
// mutant: ["the mark outlives a whole load", "if (sSgPartial.Remove(k.Id))", "if (sSgPartial.ContainsKey(k.Id))"]
// mutant: ["a whole repair is written with no copy", "sSgShort.Add(new SgEntry { K = k, Id = id, Older = true,", "if (rc == -21) sSgShort.Add(new SgEntry { K = k, Id = id, Older = true,"]
// mutant: ["the older entry goes with the half load's", "e.Id == k.Id && !e.Older", "e.Id == k.Id"]
// mutant: ["the half load's entry outlives a whole load", "sSgShort.RemoveAll(e => e.Id == k.Id && !e.Older); sSgAsked.Remove(k.Id);", "sSgAsked.Remove(k.Id);"]
// mutant: ["the half load's question outlives a whole load", "sSgShort.RemoveAll(e => e.Id == k.Id && !e.Older); sSgAsked.Remove(k.Id);", "sSgShort.RemoveAll(e => e.Id == k.Id);"]
// mutant: ["every retry is a new loss", "SgLoadedAgain(k, n); return;", "SgLoadedAgain(k, n);"]
// mutant: ["the lot's own half counts as spawns", "return sSgPartial.ContainsKey(id) ? new List<GameObject>() : sp;", "return sp;"]
// mutant: ["no lot has spawns", "return sSgPartial.ContainsKey(id) ? new List<GameObject>() : sp;", "return new List<GameObject>();"]
// mutant: ["a deferred lot is not loaded beside content", "if (left > 0 && (travel || sSgMove || sThLast)) left = SgLastTry(paged);", "if (left > 0 && (travel || sSgMove || sThLast)) { }"]
// mutant: ["a normal save loads beside everything", "if (left > 0 && (travel || sSgMove || sThLast))", "if (left > 0)"]
// mutant: ["a town move has no last try", "if (left > 0 && (travel || sSgMove || sThLast))", "if (left > 0 && travel)"]
// mutant: ["a lot with a page gets the last try", "if (!CslDeferred(id) || sCbHhBorn", "if (sCbHhBorn"]
// mutant: ["a household-born lot gets the last try", " || sCbHhBorn.ContainsKey(id) || ", " || "]
// mutant: ["a lot without a Lot object gets the last try", " || LotManager.GetLot(id) == null || SgHold(id)", " || SgHold(id)"]
// mutant: ["a half loaded lot is loaded twice by the last try", " || SgHold(id)) continue;", ") continue;"]
// mutant: ["the rule stays on after the last try", "finally { sSgLastTry = 0; }", "finally { }"]
// mutant: ["the rule is not on in the last try", "sSgLastTry = id;", ""]
// mutant: ["the reason is not kept", "sSgRc[k.Id] = rc;", ""]
// mutant: ["the last save's reason is shown", "sSgRc.Clear(); ", ""]
// mutant: ["town move has the short retry", "travel || sSgMove || Instantiator", "travel || Instantiator"]
// mutant: ["short lot refuses the town move", "Refuses(bad, ignored, hh,", "Refuses(bad, travel, hh,"]
// mutant: ["a background save uses up the question", "!CloudedSaveGuardCore.Quiet(kind) && ", ""]
// mutant: ["beside noted in play", "if (!sSaveBarrier || sSgOff) return;", "if (sSgOff) return;"]
// mutant: ["old beside note used", " sSgBeside.Remove(k.Id);", ""]
// mutant: ["a save's beside note used in play", "if (sSaveBarrier && sSgBeside", "if (sSgBeside"]
// mutant: ["beside note of the last save used", "sSgBeside.Clear();", ""]
// mutant: ["beside loss not judged", "return bad || e.BesideLost.Count > 0;", "return bad;"]
// mutant: ["page loss hidden by the beside check", "return bad || e.BesideLost.Count > 0;", "return e.BesideLost.Count > 0;"]
// mutant: ["what left later is a beside loss", "ids, SgValid), e.BesideLost);", "ids, SgValid), null);"]
// mutant: ["doubled objects not logged", "out e.Beside)) SgDoubled(e);", "out e.Beside)) { }"]
// mutant: ["plant fruit counts as doubled", "live.RemoveAll(s => { ulong o;", "live.FindAll(s => { ulong o;"]
// mutant: ["kind not read from the stack", "return CloudedSaveGuardCore.Kind(f);", "return CloudedSaveGuardCore.kGame;"]
// mutant: ["refill row judged", "if ((k.Flags & CloudedCore.kFlagRefill) != 0)", "if (false)"]
// mutant: ["refill row is silent", "try { SgNotJudged(k, st != null", "if (false) try { SgNotJudged(k, st != null"]
// mutant: ["refill: CbFinish's count not used", "st != null ? st.Count : CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), \"refill\"", "CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), \"refill\""]
// mutant: ["guard off names rows", "if (sSgOff) return;   // harness only", ""]
// mutant: ["an extra object hides a loss", "e.Unproven = n != e.K.N || st.Census != e.K.C;", "e.Unproven = st.Census != e.K.C;"]
// mutant: ["another class hides a loss", "e.Unproven = n != e.K.N || st.Census != e.K.C;", "e.Unproven = n != e.K.N;"]
// mutant: ["a whole lot is named", "e.Unproven = n != e.K.N || st.Census != e.K.C;", "e.Unproven = true;"]
// mutant: ["deferred row named as born", "e.K.Defer ? \"deferred\" : \"born\"", "\"born\""]
// mutant: ["pending check not judged", "foreach (CbCheck k in sCbChecks) if", "foreach (CbCheck k in new List<CbCheck>()) if"]
// mutant: ["unreadable lot is written", "catch (Exception x) { bad = true;", "catch (Exception x) { bad = false;"]
// mutant: ["household lot refused", "bool hh = CarryExempt(LotManager.GetLot(e.Id));", "bool hh = false;"]
// mutant: ["travel refused", "Refuses(bad, ignored, hh,", "Refuses(bad, false, hh,"]
// mutant: ["last lot decides alone", "refuse |= r;", "refuse = r;"]
// mutant: ["healed lot stays refused", "if (!bad) { sSgShort.RemoveAt(i); sSgAsked.Remove(e.Id); SgCeilingClear(e); continue; }", "if (!bad) { }"]
// mutant: ["guard off still refuses", "if (sSgOff) return false;", ""]
// mutant: ["mark of another source used", "CloudedCore.ClassCensus(cls) == k.C", "true"]
// mutant: ["mark never used", "CloudedCore.ClassCensus(cls) == k.C", "false"]
// mutant: ["saved census of a re-cloud row not used", "if (sSgSaved != null && sSgSaved.TryGetValue(k.Id, out src)) return src;", ""]
// mutant: ["later loss refuses", "StillLost(lost, e.Lost)", "StillLost(lost, null)"]
// mutant: ["merged trees lost", "List<ulong> gone = CbTreeMergedIds(e.Id, want, ids, new List<ulong>());", "List<ulong> gone = new List<ulong>();"]
// mutant: ["station pieces lost", "gone.AddRange(drop);", ""]
// mutant: ["refused station rule used", "CbStationsNow(e.Id, want, ids, drop) != null", "CbStationsNow(e.Id, want, ids, drop) != drop"]
// mutant: ["boat objects hide or count", "if (sail != null) { src", "if (false) { src"]
// mutant: ["kept set piece not counted", "n += Math.Max(0, SgKeptPieces(e.Id) - paired);", ""]
// mutant: ["paired set piece counted twice", "SgKeptPieces(e.Id) - paired", "SgKeptPieces(e.Id)"]
// mutant: ["waiting check without the pass delta", "CwtPassAdjust(e.Id, st, true);", ""]
// mutant: ["the guard's look takes the pass delta", "CwtPassAdjust(e.Id, st, true);", "CwtPassAdjust(e.Id, st, false);"]
// mutant: ["waiting check without the merged trees", "CbPageInTreeMerged(e.Id, st);", ""]
// mutant: ["waiting check without what a Sim took", "CbLeftDuringWait(e.Id, st);", ""]
// mutant: ["CbFinish's state adjusted twice", "if (st == null)", "if (true)"]
// mutant: ["retry does not refresh the save gate", "SbAlive();   // the retry", "// the retry"]
// mutant: ["every save is the first", "if (!sCarryRedo) sSgSave = ++SaveRun.Saves;", ""]
// mutant: ["the redo counts as the next save", "if (!sCarryRedo) sSgSave = ++SaveRun.Saves;", "sSgSave++;"]
// mutant: ["asked in this save counts as asked", "asked < sSgSave", "asked <= sSgSave"]
// mutant: ["a refusal is not remembered", "&& !sSgAsked.ContainsKey(e.Id)) sSgAsked[e.Id] = sSgSave;", "&& false) { }"]
// mutant: ["a lot that was only logged counts as asked", "if (r && !CloudedSaveGuardCore.Quiet(kind) && !sSgAsked.ContainsKey(e.Id))", "if (!CloudedSaveGuardCore.Quiet(kind) && !sSgAsked.ContainsKey(e.Id))"]
// mutant: ["the setting is not read", "hh, before, Instantiator.kCloudedSaveRefuseShort", "hh, before, false"]
// mutant: ["a later save is silent", "PatchCounters()[9333]++;", "if (before) continue; PatchCounters()[9333]++;"]
// mutant: ["healed lot still counts as asked", "sSgShort.RemoveAt(i); sSgAsked.Remove(e.Id); continue;", "sSgShort.RemoveAt(i); continue;"]
// mutant: ["healthy page-in drops an unasked loss", "if (!sSgAsked.ContainsKey(id) || ", "if ("]
// mutant: ["healthy page-in keeps an asked loss", "SgHealthy(k.Id); return;", "return;"]
// mutant: ["cleared lot still counts as asked", "sSgAsked.Remove(id);", ""]
// mutant: ["old entry beside the new one", "sSgShort.RemoveAll(o => o.Id == k.Id);", ""]
// mutant: ["short lots kept over a world quit", "sSgShort.Clear(); ", ""]
// mutant: ["asked lots kept over a world quit", "sSgAsked.Clear(); ", ""]
// mutant: ["out: refused once, then written empty (2262bd3bc)", "outOnly.FindAll(o => !SgOutLetGo(o, asked)).Count", "outOnly.FindAll(o => !asked.ContainsKey(o)).Count"]
// mutant: ["a lot that is out is never refused", "bool r = CloudedCore.SaveRefuse(sep ? outOnly.Count : outOnly.FindAll(o => !SgOutLetGo(o, asked)).Count, ignored && !sep);", "bool r = false;"]
// mutant: ["out: unknown count is written", "if (ids == null) { ids = new List<ulong>(); ids.Add(0); }", "if (ids == null) ids = new List<ulong>();"]
// mutant: ["out: the retry of the same save counts as the next one", "asked.TryGetValue(id, out a) && a < sSgSave;", "asked.TryGetValue(id, out a) && a <= sSgSave;"]
// mutant: ["out: a background save asks the player", "if (r && !CloudedSaveGuardCore.Quiet(kind)) foreach", "if (r) foreach"]
// mutant: ["out: a lot that came in stays asked", "if (!ids.Contains(id)) SgOutForget(id);", "if (false) SgOutForget(id);"]
// mutant: ["out: asked lots kept over a world quit", "sSgOutAsked.Clear(); ", ""]
// mutant: ["the last save's census kept over a world quit", " sSgSaved = null; foreach", " foreach"]
// mutant: ["no scripts: the lot is not named", "foreach (ulong id in sSgNoScript.Keys) if (!ids.Contains(id)) ids.Add(id);", ""]
// mutant: ["no scripts: a lot that is out is listed twice", "foreach (ulong id in sSgNoScript.Keys) if (!ids.Contains(id)) ids.Add(id);", "ids.AddRange(sSgNoScript.Keys);"]
// mutant: ["a deferred lot's lost ids are not asked", "if (k.Defer && (rc == 0 || rc == -21)) k.RowLost = SgRowLost(k.Id);", ""]
// mutant: ["a deferred lot's lost ids are not judged", "if (e.K.RowLost > 0 && (e.K.RowLost", "if (false && (e.K.RowLost"]
// mutant: ["a deferred lot stays short when its objects are back", "(e.K.RowLost = SgRowLost(e.Id)) > 0", "e.K.RowLost > 0"]
// mutant: ["what a Sim takes later counts as lost", "if (e.K.RowLost > 0 && (e.K", "if (e.K.Defer && (e.K"]
// mutant: ["an unknown id list is a loss", "all == uint.MaxValue || on == uint.MaxValue || ", ""]
// mutant: ["load-now: a lot that is gone is held at every save and trip", "if (CloudedIc.LotCount(Lo(id), Hi(id)) < 0 && LotManager.GetLot(id) == null)\n            {", "if (false)\n            {"]
// mutant: ["load-now: a lot native cannot count is gone", "if (CloudedIc.LotCount(Lo(id), Hi(id)) < 0 && LotManager.GetLot(id) == null)", "if (LotManager.GetLot(id) == null)"]
// mutant: ["load-now: a lot the scripts do not have yet is gone", "if (CloudedIc.LotCount(Lo(id), Hi(id)) < 0 && LotManager.GetLot(id) == null)", "if (CloudedIc.LotCount(Lo(id), Hi(id)) < 0)"]
// mutant: ["load-now: a lot that is gone ends silently", "ShortcutLog(l); DiagLine(l);\n                return;", "return;"]
// mutant: ["load-now: a lot that lost objects is fine", "if (k.RowLost > 0 || k.RowExtra > 0) SgJudge(k, null, null, 0);", ""]
// mutant: ["no scripts: kept over a world quit", "sSgNoScript.Clear(); ", ""]
// mutant: ["no scripts: loaded a second time", "return sSgNoScript.ContainsKey(id) || sSgPartial", "return sSgPartial"]
// mutant: ["no scripts: the log gives another reason", "if (sSgNoScript.TryGetValue(id, out ns)) return", "if (false) return"]
// mutant: ["no scripts: named at every look", "if (sSgNoScript.ContainsKey(id)) return;", ""]
// mutant: ["out: written without the last try", "else if (left > 0 && SgOutAsked(SgOut())) left = SgLastTry(paged);", ""]
// mutant: ["out: last try before the refusal", "else if (left > 0 && SgOutAsked(SgOut()))", "else if (left > 0)"]
// mutant: ["no setting line", "ShortcutLog(s); DiagLine(s);", ""]
// mutant: ["graves stay empty in the write", "            SgGraves(ignored);\n", ""]
// mutant: ["a refused save empties the hold of a lot that is out", "if (!isIn && !written) continue;", ""]
// mutant: ["only lots that are in get their dead Sims", "if (!isIn && !written) continue;", "if (!isIn) continue;"]
// mutant: ["only a travel save gives dead Sims back", "if (!isIn && !written) continue;", "if (!written) continue;"]
// mutant: ["a lot that is out counts as in", "bool isIn = CbIndex(id) < 0;", "bool isIn = true;"]
// mutant: ["a grave that throws stops the next lot", "catch (Exception x) { SgThrew(id, \"graves\", x); }", "catch (Exception x) { SgThrew(id, \"graves\", x); return; }"]
// mutant: ["a dead Sim in no save is not named", "bool left = CiUrnsHeld(id);", "bool left = false;"]
// mutant: ["no load line", "if (ScOn()) return;", "return;"]
// mutant: ["the half load is forced on every lot", "if (id != sSgHalf) return;", "if (sSgHalf == 0) return;"]
// mutant: ["the half load is forced again on the retry", "sSgHalf = 0;   // one load", "// one load"]
// mutant: ["the half load takes every object", "|| i++ % 3 != 0) continue;", ") continue;"]
// mutant: ["a sample under a player's save name", "name == null || !name.StartsWith(\"Repro-\", StringComparison.Ordinal)", "name == null"]
// mutant: ["saveguard-on leaves the half load armed", "{ sSgOff = sSgFailIn = sSgThrow = sSgNoPageIn = false; sSgHalf = sKoLot = 0; }", "sSgOff = sSgFailIn = sSgThrow = sSgNoPageIn = false;"]
// mutant: ["load line always", "if (ScOn()) return;", ""]
// mutant: ["an older native is asked for saved ids", "if (CloudedIc.Version() < 19) return 0;\n            uint all = CloudedIc.DeferRow(Lo(id), Hi(id), 5), on = CloudedIc.DeferRow(Lo(id), Hi(id), 4);\n            return", "uint all = CloudedIc.DeferRow(Lo(id), Hi(id), 5), on = CloudedIc.DeferRow(Lo(id), Hi(id), 4);\n            return"]
// mutant: ["a born row is asked for saved ids", "if (k.Defer && (rc == 0 || rc == -21)) k.RowLost", "if (rc == 0 || rc == -21) k.RowLost"]
// mutant: ["a refused page-in is asked for saved ids", "if (k.Defer && (rc == 0 || rc == -21)) k.RowLost", "if (k.Defer) k.RowLost"]
// mutant: ["a write that was never armed counts as copied", "if (res == 1 && name", "if ((res == 1 || armed != 1) && name"]
// mutant: ["a trip is armed with no save named", "!travel || CloudedIc.KeepFrom(SgTripSave()) == 1", "true"]
// mutant: ["a trip from a vacation world names the world file", "return CloudedSaveGuardCore.TripSave(Sims3.Gameplay.GameStates.LoadFileName, away);", "return Sims3.Gameplay.GameStates.LoadFileName;"]
// mutant: ["a failed copy is not tried again", "if (res == 1 && name != \"||\")", "if (name != \"||\")"]
// mutant: ["a made copy is made again", "foreach (SgEntry e in sh) e.Kept += name;", ""]
// mutant: ["a short lot is written without a full copy", "if (!r) sSgKeepShort.Add(e);", ""]
// mutant: ["a refused lot counts as written", "if (!r) sSgKeepShort.Add(e);", "sSgKeepShort.Add(e);"]
// mutant: ["a full copy at every save", "FindAll(e => e.Kept == null || !e.Kept.Contains(name))", "FindAll(e => true)"]
// mutant: ["a short lot's copy counts for every name", "e.Kept == null || !e.Kept.Contains(name)", "e.Kept == null"]
// mutant: ["an unarmed copy is never refused", "if (CloudedSaveGuardCore.UnarmedRefuses(", "if (false && CloudedSaveGuardCore.UnarmedRefuses("]
// mutant: ["the next save does not disarm", "static void SgDisarm() { try { CloudedIc.Carry(13, 1, 0)", "static void SgDisarm() { try { CloudedIc.Carry(13, 0, 0)"]
// mutant: ["the copy is not armed", "armed = CloudedIc.Carry(12, strict ? 1u : 0u, 0);", ";"]
// mutant: ["no warning before the write", "SgSay(CloudedSaveGuardCore.KeepNotice(", "if (false) SgSay(CloudedSaveGuardCore.KeepNotice("]
// mutant: ["the travel hold arms a copy", "|| kind == CloudedSaveGuardCore.kHold || !CbLive()", "|| !CbLive()"]
// mutant: ["a refused save is not told", "if (CloudedSaveGuardCore.KeepRefused(strict, armed, res, w))", "if (false)"]
// mutant: ["a travel save or a town move is refused for its copy", "bool refusable = !CloudedSaveGuardCore.Written(travel, kind);", "bool refusable = true;"]
// mutant: ["a write without its copy is not counted", "PatchCounters()[9582]++;", ""]
// mutant: ["the native copy is not told to refuse", "CloudedIc.Carry(12, strict ? 1u : 0u, 0)", "CloudedIc.Carry(12, 0, 0)"]
// mutant: ["no old file of the name counts as a copy", "if (res == 1 && name", "if ((res == 1 || res == 2) && name"]
// mutant: ["a write with no save name marks the copy", "res == 1 && name != \"||\"", "res == 1"]
// mutant: ["a failed copy is silent", "if (warned && !urnOnly &&", "if (false && !urnOnly &&"]
// mutant: ["no scripts: refused at every save", "if (!r) sSgKeepNoScript.Add(id);\n            return r;", "return true;"]
// mutant: ["no scripts: counted as out", "ids.FindAll(o => !sSgNoScript.ContainsKey(o))", "new List<ulong>(ids)"]
// mutant: ["no scripts: never refused", "foreach (ulong id in sSgNoScript.Keys) r |= SgNoScriptRefuse(", "foreach (ulong id in sSgNoScript.Keys) SgNoScriptRefuse("]
// mutant: ["no scripts: written without a full copy", "if (!r) sSgKeepNoScript.Add(id);", ""]
// mutant: ["no scripts: a full copy at every save", "!(sSgNoScriptKept.TryGetValue(o, out m) && m.Contains(name))", "true"]
// mutant: ["no scripts: a copy counts for every name", "sSgNoScriptKept.TryGetValue(o, out m) && m.Contains(name)", "sSgNoScriptKept.TryGetValue(o, out m)"]
// mutant: ["no scripts: a made copy is made again", "sSgNoScriptKept[id] = m + name;", ""]
// mutant: ["no scripts: asked at the travel hold", "if (r && kind == CloudedSaveGuardCore.kGame && !sSgNoScriptAsked", "if (r && !sSgNoScriptAsked"]
// mutant: ["no scripts: the question kept over a world quit", "sSgNoScriptAsked.Clear(); ", ""]
// mutant: ["no scripts: the copy kept over a world quit", "sSgNoScriptKept.Clear(); ", ""]
// mutant: ["no scripts: the last write's lots are copied", "sSgKeepNoScript.Clear(); sSgKeepOut.Clear();   // this write", "sSgKeepOut.Clear();   // this write"]
// mutant: ["a refused write's lots are copied by a write that is not live", "kind == CloudedSaveGuardCore.kHold || !CbLive())", "kind == CloudedSaveGuardCore.kHold)"]
// mutant: ["the lots of the last write are used", "sSgKeepShort.Clear();   // this write", "// this write"]
// mutant: ["the next write copies again", "sSgKeepNoScript.Clear(); sSgKeepOut.Clear();   // used", "sSgKeepOut.Clear();   // used"]
// mutant: ["load-now: a whole lot is judged by the count", "if (k.RowLost > 0 || k.RowExtra > 0) SgJudge(k, null, null, 0);", "SgJudge(k, null, null, 0);"]
// mutant: ["one too many is not judged", "if (e.K.RowExtra > 0) { e.What", "if (false) { e.What"]
// mutant: ["load-now: one too many is fine", "if (k.RowLost > 0 || k.RowExtra > 0) SgJudge", "if (k.RowLost > 0) SgJudge"]
// mutant: ["load-now: one too many is not asked", "k.RowExtra = SgRowExtra(id, -1);", ""]
// mutant: ["what stood there before counts as too many", "- on - Math.Max(0, before);", "- on;"]
// mutant: ["too many without an id list", "if (all == uint.MaxValue || on == uint.MaxValue) return 0;\n            long x", "if (on == uint.MaxValue) return 0;\n            long x"]
// mutant: ["an older native is asked for too many", "if (CloudedIc.Version() < 19) return 0;\n            uint all = CloudedIc.DeferRow(Lo(id), Hi(id), 5), on = CloudedIc.DeferRow(Lo(id), Hi(id), 4);\n            int now", "uint all = CloudedIc.DeferRow(Lo(id), Hi(id), 5), on = CloudedIc.DeferRow(Lo(id), Hi(id), 4);\n            int now"]
namespace Ts3Fixes
{
    // Save guard (docs/handoff/save-empty-lot-1212.md): always on with clouding, no player switch. A save with a lot out (its content
    // exists only as our page) or a short lot (its page-in lost objects) is written after a full copy of the old save, with a warning
    // (rule 12-27, SgWriteJudge); it is logged and counted. Rules: CloudedSaveGuardCore.
    public static partial class Fixes
    {
        static bool sSgOff, sSgFailIn, sSgThrow;   // harness only (saveguard-off / -fail / -throw), cleared by saveguard-on; every save logs them
        static ulong sKoLot;   // harness only (saveguard-keepout:<lot>): every page-in of this lot is refused, in a save or not; 0 = off, cleared by saveguard-on
        // TEST ONLY (saveguard-nopagein, default off, no ini key, one save only, also cleared by saveguard-on and world quit; docs/1060 §11.15): a save keeps the lots that
        // are out as they are, so the written file LACKS their contents. A sample for the offline merge tool, never to be played
        static bool sSgNoPageIn;
        // the next game save's own run takes the arm, whatever becomes of that save: "" = the name is unknown, null = a normal save
        static string SgNoPageInTake(string kind, string name)
        {
            if (!sSgNoPageIn || kind != CloudedSaveGuardCore.kGame) return null;
            sSgNoPageIn = false;
            return name ?? "";
        }
        // the sample leaves out lots that nothing but clouding protects: never a household or unknown-scope one, never a lot half in or
        // without its saved scripts, never with the guard off (SgRefuse would be a no-op)
        static bool SgSampleRefuses()
        {
            sSgKeepNoScript.Clear(); sSgKeepOut.Clear();   // this write (SgOutRefuse does not run)
            if (sSgOff || sSgPartial.Count + sSgNoScript.Count > 0) return true;
            foreach (ulong id in SgOut()) if (CarryExempt(LotManager.GetLot(id))) return true;
            return false;
        }
        // the armed save's write instead of the normal one. Only under a Repro-* name (name = EA's name of the save being written, null or "" =
        // unknown): any other name is a player's save, refused. The TEST SAMPLE line means the file was written
        static uint SgSampleWrite(bool travel, string kind, string name, SgWriteFn ea)
        {
            string why = null;
            if (name == null || !name.StartsWith("Repro-", StringComparison.Ordinal)) why = "the save is not named Repro-*";
            else if (CbLive() && SgSampleRefuses()) why = "guard off, a half loaded or script-less lot, or a household or unknown-scope lot out";
            else if (CbLive() && (SgRefuse(travel, kind) | BuSaveRefuse(travel, kind))) why = "a short lot or a lost urn";
            int n = why == null ? SgOut().Count : 0;
            uint r = why != null ? 11u : SgKeepWrite(travel, kind, delegate { return SgManifestWrite(travel, kind, ea); });
            DiagLine(r == 0 ? "save-nopagein: TEST SAMPLE, never load it or copy it to a player's Saves; lot contents are not in this file, kind=" + kind + " out=" + n
                : "save-nopagein: refused, no sample written kind=" + kind + " name=" + (name ?? "?") + ": " + (why ?? "write=" + r));
            return r;
        }
        static ulong sSgHalf;   // harness only (saveguard-half:<lot>): the next page-in of this re-clouded lot loses every third object
        static int sSgT0 { get { return SaveRun.Cur.sSgT0; } set { SaveRun.Cur.sSgT0 = value; } }
        // Source = census lines of the page-in's source, null = only the object count N is known; Lost = what was lost at the first look
        // Beside = what stood on the lot before its page loaded beside it (a page-in of this save), BesideLost as Lost
        sealed class SgEntry { public CbCheck K; public ulong Id; public List<string> Source, Lost, Beside, BesideLost; public string What, Kept; public bool Unproven, Older, Whole; }   // Kept: "|name|" per save a full copy was made of before it was written as it is
        static readonly List<SgEntry> sSgShort = new List<SgEntry>();   // stays over saves, until the lot is whole again or the world quits
        static Dictionary<ulong, List<string>> sSgSaved { get { return SaveRun.Cur.sSgSaved; } set { SaveRun.Cur.sSgSaved = value; } }   // sRcSaved as it was before this save

        static readonly Dictionary<ulong, int> sSgAsked = new Dictionary<ulong, int>();   // short lot -> the save that was first refused for it
        static int sSgSave { get { return SaveRun.Cur.sSgSave; } set { SaveRun.Cur.sSgSave = value; } }   // number of this save; the second write of a failed save keeps it

        static readonly Dictionary<ulong, int> sSgPartial = new Dictionary<ulong, int>();   // half loaded (lot -> loads so far): out until a later try loads the rest, or the world quits
        static Dictionary<ulong, int> sSgRc { get { return SaveRun.Cur.sSgRc; } set { SaveRun.Cur.sSgRc = value; } }   // this save: lot -> result of its last refused page-in
        static Dictionary<ulong, List<string>> sSgBeside { get { return SaveRun.Cur.sSgBeside; } set { SaveRun.Cur.sSgBeside = value; } }
        static bool sSgTrip { get { return SaveRun.Cur.sSgTrip; } set { SaveRun.Cur.sSgTrip = value; } }   // the running save is a trip's: CloudedCore.TripWait holds for it
        static bool sSgMove { get { return SaveRun.Cur.sSgMove; } set { SaveRun.Cur.sSgMove = value; } }   // the running save is the town move's (CloudedSaveGuardCore.Ignored)

        static readonly Dictionary<ulong, int> sSgOutAsked = new Dictionary<ulong, int>();   // lot that is out -> the save that was first refused for it
        // a lot that stays out: allowed after one refusal per lot (SgOutRefuse). Trips and town moves have their own, so neither uses up the other
        static readonly Dictionary<ulong, int> sSgOutHeld = new Dictionary<ulong, int>();
        static readonly Dictionary<ulong, string> sSgOutKept = new Dictionary<ulong, string>();   // "|name|" per save a full copy was made of before it was written
        static readonly Dictionary<ulong, bool> sSgTried = new Dictionary<ulong, bool>();   // this save's retry ran for the lot (SgRetry)
        static readonly List<ulong> sSgKeepOut = new List<ulong>();   // this write: lots written while still out
        // review F1 (Rodney: warn, make a full copy of the save, then save): this save's lots that are first refused (Ask) or written as they are (Keep)
        static readonly List<SgEntry> sSgKeepShort = new List<SgEntry>();   // this write: short lots written as they are for the first time
        static readonly List<ulong> sSgKeepNoScript = new List<ulong>();   // this write: lots without their scripts written for the first time (sSgNoScriptKept)
        // save name -> the save refused because no full copy could be armed; cleared by a successful save and a world quit
        static string sSgName { get { return SaveRun.Cur.sSgName; } set { SaveRun.Cur.sSgName = value; } }   // this game save's name (CnSave)
        static void SgTarget(string name, bool there) { sSgName = (name ?? "").ToLowerInvariant(); CloudedSaveGuardCore.TargetGone = !there; }

        static readonly Dictionary<ulong, bool> sSgCopyTold = new Dictionary<ulong, bool>();   // one notice per lot and session
        static readonly Dictionary<ulong, string> sSgUnsure = new Dictionary<ulong, string>();   // unproven first load: see SgUnsureCopy
        static void SgMarkCopied(ulong id, string name)
        {
            string m;
            sSgOutKept[id] = (sSgOutKept.TryGetValue(id, out m) ? m : "") + name;
            if (sSgNoScript.ContainsKey(id)) sSgNoScriptKept[id] = (sSgNoScriptKept.TryGetValue(id, out m) ? m : "") + name;
            foreach (SgEntry e in sSgShort) if (e.Id == id) e.Kept += name;
        }
        public delegate uint SgWriteFn();
        static void SgShortReset() { sSgUnsure.Clear(); sSgRepair.Clear(); sSgNoOlderTold.Clear(); sSgOlderTold.Clear(); sSgRepairHeld.Clear(); sSgRepairWait.Clear(); sSgRepairTries.Clear(); sSgRepairWaits.Clear(); sSgRepairDue.Clear(); sSgRepairDueWait.Clear(); sSgRepairTold.Clear(); sSgRepairLocked.Clear(); sSgFromOlder.Clear(); CloudedSaveGuardCore.TargetGone = false; sSgShort.Clear(); sSgAsked.Clear(); sSgPartial.Clear(); sSgNoScript.Clear(); sSgNoScriptAsked.Clear(); sSgNoScriptKept.Clear(); sSgOutAsked.Clear(); sSgOutHeld.Clear(); sSgOutKept.Clear(); sSgCopyTold.Clear(); sSgLateTold.Clear(); sSgWaited.Clear(); sSgTried.Clear(); sSgKeepOut.Clear(); sFsAccepted.Clear(); sSgTripTold = false; sSgUrnTold.Clear(); sSgNoPageIn = false; sSgSaved = null; foreach (string k in new List<string>(sSgNoCopy.Keys)) sSgNoCopy[k] = false; }   // sSgSaved: another save of the world may load next

        // docs/370 sec. 233: lots whose saved objects stand there without their saved scripts -> why. A save would write them broken over the
        // file that has them whole. Also when their row has ended. Nothing brings their scripts back before the world is loaded again, so
        // (review F4) the player's save is refused once and told why; after that every save and trip goes on after a notice and a full copy
        // of the save (SgOutRefuse, SgKeepWrite). The travel hold and the town move never wait for them.
        static readonly Dictionary<ulong, string> sSgNoScript = new Dictionary<ulong, string>();
        static readonly Dictionary<ulong, int> sSgNoScriptAsked = new Dictionary<ulong, int>();   // the player's save that was refused for it
        static readonly Dictionary<ulong, string> sSgNoScriptKept = new Dictionary<ulong, string>();   // as sSgOutKept
        // lot-source-keep-1227: native's mark of a lot whose older pages are its last good source (kept in our files over a reload); a whole
        // load clears it
        static void SgMarkBad(ulong id, bool bad) { try { CloudedIc.Carry(bad ? 20 : 21, Lo(id), Hi(id)); } catch (Exception x) { ShortcutLog("save-guard: bad mark lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); } }

        // A deferred lot's content is only in the earlier save: a whole copy of it (op 19) before that is written over. 0 = nothing to
        // copy, 1 = copied, 2 = no save of this name yet, -1 = failed: the caller's to report, never a refusal here
        static int SgCopyDeferred(bool travel)
        {
            try
            {
                string save = travel ? SgTripSave() : sSgName.Length == 0 ? "" : sSgName + ".sims3", name = "|" + (travel ? save.ToLowerInvariant() : sSgName) + "|", m = null;
                List<ulong> d = SgOut().FindAll(o => CslDeferred(o) && !(sSgOutKept.TryGetValue(o, out m) && m.Contains(name)));
                if (d.Count == 0) return 0;
                int r = CloudedIc.KeepFrom(save) == 1 ? CloudedIc.Carry(19, 0, 0) : -1;
                if (r == 1) foreach (ulong o in d) sSgOutKept[o] = (sSgOutKept.TryGetValue(o, out m) ? m : "") + name;
                string l = "save-guard: " + (r < 0 ? "ERROR " : "") + "copy of the earlier save for " + d.Count + " deferred lot(s) result=" + r;
                ShortcutLog(l); DiagLine(l);
                return r < 0 ? -1 : r;
            }
            catch (Exception x) { SgThrew(0, "deferred copy", x); return -1; }
        }

        static void SgNoScript(ulong id, string why)
        {
            if (!IsThrowKey(id)) SgMarkBad(id, true);
            if (sSgNoScript.ContainsKey(id)) return;
            sSgNoScript[id] = why;
            string l = "save-guard: ERROR " + (IsThrowKey(id) ? "a save check failed (" : "lot=0x" + id.ToString("X16") + " has objects without their saved scripts (") + why + "): the next save is refused once, then saves go on after a full copy of the save";
            ShortcutLog(l); DiagLine(l);
        }

        // A save check of ours that throws (Rodney 12-24): the player's save is refused once and told, as for a lot without its scripts,
        // and the next one is written after a full copy. A check that works again forgets it, so a later throw refuses once again. The
        // keys are no lot's id (ulong.MaxValue is the record skip's).
        const ulong kSgOutThrew = ulong.MaxValue - 1, kSgShortThrew = ulong.MaxValue - 2, kSgUrnThrew = ulong.MaxValue - 3;
        public delegate bool SgCheckFn();
        static bool sSgRefused;   // the running check has found a refusal
        static bool IsThrowKey(ulong id) { return id >= kSgUrnThrew && id <= kSgOutThrew; }

        // A trip while the out list throws (Rodney 12-24): held once with a warning, the next one goes, and its save copies first (no second copy when an earlier save made one for this check). Its
        // own flag: the save's single refusal is not used up. -1 = unknown
        static bool sSgTripTold;
        static int SgOutCount()
        {
            try { int n = SgOut().Count; sSgTripTold = false; return n; }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception) { return -1; }
        }
        static void SgTripCheck()
        {
            try { SgOut(); sSgTripTold = false; }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x)
            {
                SgThrew(0, "out list before a trip", x);
                if (sSgTripTold) return;
                sSgTripTold = true; SgNotice(CloudedSaveGuardCore.kTripCheckThrew);
            }
        }
        // Before a trip or move: lots already known to lose content are named. A warning only: the trip's own save copies first (SgKeepWrite)
        static void SgTripLoss()
        {
            try
            {
                List<ulong> lost = sSgShort.FindAll(e => !e.Unproven && e.Kept == null).ConvertAll(e => e.Id);
                if (lost.Count > 0) SgNotice(CloudedSaveGuardCore.LostTripNotice(SgLotNames(lost)));
                List<ulong> bare = new List<ulong>(sSgNoScript.Keys).FindAll(o => !IsThrowKey(o) && !sSgNoScriptKept.ContainsKey(o));
                if (bare.Count > 0) SgNotice(CloudedSaveGuardCore.NoScriptTripNotice(SgLotNames(bare)));
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { SgThrew(0, "loss notice before a trip", x); }
        }
        static void SgCheckOk(ulong key) { sSgNoScript.Remove(key); sSgNoScriptAsked.Remove(key); sSgNoScriptKept.Remove(key); sSgKeepNoScript.Remove(key); }
        static void SgCheckThrew(ulong key, string what, Exception x)
        {
            SgThrew(0, what, x);
            SgNoScript(key, "the " + what + " threw " + x.GetType().Name + ", its lots are unknown");
        }
        static bool SgChecked(ulong key, string what, bool travel, string kind, SgCheckFn check)
        {
            sSgRefused = false;   // what the check found before a throw still refuses
            try { bool r = check(); SgCheckOk(key); return r; }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x)
            {
                SgCheckThrew(key, what, x);
                sSgKeepNoScript.Remove(key);   // SgOutRefuse may have listed it already
                return SgNoScriptRefuse(key, CloudedSaveGuardCore.Written(travel, kind), kind) | sSgRefused;
            }
        }
        // the lots that are out, for the write's refusal; before SgOutRefuse, which judges the key of a throw with the other lots
        static List<ulong> SgOutChecked()
        {
            try { List<ulong> r = SgOut(); SgCheckOk(kSgOutThrew); return r; }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { SgCheckThrew(kSgOutThrew, "out list", x); return new List<ulong>(); }
        }

        // docs/370 sec. 233: every lot that is out was refused in an earlier save: this save gives them the last try (SgLastTry) too
        static bool SgOutAsked(List<ulong> ids)
        {
            int a;
            foreach (ulong id in ids) if ((!sSgOutAsked.TryGetValue(id, out a) || a >= sSgSave) && (!sSgOutHeld.TryGetValue(id, out a) || a >= sSgSave)) return false;
            return true;
        }

        // A lot that is out would be written empty, and the save file this save replaces can be the only one that holds it: every save
        // retries it (SgRetry) first. Still out: the save is written after a full copy of the old save and the player is warned (Rodney
        // 2026-12-27, warn, do not interrupt). No copy possible: written and warned.
        // SAVE-OUT-ANSWER: the one place for a better answer to a lot that can never be read (docs/370 sec. 233). It may take a lot off
        // ids only when the new save file holds that lot's objects some other way.
        // ids = the lots that are out, null = not known (kept under lot 0)
        static bool SgOutRefuse(List<ulong> ids, bool ignored, string kind)
        {
            sSgKeepNoScript.Clear(); sSgKeepOut.Clear();   // this write
            if (ids == null) { ids = new List<ulong>(); ids.Add(0); }
            foreach (ulong id in sSgNoScript.Keys) if (!ids.Contains(id)) ids.Add(id);   // the caller's log names them too
            bool trip = kind != CloudedSaveGuardCore.kGame && !CloudedSaveGuardCore.Quiet(kind);
            Dictionary<ulong, int> asked = trip ? sSgOutHeld : sSgOutAsked;
            List<ulong> outOnly = ids.FindAll(o => !sSgNoScript.ContainsKey(o));
            bool sep = CloudedSaveGuardCore.Separate && !trip;   // Rodney 2026-12-26: the player's save is never written with a lot empty (CloudedSeparateSave.cs)
            bool r = CloudedCore.SaveRefuse(sep ? outOnly.Count : outOnly.FindAll(o => !SgOutLetGo(o, asked)).Count, ignored && !sep);
            r &= !SaveRun.Cur.sSgWrite;   // a new name too: no old file is no reason to write the lot empty
            if (!r && kind != CloudedSaveGuardCore.kHold) sSgKeepOut.AddRange(outOnly.FindAll(o => o != 0));
            foreach (ulong id in sSgNoScript.Keys) r |= SgNoScriptRefuse(id, ignored, kind);
            List<ulong> known = new List<ulong>(sSgOutAsked.Keys); known.AddRange(sSgOutHeld.Keys); known.AddRange(sSgOutKept.Keys); known.AddRange(sSgWaited.Keys); known.AddRange(sFsAccepted);
            foreach (ulong id in known) if (!ids.Contains(id)) SgOutForget(id);   // in again
            if (r && !CloudedSaveGuardCore.Quiet(kind)) foreach (ulong id in ids) if (!asked.ContainsKey(id) && SgTried(id)) asked[id] = sSgSave;
            return r;
        }
        // asked after the page-in that runs before EA deletes a file (SgBeforeDelete): judged and counted as the save's own refusal
        static bool SgKeepsOld() { return !sSgOff && SgOutRefuse(SgOutChecked(), false, CloudedSaveGuardCore.kGame); }
        static readonly List<ulong> sFsAccepted = new List<ulong>();   // lots the player let stay out (family switch, move-in)
        static void SgOutForget(ulong id) { sSgOutAsked.Remove(id); sSgOutHeld.Remove(id); sSgOutKept.Remove(id); sSgWaited.Remove(id); sFsAccepted.Remove(id); }
        // a lot whose page-in only waited (flush settle, household not known) has not failed: it counts as tried after kShortLoads saves
        // of waiting, so it cannot refuse saves for ever either
        static readonly Dictionary<ulong, Dictionary<int, bool>> sSgWaited = new Dictionary<ulong, Dictionary<int, bool>>();   // lot -> saves it waited in
        static void SgWaited(ulong id)
        {
            Dictionary<int, bool> w;
            if (!sSgWaited.TryGetValue(id, out w)) sSgWaited[id] = w = new Dictionary<int, bool>();
            w[sSgSave] = true;
            if (w.Count >= CloudedSaveGuardCore.kShortLoads) sSgTried[id] = true;
        }
        // this save's retry ran and failed for it, or none is possible (SgHold: half loaded without the native skip, a second load would
        // double its objects; no saved scripts). Never unknown (0), never a lot half in or half dropped at this moment
        static bool SgTried(ulong id)
        {
            return id != 0 && id != sSpiFlight && id != sCbNow && (sRcSlice == null || id != sRcSlice.Id) && (sSgTried.ContainsKey(id) || SgHold(id));
        }
        // asked in an earlier save and tried again in this one
        static bool SgOutLetGo(ulong id, Dictionary<ulong, int> asked)
        {
            int a;
            // the player accepted this lot being out (family switch, Rodney 2026-12-27): warn, full copy, write. Never a lot half in
            if (sFsAccepted.Contains(id) && id != sSpiFlight && id != sCbNow && (sRcSlice == null || id != sRcSlice.Id)) return true;
            return SgTried(id) && asked.TryGetValue(id, out a) && a < sSgSave;
        }
        // every write with a lot still out says so
        static readonly Dictionary<ulong, bool> sSgLateTold = new Dictionary<ulong, bool>();   // "the copy already misses content" is its own kind
        // mutant: ["a lot already reported hides the damaged copy", "Dictionary<ulong, bool> told = late ? sSgLateTold : sSgCopyTold;", "Dictionary<ulong, bool> told = sSgCopyTold;"]
        // mutant: ["a made copy hides that it is already damaged", "(late || !SaveRun.Cur.sSgCopyHeld)", "(late && !late || !SaveRun.Cur.sSgCopyHeld)"]
        static void SgOutWarn(List<ulong> ids, int how)
        {
            bool late = how == CloudedSaveGuardCore.kOutCopiedLate;
            Dictionary<ulong, bool> told = late ? sSgLateTold : sSgCopyTold;
            ids = ids.FindAll(o => !told.ContainsKey(o));   // once per lot, kind and session
            if (ids.Count == 0) return;
            string names = SgLotNames(ids), l = "save-guard: ERROR written with lots still out: " + names + (how == CloudedSaveGuardCore.kOutCopied ? " (full copy first)" : how == CloudedSaveGuardCore.kOutEarlier ? " (copied before an earlier save)" : how == CloudedSaveGuardCore.kOutNoOld ? " (no old file of this name)" : how == CloudedSaveGuardCore.kOutCopiedLate ? " (full copy first, of a file written without one)" : " (no copy)");
            ShortcutLog(l); DiagLine(l);
            if (late || !SaveRun.Cur.sSgCopyHeld) { SgNotice(CloudedSaveGuardCore.OutWritten(names, how)); foreach (ulong o in ids) told[o] = true; }   // the separate save has its own message (SepDoneNotice)
        }

        // one save, one notice of a kind: the write under a new name (sSgNewName) repeats nothing the refused write of this save said
        // mutant: ["the retry shows the notice twice", "SaveRun.Cur.sSgNewName && SaveRun.Cur.sSgSaid.Contains(t)", "false"]
        const string kSgNotSaved = "Not saved under this name: no safety copy of your previous save could be made and it could not be moved aside, so it was not changed. Your game goes on. Save under a new name.";

        // native op 19: a full copy of Saves\<file>, or with aside = 1 the save itself renamed to the copy's name
        static int SbKeepOld(string file, uint aside)
        {
            int c = -1;
            try { if (file.Length > 0 && CloudedIc.KeepFrom(file) == 1) c = CloudedIc.Carry(aside == 1 ? 25 : 19, 0, 0); }
            catch (Exception x) { ShortcutLog("save: copy threw " + x.GetType().Name); }
            if (c == 1) SaveRun.Cur.sSgCopied = true;
            // mutant: ["a split save is not told", "if (c == 4) SgSplit(file);", ";"]
            if (c == 4) SgSplit(file);
            // the write may still fail: the player must know where the old save is
            if (c == 1 && aside == 1) SgSay(SgRenamed(file));
            return c;
        }

        // answer 4 (docs/1074): part of the old save moved to a .keep folder, part stayed. No later notice may call it unchanged
        static void SgSplit(string file)
        {
            string folder = "";
            try { for (int i = 0, c; i < 260 && (c = CloudedIc.Carry(27, (uint)i, 0)) > 0; i++) folder += (char)c; CloudedIc.Carry(26, 4, 0); }
            catch (Exception x) { SgThrew(0, "split folder", x); }
            CloudedSaveGuardCore.OldSplit = true;
            SgSay(CloudedSaveGuardCore.OldSaveNotice(CloudedSaveGuardCore.Bare(file), 4, folder));
        }

        static string SgRenamed(string file) { return "Your previous save could not be copied, so it was renamed instead. It is in your Saves folder as " + file + ".keep- and the date. To load it, give it a name ending in .sims3."; }

        // native's result is told here: SgReplaced must not tell the same again (op 26: 1 = renamed, 3 = nothing kept; a split save, 4, stays to tell)
        // mutant: ["a rename is told twice", "try { CloudedIc.Carry(26, res == 3 ? 1u : 3u, 0); }", "try { }"]
        static void SgKeptTold(int res) { try { CloudedIc.Carry(26, res == 3 ? 1u : 3u, 0); } catch (Exception x) { SgThrew(0, "kept told", x); } }

        // the native backstop set the old save aside or wrote nothing on its own arm: the player is told here (native opens no dialog)
        // mutant: ["the backstop is not told", "r = CloudedIc.Carry(28, 0, 0);", ";"]
        static void SgBackstopTell(string kind)
        {
            int r = 0;
            try { r = CloudedIc.Carry(28, 0, 0); } catch (Exception x) { SgThrew(0, "backstop result", x); }
            if (r == 3) { SgSay(SgRenamed(sSgName + ".sims3")); SaveRun.Cur.sSgCopied = true; SgKeptTold(r); }
            if (r != -2) return;
            SgKeptTold(r);
            PatchCounters()[9581]++;
            string l = "save-guard: not written over, no copy and no setting aside (backstop) kind=" + kind;
            ShortcutLog(l); DiagLine(l);
            SgNotWritten();
        }

        // the old save stays and nothing was written over it: SaveHook writes a free name instead, a town move too (docs/12392 §1).
        // With no SaveHook to follow (direct SaveGame, a trip) it is listed for a new name (SbListLost). Not during a town move: the
        // world's end drops the list, so the player is only told.
        static void SgNotWritten()
        {
            // mutant: ["a save not written asks for no new name", "MovingWorldName : null)) SaveRun.Cur.sSgKeepOld = true;", "MovingWorldName : null)) { }"]
            // EA keeps the moving name until live mode starts: in the new town's Edit Town the player can save, and gets the retry
            // mutant: ["a save after a town move gets no retry", "GameStates.WorldMoveRequested ? GameStates.MovingWorldName : null", "GameStates.MovingWorldName"]
            if (CloudedSaveGuardCore.Separate && SaveRun.SepHas(Simulator.CurrentTask.Value) && !SbLate() && !CloudedSaveGuardCore.WorldChange(GameStates.IsTravelling, GameStates.WorldMoveRequested ? GameStates.MovingWorldName : null)) SaveRun.Cur.sSgKeepOld = true;
            // mutant: ["a direct save during a town move is listed", "GameStates.WorldMoveRequested || !SbListLost()", "!SbListLost()"]
            // mutant: ["a direct save not written is only told", "|| !SbListLost()) SgSay", "|| true) SgSay"]
            else if (GameStates.WorldMoveRequested || !SbListLost()) SgSay(CloudedSaveGuardCore.Unchanged(kSgNotSaved));
        }

        // before a write over Saves\<sSgName>: the copy that stands, else a copy now, else (aside) the old save set aside. -1 = none of these
        // mutant: ["a second copy per save", "if (SaveRun.Cur.sSgCopied || SaveRun.Cur.sSgCopyHeld && !SaveRun.Cur.sSgNewName) return 1;\n            string file = sSgName", "string file = sSgName"]
        static int SbSafeOld(bool aside)
        {
            if (SaveRun.Cur.sSgCopied || SaveRun.Cur.sSgCopyHeld && !SaveRun.Cur.sSgNewName) return 1;
            string file = sSgName.Length == 0 ? "" : sSgName + ".sims3";
            int c = SbKeepOld(file, 0);
            return c == -1 && aside ? SbKeepOld(file, 1) : c;
        }

        static void SgSay(string t)
        {
            if (SaveRun.Cur.sSgNewName && SaveRun.Cur.sSgSaid.Contains(t)) return;
            SaveRun.Cur.sSgSaid.Add(t); SgNotice(t);
        }

        // review F4: a lot without its saved scripts in this write. Refused = the player's save that meets it first (and a background save
        // before that question); every later save is written after a notice and a full copy (SgKeepWrite), once per lot.
        static bool SgNoScriptRefuse(ulong id, bool ignored, string kind)
        {
            int a;
            bool r = !SaveRun.Cur.sSgWrite && CloudedSaveGuardCore.NoScriptRefuses(ignored, kind, sSgNoScriptAsked.TryGetValue(id, out a) && a < sSgSave);
            if (r && kind == CloudedSaveGuardCore.kGame && !sSgNoScriptAsked.ContainsKey(id)) sSgNoScriptAsked[id] = sSgSave;   // told (SgRefuse's end)
            if (!r) sSgKeepNoScript.Add(id);
            return r;
        }

        static ulong sSgRedone;   // task whose save already had the separate save's redo: MoveRedo adds none
        static ulong sSgMoveRedo;   // task of MoveRedo's write (0 = none): not called from EA's move save, yet it is one
        static string SgSaveKind()
        {
            if (sSgMoveRedo != 0 && sSgMoveRedo == Simulator.CurrentTask.Value) return CloudedSaveGuardCore.kMove;
            List<string> f = new List<string>();
            try
            {
                System.Diagnostics.StackTrace st = new System.Diagnostics.StackTrace(1, false);
                for (int i = 0; i < st.FrameCount; i++)
                {
                    System.Reflection.MethodBase m = st.GetFrame(i).GetMethod();
                    if (m != null && m.DeclaringType != null) f.Add(m.DeclaringType.FullName + "." + m.Name);
                }
            }
            catch (Exception x) { ShortcutLog("save-guard: caller threw " + x.GetType().Name); }   // the frames read so far decide, else a normal save
            return CloudedSaveGuardCore.Kind(f);
        }

        // CbPageIn, right after native's result
        static readonly Dictionary<ulong, bool> sSgRepairWait = new Dictionary<ulong, bool>();   // refused for now: the scan keeps to the page-in backoff
        // docs/1074: lots whose page was refused (rc -4): one repair try per lot and session, from an older page, run by the scan
        static readonly Dictionary<ulong, bool> sSgRepair = new Dictionary<ulong, bool>();      // true = tried
        static readonly Dictionary<ulong, bool> sSgNoOlderTold = new Dictionary<ulong, bool>();   // once per lot
        static readonly Dictionary<ulong, bool> sSgFromOlder = new Dictionary<ulong, bool>();   // loading an older page: the newest census does not judge it
        static readonly Dictionary<ulong, int> sSgRepairTries = new Dictionary<ulong, int>();
        static readonly Dictionary<ulong, int> sSgRepairWaits = new Dictionary<ulong, int>();   // rc -6 / -7 at the load
        // a try or wait seen at a page-in, counted only if that page-in ends in a backoff: a settle lag retries next frame
        static readonly Dictionary<ulong, bool> sSgRepairDue = new Dictionary<ulong, bool>(), sSgRepairDueWait = new Dictionary<ulong, bool>();
        const int kRepairTries = 6;   // waits of the page-in backoff (5 s doubling), about 5 min
        // older = native's answer about the older page: 4 = one is readable, -4 = locked or unreadable for now
        static bool SgRepairAgain(ulong id, int older)
        {
            int n; sSgRepairTries.TryGetValue(id, out n);
            if (older != 4 && older != -4) return false;
            // a refusal inside the backoff (a caller that ignores it) uses up no try
            // mutant: ["a refusal inside the backoff counts", "if (!CbBackedOff(id))", "if (true)"]
            if (!CbBackedOff(id))
            {
                // mutant: ["a locked older page is retried for ever", "if (n >= kRepairTries) return false;", ""]
                if (n >= kRepairTries) return false;
                sSgRepairDue[id] = true;
            }
            sSgRepair[id] = false; sSgRepairWait[id] = true;
            return true;
        }
        static readonly Dictionary<ulong, int> sSgRepairLocked = new Dictionary<ulong, int>();   // waits for a locked current page, apart from the older page's tries
        // one "could not be restored" per lot; a later restored notice still goes out
        static readonly Dictionary<ulong, bool> sSgRepairTold = new Dictionary<ulong, bool>();
        static readonly Dictionary<ulong, bool> sSgOlderTold = new Dictionary<ulong, bool>();
        // after a page-in; op 31 = native: that page-in read a page behind the newest one
        static void SgOlderSaid(ulong id, int rc)
        {
            // mutant: ["the older copy is said again", "sSgOlderTold.ContainsKey(id) || ", ""]
            if (sSgOlderTold.ContainsKey(id) || !CloudedSaveGuardCore.SayOlder(rc == 0 || rc == -21, CloudedIc.Mark(31, Lo(id), Hi(id), 0, 0, 0, 0) == 1, sSgFromOlder.ContainsKey(id))) return;
            sSgOlderTold[id] = true;
            SgNotice(CloudedSaveGuardCore.OlderCopyNotice(SgOne(id)));
        }
        static void SgRepairFailed(ulong id)
        {
            // mutant: ["a failed repair is said again", "if (sSgRepairTold.ContainsKey(id)) return;", ""]
            if (sSgRepairTold.ContainsKey(id)) return;
            sSgRepairTold[id] = true;
            SgNotice(CloudedSaveGuardCore.RepairFailedNotice(SgOne(id)));
        }
        static void SgRepairCount(ulong id)
        {
            int n;
            if (sSgRepairDue.Remove(id)) { sSgRepairTries.TryGetValue(id, out n); sSgRepairTries[id] = n + 1; }
            if (sSgRepairDueWait.Remove(id))
            {
                sSgRepairWaits.TryGetValue(id, out n); sSgRepairWaits[id] = ++n;
                // mutant: ["a wait that never ends is never said", "if (n == kRepairTries)", "if (false)"]
                if (n == kRepairTries) SgRepairFailed(id);
            }
        }
        static string SgOne(ulong id) { List<ulong> l = new List<ulong>(); l.Add(id); return SgLotNames(l); }

        static readonly Dictionary<ulong, long> sSgRepairHeld = new Dictionary<ulong, long>();   // gate says wait: asked again after 5 s, others go first

        static int SgRepairGate(ulong id)
        {
            try
            {
                Lot lot = LotManager.GetLot(id);
                // an exempt resident is kept with the notice, an exempt passer-by is waited for
                // mutant: ["an exempt resident is waited for in silence", "|| RkExemptSimOn(lot, true)", ""]
                return CloudedSaveGuardCore.RepairGate(Instantiator.kCloudedLotRepair, lot != null && Household.ActiveHousehold != null, lot == null || RkHouseholdLot(lot, Household.ActiveHousehold) || RkExemptSimOn(lot, true), lot == null || RkExemptSimOn(lot), CiUrnsHeld(id));
            }
            catch (Exception x) { SgThrew(id, "repair gate", x); return CloudedSaveGuardCore.kRepairKeep; }
        }

        static void SgRepairScan()
        {
            if (sSgRepair.Count == 0 || sSaveBarrier || SaveInProgress()) return;
            ulong id = 0; long until;
            foreach (KeyValuePair<ulong, bool> p in sSgRepair) if (!p.Value && !(sSgRepairWait.ContainsKey(p.Key) && CbBackedOff(p.Key)) && !(sSgRepairHeld.TryGetValue(p.Key, out until) && CbNowUs() < until)) { id = p.Key; break; }
            if (id == 0) return;
            int gate = SgRepairGate(id);
            if (gate == CloudedSaveGuardCore.kRepairOff) return;
            if (CbIndex(id) < 0) { sSgRepair[id] = true; return; }   // in already
            // mutant: ["a passing state uses up the only try", "if (gate == CloudedSaveGuardCore.kRepairWait)", "if (false)"]
            if (gate == CloudedSaveGuardCore.kRepairWait) { sSgRepairHeld[id] = CbNowUs() + 5000000L; return; }
            // rc -4 is also a missing or locked file and a changed world source: only a page read as damaged is repaired or named
            int cur = CloudedIc.Mark(26, Lo(id), Hi(id), 0, 0, 0, 0);
            // locked at the moment of a retry: a try like the others, with its own wait since nothing is loaded here
            // mutant: ["a current page locked at a retry drops the repair", "sSgRepairWait.ContainsKey(id))", "sSgRepairTries.ContainsKey(id))"]
            if (cur == -4 && sSgRepairWait.ContainsKey(id))
            {
                int t; sSgRepairLocked.TryGetValue(id, out t);
                // mutant: ["a locked current page is retried for ever", "if (t < kRepairTries)", "if (true)"]
                if (t < kRepairTries) { sSgRepairLocked[id] = t + 1; sCbBackoff[id] = CbNowUs() + (5000000L << t); return; }
                sSgRepair[id] = true;
                ShortcutLog("save-guard: repair lot=0x" + id.ToString("X16") + " its page stays locked, pages kept");
                SgRepairFailed(id);
                return;
            }
            if (cur != -3) { sSgRepair[id] = true; ShortcutLog("save-guard: repair lot=0x" + id.ToString("X16") + " its page is not read as damaged"); return; }
            if (gate == CloudedSaveGuardCore.kRepairGo) { CbPageIn(id, "repair"); return; }
            sSgRepair[id] = true;
            ShortcutLog("save-guard: repair lot=0x" + id.ToString("X16") + " not automatic (household / unknown scope / held urns), pages kept");
            SgNotice(CloudedSaveGuardCore.RepairKeptNotice(SgOne(id)));
        }

        // in CbPageIn right before the load (any page-in drops native's switch), whatever asked for it
        static void SgRepairSwitch(ulong id)
        {
            // never inside a save: it has no full copy yet; the save goes through and warns, the scan repairs after it.
            // A save's retry of a repair under way is switched too: it must not load the damaged page
            // mutant: ["a save retries a half repaired lot from the damaged page", "if (sSaveBarrier && !sSgFromOlder.ContainsKey(id)) return;", "if (sSaveBarrier) return;"]
            if (sSaveBarrier && !sSgFromOlder.ContainsKey(id)) return;
            bool tried;
            // mutant: ["the second page-in of a repair loads the damaged page", "!sSgFromOlder.ContainsKey(id) && ", ""]
            if (!sSgFromOlder.ContainsKey(id) && (!sSgRepair.TryGetValue(id, out tried) || tried)) return;
            // mutant: ["a readable page is passed over at page-in", "if (CloudedIc.Mark(26, Lo(id), Hi(id), 0, 0, 0, 0) != -3) return;", ""]
            if (SgRepairGate(id) != CloudedSaveGuardCore.kRepairGo) return;
            if (CloudedIc.Mark(26, Lo(id), Hi(id), 0, 0, 0, 0) != -3) return;
            sSgRepair[id] = true;
            int older = CloudedIc.Mark(26, Lo(id), Hi(id), 1, 1, 0, 0);
            // mutant: ["a locked older page is reported as none", "if (older == -4 && SgRepairAgain(id, older)) return;", ""]
            if (older == -4 && SgRepairAgain(id, older)) return;
            // the retries are used up: census 2 takes the newest page that does open
            // mutant: ["a locked newer page blocks a readable older one for good", "older = CloudedIc.Mark(26, Lo(id), Hi(id), 1, 2, 0, 0);", "{ }"]
            if (older == -4) older = CloudedIc.Mark(26, Lo(id), Hi(id), 1, 2, 0, 0);
            if (older == 4) { sSgFromOlder[id] = true; return; }
            ShortcutLog("save-guard: repair lot=0x" + id.ToString("X16") + " no usable older page, pages kept");
            if (older == -4) { SgRepairFailed(id); return; }
            if (!sSgNoOlderTold.ContainsKey(id) && !sSgShort.Exists(o => o.Id == id && o.Older)) { sSgNoOlderTold[id] = true; SgNotice(CloudedSaveGuardCore.NoOlderNotice(SgOne(id))); }
        }

        static void SgRepairEnd(CbCheck k, int rc)
        {
            ulong id = k.Id;
            if ((rc == -4 || rc == -25) && !sSgRepair.ContainsKey(id)) sSgRepair[id] = false;   // -25: read whole and damaged, no copy loadable
            if (!sSgFromOlder.ContainsKey(id))
            {   // docs/1074: a stale restore's page behind a damaged newer one. Judged by its own count (native), not by the newest census:
                // whole or short goes on as any older page's load, so the save that first writes it makes its full copy
                // mutant: ["a whole behind load skips the full copy", "!= 1) return;", "!= 1) return; if (rc == 0) { k.Older = true; return; }"]
                if ((rc != 0 && rc != -21) || CloudedIc.Carry(31, Lo(id), Hi(id)) != 1) return;
            }
            if (rc != 0 && rc != -21)
            {
                // half loaded from the older page: retries load that page again, and saves copy and warn, never refuse
                // the Older entry says the older page itself loaded objects; sSgPartial alone may be the newest page's half
                bool had = sSgShort.Exists(o => o.Id == id && o.Older);
                // mutant: ["a retry of a partly loaded older page loads the damaged one", "if (had || CloudedSaveGuardCore.Partial(", "if (CloudedSaveGuardCore.Partial("]
                // mutant: ["the newest page's half counts as the older page's", "if (had ||", "if (sSgPartial.ContainsKey(id) || had ||"]
                if (had || CloudedSaveGuardCore.Partial(rc, CloudedIc.LotCount(Lo(id), Hi(id))))
                {
                    k.Older = true;
                    sSgShort.RemoveAll(o => o.Id == id);
                    sSgShort.Add(new SgEntry { K = k, Id = id, Older = true, What = "older copy loaded in part" });
                    SgMarkBad(id, true);
                    ShortcutLog("save-guard: repair lot=0x" + id.ToString("X16") + " older page in part rc=" + rc + ", pages kept");
                    if (!had) SgNotice(CloudedSaveGuardCore.RepairedShortNotice(SgOne(id)));
                    return;
                }
                sSgFromOlder.Remove(id);
                ShortcutLog("save-guard: repair lot=0x" + id.ToString("X16") + " failed rc=" + rc + ", pages kept");
                if (CloudedSaveGuardCore.RepairRetry(rc))
                {
                    sSgRepair[id] = false; sSgRepairWait[id] = true;
                    // -6 / -7 can be for good: said once, still retried; a later success sends the restored notice
                    if ((rc == -6 || rc == -7) && !CbBackedOff(id)) sSgRepairDueWait[id] = true;
                }
                // rc -4: a locked file or a bad one. Native passes a bad page over, so "one is there" covers the next older page too
                // mutant: ["a locked older page is final at the load", "rc == -4 && SgRepairAgain", "false && SgRepairAgain"]
                else if (rc == -4 && SgRepairAgain(id, CloudedIc.Mark(26, Lo(id), Hi(id), 1, 0, 0, 0))) return;
                else SgRepairFailed(id);
                return;
            }
            // on the check, not the id: a save judges a waiting check, then the check's own finish judges it again
            sSgFromOlder.Remove(id); k.Older = true;
            // never refused, but the save that first writes the older content makes its full copy and says so
            sSgShort.RemoveAll(o => o.Id == id);
            sSgShort.Add(new SgEntry { K = k, Id = id, Older = true, Whole = rc == 0, What = rc == 0 ? "restored from an older copy" : "older copy loaded in part" });
            if (rc == -21) SgMarkBad(id, true);   // short or doubled against the older page's own count (native)
            PatchCounters()[9998]++;
            string l = "save-guard: repaired lot=0x" + id.ToString("X16") + " from an older page rc=" + rc;
            ShortcutLog(l); DiagLine(l);
            // -21: native counted other than the older page holds (records of objects live elsewhere do not count as missing)
            // mutant: ["the doubled-object warning is dropped", "? CloudedSaveGuardCore.kRepairTwice :", "? \"\" :"]
            string twice = CloudedIc.Mark(26, Lo(id), Hi(id), 4, 0, 0, 0) == 1 ? CloudedSaveGuardCore.kRepairTwice : "";   // 4: an object list was unknown
            SgNotice((rc == 0 ? CloudedSaveGuardCore.RepairedNotice(SgOne(id)) : CloudedSaveGuardCore.RepairedShortNotice(SgOne(id))) + twice);
        }

        static void SgPageInEnd(CbCheck k, int rc)
        {
            SgRepairEnd(k, rc);
            if (rc == 0 || rc == -21)
            {   SgOutForget(k.Id);   // in: a later failure is asked anew
                // the rest of a half loaded lot is in: this page-in gets its own verdict
                int was;
                if (sSgPartial.TryGetValue(k.Id, out was) && sRcLots.ContainsKey(k.Id)) try
                {
                    string r = CloudedSaveGuardCore.RepairedLine(k.Id, CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), k.N, was + 1);
                    PatchCounters()[9337]++; ShortcutLog(r); DiagLine(r);
                }
                catch (Exception x) { SgThrew(k.Id, "repaired line", x); }
                if (sSgPartial.Remove(k.Id)) { sSgShort.RemoveAll(e => e.Id == k.Id && !e.Older); sSgAsked.Remove(k.Id); ShortcutLog("save-guard: lot=0x" + k.Id.ToString("X16") + " the rest of its page is in rc=" + rc); }
                return;
            }
            sSgRc[k.Id] = rc; sSgBeside.Remove(k.Id);
            if (rc == CloudedSaveGuardCore.kRcUnbound) { SgNoScript(k.Id, "its page-in did not bind every saved script"); return; }   // SgHold: no second load
            if (sSgOff || !CloudedSaveGuardCore.Partial(rc, CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)))) return;
            int n;
            if (sSgPartial.TryGetValue(k.Id, out n)) { SgLoadedAgain(k, n); return; }   // tried again, still in part: named and counted already
            sSgPartial[k.Id] = 1;
            string l = "save-guard: ERROR lot=0x" + k.Id.ToString("X16") + " loaded only in part rc=" + rc + ": its page is kept, " + (sSgNoScript.ContainsKey(k.Id) ? "no second load, one save is refused, later ones are written after a safety copy" : SgHold(k.Id) ? "no second load, saves are refused until the world is loaded again" : "the rest is tried again, saves are refused until it is in");
            ShortcutLog(l); DiagLine(l);
            SgJudge(k, null, null, 0);   // an entry, so the write names what is missing
        }

        // counts the loads, a save's too; after the last one CbPageIn's backoff never ends and only a save loads this lot again
        static void SgLoadedAgain(CbCheck k, int n)
        {
            if (n >= CloudedSaveGuardCore.kShortLoads) return;
            sSgPartial[k.Id] = ++n;
            if (n < CloudedSaveGuardCore.kShortLoads) return;
            string g = CloudedSaveGuardCore.GaveUpLine(k.Id, CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), k.N, n);
            PatchCounters()[9338]++; ShortcutLog(g); DiagLine(g);
        }

        // CbPageIn's backoff for a failed page-in (us from now); a lot given up on is asked by a save only
        static void SgBackoff(ulong id)
        {
            // mutant: ["a counted backoff counts no repair try", "SgRepairCount(id); // counted", ""]
            SgRepairCount(id); // counted
            int n; sSgPartial.TryGetValue(id, out n);
            if (n == CloudedSaveGuardCore.kShortLoads) sCbBackoff[id] = long.MaxValue;
        }

        // the retry of a half loaded lot waits for its backoff whoever asks, except a save
        static bool SgWait(ulong id) { return sSgPartial.ContainsKey(id) && !sSaveBarrier && CbBackedOff(id); }

        // CbClearEnsure: an object of the lot's own page is no placeholder, also when EnsureLotObjects makes such a class
        static bool SgOnPage(ulong lot, ulong obj)
        {
            RcLot r; ulong id;
            return sRcLots.TryGetValue(lot, out r) && r.Census.Exists(s => CloudedSaveGuardCore.Id(s, out id) && id == obj);
        }

        // CbPageIn, right after the native load and before anything reads the lot as loaded: a re-clouded lot against the census of its
        // page (SgPageShort, the rule of RcFinish). Not lost: effects (their lines carry no object id, their owners make them again),
        // objects alive elsewhere (kept, taken by a Sim), replaced ones, boat objects, trees and stations EA merged.
        // native's count cannot tell: 35 of 47 with 12 effects is whole, and an object beside the page hides a lost one. kRcShort keeps the row and its page (ClRowEnds).
        // A deferred lot: objects its save names (native's id list, the same one native judges the page-in by) that are not on the lot.
        // Asked right after the load; later a Sim may have taken one.
        static int SgRowLost(ulong id)
        {
            if (CloudedIc.Version() < 19) return 0;
            uint all = CloudedIc.DeferRow(Lo(id), Hi(id), 5), on = CloudedIc.DeferRow(Lo(id), Hi(id), 4);
            return all == uint.MaxValue || on == uint.MaxValue || on >= all ? 0 : (int)(all - on);
        }

        // Native's other -21 of a deferred lot (ClDeferWhole): every saved id is there and one object more. Objects on the lot that its save
        // does not name and that did not stand there before the load (before = the lot's count then, -1 = none known): doubled by the load.
        // Asked once, right after native's count; never again: script init and EnsureLotObjects make objects the list does not name [guess].
        static int SgRowExtra(ulong id, int before)
        {
            if (CloudedIc.Version() < 19) return 0;
            uint all = CloudedIc.DeferRow(Lo(id), Hi(id), 5), on = CloudedIc.DeferRow(Lo(id), Hi(id), 4);
            int now = CloudedIc.LotCount(Lo(id), Hi(id));
            if (all == uint.MaxValue || on == uint.MaxValue) return 0;
            long x = (long)now - on - Math.Max(0, before);   // an unreadable lot (now -1) has none
            return x > 0 ? (int)x : 0;
        }

        // load-now ended the row of a lot that lost objects or has one too many: no check comes for it, the next save asks.
        // Review F7: native ends the row of a lot it cannot find (ClPageInPrep -5, no objects to count: ClRowEnds). Nothing of it stands in
        // the town and no save can write it: one line, no entry, so no save is refused and no trip held for it. Gone for native (LotCount
        // -1, its own test) and for the script side both: a lot either side still has is judged as before.
        static void SgRowShort(ulong id)
        {
            if (CloudedIc.LotCount(Lo(id), Hi(id)) < 0 && LotManager.GetLot(id) == null)
            {
                string l = "save-guard: load-now ended the row of lot=0x" + id.ToString("X16") + ", which is not in the town: nothing to check (the old save file still holds it)";
                ShortcutLog(l); DiagLine(l);
                return;
            }
            // shortcut: a lot whose ids read whole is not judged by the count (merged trees read short), so a bad-lot mark on it stays: it never
            // clouds and keeps its pages (docs/370 sec. 248). Clear it here once the ids can prove it
            CbCheck k = new CbCheck();
            k.Id = id; k.Defer = true; k.Why = "load-now"; k.RowLost = SgRowLost(id); k.RowExtra = SgRowExtra(id, -1);
            k.N = CloudedIc.DeferRow(Lo(id), Hi(id), 0); k.C = CloudedIc.DeferRow(Lo(id), Hi(id), 1);
            if (k.RowLost > 0 || k.RowExtra > 0) SgJudge(k, null, null, 0);
        }

        static int SgLoaded(CbCheck k, int rc, bool sliced)
        {
            RcLot r;
            if (sSgFromOlder.ContainsKey(k.Id)) return rc;   // an older page holds less than the newest census: SgJudge names it
            if (k.Defer && (rc == 0 || rc == -21)) k.RowLost = SgRowLost(k.Id);
            if (!(rc == 0 || rc == -21) || !sRcLots.TryGetValue(k.Id, out r)) return rc;
            SgHalve(k.Id, r.Census);
            SgEntry e = new SgEntry(); e.K = k; e.Id = k.Id; e.Source = r.Census;
            try { if (!SgPageShort(e, null, 0)) return rc; }
            catch (Exception x)
            {   // the page's ids decide then (a tree or station EA merged reads as lost: the page stays, nothing is lost)
                SgThrew(k.Id, "page-in check", x);
                e.What = "unreadable";
                try { ulong o; if (!r.Census.Exists(s => CloudedSaveGuardCore.Id(s, out o) && !SgValid(o))) return rc; }
                catch (Exception y) { SgThrew(k.Id, "page-in ids", y); }   // not even the ids: short
            }
            int verdict = sSgOff ? rc : CloudedSaveGuardCore.kRcShort;   // before the line: a throw there never changes it
            try { SgShortLog(k, e, rc, sliced); }
            catch (Exception x) { SgThrew(k.Id, "short page-in line", x); }
            return verdict;
        }

        // harness only: right after the native load, as the loader itself loses objects (docs/handoff/short-pagein-rootcause-1213.md)
        static void SgHalve(ulong id, List<string> page)
        {
            if (id != sSgHalf) return;
            sSgHalf = 0;   // one load
            int n = 0, i = 0; ulong o;
            foreach (string s in page)
            {
                if (!CloudedSaveGuardCore.Id(s, out o) || i++ % 3 != 0) continue;
                try { Sims3.SimIFace.Simulator.DestroyObject(new ObjectGuid(o)); n++; }
                catch (Exception x) { SgThrew(id, "half load", x); }
            }
            string l = "save-guard: TEST MODE half load lot=0x" + id.ToString("X16") + " destroyed=" + n + " of " + i;
            ShortcutLog(l); DiagLine(l);
        }

        static void SgShortLog(CbCheck k, SgEntry e, int rc, bool sliced)
        {
            PatchCounters()[9336]++;
            int n; sSgPartial.TryGetValue(k.Id, out n);
            string before; sRcDropEnd.TryGetValue(k.Id, out before);
            if (n < CloudedSaveGuardCore.kShortLoads)   // a save's retries after the last one only count
            {
                string l = CloudedSaveGuardCore.ShortLine(k.Id, CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), k.N, e.What, rc, before, RcSinceFlushUs(k.Id), k.Why, sliced, n + 1);
                ShortcutLog(l); DiagLine(l);   // FAIL page-in short
            }
        }

        // CbFinish threw and its check is off the list: judged here, else no save would ever ask about the lot
        static void SgFinishThrew(CbCheck k, Exception x) { SgThrew(k.Id, "check", x); SgJudge(k, null, null, 0); CiLotIn(k.Id, k.Rc); }   // the dead Sims its page-out released go back all the same

        // a caught throw of a page-in or drop, in both logs; the log itself never throws into the result
        static void SgThrew(ulong id, string what, Exception x)
        {
            try { string l = "save-guard: ERROR lot=0x" + id.ToString("X16") + " " + what + " threw " + x.GetType().Name + ": " + x.Message; ShortcutLog(l); DiagLine(l); }
            catch (Exception) { }
        }

        // CbClearEnsure, right before the page loads beside objects. In play the spawns come and go by themselves: in a save only
        static void SgBesideNote(ulong id)
        {
            if (!sSaveBarrier || sSgOff) return;
            try { List<string> b = RcCensus(id, null); if (b.Count > 0) sSgBeside[id] = b; }
            catch (Exception x) { ShortcutLog("save-guard: beside lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
        }

        static string SgOutReason(ulong id)
        {
            int rc; sSgRc.TryGetValue(id, out rc);
            string ns; if (sSgNoScript.TryGetValue(id, out ns)) return "no saved scripts, " + ns;
            return CloudedSaveGuardCore.Reason(LotManager.GetLot(id) != null, sCbHhBorn.ContainsKey(id), sSgPartial.ContainsKey(id), CslDeferred(id), rc);
        }

        // a second load of a half loaded lot doubles what is in, unless native skips the objects that stand there (ClBesideSkip)
        // a lot without its scripts that still has its row: never again, the native skip would keep the objects as they are
        static bool SgHold(ulong id) { return sSgNoScript.ContainsKey(id) || sSgPartial.ContainsKey(id) && CloudedIc.Reserve(15, 0, 0) != 1; }

        // what stands on a half loaded lot is its own page's content: no kept spawn, so the check counts it.
        // shortcut: a spawn placed there after the half load counts too and can hide one lost object; a born row has the census ids against that
        static List<GameObject> SgSpawns(ulong id, List<GameObject> sp) { return sSgPartial.ContainsKey(id) ? new List<GameObject>() : sp; }

        static int SgRetryLeft() { return SgOut().FindAll(id => !SgHold(id)).Count; }

        static void SgBegin()
        {
            sSgT0 = 0; sSgRc.Clear(); sSgBeside.Clear(); sSgTried.Clear();
            if (!sCarryRedo) sSgSave = ++SaveRun.Saves;
            if (sSgOff || sSgFailIn) { string l = "save-guard: TEST MODE" + (sSgOff ? " guard off" : "") + (sSgFailIn ? " page-ins refused" : ""); ShortcutLog(l); DiagLine(l); }
        }

        // at every world load: the setting, and loud: without save-complete a born or re-clouded lot is never paged in for the save
        static void SgLoadLine()
        {
            if (!ShortcutOn("cloudedborn")) return;
            string s = "save-guard: kCloudedSaveRefuseShort=" + (Instantiator.kCloudedSaveRefuseShort ? "1 (short lot: every save refused)" : "0 (short lot: refused once, then written)")
                + " kCloudedNoEmptyLot=" + (Instantiator.kCloudedNoEmptyLot ? 1 : 0) + " complete=" + (ScOn() ? 1 : 0);
            ShortcutLog(s); DiagLine(s);
            if (ScOn()) return;
            string l = "save-guard: ERROR kCloudedSaveComplete is OFF: lots that are clouded at a save are not paged in, the save is not complete without this mod. Set it (or kCloudedNoEmptyLot) to True.";
            ShortcutLog(l); DiagLine(l);
        }

        // the lots EA would write without their objects (saveguard-off: deferred ones only, the rule before 1212)
        static List<ulong> SgOut()
        {
            if (sSgThrow) throw new InvalidOperationException("saveguard-throw");   // test only: a save check that throws
            List<ulong> r = new List<ulong>();
            if (!CslNative()) return r;
            for (int i = 0; i < CloudedIc.Count(); i++)
            {
                ulong id = CloudedIc.Id(i);
                bool def = CslDeferred(id);
                if (sSgOff ? def : CloudedSaveGuardCore.Out(sCarry.ContainsKey(id), def, CloudedIc.PagedState(Lo(id), Hi(id)), ScOn())) r.Add(id);
            }
            // half in or half dropped at this moment: the save would hold a part of the lot
            if (!sSgOff) foreach (ulong h in new ulong[] { sSpiFlight, sCbNow, sRcSlice == null ? 0 : sRcSlice.Id }) if (h != 0 && !r.Contains(h)) r.Add(h);
            return r;
        }

        // pages in every lot still out until none is left or the ceiling. The flush wait (RecloudCore.kFlushSettleUs) is waited out here,
        // with frames (Sleep(0)): the game finishes a drop's destroys between frames. Returns the lots paged in. A half loaded lot is waited for only with the native skip (SgHold).
        static int SgRetry(bool travel, List<ulong> paged)
        {
            int n0 = SgRetryLeft(), left = n0, tries = 0;
            if (n0 == 0) return 0;
            if (sSgT0 == 0) sSgT0 = System.Environment.TickCount | 1;
            int noSleep = 0;   // since when Sleep throws: not in a task, or a destroyed one
            while (CloudedCore.SaveRetry(left, travel || sSgMove || Instantiator.kCloudedSavePageInFirst, unchecked(System.Environment.TickCount - sSgT0)))
            {
                if (CloudedCore.TripStop(sSgTrip, left, System.Environment.TickCount)) break;   // a trip does not wait for a stuck lot
                // no frames: the game is frozen while we spin, so no longer than the flush settle
                if (noSleep != 0 && unchecked(System.Environment.TickCount - noSleep) > CloudedCore.kTripStuckMs) break;
                SbAlive();   // the retry can take 30 s, the gate must not look left
                long w0 = CbNowUs();
                while (CbNowUs() - w0 < 50000) { try { SaveSleep(0); noSleep = 0; } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { if (noSleep == 0) noSleep = System.Environment.TickCount | 1; } }   // not in a task: wall time only
                foreach (ulong id in SgOut())
                {
                    int was, now; sCbFails.TryGetValue(id, out was);
                    bool failed = sSgFailIn;   // harness: the refused page-in counts
                    try
                    {
                        if (sRcLots.ContainsKey(id) && tries % 2 == 0) RcSavePageInLot(id);   // with its keep census
                        else CbPageIn(id, "savecomplete");   // last-try rules (CbClearEnsure)
                        if (CbIndex(id) < 0 && ScOn() && !paged.Contains(id)) paged.Add(id);
                    }
                    catch (Sims3.SimIFace.ResetException) { throw; }
                    catch (Exception x) { failed = true; ShortcutLog("save-guard: retry lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
                    if (failed || sCbFails.TryGetValue(id, out now) && now > was) { if (id != sSpiFlight) sSgTried[id] = true; }
                    else if (CbIndex(id) >= 0 && id != sSpiFlight) SgWaited(id);
                }
                left = SgRetryLeft(); tries++;
            }
            if (left > 0 && (travel || sSgMove || sThLast)) left = SgLastTry(paged);
            else if (left > 0 && SgOutAsked(SgOut())) left = SgLastTry(paged);   // sec. 233: a doubled spawn is better than no save
            if (tries > 0) { string retried = "cloudedsaveload: save retry tries=" + tries + " left=" + left + " ms=" + unchecked(System.Environment.TickCount - sSgT0)
                + (!travel && !sSgMove && Instantiator.kCloudedSavePageInFirst && left < n0 ? " pagein-first paged=" + (n0 - left) : ""); ShortcutLog(retried); DiagLine(retried); }   // release proof requires it without DsTrace
            return Math.Max(0, n0 - left);
        }

        static bool sThLast;   // last round of the trip home (CloudedTravelHold.cs): ends with SgLastTry, as a travel save
        static ulong sSgLastTry;   // the lot in its last try (CbClearEnsure: loads beside whatever stands there)

        // A travel or town-move save is never refused, and a deferred lot's content is only in the save file it replaces: loaded beside what
        // stands on the lot, a doubled spawn is better than a lost lot. Never a household-born lot, never one without a Lot object.
        static int SgLastTry(List<ulong> paged)
        {
            foreach (ulong id in SgOut())
            {
                if (!CslDeferred(id) || sCbHhBorn.ContainsKey(id) || LotManager.GetLot(id) == null || SgHold(id)) continue;
                try
                {
                    sSgLastTry = id;
                    CbPageIn(id, "savecomplete");
                    bool inNow = CbIndex(id) < 0;
                    if (inNow && ScOn() && !paged.Contains(id)) paged.Add(id);
                    ShortcutLog("save-guard: last try beside lot=0x" + id.ToString("X16") + " in=" + (inNow ? 1 : 0));
                }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception x) { ShortcutLog("save-guard: last try lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
                finally { sSgLastTry = 0; }
            }
            return SgRetryLeft();
        }

        // a page-in is finished, in a save or in play (the next save asks): its lot against its source, once. recloud = the lot's census at its re-cloud, null = a born or
        // deferred row with the check's state st. Never throws into the page-in: an unreadable lot is looked at again right before the write.
        static void SgJudge(CbCheck k, List<string> recloud, CbLotState st, int paired)
        {
            if (sSgOff) return;   // harness only
            if ((k.Flags & CloudedCore.kFlagRefill) != 0)
            {   // the old count is stale: named, never judged
                try { SgNotJudged(k, st != null ? st.Count : CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), "refill"); }
                catch (Exception x) { ShortcutLog("save-guard: refill lot=0x" + k.Id.ToString("X16") + " threw " + x.GetType().Name); }
                return;
            }
            if (k.Older)
            {   // docs/1074: never judged, and never SgMarkBad(false): the damaged page stays
                try { SgNotJudged(k, st != null ? st.Count : CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), "older"); }
                catch (Exception x) { ShortcutLog("save-guard: older lot=0x" + k.Id.ToString("X16") + " threw " + x.GetType().Name); }
                return;
            }
            SgEntry e = new SgEntry();
            e.K = k; e.Id = k.Id; e.What = "unreadable";
            try
            {
                e.Source = recloud ?? SgSource(k);
                if (sSaveBarrier && sSgBeside.TryGetValue(k.Id, out e.Beside)) SgDoubled(e);
                if (!SgIsShort(e, st, paired)) { if (!e.Unproven && !sSgNoScript.ContainsKey(k.Id)) SgMarkBad(k.Id, false); else if (e.Unproven && (k.Rc == -21 || k.Unbound > 0)) SgUnsure(k.Id); SgHealthy(k.Id); return; }
                sSgShort.RemoveAll(o => o.Id == k.Id);   // the newest verdict; an unreadable lot is none, its entry comes beside the old one
            }
            catch (Exception x) { ShortcutLog("save-guard: judge lot=0x" + k.Id.ToString("X16") + " threw " + x.GetType().Name); }
            sSgShort.Add(e);
            SgMarkBad(e.Id, true);
            if (sSaveBarrier) return;
            PatchCounters()[9335]++;
            string l = "save-guard: lot=0x" + k.Id.ToString("X16") + " " + e.What + " kind=play (the next save asks)";
            ShortcutLog(l); DiagLine(l);
        }

        // Nothing can say by id whether this first load is whole. Healthy lots print it too (scripts make objects the source does not count), so
        // queue.ts counts it (REPORT) and never fails on it; the prefix is not "save-guard: lot=", which healthy jobs forbid
        static void SgNotJudged(CbCheck k, int found, string row)
        { DiagLine("save-guard: not judged by id lot=0x" + k.Id.ToString("X16") + " found=" + found + " stored=" + k.N + " row=" + row); }

        // I-1213-10: native's count differs too (-21), there are no ids and the count is not lower: an extra object may hide a lost one. Native
        // cleared the bad mark at this page-in, so it is set here: pages kept, no re-cloud. Not judged again: the player's own changes would read as loss
        static void SgUnsure(ulong id)
        {
            SgMarkBad(id, true);   // unproven
            if (!sSgUnsure.ContainsKey(id)) sSgUnsure[id] = "";
        }

        // Before a write: one full copy per save name, then a soft notice. Never refuses. A failed copy is told once ("*") and tried again at
        // the next save or trip, until a write of that name succeeded ("?name?"): from then the file holds the short lot, and a later copy
        // of it could replace a good older one. "|name|" = copied. None of * ? | can be in a save name
        // shortcut: the lot then has no copy of this name; a copy-or-write-a-new-name route would give one
        // mutant: ["a failed copy is not retried although nothing was written", "if (!ok && !travel) SaveRun.Cur.sSgCopyLost.AddRange(due);", "if (!ok && !travel) foreach (ulong id in due) sSgUnsure[id] += \"?\" + sSgName + \"?\";"]
        // mutant: ["a failed copy is taken again from the written file", "foreach (ulong id in SaveRun.Cur.sSgCopyLost)", "foreach (ulong id in new List<ulong>())"]
        // mutant: ["a written file without a copy counts as copied", "string lost = \"?\" + sSgName + \"?\";", "string lost = \"|\" + sSgName + \"|\";"]
        static void SgUnsureCopy(bool travel)
        {
            string bare = travel ? CloudedSaveGuardCore.Bare(SgTripSave()).ToLowerInvariant() : sSgName, name = "|" + bare + "|", lost = "?" + bare + "?";
            SaveRun.Cur.sSgCopyLost.Clear();
            List<ulong> due = new List<ulong>();
            foreach (KeyValuePair<ulong, string> u in sSgUnsure) if (!u.Value.Contains(name) && !u.Value.Contains(lost)) due.Add(u.Key);
            if (due.Count == 0) return;
            int res = -1;
            try
            {
                res = travel || sSgName.Length == 0 ? 2 : SgCopyFile(sSgName + ".sims3");
                // no file of that name yet: the loaded save, unless a copy was made for these lots already
                if (res == 2 && due.Exists(id => sSgUnsure[id].IndexOf('|') < 0)) res = SgCopyFile(SgTripSave());
            }
            catch (Exception x) { SgThrew(0, "copy for an unproven lot", x); }
            bool ok = res == 1 || res == 2;
            bool told = !due.Exists(id => sSgUnsure[id].IndexOf('*') < 0);
            foreach (ulong id in due) sSgUnsure[id] = sSgUnsure[id].Replace("*", "") + (ok ? name : "*");
            if (!ok && !travel) SaveRun.Cur.sSgCopyLost.AddRange(due);
            string l = "save-guard: unproven lots=" + due.Count + " copy result=" + res;
            ShortcutLog(l); DiagLine(l);
            if (res == 1 || !ok && !told) SgNotice(CloudedSaveGuardCore.UnsureNotice(SgLotNames(due), ok));
        }
        // EA wrote the file (r == 0): the lots whose copy failed are in it short now
        static void SgUnsureWritten()
        {
            string lost = "?" + sSgName + "?";
            foreach (ulong id in SaveRun.Cur.sSgCopyLost) if (sSgUnsure.ContainsKey(id)) sSgUnsure[id] += lost;
            SaveRun.Cur.sSgCopyLost.Clear();
        }
        static int SgCopyFile(string file) { return file.Length > 0 && CloudedIc.KeepFrom(file) == 1 ? CloudedIc.Carry(19, 0, 0) : -1; }

        // a lot that is whole against its newest source. That source may already have the loss in it (lost in play, then re-clouded)
        // The replay is about to run although the lot is not ready (the hold's ceiling ended, or a save cannot wait): it may stay short, so the
        // bad mark goes on at once. The judge clears it only on a whole verdict; a census that differs keeps it and gets a full copy (SgUnsure)
        // mutant: ["ceiling: no mark at the replay", "SgMarkBad(id, true);   // ceiling", ""]
        // mutant: ["ceiling: a ready lot is marked", "if (st == CloudedCore.kEnsureReady) return;", ""]
        // mutant: ["ceiling: the check is not flagged", "k.Unbound = Math.Max(1, ns);", ""]
        // mutant: ["ceiling: a whole lot is marked", "if (SgReplayWhole(lot, k)) return;", ""]
        // mutant: ["ceiling: count alone is whole", "&& st.Census == k.C;", ";"]
        // mutant: ["ceiling: marks with the guard off", "if (sSgOff) return;   // ceiling off", ""]
        // mutant: ["ceiling: a reset is swallowed at the replay", "catch (Sims3.SimIFace.ResetException) { throw; }   // ceiling replay", ""]
        static void SgReplayUnbound(Lot lot, ulong id)
        {
            if (sSgOff) return;   // ceiling off
            try
            {
                int i = CbIndex(id), ns;
                if (i < 0) return;
                int st = CbEnsureState(lot, id, out ns);
                if (st == CloudedCore.kEnsureReady) return;
                CbCheck k = sCbChecks[i];
                if (SgReplayWhole(lot, k)) return;
                k.Unbound = Math.Max(1, ns);
                SgMarkBad(id, true);   // ceiling
                string l = "save-guard: replay before ready lot=0x" + id.ToString("X16") + " unbound=" + ns + " steps=" + (sCbStep - k.Step) + " state=" + CloudedCore.EnsureName(st);
                ShortcutLog(l); DiagLine(l);
            }
            catch (Sims3.SimIFace.ResetException) { throw; }   // ceiling replay
            catch (Exception x) { ShortcutLog("save-guard: replay check lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
        }

        // only the mark this guard's ceiling case set, and only on a proof: an unproven or script-less lot keeps it
        // An unproven one gets the unproven first load's copy instead: its entry may go at this save.
        // mutant: ["ceiling: an unproven lot is cleared", "{ SgUnsure(e.Id); return; }", "{ }"]
        // mutant: ["ceiling: an unproven lot gets no copy", "{ SgUnsure(e.Id); return; }", "return;"]
        static void SgCeilingClear(SgEntry e)
        {
            if (e.K == null || e.K.Unbound == 0) return;
            if (e.Unproven) { SgUnsure(e.Id); return; }
            if (sSgNoScript.ContainsKey(e.Id)) return;
            SgMarkBad(e.Id, false);
        }

        // judged while still not ready and found short, its scripts came after all: judged again, so the mark does not outlive the loss
        // mutant: ["ceiling: a lot completed late stays short", "if (SgIsShort(e, null, 0)) return;", "return;"]
        // mutant: ["ceiling: a short lot is cleared late", "if (SgIsShort(e, null, 0)) return;", ""]
        // mutant: ["ceiling: a reset is swallowed late", "catch (Sims3.SimIFace.ResetException) { throw; }   // ceiling late", ""]
        static void SgCeilingLate(ulong id)
        {
            int i = sSgShort.FindIndex(o => o.Id == id && o.K != null && o.K.Unbound > 0);
            if (i < 0) return;
            SgEntry e = sSgShort[i];
            try { if (SgIsShort(e, null, 0)) return; }
            catch (Sims3.SimIFace.ResetException) { throw; }   // ceiling late
            catch (Exception x) { ShortcutLog("save-guard: late judge lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); return; }
            if (e.Unproven) return;
            sSgShort.RemoveAt(i); sSgAsked.Remove(id);
            SgCeilingClear(e);
        }

        static void SgHealthy(ulong id)
        {
            if (!sSgAsked.ContainsKey(id) || sSgShort.RemoveAll(e => e.Id == id) == 0) return;   // a loss nobody was asked about stays
            sSgAsked.Remove(id);
            string l = "save-guard: lot=0x" + id.ToString("X16") + " paged in whole, its earlier loss was asked and is dropped";
            ShortcutLog(l); DiagLine(l);
        }

        static List<string> SgSource(CbCheck k)
        {
            List<string> src, cls; List<ulong> ids; RcLot r;
            if (sRcLots.TryGetValue(k.Id, out r)) return r.Census;
            if (sSgSaved != null && sSgSaved.TryGetValue(k.Id, out src)) return src;   // a re-cloud row of the save, reloaded
            // the world mark is this row's source only when the census is the row's (a save-load deferred lot has its own)
            if (!sCbMarkIds.TryGetValue(k.Id, out ids) || !sCbMarkClasses.TryGetValue(k.Id, out cls) || ids.Count != cls.Count || !(CloudedCore.ClassCensus(cls) == k.C)) return null;
            src = new List<string>();
            for (int i = 0; i < ids.Count; i++) src.Add(RecloudCore.CensusLine(ids[i], cls[i]));
            return src;
        }

        // doubled, not lost: the save goes on. The ids are reserved while a lot is out; native logs a clash as "identity collisions="
        static void SgDoubled(SgEntry e)
        {
            if (e.Source == null) return;
            // 12-19 recloud-slot: a page's plants regrow their fruit with new ids; the born census and its mark leave those out, so does this
            List<string> live = RcCensus(e.Id, null);
            live.RemoveAll(s => { ulong o; return CloudedSaveGuardCore.Id(s, out o) && RcRandom(o); });
            List<string> d = CloudedSaveGuardCore.Doubled(e.Source, e.Beside, live);
            if (d.Count == 0) return;
            string l = "save-guard: lot=0x" + e.Id.ToString("X16") + " doubled=" + d.Count + " beside=" + e.Beside.Count + " first " + string.Join(",", d.GetRange(0, Math.Min(8, d.Count)).ToArray());
            ShortcutLog(l); DiagLine(l);
        }

        static bool SgIsShort(SgEntry e, CbLotState st, int paired)
        {
            if (CbIndex(e.Id) < 0 && CiUrnsHeld(e.Id)) { e.What = "a dead Sim's urn did not come back"; return true; }
            if (e.K == null) return false;   // an urn-only entry, the urn is back
            if (e.Older) return true;
            bool bad = SgPageShort(e, st, paired);
            if (e.Beside == null) return bad;
            List<ulong> ids = new List<ulong>();
            RcCensus(e.Id, ids);
            e.BesideLost = CloudedSaveGuardCore.StillLost(CloudedSaveGuardCore.BesideLost(e.Beside, e.Source, ids, SgValid), e.BesideLost);
            if (e.BesideLost.Count > 0) e.What += " beside-lost=" + e.BesideLost.Count + " first " + e.BesideLost[0];
            return bad || e.BesideLost.Count > 0;
        }

        static CbLotState SgBornState(Lot lot, ulong id)
        {
            CbLotState st = CbStateMk(lot, id, null, null, CbCarryLedger(id));
            CwtPassAdjust(id, st, true);
            CbPageInTreeMerged(id, st);
            CbLeftDuringWait(id, st);
            return st;
        }

        // A lot judged by count that already has its count and classes at the replay is all in: what its start-ups add after this is not
        // loss, so it gets no mark. Any doubt = not whole.
        // shortcut: the layer's architecture twins are still on the lot here, so a lot with twins is marked as before
        static bool SgReplayWhole(Lot lot, CbCheck k)
        {
            if ((k.Flags & CloudedCore.kFlagRefill) != 0 || k.Older || k.RowLost > 0 || k.RowExtra > 0) return false;
            try
            {
                if (SgSource(k) != null) return false;   // judged by ids: extras never hold its mark
                CbLotState st = SgBornState(lot, k.Id);
                return st.Count + SgKeptPieces(k.Id) == k.N && st.Census == k.C;
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { ShortcutLog("save-guard: replay count lot=0x" + k.Id.ToString("X16") + " threw " + x.GetType().Name); return false; }
        }

        static bool SgPageShort(SgEntry e, CbLotState st, int paired)
        {
            if (e.K.RowLost > 0 && (e.K.RowLost = SgRowLost(e.Id)) > 0) { e.What = "saved-ids lost=" + e.K.RowLost + " source=" + e.K.N; return true; }   // the count below hides it behind an extra or uncounted object
            if (e.K.RowExtra > 0) { e.What = "saved-ids extra=" + e.K.RowExtra + " source=" + e.K.N; return true; }   // doubled at the load: native's -21, refused like a short lot
            if (e.Source == null)
            {   // shortcut: a count hides a loss behind an extra object (born rows; a deferred lot was asked by id above)
                if (st == null)
                {   // the same corrections as CbFinish, in its order; CbSettleKept is left out, it moves objects
                    st = SgBornState(LotManager.GetLot(e.Id), e.Id);
                }
                int n = st.Count;
                n += Math.Max(0, SgKeptPieces(e.Id) - paired);
                e.What = "objects=" + n + " source=" + e.K.N;
                if (CloudedSaveGuardCore.Lower(n, e.K.N)) return true;
                e.Unproven = n != e.K.N || st.Census != e.K.C;   // no save refusal, but no proof either: the bad-lot mark stays
                if (e.Unproven) SgNotJudged(e.K, n, e.K.Defer ? "deferred" : "born");   // the same classes as often: nothing is lost
                return false;
            }
            List<ulong> ids = new List<ulong>();
            List<string> src = e.Source, live = RcCensus(e.Id, ids);
            Dictionary<ulong, bool> sail = HsSkip(e.Id);   // kept and visiting boat objects are out of every compare
            if (sail != null) { src = RecloudCore.WithoutIds(src, sail); live = RecloudCore.WithoutIds(live, sail); }
            List<string> lost = CloudedSaveGuardCore.Lost(src, ids, live, new List<ulong>(), SgValid);
            if (lost.Count > 0)
            {   // what EA itself removed: merged trees, reassembled stations
                List<ulong> want = new List<ulong>(), drop = new List<ulong>();
                ulong id;
                foreach (string s in src) if (CloudedSaveGuardCore.Id(s, out id)) want.Add(id);
                List<ulong> gone = CbTreeMergedIds(e.Id, want, ids, new List<ulong>());
                if (CbStationsNow(e.Id, want, ids, drop) != null) gone.AddRange(drop);
                lost = CloudedSaveGuardCore.Lost(src, ids, live, gone, SgValid);
            }
            e.Lost = lost = CloudedSaveGuardCore.StillLost(lost, e.Lost);
            e.What = "lost=" + lost.Count + " source=" + src.Count + " first " + string.Join(",", lost.GetRange(0, Math.Min(8, lost.Count)).ToArray());
            return lost.Count > 0;
        }

        static bool SgValid(ulong id) { return Sims3.SimIFace.Objects.IsValid(new ObjectGuid(id)); }

        // script-made MovieSetPieces kept on the lot are not in the state's count, the source counted the piece they replaced
        static int SgKeptPieces(ulong id)
        {
            List<ObjectGuid> keep;
            int n = 0;
            if (sCbKept.TryGetValue(id, out keep))
                foreach (ObjectGuid o in keep) { GameObject g = GameObject.GetObject<GameObject>(o); if (g != null && !g.HasBeenDestroyed && g.GetType().FullName == CloudedCore.kMovieSetPiece) n++; }
            return n;
        }

        // The page-out took the dead Sims off graves that stay live; RcFinish gives them back, but EA can write before it: a travel or town-move
        // save with the lot still out (fully or half), or any save with the lot in and its check still waiting. An urn without its Sim is
        // written as an empty grave. A lot that is out in a normal save keeps its hold, and since rule 12-27 that save is written: its page was
        // taken after the urn gave up its Sim, so after a reload the grave is empty and only the full copy of the old save still has it
        // (docs/1061 sec. 4). Its urn is not live, so there is nothing to give back here.
        static void SgGraves(bool written)
        {
            foreach (ulong id in CiUrnLots())
            {
                bool isIn = CbIndex(id) < 0;
                if (!isIn && !written) continue;
                try { CiUrnsBack(id, isIn); }
                catch (Exception x) { SgThrew(id, "graves", x); }
                bool left = CiUrnsHeld(id);
                // a lot that is in and still holds an urn's Sim is short: full copy and warning (SgIsShort)
                if (left && isIn && !sSgShort.Exists(e => e.Id == id)) sSgShort.Add(new SgEntry { Id = id });
                string l = "save-guard: " + (left ? "ERROR graves" : "graves given back before the write") + " lot=0x" + id.ToString("X16") + " out=" + (isIn ? 0 : 1) + (left ? ": a dead Sim has no live urn and is in no save" : "");
                ShortcutLog(l); DiagLine(l);
            }
        }

        // right before EA's write: every lot found short, in this save or an earlier one, unless it is whole again by now. No page-in attempt
        // here: a short lot is in, its page is used up (a lot that is out gets its attempts in SgRetry). An unreadable lot counts as short.
        static bool SgRefuse(bool travel, string kind) { return SgChecked(kSgShortThrew, "short check", travel, kind, delegate { return SgRefuseRun(travel, kind); }); }
        static bool SgRefuseRun(bool travel, string kind)
        {
            sSgKeepShort.Clear();   // this write
            if (sSgOff) return false;
            // a throw anywhere below: the lots already known short stay short, so SgKeepWrite copies first or refuses
            try { return SgRefuseShort(travel, kind); }
            catch (Sims3.SimIFace.ResetException) { throw; }
            // mutant: ["a throwing short check forgets the short lots", "sSgKeepShort.Clear(); sSgKeepShort.AddRange(sSgShort); throw;", "throw;"]
            catch (Exception) { sSgKeepShort.Clear(); sSgKeepShort.AddRange(sSgShort); throw; }
        }
        static bool SgRefuseShort(bool travel, string kind)
        {
            bool ignored = CloudedSaveGuardCore.Written(travel, kind);
            SgGraves(ignored);
            foreach (CbCheck k in sCbChecks) if (!sSgShort.Exists(e => e.K == k)) SgJudge(k, null, null, 0);   // paged in, check still waiting
            bool refuse = false;
            for (int i = sSgShort.Count - 1; i >= 0; i--)
            {
                SgEntry e = sSgShort[i];
                bool bad;
                try { bad = SgIsShort(e, null, 0); }
                catch (Exception x) { bad = true; e.What = "unreadable (" + x.GetType().Name + ")"; }
                if (!bad) { sSgShort.RemoveAt(i); sSgAsked.Remove(e.Id); SgCeilingClear(e); continue; }
                bool hh = CarryExempt(LotManager.GetLot(e.Id));
                int asked;
                bool before = sSgAsked.TryGetValue(e.Id, out asked) && asked < sSgSave;
                bool r = !e.Older && !SaveRun.Cur.sSgWrite && CloudedSaveGuardCore.Refuses(bad, ignored, hh, before, Instantiator.kCloudedSaveRefuseShort);
                // EA ignores a background save's result: refused, but the player was not asked yet
                if (r && !CloudedSaveGuardCore.Quiet(kind) && !sSgAsked.ContainsKey(e.Id)) sSgAsked[e.Id] = sSgSave;
                refuse |= r; sSgRefused |= r;
                if (!r) sSgKeepShort.Add(e);   // written as it is, the first time: a full copy first (SgKeepWrite; not for a travel save)
                PatchCounters()[9333]++;
                string l = "save-guard: lot=0x" + e.Id.ToString("X16") + " " + e.What + " kind=" + kind
                    + (ignored ? " (travel or town move: not refused)" : r ? " (save refused: EA keeps the old file)" : " (not refused: written as it is)") + (hh ? " household or unknown scope" : "");
                ShortcutLog(l); DiagLine(l);
            }
            return refuse;
        }

        // The write of a save that SgRefuse / SgOutRefuse let through. Lots written as they are: the player is told, native copies the old save
        // whole (savewrite.cpp SwKeepCopy, armed for this save only), then EA writes. A travel save too: it writes only the working copy, but
        // the next save after the trip writes that over the save file with no guard list left. The travel hold writes nothing: no copy.
        // No copy possible (old native, save hooks off): a save EA can refuse with lots out, short or without scripts is refused at every
        // try; checks that threw refuse once and told, the next one goes on with a warning; urns alone never refuse.
        // A copy that FAILS (disk full): native fails the info step before EA's write, the old save stays whole, and the next save copies it
        // again. Every save EA can refuse, whatever RecordSkip is; a travel save and a town move that EA cannot stop are written and warned.
        static uint SgKeepWrite(bool travel, string kind, SgWriteFn ea)
        {
            // copied = a copy of the save of this name was made for it; a copy of another name saves nothing of this one
            string name = "|" + (travel ? SgTripSave().ToLowerInvariant() : sSgName) + "|", m = null;
            if (kind != CloudedSaveGuardCore.kHold && CbLive()) SgUnsureCopy(travel);
            // the deferred lots' early copy, so they are not "new" below; of a file written without its copy it is a late one, said as such
            bool held = SaveRun.Cur.sSgCopyHeld;   // copy-first made the copy, or the write goes to a new name: one copy per save
            bool lateEarly = !held && kind != CloudedSaveGuardCore.kHold && CbLive() && SgCopyDeferred(travel) == 1 && sSgNoCopy.ContainsKey(name);
            int earlier = lateEarly || held && sSgNoCopy.ContainsKey(name) ? CloudedSaveGuardCore.kOutCopiedLate : CloudedSaveGuardCore.kOutEarlier;
            List<SgEntry> sh = sSgKeepShort.FindAll(e => e.Kept == null || !e.Kept.Contains(name));
            List<ulong> ns = sSgKeepNoScript.FindAll(o => !(sSgNoScriptKept.TryGetValue(o, out m) && m.Contains(name)));
            List<ulong> ou = new List<ulong>(sSgKeepOut), ouNew = ou.FindAll(o => !(sSgOutKept.TryGetValue(o, out m) && m.Contains(name)));
            List<ulong> all = new List<ulong>(sSgKeepUrn); int urns = all.Count; sSgKeepUrn.Clear();   // used
            // The one rule for every save path: before EA writes over a file that may hold a grave the game no longer has, that file is
            // copied (a move: copied, else renamed). Only the note on disk says no copy is needed (savewrite.cpp ops 33-35), never memory.
            bool rule = kind != CloudedSaveGuardCore.kHold && CbLive();
            string target = sSgName.Length > 0 ? sSgName + ".sims3" : "";
            bool refusable = !CloudedSaveGuardCore.Written(travel, kind);   // EA ignores the result of a trip and of the town move and goes on (docs/51)
            // no SaveHook (Separate false): nothing can write under a new name, so nothing is refused and native must not fail the write
            // allowed = SaveHook writes a new name after the refusal; a direct SaveGame, a world change or a town move has none (rule 12-27)
            // mutant: ["a save with no new name to come is refused", "bool allowed = SgNewNameFollows(kind);", "bool allowed = CloudedSaveGuardCore.RefuseAllowed(kind);"]
            bool allowed = SgNewNameFollows(kind);
            int urnCopy = 0;
            if (rule)
            {
                // mutant: ["missing urns are not told to native", "                SgUrnMiss(all);", ";"]
                SgUrnMiss(all);
                string loaded = SgTripSave();
                // a trip, Save As or a new name: the loaded save is noted, so the next write over it copies first
                // mutant: ["the loaded save is not noted", "SgUrnOp(34, loaded, 2, urns);", ";"]
                if (urns > 0 && loaded.Length > 0 && (travel || !string.Equals(loaded, target, StringComparison.OrdinalIgnoreCase))) SgUrnOp(34, loaded, 2, urns);
                if (!travel)
                {
                    // mutant: ["a town move may not rename", "refusable && allowed && kind != CloudedSaveGuardCore.kMove ? 0 : 1", "0"]
                    urnCopy = SgUrnOp(34, target, refusable && allowed && kind != CloudedSaveGuardCore.kMove ? 0 : 1, urns);
                    // neither copy nor rename: nothing is written here, SaveHook (or the move's redo) writes a new name
                    // mutant: ["a failed urn copy is written over", "if (urnCopy == -1 && (", "if (false && ("]
                    if (urnCopy == -1 && (kind == CloudedSaveGuardCore.kMove || refusable && allowed))
                    {
                        PatchCounters()[9581]++;
                        string fl = "save-guard: the save could not be copied, written under a new name kind=" + kind + " urns=" + urns;
                        ShortcutLog(fl); DiagLine(fl);
                        SgSayUrn(name, all, CloudedSaveGuardCore.kUrnNoRoom, target, travel, "");
                        SaveRun.Cur.sSgKeepOld = true;
                        return 11;
                    }
                }
            }
            bool whole = sSgKeepShort.Count + sSgKeepNoScript.Count + urns + sSgKeepOut.Count == 0;   // nothing damaged goes into this write
            sSgKeepShort.Clear(); sSgKeepNoScript.Clear(); sSgKeepOut.Clear();   // used
            // a lot first judged inside this write: the old file copied before it holds it too, so no second copy at any later save
            // mutant: ["a late short lot is copied again", "foreach (SgEntry e in sh) SgMarkCopied(e.Id, name);", ""]
            if (held && !SaveRun.Cur.sSgNewName)
            {
                foreach (SgEntry e in sh) SgMarkCopied(e.Id, name);
                foreach (ulong id in ns) SgMarkCopied(id, name);
                foreach (ulong id in ouNew) SgMarkCopied(id, name);
            }
            if (held) { sh.Clear(); ns.Clear(); ouNew.Clear(); }
            // only a grave urn left out: never refused, and told after the write what was copied (lists after held: empty of lots)
            bool urnOnly = kind != CloudedSaveGuardCore.kHold && CbLive() && urns > 0 && sh.Count + ns.Count + ouNew.Count == 0;
            string urnSave = travel ? SgTripSave() : sSgName + ".sims3";
            int t = ns.FindAll(IsThrowKey).Count;
            // 3: a check that keeps throwing after its one copy: written, but never silently. No new copy; native never writes over or
            // removes a copy (SwKeepCopy), so the first one stays
            if (kind != CloudedSaveGuardCore.kHold && new List<ulong>(sSgNoScriptKept.Keys).Exists(o => IsThrowKey(o) && sSgNoScriptKept[o].Contains(name)))
            {
                string al = "save-guard: ERROR a save check still throws, written unchecked, no new copy kind=" + kind;
                ShortcutLog(al); DiagLine(al);
                SgNotice(CloudedSaveGuardCore.kCheckThrewAgain);
            }
            // the marked broken NPC urns (BuSaveRefuse) go before EA writes. Not before a write native can refuse (a game save with a
            // full copy to make): nothing is destroyed for a refused save, the next one takes them
            if (kind != CloudedSaveGuardCore.kHold && CbLive() && (sh.Count + ns.Count + ouNew.Count == 0 || CloudedSaveGuardCore.Written(travel, kind))) BuDestroyAtWrite();
            if (sh.Count + ns.Count + ouNew.Count == 0 || kind == CloudedSaveGuardCore.kHold || !CbLive())   // not live: SgRefuse did not run, the lists are a refused write's
            {
                uint r = ea();
                SgBackstopTell(kind);
                if (r == 0 && kind != CloudedSaveGuardCore.kHold && CbLive()) SgOutWarn(ou, earlier);
                // mutant: ["a later save without the urn is silent", "if (r == 0 && urnOnly) SgSayUrn", "if (false) SgSayUrn"]
                if (r == 0 && urnOnly) SgSayUrn(name, all, SgUrnState(travel, urnCopy), urnSave, travel, "");
                if (r == 0 && rule && !travel) SgUrnOp(35, target, 0, urns);
                // the grave is left out of this name and no copy of it was made: a later copy of the name is not of a whole save
                // mutant: ["an urn write without a copy leaves no mark", "(urnCopy == -1 || urnCopy == 3) && name != \"||\") sSgNoCopy[name] = true;", "false) sSgNoCopy[name] = true;"]
                if (r == 0 && rule && !travel && urns > 0 && (urnCopy == -1 || urnCopy == 3) && name != "||") sSgNoCopy[name] = true;
                bool here;   // a whole save over the name in the same world: its file misses nothing again
                if (r == 0 && !travel && kind != CloudedSaveGuardCore.kHold && CbLive() && whole && sSgNoCopy.TryGetValue(name, out here) && here) sSgNoCopy.Remove(name);
                return r;
            }
            int armed = -1, res = 0;
            // a save with damaged or left-out content still loads; only one that could not be loaded would be refused, and none of these is one.
            // A town move that EA can stop is never refused either: SaveHook writes no new name during a move (WorldChange)
            // urns alone never refuse: the save loads without the urn and its dead Sim
            // mutant: ["a town move is refused without a copy", "bool strict = refusable && allowed &&", "bool strict = refusable && CloudedSaveGuardCore.Separate &&"]
            // mutant: ["an urn alone refuses a save", "&& sh.Count + ns.Count + ouNew.Count > 0;", ";"]
            bool strict = refusable && allowed && sh.Count + ns.Count + ouNew.Count > 0;
            // a travel save: its info step holds the working folder, not the save. Native copies Saves\<the name given here>; an older native
            // has no such call and would copy the working folder, so it is not armed.
            try { if (!travel || CloudedIc.KeepFrom(SgTripSave()) == 1) armed = CloudedIc.Carry(12, strict ? 1u : 0u, 0); } catch (Exception x) { SgThrew(0, "keep arm", x); }
            bool damaged = (ouNew.Count > 0 || sh.Count > 0 || ns.Count > t) && refusable && (armed != 1 || sSgNoRun || !SgStrictNative());
            // no refusal possible: a full copy made here and now where the armed one cannot be relied on, else the old save set aside
            // (not on a trip: its write is not that file; not for the hold, which writes nothing). Neither: not written over
            bool now = false, copyFailed = false;
            // mutant: ["no separate save: a possible copy is not tried", "if (!strict && (damaged", "if (false && (damaged"]
            if (!strict && (damaged || CloudedSaveGuardCore.UnarmedRefuses(refusable, armed, kind)))
            {
                // shortcut: with no name nothing can be copied or set aside and it is written as before; refuse if such a write is ever seen
                bool over = !travel && kind != CloudedSaveGuardCore.kHold && sSgName.Length > 0;
                int c = SbSafeOld(over);
                // mutant: ["a failed copy counts as made", "if (c == 1 || c == 2)", "if (c != 0)"]
                if (c == 1 || c == 2) { SgDisarm(); now = true; armed = 1; res = c; }
                // mutant: ["a save with no copy is written over", "else if (over)", "else if (false)"]
                else if (over)
                {
                    SgDisarm();
                    PatchCounters()[9581]++;
                    string bl = "save-guard: not written over, no copy and no setting aside kind=" + kind;
                    ShortcutLog(bl); DiagLine(bl);
                    SgNotWritten();
                    return 11;
                }
                copyFailed = c == -1;
                damaged = false;   // a trip or the hold goes on; KeepNotice, OutWritten and kKeepFailed below warn
            }
            // lots out, short or without scripts: no copy, no save, at every try (Rodney 2026-12-24); what EA cannot stop is written and warned.
            // Checks that threw (t) are refused once only, below; urns (us) alone are never refused (no room: a new name, above)
            // armed is not enough: an older native ignores strict. Native does not arm over a displaced save hook; sSgNoRun is the net behind that
            if (damaged)
            {
                SgDisarm();
                PatchCounters()[9581]++;
                string nl = "save-guard: refused, no full copy could be armed kind=" + kind + " arm=" + armed + " out=" + ouNew.Count + " short=" + sh.Count + " no-scripts=" + (ns.Count - t);
                ShortcutLog(nl); DiagLine(nl);
                SaveRun.Cur.sSgKeepOld = true;   // SaveHook writes under a new name instead, and says so
                return 11;
            }
            // unarmed: refused once, so the player knows before anything is written. Save As over a name and the Passport delete the
            // target before this point: then TargetGone, never refused
            if (CloudedSaveGuardCore.UnarmedRefuses(strict, armed, kind))
            {
                PatchCounters()[9581]++;
                string ul = "save-guard: refused once, no full copy could be armed kind=" + kind + " arm=" + armed + " short=" + sh.Count + " no-scripts=" + ns.Count + " urns=" + urns;
                ShortcutLog(ul); DiagLine(ul);
                SaveRun.Cur.sSgKeepOld = true;
                return 11;   // eLoadSaveErrorCode.kPreSaveCallbackFailure: nothing written
            }
            // Save As / first save under a name with no file yet: copy the loaded save too. Never refused here: it is not written over
            if (!travel && CloudedSaveGuardCore.TargetGone && ouNew.Count > 0) SgCopyLoaded(kind);
            int restored = sh.FindAll(e => e.Whole).Count;   // restored whole: said as that, not as damage
            // mutant: ["a whole repair is told as damage", "int restored = sh.FindAll(e => e.Whole).Count;", "int restored = 0;"]
            if (!urnOnly && sh.Count + ns.Count + urns > 0) SgSay(CloudedSaveGuardCore.KeepNotice(sh.Count - restored, ns.Count - t, armed == 1, urns, t, restored) + (armed == 1 && sSgNoCopy.ContainsKey(name) ? " " + CloudedSaveGuardCore.kEarlierNoCopy : ""));
            // mutant: ["the list write does not see the armed copy", "SaveRun.Cur.sSgArmed = armed == 1 && !now;", ""]
            SaveRun.Cur.sSgArmed = armed == 1 && !now;
            uint w;
            // a new name: native refuses at the write itself if its folder is there, listed or not
            bool fresh = SaveRun.Cur.sSgFresh;
            // mutant: ["a new name is written with no check at the write", "if (fresh) try { CloudedIc.Carry(13, 3, 0); }", "if (false) try { CloudedIc.Carry(13, 3, 0); }"]
            if (fresh) try { CloudedIc.Carry(13, 3, 0); } catch (Exception x) { SgThrew(0, "new name arm", x); }
            try { w = ea(); } finally { SaveRun.Cur.sSgArmed = false; }
            // mutant: ["a taken name is not tried again", "SaveRun.Cur.sSgTaken = SaveRun.Cur.sSgKeepOld = true;", ""]
            if (fresh && w != 0) try { if (CloudedIc.Carry(13, 4, 0) == 1) { SaveRun.Cur.sSgTaken = SaveRun.Cur.sSgKeepOld = true; return w; } } catch (Exception x) { SgThrew(0, "new name result", x); }
            SgBackstopTell(kind);
            // mutant: ["a copy made here is read as the hook's", "armed == 1 && !now) try", "armed == 1) try"]
            if (armed == 1 && !now) try { res = CloudedIc.Carry(13, 0, 0); } catch (Exception x) { SgThrew(0, "keep result", x); }
            // native with strict off and no copy: the old save set aside and then written (3), or neither worked and nothing written (-2)
            // mutant: ["native's set aside is not told", "if (res == 3) {", "if (res == -9) {"]
            if (res == 3) { SgSay(SgRenamed(sSgName + ".sims3")); SaveRun.Cur.sSgCopied = true; SgKeptTold(res); res = 1; }
            // mutant: ["native's unwritten save is not told", "if (res == -2)\n            {\n                SgKeptTold(res);", "if (res == -9)\n            {\n                SgKeptTold(res);"]
            if (res == -2)
            {
                SgKeptTold(res);
                PatchCounters()[9581]++;
                string nw = "save-guard: not written over, no copy and no setting aside (native) kind=" + kind;
                ShortcutLog(nw); DiagLine(nw);
                SgNotWritten();
                return w;
            }
            if (armed == 1 && res == 0 && w == 0) sSgNoRun = true;   // armed, written, never reached: the save hook is not ours now
            string l = "save-guard: full copy before the write kind=" + kind + (travel ? " travel" : "") + " short=" + sh.Count + " no-scripts=" + ns.Count + (urns > 0 ? " urns=" + urns : "") + ": " + CloudedSaveGuardCore.KeepResult(armed, res) + " write=" + w;
            ShortcutLog(l); DiagLine(l);
            bool warned = CloudedSaveGuardCore.KeepWarned(armed, res, w);
            if (warned)
            {
                PatchCounters()[9582]++;
                string wl = "save-guard: this save is written without its full copy, with a warning, not refused (kind=" + kind + (travel ? " travel" : "") + " arm=" + armed + " res=" + res + ")";
                ShortcutLog(wl); DiagLine(wl);
            }
            if (CloudedSaveGuardCore.KeepRefused(strict, armed, res, w))
            {
                PatchCounters()[9581]++;
                SaveRun.Cur.sSgKeepOld = true;
                return w;   // native failed the info step: the game wrote nothing
            }
            // no copy could be armed and no KeepNotice either: a failed copy is told at every such save all the same
            if (warned && !urnOnly && (armed == 1 || sh.Count + ns.Count + urns == 0 && ou.TrueForAll(sSgCopyTold.ContainsKey))) SgSay(travel ? CloudedSaveGuardCore.kKeepFailedTrip : CloudedSaveGuardCore.kKeepFailed);
            bool late = res == 1 && sSgNoCopy.ContainsKey(name);   // the copy is of a file that was itself written without one
            // mutant: ["Save As keeps the displaced note", "if ((res == 1 || res == 2) && !now) sSgNoRun", "if (res == 1 && !now) sSgNoRun"]
            if ((res == 1 || res == 2) && !now) sSgNoRun = false;   // copied, or no old file to copy: our hook ran
            if (w == 0 && res != 1 && (!held || SaveRun.Cur.sSgNewName) && name != "||") sSgNoCopy[name] = true;   // held: the helper copied it
            if (w == 0) SgOutWarn(ou, ouNew.Count == 0 ? earlier : late ? CloudedSaveGuardCore.kOutCopiedLate : res == 1 ? CloudedSaveGuardCore.kOutCopied : res == 2 ? CloudedSaveGuardCore.kOutNoOld : CloudedSaveGuardCore.kOutNone);
            if (res == -1) copyFailed = true; else if (res == 1 || res == 2) copyFailed = false;
            // mutant: ["a mixed write's failed urn copy is silent", "urns > 0 && (urnOnly || urnCopy == -1)", "urnOnly"]
            if (w == 0 && urns > 0 && (urnOnly || urnCopy == -1)) SgSayUrn(name, all, SgUrnState(travel, urnCopy), urnSave, travel, "");
            // only a real copy counts (res 1): none made, or no old file of this name (2), and the next save of the name copies
            if (res == 1 && name != "||")
            {
                foreach (SgEntry e in sh) e.Kept += name;
                foreach (ulong id in ns) { sSgNoScriptKept.TryGetValue(id, out m); sSgNoScriptKept[id] = m + name; }
                foreach (ulong id in ou) { sSgOutKept.TryGetValue(id, out m); sSgOutKept[id] = m + name; }
            }
            // mutant: ["a written file is not noted", "if (w == 0 && rule && !travel) SgUrnOp(35, target, 0, urns);", ";"]
            if (w == 0 && rule && !travel) SgUrnOp(35, target, 0, urns);
            return w;
        }

        // -1 = neither copied nor renamed (or the call threw with an urn missing)
        static int SgUrnOp(int op, string file, int how, int urns)
        {
            try
            {
                int r = file.Length > 0 && CloudedIc.KeepFrom(file) == 1 ? CloudedIc.Carry(op, (uint)how, 0) : 0;
                // an older native answers -1 to every op it does not know: with no urn missing that is no failed copy.
                // Op 33 came with 34 and 35 and always answers 1; asked with 0 it only clears the empty list
                // mutant: ["an unknown op refuses a save with no urn missing", "return r == -1 && urns == 0 && CloudedIc.Carry(33, 0, 0) == -1 ? 0 : r;", "return r;"]
                // mutant: ["a failed copy for a held note is written over", "return r == -1 && urns == 0 && CloudedIc.Carry(33, 0, 0) == -1 ? 0 : r;", "return r == -1 && urns == 0 ? 0 : r;"]
                return r == -1 && urns == 0 && CloudedIc.Carry(33, 0, 0) == -1 ? 0 : r;
            }
            catch (Exception x) { SgThrew(0, "urn save op", x); return urns > 0 ? -1 : 0; }
        }
        static void SgUrnMiss(List<ulong> ids)
        {
            try { CloudedIc.Carry(33, 0, 0); foreach (ulong id in ids) CloudedIc.Carry(33, (uint)id, (uint)(id >> 32)); }
            catch (Exception x) { SgThrew(0, "urn save op", x); }
        }
        static readonly Dictionary<string, bool> sSgUrnTold = new Dictionary<string, bool>();   // key name + id; value = "no copy" was said
        // the urn is in the world again: a later absence is told again
        // mutant: ["a returned urn stays told", "string end = \"|\" + id;", "string end = \"?\";"]
        static void SgUrnBack(ulong id)
        {
            string end = "|" + id;
            foreach (string k in new List<string>(sSgUrnTold.Keys)) if (k.EndsWith(end)) sSgUrnTold.Remove(k);
        }
        // native's answer to op 34 as a notice; a trip writes only the working copy, so no copy of the save is made then
        // mutant: ["a renamed move is told as no copy", "copy == 2 ? CloudedSaveGuardCore.kUrnKeptBackup", "copy == 2 ? CloudedSaveGuardCore.kUrnNoCopy"]
        static int SgUrnState(bool travel, int copy) { return travel ? CloudedSaveGuardCore.kUrnNotTried : copy == 0 ? CloudedSaveGuardCore.kUrnEarlier : copy == 3 ? CloudedSaveGuardCore.kUrnNoOld : copy == 2 ? CloudedSaveGuardCore.kUrnKeptBackup : copy; }   // 2 = renamed
        // the urn notice: once per urn and save name, again only when it gets worse (a copy, then none)
        static void SgSayUrn(string name, List<ulong> ids, int state, string save, bool travel, string tail)
        {
            bool worse = state == CloudedSaveGuardCore.kUrnNoCopy || state == CloudedSaveGuardCore.kUrnNotTried || state == CloudedSaveGuardCore.kUrnNoRoom, said = false;
            // mutant: ["the urn notice repeats at every save", "if (!ids.Exists(o => !(sSgUrnTold.TryGetValue(name + o, out said) && (said || !worse)))) return;", ";"]
            // mutant: ["a worse state is silent", " && (said || !worse)))) return;", "))) return;"]
            if (!ids.Exists(o => !(sSgUrnTold.TryGetValue(name + o, out said) && (said || !worse)))) return;
            foreach (ulong id in ids) sSgUrnTold[name + id] = worse || sSgUrnTold.TryGetValue(name + id, out said) && said;
            SgSay(CloudedSaveGuardCore.UrnNotice(ids.Count, state, save, travel) + tail);
        }

        static bool sSgNoRun;   // a copy was armed and the write never reached it; for the whole process
        // save names written without their copy: a later copy of that name is not of an undamaged save. Kept over a world quit: the files stay
        // (value false from then on: a file loaded again may miss content that no check sees, so a later save does not clear it)
        static readonly Dictionary<string, bool> sSgNoCopy = new Dictionary<string, bool>();
        // op 14 (refusals so far) came with the strict arm: a native without it would write after a failed copy
        static bool SgStrictNative() { try { return CloudedIc.Carry(14, 0, 0) >= 0; } catch (Exception x) { SgThrew(0, "keep probe", x); return false; } }

        // op 13 id 1: drops an arm and the trip's name that a save which threw before EA's left in native. An older native only answers.
        static void SgDisarm() { try { CloudedIc.Carry(13, 1, 0); } catch (Exception) { } }

        // The player's save on a trip. LoadFileName is it at departure; in a vacation world it can be the plain world file (first visit),
        // then EA's travel data holds the home save's name (GameStates.sTravelData.mSaveName, set after the departure save). "" = not known.
        static void SgCopyLoaded(string kind)
        {
            int res = -1;
            try
            {
                string loaded = CloudedSaveGuardCore.TripSave(Sims3.Gameplay.GameStates.LoadFileName, null);
                if (loaded.Length == 0) return;   // never saved yet: nothing to copy
                if (CloudedIc.KeepFrom(loaded) == 1) res = CloudedIc.Carry(19, 0, 0);
            }
            catch (Exception x) { SgThrew(0, "copy of the loaded save", x); }
            string l = "save-guard: copy of the loaded save kind=" + kind + " result=" + res;
            ShortcutLog(l); DiagLine(l);
            if (res == -1) SgNotice(CloudedSaveGuardCore.kLoadedNotCopied);
        }

        static string SgTripSave()
        {
            string away = null;
            try
            {
                System.Reflection.FieldInfo f = typeof(Sims3.Gameplay.GameStates).GetField("sTravelData", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                object d = f == null ? null : f.GetValue(null);
                System.Reflection.FieldInfo n = d == null ? null : d.GetType().GetField("mSaveName");
                if (n != null) away = n.GetValue(d) as string;
            }
            catch (Exception x) { SgThrew(0, "trip save name", x); }
            return CloudedSaveGuardCore.TripSave(Sims3.Gameplay.GameStates.LoadFileName, away);
        }

        static string SgOp(string op)
        {
            if (op == "saveguard-off") sSgOff = true;
            else if (op == "saveguard-fail") sSgFailIn = true;
            else if (op == "saveguard-nopagein") sSgNoPageIn = true;
            else if (op == "saveguard-on") { sSgOff = sSgFailIn = sSgThrow = sSgNoPageIn = false; sSgHalf = sKoLot = 0; }
            else if (op == "saveguard-throw")
            {
                sSgThrow = true;
                string t = "save-guard: TEST MODE throw armed";
                DiagLine(t);
                return t;
            }
            else if (op.StartsWith("saveguard-half:") && ulong.TryParse(op.Substring(15).Replace("0x", ""), System.Globalization.NumberStyles.HexNumber, null, out sSgHalf) && sSgHalf != 0)
            {
                string h = "save-guard: half load armed lot=0x" + sSgHalf.ToString("X16");
                DiagLine(h);
                return h;
            }
            else if (op.StartsWith("saveguard-keepout:") && ulong.TryParse(op.Substring(18).Replace("0x", ""), System.Globalization.NumberStyles.HexNumber, null, out sKoLot) && sKoLot != 0)
            {
                string k = "save-guard: TEST MODE keepout armed lot=0x" + sKoLot.ToString("X16");
                DiagLine(k);
                return k;
            }
            else return "save-guard: unknown op " + op;
            string r = "save-guard: off=" + (sSgOff ? 1 : 0) + " fail=" + (sSgFailIn ? 1 : 0) + (sSgNoPageIn ? " nopagein=1" : "");
            DiagLine(r);
            return r;
        }
    }
}
// mutant: ["a lot that stays out refuses every save again", "return id != 0 && id != sSpiFlight", "return false && id != sSpiFlight"]
// mutant: ["a lot still loading is let go", "&& id != sSpiFlight &&", "&&"]
// mutant: ["a save refusal lets a trip go", "asked = trip ? sSgOutHeld : sSgOutAsked;", "asked = sSgOutAsked;"]
// mutant: ["a load in between keeps the permission", "SgOutForget(k.Id);   // in", "// in"]
// mutant: ["no copy possible still writes the out lot", "&& refusable && (armed != 1 || sSgNoRun || !SgStrictNative());", "&& refusable && false;"]
// mutant: ["later saves with a lot out are silent", "SgOutWarn(ou, earlier);", ";"]
// mutant: ["every later save copies again", "sSgOutKept[id] = m + name;", ""]
// mutant: ["an out lot's copy counts for every name", "sSgOutKept.TryGetValue(o, out m) && m.Contains(name)", "sSgOutKept.TryGetValue(o, out m)"]
// mutant: ["a lot no retry reached counts as asked", "(sSgTried.ContainsKey(id) || SgHold(id))", "true"]
// mutant: ["permissions kept over a world quit", "sSgOutHeld.Clear(); sSgOutKept.Clear(); sSgCopyTold.Clear(); sSgLateTold.Clear(); ", ""]
// mutant: ["a wait counts as a try", "if (failed || sCbFails.TryGetValue(id, out now) && now > was)", "if (true)"]
// mutant: ["a lot that only waits refuses for ever", "if (w.Count >= CloudedSaveGuardCore.kShortLoads) sSgTried[id] = true;", ""]
// mutant: ["a failed write says Saved", "if (r == 0 && kind != CloudedSaveGuardCore.kHold && CbLive()) SgOutWarn", "if (kind != CloudedSaveGuardCore.kHold && CbLive()) SgOutWarn"]
// mutant: ["a failed write after a copy says Saved", "if (w == 0) SgOutWarn(", "SgOutWarn("]
// mutant: ["an older native writes the out lot", "&& refusable && (armed != 1 || sSgNoRun || !SgStrictNative());", "&& refusable && (armed != 1 || sSgNoRun);"]
// mutant: ["a copy made late is logged as no copy", "how == CloudedSaveGuardCore.kOutCopiedLate ? \" (full copy first, of a file written without one)\" : ", ""]
// mutant: ["a failed write marks the name", "if (w == 0 && res != 1 && (!held", "if (res != 1 && (!held"]
// mutant: ["a copy that ran does not clear the displaced note", "if ((res == 1 || res == 2) && !now) sSgNoRun = false;", ""]
// mutant: ["a whole save keeps the mark", "&& here) sSgNoCopy.Remove(name);", "&& here) { }"]
// mutant: ["a damaged save clears the mark", "CbLive() && whole &&", "CbLive() &&"]
// mutant: ["a save after a reload clears the mark", "foreach (string k in new List<string>(sSgNoCopy.Keys)) sSgNoCopy[k] = false;", ""]
// mutant: ["a failed save clears the mark", "if (r == 0 && !travel && kind != CloudedSaveGuardCore.kHold && CbLive() && whole", "if (!travel && kind != CloudedSaveGuardCore.kHold && CbLive() && whole"]
// mutant: ["a displaced hook is not remembered", "sSgNoRun = true;   // armed", "sSgNoRun = false;   // armed"]
// mutant: ["a copy of a damaged file is called the old save", "bool late = res == 1 && sSgNoCopy.ContainsKey(name);", "bool late = false;"]
// mutant: ["the early copy of a damaged file is called the earlier one", "SgCopyDeferred(travel) == 1 && sSgNoCopy.ContainsKey(name);", "SgCopyDeferred(travel) == 1 && false;"]
// mutant: ["a short lot's copy of a damaged file is not named", "armed == 1 && sSgNoCopy.ContainsKey(name) ?", "false ?"]
// mutant: ["a short lot is written without a copy", "|| sh.Count > 0 ||", "||"]
// mutant: ["a scriptless lot is written without a copy", "|| ns.Count > t)", ")"]
// mutant: ["only out lots are promised a write without a copy", "(ouNew.Count > 0 || sh.Count", "(sh.Count"]

// mutant: ["no older page is said again for the lot", "!sSgNoOlderTold.ContainsKey(id) && ", ""]
// mutant: ["no older copy is said after a part load", "&& !sSgShort.Exists(o => o.Id == id && o.Older)", ""]