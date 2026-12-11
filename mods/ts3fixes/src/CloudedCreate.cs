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
    //   (CloudedNative.LotCount, the lot object vector) is compared with the last look; a rise with new script objects reports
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
        const int kCdFirst = 3, kCdMaxAge = 600, kCdPendingMax = 4096, kCdPerFrame = 64, kCdFrames = 14;
        static readonly List<CdPending> sCdPending = new List<CdPending>();
        static readonly Dictionary<string, int> sCdKeys = new Dictionary<string, int>();      // "class creator path" -> sightings
        static readonly Dictionary<ulong, bool> sCdHitLots = new Dictionary<ulong, bool>();
        static readonly List<ulong> sCdPage = new List<ulong>();                               // lots to page in (fail-closed)
        static readonly Dictionary<ObjectGuid, bool> sCdSeen = new Dictionary<ObjectGuid, bool>();  // reported or ours: the vector check skips them
        static readonly Dictionary<ulong, int> sCdVec = new Dictionary<ulong, int>();          // born lot -> native count at the last look
        static readonly Dictionary<ulong, Dictionary<ObjectGuid, bool>> sCdVecObjs = new Dictionary<ulong, Dictionary<ObjectGuid, bool>>();
        static readonly Dictionary<ulong, bool> sCdBorn = new Dictionary<ulong, bool>();
        static int sCdBornN = -1, sCdOwn, sCdTotal, sCdPageIns, sCdDropped;
        static bool sCdPlay, sCdSeenOff;
        static long sCdNextVec, sCdNextSum;

        static void ApplyCloudedCreate()
        {
            if (!Instantiator.kCloudedCreateDetect) return;
            TunedLog("cloudedcreatedetect", Patch(typeof(Sims3.SimIFace.Simulator), "CreateObject", new Type[] { typeof(ResourceKey), typeof(Hashtable), typeof(Sims3.SimIFace.Simulator.ObjectInitParameters) },
                typeof(CdHooks), "CreateHook", "CreateOrig"), "Simulator.CreateObject");
            TunedLog("cloudedcreatedetect", Patch(typeof(Sims3.SimIFace.Objects), "Clone", new Type[] { typeof(ObjectGuid) }, typeof(CdHooks), "CloneHook", "CloneOrig"), "Objects.Clone");
        }

        public static class CdHooks
        {
            public static ObjectGuid CreateHook(ResourceKey key, Hashtable data, Sims3.SimIFace.Simulator.ObjectInitParameters init)
            {
                ObjectGuid g = CreateOrig(key, data, init);
                CdSaw(g);
                return g;
            }
            public static ObjectGuid CreateOrig(ResourceKey key, Hashtable data, Sims3.SimIFace.Simulator.ObjectInitParameters init) { return ObjectGuid.InvalidObjectGuid; } // receives Simulator.CreateObject's original body
            public static ObjectGuid CloneHook(ObjectGuid id)
            {
                ObjectGuid g = CloneOrig(id);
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
                if (!Instantiator.kCloudedCreateDetect || g == ObjectGuid.InvalidObjectGuid || CbCount() <= 0) return;
                if (sCdOwn > 0) { if (sCdSeen.Count < kCdPendingMax) sCdSeen[g] = true; return; }
                if (sCdPending.Count >= kCdPendingMax) { sCdDropped++; return; }
                CdPending p = new CdPending();
                p.Id = g; p.Creator = CdCreator();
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

        // born set as a lookup, rebuilt when the native count changes (it only shrinks within a world)
        static bool CdClouded(ulong id)
        {
            int n = CbCount();
            if (n != sCdBornN)
            {
                sCdBorn.Clear();
                for (int i = 0; i < n; i++) sCdBorn[CloudedNative.Id(i)] = true;
                sCdBornN = n;
            }
            return id != 0 && sCdBorn.ContainsKey(id);
        }

        static void CdHit(ulong lot, string cls, string creator, string path, ObjectGuid g)
        {
            if (g != ObjectGuid.InvalidObjectGuid) sCdSeen[g] = true;
            sCdTotal++;
            sCdHitLots[lot] = true;
            string key = CloudedCore.CreateKey(cls, creator, path);
            bool first = !sCdKeys.ContainsKey(key);
            if (CloudedCore.FirstN(sCdKeys, key, kCdFirst)) CbDiag(CloudedCore.CreateLine(lot, cls, creator, path, sCdPlay ? "play" : "load"));
            if (first && !sCdSeenOff)
            {
                try { CloudedNative.Seen(key); }
                catch (Exception) { sCdSeenOff = true; CbDiag("clouded-create: seen file off (native has no CloudedNative.Seen)"); }
            }
            if (!sCdPage.Contains(lot)) sCdPage.Add(lot);
        }

        static void CdSummary(string when)
        {
            Dictionary<string, int> top = new Dictionary<string, int>();
            foreach (KeyValuePair<string, int> kv in sCdKeys) top[kv.Key.Replace(' ', '|')] = kv.Value;
            CbDiag(CloudedCore.CreateSummary(when, sCdTotal, sCdKeys.Count, sCdHitLots.Count, sCdPageIns, sCdPending.Count, sCdDropped, CloudedCore.TopTokens(top, 8)));
        }

        static void CdReset()
        {
            sCdPending.Clear(); sCdKeys.Clear(); sCdHitLots.Clear(); sCdPage.Clear(); sCdSeen.Clear(); sCdVec.Clear(); sCdVecObjs.Clear();
            sCdBornN = -1; sCdTotal = sCdPageIns = sCdDropped = 0; sCdPlay = false; sCdNextVec = sCdNextSum = 0;
        }

        // world quit: the last summary, then a clean slate (the own-op depth stays: a quit inside a page-in unwinds it)
        static void CdQuit()
        {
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
                if (v == CloudedCore.kCdDrop && alive && !inWorld) sCdDropped++;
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
                int c = CloudedNative.LotCount(Lo(id), Hi(id)), prev;
                if (!sCdVec.TryGetValue(id, out prev)) prev = -1;
                sCdVec[id] = c;
                Lot lot = LotManager.GetLot(id);
                if (lot == null) continue;
                Dictionary<ObjectGuid, bool> was;
                bool baseline = !sCdVecObjs.TryGetValue(id, out was);
                if (!baseline && (c <= prev || prev < 0)) continue;   // the script objects are listed only on a rise (and once as the baseline)
                Dictionary<ObjectGuid, bool> objs = new Dictionary<ObjectGuid, bool>();
                List<GameObject> fresh = new List<GameObject>();
                int sims = 0;
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null) continue;
                    if (g is Sim) { sims++; continue; }
                    objs[g.ObjectId] = true;
                    if (!baseline && !was.ContainsKey(g.ObjectId) && !sCdSeen.ContainsKey(g.ObjectId)) fresh.Add(g);
                }
                sCdVecObjs[id] = objs;
                int v = CloudedCore.VectorVerdict(baseline ? -1 : prev, c, fresh.Count, sims);
                if (v == 1) foreach (GameObject g in fresh) CdHit(id, g.GetType().Name, "unknown", "vector", g.ObjectId);
                if (v == 2) CdHit(id, "native-only", "native", "native", ObjectGuid.InvalidObjectGuid);
            }
        }

        // inside CbStep's must-load section: one detector page-in per frame, before the background fill
        static bool CdPageOne()
        {
            while (sCdPage.Count > 0)
            {
                ulong id = sCdPage[0]; sCdPage.RemoveAt(0);
                if (!CdClouded(id) || CbBackedOff(id)) continue;
                if (CbPageIn(id, "clouded-create")) sCdPageIns++;
                return true;
            }
            return false;
        }
    }
}
