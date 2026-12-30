// Offline self-check of the rules that clear a lost NPC from the save (mods/ts3fixes/src/ClearNpcCore.cs). Windows (.NET Framework csc).
//   node tools/selftest/clearnpc/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), out = join(ROOT, 'build', 'selftest'), exe = join(out, 'clearnpc-test.exe');
mkdirSync(out, { recursive: true });
execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'ClearNpcTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ClearNpcCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'StashBook.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit', timeout: 300000 });
// the wiring
// LF whatever the checkout: two mutants span lines
const lf = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8').replace(/\r\n/g, '\n');
// the checks over the sources, `over` = a mutated file
const shapes = (over: Record<string, string> = {}): [string, boolean][] => {
const src = (f: string) => over[f] ?? lf(f);
const sb = src('CloudedSaveBarrier.cs'), ps = src('PetStock.cs'), ds = src('DesimSave.cs'), cn = src('ClearNpc.cs'), hr = src('HeldRefs.cs'), ph = src('PlayedHouseholds.cs');
// a destroyed save task passes up (too deep in the household save to run offline)
for (const [name, re] of [
  ['switched-to save step', /DsHhClaim\(r, act\) == UD\.kHhEnd[^\n]*\r?\n\s*catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \}/],
  ['switched-to repair', /DsRepair\(r\.D, at, haveAt\)\) && DsHhClaim[^\n]*\r?\n\s*\}\r?\n\s*catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \}/],
  ['repair steps', /ClearNpcCore\.ThrewFn threw = ClearNpcCore\.Rethrowing\(/],
  ['save pass wait', /SaveSleep\(0\); \} catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \} catch \(Exception\) \{ break; \}/],
] as [string, RegExp][]) if (!re.test(ds)) throw new Error('clearnpc: a destroyed save task is swallowed: ' + name);
const repair = ds.slice(ds.indexOf('static bool DsRepair('), ds.indexOf('static void DsCareer('));
// every text is there exactly once, each after the one before
const inOrder = (t: string, ...parts: string[]) => parts.every((p, i) => t.split(p).length === 2 && (i === 0 || t.indexOf(p) > t.indexOf(parts[i - 1])));
const between = (t: string, a: string) => t.slice(t.indexOf(a));
const link = ds.slice(ds.indexOf('static uint DsWriteLinked('), ds.indexOf('static Lot DsHome('));
return [
  ['refuse once: every lost Sim, repair on, a game save, the name proven; written behind GoRun', inOrder(between(ds, 'static string DsBeforeSave('), 'if (!travel && kind == CloudedSaveGuardCore.kGame && ShortcutOn("repairlostsim"))', 'foreach (ulong id in hhLost) if (!lost.Contains(id)) lost.Add(id);', 'sCn.Keep(lost);', 'if (!hhThrew && sCn.Broken == null && lost.Count > 0 && (sCn.AllCovered(lost) || CnSureNow()))', 'if (sCn.AllWarned(lost) && !SaveRun.Cur.sSgNewName) { sCnGo = true; sCnCopy = false; sCnLostNow = lost; }', 'else if (sHhbGame) { sCnWarn = lost; sCnCopy = true; }', 'if (names.Length == 0 || travel || sCnGo) HeldSaveEnd();')],
  ['every save starts without going on', ds.includes('sCnGo = false; sCnGoRes = 0; sCnWarn = null;') && sb.includes('? "?" : null; sCnCopy = sCnGo = false; sCnWarn = null;')],
  ['warned only after the player was told of a standing copy', ds.split('sCn.Warn(').length === 2 && inOrder(between(ds, 'static void DsTold('), 'sLsFault.Told();', 'sLsWarned[id] = true;', 'if (sCnWarn != null && sCnAsk) sCn.Warn(sCnWarn);') && inOrder(between(sb, 'static bool SbNewName('), 'SaveRun.Cur.sSgSimOut = SbWho(names);', 'DsTold();') && lf('CloudedSeparateSave.cs').includes('SgNotice(run.sSgSimOut != null && !second.sSgWarned ? run.sSgSimOut')],
  ['going on is not refused and runs through GoRun', sb.includes('else if (!SbNameFree(kind)) { warn = noSim; copy = go = false; }') && sb.includes('if (go) ea = delegate { int res = 0; try { return sCn.GoRun(sCnLostNow, sCnName, CnCarry(), delegate { return linked(); }, out res); } finally { sCnGoRes = res; } };')],
  ['no copy on the go-on write: a new name, the old save stays', sb.includes('else if (sCnGoRes == -1) { carried = 0; SbNewName(kind, noSim); }')],
  ['test faults inert until armed, ended by any other op', ds.includes('static bool sRpNoRepair, sRpNoCopy;') && ds.includes('if (!sRpNoCopy) return CloudedIc.Carry;') && ds.includes('sRpTest = sRpNoRepair = sRpNoCopy = false;')],
  ['every write, the copy too, puts a watched link back first, then logs a Sim left without one', sb.includes('SaveBarrierCore.Write ea = delegate { return DsWriteLinked(raw); };') && link.split('DsWatchTick(').length === 2 && inOrder(link, 'try { DsWatchTick(false); } catch', 'uint r = write();', 'try { foreach (SimDescription d in sDsWatch.Keys) if (d.CreatedSim == null)', 'return r;')],
  ['a waiting repair refuses; no wait on a travel save or with no old save', between(ds, 'static void DsNoCopy(').slice(0, between(ds, 'static void DsNoCopy(').indexOf('const int kDsRe')).includes('bool wait = sHhbGame && !cannot && !(sCn.CopyIs(sCnName) && !sCn.HasCopy);') && /sCn\.CopyThere\(sCnName, CloudedIc\.Carry\)\)\)\)\s*\{\s*DsNoCopy\(d\);\s*return false;/.test(repair)],
  ['every save starts with nobody waiting, and a waiting repair asks for the copy', inOrder(between(ds, 'static string DsBeforeSave('), 'sRpNames = ""; sRpWait.Clear();', 'CnOn()) sCnCopy = CnPlan(', 'if (sRpWait.Count > 0 && CnSureNow()) sCnCopy = true;')],
  ['a body kept incomplete for want of the copy refuses this save and the next, and is never removed',
    ds.includes('if (miss != null && !strict && ShortcutOn("repairlostsim") && DsHasSim(d)) sDsShort[d] = d.CreatedSim;') && inOrder(between(ds, 'static void DsShortSave(').slice(0, between(ds, 'static void DsShortSave(').indexOf('static void DsNoCopy(')), 'int r = DsShortRepair(d);', 'if (r == ClearNpcCore.kShDone) { sDsShort.Remove(d); continue; }', 'if (r == ClearNpcCore.kShWait) DsNoCopy(d);', 'DsAddName(ref names, d);') && ds.split('sDsShort.Remove(').length === 3
    && inOrder(between(ds, 'static string DsBeforeSave('), 'DsShortSave(ref names);', 'if (sRpWait.Count > 0 && CnSureNow()) sCnCopy = true;', 'return names.Length == 0 ? null : names;')],
  ['a gone or replaced short body is forgotten before the repair', inOrder(between(ds, 'static void DsShortSave('), 'ClearNpcCore.ShortStale(delegate { return DsShortLeft(d); }, e.Value == null,', 'int r = DsShortRepair(d);') && inOrder(between(ds, 'static int DsShortRepair('), 'DsDropBody(d);', 'sDsShort[d] = null;')],
  ['a short body that can never get a copy does not refuse', inOrder(between(ds, 'static void DsShortSave('), 'ClearNpcCore.ShortWrites(sHhbGame, CnFileThere(),', 'ClearNpcCore.AsItIsText(DsName(d))', 'if (r == ClearNpcCore.kShWait) DsNoCopy(d);', 'sDsShortRefused.Add(d.SimDescriptionId);')],
  ['beds go with the drop and come back with the new body', inOrder(between(ds, 'static int DsShortRepair('), 'DsBedsOff(s);', 'DsDropBody(d);') && ds.includes('DsBedsBack(d);') && src('UnloadDesim.cs').includes('if (beds && s.LotHome != null)')],
  ['a short body still refused is warned once, then written behind the copy', inOrder(between(ds, 'static string DsBeforeSave('), 'foreach (ulong id in sDsShortRefused) if (!lost.Contains(id)) lost.Add(id);', 'sCn.Keep(lost);', 'if (sCn.AllWarned(lost) && !SaveRun.Cur.sSgNewName) { sCnGo = true;') && ds.includes('sDsShortRefused.Add(d.SimDescriptionId);') && ds.includes('sDsShortRefused.Add(e.Key.SimDescriptionId);')],
  ['a short body is rebuilt only behind copy, free and kept items and car', inOrder(between(ds, 'static int DsShortRepair(').slice(0, between(ds, 'static int DsShortRepair(').indexOf('static void DsNoCopy(')), 'ClearNpcCore.ShortRepair(', 'sCn.CopyThere(sCnName, CloudedIc.Carry)', 'ClearNpcCore.Holds(delegate { return s.Posture is Sims3.Gameplay.ActorSystems.SimCarryingObjectPosture; }', 'selected = PlumbBob.SelectedActor == s;', 'UdKeepState(s, false);', 'UdCarOff(s, true);', 'if (ClearNpcCore.Holds(delegate { return s.GetReservedVehicle() != null; }, "car", threw)) left.Add("their car");', 'if (DirectSaveCore.ItemStash(', 'if (left.Count == 0) return !selected || DsDeselect(d);', 'sDsShortLeft +=', 'sUdStash.Back(', 'DsDropBody(d);', 'sDsBuilds.Late = true;', 'return DsRepair(d, at, haveAt);', 'if (sDsReselect == d) DsReselect(d);', 'DsWishesBack(d);')],
  ['one-Sim household: the stored household answers while nobody is selected, the pick is checked, wishes go back', /sDsDeselected = DsActive\(\);\s*sDsReselect = d;\s*PlumbBob\.ForceSelectActor\(null\);/.test(ds) && inOrder(between(ds, 'static bool DsSelect('), 'PlumbBob.ForceSelectActor(s); return PlumbBob.SelectedActor == s;', 'bool ok = DsHasSim(d) && DsSelect(d.CreatedSim);', 'sDsDeselected.Sims', 'if (ok) { sDsDeselected = null;') && ds.includes('UD.SaveScope(DsActive() == null,') && src('PlayerSims.cs').includes('act = DsActive();') && (ds.match(/d\.Instantiate\(at(, k)?, sDsDeselected == null\)/g) || []).length === 3 && ds.includes('d.DnPExportData = new DnPExportData(d); sDsWishes') && ds.includes('s.SetUpDnPManagerFromExport(); sDsWishes.Remove')],
  ['a switched-to member is reset only inside its judged build', /"switched-to", door, delegate[^\n]*\n\s*string l = "desimsave: switched-to/.test(ds)],
  ['a dropped body keeps its far career record', /DsBuilt\(d\);\s*if \(sDsStrict\.Holds\(d\)\) return;/.test(src('FarCareer.cs')) && ds.includes('FcOnCreation(d);   // DsBuilt') && ds.includes('FcBodyDropped(d); }')],
  ['a strict build holds claim, items and car', ds.includes('if (sDsStrict.Holds(d)) return;') && ds.includes('if (!sDsStrict.Strict(d, strict, delegate') && src('UnloadDesim.cs').includes(' && !sDsStrict.Holds(this)) UdRestore(s);') && src('UnloadDesim.cs').includes(' && !sDsStrict.Holds(this)) UdCarBack(')],
  ['a pet is never borrowed, a healthy one is untouched, a save only queues', inOrder(between(ds, 'static ClearNpcCore.RePart DsOutfitPart('), 'if (d.IsPet)', 'if (reads) return false;', 'if (sDsInSave) { DsPetQueue(d); return false; }', 'w.Made = DsPetStock(d, out w.Note);', 'else if (w.Made == null)', 'if (!w.NoDonor) w.Made = DsBorrow(d, out w.Note);', 'w.NoDonor = w.Made == null;', 'if (w.Made == null) w.Made = DsHumanStock(d, out w.Note);')],
  ['no pet outfit is made without the copy', ds.split('DsPetStock(').length === 2 && ps.split('DsPetStock(').length === 2 && between(ds, 'static bool DsRecreate(').includes('return sHhbGame && CnSureNow() && sCn.CopyThere(sCnName, CloudedIc.Carry); }, parts,')],
  ['a CC part refuses a pet look, a preset keeps the pet species, age and gender', ps.includes('delegate(int s, DsLook l) { return DsPetClean(l); },') && ps.includes('static bool DsCc(ResourceKey k) { return DownloadContent.IsCustomContent(new ResourceKey(k.InstanceId, k.TypeId, PetStockCore.BaseGroup(k.GroupId))); }') && ps.includes('if (DsCc(p.Key) ||') && inOrder(between(ps, 'static DsLook DsPetPreset('), 'OutfitUtils.SetOutfit(b, preset, d, false);', 'b.Species = d.Species; b.Age = d.Age; b.Gender = d.Gender;')],
  ['the queued pet is built one a frame, never in a save, never a gone one, and forgotten on a new world', ds.includes('if (running && !sSaveBarrier && !SaveInProgress()) try { DsPetTick(); }') && inOrder(between(ps, 'static void DsPetTick('), 'SimDescription d = sDsPetWait[0];', 'bool gone = DsShortGone(d), has = !gone && DsHasSim(d);', 'if (gone || has)', 'if (!DsRepair(', 'sDsPetWait.Remove(d);') && between(ds, 'static void DsReset()').slice(0, 500).includes('DsPetReset();') && between(ps, 'static void DsPetReset()').includes('sDsPetWait.Clear();')],
  ['a pet with a far record is built and handed back', inOrder(between(ps, 'static void DsPetTick('), 'if (!DsRepair(d, Vector3.Zero, false))', 'bool far = sFt4Desc.ContainsKey(d.SimDescriptionId);', 'if (!far) return;', 'DsHandBack(r);') && !between(ps, 'static void DsPetTick(').includes('DsShortLeft(')],
  ['a copied pet outfit keeps the pet species, age and gender, a parent gives only its breed', between(ps, 'static DsLook DsPetCopy(').includes('b.Species = d.Species; b.Age = d.Age; b.Gender = d.Gender;') && !ps.includes(' p.GetOutfit(')],
  ['only unreadable outfits are replaced', between(ds, 'static ClearNpcCore.RePart DsOutfitPart(').includes('DsMend(reads ? null : w.Was[0] as OutfitCategoryMap, made)') && between(ds, 'static ClearNpcCore.RePart DsOutfitPart(').includes('DsMend(reads ? null : w.Was[1] as OutfitCategoryMap, null)')],
  ['no CC is borrowed', between(ds, 'static List<KeyValuePair<OutfitCategories, ResourceKey>> DsBorrow(').includes('return DsPetClean(new DsLook { Made = made });')],
  ['a donor is checked before it is built from', inOrder(between(ds, 'static List<KeyValuePair<OutfitCategories, ResourceKey>> DsBorrow('), '!DsPetClean(DsOne(cat, o.Key))', 'OutfitUtils.SetOutfit(b, o, d, false);')],
  ['stock Sim clothes take no CC, no yielding maker and no random EA part', inOrder(between(ps, 'static List<KeyValuePair<OutfitCategories, ResourceKey>> DsHumanStock('), 'return DsPetClean(l);', 'DsCc(((CASPart)p.Item).Key)', 'OutfitUtils.AddMissingParts(b, cat, false, d, false);   // false = ') && !/Genetics\.|MakeRandom|RandomizeSim/.test(between(ps, 'static List<KeyValuePair<OutfitCategories, ResourceKey>> DsHumanStock(').replace(/\/\/.*/g, ''))],
  ['the player is told what a rebuild changed', between(ds, 'static bool DsRecreate(').includes('if (say != null) SgNotice(say);')],
  ['a body is dropped only after the safety copy', ds.includes('|| sHhbGame && CnSureNow() && sCn.CopyThere(sCnName, CloudedIc.Carry)), threw = false;')],
  ['a household body: two tries, then the repair', ds.includes('if (!DsMake(d, 1) && !DsMake(d, 2, out at, out haveAt)) DsRepair(d, at, haveAt); }')],
  ['a switched-to member: repaired only behind the switch and only when a make is due', inOrder(ds, 'if (ShortcutOn("repairlostsim")) lost.RemoveAll(', 'if (DsHhClaim(r, act) != UD.kHhMake) return false;', 'return (DsMake(r.D, 2, out at, out haveAt) || DsRepair(r.D, at, haveAt)) && DsHhClaim(r, act) == UD.kHhNone;')],
  ['the save name is read for the repair too', sb.includes('if (CnOn() || HhbOn() || ShortcutOn("repairlostsim")) sCnAttempt++;') && cn.includes('sCnAsked = info.ID ?? "";')],
  ['a destroy that throws still drops the link', repair.includes('finally { d.CreatedSim = cut ? null : before; }')],
  ['repairlostsim is ON by default, tunable XML too', src('Instantiator.cs').includes('kRepairLostSim = true;') && readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8').includes('<kRepairLostSim value="True" />')],
  ['a new Sim that EA destroys again stays our claim', ds.includes('if (had == null || DsHasSim(d) || sDs.ContainsKey(d.SimDescriptionId)) return;') && between(ds, 'static bool DsBuild(', 'static void DsWatchTick(').includes('DsKeep(d, had);')],
  ['the return keeps it too', inOrder(src('DesimReturn.cs'), 'DsRec had = DsRecOf(id);', 'sim = UdRsInstantiate(d, home);', 'DsKeep(d, had);', 'if (sim == null || DsDoomed(d)) return DrFail(')],
  ['the creation hook keeps it for every Instantiate, a throw too', inOrder(between(src('UnloadDesim.cs'), 'public Sim PosHook(', 'public Sim PosOrig('), 'int claim = DsHold(', 'try { s = PosOrig(', 'DsBuilt(', 'finally { sDsMaking--; DsRelease((SimDescription)(object)this, claim); }') && inOrder(between(ds, 'static void DsRelease(', 'static void DsReset('), 'had.Key != d.SimDescriptionId', 'DsKeep(d, had.Value);')],
  ['a destroyed new Sim gets no items or car and keeps its fail count', inOrder(between(src('UnloadDesim.cs'), 'public Sim PosHook(', 'public Sim PosOrig(').split('// Released v0.3.6 body')[0], 'sDsMaking++;', 'if (s != null && !DsHasSim((SimDescription)(object)this)) had = true;', 'sCn.Good(', 'if (s != null && !had) DvGrant(', 'UdRestore(s);', 'UdCarBack(')],
  ['no success is told from inside an Instantiate', ds.includes('if (d != null && sDsMaking == 0 && !DsFades(d)) sCn.Good(d.SimDescriptionId);')],
  ['the refuse line names the save', cn.includes('" save=" + (sCnName ?? "?")')],
  ['test: the lost Sim stays lost on the return path', src('UnloadDesim.cs').includes('if (sRpNoRepair && d.SimDescriptionId == sRpTestId) return null;')],
  ['the switch is in the take row', src('FarTake.cs').includes('repairlostsim')],
  ['only a save of the player, not its rewrite, and only with the switch', ds.includes('if (!travel && kind == CloudedSaveGuardCore.kGame && !sCarryRedo && CnOn()) sCnCopy = CnPlan(')],
  ['every save starts without a copy', ds.indexOf('sCnCopy = sCnAsk = sCnOver = false;') > ds.indexOf('static string DsBeforeSave(') && ds.indexOf('sCnCopy = sCnAsk = sCnOver = false;') < ds.indexOf('CnPlan(')],
  ['a check that threw copies nothing', sb.includes('noSim = DsCheckThrew("DsBeforeSave", x, false) ? "?" : null; sCnCopy = sCnGo = false;')],
  ['copy step after the guards, never SgKeepWrite', /if \(copy\) write = delegate \{ asked = true; if \(!CbLive\(\)\) return 11; RsSaveCheck\(\); SgWriteJudge\(travel, kind, notSettled\); return CnCopy\(ea\); \};/.test(sb)],
  ['the refusal is not written again', /if \(copy\)\s*\{\s*carried = 0;/.test(sb) && sb.indexOf('carried = 0;   //') > sb.indexOf('carried = sCarry.Count;')],
  ['scope: household, selected, unknown', cn.includes('DsScope(d) || PlayerDescRead(d) || (sel != null && sel.SimDescription == d) ? CN.kPlayer : CN.kNpc')],
  ['after a broken clear every save EA can refuse is refused', ds.includes('if (sCn.Broken != null && !(travel || sSgMove || kind == CloudedSaveGuardCore.kHold)) return "?";')],
  ['a reset goes on up: the three threw lambdas rethrow', ds.split('ClearNpcCore.ThrewFn threw = ClearNpcCore.Rethrowing(').length === 4],
  ['a reset keeps the claim: DsKeep in a finally', ds.includes('finally { DsKeep(d, had); }')],
  ['a reset in a build goes on up', ds.includes('if (strict) { DsDropBody(d); FcBodyDropped(d); }')],
  ['a reset passes DsMake', /catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \}\s*catch \(Exception x\) \{ ShortcutLog\("desimsave: make threw /.test(ds)],
  ['a reset passes DsShortSave', /catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \}\s*catch \(Exception x\) \{ names = "\?"; sDsShortRefused/.test(ds)],
  ['no kill found: no clear', cn.includes('sCn.Plan(CnKill() != null && !ShortcutOn("repairlostsim"), true,') && cn.includes('CnKill() == null ? (CN.Step)null')],
  ['the kill only inside the checked clear', cn.split('CnKillOne(').length === 3 && cn.split('CnKill()(').length === 2],
  ['every kill goes through the check of all', cn.split('sCn.Clear(').length === 2 && cn.indexOf('CN.ClearAll(lost,') > 0 && cn.indexOf('CN.ClearAll(lost,') < cn.indexOf('sCn.Clear(')],
  ['cleared before the names are joined', ds.indexOf('CnPlan(hh') < ds.indexOf('foreach (ulong id in n.Lost) if (!hhLost.Contains(id)) DsAddName(')],
  ['a make counts only with its lot in, read right before EA\'s call', ds.includes('real = CnReal(d, at); return DsTestFails(d) ? null : d.Instantiate(at); }') && ds.includes('sCn.Tried(d.SimDescriptionId, ClearNpcCore.kMakeFailed, real);')],
  ['a failed make: body, other build, home and spot are read', /try \{ return CN\.RealMake\(d\.CreatedSim != null, sFi\.Building\(d\.SimDescriptionId\), CnHomeIn\(d\), CbOut\(LotManager\.GetLotAtPoint\(at\)\)\); \}\s*catch \(Exception\) \{ return false; \}/.test(cn)],
  ['a failed read is real only with its lot in, no body and no other build, a throw is not', /static bool CnRealRead\(SimDescription d\)\s*\{\s*try \{ return d\.CreatedSim == null && !sFi\.Building\(d\.SimDescriptionId\) && CnHomeIn\(d\) == null; \}\s*catch \(Exception\) \{ return false; \}/.test(cn) && cn.includes('sCn.Tried(id, w, CnRealRead(d));') && cn.split('sCn.Tried(').length === 2],
  ['who stays behind: every other member, as EA counts them', /if \(m != d\) rest\.Add\(new CN\.Member\(m\.IsPet, m\.TeenOrAbove, !m\.IsDead \|\| m\.IsPlayableGhost, sCnLost\.Contains\(m\.SimDescriptionId\)\)\);\s*return CN\.Abandons\(h\.LotHome == null, h\.IsPetHousehold, rest\);/.test(cn)],
  ['a lot that is out comes in, then the try is made again', ds.includes('if (!DsMake(d, attempt, out at, out haveAt) && !(CnPageIn(d) && DsMake(d, attempt, out at, out haveAt))')],
  ['every save counts its own tries', ds.indexOf('sCn.Begin();') > ds.indexOf('static string DsBeforeSave(') && ds.indexOf('sCn.Begin();') < ds.indexOf('UD.SaveMake(')],
  ['the check never pages in', cn.split('CbFirst(').length === 2 && /static bool CnPageIn\([^]*?CbFirst\(/.test(cn) && cn.includes('string no = CnHomeIn(d) ?? CN.Needed(sHeldScanned, sHeldNeeded.ContainsKey(d.SimDescriptionId));')],
  ['the scan counts as complete only at its end, with every field found', /sHeldNeeded\.Clear\(\);\s*sHeldScanned = false;/.test(hr) && /\}\s*sHeldScanned = sPregDad != null && sPregCheckDad != null && Household\.sHouseholdList != null && sOwnerOwner != null && sOwnerThief != null;[^\n]*\n\s*\}\s*catch/.test(hr)],
  ['as many tries as the save makes', /kSaveTries = 3;/.test(src('UnloadDesimCore.cs')) && /kTries = 3;/.test(src('ClearNpcCore.cs'))],
  ['over the cap: noted', /sCn\.Note\(sCnAttempt, lost, why\);\s*sCnOver = sCn\.Over && !ShortcutOn\("repairlostsim"\);/.test(cn)],
  ['the number is that of the names: household and NPC, each once, before any clear', ds.includes('sCnNamed = hhLost.Count + n.Lost.FindAll(delegate(ulong id) { return !hhLost.Contains(id); }).Count;') && ds.indexOf('sCnNamed = ') < ds.indexOf('CnPlan(hh')],
  ['a copy-only save that was written tells the player', /if \(copy\)\s*\{\s*carried = 0;[^\n]*\n\s*if \(r == 0\) SgNotice\(ClearNpcCore\.WroteText\(noSim\)\);[^\n]*\n\s*if \(r != 0 && asked\) SbNewName\(kind, noSim\);/.test(sb)],
  ['edit town blocks the clear', /static string CnBlock\(SimDescription d\)\s*\{[^\n]*\n(\s*\/\/[^\n]*\n)?\s*if \(GameStates\.IsEditTownState\) return "edit town";/.test(cn)],
  ['a relationship without the other Sim blocks the clear', /foreach \(Relationship rel in Relationship\.GetRelationships\(d\)\)\s*if \(rel != null && rel\.GetOtherSimDescription\(d\) == null\) return "relationship without a Sim";/.test(cn)],
  ['the copy is asked for before a clear, and before a household reset', cn.includes('sCn.Recheck(sCn.Plan(CnKill() != null && !ShortcutOn("repairlostsim"), true,') && ds.includes('(sCn.CoveredStill(id, CloudedIc.Carry) || CnSureNow() && sCn.CopyIs(sCnName) && sCn.Recheck(ClearNpcCore.kClear, CloudedIc.Carry) == ClearNpcCore.kClear); };')],
  ['the repair only after the normal tries, behind its switch', ds.split('DsRepair(').length === 6 && inOrder(ds.slice(ds.indexOf('UD.SaveTry make = delegate')), '!(CnPageIn(d) && DsMake(', '&& !(attempt == 2 && DsRepair(d, at, haveAt))) return false;') && ds.includes('if (!ShortcutOn("repairlostsim")) return false;')],
  ['a destroyed body is cleaned up through its proxy before the build', inOrder(repair, 'cut = true;', 'before.Proxy.Dispose(); else before.Dispose();', 'd.CreatedSim = null;', 'return d.Instantiate(at, sDsDeselected == null);', 'return d.Instantiate(at, k, sDsDeselected == null);')],
  ['every build of a save goes through DsBuild, only the tick makes one itself', (ds.match(/\.Instantiate\(/g) ?? []).length === 7 && (ds.match(/DsBuild\(d, [^\n]*\.Instantiate\(/g) ?? []).length === 5 && /return DsBuild\(d, "recreate", at, delegate\s*\{[^}]*?made = d\.Instantiate\(at, sDsDeselected == null\); \}/.test(ds)],
  ['no sleep where it aborts the game', ds.split('SaveSleep(0)').length === 4 && ds.includes('if (CanYield()) SaveSleep(0);') && ds.includes('if (!CanYield()) break; SaveSleep(0);') && ds.includes('if (!CanYield()) return false; SaveSleep(0);')],
  ['a watched link is put back right before the write, and before the take-back reads it', sb.includes('DsWatchTick(false); ms = ') && inOrder(ds, 'static void DsResumeTick()', 'if (running) DsWatchTick(', 'else if (sDsWatch.Count > 0) return;', 'if (sDsResume.Count == 0')],
  ['paused: the watch does not relink', ds.includes('bool running = GameStates.IsLiveState && Sims3.Gameplay.Gameflow.CurrentGameSpeed != Sims3.SimIFace.Gameflow.GameSpeed.Pause;')],
  ['a second body ends the watch', inOrder(ds, 'if (now != null && now != s && !s.HasBeenDestroyed && Sims3.SimIFace.Objects.IsValid(s.ObjectId))', '"desimsave: second body sim="', 'DsRelink(e.Key, s);')],
  ['never linked to a Sim of another description', ds.includes('s.HasBeenDestroyed || s.SimDescription != d ||')],
  ['an older native: no wait, told once', inOrder(ds, 'bool cannot = sHhbGame && sCn.CannotConfirm(sCnName, CloudedIc.Carry);', 'if (cannot && !sRpOldTold) { sRpOldTold = true; SgNotice(', 'bool wait = sHhbGame && !cannot && ')],
  ['a late throw is logged and counted apart, with the switch on or off', inOrder(ds, 'if (late != null && DsHasSim(d)) DsLateThrow(d, late, others, what);', 'return miss == null;') && ds.includes('sDsLateThrows++;') && ds.includes('x.StackTrace') && src('FarReproChecks.cs').includes('" late-throws=" + sDsLateThrows')],
  ['household and roster are separate reasons', ds.includes('"inventory", "household", "roster", "skills"')],
  ['the watch size is reported', src('FarReproChecks.cs').includes('" watched=" + sDsWatch.Count')],
  ['every save starts with no failed build; a flush that left some counts as one', inOrder(ds.slice(ds.indexOf('static string DsBeforeSave(')), 'sDsBuilds.Late = false;', 'sFt4.Errors++; sDsBuilds.Late = true;', 'if (placeholders > 0) sDsBuilds.Late = true;', 'DsHouseholdSave(true, ref names)')],
  ['its description is never taken from it, and an undo never links it again', !ds.includes('mSimDescription') && repair.includes('d.CreatedSim = cut ? null : before;')],
  ['a name that throws never stops a save step', ds.split('.FullName').length === 2],
  ['no throw of the repair is swallowed without a line', !repair.includes('catch (Exception) {')],
  ['a repair spot is never on a clouded lot', ds.includes('if (lot == null || CbOut(lot)) return false;') && /what \+= " spot";\s*\}\s*if \(CbOut\(LotManager\.GetLotAtPoint\(at\)\)\) \{[^\n]*return false; \}/.test(repair) && inOrder(repair, 'if (!haveAt)', 'if (CbOut(LotManager.GetLotAtPoint(at)))', 'before.Proxy.Dispose()')],
  ['the whole repair, its spot too, runs with our yields off', inOrder(repair, 'sNoYield++;', 'if (!haveAt)', 'finally { sNoYield--; }')],
  ['every Sim but a never-played NPC waits for a confirmed copy, then only one with no working body is touched', inOrder(repair, 'if (!ShortcutOn("repairlostsim")) return false;', 'ClearNpcCore.NeedsCopy(', '&& !(sHhbGame && (sCn.CoveredStill(d.SimDescriptionId, CloudedIc.Carry) || CnSureNow() && sCn.CopyThere(sCnName, CloudedIc.Carry))))', 'if (!ClearNpcCore.NoBody(delegate { return DsHasSim(d); }, threw)) return false;', 'ClearNpcCore.Repair(')],
  ['the save stamp: another clock must get a no, and an unsent line counts as a yes', ph.includes('bool other = !now || !DiagLine("played: sealis " + (SimClock.CurrentTicks + 1)) || DiagSend(6, 0);') && ph.includes('ClearNpcCore.Stamped(now, other)')],
  ['a travel world is told apart from a new town', ph.includes('ClearNpcCore.Complete(mark, GameStates.IsNewGame, GameStates.IsTravelling, ')],
  ['a body just built is judged, the miss acted on only with repairlostsim, and dropped with its FailureObject', inOrder(ds, 'bool fresh = d.CreatedSim == null, strict = fresh && ShortcutOn("repairlostsim") && (', 'List<FailureObject> fails = strict ? DsFailures() : null;', 'back = build();', 'string others, miss = fresh ? DsMissing(d, back, threw, out others) : (others = null);', 'return miss == null;', 'delegate { DsCount(kDsReDrop); DsDropBody(d); DsDropFailure(fails, at); FcBodyDropped(d); }, delegate { DsAccept(d); })) return false;', 'made = d.CreatedSim;')],
  ['only our FailureObject is destroyed', ds.includes('if (ClearNpcCore.OurFailure(had.Contains(f), (f.Position - at).Length(), f.mErrorText)) f.Destroy();')],
  ['on', src('Instantiator.cs').includes('public static bool kClearLostNpc = true;')],
];
};
// every one of these has to break a check above
const mutants: [string, string, string, string][] = [
  ['a repair without a copy goes on', 'DesimSave.cs', 'DsNoCopy(d);\n                return false;', 'DsNoCopy(d);'],
  ['the recreate builds outside DsBuild', 'DesimSave.cs', 'return DsBuild(d, "recreate", at, delegate', 'return DsRaw(delegate'],
  ['a short body is not remembered', 'DesimSave.cs', 'sDsShort[d] = d.CreatedSim;', ';'],
  ['a stale short body is rebuilt', 'DesimSave.cs', '{ sDsShort.Remove(d); ShortcutLog', '{ ShortcutLog'],
  ['a short body does not refuse', 'DesimSave.cs', 'DsShortSave(ref names);', ''],
  ['a short body is forgotten after one save', 'DesimSave.cs', 'if (r == ClearNpcCore.kShWait) DsNoCopy(d);', 'if (r == ClearNpcCore.kShWait) { sDsShort.Remove(d); DsNoCopy(d); }'],
  ['car not checked before the drop', 'DesimSave.cs', 'if (ClearNpcCore.Holds(delegate { return s.GetReservedVehicle() != null; }, "car", threw)) left.Add("their car");', ''],
  ['beds released before the body is certain to go', 'DesimSave.cs', 'UdKeepState(s, false);', 'UdKeepState(s);'],
  ['beds not given back', 'DesimSave.cs', 'DsBedsBack(d);\n            HeldBackTick();', 'HeldBackTick();'],
  ['the selected Sim is not selected again', 'DesimSave.cs', 'if (sDsReselect == d) DsReselect(d);', ''],
  ['a switched-to member is reset after its build', 'DesimSave.cs', 'string l = "desimsave: switched-to', 'd.CreatedSim.SetObjectToReset(); string l = "desimsave: switched-to'],
  ['hand-back on a body not judged', 'FarCareer.cs', 'if (sDsStrict.Holds(d)) return;', ''],
  ['the claim ends inside a strict build', 'DesimSave.cs', 'if (sDsStrict.Holds(d)) return;', ''],
  ['items restored onto a body not judged', 'UnloadDesim.cs', ' && !sDsStrict.Holds(this)) UdRestore(s);', ') UdRestore(s);'],
  ['car given to a body not judged', 'UnloadDesim.cs', ' && !sDsStrict.Holds(this)) UdCarBack(', ') UdCarBack('],
  ['a household body dropped without a copy', 'DesimSave.cs', '|| sHhbGame && CnSureNow() && sCn.CopyThere(sCnName, CloudedIc.Carry)), threw = false;', '|| true), threw = false;'],
  ['an incomplete body is accepted', 'DesimSave.cs', 'return miss == null;', 'return true;'],
  ['any FailureObject is destroyed', 'DesimSave.cs', 'if (ClearNpcCore.OurFailure(had.Contains(f), (f.Position - at).Length(), f.mErrorText)) f.Destroy();', 'f.Destroy();'],
  ['barrier writes without the put-back', 'CloudedSaveBarrier.cs', 'return DsWriteLinked(raw);', 'return raw();'],
  ['put-back after the write', 'DesimSave.cs', 'uint r = write();', 'uint r = write(); DsWatchTick(false);'],
  ['goes on although who is lost is unknown', 'DesimSave.cs', 'if (!hhThrew && ', 'if ('],
  ['lost household Sim not counted', 'DesimSave.cs', 'if (!lost.Contains(id)) lost.Add(id);', ';'],
  ['a short body refused for ever', 'DesimSave.cs', 'foreach (ulong id in sDsShortRefused) if (!lost.Contains(id)) lost.Add(id);', ''],
  ['two copies in one go-on', 'DesimSave.cs', 'sCnGo = true; sCnCopy = false;', 'sCnGo = true;'],
  ['covered household repair waits again', 'DesimSave.cs', '(sCn.CoveredStill(d.SimDescriptionId, CloudedIc.Carry) || ', '('],
  ['covered household reset waits again', 'DesimSave.cs', '(sCn.CoveredStill(id, CloudedIc.Carry) || ', '('],
  ['never refused first', 'DesimSave.cs', 'if (sCn.AllWarned(lost) && !SaveRun.Cur.sSgNewName) {', 'if (true) {'],
  ['warned without a copy', 'DesimSave.cs', 'if (sCnWarn != null && sCnAsk)', 'if (sCnWarn != null)'],
  ['going on is refused', 'CloudedSaveBarrier.cs', 'else if (!SbNameFree(kind)) { warn = noSim; copy = go = false; }', 'else if (false) { }'],
  ['written without GoRun', 'CloudedSaveBarrier.cs', 'if (go) ea = delegate', 'if (false) ea = delegate'],
  ['claim dropped for a destroyed build', 'DesimSave.cs', 'DsKeep(d, had);', ''],
  ['claim dropped for a destroyed return', 'DesimReturn.cs', 'DsKeep(d, had);', ''],
  ['items and car handed to a destroyed Sim', 'UnloadDesim.cs', 'DsHasSim((SimDescription)(object)this)) had = true;', 'DsHasSim((SimDescription)(object)this)) { }'],
  ['fail count wiped inside the creation', 'DesimSave.cs', 'sDsMaking == 0 && ', ''],
  ['claim dropped by the creation hook', 'UnloadDesim.cs', 'DsRelease((SimDescription)(object)this, claim);', ''],
  ['a kept claim over a Sim with a body', 'DesimSave.cs', 'had == null || DsHasSim(d) ||', 'had == null ||'],
  ['a doomed return counts as made', 'DesimReturn.cs', 'sim == null || DsDoomed(d)', 'sim == null'],
  ['no save name in the line', 'ClearNpc.cs', ' + " save=" + (sCnName ?? "?")', ''],
  ['failed copy silent', 'CloudedSaveBarrier.cs', 'else if (sCnGoRes == -1)', 'else if (false)'],
  ['go-on kept over a thrown check', 'CloudedSaveBarrier.cs', 'sCnCopy = sCnGo = false;', 'sCnCopy = false;'],
  ['no put-back', 'DesimSave.cs', 'try { DsWatchTick(false); } catch', 'try { } catch'],
  ['lost link not logged', 'DesimSave.cs', 'sDsWatch.Keys) if (d.CreatedSim == null)', 'sDsWatch.Keys) if (false)'],
  ['repair without a copy', 'DesimSave.cs', '&& !(sHhbGame && (sCn.CoveredStill(d.SimDescriptionId, CloudedIc.Carry) || CnSureNow() && sCn.CopyThere(sCnName, CloudedIc.Carry))))', '&& false)'],
  ['waits on a travel save', 'DesimSave.cs', 'bool wait = sHhbGame && ', 'bool wait = '],
  ['waits on a native that cannot say', 'DesimSave.cs', 'bool wait = sHhbGame && !cannot && ', 'bool wait = sHhbGame && '],
  ['old native told at every save', 'DesimSave.cs', 'sRpOldTold = true; SgNotice(', 'SgNotice('],
  ['watch relinks while paused', 'DesimSave.cs', 'if (running) DsWatchTick(', 'DsWatchTick('],
  ['second body ignored', 'DesimSave.cs', 'if (now != null && now != s && ', 'if (false && '],
  ['linked to another description', 'DesimSave.cs', 's.SimDescription != d || ', ''],
  ['late throw not logged', 'DesimSave.cs', 'DsLateThrow(d, late, others, what);', ';'],
  ['late throw not counted', 'DesimSave.cs', 'sDsLateThrows++;', ''],
  ['watch size not reported', 'FarReproChecks.cs', '+ " watched=" + sDsWatch.Count', ''],
  ['waiting list kept over saves', 'DesimSave.cs', 'sRpNames = ""; sRpWait.Clear();', ''],
  ['copy never asked', 'DesimSave.cs', 'if (sRpWait.Count > 0 && CnSureNow()) sCnCopy = true;', ''],
  ['no repair for the household', 'DesimSave.cs', 'out at, out haveAt)) DsRepair(d, at, haveAt); }', 'out at, out haveAt)) { } }'],
  ['switched-to repair without the switch', 'DesimSave.cs', 'if (ShortcutOn("repairlostsim")) lost.RemoveAll(', 'lost.RemoveAll('],
  ['switched-to repair of anyone', 'DesimSave.cs', 'if (DsHhClaim(r, act) != UD.kHhMake) return false;', ''],
  ['no save name', 'CloudedSaveBarrier.cs', ' || ShortcutOn("repairlostsim")) sCnAttempt++', ') sCnAttempt++'],
  ['a broken Sim is removed', 'ClearNpc.cs', 'CnKill() != null && !ShortcutOn("repairlostsim")', 'CnKill() != null'],
  ['a pet borrows a resident', 'DesimSave.cs', 'if (d.IsPet)', 'if (false)'],
  ['a save builds a pet', 'DesimSave.cs', 'if (sDsInSave) { DsPetQueue(d); return false; }', ''],
  ['a CC part is taken', 'PetStock.cs', 'DsCc(p.Key) || l.Source', 'l.Source'],
  ['a gone pet is built', 'PetStock.cs', 'if (gone || has)', 'if (has)'],
  ['the pet queue outlives the world', 'DesimSave.cs', 'DsPetReset(); ', ''],
  ['repair before the page-in retry', 'DesimSave.cs', '&& !(attempt == 2 && DsRepair(d, at, haveAt))) return false;', ') return false;'],
  ['repair spot on a clouded lot', 'DesimSave.cs', 'if (lot == null || CbOut(lot)) return false;', 'if (lot == null) return false;'],
  ['disposed body linked again', 'DesimSave.cs', 'finally { d.CreatedSim = cut ? null : before; }', 'finally { d.CreatedSim = before; }'],
  ['switch not in the take row', 'FarTake.cs', 'repairlostsim', 'x'],
  ['a name that can throw', 'DesimSave.cs', 'static void DsAddName(ref string names, SimDescription d) { names += (names.Length > 0 ? ", " : "") + DsName(d); }', 'static void DsAddName(ref string names, SimDescription d) { names += d.FullName; }'],
];
const shape = shapes();
const bad = shape.filter(([, ok]) => !ok);
for (const [n] of bad) console.log('FAIL source shape: ' + n);
console.log(`clearnpc source shape: ${shape.length - bad.length}/${shape.length}`);
let killed = 0;
for (const [n, f, a, b] of mutants) {
  const t = lf(f);
  if (t.includes(a) && shapes({ [f]: t.replaceAll(a, b) }).some(([, ok]) => !ok)) killed++; else console.log('FAIL mutant lives: ' + n);
}
console.log(`clearnpc wiring mutations killed ${killed}/${mutants.length}`);
if (bad.length || killed < mutants.length) process.exit(1);

// bugfix/managed-save-review-1229: game-side rethrows and resets, checked in the source (these files do not compile offline)
{
  const { readFileSync } = await import('node:fs');
  const want: [string, RegExp][] = [
    ['DesimSave', /SaveSleep\(0\); \} catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \} catch \(Exception x\)/],
    ['DesimSave', /SaveSleep\(0\); \} catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \} catch \(Exception\) \{ break; \}/],
    ['DesimSave', /return true; \}\s+catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \}/],
    ['DesimSave', /if \(x is Sims3\.SimIFace\.ResetException\) return false;/],
    ['DesimSave', /sDsDeselected = null; sDsReselect = null; return; \}/],
    ['CloudedSaveBarrier', /catch \(Sims3\.SimIFace\.ResetException\) \{ try \{ DsThrowCleanup\(\);.*SaveThaw\(\); \} throw; \}/],
    ['CloudedSaveBarrier', /SbReset\(\) \{[^\n]*sFsDeferred = false;/],
    ['CloudedRecloud', /SaveSleep\(0\); \} catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \}/],
    ['CloudedRecloud', /RcSaveWait\(ins\); \} catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \}/],
    ['CloudedSaveGuard', /ResetException\) \{ throw; \}\s+catch \(Exception x\) \{ failed = true;/],
    ['CloudedTravelHold', /ResetException\) \{ throw; \}\s+catch \(Exception x\) \{ ThLog\("attempt threw/],
  ];
  for (const [file, re] of want) {
    const src = readFileSync(new URL(`../../../mods/ts3fixes/src/${file}.cs`, import.meta.url), 'utf8');
    if (!re.test(src)) { console.log(`FAIL save-review source check ${file} ${re}`); process.exitCode = 1; }
  }
}
