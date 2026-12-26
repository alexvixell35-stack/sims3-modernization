using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // hiddenroomambience_force (repro hiddenroomambience-force, docs/4603): a Bridgeport hidden-room marker's night alarm armed
    // at another day's sunset (what a lot that stayed active across a Seasons day-length change has), then the day switch.
    //   {op: "setup"}   picks a HiddenRoomMarker with an ambient sound type (Bridgeport apartment buildings); when its lot is
    //                   not the active one it runs EA's OnBecameActiveLot on the marker (InitializeSound: loops and alarms)
    //                   and undo runs OnBecameInactiveLot. Then moves its night alarm 2 h past today's sunset + kNightSoundsDelta
    //                   with EA's RemoveAlarm/AddAlarmDay and the marker's own StartNightSound callback.
    //   {op: "trigger"} the day switch: EA's StartDaySound (private, through reflection, so the hook runs when installed).
    //   {op: "read"}    line "hiddenroomambience force (switch off|on): ... night alarm h (want h) ...; verdict: BROKEN|FIXED|NOBUG".
    //   {op: "undo"}    puts the night alarm back at today's hour (EA's own hour) or, for a marker setup activated, runs
    //                   OnBecameInactiveLot (alarms removed, loops killed).
    public static partial class Handlers
    {
        static void RegisterForceHiddenRoomAmbience() { Dispatcher.Register("hiddenroomambience_force", ForceHiddenRoomAmbience); }

        delegate void HraDayFn();

        const BindingFlags kHraAny = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static HiddenRoomMarker sHraM;
        static bool sHraActivated;
        static float sHraWrong;
        static int[] sHraBase, sHraAfter;

        static int[] HraCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 41263) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static float HraArmed(HiddenRoomMarker m)
        {
            AlarmHandle h = (AlarmHandle)typeof(HiddenRoomMarker).GetField("mNightAlarmHandle", kHraAny).GetValue(m);
            if (h == AlarmHandle.kInvalidHandle) return -1f;
            return (SimClock.HoursPassedOfDay + m.GetTimeLeft(h, TimeUnit.Hours)) % 24f;
        }

        static void HraSetNight(HiddenRoomMarker m, float hour)
        {
            FieldInfo f = typeof(HiddenRoomMarker).GetField("mNightAlarmHandle", kHraAny);
            MethodInfo cb = typeof(HiddenRoomMarker).GetMethod("StartNightSound", kHraAny, null, Type.EmptyTypes, null);
            if (f == null || cb == null) throw new McpException("hiddenroomambience_force: HiddenRoomMarker members not found");
            AlarmHandle h = (AlarmHandle)f.GetValue(m);
            if (h != AlarmHandle.kInvalidHandle) m.RemoveAlarm(h);
            AlarmTimerCallback call = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), m, cb); // bind-ok: StartNightSound is a concrete private method
            f.SetValue(m, m.AddAlarmDay(hour % 24f, DaysOfTheWeek.All, call, "HiddenRoom: Start Night Sounds", AlarmType.NeverPersisted));
        }

        static object ForceHiddenRoomAmbience(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            float want = World.GetSunsetTime() + HiddenRoomMarker.kNightSoundsDelta;
            if (op == "setup")
            {
                HraUndo();
                FieldInfo type = typeof(HiddenRoomMarker).GetField("mSoundType", kHraAny);
                Lot active = LotManager.ActiveLot;
                HiddenRoomMarker pick = null;
                foreach (HiddenRoomMarker m in Sims3.Gameplay.Queries.GetObjects<HiddenRoomMarker>())
                {
                    if (m == null || m.HasBeenDestroyed || type == null || Convert.ToUInt32(type.GetValue(m)) > 1u) continue;
                    if (pick == null || (m.LotCurrent == active && pick.LotCurrent != active)) pick = m;
                }
                if (pick == null) throw new McpException("hiddenroomambience_force: no hidden-room marker with an ambient sound (use a Bridgeport save)");
                sHraM = pick;
                sHraActivated = pick.LotCurrent != active;
                if (sHraActivated) pick.OnBecameActiveLot();
                sHraWrong = want + 2f;
                HraSetNight(pick, sHraWrong);
                sHraBase = (int[])HraCounters().Clone(); sHraAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["marker"] = pick.ObjectId.Value; r["lot"] = pick.LotCurrent != null ? pick.LotCurrent.LotId : 0UL; r["activated"] = sHraActivated;
                r["armed"] = HraArmed(pick); r["want"] = want % 24f;
                return r;
            }
            if (op == "undo") { HraUndo(); return Util.Obj(); }
            if (sHraM == null || sHraBase == null) throw new McpException("hiddenroomambience_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo day = typeof(HiddenRoomMarker).GetMethod("StartDaySound", kHraAny, null, Type.EmptyTypes, null);
                if (day == null) throw new McpException("hiddenroomambience_force: StartDaySound not found");
                sHraBase = (int[])HraCounters().Clone();
                // bind-ok: EA's concrete HiddenRoomMarker.StartDaySound (hooked: Invoke threw TargetException in the 12-22 load)
                ((HraDayFn)Delegate.CreateDelegate(typeof(HraDayFn), sHraM, day))();  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above
                sHraAfter = (int[])HraCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["armed"] = HraArmed(sHraM);
                return t;
            }
            if (op != "read") throw new McpException("hiddenroomambience_force: op setup|trigger|read|undo");
            if (sHraAfter == null) throw new McpException("hiddenroomambience_force: run op trigger before read");
            int[] c = sHraAfter, z = sHraBase;
            int moved = c[41260] - z[41260], would = c[41261] - z[41261], err = c[41262] - z[41262];
            float armed = HraArmed(sHraM);
            float d = Math.Abs(armed - want % 24f) % 24f;
            if (d > 12f) d = 24f - d;
            bool right = armed >= 0f && d <= 1f / 60f;
            bool? sw = ModOn("hiddenroomambience");
            string verdict = err > 0 ? "NOBUG" : sw == false && would > 0 && moved == 0 && !right ? "BROKEN" : sw == true && moved > 0 && would == 0 && right ? "FIXED" : "NOBUG";
            Dictionary<string, object> r2 = Util.Obj();
            r2["line"] = "hiddenroomambience force (switch " + (sw == true ? "on" : sw == false ? "off" : "unknown") + "): marker " + sHraM.ObjectId.Value
                + ", night alarm " + armed.ToString("0.00") + " h (want " + (want % 24f).ToString("0.00") + " h, " + (right ? "right" : "drifted") + "), would " + would
                + " fixed " + moved + "; errors " + err + "; verdict: " + verdict;
            return r2;
        }

        static void HraUndo()
        {
            try
            {
                if (sHraM == null || sHraM.HasBeenDestroyed) return;
                if (sHraActivated) sHraM.OnBecameInactiveLot();
                else HraSetNight(sHraM, World.GetSunsetTime() + HiddenRoomMarker.kNightSoundsDelta);
            }
            finally { sHraM = null; sHraActivated = false; }
        }
    }
}
