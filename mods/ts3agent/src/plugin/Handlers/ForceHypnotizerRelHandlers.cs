using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // hypnotizerrel_force (docs/2603 forced repro): ends a Hypnotizer volunteer trick as a success the way EA's state machine
    // does, by calling Hypnotizer.PerformTrick.SuccessStageEvent (our hook when installed) on a PerformTrick instance built
    // with EA's own Init (actor and volunteer set, not pushed; no Hypnotizer object needed: EA's body reads only the actor's
    // magician career). Test only.
    //   {op: "setup"}    picks two instantiated teen+ human Sims (the selected Sim as performer when it is one), snapshots
    //                    the counters.
    //   {op: "trigger"}  reads the pair's liking, calls SuccessStageEvent once, reads the liking again.
    //   {op: "read"}     line "hypnotizerrel force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    // BROKEN = the liking did not move; FIXED = it rose by EA's kLTRIncreaseOnSuccess (or hit the cap); NOBUG = not triggered.
    public static partial class Handlers
    {
        delegate void FhrStageFn(Sims3.SimIFace.StateMachineClient smc, Sims3.SimIFace.IEvent evt);
        static void RegisterForceHypnotizerRel() { Dispatcher.Register("hypnotizerrel_force", ForceHypnotizerRel); }

        static readonly int[] kFhrSlots = { 14350, 13730, 13731, 13732 };
        static readonly string[] kFhrNames = { "would", "fixed_up", "fixed_down", "errors" };
        static int[] sFhrBase;
        static Sim sFhrActor, sFhrVol;
        static float sFhrBefore, sFhrAfter;
        static bool sFhrTriggered;

        static int[] FhrCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFhrSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFhrSlots[i] ? c[kFhrSlots[i]] : 0;
            return r;
        }

        static float FhrLiking()
        {
            Relationship rel = Relationship.Get(sFhrActor, sFhrVol, true);
            if (rel == null || rel.LTR == null) throw new McpException("hypnotizerrel_force: no relationship between the two Sims");
            return rel.LTR.Liking;
        }

        static object ForceHypnotizerRel(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                sFhrActor = null; sFhrVol = null; sFhrTriggered = false;
                Sim sel = Sim.ActiveActor;
                List<Sim> sims = new List<Sim>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove) sims.Add(s);
                if (sel != null && sims.Contains(sel)) { sims.Remove(sel); sims.Insert(0, sel); }
                // a volunteer whose liking is not at the top, so a raise can show
                for (int i = 0; i < sims.Count && sFhrActor == null; i++)
                    for (int j = 0; j < sims.Count; j++)
                    {
                        if (i == j) continue;
                        Relationship rel = Relationship.Get(sims[i], sims[j], false);
                        if (rel != null && rel.LTR != null && rel.LTR.Liking > 90f) continue;
                        sFhrActor = sims[i]; sFhrVol = sims[j]; break;
                    }
                if (sFhrActor == null) throw new McpException("hypnotizerrel_force: no pair of teen+ human Sims with liking under 90");
                sFhrBase = FhrCounters();
                r["actor"] = sFhrActor.FullName; r["volunteer"] = sFhrVol.FullName;
                return r;
            }
            if (sFhrActor == null || sFhrBase == null) throw new McpException("hypnotizerrel_force: run op setup first");
            if (op == "trigger")
            {
                Hypnotizer.PerformTrick pt = new Hypnotizer.PerformTrick();
                InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(Hypnotizer.PerformTrick.Singleton, null),
                    sFhrActor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                pt.Init(ref p);
                pt.mVolunteerSim = sFhrVol;
                MethodInfo ev = typeof(Hypnotizer.PerformTrick).GetMethod("SuccessStageEvent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (ev == null) throw new McpException("hypnotizerrel_force: PerformTrick.SuccessStageEvent missing");
                sFhrBefore = FhrLiking();
                ((FhrStageFn)Delegate.CreateDelegate(typeof(FhrStageFn), pt, ev))(null, null);  // bind-ok: concrete; hooked, so Invoke would throw
                sFhrAfter = FhrLiking();
                sFhrTriggered = true;
                r["before"] = sFhrBefore; r["after"] = sFhrAfter;
                return r;
            }
            bool? on = ModOn("hypnotizerrel");
            int[] now = FhrCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFhrBase[i];
                r[kFhrNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFhrNames[i] + " " + kFhrSlots[i] + " +" + dv;
            }
            string verdict = !sFhrTriggered ? "NOBUG" : sFhrAfter > sFhrBefore ? "FIXED" : "BROKEN";
            r["line"] = "hypnotizerrel force (switch " + (on == true ? "on" : "off") + "): " + sFhrActor.FullName + " tricked " + sFhrVol.FullName
                + " (success): liking " + sFhrBefore + " -> " + sFhrAfter + "; " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}
