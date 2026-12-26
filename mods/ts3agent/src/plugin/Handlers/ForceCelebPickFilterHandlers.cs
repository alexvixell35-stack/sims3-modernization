using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // celebpickfilter_force (repro celebpickfilter-force, docs/4408): EA's PieMenu.HideNonSocializableCelebritySimsAndPickerIfNecessary
    // restarts its scan from row 0 after every celebrity row it removes. With the fix, one pass removes the same rows.
    //   {op: "setup"}   actor = the active Sim; up to 4 adult NPCs who are not household, friends or romantic with the actor
    //                   get celebrity level 1 when they have none (CelebrityManager.ForceSetLevel; old level remembered),
    //                   so CelebrityManager.CanSocialize(actor, npc) is false; a few other NPCs (or the actor) are kept rows.
    //   {op: "trigger"} builds a picker MenuItem (first row the actor, then kept and blocked rows mixed) and calls EA's
    //                   private static PieMenu.HideNonSocializableCelebritySimsAndPickerIfNecessary(false, parameters, item).
    //   {op: "read"}    line "celebpickfilter force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = EA removed
    //                   the rows with a restart each (would up); FIXED = one pass (fixed up). Both must leave the same rows.
    //   {op: "undo"}    puts the NPCs' celebrity levels back.
    public static partial class Handlers
    {
        delegate bool CpffHideFn(bool useTarget, InteractionInstanceParameters parameters, MenuItem item);
        static void RegisterForceCelebPickFilter() { Dispatcher.Register("celebpickfilter_force", ForceCelebPickFilter); }

        static Sim sCpffActor;
        static List<Sim> sCpffBlocked = new List<Sim>(), sCpffKept = new List<Sim>();
        static Dictionary<SimDescription, uint> sCpffOldLevel = new Dictionary<SimDescription, uint>();
        static int[] sCpffBase, sCpffAfter;
        static int sCpffRowsIn, sCpffRowsLeft, sCpffExpected;
        static bool sCpffAnswer;
        const int kCpffFixed = 40080, kCpffHh = 40081, kCpffErr = 40082, kCpffWould = 40083;

        static int[] CpffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCpffWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void CpffUndo()
        {
            foreach (KeyValuePair<SimDescription, uint> kv in sCpffOldLevel)
            {
                try { if (kv.Key.CelebrityManager != null) kv.Key.CelebrityManager.ForceSetLevel(kv.Value); } catch (Exception) { }
            }
            sCpffOldLevel.Clear(); sCpffBlocked.Clear(); sCpffKept.Clear();
        }

        static object ForceCelebPickFilter(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                CpffUndo();
                sCpffActor = Sim.ActiveActor; sCpffAfter = null;
                if (!GameUtils.IsInstalled(ProductVersion.EP3)) throw new McpException("celebpickfilter_force: EP3 (Late Night) not installed; EA's filter returns at once");
                if (sCpffActor == null) throw new McpException("celebpickfilter_force: no active Sim");
                foreach (Sim t in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (t == null || t == sCpffActor || t.HasBeenDestroyed || t.SimDescription == null || !t.SimDescription.IsHuman) continue;
                    SimDescription d = t.SimDescription;
                    if (d.TeenOrBelow || sCpffActor.SimDescription.IsMemberOfMyHousehold(d)) continue;
                    if (sCpffBlocked.Count < 4 && d.CelebrityManager != null && d.CanBeCelebrity)
                    {
                        uint old = d.CelebrityManager.Level;
                        if (old == 0) { sCpffOldLevel[d] = old; d.CelebrityManager.ForceSetLevel(1); }
                        if (!CelebrityManager.CanSocialize(sCpffActor, t)) { sCpffBlocked.Add(t); continue; }
                        if (old == 0) { d.CelebrityManager.ForceSetLevel(0); sCpffOldLevel.Remove(d); }
                    }
                    if (sCpffKept.Count < 4 && CelebrityManager.CanSocialize(sCpffActor, t)) sCpffKept.Add(t);
                }
                if (sCpffBlocked.Count == 0) { CpffUndo(); throw new McpException("celebpickfilter_force: no NPC the actor may not socialize with as a celebrity"); }
                sCpffBase = (int[])CpffCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["actor"] = sCpffActor.FullName; r["blocked"] = sCpffBlocked.Count; r["kept"] = sCpffKept.Count; r["levels_set"] = sCpffOldLevel.Count;
                return r;
            }
            if (op == "undo") { CpffUndo(); sCpffAfter = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (sCpffActor == null || sCpffBase == null || sCpffBlocked.Count == 0) throw new McpException("celebpickfilter_force: run op setup first");
            if (op == "trigger")
            {
                List<ObjectPicker.RowInfo> rows = new List<ObjectPicker.RowInfo>();
                rows.Add(new ObjectPicker.RowInfo(sCpffActor, new List<ObjectPicker.ColumnInfo>()));
                int n = Math.Max(sCpffBlocked.Count, sCpffKept.Count);
                for (int i = 0; i < n; i++)
                {
                    if (i < sCpffBlocked.Count) rows.Add(new ObjectPicker.RowInfo(sCpffBlocked[i], new List<ObjectPicker.ColumnInfo>()));
                    if (i < sCpffKept.Count) rows.Add(new ObjectPicker.RowInfo(sCpffKept[i], new List<ObjectPicker.ColumnInfo>()));
                }
                sCpffRowsIn = rows.Count;
                sCpffExpected = 1 + sCpffKept.Count;
                MenuItem item = new MenuItem();
                item.mListObjs = new List<ObjectPicker.TabInfo>();
                item.mListObjs.Add(new ObjectPicker.TabInfo("", "", rows));
                InteractionInstanceParameters p = new InteractionInstanceParameters(null, sCpffActor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                MethodInfo m = typeof(Sim).Assembly.GetType("Sims3.Gameplay.UI.PieMenu").GetMethod("HideNonSocializableCelebritySimsAndPickerIfNecessary", BindingFlags.Static | BindingFlags.NonPublic);  // 12-22 load: the short name bound Sims3.UI.PieMenu; the gameplay one is internal
                if (m == null) throw new McpException("celebpickfilter_force: PieMenu.HideNonSocializableCelebritySimsAndPickerIfNecessary not found");
                sCpffBase = (int[])CpffCounters().Clone();
                sCpffAnswer = ((CpffHideFn)Delegate.CreateDelegate(typeof(CpffHideFn), m))(false, p, item);  // bind-ok: EA's concrete static method
                sCpffAfter = (int[])CpffCounters().Clone();
                sCpffRowsLeft = rows.Count;
                Dictionary<string, object> t = Util.Obj();
                t["rows_in"] = sCpffRowsIn; t["rows_left"] = sCpffRowsLeft; t["expected"] = sCpffExpected; t["answer"] = sCpffAnswer;
                return t;
            }
            if (op != "read") throw new McpException("celebpickfilter_force: op setup|trigger|read|undo");
            if (sCpffAfter == null) throw new McpException("celebpickfilter_force: run op trigger before read");
            int[] c = sCpffAfter;
            int would = c[kCpffWould] - sCpffBase[kCpffWould], fx = c[kCpffFixed] - sCpffBase[kCpffFixed] + c[kCpffHh] - sCpffBase[kCpffHh], err = c[kCpffErr] - sCpffBase[kCpffErr];
            bool? on = ModOn("celebpickfilter");
            bool same = sCpffRowsLeft == sCpffExpected;
            string verdict = err > 0 || !same ? "NOBUG" : would > 0 && fx == 0 ? "BROKEN" : fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "celebpickfilter force (switch " + (on == true ? "on" : "off") + "): " + sCpffActor.FullName + " picker rows " + sCpffRowsIn + " -> " + sCpffRowsLeft
                + " (expected " + sCpffExpected + ", answer " + sCpffAnswer + "); rows removed with a rescan each " + would + ", removed in one pass " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_40083"] = would; res["fixed_40080_40081"] = fx; res["errors_40082"] = err;
            return res;
        }
    }
}
