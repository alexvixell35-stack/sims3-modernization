using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI;
using GF = Sims3.Gameplay.GlobalFunctions;

namespace Ts3Fixes
{
    // Harness check of PetStepsKnow.cs and PetDoorReact.cs (docs/12782). "make": the test animals and women, members of the played family for the time of the test.
    // "force": finds steps outdoors that a grown cat may walk and a kitten may not (the home lot first, then the nearest lots), puts them there and asks the game's own
    // test, or lets the kitten walk. "clean" takes all away. All three run in a task of their own: ask again until the answer is there. Nothing of the clock, the weather
    // or the family is changed; one door of the home is locked for the walk of the cat and opened again.
    public static partial class Fixes
    {
        delegate string PflStep();
        delegate InteractionTestResult PflAsk(InteractionDefinition def, Sim actor, IGameObject target, InteractionInstanceParameters p);

        static readonly List<SimDescription> sPflMade = new List<SimDescription>();
        static readonly List<Lot> sPflAll = new List<Lot>();
        static string sPflSaid = "", sPflAsked = "", sPflCleanKey, sPflWhy = "";
        static bool sPflBusy;
        static Vector3 sPflLow, sPflTop, sPflDir;
        static Lot sPflLot;
        static int sPflTried;
        static int sPflEnd;        // the place where the last planned walk ends, kPflNone when there is none
        static string sPflFalse;   // the game's planner brings the kitten to a place the list calls out of reach
        static int sPflJudged;     // porches the planner was asked about
        static bool sPflNeedDoor;  // petdoorreact: the lot must have a door that is not on the way up
        // read by the hooks of PetDoorReact.cs for the one animal that walks
        static ulong sPwdTest;
        static ObjectGuid sPwdDoor;
        static float sPwdAwayAt;
        static int sPwdRefused, sPwdLeft;  // doors that refused it in the plan; doors left when the game chooses one (-1: it never came to that)
        static bool sPwdListed;            // the door locked for the test is among the first
        // the walk
        static Vector3 sPwdGoal;
        static Lot sPwdLot;
        static int[] sPwdRooms;
        static Door sPwdExtra, sPwdLocked;
        static CommonDoor.tLock sPwdOld;
        static string sPwdPlan;
        static int sPwdState;  // 1 walking, 2 done

        static Sim PflSim(int i) { return i < sPflMade.Count ? sPflMade[i].CreatedSim : null; }

        static object PflCheck(string sw, string what, int slot, PflStep make, PflStep force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                return head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            }
            if (sPflBusy)
            {
                if (what == "clean") sPflCleanKey = key;
                return head + "running";
            }
            if (sPflAsked == key) return head + sPflSaid;  // asked again: the same answer
            if (what != "make" && what != "force" && what != "clean") return head + "make, force, clean or result";
            sPflBusy = true;
            PflStep step = what == "make" ? make : what == "force" ? force : PflClean;
            Simulator.AddObject(new LoopTask(delegate { PflRun(head, key, what, slot, step); }));
            return head + "running";
        }

