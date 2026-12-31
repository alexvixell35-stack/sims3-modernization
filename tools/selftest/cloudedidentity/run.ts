// Offline self-check of clouded stable ids and the central reattach list (mods/ts3fixes/src/CloudedIdentityCore.cs, docs/370 §65).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedidentity/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { spawn } from 'node:child_process';
import { mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
{   // on-proof line (docs/handoff/proof-lines-1231.md): it must stay in the gated branch
  const { readFileSync: rd } = await import('node:fs');
  const src = rd(new URL('../../../mods/ts3fixes/src/CloudedBorn.cs', import.meta.url), 'utf8');
  if (!/if \(fpMark != null && fpNow != null && sFpProof < 5\) CbDiag\("clouded-identity: kCloudedBornIdentity/.test(src)) { console.log('FAIL proof line missing or ungated in CloudedBorn.cs'); process.exit(1); }
}

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
// Own folder per process and own files per mutant, as keepkinds: 71 csc runs over one just-run exe failed now and then (a held exe = CS0016).
const out = join(ROOT, 'build', 'selftest', `cloudedidentity-${process.pid}`);
mkdirSync(out, { recursive: true });
process.on('exit', () => { try { rmSync(out, { recursive: true, force: true }); } catch { /* a scanner still holds a file: build/ is ignored */ } });
// The mutants run in SHARDS child processes (69 s of the 75 s limit in one process).
const SHARDS = 4;
const shard = process.argv.find(a => a.startsWith('--shard='))?.slice(8).split('/').map(Number);   // child: [index, count]
const test = join(import.meta.dirname, 'CloudedIdentityTest.cs'), coreFile = join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedIdentityCore.cs');
const exe = join(out, 'cloudedidentity-test.exe');
const recloudCore = join(ROOT, 'mods', 'ts3fixes', 'src', 'RecloudCore.cs');   // docs/389 S3: the walk's Leaf / Fields rules
if (!shard) {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, coreFile, recloudCore], { stdio: 'inherit' });
  execFileSync(exe, [], { stdio: 'inherit' });
}

// glue shape (game DLLs not loadable here)
const src = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8').replace(/\r\n/g, '\n'); // a CRLF checkout: pins span lines
const glue = src('CloudedIdentity.cs'), born = src('CloudedBorn.cs'), hb = src('CloudedHouseboats.cs'), inst = src('Instantiator.cs'), bu = src('CloudedBornUrn.cs');
const need: [string, string, string][] = [
  [inst, 'public static bool kCloudedStableIds = true;', 'switch default on'],
  [glue, 'Instantiator.kCloudedStableIds', 'switch gate'],
  [glue, 'if (!CiOn()) return null;', 'off: page-out unchanged'],
  [glue, 'if (IsPlayerDesc(d)) return "household or unknown Sim works here";', 'household / selected / unknown never released'],
  [glue, 'if (d.CreatedSim != null) return "a live Sim works here";', 'live Sim never released'],
  [glue, 'ulong site = CloudedIdentityCore.CareerSite(lot.LotId, CiLotId(o), o.ObjectId.Value, CiLotId(px), px == null ? 0 : px.ObjectId.Value);', 'hidden combo piece matched by its combo building (§220.1)'],
  [glue, 'return new Career[] { cm.Occupation as Career, cm.School, cm.RetiredCareer as Career, cm.GraduatedSchool };', 'every career link scanned (§220.1)'],
  [glue, 'foreach (Career c in CiJobs(d.CareerManager))', 'release and reattach scan the same careers'],
  [src('CloudedProxy.cs'), 'bool piece = px != null && px != owner && px.LotCurrent != null;', 'careers compare keys a hidden piece by its combo building (§220.1)'],
  [glue, 'foreach (RabbitHole p in combo.ContainedRabbitholes.Keys)', 'reattach finds the piece through its combo building'],
  [glue, 'foreach (Career c in careers) sCiCareerLoc.SetValue(c, null);', 'release after the plan passed (all or nothing)'],
  [born, 'CiMark(lot.LotId, st.Ids);', 'ids recorded at the mark'],
  [glue, 'else if (when == "op" && CiOpChurn(id, want, ids, classes, d)) sCiEqual++;', 'only the harness op tolerates live play; page-in and round trip stay exact'],
  [glue, 'else if (when == "op" && CiEpExempt(id, want, ids)) sCiEqual++;', 'ep-venue exempt only in the harness op'],
  [born, 'if (targets != null && why == "ep venue placement") CiEpTargets(targets, types, GameStates.IsNewGame, sEpAlwaysMissing);', 'ep-venue targets from B4 placement only'],
  [born, 'TpWorldQuit(); CiEpReset();', 'ep-venue targets dropped at world quit (no stale targets on the next load)'],
  [glue, 'sCiVehBase = -1; CiEpReset(); }', 'ep-venue targets dropped at the mark too'],
  [glue, 'CloudedIdentityCore.EpVenueNewGame(sCiEpNew, Sims3.Gameplay.GameStates.IsNewGame)', 'ep-venue new game = the B4 flag (EA clears IsNewGame before the op)'],
  [glue, 'sCiEpSubs, sCiEpAlways, CloudedIdentityCore.AllGone(want, ids))) return false;', 'ep-venue same-type rebuild needs every id gone'],
  [born, 'if (CloudedCore.EpMarkKeep(epKeep, lot.LotId)) { epKept++;', 'new-game B4 targets stay loaded at the mark'],
  [hb, 'CiMark(id, r.St.Ids);', 'houseboat unit ids recorded at the mark'],
  [born, 'CiPageIn(lot, id, st.Ids, st.Classes, "pagein");', 'ids checked at page-in'],
  [born, 'CiPageIn(lot, lot.LotId, st.Ids, st.Classes, "roundtrip");', 'ids checked in the round trip'],
  [born, 's.Ids.Add(g.ObjectId.Value);', 'ids counted as the check counts objects'],
  [inst, 'public static bool kCloudedBornUrns = true;', 'born urns switch default on'],
  [bu, 'static bool BuOn() { return CiOn() && Instantiator.kCloudedBornUrns && !CbKeepUrnOn(); }', 'born urns need stable ids'],
  [bu, 'u.DeadSimsDescription = null;                         // the script tick', 'description detached before the destroy'],
  [bu, 'if (wb != null && wb.ClaimedGrave.Value == p.Guid)', 'claimed grave never parked'],
  [bu, 'CloudedIdentityCore.BornHold(', 'duplicate guard used'],
  [born, 'CloudedCore.UrnLift = BuOn();', 'urn lift only with the switch'],
  [born, 'BuWorldLoaded(n);', 'park at the born world load'],
  [src('CloudedCensus.cs'), 'if (pin == null && sCldLiftWb >= 0 && CloudedCore.UrnLift && g is IUrnstone) pin = key = BuMarkHold(g);', 'per-urn mark decision'],
  [src('CloudedCore.cs'), 'case "Urnstone": case "urnstone": return UrnLift;', 'type pin kept when off'],
  [src('CloudedIdentityUrn.cs'), 'BuReattach();', 'page-in transplant'],
  [src('DisposeSpread.cs'), 'BuSaveAttach();', 'save carries parked urns'],
  [inst, 'public static bool kCloudedBornScriptState = true;', 'born script switch default on'],
  [src('CloudedBornScript.cs'), 'static bool BsOn() { return CbLive() && Instantiator.kCloudedBornScriptState; }', 'born script gate'],
  [src('CloudedBornScript.cs'), 'g is Sims3.Gameplay.Actors.Sim', 'Sims never held'],
  [src('CloudedBornScript.cs'), '!Sims3.Gameplay.GameStates.IsNewGame) {', 'hold only for a world-file load'],
  [born, 'if (rc == 0 || rc == -21) BsBind(id);', 'bind after the native page-in (rc 0 or -21, docs/370 §64.6)'],
  [born, 'LoadSaveManager.ObjectGroupLoaded += BsGroupLoaded;', 'capture sentinel'],
  [src('DisposeSpread.cs'), 'BsSavePageIn();', 'save pages held lots in'],
  [bu, '|| BsOn()) return;', 'urns ride the generic path'],
];
// ghost rule (docs/370 §65.11): EA cancel before the shared UnloadDesim fade, no dispose of the description, ghosts start only
// after every urn passed, the re-cloud retries any op in flight, the page-in keeps EA's required-idle alarm
const urn = src('CloudedIdentityUrn.cs'), rc = src('CloudedRecloud.cs');
need.push(
  [urn, 'd != null && d.IsPlayableGhost, UdOn(), CiRelPlayer(d));', 'ghost rule reads playable ghost + unloaddesim'],
  [urn, 'foreach (Urnstone u in ghosts) CiGhostOut(u);', 'ghost desims start after the urn loop'],
  [urn, 'bool onScreen = !alive || player || UcOnScreen(w.G);', 'ghost on-screen test (unknown = seen)'],
  [rc, 'if (r != null && r.Contains(" in flight") && !CloudedLimits.Over(waited / 1000, CloudedLimits.kRetryMs))', 're-cloud retries a ghost in flight'],
  [urn, 'sCiGhostAlarm.SetValue(u, u.AddAlarm((float)idle, TimeUnit.Hours, u.CreateAlarmSpawnGhost,', 'page-in re-adds the required-idle alarm'],
  [src('UnloadDesim.cs'), 'if (CiGhostTake(s)) return true;', 'UnloadDesim hands urn ghosts to the ghost rule (no walk-off, no pop)'],
  [src('UnloadDesim.cs'), 'foreach (CiGhostWait w in sCiGhosts)', 'a waiting urn ghost holds its lot'],
  // §65.8 managed reserve wiring
  [born, 'extern int Reserve(int op, uint lo, uint hi);', 'Reserve icall declared'],
  [born, 'CiResWorld(n > 0);', 'reserve cleared + born mark ids at world load'],
  [born, 'CiResWorld(false);', 'reserve cleared at world quit'],
  [rc, 'CiResAdd(id, vector);', 're-cloud page ids reserved after the write'],
  [glue, 'CiResPageIn(id);   // §58.8', 'page-in: ids leave the set, pairs remap'],
  [glue, 'h += CloudedIdentityCore.Remap(refs, o, nu);', 'pairs feed Remap'],
  [glue, 'if (n > 0) CloudedIc.Reserve(10, 0, 0);', 'pairs dropped once read'],
  // §211 collision twins
  [born, 'if (!sCbKeepLive.ContainsKey(id)) CiDropCollisionTwins(lot, id, dropped);   // §211', 'twin drop runs in CbDropArchTwins (before the check, both paths; keep rows: §219)'],
  [glue, 'if (!CiResOn() || lot == null || lot.Household != null) return;', 'twin drop: reserve switch gate, household lots untouched'],
  [glue, 'if (sCiTwinDropped.Remove(nu)) continue;', 'dropped copy: holders keep the original (no remap)'],
);
{
  const d = born.indexOf('CiDropCollisionTwins(lot, id, dropped);'), e = born.indexOf('if (!sCbArch.TryGetValue(id, out ids))', born.indexOf('static List<ObjectGuid> CbDropArchTwins('));
  if (d < 0 || e < d) { console.log('FAIL §211: twin drop must run before the arch early return'); process.exit(1); }
}
{
  const pin = glue.indexOf('CiResPageIn(id);   // §58.8'), att = glue.indexOf('CiReattach(id);', pin);
  if (pin < 0 || att < 0) { console.log('FAIL reserve: remap must run before the reattach'); process.exit(1); }
  const w = rc.indexOf('CiResAdd(id, vector);'), wr = rc.indexOf('rc = CloudedIc.OutWrite(');
  if (w < wr) { console.log('FAIL reserve: re-cloud ids reserved before the page was written'); process.exit(1); }
}
{
  const step = urn.slice(urn.indexOf('static bool CiGhostStep('), urn.indexOf('static void CiGhostTick('));
  const cancel = step.indexOf('CancelAllInteractions()'), fade = step.indexOf('UdFade(w.G)');
  if (cancel < 0 || fade < 0 || fade < cancel) { console.log('FAIL ghost: EA cancel must run before the fade'); process.exit(1); }
  if (/Dispose\(/.test(step)) { console.log('FAIL ghost: the description must not be disposed'); process.exit(1); }
}
// every end of a page-out and of a page-in gives the released refs back
const fpo = src('CloudedFrozenPageOut.cs');
need.push(
  [born, 'else if (lot != null) CiLotIn(id, k.Rc);', 'a born page-in whose check differs (rc -21) reattaches too'],
  [glue, 'if (CloudedIdentityCore.LotIn(rc)) { CiResPageIn(id); RsfPageIn(id, false); }', 'id remap before the reattach (resort staff pairs follow it)'],
  [glue, 'if (RcSlicing(id) || RcIsOut(id)) return;', 'a lot that went out keeps its refs held'],
  [fpo, 'catch (Exception) { if (frozen) FpoCancel(id, "error"); throw; }\n            finally { CiOutEnd(id); }', 'one-call page-out: refs back on every end'],
  [fpo, 'FpoFClear(); FpoCancel(id, "error"); throw; }\n            finally { CiOutEnd(id); }', 'frozen page-out: refs back on every end'],
  [rc, 'CiUrnsWorldQuit();', 'held descriptions dropped with their world'],
);
let bad = 0;
need.push([src('CloudedIdentityUrn.cs'), 'UdOn(), CiRelPlayer(d));', '§135 re-cloud urn passes the player relation'],
  [bu, 'UdOn(), CiRelPlayer(d));', '§135 born urn passes the player relation'],
  [src('CloudedIdentityUrn.cs'), '"DoesUrnstoneExistForSimDescriptionId", new Type[] { typeof(ulong) }, typeof(CiFindHook), "UrnExistsHook", "UrnExistsOrig"', '§135 urn-exists served from the held set'],
  [src('CloudedIdentityUrn.cs'), 'if (active ? CiPlayer(o) : o.Household != null || o.CreatedSim != null) return true;', '§135 unknown active household counts any housed Sim'],
  [src('CloudedIdentityUrn.cs'), 'int heldUrns, heldAlarms = CiHeldUrnAlarms(out heldUrns);', 'deadrel counts held urns + their ghost alarms (1209 ghost-lost)'],
  [src('CloudedIdentityUrn.cs'), 'CloudedIdentityCore.GhostLost(sCiGhostRef, ghosts - heldAlarms, heldAlarms)', 'deadrel ghost-lost through the tested core'],
  [src('CloudedIdentityUrn.cs'), 'foreach (List<CiUrn> l in sCiUrns.Values) foreach (CiUrn e in l) { urns++; if (e.HadAlarm) alarms++; }', 're-cloud-held urn alarms counted'],
  [src('CloudedIdentityUrn.cs'), 'return alarms + BsHeldUrnAlarms();', 'born-script held urn alarms counted'],
  [bu, 'alarms += CiHeldUrnAlarms(out heldUrns);', 'born urns op counts the same held alarms']);
// docs/389 S3 (r1f): per-type caches and sets, same answers
const cen = src('CloudedCensus.cs');
need.push(
  [glue, 'CiWalk late = new CiWalk(lot, true); late.Step(long.MaxValue);', 'sliced walk: the Sims that could gain a reference are walked again at the commit'],
  [glue, 'foreach (string k in late.Hits) if (!w.Hits.Contains(k)) w.Hits.Add(k);', 'sliced walk: a late reference reaches CiRelease'],
  [glue, 'w.Refuse = late.Refuse;', 'sliced walk: a late household reference refuses'],
  [glue, 'sCiMarkSet[lot] = set;', 'S3 mark ids also kept as a set'],
  [glue, '!sCiMarkSet.TryGetValue(lot.LotId, out ids) || !ids.ContainsKey(id)) return;', 'S3 destroy test by set'],
  [glue, 'static void CiMarkClear() { sCiMark.Clear(); sCiMarkSet.Clear();', 'S3 mark set cleared with the mark'],
  [glue, 'foreach (FieldInfo f in RecloudCore.Fields(t)) if (!CloudedIdentityCore.LeafOnlyField(f.FieldType)) fs.Add(f);', 'S3 walk fields: Fields order, leaf-only fields out'],
  [glue, 'CiStep(lot, v, depth, wt.Bcl ? via : wt.Keys[k], player, Hits, seen, q, ref Refuse);', 'S3 walk keys from the type cache'],
  [glue, 'w.Bcl = t.IsArray || t.Namespace != null && t.Namespace.StartsWith("System");', 'S3 BCL verdict as before, per type'],
  [glue, 'if (done) { CiCost("ciwalk", lot, nodes, reads, us);', 'S3 R2 walk cost line'],
  [glue, 'if (sCiCostLines >= 200) return;', 'S3 R2 cost lines capped at 200'],
  [cen, 'if (!CldKnownAsm(g.GetType())) { key =', 'S3 CldPinOf assembly verdict per type'],
  [cen, 'sCldKnownAsm[t] = k = Array.IndexOf(kCldGameplay, t.Assembly.GetName().Name) >= 0;', 'S3 same assembly rule'],
  // merged with S2: S2's per-type verdict cache (sCldSvcIgnored) replaces r1's per-type chain cache; cloudeds2 proves it equal
  [cen, 'if (ignored ? expl && answer : answer) return CloudedCore.kYes;', 'S3 service chain per type (S2 verdict form)'],
  [bu, 'if (claimed != null) isClaimed = claimed.ContainsKey(p.Guid);', 'S3 claimed graves read once'],
  [bu, 'catch (Exception) { claimed = null; }', 'S3 claimed set throw = per-urn read as before'],
  [bu, 'if (!parkedSet.ContainsKey(u)) live[u.DeadSimsDescription.SimDescriptionId] = true;', 'S3 parked urns by set'],
  [src('CloudedReplay.cs'), 'CiCost("replay", lot, 0, 0, CbNowUs() - t0);', 'S3 R2 replay cost line']);
for (const [s, n, w] of need) if (!s.includes(n)) { console.log('FAIL glue missing: ' + w); bad++; }
// S3 R1: the walk still runs only behind the page-out (CiOn) gates; claimed set only inside BuWorldLoaded after BuOn
if (bu.indexOf('Dictionary<ulong, bool> claimed = null;') < bu.indexOf('if (!BuOn() || bornLots <= 0 || BsOn()) return;')) { console.log('FAIL S3 claimed set before the born-urn gate'); bad++; }
const rel = glue.indexOf('string why = CloudedIdentityCore.Refuse('), set = glue.indexOf('sCiCareerLoc.SetValue(c, null)');
if (rel < 0 || set < rel) { console.log('FAIL release before the refusal check'); bad++; }
if (bad) process.exit(1);
if (!shard) console.log(`glue shape ok (${need.length + 1})`);

// mutations: each must turn the selftest red
const core = readFileSync(coreFile, 'utf8');
const mutants: [string, string, string][] = [
  ['§211 twin without live original', 'return oldAlive && sameLot && !newBusy', 'return sameLot && !newBusy'],
  ['§211 twin on any lot', 'return oldAlive && sameLot && !newBusy', 'return oldAlive && !newBusy'],
  ['§211 twin of any class', '&& oldCls == newCls &&', '&&'],
  ['§211 twin at any spot', '&& Math.Abs(oldPos[0] - newPos[0]) <= 0.05f', '&& true'],
  ['§211 busy copy dropped', 'return oldAlive && sameLot && !newBusy', 'return oldAlive && sameLot'],
  ['unknown holder allowed', 'bool ok = h != null && (', 'bool ok = h == null || ('],
  ['custom holder always allowed', '(h.Kind != kCustom || (liveCustom', '(true || (liveCustom'],
  ['no walk allowed', 'if (hits == null) return "no reference walk";', 'if (hits == null) return null;'],
  ['stale ref kept', 'else if (dangling != null) dangling.Add(r);', 'else refs.Add(r);'],
  ['new id unseen', 'else extra.Add(v); }', '}'],
  ['remade across classes', 'if (goneCls.TryGetValue(cls, out g) && g > 0)', 'if (goneCls.TryGetValue(cls, out g) && g > -1)'],
  ['lost object not counted', 'foreach (int g in goneCls.Values) unpaired += g;', ''],
  ['lost id unseen', 'for (int i = 0; i < kv.Value; i++) gone.Add(kv.Key);', ''],
  ['collision without holder check', 'if (inNow.ContainsKey(old) || !heldElsewhere(old)) continue;', 'if (inNow.ContainsKey(old)) continue;'],
  ['collision paired across classes', '&& nowCls[j] == refCls[i]) nu = nowIds[j];', ') nu = nowIds[j];'],
  ['remap rewrites every ref', 'if (refs[i].Id == oldId) {', 'if (true) {'],
  ['urn inventory not skipped', 'if (inInventory) return kUrnSkip;', 'if (inInventory) { }'],
  ['urn ghost out released', 'if (ghostOut) return kUrnGhostDesim;', ''],
  ['playable ghost de-instantiated', 'if (ghostOut && playableGhost) return', 'if (false) return'],
  ['ghost de-instantiated with unloaddesim off', 'if (ghostOut && !desimOn) return', 'if (false) return'],
  ['household ghost de-instantiated', 'if (descPlayer) return "urnstone: household', 'if (descPlayer && !ghostOut) return "urnstone: household'],
  ['ghost popped in view', 'if (!onScreen) return kGhostDesim;', 'return kGhostDesim;'],
  ['player ghost de-instantiated', 'if (player) return kGhostRefuse;', ''],
  ['seen ghost waits forever', 'if (waitedS >= ceilingS) return kGhostGiveUp;', ''],
  ['pair low half sign-extended', '(ulong)(uint)lo |', '(ulong)lo |'],
  ['pair high half dropped', '| (ulong)(uint)hi << 32;', '| 0UL;'],
  ['idle alarm dropped at page-in', 'return left > 0 ? left : 0;', 'return 0;'],
  ['idle time out not counted', 'double left = idleLeftAtOut - hoursOut;', 'double left = idleLeftAtOut;'],
  ['urn player desc released', 'if (descPlayer) return', 'if (false) return'],
  ['urn claimed checked after empty', 'if (claimedBySim) return', 'if (claimedBySim && hasDesc) return'],
  ['dead homeless unknown active', 'if (!activeKnown) return true;', ''],
  ['relhash order kept', 's.Sort(string.CompareOrdinal);', ''],
  ['relhash ignores content', 'h ^= c; h *= 16777619;', 'h *= 16777619;'],
  ['born player check ignored', 'return activeKnown && playerCheck;', 'return false;'],
  ['born household desc lifted', 'return DeadDescPlayer(activeKnown, isDead, hasHousehold, hasCreatedSim, playerCheck);', 'return false;'],
  ['born mark ignored', 'return inBornMark || !nativeValid;', 'return !nativeValid;'],
  ['born guidless stranded', 'if (guid == 0) return false;', ''],
  ['born dup held kept', 'if (heldAlready) return kBornDupHeld;', ''],
  ['born dup live kept', 'if (liveUrnHolds) return kBornDupLive;', ''],
  ['born alarm copied', 'if (typeName == "AlarmHandle") return false;', ''],
  ['born refs copied', 'return isValueType || isString;', 'return true;'],
  ['born base fields copied', 'if (isStatic || !declaredOnUrn) return false;', 'if (isStatic) return false;'],
  ['script bound logic held', 'return !hasProxy;', 'return true;'],
  ['script non-object held', 'if (!isGameObjectLogic || isSim) return false;', 'if (isSim) return false;'],
  ['script Sim held', 'if (!isGameObjectLogic || isSim) return false;', 'if (!isGameObjectLogic) return false;'],
  ['script refill bound', 'if (refill || paged) return false;', 'if (paged) return false;'],
  ['script page file bound', 'if (refill || paged) return false;', 'if (refill) return false;'],
  ['script target alarms kept', 'return ownerHeld || targetHeld; }', 'return ownerHeld; }'],
  ['script unpersisted hashed', 'if (isStatic || notPersisted || typeName', 'if (isStatic || typeName'],
  ['script alarm handle hashed', '|| notPersisted || typeName == "AlarmHandle") return false;', '|| notPersisted) return false;'],
  ['script refs hashed', 'return isString || isValueType;', 'return true;'],
  ['script hash order-bound', 'h += f;', 'h = h * 31 + f;'],
  ['§135 player relation ignored', 'if (relPlayer) return', 'if (false) return'],
  ['S3 object fields skipped', 'return typeof(Delegate).IsAssignableFrom(ft) ||', 'return ft == typeof(object) || typeof(Delegate).IsAssignableFrom(ft) ||'],
  ['S3 collections skipped', 'return typeof(Delegate).IsAssignableFrom(ft) ||', 'return typeof(System.Collections.IEnumerable).IsAssignableFrom(ft) || typeof(Delegate).IsAssignableFrom(ft) ||'],
  ['ep venue same type always exempt', 'if (!(commercialBefore && subBefore == subNow)) return true;', 'return true;'],
  ['ep venue same type ignores bulldoze', 'return allGone && alwaysMissing != null', 'return alwaysMissing != null'],
  ['ep venue same type ignores always-missing', '&& Array.IndexOf(alwaysMissing, subNow) >= 0;', ';'],
  ['ep venue new game ignored', 'if (!target || !newGame || !commercialNow', 'if (!target || !commercialNow'],
  ['AllGone kept id ignored', 'foreach (ulong v in want) if (s.ContainsKey(v)) return false;', ''],
  ['AllGone empty want exempt', 'if (want == null || want.Count == 0) return false;', 'if (want == null) return false;'],
  ['S3 delegate fields walked', 'return typeof(Delegate).IsAssignableFrom(ft) ||', 'return false &&'],
  ['deadrel held alarms ignored', 'int lost = reference - liveAlarms - heldAlarms;', 'int lost = reference - liveAlarms;'],
  ['deadrel lost goes negative', 'return lost > 0 ? lost : 0;', 'return lost;'],
  ['§220.1 hidden combo piece ignored', 'if (ownerLot == lot || (piece && proxyLot == lot)) return', 'if (ownerLot == lot) return'],
  ['§220.1 piece keyed by its own id', 'return piece ? proxyId : ownerId;', 'return ownerId;'],
  ['§220.1 key: piece type dropped', '+ "," + (int)Math.Round(pz) + "#" + pieceType;', '+ "," + (int)Math.Round(pz);'],
  ['§220.1 key: piece by its owner lot', 'if (piece) return proxyLot.ToString("X16")', 'if (piece) return ownerLot.ToString("X16")'],
  ['§220.1 key: combo position dropped', 'return proxyLot.ToString("X16") + "/" + (int)Math.Round(px) + "," + (int)Math.Round(pz) + "#"', 'return proxyLot.ToString("X16") + "#"'],
  ['§220.1 key: lot dropped', 'return ownerLot.ToString("X16") + "/" + (int)Math.Round(ox)', 'return "/" + (int)Math.Round(ox)'],
  ['§220.1 any combo counts', 'if (ownerLot == lot || (piece && proxyLot == lot)) return', 'if (ownerLot == lot || piece) return'],
];
if (!shard) {
  const codes = await Promise.all(Array.from({ length: SHARDS }, (_, k) => new Promise<number>(done =>
    spawn(process.execPath, [...process.execArgv, import.meta.filename, `--shard=${k}/${SHARDS}`], { stdio: 'inherit', windowsHide: true }).on('error', () => done(-1)).on('close', c => done(c ?? -1)))));
  if (codes.some(c => c !== 0)) { console.log('FAIL mutant shards exit ' + codes.join(',')); process.exit(1); }
  console.log(`mutations killed ${mutants.length}/${mutants.length}`);
  process.exit(0);
}
let survived = 0;
for (const [i, [name, from, to]] of mutants.entries()) {
  if (i % shard[1] !== shard[0]) continue;
  if (!core.includes(from)) { console.log('FAIL mutant anchor missing: ' + name); process.exit(1); }
  const mf = join(out, `CloudedIdentityCore.mutant-${i}.cs`), me = join(out, `cloudedidentity-mutant-${i}.exe`);
  writeFileSync(mf, core.replace(from, to));
  try { execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, test, mf, recloudCore], { stdio: 'pipe' }); }
  catch (e: any) { console.log(`FAIL mutant does not compile: ${name}: status ${e.status} ${e.code ?? ''} ${String(e.stdout ?? '')}`); process.exit(1); }
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); survived++; } catch { /* killed */ }
}
if (survived) process.exit(1);
