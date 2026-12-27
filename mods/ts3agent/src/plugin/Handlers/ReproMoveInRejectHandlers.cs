using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // repro_moveinreject {op: "arm" | "check"} (repro-1221; forced repro moveinrejectonce-forced). Any world with NPC
    //   households; the active household needs a young adult or older (selected here if the active Sim is younger).
    //   arm: picks an NPC adult with a home lot of its own (not one an earlier arm used, when another exists; EA's
    //     NPCAskToMoveIn.Test: the target is the active Sim, households differ, the asker has a household and a home lot),
    //     puts it 1.3 m from the active Sim, sets its liking for the active Sim to 90 (>= MovingSituation.RelationshipForMoveIn)
    //     and queues EA's NPCAskToMoveIn on it. EA's MoveInPrompt (AcceptCancelDialog) is then answered "no" by the next
    //     repro step (auto_dialog, its move-in rule). Answer: {"test":"Pass","queued":true,"liking":90}.
    //   check: {"liking":<now>,"delta":<now - 90>,"rejected":<delta <= -5>,"hits":<0|1|2>,"queue":<asker's queue count>}.
    //     EA's "no" runs OnMoveInRequestRejected twice (-20); ts3fixes skips the repeat with the switches on (-10).
    //   The switches themselves are flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproMoveInReject() { Dispatcher.Register("repro_moveinreject", ReproMoveInReject); }

        static Sim sRmiAsker;
        static float sRmiLiking;
        static readonly List<ulong> sRmiUsed = new List<ulong>();

        static object ReproMoveInReject(Args a)
        {
            RequireLive();
            string op = a.Str("op", "arm");
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_moveinreject: no active Sim");
            Dictionary<string, object> r = Util.Obj();
            if (op == "check")
            {
                if (sRmiAsker == null) throw new McpException("repro_moveinreject: arm first");
                Relationship rel = Relationship.Get(sRmiAsker, me, false);
                float now = rel != null ? rel.LTR.Liking : 0f;
                r["liking"] = now;
                r["delta"] = now - sRmiLiking;
                r["rejected"] = now - sRmiLiking <= -5f;
                r["hits"] = now - sRmiLiking <= -15f ? 2 : now - sRmiLiking <= -5f ? 1 : 0;  // EA: -10 a hit
                r["queue"] = sRmiAsker.InteractionQueue != null ? sRmiAsker.InteractionQueue.Count : -1;
                return r;
            }
            if (op != "arm") throw new McpException("repro_moveinreject: op arm|check");
            if (!me.SimDescription.YoungAdultOrAbove)
            {
                foreach (Sim s in Household.ActiveHousehold.AllActors)
                    if (s.SimDescription.YoungAdultOrAbove && s.IsHuman && !s.SimDescription.IsEP11Bot) { Util.SelectGuard(s, a); PlumbBob.SelectActor(s); me = s; break; }
                if (!me.SimDescription.YoungAdultOrAbove) throw new McpException("repro_moveinreject: no young adult or older in the active household");
            }
            Sim pick = null, reuse = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.Household == null || s.Household == me.Household || s.LotHome == null) continue;
                if (!s.SimDescription.YoungAdultOrAbove || !s.IsHuman || s.IsPerformingAService || s.SimDescription.HasActiveRole || s.IsSelectable) continue;
                if (s.Household.IsServiceNpcHousehold || s.Household.IsTouristHousehold) continue;
                if (sRmiUsed.Contains(s.SimDescription.SimDescriptionId)) { if (reuse == null) reuse = s; continue; }
                pick = s; break;
            }
            if (pick == null) pick = reuse;
            if (pick == null) throw new McpException("repro_moveinreject: no NPC adult with a home lot in the world");
            sRmiUsed.Add(pick.SimDescription.SimDescriptionId);
            sRmiAsker = pick;
            pick.InteractionQueue.CancelAllInteractions();
            pick.SetPosition(me.Position + new Vector3(1.3f, 0f, 0.6f));
            if (me.LotCurrent != null && !me.LotCurrent.IsWorldLot) pick.GreetSimOnLot(me.LotCurrent);  // may walk to the active Sim indoors
            Relationship relA = Relationship.Get(pick, me, true);
            relA.LTR.SetLiking(90f);
            sRmiLiking = relA.LTR.Liking;
            InteractionInstance ii = NPCAskToMoveIn.Singleton.CreateInstance(me, pick, new InteractionPriority(InteractionPriorityLevel.High), true, false);
            InteractionInstanceParameters prm = ii.GetInteractionParameters();
            GreyedOutTooltipCallback gt = null;
            InteractionTestResult tr = ii.InteractionDefinition.Test(ref prm, ref gt);
            bool test = tr == InteractionTestResult.Pass;
            r["test"] = tr.ToString();
            r["queued"] = test && pick.InteractionQueue.Add(ii);
            r["liking"] = sRmiLiking;
            return r;
        }
    }
}
