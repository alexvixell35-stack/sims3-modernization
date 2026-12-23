using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // holidayseasonlen_force (repro holidayseasonlen-force, docs/2586): puts EA's HolidayManager in the "this season's holiday
    // already ran" state with EA's own OnHolidayDone, then lengthens the current season through EA's
    // SeasonsManager.SetSeasonLength (which sends kCurrentSeasonLengthChanged synchronously to OnSeasonLengthChanged).
    // Test set-up only. ops: setup | trigger | read | restore.
    public static partial class Handlers
    {
        static void RegisterForceHolidaySeasonLen() { Dispatcher.Register("holidayseasonlen_force", ForceHolidaySeasonLen); }

        static readonly int[] sHslfSlots = { 14550, 14551, 13660, 13661, 13662, 13663 };
        static readonly string[] sHslfNames = { "would_skipdone", "would_keeprunning", "fixed_skipdone", "fixed_keeprunning", "movedpast", "errors" };
        static int[] sHslfBase;
        static uint sHslfOrigLen;
        static bool sHslfChanged;

        static object HslfField(HolidayManager hm, string name)
        {
            FieldInfo f = typeof(HolidayManager).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("HolidayManager." + name + " not found");
            return f.GetValue(hm);
        }

        static string HslfState(HolidayManager hm)
        {
            DateAndTime start = (DateAndTime)HslfField(hm, "mStartDateTimeOfHoliday");
            return "holiday=" + (HslfField(hm, "mCurrentHoliday") != null ? 1 : 0) + " date=" + (start != DateAndTime.Invalid ? 1 : 0)
                + " season=" + SeasonsManager.CurrentSeason + " length=" + SeasonsManager.GetSeasonLength(SeasonsManager.CurrentSeason);
        }

        static object ForceHolidaySeasonLen(Args a)
        {
            string op = a.Str("op", "read");
            HolidayManager hm = HolidayManager.Instance;
            if (hm == null) throw new McpException("no HolidayManager (Seasons not installed, or a travel world)");
            Season cur = SeasonsManager.CurrentSeason;
            Dictionary<string, object> r = Util.Obj();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            bool? on = ModOn("holidayseasonlen");
            string sw = on == true ? "on" : "off";
            if (op == "setup")
            {
                if (!SeasonsManager.GetSeasonEnabled(cur)) throw new McpException("current season " + cur + " is disabled");
                if (c == null || c.Length <= 14551) throw new McpException("ts3fixes counters missing or too short (old ts3fixes package?)");
                // EA's own end of a holiday: ClearCurrentHoliday (buffs off, alarms off, date Invalid, holiday null)
                MethodInfo done = typeof(HolidayManager).GetMethod("OnHolidayDone", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (done == null) throw new McpException("HolidayManager.OnHolidayDone not found");
                done.Invoke(hm, null);
                // EA sets mCurrentSeason only when it scheduled this season's holiday; a ran holiday leaves it on this season
                FieldInfo fs = typeof(HolidayManager).GetField("mCurrentSeason", BindingFlags.Instance | BindingFlags.NonPublic);
                if (fs == null) throw new McpException("HolidayManager.mCurrentSeason not found");
                fs.SetValue(hm, cur);
                if (!sHslfChanged) sHslfOrigLen = SeasonsManager.GetSeasonLength(cur);
                sHslfBase = (int[])c.Clone();
                r["line"] = "holidayseasonlen force setup (switch " + sw + "): holiday ran state, " + HslfState(hm);
                return r;
            }
            if (op == "trigger")
            {
                if (sHslfBase == null) throw new McpException("run op setup first");
                uint len = SeasonsManager.GetSeasonLength(cur);
                uint next = len + 7;
                if (next > 28) next = 28;
                if (next <= len) throw new McpException("season length " + len + " cannot be lengthened (max 28)");
                SeasonsManager.SetSeasonLength(cur, next);
                sHslfChanged = true;
                r["line"] = "holidayseasonlen force trigger (switch " + sw + "): length " + len + " -> " + next + ", " + HslfState(hm);
                return r;
            }
            if (op == "restore")
            {
                if (sHslfChanged) SeasonsManager.SetSeasonLength(cur, sHslfOrigLen);
                sHslfChanged = false;
                r["line"] = "holidayseasonlen force restore (switch " + sw + "): " + HslfState(hm);
                return r;
            }
            if (op != "read") throw new McpException("op: setup | trigger | read | restore");
            if (sHslfBase == null || c == null) throw new McpException("run op setup first");
            bool holiday = HslfField(hm, "mCurrentHoliday") != null;
            bool date = (DateAndTime)HslfField(hm, "mStartDateTimeOfHoliday") != DateAndTime.Invalid;
            // BROKEN: EA scheduled a second holiday this season; FIXED: the ran state stayed and our hook counted the skip
            string verdict = holiday || date ? "BROKEN" : (c[13660] - sHslfBase[13660] > 0 ? "FIXED" : "NOBUG");
            string deltas = "";
            for (int i = 0; i < sHslfSlots.Length; i++)
            {
                int d = c[sHslfSlots[i]] - sHslfBase[sHslfSlots[i]];
                r[sHslfNames[i]] = d;
                deltas += (i == 0 ? "" : ", ") + sHslfNames[i] + " " + sHslfSlots[i] + "+" + d;
            }
            r["line"] = "holidayseasonlen force (switch " + sw + "): second holiday scheduled=" + (holiday || date ? 1 : 0) + " " + HslfState(hm)
                + "; " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}
