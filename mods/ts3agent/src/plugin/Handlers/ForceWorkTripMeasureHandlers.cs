using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // worktripmeasure_force (repro worktripmeasure-force, docs/2817): EA's go-to-work push lead (Occupation.CreateGoToWorkHandle,
    // StartTime - Career.AverageTimeToReachWork) uses only EA's trip samples, which start after the push was answered.
    //   {op: "setup"}   a Sim with a Career (the active household first, else any Sim); its mHoursToReachWork is saved and set to
    //                   {-1, 0.25, 0.25, -1, -1}, so EA's mean is 0.25 h; its worktripmeasure side-table entry is dropped.
    //   {op: "trigger"} for trips 1.5 h and 3 h: ts3fixes' seedpush puts the side-table push that many sim-hours back (as if EA's
    //                   push alarm had fired then), EA's own Career.UpdateHistoryOfTimeTakeToReachWork(0.25) runs (EA writes its
    //                   sample, the hook measures push-to-enter), then EA's CreateGoToWorkHandle runs once (the counted push; the
    //                   alarm it adds is read and removed, the Sim's own alarm handle put back) and AverageTimeToReachWork is read.
    //                   Nothing is queued, no Sim moves. The counters are taken right around this synchronous loop.
    //   {op: "read"}    line "worktripmeasure force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas. BROKEN = every
    //                   lead stayed EA's 0.25 h and would rose; FIXED = every lead is max(0.25, trip) capped at the live
    //                   NumHoursEarlyCanShowUpForWork - 5 min, fixed and capped rose, errors 0.
    //   {op: "undo"}    EA's history array and the alarm handle are as before; the side-table entry is dropped.
    public static partial class Handlers
    {
        static void RegisterForceWorkTripMeasure() { Dispatcher.Register("worktripmeasure_force", ForceWorkTripMeasure); }

        static Career sWtfCareer;
        static float[] sWtfSaved;
        static int[] sWtfBase, sWtfAfter;
        static List<string> sWtfRows = new List<string>();
        static int sWtfGood, sWtfEa, sWtfOther;
        const int kWtfWould = 30270, kWtfFixed = 30271, kWtfCapped = 30272, kWtfErr = 30273, kWtfMeasured = 30274, kWtfDiscard = 30275;
        const BindingFlags kWtfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] WtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kWtfDiscard) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static string WtfCheck(string what)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type fx = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = fx == null ? null : fx.GetMethod("WorkTripMeasureCheck");
                if (m != null) return m.Invoke(null, new object[] { what }) as string;
            }
            throw new McpException("worktripmeasure_force: ts3fixes with WorkTripMeasureCheck not loaded");
        }

        static FieldInfo WtfHist()
        {
            FieldInfo f = typeof(Career).GetField("mHoursToReachWork", kWtfAll);
            if (f == null) throw new McpException("Career.mHoursToReachWork not found");
            return f;
        }

        static Career WtfPick()
        {
            List<SimDescription> order = new List<SimDescription>();
            if (Household.ActiveHousehold != null) order.AddRange(Household.ActiveHousehold.AllSimDescriptions);
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.SimDescription != null) order.Add(s.SimDescription);
            foreach (SimDescription d in order)
            {
                Career c = d == null || d.CareerManager == null ? null : d.CareerManager.Occupation as Career;
                if (c != null && !(c is School) && c.CurLevel != null && c.OwnerDescription == d) return c;
            }
            return null;
        }

        static object ForceWorkTripMeasure(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { Dictionary<string, object> u = Util.Obj(); u["restored"] = WtfUndo(); return u; }
            if (op == "setup")
            {
                WtfUndo();
                Career c = WtfPick();
                if (c == null) throw new McpException("worktripmeasure_force: no Sim with a Career (not school) in the world");
                FieldInfo hist = WtfHist();
                float[] h = hist.GetValue(c) as float[];
                sWtfSaved = h == null ? null : (float[])h.Clone();
                hist.SetValue(c, new float[] { -1f, 0.25f, 0.25f, -1f, -1f });
                sWtfCareer = c;
                ulong id = c.OwnerDescription.SimDescriptionId;
                WtfCheck("forget:" + id.ToString(CultureInfo.InvariantCulture));
                sWtfAfter = null; sWtfRows.Clear();
                Dictionary<string, object> res = Util.Obj();
                res["sim"] = c.OwnerDescription.FullName; res["career"] = c.GetType().Name; res["ea_mean"] = c.AverageTimeToReachWork;
                res["early_window_h"] = c.NumHoursEarlyCanShowUpForWork; res["start"] = c.StartTime;
                return res;
            }
            if (sWtfCareer == null) throw new McpException("worktripmeasure_force: run op setup first");
            Career cr = sWtfCareer;
            if (op == "trigger")
            {
                string sid = cr.OwnerDescription.SimDescriptionId.ToString(CultureInfo.InvariantCulture);
                MethodInfo push = typeof(Occupation).GetMethod("CreateGoToWorkHandle", kWtfAll);
                FieldInfo handle = typeof(Occupation).GetField("mRegularWorkDayGoToWorkHandle", kWtfAll);
                if (push == null || handle == null) throw new McpException("Occupation.CreateGoToWorkHandle / mRegularWorkDayGoToWorkHandle not found");
                float cap = cr.NumHoursEarlyCanShowUpForWork - 5f / 60f;
                sWtfRows.Clear(); sWtfGood = 0; sWtfEa = 0; sWtfOther = 0;
                sWtfBase = (int[])WtfCounters().Clone();
                foreach (float trip in new float[] { 1.5f, 3f })
                {
                    WtfHist().SetValue(cr, new float[] { -1f, 0.25f, 0.25f, -1f, -1f });
                    WtfCheck("seedpush:" + sid + ":" + trip.ToString(CultureInfo.InvariantCulture));
                    cr.UpdateHistoryOfTimeTakeToReachWork(0.25f);   // EA's enter write; the hook measures push-to-enter
                    object old = handle.GetValue(cr);
                    float alarmLead = -1f;
                    try
                    {
                        ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), cr, push))();  // EA's push set-up, counted by ts3fixes; bind-ok: concrete; hooked, so Invoke would throw
                        AlarmHandle nh = (AlarmHandle)handle.GetValue(cr);
                        if (nh != AlarmHandle.kInvalidHandle)
                        {
                            alarmLead = AlarmManager.Global.GetTimeLeft(nh, TimeUnit.Hours);
                            AlarmManager.Global.RemoveAlarm(nh);
                        }
                    }
                    finally { handle.SetValue(cr, old); }
                    float lead = cr.AverageTimeToReachWork;
                    float want = Math.Max(0.25f, trip);
                    if (cap > 0f && want > cap) want = cap;
                    if (Math.Abs(lead - want) < 0.001f && Math.Abs(want - 0.25f) >= 0.001f) sWtfGood++;
                    else if (Math.Abs(lead - 0.25f) < 0.001f) sWtfEa++;
                    else sWtfOther++;
                    sWtfRows.Add("trip " + trip.ToString("0.00") + " h: lead " + lead.ToString("0.000") + " h (want on " + want.ToString("0.000") + "), push alarm in " + alarmLead.ToString("0.00") + " h");
                }
                sWtfAfter = (int[])WtfCounters().Clone();
                WtfCheck("forget:" + sid);
                Dictionary<string, object> tr = Util.Obj();
                tr["rows"] = new List<object>(sWtfRows.ToArray()); tr["good"] = sWtfGood; tr["ea"] = sWtfEa; tr["other"] = sWtfOther;
                return tr;
            }
            if (op != "read") throw new McpException("worktripmeasure_force: op setup|trigger|read|undo");
            if (sWtfAfter == null) throw new McpException("worktripmeasure_force: run op trigger before read");
            int would = sWtfAfter[kWtfWould] - sWtfBase[kWtfWould], fixd = sWtfAfter[kWtfFixed] - sWtfBase[kWtfFixed], capped = sWtfAfter[kWtfCapped] - sWtfBase[kWtfCapped],
                err = sWtfAfter[kWtfErr] - sWtfBase[kWtfErr], measured = sWtfAfter[kWtfMeasured] - sWtfBase[kWtfMeasured], disc = sWtfAfter[kWtfDiscard] - sWtfBase[kWtfDiscard];
            bool? on = ModOn("worktripmeasure");
            string verdict = err > 0 || measured < 2 ? "NOBUG"
                : sWtfEa == 2 && would > 0 && fixd == 0 ? "BROKEN"
                : sWtfGood == 2 && fixd > 0 && capped > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> o = Util.Obj();
            o["line"] = "worktripmeasure force (switch " + (on == true ? "on" : "off") + "): " + cr.OwnerDescription.FullName + ", EA mean 0.25 h, window "
                + cr.NumHoursEarlyCanShowUpForWork.ToString("0.00") + " h; " + string.Join("; ", sWtfRows.ToArray()) + "; leads raised " + sWtfGood + ", EA's " + sWtfEa
                + ", other " + sWtfOther + "; would " + would + ", fixed " + fixd + ", capped " + capped + ", measured " + measured + ", discarded " + disc + ", errors " + err
                + "; verdict: " + verdict;
            o["would_30270"] = would; o["fixed_30271"] = fixd; o["capped_30272"] = capped; o["errors_30273"] = err; o["measured_30274"] = measured;
            return o;
        }

        static bool WtfUndo()
        {
            if (sWtfCareer == null) return false;
            try
            {
                if (sWtfSaved != null) WtfHist().SetValue(sWtfCareer, (float[])sWtfSaved.Clone());
                if (sWtfCareer.OwnerDescription != null) WtfCheck("forget:" + sWtfCareer.OwnerDescription.SimDescriptionId.ToString(CultureInfo.InvariantCulture));
            }
            finally { sWtfCareer = null; sWtfSaved = null; sWtfAfter = null; }
            return true;
        }
    }
}
