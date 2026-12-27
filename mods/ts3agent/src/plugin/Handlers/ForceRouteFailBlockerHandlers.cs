using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // routefailblocker_force (repro routefailblocker-force, docs/2096). The active Sim stands beside a bed at home and gets a route
    // whose plan failed on that bed, with the id and the place as the native side reports them for the edge of a platform (the id
    // with all bits turned, the place counted from the lot's corner). EA's own DoRoute and DoRouteFailureBehavior run.
    //   {op: "run"}      the bed under its turned id
    //   {op: "plain"}    control: the bed under its own id and place
    //   {op: "read"}     where did the Sim react? BROKEN = after a walk away from the bed, FIXED = beside it
    public static partial class Handlers
    {
        static GameObject sRfbBed;
        static bool sRfbDone, sRfbPlain;
        static float sRfbEnd, sRfbMinutes;

        static void RegisterForceRouteFailBlocker() { Dispatcher.Register("routefailblocker_force", ForceRouteFailBlocker); }

        sealed class RfbfJob : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, RfbfJob>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "blocked way"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            protected override bool Run()
            {
                DateAndTime from = SimClock.CurrentTime();
                Route r = Actor.CreateRoute();
                r.PlanToPoint(Actor.Position);
                RoutePlanResult p = r.PlanResult;
                p.mType = RoutePlanResultType.FailedBecauseNoPathToDestination;
                p.mBlockerType = RouteBlockerType.Object;
                p.mBlockerObjectId = sRfbPlain ? sRfbBed.ObjectId.Value : ~sRfbBed.ObjectId.Value;
                p.mBlockerLocation = sRfbPlain ? sRfbBed.Position : new Vector3(5.3f, 0.1f, 14.2f);
                r.PlanResult = p;
                Actor.DoRoute(r);
                sRfbEnd = (Actor.Position - sRfbBed.Position).Length();
                sRfbMinutes = SimClock.ElapsedTime(TimeUnit.Minutes, from);
                sRfbDone = true;
                return true;
            }
        }

        static object ForceRouteFailBlocker(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            Sim s = Sim.ActiveActor;
            if (op == "run" || op == "plain")
            {
                if (s.LotHome == null) throw new McpException("routefailblocker_force: the active Sim has no home lot");
                sRfbBed = null;
                float far = 0f;
                foreach (GameObject o in s.LotHome.GetObjects<Sims3.Gameplay.Objects.Beds.Bed>())
                {
                    float d = (o.Position - s.LotHome.EntryPoint()).Length();
                    if (o.RoomId > 0 && d > far) { far = d; sRfbBed = o; }
                }
                if (sRfbBed == null || far < 8f) throw new McpException("routefailblocker_force: no bed in a room far from the lot's entry");
                s.InteractionQueue.CancelAllInteractions();
                if (s.InteractionQueue.Count > 0) throw new McpException("routefailblocker_force: the Sim is not free yet");
                Vector3 beside = sRfbBed.Position + sRfbBed.ForwardVector * 1.6f, look = -sRfbBed.ForwardVector;
                if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(beside), out beside, out look)) throw new McpException("routefailblocker_force: no place beside the bed");
                s.SetPosition(beside);
                sRfbPlain = op == "plain";
                sRfbDone = false;
                InteractionInstance i = RfbfJob.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, false);
                i.MustRun = true;
                if (!s.InteractionQueue.AddNext(i)) throw new McpException("routefailblocker_force: the Sim takes no order");
                r["line"] = "routefailblocker " + op + ": bed " + far.ToString("0") + " m from the lot's entry, Sim " + (beside - sRfbBed.Position).Length().ToString("0.0") + " m from the bed";
                return r;
            }
            if (sRfbBed == null) throw new McpException("routefailblocker_force: op run first");
            if (!sRfbDone) throw new McpException("routefailblocker_force: the Sim has not reacted yet");
            string on = "(switch " + (ModOn("routefailblocker") == true ? "on" : "off") + ")", at = "the Sim reacts " + sRfbEnd.ToString("0.0") + " m from the bed, after " + sRfbMinutes.ToString("0") + " min";
            if (sRfbPlain) r["line"] = "routefailblocker control result " + on + ": " + at + ", near " + (sRfbEnd < 4.5f);
            else r["line"] = "routefailblocker force " + on + ": " + at + "; verdict: " + (sRfbEnd < 4.5f ? "FIXED" : "BROKEN");
            return r;
        }
    }
}
