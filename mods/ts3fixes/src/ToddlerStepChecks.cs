using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of ToddlerStep.cs (docs/12712). "make" puts test Sims on the home lot, "force" a moment later does everything in one step, "clean" takes them away.
    // toddlerstep. Real: Sim.RunIdleLogic and GetSelfPickedUp.Run. Forced: the places, at the ends of stairs, and that the toddlers have nothing to do.
    // farwalk. Real: Lot.PlanToLotEx with the real way planned. Forced: EA's draw ("no car") and the running order.
    // "stairs" (toddlerstep, both arms the same): SnrAfterPlan of StairNear.cs with the two failed answers.
    public static partial class Fixes
    {
        delegate void TdpVoid();
        delegate bool TdpRun();
        static readonly List<Sim> sTdpSims = new List<Sim>();
        static readonly Vector3[] sTdpSpots = new Vector3[2];  // where "make" put the two toddlers
        static readonly FieldInfo sTdpTimer = typeof(Sim).GetField("mIdleLogicTimer", kInstAll);
        static string sTdpMade = "";

        static Sim TdpSim(CASAgeGenderFlags age, Household home, Vector3 at)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            home.Add(d);
            Sim s = d.Instantiate(at);
            if (s == null) return null;
            sTdpSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static string TdpClean()
        {
            int bad = 0;
            foreach (Sim s in sTdpSims)
                try
                {
                    SimDescription d = s.SimDescription;
                    if (!s.HasBeenDestroyed) { TdpForget(s); s.Destroy(); }
                    if (d != null) d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sTdpSims.Clear();
            sTdpMade = "";
            return "test Sims taken away, failed " + bad;
        }

        // Every request about this toddler out of the queues on his lot.
        static void TdpForget(Sim tot)
        {
            if (tot.LotCurrent == null) return;
            foreach (Sim s in new List<Sim>(tot.LotCurrent.GetSims()))
                foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList))
                    if (i is PostureTransitionProxyInteraction && i.Target == tot) s.InteractionQueue.RemoveInteractionByRef(i);
        }

        static void TdpEmpty(Sim s)
        {
            foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList)) s.InteractionQueue.RemoveInteractionByRef(i);
        }

        // No order, no request about him, and EA's own idle alarm (5 Sim minutes) off, so it cannot run before the check does.
        static void TdpStill(Sim s)
        {
            TdpForget(s);
            TdpEmpty(s);
            s.RemoveAlarm((AlarmHandle)sTdpTimer.GetValue(s));
            sTdpTimer.SetValue(s, AlarmHandle.kInvalidHandle);
        }

        // Still, and back at his place. Answers how far he had gone.
        static float TdpBack(int i)
        {
            Sim s = sTdpSims[i];
            TdpStill(s);
            float gone = (s.Position - sTdpSpots[i]).Length();
            if (gone > 0.01f) s.SetPosition(sTdpSpots[i]);
            return gone;
        }

        // EA's own question in RunIdleLogic.
        static bool TdpBad(Sim s)
        {
            RouteIsOkToIdleFlags f = Route.IsOkToIdleAtCurrentLocation(s.ObjectId, new ulong[] { s.ObjectId.Value }, Sim.kPortalIntersectRadius, s.SimDescription.AgeGenderSpecies);
            return f != RouteIsOkToIdleFlags.Ok && f != RouteIsOkToIdleFlags.InRoad;
        }

        static string TdpAt(Sim s) { return "level " + s.Level + ", bad spot " + TdpBad(s); }

        static string TdpMake(Sim me)
        {
            TdpClean();
            if (!me.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human, 2, true)) return "no room for two toddlers in the family; verdict: SETUP";
            List<Vector3> ends = new List<Vector3>();
            SnrLaneEnds(me.LotHome, CASAgeGenderFlags.Adult | CASAgeGenderFlags.Human, ends, new List<GameObject>());
            Vector3 up = Vector3.Empty, down = Vector3.Empty;
            bool hasUp = false, hasDown = false;
            foreach (Vector3 p in ends)
            {
                int l = TdpLevel(p + new Vector3(0f, 0.3f, 0f));
                if (l == 0 && !hasDown) { down = p; hasDown = true; }
                else if (l != 0 && !hasUp) { up = p; hasUp = true; }
            }
            if (!hasUp || !hasDown) return "stairs ends " + ends.Count + ", one on another level " + hasUp + ", one on the ground floor " + hasDown + "; verdict: SETUP";
            Sim a = TdpSim(CASAgeGenderFlags.Toddler, me.Household, up), b = TdpSim(CASAgeGenderFlags.Toddler, me.Household, down), grown = TdpSim(CASAgeGenderFlags.Adult, Household.NpcHousehold, me.Position);
            if (a == null || b == null || grown == null) return "a test Sim could not be made; verdict: SETUP";
            sTdpSpots[0] = up;
            sTdpSpots[1] = down;
            TdpBack(0);
            TdpBack(1);
            sTdpMade = "toddlers";
            return "two toddlers and a grown Sim made, ready True";
        }

        // What EA's idle step makes him do.
        static string TdpIdle(Sim tot)
        {
            TdpEmpty(tot);
            ((TdpVoid)Bind(typeof(TdpVoid), tot, typeof(Sim).GetMethod("RunIdleLogic", kInstAll)))();
            InteractionInstance i = tot.InteractionQueue.GetHeadInteraction();
            return i == null ? "nothing" : i is Terrain.RouteAway ? "step aside" : i is GetSelfPickedUp ? "ask to be carried" : i.GetType().Name;
        }

        static string TdpForce(Sim me)
        {
            Sim a = sTdpSims[0], b = sTdpSims[1];
            if (a.HasBeenDestroyed || b.HasBeenDestroyed) return "a toddler is gone; verdict: SETUP";
            float ga = TdpBack(0), gb = TdpBack(1);
            int left = a.InteractionQueue.Count + b.InteractionQueue.Count, asked = TdpWaiting(a) + TdpWaiting(b);
            string at = "toddler upstairs or below: " + TdpAt(a) + "; toddler on the ground floor: " + TdpAt(b) + "; point 0,0,0 is level " + TdpLevel(Vector3.Empty);
            if (a.Level == 0 || b.Level != 0 || !TdpBad(a) || !TdpBad(b) || !a.Posture.PerformIdleLogic || !b.Posture.PerformIdleLogic || left + asked != 0)
                return at + "; standing " + a.Posture.PerformIdleLogic + " " + b.Posture.PerformIdleLogic + "; put back from " + ga.ToString("0.0") + " m and " + gb.ToString("0.0")
                    + " m; orders left " + left + ", requests left " + asked + "; verdict: SETUP";
            string high = TdpIdle(a), low = TdpIdle(b);
            TdpEmpty(b);
            bool other = a.SimRoutingComponent.CreateRouteAway(1f, 3f, false, new InteractionPriority(InteractionPriorityLevel.Zero), true, true, true, RouteDistancePreference.PreferNearestToRouteOrigin).Test();

            TdpEmpty(a);
            TdpForget(a);
            int none = TdpWaiting(a), one, two;
            try
            {
                GetSelfPickedUp ask = GetSelfPickedUp.Singleton.CreateInstance(a, a, new InteractionPriority(InteractionPriorityLevel.Zero), true, true) as GetSelfPickedUp;
                if (!a.InteractionQueue.Add(ask)) return at + "; his request was refused; verdict: SETUP";
                TdpRun run = (TdpRun)Bind(typeof(TdpRun), ask, typeof(GetSelfPickedUp).GetMethod("Run", kInstAll));
                run();
                one = TdpWaiting(a);
                run();
                two = TdpWaiting(a);
            }
            finally
            {
                TdpStill(a);
                TdpStill(b);
                a.ClearExitReasons();
            }
            string line = at + "; EA's idle step: there " + high + ", on the ground floor " + low + "; order of CreateRouteAway allowed there " + other + "; requests waiting: " + none + ", asked once " + one + ", twice " + two;
            bool broken = high == "ask to be carried" && !other && two == 2, done = high == "step aside" && other && two == 1;
            return line + "; verdict: " + (low != "step aside" || none != 0 || one != 1 ? "WRONG" : broken ? "BROKEN" : done ? "FIXED" : "WRONG");
        }

        // StairNear.cs: "no destination" is not searched again, "no path" still is.
        static string TdpStairs(Sim me)
        {
            int[] c = PatchCounters();
            if (!ShortcutOn("stairadj")) return "stairadj is off; verdict: SETUP";
            CASAgeGenderFlags ags = me.SimDescription.AgeGenderSpecies;
            int near = 0;
            foreach (GameObject o in new List<GameObject>(me.LotHome.GetObjects<GameObject>()))
            {
                GameObject st;
                if (!BuObjOk(o) || o is Lot || o is Terrain) continue;
                List<Vector3> at = new List<Vector3>();
                at.Add(o.Position);
                if (SnrEndsNear(me.LotHome, ags, at, StairNearCore.kReach + StairNearCore.kRingExtra, out st) == 0) continue;
                if (++near > 12) break;
                int[] first = TdpAgain(me, o, RoutePlanResultType.FailedBecauseNoDestinationSpecified), second = TdpAgain(me, o, RoutePlanResultType.FailedBecauseNoPathToDestination);
                if (first == null || second == null || first[0] == 0 || second[0] == 0) continue;  // a locked room, or the route has no object
                bool right = first[1] == 0 && first[2] == 1 && second[1] == 1 && second[2] == 0;
                return o.GetType().Name + " by the stairs: no destination: searched again " + first[1] + ", left out " + first[2] + "; no path: searched again " + second[1] + ", left out " + second[2] + "; right " + right;
            }
            return "objects by stairs tried " + near + ", none was a case; verdict: SETUP";
        }

        static int[] TdpAgain(Sim me, GameObject o, RoutePlanResultType answer)
        {
            Route r = me.CreateRoute();
            r.PlanToSlot(o, Slot.RoutingSlot_0);
            if (!ReferenceEquals(r.DestObj, o)) return null;
            ScriptCore.Route real = (ScriptCore.Route)(object)r;
            sBuRecs.Remove(real.Handle);  // so the object's own place counts, as for a plan to a ring
            RoutePlanResult failed = default(RoutePlanResult);
            failed.mType = answer;
            int[] c = PatchCounters();
            int cases = c[kSnrAdjCases], tried = c[kSnrAdjTried], saved = c[kSnrSaved];
            SnrAfterPlan(real, 0, failed);
            return new int[] { c[kSnrAdjCases] - cases, c[kSnrAdjTried] - tried, c[kSnrSaved] - saved };
        }

        // ---- farwalk ----
        static readonly FieldInfo sFwyActive = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kInstAll), sFwyList = typeof(InteractionQueue).GetField("mInteractionList", kInstAll);

        // The plan EA makes after the draw said "no car". car: may he drive now; legs: parts of the planned way by car (-1 = no way).
        static void FwyAsk(Sim s, Lot lot, bool alone, out bool car, out int legs)
        {
            InteractionInstance trip = VisitCommunityLot.Singleton.CreateInstance(lot, s, new InteractionPriority(alone ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), alone, true);
            List<InteractionInstance> list = (List<InteractionInstance>)sFwyList.GetValue(s.InteractionQueue);
            object was = sFwyActive.GetValue(s.InteractionQueue);
            list.Insert(0, trip);
            try
            {
                sFwyActive.SetValue(s.InteractionQueue, true);
                Route r = s.CreateRoute();
                r.SetOption(Route.RouteOption.EnablePlanningAsCar, false);
                r.SetRouteMetaType(Route.RouteMetaType.GoCommunityLot);
                bool ok = lot.PlanToLotEx(r).Succeeded();
                car = r.GetOption(Route.RouteOption.EnablePlanningAsCar);
                legs = ok ? 0 : -1;
                for (uint i = 0; ok && i < r.GetNumPaths(); i++) if (r.GetPathData(i).PathType == PathType.VehiclePath) legs++;
            }
            finally
            {
                list.Remove(trip);
                sFwyActive.SetValue(s.InteractionQueue, was);
            }
        }

        static string FwyMake(Sim me)
        {
            TdpClean();
            Sim a = TdpSim(CASAgeGenderFlags.Adult, Household.NpcHousehold, me.Position), b = TdpSim(CASAgeGenderFlags.Child, Household.NpcHousehold, me.Position);
            if (a == null || b == null) return "a test Sim could not be made; verdict: SETUP";
            sTdpMade = "walkers";
            return "a grown townsperson and a child made, ready True";
        }

        static string FwyForce(Sim me)
        {
            Sim a = sTdpSims[0], b = sTdpSims[1];
            if (a.HasBeenDestroyed || b.HasBeenDestroyed || IsPlayerSim(a) || IsPlayerSim(b)) return "a test Sim is gone or counts as played; verdict: SETUP";
            Lot far = null;
            float best = float.MaxValue;
            int tries = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || l.IsDivingLot || l.IsHouseboatLot()) continue;
                float d = FwyDistance(a, l);
                if (d > 300f && d < best) { tries++; best = d; far = l; }
            }
            if (far == null) return "no community lot farther than 300 m; verdict: SETUP";
            bool grown, child, order, mine, close;
            int gl, cl, ol, ml, nl;
            FwyAsk(a, far, true, out grown, out gl);
            FwyAsk(b, far, true, out child, out cl);
            FwyAsk(a, far, false, out order, out ol);
            FwyAsk(me, far, true, out mine, out ml);
            FwyAsk(a, me.LotHome, true, out close, out nl);
            string line = "community lot " + best.ToString("0") + " m away, no car by the draw: grown townsperson may drive " + grown + ", parts by car " + gl + "; child " + child + ", " + cl
                + "; controls: ordered " + order + ", your own Sim " + mine + ", lot " + FwyDistance(a, me.LotHome).ToString("0") + " m away " + close;
            if (gl < 0 || cl < 0) return line + "; no way to that lot; verdict: SETUP";
            bool well = !order && !mine && !close && ol <= 0 && ml <= 0;
            return line + "; verdict: " + (!well ? "WRONG" : !grown && !child && gl == 0 && cl == 0 ? "BROKEN" : grown && child && gl > 0 && cl > 0 ? "FIXED" : "WRONG");
        }

        static object TdpCheck(string sw, string what, int slot, string made)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (me != null && me.Household != null && (me.LotHome == null || me.LotCurrent != me.LotHome || !me.SimDescription.TeenOrAbove))
                    foreach (Sim s in me.Household.Sims) if (s.IsHuman && s.SimDescription.TeenOrAbove && s.LotHome != null && s.LotCurrent == s.LotHome) { me = s; break; }
                string live = CkLive(sw);
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += TdpClean();
                else if (live.Length != 0) line += "the hook is not in place: " + live + "; verdict: SETUP";
                else if (me == null || me.LotHome == null || me.LotCurrent != me.LotHome || !me.SimDescription.TeenOrAbove) line += "no family Sim, teen or older, at home; verdict: SETUP";
                else if (what == "stairs" && slot == kTdp) line += TdpStairs(me);
                else if (what == "make")
                {
                    for (int i = 0; i < 5; i++) c[slot + i] = 0;
                    line += slot == kTdp ? TdpMake(me) : FwyMake(me);
                }
                else if (what != "force") line += "unknown word; verdict: SETUP";
                else if (sTdpMade != made) line += "\"make\" comes first; verdict: SETUP";
                else line += slot == kTdp ? TdpForce(me) : FwyForce(me);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        public static object ToddlerStepCheck(string what) { return TdpCheck("toddlerstep", what, kTdp, "toddlers"); }
        public static object TodFarWalkCheck(string what) { return TdpCheck("farwalk", what, kFwy, "walkers"); }
    }
}
