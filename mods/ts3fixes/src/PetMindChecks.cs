using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // Harness checks of PetMind.cs (docs/12786). make: an own dog and an own woman, members of the played family for the time of the test, outdoors on the home lot, and an own chair.
    // petownfail force: the dog gets an order under the name of its best solo offer (RunAround when that is offered), through its queue. Real: the queue, the walk planner's no, DoRoute, the game's mark and the scores.
    // Forced: where the walk leads (into the air or out of the world, so that it always fails). Then the offer works but its follow-up order fails more than a sim-minute later (as DogPeeStart and DogPee do), the woman fails to reach the dog, the dog fails to reach the chair, and the dog fails three times in a row.
    // petpicklog force: two searches of the dog through Autonomy.RunAutonomy, and an order of the player once what it picked really runs (before that the game takes the picked order out of the queue without ending it, so no end line comes).
    // Everything that is kept over a sleep lies in the static fields.
    public static partial class Fixes
    {
        static SimDescription sPoftDog, sPoftWoman;
        static GameObject sPoftChair;
        static bool sPoftBusy;
        static string sPoftLook = "", sPoftOldWay = "";   // why no place was taken; what the search of the first game run answers
        static string sPoftSaid = "", sPoftAsked = "";
        static int sPoftRuns, sPoftFails;           // orders of the test that ran, and whose walk failed with RouteFailed
        static InteractionInstance sPoftOrder;      // the order waited for; never in a local of something that sleeps
        static bool sPoftQuiet;                     // the failed walk is not acted out
        static float sPoftLate, sPoftHandedAt, sPoftGap;   // hand-over: minutes the follow-up waits before its walk, when the offer handed over, minutes from there to the failure
        static InteractionObjectPair sPoftIdea;
        static int sPoftOpen;
        static float sPoftScore;
        static bool sPoftFree;                      // free will allowed for the dog during the search
        static bool sPoftStayed;                    // the player's order ran
        static string sPoftStayEnd = "";            // the last end line when it began

        // ---- the orders of the test ---------------------------------------------------------------------------------------

        // A walk that cannot be planned. True when the planner said no and the game noted a failed walk.
        static bool PoftWalkNowhere(Sim s)
        {
            sPoftRuns++;
            for (float t = PoftNow(); PoftNow() - t < sPoftLate; ) Simulator.Sleep(0u);
            for (int n = 0; n < 2; n++)
            {
                Route r = s.CreateRoute();
                r.PlanToPointRadialRange(n == 0 ? s.Position + new Vector3(0f, 6f, 0f) : new Vector3(-900f, 0f, -900f), 0f, 0.5f);
                if (r.PlanResult.Succeeded()) continue;
                if (sPoftQuiet) r.DoRouteFail = false;
                s.DoRoute(r);
                sPoftGap = PoftNow() - sPoftHandedAt;
                if (!s.HasExitReason(ExitReason.RouteFailed)) return false;
                sPoftFails++;
                return true;
            }
            return false;
        }

        [DoesntRequireTuning]
        public class PoftWalk : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, PoftWalk>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Walk"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }
            protected override bool Run() { PoftWalkNowhere(Actor); return false; }
        }

        // Works, and only hands over to a walk, as DogPeeStart does.
        [DoesntRequireTuning]
        public class PoftHand : Interaction<Sim, Sim>
        {
            protected override bool Run()
            {
                InteractionInstance follow = PoftWalk.Singleton.CreateInstance(Actor, Actor, GetPriority(), true, true);
                if (follow == null || !TryPushAsContinuation(follow)) return false;
                sPoftOrder = follow;
                sPoftHandedAt = PoftNow();
                return true;
            }
        }

        [DoesntRequireTuning]
        public class PoftThing : Interaction<Sim, GameObject>
        {
            public static readonly InteractionDefinition Singleton = new Definition();
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, GameObject, PoftThing>
            {
                protected override string GetInteractionName(Sim a, GameObject target, InteractionObjectPair iop) { return "Walk"; }
                protected override bool Test(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }
            protected override bool Run() { PoftWalkNowhere(Actor); return false; }
        }

        [DoesntRequireTuning]
        public class PoftStay : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, PoftStay>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Stay"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }
            protected override bool Run() { sPoftStayEnd = sPklTestEnd; sPoftStayed = true; return true; }   // read here: its own end line comes right after
        }

        // ---- frame ---------------------------------------------------------------------------------------------------------

        public static object PetOwnFailCheck(string what)
        {
            bool on = ShortcutOn("petownfail");
            string head = "petownfail " + what + " (switch " + (on ? "on" : "off") + "): ";
            int[] c = PatchCounters();
            if (what != "result") return PoftAsk(what, head, "f" + what + on, on, false);
            string sum = head + "would " + kPof + "=" + c[kPof] + ", done " + (kPof + 1) + "=" + c[kPof + 1] + ", errors " + (kPof + 2) + "=" + c[kPof + 2] + "; refused for an own note " + c[kPof + 3] + ", for somebody's note " + c[kPof + 4]
                + ", marks let through " + c[kPof + 5] + ", notes ended early " + c[kPof + 6];
            DiagLine(sum);
            return sum;
        }

        public static object PetPickLogCheck(string what)
        {
            bool on = ShortcutOn("petpicklog");
            string head = "petpicklog " + what + " (switch " + (on ? "on" : "off") + "): ";
            int[] c = PatchCounters();
            if (what != "result") return PoftAsk(what, head, "l" + what + on, on, true);
            string sum = head + "would " + kPkl + "=" + c[kPkl] + ", done " + (kPkl + 1) + "=" + c[kPkl + 1] + ", errors " + (kPkl + 2) + "=" + c[kPkl + 2] + "; over the cap " + c[kPkl + 3] + ", paused searches " + c[kPkl + 4];
            string[] names = { "family animals", "other animals", "people" };
            for (int g = 0; g < 3; g++)
            {
                int k = kPklGroups + 6 * g;
                sum += "; " + names[g] + ": searches " + c[k] + ", us " + c[k + 1] + ", offers " + c[k + 2] + ", nothing " + c[k + 3] + ", over at once " + c[k + 4] + ", idle min " + c[k + 5];
            }
            DiagLine(sum);
            return sum;
        }

        static object PoftAsk(string what, string head, string key, bool on, bool log)
        {
            if (sPoftBusy) return head + "running";
            if (sPoftSaid.Length > 0 && sPoftAsked == key) return head + sPoftSaid;
            if (what != "make" && what != "force" && what != "clean") return head + "make, force, clean or result";
            sPoftBusy = true;
            Simulator.AddObject(new LoopTask(delegate { PoftRun(what, key, head, on, log); }));
            return head + "running";
        }

        static void PoftRun(string what, string key, string head, bool on, bool log)
        {
            string r = "stopped; verdict: SETUP";
            try { r = what == "make" ? PoftMake() : what == "clean" ? PoftClean() : log ? PoftLog(on) : PoftForce(on); }
            catch (ResetException) { throw; }
            catch (Exception e) { r = "failed: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: SETUP"; }
            finally { sPoftQuiet = false; sPoftLate = 0f; sPklTestSim = 0; sPoftOrder = null; sPoftIdea = null; sPoftSaid = r; sPoftAsked = key; sPoftBusy = false; }
            DiagLine(head + r);
        }

        static float PoftNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }
        static Sim PoftSim(SimDescription d) { return d == null || d.CreatedSim == null || d.CreatedSim.HasBeenDestroyed ? null : d.CreatedSim; }

        // ---- make and clean ------------------------------------------------------------------------------------------------

        static string PoftMake()
        {
            string old = PoftClean();
            sPoftOldWay = ""; sPoftLook = "";
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old + "; ready False";
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; ready False";
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null || a.LotHome == null) return "no played family with a home; ready False";
            sPoftDog = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog);
            sPoftWoman = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (sPoftDog == null || sPoftWoman == null) return "dog made " + (sPoftDog != null) + ", woman made " + (sPoftWoman != null) + "; ready False";
            sPoftDog.FirstName = "Ria"; sPoftDog.LastName = "Poftmind";
            sPoftWoman.FirstName = "Rena"; sPoftWoman.LastName = "Poftmind";
            a.Household.Add(sPoftDog);
            a.Household.Add(sPoftWoman);
            string bad = PoftPlace(sPoftDog, a.LotHome) + PoftPlace(sPoftWoman, a.LotHome);
            if (bad == "") bad = PoftArrived(sPoftDog, a.LotHome) + PoftArrived(sPoftWoman, a.LotHome);
            if (bad != "") return bad + "; ready False";
            sPoftChair = GlobalFunctions.CreateObjectOutOfWorld("ChairDiningPatioPlastic") as GameObject;
            if (sPoftChair == null) return "no chair made; ready False";
            Vector3 at;
            if (!PoftSpot(sPoftChair, sPoftDog.CreatedSim.LotHome, sPoftDog.CreatedSim.Position, 2f, 9f, out at)) return "no place for the chair (" + sPoftLook + "); ready False";
            sPoftChair.AddToWorld();
            return "an own dog and an own woman of the played family and an own chair, outdoors on the home lot; the lot itself as the thing to place finds a place " + sPoftOldWay + "; ready True";
        }

        // First into the world, then to its place: the game looks for a place for a thing with a size, and a Sim that is not there yet has none.
        static string PoftPlace(SimDescription d, Lot home)
        {
            Vector3 at, facing;
            Sim s = d.Instantiate(home.EntryPoint());
            if (s == null) return d.FirstName + " not placed. ";
            s.Autonomy.IncrementAutonomyDisabled();
            if (!PoftSpot(s, home, home.EntryPoint(), 0f, 15f, out at)) return "no free place outdoors on the home lot for " + d.FirstName + " (" + sPoftLook + "). ";
            // Run multi-29d asked with the lot as the thing to place and got nothing. The same question at the place this Sim just took, without counting the Sim itself, tells whether that was the cause.
            sPoftOldWay += (sPoftOldWay == "" ? "" : " ") + World.FindGoodLocation(home.ObjectId, new World.FindGoodLocationParams(at), new ObjectGuid[] { s.ObjectId }, out at, out facing);
            return "";
        }

        // Where a Sim is counts for the game only a moment after it was put there.
        static string PoftArrived(SimDescription d, Lot home)
        {
            for (int k = 0; k < 40 && PoftSim(d) != null && PoftSim(d).LotCurrent != home; k++) Simulator.Sleep(0u);
            Sim s = PoftSim(d);
            return s == null ? d.FirstName + " is gone. " : s.LotCurrent == home && s.LotHome == home && s.IsOutside ? "" : d.FirstName + " on the home lot " + (s.LotCurrent == home) + ", lives there " + (s.LotHome == home) + ", outdoors " + s.IsOutside + ". ";
        }

        // A need that was set counts in the scores only when the game clock has moved on (desireslope keeps each need's worth for one tick).
        static void PoftTick()
        {
            long now = SimClock.CurrentTicks;
            for (int k = 0; k < 200 && SimClock.CurrentTicks == now; k++) Simulator.Sleep(0u);
        }

        // Puts this Sim or thing on a free place outdoors on this lot, between two distances from a point. sPoftLook tells why places were not taken.
        static bool PoftSpot(GameObject what, Lot lot, Vector3 from, float near, float far, out Vector3 at)
        {
            at = from;
            int other = 0, none = 0, wrong = 0;
            Vector3 facing, mid = lot.GetCenterPosition();
            double to = Math.Atan2(mid.z - from.z, mid.x - from.x);
            for (float d = near; d <= far; d += 1.5f)
                for (int k = 0; k < 12; k++)
                {
                    double a = to + (k + 1) / 2 * 0.52 * (k % 2 == 0 ? 1 : -1);
                    Vector3 p = from + new Vector3((float)Math.Cos(a) * d, 0f, (float)Math.Sin(a) * d);
                    p.y = World.GetTerrainHeight(p.x, p.z);
                    if (LotManager.GetLotAtPoint(p) != lot) { other++; continue; }
                    if (!GlobalFunctions.FindGoodLocation(what, new World.FindGoodLocationParams(p), out at, out facing)) { none++; continue; }
                    float off = (at - from).Length();
                    if (LotManager.GetLotAtPoint(at) != lot || !World.IsPositionOutside(at) || off < near || off > far + 1f) { wrong++; continue; }
                    what.SetPosition(at);
                    return true;
                }
            sPoftLook = "asked at points of another lot " + other + ", the game found nothing " + none + ", found indoors, off the lot or too near or far " + wrong;
            return false;
        }

        static string PoftClean()
        {
            string bad = "";
            int n = 0;
            sPklTestSim = 0;
            SimDescription[] all = { sPoftDog, sPoftWoman };
            for (int k = 0; k < all.Length; k++)
            {
                if (all[k] == null) continue;
                n++;
                try
                {
                    Sim s = all[k].CreatedSim;
                    if (all[k].Household != null) all[k].Household.Remove(all[k]);
                    MovedSims().Remove(all[k].FullName);
                    if (s != null) { PoftForget(s); s.Destroy(); }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + e.GetType().Name; }
            }
            if (sPoftChair != null)
                try { if (!sPoftChair.HasBeenDestroyed) sPoftChair.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " chair " + e.GetType().Name; }
            sPoftDog = null; sPoftWoman = null; sPoftChair = null; sPoftOrder = null; sPoftIdea = null;
            return "cleaned " + n + " test Sims" + (bad == "" ? ", failed 0" : ", failed:" + bad);
        }

        // ---- petownfail ----------------------------------------------------------------------------------------------------

        // How many solo offers free will would take now; with pick also the idea of this test: RunAround, or the best one.
        static void PoftOffers(Sim s, bool pick)
        {
            sPoftOpen = 0;
            List<InteractionObjectPair> offers = s.SoloInteractions;
            InteractionObjectPair best = null;
            float top = 0f;
            for (int k = 0; offers != null && k < offers.Count; k++)
            {
                float f = offers[k].TestAndCalculateScore(s.Autonomy, AutonomySearchType.Autonomy, InteractionFlags.Autonomous);
                if (f <= 0f) continue;
                sPoftOpen++;
                bool run = offers[k].InteractionDefinition == Sim.RunAround.Singleton;
                if (run || (f > top && (best == null || best.InteractionDefinition != Sim.RunAround.Singleton))) { best = offers[k]; top = f; }
            }
            if (pick) sPoftIdea = best;
            sPoftScore = sPoftIdea == null ? 0f : sPoftIdea.TestAndCalculateScore(s.Autonomy, AutonomySearchType.Autonomy, InteractionFlags.Autonomous);
        }

        // Makes an order of free will and queues it. 0 a failed walk, 1 the same with a thing as target, 2 an offer that hands over to a failed walk. Does not sleep.
        static bool PoftQueue(Sim s, int kind, InteractionObjectPair pair)
        {
            InteractionInstance order = kind == 0 ? new PoftWalk() : kind == 1 ? (InteractionInstance)new PoftThing() : new PoftHand();
            InteractionInstanceParameters p = new InteractionInstanceParameters(pair, s, new InteractionPriority(InteractionPriorityLevel.Autonomous, 1f), AutonomySearchType.Autonomy, InteractionFlags.Autonomous);
            order.Init(ref p);
            sPoftOrder = order;
            return s.InteractionQueue.Add(order);
        }

        // The player's order on the dog itself. Does not sleep.
        static bool PoftQueueStay(Sim s)
        {
            sPoftOrder = PoftStay.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            return sPoftOrder != null && s.InteractionQueue.Add(sPoftOrder);
        }

        // An order of the test until it is over; a hand-over puts its follow-up into sPoftOrder. "" or what went wrong.
        static string PoftOrder(Sim s, int kind, InteractionObjectPair pair)
        {
            int ran = sPoftRuns, failed = sPoftFails;
            bool taken = PoftQueue(s, kind, pair);
            for (float t = PoftNow(); taken && s.InteractionQueue.HasInteraction(sPoftOrder) && PoftNow() - t < 20f; ) Simulator.Sleep(0u);
            bool left = s.InteractionQueue.HasInteraction(sPoftOrder);
            if (left) s.InteractionQueue.CancelInteraction(sPoftOrder, false);
            return taken && !left && sPoftRuns > ran && sPoftFails > failed ? "" : "order taken " + taken + ", still queued " + left + ", ran " + (sPoftRuns > ran) + ", walk failed " + (sPoftFails > failed) + ", exit reason " + s.ExitReason;
        }

        static void PoftRest(Sim s)
        {
            for (float t = PoftNow(); s.InteractionQueue.Count > 0 && PoftNow() - t < 10f; ) Simulator.Sleep(0u);
        }

        static void PoftFresh(Sim s)
        {
            PoftForget(s);
            s.ClearBlockTime();
        }

        // Also what autonomyfailcooldown noted: after the second failure it would refuse the idea too and hide what is tested.
        static void PoftForget(Sim s)
        {
            ulong id = s.ObjectId.Value;
            sPofBooks.Remove(id);
            sAfcRows.Remove(id);
            sAfcDefRows.Remove(id);
            sAfcPusher.Remove(id);
        }

        // Puts the dog outdoors out of the reach of a note, or into another room of the house.
        static bool PoftMoveAway(Sim dog)
        {
            Vector3 at, facing;
            Lot home = dog.LotHome;
            if (PoftSpot(dog, home, dog.Position, kPofFar + 2f, kPofFar + 20f, out at)) return true;
            int room = dog.RoomId, tries = 0;
            foreach (GameObject o in home.GetObjects<GameObject>())
            {
                if (o == null || o is Sim || o.RoomId == 0 || o.RoomId == room || o.Level != 0) continue;
                if (++tries > 20) break;
                if (!GlobalFunctions.FindGoodLocation(dog, new World.FindGoodLocationParams(o.Position), out at, out facing)) continue;
                if (LotManager.GetLotAtPoint(at) != home || World.IsPositionOutside(at) || (at - o.Position).Length() > 3f) continue;
                dog.SetPosition(at);
                return true;
            }
            return false;
        }

        static string PoftForce(bool on)
        {
            Sim dog = PoftSim(sPoftDog), woman = PoftSim(sPoftWoman);
            if (dog == null || woman == null || sPoftChair == null || sPoftChair.HasBeenDestroyed) return "dog " + (dog != null) + ", woman " + (woman != null) + ", chair missing or gone; make first; verdict: SETUP";
            if (GameObject_BlockMinutes() < 2f) return "the game's block time is " + GameObject_BlockMinutes() + " min, too short to see; verdict: SETUP";
            if (dog.Motives.HasMotive(CommodityKind.Fun)) dog.Motives.SetValue(CommodityKind.Fun, -50f);
            PoftTick();
            PoftRest(dog);
            PoftFresh(dog);
            PoftOffers(dog, true);
            int before = sPoftOpen;
            if (sPoftIdea == null || before < 2) return "the dog is offered " + before + " solo orders before, 2 wanted; has a fun need " + dog.Motives.HasMotive(CommodityKind.Fun) + "; verdict: SETUP";
            string idea = PklName(sPoftIdea), bad = PoftOrder(dog, 0, sPoftIdea);
            bool marked = dog.IsBlocked;
            float factor = dog.GetBlockingScore();
            PoftOffers(dog, false);
            int after = sPoftOpen;
            float again = sPoftScore;
            string line = "idea " + idea + ", solo offers before " + before;
            if (bad != "") return line + "; " + bad + "; verdict: SETUP";
            line += "; its walk failed: dog marked " + marked + ", all scores times " + factor.ToString("0.00") + ", offers after " + after + ", the idea scores " + again.ToString("0.00");

            string moved = "not tried";
            if (on)
            {
                if (!PoftMoveAway(dog)) moved = "no other place (" + sPoftLook + ")";
                else
                {
                    PoftTick();
                    PoftOffers(dog, false);
                    moved = sPoftScore > 0f ? "yes" : "no";
                }
            }
            line += "; offered again elsewhere " + moved;
            if (moved.StartsWith("no other place", StringComparison.Ordinal)) return line + "; verdict: SETUP";

            PoftRest(dog);
            PoftFresh(dog);
            PoftOffers(dog, false);
            float fresh = sPoftScore;
            if (fresh <= 0f) return line + "; hand-over: the idea scores nothing before it; verdict: SETUP";
            sPoftLate = 2f;
            bad = PoftOrder(dog, 2, sPoftIdea);
            sPoftLate = 0f;
            bool handMarked = dog.IsBlocked;
            int refused = PatchCounters()[kPof + 3];
            PoftOffers(dog, false);
            refused = PatchCounters()[kPof + 3] - refused;
            float handed = sPoftScore;
            int others = sPoftOpen;
            if (bad != "") return line + "; hand-over: " + bad + "; verdict: SETUP";
            line += "; it handed over to an order that failed " + sPoftGap.ToString("0.0") + " min later: dog marked " + handMarked + ", offers " + others + ", the idea scores " + handed.ToString("0.00") + ", refused by its note " + (refused > 0);
            if (sPoftGap <= 1f) return line + "; the failure came too early to tell; verdict: SETUP";

            PoftRest(dog);
            PoftRest(woman);
            PoftFresh(dog);
            bad = PoftOrder(woman, 0, new InteractionObjectPair(PoftWalk.Singleton, dog));
            bool byWoman = dog.IsBlocked;
            if (bad != "") return line + "; woman: " + bad + "; verdict: SETUP";
            bool held = on && PoftWomanRefused(woman, dog);
            line += "; woman did not reach the dog: dog marked " + byWoman + ", she waits " + held;

            PoftRest(dog);
            PoftFresh(dog);
            sPoftChair.ClearBlockTime();
            bad = PoftOrder(dog, 1, new InteractionObjectPair(PoftThing.Singleton, sPoftChair));
            bool chair = sPoftChair.IsBlocked;
            if (bad != "") return line + "; chair: " + bad + "; verdict: SETUP";
            line += "; dog did not reach the chair: chair marked " + chair;

            string marks = "";
            float first = 0f, span = 0f;
            sPoftQuiet = true;   // three acted failures can take longer than the 10 minutes of the rule
            for (int k = 0; k < 3; k++)
            {
                PoftRest(dog);
                if (k == 0) PoftFresh(dog); else dog.ClearBlockTime();
                bad = PoftOrder(dog, 0, new InteractionObjectPair(PoftWalk.Singleton, dog));
                if (bad != "") return line + "; failure " + (k + 1) + ": " + bad + "; verdict: SETUP";
                marks += (k == 0 ? "" : " ") + dog.IsBlocked;
                if (k == 0) first = PoftNow(); else span = PoftNow() - first;
            }
            sPoftQuiet = false;
            line += "; three in a row within " + span.ToString("0.0") + " min: marked " + marks;
            PoftFresh(dog);
            PoftFresh(woman);
            if (!chair) return line + "; the mark of the chair is missing; verdict: UNCLEAR";
            if (span > 9.5f) return line + "; too slow for the rule of 10 minutes; verdict: SETUP";
            if (marked && handMarked && byWoman && marks == "True True True") return line + (on ? "; verdict: WRONG" : "; verdict: BROKEN");
            if (!on) return line + "; verdict: " + (!marked && !handMarked && !byWoman ? "NOBUG" : "UNCLEAR");
            bool good = !marked && !byWoman && factor == 1f && again == 0f && after >= 1 && held && moved == "yes" && !handMarked && handed == 0f && refused > 0 && others >= 1 && marks == "False False True";
            return line + (good ? "; verdict: FIXED" : "; verdict: WRONG");
        }

        static float GameObject_BlockMinutes()
        {
            FieldInfo f = typeof(GameObject).GetField("kBlockingTimeToTestOut", BindingFlags.Static | BindingFlags.NonPublic);
            return f == null ? 4f : (float)f.GetValue(null);
        }

        // Asked only with the switch on: an order of the test has no tuning, so the game's own rule could not score it.
        static bool PoftWomanRefused(Sim woman, Sim dog)
        {
            int c = PatchCounters()[kPof + 4];
            try { return new InteractionObjectPair(PoftWalk.Singleton, dog).TestAndCalculateScore(woman.Autonomy, AutonomySearchType.Autonomy, InteractionFlags.Autonomous) == 0f && PatchCounters()[kPof + 4] == c + 1; }
            catch (ResetException) { throw; }
            catch (Exception) { return false; }
        }

        // ---- petpicklog ----------------------------------------------------------------------------------------------------

        static bool PoftSearch(Sim s)
        {
            MethodInfo m = typeof(AutonomyT).GetMethod("RunAutonomy", BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(bool) }, null);
            s.Autonomy.DecrementAutonomyDisabled();   // off since PoftPlace: without this nothing is scored
            try
            {
                sPoftFree = s.Autonomy.CanRunLocalAutonomy();
                return ((Predicate<bool>)Bind(typeof(Predicate<bool>), s.Autonomy, m))(true);   // bind-ok
            }
            finally { s.Autonomy.IncrementAutonomyDisabled(); }
        }

        static int PoftListed(string line)
        {
            int a = line.IndexOf(", best ", StringComparison.Ordinal), b = line.IndexOf("; pick ", StringComparison.Ordinal);
            return a < 0 || b < a || line.IndexOf(", best none;", StringComparison.Ordinal) >= 0 ? 0 : line.Substring(a + 7, b - a - 7).Split(',').Length;
        }

        // Which order is first in the queue: a number shared with what it hands over to. 0 for none.
        static ulong PoftHeadGroup(Sim s)
        {
            InteractionInstance i = s.InteractionQueue.GetHeadInteraction();
            return i == null ? 0 : i.GroupId;
        }

        static ulong PoftRunningGroup(Sim s)
        {
            InteractionInstance i = s.InteractionQueue.GetCurrentInteraction();
            return i == null ? 0 : i.GroupId;
        }

        // Waits until this order really runs. False when it ended or was refused before that, or after 10 minutes.
        static bool PoftStarted(Sim s, ulong group)
        {
            for (float t = PoftNow(); group != 0 && s.InteractionQueue.Count > 0 && PoftNow() - t < 10f; )
            {
                ulong runs = PoftRunningGroup(s);
                if (runs != 0) return runs == group;
                Simulator.Sleep(0u);
            }
            return false;
        }

        static string PoftLog(bool on)
        {
            Sim dog = PoftSim(sPoftDog);
            if (dog == null) return "no dog, make first; verdict: SETUP";
            if (dog.Motives.HasMotive(CommodityKind.Fun)) dog.Motives.SetValue(CommodityKind.Fun, -50f);
            PoftTick();
            sPklTestPick = ""; sPklTestEnd = "";
            sPklTestSim = dog.ObjectId.Value;
            int pushed = 0, lines = 0, listed = 0, tries = 0, unstarted = 0;
            string pick = "";
            for (; tries < 10 && pushed < 2; tries++)
            {
                dog.InteractionQueue.CancelAllInteractions();
                PoftRest(dog);
                if (dog.InteractionQueue.Count > 0) continue;
                PoftFresh(dog);
                sPklTestPick = "";
                if (!PoftSearch(dog) || dog.InteractionQueue.Count == 0) { Simulator.Sleep(10u); continue; }
                string said = sPklTestPick;
                if (pushed == 1 && !PoftStarted(dog, PoftHeadGroup(dog))) { unstarted++; continue; }   // the second choice is the one the player interrupts
                pushed++;
                if (said == "") continue;
                lines++;
                pick = said;
                listed = Math.Max(listed, PoftListed(pick));
            }
            if (pushed < 2 && unstarted > 0) return "no chosen order was seen running: " + unstarted + " ended, were refused or did not start within 10 min, in " + tries + " tries; verdict: SETUP";
            if (pushed < 2) return "searches that gave the dog an order: " + pushed + " of 2 in " + tries + " tries, free will allowed for the dog " + sPoftFree + "; verdict: SETUP";
            // No sleep between the look at the running order and the player's order.
            sPklTestEnd = ""; sPoftStayEnd = ""; sPoftStayed = false;
            bool taken = PoftQueueStay(dog);
            for (float t = PoftNow(); taken && dog.InteractionQueue.HasInteraction(sPoftOrder) && PoftNow() - t < 40f; ) Simulator.Sleep(0u);
            string end = sPoftStayEnd;   // of the order just before it: the chosen one, or a way of standing up the game put between
            bool left = dog.InteractionQueue.HasInteraction(sPoftOrder);
            dog.InteractionQueue.CancelAllInteractions();
            if (!taken || left || !sPoftStayed) return "the player's order: taken " + taken + ", still queued " + left + ", ran " + sPoftStayed + "; verdict: SETUP";
            bool named = end.IndexOf("next PoftStay@Sim UserDirected", StringComparison.Ordinal) >= 0;
            string line = "orders from two searches " + pushed + ", pick lines " + lines + ", offers named in the best one " + listed + ", the end names the player's order " + named;
            if (pick != "") line += " [" + pick + "] [" + end + "]";
            if (lines == 0 && end == "") return line + (on ? "; verdict: WRONG" : "; verdict: BROKEN");
            return line + (on && lines == 2 && listed >= 1 && named ? "; verdict: FIXED" : "; verdict: WRONG");
        }
    }
}
