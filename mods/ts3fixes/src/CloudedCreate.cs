using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cloudedcreatedetect (docs/370 §49; tuning kCloudedCreateDetect, default off; needs cloudedborn's native born set):
    // root creation detector for clouded lots. Detector only: it never destroys, moves or defers an object.
    // - Managed choke points [verified, decompiled 1.67]: every script create reaches Sims3.SimIFace.Simulator.CreateObject
    //   (ResourceKey, Hashtable, ObjectInitParameters) (the 1- and 2-arg overloads call it; GlobalFunctions' three create
    //   bodies, CASLogic and BuyController call it; its ISimulator field is private), and Sims3.SimIFace.Objects.Clone (no EA
    //   caller; CC may call it). Both are swapped (tuning-gated, ApplyTuned). While born lots exist and the call is not one of
    //   our own ops (page-in, replay checks, harness spawn: sCdOwn), the guid and its creator (first stack frame below the
    //   create plumbing) go to a pending list; once the object is in the world its LotCurrent decides (CloudedCore.CreateVerdict).
    // - Every creator, native ones included: the lot vector check. Once a second each born lot's native object count
    //   (CloudedIc.LotCount, the lot object vector) is compared with the last look; a rise with new script objects reports
    //   them (path=vector, creator unknown), a rise with none and no Sim on the lot reports a native-only object (path=native).
    // - A hit logs `clouded-create: lot= class= creator= path= phase=` (first kCdFirst per key, then counted), sends each new
    //   (class, creator, path) once per session to lw\clouded\clouded-create-seen.txt (native, never in a save), and queues
    //   the lot for page-in at the next safe point (fail-closed: the object then sits on a loaded lot). Summary line at the
    //   world-load end, every 10 min and at world quit. Household lots are never born (the mark refuses them), so nothing a
    //   household owns is touched; the page-in is the same as a must-load.
    // Cost: off = one swapped frame per create plus a bool; on with no born lot left = one native call per create; on with
    // born lots = one stack walk per create, one lookup per placed object, one native count per born lot a second.
    public static partial class Fixes
    {
        sealed class CdPending { public ObjectGuid Id; public string Creator; public int Age; }
        // shortcut: pending cap 32768 (was 4096; ~1 MB worst case in the 32-bit process), enough for a world session; a full list drops a create but logs it per lot (docs/370 §196); raise if `dropped lot=` shows the cap
        const int kCdFirst = 3, kCdMaxAge = 600, kCdPendingMax = 32768, kCdPerFrame = 64, kCdFrames = 14;
        static readonly List<CdPending> sCdPending = new List<CdPending>();
        static readonly Dictionary<string, int> sCdKeys = new Dictionary<string, int>();      // "class creator path" -> sightings
        static readonly Dictionary<ulong, bool> sCdHitLots = new Dictionary<ulong, bool>();
        static readonly Dictionary<ulong, bool> sCdForeign = new Dictionary<ulong, bool>();   // lots with an object EA's ensure step did not make (CdPlaceholders)
        static readonly List<ulong> sCdPage = new List<ulong>();                               // lots to page in (fail-closed)
        static readonly Dictionary<ObjectGuid, bool> sCdSeen = new Dictionary<ObjectGuid, bool>();  // reported or ours: the vector check skips them
        static readonly Dictionary<ulong, int> sCdVec = new Dictionary<ulong, int>();          // born lot -> native count at the last look
        static readonly Dictionary<ulong, Dictionary<ObjectGuid, bool>> sCdVecObjs = new Dictionary<ulong, Dictionary<ObjectGuid, bool>>();
        static readonly Dictionary<ulong, bool> sCdBorn = new Dictionary<ulong, bool>();
        static int sCdBornN = -1, sCdOwn, sCdTotal, sCdPageIns, sCdDropped;
        static readonly Dictionary<ulong, int> sCdDropLots = new Dictionary<ulong, int>();   // docs/370 §196: dropped creates per lot (0 = unknown)
        static bool sCdPlay, sCdSeenOff;
        static long sCdNextVec, sCdNextSum;

        static void ApplyCloudedCreate()
        {
            if (!Instantiator.kCloudedCreateDetect && !Instantiator.kCloudedSpawnGate) return;   // §106: the spawn gate blocks class B creates through the same swap
            TunedLog("cloudedcreatedetect", Patch(typeof(Sims3.SimIFace.Simulator), "CreateObject", new Type[] { typeof(ResourceKey), typeof(Hashtable), typeof(Sims3.SimIFace.Simulator.ObjectInitParameters) },
                typeof(CdHooks), "CreateHook", "CreateOrig"), "Simulator.CreateObject");
            TunedLog("cloudedcreatedetect", Patch(typeof(Sims3.SimIFace.Objects), "Clone", new Type[] { typeof(ObjectGuid) }, typeof(CdHooks), "CloneHook", "CloneOrig"), "Objects.Clone");
        }

        public static class CdHooks
        {
            public static ObjectGuid CreateHook(ResourceKey key, Hashtable data, Sims3.SimIFace.Simulator.ObjectInitParameters init)
            {
                ObjectGuid g = CreateOrig(key, data, init);
                WsMade(g);
                SgSaw(g);
                CdSaw(g);
                return g;
            }
            public static ObjectGuid CreateOrig(ResourceKey key, Hashtable data, Sims3.SimIFace.Simulator.ObjectInitParameters init) { return ObjectGuid.InvalidObjectGuid; } // receives Simulator.CreateObject's original body
            public static ObjectGuid CloneHook(ObjectGuid id)
            {
                ObjectGuid g = CloneOrig(id);
                WsMade(g);
                SgSaw(g);
                CdSaw(g);
                return g;
            }
            public static ObjectGuid CloneOrig(ObjectGuid id) { return ObjectGuid.InvalidObjectGuid; } // receives Objects.Clone's original body
        }

        // O(1) while no born lot is left: the switch, then one native count
        static void CdSaw(ObjectGuid g)
        {
            try
            {
                bool on = Instantiator.kCloudedCreateDetect, valid = g != ObjectGuid.InvalidObjectGuid;
                int act = CloudedCreateCore.Saw(on, valid, on && valid ? CbCount() : 0, sCdOwn > 0, sCdPending.Count, kCdPendingMax);   // CbCount only past the bool (off = no icall)
                if (act == CloudedCreateCore.kIgnore) return;
                if (act == CloudedCreateCore.kOwn) { if (sCdSeen.Count < kCdPendingMax) sCdSeen[g] = true; else TkpSeenFull(); return; }   // §242: a full set is counted and pruned (cloudedtokenprune)
                if (act == CloudedCreateCore.kDrop) { sCdDropped++; CloudedCreateCore.DropNote(sCdDropLots, 0); return; }
                CdPending p = new CdPending();
                p.Id = g; p.Creator = CdCreator(); MgCreatorNote(g, p.Creator);
                sCdPending.Add(p);
            }
            catch (Exception) { }
        }

        static string CdCreator()
        {
            System.Diagnostics.StackTrace st = new System.Diagnostics.StackTrace(2, false);
            int n = Math.Min(st.FrameCount, kCdFrames);
            string[] types = new string[n], methods = new string[n];
            for (int i = 0; i < n; i++)
            {
                MethodBase m = st.GetFrame(i).GetMethod();
                types[i] = m != null && m.DeclaringType != null ? m.DeclaringType.FullName : null;
                methods[i] = m != null ? m.Name : null;
            }
            return CloudedCore.CreatorOf(types, methods);
        }

        // a re-clouded lot starts a fresh vector baseline: the one from its first clouded life made every object still there
        // mid-drop a "create" (bp-bornscript-save c1207r1: 79 hits, a clouded-create page-in that flushed the sliced drop)
        static void CdForget(ulong id) { sCdVec.Remove(id); sCdVecObjs.Remove(id); }

        // born set as a lookup, rebuilt when the native count or (ic version >= 8) the set generation changes: a page-in and a
        // re-cloud in between keep the count but change the rows (docs/389 N1); older ts3native: Gen() is 0, the count alone decides
        static uint sCdBornGen;
        static bool CdClouded(ulong id)
        {
            int n = CbCount();
            uint gen = CloudedIc.Gen();
            if (n != sCdBornN || gen != sCdBornGen)
            {
                sCdBornGen = gen;
                sCdBorn.Clear();
                for (int i = 0; i < n; i++) sCdBorn[CloudedIc.Id(i)] = true;
                sCdBornN = n;
            }
            return id != 0 && sCdBorn.ContainsKey(id);
        }

        static void CdHit(ulong lot, string cls, string creator, string path, ObjectGuid g)
        {
            if (g != ObjectGuid.InvalidObjectGuid) sCdSeen[g] = true;
            sCdTotal++;
            sCdHitLots[lot] = true;
            if (CloudedCreateCore.Foreign(creator, path)) sCdForeign[lot] = true;
            string key = CloudedCore.CreateKey(cls, creator, path);
            bool first = !sCdKeys.ContainsKey(key);
            if (CloudedCore.FirstN(sCdKeys, key, kCdFirst)) CbDiag(CloudedCore.CreateLine(lot, cls, creator, path, sCdPlay ? "play" : "load"));
            if (first && !sCdSeenOff)
            {
                try { CloudedIc.Seen(key); }
                catch (Exception) { sCdSeenOff = true; CbDiag("clouded-create: seen file off (native has no CloudedIc.Seen)"); }
            }
            if (!sCdPage.Contains(lot)) sCdPage.Add(lot);
        }

        static ulong CdDropLot(GameObject o)
        {
            try { return SgLotAt(o.Position); } catch (Exception) { return 0; }
        }

        static void CdSummary(string when)
        {
            foreach (KeyValuePair<ulong, int> kv in sCdDropLots) CbDiag(CloudedCreateCore.DropLine(kv.Key, kv.Value));
            sCdDropLots.Clear();
            Dictionary<string, int> top = new Dictionary<string, int>();
            foreach (KeyValuePair<string, int> kv in sCdKeys) top[kv.Key.Replace(' ', '|')] = kv.Value;
            CbDiag(CloudedCore.CreateSummary(when, sCdTotal, sCdKeys.Count, sCdHitLots.Count, sCdPageIns, sCdPending.Count, sCdDropped, CloudedCore.TopTokens(top, 8)));
        }

        static void CdReset()
        {
            sCdPending.Clear(); sCdDropLots.Clear(); sCdKeys.Clear(); sCdHitLots.Clear(); sCdForeign.Clear(); sCdPage.Clear(); sCdSeen.Clear(); sCdVec.Clear(); sCdVecObjs.Clear();
            sCdBornN = -1; sCdTotal = sCdPageIns = sCdDropped = 0; sCdPlay = false; sCdNextVec = sCdNextSum = 0;
        }

        // world quit: the last summary, then a clean slate (the own-op depth stays: a quit inside a page-in unwinds it)
        static void CdQuit()
        {
            SgReset();
            if (!Instantiator.kCloudedCreateDetect) return;
            if (sCdTotal > 0 || sCdPlay) CdSummary("quit");
            CdReset();
        }

        // once a frame from CbStep (sim thread): resolve placed objects, the lot vector check once a second, summaries
        static void CdStep()
        {
            if (!Instantiator.kCloudedCreateDetect) return;
            long now = CbNowUs();
            if (!sCdPlay && GameStates.IsLiveState) { sCdPlay = true; CdSummary("world-load-end"); sCdNextSum = now + 600000000; }
            else if (sCdPlay && now >= sCdNextSum) { sCdNextSum = now + 600000000; CdSummary("10min"); }
            if (CbCount() <= 0) { sCdPending.Clear(); sCdPage.Clear(); return; }
            for (int i = 0, done = 0; i < sCdPending.Count && done < kCdPerFrame; done++)
            {
                CdPending p = sCdPending[i];
                GameObject o = null;
                try { o = GlobalFunctions.ConvertGuidToObject<GameObject>(p.Id); } catch (Exception) { }
                bool alive = o != null && !o.HasBeenDestroyed, inWorld = alive && o.InWorld;
                Lot lot = inWorld ? o.LotCurrent : null;
                ulong id = lot != null && !lot.IsWorldLot ? lot.LotId : 0;
                int v = CloudedCore.CreateVerdict(alive, sCdSeen.ContainsKey(p.Id), inWorld, id, CdClouded(id), ++p.Age, kCdMaxAge);
                if (v == CloudedCore.kCdWait) { i++; continue; }
                if (v == CloudedCore.kCdDrop && alive && !inWorld) { sCdDropped++; CloudedCreateCore.DropNote(sCdDropLots, CdDropLot(o)); }
                if (v == CloudedCore.kCdHit) CdHit(id, o.GetType().Name, p.Creator, "managed", p.Id);
                sCdPending.RemoveAt(i);
            }
            if (now >= sCdNextVec) { sCdNextVec = now + 1000000; CdVector(); }
        }

        static void CdVector()
        {
            CdClouded(0);
            foreach (ulong id in new List<ulong>(sCdBorn.Keys))
            {
                int c = CloudedIc.LotCount(Lo(id), Hi(id)), prev;
                if (!sCdVec.TryGetValue(id, out prev)) prev = -1;
                sCdVec[id] = c;
                Lot lot = LotManager.GetLot(id);
                if (lot == null) continue;
                Dictionary<ObjectGuid, bool> was;
                bool baseline = !sCdVecObjs.TryGetValue(id, out was);
                if (!CloudedCreateCore.VectorLook(baseline, prev, c)) continue;   // the script objects are listed only on a rise (and once as the baseline)
                Dictionary<ObjectGuid, bool> objs = new Dictionary<ObjectGuid, bool>();
                List<GameObject> fresh = new List<GameObject>();
                int sims = 0;
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null) continue;
                    if (g is Sim) { sims++; continue; }
                    objs[g.ObjectId] = true;
                    if (CloudedCreateCore.Fresh(baseline, !baseline && was.ContainsKey(g.ObjectId), sCdSeen.ContainsKey(g.ObjectId))) fresh.Add(g);
                }
                sCdVecObjs[id] = objs;
                int v = CloudedCore.VectorVerdict(baseline ? -1 : prev, c, fresh.Count, sims);
                if (v == 1) foreach (GameObject g in fresh) CdHit(id, g.GetType().Name, "unknown", "vector", g.ObjectId);
                if (v == 2) CdHit(id, "native-only", "native", "native", ObjectGuid.InvalidObjectGuid);
            }
        }

        static bool CdPlaceholders(ulong id)
        {
            Lot lot = LotManager.GetLot(id);
            bool known;
            CbScopeHousehold(out known);
            return lot != null && CloudedCreateCore.Placeholders(CslDeferred(id), lot.Household != null, known, sCdForeign.ContainsKey(id),
                CloudedCore.WorldContentOnly(CloudedIc.LotCount(Lo(id), Hi(id)), CbEnsureObjects(lot).Count, CbPonds(lot).Count));
        }

        // inside CbStep's must-load section: one detector page-in per frame, before the background fill
        static bool CdPageOne()
        {
            while (sCdPage.Count > 0)
            {
                ulong id = sCdPage[0]; sCdPage.RemoveAt(0);
                if (!CloudedCreateCore.PageOne(CdClouded(id), CbBackedOff(id), CdPlaceholders(id))) continue;   // a later create queues the lot again
                if (CbPageIn(id, "clouded-create")) sCdPageIns++;
                return true;
            }
            return false;
        }
    }
}
