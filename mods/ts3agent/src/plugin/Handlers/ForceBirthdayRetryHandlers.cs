using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // birthdayretry_force {"op":…}: forced repro of docs/2309 (ts3fixes BirthdayRetry.cs), in a throwaway load, on a household young adult:
    //   arm  = the birthday is due, EA's repeating alarm rings in 10 hours    kind = does that alarm still repeat (asked after a save and load)
    //   busy = another Sim ages up, and the one-time alarm that Overwatch leaves rings in one minute
    //   read = is there a next try                                            free = nobody ages up any more, the next try is due    age = the Sim's age
    public static partial class Handlers
    {
        const BindingFlags BdrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static ulong sBdrSim;

        static void RegisterForceBirthdayRetry()
        {
            Dispatcher.Register("birthdayretry_force", BirthdayRetryForce);
        }

        static object BdrTimer(AlarmHandle h)
        {
            IDictionary timers = (IDictionary)typeof(AlarmManager).GetField("mTimers", BdrAll).GetValue(AlarmManager.Global);
            IList l = h == AlarmHandle.kInvalidHandle || !timers.Contains(h) ? null : (IList)timers[h];
            return l == null || l.Count == 0 ? null : l[0];
        }

        static object BirthdayRetryForce(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            SimDescription sd = null;
            foreach (SimDescription d in Household.ActiveHousehold.AllSimDescriptions)
                if (sBdrSim != 0 ? d.SimDescriptionId == sBdrSim : d.IsHuman && d.YoungAdult && !d.IsPregnant && d.CreatedSim != null) { sd = d; break; }
            if (sd == null) throw new Exception("no young adult in the household");
            sBdrSim = sd.SimDescriptionId;
            AgingState st = sd.AgingState;
            FieldInfo field = typeof(AgingState).GetField("AgeTransitionWithoutCakeAlarm", BdrAll), flag = typeof(AgeUp).GetField("ActiveAgingInteraction", BdrAll);
            AlarmTimerCallback cb = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), st, typeof(AgingState).GetMethod("AgeTransitionWithoutCakeCallback", BdrAll));  // bind-ok: runs the same callback as the game's own alarm; the test shows it reaches the hook
            AlarmHandle h = (AlarmHandle)field.GetValue(st);
            AlarmManager g = AlarmManager.Global;
            Dictionary<string, object> r = new Dictionary<string, object>();
            if (op == "arm" || op == "busy")
            {
                g.RemoveAlarm(h);
                typeof(AgingState).GetProperty("AgingYearsPassedSinceLastTransition", BdrAll).SetValue(st, AgingManager.Singleton.GetCurrentAgingStageLength(sd) + 1f, null);
                h = op == "arm" ? g.AddAlarmRepeating(10f, TimeUnit.Hours, cb, 15f, TimeUnit.Minutes, "The Cake is a Lie", AlarmType.AlwaysPersisted, sd)
                    : g.AddAlarm(1f, TimeUnit.Minutes, cb, "The Cake is a Lie and Then You Die", AlarmType.AlwaysPersisted, sd);
                g.AlarmWillYield(h);
                field.SetValue(st, h);
                if (op == "busy") flag.SetValue(null, true);
                r["line"] = "birthdayretry: " + sd.FullName + ", " + sd.Age + ", " + op;
                return r;
            }
            object t = BdrTimer(h);
            string kind = "none";
            if (t != null)
            {
                Delegate d = (Delegate)t.GetType().GetField("CallBack", BdrAll).GetValue(t);
                kind = ((bool)t.GetType().GetProperty("Repeating", BdrAll).GetValue(t, null) ? "repeating" : "one-time") + ", " + g.GetTimeLeft(h, TimeUnit.Minutes) + " min left, calls "
                    + (d == null ? "nothing" : d.Method.DeclaringType.Name + "." + d.Method.Name);
            }
            r["line"] = "birthdayretry: " + sd.FullName + ", " + sd.Age + ", alarm " + kind;
            if (op == "read") r["verdict"] = t == null ? "verdict: BROKEN" : kind.StartsWith("repeating") ? "verdict: FIXED" : "verdict: UNEXPECTED";
            if (op == "free")
            {
                flag.SetValue(null, false);
                if (t != null) { t = null; g.UpdateAlarmTime(h, 1f - g.GetTimeLeft(h, TimeUnit.Minutes), TimeUnit.Minutes); }
            }
            return r;
        }
    }
}