        static void PflRun(string head, string key, string what, int slot, PflStep step)
        {
            string r = "stopped";
            try
            {
                if (what == "make") PflClean();
                if (what == "force") for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                r = step();
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally
            {
                PwdUnlock();
                sPwdTest = 0uL;
                sPflSaid = r;
                sPflAsked = key;
                if (sPflCleanKey != null)
                {
                    sPflAsked = sPflCleanKey;
                    sPflCleanKey = null;
                    sPflSaid = PflClean();
                }
                sPflBusy = false;
            }
            DiagLine(head + r);
        }

        static void PwdUnlock()
        {
            Door d = sPwdLocked;
            sPwdLocked = null;
            if (d != null && !d.HasBeenDestroyed) d.SetLockType(sPwdOld);
        }

        static string PflClean()
        {
            int bad = 0, n = sPflMade.Count;
            string who = "";
            for (int i = 0; i < n; i++)
                try
                {
                    SimDescription d = sPflMade[i];
                    Sim s = d.CreatedSim;
                    if (s != null && s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                    ulong id = d.SimDescriptionId;
                    if (d.IsValidDescription) d.Dispose(true, false, false);
                    MiniSimDescription.RemoveMSD(id);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; who += " " + e.GetType().Name + " " + e.Message; }
            sPflMade.Clear();
            sPflAll.Clear();
            sPflLot = sPwdLot = null;
            sPwdExtra = null;
            sPflNeedDoor = false;
            return "taken away " + n + ", failed " + bad + who;
        }

        static SimDescription PflBeing(char kind)
        {
            if (kind == 'W') return Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            return GeneticsPet.MakeRandomPet(kind == 'K' ? CASAgeGenderFlags.Child : CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, kind == 'H' ? CASAgeGenderFlags.Horse : CASAgeGenderFlags.Cat);
        }

        // K kitten, C grown cat, W woman, H horse.
        static string PflMake(string kinds)
        {
            Household family = Household.ActiveHousehold;
            Lot home = family == null ? null : family.LotHome;
            if (home == null) return "the played family has no home; verdict: SETUP";
            string line = "";
            bool all = true;
            for (int i = 0; i < kinds.Length; i++)
            {
                SimDescription d = PflBeing(kinds[i]);
                d.FirstName = "Pfl" + kinds[i] + i;
                d.LastName = "Pfltester";
                family.Add(d);
                sPflMade.Add(d);
                Sim s = d.Instantiate(home.EntryPoint());
                if (s != null) s.Autonomy.IncrementAutonomyDisabled();
                bool ok = s != null && PflKind(s) == (kinds[i] == 'K' ? 0 : kinds[i] == 'H' ? 1 : kinds[i] == 'C' ? 4 : -1);
                all &= ok;
                line += kinds[i] + " " + ok + ", ";
            }
            return line + "ready " + all;
        }

        static string PflGone(int want)
        {
            for (int i = 0; i < want; i++) if (PflSim(i) == null || PflSim(i).HasBeenDestroyed || PflSim(i).InteractionQueue == null) return "test Sim " + i + " is not there, \"make\" comes first; verdict: SETUP";
            return null;
        }

        static void PflPause(float minutes)
        {
            DateAndTime t = SimClock.CurrentTime();
            for (int i = 0; i < 20000 && SimClock.ElapsedTime(TimeUnit.Minutes, t) < minutes; i++) Simulator.Sleep(0u);
        }

        static RoutePlanResultType PflPlan(Sim s, Vector3 to, Lot lot, int[] rooms)
        {
            Route r = s.CreateRoute();
            r.ExecutionFromNonSimTaskIsSafe = true;
            r.PlanToPointRadius(to, 1f, RouteOrientationPreference.NoPreference, lot.LotId, rooms);
            RoutePlanResultType t = r.PlanResult.mType;
            Vector3 pt;
            sPflEnd = kPflNone;
            if (t == RoutePlanResultType.Succeeded && r.GetDestPoint(out pt))
            {
                LotLocation l = LotLocation.Invalid;
                if (World.GetLotLocation(new Vector3(pt.x, pt.y + 0.3f, pt.z), ref l) == lot.LotId) sPflEnd = PflPlace(l.mRoom, l.mLevel, pt);
            }
            r.Dispose();
            return t;
        }

        // The kitten's planned walk from the ground up to sPflTop. The game's planner judges the list: where it gets, the list must not say "out of reach".
        // Looked at where the walk ends, because the radius may also reach the ground beside a low porch.
        static RoutePlanResultType PflPlanUp(Lot lot)
        {
            sPflJudged++;
            RoutePlanResultType t = PflPlan(PflSim(0), sPflTop, lot, null);
            if (t != RoutePlanResultType.Succeeded || sPflFalse != null || PflPlace(PflSim(0)) != kPflOut) return t;
            sPflLots[0].Remove(lot.LotId);  // without ways learned by a walk
            if (PflOf(lot, 0, PflSim(0)).Apart(kPflOut, sPflEnd)) sPflFalse = "the planner brings the kitten from the ground to place " + sPflEnd + " near " + sPflTop + ", which is called out of reach";
            return t;
        }

        static int PflNearHome(Lot a, Lot b)
        {
            Vector3 h = Household.ActiveHousehold.LotHome.Position;
            return (a.Position - h).LengthSqr().CompareTo((b.Position - h).LengthSqr());
        }

        // Steps outdoors, from the ground to a porch or deck, that the cat may walk and the kitten may not. 0 kitten, 1 cat.
        static bool PflFind()
        {
            sPflAll.Clear();
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot) sPflAll.Add(l);
            sPflAll.Sort(PflNearHome);
            sPflTried = 0;
            sPflWhy = "";
            sPflFalse = null;
            sPflJudged = 0;
            for (int i = 0; i < sPflAll.Count && sPflTried < 20; i++)
            {
                if (PflTryLot(sPflAll[i])) return true;
                if (sPflFalse != null) return false;
                if (i % 5 == 4) Simulator.Sleep(0u);
            }
            return false;
        }

        static bool PflTryLot(Lot lot)
        {
            Stairs[] steps = lot.GetObjects<Stairs>();
            if (steps.Length == 0 || lot.GetObjects<Door>().Length == 0) return false;
            for (int i = 0; i < steps.Length && i < 6 && sPflTried < 20; i++)
            {
                int porch;
                bool top = PflAtSteps(steps[i], out porch);
                if (porch == kPflNone) continue;
                sPflTried++;
                sPflLot = lot;
                if (!top) { sPflWhy = "last steps: no room on the porch for the woman"; continue; }
                PflStand(0, sPflLow);
                PflStand(1, sPflLow - sPflDir * 1f);
                PflPause(1f);
                RoutePlanResultType k = PflPlanUp(lot), c = PflPlan(PflSim(1), sPflTop, lot, null);
                sPflWhy = "last kitten " + k + ", cat " + c;
                if (sPflFalse != null) return false;
                if (k == RoutePlanResultType.FailedBecauseDestinationPortalLocked && c == RoutePlanResultType.Succeeded && PflPlace(PflSim(0)) == kPflOut)
                {
                    if (!PflOf(lot, 0, PflSim(0)).Apart(kPflOut, porch) || PflSim(4) != null && !PflOf(lot, 1, PflSim(4)).Apart(kPflOut, porch)) sPflWhy += ", another way joins porch and ground";
                    else if (sPflNeedDoor && !PwdPick(lot, porch)) sPflWhy += ", no door off the way";
                    else return true;
                }
            }
            return false;
        }

        // Steps from the ground to another floor outdoors: where to stand below and above. The place above, or kPflNone for other steps; false when there is no room above.
        static bool PflAtSteps(Stairs st, out int porch)
        {
            int[] e = PflEnds(st);
            porch = e[0] != kPflOut || e[1] >= 64 || e[1] <= kPflOut ? kPflNone : e[1];
            if (porch == kPflNone) return false;
            Vector3[] at = st.GetPortalOpenings();
            sPflDir = at[1] - at[0];
            sPflDir.y = 0f;
            sPflDir = sPflDir.Normalize();
            sPflLow = at[0] - sPflDir * 1f;
            return PflTopAt(at[1], sPflDir, porch);
        }

        // More porches near by, one of each lot, for the planner to judge the list by. Last, because it moves the places to stand.
        static void PflJudge()
        {
            int most = sPflJudged + 10;
            for (int i = 0; i < sPflAll.Count && i < 40 && sPflJudged < most && sPflFalse == null; i++)
            {
                Simulator.Sleep(0u);
                if (sPflAll[i] == sPflLot) continue;
                Stairs[] steps = sPflAll[i].GetObjects<Stairs>();
                for (int n = 0; n < steps.Length && n < 6; n++)
                {
                    int porch;
                    if (!PflAtSteps(steps[n], out porch) || !PflOf(sPflAll[i], 0, PflSim(0)).Apart(kPflOut, porch)) continue;
                    PflStand(0, sPflLow);
                    PflPause(1f);
                    PflPlanUp(sPflAll[i]);
                    break;
                }
            }
        }

        // A point beyond the steps that is still on the porch, not behind the front wall.
        static bool PflTopAt(Vector3 slot, Vector3 dir, int porch)
        {
            for (float d = 1f; d >= 0.5f; d -= 0.25f)
            {
                sPflTop = slot + dir * d;
                LotLocation l = LotLocation.Invalid;
                World.GetLotLocation(new Vector3(sPflTop.x, sPflTop.y + 0.3f, sPflTop.z), ref l);
                if (l.mRoom <= 0 && PflPlace(l.mRoom, l.mLevel, sPflTop) == porch) return true;
            }
            return false;
        }

        // A door between two places that is not on the kitten's way from the ground to the porch.
        static bool PwdPick(Lot lot, int porch)
        {
            sPwdExtra = null;
            Door[] doors = lot.GetObjects<Door>();
            for (int i = 0; i < doors.Length && sPwdExtra == null; i++)
            {
                int[] e = PflEnds(doors[i]);
                if (e.Length >= 2 && e[0] != kPflNone && e[1] != kPflNone && e[0] != e[1] && !PwdOnWay(PflOf(lot, 0, PflSim(0)), doors[i], kPflOut, porch)) sPwdExtra = doors[i];
            }
            return sPwdExtra != null;
        }

        static void PflStand(int i, Vector3 at)
        {
            Sim s = PflSim(i);
            s.InteractionQueue.CancelAllInteractions();
            s.SetPosition(at);
        }

        // ---- petstepsknow: 0 kitten, 1 cat, 2 woman, 3 the woman on the porch, 4 horse ----
        static PflAsk sPflAsk;

        static bool PflMay(Sim actor, IGameObject target, bool free) { return PflMay(actor, target, free, PetStartleReactionType.CatDogCurious); }

        static bool PflMay(Sim actor, IGameObject target, bool free, PetStartleReactionType how)
        {
            if (sPflAsk == null)
            {
                MethodInfo m = typeof(InteractionDefinitionUtilities).GetMethod("CommonTests", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                sPflAsk = (PflAsk)Bind(typeof(PflAsk), null, m);  // bind-ok
            }
            InteractionDefinition def = new Sim.PetStartle.Definition(how, how == PetStartleReactionType.HorsePanic, false);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, target), actor, new InteractionPriority(free ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), free, true);
            InteractionTestResult r = sPflAsk(def, actor, target, p);
            if (r != InteractionTestResult.Pass && r != InteractionTestResult.Common_DisallowedInRoom) sPflWhy += " " + actor.FirstName + " " + r;
            return r == InteractionTestResult.Pass;
        }

