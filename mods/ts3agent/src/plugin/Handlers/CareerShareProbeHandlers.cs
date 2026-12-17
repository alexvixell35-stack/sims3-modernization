using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Agent
{
    // TEST-ONLY forced repro careerclonefresh-force-{off,on} (docs/2035 §1, ts3fixes careerclonefresh). career_share_probe
    // {}: hires two instantiated human NPC adults with no job, outside the active household and not service Sims, into
    // Business with EA's own join path (Sim.AcquireOccupation at the nearest workplace, as the agent's career join does),
    // then reads whether the two careers hold the same Business.mMeetingsOnLastNDays array object, and whether each holds
    // the static career's. EA's Career.Clone is a MemberwiseClone that keeps that array: off, all three are one object.
    // {end: true}: the two hired Sims quit again (EA's LeaveJob kQuit). The answer's "line" is the verdict line.
    public static partial class Handlers
    {
        static void RegisterCareerShareProbe()
        {
            Dispatcher.Register("career_share_probe", CareerShareProbe);
        }

        static readonly List<SimDescription> sCspHired = new List<SimDescription>();

        static object CareerShareProbe(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            if (a.Bool("end", false))
            {
                int quit = 0;
                foreach (SimDescription sd in sCspHired)
                    if (sd != null && sd.Occupation != null && sd.Occupation.Guid == OccupationNames.Business) { sd.Occupation.LeaveJob(Career.LeaveJobReason.kQuit); quit++; }
                sCspHired.Clear();
                r["quit"] = quit;
                return r;
            }
            FieldInfo f = typeof(Business).GetField("mMeetingsOnLastNDays", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("Business.mMeetingsOnLastNDays not found");
            Occupation st = CareerManager.GetStaticOccupation(OccupationNames.Business);
            if (st == null) throw new McpException("no static Business career");
            sCspHired.Clear();
            Household active = Household.ActiveHousehold;
            List<string> refused = new List<string>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (sCspHired.Count >= 2) break;
                SimDescription d = s.SimDescription;
                if (d == null || !d.IsHuman || !(d.YoungAdult || d.Adult) || d.Occupation != null || s.IsSelectable || s.Service != null
                    || s.Household == null || s.Household == active || s.HasBeenDestroyed) continue;
                CareerLocation loc = Career.FindClosestCareerLocation(s, OccupationNames.Business);
                if (loc == null) throw new McpException("no Business workplace in this world");
                AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                p.CharacterImportRequest = false;
                if (s.AcquireOccupation(p) && d.Occupation is Business) sCspHired.Add(d);
                else refused.Add(d.FullName);
            }
            if (sCspHired.Count < 2) throw new McpException("fewer than two NPCs hired into Business (refused: " + string.Join(", ", refused.ToArray()) + ")");
            object a0 = f.GetValue(sCspHired[0].Occupation), a1 = f.GetValue(sCspHired[1].Occupation), s0 = f.GetValue(st);
            r["line"] = "career_share_probe: Business " + sCspHired[0].FullName + ", " + sCspHired[1].FullName
                + ": pair-shared " + (a0 != null && ReferenceEquals(a0, a1) ? "yes" : "no")
                + ", static-shared " + (a0 != null && ReferenceEquals(a0, s0) ? "yes" : "no") + "/" + (a1 != null && ReferenceEquals(a1, s0) ? "yes" : "no")
                + " (mMeetingsOnLastNDays" + (a0 == null || a1 == null ? ", null" : "") + ")";
            return r;
        }
    }
}
