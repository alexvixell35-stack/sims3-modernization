using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // A resort's hired Sims and uniforms (ResortWorker.mWorkerInfo, saved by EA per object id) survive the lot going out. Every
    // resort, household-owned included: nothing is changed in a record, EA's delete is only held back. docs/handoff/resort-staff-1228.md
    public static partial class Fixes
    {
        static readonly FieldInfo sRsfInfo = typeof(ResortWorker).GetField("mWorkerInfo", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly ResortStaffCore sRsf = new ResortStaffCore();
        static int sRsfKept, sRsfMoved, sRsfGone;
        static int sRsfHeld;   // kept records of the harness-hired posts: their own log cap, so other resorts cannot use up the test's

        static bool RsfOn() { return ShortcutOn("cloudedresortstaff"); }

        static void ApplyCloudedResortStaff()
        {
            if (sRsfInfo == null) { DiagLine("resortstaff: ResortWorker.mWorkerInfo not found, hooks off"); return; }
            Patch(typeof(ResortWorker), "UnregisterObject", new Type[] { typeof(ObjectGuid) }, typeof(RsfIdHook), "UnregisterHook", "UnregisterOrig");
            Patch(typeof(ResortWorker), "UnregisterObject", new Type[] { typeof(GameObject) }, typeof(RsfObjectHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(Service), "IsSimAssignedTask", new Type[] { typeof(SimDescription) }, typeof(RsfTaskHook), "TaskHook", "TaskOrig");
        }

        // world load: the lots left out, with the ids of the mark; quit: nothing is out
        static void RsfWorld(bool born)
        {
            sRsf.Clear(); sRsfRec.Clear(); sRsfKept = sRsfMoved = sRsfGone = sRsfHeld = 0;
            int n = born ? CbCount() : 0;
            for (int i = 0; i < n; i++) { ulong lot = CloudedIc.Id(i); List<ulong> ids; sCiMark.TryGetValue(lot, out ids); sRsf.Out(lot, ids); }
            if (born && RsfOn()) RsfNoteOut();
        }

        // The record of every post that is out, as it was. NRaas takes a missing post for a deleted one: Overwatch (world load) and every
        // module's Sim disposal swap the record for an empty one, and Register disposes of the hired Sim (RsfTaskHook).
        static readonly Dictionary<ulong, ResortWorker.WorkerInfo> sRsfRec = new Dictionary<ulong, ResortWorker.WorkerInfo>();

        static void RsfNoteOut()
        {
            if (sRsf.Count == 0 && CbCount() == 0) return;
            foreach (ResortWorker w in RsfServices())
            {
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = RsfRecords(w);
                if (all == null) continue;
                foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> e in all) if (GameObject.GetObject(e.Key) == null) sRsfRec[e.Key.Value] = e.Value;
            }
        }

        static void RsfPutBack(Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all, ObjectGuid id)
        {
            ResortWorker.WorkerInfo was, now;
            if (!sRsfRec.TryGetValue(id.Value, out was) || !all.TryGetValue(id, out now) || now == was) return;
            all[id] = was;
            DiagLine("resortstaff: put back id=0x" + id.Value.ToString("X16") + " hired=0x" + was.DesiredSimDescriptionID.ToString("X16") + " over=0x" + now.DesiredSimDescriptionID.ToString("X16"));
        }

        static Dictionary<ObjectGuid, ResortWorker.WorkerInfo> RsfRecords(ResortWorker w)
        {
            return w == null || sRsfInfo == null ? null : sRsfInfo.GetValue(w) as Dictionary<ObjectGuid, ResortWorker.WorkerInfo>;
        }

        // EA's EndService for a record, except that the Sim leaves in EA's own one-shot task: SetToLeave can reach a sleep (it queues
        // an interaction, whose events may), and then no method of ours may be on the stack. EA's body finds no shift and returns.
        static void RsfEndShift(ResortWorker w, ResortWorker.WorkerInfo info)
        {
            ServiceSituation s = info.Situation;
            if (s == null) return;
            SimDescription d = SimDescription.Find(info.CurrentSimDescriptionID);
            if (d != null && w.IsServiceAssigned(d)) Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(s.SetToLeave));
            info.Situation = null; info.CurrentSimDescriptionID = 0; info.CurrentShift = 0;
        }

        // true = the record stays; else the caller runs EA's delete
        static bool RsfUnregister(ResortWorker w, ObjectGuid id, bool dispose)
        {
            Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = RsfRecords(w);
            ResortWorker.WorkerInfo info;
            if (!RsfOn() || all == null || !all.TryGetValue(id, out info)) return false;   // off: EA only, no shift ended here
            RsfEndShift(w, info);
            bool keep = dispose ? sRsf.KeepOnDispose(id.Value) : sRsf.KeepOnPass(GameObject.GetObject(id) != null, CbCount() > 0);
            if (keep && sRsfRec.ContainsKey(id.Value)) RsfPutBack(all, id); else if (keep) sRsfRec[id.Value] = info;
            bool mine = false;
            foreach (RsfHire h in sRsfHires.Values) if (h.Id == id.Value) mine = true;
            if (keep && (mine ? ++sRsfHeld : ++sRsfKept) <= 20) CbDiag("resortstaff: kept id=0x" + id.Value.ToString("X16") + " hired=0x" + info.DesiredSimDescriptionID.ToString("X16") + (dispose ? " drop" : " pass"));
            return keep;
        }

        static List<ResortWorker> RsfServices()
        {
            List<ResortWorker> r = new List<ResortWorker>();
            if (Services.AllServices != null) foreach (Service s in Services.AllServices) { ResortWorker w = s as ResortWorker; if (w != null) r.Add(w); }
            return r;
        }

        // a collision pair of a page-in (CiResPageIn)
        static void RsfMove(ulong from, ulong to)
        {
            RgMove(from, to);   // CloudedResortGuests.cs, own switch
            if (!RsfOn()) return;
            foreach (RsfHire h in sRsfHires.Values) if (h.Id == from) h.Id = to;
            foreach (ResortWorker w in RsfServices())
            {
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = RsfRecords(w);
                ResortWorker.WorkerInfo old;
                if (all != null) RsfPutBack(all, new ObjectGuid(from));
                if (all == null || !ResortStaffCore.Move(all, new ObjectGuid(from), new ObjectGuid(to), out old)) continue;
                sRsfMoved++; sRsfRec.Remove(from);
                if (old != null) RsfEndShift(w, old);
                GameObject g = GameObject.GetObject(new ObjectGuid(from));   // the id's new holder may be a post too: it gets its own empty record
                if (g != null && g.ResortStaffedObjectComponent != null) w.RegisterObject(g);
                DiagLine("resortstaff: moved 0x" + from.ToString("X16") + " -> 0x" + to.ToString("X16"));
            }
        }

        // after a page-in that brought the lot in, collision pairs moved first: after a whole one, records of objects that did not
        // come back go; a short one removes nothing (a retry or repair may still bring them)
        static void RsfPageIn(ulong lot, bool whole)
        {
            RgPageIn(lot, whole);   // CloudedResortGuests.cs, own switch
            List<ulong> ids = sRsf.In(lot, whole, v => GameObject.GetObject(new ObjectGuid(v)) != null);
            if (RsfOn()) RsfBackIn();
            if (ids.Count == 0 || !RsfOn()) return;
            try
            {
                foreach (ResortWorker w in RsfServices())
                {
                    Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = RsfRecords(w);
                    if (all == null || all.Count == 0) continue;
                    foreach (ulong v in ids)
                    {
                        ObjectGuid id = new ObjectGuid(v);
                        ResortWorker.WorkerInfo info;
                        if (!all.TryGetValue(id, out info) || GameObject.GetObject(id) != null) continue;
                        RsfEndShift(w, info);
                        all.Remove(id);
                        sRsfRec.Remove(v);
                        sRsfGone++;
                        DiagLine("resortstaff: object 0x" + v.ToString("X16") + " did not come back, record removed");
                    }
                }
            }
            catch (Exception x) { DiagLine("resortstaff: page-in lot=0x" + lot.ToString("X16") + " threw " + x.GetType().Name); }
        }

        // posts that are in the world again: their own record, whatever replaced it meanwhile
        static void RsfBackIn()
        {
            foreach (ulong v in new List<ulong>(sRsfRec.Keys))
            {
                ObjectGuid id = new ObjectGuid(v);
                if (GameObject.GetObject(id) == null) continue;
                foreach (ResortWorker w in RsfServices()) { Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = RsfRecords(w); if (all != null) RsfPutBack(all, id); }
                sRsfRec.Remove(v);
            }
        }

        // hired for a post that is out
        static bool RsfHiredAway(SimDescription d)
        {
            if (d == null || sRsfRec.Count == 0 || !RsfOn()) return false;
            foreach (KeyValuePair<ulong, ResortWorker.WorkerInfo> e in sRsfRec)
                if (e.Value.DesiredSimDescriptionID == d.SimDescriptionId && GameObject.GetObject(new ObjectGuid(e.Key)) == null) return true;
            return false;
        }

        // harness op "resort-staff": every record, for the before / out / after comparison
        static string RsfCheck()
        {
            int n = 0;
            foreach (ResortWorker w in RsfServices())
            {
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = RsfRecords(w);
                if (all == null) continue;
                foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> e in all)
                {
                    n++;
                    DiagLine("resortstaff: record " + w.GetType().Name + " id=0x" + e.Key.Value.ToString("X16") + " hired=0x" + e.Value.DesiredSimDescriptionID.ToString("X16")
                        + " custom=" + e.Value.IsUsingCustomUniform + " uniform=" + e.Value.AssignedUniformIndex + " found=" + (GameObject.GetObject(e.Key) != null));
                }
            }
            string v = "resortstaff: on=" + RsfOn() + " records " + n + " lots-out " + sRsf.Count + " kept " + sRsfKept + " moved " + sRsfMoved + " gone " + sRsfGone;
            string posts = RsfPosts(0);
            DiagLine(v);
            DiagLine("resortstaff: posts" + posts);
            return v + posts;
        }

        // Harness ops resort-hire / resort-pass / resort-sell (test world only). post = p1 | p2 | p3 | bar | desk | stand | 0x<object id>.
        // The hires stay over a world load of the same game run, so a later step can compare against them.
        sealed class RsfHire { public ulong Id, Sim, Lot; public int Uniform; }
        static readonly Dictionary<string, RsfHire> sRsfHires = new Dictionary<string, RsfHire>();
        delegate bool RsfPassFn(ref ServiceSituation situation, ref Lot lot, ref Sim sim);

        static string RsfHarness(string op)
        {
            string v;
            try
            {
                string[] a = op.Split(':');
                if (a[0] == "resort-hire" && a.Length == 4) v = RsfHireOp(a[1], a[2], int.Parse(a[3]));
                else if (a[0] == "resort-pass" && a.Length == 2) v = RsfPassOp(a[1]);
                else if (a[0] == "resort-sell" && a.Length == 2) v = RsfSellOp(a[1]);
                else if (op == "resort-out" || op == "resort-in") v = RsfLotOp(op);
                else v = "resortstaff: REFUSED bad op " + op;
            }
            catch (Exception x) { v = "resortstaff: " + op + " threw " + x.GetType().Name; }
            DiagLine(v);
            return v;
        }

        static string RsfHex(ulong v) { return "0x" + v.ToString("X16"); }
        static ulong RsfParse(string s) { return ulong.Parse(s.Substring(2), System.Globalization.NumberStyles.HexNumber); }

        static string RsfKind(GameObject g)
        {
            for (Type t = g.GetType(); t != null; t = t.BaseType)
            {
                if (t.Name == "ResortFrontDesk") return "desk";
                if (t.Name == "BarAdvanced") return "bar";
                if (t.Name == "ResortFoodStand") return "stand";
            }
            return "other";
        }

        // the lot "resort-own" buys: the first resort. Posts named bar / desk / stand are looked up on it only
        static ulong sRsfLot;   // set by "resort-own-staffed"; 0 = the first resort

        static Lot RsfResort()
        {
            if (sRsfLot != 0) return LotManager.GetLot(sRsfLot);
            foreach (object o in LotManager.AllLots) { Lot l = o as Lot; if (l != null && l.CommercialLotSubType == CommercialLotSubType.kEP10_Resort) return l; }
            return null;
        }

        // loaded staffed objects of a lot, one of each kind first, then by id: posts p1, p2, p3
        static List<GameObject> RsfPostObjects(Lot lot)
        {
            List<GameObject> all = new List<GameObject>();
            foreach (ResortWorker w in RsfServices())
            {
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> records = RsfRecords(w);
                if (records == null) continue;
                foreach (ObjectGuid id in records.Keys)
                {
                    GameObject g = GameObject.GetObject(id);
                    if (g != null && g.ResortStaffedObjectComponent != null && g.LotCurrent == lot && !all.Contains(g)) all.Add(g);
                }
            }
            all.Sort((a, b) => a.ObjectId.Value.CompareTo(b.ObjectId.Value));
            List<GameObject> first = new List<GameObject>(), rest = new List<GameObject>();
            List<string> kinds = new List<string>();
            foreach (GameObject g in all)
            {
                string k = RsfKind(g);
                if (kinds.Contains(k)) rest.Add(g); else { kinds.Add(k); first.Add(g); }
            }
            first.AddRange(rest);
            return first;
        }

        // harness op "resort-own-staffed" (test world only): buys the resort with the most posts and logs what each one has
        // "resort-own-free": the staffed resort with the fewest posts, its rabbit holes destroyed first: a rabbit hole pins a lot
        // loaded for good, and all of Isla Paradiso's resorts have one, so this is the player-built resort without one
        static string RsfOwn(bool free)
        {
            Lot best = null;
            int most = 0, waiting = 0;
            foreach (object o in LotManager.AllLots)
            {
                Lot l = o as Lot;
                if (l == null || l.CommercialLotSubType != CommercialLotSubType.kEP10_Resort) continue;
                // a clouded or not yet checked resort shows no posts: page it in, answer nothing the queue's until accepts
                if (CbNotDone(l.LotId)) { if (CbOut(l)) CloudedBornCheck("recloud-in:" + l.LotId.ToString("X16")); waiting++; continue; }
                List<GameObject> posts = RsfPostObjects(l);
                string kinds = "";
                foreach (GameObject g in posts) kinds += " " + RsfKind(g);
                DiagLine("resortstaff: resort lot=" + RsfHex(l.LotId) + " posts=" + posts.Count + kinds);
                if (free ? posts.Count > 0 && (best == null || posts.Count < most) : posts.Count > most) { best = l; most = posts.Count; }
            }
            if (waiting > 0) { string w = "resortstaff: own waiting resorts=" + waiting; DiagLine(w); return w; }
            if (most < (free ? 1 : 3)) { string v = "resortstaff: own REFUSED no resort with enough staffed posts, most=" + most; DiagLine(v); return v; }
            sRsfLot = best.LotId;
            if (free)
            {
                Sims3.Gameplay.Abstracts.RabbitHole[] holes = best.GetObjects<Sims3.Gameplay.Abstracts.RabbitHole>();
                foreach (Sims3.Gameplay.Abstracts.RabbitHole h in holes) h.Destroy();
                DiagLine("resortstaff: own-free lot=" + RsfHex(best.LotId) + " posts=" + most + " rabbit holes destroyed=" + holes.Length);
            }
            return RzOwn(best);
        }

        // "resort-out" / "resort-in" (test world only): the re-cloud / page-in harness ops on that lot (RecloudDecide still applies)
        static string RsfLotOp(string op)
        {
            Lot l = RsfResort();
            if (l == null) return "resortstaff: " + op + " REFUSED no resort lot";
            return CloudedBornCheck((op == "resort-out" ? "recloud:" : "recloud-in:") + l.LotId.ToString("X16"));
        }

        static ResortWorker RsfFind(string post, out GameObject found, out ResortWorker.WorkerInfo info)
        {
            found = null; info = null;
            ResortWorker r = null;
            ulong want = post.StartsWith("0x") ? RsfParse(post) : 0;
            if (post.Length == 2 && post[0] == 'p')
            {
                List<GameObject> posts = RsfPostObjects(RsfResort());
                int n = post[1] - '1';
                if (n < 0 || n >= posts.Count) return null;
                want = posts[n].ObjectId.Value;
            }
            foreach (ResortWorker w in RsfServices())
            {
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = RsfRecords(w);
                if (all == null) continue;
                foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> e in all)
                {
                    GameObject g = GameObject.GetObject(e.Key);
                    if (g == null || g.ResortStaffedObjectComponent == null || g.LotCurrent == null) continue;
                    if (want != 0 ? e.Key.Value != want : RsfKind(g) != post || g.LotCurrent != RsfResort()) continue;
                    if (found != null && found.ObjectId.Value < e.Key.Value) continue;
                    found = g; info = e.Value; r = w;
                }
            }
            return r;
        }

        // EA's own hire (ResortWorker.SetWorker) and uniform choice
        static string RsfHireOp(string post, string who, int uniform)
        {
            GameObject g; ResortWorker.WorkerInfo info;
            ResortWorker w = RsfFind(post, out g, out info);
            if (w == null) return "resortstaff: hire REFUSED object not found post=" + post;
            if (uniform < 0) return "resortstaff: hire REFUSED uniform " + uniform;
            SimDescription d = null;
            if (who.StartsWith("#"))
            {
                int i = int.Parse(who.Substring(1));
                List<SimDescription> list = w.GetHireableSimDescriptions(Math.Max(3, i + 1));
                if (i >= 0 && i < list.Count) d = list[i];
            }
            else
            {
                d = SimDescription.Find(RsfParse(who));
                FieldInfo f = typeof(Service).GetField("mPool", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                List<SimDescription> pool = f == null ? null : f.GetValue(w) as List<SimDescription>;
                // EA's ValidateWorkersInternal replaces a hired Sim that is not in the pool
                if (d != null && (pool == null || !pool.Contains(d))) return "resortstaff: hire REFUSED sim not in the service pool " + who;
            }
            if (d == null) return "resortstaff: hire REFUSED sim not found " + who;
            if (d.Household == null || IsPlayerDesc(d)) return "resortstaff: hire REFUSED household, selectable or unknown-scope sim " + RsfHex(d.SimDescriptionId);
            ulong was = info.DesiredSimDescriptionID, lot = g.LotCurrent.LotId;
            w.SetWorker(g, d);
            w.SetAssignedWorkerUniformForObject(g.ObjectId, uniform, true);
            RsfHire h = new RsfHire();
            h.Id = g.ObjectId.Value; h.Sim = d.SimDescriptionId; h.Lot = lot; h.Uniform = uniform;
            sRsfHires[post] = h;
            bool ok = info.DesiredSimDescriptionID == h.Sim && info.AssignedUniformIndex == uniform && !info.IsUsingCustomUniform;
            return "resortstaff: hire post=" + post + " id=" + RsfHex(h.Id) + " lot=" + RsfHex(lot) + " sim=" + RsfHex(h.Sim) + " was=" + RsfHex(was) + " uniform=" + uniform + " kind=" + RsfKind(g) + " ok=" + ok;
        }

        // what became of each hire (lot 0 = all), in post order
        static string RsfPosts(ulong lot)
        {
            List<string> posts = new List<string>(sRsfHires.Keys);
            posts.Sort();
            string v = "";
            foreach (string post in posts)
            {
                RsfHire h = sRsfHires[post];
                if (lot != 0 && h.Lot != lot) continue;
                ObjectGuid id = new ObjectGuid(h.Id);
                ResortWorker.WorkerInfo info = null;
                foreach (ResortWorker w in RsfServices())
                {
                    Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = RsfRecords(w);
                    if (all != null && all.TryGetValue(id, out info)) break;
                }
                v += " | post=" + post + " record=" + (info != null)
                    + " same=" + (info != null && info.DesiredSimDescriptionID == h.Sim && info.AssignedUniformIndex == h.Uniform && !info.IsUsingCustomUniform)
                    + " found=" + (GameObject.GetObject(id) != null) + " working=" + (info != null && info.CurrentSimDescriptionID == h.Sim);
            }
            return v;
        }

        // EA's staffing pass (ResortWorker.FindAssignment, one pass over every record); the report is for one lot, out or in
        static string RsfPassOp(string where)
        {
            RsfHire hire;
            ulong lot = sRsfHires.TryGetValue(where, out hire) ? hire.Lot : where.StartsWith("0x") ? RsfParse(where) : 0;
            if (lot == 0 || LotManager.GetLot(lot) == null) return "resortstaff: pass REFUSED lot not found " + where;
            int held0 = sRsfHeld;
            MethodInfo m = typeof(ResortWorker).GetMethod("FindAssignment", BindingFlags.Instance | BindingFlags.NonPublic);
            List<ResortWorker> services = RsfServices();
            if (m == null || services.Count == 0) return "resortstaff: pass REFUSED no resort worker service";
            int records = 0, removed = 0, threw = 0;
            bool staffed = false;
            foreach (ResortWorker w in services)
            {
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = RsfRecords(w);
                if (all == null) continue;
                Dictionary<ObjectGuid, ulong> was = new Dictionary<ObjectGuid, ulong>();
                foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> e in all) was[e.Key] = e.Value.CurrentSimDescriptionID;
                // a removal under EA's enumeration breaks the pass off (switch off), so it is run again
                for (int k = 0; k <= was.Count; k++)
                {
                    try
                    {
                        ServiceSituation s = null; Lot l = null; Sim sim = null;
                        staffed |= ((RsfPassFn)Bind(typeof(RsfPassFn), w, m))(ref s, ref l, ref sim);
                        break;
                    }
                    catch (InvalidOperationException) { threw++; }
                }
                foreach (KeyValuePair<ObjectGuid, ulong> e in was)
                {
                    GameObject g = GameObject.GetObject(e.Key);
                    ulong at = g != null && g.LotCurrent != null ? g.LotCurrent.LotId : 0;
                    foreach (RsfHire h in sRsfHires.Values) if (at == 0 && h.Id == e.Key.Value) at = h.Lot;
                    if (at != lot && at != 0) continue;   // lot 0: not loaded and not hired here, lot unknown
                    ResortWorker.WorkerInfo info;
                    bool kept = all.TryGetValue(e.Key, out info);
                    records++; if (!kept) removed++;
                    DiagLine("resortstaff: pass-record id=" + RsfHex(e.Key.Value) + " lot=" + RsfHex(at) + " record=" + kept + " hired=" + RsfHex(kept ? info.DesiredSimDescriptionID : 0)
                        + " working=" + RsfHex(kept ? info.CurrentSimDescriptionID : 0) + " was=" + RsfHex(e.Value) + " found=" + (g != null));
                }
            }
            return "resortstaff: pass lot=" + RsfHex(lot) + " records=" + records + " removed=" + removed + " staffed=" + staffed + " threw=" + threw + " held=" + (sRsfHeld - held0) + RsfPosts(lot);
        }

        // Destroy, as a sale does: the component's Dispose runs outside our own drop
        static string RsfSellOp(string post)
        {
            GameObject g; ResortWorker.WorkerInfo info;
            ResortWorker w = RsfFind(post, out g, out info);
            if (w == null) return "resortstaff: sell REFUSED object not found post=" + post;
            ObjectGuid id = g.ObjectId;
            ulong lot = g.LotCurrent.LotId;
            g.Destroy();
            return "resortstaff: sell post=" + post + " id=" + RsfHex(id.Value) + " lot=" + RsfHex(lot) + " record=" + RsfRecords(w).ContainsKey(id) + " found=" + (GameObject.GetObject(id) != null);
        }

        public class RsfIdHook
        {
            public void UnregisterHook(ObjectGuid ownerObjectID)
            {
                if (!RsfUnregister((ResortWorker)(object)this, ownerObjectID, false)) UnregisterOrig(ownerObjectID);
            }
            public void UnregisterOrig(ObjectGuid ownerObjectID) { }
        }

        // NRaas Register's pool clean-up asks this before it disposes of a resort worker whose post it does not find
        public class RsfTaskHook
        {
            public bool TaskHook(SimDescription sim) { return TaskOrig(sim) || ((object)this is ResortWorker && RsfHiredAway(sim)); }
            public bool TaskOrig(SimDescription sim) { return false; }
        }

        // only ResortStaffedObjectComponent.Dispose calls this overload: a sale, or our drop
        public class RsfObjectHook
        {
            public void DisposeHook(GameObject ownerObject)
            {
                ResortWorker w = (ResortWorker)(object)this;
                if (!RsfOn()) { DisposeOrig(ownerObject); return; }
                if (RsfUnregister(w, ownerObject.ObjectId, true)) return;
                // not EA's body: it calls the id overload, whose hook would take the sale for a staffing pass
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = RsfRecords(w);
                if (all != null) all.Remove(ownerObject.ObjectId);
            }
            public void DisposeOrig(GameObject ownerObject) { }
        }
    }
}