        // A walk taught the kitten's list a way: is it still known when the list is worked out again?
        static bool PflKept(int porch)
        {
            PflLot g = PflOf(sPflLot, 0, PflSim(0));
            g.Learn(kPflOut, porch);
            g.At = SimClock.CurrentTicks + 1;  // as if the hour was over
            PflLot again = PflOf(sPflLot, 0, PflSim(0));
            bool kept = again != g && !again.Apart(kPflOut, porch);
            sPflLots[0].Remove(sPflLot.LotId);
            return kept;
        }

        // Only an extra line: these floors were found by the same measuring that joins them, so what it misses is not seen here but by PflPlanUp.
        // A raised floor that runs level into the ground: from its high end the kitten may choose the woman on the ground. Null when no lot near has one it can walk off.
        static string PflSlope(out bool wrong)
        {
            int seen = 0;
            wrong = false;
            for (int i = 0; i < sPflAll.Count && i < 40 && seen < 5; i++)
            {
                Simulator.Sleep(0u);
                if (!PflSlopeAt(sPflAll[i])) continue;
                seen++;
                PflPause(1f);
                if (PflPlace(PflSim(0)) == kPflOut || PflPlace(PflSim(2)) != kPflOut || PflPlan(PflSim(0), PflSim(2).Position, sPflAll[i], null) != RoutePlanResultType.Succeeded) continue;
                bool may = PflMay(PflSim(0), PflSim(2), true);
                wrong = !may;
                return "a floor that runs level into the ground: kitten on its high end, woman on the ground " + may;
            }
            return "a floor that runs level into the ground: not tested, seen " + seen;
        }

