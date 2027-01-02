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
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.RouteDestinations;
using GF = Sims3.Gameplay.GlobalFunctions;

namespace Ts3Fixes
{
    // Harness check of PetMakeWay.cs (docs/12784). "make": the animals and the woman a check needs, as members of the played family for the time of the test, in the yard of
    // its home. "force": the game's own calls and walks with them. "clean" takes all away. "make" and "force" run in a task of their own: ask again until the answer is there.
    // Nothing here waits inside a "finally": the game refuses to let a task wait there ("non-yielding context", run multi-29c).
    // No clock, weather or setting of the game is touched. A fire on the home lot is put out first, see MwyFires.
    public static partial class Fixes
    {
        delegate string MwyTurn();

        const string kMwyName = "Mwytester";
        static readonly List<SimDescription> sMwyMade = new List<SimDescription>();
        static string sMwySaid = "", sMwyAsked = "", sMwyCleanKey;
        static bool sMwyBusy;

        static Sim MwySim(int i) { return i < sMwyMade.Count ? sMwyMade[i].CreatedSim : null; }

        static object MwyCheck(string sw, string what, int slot, MwyTurn make, MwyTurn force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                return head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            }
            if (sMwyBusy)
            {
                if (what == "clean") sMwyCleanKey = key;
                return head + "running";
            }
            if (sMwyAsked == key) return head + sMwySaid;  // asked again: the same answer
            if (what != "make" && what != "force" && what != "clean") return head + "make, force, clean or result";
            sMwyBusy = true;
            MwyTurn step = what == "make" ? make : what == "force" ? force : MwyClean;
            Simulator.AddObject(new LoopTask(delegate { MwyRun(head, key, what, slot, step); }));
            return head + "running";
        }

