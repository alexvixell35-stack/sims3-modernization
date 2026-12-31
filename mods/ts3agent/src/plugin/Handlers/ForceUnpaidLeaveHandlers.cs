using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;

namespace Ts3Agent
{
    // unpaidkeep_force (docs/2291): a household Sim with a job takes 5 days of unpaid leave and then gets 2 paid days, as after a wedding. EA's own methods.
    public static partial class Handlers
    {
        static void RegisterForceUnpaidLeave() { Dispatcher.Register("unpaidkeep_force", UlkForce); }

        static object UlkForce(Args a)
        {
            RequireLive();
            Occupation job = null; Sim who = null;
            foreach (Sim s in Household.ActiveHousehold.Sims) if (s.OccupationAsCareer != null) { job = s.Occupation; who = s; break; }
            if (job == null) throw new Exception("no household Sim with a career");
            FieldInfo unpaid = typeof(Occupation).GetField("mUnpaidDaysOff", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo paid = typeof(Occupation).GetField("mDaysOff", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            unpaid.SetValue(job, 0); paid.SetValue(job, 0);
            job.TakeUnpaidTimeOff(5, 240);
            job.TakePaidTimeOff(2);
            int p = (int)paid.GetValue(job), u = (int)unpaid.GetValue(job);
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["line"] = "unpaidkeep: " + who.FullName + " had 5 unpaid days and got 2 paid ones: " + p + " paid, " + u + " unpaid, work in " + job.HoursUntilWork.ToString("0") + " h, may ask again now "
                + job.CanRequestUnpaidTimeOffNow();
            r["verdict"] = p == 2 && u == 3 ? "verdict: FIXED" : p == 2 && u == 0 ? "verdict: BROKEN" : "verdict: UNEXPECTED";
            return r;
        }
    }
}
