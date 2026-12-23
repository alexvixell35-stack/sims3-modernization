using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // venueamb_force (repros venueambclosed-force and venueambskip-force, docs/3000).
    //   {case: "closed", op: "setup"}   picks a bar, lounge or club lot that is not open now (after clock_hour) and has an
    //                                   ambience manager.
    //   {case: "closed", op: "trigger"} makes two RoomAmbience objects on that lot the way a closed venue holds them after
    //                                   Close's StopSounds (no loop playing, count kept at EA's mid and high thresholds)
    //                                   and calls EA's RoomAmbience.RemoveSim on each (one patron leaves). Each object is
    //                                   disposed right after (its loop, if one started, stops).
    //   {case: "skip", op: "setup"}     picks an indoor Sim on a lot that is not an open venue (a household Sim at home first).
    //   {case: "skip", op: "trigger"}   calls the lot manager's AddSimToRoom(sim) `calls` times (default 2000) and reads the
    //                                   manager's sound state (loops playing, Sims counted) before and after.
    //   {op: "read"}                    line "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //     closed: BROKEN = EA started loops in the closed venue (would up); FIXED = none started, counts lowered as EA does.
    //     skip:   BROKEN = EA's path ran on the not-open lot (would up); FIXED = skipped (fixed up); both need the sound state
    //             unchanged (no loop started, no Sim counted), which is EA's own result there.
    public static partial class Handlers
    {
        static void RegisterForceVenueAmbience() { Dispatcher.Register("venueamb_force", ForceVenueAmbience); }

        const BindingFlags kVafAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sVafRoom = typeof(VenueAmbienceManager).GetNestedType("RoomAmbience", BindingFlags.NonPublic | BindingFlags.Public);
        static string sVafCase;
        static Lot sVafLot;
        static Sim sVafSim;
        static int[] sVafBase, sVafAfter;
        static int sVafStarted, sVafCalls, sVafCountOk, sVafLoopsBefore, sVafLoopsAfter, sVafPopBefore, sVafPopAfter;
        static double sVafMs;

        static int[] VafCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 31607) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object VafGet(object o, string f) { FieldInfo fi = (o is Type ? (Type)o : o.GetType()).GetField(f, kVafAll); if (fi == null) throw new McpException("venueamb_force: member " + f + " not found"); return fi.GetValue(o is Type ? null : o); }
        static void VafSet(object o, string f, object v) { FieldInfo fi = o.GetType().GetField(f, kVafAll); if (fi == null) throw new McpException("venueamb_force: member " + f + " not found"); fi.SetValue(o, v); }

        // loops playing and Sims counted in one manager's rooms (the sound state)
        static void VafState(VenueAmbienceManager m, out int loops, out int pop)
        {
            loops = pop = 0;
            object rooms = VafGet(m, "mRoomAmbiences");
            IEnumerable vals = rooms.GetType().GetProperty("Values").GetValue(rooms, null) as IEnumerable;
            if (vals == null) return;
            foreach (object r in vals)
            {
                if ((uint)VafGet(r, "mSoundHandle") != 0u) loops++;
                int n = (int)VafGet(r, "mPopulationSize");
                if (n > 0) pop += n;
            }
        }

        static object ForceVenueAmbience(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sVafCase = a.Str("case", "");
                sVafLot = null; sVafSim = null; sVafAfter = null;
                Dictionary<string, object> r = Util.Obj();
                if (sVafCase == "closed")
                {
                    if (sVafRoom == null) throw new McpException("venueamb_force: VenueAmbienceManager+RoomAmbience not found");
                    int bars = 0;
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (l == null || !Bartending.IsVenueNightlifeVenue(l.GetMetaAutonomyType)) continue;
                        bars++;
                        if (l.VenueAmbienceManager != null && !l.IsOpenVenue()) { sVafLot = l; break; }
                    }
                    if (sVafLot == null) throw new McpException("venueamb_force: no bar, lounge or club lot that is closed now (" + bars + " nightlife lots; set the clock to a closed hour)");
                    r["lot"] = sVafLot.Name; r["type"] = sVafLot.GetMetaAutonomyType.ToString();
                }
                else if (sVafCase == "skip")
                {
                    for (int pass = 0; pass < 2 && sVafSim == null; pass++)  // pass 0: active household at home
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        {
                            if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsOutside || s.LotCurrent == null || s.LotCurrent.IsWorldLot) continue;
                            if (s.LotCurrent.VenueAmbienceManager == null || s.LotCurrent.IsOpenVenue()) continue;
                            if (pass == 0 && (s.Household != Household.ActiveHousehold || s.LotCurrent != s.LotHome)) continue;
                            sVafSim = s; sVafLot = s.LotCurrent; break;
                        }
                    if (sVafSim == null) throw new McpException("venueamb_force: no indoor Sim on a lot that is not an open venue");
                    r["sim"] = sVafSim.FullName; r["lot"] = sVafLot.Name; r["room"] = sVafSim.RoomId; r["residential"] = sVafLot.IsResidentialLot;
                }
                else throw new McpException("venueamb_force: case closed|skip");
                sVafBase = (int[])VafCounters().Clone();
                return r;
            }
            if (sVafLot == null || sVafBase == null) throw new McpException("venueamb_force: run op setup first");
            if (op == "trigger")
            {
                if (sVafLot.IsOpenVenue()) throw new McpException("venueamb_force: the lot is an open venue now (run op setup again)");
                if (sVafCase == "closed")
                {
                    ConstructorInfo ctor = sVafRoom.GetConstructor(kVafAll, null, new Type[] { typeof(Lot), typeof(Vector3) }, null);
                    MethodInfo remove = sVafRoom.GetMethod("RemoveSim", kVafAll, null, Type.EmptyTypes, null);
                    if (ctor == null || remove == null) throw new McpException("venueamb_force: RoomAmbience(Lot, Vector3) or RemoveSim not found");
                    int mid = (int)VafGet(typeof(VenueAmbienceManager), "kMidAmbienceThreshold"), high = (int)VafGet(typeof(VenueAmbienceManager), "kHighAmbienceThreshold");
                    sVafStarted = 0; sVafCountOk = 0; sVafCalls = 0;
                    sVafBase = (int[])VafCounters().Clone();
                    foreach (int n in new int[] { mid, high })
                    {
                        object room = ctor.Invoke(new object[] { sVafLot, sVafLot.Position });
                        try
                        {
                            VafSet(room, "mPopulationSize", n);
                            ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), room, remove))();  // bind-ok: concrete; hooked, so Invoke would throw
                            sVafCalls++;
                            if ((uint)VafGet(room, "mSoundHandle") != 0u) sVafStarted++;
                            if ((int)VafGet(room, "mPopulationSize") == n - 1) sVafCountOk++;
                        }
                        finally { ((IDisposable)room).Dispose(); }
                    }
                    sVafAfter = (int[])VafCounters().Clone();
                    Dictionary<string, object> t = Util.Obj();
                    t["calls"] = sVafCalls; t["loops_started"] = sVafStarted; t["counts_lowered"] = sVafCountOk; t["mid"] = mid; t["high"] = high;
                    return t;
                }
                if (sVafSim.HasBeenDestroyed || sVafSim.LotCurrent != sVafLot || sVafSim.IsOutside) throw new McpException("venueamb_force: the Sim moved (run op setup again)");
                VenueAmbienceManager m = sVafLot.VenueAmbienceManager;
                sVafCalls = (int)a.Long("calls", 2000);
                if (sVafCalls < 1 || sVafCalls > 20000) throw new McpException("calls must be 1..20000");
                VafState(m, out sVafLoopsBefore, out sVafPopBefore);
                sVafBase = (int[])VafCounters().Clone();
                long t0 = DateTime.UtcNow.Ticks;
                for (int i = 0; i < sVafCalls; i++) m.AddSimToRoom(sVafSim);
                long t1 = DateTime.UtcNow.Ticks;
                sVafAfter = (int[])VafCounters().Clone();
                sVafMs = (t1 - t0) / 10000.0;
                VafState(m, out sVafLoopsAfter, out sVafPopAfter);
                Dictionary<string, object> k = Util.Obj();
                k["calls"] = sVafCalls; k["ms"] = Math.Round(sVafMs, 2); k["loops"] = sVafLoopsBefore + "->" + sVafLoopsAfter; k["counted"] = sVafPopBefore + "->" + sVafPopAfter;
                return k;
            }
            if (op != "read") throw new McpException("venueamb_force: op setup|trigger|read");
            if (sVafAfter == null) throw new McpException("venueamb_force: run op trigger before read");
            int first = sVafCase == "closed" ? 31600 : 31604;
            int would = sVafAfter[first] - sVafBase[first], fix = sVafAfter[first + 1] - sVafBase[first + 1], err = sVafAfter[first + 2] - sVafBase[first + 2];
            string swName = sVafCase == "closed" ? "venueambclosed" : "venueambskip";
            bool? on = ModOn(swName);
            string verdict, line;
            if (sVafCase == "closed")
            {
                bool counts = sVafCountOk == sVafCalls;
                verdict = err > 0 || !counts ? "NOBUG" : would == sVafCalls && fix == 0 && sVafStarted == sVafCalls ? "BROKEN" : fix == sVafCalls && would == 0 && sVafStarted == 0 ? "FIXED" : "NOBUG";
                line = "venueambclosed force (switch " + (on == true ? "on" : "off") + "): closed venue " + sVafLot.Name + ", " + sVafCalls + " patrons left rooms at the mid and high thresholds with no loop playing: loops started "
                    + sVafStarted + ", counts lowered " + sVafCountOk + "; starts kept " + would + ", skipped " + fix + ", errors " + err + "; verdict: " + verdict;
            }
            else
            {
                bool same = sVafLoopsAfter == sVafLoopsBefore && sVafPopAfter == sVafPopBefore;
                verdict = err > 0 || !same ? "NOBUG" : would == sVafCalls && fix == 0 ? "BROKEN" : fix == sVafCalls && would == 0 ? "FIXED" : "NOBUG";
                line = "venueambskip force (switch " + (on == true ? "on" : "off") + "): " + sVafCalls + " room changes of " + sVafSim.FullName + " on " + sVafLot.Name + " (not an open venue) in "
                    + Math.Round(sVafMs, 2) + " ms; sound state same as before: " + same + " (loops " + sVafLoopsBefore + "->" + sVafLoopsAfter + ", counted " + sVafPopBefore + "->" + sVafPopAfter
                    + "); EA scans " + would + ", skipped " + fix + ", errors " + err + "; verdict: " + verdict;
            }
            Dictionary<string, object> res = Util.Obj();
            res["line"] = line;
            res["would_" + first] = would; res["fixed_" + (first + 1)] = fix; res["errors_" + (first + 2)] = err;
            return res;
        }
    }
}
