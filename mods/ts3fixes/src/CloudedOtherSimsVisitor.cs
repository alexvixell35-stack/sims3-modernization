// Clouded lots, package FV: the homeless service visitor (EA FakeMetaAutonomy). EA sends him only to lots the clouding pass would leave
// alone, and one who holds a far unseen lot ends his visit by EA's own Situation.Exit. Handoff: docs/handoff/clouded-homeless-visit-1228.md.
// Nothing here sleeps: both hooks return before EA makes a body, and Exit runs in EA's OneShotFunction, never under a frame of ours.
using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        static bool sOsFvNeeds, sOsFvFind;   // the two lot filters went in
        static readonly Dictionary<ServiceSituation, bool> sOsFvAsked = new Dictionary<ServiceSituation, bool>();   // visits whose exit was started
        static double sOsFvLast = -1;        // sim-minute of the last early exit
        static long sOsFvTick; static int sOsFvTries;

        // the join: next to ApplyFakeMetaSeen in Fixes.cs
        static void ApplyOsFv()
        {
            Type t = typeof(Service).Assembly.GetType("Sims3.Gameplay.Services.FakeMetaAutonomy");   // internal class
            if (t == null) { AppliedLog().Add("other-sims visitor: not found: FakeMetaAutonomy"); return; }
            sOsFvNeeds = Patch(t, "NeedsAssignment", new Type[] { typeof(Lot) }, typeof(OsFvNeedsHook), "NeedsHook", "NeedsOrig");
            sOsFvFind = Patch(typeof(Service), "FindLotForServiceNPCToDisappearInto", new Type[] { typeof(Lot) }, typeof(OsFvFindHook), "FindHook", "FindOrig");
        }

        // the join: OsReset (world load and unload)
        static void OsFvReset() { sOsFvAsked.Clear(); sOsFvLast = -1; sOsFvTick = 0; sOsFvTries = 0; }

        // anchors and camera read once per question; an unknown family position counts as near
        sealed class OsFvView
        {
            readonly List<Vector3> mAnchors = RtAnchors();
            readonly Vector3 mCam = CameraController.GetTarget(), mEye = CameraController.GetPosition();
            public bool Allowed(Lot lot)
            {
                bool far = false;
                if (mAnchors != null)
                {
                    float d = float.MaxValue;
                    foreach (Vector3 a in mAnchors) d = Math.Min(d, CldDist(a, lot));
                    far = RecloudTriggerCore.Far(d, CldDist(mCam, lot), CldDist(mEye, lot), RtOutM(), RtCamM());
                }
                return OtherSimsVisitorCore.LotAllowed(TgState(lot) == TpGateCore.kLoaded, far, !RtSeen(lot), !FarLotExempt(lot));
            }
        }

        // EA's body is "return true"
        public class OsFvNeedsHook
        {
            public bool NeedsHook(Lot lot)
            {
                try { return OsFvNeeds((Service)(object)this, lot); }
                catch (Exception x) { DiagLine("other-sims: visitor lot filter threw " + x.GetType().Name); return true; }
            }
            public bool NeedsOrig(Lot lot) { return false; }   // receives EA's body; never called
        }

        // a refused pick is drawn again by EA itself: AssignAnother makes CheckForAssignment call FindAssignment once more, and that only
        // while a lot EA may pick is allowed. EA's draw is even, so every allowed lot keeps the same chance as the others.
        static bool OsFvNeeds(Service svc, Lot lot)
        {
            if (!Instantiator.kCloudedOtherSims || OsFvHeld()) return true;
            OsFvView v = new OsFvView();
            if (v.Allowed(lot)) return true;
            long now = SimClock.CurrentTicks;
            if (now != sOsFvTick) { sOsFvTick = now; sOsFvTries = 0; }
            bool any = sOsFvTries > 0;   // found by the first refusal of this turn
            if (!any) foreach (Lot l in LotManager.AllLots) if (l != null && FmsEaLot(l) && v.Allowed(l)) { any = true; break; }
            if (OtherSimsVisitorCore.DrawAgain(any, sOsFvTries)) { sOsFvTries++; svc.AssignAnother = true; }
            return false;
        }

        // EA's six tests in EA's order, then the filter. For the visitor, the newspaper and the mail carrier; null: they exit where they are
        public class OsFvFindHook
        {
            public static Lot FindHook(Lot current)
            {
                if (!Instantiator.kCloudedOtherSims || OsFvHeld()) return FindOrig(current);
                OsFvView v = null;
                try { v = new OsFvView(); }
                catch (Exception x) { DiagLine("other-sims: visitor leave filter threw " + x.GetType().Name); }
                List<Lot> list = new List<Lot>();
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == current || lot.IsWorldLot || !lot.IsResidentialLot || lot.IsNeighborOfPlayer() || lot.IsActive || lot.IsPlayerHomeLot) continue;
                    if (v == null || OsFvAllowed(v, lot)) list.Add(lot);
                }
                return list.Count == 0 ? null : RandomUtil.GetRandomObjectFromList(list);
            }
            public static Lot FindOrig(Lot current) { return null; }   // receives EA's body
        }
        // a held visitor kind keeps EA's own two lot tests
        static bool OsFvHeld() { return OtherSimsCore.HeldBy(OtherSimsCore.kService, "FakeMetaAutonomy", Instantiator.kCloudedOtherSimsHold) != null; }
        static bool OsFvAllowed(OsFvView v, Lot lot) { try { return v.Allowed(lot); } catch (Exception) { return true; } }

        // the join: OsServiceAsk and OsServiceLeave send a Sim of this situation here
        internal static bool OsFvIs(ServiceSituation ss) { return ss != null && ss.GetType() == typeof(FakeMetaAutonomySituation); }

        internal static OsAnswer OsFvAsk(Sim s, Lot lot)
        {
            string why = OsFvHold(s);
            if (why != null) return OsHold(OtherSimsCore.kService, "visitor: " + why);
            OsAnswer a = new OsAnswer(); a.Type = OtherSimsCore.kService; a.Act = OtherSimsCore.kLeave; a.Why = "visitor: Exit"; return a;
        }

        static string OsFvHold(Sim s)
        {
            string why;
            if (CqHousehold(s, out why)) return "household:" + why;
            ServiceSituation ss = ServiceSituation.FindServiceSituationInvolving(s);
            if (!OsFvIs(ss) || ss.Worker != s) return "not a visitor";
            SimDescription d = s.SimDescription;
            // EA's Service.OnAssignmentFinished queues DestroyMyself for these only
            bool removes = d.Household != null && d.Household == Household.NpcHousehold && d.DeathStyle == SimDescription.DeathType.None;
            return OtherSimsVisitorCore.ExitHold(false, !TownieUnseen(s, null), s.Parent != null, sOsFvNeeds && sOsFvFind, removes,
                sOsFvAsked.ContainsKey(ss), sOsFvLast < 0 ? -1 : SimClock.ElapsedTime(TimeUnit.Minutes) - sOsFvLast);
        }

        // asked again right before the act. One start per visit: Exit has no guard against a second run
        internal static bool OsFvLeave(Sim s, Lot lot)
        {
            if (OsFvHold(s) != null) return false;
            ServiceSituation ss = ServiceSituation.FindServiceSituationInvolving(s);
            if (sOsFvAsked.Count >= 64) foreach (ServiceSituation o in new List<ServiceSituation>(sOsFvAsked.Keys)) if (o.SituationExited) sOsFvAsked.Remove(o);
            sOsFvAsked[ss] = true;
            sOsFvLast = SimClock.ElapsedTime(TimeUnit.Minutes);
            Simulator.AddObject(new OneShotFunction(new Function(ss.Exit)));   // EA types only: a save that catches it names nothing of ours
            return true;
        }
    }
}
