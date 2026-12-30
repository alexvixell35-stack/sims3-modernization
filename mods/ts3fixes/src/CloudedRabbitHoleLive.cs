using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 sec. 68 kCloudedRabbitHoleLive (default off; needs kCloudedRabbitHoleHold): rabbit-hole lots stay clouded in live mode.
    // Every reader of a rabbit hole reaches it through one of these choke points [verified static, docs/370 sec. 68.1]:
    //   (a) job binding: CareerManager.OnLoadFixup holds a job / school whose rabbit hole is out (CloudedProxy.cs), and re-cloud
    //       detaches the NPC jobs of a lot before its objects go (RhRecloudDetach); the job is rebound by EA's own fixup once the
    //       building is back. A held Sim looks employed to story progression (GetJob.SimSearchContext.IsValid).
    //   (b) page-in first: the engine object query for any rabbit-hole type (Queries.GetObjects / CountGlobalObjects: every
    //       GetRabbitHolesOfType / closest / random, map tags, shopping, opportunities, challenges) and Career.Locations (every job
    //       list: newspaper, computer, job board, career selection, story progression) page the out rows in synchronously first.
    //   due rule (CbProxyMust): a row is must-load while a held job it may host belongs to a household / selected / unknown-scope
    //       Sim or an instantiated Sim (always), or to an unseen NPC from work start - 3 h to work end (the commute: no wait).
    // A missing hook fails closed: the row stays must-load (old rule) when anything throws.
    public static partial class Fixes
    {
        static bool RhLiveOn() { return Instantiator.kCloudedRabbitHoleHold && Instantiator.kCloudedRabbitHoleLive; }

        static bool sRhPaging;   // no nested page-in from a page-in's own reads
        static readonly Dictionary<Type, bool> sRhLiveTypes = new Dictionary<Type, bool>();
        static List<Type> sRhLiveIfaces;

        static void ApplyCloudedRabbitHoleLive()
        {
            Patch(typeof(Sims3.SimIFace.Queries), "GetObjects", new Type[] { typeof(Type) }, typeof(RhLiveQueryHook), "GetObjectsHook", "GetObjectsOrig");
            Patch(typeof(Sims3.SimIFace.Queries), "CountGlobalObjects", new Type[] { typeof(Type) }, typeof(RhLiveQueryHook), "CountHook", "CountOrig");
            // kCloudedMapTags (docs/370 sec. 62) and kCloudedRhAway (sec. 77) install in Fixes.ApplyTuned: here they read their C# default
            ApplyCloudedRhQuery();   // docs/370 sec. 69: CountObjects(Type) (also pages in with the deferred switch off) + the H3 / H4 helper hooks
            Patch(typeof(Career), "get_Locations", typeof(RhLiveLocHook), "LocHook", "LocOrig");
            Type gj = typeof(Career).Assembly.GetType("Sims3.Gameplay.StoryProgression.GetJob");
            Type ctx = gj == null ? null : gj.GetNestedType("SimSearchContext", BindingFlags.Public | BindingFlags.NonPublic);
            if (ctx != null) Patch(ctx, "IsValid", typeof(RhLiveGetJobHook), "IsValidHook", "IsValidOrig");
            else ShortcutLog("rhlive: GetJob.SimSearchContext not found, held NPCs may get a story-progression job");
        }

        // ---- mark: the career map of a rabbit-hole row (CbProxyRecord) ----
        static uint RhLiveMapBits(Lot lot)   // only for rows without kPxRoleGiver (CloudedRhLiveCore)
        {
            uint bits = CloudedRhLiveCore.kPxRhMap;
            foreach (RabbitHole rh in lot.GetObjects<RabbitHole>())
                if (rh != null && rh.CareerLocations != null)
                    foreach (ulong g in rh.CareerLocations.Keys) bits |= CloudedRhLiveCore.CareerBit(g);
            return bits;
        }

        // ---- scope: household, selected Sim and unknown scope = household ----
        static int RhScope(SimDescription d)
        {
            try
            {
                return CloudedRhLiveCore.Scope(IsPlayerDesc(d), d != null && d.CreatedSim != null);   // IsPlayerDesc: no active household = unknown = household (12-08 fix)
            }
            catch (Exception) { return CloudedRhLiveCore.kHousehold; }
        }

        static bool RhOccDue(SimDescription d, Occupation o)
        {
            int scope = RhScope(d);
            if (scope != CloudedRhLiveCore.kUnseen) return true;
            try
            {
                Career c = o as Career;
                bool known = c != null && c.CurLevel != null;
                return CloudedRhLiveCore.Due(scope, known, known && c.IsWorkDay, SimClock.HoursPassedOfDay, known ? c.StartTime : 0, known ? c.CurLevel.DayLength : 0);
            }
            catch (Exception) { return true; }
        }

        // CbProxyMust, rabbit-hole family: null = the row may stay out now
        static string RhLiveMust(uint flags)
        {
            if (!RhLiveOn()) return "rabbit hole";   // old rule: every rabbit-hole row is must-load from live start
            try
            {
                foreach (KeyValuePair<SimDescription, RhHeld> kv in sRhHeld)
                    foreach (Occupation o in new Occupation[] { kv.Value.Job, kv.Value.School })
                    {
                        if (o == null || !CloudedRhLiveCore.MayHost(flags, (ulong)o.Guid)) continue;
                        // docs/370 sec. 74; sec. 159: a parked NPC (any scope) follows the same facts rule (commute window, at work, on demand)
                        if (RhScope(kv.Key) != CloudedRhLiveCore.kUnseen || sRhHhParked.ContainsKey(kv.Key)) { string hw = RhHhMust(kv.Key, o); if (hw != null) return hw; continue; }
                        if (RhOccDue(kv.Key, o)) return "rabbit hole commute";
                    }
                return null;
            }
            catch (Exception) { return "rabbit hole"; }
        }

        // ---- (b) page-in first ----
        // every out rabbit-hole row the predicate accepts pages in now (synchronously; script init follows in CbRunChecks)
        static void RhPageRows(Predicate<uint> want, string why)
        {
            if (sRhPaging || !RhLiveOn() || CbCount() <= 0 || OnWorker()) return;
            sRhPaging = true;
            int n = 0;
            try
            {
                List<ulong> ids = new List<ulong>();
                int c = CbCount();
                for (int i = 0; i < c; i++)
                {
                    ulong id = CloudedIc.Id(i);
                    uint f = CbRow(id);
                    if ((f & CloudedReaderProxyCore.kFlagProxy) != 0 && (f & CloudedReaderProxyCore.kPxRabbitHole) != 0 && want(f)) ids.Add(id);
                }
                foreach (ulong id in ids) if (CbPageIn(id, why)) { n++; PatchCounters()[6007]++; }
            }
            catch (Exception x) { ShortcutLog("rhlive: page-in threw " + x.GetType().Name); }
            finally { sRhPaging = false; }
            if (n > 0) { string l = "cloudedborn: rhlive page-in lots=" + n + " why=" + why; ShortcutLog(l); DiagLine(l); }
        }

        // a query type a rabbit hole answers: RabbitHole or a subclass, or an interface some rabbit hole has that GameObject has not
        static bool RhType(Type t)
        {
            bool v;
            if (t == null) return false;
            if (sRhLiveTypes.TryGetValue(t, out v)) return v;
            v = typeof(RabbitHole).IsAssignableFrom(t);
            if (!v && t.IsInterface)
            {
                if (sRhLiveIfaces == null) sRhLiveIfaces = RhInterfaces();
                v = sRhLiveIfaces == null || sRhLiveIfaces.Contains(t);   // not computed: fail closed
            }
            sRhLiveTypes[t] = v;
            return v;
        }

        static List<Type> RhInterfaces()
        {
            try
            {
                List<Type> r = new List<Type>();
                List<Type> common = new List<Type>(typeof(GameObject).GetInterfaces());
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type[] ts;
                    try { ts = a.GetTypes(); } catch (ReflectionTypeLoadException x) { ts = x.Types; }
                    foreach (Type t in ts)
                        if (t != null && typeof(RabbitHole).IsAssignableFrom(t))
                            foreach (Type i in t.GetInterfaces()) if (!common.Contains(i) && !r.Contains(i)) r.Add(i);
                }
                return r;
            }
            catch (Exception) { return null; }
        }

        static bool sRhAnyOut;   // set by the scan; the query hook does nothing while no rabbit-hole row is out
        static void RhQuery(Type t)
        {
            if (!sRhAnyOut || sRhPaging || OnWorker() || !RhType(t)) return;   // docs/128: no table writes off the sim thread
            RhPageRows(f => true, "query " + t.Name);
            sRhAnyOut = CbRhOut();
        }

        public static class RhLiveQueryHook
        {
            public static Array GetObjectsHook(Type type)
            {
                if (sMtReset != null && type == typeof(Shell)) sMtAfterShell = true;   // docs/370 sec. 62.7: Reset's shell query ran (its lot loop follows)
                if (tRhqPass) return GetObjectsOrig(type);   // inside a sec. 69 helper hook: it paged what it needs
                if (RhqOn() && sRhAnyOut && !sRhPaging && !OnWorker() && RhType(type))   // docs/370 sec. 69 (CloudedRhQuery.cs)
                {
                    if (sRhqRoute != null && type == typeof(Sims3.Gameplay.Interfaces.IStation))   // sec. 69.4 route station lookup
                    {
                        int sp; Array sa = RhqStations(type, out sp);
                        if (sa != null) { RhqNote(CloudedRhQueryCore.kStation, "route stations", sp); return sa; }
                    }
                    if (sMtReset != null && type == typeof(RabbitHole) && MtResetQuery()) { RhqNote(CloudedRhQueryCore.kAll, "maptag reset (records)", 0); return GetObjectsOrig(type); }   // sec. 62: per-caller flag, no stack read
                    string site = RhqCaller(); int cls = CloudedRhQueryCore.Classify(site);
                    tRhqPass = true;
                    try
                    {
                        Array pad = RhqPadObjects(type, site, cls);   // sec. 69.4 pick-one sites: padded answer, only the winner's lot pages in
                        if (pad != null) return pad;
                    }
                    finally { tRhqPass = false; }
                    if (CloudedRhQueryCore.NotThere(cls, site, RhAwayOn(), RhqHhOnOut(cls, site))) { RhqNote(CloudedRhQueryCore.kAway, site, 0); return GetObjectsOrig(type); }   // docs/376 sec. 11.1: not there
                    if (RhqObjects(type, ref site, ref cls)) return GetObjectsOrig(type);
                    RhqNote(cls, site, RhqNarrow(type, RabbitHoleType.Any, "query " + type.Name));
                    return GetObjectsOrig(type);
                }
                RhQuery(type); return GetObjectsOrig(type);
            }
            public static Array GetObjectsOrig(Type type) { return null; }
            // SimIFace.Queries.CountObjects(Type): the path of Queries.CountObjects<T>() (18 rabbit-hole sites; sec. 69.1)
            public static uint CountObjHook(Type type) { return RhCount(type, true); }
            public static uint CountObjOrig(Type type) { return 0; }
            public static uint CountHook(Type type) { return RhCount(type, false); }
            static uint RhCount(Type type, bool obj)
            {
                if (RhqOn() && sRhAnyOut && !sRhPaging && !OnWorker() && RhType(type))   // docs/370 sec. 69: loaded + records, no page-in
                {
                    int extra = RhqCount(type);
                    if (extra >= 0) return (obj ? CountObjOrig(type) : CountOrig(type)) + (uint)extra;
                    RhqNote(CloudedRhQueryCore.kUnknown, "count " + type.Name + " (records)", RhqNarrow(type, RabbitHoleType.Any, "count " + type.Name));
                    return obj ? CountObjOrig(type) : CountOrig(type);
                }
                if (!tRhqPass) RhQuery(type);
                return obj ? CountObjOrig(type) : CountOrig(type);
            }
            public static uint CountOrig(Type type) { return 0; }
        }

        public class RhLiveLocHook
        {
            public List<CareerLocation> LocHook()
            {
                if (sRhAnyOut && !sRhPaging && GameStates.IsLiveState && !RhLocAway())
                {
                    Career c = (Career)(object)this;
                    ulong g = (ulong)c.Guid;
                    RhPageRows(f => CloudedRhLiveCore.MayHost(f, g), "job list " + c.Guid);
                    sRhAnyOut = CbRhOut();
                }
                return LocOrig();
            }
            public List<CareerLocation> LocOrig() { return null; }   // receives Career.get_Locations
        }

        // a held Sim is employed in vanilla: story progression must not hand it another job while its building is out
        public class RhLiveGetJobHook
        {
            public bool IsValidHook(SimDescription sim)
            {
                if (sim != null && sRhHeld.ContainsKey(sim)) return false;
                return IsValidOrig(sim);
            }
            public bool IsValidOrig(SimDescription sim) { return false; }
        }

        // ---- rebind (RhTick, live switch on): each held Sim once its own buildings are back ----
        static bool RhReady(Occupation o)
        {
            Career c = o as Career;
            if (c == null) return true;
            ObjectGuid g = (ObjectGuid)sRhOwner.GetValue(c);
            if (g == ObjectGuid.InvalidObjectGuid || GameObject.GetObject(g) != null) return true;
            // the building is not in the world: ready only when no out row may host it (then EA's own no-building result applies)
            int n = CbCount();
            for (int i = 0; i < n; i++)
            {
                uint f = CbRow(CloudedIc.Id(i));
                if ((f & CloudedReaderProxyCore.kFlagProxy) != 0 && (f & CloudedReaderProxyCore.kPxRabbitHole) != 0 && CloudedRhLiveCore.MayHost(f, (ulong)o.Guid)) return false;
            }
            return true;
        }

        static bool RhLiveReady(SimDescription d, RhHeld h)
        {
            return (h.Job == null || RhReady(h.Job)) && (h.School == null || RhReady(h.School));
        }

        // ---- re-cloud (docs/370 sec. 68.4): call RhRecloudRefusal from the re-cloud object check, RhRecloudDetach right before the
        // lot's objects are destroyed. The re-clouded row must carry kFlagProxy | kPxRabbitHole | RhLiveMapBits (RhRecloudRowBits).
        public static string RhRecloudRefusal(Lot lot)
        {
            if (!RhLiveOn()) return lot != null && lot.GetObjects<RabbitHole>().Length > 0 ? "rabbit hole (kCloudedRabbitHoleLive off)" : null;
            int hh = 0, inside = 0;
            try
            {
                foreach (RabbitHole rh in lot.GetObjects<RabbitHole>())
                {
                    if (rh == null) continue;
                    if (rh.ActorsUsingMe != null) inside += rh.ActorsUsingMe.Count;
                    if (rh.CareerLocations != null)
                        foreach (CareerLocation loc in rh.CareerLocations.Values)
                            if (loc != null && loc.Workers != null)
                                foreach (SimDescription d in loc.Workers) if (RhScope(d) != CloudedRhLiveCore.kUnseen && !RhHhCanPark(d, RhHhCareerAt(d, loc))) hh++;   // docs/370 sec. 74
                }
                return CloudedRhLiveCore.RecloudRefusal(hh, inside, true) ?? MtRecloudRefusal(lot);   // sec. 62: only rabbit-hole tags follow a page-out
            }
            catch (Exception) { return CloudedRhLiveCore.RecloudRefusal(0, 0, false); }
        }

        // docs/370 sec. 159 (G5): the one entry before any rabbit-hole lot's objects are destroyed by a re-cloud: the refusal, then
        // the detach. null = the page-out may go on (its jobs are parked); a lot without rabbit holes passes untouched. Called from
        // RcOut after its last refusal (the object check pins rabbit holes today, so this is the second line of defence).
        // ---- docs/1003 RabbitHoleCloud: partial re-cloud of a rabbit-hole lot ([Clouded] RabbitHoleCloud=1, default 0) ----
        // RcOut calls RkBegin right after its first census: the keep set (rabbit holes + door jigs by type, closed over parent links
        // by CloudedCore.KeepPlan over the native vector) leaves the vector, so kept objects are never reset, judged, detached or
        // destroyed; NPCs inside its rabbit holes stay inside (never judged, desimmed or cancelled: no shift paid twice, docs/1003 §3).
        static Dictionary<ulong, bool> sRkKeep;   // kept ids of the lot paged out now (null: the whole-lot rules)
        static Dictionary<Sim, bool> sRkInside;   // NPCs inside the kept rabbit holes
        static ulong sRkLot;
        // Counters (registry fixes-9236): [9236] keep sets armed / [9237] kept whole: household, selected or unknown-scope Sim inside /
        // [9238] kept whole: unknown scope, map tag or no keep set / [9239] NPCs left inside / [9240] objects kept live /
        // [9241] native keep arm failed / [9242] page-ins before an NPC walks out / [9243] errors /
        // [9246] paged in again, any cause / [9247] of those, for a Sim on the lot or on its way (an NPC going to work; churn = [9247] against [9236] per
        // sim day). Household commute to a partial row: CbScan HpMust route-through
        // (CloudedHousehold.cs, every native row incl. re-cloud page rows) and AcMust (active careers), no extra trigger.
        const int kRkArmed = 9236, kRkPlayerInside = 9237, kRkKeptOther = 9238, kRkInsideNpc = 9239, kRkKeptObjects = 9240, kRkArmFailed = 9241, kRkExitPageIn = 9242, kRkErrors = 9243, kRkPagedIn = 9246, kRkPagedInSim = 9247;

        // null = go on (keep set armed, or no rabbit hole / switch off: whole-lot rules); else the refusal (the lot stays whole)
        static string RkBegin(Lot lot, ulong id, List<ulong> vector) { return RkBegin(lot, id, vector, false); }
        // pick = a harness pick only asks (RcPickOk): no counter, no log line
        static string RkBegin(Lot lot, ulong id, List<ulong> vector, bool pick)
        {
            sRkKeep = null; sRkInside = null; sRkLot = id;
            if (lot == null || !CloudedIc.RhCloudOn()) return null;
            RabbitHole[] rhs;
            try { rhs = lot.GetObjects<RabbitHole>(); } catch (Exception) { return "rabbit-hole cloud: rabbit holes unreadable (unknown scope)"; }
            if (rhs == null || rhs.Length == 0) return null;
            bool known = true, ceremony = false;
            int player = 0, door = 0;
            Dictionary<ulong, bool> keep = new Dictionary<ulong, bool>();
            Dictionary<Sim, bool> inside = new Dictionary<Sim, bool>();
            try
            {
                // inside = the rabbit hole's and its proxy's users (RabbitHole.cs:5303 add on entry, :5436 remove on exit)
                foreach (RabbitHole rh in rhs)
                {
                    if (rh == null) continue;
                    // the award jig is a plain object, not in the keep set. Set by CityHall.CreateCelebration, cleared by its cleanup at
                    // the latest from the persisted 120 sim-minute timer (docs/1003 sec. 14), so the refusal ends
                    CityHall hall = rh as CityHall;
                    if (hall != null && hall.AwardJig != null) ceremony = true;
                    foreach (RabbitHole h in new RabbitHole[] { rh, rh.RabbitHoleProxy })
                        if (h != null && h.ActorsUsingMe != null)
                            foreach (Sim s in h.ActorsUsingMe)
                            {
                                // household, selected or unknown scope keeps the whole lot; HouseholdToo never lifts a page-out (a cut)
                                if (UdPlayer(s) || s == Sim.ActiveActor) player++;
                                else if (RkHidden(true, h, s)) inside[s] = true;
                                else door++;   // entering or leaving, visible: retry later
                            }
                }
                int n = vector.Count;
                int[] parent = new int[n];
                bool[] kind = new bool[n], pins = new bool[n], sim = new bool[n];
                Dictionary<ulong, int> at = new Dictionary<ulong, int>();
                for (int i = 0; i < n; i++) at[vector[i]] = i;
                for (int i = 0; i < n; i++)
                {
                    GameObject g = RcObj(vector[i]);
                    ulong pg = RkParent(vector[i]);
                    kind[i] = g is RabbitHole || g is Sims3.Gameplay.Abstracts.RabbitHoleDoorJig;   // by type, never by id
                    // an NPC left inside sits in the lot vector too (docs/370 §59): kept, with what it carries, else "a Sim" refuses the lot
                    sim[i] = g is Sim && inside.ContainsKey((Sim)g);
                    if (sim[i]) kind[i] = true;
                    int pi;
                    parent[i] = pg == 0 ? -1 : at.TryGetValue(pg, out pi) ? pi : -2;   // a parent off the lot: -2 (refuses if kept)
                }
                bool[] plan = CloudedCore.KeepPlan(parent, kind, pins);
                if (plan != null) for (int i = 0; i < n; i++) if (plan[i]) keep[vector[i]] = CloudedRhCloudCore.Content(parent, sim, i);
            }
            catch (Exception) { known = false; PatchCounters()[kRkErrors]++; }
            int carry = 0;
            try { if (MtRecloudRefusal(lot) != null) carry++; } catch (Exception) { known = false; }
            int d = CloudedRhCloudCore.Decide(true, known, player, carry, keep.Count, door, ceremony);
            int[] c = PatchCounters();
            if (!pick && d != CloudedRhCloudCore.kCloud) c[known && player > 0 ? kRkPlayerInside : kRkKeptOther]++;
            if (d != CloudedRhCloudCore.kCloud)
                return "rabbit-hole cloud kept: " + (!known ? "unknown scope" : player > 0 ? player + " household, selected or unknown-scope Sim(s) inside" : carry > 0 ? "map tag" : ceremony ? "award ceremony at City Hall (retry)" : door > 0 ? door + " Sim(s) at the door (retry)" : "no keep set");
            sRkKeep = keep; sRkInside = inside;
            CloudedRhCloudCore.Trim(vector, keep);
            if (pick) return null;
            c[kRkArmed]++; c[kRkInsideNpc] += inside.Count; c[kRkKeptObjects] += keep.Count;
            DiagLine("recloud rh-keep lot=0x" + id.ToString("X16") + " kept=" + keep.Count + " inside-npc=" + inside.Count);
            return null;
        }

        // docs/1003: NPCs hidden inside live rabbit holes and the lot they are on. Set only around one scan's CldSimRefs / CldFacts
        // calls (CbScan, RcFacts); null everywhere else and with the switch off, so every other caller counts each Sim as before.
        static Dictionary<Sim, ulong> sRkScan;
        static void RkScanBegin()
        {
            sRkScan = null;
            if (!CloudedIc.RhCloudOn()) return;
            Dictionary<Sim, ulong> d = new Dictionary<Sim, ulong>();
            try
            {
                foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                {
                    if (h == null || h.HasBeenDestroyed || h.LotCurrent == null || h.LotCurrent.IsWorldLot || h.ActorsUsingMe == null) continue;
                    foreach (Sim s in h.ActorsUsingMe)
                        if (s != null && s.LotCurrent == h.LotCurrent && RkHidden(true, h, s)) d[s] = h.LotCurrent.LotId;
                }
            }
            catch (Exception) { PatchCounters()[kRkErrors]++; return; }   // unreadable: every Sim counts
            sRkScan = d;
        }
        static bool RkHiddenOn(Sim s, Lot lot) { ulong id; return sRkScan != null && s != null && lot != null && sRkScan.TryGetValue(s, out id) && id == lot.LotId; }
        // a Sim that counts is on the lot (called only when EA's own count is not 0)
        static bool RkSimsOn(Lot lot, Sim[] sims)
        {
            if (sRkScan == null || !sRkScan.ContainsValue(lot.LotId)) return true;
            int listed = 0, kept = 0;   // kept: RkSims took them out of the caller's list (the page-out leaves them inside)
            foreach (KeyValuePair<Sim, ulong> e in sRkScan)
                if (e.Value != lot.LotId) continue;
                else if (RkStays(lot.LotId, e.Key)) kept++;
                else if (Array.IndexOf(sims, e.Key) >= 0) listed++;
            bool other = Array.Exists(sims, delegate (Sim s) { return s != null && s.LotCurrent == lot && !RkHiddenOn(s, lot); });
            return CloudedRhCloudCore.SimsOn(listed, kept, other);
        }

        // EA's PositionToHideSimInRabbitHole (protected virtual; the Eiffel Tower overrides it)
        static readonly PropertyInfo sRkHidePos = typeof(RabbitHole).GetProperty("PositionToHideSimInRabbitHole", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static bool RkHidden(bool listed, RabbitHole h, Sim s)
        {
            if (sRkHidePos == null) return false;
            Vector3 p = (Vector3)sRkHidePos.GetValue(h, null), q = s.Position;
            float dx = q.x - p.x, dz = q.z - p.z;
            return CloudedRhCloudCore.Hidden(CloudedIc.RhCloudOn(), UdPlayer(s) || s == Sim.ActiveActor, listed, dx * dx + dz * dz);
        }

        // pre-hook of RabbitHole.AnimateExitRabbitHole (CrowdPort.cs CpExitHook): the Sim is still hidden. Off / no clouded lot: nothing.
        static void RkExit(RabbitHole rh, Sim a)
        {
            if (CbCount() <= 0 || rh == null) return;
            Lot lot = null;
            bool out1 = false, player = true, seen = true;
            try
            {
                RabbitHole h = rh.RabbitHoleProxy ?? rh;
                lot = h.LotCurrent;
                out1 = lot != null && CbIndex(lot.LotId) >= 0 && CloudedIc.RhCloudOn();
                if (!out1) return;
                player = UdPlayer(a) || a == Sim.ActiveActor;
                seen = UfLotSeen(lot) || UcOnScreen(h) || !FarFromViewers(h.Position);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRkErrors]++; }   // unknown = seen
            if (!CloudedRhCloudCore.ExitPagesIn(out1, player, seen)) return;
            PatchCounters()[kRkExitPageIn]++;
            DiagLine("recloud rh-exit lot=0x" + lot.LotId.ToString("X16") + " page-in before the walk-out");
            CbFirst(lot, "rabbit-hole exit");
        }

        // ---- harness (queue clouded-rabbithole-1211), CloudedBornCheck ops; read-only, no switch ----
        // rhstatus: the docs/1003 counters + sim day; rhsnap / rhdiff: rabbit-hole ids and every NPC's job (career, level, pay, hours)
        // before and after a partial re-cloud; rhwork: one sample of the NPCs inside rabbit holes (distinct Sims over the samples)
        static Dictionary<ulong, string> sRhSnapHoles, sRhSnapJobs;
        static Dictionary<ulong, bool> sRhSeen;
        static int sRhSamples, sRhInsideSum;
        static ulong sRhPick;
        // only values that stay the same while the clock runs: HoursUntilWork / HoursUntilWakeupTime count down, so every job "differed"
        static string RhJob(Sim s)
        {
            try
            {
                Occupation o = s.SimDescription != null ? s.SimDescription.Occupation : null;
                if (o == null) return "none";
                return o.Guid + " level=" + o.CareerLevel + " pay=" + o.PayPerHourOrStipend.ToString("0.##") + " hours=" + o.StartTime.ToString("0.##") + "-" + o.FinishTime.ToString("0.##") + " days=" + o.DaysOfWeekToWork;
            }
            catch (Exception x) { return "unreadable " + x.GetType().Name; }
        }
        static int RhScan(Dictionary<ulong, string> holes, Dictionary<ulong, string> jobs, bool sample)
        {
            int inside = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                RabbitHole[] rhs;
                try { rhs = lot.GetObjects<RabbitHole>(); } catch (Exception) { continue; }
                foreach (RabbitHole rh in rhs)
                {
                    if (rh == null) continue;
                    if (holes != null) holes[rh.ObjectId.Value] = "lot=0x" + lot.LotId.ToString("X16");
                    if (rh.ActorsUsingMe == null) continue;
                    foreach (Sim s in rh.ActorsUsingMe)
                        if (!UdPlayer(s) && s != Sim.ActiveActor && s.SimDescription != null)
                        {
                            inside++;
                            if (sample) sRhSeen[s.SimDescription.SimDescriptionId] = true;
                        }
                }
            }
            if (jobs != null)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (!UdPlayer(s) && s != Sim.ActiveActor && s.SimDescription != null && s.SimDescription.Occupation != null)
                        jobs[s.SimDescription.SimDescriptionId] = RhJob(s);
            return inside;
        }
        static string RhHarness(string op)
        {
            int[] c = PatchCounters();
            if (op == "recloud-rhstatus")
                return "recloud: rhstatus on " + (CloudedIc.RhCloudOn() ? 1 : 0) + " day " + SimClock.ElapsedTime(TimeUnit.Days).ToString("0.00") + " armed " + c[kRkArmed] + " player-inside " + c[kRkPlayerInside]
                    + " kept-other " + c[kRkKeptOther] + " inside-npc " + c[kRkInsideNpc] + " kept-objects " + c[kRkKeptObjects] + " arm-failed " + c[kRkArmFailed] + " exit-pagein " + c[kRkExitPageIn]
                    + " errors " + c[kRkErrors] + " paged-in " + c[kRkPagedIn] + " paged-in-sim " + c[kRkPagedInSim];
            if (op == "recloud-rhsnap")
            {
                sRhSnapHoles = new Dictionary<ulong, string>(); sRhSnapJobs = new Dictionary<ulong, string>();
                RhScan(sRhSnapHoles, sRhSnapJobs, false);
                return "recloud: rhsnap holes " + sRhSnapHoles.Count + " jobs " + sRhSnapJobs.Count;
            }
            if (op == "recloud-rhdiff")
            {
                if (sRhSnapHoles == null) return "recloud: rhdiff REFUSED no snapshot";
                Dictionary<ulong, string> h = new Dictionary<ulong, string>(), j = new Dictionary<ulong, string>();
                RhScan(h, j, false);
                int hs = 0, hd = 0, js = 0, jd = 0, jg = 0;
                foreach (KeyValuePair<ulong, string> kv in sRhSnapHoles) { string v; if (h.TryGetValue(kv.Key, out v) && v == kv.Value) hs++; else hd++; }
                foreach (KeyValuePair<ulong, string> kv in sRhSnapJobs) { string v; if (!j.TryGetValue(kv.Key, out v)) jg++; else if (v == kv.Value) js++; else jd++; }
                return "recloud: rhdiff holes same " + hs + " differs " + hd + " jobs same " + js + " differs " + jd + " gone " + jg;
            }
            if (op == "recloud-rhplayer" || op == "recloud-rhnpc")
            {
                // the loaded rabbit-hole lot with a household / selected Sim inside (rhplayer) or the most hidden NPC workers (rhnpc): re-cloud it
                bool player = op == "recloud-rhplayer";
                ulong best = 0; int bestN = 0, refused = 0;
                string why = null;
                foreach (Lot lot in LotManager.AllLots)
                {
                    RabbitHole[] rhs;
                    try { rhs = lot.GetObjects<RabbitHole>(); } catch (Exception) { continue; }
                    int n = 0;
                    foreach (RabbitHole rh in rhs)
                    {
                        if (rh == null || rh.ActorsUsingMe == null) continue;
                        foreach (RabbitHole h in new RabbitHole[] { rh, rh.RabbitHoleProxy })
                            if (h != null && h.ActorsUsingMe != null)
                                foreach (Sim s in h.ActorsUsingMe)
                                    if (player ? (UdPlayer(s) || s == Sim.ActiveActor) : (!UdPlayer(s) && s != Sim.ActiveActor && RkHidden(true, h, s))) n++;
                    }
                    if (n <= bestN) continue;
                    // rhnpc with RabbitHoleCloud=1: a lot the re-cloud would refuse (a map tag, a Sim at the door) is left out, with the reason
                    int d; string obj;
                    if (!player && CloudedIc.RhCloudOn() && !RcPickOk(lot, out d, out obj)) { refused++; why = "lot=0x" + lot.LotId.ToString("X16") + " decide " + d + " " + (obj ?? CloudedCore.Name(d)); continue; }
                    bestN = n; best = lot.LotId;
                }
                if (best == 0) return "recloud: " + op.Substring(8) + (refused > 0 ? " none accepted, refused " + refused + ", last " + why : " none inside");
                sRhPick = best;
                string r = RcHarnessOp("recloud:0x" + best.ToString("X16"));
                return r ?? "recloud: begun recloud:0x" + best.ToString("X16") + " inside " + bestN;
            }
            if (op == "recloud-rhstay")
            {
                // the picked lot now: still paged out, and how many hidden NPC workers are inside its rabbit holes
                Lot lot = sRhPick == 0 ? null : LotManager.GetLot(sRhPick);
                if (lot == null) return "recloud: rhstay none";
                int n = 0;
                try
                {
                    foreach (RabbitHole rh in lot.GetObjects<RabbitHole>())
                        if (rh != null && rh.ActorsUsingMe != null)
                            foreach (Sim s in rh.ActorsUsingMe) if (!UdPlayer(s) && RkHidden(true, rh, s)) n++;
                }
                catch (Exception) { }
                return "recloud: rhstay lot=0x" + sRhPick.ToString("X16") + " paged=" + (CbIndex(sRhPick) >= 0) + " inside=" + n;
            }
            if (op == "recloud-rhwork")
            {
                if (sRhSeen == null) sRhSeen = new Dictionary<ulong, bool>();
                sRhSamples++; sRhInsideSum += RhScan(null, null, true);
                return "recloud: rhwork samples " + sRhSamples + " inside-sum " + sRhInsideSum + " distinct " + sRhSeen.Count;
            }
            return null;
        }

        // a rabbit hole remakes its door jigs with new ids at world load: no kept id of an earlier world may match an object of this one
        static void RkWorldReset() { sRkKeep = null; sRkInside = null; sRkScan = null; sRkLot = 0; }
        // RcFinish: a lot of ours came back; why = the page-in's cause (CbCheck.Why)
        static void RkIn(string why)
        {
            PatchCounters()[kRkPagedIn]++;
            if (CloudedRhCloudCore.InForSim(why, CloudedCore.Name(CloudedCore.kSimsOn), CloudedCore.Name(CloudedCore.kSimRefers))) PatchCounters()[kRkPagedInSim]++;
        }

        static bool RkOn(ulong id) { return sRkKeep != null && sRkLot == id; }
        static void RkTrim(ulong id, List<ulong> vector) { if (RkOn(id)) { CloudedRhCloudCore.Grow(vector, sRkKeep, RkLateParent); CloudedRhCloudCore.Trim(vector, sRkKeep); } }
        // what an object hangs on: its parent, else the owner of the inventory it is in; 0 = nothing
        static ulong RkParent(ulong id)
        {
            GameObject g = RcObj(id);
            if (g == null) { ObjectGuid p = Slots.GetParentId(new ObjectGuid(id)); return p.IsValid ? p.Value : 0; }
            if (g.Parent != null) return g.Parent.ObjectId.Value;
            GameObject o = g.ItemComp != null && g.ItemComp.InventoryParent != null ? g.ItemComp.InventoryParent.Owner as GameObject : null;
            return o != null ? o.ObjectId.Value : 0;
        }
        // a Sim that went in after RkBegin never joins the keep set: its scope was not asked, it stays in the vector and refuses
        static ulong RkLateParent(ulong id) { return RcObj(id) is Sim ? 0 : RkParent(id); }
        static bool RkStays(ulong id, Sim s) { return s != null && RkOn(id) && sRkInside != null && sRkInside.ContainsKey(s); }
        static Sim[] RkSims(ulong id, Sim[] all) { return RkOn(id) && sRkInside.Count > 0 ? Array.FindAll(all, delegate (Sim s) { return !RkStays(id, s); }) : all; }   // the page-out's own walk
        // a reference to a kept object (or a career location of a kept rabbit hole) is no page holder: the object stays live
        static bool RkKeptRef(GameObject g, CareerLocation cl)
        {
            GameObject o = g ?? (cl == null ? null : cl.Owner as GameObject);
            return o != null && sRkKeep != null && sRkKeep.ContainsKey(o.ObjectId.Value);
        }
        // after OutBegin, before OutWrite: native records each kept id (its page row gets CL_KEEPS); null = armed
        static string RkArm(ulong id)
        {
            if (!RkOn(id)) return null;
            foreach (ulong k in sRkKeep.Keys) { int r = CloudedIc.RhKeepArm(id, k); if (r < 0) { PatchCounters()[kRkArmFailed]++; return "rabbit-hole cloud: native keep arm " + r + " for " + k.ToString("X16"); } }
            return null;
        }

        public static string RhRecloudGate(Lot lot)
        {
            if (lot == null) return null;
            if (RkOn(lot.LotId)) return MtRecloudRefusal(lot);   // docs/1003: the rabbit holes stay live, no settle refusal, no job detach
            RabbitHole[] rhs;
            try { rhs = lot.GetObjects<RabbitHole>(); } catch (Exception) { return CloudedCareersSettleCore.RecloudRefusal(0, false); }
            // docs/370 sec. 201: a lot holding a rabbit hole never pages out; the old refusal / detach below is unreachable
            string settle = CloudedCareersSettleCore.RecloudRefusal(rhs == null ? 0 : rhs.Length, true);
            if (settle != null || rhs == null || rhs.Length == 0) return settle;
            string r = RhRecloudRefusal(lot);
            if (r != null) return r;
            RhRecloudDetach(lot);
            return null;
        }

        public static uint RhRecloudRowBits(Lot lot) { return CloudedReaderProxyCore.kFlagProxy | CloudedReaderProxyCore.kPxRabbitHole | RhLiveMapBits(lot); }

        // the lot's jobs / schools park (or, without park, NPC ones leave the manager) before CareerLocation.Dispose (which would
        // rebind or quit them: RepairLocation -> LeaveJob(kDebug)); returns the number detached. Only RhRecloudGate calls it.
        static int RhRecloudDetach(Lot lot)
        {
            MtRelease(lot);   // sec. 62: map tags unsubscribe first, so the destroy below does not drop them
            int n = 0;
            foreach (RabbitHole rh in lot.GetObjects<RabbitHole>())
                if (rh != null && rh.CareerLocations != null)
                    foreach (CareerLocation loc in rh.CareerLocations.Values)
                        if (loc != null && loc.Workers != null)
                            foreach (SimDescription d in new List<SimDescription>(loc.Workers))
                            {
                                CareerManager cm = d == null ? null : d.CareerManager;
                                if (cm == null) continue;
                                if (RhParkOn() || RhScope(d) != CloudedRhLiveCore.kUnseen) { RhHhDetach(d, loc); n++; continue; }   // docs/370 sec. 74 / 159: park, never quit
                                Occupation job = cm.Occupation != null && cm.Occupation.CareerLoc == loc ? cm.Occupation : null;
                                Occupation school = cm.School != null && cm.School.CareerLoc == loc ? cm.School : null;
                                if (job == null && school == null) continue;
                                foreach (Occupation o in new Occupation[] { job, school }) if (o is Career) sRhOwner.SetValue(o, rh.ObjectId);   // rebind by id
                                if (job != null) sRhJob.SetValue(cm, null);
                                if (school != null) sRhSchool.SetValue(cm, null);
                                RhHeld h;
                                if (!sRhHeld.TryGetValue(d, out h)) sRhHeld[d] = h = new RhHeld();
                                if (job != null) h.Job = job;
                                if (school != null) h.School = school;
                                n++;
                            }
            if (n > 0) CbDiag("cloudedborn: rhlive recloud detach lot=0x" + lot.LotId.ToString("X16") + " jobs=" + n);
            return n;
        }

        // harness ops: rhlive = rows out + held jobs; rhquery / rhjoblist = run one reader (engine query, a career's job list) and
        // report the page-ins; rhrecloud = the re-cloud answer for the lot of the first household job and of the first loaded
        // rabbit-hole lot no household job is bound to (the re-cloud itself runs on the re-cloud branch)
        static string RhLiveCheck(string op)
        {
            int before = 0, n = CbCount();
            for (int i = 0; i < n; i++) if (CbIsProxy(CloudedIc.Id(i), CloudedReaderProxyCore.kPxRabbitHole)) before++;
            if (op == "rhquery") Sims3.Gameplay.Queries.GetObjects<RabbitHole>();
            if (op == "rhjoblist")
                foreach (Household h in Household.sHouseholdList)
                    if (h != null) foreach (SimDescription d in h.AllSimDescriptions)
                            if (d != null && d.CareerManager != null && d.CareerManager.Occupation is Career) { List<CareerLocation> l = ((Career)d.CareerManager.Occupation).Locations; goto done; }
            done:
            if (op == "rhrecloud")
            {
                string hh = "none", npc = "none";
                foreach (RabbitHole rh in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                {
                    Lot lot = rh == null ? null : rh.LotCurrent;
                    if (lot == null) continue;
                    string r = RhRecloudRefusal(lot);
                    if (r != null && r.StartsWith("household") && hh == "none") hh = "0x" + lot.LotId.ToString("X16") + " refused=" + r;
                    if (r == null && npc == "none") npc = "0x" + lot.LotId.ToString("X16") + " ok";
                }
                return "cloudedborn: rhrecloud hh " + hh + " npc " + npc;
            }
            int after = 0, held = 0, hhHeld = 0;
            n = CbCount();
            for (int i = 0; i < n; i++) if (CbIsProxy(CloudedIc.Id(i), CloudedReaderProxyCore.kPxRabbitHole)) after++;
            foreach (KeyValuePair<SimDescription, RhHeld> kv in sRhHeld) { held++; if (RhScope(kv.Key) == CloudedRhLiveCore.kHousehold) hhHeld++; }
            return "cloudedborn: " + op + " rhout " + before + " -> " + after + " held " + held + " hh " + hhHeld + " anyout " + sRhAnyOut + " on " + RhLiveOn();
        }
    }
}
