// Offline self-check of the Sim-blocked unload stub (mods/ts3fixes/src/UnloadDesimCore.cs + UnloadDesim.cs, docs/370 §42).
// Windows (.NET Framework csc).
//   node tools/selftest/unloaddesim/run.ts            rules + source shape
//   node tools/selftest/unloaddesim/run.ts --mutate   each mutation must FAIL (prints which survived)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(core: string, cloud: string, tag: string): boolean {
  const c = join(out, `unloaddesim-core${tag}.cs`), k = join(out, `unloaddesim-cloud${tag}.cs`), exe = join(out, `unloaddesim-test${tag}.exe`);
  writeFileSync(c, core); writeFileSync(k, cloud);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'UnloadDesimTest.cs'), c, k], { stdio: tag ? 'ignore' : 'inherit' });
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit' }); return true; } catch { return false; }
}

const core = readFileSync(join(SRC, 'UnloadDesimCore.cs'), 'utf8');
const cloud = readFileSync(join(SRC, 'CloudedCore.cs'), 'latin1');

// game side: pinned by text (the game DLLs are not loadable here)
const ud = readFileSync(join(SRC, 'UnloadDesim.cs'), 'utf8');
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'latin1');
const t4 = readFileSync(join(SRC, 'FarSimT4.cs'), 'utf8');
const ft = readFileSync(join(SRC, 'FarTake.cs'), 'utf8'), fp = readFileSync(join(SRC, 'FarSimPark.cs'), 'utf8'), inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1');
const ds = readFileSync(join(SRC, 'DesimSave.cs'), 'utf8');
const frb = readFileSync(join(SRC, 'FarSimRebuild.cs'), 'utf8').replace(/^\s*\/\/ mutant:.*$/gm, ''), fhs = readFileSync(join(SRC, 'FarHoldSims.cs'), 'utf8'), fpo = readFileSync(join(SRC, 'CloudedFrozenPageOut.cs'), 'latin1');
const dr = readFileSync(join(SRC, 'DesimReturn.cs'), 'utf8'), rcl = readFileSync(join(SRC, 'CloudedRecloud.cs'), 'latin1');
const shape: [string, boolean][] = [
  // docs/handoff/far-rebuild-1212.md
  ['rebuild: the three switches default off', ['kFarRebuildUnseen', 'kCloudedDesimWake', 'kCloudedDesimTied'].every(k => inst.includes(`public static bool ${k} = false;`))],
  ['rebuild: household, selected, unknown keep the caller\'s spot and never wait', frb.split('if (!FrbOn() || IsPlayerDesc(d)) return false;').length === 3],
  ['rebuild: an unseen spot by UfPosUnseen, a home that is out gives none', frb.includes('if (UfPosUnseen(p, kUfSimRadiusM)) return true;') && frb.includes('if (CbIndex(home.LotId) < 0)')],
  ['rebuild: the wait is bounded', frb.includes('if (!UD.RebuildWaits(FrbFind(d, own, ownFirst, out at), have ? us - w.Since : 0)) { sFrbWaits.Remove(d.SimDescriptionId); return false; }')],
  ['rebuild: the last save try does not look at the view', ds.includes('if (attempt != 1) at = home.EntryPoint();') && ds.includes('else if (!FrbAt(d, Vector3.Zero, false, "save", out at)) at = Service.GetPositionInRandomLot(home);')],
  ['rebuild: the return lists and the approach wake wait, nothing else', dr.includes('(FrbOn() ? !FrbWaits(d, home.EntryPoint(), true) : DrUnseen(home))') && ud.includes('e.Key.VirtualLotHome == null && FrbWaits(e.Key, e.Value.EntryPoint(), true)) continue;')
    && t4.includes('if (k == T4.KNear && budget > 0 && FrbWaits(d, at, live)) continue;')],
  ['rebuild: reset per world', ud.includes('DrReset(); FrbReset();') && frb.includes('sFrbWaits.Clear(); sFrbLines = 0; sTieLots.Clear(); Array.Clear(sTieN, 0, sTieN.Length);')],
  ['claim wake: scope, dead, odd, away through ClaimWakes before Instantiate', /if \(!UD\.ClaimWakes\(d\.CreatedSim != null, GameStates\.IsGameShuttingDown \|\| GameStates\.IsWorldShuttingDown, DrReturnable\(d\), home != null && UdAway\(d, home\)\)\) return;[\s\S]*?s = d\.Instantiate\(at\);/.test(frb)],
  ['claim wake: switch and claims asked first', frb.includes('static bool ClwAny() { return sDs.Count != 0 && ShortcutOn("clouddesimwake") && UdOn(); }') && frb.includes('if (!ClwHas(d)) return;')],
  ['claim wake: reached from the far hooks', t4.includes('if (sFt4.Count == 0 || !sFt4.Has(d.SimDescriptionId)) { ClwWake(d, kind); return; }') && t4.includes('(owner == d && ClwHas(d))') && fhs.includes('sFt4.Count != 0 || ClwAny(); }') && fhs.includes('(sFt4.Count != 0 || ClwAny())) Ft4DueNote(o);')],
  ['claim wake: elder back, scope first', frb.includes('if (!ShortcutOn("clouddesimwake") || IsPlayerDesc(d) || !d.Elder') && ds.includes('ClwElder(d);')],
  ['tied: switch first, no household or an error = tied', /static int UdTieWhy\(Sim s\)\s*\{\s*if \(!ShortcutOn\("clouddesimtied"\) \|\| !UdOn\(\)\) return 0;[\s\S]*?if \(d == null \|\| hh == null\) return UD\.kTieUnknown;\s*return UD\.TieWhy\(d\.IsPregnant, TieRomance\(d\), TieGuest\(s, d, hh\), TiePhone\(hh\)\);\s*\}\s*catch \(Exception\) \{ return UD\.kTieUnknown; \}/.test(frb)],
  ['tied: romance only with a household Sim', frb.includes('if (r.AreRomantic() && IsPlayerDesc(r.GetOtherSimDescription(d))) return true;')],
  ['tied: guest: on the way, same situation, invited', frb.includes('if (home != null && UdHeading(s, home)) return true;') && frb.includes('if (x.Lot == home) return true;') && frb.includes('if (his.Contains(x)) return true;') && frb.includes('party.InvitedGuests().Contains(d)) return true;')],
  ['tied: phone: calls, relation-panel calls, answers', frb.includes('if (ii is Phone.Call) return true;') && frb.includes('if (n.StartsWith("Call") || n.StartsWith("Answer")) return true;')],
  ['tied: keeps the lot, the walk, the route and the interaction', ud.includes('Contains(d.SimDescriptionId) || UdTied(s);') && ud.includes('if (alive && !player && UdTied(w.S)) player = true;')
    && /if \(UdTied\(x\.S\)\) return [\s\S]*?x\.S\.InteractionQueue\.CancelAllInteractions\(\)/.test(rcl) && /if \(UdTied\(u\)\) return [\s\S]*?u\.InteractionQueue\.CancelAllInteractions\(\)/.test(fpo)],
  ['tied: counted once per lot and reason', ud.includes('keep++; UdTieCount(s, lot, carriers);') && frb.includes('if (why == 0 || (had & (1 << why)) != 0) return;') && frb.includes('sTieN[why]++; FrbAdd(5);')],
  ['return: both switches default off', /public static bool kCloudedDesimReturn = false;/.test(inst) && /public static bool kCloudedHomesKeepOccupied = false;/.test(inst)],
  ['return: DrTick in UdTick only with the switch', /if \(DrOn\(\)\)\s*\{[^}]*DrTick\(\)/.test(ud)],
  ['return: scope by IsPlayerDesc, unreadable = scope', /UD\.RetDecide\(hasSim, IsPlayerDesc\(d\), clouded,/.test(dr) && /catch \(Exception\) \{ return UD\.kRsScope; \}/.test(dr)],
  ['return: one make per pass', /rate = !made && us >= due;/.test(dr) && /made = true;/.test(dr)],
  ['return: moved out = dropped', /if \(home == null\) return UD\.kRetDrop;/.test(dr)],
  ['return: away asked before the act', dr.indexOf('&& UdAway(d, home)) return UD.kRetAway;') > 0 && dr.indexOf('&& UdAway(d, home)) return UD.kRetAway;') < dr.indexOf('sDrPageAt = us +')],
  ['return: held in save, pause, travel, CAS, build, Edit Town', ['RcPaused()', 'sSaveBarrier', 'SaveInProgress()', 'GameStates.IsTravelling', 'GameStates.IsCasState', 'GameStates.IsBuildBuyLikeState', 'GameStates.IsEditTownState'].every(x => dr.slice(dr.indexOf('static bool DrHeld()'), dr.indexOf('static void DrTick()')).includes(x)) && dr.includes('|| DrHeld()) return;')],
  ['return: a lot already out removes nobody, before the hand-off', ud.indexOf('if (clouded && touch.Count > 0 && DrOn())') > 0 && ud.indexOf('if (clouded && touch.Count > 0 && DrOn())') < ud.indexOf('if (UdHandOff(s, lot, reason)) walk++;')],
  ['return: reset per world', /DsReset\(\); DrReset\(\);/.test(ud) && /sUdRsLater\.Clear\(\);/.test(ud)],
  ['keep: game-started jobs only, after RtNpcHold', /why = RtNpcHold\(lot\);[^\n]*\n\s*if \(why == null && KoOurs\(id\)\) why = KoHold\(lot\);/.test(rcl) && /KoOn\(\) && id != 0 && \(RtOurs\(id\) \|\| sCb2FeedLot == id \|\| sScRunning == id\)/.test(dr)],
  ['keep: only a claim pages a home in or holds it', dr.includes('UD.RetLoadsHome(KoOn(), sDs.ContainsKey(id))') && !dr.slice(dr.indexOf('static string KoHold(')).includes('sUdRsLater')],
  ['return: a directly saved NPC DvTick still holds is far-Sim\'s', /DrFar\(DsRec r\) \{ return sDvHold\.Contains\(r\.D\) \|\|/.test(dr)],
  ['return: every way we leave an NPC without a Sim is a claim', /DsClaim\(s\.SimDescription, s\);/.test(ds) && /if \(!sDs\.ContainsKey\(d\.SimDescriptionId\)\) DrNote\(d\);\s*sDs\[d\.SimDescriptionId\] = r;/.test(ds) && /if \(r == 2\) \{ DsClaim\(d, null\); UdReinstateLater/.test(t4)],
  ['keep: far-held and away residents do not hold a home', /DrReturnable\(r\.D\) && !DrFar\(r\) && !UdAway\(r\.D, lot\)/.test(dr)],
  ['save: a destroyed Sim not yet disposed is no Sim (rule and both tries)', (ds.match(/DsHasSim\(d\)/g) ?? []).length === 3 && !ds.includes('return d.CreatedSim != null;')],
  ['save: the disposal is waited for before the make', ds.indexOf('Simulator.Sleep(0)', ds.indexOf('static string DsBeforeSave')) < ds.indexOf('UD.SaveMake(') && ds.indexOf('Simulator.Sleep(0)', ds.indexOf('static string DsBeforeSave')) > 0],
  ['save: a fading Sim keeps its claim', ds.includes('d.CreatedSim == r.Old) return;')],
  ['switch gate unloaddesim + cloudedborn', /ShortcutOn\("unloaddesim"\) && ShortcutOn\("cloudedborn"\)/.test(ud)],
  ['household rule IsPlayerSim (unknown = household: null description)', /s == null \|\| s\.SimDescription == null \|\| IsPlayerSim\(s\)/.test(ud)],
  ['cancel before walk-off or fade', ud.indexOf('CancelAllInteractions()') >= 0 && ud.indexOf('CancelAllInteractions()') < ud.indexOf('Terrain.GoHere')],
  ['EA fade-and-destroy (FadeOut destroyObject)', /FadeOut\(false, true\)/.test(ud)],
  ['off-screen spot from EA', /Service\.GetPositionInRandomLot\(lot\)/.test(ud)],
  ['walkoff log line', /clouded-desim: walkoff sim=.*ms=.*result=/.test(ud)],
  ['lot log line', /clouded-desim: lot=0x.*sims=.*walkoff=.*refs=/.test(ud)],
  ['pagein-for log line', /clouded-desim: pagein-for sim=/.test(ud)],
  ['destination hooks', ['"Instantiate"', '"InstantiateOffScreen"', '"MakeSimGoHome"'].every(s => ud.includes(s))],
  ['page-in before EA body', /BeforeEnter\(lot, "instantiate"[^]{0,200}return InstOrig/.test(ud)],
  ['mark lifts with the switch', /if \(UdOn\(\)\) f\.DesimClear = CloudedCore\.kYes;/.test(born)],
  ['live scan calls UdLive', /UdLive\(lot, f, vac, r\)/.test(born)],
  ['walk-offs polled each frame', /UdTick\(\);/.test(born)],
  // §42.1 gap closures (2026-12-05)
  ['D2/D13 EA reset before the fade (DaycareSituation pattern), state kept first', /int st = UdKeepState\(s\);[^]{0,500}?s\.SetObjectToReset\(\);[^\n]*\n\s*s\.FadeOut\(false, true\);/.test(ud)],
  ['D2 bed owner released (EA RelinquishOwnership)', /b\.RelinquishOwnership\(s, s\.Household\)/.test(ud)],
  ['D13 inventory to family inventory and back', /fam\.TryToAdd\(o\)\) moved\.Add\(o\)/.test(ud) && /if \(s != null && !had && sUdStash\.Count > 0\) UdRestore\(s\);/.test(ud)],
  ['items: purgeable one stays in the family inventory, before any copy is dropped', (() => { const r = ud.slice(ud.indexOf('static void UdRestore(')), i = r.indexOf('if (!DvItemsOn() && !UnloadDesimCore.ItemBack(s.IsNPC, o is INonPurgeableFromNPCInventory)) continue;'); return i > 0 && i < r.indexOf('FindAllOfType') && i < r.indexOf('fam.TryToRemove(o)'); })()],
  ['items: past the cap still moved, only not noted', /if \(fam != null && inv != null\)\s*\{/.test(ud) && /if \(moved\.Count > 0 && UnloadDesimCore\.StashNoted\(sUdStash\.Count\)\) sUdStash\[/.test(ud)],
  ['items: one in use is moved too, not lost with the Sim', /if \(!inv\.TryToRemove\(o\)\) \{ inv\.RemoveByForce\(o\); if \(inv\.Contains\(o\)\) continue; \}/.test(ud)],
  ['items: a failed move never ends in the NPC purge', /else inv\.TryToAddTemporary\(o\);/.test(ud)],
  ['area held until the touched Sims are gone (fade alarm)', /refs \+= "desim in flight " \+ held; return false;/.test(ud) && /if \(w\.Fade\) \{ if \(alive\) continue;/.test(ud)],
  ['D7 odd Sims keep the area (carried, carriers, role, statue, genie, imaginary)', /s\.Parent != null \|\| carriers\.ContainsKey\(s\) \|\| d\.AssignedRole != null \|\| d\.IsGenie \|\| d\.IsImaginaryFriend/.test(ud) && /bool p = UdPlayer\(s\); player = UnloadDesimCore\.KeepScope\(p, onLot, heading, !p && \(onLot \|\| heading\) && UdOdd\(s, carriers\)\);/.test(ud)
    && /KeepScope\(bool player, bool onLot, bool heading, bool odd\) \{ return player \|\| \(\(onLot \|\| heading\) && odd\); \}/.test(core)],
  ['D7 babies and toddlers fade (no Go Here)', /if \(small \|\| TownieUnseen\(s, null\)\) \{ w\.Fade = true; UdFade\(s\);/.test(ud)],
  ['D4 base Instantiate(Vector3, ResourceKey, bool, bool) hooked, page-in by point', /typeof\(Vector3\), typeof\(ResourceKey\), typeof\(bool\), typeof\(bool\) \}, typeof\(UdDescHook\), "PosHook", "PosOrig"/.test(ud) && /BeforeEnter\(LotManager\.GetLotAtPoint\(position\)/.test(ud)],
  ['heading includes a target that is the lot itself', /t == lot \|\| t\.LotCurrent == lot/.test(ud)],
  // docs/385 far hand-off (unloaddesimfar)
  ['ClearArea hands off (never UdStart directly)', /if \(UdHandOff\(s, lot, reason\)\) walk\+\+;/.test(ud) && !/if \(UdStart\(s, lot\)\) walk\+\+;/.test(ud)],
  ['hand-off off = stub', /if \(!UhOn\(\)\) return UdStart\(s, lot\);/.test(ud)],
  ['stub-owned Sims never offered', /foreach \(UdWalk x in sUdWalks\) if \(x\.S == s\) return UdStart\(s, lot\);/.test(ud)],
  ['area waits on far confirm', /if \(!FarSurface\.UnloadConfirmed\(lot\.LotId, out far\)\) \{ refs \+= "far in flight " \+ far; return false; \}/.test(ud)],
  ['far takes polled and reset', /UhTick\(\);/.test(ud) && /UdReset\(\) \{ UhReset\(\);/.test(ud)],
  // docs/410 S1 gate truth: every far-first input in UD / FS-16 order, then FS-5, FS-14 (only with NRaas SP), surface, driver, stand-down
  ['gate: UhOn is the gate', /static bool UhOn\(\) \{ return UhGate\(\) == 0; \}/.test(ft)],
  ['gate: input order', (() => { const m = ft.match(/int g = ([^;]+);/); const g = m ? m[1] : '';
    const keys = ['"unloaddesimfar"', '"unloaddesim"', '"cloudedborn"', '"farsimt3"', '"farsimshadow"', '"farsimt4"', '"farhold"', '"farsimoneinst"', '"farsimnraas") || FsnSp() < 0', 'FxSurface(OnSimThread())', 'sFs == null', 'sFs.StoodDown'];
    let at = -1; return keys.every((k, i) => { const p = g.indexOf(k); const ok = p > at && g.includes('? ' + (i + 1)); at = p; return ok; }); })()],
  ['gate: names line up with the indexes', /\{ "open", "unloaddesimfar", "unloaddesim", "cloudedborn", "farsimt3", "farsimshadow off",\s*"farsimt4", "farhold", "farsimoneinst", "farsimnraas", "\[Far\] Surface", "far driver", "stood down" \}/.test(ft)],
  ['gate: read-back on change, capped, reset per world', /if \(g != sUhGateLast\)/.test(ft) && /sUhGateLines\+\+ < 20/.test(ft) && /sUhGateLast = -1; sUhGateLines = 0;/.test(ft) && / CbLogBoth\("clouded-desim: far gate "/.test(ft)],   // ShortcutLog alone never reaches ts3native.log
  ['harness: trip picks a venue that is open now', /if \(l\.IsCommunityLot && VisitCommunityLot\.SharedVisitVenueTests\(sTgSim, l, ref why\)\) return l;/.test(readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedTeleportGate.cs'), 'utf8'))],
  ['farcensus: wired, changes nothing', (() => { const b = ft.match(/static string UhCensus\(\)\r?\n([\s\S]*?)\r?\n        \}\r?\n/)?.[1] ?? ''; return b.includes('UD.CensusWhy(') && !/UhCount|Instantiate|Destroy\(|SetPosition|Ft4Wake|sFt4\.(Held|Wake|Refuse)/.test(b); })()],
  ['go-live log: at the rebuild, where the viewers are', /if \(r == 1\) Ft4GoLog\(d, kind\);/.test(t4)],
  ['gate: farstate names the gate and save keep', /" gate=" \+ sUhGateName\[g\] \+ " save-keep=" \+ ShortcutOn\("unloaddesimfarsave"\)/.test(ft)],
  // docs/410 S2 save keep
  ['save keep: only on the save / travel path with the switch on, clouding takes only', /sFt4\.Flush\(sFt4Ops, save, savePath && ShortcutOn\("unloaddesimfarsave"\) \? sUhNoPh : null\)/.test(t4)],
  ['save keep: save hook and travel pass the save path, frame switch-off does not', /static void Ft4Flush\(bool save\) \{ Ft4Flush\(save, save\); \}/.test(t4) && /Ft4Flush\(false, flush\);/.test(fp) && /if \(!on \|\| sFs == null\) \{ Ft4Flush\(false\); return; \}/.test(t4)],
  ['save keep: switch defaults on', /public static bool kUnloadDesimFarSave = true;/.test(inst)],
  ['take: scope Other only (unknown = household)', /bool other = d != null && !IsPlayerSim\(s\) && FxDescScope\(d\) == FarScope\.Other;/.test(ft)],
  ['take: EA reset then fade-and-destroy', /s\.SetObjectToReset\(\);[^\n]*\n\s*s\.FadeOut\(false, true\);/.test(ft)],
  ['take: inventory kept, vehicle off the Sim before dispose', /UdKeepState\(s\);/.test(ft) && /s\.SetReservedVehicle\(null\)/.test(ft)],
  ['take: T3 park dropped first', /Fp\.Parked\(id\)\) \{ Fp\.Drop\(id, FpOpsFor\(s\)\)/.test(ft)],
  ['held = FS-16 record with no placeholder', /sFt4Desc\[t\.Id\] = t\.D; sFt4Pos\[t\.Id\] = t\.At; sUhNoPh\[t\.Id\] = true;/.test(ft) && /sFt4\.Held\(t\.Id/.test(ft)],
  ['timeout = stub', /UdStart\(t\.S, t\.L\)/.test(ft)],
  ['key log lines', ['far-take sim=', 'far-held sim=', 'far-confirm lot=', 'far-cancel sim=', 'far-fallback sim='].every(x => ft.includes(x) || ud.includes(x))],
  ['FS-7 restore on a clouded lot pages in (must 0)', /UhRestoreCheck\(s\);/.test(fp)],
  ['take: near (inside R_far + gap) refused, both rule callers', /Ft4CareerOk\(d\), !TownieUnseen\(s, null\), !UhHoldStays\(s\)\);/.test(ft)
    && /UD\.HoldStays\(FsDistCm\(s\.Position\), UhWakeCm\(\), kFt4GapCm\)/.test(ft)],
  ['switch defaults on', /public static bool kUnloadDesimFar = true;/.test(inst)],
  // docs/370 §42.4 reinstate at load
  ['reinstate armed after the load snapshot via ArmOn (stub switch, save load, home world incl. travel return)', /CbLoadSnapTake\(\); \} catch \(Exception\) \{ \}[^\n]*\n\s*try \{ UdReinstateArm\(\); \}/.test(born) && /sUdRsPending = UnloadDesimCore\.ArmOn\(UdOn\(\), GameStates\.IsNewGame, GameUtils\.IsOnVacation\(\) \|\| GameUtils\.IsUniversityWorld\(\) \|\| GameUtils\.IsFutureWorld\(\)\)/.test(ud)],
  ['reinstate waits for world start + active household', /sUdRsPending && sCbWorldStarted && Household\.ActiveHousehold != null/.test(ud)],
  ['reinstate scope by IsPlayerDesc, clouded home by CbIndex', /Reinstate\(d == null \|\| d\.CreatedSim != null, IsPlayerDesc\(d\), CbIndex\(home\.LotId\) >= 0, UdAway\(d, home\)/.test(ud)],
  ['reinstate through EA resident-at-home path', /d\.VirtualLotHome != null \? d\.Instantiate\(home\) : d\.Instantiate\(FrbAt\(d, home\.EntryPoint\(\), true, "return", out at\) \? at : home\.EntryPoint\(\)\)/.test(ud)],
  ['reinstate log lines', /"desim: reinstate sim=" \+ d\.FullName \+ " lot=0x"/.test(ud) && /" why=load"/.test(ud) && /"desim: reinstate count made="/.test(ud)],
  ['reinstate reset per world (pending + retry list)', /sUdRsPending = false; sUdRsRetry\.Clear\(\); \}/.test(ud)],
  ['retry bounded by AfterTry, re-decided, only after the pass', /int next = UnloadDesimCore\.AfterTry\(s != null, tries\);\s*if \(next == UnloadDesimCore\.kRtRetry\) sUdRsRetry\.Add/.test(ud) && /if \(UdRsDecide\(e\.Key, e\.Value\) != UnloadDesimCore\.kRsYes\)/.test(ud) && /UdRsMake\(e\.Key, e\.Value, 2\)/.test(ud) && /sUdRsRetry\.Count > 0 && !sUdRsPending/.test(ud)],
  ['save make: in SbRun before the barrier, both removal sites noted', /noSim = DsBeforeSave\(travel, kind\)/.test(readFileSync(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8')) && /DsNote\(s\);/.test(ud) && /DsNote\(s\);/.test(ft)],
  ['retry count line', /"desim: reinstate retry made="/.test(ud)],
  // docs/410 S3/S4/S6
  ['S3: take + T4 wake use WakeCm (clouding radius for no-placeholder holds)', /UD\.WakeCm\(true, ShortcutOn\("unloaddesimfarwake"\), sFs\.C\.FarRadiusCm, kUhCldCm\)/.test(ft) && /UnloadDesimCore\.WakeCm\(sUhNoPh\.ContainsKey\(id\), cld, sFs\.C\.FarRadiusCm, kUhCldCm\)/.test(t4)],
  ['S4: visitor held at home via HoldAtHome', /UD\.HoldAtHome\(ShortcutOn\("unloaddesimfarblock"\), home != null \? home\.LotId : 0, from\)\) \{ t\.At = home\.EntryPoint\(\)/.test(ft)],
  ['S6: reinstate holds clouded-home residents far, scope first', /r == UnloadDesimCore\.kRsClouded && UdRsHoldFar\(d, home\)/.test(ud) && /d\.CreatedSim != null \|\| IsPlayerDesc\(d\)\) return false;/.test(ft)],
  ['S6 switches: farfirst OFF, farsim/t3/t4/oneinst follow it', /public static bool kFarFirst = false;/.test(inst) && /case "farsim": case "farsimt3": case "farsimt4": case "farsimoneinst": return ShortcutOn\("farfirst"\);/.test(readFileSync(join(SRC, 'Fixes.cs'), 'latin1'))],
];
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log(`FAIL source shape: ${n}`); bad++; }

if (process.argv.includes('--mutate')) {
  const muts: [string, string, string, 'core' | 'cloud'][] = [
    ['return: far claim taken', 'return !far && !listed &&', 'return !listed &&', 'core'],
    ['return: listed twice', 'return !far && !listed &&', 'return !far &&', 'core'],
    ['return: no try limit', '&& tries < kRetMaxTries && returnable', '&& returnable', 'core'],
    ['return: try off by one', 'tries < kRetMaxTries && returnable', 'tries <= kRetMaxTries && returnable', 'core'],
    ['return: not returnable listed', 'tries < kRetMaxTries && returnable', 'tries < kRetMaxTries', 'core'],
    ['return: household made', 'Reinstate(hasSim, player, false, false, dead, odd)', 'Reinstate(hasSim, false, false, false, dead, odd)', 'core'],
    ['return: already remade', 'Reinstate(hasSim, player, false, false, dead, odd)', 'Reinstate(false, player, false, false, dead, odd)', 'core'],
    ['return: dead / odd page a home in', 'return r == kRsYes && homeClouded ?', 'return homeClouded ?', 'core'],
    ['return: scope dropped from the step', 'if (rs != kRsYes && rs != kRsClouded) return kRetDrop;', '', 'core'],
    ['return: home being clouded', 'if (busy) return kRetBusy;', '', 'core'],
    ['return: page-in not finished', 'if (!ready) return kRetBusy;', '', 'core'],
    ['return: rate', 'if (!rate) return kRetRate;', '', 'core'],
    ['return: made in view', 'return unseen ? kRetMake : kRetSeen;', 'return kRetMake;', 'core'],
    ['return: page-in with keep off', 'return keep && pageOk ?', 'return pageOk ?', 'core'],
    ['return: page-in for a Sim vanilla has not either', 'return keep && claim;', 'return keep;', 'core'],
    ['return: page-in, keep not asked', 'return keep && claim;', 'return claim;', 'core'],
    ['return: page-in gap', 'return keep && pageOk ?', 'return keep ?', 'core'],
    ['save: second group skipped', 'if (!ids.Contains(id)) ids.Add(id);', ';', 'core'],
    ['save: household made', 'return Reinstate(hasSim, player, false, away', 'return Reinstate(hasSim, false, false, away', 'core'],
    ['save: one try', 't <= kSaveTries && !ok', 't <= 1 && !ok', 'core'],
    ['save: both lists twice', 'if (!ids.Contains(id)) ids.Add(id);', 'ids.Add(id);', 'core'],
    ['save: no read-back', 'if (rule(id) == kRsYes) n.Left++;', ';', 'core'],
    ['save: written with one Sim-less', 'return left && !travel;', 'return false;', 'core'],
    ['save: travel refused', 'return left && !travel;', 'return left;', 'core'],
    ['save: resume household', 'return ours && !player && !seen', 'return ours && !seen', 'core'],
    ['save: resume seen', 'return ours && !player && !seen', 'return ours && !player', 'core'],
    ['save: resume home in', '(wasFar || homeOut)', 'true', 'core'],
    ['save: later mid page-in', 'return live && !pipeline && !checking;', 'return live && !checking;', 'core'],
    ['save: later mid checks', 'return live && !pipeline && !checking;', 'return live && !pipeline;', 'core'],
    ['save: later native off', 'return live && !pipeline', 'return !pipeline', 'core'],
    ['recover: stub off refuses', 'if (!stubOn || hasSim || player) return false;', 'if (hasSim || player) return false;', 'core'],
    ['recover: Sim present refuses', 'if (!stubOn || hasSim || player) return false;', 'if (!stubOn || player) return false;', 'core'],
    ['recover: household refused', 'if (!stubOn || hasSim || player) return false;', 'if (!stubOn || hasSim) return false;', 'core'],
    ['recover: far-held ignored', 'return homeClouded || farHeld;', 'return homeClouded;', 'core'],
    ['recover: clouded ignored', 'return homeClouded || farHeld;', 'return farHeld;', 'core'],
    ['homeforce: scope ignored', 'if (player) return kHfScope;', '', 'core'],
    ['homeforce: out home recloud', 'if (homeOut) return kHfOut;', '', 'core'],
    ['homeforce: retried forever', 'if (tried) return kHfTried;', '', 'core'],
    ['homeforce: no home', 'if (!hasHome) return kHfNoHome;', '', 'core'],
    ['household kept', 'if (player || !scopeKnown) return kKeep;', 'if (player) return kKeep;', 'core'],
    ['unknown scope = household', 'if (player || !scopeKnown) return kKeep;', 'if (!scopeKnown && player) return kKeep;', 'core'],
    ['seen walks off (no wait/destroy in view)', 'return seen ? kWalkOff : kDestroy;', 'return kDestroy;', 'core'],
    ['destination page-in', 'if (heading && clouded) return kPageIn;', '', 'core'],
    ['ceiling', 'if (walkFailed || elapsedMs >= kCeilingMs) return kDoneFade;', 'if (walkFailed) return kDoneFade;', 'core'],
    ['page-in holds lot', 'if (a == kKeep || a == kPageIn) return false;', 'if (a == kKeep) return false;', 'core'],
    ['far: scope first', 'if (!scopeOther) return kRefScope;', '', 'core'],
    ['reinstate: scope first', 'if (player) return kRsScope;', '', 'core'],
    ['reinstate: clouded home stays', 'if (homeClouded) return kRsClouded;', '', 'core'],
    ['reinstate: has-sim first', 'if (hasSim) return kRsHasSim;', '', 'core'],
    ['reinstate: away', 'if (away) return kRsAway;', '', 'core'],
    ['reinstate: dead', 'if (dead) return kRsDead;', '', 'core'],
    ['reinstate: odd', 'if (odd) return kRsOdd;', '', 'core'],
    ['reinstate: name bounds', 'r >= 0 && r < sRs.Length ? sRs[r]', 'r >= 0 ? sRs[r]', 'core'],
    ['arm: new game', 'return stubOn && !newGame && !awayWorld;', 'return stubOn && !awayWorld;', 'core'],
    ['arm: away world', 'return stubOn && !newGame && !awayWorld;', 'return stubOn && !newGame;', 'core'],
    ['arm: stub switch', 'return stubOn && !newGame && !awayWorld;', 'return !newGame && !awayWorld;', 'core'],
    ['retry: bounded', 'return tries < kRsMaxTries ? kRtRetry : kRtGiveUp;', 'return kRtRetry;', 'core'],
    ['retry: off by one', 'return tries < kRsMaxTries ? kRtRetry : kRtGiveUp;', 'return tries <= kRsMaxTries ? kRtRetry : kRtGiveUp;', 'core'],
    ['retry: made is done', 'if (made) return kRtDone;', '', 'core'],
    ['retry tail', 'next == kRtRetry ? " failed (retry next frame)"', 'next == kRtGiveUp ? " failed (retry next frame)"', 'core'],
    ['give-up tail', 'next == kRtGiveUp ? " failed (after retry)" : ""', 'next == kRtGiveUp ? "" : ""', 'core'],
    ['items: purged', '{ return !npc || nonPurgeable; }', '{ return true; }', 'core'],
    ['items: never back', '{ return !npc || nonPurgeable; }', '{ return nonPurgeable; }', 'core'],
    ['items: no cap', 'return noted < kStashMax;', 'return true;', 'core'],
    ['items: cap off by one', 'return noted < kStashMax;', 'return noted <= kStashMax;', 'core'],
    ['far: never both', 'if (stubOwns) return kRefBoth;', '', 'core'],
    ['far: seen goes to stub', 'if (seen) return kRefSeen;', '', 'core'],
    ['far: near goes to stub (1208n loop)', 'if (near) return kRefSeen;', '', 'core'],
    ['far: hold gap', 'return distCm > farCm + gapCm;', 'return distCm > farCm;', 'core'],
    ['far: hold boundary', 'return distCm > farCm + gapCm;', 'return distCm >= farCm + gapCm;', 'core'],
    ['far: take window', 'return simMin >= kTakeWindowMin ? kPendStub : kPendWait;', 'return kPendWait;', 'core'],
    ['S3: wake radius needs no-placeholder', 'return noPh && cloudRule ? cldCm : farCm;', 'return cloudRule ? cldCm : farCm;', 'core'],
    ['S3: wake radius needs switch', 'return noPh && cloudRule ? cldCm : farCm;', 'return noPh ? cldCm : farCm;', 'core'],
    ['S4: switch', 'return on && homeId != 0 && homeId != lotId;', 'return homeId != 0 && homeId != lotId;', 'core'],
    ['S4: homeless', 'return on && homeId != 0 && homeId != lotId;', 'return on && homeId != lotId;', 'core'],
    ['S4: same lot', 'return on && homeId != 0 && homeId != lotId;', 'return on && homeId != 0;', 'core'],
    ['npc lift: gate', 'return on && gateOpen && f != null', 'return on && f != null', 'core'],
    ['npc lift: switch', 'return on && gateOpen && f != null', 'return gateOpen && f != null', 'core'],
    ['npc lift: household known', 'f.HouseholdKnown == Y && ', '', 'core'],
    ['npc lift: household home', 'f.HouseholdHome == N', 'f.HouseholdHome != Y', 'core'],
    ['npc lift: household property', '&& f.HouseholdProperty == N', '', 'core'],
    ['npc lift: active lot', '&& f.ActiveLot == N', '', 'core'],
    ['npc lift: sims on', '&& f.SimsOn == N', '', 'core'],
    ['npc lift: sim refers', '&& f.SimRefers == N;', ';', 'core'],
    ['npc lift: residential', 'f.Residential == Y && ', '', 'core'],
    ['npc lift: occupied', 'f.Occupied == Y && ', '', 'core'],
    ['hold at load: home out', 'return homeOut && rsIfLoaded == kRsYes', 'return rsIfLoaded == kRsYes', 'core'],
    ['hold at load: reinstate answer', 'return homeOut && rsIfLoaded == kRsYes', 'return homeOut', 'core'],
    ['hold at load: switch', '&& on && gateOpen && ageCareerOk;', '&& gateOpen && ageCareerOk;', 'core'],
    ['hold at load: gate', '&& on && gateOpen && ageCareerOk;', '&& on && ageCareerOk;', 'core'],
    ['hold at load: age/career', '&& on && gateOpen && ageCareerOk;', '&& on && gateOpen;', 'core'],
    ['lift gated by DesimClear', 'if (f.DesimClear == kYes && UnloadDesimCore.Lifts(rule[i])) continue;   // docs', 'if (UnloadDesimCore.Lifts(rule[i])) continue;   // docs', 'cloud'],
  ];
  let survived = 0;
  muts.forEach(([n, a, b, where], i) => {
    const c2 = where === 'core' ? core.replace(a, b) : core, k2 = where === 'cloud' ? cloud.replace(a, b) : cloud;
    if (c2 === core && k2 === cloud) { console.log(`FAIL mutation anchor missing: ${n}`); survived++; return; }
    const ok = run(c2, k2, `-m${i}`);
    console.log(`${ok ? 'SURVIVED' : 'killed'} mutation: ${n}`);
    if (ok) survived++;
  });
  process.exit(survived ? 1 : 0);
}

if (!run(core, cloud, '') || bad) process.exit(1);
console.log(`unloaddesim source shape ok (${shape.length} checks)`);