        static void MwyRun(string head, string key, string what, int slot, MwyTurn step)
        {
            string r = "stopped";
            try
            {
                if (what == "make") MwyClean();
                if (what == "force") for (int i = 0; i < 5; i++) PatchCounters()[slot + i] = 0;
                string fires = what == "make" || what == "force" ? MwyFires() : "";
                r = fires + step();
            }
            catch (ResetException) { MwySay(key, r); throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            DiagLine(head + r);
            string clean = sMwyCleanKey;  // "clean" was asked for while this step ran
            if (clean != null)
            {
                try { r = MwyClean(); }
                catch (ResetException) { MwySay(clean, "stopped"); throw; }
                key = clean;
            }
            MwySay(key, r);
        }

        static void MwySay(string key, string r)
        {
            sMwySaid = r;
            sMwyAsked = key;
            sMwyCleanKey = null;
            sMwyBusy = false;
        }

        static string MwyClean()
        {
            int bad = 0, n = sMwyMade.Count;
            string who = "";
            for (int i = 0; i < n; i++)
                try
                {
                    SimDescription d = sMwyMade[i];
                    Sim s = d.CreatedSim;
                    if (s != null && s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                    ulong id = d.SimDescriptionId;
                    if (d.IsValidDescription) d.Dispose(true, false, false);  // the acquaintances with the family go with it
                    MiniSimDescription.RemoveMSD(id);                         // and the short record Household.Add made
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; who += " " + e.GetType().Name + " " + e.Message; }
            sMwyMade.Clear();
            sMwyWatch = 0;
            sMwyAlong = 0;
            sMwyStay = false;
            return "taken away " + n + ", failed " + bad + who;
        }

        // Puts out the fires on the home lot and says so. While a fire burns near a Sim the game refuses her every order below the priority of a fire
        // (InteractionDefinitionUtilities.CommonTests) and lets her run from it. In run multi-29e the lot burned while bigbodypush ran.
        static string MwyFires()
        {
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home == null || !home.IsFireOnLot()) return "";
            int n = 0;
            string first = "";
            foreach (Fire f in new List<Fire>(home.GetObjects<Fire>()))
            {
                if (n++ == 0) first = ", the first at " + MwyAt(f.Position);
                f.ExtinguishFireNow(true);
            }
            for (int i = 0; i < 300 && home.IsFireOnLot(); i++) Simulator.Sleep(0u);
            return "the home lot burned, fires put out " + n + first + ", still burning " + home.IsFireOnLot() + "; ";
        }

        static SimDescription MwyBeing(char kind)
        {
            if (kind == 'W') return Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            CASAgeGenderFlags species = kind == 'D' ? CASAgeGenderFlags.Dog : CASAgeGenderFlags.Horse;
            return GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
        }

        static readonly List<Vector3> sMwySpots = new List<Vector3>();

        // The open places of the home lot, in rings around its middle.
        static void MwyOpen(Lot home)
        {
            sMwySpots.Clear();
            Vector3 mid = home.Position;
            for (int r = 3; r <= 30; r += 3)
                for (int i = 0; i < 16; i++)
                {
                    float x = mid.x + r * (float)Math.Cos(i * Math.PI / 8.0), z = mid.z + r * (float)Math.Sin(i * Math.PI / 8.0);
                    Vector3 at = new Vector3(x, World.GetLevelHeight(x, z, 0), z);
                    if (LotManager.GetLotAtPoint(at) == home && World.GetRoomId(home.LotId, at, eRoomDefinition.Default) == 0 && World.IsPositionOutside(at) && !SeasonsManager.IsShelteredFromPrecipitation(at)) sMwySpots.Add(at);
                }
        }

        static Vector3 sMwyYard, sMwyEnd;  // where the animals are put, and the other end of their walks

        // A good place near this one in room 0, so not in a room of its own on the ground (run multi-29c: room 13). The porch of a house can be room 0 too: see MwyGround.
        static World.FindGoodLocationParams MwyNear(Vector3 at)
        {
            World.FindGoodLocationParams p = new World.FindGoodLocationParams(at);
            p.RequiredRoomID = 0;
            return p;
        }

        // On the ground, not on a porch or deck. The game lets no horse use stairs (Stairs.IsAllowedThrough), so a horse gets neither up there nor down.
        static bool MwyGround(Vector3 at) { return Math.Abs(at.y - World.GetLevelHeight(at.x, at.z, 0)) < 0.4f; }

        static string MwyAt(Vector3 at) { return at.x.ToString("0.0") + "," + at.y.ToString("0.0") + "," + at.z.ToString("0.0"); }

        static bool MwyFits(Sim s, Vector3 spot, out Vector3 pos)
        {
            Vector3 fwd;
            return GF.FindGoodLocation(s, MwyNear(spot), out pos, out fwd) && MwyFar(pos, spot) <= 2f;
        }

        // The open place that is farthest from the front of the lot, for the checks without a walk.
        static Vector3 MwyYard(Lot home)
        {
            Vector3 front = home.EntryPoint(), pos;
            Sim first = MwySim(0);
            MwyOpen(home);
            sMwySpots.Sort(delegate(Vector3 a, Vector3 b) { return MwyFar(b, front).CompareTo(MwyFar(a, front)); });
            for (int i = 0; i < sMwySpots.Count; i++) if (first == null || MwyFits(first, sMwySpots[i], out pos)) return sMwySpots[i];
            return Vector3.Invalid;
        }

        // Puts the animal at one place and asks for a way to the other.
        static bool MwyWay(Sim s, Vector3 from, Vector3 to, ref string why)
        {
            if (!GF.PlaceAtGoodLocation(s, MwyNear(from), false)) { why = "not placed"; return false; }
            Simulator.Sleep(0u);
            if (!MwyGround(s.Position) || MwyFar(s.Position, from) > 2f) { why = "put at " + MwyAt(from) + ", stands at " + MwyAt(s.Position); return false; }
            Route r = MwyTo(s, to);
            why = MwyAt(from) + " to " + MwyAt(to) + " " + r.PlanResult.mType;
            return r.PlanResult.Succeeded();
        }

        // Two places on the ground, at least "need" apart, with a way for the first animal in both directions. Not the front of the lot: it can be a porch behind stairs
        // (run multi-29c). Each place is tried with at most four others, the farthest first. Null = found, otherwise why not.
        static string MwyEnds(Lot home, float need)
        {
            Sim first = MwySim(0);
            if (first == null) return "the first test animal was not made";
            MwyOpen(home);
            List<Vector3> good = new List<Vector3>();
            Vector3 pos;
            string high = "";  // the first place left out for its height, to see whether that rule is right on this lot
            for (int i = 0; i < sMwySpots.Count; i++)
            {
                if (!MwyFits(first, sMwySpots[i], out pos)) continue;
                if (MwyGround(pos)) good.Add(pos);
                else if (high == "") high = ", left out for its height " + MwyAt(pos) + " above " + World.GetLevelHeight(pos.x, pos.z, 0).ToString("0.0");
            }
            const int kStride = 7;  // neighbours are not tried one after the other
            int pairs = 0;
            float most = 0f;
            string why = "none tried";
            for (int k = 0; k < kStride; k++)
                for (int i = k; i < good.Count; i += kStride)
                {
                    Vector3 from = good[i];
                    List<Vector3> others = new List<Vector3>(good);
                    others.Sort(delegate(Vector3 a, Vector3 b) { return MwyFar(b, from).CompareTo(MwyFar(a, from)); });
                    most = Math.Max(most, MwyFar(others[0], from));
                    Vector3 last = Vector3.Invalid;
                    for (int j = 0, tried = 0; j < others.Count && tried < 4 && pairs < 40 && MwyFar(others[j], from) >= need; j++)
                    {
                        if (tried > 0 && MwyFar(others[j], last) < 4f) continue;
                        last = others[j];
                        tried++;
                        pairs++;
                        if (!MwyWay(first, from, last, ref why) || !MwyWay(first, last, from, ref why)) continue;
                        sMwyYard = from;
                        sMwyEnd = last;
                        return null;
                    }
                }
            return "no two places on the ground of the home lot, " + need.ToString("0.0") + " m apart, with a way there and back (" + sMwySpots.Count + " open places, " + good.Count + " of them with room" + high + ", at most "
                + most.ToString("0.0") + " m apart, pairs tried " + pairs + ", last: " + why + ")";
        }

        // Puts the animal into the yard and looks again a moment later, at most three times: in run multi-29c a horse that was put there stood at the front door afterwards.
        static string MwyPut(Sim s, bool walks, ref bool all)
        {
            if (s == null) { all = false; return "not made"; }
            Lot home = Household.ActiveHousehold.LotHome;
            bool put = false;
            int n = 0;
            float off = 0f;
            while (n < 3)
            {
                n++;
                put = GF.PlaceAtGoodLocation(s, MwyNear(sMwyYard), false);
                MwyPause(0.5f);
                off = MwyFar(s.Position, sMwyYard);
                if (put && off < 8f && (!walks || MwyGround(s.Position))) break;
            }
            string line = "placed " + put + " (" + n + "x, " + off.ToString("0.0") + " m off, " + MwyAt(s.Position) + ", room " + s.RoomId + ") at home " + (s.LotCurrent == home);
            all &= put && off < 8f && s.LotCurrent == home;
            if (!walks) return line;
            Route r = MwyTo(s, sMwyEnd);
            all &= r.PlanResult.Succeeded() && MwyGround(s.Position);
            return line + " way to the other end " + r.PlanResult.mType;
        }

        // How far apart the two ends must be for a gallop: a walk ends up to 3 m before its goal, and a short one is trotted.
        static float MwyGallopNeed(Sim unicorn, Sim horse)
        {
            return 4f + Math.Max(SimWalkStyleRules.CalculateMinimumLengthRouteForWalkstyle(Sim.WalkStyle.UnicornRun, unicorn), SimWalkStyleRules.CalculateMinimumLengthRouteForWalkstyle(Sim.WalkStyle.PetRun, horse));
        }

        // W woman, H horse, U unicorn, D large dog.
        static string MwyMake(string kinds, float need)
        {
            Household family = Household.ActiveHousehold;
            Lot home = family == null ? null : family.LotHome;
            if (home == null) return "the played family has no home; verdict: SETUP";
            string line = "";
            bool all = true;
            for (int i = 0; i < kinds.Length; i++)
            {
                SimDescription d = MwyBeing(kinds[i]);
                d.FirstName = "Mwy" + kinds[i] + i;
                d.LastName = kMwyName;
                family.Add(d);
                sMwyMade.Add(d);
                Sim s = d.Instantiate(home.EntryPoint());
                if (s != null) s.Autonomy.IncrementAutonomyDisabled();
                if (kinds[i] == 'U') d.OccultManager.AddOccultType(Sims3.UI.Hud.OccultTypes.Unicorn, false, false, false);
            }
            bool walks = need > 0f;
            if (walks && kinds[0] == 'U' && MwySim(0) != null && MwySim(1) != null) need = Math.Max(need, MwyGallopNeed(MwySim(0), MwySim(1)));
            string miss = null;
            if (walks) miss = MwyEnds(home, need);
            else
            {
                sMwyYard = sMwyEnd = MwyYard(home);
                if (sMwyYard == Vector3.Invalid) miss = "no open place on the home lot (" + sMwySpots.Count + " looked at)";
            }
            if (miss != null) return miss + "; verdict: SETUP";
            for (int i = 0; i < kinds.Length; i++) line += kinds[i] + " " + MwyPut(MwySim(i), walks, ref all) + ", ";
            if (walks) line += "yard " + MwyAt(sMwyYard) + ", other end " + MwyAt(sMwyEnd) + ", " + MwyFar(sMwyYard, sMwyEnd).ToString("0") + " m apart, ";
            return line + "front of the lot " + MwyAt(home.EntryPoint()) + ", ready " + all;
        }

        static string MwyGone(int want)
        {
            for (int i = 0; i < want; i++) if (MwySim(i) == null || MwySim(i).HasBeenDestroyed || MwySim(i).InteractionQueue == null) return "test animal " + i + " is not there, \"make\" comes first; verdict: SETUP";
            return null;
        }

        // A short wait on the game's clock, at most so many turns of this task.
        static void MwyPause(float minutes)
        {
            DateAndTime t = SimClock.CurrentTime();
            for (int i = 0; i < 20000 && SimClock.ElapsedTime(TimeUnit.Minutes, t) < minutes; i++) Simulator.Sleep(0u);
        }

        static bool MwyLate(DateAndTime since, float minutes) { return SimClock.ElapsedTime(TimeUnit.Minutes, since) >= minutes; }

        static float MwyFar(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return (float)Math.Sqrt(x * x + z * z); }

        // ---- the order of a test animal ----

        static readonly Vector3[] sMwyGoals = new Vector3[2];
        static int sMwyAlong;    // legs still to walk, back and forth between the two places
        static bool sMwyStay;    // the order that only stands there
        static string sMwyWalkEnd = "", sMwyStart = "";

        // A walk in the animal's own task by the game's own DoRoute; with another Sim as the target the order only stands there.
        [DoesntRequireTuning]
        public class MwyWalk : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, MwyWalk>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Walk"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback why) { return a != null && a.SimDescription.LastName == kMwyName; }
            }

