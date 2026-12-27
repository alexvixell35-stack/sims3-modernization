using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // silentroutefail_force (repro silentroutefail-force, docs/2100). The active Sim gets an order that plans a way to a spot no Sim
    // can stand on (the middle of a bed at home) and returns false when the plan fails, as about 60 of EA's interactions do.
    // EA's own queue, planner and route failure run.
    //   {op: "run", way: "plan"}    the order plans and gives up
    //   {op: "run", way: "drop"}    the queue drops the order before it starts (OnValidInteractionFailed), as for a posture out of reach
    //   {op: "run", way: "route"}   control: the order lets DoRoute answer the failed plan, as EA's other interactions do
    //   {op: "run", way: "auto"}    control: the Sim's own idea, not an order
    //   {op: "run", way: "other"}   control: the plan works, the order fails for another reason
    //   {op: "read"}                how many route failures did the Sim show?
    public static partial class Handlers
    {
        static string sSrfWay;
        static bool sSrfRan, sSrfPlanned, sSrfQueued;
        static int sSrfShown;

        static void RegisterForceSilentRouteFail() { Dispatcher.Register("silentroutefail_force", ForceSilentRouteFail); }

        static int SrfBalloons() { return ((int[])System.AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[63014]; }

        sealed class SrffJob : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, SrffJob>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
                {
                    if (sSrfWay != "drop" || !sSrfQueued || Simulator.CurrentTask != a.ObjectId) return true;
                    SrfTestPlan(a);
                    return false;
                }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "no way"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            protected override bool Run()
            {
                Route r = SrfTestPlan(Actor);
                if (sSrfWay == "route") Actor.DoRoute(r);
                return false;
            }
        }

        static Route SrfTestPlan(Sim s)
        {
            Vector3 to = s.Position;
            if (sSrfWay != "other")
                foreach (GameObject o in s.LotHome.GetObjects<Sims3.Gameplay.Objects.Beds.Bed>()) to = o.Position;
            Route r = s.CreateRoute();
            sSrfPlanned = r.PlanToPoint(to).Succeeded();
            sSrfRan = true;
            return r;
        }

        static object ForceSilentRouteFail(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            Sim s = Sim.ActiveActor;
            if (a.Str("op", "read") == "run")
            {
                if (s.LotHome == null || new List<Sims3.Gameplay.Objects.Beds.Bed>(s.LotHome.GetObjects<Sims3.Gameplay.Objects.Beds.Bed>()).Count == 0) throw new McpException("silentroutefail_force: no bed at home");
                s.InteractionQueue.CancelAllInteractions();
                if (s.InteractionQueue.Count > 0) throw new McpException("silentroutefail_force: the Sim is not free yet");
                sSrfWay = a.Str("way", "plan");
                sSrfRan = sSrfQueued = false;
                sSrfShown = SrfBalloons();
                InteractionInstance i = SrffJob.Singleton.CreateInstance(s, s, new InteractionPriority(sSrfWay == "auto" ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), sSrfWay == "auto", true);
                if (!s.InteractionQueue.AddNext(i)) throw new McpException("silentroutefail_force: the Sim takes no order");
                sSrfQueued = true;
                r["line"] = "silentroutefail run: " + sSrfWay;
                return r;
            }
            if (sSrfWay == null) throw new McpException("silentroutefail_force: op run first");
            if (!sSrfRan || s.InteractionQueue.Count > 0 && s.InteractionQueue.GetHeadInteraction() is SrffJob) throw new McpException("silentroutefail_force: the order has not ended yet");
            if (sSrfPlanned != (sSrfWay == "other")) throw new McpException("silentroutefail_force: test fault, the plan " + (sSrfPlanned ? "worked" : "failed"));
            int shown = SrfBalloons() - sSrfShown;
            string on = "(switch " + (ModOn("silentroutefail") == true ? "on" : "off") + ")";
            if (sSrfWay == "plan" || sSrfWay == "drop") r["line"] = "silentroutefail force " + on + ": " + (sSrfWay == "plan" ? "the order gives up" : "the queue drops the order") + ", route failures shown " + shown + "; verdict: " + (shown == 1 ? "FIXED" : "BROKEN");
            else r["line"] = "silentroutefail control result " + on + ": " + sSrfWay + ", route failures shown " + shown;
            return r;
        }
    }
}
