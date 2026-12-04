using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Run-end invariants (docs/901 §4.4, docs/918): one read-only pass that lists stuck, orphaned and dead-held state, so every
    // run that closes through the harness (queue.ts job end, the slot spool's close) is a bug detector. The agent reports raw
    // candidate rows; tools/harness/invariants.ts decides which are by design (stuck-rule.ts and its by-design list) and writes
    // invariants.jsonl into the run dir.
    //   invariants {baseline?: false, stuck_min?: 120, still_min?: 3, far_m?: 10, probes?: 6, top?: 8}
    //     baseline: true = remember the alarm / broadcaster / listener numbers as the run start (call it at job start) and warm
    //     the static-field scan; the answer then has no rows. Rows (one per violation, "check" names the kind):
    //       stuck       a Sim whose head interaction has been the head for >= stuck_min sim minutes (sim_health's watcher)
    //       in_use      an object whose ActorsUsingMe holds a Sim that is gone (destroyed, not the instantiated Sim of its
    //                   description) or elsewhere (no queued interaction targets the object, not its posture container, not
    //                   parent or child of it, and >= far_m metres away)
    //       line        a SimQueue on an object (any SimQueue field: Fridge.Line, Bar.Line, ServingContainerGroup.mSimsInLine
    //                   ...) that holds a gone Sim or a Sim with no queued interaction on that object (a stale line entry)
    //       reserved    an object's ReferenceList / RoutingReferenceList that holds a gone Sim
    //       hidden      a Sim in a hidden room it cannot leave (ts3fixes HrReachesOutside, as sim_health's trapped), or in
    //                   the world at a point with no lot (outside the world) or at a NaN position
    //       route_still a Sim that routes and has not moved for >= still_min sim minutes
    //       boxed       a standing Sim, still for >= still_min sim minutes, whose probe plan to a point 6-8 m away fails (at
    //                   most `probes` plans a call, the stillest first; the plan runs no route)
    //       dead_alarm / dead_broadcaster / dead_listener / dead_listener_target: alarms whose owner is destroyed, reaction
    //                   broadcasters whose object is gone, event listeners whose owner / target is gone, listeners whose
    //                   delegate target holds a gone object; per type, with n now and n0 at the baseline (rows only when n > n0)
    //       growth      alarms / broadcasters / listeners total grew >= 25% and >= 200 since the baseline
    //       dead_held   a static field of a mod assembly whose value holds destroyed GameObjects (up to three levels into
    //                   lists, arrays and dictionaries; types with a static initializer only in Ts3Agent / Ts3Fixes, so the
    //                   read runs no constructor), or one of leak_census's EA registries with gone keys (the etderef walk's
    //                   question, without ErrorTrap)
    //       etderef     ts3fixes etderefdiag lines written this session (counter 2415): ErrorTrap found destroyed objects held
    //   state_digest {top?: 40}: compact state for off-against-on diffs: per Sim lot, head interaction, queue length; object
    //     counts per class.
    //   seed_stale_line {sim?, target?, clear?: false} (TEST ONLY, docs/918 proof): puts the Sim (default: the active Sim) into
    //     the SimQueue of the target (default: the nearest object with one on the Sim's lot) without any interaction, a stale
    //     line entry; clear: true takes every seeded entry out again.
    public static partial class Handlers
    {
        static void RegisterInvariants()
        {
            Dispatcher.Register("invariants", Invariants);
            Dispatcher.Register("state_digest", StateDigest);
            Dispatcher.Register("seed_stale_line", SeedStaleLine);
        }

        static Dictionary<string, int> sInvBase;       // run-start numbers (baseline call), by "<section>.<key>"
        static List<FieldInfo> sInvStatics;            // static fields that can hold GameObjects, found once
        static readonly Dictionary<Type, FieldInfo[]> sInvLineFields = new Dictionary<Type, FieldInfo[]>();
        static FieldInfo sInvQueueList, sInvRecordSim;

        static object Invariants(Args a)
        {
            RequireLive();
            DateTime t0 = DateTime.UtcNow;
            ShLookUp();
            ShEnsureWatching();
            bool baseline = a.Bool("baseline", false);
            int top = (int)a.Long("top", 8);
            long now = SimClock.CurrentTicks;
            Dictionary<string, object> r = Util.Obj();
            List<object> rows = new List<object>();
            Dictionary<string, object> ms = Util.Obj();
            Dictionary<string, int> counts = new Dictionary<string, int>();
            Dictionary<Sim, bool> actors = new Dictionary<Sim, bool>();
            foreach (Sim s in new List<Sim>(LotManager.Actors)) if (s != null && !s.HasBeenDestroyed) { actors[s] = true; ShTrackOf(s, now); }

            long t = InvMs(t0);
            if (!baseline) InvSims(a, actors, now, rows);
            ms["sims"] = InvMs(t0) - t; t = InvMs(t0);
            if (!baseline) InvObjects(a, actors, rows);
            ms["objects"] = InvMs(t0) - t; t = InvMs(t0);
            InvCounts(top, baseline, rows, counts);
            ms["counts"] = InvMs(t0) - t; t = InvMs(t0);
            InvStatics(baseline, rows);
            ms["statics"] = InvMs(t0) - t;
            int[] fc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (!baseline && fc != null && fc.Length > 2415 && fc[2415] > 0)
            {
                Dictionary<string, object> e = InvRow("etderef", null, null);
                e["n"] = fc[2415];
                e["detail"] = "etderef: lines in ts3native.log (ErrorTrap found destroyed objects still referenced)";
                rows.Add(e);
            }
            if (baseline) sInvBase = counts;
            r["baseline"] = baseline;
            r["has_baseline"] = sInvBase != null;
            r["sim_minutes"] = Math.Round(SimClock.ElapsedTime(TimeUnit.Minutes), 1);
            r["sims"] = actors.Count;
            r["counts"] = counts;
            r["rows"] = rows;
            r["section_ms"] = ms;
            r["elapsed_ms"] = InvMs(t0);
            return r;
        }

        static long InvMs(DateTime t0) { return (long)(DateTime.UtcNow - t0).TotalMilliseconds; }

        static Dictionary<string, object> InvRow(string check, Sim s, GameObject o)
        {
            Dictionary<string, object> row = Util.Obj();
            row["check"] = check;
            if (s != null)
            {
                row["sim"] = s.SimDescription != null ? s.FullName : "?";
                row["oid"] = s.ObjectId.Value.ToString("X16");
                Household active = Household.ActiveHousehold;
                row["scope"] = s.HasBeenDestroyed ? "gone" : s == Sims3.Gameplay.Core.PlumbBob.SelectedActor ? "selected"
                    : s.SimDescription != null && active != null && s.SimDescription.Household == active ? "household" : "npc";
            }
            if (o != null)
            {
                row["object"] = o.GetType().Name;
                row["object_id"] = Util.Id(o.ObjectId);
                if (!o.HasBeenDestroyed)
                {
                    Lot l = o.LotCurrent;
                    row["lot"] = l != null ? Util.LotName(l) : null;
                    Vector3 p = o.Position;
                    row["x"] = Math.Round(p.x, 1); row["z"] = Math.Round(p.z, 1);
                }
            }
            return row;
        }

        static void InvSimFields(Dictionary<string, object> row, Sim s, long now)
        {
            ShTrack t = ShTrackOf(s, now);
            row["interaction"] = t.HeadName;
            row["definition"] = t.HeadDef;
            row["interaction_min"] = t.HeadName != null ? Math.Round(SimClock.ConvertFromTicks(now - t.HeadSince, TimeUnit.Minutes), 1) : 0.0;
            row["still_min"] = Math.Round(SimClock.ConvertFromTicks(now - t.PosSince, TimeUnit.Minutes), 1);
            bool routing = false;
            try { routing = s.SimRoutingComponent != null && s.SimRoutingComponent.IsRouting; } catch (Exception) { }
            row["routing"] = routing;
            row["posture"] = ShPosture(s);
            row["uf_hold"] = ShHeld(s, now);
            row["queue"] = s.InteractionQueue != null ? s.InteractionQueue.Count : 0;
            Lot l = s.LotCurrent;
            row["lot"] = l != null ? Util.LotName(l) : null;
            Vector3 p = s.Position;
            row["x"] = Math.Round(p.x, 1); row["z"] = Math.Round(p.z, 1);
        }

        // checks on the Sims themselves: stuck head, hidden room / outside the world, routing without moving, boxed in
        static void InvSims(Args a, Dictionary<Sim, bool> actors, long now, List<object> rows)
        {
            double stuckMin = a.Double("stuck_min", 120), stillMin = a.Double("still_min", 3);
            int probes = (int)a.Long("probes", 6);
            List<KeyValuePair<double, Sim>> still = new List<KeyValuePair<double, Sim>>();
            foreach (Sim s in actors.Keys)
            {
                if (s.SimDescription == null) continue;
                ShTrack t = ShTrackOf(s, now);
                double headMin = t.HeadName != null ? SimClock.ConvertFromTicks(now - t.HeadSince, TimeUnit.Minutes) : 0;
                double stillFor = SimClock.ConvertFromTicks(now - t.PosSince, TimeUnit.Minutes);
                bool routing = false;
                try { routing = s.SimRoutingComponent != null && s.SimRoutingComponent.IsRouting; } catch (Exception) { }
                if (headMin >= stuckMin) { Dictionary<string, object> row = InvRow("stuck", s, null); InvSimFields(row, s, now); rows.Add(row); }
                if (routing && stillFor >= stillMin) { Dictionary<string, object> row = InvRow("route_still", s, null); InvSimFields(row, s, now); rows.Add(row); }
                Vector3 p = s.Position;
                Lot lot = s.LotCurrent;
                string where = null;
                if (float.IsNaN(p.x) || float.IsNaN(p.z)) where = "NaN position";
                else if (s.InWorld && LotManager.GetLotAtPoint(p) == null) where = "no lot at its position (outside the world)";
                else if (lot != null && !lot.IsWorldLot && !LotManager.RoomIdIsOutside(s.RoomId) && lot.IsRoomHidden(s.RoomId) && ShTrapped(s, lot, s.RoomId) == true)
                    where = "hidden room " + s.RoomId + " it cannot leave";
                if (where != null) { Dictionary<string, object> row = InvRow("hidden", s, null); InvSimFields(row, s, now); row["detail"] = where; rows.Add(row); }
                if (!routing && s.InWorld && stillFor >= stillMin && ShPosture(s) == "StandingPosture" && !ShHeld(s, now))
                    still.Add(new KeyValuePair<double, Sim>(stillFor, s));
            }
            still.Sort(delegate(KeyValuePair<double, Sim> x, KeyValuePair<double, Sim> y) { return y.Key.CompareTo(x.Key); });
            int probed = 0;
            foreach (KeyValuePair<double, Sim> kv in still)
            {
                if (probed++ >= probes) break;
                Sim s = kv.Value;
                try
                {
                    Route probe = s.CreateRoute();
                    probe.DoRouteFail = false;
                    probe.PlanToPointRadialRange(s.Position, 6f, 8f, RouteDistancePreference.PreferNearestToRouteOrigin, RouteOrientationPreference.NoPreference, 0UL, null);
                    if (!probe.PlanResult.Succeeded())
                    {
                        Dictionary<string, object> row = InvRow("boxed", s, null); InvSimFields(row, s, now);
                        row["detail"] = "no route 6-8 m out: " + probe.PlanResult.mType;
                        rows.Add(row);
                    }
                }
                catch (Exception) { }
            }
        }

        static bool InvGone(Sim s, Dictionary<Sim, bool> actors)
        {
            try { return s == null || s.HasBeenDestroyed || !actors.ContainsKey(s) || s.SimDescription == null || s.SimDescription.CreatedSim != s; }
            catch (Exception) { return true; }
        }

        // the Sim has business with the object: a queued interaction targets it, it is the posture container, or one carries the other
        static bool InvBusyWith(Sim s, GameObject o)
        {
            try
            {
                if (s.InteractionQueue != null)
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                        if (i != null && i.Target == o) return true;
                if (s.Posture != null && s.Posture.Container == o) return true;
                if (s.Parent == o || o.Parent == s) return true;
            }
            catch (Exception) { return true; }
            return false;
        }

        // checks on the objects: use lists, lines, routing reservation lists (one pass over every GameObject)
        static void InvObjects(Args a, Dictionary<Sim, bool> actors, List<object> rows)
        {
            float farM = (float)a.Double("far_m", 10);
            Dictionary<string, bool> seen = new Dictionary<string, bool>();
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                if (o == null || o is Sim) continue;
                try
                {
                    if (o.HasBeenDestroyed) continue;
                    List<Sim> users = o.ActorsUsingMe;
                    if (users != null)
                        for (int i = 0; i < users.Count; i++)
                        {
                            Sim s = users[i];
                            bool gone = InvGone(s, actors);
                            if (!gone && (InvBusyWith(s, o) || (s.Position - o.Position).Length() < farM)) continue;
                            InvAddOnce(rows, seen, "in_use", s, o, gone ? "gone Sim in ActorsUsingMe" : "Sim elsewhere, no interaction on it, in ActorsUsingMe");
                        }
                    InvRefList(rows, seen, o, o.ReferenceList, "ReferenceList", actors);
                    InvRefList(rows, seen, o, o.RoutingReferenceList, "RoutingReferenceList", actors);
                    foreach (FieldInfo f in InvLineFields(o.GetType()))
                    {
                        object line = f.GetValue(o);
                        IList q = line == null ? null : sInvQueueList.GetValue(line) as IList;
                        if (q == null) continue;
                        for (int i = 0; i < q.Count; i++)
                        {
                            Sim s = q[i] == null ? null : sInvRecordSim.GetValue(q[i]) as Sim;
                            bool gone = InvGone(s, actors);
                            if (!gone && InvBusyWith(s, o)) continue;
                            InvAddOnce(rows, seen, "line", s, o, (gone ? "gone Sim" : "Sim with no interaction on it") + " in " + f.Name + " (place " + (i + 1) + " of " + q.Count + ")");
                        }
                    }
                }
                catch (Exception) { }
            }
        }

        static void InvRefList(List<object> rows, Dictionary<string, bool> seen, GameObject o, List<Sim> l, string name, Dictionary<Sim, bool> actors)
        {
            if (l == null) return;
            for (int i = 0; i < l.Count; i++)
                if (InvGone(l[i], actors)) InvAddOnce(rows, seen, "reserved", l[i], o, "gone Sim in " + name);
        }

        static void InvAddOnce(List<object> rows, Dictionary<string, bool> seen, string check, Sim s, GameObject o, string detail)
        {
            string k = check + "|" + (s != null ? s.ObjectId.Value : 0) + "|" + o.ObjectId.Value + "|" + detail;
            if (seen.ContainsKey(k)) return;
            seen[k] = true;
            Dictionary<string, object> row = InvRow(check, s, o);
            if (s != null && !s.HasBeenDestroyed) { row["sim_interaction"] = ShTrackOf(s, SimClock.CurrentTicks).HeadName; }
            row["detail"] = detail;
            rows.Add(row);
        }

        // SimQueue fields of a class, found once (Fridge.Line, Bar.Line, ServingContainerGroup.mSimsInLine, TrainSet.mDoorLine ...)
        static FieldInfo[] InvLineFields(Type t)
        {
            FieldInfo[] fs;
            if (sInvLineFields.TryGetValue(t, out fs)) return fs;
            if (sInvQueueList == null)
            {
                sInvQueueList = typeof(SimQueue).GetField("mQueue", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                Type rec = typeof(SimQueue).GetNestedType("QueueRecord", BindingFlags.NonPublic | BindingFlags.Public);
                sInvRecordSim = rec != null ? rec.GetField("Sim") : null;
            }
            List<FieldInfo> l = new List<FieldInfo>();
            if (sInvQueueList != null && sInvRecordSim != null)
                for (Type x = t; x != null && x != typeof(object); x = x.BaseType)
                    foreach (FieldInfo f in x.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (typeof(SimQueue).IsAssignableFrom(f.FieldType)) l.Add(f);
            fs = l.ToArray();
            sInvLineFields[t] = fs;
            return fs;
        }

        // alarm, broadcaster and listener numbers (leak_census sections), against the run start
        static void InvCounts(int top, bool baseline, List<object> rows, Dictionary<string, int> counts)
        {
            Dictionary<string, object> al = LcAlarms(top), bc = LcBroadcasters(top), ev = LcEvents(top, true);
            InvNum(counts, "alarms.total", al["total"]); InvNum(counts, "broadcasters.total", bc["total"]); InvNum(counts, "listeners.total", ev["total"]);
            InvDead(counts, "dead_alarm", al, "gone_owner_types");
            InvDead(counts, "dead_broadcaster", bc, "gone_by_object_type");
            InvDead(counts, "dead_listener", ev, "gone_by_event");
            InvDead(counts, "dead_listener_target", ev, "target_holds_gone_by_delegate");
            if (baseline) return;
            foreach (KeyValuePair<string, int> kv in counts)
            {
                int n0 = 0;
                if (sInvBase != null) sInvBase.TryGetValue(kv.Key, out n0);
                int dot = kv.Key.IndexOf('.');
                string sec = kv.Key.Substring(0, dot), what = kv.Key.Substring(dot + 1);
                if (what == "total")
                {
                    if (sInvBase == null || kv.Value - n0 < 200 || kv.Value < n0 * 1.25) continue;
                    Dictionary<string, object> g = InvRow("growth", null, null);
                    g["what"] = sec; g["n"] = kv.Value; g["n0"] = n0; rows.Add(g);
                    continue;
                }
                if (kv.Value <= n0) continue;
                Dictionary<string, object> row = InvRow(sec, null, null);
                row["what"] = what; row["n"] = kv.Value; row["n0"] = sInvBase != null ? (object)n0 : null;
                rows.Add(row);
            }
        }

        static void InvNum(Dictionary<string, int> counts, string k, object v) { if (v is int) counts[k] = (int)v; }

        static void InvDead(Dictionary<string, int> counts, string check, Dictionary<string, object> sec, string key)
        {
            Dictionary<string, object> d = sec.ContainsKey(key) ? sec[key] as Dictionary<string, object> : null;
            if (d == null) return;
            foreach (KeyValuePair<string, object> kv in d) if (kv.Value is int && kv.Key != "(other)") counts[check + "." + kv.Key] = (int)kv.Value;
        }

        // the etderef walk's question for static fields: which static field still holds destroyed GameObjects
        static void InvStatics(bool baseline, List<object> rows)
        {
            if (sInvStatics == null) sInvStatics = InvFindStatics();
            if (baseline) return;
            // EA's own registries: leak_census's curated list of statics keyed by GameObject / SimDescription (gone keys)
            foreach (KeyValuePair<string, object> kv in LcStatics())
            {
                Dictionary<string, object> e = kv.Value as Dictionary<string, object>;
                if (e == null || !(e["gone_keys"] is int) || (int)e["gone_keys"] == 0) continue;
                Dictionary<string, object> row = InvRow("dead_held", null, null);
                row["what"] = kv.Key; row["n"] = e["gone_keys"]; row["of"] = e["count"];
                rows.Add(row);
            }
            foreach (FieldInfo f in sInvStatics)
            {
                object v;
                try { v = f.GetValue(null); } catch (Exception) { continue; }
                if (v == null) continue;
                int dead = 0, seen = 0;
                Dictionary<string, int> types = new Dictionary<string, int>();
                InvWalk(v, 0, ref dead, ref seen, types);
                if (dead == 0) continue;
                Dictionary<string, object> row = InvRow("dead_held", null, null);
                row["what"] = f.DeclaringType.FullName + "." + f.Name;
                row["n"] = dead; row["of"] = seen;
                row["types"] = LcTop(types, 3);
                rows.Add(row);
            }
        }

        static void InvWalk(object v, int depth, ref int dead, ref int seen, Dictionary<string, int> types)
        {
            if (v == null || seen > 50000) return;
            GameObject g = v as GameObject;
            if (g != null) { seen++; bool d; try { d = g.HasBeenDestroyed; } catch (Exception) { d = true; } if (d) { dead++; LcBump(types, g.GetType().Name); } return; }
            if (depth >= 3 || v is string) return;
            IDictionary dict = v as IDictionary;
            if (dict != null) { foreach (DictionaryEntry e in dict) { InvWalk(e.Key, depth + 1, ref dead, ref seen, types); InvWalk(e.Value, depth + 1, ref dead, ref seen, types); } return; }
            IEnumerable en = v as IEnumerable;
            if (en != null) foreach (object x in en) InvWalk(x, depth + 1, ref dead, ref seen, types);
        }

        static readonly string[] kInvSkipAsm = { "mscorlib", "System", "System.Xml", "ScriptCore", "SimIFace", "Sims3Metadata", "UI" };

        // Mod assemblies only (EA's registries come from leak_census's curated list above). Reading a static field runs the
        // type's static constructor if it has not run yet, so a read-only pass reads only types with no type initializer
        // (nothing to run: a lazily filled cache is read as it is), except in our own assemblies, whose initializers ran at load.
        static List<FieldInfo> InvFindStatics()
        {
            List<FieldInfo> l = new List<FieldInfo>();
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string an = asm.GetName().Name;
                if (Array.IndexOf(kInvSkipAsm, an) >= 0 || an.StartsWith("Sims3") || an.StartsWith("Mono.") || an.StartsWith("System.")) continue;
                bool own = an.StartsWith("Ts3Agent") || an.StartsWith("Ts3Fixes");
                Type[] ts;
                try { ts = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { ts = e.Types; } catch (Exception) { continue; }
                foreach (Type t in ts)
                {
                    if (t == null || t.ContainsGenericParameters || (!own && t.TypeInitializer != null)) continue;
                    FieldInfo[] fs;
                    try { fs = t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); } catch (Exception) { continue; }
                    foreach (FieldInfo f in fs) if (!f.IsLiteral && InvCanHold(f.FieldType, 0)) l.Add(f);
                }
            }
            return l;
        }

        // the field's type can hold a GameObject: itself, or (up to three levels) an array or generic collection of one
        static bool InvCanHold(Type t, int depth)
        {
            if (typeof(GameObject).IsAssignableFrom(t)) return true;
            if (depth >= 3) return false;
            if (t.IsArray) return InvCanHold(t.GetElementType(), depth + 1);
            if (t.IsGenericType && typeof(IEnumerable).IsAssignableFrom(t))
                foreach (Type ga in t.GetGenericArguments()) if (InvCanHold(ga, depth + 1)) return true;
            return false;
        }

        static object StateDigest(Args a)
        {
            RequireLive();
            int top = (int)a.Long("top", 40);
            long now = SimClock.CurrentTicks;
            ShLookUp();
            ShEnsureWatching();
            List<object> sims = new List<object>();
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                ShTrack t = ShTrackOf(s, now);
                Dictionary<string, object> o = Util.Obj();
                o["sim"] = s.FullName;
                o["lot"] = s.LotCurrent != null ? Util.LotName(s.LotCurrent) : null;
                o["interaction"] = t.HeadName;
                o["queue"] = s.InteractionQueue != null ? s.InteractionQueue.Count : 0;
                sims.Add(o);
            }
            Dictionary<string, int> byType = new Dictionary<string, int>();
            int total = 0;
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>()) if (g != null) { total++; LcBump(byType, g.GetType().Name); }
            Dictionary<string, object> r = Util.Obj();
            r["sim_minutes"] = Math.Round(SimClock.ElapsedTime(TimeUnit.Minutes), 1);
            r["sims"] = sims;
            r["objects"] = total;
            r["by_type"] = LcTop(byType, top);
            return r;
        }

        // TEST ONLY (docs/918 proof): a stale line entry, as a Sim left in a SimQueue after its interaction ended
        static readonly List<KeyValuePair<object, object>> sInvSeeded = new List<KeyValuePair<object, object>>();
        static object SeedStaleLine(Args a)
        {
            RequireLive();
            InvLineFields(typeof(GameObject));
            if (sInvQueueList == null || sInvRecordSim == null) throw new McpException("seed_stale_line: SimQueue.mQueue / QueueRecord.Sim not found");
            Dictionary<string, object> r = Util.Obj();
            if (a.Bool("clear", false))
            {
                int n = 0;
                foreach (KeyValuePair<object, object> kv in sInvSeeded) { IList q = sInvQueueList.GetValue(kv.Key) as IList; if (q != null && q.Contains(kv.Value)) { q.Remove(kv.Value); n++; } }
                sInvSeeded.Clear();
                r["cleared"] = n;
                return r;
            }
            Sim sim = OrderSim(a);
            GameObject target = a.Has("target") ? FindTarget(a, "target") : null;
            FieldInfo lf = null;
            if (target != null) { FieldInfo[] fs = InvLineFields(target.GetType()); if (fs.Length > 0) lf = fs[0]; }
            else
            {
                float best = float.MaxValue;
                foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                {
                    if (o == null || o.HasBeenDestroyed || o.LotCurrent != sim.LotCurrent) continue;
                    FieldInfo[] fs = InvLineFields(o.GetType());
                    if (fs.Length == 0 || fs[0].GetValue(o) == null) continue;
                    float d = (o.Position - sim.Position).LengthSqr();
                    if (d < best) { best = d; target = o; lf = fs[0]; }
                }
            }
            if (target == null || lf == null) throw new McpException("seed_stale_line: no object with a SimQueue" + (a.Has("target") ? " (target has none)" : " on " + sim.FullName + "'s lot"));
            object line = lf.GetValue(target);
            if (line == null) throw new McpException("seed_stale_line: " + target.GetType().Name + "." + lf.Name + " is null");
            Type rec = sInvRecordSim.DeclaringType;
            ConstructorInfo ci = rec.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Sim), typeof(float), typeof(SimQueue.WaitBehavior) }, null);
            if (ci == null) throw new McpException("seed_stale_line: QueueRecord(Sim, float, WaitBehavior) not found");
            object record = ci.Invoke(new object[] { sim, 60f, SimQueue.WaitBehavior.Default });
            ((IList)sInvQueueList.GetValue(line)).Add(record);
            sInvSeeded.Add(new KeyValuePair<object, object>(line, record));
            r["sim"] = sim.FullName;
            r["target"] = target.GetType().Name;
            r["target_id"] = Util.Id(target.ObjectId);
            r["field"] = lf.Name;
            return r;
        }
    }
}
