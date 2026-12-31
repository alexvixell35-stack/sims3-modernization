using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §106 kCloudedSpawnGate (default off, needs cloudedborn; Rodney 2026-12-07, rocks 2026-12-30): a clouded lot is terrain only, so the
    // spawns EA makes for it are invisible and only make the round trip differ (OL InsectJig, §104). Rule: §105 class A = set
    // membership (every ObjectSpawner set member and every object a spawner placed, CbSpawned: sets to depth 3 + §104 R2b ids),
    // minus the exact class C list in CloudedSpawnGateCore.kExclude.
    //   Clear: on every cloud path (born mark CbMark: before the mark; re-cloud: after the page-in of the written row, sSgDue), position inside the
    //   lot. Cause-effect spawners standing on the lot clear through EA's own ClearSpawnedObjects (§105 table), only when every
    //   member passes EA's test (its InUse branch resets the users, so such a spawner is kept whole); the rest is destroyed one by
    //   one: Destroy fires ObjectDisposed -> RemoveObjectFromSpawner -> UpdateSpawnAlarm, EA's DeleteOldestUntakenObject path.
    //   A crystal-plant soil goes with its plant (EA's own failure path destroys both, CrystalPlantSpawner.cs:140-157).
    //   Gate: ObjectSpawner.TryPlaceSpawnedObjectInWorld (SpkPlaceHook, every spawner, ForceSpawnInsects too) destroys a placed
    //   spawn whose position is inside a clouded lot and hands the caller null, EA's own failure ending (its zero-diameter
    //   cause-effect branch does the same); every caller checks null [verified, decompile].
    //   Page-in: kCloudedSpawnerCatchUp replays the lot's spawner alarms (ObjectSpawner.TriggerSpawn) and spawns fresh.
    //   Class B one-shots (§105 table, Rodney 2026-12-07; exact list CloudedSpawnGateCore.kOneShot; never
    //   newspapers): cleared on the same cloud paths with the same skips (TrashPile / HayPile only when made this session), and a
    //   create placed inside a clouded lot is destroyed (CdHooks -> SgSaw -> SgStep, before the create detector pages it in).
    //   They are not re-made at page-in: one-shot means a new event makes the next one.
    //   Uncollected meteor space rocks are NOT cleared (Rodney 2026-12-30, replaces that one item): stored with the lot, back with it.
    //   Only the gate (SgStep) still destroys a rock that lands on a clouded lot.
    // Household: household lots never cloud (no clear, no gate there). A spawn in an inventory, with a parent (held, carried,
    // slotted), InUse, or with a household / selected / unknown-scope Sim (IsPlayerSim; HouseholdToo never lifts it) on its reference list is never touched (kept=, hh=). Counters [6020]
    // spawns cleared, [6021] spawns blocked, [6022] errors (EA's result kept).
    public static partial class Fixes
    {
        // docs/370 §113: and clouding live (native registered CloudedNative); without it there is no clouded lot to gate
        static bool SgOn() { return Instantiator.kCloudedSpawnGate && ShortcutOn("cloudedborn") && CbLive(); }

        static readonly Dictionary<ulong, int[]> sSgBlocked = new Dictionary<ulong, int[]>();   // per clouded lot {A, B}, until its page-in line
        static FieldInfo sSgSet;
        // class B creates waiting to be placed (from the Simulator.CreateObject / Objects.Clone swap), and the kMadeOnly ones made
        // this session (those alone are cleared: a builder may have placed the others)
        sealed class SgPending { public ObjectGuid Id; public int Age; }
        const int kSgPendingMax = 4096, kSgPerFrame = 64, kSgMaxAge = 600;
        static readonly List<SgPending> sSgPending = new List<SgPending>();
        static readonly Dictionary<ObjectGuid, bool> sSgMade = new Dictionary<ObjectGuid, bool>();

        static List<string> SgChain(GameObject g)
        {
            List<string> chain = new List<string>();
            for (Type t = g.GetType(); t != null && t != typeof(object); t = t.BaseType) chain.Add(t.Name);
            return chain;
        }

        // docs/389 S1a: class verdict once per Type (was a chain list + ~150 string compares per object per call)
        static readonly Dictionary<Type, CloudedSpawnGateCore.Verdict> sSgVerdict = new Dictionary<Type, CloudedSpawnGateCore.Verdict>();
        static int sSgCostObjs, sSgCostLook, sSgCostNext, sSgCostLines;
        static long sSgCostUs;
        static CloudedSpawnGateCore.Verdict SgVerdict(GameObject g)
        {
            Type t = g.GetType();
            CloudedSpawnGateCore.Verdict v;
            if (!sSgVerdict.TryGetValue(t, out v)) sSgVerdict[t] = v = CloudedSpawnGateCore.Of(SgChain(g));
            return v;
        }

        static bool SgExcluded(GameObject g) { return SgVerdict(g).Excluded; }

        // §105 class B: an exact kOneShot class (what SgClear takes)
        static bool SgOneShot(GameObject g, out bool madeOnly)
        {
            CloudedSpawnGateCore.Verdict v = SgVerdict(g);
            madeOnly = v.MadeOnly;
            return v.OneShot;
        }

        // a meteor's uncollected space rock: only the gate on a clouded lot takes it (SgStep), never the clear (Rodney 2026-12-30)
        static bool SgSpaceRock(GameObject g)
        {
            RockGemMetalBase r = g as RockGemMetalBase;
            return r != null && CloudedSpawnGateCore.SpaceRock(r.Guid.ToString(), r.Collected);
        }

        // class B on a lot: clearable now? Weeds sit slotted on their soil (EA's own parent), the rest follow the A test; rubble of a
        // live fire emergency is the job situation's (§105: C)
        static bool SgOneShotClearable(GameObject g, Lot lot, out bool hh)
        {
            hh = false;
            if (g is FireRubblePile && lot != null && lot.FireManager != null && lot.FireManager.EmergencyFireSituation != FireManager.FireSituationTypes.None) return false;
            SgRefHh(g, out hh);
            return CloudedSpawnGateCore.OneShotClearable(g.InInventory, g.Parent != null, g is Weeds, g.InUse, hh);
        }

        // EA's own removal where it has one: weeds through Plant.HasWeeds = false (Plant.cs:2868, destroys the slotted Weeds)
        static void SgDestroy(GameObject g)
        {
            Soil soil = g is Weeds ? g.Parent as Soil : null;
            Plant plant = soil != null ? soil.GetPlant() : null;
            if (plant != null && plant.HasWeeds) plant.HasWeeds = false;
            if (!g.HasBeenDestroyed) g.Destroy();
        }

        static ulong SgLotAt(Vector3 p)
        {
            LotLocation loc = LotLocation.Invalid;
            Lot lot = LotManager.GetLot(World.GetLotLocation(p, ref loc));
            return lot == null || lot.IsWorldLot ? 0 : lot.LotId;
        }

        // EA's delete test plus ours (CloudedSpawnGateCore.Clearable); hh = a household-exempt Sim is on its reference list
        static bool SgClearable(GameObject g, out bool hh)
        {
            SgRefHh(g, out hh);
            return CloudedSpawnGateCore.Clearable(g.InInventory, g.Parent != null, g.InUse, hh);
        }

        static readonly Dictionary<ulong, List<ulong>> sSgDue = new Dictionary<ulong, List<ulong>>();   // re-clouded lots whose clear waits for the page-in; value: Owed ids

        static string SgClearSkip(Lot lot)
        {
            try
            {
                Household hh = Household.ActiveHousehold;
                return CloudedSpawnGateCore.ClearSkip(hh != null, hh != null && hh.LotHome == lot, LotManager.ActiveLot == lot, hh != null && CldHeld(lot, hh, false) != CloudedCore.kNo);
            }
            catch (Exception) { return CloudedSpawnGateCore.ClearSkip(false, false, false, false); }
        }

        // before the born mark, or in the page-in check of a re-clouded lot (never before a re-cloud can be refused): destroy its spawns. spawned = CbSpawned() of this pass or null; owed = ids taken at the page-out or null.
        static int SgClear(Lot lot, Dictionary<ulong, bool> spawned, string via, List<ulong> owed)
        {
            if (!SgOn() || lot == null) return 0;
            uint lo = Lo(lot.LotId), hi = Hi(lot.LotId);
            int n = 0, m = 0, kept = 0, keptHh = 0, nat0 = CloudedIc.LotCount(lo, hi);
            bool hh = false;
            List<ObjectSpawner> sps = new List<ObjectSpawner>();
            List<GameObject> gone = new List<GameObject>();   // docs/370 §186: every spawn destroyed here, to leave its spawner's set
            List<ulong> goneIds = new List<ulong>();          // gone[i]'s id, read before the destroy (save-matrix matches by id)
            try
            {
                if (sSgSet == null) sSgSet = typeof(ObjectSpawner).GetField("mObjectSet", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                foreach (ObjectSpawner s in SgSpawners())
                {
                    if (s != null) sps.Add(s);
                    if (s == null || s.HasBeenDestroyed || SgLotAt(s.Position) != lot.LotId) continue;
                    IDictionary set = sSgSet == null ? null : sSgSet.GetValue(s) as IDictionary;
                    if (set == null || set.Count == 0) continue;
                    int sn = 0, mh = 0;
                    bool all = true;
                    foreach (object k in set.Keys)
                    {
                        GameObject g = k as GameObject;
                        if (g == null) continue;
                        sn++;
                        bool ex = SgExcluded(g) || SgSpaceRock(g);
                        if (CloudedSpawnGateCore.MemberKeeps(ex, !ex && SgClearable(g, out hh))) { all = false; if (hh) mh++; }
                    }
                    MethodInfo clear = s.GetType().GetMethod("ClearSpawnedObjects", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
                    if (!CloudedSpawnGateCore.ClearWhole(all, clear != null)) { kept += sn; keptHh += mh; continue; }
                    foreach (object k in set.Keys) { GameObject mg = k as GameObject; if (mg != null) { goneIds.Add(mg.ObjectId.Value); gone.Add(mg); } }
                    CbInvoke0(s, clear);
                    n += sn;
                }
                // fresh after an EA clear: the spawns of the child spawners it destroyed stay in no set, R2b still lists them
                if (n > 0 || spawned == null) spawned = CbSpawned();
                if (owed != null) foreach (ulong id in owed) spawned[id] = true;
                List<GameObject> drop = new List<GameObject>();
                foreach (ulong id in spawned.Keys)
                {
                    GameObject g = RcObj(id);
                    if (g == null || SgExcluded(g) || SgSpaceRock(g) || SgLotAt(g.Position) != lot.LotId) continue;
                    Plant plant = g is Soil ? ((Soil)g).GetPlant() : null;   // crystal plant on its spawned soil
                    bool hhPlant = false;
                    bool cl = SgClearable(g, out hh);
                    if (CloudedSpawnGateCore.SpawnKept(cl, plant != null, cl && plant != null && CloudedSpawnGateCore.Clearable(plant.InInventory, false, plant.InUse, SgRefHh(plant, out hhPlant))))
                    {
                        kept++; if (hh || hhPlant) keptHh++;
                        continue;
                    }
                    if (plant != null) drop.Add(plant);
                    drop.Add(g);
                }
                foreach (GameObject g in drop)
                {
                    try { if (!g.HasBeenDestroyed) { ulong id = g.ObjectId.Value; g.Destroy(); n++; goneIds.Add(id); gone.Add(g); } } catch (Exception) { PatchCounters()[6022]++; }
                }
                // §105 class B one-shots on the lot (Rodney 2026-12-07)
                List<GameObject> once = new List<GameObject>();
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    bool madeOnly;
                    if (g == null || g is Sim || g.HasBeenDestroyed || !CloudedSpawnGateCore.OneShotPick(SgOneShot(g, out madeOnly), madeOnly, sSgMade.ContainsKey(g.ObjectId))) continue;
                    if (SgLotAt(g.Position) != lot.LotId) continue;
                    if (!SgOneShotClearable(g, lot, out hh)) { kept++; if (hh) keptHh++; continue; }
                    once.Add(g);
                }
                foreach (GameObject g in once)
                {
                    try { if (!g.HasBeenDestroyed) { ulong id = g.ObjectId.Value; SgDestroy(g); m++; goneIds.Add(id); gone.Add(g); } } catch (Exception) { PatchCounters()[6022]++; }
                }
                SgUnspawn(sps, gone, lot.LotId);
            }
            catch (Exception) { PatchCounters()[6022]++; }   // what was destroyed stays destroyed; the mark reads the lot as it is
            PatchCounters()[6020] += n + m;
            // native-drop = the native lot list shrank by that many at once [inferred: Destroy -> World.RemoveObjectFromObjectManager is
            // synchronous, docs/76]; a drop below n + m means the mark / census below still counted a destroyed object
            int dropN = nat0 - CloudedIc.LotCount(lo, hi);
            sSgLast[lot.LotId] = new int[] { n, m, dropN };   // the check helper (CloudedSpawnGateCheck.cs) reads the seed lot's clear
            CbDiag(CloudedSpawnGateCore.ClearedLine(lot.LotId, n, m, via, kept, keptHh, dropN));
            if (gone.Count > 0) SgLogIds(lot.LotId, goneIds, gone, dropN == goneIds.Count);
            return n + m;
        }

        static int sSgRound;

        // the ids really destroyed by this clear, for save-matrix. A line the [UserDiag] cap drops leaves the list short of total=
        // all = the native lot list lost exactly these objects. EA's Destroy only queues the dispose, so HasBeenDestroyed is still false here
        // and on its own left the list empty (total=0 in every run)
        static void SgLogIds(ulong lot, List<ulong> ids, List<GameObject> gone, bool all)
        {
            try
            {
                List<ulong> dead = new List<ulong>();
                for (int i = 0; i < ids.Count && i < gone.Count; i++) if (all || gone[i].HasBeenDestroyed) dead.Add(ids[i]);
                foreach (string line in CloudedSpawnGateCore.IdLines(lot, ++sSgRound, dead)) CbDiag(line);
            }
            catch (Exception) { PatchCounters()[6022]++; }
        }

        static MethodInfo sSgRemoveFromSpawner;
        delegate void SgRemoveFn(GameObject g, bool updateSpawnAlarms);   // bound, not Invoke: RemoveObjectFromSpawner is swapped (SpawnFixHook)

        // docs/370 §186: a destroyed spawn leaves its spawner's set at once, through EA's own RemoveObjectFromSpawner (what ObjectDisposed
        // would call later). Destroy only queues the dispose [inferred: ClearSpawnedObjects destroys while enumerating that set], so the
        // re-cloud's page write and its Dangling walk still saw the dead spawn. Only objects SgClear destroyed (every one passed the
        // household / selected-Sim / in-use test above); an entry already gone is a no-op in EA's method.
        static void SgUnspawn(List<ObjectSpawner> sps, List<GameObject> gone, ulong lotId)
        {
            if (sps == null || gone.Count == 0) return;
            int un = 0, err = 0;
            try
            {
                if (sSgRemoveFromSpawner == null) sSgRemoveFromSpawner = typeof(ObjectSpawner).GetMethod("RemoveObjectFromSpawner", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(GameObject), typeof(bool) }, null);
                if (sSgRemoveFromSpawner == null) { CbDiag(CloudedSpawnGateCore.UnspawnLine(lotId, 0, -1)); return; }
                foreach (ObjectSpawner s in sps)
                {
                    if (s == null) continue;
                    IDictionary set = SgSet(s);
                    if (set == null || set.Count == 0) continue;
                    foreach (GameObject g in gone)
                    {
                        if (!set.Contains(g)) continue;
                        try { ((SgRemoveFn)Bind(typeof(SgRemoveFn), s, sSgRemoveFromSpawner))(g, true); un++; } catch (Exception) { err++; PatchCounters()[6022]++; }
                    }
                }
            }
            catch (Exception) { err++; PatchCounters()[6022]++; }
            CbDiag(CloudedSpawnGateCore.UnspawnLine(lotId, un, err));
        }

        static bool SgRefHh(GameObject g, out bool hh)
        {
            hh = false;
            List<Sim> refs = g.ReferenceList;
            if (refs != null) foreach (Sim s in refs) if (IsPlayerSim(s)) hh = true;   // IsPlayerSim, not HouseholdExempt: a clear is a cut, HouseholdToo never lifts it (docs/271)
            return hh;
        }

        // SpkPlaceHook, after EA's placement (or the spawnerskip ending): a spawn placed inside a clouded lot is destroyed.
        // Not while a page-in or its check passes run (sCdOwn): those spawns belong to the paging lot and R2b leaves them out.
        static void SgGate(ObjectSpawner sp, ref IGameObject retObj)
        {
            if (retObj == null || sCdOwn > 0 || !SgOn()) return;
            try
            {
                GameObject g = retObj as GameObject;
                if (g == null || g.HasBeenDestroyed || SgExcluded(g)) return;
                ulong lot = SgLotAt(g.Position);
                if (!CloudedSpawnGateCore.Blocks(sCdOwn > 0, lot, sCdOwn == 0 && lot != 0 && HpCloudedNpc(lot))) return;
                g.Destroy();
                retObj = null;
                SgBlockedAdd(lot, 0);
                FpoSpawnNote(lot, sp);   // docs/399 sec. 10.2 O1-c: replayed if the freeze is cancelled
            }
            catch (Exception) { PatchCounters()[6022]++; }
        }

        // docs/370 §116, SpawnFixHook.TrySpawnHook, before EA's SpawnObject: a spawner standing inside a clouded lot spawns
        // nothing, so nothing is created to be destroyed again. rerun2 (2026-12-07): two create-then-destroy blocks of a forced
        // InsectSpawner3 left two Sims3.Gameplay.Core.Null objects at one spot on the lot (objdiff extra, ids F87500F6124A0D00/
        // 0D30) and the page-in FAILed grew +3 [creator inferred: SpawnObject's pre-placement work (EP2 SpiritMaker, the MinorPet
        // behaviour state machine, the InsectJig) — none names a Null in the decompile]. SgGate stays for spawners outside the
        // lot that place into it. EA's UpdateSpawnAlarm (TriggerSpawn's next step) keeps the alarm going; kCloudedSpawnerCatchUp
        // replays it at page-in (sCdOwn > 0: never blocked there).
        static bool SgPreBlock(ObjectSpawner sp)
        {
            if (sp == null || sCdOwn > 0 || !SgOn()) return false;
            try
            {
                ulong lot = SgLotAt(sp.Position);
                if (!CloudedSpawnGateCore.Blocks(sCdOwn > 0, lot, sCdOwn == 0 && lot != 0 && HpCloudedNpc(lot))) return false;
                SgBlockedAdd(lot, 0);
                FpoSpawnNote(lot, sp);   // docs/399 sec. 10.2 O1-c: replayed if the freeze is cancelled
                return true;
            }
            catch (Exception) { PatchCounters()[6022]++; return false; }
        }

        static void SgBlockedAdd(ulong lot, int cls)
        {
            int[] k;
            if (!sSgBlocked.TryGetValue(lot, out k)) sSgBlocked[lot] = k = new int[2];
            k[cls]++;
            PatchCounters()[6021]++;
        }

        // CdHooks (Simulator.CreateObject / Objects.Clone): every script create; class B is told once the object is placed (SgStep)
        static void SgSaw(ObjectGuid g)
        {
            try
            {
                if (!SgOn() || g == ObjectGuid.InvalidObjectGuid || sCdOwn > 0 || sSgPending.Count >= kSgPendingMax) return;
                SgPending p = new SgPending();
                p.Id = g;
                sSgPending.Add(p);
            }
            catch (Exception) { }
        }

        // once a frame from CbStep (sim thread), before CdStep: a class B object placed inside a clouded lot is destroyed (EA's own
        // removal), so the create detector sees it gone and pages nothing in. Waits until the object is in the world (most are made
        // out of world, then placed), at most kSgMaxAge frames.
        static void SgStep()
        {
            if (sSgPending.Count == 0) return;
            if (!SgOn()) { sSgPending.Clear(); return; }
            long t0 = CbNowUs();
            int done0 = 0;
            for (int i = 0, done = 0; i < sSgPending.Count && done < kSgPerFrame; done++)
            {
                SgPending p = sSgPending[i];
                try
                {
                    GameObject o = GlobalFunctions.ConvertGuidToObject<GameObject>(p.Id);
                    if (o != null && !o.HasBeenDestroyed && CloudedSpawnGateCore.StepWait(o.InWorld, o.InInventory, o.InWorld || o.InInventory ? p.Age : ++p.Age, kSgMaxAge)) { i++; continue; }
                    bool madeOnly;
                    if (o != null && !o.HasBeenDestroyed && o.InWorld && !(o is Sim) && (SgOneShot(o, out madeOnly) || SgSpaceRock(o)))
                    {
                        if (madeOnly && sSgMade.Count < kSgPendingMax) sSgMade[o.ObjectId] = true;
                        ulong lot = SgLotAt(o.Position);
                        bool hh;
                        if (CloudedSpawnGateCore.Blocks(sCdOwn > 0, lot, sCdOwn == 0 && lot != 0 && HpCloudedNpc(lot)) && SgOneShotClearable(o, LotManager.GetLot(lot), out hh))
                        {
                            SgDestroy(o);
                            SgBlockedAdd(lot, 1);
                        }
                    }
                }
                catch (Exception) { PatchCounters()[6022]++; }
                sSgPending.RemoveAt(i);
                done0 = done + 1;
            }
            SgCost(done0, CbNowUs() - t0);
        }

        // docs/389 R2: one summary line per 60 s of polling (objects stepped, verdict lookups, us), at most 200 per session
        static void SgCost(int objs, long us)
        {
            sSgCostObjs += objs; sSgCostLook += objs; sSgCostUs += us;
            int now = System.Environment.TickCount;
            if (sSgCostNext == 0) { sSgCostNext = now + 60000; return; }
            if (now - sSgCostNext < 0) return;
            sSgCostNext = now + 60000;
            if (sSgCostLines++ < 200) CbDiag("clouded: cost spawngate-step lot=0x0 n=" + sSgCostObjs + " cmp=" + sSgCostLook + " icalls=0 us=" + sSgCostUs);
            sSgCostObjs = 0; sSgCostLook = 0; sSgCostUs = 0;
        }

        // world quit (CdQuit): a clean slate
        static void SgReset() { sSgPending.Clear(); sSgMade.Clear(); sSgBlocked.Clear(); sSgLast.Clear(); sSgDue.Clear(); sSgPagedBlocked.Clear(); sSgVerdict.Clear(); sSgChkLot = 0; sSgBlockLot = 0; sSgBlockWorldDelta = -1; sSgKeepLot = 0; sSgKeepAsh = null; }

        // CbPageIn, the lot is in: how many spawns (A) and one-shots (B) the gate blocked while it was clouded (one line per lot, also 0)
        static void SgPagedIn(ulong id)
        {
            if (!SgOn()) return;
            int[] k; sSgBlocked.TryGetValue(id, out k); sSgBlocked.Remove(id);
            sSgPagedBlocked[id] = new int[] { k == null ? 0 : k[0], k == null ? 0 : k[1] };
            CbDiag(CloudedSpawnGateCore.BlockedLine(id, k == null ? 0 : k[0], k == null ? 0 : k[1]));
        }
    }
}
