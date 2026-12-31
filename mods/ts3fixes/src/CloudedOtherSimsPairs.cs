// docs/12392 package P: a rider dismounts and a carried child is put down by EA's own interactions; nobody leaves while a pair exists.
// No reset: Sim.DoReset can place the Sim on its home lot while that lot is not loaded (EA 1.69 S:297282-297340).
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        sealed class OsPair { public Sim S, On; public Lot L; public int Type; public double T0, Pushed = -1; public bool Over; }
        const double kOsPairRetryMin = 60;
        static readonly List<OsPair> sOsPairs = new List<OsPair>();

        static double OsMinutes() { return SimClock.ElapsedTime(TimeUnit.Minutes); }
        static bool OsTogether(OsPair p) { return !p.S.HasBeenDestroyed && !p.On.HasBeenDestroyed && (p.S.Parent as Sim) == p.On; }

        static int OsPairKind(Sim s, Sim on)
        {
            RidingPosture rides = s.Posture as RidingPosture;
            if (rides != null) return rides.Mount == on ? OtherSimsPairsCore.kRide : OtherSimsPairsCore.kOther;
            BeingCarriedPosture child = s.Posture as BeingCarriedPosture;
            if (child != null) return child.Parent == on ? OtherSimsPairsCore.kChild : OtherSimsPairsCore.kOther;
            return s.Posture is BeingCarriedPetPosture ? OtherSimsPairsCore.kPet : OtherSimsPairsCore.kOther;
        }

        static bool OsPairQueued(Sim s, Sim on, int kind)
        {
            if (kind == OtherSimsPairsCore.kRide) return s.InteractionQueue.HasInteractionOfType(Sim.Dismount.Singleton);
            return s.InteractionQueue.HasInteractionOfType(BeingCarriedPosture.PushPutDownOnParent.Singleton) || on.InteractionQueue.HasInteractionOfType(PutDownChild.Singleton);
        }

        static OsPair OsPairOf(Sim s, Sim on, int type)
        {
            foreach (OsPair x in sOsPairs) if (x.S == s && x.On == on) return x;
            OsPair p = new OsPair(); p.S = s; p.On = on; p.L = s.LotCurrent; p.Type = type; p.T0 = OsMinutes();
            sOsPairs.Add(p);
            return p;
        }

        // s sits in the slot of another Sim. Starts nothing; the time a pair is together counts from its first ask
        static OsAnswer OsPairAsk(Sim s, Lot lot, int type)
        {
            Sim on = s.Parent as Sim;
            string h;
            if (CqHousehold(s, out h) || CqHousehold(on, out h)) return OsHold(type, OtherSimsPairsCore.Hold(0, true, false, false, false, 0, 0, -1, 0, 0));
            int kind = OsPairKind(s, on);
            OsPair p = OsPairOf(s, on, type);
            double now = OsMinutes();
            string no = OtherSimsPairsCore.Hold(kind, false, s.LotCurrent == lot, TownieUnseen(s, null) && TownieUnseen(on, null), OsPairQueued(s, on, kind),
                now - p.T0, Instantiator.kCloudedOtherSimsRideMin, p.Pushed < 0 ? -1 : now - p.Pushed, Instantiator.kCloudedOtherSimsLeaveMin, kOsPairRetryMin);
            if (no != null) return OsHold(type, no);
            OsAnswer a = new OsAnswer(); a.Type = type; a.Act = OtherSimsCore.kPush; a.Why = kind == OtherSimsPairsCore.kRide ? "EA's dismount" : "EA's put-down";
            return a;
        }

        // only queues EA's interaction on the Sim in the slot; everything is asked again first
        static void OsPairPush(Sim s, Lot lot, Dictionary<Sim, bool> carriers)
        {
            OsAnswer a = OsAsk(s, lot, carriers);
            if (a.Act != OtherSimsCore.kPush) return;
            OsPair p = OsPairOf(s, s.Parent as Sim, a.Type);
            p.Pushed = OsMinutes(); p.Over = false;   // noted first: a push that throws is not tried again at once either
            sOsLeaving[lot.LotId] = OsNow();
            bool ok = false; string no = "refused";
            try
            {
                RidingPosture rides = s.Posture as RidingPosture;
                // EA 1.69 S:1383626 and S:2733134: both take the posture's standing transition; the child's one queues PutDownChild on the carrier
                ok = rides != null ? rides.PushRiderToDismount() : s.InteractionQueue.AddNext(s.Posture.GetStandingTransition());
            }
            catch (Exception x) { no = "threw " + x.GetType().Name; }
            if (!ok) { p.Over = true; p.Pushed -= Instantiator.kCloudedOtherSimsLeaveMin; }
            OsLog(s, lot, a.Type, ok ? "push" : "failed", ok ? "started" : no, true);
        }

        static void OsPollPairs()
        {
            double now = OsMinutes();
            for (int i = sOsPairs.Count - 1; i >= 0; i--)
            {
                OsPair p = sOsPairs[i];
                bool together = OsTogether(p);
                if (p.Pushed >= 0 && !p.Over)
                {
                    int r = OtherSimsCore.Exit(false, together, now - p.Pushed, Instantiator.kCloudedOtherSimsLeaveMin);
                    if (r != OtherSimsCore.kExitTimeout && p.L != null) sOsLeaving[p.L.LotId] = OsNow();   // the lot stays for the round they part in and the next
                    if (r != OtherSimsCore.kExitWait)
                    {
                        p.Over = true;
                        OsLog(p.S, p.L, p.Type, r == OtherSimsCore.kExitLeft ? "apart" : "failed", r == OtherSimsCore.kExitLeft ? "each is asked again" : "timeout, still together, the lot stays loaded", true);
                    }
                }
                if (!together) sOsPairs.RemoveAt(i);
                else if (p.S.LotCurrent != p.L) { p.L = p.S.LotCurrent; p.T0 = now; }   // another lot: the time together starts again, the last push still counts
            }
        }
    }
}
