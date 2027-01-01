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
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of PetChoices.cs (docs/12741). Real: EA's own tests, a horse's and a kitten's failed way to the next floor of the home lot, EA's list of
    // choices, EA's lying down, EA's whole bottle feeding. Forced: the Sims (added to the family, without free will), the labour moodlet, the favourite spot and
    // its chance, and for jigsecond the first place of the meeting spot. "clean" takes all of it away.
    public static partial class Fixes
    {
        delegate string PetChStep(string what, Sim me);

        static readonly List<SimDescription> sPetChMade = new List<SimDescription>();
        static Sim sPetChA, sPetChB, sPetChPet;
        static InteractionInstance sPetChOrder;
        static string sPetChSaid, sPetChSaidFor;  // an answer once given is given again until the next other word
        static readonly Vector3[] sPetChSpots = new Vector3[2];
        static string sPetChWhy;
        static bool sPetChChanceSet;
        static float sPetChChance;
        static Vector3 sPetChStood;
        static bool sPetChKickStays;

        static object PetChCheck(string sw, string what, int slot, PetChStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") { sPetChSaid = null; PetChAway(); line += "taken away"; }
                else if (me == null || me.LotHome == null || me.Household == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (!GameUtils.IsInstalled(ProductVersion.EP5)) line += "Pets is not installed; verdict: SETUP";
                else if (sPetChSaid != null && sPetChSaidFor == sw + what) return sPetChSaid;
                else
                {
                    sPetChSaid = null;
                    line += step(what, me);
                    if (line.IndexOf("verdict: SETUP", StringComparison.Ordinal) < 0) { sPetChSaid = line; sPetChSaidFor = sw + what; }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static void PetChZero(int slot) { int[] c = PatchCounters(); for (int i = 0; i < 8; i++) c[slot + i] = 0; }

        static string PetChVerdict(string sw, int slot, bool bad, bool good)
        {
            int[] c = PatchCounters();
            return "; verdict: " + (c[slot + 2] != 0 ? "WRONG" : bad && !ShortcutOn(sw) && c[slot] > 0 && c[slot + 1] == 0 ? "BROKEN"
                : good && ShortcutOn(sw) && c[slot + 1] > 0 && c[slot] == 0 ? "FIXED" : "WRONG");
        }

        // Free ground outside on the home lot.
        static bool PetChPut(Sim s, Lot home)
        {
            Vector3 from = home.EntryPoint(), pos, fwd;
            for (int r = 0; r <= 40; r += 4)
                for (int k = 0; k < (r == 0 ? 1 : 8); k++)
                {
                    Vector3 p = from + new Vector3(r * (float)Math.Cos(k * Math.PI / 4), 0f, r * (float)Math.Sin(k * Math.PI / 4));
                    if (LotManager.GetLotAtPoint(p) != home) continue;
                    p.y = World.GetTerrainHeight(p.x, p.z);
                    World.FindGoodLocationParams f = new World.FindGoodLocationParams(p);
                    f.RequiredRoomID = 0;
                    f.MaximumSearchRadius = 4f;
                    if (!World.FindGoodLocation(s.ObjectId, f, out pos, out fwd) || LotManager.GetLotAtPoint(pos) != home) continue;
                    int level;
                    PetChPlace(pos, out level);
                    if (level != 0) continue;
                    s.SetPosition(pos);
                    s.SetForward(fwd);
                    return true;
                }
            return false;
        }

        static Sim PetChMake(Sim me, CASAgeGenderFlags age, CASAgeGenderFlags species)
        {
            SimDescription d = species == CASAgeGenderFlags.Human ? Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue)
                : GeneticsPet.MakeRandomPet(age, CASAgeGenderFlags.Female, species);
            if (d == null) return null;
            d.FirstName = "Case" + sPetChMade.Count; d.LastName = "Choice";
            me.Household.Add(d);
            sPetChMade.Add(d);
            Sim s = d.Instantiate(me.LotHome.EntryPoint());
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.Motives.MaxEverything();
            return PetChPut(s, me.LotHome) ? s : null;
        }

        static void PetChAway()
        {
            sPetChTest = null;
            sPetChTestTalk = null;
            sPetChTestEnd = null;
            if (sPetChChanceSet) { PetManager.kChanceToUseFavoriteSurfaceOrFloorSpot = sPetChChance; sPetChChanceSet = false; }
            foreach (SimDescription d in sPetChMade)
            {
                Sim s = d.CreatedSim;
                if (s != null && !s.HasBeenDestroyed)
                {
                    PetSurfacePosture lies = s.Posture as PetSurfacePosture;
                    GameObject under = lies == null ? null : lies.Container as PetSurfacePosture.PetSurfaceFloorJig;
                    s.InteractionQueue.CancelAllInteractions();
                    s.UnParent();
                    s.Destroy();
                    if (under != null && !under.HasBeenDestroyed) under.Destroy();
                }
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose(true, false, false);
            }
            sPetChMade.Clear();
            sPetChA = sPetChB = sPetChPet = null;
            sPetChOrder = null;
            sPetChFar.Clear();
            sPetChBed.Clear();
        }

        static bool PetChThere(Sim s, Sim me) { return s != null && !s.HasBeenDestroyed && s.LotCurrent == me.LotHome; }
        static bool PetChWaits(Sim s) { return sPetChOrder != null && (s.InteractionQueue.HasInteraction(sPetChOrder) || s.InteractionQueue.IsRunning(sPetChOrder, true)); }

        // Places in rooms of the home lot on another floor, where this person can stand and where the animal's way ends at stairs it may not use.
        static int PetChFloors(Sim person, Sim animal, Lot home, int wanted)
        {
            int found = 0, rooms = 0, asked = 0, level = 0;
            string other = "";
            List<int> seen = new List<int>();
            foreach (GameObject o in home.GetObjects<GameObject>())
            {
                if (found == wanted || asked >= 24) break;
                if (o is Sim || o.RoomId <= 0 || o.Level == animal.Level || found > 0 && o.Level != level) continue;
                int room = o.Level * 1000 + o.RoomId, times = 0;
                foreach (int r in seen) if (r == room) times++;
                if (times >= 4) continue;
                seen.Add(room);
                if (times == 0) rooms++;
                World.FindGoodLocationParams f = new World.FindGoodLocationParams(o.Position);
                f.RequiredRoomID = o.RoomId;
                f.MaximumSearchRadius = 4f;
                Vector3 pos, fwd;
                int at;
                if (!World.FindGoodLocation(person.ObjectId, f, out pos, out fwd) || PetChPlace(pos, out at) != home.LotId || at != o.Level) continue;
                if (found == 1 && (pos - sPetChSpots[0]).Length() < 1.5f) continue;
                asked++;
                Route way = animal.CreateRoute();
                RoutePlanResult res = way.PlanToPointRadialRange(pos, 0.3f, 1.5f);
                if (res.mType != RoutePlanResultType.FailedBecauseDestinationPortalLocked) { other = ", another way ended as " + res.mType; continue; }
                level = o.Level;
                sPetChSpots[found++] = pos;
            }
            sPetChWhy = "rooms on another floor " + rooms + ", places asked " + asked + ", shut for the animal " + found + other;
            return found;
        }

        // ---- foallabour: make, force, clean --------------------------------------------------------------------------------

        static bool PetChAsks(bool own)
        {
            return Sim.BottleFeedFoal.FoalActor_Singleton.CreateInstance(sPetChA, sPetChPet, new InteractionPriority(own ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), own, true).Test();
        }

        // The person's half, as BeginSocialInteraction gives it to her.
        static bool PetChHalf()
        {
            return new SocialInteractionB.Definition(null, "bottle", false).CreateInstance(sPetChPet, sPetChA, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, true).Test();
        }

        static string PetChFoalStep(string what, Sim me)
        {
            if (what == "make")
            {
                PetChAway();
                sPetChA = PetChMake(me, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Human);
                sPetChPet = PetChMake(me, CASAgeGenderFlags.Child, CASAgeGenderFlags.Horse);
                return "woman and foal ready " + (sPetChA != null && sPetChPet != null);
            }
            if (what != "force") return "make|force|result|clean";
            if (!PetChThere(sPetChA, me) || !PetChThere(sPetChPet, me) || !sPetChPet.IsFoal) return "no woman or no foal; verdict: SETUP";
            PetChZero(kPetChFoal);
            sPetChPet.Motives.SetValue(CommodityKind.Hunger, -60f);
            bool before = PetChAsks(true), half = PetChHalf();
            if (!before || !half) return "without labour the foal may ask " + before + ", she takes her half " + half + "; verdict: SETUP";
            bool labour = false, own = false, order = false;
            try
            {
                sPetChA.BuffManager.AddElement(BuffNames.BabyIsComing, Origin.None);
                labour = sPetChA.BuffManager.HasElement(BuffNames.BabyIsComing);
                half = PetChHalf();
                own = PetChAsks(true);
                order = PetChAsks(false);
            }
            finally { sPetChA.BuffManager.RemoveElement(BuffNames.BabyIsComing); }
            if (!labour || half) return "labour " + labour + ", she refuses her half " + !half + "; verdict: SETUP";
            bool after = PetChAsks(true);
            return "in labour she refuses her half True; the foal still asks her by itself " + own + ", when told to " + order + "; afterwards by itself " + after
                + PetChVerdict("foallabour", kPetChFoal, own && order && after, !own && order && after);
        }

        public static object FoalLabourCheck(string what) { return PetChCheck("foallabour", what, kPetChFoal, PetChFoalStep); }

        // ---- horsefloor: make, start, look, clean --------------------------------------------------------------------------

        static readonly FieldInfo sPetChScored = typeof(Autonomy).GetField("mHasBeenScored", kInstAll), sPetChBest = typeof(Autonomy).GetField("mBestScores", kInstAll),
            sPetChSearch = typeof(Autonomy).GetField("mCurrentSearchType", kInstAll);

        // what a horse at home does by itself: EA's own follow action
        static InteractionDefinition PetChFollow()
        {
            return (InteractionDefinition)typeof(Sim).GetNestedType("PetFollowSimAround", BindingFlags.NonPublic | BindingFlags.Public)
                .GetField("FollowSimSingleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
        }

        // Does EA's own list of choices take "follow this person" in? The list is made anew for the question and put back.
        static bool PetChChooses(Sim animal, Sim person, AutonomySearchType how)
        {
            InteractionDefinition follow = PetChFollow();
            Autonomy a = animal.Autonomy;
            object scored = sPetChScored.GetValue(a), best = sPetChBest.GetValue(a), search = sPetChSearch.GetValue(a);
            try
            {
                sPetChScored.SetValue(a, null);
                sPetChBest.SetValue(a, new BestScores());
                sPetChSearch.SetValue(a, how);
                a.CalculateScoreAndAddToCandidates(new InteractionObjectPair(follow, person));
                return sPetChScored.GetValue(a) != null;
            }
            finally
            {
                sPetChScored.SetValue(a, scored);
                sPetChBest.SetValue(a, best);
                sPetChSearch.SetValue(a, search);
            }
        }

        static string PetChFloorStep(string what, Sim me)
        {
            if (what == "make")
            {
                PetChAway();
                sPetChA = PetChMake(me, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Human);
                sPetChB = PetChMake(me, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Human);
                sPetChPet = PetChMake(me, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Horse);
                return "two women and a horse ready " + (sPetChA != null && sPetChB != null && sPetChPet != null);
            }
            if (!PetChThere(sPetChA, me) || !PetChThere(sPetChB, me) || !PetChThere(sPetChPet, me)) return "no women or no horse on the home lot; verdict: SETUP";
            if (what == "start")
            {
                if (PetChFloors(sPetChA, sPetChPet, me.LotHome, 2) < 2) return sPetChWhy + "; verdict: SETUP";
                sPetChA.SetPosition(sPetChSpots[0]);
                sPetChB.SetPosition(sPetChSpots[1]);
                if (sPetChA.Level == sPetChPet.Level || sPetChA.Level != sPetChB.Level) return "horse on level " + sPetChPet.Level + ", women on " + sPetChA.Level + " and " + sPetChB.Level + "; verdict: SETUP";
                sPetChFar.Clear();
                PetChZero(kPetChFloor);
                bool free = PetChChooses(sPetChPet, sPetChB, AutonomySearchType.Autonomy);
                sPetChOrder = PetChFollow().CreateInstance(sPetChA, sPetChPet, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                GreyedOutTooltipCallback tip = null;
                InteractionInstanceParameters asked = sPetChOrder.GetInteractionParameters();
                InteractionTestResult answer = sPetChOrder.InteractionDefinition.Test(ref asked, ref tip);
                if (!IUtil.IsPass(answer))  // a horse is not allowed in most rooms, then it has no free choice there: as an order, which the fix remembers the same way
                {
                    sPetChOrder = new Sim.PetFollow.Definition(1.2f, 2f, 60f, null, false, null).CreateInstance(sPetChA, sPetChPet, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    asked = sPetChOrder.GetInteractionParameters();
                    answer = sPetChOrder.InteractionDefinition.Test(ref asked, ref tip);
                }
                bool may = IUtil.IsPass(answer), put = sPetChPet.InteractionQueue.Add(sPetChOrder);
                return "the horse may choose the second woman before " + free + ", walk to the first begun " + put + (may ? "" : " (the game's own test refuses it: " + answer + ", horse on lot " + PetChLot(sPetChPet) + ", she on " + PetChLot(sPetChA) + ", asleep " + sPetChA.IsSleeping + ", may be asked " + sPetChA.SimDescription.ShowSocialsOnSim + ")") + (free && put ? "" : "; verdict: SETUP");
            }
            if (what != "look") return "make|start|look|result|clean";
            ulong own = PetChKey(sPetChPet, PetChLot(sPetChA), sPetChA.Level);  // other horses of the town may have notes too
            if (!sPetChFar.ContainsKey(own))
                return (PetChWaits(sPetChPet) ? "the horse has not yet failed" : "the walk ended without a shut door or stairs") + "; verdict: SETUP";
            sPetChPet.InteractionQueue.CancelAllInteractions();
            int[] c = PatchCounters();
            int cached = c[4830];  // reachcache (ReachCache.cs) is asked first
            int counted = c[kPetChFloor] + c[kPetChFloor + 1];
            bool second = PetChChooses(sPetChPet, sPetChB, AutonomySearchType.Autonomy), order = PetChChooses(sPetChPet, sPetChB, AutonomySearchType.Generic), person = PetChChooses(sPetChA, sPetChB, AutonomySearchType.Autonomy);
            counted = c[kPetChFloor] + c[kPetChFloor + 1] - counted;  // these three questions only
            Vector3 yard = sPetChPet.Position;
            if (!PetChPut(sPetChB, me.LotHome)) return "no free ground in the yard; verdict: SETUP";
            bool down = PetChChooses(sPetChPet, sPetChB, AutonomySearchType.Autonomy);
            sPetChB.SetPosition(sPetChSpots[1]);
            sPetChPet.SetPosition(sPetChSpots[0]);
            bool up = PetChChooses(sPetChPet, sPetChB, AutonomySearchType.Autonomy), gone = !sPetChFar.ContainsKey(own);
            sPetChPet.SetPosition(yard);
            if (c[4830] != cached) return "reachcache refused one of these choices first; verdict: SETUP";
            bool rest = order && person && down && up && gone && counted == 1;
            return "no way to the first woman True; the horse chooses the second one on that floor " + second + "; when it is no free choice " + order + ", a person chooses her " + person + ", when she is in the yard "
                + down + ", when the horse is up there " + up + " and the floor is forgotten " + gone + PetChVerdict("horsefloor", kPetChFloor, second && rest, !second && rest);
        }

        public static object HorseFloorCheck(string what) { return PetChCheck("horsefloor", what, kPetChFloor, PetChFloorStep); }

        // ---- petbedroom: make, start, second, look, clean --------------------------------------------------------------------

        static InteractionInstance PetChLie() { return new PetSurfacePosture.LayDownHere.Definition().CreateInstance(sPetChPet, sPetChPet, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true); }

        static string PetChBedStep(string what, Sim me)
        {
            if (what == "make")
            {
                PetChAway();
                sPetChPet = PetChMake(me, CASAgeGenderFlags.Child, CASAgeGenderFlags.Cat);
                return "kitten ready " + (sPetChPet != null);
            }
            if (!PetChThere(sPetChPet, me)) return "no kitten on the home lot; verdict: SETUP";
            PetManager pm = sPetChPet.SimDescription.PetManager;
            if (what == "start")
            {
                if (PetChFloors(sPetChPet, sPetChPet, me.LotHome, 1) < 1) return sPetChWhy + "; verdict: SETUP";
                if (!sPetChChanceSet) { sPetChChance = PetManager.kChanceToUseFavoriteSurfaceOrFloorSpot; sPetChChanceSet = true; }
                PetManager.kChanceToUseFavoriteSurfaceOrFloorSpot = 100f;
                pm.ChangeSleepingSpot(null, sPetChSpots[0]);
                sPetChBed.Clear();
                PetChZero(kPetChBed);
                sPetChOrder = PetChLie();
                bool put = sPetChPet.InteractionQueue.Add(sPetChOrder);
                return "favourite spot on the other floor " + (pm.FavoriteSleepingSpotPosition == sPetChSpots[0]) + ", first lie-down begun " + put + (put ? "" : "; verdict: SETUP");
            }
            if (what == "second")
            {
                if (PetChWaits(sPetChPet)) return "the first one is not over yet; verdict: SETUP";
                if (!PetChFailedLately(sPetChPet)) return "the first one did not fail on its way; verdict: SETUP";
                sPetChStood = sPetChPet.Position;
                sPetChOrder = PetChLie();
                bool put = sPetChPet.InteractionQueue.Add(sPetChOrder);
                return "the first one failed on its way True, second lie-down begun " + put + (put ? "" : "; verdict: SETUP");
            }
            if (what != "look") return "make|start|second|look|result|clean";
            bool lies = sPetChPet.Posture is PetSurfacePosture;
            if (!lies && PetChWaits(sPetChPet)) return "the second one is not over yet; verdict: SETUP";
            bool near = lies && (sPetChPet.Position - sPetChStood).Length() < 6f, kept = pm.FavoriteSleepingSpotPosition == sPetChSpots[0];
            sPetChBed[sPetChPet.ObjectId.Value] = SimClock.CurrentTicks - SimClock.ConvertToTicks(kPetChBedHours + 0.1f, TimeUnit.Hours);
            bool later = PetChLieWhere(PetChLie(), Vector3.Invalid) == Vector3.Invalid;
            return "the kitten lies down at the second try " + lies + ", where it stood " + near + "; the favourite spot is still stored " + kept + " and used again after the hour " + later
                + PetChVerdict("petbedroom", kPetChBed, !lies && kept && later, near && kept && later);
        }

        public static object PetBedroomCheck(string what) { return PetChCheck("petbedroom", what, kPetChBed, PetChBedStep); }

        // ---- jigsecond: make, start, look, clean -----------------------------------------------------------------------------

        // A place neither of them can walk to for want of any way (water, a cliff), not because of a door.
        static bool PetChNowhere(Sim a, Sim b)
        {
            string last = "none asked";
            for (int i = 0; i < 48; i++)
            {
                float far = 60f + 60f * (i / 8);
                Vector3 v = new Vector3(a.Position.x + far * (float)Math.Cos(i * Math.PI / 4), 0f, a.Position.z + far * (float)Math.Sin(i * Math.PI / 4));
                v.y = World.GetTerrainHeight(v.x, v.z);
                Lot at = LotManager.GetLotAtPoint(v);
                if (at != null && !at.IsWorldLot) continue;
                Route one = a.CreateRoute(), two = b.CreateRoute();
                one.PlanToPointRadialRange(v, 0f, 2f);
                two.PlanToPointRadialRange(v, 0f, 2f);
                last = one.PlanResult.mType + "/" + two.PlanResult.mType;
                if (one.PlanResult.Succeeded() || two.PlanResult.Succeeded() || !PetChSoft(one) || !PetChSoft(two)) continue;
                sPetChTestSpot = v;
                return true;
            }
            sPetChWhy = "no place without a way found, last answer " + last;
            return false;
        }

        static string PetChJigStep(string what, Sim me)
        {
            if (what == "make")
            {
                PetChAway();
                sPetChA = PetChMake(me, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Human);
                sPetChPet = PetChMake(me, CASAgeGenderFlags.Child, CASAgeGenderFlags.Horse);
                return "woman and foal ready " + (sPetChA != null && sPetChPet != null);
            }
            if (!PetChThere(sPetChA, me) || !PetChThere(sPetChPet, me)) return "no woman or no foal on the home lot; verdict: SETUP";
            if (what == "start")
            {
                if (sPetChA.Level != sPetChPet.Level) return "they are not on one floor; verdict: SETUP";
                if (!PetChNowhere(sPetChPet, sPetChA)) return sPetChWhy + "; verdict: SETUP";
                PetChZero(kPetChJig);
                SocialJig kick = GlobalFunctions.CreateObjectOutOfWorld("horse_kickJig", ProductVersion.EP5) as SocialJig, plain = SocialJigTwoPerson.CreateJigForTwoPersonSocial(sPetChPet, sPetChA);
                string kind = kick == null ? "none" : kick.GetType().Name;
                sPetChKickStays = kick is SocialJigTwoPersonHorseKick && !PetChMayMove(kick, true) && PetChMayMove(plain, true) && !PetChMayMove(plain, false);
                if (kick != null) kick.Destroy();
                if (plain != null) plain.Destroy();
                sPetChTestEnd = null;
                sPetChTestHow = kPetChNoCase;
                sPetChTestSaid = "";
                sPetChTest = sPetChA;
                sPetChOrder = Sim.BottleFeedFoal.FoalActor_Singleton.CreateInstance(sPetChA, sPetChPet, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                bool put = sPetChPet.InteractionQueue.Add(sPetChOrder);
                return "first meeting spot without a way True, bottle asked for " + put + ", the spot of a kick is " + kind + (put ? "" : "; verdict: SETUP");
            }
            if (what != "look") return "make|start|look|result|clean";
            if (sPetChTestEnd == null || sPetChTestEnd == "waits")
                return (sPetChTestEnd == null ? "she has not begun her half" : "they have not met and not given up yet") + ", the foal is at it " + PetChWaits(sPetChPet) + "; verdict: SETUP";
            int how = sPetChTestHow;
            bool met = sPetChTestEnd == "met", beside = (sPetChA.Position - sPetChPet.Position).Length() < 4f;
            return (met || how == kPetChOff ? "" : "second try ended with " + how + ", " + sPetChTestSaid + ", starter " + sPetChPet.Position + " partner " + sPetChA.Position + "; ") + "the first spot had no way True; they met " + met + ", stand together " + (met && beside) + "; helped by the second plan " + (met && how == kPetChByPlan) + ", by the second place " + (met && how == kPetChByPlace) + "; the spot of a kick or one brought along stays where it is " + sPetChKickStays
                + PetChVerdict("jigsecond", kPetChJig, !met && how == kPetChOff && sPetChKickStays, met && beside && how == kPetChByPlace && sPetChKickStays);
        }

        public static object JigSecondCheck(string what) { return PetChCheck("jigsecond", what, kPetChJig, PetChJigStep); }
    }
}
