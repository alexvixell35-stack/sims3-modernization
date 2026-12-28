using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // workwish_force (repro workwish-force, docs/2976): one adult of the household gets four jobs, one after the other: gardener (self-employed),
    // fire fighter (a profession), student and doctor. For each job EA's own test of a wish (ActiveDreamNode.Test) says whether six wishes about
    // work may be shown. Then "Call In Sick" is put on the gardener's wish panel, and EA's test of the shown wishes runs.
    //   {op: "run"}    needs a town with a hospital, Ambitions and University
    //   {op: "read"}   the result
    public static partial class Handlers
    {
        static Dictionary<string, object> sWwf;

        static void RegisterForceWorkWish() { Dispatcher.Register("workwish_force", ForceWorkWish); }

        static readonly string[] kWwfNames = { "call in sick", "skip work", "slack off", "get demoted", "get fired", "quit job" };
        static readonly uint[] kWwfNodes = { 3823564927u, 783990397u, 296217218u, 1596697272u, 3755312098u, 1516758964u };
        static readonly ulong[] kWwfTrees = { 0x1AF37A00BB46249EUL, 0xDF22CA4D0C8C4992UL, 0x89F3E584A6429EC0UL, 0x9E7283746E667DF3UL, 0x9E7283746E667DF3UL, 0xAC4657A4E66971B2UL };
        static readonly string[] kWwfJobs = { "gardener", "fire fighter", "student", "doctor" };
        // can the job fulfil the wish? One row for each job, in the order of kWwfNames.
        static readonly bool[][] kWwfCan = {
            new[] { false, false, false, false, false, true }, new[] { true, false, false, false, false, true },
            new[] { false, false, false, false, false, false }, new[] { true, true, true, true, true, true } };

        static void WwfJob(Sim s, int job)
        {
            if (job == 2) { AcademicCareer.EnrollSimInAcademicCareer(s.SimDescription, AcademicDegreeNames.Business, 1u); }
            else
            {
                AcquireOccupationParameters p;
                if (job == 3)
                {
                    Career medical = CareerManager.GetStaticCareer(OccupationNames.Medical);
                    if (medical == null || medical.Locations.Count == 0) throw new McpException("setup: this town has no hospital");
                    p = new AcquireOccupationParameters(medical.Locations[0], false, false);
                }
                else p = new AcquireOccupationParameters(job == 0 ? OccupationNames.Gardener : OccupationNames.Firefighter, false, false);
                p.ForceAutomaticChange = true;
                s.AcquireOccupation(p);
            }
            OccupationNames want = job == 0 ? OccupationNames.Gardener : job == 1 ? OccupationNames.Firefighter : job == 2 ? OccupationNames.AcademicCareer : OccupationNames.Medical;
            if (s.Occupation == null || s.Occupation.Guid != want) throw new McpException("setup: no job as " + kWwfJobs[job] + ", it is " + (s.Occupation == null ? "none" : s.Occupation.Guid.ToString()));
        }

        static ActiveDreamNode WwfNode(Sim s, int i)
        {
            DreamNodeInstance n = DreamsAndPromisesManager.GetNodeInstance(kWwfNodes[i], kWwfTrees[i]) as DreamNodeInstance;
            if (n == null) throw new McpException("setup: the wish \"" + kWwfNames[i] + "\" was not found");
            return new ActiveDreamNode(s, n, null, false);
        }

        static void WwfRun()
        {
            Dictionary<string, object> r = Util.Obj();
            try
            {
                Sim s = null;
                foreach (Sim m in Household.ActiveHousehold.Sims) if (m.IsHuman && m.SimDescription.YoungAdultOrAbove && m.DreamsAndPromisesManager != null) { s = m; break; }
                if (s == null) throw new McpException("setup: no adult with wishes in the household");
                int wrong = 0, right = 0, lost = 0;
                bool stays = false;
                StringBuilder t = new StringBuilder();
                for (int job = 0; job < kWwfJobs.Length; job++)
                {
                    WwfJob(s, job);
                    t.Append(kWwfJobs[job]).Append(":");
                    for (int i = 0; i < kWwfNodes.Length; i++)
                    {
                        bool shown = WwfNode(s, i).Test() == ActiveNodeBase.CheckResult.kBecomeActive;
                        if (shown && kWwfCan[job][i]) right++; else if (shown) wrong++; else if (kWwfCan[job][i]) lost++;
                        if (shown) t.Append(kWwfCan[job][i] ? " " : " WRONG ").Append(kWwfNames[i]).Append(",");
                    }
                    t.Append(" ");
                    if (job != 0) continue;
                    DreamsAndPromisesManager d = s.DreamsAndPromisesManager;
                    List<ActiveDreamNode> panel = (List<ActiveDreamNode>)typeof(DreamsAndPromisesManager).GetField("mDreamNodes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(d);
                    ActiveDreamNode sick = WwfNode(s, 0);
                    panel.Add(sick);
                    d.SetToRetestNodesOnNextUpdate(null);
                    d.Update();
                    stays = panel.Contains(sick);
                    panel.Remove(sick);
                }
                r["line"] = "wishes about work shown: " + wrong + " that the job cannot fulfil, " + right + " that it can, " + lost + " missing; \"call in sick\" of the gardener "
                    + (stays ? "stays on" : "leaves") + " the panel [" + t.ToString().Trim() + "]; verdict: "
                    + (lost > 0 ? "NOBUG (a wish that fits is missing)" : wrong == 0 && !stays ? "FIXED" : wrong > 0 && stays ? "BROKEN" : "NOBUG (mixed)");
            }
            catch (ResetException) { throw; }
            catch (Exception e) { r["error"] = DescribeError(e); }
            sWwf = r;
        }

        static object ForceWorkWish(Args a)
        {
            RequireLive();
            if (a.Str("op", "read") == "run")
            {
                sWwf = null;
                Simulator.AddObject(new OneShotFunctionTask(WwfRun));
                Dictionary<string, object> r = Util.Obj();
                r["started"] = true;
                return r;
            }
            if (sWwf == null) throw new McpException("workwish_force: no result yet");
            return sWwf;
        }
    }
}
