using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.TimeTravel;
using Sims3.SimIFace;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // Clouded lever 3 (docs/370 §45; rules in CloudedWorldTypesCore.cs; switch kCloudedWorldTypes, default off, needs
    // kCloudedBorn). Replaces the blanket world-type refusals of the cloudedborn mark with per-hook rules:
    // - future world: rule 12 only for residential lots without a pick record (lever 3b/3c: the row serves the pick); time
    //   statues pin; cause-effect spawner lots page in before a dirty arrival pass (lever 3c, docs/370 §47);
    //   CauseEffectService.PostFutureWorldLoadProcess's per-lot steps replayed at page-in on lots still born when it ran;
    // - vacation: ObjectSpawner pin kept (first-arrival pre-spawn rolls are random), logged per lot by the mark;
    // - University: no blanket rule existed (verified), nothing changes.
    // Household: only lots the mark already finds cloudable; no Sim is touched (born lots hold no Sims; the replay skips
    // inventories and Sims as EA's CleanUpForMoving does, and a born lot has neither).
    public static partial class Fixes
    {
        static bool sCwtHooked;
        // CauseEffectService arrival pass this world: -1 not run, else CloudedWorldTypes.Replay's pass value
        static int sCwtPass = -1;
        static readonly Dictionary<ulong, bool> sCwtBornAtPass = new Dictionary<ulong, bool>();
        static int sCwtReplayed;
        static readonly Dictionary<ulong, bool> sCwtDone = new Dictionary<ulong, bool>();   // EA runs the pass once: a re-clouded lot keeps what appeared since
        // lever 3b (docs/370 §46): descendant pick served for born lots, cause-effect dirty flag read at the mark
        static bool sCwtPickHooked;
        static bool? sCwtCeDirty;
        // lot id -> { cost as EA's UpdateCachedCost computes it, 1 = World.LotIsEmpty false }, recorded at the mark; written into
        // the lot's skip-list row (CwtRow, lever 3c, docs/370 §47): the born load is a later game, the pick serves the row
        static readonly Dictionary<ulong, int[]> sCwtPick = new Dictionary<ulong, int[]>();
        // lots holding a cause-effect spawner at the mark (row bit: a dirty arrival pass pages them in first)
        static readonly Dictionary<ulong, bool> sCwtCeLots = new Dictionary<ulong, bool>();
        static int sCwtServed;

        static bool CwtOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedWorldTypes; }

        static void ApplyCloudedWorldTypes()
        {
            sCwtHooked = Patch(typeof(CauseEffectService), "PostFutureWorldLoadProcess", null, typeof(CwtHook), "PassHook", "PassOrig");
            sCwtPickHooked = Patch(typeof(FutureDescendantService), "BuildAvailableLotLists", null, typeof(CwtHook), "PickHook", "PickOrig");
            World.OnWorldQuitEventHandler -= CwtWorldQuit;
            World.OnWorldQuitEventHandler += CwtWorldQuit;
        }

        static void CwtWorldQuit(object sender, EventArgs e) { sCwtPass = -1; sCwtBornAtPass.Clear(); sCwtReplayed = 0; sCwtDone.Clear(); sCwtPick.Clear(); sCwtCeDirty = null; sCwtServed = 0; sCwtStateChanged = false; sCwtPassDeltas.Clear(); SwWorldQuit(); }

        // docs/370 §99: a lot paged in before a dirty arrival pass (NPC-home proxy lots page in at the load, c1205d3 OL
        // 0x5DE500574031EB30) still waits for its page-in check when EA's pass clears + repopulates the cause-effect spawners
        // live (vanilla does the same). The check judges the world-file content, so two things leave its state (CbFinish only;
        // the round trip and saves see the lot as it is):
        // - what EA's pass body made or removed on every lot with a pending check, by id (snapshot around PassOrig);
        // - §99.1, widened by §104 R2 to every spawner and to the mark too (CbSpawnOut): every object in any spawn set. rerun1: a
        //   world-lot CE spawner (not on the checked lot) spread TrashPile / InsectSpawner* / InsectJig onto 5 proxy lots after the
        //   pass window (no pass-delta); OL rerun2: a plain InsectSpawner's InsectJig. Spawn-set objects are out of the pass snapshots.
        // Worth is left as is: the lot worth read equal with those objects there (120109/120109 with the extra TrashPile).
        class CwtObj { public string Cls, Lv; }
        class CwtDelta { public List<ulong> New = new List<ulong>(); public List<CwtObj> Gone = new List<CwtObj>(); }
        static readonly Dictionary<ulong, CwtDelta> sCwtPassDeltas = new Dictionary<ulong, CwtDelta>();

        static Dictionary<ulong, CwtObj> CwtLotObjs(Lot lot, ulong id, Dictionary<ulong, bool> spawned)
        {
            Dictionary<ulong, CwtObj> d = new Dictionary<ulong, CwtObj>();
            List<ObjectGuid> keep; sCbKept.TryGetValue(id, out keep);
            List<CloudedCore.TipPlayer> tips = CbTipPlayers(lot);   // §220.6: same tip-jar rule as CbState
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                // the objects CbState puts into the class census, nothing else
                if (g == null || g is Sim || g is PlumbBob || (keep != null && keep.Contains(g.ObjectId)) || CbRandomObj(g) || CbHeldKind(g, tips) == CloudedCore.kHeldSim || spawned.ContainsKey(g.ObjectId.Value)) continue;   // §104 R2: spawn-set objects are out at the mark too
                CwtObj o = new CwtObj(); o.Cls = g.GetType().FullName; o.Lv = o.Cls + "@L" + g.Level;
                d[g.ObjectId.Value] = o;
            }
            return d;
        }

        // before EA's pass: every lot with a pending page-in check (a world-lot spawner reaches lots that hold none)
        static Dictionary<ulong, Dictionary<ulong, CwtObj>> CwtPassSnap()
        {
            Dictionary<ulong, Dictionary<ulong, CwtObj>> r = new Dictionary<ulong, Dictionary<ulong, CwtObj>>();
            Dictionary<ulong, bool> sp = null;
            foreach (CbCheck k in sCbChecks)
            {
                Lot lot = LotManager.GetLot(k.Id);
                if (lot != null && !r.ContainsKey(k.Id)) r[k.Id] = CwtLotObjs(lot, k.Id, sp ?? (sp = CbSpawned()));
            }
            DiagLine("cloudedworldtypes: pass-delta snap lots=" + r.Count + " pending=" + sCbChecks.Count);
            return r;
        }

        static void CwtPassDelta(Dictionary<ulong, Dictionary<ulong, CwtObj>> before)
        {
            Dictionary<ulong, bool> sp = null;
            foreach (KeyValuePair<ulong, Dictionary<ulong, CwtObj>> p in before)
            {
                Lot lot = LotManager.GetLot(p.Key);
                if (lot == null) continue;
                Dictionary<ulong, CwtObj> now = CwtLotObjs(lot, p.Key, sp ?? (sp = CbSpawned()));
                CwtDelta dl = new CwtDelta();
                foreach (ulong o in now.Keys) if (!p.Value.ContainsKey(o)) dl.New.Add(o);
                foreach (KeyValuePair<ulong, CwtObj> o in p.Value) if (!now.ContainsKey(o.Key)) dl.Gone.Add(o.Value);
                if (dl.New.Count + dl.Gone.Count == 0) continue;
                sCwtPassDeltas[p.Key] = dl;
                DiagLine("cloudedworldtypes: pass-delta lot=0x" + p.Key.ToString("X16") + " new=" + dl.New.Count + " gone=" + dl.Gone.Count);
            }
        }

        // docs/370 §104 R2 (extends §99.1 from the CauseEffectSpawner tree to every spawner): ids in any ObjectSpawner's spawn set
        // (InsectSpawner -> InsectJig, CE spawners) and in the sets of the spawners those spawned, 3 levels deep. Read once per pass.
        static Dictionary<ulong, bool> CbSpawned()
        {
            FieldInfo set = typeof(ObjectSpawner).GetField("mObjectSet", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (set == null) { DiagLine("cloudedborn: spawned set unread (ObjectSpawner.mObjectSet)"); return new Dictionary<ulong, bool>(); }
            List<object> roots = new List<object>();
            foreach (ObjectSpawner s in Queries.GetObjects<ObjectSpawner>()) if (s != null && !s.HasBeenDestroyed) roots.Add(s);
            Dictionary<ulong, bool> r = CloudedCore.SpawnWalk(roots, delegate(object sp)
            {
                System.Collections.IDictionary d = set.GetValue(sp) as System.Collections.IDictionary;
                if (d == null) return null;
                List<KeyValuePair<ulong, object>> l = new List<KeyValuePair<ulong, object>>();
                foreach (object k in d.Keys)
                {
                    IGameObject o = k as IGameObject;
                    if (o != null && !o.HasBeenDestroyed) l.Add(new KeyValuePair<ulong, object>(o.ObjectId.Value, o as ObjectSpawner));
                }
                return l;
            }, 3);
            // §104 R2b: objects a spawner placed (ObjectSpawner.TryPlaceSpawnedObjectInWorld) that are in no set now: the jig of
            // InsectSpawner.ForceSpawnInsects (CauseEffectSpawner.SpawnObject, never added to a set) and the spawns of a spawner
            // CauseEffectSpawner.ClearSpawnedObjects destroyed (their jigs stay). Taken (in an inventory) still differs.
            List<ulong> dead = null;
            foreach (KeyValuePair<ulong, IGameObject> p in sCbPlaced)
            {
                if (p.Value == null || p.Value.HasBeenDestroyed) { (dead ?? (dead = new List<ulong>())).Add(p.Key); continue; }
                if (!p.Value.InInventory) r[p.Key] = true;
            }
            if (dead != null) foreach (ulong k in dead) sCbPlaced.Remove(k);
            return r;
        }

        // by id at creation, every world session (cleared at world quit); fed by SpkPlaceHook.PlaceHook
        static readonly Dictionary<ulong, IGameObject> sCbPlaced = new Dictionary<ulong, IGameObject>();
        static void CbSpawnPlaced(ObjectSpawner sp, IGameObject o)
        {
            if (sp == null || o == null || !ShortcutOn("cloudedborn")) return;
            try { sCbPlaced[o.ObjectId.Value] = o; } catch (Exception) { }
        }

        // §104 R2: at the mark and at every check against it, the spawn-set objects leave count, class census and level list by id
        // (the spawner itself stays; a spawn out of every set is its own class and still differs). Worth: their values leave it too
        // (docs/370 §167: China Abandoned Barn, the replayed SeedSpawnerChina draws differed only in worth, 14812 / 14174), as
        // CbState already does for random objects.
        static void CbSpawnOut(CbLotState st, Dictionary<ulong, bool> spawned)
        {
            // §232: count and worth only for a spawn in the lot's own list (CloudedCore.SpawnOutParts); unresolved reads as in the list, value 0, as before
            Dictionary<ulong, int> inList = new Dictionary<ulong, int>();
            if (spawned != null) foreach (ulong i in st.Ids)
                    if (spawned.ContainsKey(i))
                    {
                        bool vec = true; int v = 0;
                        try { ObjectGuid o = new ObjectGuid(i); vec = CloudedCore.HeldInVector(World.GetManagerIdForObject(o), World.GlobalObjectManagerId.Value); GameObject g = GameObject.GetObject<GameObject>(o); if (g != null) v = g.Value; } catch (Exception) { }
                        if (vec) inList[i] = v;
                    }
            int cut, value, outside;
            CloudedCore.SpawnOutParts(st.Ids, spawned, inList, st.OutIds, st.StrayIds, out cut, out value, out outside);
            int n = CloudedCore.SpawnOut(st.Ids, st.Classes, st.Lv, spawned);
            if (n == 0) return;
            st.Spawn += n; st.Count -= cut; st.Outside -= outside; st.Census = CloudedCore.ClassCensus(st.Classes);
            st.Worth = (uint)((int)st.Worth - value);
        }
        // CbState for a compare against the mark row: R2 applied, R1 / R2 counts logged when any left out
        static int sCbPartsLines;   // §170 diag cap per process
        static CbLotState CbStateMk(Lot lot, ulong id, Dictionary<ulong, bool> spawned, string via) { return CbStateMk(lot, id, spawned, via, null); }
        // carriedN: the save's ledger for a lot judged by its page-in after the reload (§193 -> docs/1000 N rows)
        static CbLotState CbStateMk(Lot lot, ulong id, Dictionary<ulong, bool> spawned, string via, CloudedCore.IdLedger carriedN)
        {
            CbLotState st = CbState(lot, id, null, carriedN);
            CbSpawnOut(st, spawned ?? CbSpawned());
            if (via != null && st.Fx + st.Spawn > 0) CbDiag(CloudedCore.LeftOutLine(id, via, st.Fx, st.Spawn));   // null = a repeated wait probe, not a check
            // §170 diag: what the count holds beyond the listed ids and no-script keys (mark N vs page-in with equal hash), same line at both ends
            int residual = st.Count - st.Ids.Count - st.NoScript.Count;
            if (via != null && (residual != 0 || st.SimHeldVec > 0 || st.Unlisted.Count > 0 || st.Late > 0 || st.CutOut > 0) && sCbPartsLines < 300)
            {
                sCbPartsLines++;
                CbDiag("cloudedborn: parts lot=0x" + id.ToString("X16") + " at=" + via + " objects=" + st.Count + " raw=" + st.Raw + " ids=" + st.Ids.Count + " noscript=" + st.NoScript.Count + " residual=" + residual
                    + " native=" + st.Native + " fx=" + st.Fx + " random=" + st.Rand + " late=" + st.Late + " spawn=" + st.Spawn + " outside=" + st.Outside + " held=" + st.Held + " simheld=" + st.SimHeld + "/" + st.SimHeldVec + " simheld-worth=" + st.SimHeldVal
                    + (st.SimHeldKeys.Count > 0 ? "[" + string.Join(",", st.SimHeldKeys.ToArray()) + "]" : "") + " worth=" + st.Worth + " unlisted=" + st.Unlisted.Count + "[" + string.Join("; ", st.Unlisted.ToArray()) + "]" + (st.CutOut > 0 ? " cut-outside=" + st.CutOut : "") + (st.Late > 0 ? " late-objs=[" + string.Join("; ", st.LateObjs.ToArray()) + "]" : ""));
            }
            return st;
        }

        // CbFinish: the check's state without EA's pass changes (count, class census, levels; their ids out of the pairing)
        // keep: the save guard looks before CbFinish does, the delta stays for CbFinish
        static void CwtPassAdjust(ulong id, CbLotState st, bool keep = false)
        {
            CwtDelta dl;
            if (sCwtPassDeltas.TryGetValue(id, out dl) && !keep) sCwtPassDeltas.Remove(id);   // once: a later re-cloud and page-in is judged as it is
            int nNew = 0;
            for (int i = st.Ids.Count - 1; i >= 0; i--)
            {
                if (dl == null || !dl.New.Contains(st.Ids[i])) continue;
                nNew++;
                st.Ids.RemoveAt(i); st.Classes.RemoveAt(i); st.Lv.RemoveAt(i); st.Count--;
            }
            if (dl != null) foreach (CwtObj o in dl.Gone) { st.Classes.Add(o.Cls); st.Lv.Add(o.Lv); st.Count++; }
            if (nNew == 0 && (dl == null || dl.Gone.Count == 0)) return;
            st.Census = CloudedCore.ClassCensus(st.Classes);
            DiagLine("cloudedworldtypes: pass-delta applied lot=0x" + id.ToString("X16") + " new=" + nNew + " gone=" + (dl != null ? dl.Gone.Count : 0));
        }

        static object CwtCePd()
        {
            FieldInfo f = typeof(CauseEffectService).GetField("sPersistableData", BindingFlags.Static | BindingFlags.NonPublic);
            return f == null ? null : f.GetValue(null);
        }
        static bool? CwtCeDirtyNow()
        {
            try { object pd = CwtCePd(); FieldInfo d = pd == null ? null : pd.GetType().GetField("WorldStateDirty"); return d == null ? (bool?)null : (bool)d.GetValue(pd); }
            catch (Exception) { return null; }
        }

        // once per mark, before the lot loop: the dirty flag the arrival pass will read (nothing clears it in between)
        static void CwtMarkStart(bool future)
        {
            sCwtPick.Clear(); sCwtCeLots.Clear(); sCtsMark.Clear();
            sCwtCeDirty = CwtFutureOn(future) ? CwtCeDirtyNow() : null;
            if (CwtFutureOn(future))
                foreach (ICauseEffectSpawner c in Queries.GetObjects<ICauseEffectSpawner>())
                {
                    IGameObject g = c as IGameObject;
                    if (g != null && g.LotCurrent != null) sCwtCeLots[g.LotCurrent.LotId] = true;
                }
            if (CwtFutureOn(future)) DiagLine("cloudedworldtypes: mark ce-dirty=" + (sCwtCeDirty.HasValue ? sCwtCeDirty.Value.ToString() : "unread") + " pick-hook=" + sCwtPickHooked);
        }

        static readonly FieldInfo sCwtSaved = typeof(Lot).GetField("mSavedData", BindingFlags.Instance | BindingFlags.NonPublic);
        static FieldInfo CwtCostField(object sd) { return sd == null ? null : sd.GetType().GetField("mCachedCost"); }

        // mark: EA's own UpdateCachedCost on the live lot, its cached value put back (the pick writes it at arrival)
        static void CwtRecordPick(Lot lot)
        {
            if (!lot.IsResidentialLot || lot.LotId == ulong.MaxValue) return;
            try
            {
                object sd = sCwtSaved.GetValue(lot); FieldInfo cc = CwtCostField(sd);
                int keep = (int)cc.GetValue(sd);
                lot.UpdateCachedCost();
                int cost = lot.Cost;
                cc.SetValue(sd, keep);
                sCwtPick[lot.LotId] = new int[] { cost, World.LotIsEmpty(lot.LotId) ? 0 : 1 };
            }
            catch (Exception x) { DiagLine("cloudedworldtypes: pick record lot=0x" + lot.LotId.ToString("X16") + " threw " + x.GetType().Name); }
        }

        static bool CwtFutureOn(bool future) { return CloudedWorldTypes.FutureOn(future, CwtOn(), sCwtHooked); }

        // the lever's bits of one marked lot's skip-list row ext word (docs/370 §55; 0 off a future world or with the lever off)
        static uint CwtRow(bool future, ulong id)
        {
            if (!CwtFutureOn(future)) return 0;
            int[] rec;
            if (!sCwtPick.TryGetValue(id, out rec)) rec = null;
            return CloudedWorldTypes.Row(sCwtCeLots.ContainsKey(id), sCwtPickHooked && rec != null, rec != null ? rec[0] : -1, rec != null && rec[1] != 0) | CtsRow(id);   // §72 statue types (never on a pick lot)
        }
        static uint CwtRowOf(ulong id) { return CloudedIc.Expect(Lo(id), Hi(id), 5); }   // §55 ext word
        // the live scan's rule 12: a born residential lot stays cloudable only when its row carries the pick record
        static bool CwtLivePickServed(ulong id) { return sCwtPickHooked && CloudedWorldTypes.RowPick(CwtRowOf(id)); }

        // the mark's rule 12 for one lot (false = the lot is not refused for being on a future world)
        static bool CwtFutureRefuses(bool future, Lot lot)
        {
            if (CwtFutureOn(future) && sCwtPickHooked) CwtRecordPick(lot);
            bool r = CloudedWorldTypes.FutureRefuses(future, CwtOn(), sCwtHooked, lot.IsResidentialLot, sCwtPickHooked && sCwtPick.ContainsKey(lot.LotId));
            if (r && CwtFutureOn(future)) CbDiag("cloudedworldtypes: refused lot=0x" + lot.LotId.ToString("X16") + " why=" + CloudedWorldTypes.kWhyDescendant);
            return r;
        }

        // docs/370 §63 kCloudedSpawners: the vacation pre-spawn is redone per born lot at page-in (CbVacationPreSpawn), so it no longer pins
        static bool CwtSpawnerQuiet(bool future)
        {
            return CloudedWorldTypes.SpawnerQuiet(future, GameUtils.IsOnVacation() && !CbSpawnersOn(), ObjectSpawner.EnableSpawnerWarnings, CwtOn(), sCwtHooked);
        }

        // set by CbMark for the mark pass only
        static bool sCwtMarkFuture;
        static string CwtPin(GameObject g)
        {
            string p = CloudedWorldTypes.Pin(sCwtMarkFuture, g is ITimeStatue);
            return p != null && CtsLift(g) ? null : p;   // docs/370 §72: kCloudedTimeStatue puts the type in the row instead
        }

        // page-in, after the world-start replay (EA runs the arrival pass after every post-world initializer)
        static void CwtReplay(Lot lot)
        {
            bool born;
            int steps = CloudedWorldTypes.Replay(sCwtPass, sCwtBornAtPass.TryGetValue(lot.LotId, out born) && born);
            if (steps == 0 || sCwtDone.ContainsKey(lot.LotId)) return;
            string step = "begin";
            try
            {
                if ((steps & CloudedWorldTypes.kReplayMeteor) != 0)
                {
                    // MeteorShower.DisposeMeteorShowerRocks, this lot's part (burnt tiles are per lot id in the engine: EA's own
                    // loop already reached this lot)
                    step = "meteor";
                    foreach (MeteorShower m in Queries.GetObjects<MeteorShower>())
                        if (m != null && m.LotCurrent == lot) { m.RemoveFromWorld(); m.Destroy(); }
                    step = "rocks";
                    foreach (RockGemMetalBase r in Queries.GetObjects<RockGemMetalBase>())
                        if (r != null && r.LotCurrent == lot && !r.Collected && (r.Guid == RockGemMetal.SpaceRockLarge || r.Guid == RockGemMetal.SpaceRockMedium || r.Guid == RockGemMetal.SpaceRockSmall))
                        { r.RemoveFromWorld(); r.Destroy(); }
                    step = "fires";
                    MethodInfo fires = typeof(Lot).GetMethod("RemoveAllFires", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                    CbInvoke0(lot, fires);   // §165 C
                    sCwtDone[lot.LotId] = true;   // deletes done: a later throw must not delete newer meteors or fires
                }
                step = "CleanUpForMoving";
                lot.CleanUpForMoving();
                sCwtReplayed++; sCwtDone[lot.LotId] = true;
                DiagLine("cloudedworldtypes: replay lot=0x" + lot.LotId.ToString("X16") + " steps=" + steps + " n=" + sCwtReplayed);
            }
            catch (Exception x) { DiagLine("cloudedworldtypes: replay lot=0x" + lot.LotId.ToString("X16") + " step " + step + " threw " + x.GetType().Name + ": " + x.Message); }
        }

        public class CwtHook
        {
            // read only around EA's body: the dirty flag is cleared inside it, so it is read first; lots still born then are
            // the ones its per-lot steps missed
            public void PassHook()
            {
                int pass = -1;
                try
                {
                    if (CwtOn())
                    {
                        FieldInfo f = typeof(CauseEffectService).GetField("sPersistableData", BindingFlags.Static | BindingFlags.NonPublic);
                        object pd = f == null ? null : f.GetValue(null);
                        FieldInfo d = pd == null ? null : pd.GetType().GetField("WorldStateDirty");
                        if (d != null)
                        {
                            bool dirty = (bool)d.GetValue(pd);
                            bool dys = ((CauseEffectService)(object)this).GetCurrentCauseEffectWorldState() == CauseEffectWorldState.kDystopiaState;
                            pass = !dirty ? 0 : dys ? 2 : 1;
                            // docs/380 S5: EA's spawner clear + repopulate runs only when Previous != Current
                            FieldInfo pv = pd.GetType().GetField("PreviousCauseEffectWorldState"), cu = pd.GetType().GetField("CurrentCauseEffectWorldState");
                            sCwtStateChanged = pv != null && cu != null && !Equals(pv.GetValue(pd), cu.GetValue(pd));
                        }
                        // lever 3c: EA's spawner clear + repopulate runs on live objects only (CloudedWorldTypes.PassPageIn)
                        List<ulong> ids = new List<ulong>();
                        for (int i = 0; i < CloudedIc.Count(); i++) ids.Add(CloudedIc.Id(i));
                        int paged = 0;
                        foreach (ulong id in ids)
                            if (CloudedWorldTypes.PassPageIn(pass != 0, CwtCeKeepBorn(CwtRowOf(id)))) { CbPageIn(id, "cause-effect pass"); paged++; }
                        if (paged > 0) DiagLine("cloudedworldtypes: pass paged-in=" + paged + " (spawner lots or rows without lever bits, dirty=" + (pass != 0) + ")");
                        sCwtBornAtPass.Clear();
                        for (int i = 0; i < CloudedIc.Count(); i++) sCwtBornAtPass[CloudedIc.Id(i)] = true;
                        // shortcut: dirty unread (EA field renamed) = no replay, logged; born lots then miss EA's cleanup pass.
                        // Upgrade to a mark-time refusal if this line is ever seen.
                        if (pass < 0) DiagLine("cloudedworldtypes: arrival pass state unknown, no replay");
                    }
                }
                catch (Exception x) { DiagLine("cloudedworldtypes: pass hook threw " + x.GetType().Name); pass = -1; }
                Dictionary<ulong, Dictionary<ulong, CwtObj>> before = null;
                try { if (pass > 0 && sCwtStateChanged) before = CwtPassSnap(); } catch (Exception x) { DiagLine("cloudedworldtypes: pass-delta snap threw " + x.GetType().Name); }
                PassOrig();
                try { if (before != null) CwtPassDelta(before); } catch (Exception x) { DiagLine("cloudedworldtypes: pass-delta threw " + x.GetType().Name); }
                sCwtPass = pass;
                if (pass >= 0) DiagLine("cloudedworldtypes: arrival pass=" + pass + " born=" + sCwtBornAtPass.Count);
            }

            // Released v0.3.6 body, kept for saved frames (docs/1021). Do not change.
            public void PassHook_v036()
            {
                int pass = -1;
                try
                {
                    if (CwtOn())
                    {
                        FieldInfo f = typeof(CauseEffectService).GetField("sPersistableData", BindingFlags.Static | BindingFlags.NonPublic);
                        object pd = f == null ? null : f.GetValue(null);
                        FieldInfo d = pd == null ? null : pd.GetType().GetField("WorldStateDirty");
                        if (d != null)
                        {
                            bool dirty = (bool)d.GetValue(pd);
                            bool dys = ((CauseEffectService)(object)this).GetCurrentCauseEffectWorldState() == CauseEffectWorldState.kDystopiaState;
                            pass = !dirty ? 0 : dys ? 2 : 1;
                        }
                        // lever 3c: EA's spawner clear + repopulate runs on live objects only (CloudedWorldTypes.PassPageIn)
                        List<ulong> ids = new List<ulong>();
                        for (int i = 0; i < CloudedNative.Count(); i++) ids.Add(CloudedNative.Id(i));
                        int paged = 0;
                        foreach (ulong id in ids)
                            if (CloudedWorldTypes.PassPageIn(pass != 0, CwtRowOf(id))) { CbPageIn(id, "cause-effect pass"); paged++; }
                        if (paged > 0) DiagLine("cloudedworldtypes: pass paged-in=" + paged + " (spawner lots or rows without lever bits, dirty=" + (pass != 0) + ")");
                        sCwtBornAtPass.Clear();
                        for (int i = 0; i < CloudedNative.Count(); i++) sCwtBornAtPass[CloudedNative.Id(i)] = true;
                        // shortcut: dirty unread (EA field renamed) = no replay, logged; born lots then miss EA's cleanup pass.
                        // Upgrade to a mark-time refusal if this line is ever seen.
                        if (pass < 0) DiagLine("cloudedworldtypes: arrival pass state unknown, no replay");
                    }
                }
                catch (Exception x) { DiagLine("cloudedworldtypes: pass hook threw " + x.GetType().Name); pass = -1; }
                PassOrig();
                sCwtPass = pass;
                if (pass >= 0) DiagLine("cloudedworldtypes: arrival pass=" + pass + " born=" + sCwtBornAtPass.Count);
            }
            public void PassOrig() { } // receives CauseEffectService.PostFutureWorldLoadProcess's original body

            // FutureDescendantService.BuildAvailableLotLists, EA's loop with a lot still born at the pick served from the
            // mark's record (cost written to the cached field as EA's UpdateCachedCost would); every other lot read live.
            // The picked lot pages in at Lot.MoveOut (an NPC household moved out first) or Lot.MoveIn, before EA touches it.
            public void PickHook()
            {
                if (!CwtOn() || !sCwtPickHooked || CbCount() <= 0) { PickOrig(); return; }
                List<Lot>[] lists = { new List<Lot>(), new List<Lot>(), new List<Lot>(), new List<Lot>() };
                string[] names = { "mAvailableUltraPoorLots", "mAvailablePoorLots", "mAvailableMiddleLots", "mAvailableRichLots" };
                try
                {
                    Type ft = typeof(FutureDescendantService);
                    const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                    int[] thr = (int[])ft.GetField("kHouseholdWorthUiThresholds", st).GetValue(null), idx = (int[])ft.GetField("kHouseholdWorthUiIndices", st).GetValue(null);
                    int served = 0, paged = 0;
                    foreach (Lot lot in LotManager.AllLots)
                    {
                        if (lot.LotType != LotType.Residential || lot.LotId == ulong.MaxValue) continue;
                        if ((lot.Household != null && lot.Household.IsFutureDescendantHousehold) || lot.ResidentialLotSubType != ResidentialLotSubType.kResidentialUndefined) continue;
                        bool born = CbIndex(lot.LotId) >= 0;
                        uint row = born ? CwtRowOf(lot.LotId) : 0u;
                        bool serve = CloudedWorldTypes.PickServed(born, CloudedWorldTypes.RowPick(row));
                        // born without a record (older mark, refused live but not yet filled): page in, then EA's live reads
                        if (born && !serve) { CbPageIn(lot.LotId, "descendant pick: no record"); paged++; }
                        bool notEmpty = serve ? CloudedWorldTypes.RowNotEmpty(row) : !World.LotIsEmpty(lot.LotId);
                        if (!notEmpty) continue;
                        int cost;
                        if (serve) { cost = CloudedWorldTypes.RowCost(row); object sd = sCwtSaved.GetValue(lot); CwtCostField(sd).SetValue(sd, cost); served++; }
                        else { lot.UpdateCachedCost(); cost = lot.Cost; }
                        lists[CloudedWorldTypes.Bucket(cost, thr, idx)].Add(lot);
                    }
                    for (int i = 0; i < 4; i++) ft.GetField(names[i], BindingFlags.Instance | BindingFlags.NonPublic).SetValue(this, lists[i]);
                    sCwtServed += served;
                    DiagLine("cloudedworldtypes: descendant pick served=" + served + " paged-in=" + paged + " lists=" + lists[0].Count + "/" + lists[1].Count + "/" + lists[2].Count + "/" + lists[3].Count);
                }
                catch (Exception x) { DiagLine("cloudedworldtypes: descendant pick threw " + x.GetType().Name + ", born residential lots page in"); CwtPickFallback(); PickOrig(); }
            }
            public void PickOrig() { } // receives FutureDescendantService.BuildAvailableLotLists's original body
        }

        // fallback when the served pick cannot run: page every born recorded lot in first, then EA's own loop is exact
        static void CwtPickFallback()
        {
            List<ulong> ids = new List<ulong>();
            for (int i = 0; i < CloudedIc.Count(); i++) ids.Add(CloudedIc.Id(i));
            foreach (ulong id in ids) { Lot lot = LotManager.GetLot(id); if (lot != null && lot.LotType == LotType.Residential) CbPageIn(id, "descendant pick fallback"); }
        }
    }
}
