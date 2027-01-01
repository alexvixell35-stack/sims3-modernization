using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // sick_school_force (docs/2316, ts3fixes SickSchoolDay.cs), on a school day after the bell:
    //   {"op":"sick"}: a pupil of the town, each time another one, gets germs and drops what they do. {"op":"go"}: EA's own way to school. {"op":"stop"}: it is cancelled.
    //   {"op":"booked"}: how many days off are booked; the germs go. {"op":"result"}, on the next school day after the bell: is that day free as well?
    public static partial class Handlers
    {
        static readonly List<Sim> sSsfUsed = new List<Sim>();
        static bool sSsfWent;

        static void RegisterForceSickSchoolDay()
        {
            Dispatcher.Register("sick_school_force", SickSchoolForce);
        }

        static object SickSchoolForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = new Dictionary<string, object>();
            string op = a.Str("op");
            if (op == "sick")
            {
                Sim found = null;
                string seen = "";
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    School c = s.School;
                    if (c == null || !s.IsHuman || s.Service != null || c.CareerLoc == null || sSsfUsed.Contains(s)) continue;
                    seen += s.FullName + (c.IsWorkDay ? " school day" : " no school day") + (c.IsDayOff ? " off; " : "; ");
                    if (c.IsWorkDay && !c.IsDayOff && c.IsAllowedToWork() && SimClock.HoursPassedOfDay > c.StartTime) { found = s; break; }
                }
                if (found == null) throw new Exception("no pupil fits: " + seen);
                sSsfUsed.Add(found);
                sSsfWent = false;
                found.InteractionQueue.CancelAllInteractions();
                found.BuffManager.AddElement(BuffNames.Germy, Origin.None);
            }
            if (sSsfUsed.Count == 0) throw new Exception("op sick comes first");
            Sim p = sSsfUsed[sSsfUsed.Count - 1];
            if (op == "go") r["added"] = p.InteractionQueue.AddNext(p.School.CreateWorkInteractionInstance());
            if (op == "stop")
            {
                sSsfWent = p.CurrentInteraction is GoToSchoolInRabbitHole;
                p.InteractionQueue.CancelAllInteractions();
            }
            if (op == "booked") p.BuffManager.RemoveElement(BuffNames.Germy);
            int days = (int)typeof(Occupation).GetField("mDaysOff", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(p.School);
            bool off = p.School.IsDayOff;
            r["line"] = "sickschoolday: " + p.FullName + " at " + SimClock.HoursPassedOfDay.ToString("0.0") + " " + SimClock.CurrentDayOfWeek + ", days booked " + days + ", today off " + off + ", may go to school " + p.School.IsAllowedToWork()
                + ", germs " + p.BuffManager.HasElement(BuffNames.Germy) + ", does " + (p.CurrentInteraction == null ? "nothing" : p.CurrentInteraction.GetType().Name);
            if (op == "result") r["verdict"] = !sSsfWent ? "verdict: NOT RUN, was not on the way to school" : !p.School.IsWorkDay ? "verdict: NO SCHOOL DAY" : off ? "verdict: BROKEN" : "verdict: FIXED";
            return r;
        }
    }
}
