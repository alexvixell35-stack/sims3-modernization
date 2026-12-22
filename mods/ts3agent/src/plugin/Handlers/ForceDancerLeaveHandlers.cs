using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;

namespace Ts3Agent
{
    // dancerleave_force {op: setup|trigger|read|cleanup} (repro dancerleave-force, docs/2565). Test set-up only.
    // setup: the active household's home lot, a free grown human NPC (no service, no service situation) as the dancer.
    // trigger: EA's DancerServiceSituation.CreateFirstSituation on that lot, EA's PerformingChildSituation set as its state
    //   (its Init gives the BeDancer work motive and queues RouteCloseToHost), then EA's stereo failure callback
    //   OnStereoTurnOnFailure(dancer, 0) right away (hooked by dancerleave when on at load). The facts are read at once: the
    //   queued RouteCloseToHost fails later without a bachelor party and exits the off arm's situation (that is the cleanup).
    // read: line "dancerleave force (switch off|on): ...; verdict: BROKEN (still Performing, service live) | FIXED (service
    //   ended, socializing)". cleanup: EA's Exit on a situation of ours still live.
    public static partial class Handlers
    {
        static void RegisterForceDancerLeave() { Dispatcher.Register("dancerleave_force", ForceDancerLeave); }

        static Lot sDlfLot;
        static Sim sDlfDancer;
        static DancerServiceSituation sDlfSit;
        static int[] sDlfC0;
        static string sDlfFacts, sDlfVerdict;
        static readonly List<DancerServiceSituation> sDlfMade = new List<DancerServiceSituation>();

        delegate void DlfFailFn(Sim actor, float x);
        static object ForceDancerLeave(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            if (op == "setup") return DlfSetup();
            if (op == "cleanup")
            {
                int n = 0;
                foreach (DancerServiceSituation d in sDlfMade)
                    if (d != null && !d.SituationExited) { d.Exit(); n++; }
                sDlfMade.Clear();
                return "dancerleave_force cleanup: exited " + n;
            }
            if (sDlfLot == null) throw new McpException("dancerleave_force: run op setup first");
            if (op == "trigger") return DlfTrigger();
            if (op != "read") throw new McpException("op: setup, trigger, read or cleanup");
            if (sDlfVerdict == null) throw new McpException("dancerleave_force: run op trigger first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            bool on = ModOn("dancerleave") == true;
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "dancerleave force (switch " + (on ? "on" : "off") + "): " + sDlfFacts + "; verdict: " + sDlfVerdict;
            r["would"] = DlfDelta(c, 14410); r["fixed"] = DlfDelta(c, 13550); r["errors"] = DlfDelta(c, 13552);
            return r;
        }

        static int DlfDelta(int[] c, int i) { return c == null || sDlfC0 == null || c.Length <= i ? -1 : c[i] - sDlfC0[i]; }

        static object DlfSetup()
        {
            sDlfLot = null; sDlfSit = null; sDlfFacts = null; sDlfVerdict = null;
            if (Dancer.Instance == null) throw new McpException("no Dancer service (Generations not loaded in this save)");
            Sim active = Util.ActiveSim();
            if (active == null || active.Household == null || active.Household.LotHome == null) throw new McpException("no active Sim with a home lot");
            Sim dancer = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.IsSelectable || s.Household == active.Household || s.Service != null) continue;
                if (s.SimDescription == null || !s.SimDescription.YoungAdultOrAdult || s.Autonomy == null || s.Autonomy.SituationComponent == null) continue;
                if (ServiceSituation.FindServiceSituationInvolving(s) != null || sDlfMade.Exists(delegate(DancerServiceSituation d) { return d.Worker == s; })) continue;
                dancer = s; break;
            }
            if (dancer == null) throw new McpException("no free young adult / adult NPC (no service, no service situation) to be the dancer");
            sDlfLot = active.Household.LotHome; sDlfDancer = dancer;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            sDlfC0 = c == null ? null : (int[])c.Clone();
            return "lot " + sDlfLot.Name + ", dancer " + dancer.FullName;
        }

        static object DlfTrigger()
        {
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type perfT = typeof(DancerServiceSituation).GetNestedType("PerformingChildSituation", BindingFlags.NonPublic);
            MethodInfo fail = perfT == null ? null : perfT.GetMethod("OnStereoTurnOnFailure", inst);
            if (fail == null) throw new McpException("DancerServiceSituation+PerformingChildSituation.OnStereoTurnOnFailure not found");
            DancerServiceSituation sit = DancerServiceSituation.CreateFirstSituation(Dancer.Instance, sDlfLot, sDlfDancer);
            if (sit == null) throw new McpException("CreateFirstSituation returned null");
            sDlfMade.Add(sit); sDlfSit = sit;
            Situation perf = (Situation)Activator.CreateInstance(perfT, new object[] { sit });
            sit.SetState(perf);
            if (sit.GetLeaf() != perf) throw new McpException("Performing is not the leaf after SetState: no case");
            ((DlfFailFn)Delegate.CreateDelegate(typeof(DlfFailFn), perf, fail))(sDlfDancer, 0f);  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
            Situation leaf = sit.GetLeaf();
            bool performing = leaf != null && leaf.GetType() == perfT;
            sDlfFacts = "dancer " + sDlfDancer.FullName + " on " + sDlfLot.Name + ", after EA's OnStereoTurnOnFailure: leaf "
                + (leaf == null ? "none" : leaf.ToString()) + ", exited " + sit.SituationExited + ", socializing " + sit.IsSocializing
                + ", service " + (sDlfDancer.Service == null ? "none" : "dancer");
            sDlfVerdict = sit.SituationExited || sit.IsSocializing ? "FIXED" : performing ? "BROKEN" : "NOBUG";
            return sDlfFacts;
        }
    }
}
