using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of SlowFriend.cs (docs/12768): "make" makes test Sims on the street near a lot of another family, "force" gives the real order, "look" is asked
    // again and again until it has a verdict, "clean" takes everything away. The trips, walks and ends are the game's own. Two stand-ins: the hour of waiting is not
    // waited for (the trip is ended by the call the alarm makes), and the leader of the first check is put on the goal lot. No clock, no setting is touched.
    // "fail" stands for "force" in nolatefriend: the first try ends because the leader's own way fails, not because the hour is over.
    // "makepair" and "pair" stand for "make" and "force" in nolatefriend: the slow companion carries a toddler who is a companion too.
    public static partial class Fixes
    {
        delegate string SlfrStep(string what);

        static readonly List<SimDescription> sSlfrMade = new List<SimDescription>();
        static readonly List<Lot> sSlfrLots = new List<Lot>();
        static Household sSlfrFamily;
        static string sSlfrSaid = "", sSlfrAsked = "", sSlfrNote = "", sSlfrErr = "";
        static bool sSlfrBusy, sSlfrOwnWay, sSlfrPair, sSlfrSeen, sSlfrTot;  // the last two: what the watching task saw
        static int sSlfrStage, sSlfrCar, sSlfrStarts;
        static Lot sSlfrGoal;
        static Vector3 sSlfrNearSpot, sSlfrFarSpot, sSlfrSpot = Vector3.Invalid;  // the last: where the visit's first try leads
        static float sSlfrNearWay, sSlfrFarWay;
        static DateAndTime sSlfrSince;
        static readonly InteractionInstance[] sSlfrOrders = new InteractionInstance[2];
        static GoHereWithSituation sSlfrTrip;

        static object SlfrCheck(string sw, string what, int slot, SlfrStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sSlfrBusy) return head + "running";
            if (what != "result" && what != "clean" && sSlfrSaid.Length > 0 && sSlfrAsked == key) return head + sSlfrSaid;  // asked again: the same answer
            if (SlfrMakes(what) || SlfrForces(what))
            {
                sSlfrBusy = true;
                Simulator.AddObject(new LoopTask(delegate
                {
                    try { SlfrRun(head, key, what, slot, step); }
                    finally { sSlfrBusy = false; }
                }));
                return head + "running";
            }
            return SlfrRun(head, key, what, slot, step);
        }

        static bool SlfrMakes(string what) { return what == "make" || what == "makepair"; }

        static bool SlfrForces(string what) { return what == "force" || what == "fail" || what == "pair"; }

        static string SlfrRun(string head, string key, string what, int slot, SlfrStep step)
        {
            string line = head;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += SlfrClean();
                else if (!SlfrMakes(what) && !SlfrForces(what) && what != "look") return line + "make, makepair, force, fail, pair, look, result or clean";
                else
                {
                    if (SlfrMakes(what)) SlfrClean();
                    if (SlfrForces(what)) for (int i = 0; i < 10; i++) c[slot + i] = 0;
                    string r = step(what);
                    if (r.IndexOf("verdict: WAIT", StringComparison.Ordinal) >= 0) return line + r;
                    sSlfrSaid = r; sSlfrAsked = key;
                    line += r;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex)
            {
                string f = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ");
                if (what != "result" && what != "clean") { sSlfrSaid = f; sSlfrAsked = key; }
                line += f;
            }
            DiagLine(line);
            return line;
        }

        static string SlfrClean()
        {
            string bad = "";
            int n = sSlfrMade.Count;
            for (int i = n - 1; i >= 0; i--)  // the toddler is made last and goes first
                try
                {
                    SimDescription d = sSlfrMade[i];
                    Sim s = d.CreatedSim;
                    sSlfrWalks.RemoveAll(delegate(SlfrWalk w) { return w.Friend == s || w.Leader == s; });
                    sSlfrWaits.RemoveAll(delegate(SlfrWait w) { return w.Who == s; });
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + sSlfrMade[i].FirstName + " " + e.GetType().Name; }
            sSlfrMade.Clear(); sSlfrLots.Clear();
            sSlfrFamily = null; sSlfrSaid = ""; sSlfrAsked = ""; sSlfrNote = ""; sSlfrErr = "";
            sSlfrStage = 0; sSlfrCar = 0; sSlfrStarts = 0; sSlfrOwnWay = sSlfrPair = sSlfrSeen = sSlfrTot = false; sSlfrGoal = null; sSlfrTrip = null; sSlfrOrders[0] = sSlfrOrders[1] = null;
            sSlfrSpot = Vector3.Invalid;
            sSlfrFreed.Clear(); sSlfrPutDown.Clear(); sSlfrWent.Clear(); sSlfrCalled.Clear();
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static Sim SlfrBorn(string first, CASAgeGenderFlags age, Vector3 at)
        {
            if (sSlfrFamily == null) { sSlfrFamily = Household.Create(); sSlfrFamily.Name = "Slowfriend"; }
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Slowfriend";
            sSlfrFamily.Add(d);
            sSlfrMade.Add(d);
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static Sim SlfrSim(int i) { return i < sSlfrMade.Count ? sSlfrMade[i].CreatedSim : null; }

        static bool SlfrHelped(List<ulong> helped, int i) { return helped.Contains(sSlfrMade[i].SimDescriptionId); }

        static float SlfrMinutes() { return SimClock.ElapsedTime(TimeUnit.Minutes, sSlfrSince); }

        static void SlfrStageTo(int n) { sSlfrStage = n; sSlfrSince = SimClock.CurrentTime(); }

        // ---- the place ----

        static bool SlfrVisitable(Sim a, Lot l)
        {
            Sims3.SimIFace.GreyedOutTooltipCallback why = null;
            return l.Household != null && l.IsResidentialLot && !l.IsHouseboatLot() && !l.HasVirtualResidentialSlots && NpcParty.TryGetNpcPartyOnLot(l) == null
                && (l.FindFrontDoor() != null || l.FindCallbox() != null) && l.CommonVisitTest(a, l, false, false, a.SimDescription.SimDescriptionId, ref why);
        }

        static Route SlfrWay(Sim s, Lot l)
        {
            Route r = s.CreateRoute();
            r.SetOption(Route.RouteOption.EnablePlanningAsCar, false);
            r.DoRouteFail = false;
            l.PlanToLotEx(r);
            return r.PlanResult.Succeeded() ? r : null;
        }

        // A place on the street from where the walk to the lot is min to max metres long.
        static bool SlfrStreet(Sim s, Lot l, float min, float max, out Vector3 spot, out float way)
        {
            Vector3 mid = l.EntryPoint();
            for (float far = min; far < max; far += 15f)
                for (int k = 0; k < 8; k++)
                {
                    float a = k * (float)Math.PI / 4f, x = mid.x + far * (float)Math.Cos(a), z = mid.z + far * (float)Math.Sin(a);
                    Vector3 pos = new Vector3(x, World.GetTerrainHeight(x, z), z), fwd = Vector3.UnitZ;
                    if (!GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd)) continue;
                    Lot at = LotManager.GetLotAtPoint(pos);
                    if (at == null || !at.IsWorldLot || !World.IsPositionOutside(pos)) continue;
                    s.SetPosition(pos);
                    Route r = SlfrWay(s, l);
                    if (r == null) continue;
                    way = r.GetDistanceRemaining();
                    if (way < min || way > max) continue;
                    spot = pos;
                    return true;
                }
            spot = Vector3.Invalid; way = 0f;
            return false;
        }

        // The homes of other families, the nearest to the player's first; at most twelve are tried.
        static void SlfrHomes()
        {
            sSlfrLots.Clear();
            List<float> far = new List<float>();
            Lot mine = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
            Vector3 from = mine != null ? mine.EntryPoint() : Vector3.Empty;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || l == mine || l == LotManager.ActiveLot) continue;
                float d = (l.EntryPoint() - from).LengthSqr();
                int at = 0;
                while (at < far.Count && far[at] <= d) at++;
                sSlfrLots.Insert(at, l);
                far.Insert(at, d);
            }
        }

        static bool SlfrPlace(Sim s)
        {
            SlfrHomes();
            int tried = 0;
            for (int i = 0; i < sSlfrLots.Count && tried < 12; i++)
            {
                if (!SlfrVisitable(s, sSlfrLots[i])) continue;
                tried++;
                if (!SlfrStreet(s, sSlfrLots[i], 20f, 45f, out sSlfrNearSpot, out sSlfrNearWay) || !SlfrStreet(s, sSlfrLots[i], 85f, 108f, out sSlfrFarSpot, out sSlfrFarWay)) continue;
                sSlfrGoal = sSlfrLots[i];
                return true;
            }
            sSlfrNote = "homes tried " + tried;
            return false;
        }

        // carrier: which of them holds a toddler, or -1.
        static string SlfrMake(int people, int carrier)
        {
            Vector3 at = Household.ActiveHousehold != null && Household.ActiveHousehold.LotHome != null ? Household.ActiveHousehold.LotHome.EntryPoint() : Vector3.OutOfWorld;
            string[] names = { "Lea", "Fay", "Una", "Ida" };
            for (int i = 0; i < people; i++) if (SlfrBorn(names[i], CASAgeGenderFlags.YoungAdult, at) == null) return "no test Sim; ready False";
            if (!SlfrPlace(SlfrSim(0))) return "no home with a street near and far, " + sSlfrNote + "; ready False";
            bool held = true;
            if (carrier >= 0)
            {
                Sim t = SlfrBorn("Tot", CASAgeGenderFlags.Toddler, sSlfrNearSpot);
                if (t == null) return "no toddler; ready False";
                SlfrPut(SlfrSim(carrier), sSlfrNearSpot);
                held = SlfrCarry(SlfrSim(carrier), t);
            }
            return "walk to the lot " + (int)sSlfrNearWay + " m and " + (int)sSlfrFarWay + " m" + (carrier >= 0 ? ", toddler in the arms " + held : "") + "; ready " + held;
        }

        // EA lets only a Sim's own task start her idles, so the toddler is taken up by an order of hers.
        [DoesntRequireTuning]
        public class SlfrLift : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, SlfrLift>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }
            protected override bool Run()
            {
                if (!SlfrHolds(Actor, Target)) ChildUtils.CarryChild(Actor, Target, true);
                return true;
            }
        }

        static bool SlfrHolds(Sim who, Sim child) { return child.Posture != null && child.Posture.Container == who; }

        // Runs in the check's own task, which may wait.
        static bool SlfrCarry(Sim who, Sim child)
        {
            if (SlfrHolds(who, child)) return true;
            who.InteractionQueue.Add(SlfrLift.Singleton.CreateInstance(child, who, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            for (int i = 0; i < 60 && !SlfrHolds(who, child); i++) Simulator.Sleep(10);
            return SlfrHolds(who, child);
        }

        static void SlfrPut(Sim s, Vector3 near)
        {
            Vector3 pos = near, fwd = Vector3.UnitZ;
            s.SetPosition(GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd) ? pos : near);
        }

        // The order EA's CreateGoHereWithInteractionInstance makes for a leader, with one try only.
        static InteractionInstance SlfrLead(Sim leader, Sim friend, Route way)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(LeaderGoHereWith.Singleton, Terrain.Singleton), leader,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            LeaderGoHereWith lead = (LeaderGoHereWith)LeaderGoHereWith.Singleton.CreateInstanceFromParameters(ref p);
            lead.SetOwner(leader);
            lead.SetRouteToFollow(way);
            lead.SetFollowers(new List<Sim>(new Sim[] { friend }));
            lead.CreateSituation();
            return leader.InteractionQueue.Add(lead) ? lead : null;
        }

        static GoHereWithSituation SlfrTripOf(Sim s) { return SlfrFollows(s) ? s.GetSituationOfType<GoHereWithSituation>() : null; }

        static InteractionInstance SlfrMeetUp(Sim s) { return SlfrGone(s) ? null : s.CurrentInteraction as FollowerMeetUpAtPoint; }

        static bool SlfrWalks(Sim s)
        {
            if (s.Posture is SittingInVehicle) { sSlfrCar++; return false; }
            return SlfrMeetUp(s) != null && s.IsRouting;
        }

        static string SlfrLater(string why) { return why + "; verdict: WAIT"; }

        static string SlfrState(Sim s)
        {
            if (SlfrGone(s)) return "gone";
            InteractionInstance o = s.CurrentInteraction;
            return (o == null ? "no order" : o.GetType().Name) + (s.IsRouting ? ", walking" : "") + (SlfrFollows(s) ? ", in a trip" : "") + ", on the lot " + (s.LotCurrent == sSlfrGoal);
        }

        // ---- lonelywalk: two pairs, each leader with one companion far away ----

        static string SlfrLonelyStep(string what)
        {
            if (what == "make") return SlfrMake(4, -1);
            Sim a = SlfrSim(0), b = SlfrSim(1), d = SlfrSim(2), e = SlfrSim(3);
            if (SlfrGone(a) || SlfrGone(b) || SlfrGone(d) || SlfrGone(e) || sSlfrGoal == null) return "no test Sims; verdict: SETUP";
            if (what == "force")
            {
                for (int i = 0; i < 4; i++) SlfrPut(SlfrSim(i), sSlfrFarSpot);
                Route ra = SlfrWay(a, sSlfrGoal), rd = SlfrWay(d, sSlfrGoal);
                if (ra == null || rd == null) return "way to the lot found: " + (ra != null) + ", " + (rd != null) + "; verdict: SETUP";
                bool one = SlfrLead(a, b, ra) != null, two = SlfrLead(d, e, rd) != null;
                SlfrStageTo(1);
                return "orders taken " + one + ", " + two;
            }
            if (sSlfrStage == 1)
            {
                if (SlfrTripOf(b) == null || SlfrTripOf(e) == null || !SlfrWalks(b) || !SlfrWalks(e))
                {
                    // One of them may have ended her walk before the other began, or never got one: both pairs start once more, twice at most.
                    if (SlfrMinutes() > 4f && sSlfrStarts < 2 && (SlfrMeetUp(b) == null || SlfrMeetUp(e) == null))
                    {
                        for (int i = 0; i < 4; i++) SlfrSim(i).InteractionQueue.CancelAllInteractions();
                        sSlfrStarts++;
                        SlfrStageTo(4);
                        return SlfrLater("walks did not begin together (" + SlfrState(b) + " / " + SlfrState(e) + "), once more");
                    }
                    return SlfrMinutes() < 25f ? SlfrLater("companions not both on foot yet") : "companions not on foot after 25 minutes: " + SlfrState(b) + " / " + SlfrState(e) + ", seen in a car " + sSlfrCar + ", started " + (sSlfrStarts + 1) + " times; verdict: SETUP";
                }
                sSlfrSpot = SlfrTripOf(b).RouteToFollow.GetDestPoint();
                sSlfrOrders[0] = SlfrMeetUp(b); sSlfrOrders[1] = SlfrMeetUp(e);
                SlfrStageTo(2);
                Simulator.AddObject(new LoopTask(SlfrEndTrips));
                return SlfrLater("both walk, trips being ended");
            }
            if (sSlfrStage == 4)
            {
                for (int i = 0; i < 4; i++) if (SlfrSim(i).InteractionQueue.Count > 0 && SlfrMinutes() < 10f) return SlfrLater("old walks being ended");
                string again = SlfrLonelyStep("force");
                return sSlfrStage == 1 ? SlfrLater("started again, " + again) : again;
            }
            if (sSlfrStage == 2) return sSlfrErr.Length > 0 ? sSlfrErr + "; verdict: SETUP" : SlfrLater("trips being ended");
            // The second companion may arrive meanwhile: what counts is that she walked on after the fix had looked at her, and that it never stopped her.
            bool alone = SlfrRuns(b, sSlfrOrders[0]), met = sSlfrSeen && !SlfrHelped(sSlfrFreed, 3), there = d.LotCurrent == sSlfrGoal, came = SlfrAt(e, sSlfrGoal, Vector3.Invalid);
            bool gone = a.LotCurrent != sSlfrGoal && !SlfrFollows(b) && !SlfrFollows(e);
            bool freed = SlfrHelped(sSlfrFreed, 1), selfThere = !freed && SlfrAt(b, sSlfrGoal, sSlfrSpot);
            // Five: the fix looks two to three minutes after the end, and she walks on for some eighteen or more. Once taken back, or after its walk, the order needs a little longer to end.
            if (SlfrMinutes() < 5f || alone && !selfThere && (freed || !b.IsRouting) && SlfrMinutes() < 15f) return SlfrLater("trips over");
            string say = "trips over, leader not at the goal " + gone + ": companion still walking there " + (alone && b.IsRouting) + "; leader at the goal " + there + ": companion walked on " + met + (came ? " and has arrived" : "");
            if (selfThere && (!alone || !b.IsRouting)) return say + ", the left companion has arrived by herself, too late to tell; verdict: SETUP";
            if (came && !sSlfrSeen && !SlfrHelped(sSlfrFreed, 3)) return say + ", too early to tell; verdict: SETUP";
            if (!gone || !there || !met) return say + " (" + SlfrState(a) + " / " + SlfrState(b) + " / " + SlfrState(e) + "); verdict: WRONG";
            if (alone) return say + "; verdict: " + (b.IsRouting ? "BROKEN" : "WRONG");
            return say + "; verdict: " + (freed ? "FIXED" : "NOBUG");
        }

        // As EA's alarm does it after an hour without news. Then one leader gives up where she stands, the other is at the goal.
        static void SlfrEndTrips()
        {
            try
            {
                Sim a = SlfrSim(0), d = SlfrSim(2);
                SlfrTripOf(SlfrSim(1)).Exit();
                SlfrTripOf(SlfrSim(3)).Exit();
                a.InteractionQueue.CancelAllInteractions();
                d.InteractionQueue.CancelAllInteractions();
                Simulator.Sleep(30);
                SlfrPut(d, sSlfrGoal.EntryPoint());
                if (d.LotCurrent != sSlfrGoal) SlfrPut(d, sSlfrGoal.GetCenterPosition());
                SlfrStageTo(3);
                // The fix looks two to three minutes after the end.
                while (sSlfrStage == 3 && !sSlfrSeen && SlfrMinutes() < 9f) { Simulator.Sleep(10); SlfrSeeWalk(SlfrSim(3)); }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { sSlfrErr = "ending failed: " + ex.GetType().Name + " " + ex.Message; }
        }

        static void SlfrSeeWalk(Sim e)
        {
            if (sSlfrStage == 3 && SlfrMinutes() > 3.5f && SlfrRuns(e, sSlfrOrders[1]) && e.IsRouting) sSlfrSeen = true;
        }

        // ---- putdowntoddler ----

        static string SlfrPutStep(string what)
        {
            if (what == "make") return SlfrMake(2, 1);
            Sim a = SlfrSim(0), b = SlfrSim(1), t = SlfrSim(2);
            if (SlfrGone(a) || SlfrGone(b) || SlfrGone(t) || sSlfrGoal == null) return "no test Sims; verdict: SETUP";
            if (what == "force")
            {
                SlfrPut(a, sSlfrNearSpot);
                Route r = SlfrWay(a, sSlfrGoal);
                bool inArms = SlfrCarry(b, t);
                if (r == null || !inArms) return "way found " + (r != null) + ", toddler in the arms " + inArms + "; verdict: SETUP";
                bool taken = SlfrLead(a, b, r) != null;
                SlfrStageTo(1);
                return "orders taken " + taken;
            }
            bool held = t.Posture.Container == b, waits = t.CurrentInteraction is FollowerWaitForPickUpPutDown;
            if (sSlfrStage == 1)
            {
                GoHereWithSituation trip = SlfrTripOf(b);
                if (trip != null) { sSlfrTrip = trip; return SlfrMinutes() < 90f ? SlfrLater("trip going on") : "trip not over after 90 minutes; verdict: SETUP"; }
                if (sSlfrTrip == null && !waits && !SlfrHelped(sSlfrPutDown, 2)) return SlfrMinutes() < 15f ? SlfrLater("trip not begun") : "no trip after 15 minutes: " + SlfrState(a) + " / " + SlfrState(b) + "; verdict: SETUP";
                sSlfrNote = "left over from the trip itself";
                sSlfrTrip = null;
                SlfrStageTo(2);
                return SlfrLater("trip over");
            }
            if (sSlfrStage == 2)
            {
                if (SlfrFollows(t) || SlfrFollows(b)) return "in a trip again; verdict: WRONG";
                if (!held) return "toddler no longer in the arms; verdict: SETUP";
                // EA's own ending is a race: when it has worked, the same order is given once more, now that nobody is on a trip.
                if (!waits && !SlfrHelped(sSlfrPutDown, 2))
                {
                    if (SlfrMinutes() < 2f) return SlfrLater("trip over");
                    sSlfrNote = "the same order given after the trip";
                    InteractionInstance o = FollowerWaitForPickUpPutDown.Singleton.CreateInstance(b, t, new InteractionPriority(InteractionPriorityLevel.UserDirected, -1f), false, true);
                    ChildUtils.SetPosturePrecondition(o, CommodityKind.BeingCarried, CommodityKind.IsTarget);
                    o.PartOfGoHereSituation = true;
                    bool taken = t.InteractionQueue.Add(o);
                    SlfrStageTo(3);
                    return taken ? SlfrLater("order given") : "waiting order not taken; verdict: SETUP";
                }
                SlfrStageTo(3);
                return SlfrLater("toddler waits");
            }
            if (SlfrMinutes() < 6f) return SlfrLater("nobody on a trip");
            string say = sSlfrNote + ": nobody on a trip, toddler in the arms " + held + ": still waiting after 6 minutes " + waits;
            return say + "; verdict: " + (SlfrFollows(b) || SlfrFollows(t) || !held ? "WRONG" : waits ? "BROKEN" : SlfrHelped(sSlfrPutDown, 2) ? "FIXED" : "NOBUG");
        }

        // ---- nolatefriend: a real visit, one companion near, one far ----

        static bool SlfrThere(Sim s) { return SlfrAt(s, sSlfrGoal, sSlfrSpot); }

        // Still coming: on the walk of the trip, or a host has asked the visitors in, which replaces that walk by an order to go in; or she has come.
        static bool SlfrComes(Sim s)
        {
            if (SlfrMeetUp(s) != null || SlfrThere(s)) return true;
            foreach (InteractionInstance o in s.InteractionQueue.InteractionList)
            {
                Sim host = o.Target as Sim;
                if (o is IGoInsideLot && (o.Target == sSlfrGoal || host != null && host.LotHome == sSlfrGoal)) return true;
            }
            return false;
        }

        static string SlfrLateStep(string what)
        {
            if (what == "make") return SlfrMake(3, -1);
            if (what == "makepair") return SlfrMake(3, 2);
            Sim a = SlfrSim(0), b = SlfrSim(1), c = SlfrSim(2);
            if (SlfrGone(a) || SlfrGone(b) || SlfrGone(c) || sSlfrGoal == null) return "no test Sims; verdict: SETUP";
            if (SlfrForces(what))
            {
                sSlfrOwnWay = what == "fail"; sSlfrPair = what == "pair";
                SlfrPut(a, sSlfrNearSpot); SlfrPut(b, sSlfrNearSpot); SlfrPut(c, sSlfrFarSpot);
                if (sSlfrPair && (SlfrGone(SlfrSim(3)) || !SlfrCarry(c, SlfrSim(3)))) return "toddler in the arms of the slow one False; verdict: SETUP";
                VisitLot.Definition kind = new VisitLot.Definition();
                kind.mShouldTestTimeOfLastVisit = false;
                kind.mSimFinderActorID = a.SimDescription.SimDescriptionId;  // else nobody may visit at night
                InteractionInstance visit = kind.CreateInstance(sSlfrGoal, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                visit.SelectedObjects = new List<object>(sSlfrPair ? new object[] { b, c, SlfrSim(3) } : new object[] { b, c });
                bool taken = a.InteractionQueue.Add(visit);
                sSlfrOrders[0] = visit;
                SlfrStageTo(1);
                Simulator.AddObject(new LoopTask(SlfrEndFirst));
                return "orders taken " + taken;
            }
            if (sSlfrStage == 1)
                return sSlfrErr.Length == 0 && SlfrMinutes() < 60f && !SlfrThere(c) ? SlfrLater("on the way")
                    : "not two there and one on foot after " + (int)SlfrMinutes() + " minutes: " + SlfrState(a) + " / " + SlfrState(b) + " / " + SlfrState(c) + ", seen in a car " + sSlfrCar + " " + sSlfrErr + "; verdict: SETUP";
            if (sSlfrStage == 2) return sSlfrErr.Length > 0 ? sSlfrErr + "; verdict: SETUP" : SlfrLater("first try ending");
            if (SlfrMinutes() < 4f) return SlfrLater("second try");
            bool again = sSlfrSeen || sSlfrTot, on = SlfrComes(c), held = SlfrFollows(b), here = a.LotCurrent == sSlfrGoal;
            if (!again && (held || !here) && SlfrMinutes() < 15f) return SlfrLater("second try");
            if (sSlfrOwnWay)
            {
                // Her order was being cancelled when the second try began: the fix must not take her for one who walks on.
                bool ending = SlfrHelped(sSlfrCalled, 0), dropped = SlfrHelped(sSlfrWent, 0);
                string own = "leader's own way failed with the slow one on foot: her walk was ending when the second try began " + ending + ", left out " + dropped + ", called again " + again;
                return own + "; verdict: " + (dropped ? "BROKEN" : !again ? "WRONG" : !ending ? "SETUP" : ShortcutOn("nolatefriend") ? "FIXED" : "NOBUG");
            }
            string say = (sSlfrPair ? "slow one with a toddler in her arms, called again: she " + sSlfrSeen + ", toddler " + sSlfrTot + "; " : "") + "first try over with the slow one away, she still comes " + on + ": everybody waits again " + again + ", visit goes on " + (!held && here);
            if (!again && (held || !here)) return say + " (" + SlfrState(a) + " / " + SlfrState(b) + " / " + SlfrState(c) + "); verdict: WRONG";
            return say + "; verdict: " + (again ? "BROKEN" : SlfrHelped(sSlfrWent, 0) ? on ? "FIXED" : "WRONG" : "NOBUG");
        }

        // Two there, and the slow one still on foot.
        static bool SlfrTwoThere(Sim a, Sim b, Sim c)
        {
            GoHereWithSituation trip = SlfrTripOf(c);
            if (trip == null || SlfrGone(a) || SlfrGone(b)) return false;
            if (trip.RouteToFollow != null) sSlfrSpot = trip.RouteToFollow.GetDestPoint();
            if (!trip.Followers.Contains(b) || !SlfrThere(a) || !SlfrThere(b) || a.IsRouting || b.IsRouting || SlfrThere(c) || !SlfrWalks(c)) return false;
            if (sSlfrPair && (!SlfrHolds(c, SlfrSim(3)) || !trip.Followers.Contains(SlfrSim(3)))) return false;
            sSlfrTrip = trip;
            return true;
        }

        // Ends the first try as soon as two are there, before the slow one can come, then watches for a second one that waits for her: that may be over again
        // before the next question.
        static void SlfrEndFirst()
        {
            try
            {
                while (sSlfrStage == 1 && !SlfrTwoThere(SlfrSim(0), SlfrSim(1), SlfrSim(2))) Simulator.Sleep(10);
                if (sSlfrStage != 1) return;  // cleaned
                SlfrStageTo(2);
                // A way that failed: EA's leader order ends the trip on this exit reason, and the visit takes it back before its second try.
                if (sSlfrOwnWay) SlfrSim(0).AddExitReason(ExitReason.RouteFailed);
                else sSlfrTrip.Exit();  // as EA's alarm does it after an hour without news
                SlfrStageTo(3);
                while (sSlfrStage == 3 && !sSlfrSeen && SlfrMinutes() < 15f) { Simulator.Sleep(1); SlfrSeeAgain(SlfrSim(1), SlfrSim(2)); }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { sSlfrErr = "ending failed: " + ex.GetType().Name + " " + ex.Message; }
        }

        static void SlfrSeeAgain(Sim b, Sim c)
        {
            GoHereWithSituation now = SlfrTripOf(c);
            if (now != null && now != sSlfrTrip && now.IsRunning && now.Followers.Contains(b) && now.Followers.Contains(c)) sSlfrSeen = true;
            if (!sSlfrPair) return;
            now = SlfrTripOf(SlfrSim(3));
            if (now != null && now != sSlfrTrip && now.IsRunning) sSlfrTot = true;
        }

        public static object LonelyWalkCheck(string what) { return SlfrCheck("lonelywalk", what, kSlfrLonely, SlfrLonelyStep); }
        public static object PutDownToddlerCheck(string what) { return SlfrCheck("putdowntoddler", what, kSlfrPut, SlfrPutStep); }
        public static object NoLateFriendCheck(string what) { return SlfrCheck("nolatefriend", what, kSlfrLate, SlfrLateStep); }
    }
}
