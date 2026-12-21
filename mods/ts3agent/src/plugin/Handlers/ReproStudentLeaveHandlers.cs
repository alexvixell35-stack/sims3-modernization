using System;
using System.Collections.Generic;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    public static partial class Handlers
    {
        static void RegisterReproStudentLeave() { Dispatcher.Register("repro_studentleave", ReproStudentLeave); }

        // repro_studentleave {} (repro studentleave-forced, docs/2143; needs University Life): live mode. Makes a new young adult
        // NPC Sim next to the active home lot and enrolls it with EA's AcademicCareer.EnrollSimInAcademicCareer in the first of
        // FineArts / Science / Technology / Business that no listed student has, so EA's SetUpStudent finds no classmate and the
        // new career's Coworkers stays null (ActiveCareer.Clone is a MemberwiseClone). Then EA's Occupation.LeaveJob(false,
        // kJobBecameInvalid) -> ActiveCareer.LeaveJob -> AcademicCareer.LeaveJobNow -> RemoveStudent, which calls
        // Coworkers.Remove on every same-degree student, the leaving one included. The switches are flipped by the repro's
        // patches steps, not here. Afterwards the step takes the Sim off AcademicCareer.sAcademicSims if EA left it there and
        // destroys it, so the next arm starts clean.
        // Answer: {"line":"repro_studentleave degree=<d> coworkers=<null|n> thrown=<none|Type> occupation_after=<none|Type>
        // still_listed=<bool>", ...}.
        static object ReproStudentLeave(Args a)
        {
            RequireLive();
            Household hh = Household.ActiveHousehold;
            Lot lot = hh != null ? hh.LotHome : null;
            if (lot == null) throw new McpException("repro_studentleave: no active home lot");
            AcademicDegreeNames pick = AcademicDegreeNames.Undefined;
            foreach (AcademicDegreeNames n in new AcademicDegreeNames[] { AcademicDegreeNames.FineArts, AcademicDegreeNames.Science, AcademicDegreeNames.Technology, AcademicDegreeNames.Business })
            {
                bool taken = false;
                if (AcademicCareer.sAcademicSims != null)
                    foreach (ulong id in AcademicCareer.sAcademicSims)
                    {
                        SimDescription d = SimDescription.Find(id);
                        AcademicCareer c = d != null ? d.Occupation as AcademicCareer : null;
                        if (c != null && c.DegreeInformation != null && c.DegreeInformation.AcademicDegreeName == n) taken = true;
                    }
                if (!taken) { pick = n; break; }
            }
            if (pick == AcademicDegreeNames.Undefined) throw new McpException("repro_studentleave: every candidate degree has a student");
            Sim s = Sim.MakeRandomSim(lot.GetCenterPosition() + new Vector3(4f, 0f, 4f), CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            if (s == null) throw new McpException("repro_studentleave: the game made no Sim");
            SimDescription sd = s.SimDescription;
            Dictionary<string, object> r = Util.Obj();
            try
            {
                if (!AcademicCareer.EnrollSimInAcademicCareer(sd, pick, 1u)) throw new McpException("repro_studentleave: EA refused the enrolment in " + pick);
                AcademicCareer ac = sd.Occupation as AcademicCareer;
                if (ac == null) throw new McpException("repro_studentleave: no AcademicCareer after the enrolment");
                string cw = ac.Coworkers == null ? "null" : ac.Coworkers.Count.ToString();
                string thrown = "none";
                try { ac.LeaveJob(false, Career.LeaveJobReason.kJobBecameInvalid); }
                catch (Exception e) { thrown = (e.InnerException ?? e).GetType().Name; }
                Occupation after = sd.Occupation;
                bool listed = AcademicCareer.sAcademicSims != null && AcademicCareer.sAcademicSims.Contains(sd.SimDescriptionId);
                r["degree"] = pick.ToString(); r["coworkers"] = cw; r["thrown"] = thrown;
                r["occupation_after"] = after == null ? "none" : after.GetType().Name; r["still_listed"] = listed;
                r["line"] = "repro_studentleave degree=" + pick + " coworkers=" + cw + " thrown=" + thrown + " occupation_after=" + r["occupation_after"] + " still_listed=" + (listed ? "true" : "false");
            }
            finally
            {
                try
                {
                    if (AcademicCareer.sAcademicSims != null)
                    {
                        AcademicCareer.sAcademicSims.Remove(sd.SimDescriptionId);
                        if (AcademicCareer.sAcademicSims.Count == 0) AcademicCareer.sAcademicSims = null;
                    }
                }
                catch (Exception) { }
                try { s.Destroy(); sd.Dispose(); } catch (Exception) { }
            }
            return r;
        }
    }
}