            protected override bool Run()
            {
                if (Target != Actor)
                {
                    for (int i = 0; i < 20000 && sMwyStay && !Actor.HasExitReason(ExitReason.Default); i++) Simulator.Sleep(0u);
                    return true;
                }
                for (int i = 0; i < 40 && sMwyAlong > 0 && !Actor.HasExitReason(ExitReason.Canceled); i++)
                {
                    sMwyAlong--;
                    sMwyWalkEnd = MwyLeg(Actor, sMwyGoals[sMwyAlong % 2]);
                    Actor.ClearExitReasons();
                }
                return true;
            }
        }

        // The planned way to within 3 m of a place.
        static Route MwyTo(Sim s, Vector3 to)
        {
            Route r = s.CreateRoute();
            RadialRangeDestination d = new RadialRangeDestination();
            d.mCenterPoint = to;
            d.mfMinRadius = 0f;
            d.mfMaxRadius = 3f;
            r.AddDestination(d);
            r.DoRouteFail = false;
            r.Plan();
            return r;
        }

        static string MwyLeg(Sim s, Vector3 to)
        {
            Route r = MwyTo(s, to);
            if (!r.PlanResult.Succeeded()) return "no way: " + r.PlanResult.mType;
            return s.DoRoute(r) ? "arrived" : "ended early";
        }

        static InteractionInstance MwyNew(Sim s, Sim target) { return MwyWalk.Singleton.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true); }

        static bool MwyOrder(Sim s, Sim target) { return s.InteractionQueue.AddNext(MwyNew(s, target)); }

        static bool MwyRuns(Sim s, Sim target) { return s.InteractionQueue.RunningInteraction != null && s.InteractionQueue.RunningInteraction.Target == target; }

        // Why an order does not run: what the game's own test says to it now, and what the Sim is doing instead.
        static string MwyWhyNot(Sim s, Sim target, bool taken)
        {
            InteractionInstanceParameters asked = MwyNew(s, target).GetInteractionParameters();
            GreyedOutTooltipCallback grey = null;
            string test = MwyWalk.Singleton.Test(ref asked, ref grey).ToString();
            InteractionInstance head = s.InteractionQueue.GetHeadInteraction(), between = s.InteractionQueue.TransitionInteraction;
            Lot lot = s.LotCurrent;
            return " (taken into the queue " + taken + ", still in it " + s.InteractionQueue.HasInteractionOfType(MwyWalk.Singleton) + ", the game's test says " + test + ", " + s.InteractionQueue.Count + " in the queue, first "
                + (head == null ? "none" : head.GetType().Name) + ", in between " + (between == null ? "none" : between.GetType().Name) + ", posture " + (s.Posture == null ? "none" : s.Posture.GetType().Name) + ", exit reasons " + s.ExitReason
                + ", fire on the lot " + (lot != null && lot.IsFireOnLot()) + ", near her " + (lot != null && lot.FireManager != null && lot.FireManager.IsSimNearSource(s)) + ")";
        }

        // Ends every order of the animal and waits until it stands without one.
        static bool MwyRest(Sim s)
        {
            sMwyAlong = 0;
            sMwyStay = false;
            s.InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < 6000; i++)
            {
                if (!s.IsRouting && s.CurrentInteraction == null && s.InteractionQueue.GetHeadInteraction() == null) return true;
                Simulator.Sleep(0u);
            }
            return false;
        }

        // Sends the animal back and forth between the two ends, first to the one that is farther away. Without a way there it is put back into the yard once.
        static bool MwyGo(Sim s)
        {
            bool atEnd = MwyFar(s.Position, sMwyEnd) < MwyFar(s.Position, sMwyYard);
            string back = "";
            Route r = MwyTo(s, atEnd ? sMwyYard : sMwyEnd);
            if (!MwyGround(s.Position) || !r.PlanResult.Succeeded())
            {
                back = " (was at " + MwyAt(s.Position) + ", " + r.PlanResult.mType + ", put back " + GF.PlaceAtGoodLocation(s, MwyNear(sMwyYard), false) + ")";
                MwyPause(0.5f);
                atEnd = false;
            }
            sMwyGoals[0] = atEnd ? sMwyEnd : sMwyYard;
            sMwyGoals[1] = atEnd ? sMwyYard : sMwyEnd;
            sMwyStart = "starts at " + MwyAt(s.Position) + back + ", " + MwyFar(s.Position, sMwyGoals[1]).ToString("0") + " m to go";
            sMwyAlong = 40;
            return MwyOrder(s, s);
        }

        // ---- bigbodypush ----

        static string MwyBodyForce()
        {
            string miss = MwyGone(2);
            if (miss != null) return miss;
            Sim horse = MwySim(0), her = MwySim(1);
            if (!MwyRest(horse) || !MwyRest(her)) return "the horse or the woman does not come to rest; verdict: SETUP";
            Rect r = Route.GetDynamicAvoidanceFootprintRectForAgeSpecies(horse.SimDescription.Age | horse.SimDescription.Species);
            Vector3 at = horse.PositionOnFloor + horse.ForwardVector * 0.9f, off = horse.PositionOnFloor + horse.ForwardVector * 3.5f;
            Vector3 was = horse.Position;
            horse.SimRoutingComponent.StopPushImmunity();
            string line = "a horse reaches " + r.TopLeft.y.ToString("0.00") + " m forward and " + r.BottomRight.y.ToString("0.00") + " m back; place 0.9 m before its middle covered " + MwyCovers(horse, at, 0f) + ", may be pushed " + RoutingComponent.IsSimPushable(her, horse);
            if (!MwyCovers(horse, at, 0f) || !RoutingComponent.IsSimPushable(her, horse)) return line + "; verdict: SETUP";
            // controls: a free place, and an order for this very horse
            her.PushSims(off, 0.6f, false);
            bool free = !MwyAsked(horse);
            sMwyStay = true;
            bool taken = MwyOrder(her, horse);
            DateAndTime since = SimClock.CurrentTime();
            // An order that was refused or thrown out never begins: no use in waiting for it.
            for (int i = 0; i < 6000 && !MwyRuns(her, horse) && !MwyLate(since, 30f) && her.InteractionQueue.HasInteractionOfType(MwyWalk.Singleton); i++) Simulator.Sleep(0u);
            bool runs = MwyRuns(her, horse);
            string whyNot = runs ? "" : MwyWhyNot(her, horse, taken);
            her.PushSims(at, 0.6f, false);
            bool left = !MwyAsked(horse);
            bool rest = MwyRest(her);
            line += "; free place nobody asked " + free + "; order for the horse itself runs " + runs + whyNot + ", not asked " + left;
            if (!free || !runs || !left || !rest || MwyFar(was, horse.Position) > 0.1f) return line + ", at rest " + rest + ", horse moved " + MwyFar(was, horse.Position).ToString("0.0") + " m; verdict: " + (runs && rest ? "WRONG" : "SETUP");
            sMwyWatch = horse.ObjectId.Value;
            sMwyPlanned = -1f;
            int counted = PatchCounters()[kMwyBody + 1];
            // All in one go, so nobody else can have asked the horse: who waits has no door before her, and the game's own search finds nobody within 0.6 m.
            bool before = MwyAsked(horse), within = MwyFar(horse.Position, at) <= 0.6f;
            her.PushSims(at, 0.6f, false);
            bool asked = MwyAsked(horse);
            line += "; asked before the call " + before + ", middle within the game's radius " + within + ", her exit reasons " + her.ExitReason + ", counted by the fix " + (PatchCounters()[kMwyBody + 1] - counted);
            for (int i = 0; i < 20000 && asked && MwyAsked(horse); i++) Simulator.Sleep(0u);
            MwyPause(1f);
            bool clear = !MwyCovers(horse, at, 0f);
            line += "; the horse asked aside " + asked + ", step planned " + sMwyPlanned.ToString("0.0") + " m, moved " + MwyFar(was, horse.Position).ToString("0.0") + " m, place clear " + clear;
            bool on = ShortcutOn("bigbodypush");
            return line + "; verdict: " + (!on ? asked ? "NOBUG" : "BROKEN" : asked && clear ? "FIXED" : "WRONG");
        }

        // ---- bigstep ----

        static string sMwySaw = "";

        // The gait and the order end here, after the walk and not in a "finally". A failure in between ends the whole step; "clean" takes the animals away then.
        static bool MwyAside(Sim s, Sim by, Sim.WalkStyle gait)
        {
            if (!MwyRest(s)) { sMwySaw = "does not come to rest"; return false; }
            s.SimRoutingComponent.RequestWalkStyle(gait);
            bool r = MwyAsideWalk(s, by);
            s.SimRoutingComponent.UnrequestWalkStyle(gait);
            MwyRest(s);
            return r;
        }

        // Asks a walking animal or person aside. False = could not be asked while walking, or made no step. sMwyMin and sMwyMax: the distances the step was planned with.
        static bool MwyAsideWalk(Sim s, Sim by)
        {
            sMwyWatch = s.ObjectId.Value;
            MwyForget();
            if (!MwyGo(s)) { sMwySaw = "walk refused"; return false; }
            Vector3 start = s.Position;
            DateAndTime t = SimClock.CurrentTime();
            bool asked = false;
            for (int i = 0; i < 20000 && !asked && sMwyAlong > 0 && !MwyLate(t, 40f); i++)
            {
                if (s.IsRouting && MwyFar(start, s.Position) > 2f)
                {
                    s.SimRoutingComponent.StopPushImmunity();
                    MwyForget();  // a step at the end of an earlier walk does not count
                    asked = s.SimRoutingComponent.RequestMidRoutePush(by, SimRoutingComponent.PushSimsAwayDistanceMin, SimRoutingComponent.PushSimsAwayDistanceMax);
                }
                if (!asked) Simulator.Sleep(0u);
            }
            float far = 0f;
            t = SimClock.CurrentTime();
            for (int i = 0; i < 20000 && asked && s.SimRoutingComponent.IsInvolvedInPush && !MwyLate(t, 20f); i++)
            {
                if (sMwyPlanned >= 0f) far = Math.Max(far, MwyFar(sMwyFrom, s.Position));
                Simulator.Sleep(0u);
            }
            sMwySaw = sMwyStart + ", asked in mid walk " + asked + ", step of " + sMwyMin.ToString("0.0") + " to " + sMwyMax.ToString("0.0") + " m wanted, planned " + sMwyPlanned.ToString("0.0") + " m, walked " + far.ToString("0.0") + " m" + (asked ? "" : ", last walk " + sMwyWalkEnd);
            return asked && sMwyPlanned >= 0f && far >= 0.3f;
        }

        static void MwyForget()
        {
            sMwyPlanned = -1f;
            sMwyMin = sMwyMax = 0f;
        }

        // Again, at most three times, when there was no room for the longer step at that spot. 1 = planned with min and max, 0 = with other distances, -1 = no answer.
        static int MwyAsideOften(Sim s, Sim by, Sim.WalkStyle gait, float min, float max)
        {
            for (int i = 0; i < 3; i++)
            {
                int narrow = PatchCounters()[kMwyStep + 3];
                if (!MwyAside(s, by, gait)) return -1;
                if (MwyWith(min, max)) return 1;
                if (PatchCounters()[kMwyStep + 3] == narrow) return 0;
            }
            sMwySaw += ", no room for the longer step";
            return -1;
        }

        static bool MwyWith(float min, float max) { return Math.Abs(sMwyMin - min) < 0.01f && Math.Abs(sMwyMax - max) < 0.01f; }

        static string MwyStepForce()
        {
            string miss = MwyGone(3);
            if (miss != null) return miss;
            float min = SimRoutingComponent.PushSimsAwayDistanceMin, max = SimRoutingComponent.PushSimsAwayDistanceMax;
            float horseMin = SimRoutingComponent.PushHorsesAwayDistanceMin, horseMax = SimRoutingComponent.PushHorsesAwayDistanceMax;
            float dogMin = SimRoutingComponent.PushDogsAwayDistanceMin, dogMax = SimRoutingComponent.PushDogsAwayDistanceMax;
            string line = "set for horses " + MwySpan(horseMin, horseMax) + ", for large dogs " + MwySpan(dogMin, dogMax) + ", for people " + MwySpan(min, max);
            if (horseMin <= min || dogMin <= min || horseMax < max || dogMax < max) return line + "; the game's numbers leave nothing to tell apart; verdict: SETUP";
            int horse = MwyAsideOften(MwySim(0), MwySim(1), Sim.WalkStyle.PetWalk, horseMin, horseMax);
            bool horseShort = MwyWith(min, max);
            line += "; horse " + sMwySaw;
            int dog = MwyAsideOften(MwySim(2), MwySim(1), Sim.WalkStyle.PetWalk, dogMin, dogMax);
            bool dogShort = MwyWith(min, max);
            line += "; large dog " + sMwySaw;
            int her = MwyAsideOften(MwySim(1), MwySim(2), Sim.WalkStyle.Walk, min, max);
            line += "; the woman " + sMwySaw;
            if (horse < 0 || dog < 0 || her < 0) return line + "; verdict: SETUP";
            bool on = ShortcutOn("bigstep"), own = horse == 1 && dog == 1;
            return line + "; verdict: " + (her == 0 ? "WRONG" : on ? own ? "FIXED" : "WRONG" : own ? "NOBUG" : horseShort && dogShort ? "BROKEN" : "WRONG");
        }

        static string MwySpan(float min, float max) { return min.ToString("0.0") + " to " + max.ToString("0.0") + " m"; }

        // ---- smallways ----

        delegate bool MwyMeet(RouteContext context, ref List<ObjectGuid> obstacles, bool bForceReplan);
        static readonly MethodInfo sMwyMeet = typeof(SimSteeringAdaptor).GetMethod("HandleEventEncounteredObstacles", kInstAll);
        static readonly FieldInfo sMwyContext = typeof(SteeringAdaptor).GetField("mRouteContext", kInstAll);
        static bool sMwyPushed, sMwyStopped;

        static readonly FieldInfo sMwyActs = typeof(RoutingComponent).GetField("mRouteActions", kInstAll);

        // Does a wait for something in the way stand in its list already? Then the game asks nothing more.
        static bool MwyHeld(RoutingComponent rc)
        {
            System.Collections.IList acts = sMwyActs.GetValue(rc) as System.Collections.IList;
            for (int i = 0; acts != null && i < acts.Count; i++)
            {
                string n = acts[i] == null ? "" : acts[i].GetType().Name;
                if (n == "ObstacleEncounteredRouteInterruptAction" || n == "DestinationObstructedRouteInterruptAction") return true;
            }
            return false;
        }

        // In one go, while the animal gallops: may it be pushed, and does the game stop it for the standing woman?
        static bool MwyAsk(Sim s, Sim inWay, bool unicorn)
        {
            SimRoutingComponent rc = s.SimRoutingComponent;
            Sim.WalkStyle w = rc.CurrentWalkStyle;
            bool gallop = unicorn ? MwyUnicornGait(w) : w == Sim.WalkStyle.PetRun || w == Sim.WalkStyle.PetGallopFaster || w == Sim.WalkStyle.PetGallopFastest;
            FollowRouteAction a = rc.GetCurrentRouteAction() as FollowRouteAction;
            if (!s.IsRouting || !gallop || a == null || a.SteeringAdaptor == null || a.SteeringAdaptor.GetType() != typeof(SimSteeringAdaptor) || rc.ShouldIgnoreAllObstacles || rc.IsInvolvedInPush) return false;
            if (MwyHeld(rc)) return false;
            RouteContext ctx = sMwyContext.GetValue(a.SteeringAdaptor) as RouteContext;
            if (ctx == null || ctx.ActiveRoute == null) return false;
            rc.StopPushImmunity();
            sMwyPushed = rc.CanBePushed;
            List<ObjectGuid> met = new List<ObjectGuid>();
            met.Add(inWay.ObjectId);
            sMwyStopped = ((MwyMeet)Bind(typeof(MwyMeet), a.SteeringAdaptor, sMwyMeet))(ctx, ref met, false); // bind-ok
            sMwySaw = w + ": can be pushed " + sMwyPushed + ", stops for the woman " + sMwyStopped;
            return true;
        }

        static bool MwyGallop(Sim s, Sim inWay, bool unicorn)
        {
            sMwySaw = "does not come to rest";
            if (!MwyRest(s)) return false;
            s.SimRoutingComponent.RequestWalkStyle(Sim.WalkStyle.PetRun);
            bool r = MwyGallopWalk(s, inWay, unicorn);
            s.SimRoutingComponent.UnrequestWalkStyle(Sim.WalkStyle.PetRun);  // not in a "finally", see MwyAside
            MwyRest(s);
            return r;
        }

        static bool MwyGallopWalk(Sim s, Sim inWay, bool unicorn)
        {
            if (!MwyGo(s)) { sMwySaw = "walk refused"; return false; }
            DateAndTime t = SimClock.CurrentTime();
            string gaits = "";
            for (int i = 0; i < 20000 && sMwyAlong > 0 && !MwyLate(t, 60f); i++)
            {
                if (MwyAsk(s, inWay, unicorn)) return true;
                string w = s.IsRouting ? " " + s.SimRoutingComponent.CurrentWalkStyle : "";
                if (w != "" && gaits.IndexOf(w, StringComparison.Ordinal) < 0) gaits += w;
                Simulator.Sleep(0u);
            }
            sMwySaw = "could not be asked while galloping, " + sMwyStart + ", walks left " + sMwyAlong + ", last walk " + sMwyWalkEnd + ", gaits seen" + gaits;
            return false;
        }

        // The dog follows the woman; three of its walks in a row are cut off by the game's own KillRoute, which sets no exit reason. Does the order end?
        static int MwyFollow(Sim dog, Sim her)
        {
            sMwySaw = "does not come to rest";
            if (!MwyRest(dog) || !MwyRest(her)) return -1;
            bool put = GF.PlaceAtGoodLocation(her, MwyNear(sMwyEnd), false);
            bool back = GF.PlaceAtGoodLocation(dog, MwyNear(sMwyYard), false);
            MwyPause(0.5f);
            float far = MwyFar(dog.Position, her.Position);
            sMwySaw = "dog placed " + back + ", woman placed " + put + ", " + far.ToString("0") + " m away";
            if (!back || !put || far < 5f || her.LotCurrent != dog.LotCurrent) return -1;
            Sim.PetFollow order = new Sim.PetFollow.Definition(0.5f, 2f, 60f, null).CreateInstance(her, dog, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Sim.PetFollow;
            if (order == null || !dog.InteractionQueue.AddNext(order)) { sMwySaw += ", follow refused"; return -1; }
            int cut = 0;
            DateAndTime t = SimClock.CurrentTime();
            for (int i = 0; i < 40000 && cut < 3 && (int)sMwyFails.GetValue(order) <= cut && !MwyLate(t, 50f) && dog.InteractionQueue.HasInteraction(order); i++)
            {
                if (dog.IsRouting && dog.RoutingComponent.GetCurrentRouteAction() is FollowRouteAction && (int)sMwyFails.GetValue(order) == cut)  // KillRoute does nothing before the walk itself
                {
                    dog.RoutingComponent.KillRoute(false);
                    cut++;
                    for (int k = 0; k < 4000 && (int)sMwyFails.GetValue(order) < cut && dog.InteractionQueue.HasInteraction(order); k++) Simulator.Sleep(0u);
                    if ((int)sMwyFails.GetValue(order) < cut) break;
                }
                else Simulator.Sleep(0u);
            }
            int fails = (int)sMwyFails.GetValue(order);
            MwyPause(3f);
            bool still = dog.InteractionQueue.HasInteraction(order);
            MwyRest(dog);
            sMwySaw += ", walks cut off " + cut + ", failures in a row " + fails + ", order goes on " + still;
            return cut < 3 || fails < 3 ? -1 : still ? 1 : 0;
        }

        static string MwySmallForce()
        {
            string miss = MwyGone(4);
            if (miss != null) return miss;
            if (!MwyRest(MwySim(2))) return "the woman does not come to rest; verdict: SETUP";
            bool gotHorse = MwyGallop(MwySim(1), MwySim(2), false);
            bool passes = !sMwyPushed && !sMwyStopped;
            string line = "horse " + sMwySaw;
            bool gotUnicorn = MwyGallop(MwySim(0), MwySim(2), true);
            bool held = sMwyPushed && sMwyStopped, free = !sMwyPushed && !sMwyStopped;
            line += "; unicorn (" + MwySim(0).IsUnicorn + ") " + sMwySaw;
            int follow = MwyFollow(MwySim(3), MwySim(2));
            line += "; dog: " + sMwySaw;
            if (!gotHorse || !gotUnicorn || !passes || follow < 0) return line + "; verdict: SETUP";
            bool on = ShortcutOn("smallways");
            return line + "; verdict: " + (held && follow == 1 && !on ? "BROKEN" : free && follow == 0 ? on ? "FIXED" : "NOBUG" : "WRONG");
        }

        // ---- petstairstart ----

        static GameObject MwyPortal(Lot home)
        {
            foreach (Sims3.Gameplay.Abstracts.Door d in home.GetObjects<Sims3.Gameplay.Abstracts.Door>()) if (d.PortalComponent != null && d.PortalComponent.UseStartAnimWhenExitingPortal) return d;
            return null;
        }

        // The question the next walk asks the passage before it, with or without the mark our stair fixes leave there.
        static bool MwyStarts(Sim s, GameObject portal, bool mark)
        {
            PortalAnimateThroughAction a = new PortalAnimateThroughAction(s, s.CreateRoute(), portal, portal.Position);
            if (mark) sSchExitOf[s.ObjectId.Value] = a;
            bool r = a.UseStartAnimWhenExitingPortal;
            sSchExitOf.Remove(s.ObjectId.Value);
            return r;
        }

        static string MwyStairForce()
        {
            string miss = MwyGone(3);
            if (miss != null) return miss;
            GameObject portal = MwyPortal(Household.ActiveHousehold.LotHome);
            if (portal == null) return "no door on the home lot; verdict: SETUP";
            bool plain = MwyStarts(MwySim(0), portal, false), her = MwyStarts(MwySim(2), portal, true);
            bool dog = MwyStarts(MwySim(0), portal, true), horse = MwyStarts(MwySim(1), portal, true);
            string line = "start animation: dog without a mark " + plain + "; with the mark: woman " + her + ", dog " + dog + ", horse " + horse;
            if (!plain || her) return line + "; verdict: SETUP";
            bool on = ShortcutOn("petstairstart");
            return line + "; verdict: " + (dog && horse ? on ? "FIXED" : "NOBUG" : dog || horse || on ? "WRONG" : "BROKEN");
        }

        public static object BigBodyPushCheck(string what) { return MwyCheck("bigbodypush", what, kMwyBody, delegate { return MwyMake("HW", 0f); }, MwyBodyForce); }
        public static object BigStepCheck(string what) { return MwyCheck("bigstep", what, kMwyStep, delegate { return MwyMake("HWD", 8f); }, MwyStepForce); }
        public static object SmallWaysCheck(string what) { return MwyCheck("smallways", what, kMwySmall, delegate { return MwyMake("UHWD", 8f); }, MwySmallForce); }
        public static object PetStairStartCheck(string what) { return MwyCheck("petstairstart", what, kMwyStair, delegate { return MwyMake("DHW", 0f); }, MwyStairForce); }
    }
}
