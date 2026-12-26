using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // perfectdayxp_force (repro perfectdayxp-force, docs/4800): test set-up only.
    //   {op: "setup"}: an instantiated adult with no job (of the active household first, never a service Sim) joins EA's Stylist
    //     career by name, as EA's join path does (a job-tracker career with a daily perfect-job bonus); its XP and level are noted
    //     with the counters. No job is finished, so the bonus is not earned.
    //   {op: "trigger"}: EA's protected RegularWorkDayEndAlarmHandler on that career (Stylist's override, then ActiveCareer's:
    //     the fix's hook when on at load), the XP and level read, then the Sim leaves the career again (EA's LeaveJob, kQuit).
    //   {op: "read"}: the line: XP gained by the day end, counter deltas.
    public static partial class Handlers
    {
        static void RegisterForcePerfectDayXp() { Dispatcher.Register("perfectdayxp_force", ForcePerfectDayXp); }

        delegate void PdfEndFn();

        static SimDescription sPdfSim;
        static int[] sPdfBase;
        static float sPdfXp, sPdfGain;
        static int sPdfLevel, sPdfLevels;
        static bool sPdfRan;
        static readonly int[] kPdfSlots = { 42400, 42401, 42402 };
        static readonly string[] kPdfNames = { "would", "fixed", "errors" };

        static object ForcePerfectDayXp(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                PdfUndo();
                // the played household first: simler90's core gives an NPC no career XP at all (UpdateXp returns), so only a played Sim shows the bonus with it
                List<Sim> pool = new List<Sim>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && !s.IsPet) pool.Insert(s.Household == Household.ActiveHousehold ? 0 : pool.Count, s);
                foreach (Sim s in pool)
                {
                    if (!s.SimDescription.YoungAdultOrAdult || s.Household == null || s.Household.IsServiceNpcHousehold) continue;
                    if (s.SimDescription.Occupation != null)
                    {
                        // a played Sim leaves its job for the test (the save is never written); a townsperson keeps it
                        if (s.Household != Household.ActiveHousehold) continue;
                        s.SimDescription.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit);
                        if (s.SimDescription.Occupation != null) continue;
                    }
                    AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.Stylist, false, true);
                    p.CharacterImportRequest = false;
                    if (!s.AcquireOccupation(p)) continue;
                    sPdfSim = s.SimDescription;
                    break;
                }
                if (sPdfSim == null) throw new McpException("perfectdayxp_force setup: no adult without a job could join the Stylist career (Late Night not installed?)");
                ActiveCareer ac = sPdfSim.Occupation as ActiveCareer;
                if (ac == null || !ac.UsesJobTracker || ac.GetCurrentLevelStaticDataForActiveCareer() == null)
                {
                    PdfUndo();
                    throw new McpException("perfectdayxp_force setup: the Stylist career has no job tracker or level data");
                }
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 42405) throw new McpException("perfectdayxp_force setup: ts3fixes counters missing or too short");
                sPdfBase = new int[kPdfSlots.Length];
                for (int i = 0; i < kPdfSlots.Length; i++) sPdfBase[i] = c[kPdfSlots[i]];
                sPdfXp = ac.Experience;
                sPdfLevel = ac.CareerLevel;
                sPdfRan = false;
                r["bonus"] = ac.GetCurrentLevelStaticDataForActiveCareer().DailyPerfectJobBonusExperience;
                r["activeJobs"] = ac.NumActiveJobs;
                r["played"] = sPdfSim.Household == Household.ActiveHousehold;
                return r;
            }
            if (op == "trigger")
            {
                ActiveCareer ac = sPdfSim == null ? null : sPdfSim.Occupation as ActiveCareer;
                if (ac == null) throw new McpException("perfectdayxp_force trigger: no setup");
                // CreateDelegate binds the exact method, no virtual dispatch: from Occupation's MethodInfo only the base day end
                // ran, never ActiveCareer's with the bonus. Take the lowest override on the career's own class chain.
                MethodInfo end = null;
                for (Type t = ac.GetType(); t != null && end == null; t = t.BaseType)
                    end = t.GetMethod("RegularWorkDayEndAlarmHandler", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (end == null) throw new McpException("perfectdayxp_force trigger: RegularWorkDayEndAlarmHandler not found");
                try
                {
                    // bind-ok: EA's concrete RegularWorkDayEndAlarmHandler, the career's own override (hooked: Invoke threw TargetException in the 12-22 load)
                    ((PdfEndFn)Delegate.CreateDelegate(typeof(PdfEndFn), ac, end))();  // bind-ok: see above
                }
                finally
                {
                    sPdfGain = ac.Experience - sPdfXp;
                    sPdfLevels = ac.CareerLevel - sPdfLevel;
                    PdfUndo();
                }
                sPdfRan = true;
                r["dayEnd"] = end.DeclaringType.Name;
                r["xpGain"] = sPdfGain;
                r["levels"] = sPdfLevels;
                return r;
            }
            if (op != "read") throw new McpException("perfectdayxp_force: op must be setup, trigger or read");
            if (!sPdfRan || sPdfBase == null) throw new McpException("perfectdayxp_force read: no trigger since setup");
            bool? on = ModOn("perfectdayxp");
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            for (int i = 0; i < kPdfSlots.Length; i++)
            {
                int d = cc[kPdfSlots[i]] - sPdfBase[i];
                r[kPdfNames[i]] = d;
                deltas += ", " + kPdfNames[i] + " +" + d;
            }
            bool gained = sPdfGain > 0.01f || sPdfLevels > 0;
            int would = cc[kPdfSlots[0]] - sPdfBase[0], fixd = cc[kPdfSlots[1]] - sPdfBase[1], err = cc[kPdfSlots[2]] - sPdfBase[2];
            // the counters must agree: no XP alone also happens when the day end never reaches EA's bonus test
            string verdict = gained && would > 0 && fixd == 0 && err == 0 ? "BROKEN" : on == true && !gained && fixd > 0 && err == 0 ? "FIXED" : "NOBUG";
            r["line"] = "perfectdayxp force (switch " + (on == true ? "on" : "off") + "): day end with no job done gave " + sPdfGain + " XP, " + sPdfLevels + " levels"
                + deltas + "; verdict: " + verdict;
            return r;
        }

        // Undo of setup: the NPC leaves the Stylist career again (EA's quit path).
        static void PdfUndo()
        {
            if (sPdfSim != null && sPdfSim.Occupation != null)
            {
                try { sPdfSim.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit); } catch (Exception) { }
            }
            sPdfSim = null;
        }
    }
}
