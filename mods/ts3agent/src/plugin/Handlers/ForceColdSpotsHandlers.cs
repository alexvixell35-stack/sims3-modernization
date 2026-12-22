using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // coldspots_force (repros coldspotnull-force and coldspotempty-force, docs/4301). Each trigger is one synchronous call
    // that builds the case, calls EA's method (through the swapped body) and puts every static it touched back before it
    // returns, so no other code sees the staged state:
    //   {op: "null_trigger"}  the player's lot map gets every community / dorm lot but one (L). When L's venue type has tuning,
    //                         its sTunings row is taken out for the call (a venue type with no tuning, as type None has none in
    //                         the shipped Venues tuning). Then EA's SelectTodaysUnpopularLots: EA throws NullReferenceException.
    //   {op: "empty_trigger"} the map is null (what lotprune leaves after pruning it empty) and today's cold spots cleared;
    //                         then EA's DecidePlayersLotPreferences, and the number of cold spots it chose is read.
    //   Both: when the game is still inside EA's 5-day window, kGlobalTimeWindowToTrackPlayersPopularLotPreference is set to -1
    //   for the call only (a test fixture, put back at once), so EA's day gate passes.
    //   {op: "read"}          line "coldspotnull|coldspotempty force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        static void RegisterForceColdSpots() { Dispatcher.Register("coldspots_force", ForceColdSpots); }

        const BindingFlags kCsfAll = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Type sCsfT = typeof(MetaAutonomyManager);
        static string sCsfKind, sCsfWhat;
        static bool sCsfThrew;
        static int sCsfChosen;
        static int[] sCsfBase, sCsfAfter;

        static int[] CsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 39415) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo CsfF(string n) { FieldInfo f = sCsfT.GetField(n, kCsfAll); if (f == null) throw new McpException("coldspots_force: MetaAutonomyManager." + n + " not found"); return f; }
        static MethodInfo CsfM(string n) { MethodInfo m = sCsfT.GetMethod(n, kCsfAll); if (m == null) throw new McpException("coldspots_force: MetaAutonomyManager." + n + " not found"); return m; }

        static object ForceColdSpots(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "read") return CsfRead();
            if (op != "null_trigger" && op != "empty_trigger") throw new McpException("coldspots_force: op null_trigger|empty_trigger|read");
            FieldInfo fMap = CsfF("sLotPopularityMapForPlayer"), fUnpop = CsfF("sUnpopularLotsForPlayer"), fTun = CsfF("sTunings");
            object map0 = fMap.GetValue(null), unpop0 = fUnpop.GetValue(null);
            float win0 = MetaAutonomyManager.kGlobalTimeWindowToTrackPlayersPopularLotPreference;
            IDictionary tunings = fTun.GetValue(null) as IDictionary;
            object removedKey = null, removedRow = null;
            sCsfKind = op == "null_trigger" ? "coldspotnull" : "coldspotempty";
            sCsfThrew = false; sCsfChosen = -1; sCsfWhat = "";
            try
            {
                if (SimClock.ElapsedCalendarDays() <= (int)win0) { MetaAutonomyManager.kGlobalTimeWindowToTrackPlayersPopularLotPreference = -1f; sCsfWhat += "day gate opened for the call; "; }
                if (op == "null_trigger")
                {
                    List<Lot> lots = new List<Lot>();
                    foreach (Lot l in LotManager.AllLots) if (l != null && (l.IsCommunityLot || l.IsDormitoryLot)) lots.Add(l);
                    if (lots.Count == 0) throw new McpException("coldspots_force: no community lot in this world");
                    Lot left = lots[0];
                    foreach (Lot l in lots) if (MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType()) == null) { left = l; break; }
                    IDictionary m = (IDictionary)Activator.CreateInstance(fMap.FieldType);
                    MethodInfo setItem = fMap.FieldType.GetMethod("set_Item");  // IDictionary's indexer refuses a null value on this Mono (12-22: 'not of type')
                    foreach (Lot l in lots) if (l != left) setItem.Invoke(m, new object[] { l.LotId, null });
                    fMap.SetValue(null, m);
                    MetaAutonomyVenueType vt = left.GetMetaAutonomyVenueType();
                    if (MetaAutonomyManager.GetTuning(vt) != null && tunings != null && tunings.Contains(vt)) { removedKey = vt; removedRow = tunings[vt]; tunings.Remove(vt); sCsfWhat += "tuning row " + vt + " out for the call; "; }
                    sCsfWhat += "lot left unvisited 0x" + left.LotId.ToString("X") + " (" + vt + "), " + (lots.Count - 1) + " lots in the map";
                    sCsfBase = (int[])CsfCounters().Clone();
                    try { CsfM("SelectTodaysUnpopularLots").Invoke(null, null); }
                    catch (TargetInvocationException e) { sCsfThrew = true; sCsfWhat += "; threw " + (e.InnerException == null ? "?" : e.InnerException.GetType().Name); }
                }
                else
                {
                    fMap.SetValue(null, null);
                    fUnpop.SetValue(null, null);
                    sCsfBase = (int[])CsfCounters().Clone();
                    try { CsfM("DecidePlayersLotPreferences").Invoke(null, null); }
                    catch (TargetInvocationException e) { sCsfThrew = true; sCsfWhat += "threw " + (e.InnerException == null ? "?" : e.InnerException.GetType().Name) + "; "; }
                    ICollection u = fUnpop.GetValue(null) as ICollection;
                    sCsfChosen = u == null ? 0 : u.Count;
                    sCsfWhat += "map null, cold spots chosen " + sCsfChosen;
                }
                sCsfAfter = (int[])CsfCounters().Clone();
            }
            finally
            {
                if (removedKey != null) tunings[removedKey] = removedRow;
                fMap.SetValue(null, map0);
                fUnpop.SetValue(null, unpop0);
                MetaAutonomyManager.kGlobalTimeWindowToTrackPlayersPopularLotPreference = win0;
            }
            Dictionary<string, object> r = Util.Obj();
            r["kind"] = sCsfKind; r["what"] = sCsfWhat; r["threw"] = sCsfThrew; r["chosen"] = sCsfChosen;
            return r;
        }

        static object CsfRead()
        {
            if (sCsfAfter == null || sCsfBase == null) throw new McpException("coldspots_force: run a trigger before read");
            int[] c = sCsfAfter, b = sCsfBase;
            bool? on = ModOn(sCsfKind);
            string verdict, line;
            Dictionary<string, object> res = Util.Obj();
            if (sCsfKind == "coldspotnull")
            {
                int would = c[39411] - b[39411], fixedN = c[39410] - b[39410], err = c[39415] - b[39415];
                verdict = err > 0 ? "NOBUG" : sCsfThrew && would > 0 ? "BROKEN" : !sCsfThrew && fixedN > 0 ? "FIXED" : "NOBUG";
                line = "would " + would + ", fixed " + fixedN + ", errors " + err;
                res["would_39411"] = would; res["fixed_39410"] = fixedN; res["errors_39415"] = err;
            }
            else
            {
                int would = c[39414] - b[39414], fixedN = c[39413] - b[39413], err = c[39415] - b[39415];
                verdict = err > 0 || sCsfThrew ? "NOBUG" : sCsfChosen == 0 && would > 0 ? "BROKEN" : sCsfChosen > 0 && fixedN > 0 ? "FIXED" : "NOBUG";
                line = "would " + would + ", fixed " + fixedN + ", errors " + err;
                res["would_39414"] = would; res["fixed_39413"] = fixedN; res["errors_39415"] = err;
            }
            res["line"] = sCsfKind + " force (switch " + (on == true ? "on" : "off") + "): " + sCsfWhat + "; " + line + "; verdict: " + verdict;
            return res;
        }
    }
}
