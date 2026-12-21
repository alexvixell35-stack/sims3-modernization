using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;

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

        // repro_invitemeetall {op: "run" | "cleanup", caller?: "active", b1, b2}: the state of a "Meet at" call with two
        // invitees where the second one is already on the lot when the caller arrives.
        //   run: caller, b1 and b2 must stand on the caller's current lot (setup_sims first). Makes two
        //     InviteToLotSituation(caller, bN, lot) with EA's constructor, as Phone.CallInviteToLot.OnCallFinished does (each
        //     starts in BothGoToLot; the second's Init pushes no GoToLot for the caller, who already has one), then, in the
        //     same call (no yield, so neither queued GoToLot has run), calls EA's BothGoToLot.OnRouteToLotSucceeded of the
        //     first situation for the caller: the caller's arrival callback, the only one EA registers for the caller.
        //     Answer: "invitemeetall: caller=<n> lot=<l> s1=<state> s2=<state>" (state = the situation's child class name,
        //     "exited" once it left). EA: s1=MeetUp s2=BothGoToLot; fixed: s2=MeetUp.
        //   cleanup: Exit() every situation this step made.
        // The invitemeetall switches are flipped by the repro's patches steps, not here.
        static object ReproInviteMeetAll(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op == "cleanup")
            {
                int n = 0;
                foreach (InviteToLotSituation s in sRimMade)
                    if (s != null && !s.SituationExited) { s.Exit(); n++; }
                sRimMade.Clear();
                return "invitemeetall: cleanup exited " + n;
            }
            if (op != "run") throw new McpException("repro_invitemeetall: op run | cleanup");
            Sim caller = Util.FindSim(new Args(new Dictionary<string, object> { { "sim", a.Has("caller") ? a.Str("caller") : "active" } }), "sim");
            Sim b1 = Util.FindSim(a, "b1"), b2 = Util.FindSim(a, "b2");
            Lot lot = caller.LotCurrent;
            if (lot == null || lot.IsWorldLot) throw new McpException("repro_invitemeetall: the caller stands on no lot");
            foreach (Sim b in new Sim[] { b1, b2 })
                if (b.LotCurrent != lot) throw new McpException("repro_invitemeetall: " + b.FullName + " is not on " + lot.Name + " (setup_sims first)");
            InviteToLotSituation s1 = new InviteToLotSituation(caller, b1, lot);
            InviteToLotSituation s2 = new InviteToLotSituation(caller, b2, lot);
            sRimMade.Add(s1);
            sRimMade.Add(s2);
            object child = s1.Child;
            MethodInfo mi = child == null ? null : child.GetType().GetMethod("OnRouteToLotSucceeded", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (mi == null) throw new McpException("repro_invitemeetall: situation 1 is not in BothGoToLot (" + RimState(s1) + ")");
            RimRouteCb cb = (RimRouteCb)Delegate.CreateDelegate(typeof(RimRouteCb), child, mi);  // bind-ok: EA's concrete private callback
            cb(caller, 0f);
            return "invitemeetall: caller=" + caller.FullName + " lot=" + lot.Name + " s1=" + RimState(s1) + " s2=" + RimState(s2);
        }

        static string RimState(InviteToLotSituation s)
        {
            if (s.SituationExited) return "exited";
            return s.Child == null ? "none" : s.Child.GetType().Name;
        }
    }
}
