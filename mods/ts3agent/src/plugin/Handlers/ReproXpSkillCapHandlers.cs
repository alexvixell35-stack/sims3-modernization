using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // Forced repro step for xpskillcap / xpskillcaphh (ts3fixes XpSkillCap.cs, docs/2125, repro xpskillcap-forced).
    public static partial class Handlers
    {
        static void RegisterReproXpSkillCap() { Dispatcher.Register("repro_xpskillcap", ReproXpSkillCap); }

        static ulong sRxsSim;

        // repro_xpskillcap {op}: a household Firefighter whose two contributing skills push EA's sum past 1 + cap.
        //   op "setup":   the selected Sim (or another young-adult-or-older household Sim) joins the Firefighter career
        //                 when it has no XP-based career (EA's AcquireOccupation; an old job is left with LeaveJobNow), and
        //                 Athletic and Handiness are raised to 10 (EA's ForceSkillLevelUp). Answer: "xpskillcap setup
        //                 <name> career=<type> level=<n> ath=<n> hand=<n>".
        //   op "trigger": EA's XpBasedCareer.UpdateXp(1) on that career (it calls ApplyXpBasedCareerModifiers). The switch
        //                 is set by the repro's patches steps. Answer: "xpskillcap trigger career=<type> xp_gain_for_1=<x>"
        //                 (x0.3 times EA's other multipliers with the bug, x1.3 fixed).
        delegate void RxsLeaveFn(Career.LeaveJobReason reason);
        static object ReproXpSkillCap(Args a)
        {
            RequireLive();
            string op = a.Str("op", "setup");
            Dictionary<string, object> r = new Dictionary<string, object>();
            if (op == "setup")
            {
                Sim s = PlumbBob.SelectedActor;
                if (s == null) throw new McpException("repro_xpskillcap: no selected Sim");
                if (!s.SimDescription.YoungAdultOrAbove)
                {
                    s = null;
                    foreach (Sim o in Household.ActiveHousehold.Sims)
                        if (o != null && o.SimDescription.IsHuman && o.SimDescription.YoungAdultOrAbove) { s = o; break; }
                    if (s == null) throw new McpException("repro_xpskillcap: no young adult or older Sim in the household");
                }
                SimDescription d = s.SimDescription;
                if (!(d.Occupation is XpBasedCareer))
                {
                    if (d.Occupation != null)
                    {
                        // the job class's own override: a delegate runs exactly the method it is given (no virtual dispatch), and Invoke
                        // throws on Career's and School's, which ts3fixes hooks
                        MethodInfo leave = null;
                        for (Type t = d.Occupation.GetType(); t != null && leave == null; t = t.BaseType)
                            leave = t.GetMethod("LeaveJobNow", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Career.LeaveJobReason) }, null);
                        if (leave == null) throw new McpException("repro_xpskillcap: Occupation.LeaveJobNow not found");
                        ((RxsLeaveFn)Delegate.CreateDelegate(typeof(RxsLeaveFn), d.Occupation, leave))(Career.LeaveJobReason.kJobBecameInvalid);  // bind-ok: the concrete override found above
                    }
                    AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.Firefighter, false, true);
                    p.CharacterImportRequest = false;
                    if (!s.AcquireOccupation(p)) throw new McpException("repro_xpskillcap: Firefighter join refused");
                }
                foreach (SkillNames sk in new SkillNames[] { SkillNames.Athletic, SkillNames.Handiness })
                {
                    Skill k = d.SkillManager.AddElement(sk);
                    if (k != null) k.ForceSkillLevelUp(10);
                }
                sRxsSim = d.SimDescriptionId;
                XpBasedCareer car = d.Occupation as XpBasedCareer;
                r["line"] = "xpskillcap setup " + d.FullName + " career=" + (car != null ? car.GetType().Name : "none") + " level=" + (car != null ? car.Level : -1)
                    + " ath=" + d.SkillManager.GetSkillLevel(SkillNames.Athletic) + " hand=" + d.SkillManager.GetSkillLevel(SkillNames.Handiness);
                return r;
            }
            if (op == "trigger")
            {
                SimDescription sd = sRxsSim != 0 ? SimDescription.Find(sRxsSim) : null;
                XpBasedCareer xc = sd != null ? sd.Occupation as XpBasedCareer : null;
                if (xc == null) throw new McpException("repro_xpskillcap: no XP-based career (run setup first)");
                int lv = xc.Level;
                float x0 = xc.Experience;
                xc.UpdateXp(1f);
                float dx = xc.Experience - x0;
                r["line"] = "xpskillcap trigger career=" + xc.GetType().Name + " level=" + lv + "->" + xc.Level + " xp_gain_for_1=" + Math.Round(dx, 4);
                return r;
            }
            throw new McpException("repro_xpskillcap: op must be setup or trigger");
        }
    }
}
