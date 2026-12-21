using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // sitterwrap_force (repro sitterwrap-force, docs/2491): EA's BabysitterSituationBase.ParentsAreStillHome.Init arms the hired
    // sitter's TimeToLeave at max(Babysitter.EndTime - SimClock.Hours24, MinBabysittingTime); after midnight that is tomorrow's
    // 23:00 (22 h at 01:xx).
    //   {op: "setup"}   (clock after midnight, before sunrise) makes an NPC (not selectable, no service, no role) the hired sitter
    //                   of the active household's home lot with EA's BabysitterSituation(Babysitter.Instance, lot, npc, 0)
    //                   (state WaitToRoute). Remembers the counters.
    //   {op: "trigger"} EA's SetState(new ParentsAreStillHome(sitter)): the parents are home, EA's Init arms the leave alarm.
    //   {op: "read"}    line "sitterwrap force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + deltas since setup.
    //                   BROKEN = the leave alarm is more than 12 h away; FIXED = at most MinBabysittingTime + 0.1 h away.
    //   {op: "undo"}    EA's EndService on the situation.
    public static partial class Handlers
    {
        static void RegisterForceSitterWrap() { Dispatcher.Register("sitterwrap_force", ForceSitterWrap); }

        static BabysitterSituationBase sSwfSit;
        static int[] sSwfBase;
        const int kSwfFixed = 13130, kSwfErr = 13132, kSwfWould = 14060;

        static int[] SwfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSwfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceSitterWrap(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                SwfUndo();
                int h = SimClock.Hours24;
                float sunrise = World.GetSunriseTime();
                if (h >= sunrise || h >= Babysitter.EndTime) throw new McpException("sitterwrap_force: clock " + h + "h is not after midnight and before sunrise (" + sunrise + "); set clock_hour 1 first");
                Household hh = Household.ActiveHousehold;
                Lot lot = hh != null ? hh.LotHome : null;
                if (lot == null) throw new McpException("sitterwrap_force: the active household has no home lot");
                if (Babysitter.Instance == null) throw new McpException("sitterwrap_force: Babysitter.Instance is null");
                Sim worker = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.Autonomy == null || s.SimDescription == null
                        || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove || s.Service != null || s.SimDescription.AssignedRole != null) continue;
                    if (s.Household != null && s.Household == hh) continue;
                    worker = s; break;
                }
                if (worker == null) throw new McpException("sitterwrap_force: no free NPC Sim (not selectable, no service, no role) in the world");
                sSwfSit = new BabysitterSituation(Babysitter.Instance, lot, worker, 0);
                sSwfBase = (int[])SwfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["worker"] = worker.FullName; r["lot"] = lot.Name; r["hour"] = h; r["state"] = sSwfSit.Child != null ? sSwfSit.Child.GetType().Name : "none";
                return r;
            }
            if (op == "undo") { bool had = sSwfSit != null; SwfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sSwfSit == null || sSwfBase == null) throw new McpException("sitterwrap_force: run op setup first");
            if (op == "trigger")
            {
                sSwfSit.SetState(new BabysitterSituationBase.ParentsAreStillHome(sSwfSit));
                Dictionary<string, object> t = Util.Obj();
                t["state"] = sSwfSit.Child != null ? sSwfSit.Child.GetType().Name : "none";
                return t;
            }
            if (op != "read") throw new McpException("sitterwrap_force: op setup|trigger|read|undo");
            BabysitterSituationBase.ParentsAreStillHome st = sSwfSit.Child as BabysitterSituationBase.ParentsAreStillHome;
            if (st == null) throw new McpException("sitterwrap_force: the sitter is not in ParentsAreStillHome (" + (sSwfSit.Child != null ? sSwfSit.Child.GetType().Name : "none") + ")");
            FieldInfo f = typeof(BabysitterSituationBase.ParentsAreStillHome).GetField("mBabysitterShouldLeaveAlarm", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("sitterwrap_force: mBabysitterShouldLeaveAlarm not found");
            float left = AlarmManager.Global.GetTimeLeft((AlarmHandle)f.GetValue(st), TimeUnit.Hours);
            int[] c = SwfCounters();
            int would = c[kSwfWould] - sSwfBase[kSwfWould], fixedN = c[kSwfFixed] - sSwfBase[kSwfFixed], err = c[kSwfErr] - sSwfBase[kSwfErr];
            bool? on = ModOn("sitterwrap");
            string verdict = err > 0 ? "NOBUG"
                : left > 12f && would > 0 && fixedN == 0 ? "BROKEN"
                : left > 0f && left <= Babysitter.MinBabysittingTime + 0.1f && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "sitterwrap force (switch " + (on == true ? "on" : "off") + "): sitter arrived at " + SimClock.Hours24 + "h, leave alarm in "
                + left.ToString("0.00") + " h (EA min " + Babysitter.MinBabysittingTime + " h, end " + Babysitter.EndTime + "h); would " + would + ", shortened "
                + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_14060"] = would; res["fixed_13130"] = fixedN; res["errors_13132"] = err;
            return res;
        }

        static void SwfUndo()
        {
            BabysitterSituationBase s = sSwfSit;
            sSwfSit = null;
            if (s != null && !s.SituationExited) s.EndService();
        }
    }
}
