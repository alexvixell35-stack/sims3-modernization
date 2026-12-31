using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // freegiftkeep_force (docs/2288): the free gift alarm of the selected Sim over a save and a load.
    //   {op: "setup"}   celebrity level 1, and 10 of the 48 sim hours left
    //   {op: "verdict"} are at most 10 hours left?
    public static partial class Handlers
    {
        static void RegisterForceFreeGift() { Dispatcher.Register("freegiftkeep_force", FgkForce); }

        static object FgkForce(Args a)
        {
            RequireLive();
            Sim s = Sim.ActiveActor;
            if (s == null || s.CelebrityManager == null) throw new Exception("no selected Sim with a celebrity manager");
            CelebrityManager m = s.CelebrityManager;
            FieldInfo f = typeof(CelebrityManager).GetField("mFreeStuffAlarmHandle", BindingFlags.Instance | BindingFlags.NonPublic);
            if (a.Str("op", "verdict") == "setup")
            {
                if (m.Level == 0) m.ForceSetLevel(1);
                AlarmManager.Global.SetNewAlarmTime((AlarmHandle)f.GetValue(m), 10f, TimeUnit.Hours);
            }
            float left = AlarmManager.Global.GetTimeLeft((AlarmHandle)f.GetValue(m), TimeUnit.Hours);
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["hours"] = left;
            r["ready"] = m.Level > 0 && left > 5f && left <= 10f;
            r["line"] = "freegiftkeep: " + s.FullName + " level " + m.Level + ", next chance of a gift in " + left.ToString("0.0") + " h";
            if (a.Str("op", "verdict") == "verdict") r["verdict"] = m.Level == 0 || left <= 0f ? "verdict: NOT TESTED" : left <= 10f ? "verdict: FIXED" : "verdict: BROKEN";
            return r;
        }
    }
}