        static bool PflSlopeAt(Lot lot)
        {
            PflFlat f;
            PflOf(lot, 0, PflSim(0));
            if (!sPflFlats.TryGetValue(lot.LotId, out f) || f.Places.Count == 0) return false;
            Vector3 dir = f.Low - f.High;
            dir.y = 0f;
            dir = dir.Normalize();
            Vector3 down = f.Low + dir * 1.5f;
            down.y = World.GetTerrainHeight(down.x, down.z);
            PflStand(0, f.High);
            PflStand(2, down);
            return true;
        }

        static string PflForce()
        {
            string miss = PflGone(5);
            if (miss != null) return miss;
            bool found = PflFind();
            if (sPflFalse != null) return sPflFalse + "; verdict: WRONG";
            if (!found) return "no steps outdoors a cat may walk and a kitten may not, tried " + sPflTried + ", " + sPflWhy + "; verdict: SETUP";
            sPflWhy = "";
            Sim kitten = PflSim(0), cat = PflSim(1), woman = PflSim(2), up = PflSim(3), horse = PflSim(4);
            PflStand(3, sPflTop);
            PflStand(2, sPflLow - sPflDir * 2f);
            PflStand(4, sPflLow - sPflDir * 3.5f);
            PflPause(1f);
            string ground = "kitten and horse on the ground " + (PflPlace(kitten) == kPflOut && PflPlace(horse) == kPflOut) + ", woman on the porch " + (PflPlace(up) > kPflOut && PflPlace(up) < 64);
            if (ground.IndexOf("False", StringComparison.Ordinal) >= 0) return ground + "; verdict: SETUP";
            sPflLots[0].Remove(sPflLot.LotId);
            sPflLots[1].Remove(sPflLot.LotId);
            sPflFlats.Remove(sPflLot.LotId);
            int built = PatchCounters()[kPfl + 3];
            sPflTileUs = 0u;
            sPflTiles = 0;
            bool k = PflMay(kitten, up, true), h = PflMay(horse, up, true);
            bool grown = PflMay(cat, up, true) && PflMay(woman, up, true), same = PflMay(kitten, cat, true), order = PflMay(kitten, up, false), flee = PflMay(horse, up, true, PetStartleReactionType.HorsePanic);
            string cost = PatchCounters()[kPfl + 3] - built + " lots worked out for 7 questions, the last with " + sPflPortals + " doors and steps in " + sPflUs + " us, and once " + sPflTiles + " floor tiles in " + sPflTileUs + " us";
            PflStand(0, sPflTop - sPflDir * 0.5f);  // as if carried: the room number stays 0
            PflPause(1f);
            bool raised = PflPlace(kitten) == PflPlace(up), carried = PflMay(kitten, up, true), down = PflMay(kitten, woman, true);
            bool kept = PflKept(PflPlace(up)), wrong;
            string slope = PflSlope(out wrong);
            PflJudge();
            string judge = sPflFalse ?? "planner asked at " + sPflJudged + " porches, no way up that the list denies";
            string line = ground + "; the kitten's walk up fails at the steps, the cat's works; free choice of the woman on the porch: kitten " + k + ", horse " + h + ", cat and woman " + grown
                + ", kitten and cat on the ground " + same + ", player's order " + order + ", the horse may shy at her " + flee + "; kitten carried up (" + raised + "): woman on the porch " + carried + ", on the ground " + down + "; a way learned is kept " + kept + "; " + judge + "; " + slope + "; " + cost + sPflWhy;
            bool controls = grown && same && order && flee && raised && carried && kept && !wrong && sPflFalse == null;
            return line + "; verdict: " + (!controls ? "WRONG" : k && h && down ? "BROKEN" : !k && !h && !down ? "FIXED" : "WRONG");
        }

