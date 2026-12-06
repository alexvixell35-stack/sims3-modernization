using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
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
            if (Instantiator.kCloudedMapTags) ApplyCloudedMapTags();   // docs/370 sec. 62 (CloudedMapTag.cs): map tags of out rabbit holes served from records
            if (Instantiator.kCloudedRhAway) ApplyCloudedRhAway();   // docs/370 sec. 77 (CloudedRhAway.cs): clouded = away for readers without a household plan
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
                if (d == null) return CloudedRhLiveCore.kHousehold;
                Household h = d.Household;
                if (h == null || h == Household.ActiveHousehold) return CloudedRhLiveCore.kHousehold;
                Sim s = d.CreatedSim;
                if (s == null) return CloudedRhLiveCore.kUnseen;
                return s == Sim.ActiveActor ? CloudedRhLiveCore.kHousehold : CloudedRhLiveCore.kInstantiated;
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
                        if (RhScope(kv.Key) != CloudedRhLiveCore.kUnseen) { string hw = RhHhMust(kv.Key, o); if (hw != null) return hw; continue; }   // docs/370 sec. 74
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
                    ulong id = CloudedNative.Id(i);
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
                    if (RhAwayOn() && CloudedRhQueryCore.Away(cls, site)) { RhqNote(CloudedRhQueryCore.kAway, site, 0); return GetObjectsOrig(type); }   // docs/376 sec. 11.1: not there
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
                uint f = CbRow(CloudedNative.Id(i));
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

        public static uint RhRecloudRowBits(Lot lot) { return CloudedReaderProxyCore.kFlagProxy | CloudedReaderProxyCore.kPxRabbitHole | RhLiveMapBits(lot); }

        // the lot's NPC jobs / schools leave the manager before CareerLocation.Dispose (which would rebind or quit them) and wait in
        // the hold like a load-time hold; returns the number detached
        public static int RhRecloudDetach(Lot lot)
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
                                if (RhScope(d) != CloudedRhLiveCore.kUnseen) { RhHhDetach(d, loc); continue; }   // docs/370 sec. 74: park, never quit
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
            for (int i = 0; i < n; i++) if (CbIsProxy(CloudedNative.Id(i), CloudedReaderProxyCore.kPxRabbitHole)) before++;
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
            for (int i = 0; i < n; i++) if (CbIsProxy(CloudedNative.Id(i), CloudedReaderProxyCore.kPxRabbitHole)) after++;
            foreach (KeyValuePair<SimDescription, RhHeld> kv in sRhHeld) { held++; if (RhScope(kv.Key) == CloudedRhLiveCore.kHousehold) hhHeld++; }
            return "cloudedborn: " + op + " rhout " + before + " -> " + after + " held " + held + " hh " + hhHeld + " anyout " + sRhAnyOut + " on " + RhLiveOn();
        }
    }
}
