using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // Harness check of PetStand.cs (docs/12775). make: an own dog, one of the played family (the tuning refuses strangers), on the home lot. force: the dog gets the
    // order of the 12-hour stand, ReactNeutralPet with level High, autonomous, at an own chair some metres away, and walks there; once it has gone half a metre the engine's part of the walk is taken away without the "stopped" event, so the walk sleeps on in the
    // Sim's list, as at the steps. Then only the clock runs: the fix's own 5-minute pass must find it. Real: the order, the walk, the sleep, the pass and the end.
    // Forced: that the event never comes. Everything that is kept over a sleep lies in the static fields.
    public static partial class Fixes
    {
        static SimDescription sPsdtDog;
        static GameObject sPsdtChair;
        static InteractionInstance sPsdtOrder;
        static float sPsdtCutAt;
        static FollowRouteAction sPsdtWalk;
        static string sPsdtSaid = "", sPsdtAsked = "", sPsdtEnd = "", sPsdtTries = "";
        static bool sPsdtBusy, sPsdtTask;   // sPsdtTask: a walk in a task of its own is not over

        public static object PetStandEndCheck(string what)
        {
            bool on = ShortcutOn("petstandend");
            string head = "petstandend " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            int[] c = PatchCounters();
            if (what == "result")
            {
                string sum = head + "would " + kPsd + "=" + c[kPsd] + ", done " + (kPsd + 1) + "=" + c[kPsd + 1] + ", errors " + (kPsd + 2) + "=" + c[kPsd + 2] + "; woken without an answer " + c[kPsd + 3]
                    + ", other waits " + c[kPsd + 4] + ", player's orders left " + c[kPsd + 5] + ", orders cancelled " + c[kPsd + 6];
                DiagLine(sum);
                return sum;
            }
            if (sPsdtBusy) return head + "running";
            if (sPsdtSaid.Length > 0 && sPsdtAsked == key) return head + sPsdtSaid;
            if (what != "make" && what != "force" && what != "clean") return head + "make, force, clean or result";
            sPsdtBusy = true;
            Simulator.AddObject(new LoopTask(delegate { PsdtRun(what, key, head, on); }));
            return head + "running";
        }

        static void PsdtRun(string what, string key, string head, bool on)
        {
            string r = "stopped";
            try { r = what == "make" ? PsdtMake() : what == "force" ? PsdtForce(on) : PsdtClean(); }
            catch (ResetException) { throw; }
            catch (Exception e) { r = "failed: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sPsdtSaid = r; sPsdtAsked = key; sPsdtBusy = false; }
            DiagLine(head + r);
        }

        static float PsdtNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }
        static Sim PsdtSim() { return sPsdtDog == null ? null : sPsdtDog.CreatedSim; }
        static bool PsdtAsleep() { return sPsdtWalk != null && PsdThread(sPsdtWalk) != ObjectGuid.InvalidObjectGuid; }

        static string PsdtMake()
        {
            string old = PsdtClean();
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old + "; ready False";
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; ready False";
            if (sPsdList == null || sPsdSleeper == null) return "a field of the game was not found; ready False";
            if (Sim.ActiveActor == null || Sim.ActiveActor.LotHome == null) return "no played family with a home; ready False";
            sPsdtDog = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog);
            if (sPsdtDog == null) return "no dog made; ready False";
            sPsdtDog.FirstName = "Pia";
            sPsdtDog.LastName = "Psdstand";
            Sim.ActiveActor.Household.Add(sPsdtDog);
            Sim s = sPsdtDog.Instantiate(Sim.ActiveActor.LotHome.EntryPoint());
            if (s == null) return "no dog placed; ready False";
            s.Autonomy.IncrementAutonomyDisabled();
            return "an own dog, one of the played family " + (s.LotHome == Sim.ActiveActor.LotHome) + ", stands at the entry of the home lot; ready " + (s.LotHome == Sim.ActiveActor.LotHome);
        }

        // An own chair on the home lot, 7 to 11 m from the dog, with a way to it. "" or what is missing.
        static string PsdtPlaceChair()
        {
            Sim s = PsdtSim();
            if (sPsdtChair == null || sPsdtChair.HasBeenDestroyed) sPsdtChair = GlobalFunctions.CreateObjectOutOfWorld("ChairDiningPatioPlastic") as GameObject;
            if (sPsdtChair == null) return "no chair made";
            int found = 0, home = 0;
            Vector3 mid = s.LotHome.GetCenterPosition();
            double to = Math.Atan2(mid.z - s.Position.z, mid.x - s.Position.x);
            for (int i = 0; i < 24; i++)
            {
                double a = to + (i % 12 + 1) / 2 * 0.52 * (i % 2 == 0 ? 1 : -1);
                float far = i < 12 ? 8f : 10f;
                Vector3 near = s.Position + new Vector3((float)Math.Cos(a) * far, 0f, (float)Math.Sin(a) * far), at, facing;
                near.y = World.GetTerrainHeight(near.x, near.z);
                if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near), out at, out facing) || !World.IsPositionOutside(at)) continue;
                float d = (at - s.Position).Length();
                if (d < 7f || d > 11.5f) continue;
                found++;
                if (LotManager.GetLotAtPoint(at) != s.LotHome) continue;
                home++;
                Route way = s.CreateRoute();
                way.PlanToPointRadialRange(at, 2f, 4f);
                if (!way.PlanResult.Succeeded()) continue;
                sPsdtChair.SetPosition(at);
                sPsdtChair.AddToWorld();
                return "";
            }
            return "no place for the chair: " + found + " free, " + home + " on the home lot, none with a way";
        }

        static InteractionInstance PsdtInstance(InteractionPriorityLevel level, bool autonomous)
        {
            return PetReactions.ReactNeutralPet.Singleton.CreateInstance(sPsdtChair, PsdtSim(), new InteractionPriority(level), autonomous, true);
        }

        static bool PsdtQueued() { Sim s = PsdtSim(); return s != null && sPsdtOrder != null && s.InteractionQueue.HasInteraction(sPsdtOrder); }

        // The rule itself: whose order is it?
        static string PsdtRule(out bool right)
        {
            Sim s = PsdtSim();
            bool game = PsdOrdered(s, PsdtInstance(InteractionPriorityLevel.High, true)), lay = PsdOrdered(s, PsdtInstance(InteractionPriorityLevel.UserDirected, true)),
                player = PsdOrdered(s, PsdtInstance(InteractionPriorityLevel.UserDirected, false)), none = PsdOrdered(s, null);
            right = !game && !lay && player && !none;
            return "taken for the player's: High autonomous " + game + ", UserDirected autonomous " + lay + ", UserDirected by hand " + player + ", no order " + none;
        }

        // One walk of 4 to 12 m in a task of its own; sPsdtEnd says how it ended.
        static void PsdtWalkTask()
        {
            string end = "broken off";
            try { end = PsdtWalkOnce(); }
            catch (ResetException) { end = "reset"; throw; }
            catch (Exception e) { end = "exception " + e.GetType().Name; }
            finally { sPsdtEnd = end; sPsdtTask = false; }
        }

        static string PsdtWalkOnce()
        {
            Sim s = PsdtSim();
            s.ClearExitReasons();   // as EA does before every order
            Route r = s.CreateRoute();
            r.ExecutionFromNonSimTaskIsSafe = true;
            RadialRangeDestination d = new RadialRangeDestination();
            d.mCenterPoint = s.Position; d.mfMinRadius = 4f; d.mfMaxRadius = 12f; d.mfPreferredRadius = 7f;
            r.AddDestination(d);
            r.Plan();
            return r.PlanResult.Succeeded() ? "DoRoute said " + s.RoutingComponent.DoRoute(r) : "no way: " + r.PlanResult.mType;
        }

        static void PsdtStartWalk()
        {
            sPsdtEnd = ""; sPsdtWalk = null; sPsdtTask = true;
            Simulator.AddObject(new LoopTask(PsdtWalkTask));
        }

        // True once the walk of the order sleeps in the list and the dog has gone half a metre.
        static bool PsdtUnderWay(Vector3 from)
        {
            Sim s = PsdtSim();
            sPsdtWalk = s == null ? null : PsdSleeping(s);
            return sPsdtWalk != null && s.InteractionQueue.GetHeadInteraction() == sPsdtOrder && sPsdtWalk.RouteKillType == FollowRouteAction.KillType.None && (s.Position - from).Length() > 0.5f;
        }

        // The engine's part of the walk goes, and nobody tells the walk.
        static void PsdtCut()
        {
            sPsdtWalk.SteeringAdaptor.PostRoute(FollowRouteAction.KillType.None);   // takes its two listeners off, nothing else
            Route.ResetSteering(PsdtSim().ObjectId);
            sPsdtCutAt = PsdtNow();
        }

        static string PsdtForce(bool on)
        {
            Sim s = PsdtSim();
            if (s == null || s.HasBeenDestroyed) return "no dog, make first; verdict: SETUP";
            bool cut = false, right;
            float t;
            Vector3 at = s.Position;
            sPsdtTries = ""; sPsdtEnd = ""; sPsdtOrder = null; sPsdtWalk = null;
            for (int n = 0; n < 5 && !cut; n++)
            {
                for (t = PsdtNow(); (s.IsRouting || s.InteractionQueue.Count > 0) && PsdtNow() - t < 10f; ) Simulator.Sleep(0u);
                string place = PsdtPlaceChair();
                if (place != "") return place + "; verdict: SETUP";
                at = s.Position;
                sPsdtOrder = PsdtInstance(InteractionPriorityLevel.High, true);
                bool taken = s.InteractionQueue.Add(sPsdtOrder);
                for (t = PsdtNow(); taken && PsdtQueued() && PsdtNow() - t < 20f; )
                {
                    if (PsdtUnderWay(at)) { PsdtCut(); cut = true; break; }
                    Simulator.Sleep(0u);
                }
                if (!cut) { sPsdtTries += " [order taken " + taken + ", still queued " + PsdtQueued() + ", posture " + (s.Posture == null ? "none" : s.Posture.GetType().Name) + ", " + (s.Position - at).Length().ToString("0.0") + " m]"; PsdtRelease(); }
            }
            if (!cut) return "the dog never walked off, tries:" + sPsdtTries + "; verdict: SETUP";
            while (PsdtNow() - sPsdtCutAt < 2f) Simulator.Sleep(0u);
            at = s.Position;
            if (!PsdtAsleep() || PsdSleeping(s) != sPsdtWalk || !s.IsRouting || !PsdtQueued())
            {
                string not = "the walk did not sleep on after the cut: asleep " + PsdtAsleep() + ", counts as walking " + s.IsRouting + ", order queued " + PsdtQueued();
                PsdtRelease();
                return not + "; verdict: SETUP";
            }
            string rule = PsdtRule(out right);
            while (PsdtAsleep() && PsdtNow() - sPsdtCutAt < 38f) Simulator.Sleep(0u);   // the fix looks every 5 minutes: 20 to 25, and 2 for the engine
            float stood = PsdtNow() - sPsdtCutAt, moved = (s.Position - at).Length();
            bool asleep = PsdtAsleep();
            string line = rule + "; stood " + stood.ToString("0.0") + " min, moved " + moved.ToString("0.0") + " m; the walk of the order had begun and slept on in the list, marked " + sPsdtWalk.RouteKillType + ", still asleep " + asleep;
            if (!asleep) for (t = PsdtNow(); PsdtQueued() && PsdtNow() - t < 20f; ) Simulator.Sleep(0u);   // the dog turns to the chair and reacts first
            bool queued = PsdtQueued();
            line += ", order still there " + queued;
            if (moved > kPsdSpot) { PsdtRelease(); return line + "; the dog did not stand; verdict: SETUP"; }
            if (asleep) { PsdtRelease(); return line + (sPsdtWalk == null || stood < 37f ? "; stopped; verdict: SETUP" : "; verdict: BROKEN"); }
            if (sPsdtWalk.RouteKillType != FollowRouteAction.KillType.Cancel || queued) { PsdtRelease(); return line + "; verdict: UNCLEAR"; }
            if (!right) return line + "; the rule is wrong; verdict: UNCLEAR";
            if (stood < 18.5f) return line + "; ended too early; verdict: UNCLEAR";
            // a new walk must go through to its end
            string second = "not tried";
            for (int n = 0; n < 4 && second != "DoRoute said True"; n++)
            {
                for (t = PsdtNow(); PsdtNow() - t < 1f; ) Simulator.Sleep(0u);
                PsdtStartWalk();
                for (t = PsdtNow(); sPsdtEnd == "" && PsdtNow() - t < 30f; ) Simulator.Sleep(0u);
                second = sPsdtEnd == "" ? "never ended" : sPsdtEnd;
            }
            line += ", the next walk: " + second;
            return line + (second == "DoRoute said True" ? "; verdict: FIXED" : "; verdict: UNCLEAR");
        }

        // Ends the order and a walk of the dog that still sleeps, so that nothing of the check stays behind.
        static void PsdtRelease()
        {
            Sim s = PsdtSim();
            if (PsdtQueued()) s.InteractionQueue.CancelInteraction(sPsdtOrder, false);
            FollowRouteAction a = sPsdtWalk != null && PsdtAsleep() ? sPsdtWalk : s == null || s.HasBeenDestroyed ? null : PsdSleeping(s);
            if (a == null) return;
            a.Kill(FollowRouteAction.KillType.Cancel, StopMode.kStop_Hard);
            PsdWake(s, a);
            for (float t = PsdtNow(); (PsdtAsleep() || PsdtQueued() || sPsdtTask) && PsdtNow() - t < 5f; ) Simulator.Sleep(0u);
        }

        static string PsdtClean()
        {
            string bad = "";
            int n = sPsdtDog == null ? 0 : 1;
            if (n == 1)
                try
                {
                    Sim s = sPsdtDog.CreatedSim;
                    PsdtRelease();
                    if (sPsdtDog.Household != null) sPsdtDog.Household.Remove(sPsdtDog);
                    MovedSims().Remove(sPsdtDog.FullName);
                    if (s != null) { sPsdNotes.Remove(s.ObjectId.Value); sPsdLast.Remove(s.ObjectId.Value); s.Destroy(); }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad = " " + e.GetType().Name; }
            if (sPsdtChair != null)
                try { if (!sPsdtChair.HasBeenDestroyed) sPsdtChair.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " chair " + e.GetType().Name; }
            sPsdtDog = null; sPsdtWalk = null; sPsdtOrder = null; sPsdtChair = null;
            return "cleaned " + n + " test dogs" + (bad == "" ? ", failed 0" : ", failed:" + bad);
        }
    }
}