        public static object PetStepsKnowCheck(string what) { return PflCheck("petstepsknow", what, kPfl, delegate { return PflMake("KCWWH"); }, PflForce); }

        // ---- petdoorreact: 0 kitten, 1 cat ----
        // The walk runs in the animal's own task, as every walk of the game.
        [DoesntRequireTuning]
        public class PwdWalk : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, PwdWalk>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Walk"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return a == target; }
            }

            protected override bool Run()
            {
                try { PwdWalkNow(Actor); }
                finally { sPwdState = 2; }
                return true;
            }
        }

        static void PwdWalkNow(Sim s)
        {
            Route r = s.CreateRoute();
            r.PlanToPointRadius(sPwdGoal, 1f, RouteOrientationPreference.NoPreference, sPwdLot.LotId, sPwdRooms);
            sPwdPlan = r.PlanResult.mType.ToString();
            sPwdRefused = s.SimRoutingComponent.LockedDoorsDuringPlan.Count;
            sPwdListed = sPwdLocked != null && s.SimRoutingComponent.LockedDoorsDuringPlan.Contains(sPwdLocked);
            if (sPwdExtra != null && !s.SimRoutingComponent.LockedDoorsDuringPlan.Contains(sPwdExtra)) s.SimRoutingComponent.LockedDoorsDuringPlan.Add(sPwdExtra);
            r.DoRouteFail = true;
            s.DoRoute(r);
        }

        static bool PwdGo(Sim s, float minutes)
        {
            s.InteractionQueue.CancelAllInteractions();
            PflPause(1f);
            sPwdPlan = "none";
            sPwdDoor = ObjectGuid.InvalidObjectGuid;
            sPwdAwayAt = -1f;
            sPwdRefused = sPwdLeft = -1;
            sPwdListed = false;
            sPwdState = 1;
            sPwdTest = s.ObjectId.Value;
            if (!s.InteractionQueue.AddNext(PwdWalk.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) return false;
            DateAndTime t = SimClock.CurrentTime();
            for (int i = 0; i < 100000 && sPwdState != 2 && SimClock.ElapsedTime(TimeUnit.Minutes, t) < minutes; i++) Simulator.Sleep(0u);
            sPwdTest = 0uL;
            return sPwdState == 2;
        }

        // A door of the home that is the only way into a room, nobody in there, and the cat can walk in from where it stands.
        static bool PwdRoom(Lot home, Sim cat)
        {
            Door[] doors = home.GetObjects<Door>();
            sPflWhy = doors.Length + " doors";
            int tried = 0;
            for (int i = 0; i < doors.Length && tried < 12; i++)
            {
                int[] rooms = doors[i].GetRoomConnections();
                if (doors[i].LockType != CommonDoor.tLock.Anybody || rooms.Length < 2 || rooms[0] == rooms[1]) continue;
                for (int n = 0; n < 2; n++)
                {
                    int room = rooms[n];
                    if (room <= 0 || room == 36863 || home.GetObjectsInRoom<IPortalConnectionObject>(room).Count != 1 || home.GetObjectsInRoom<Sim>(room).Count != 0) continue;
                    Vector3[] at = doors[i].GetPortalOpenings();
                    for (int m = 0; m < at.Length; m++)
                    {
                        if (World.GetRoomId(at[m]) != room) continue;
                        Vector3 into = at[m] - doors[i].Position;
                        into.y = 0f;
                        sPwdGoal = at[m] + into.Normalize() * 0.5f;
                        sPwdRooms = new int[] { room };
                        tried++;
                        RoutePlanResultType t = PflPlan(cat, sPwdGoal, home, sPwdRooms);
                        sPflWhy = doors.Length + " doors, tried " + tried + ", last " + t;
                        if (t != RoutePlanResultType.Succeeded) break;
                        sPwdLocked = doors[i];
                        sPwdOld = doors[i].LockType;
                        sPwdLot = home;
                        return true;
                    }
                }
            }
            return false;
        }

        static string PwdForce()
        {
            string miss = PflGone(2);
            if (miss != null) return miss;
            sPflNeedDoor = true;
            bool found = PflFind();
            if (sPflFalse != null) return sPflFalse + "; verdict: WRONG";
            if (!found) return "no steps outdoors a cat may walk and a kitten may not, on a lot with a door off that way, tried " + sPflTried + ", " + sPflWhy + "; verdict: SETUP";
            Sim kitten = PflSim(0), cat = PflSim(1);
            sPwdGoal = sPflTop;
            sPwdLot = sPflLot;
            sPwdRooms = null;
            bool ended = PwdGo(kitten, 120f);
            bool wrong = sPwdDoor != ObjectGuid.InvalidObjectGuid;
            sPwdExtra = null;
            string line = "kitten at the steps: plan " + sPwdPlan + ", ended " + ended + ", blamed a door " + wrong;
            if (!ended || sPwdPlan != "FailedBecauseDestinationPortalLocked") return line + "; verdict: SETUP";
            // the cat and a door that is truly in its way
            Lot home = Household.ActiveHousehold.LotHome;
            cat.InteractionQueue.CancelAllInteractions();
            GF.PlaceAtGoodLocation(cat, new World.FindGoodLocationParams(home.EntryPoint()), false);
            PflPause(1f);
            if (!PwdRoom(home, cat)) return line + "; no room of the home with one door the cat can walk into, " + sPflWhy + "; verdict: SETUP";
            Door door = sPwdLocked;
            float before = (cat.Position - door.Position).Length();
            door.SetLockType(CommonDoor.tLock.Nobody);
            PflPause(1f);
            bool over = PwdGo(cat, 120f);
            bool right = sPwdDoor == door.ObjectId;
            float there = sPwdAwayAt >= 0f ? sPwdAwayAt : (cat.Position - door.Position).Length();
            PwdUnlock();
            bool came = there <= kPwdAtDoor;
            line += "; cat and a locked room: plan " + sPwdPlan + ", ended " + over + ", doors that refused it " + sPwdRefused + " (that door among them " + sPwdListed + "), left to choose from " + sPwdLeft
                + ", walked to " + (sPwdDoor == ObjectGuid.InvalidObjectGuid ? "no door" : right ? "that door" : "another door") + ", sent away from it " + (sPwdAwayAt >= 0f) + ", took that door " + right + ", stood at it " + came + " (from " + before.ToString("0.0") + " m to " + there.ToString("0.0") + " m)";
            if (before <= kPwdAtDoor + 0.5f || !over || sPwdPlan != "FailedBecauseDestinationPortalLocked") return line + "; verdict: SETUP";
            return line + "; verdict: " + (wrong ? "BROKEN" : right && came ? "FIXED" : "WRONG");
        }

        public static object PetDoorReactCheck(string what) { return PflCheck("petdoorreact", what, kPwd, delegate { return PflMake("KC"); }, PwdForce); }
    }
}
