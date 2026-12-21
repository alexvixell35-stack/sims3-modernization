using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // repairdone (tuning kRepairDone, ON by default: restores EA's intended behavior; docs/2500). EA bug fix.
    //
    // [verified, decompiled RepairmanSituation.Fixing / Lot.FindBrokenObject] Every Repairman.CheckTime minutes the repairman's
    // Fixing state asks Lot.FindBrokenObject() and moves to HangAroundBeforeLeaving only when it returns null; otherwise he
    // stays until TimeUp (Repairman.MaxFixingTime, 4 h). FindBrokenObject returns any broken object on the lot. It does not
    // ask what EA itself asks when the repairman picks a repair: RepairableComponent.CanBeRepairedByHandyman() (false for
    // furniture a pet scratched, umbrellas, the cheap stereo, PvZ plants; CallHandyMan.Test and ResortManager use it), the
    // repair interactions' IsServiceableBySim, and whether he can get to it at all (CommonDoor.CanServiceIgnoreLock leaves
    // out the repairman, so a locked room stays locked for him). One such object keeps him on the lot for the whole 4 h.
    // Fix: when EA's check finds something broken, look again with EA's own filters. If no broken object passes them, go to
    // EA's HangAroundBeforeLeaving, as EA does when nothing is broken. A route probe is made only when a door on the lot
    // refuses him. A shorted-out SimBot still counts (EA's RepairFrankenstein). Lot.FindBrokenObject itself is unchanged
    // (social tests use it). Only the repairman's own leave timing changes; no player order is touched.
    //
    // Counters: [13180] ended early (nothing he can fix left), at that moment the broken objects passed over because
    // [13181] EA says not for the handyman, [13182] not serviceable by him or not in the world, [13183] no route (a door
    // refuses him); [13184] errors; [14010] would (nothing he can fix left, runtime switch off: EA keeps him).
    // Check: RepairDoneChecks.cs.
    public static partial class Fixes
    {
        const int kRpdDone = 13180, kRpdNotHandy = 13181, kRpdNotServ = 13182, kRpdLocked = 13183, kRpdErrors = 13184, kRpdWould = 14010;

        static void ApplyRepairDone()
        {
            if (!ShortcutOn("repairdone")) return;
            Patch(typeof(RepairmanSituation.Fixing), "CheckIfEverythingRepaired", null, typeof(RpdHook), "CheckHook", "CheckOrig");
        }

        // Pure (also used by the check): leave Fixing now? Only when EA still sees something broken and none of it is his.
        internal static bool RpdDone(bool eaFoundBroken, int fixable, bool on)
        {
            return on && eaFoundBroken && fixable == 0;
        }

        // Pure: why a broken object does not keep him. 0 = he can fix it, 1 = not for the handyman, 2 = not serviceable by
        // him or not in the world, 3 = no route.
        internal static int RpdWhy(bool inWorld, bool handyman, bool serviceable, bool routable)
        {
            if (!inWorld) return 2;
            if (!handyman) return 1;
            if (!serviceable) return 2;
            return routable ? 0 : 3;
        }

        // Does any door on the lot refuse him (EA's CommonDoor.IsAllowedThrough)? Only then is a route probe worth making.
        static bool RpdAnyLock(Lot lot, Sim w)
        {
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
                if (d != null && !d.IsAllowedThrough(w)) return true;
            return false;
        }

        // Can he get near it? EA's own 0.5-3 m ring of ScenarioSituation.RouteToSim, limited to the object's room.
        static bool RpdRoutable(Sim w, GameObject o)
        {
            Lot l = o.LotCurrent;
            Route r = w.CreateRoute();
            return r.PlanToPointRadialRange(o, o.Position, 0.5f, 3f, RouteDistancePreference.PreferNearestToRouteDestination,
                RouteOrientationPreference.TowardsObject, l != null ? l.LotId : 0uL, new int[] { o.RoomId }).Succeeded();
        }

        // The broken objects on the lot as EA's FindBrokenObject walks them, kept only when he could fix one. Returns the
        // number he can fix (stops at the first); why[1..3] count the others.
        internal static int RpdFixable(Lot lot, Sim w, int[] why)
        {
            Lot home = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
            int locks = -1;
            foreach (GameObject o in lot.GetObjects<GameObject>())
            {
                if (o == null) continue;
                Sim s = o as Sim;
                if (s != null)
                {
                    if (s.SimDescription != null && s.SimDescription.IsFrankenstein && s.BuffManager != null && s.BuffManager.HasElement(BuffNames.ShortOut)) return 1;
                    continue;
                }
                if (!o.IsRepairable) continue;
                RepairableComponent rc = o.Repairable;
                if (rc == null || !rc.Broken) continue;
                if (home == lot && (o.IsInPublicResidentialRoom || o.IsInHiddenResidentialRoom)) continue;  // EA skips these too
                bool inWorld = o.InWorld, handy = inWorld && rc.CanBeRepairedByHandyman(), serv = handy && o.IsServiceableBySim(w);
                bool route = true;
                if (serv)
                {
                    if (locks < 0) locks = RpdAnyLock(lot, w) ? 1 : 0;
                    if (locks == 1) route = RpdRoutable(w, o);
                }
                int k = RpdWhy(inWorld, handy, serv, route);
                if (k == 0) return 1;
                if (why != null) why[k]++;
            }
            return 0;
        }

        public class RpdHook
        {
            public void CheckHook()
            {
                CheckOrig();
                int[] c = PatchCounters();
                try
                {
                    RepairmanSituation.Fixing f = (RepairmanSituation.Fixing)(object)this;
                    RepairmanSituation p = f.Parent;
                    if (p == null || p.SituationExited || p.Child != f) return;  // EA found nothing broken and moved on
                    Sim w = p.Worker;
                    Lot lot = p.Lot;
                    if (w == null || lot == null) return;
                    int[] why = new int[4];
                    if (!RpdDone(true, RpdFixable(lot, w, why), true)) return;
                    // Read-only detection, same cost on and off (every Repairman.CheckTime minutes per repairman; a route probe
                    // only when a door refuses him). Switch flipped off after load: EA keeps him until TimeUp.
                    if (!ShortcutOn("repairdone")) { c[kRpdWould]++; return; }
                    c[kRpdDone]++;
                    c[kRpdNotHandy] += why[1];
                    c[kRpdNotServ] += why[2];
                    c[kRpdLocked] += why[3];
                    p.SetState(new RepairmanSituation.HangAroundBeforeLeaving(p));
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRpdErrors]++; }
            }
            public void CheckOrig() { } // the original
        }
    }
}
