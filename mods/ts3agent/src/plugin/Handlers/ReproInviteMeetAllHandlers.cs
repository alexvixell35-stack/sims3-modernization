using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro step of invitemeetall (ts3fixes InviteMeetAll.cs, docs/2128; repro invitemeetall-forced).
    public static partial class Handlers
    {
        static void RegisterReproInviteMeetAll()
        {
            Dispatcher.Register("repro_invitemeetall", ReproInviteMeetAll);
        }

        delegate void RimRouteCb(Sim actor, float x);
        static readonly List<InviteToLotSituation> sRimMade = new List<InviteToLotSituation>();

        static readonly List<Sim> sRimSims = new List<Sim>();
        static Household sRimHome;

        // Two new NPC adults of a household without a home, made on the caller's lot: they are on it from the start.
        static string RimPlace(Sim caller)
        {
            RimClean();
            sRimHome = Household.Create();
            for (int i = 0; i < 2; i++)
            {
                SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
                spec.Age = CASAgeGenderFlags.YoungAdult;
                spec.Gender = i == 0 ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female;
                spec.Normalize();
                SimDescription d = spec.Instantiate();
                sRimHome.Add(d);
                Sim s = d.Instantiate(caller.Position);
                if (s == null) { RimClean(); throw new McpException("repro_invitemeetall: a test Sim was not made"); }
                s.Autonomy.IncrementAutonomyDisabled();  // stays on the lot; goes with the Sim
                s.GreetSimOnLot(caller.LotCurrent);
                sRimSims.Add(s);
            }
            return "invitemeetall: placed 2";
        }

        static int RimClean()
        {
            int n = 0;
            foreach (InviteToLotSituation s in sRimMade)
                if (s != null && !s.SituationExited) { s.Exit(); n++; }
            sRimMade.Clear();
            sRimSims.Clear();
            if (sRimHome != null)
            {
                foreach (SimDescription d in new List<SimDescription>(sRimHome.AllSimDescriptions))
                {
                    Relationship.RemoveSimDescriptionRelationships(d);
                    if (d.CreatedSim != null) d.CreatedSim.Destroy();
                    sRimHome.RemoveSimKeepHousehold(d);
                    d.Dispose();
                }
                sRimHome.Dispose();
                sRimHome = null;
            }
            return n;
        }

        // repro_invitemeetall {op: "place" | "run" | "cleanup", caller?: "active"}: the state of a "Meet at" call with two
        // invitees where the second one is already on the lot when the caller arrives.
        //   place: makes the two invitees on the caller's current lot (run comes in a later step).
        //   run: makes two
        //     InviteToLotSituation(caller, bN, lot) with EA's constructor, as Phone.CallInviteToLot.OnCallFinished does (each
        //     starts in BothGoToLot; the second's Init pushes no GoToLot for the caller, who already has one), then, in the
        //     same call (no yield, so neither queued GoToLot has run), calls EA's BothGoToLot.OnRouteToLotSucceeded of the
        //     first situation for the caller: the caller's arrival callback, the only one EA registers for the caller.
        //     Answer: "invitemeetall: caller=<n> lot=<l> s1=<state> s2=<state>" (state = the situation's child class name,
        //     "exited" once it left). EA: s1=MeetUp s2=BothGoToLot; fixed: s2=MeetUp.
        //   cleanup: Exit() every situation this step made; the two invitees are taken away.
        // The invitemeetall switches are flipped by the repro's patches steps, not here.
        static object ReproInviteMeetAll(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op == "cleanup")
            {
                return "invitemeetall: cleanup exited " + RimClean();
            }
            if (op != "run" && op != "place") throw new McpException("repro_invitemeetall: op place | run | cleanup");
            Sim caller = Util.FindSim(new Args(new Dictionary<string, object> { { "sim", a.Has("caller") ? a.Str("caller") : "active" } }), "sim");
            Lot lot = caller.LotCurrent;
            if (lot == null || lot.IsWorldLot) throw new McpException("repro_invitemeetall: the caller stands on no lot");
            if (op == "place") return RimPlace(caller);
            if (sRimSims.Count != 2) throw new McpException("repro_invitemeetall: op place first");
            Sim b1 = sRimSims[0], b2 = sRimSims[1];
            foreach (Sim b in new Sim[] { b1, b2 })
                if (b.LotCurrent != lot) throw new McpException("repro_invitemeetall: a placed Sim has left " + lot.Name);
            // EA's GoToLot refuses a Sim with local autonomy on the target lot; in play the order is given before the caller gets there.
            InviteToLotSituation s1, s2;
            caller.Autonomy.IncrementAutonomyDisabled();
            try
            {
                s1 = new InviteToLotSituation(caller, b1, lot);
                s2 = new InviteToLotSituation(caller, b2, lot);
            }
            finally { caller.Autonomy.DecrementAutonomyDisabled(); }
            sRimMade.Add(s1);
            sRimMade.Add(s2);
            object child = s1.Child;
            MethodInfo mi = child == null ? null : child.GetType().GetMethod("OnRouteToLotSucceeded", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (mi == null) throw new McpException("repro_invitemeetall: situation 1 is not in BothGoToLot (" + RimState(s1) + ")");
            RimRouteCb cb = (RimRouteCb)Delegate.CreateDelegate(typeof(RimRouteCb), child, mi);  // bind-ok: EA's concrete private callback
            cb(caller, 0f);
            return "invitemeetall: lot=" + lot.Name + " s1=" + RimState(s1) + " s2=" + RimState(s2);
        }

        static string RimState(InviteToLotSituation s)
        {
            if (s.SituationExited) return "exited";
            return s.Child == null ? "none" : s.Child.GetType().Name;
        }
    }
}
