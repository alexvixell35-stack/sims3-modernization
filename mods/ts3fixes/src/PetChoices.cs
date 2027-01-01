using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Pets that choose again what has just failed (docs/12741). EA bugs, no tuning change, nothing new in a save. [verified, decompiled]
    //
    //   foallabour  ON. BottleFeedFoal's test for the foal asks only whether the person is a child or older. During labour the person's half is refused
    //               (CommonTests, Common_Birth) without an exit reason, so the person keeps her full score and the foal asks again at once, up to 100 times.
    //   horsefloor  ON. Stairs.IsAllowedThrough lets no horse pass, whoever stands up there. After one way that ended at a locked portal the horse leaves out
    //               everybody on that floor for three hours. Works beside horsereach (Outings.cs, one person for half an hour), in any order.
    //   petbedroom  ON. LayDownHere.CreateAndRouteToJig picks one place, in 40 % the favourite one, and forgets that it has just failed.
    //   jigsecond   OFF until counted. ReceiveSocialInteraction places the jig once. When a pet is in the pair and there was no way to it: a plan from where the
    //               starter really stands, then one more place beside the starter; then EA's own method runs again with the jig as it stands. A jig that EA
    //               did not put down is left alone, and one with a rule of its own for its place is never moved.
    public static partial class Fixes
    {
        const int kPetChFoal = 124400;   // own choices of a person who will refuse: let through (off) / left out (on) / errors
        const int kPetChFloor = 124410;  // own choices of a person on a floor the horse has failed to reach: let through (off) / left out (on) / errors / floors noted / floors forgotten
        const int kPetChBed = 124420;    // lie-downs within the hour after a failure: EA's place (off) / where the pet is (on) / errors / failures noted
        const int kPetChJig = 124430;    // talks with a pet without a way to the jig that stands there: given up (off) / met at the second try (on) / errors / met after the second plan / met after the second place / neither gave a way / a way, but they did not meet / not tried: a locked door or broken off (off and on)

        const float kPetChFloorHours = 3f, kPetChBedHours = 1f;
        const float kPetChStandMinutes = 10f;  // how long the partner waits until the starter has ended the walk
        const int kPetChNotes = 64;

        static void ApplyPetChoices()
        {
            Type foal = typeof(Sim.BottleFeedFoal).GetNestedType("FoalActorDefinition", BindingFlags.NonPublic | BindingFlags.Public);
            if (foal != null)
                Patch(foal, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PetChFoalHook), "TestHook", "TestOrig");
            Patch(typeof(PetSurfacePosture.LayDownHere), "CreateAndRouteToJig", new Type[] { typeof(Vector3) }, typeof(PetChLieHook), "JigHook", "JigOrig");
            Patch(typeof(SocialInteraction), "ReceiveSocialInteraction", new Type[0], typeof(PetChReceiveHook), "RecvHook", "RecvOrig");
            World.OnWorldLoadFinishedEventHandler -= PetChLoaded;
            World.OnWorldLoadFinishedEventHandler += PetChLoaded;
        }

        static void PetChLoaded(object sender, EventArgs e) { sPetChFar.Clear(); sPetChBed.Clear(); }

        static void PetChError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static bool PetChTimely(long from, long until)
        {
            long now = SimClock.CurrentTicks;
            return now >= from && now < until;
        }

        // ---- foallabour ----------------------------------------------------------------------------------------------------

        // Would the bottle be refused without a word? Labour: the person's half is no IUsableDuringBirthSequence. Asleep, in a car: the rule of BeginSocialInteraction.
        static bool PetChRefuses(Sim foal, Sim person)
        {
            if (person.BuffManager != null && person.BuffManager.HasElement(BuffNames.BabyIsComing)) return true;
            return person.SimRoutingComponent != null && person.SimRoutingComponent.IsInCarSequence()
                || person.IsSleeping && !SocialInteraction.CanInteractWithSleepingSim(foal, person);
        }

        static bool PetChLeavesPerson(Sim foal, Sim person)
        {
            try
            {
                if (!PetChRefuses(foal, person)) return false;
                bool on = ShortcutOn("foallabour");
                PatchCounters()[on ? kPetChFoal + 1 : kPetChFoal]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PetChError("foallabour", kPetChFoal, e); return false; }
        }

        public class PetChFoalHook
        {
            public bool TestHook(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return TestOrig(actor, target, isAutonomous, ref greyedOutTooltipCallback) && !(isAutonomous && PetChLeavesPerson(actor, target));
            }
            public bool TestOrig(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives FoalActorDefinition.Test
        }

        // ---- horsefloor ----------------------------------------------------------------------------------------------------

        sealed class PetChFloorNote { public long From, Until; public ulong Horse, Lot; public int Level; }
        static readonly Dictionary<ulong, PetChFloorNote> sPetChFar = new Dictionary<ulong, PetChFloorNote>();

        static ulong PetChKey(Sim horse, ulong lot, int level) { return unchecked((horse.ObjectId.Value * 0x9E3779B97F4A7C15UL ^ lot) * 31UL + (ulong)(level + 16)); }

        static ulong PetChLot(Sim s) { return s.LotCurrent == null ? 0UL : s.LotCurrent.LotId; }

        static ulong PetChPlace(Vector3 p, out int level)
        {
            LotLocation at = LotLocation.Invalid;
            p.y += 0.3f;
            ulong lot = World.GetLotLocation(p, ref at);
            level = at.mLevel;
            return lot;
        }

        // from RflPlan (RouteFailLog.cs), after every plan of a horse: kept beside horsereach's own two calls, which sit in ObjFailMemo.cs
        static void PetChPlan(ScriptCore.Route r, Sim horse, RoutePlanResult res)
        {
            try
            {
                if (res.mType == RoutePlanResultType.Succeeded) { if (sPetChFar.Count != 0) PetChGotThere(r, horse); }
                else if (res.mType == RoutePlanResultType.FailedBecauseDestinationPortalLocked) PetChNoFloor(horse);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PetChError("horsefloor", kPetChFloor, e); }
        }

        static void PetChNoFloor(Sim horse)
        {
            InteractionInstance i = horse.CurrentInteraction;
            Sim p = i == null ? null : i.Target as Sim;
            if (p == null || p == horse || p.HasBeenDestroyed || !p.IsHuman || p.LotCurrent == null || p.Level == horse.Level || horse.IsInBeingRiddenPosture) return;
            long now = SimClock.CurrentTicks;
            ulong key = PetChKey(horse, PetChLot(p), p.Level);
            PetChFloorNote n;
            if (!sPetChFar.TryGetValue(key, out n))
            {
                if (sPetChFar.Count >= kPetChNotes) PetChTidy();
                n = new PetChFloorNote();
                n.Horse = horse.ObjectId.Value;
                n.Lot = PetChLot(p);
                n.Level = p.Level;
                sPetChFar[key] = n;
                PatchCounters()[kPetChFloor + 3]++;
            }
            n.From = now;
            n.Until = now + SimClock.ConvertToTicks(kPetChFloorHours, TimeUnit.Hours);
        }

        static void PetChTidy()
        {
            List<ulong> old = new List<ulong>();
            foreach (KeyValuePair<ulong, PetChFloorNote> k in sPetChFar) if (!PetChTimely(k.Value.From, k.Value.Until)) old.Add(k.Key);
            foreach (ulong k in old) sPetChFar.Remove(k);
            if (sPetChFar.Count >= kPetChNotes) sPetChFar.Clear();
        }

        // Any way of this horse that ends on a noted floor: there is a ramp, or a door is open now.
        static void PetChGotThere(ScriptCore.Route r, Sim horse)
        {
            bool mine = false;
            foreach (KeyValuePair<ulong, PetChFloorNote> k in sPetChFar) if (k.Value.Horse == horse.ObjectId.Value) { mine = true; break; }
            Vector3 end;
            if (!mine || !r.GetDestPoint(out end)) return;
            int level;
            ulong lot = PetChPlace(end, out level);
            if (sPetChFar.Remove(PetChKey(horse, lot, level))) PatchCounters()[kPetChFloor + 4]++;
        }

        // from RcRefusePair (ReachCache.cs; called by ArmPairHook), before EA scores a choice and only while something is noted; true = leave it out. Free will only, never an order.
        static bool PetChLeavesFloor(Autonomy a, InteractionObjectPair iop)
        {
            try
            {
                if (a == null || iop == null || a.CurrentSearchType != AutonomySearchType.Autonomy) return false;
                Sim horse = a.Actor;
                if (horse == null || !horse.IsHorse) return false;
                Sim p = iop.Target as Sim;
                if (p == null || !p.IsHuman) return false;
                ulong lot = PetChLot(p), key = PetChKey(horse, lot, p.Level);
                PetChFloorNote n;
                if (!sPetChFar.TryGetValue(key, out n) || n.Horse != horse.ObjectId.Value || n.Lot != lot || n.Level != p.Level) return false;
                if (!PetChTimely(n.From, n.Until) || horse.Level == p.Level && PetChLot(horse) == lot)  // over, or the horse is up there itself
                {
                    sPetChFar.Remove(key);
                    PatchCounters()[kPetChFloor + 4]++;
                    return false;
                }
                bool on = ShortcutOn("horsefloor");
                PatchCounters()[on ? kPetChFloor + 1 : kPetChFloor]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PetChError("horsefloor", kPetChFloor, e); return false; }
        }

        // ---- petbedroom ----------------------------------------------------------------------------------------------------

        static readonly Dictionary<ulong, long> sPetChBed = new Dictionary<ulong, long>();  // animal -> tick of the last place it could not reach

        static bool PetChFailedLately(Sim pet)
        {
            long at;
            return sPetChBed.Count != 0 && sPetChBed.TryGetValue(pet.ObjectId.Value, out at) && PetChTimely(at, at + SimClock.ConvertToTicks(kPetChBedHours, TimeUnit.Hours));
        }

        // The place to hand to EA's method. A place that was asked for stays.
        static Vector3 PetChLieWhere(InteractionInstance i, Vector3 given)
        {
            try
            {
                if (given != Vector3.Invalid || !i.Autonomous || i.InstanceActor == null || !PetChFailedLately(i.InstanceActor)) return given;
                if (!ShortcutOn("petbedroom")) { PatchCounters()[kPetChBed]++; return given; }
                PatchCounters()[kPetChBed + 1]++;
                return i.InstanceActor.Position;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PetChError("petbedroom", kPetChBed, e); return given; }
        }

        // After EA's method: no jig, and the way was the reason. A failure within the hour does not make the hour longer.
        static PetSurfacePosture.PetSurfaceFloorJig PetChLieDone(InteractionInstance i, Vector3 given, PetSurfacePosture.PetSurfaceFloorJig jig)
        {
            try
            {
                Sim pet = i.InstanceActor;
                if (jig != null || given != Vector3.Invalid || !i.Autonomous || pet == null || pet.HasBeenDestroyed || i.Cancelled || !pet.HasExitReason(ExitReason.RouteFailed) || PetChFailedLately(pet)) return jig;
                if (sPetChBed.Count >= kPetChNotes) sPetChBed.Clear();
                sPetChBed[pet.ObjectId.Value] = SimClock.CurrentTicks;
                PatchCounters()[kPetChBed + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PetChError("petbedroom", kPetChBed, e); }
            return jig;
        }

        public class PetChLieHook
        {
            public PetSurfacePosture.PetSurfaceFloorJig JigHook(Vector3 layDownPosition)
            {
                Vector3 where = PetChLieWhere((InteractionInstance)(object)this, layDownPosition);
                PetSurfacePosture.PetSurfaceFloorJig jig = JigOrig(where);  // walks; only EA's own types are kept over it
                return PetChLieDone((InteractionInstance)(object)this, layDownPosition, jig);
            }
            public PetSurfacePosture.PetSurfaceFloorJig JigOrig(Vector3 layDownPosition) { return null; } // receives LayDownHere.CreateAndRouteToJig
        }

        // ---- jigsecond -----------------------------------------------------------------------------------------------------

        static readonly FieldInfo sPetChPlanned = typeof(SocialInteraction).GetField("mbBRoutePlanned", kInstAll), sPetChArrived = typeof(SocialInteraction).GetField("mbInitialRoute", kInstAll);

        // Is this talk still waiting for a way to a jig that stands in the world, with a pet in it, both on one floor, and nobody called off?
        // A jig EA has never put down is no case: there its own rule said no (a horse's kick without room behind it, with a message to the player).
        static bool PetChJigCase(SocialInteraction b)
        {
            SocialInteraction a = b.LinkedInteractionInstance as SocialInteraction;
            if (a == null || b.SocialJig == null || b.SocialJig.HasBeenDestroyed || !b.SocialJig.InWorld || b.Cancelled || a.Cancelled || sPetChPlanned == null || sPetChArrived == null) return false;
            Sim starter = a.InstanceActor, partner = b.InstanceActor;
            if (starter == null || partner == null || starter.HasBeenDestroyed || partner.HasBeenDestroyed || starter.IsHuman && partner.IsHuman || starter.Level != partner.Level) return false;
            if (starter.HasExitReason(ExitReason.Default) || partner.HasExitReason(ExitReason.Default)) return false;
            if (starter.CurrentInteraction != a || partner.CurrentInteraction != b) return false;
            return !(bool)sPetChPlanned.GetValue(b) && (bool)sPetChArrived.GetValue(a);  // the first is set as soon as both plans worked
        }

        static bool PetChSoft(Route r)
        {
            RoutePlanResultType t = r.PlanResult.mType;
            return t == RoutePlanResultType.Succeeded || t == RoutePlanResultType.FailedBecauseNoPathToDestination || t == RoutePlanResultType.FailedBecauseNoDestinationSpecified
                || t == RoutePlanResultType.FailedBecauseDestinationPointsAreAllObstructed || t == RoutePlanResultType.FailedBecauseDestinationObjectHasNoUnobstructedSlots;
        }

        // 2 = both can walk to the jig as it stands, 1 = no, 0 = no, and another place would not help (a locked door, a plan that was broken off)
        static int PetChJigWays(SocialJig jig, Sim starter, Sim partner, Vector3 from)
        {
            Route one = jig.RouteToJigA(starter, partner.ObjectId, from), two = jig.RouteToJigB(partner, starter.ObjectId);
            if (one == null || two == null) return 0;
            if (one.PlanResult.Succeeded() && two.PlanResult.Succeeded()) return 2;
            return PetChSoft(one) && PetChSoft(two) ? 1 : 0;
        }

        // May the jig get a second place? Only when EA's receiving half has put it down itself (a bath, a game of fetch and others bring theirs), and only by
        // SocialJigTwoPerson.PlaceJig: PlaceJigNearActorAFacingActorB knows nothing of the rules of the four classes that have a PlaceJig of their own.
        static bool PetChMayMove(SocialJig jig, bool placedHere)
        {
            return placedHere && jig is SocialJigTwoPerson && !(jig is SocialJigTwoPersonHorseKick || jig is SocialJigTwoPersonLeftRight
                || jig is Sims3.Gameplay.PetObjects.PlayFetchJig || jig is WerewolfPlayFetchJig);
        }

        static bool PetChUnplaced(SocialInteraction b) { return b.SocialJig != null && !b.SocialJig.InWorld; }

        // socialreceivefail (SocialReceiveFail.cs) may have noted the first failure already; the starter would then stop waiting for the second try.
        static bool PetChNotYetFailed(SocialInteraction b)
        {
            bool was = false;
            for (int i = sRfFailed.Count - 1; i >= 0; i--) if (object.ReferenceEquals(sRfFailed[i], b)) { sRfFailed.RemoveAt(i); was = true; }
            return was;
        }

        const int kPetChNoCase = -1, kPetChNeither = 0, kPetChByPlan = 1, kPetChByPlace = 2, kPetChNotTried = 3, kPetChOff = 4;

        // The partner's task, after EA has given the talk up; the starter still waits for it. By plan or by place = let EA's method try again, both can walk now.
        static int PetChJigAgain(SocialInteraction b, bool placedHere)
        {
            bool noted = false;
            int how = kPetChNoCase;
            try
            {
                if (!PetChJigCase(b)) return how;
                if (ShortcutOn("jigsecond"))
                {
                    noted = PetChNotYetFailed(b);
                    how = PetChJigTry(b, placedHere);
                }
                else how = PetChJigLook(b);
                if (how == kPetChNeither) PatchCounters()[kPetChJig + 5]++;
                else if (how == kPetChNotTried) PatchCounters()[kPetChJig + 7]++;
                else if (how == kPetChOff) PatchCounters()[kPetChJig]++;
                if (b == sPetChTestTalk) sPetChTestHow = how;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PetChError("jigsecond", kPetChJig, e); how = kPetChNoCase; }
            if (noted && how != kPetChByPlan && how != kPetChByPlace) RfReceiveDone(b, false);
            return how;
        }

        // Switch off: only looks, with the plans EA has just made, whether the switch would try. Nobody is moved, no jig either.
        static int PetChJigLook(SocialInteraction b)
        {
            Sim starter = b.LinkedInteractionInstance.InstanceActor;
            Route now = starter.IsRouting ? starter.RoutingComponent.GetCurrentRoute() : null;
            return PetChJigWays(b.SocialJig, starter, b.InstanceActor, now == null ? Vector3.Invalid : now.GetDestPoint()) == 0 ? kPetChNotTried : kPetChOff;
        }

        static int PetChJigTry(SocialInteraction b, bool placedHere)
        {
            Sim starter = b.LinkedInteractionInstance.InstanceActor, partner = b.InstanceActor;
            DateAndTime since = SimClock.CurrentTime();
            while (starter.IsRouting)  // EA planned from the end of this walk, where the starter was not yet
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, since) >= kPetChStandMinutes) return kPetChNotTried;
                Simulator.Sleep(0u);
                if (!PetChJigCase(b)) return kPetChNotTried;
            }
            SocialJig jig = b.SocialJig;
            int ways = PetChJigWays(jig, starter, partner, Vector3.Invalid);
            if (ways == 0 || !PetChJigCase(b)) return kPetChNotTried;  // a plan may wait too
            if (ways == 2) return kPetChByPlan;
            if (!PetChMayMove(jig, placedHere) || !((SocialJigTwoPerson)jig).PlaceJigNearActorAFacingActorB(starter, partner)) return kPetChNeither;
            ways = PetChJigWays(jig, starter, partner, Vector3.Invalid);
            return !PetChJigCase(b) ? kPetChNotTried : ways == 2 ? kPetChByPlace : kPetChNeither;
        }

        // After EA's method has run again: only a talk in which the two have met counts as helped.
        static void PetChJigCount(int how, bool met)
        {
            int[] c = PatchCounters();
            if (!met) { c[kPetChJig + 6]++; return; }
            c[kPetChJig + 1]++;
            c[kPetChJig + 2 + how]++;
        }

        // for the check only: whose talk gets its first place there, and what EA's method said at the end
        static Sim sPetChTest;
        // the check's own pair: another animal may start a talk with the woman while the check runs
        static bool PetChIsTestTalk(SocialInteraction b)
        {
            return sPetChTest != null && b.InstanceActor == sPetChTest && b.LinkedInteractionInstance != null && b.LinkedInteractionInstance.InstanceActor == sPetChPet;
        }
        static SocialInteraction sPetChTestTalk;  // the very talk: EA unlinks the two halves once they have met
        static Vector3 sPetChTestSpot;
        static string sPetChTestEnd;
        static int sPetChTestHow;

        static void PetChTestPlace(SocialInteraction b)
        {
            if (!PetChIsTestTalk(b) || b.SocialJig == null || b.SocialJig.InWorld) return;
            b.SocialJig.SetPosition(sPetChTestSpot);
            b.SocialJig.SetOpacity(0f, 0f);
            b.SocialJig.AddToWorld();
            sPetChTestTalk = b;
            sPetChTestEnd = "waits";
        }

        static string sPetChTestSaid = "";
        static readonly FieldInfo sPetChResult = typeof(SocialInteraction).GetField("mResultCode", kInstAll);

        static void PetChTestNote(SocialInteraction b)
        {
            if (b != sPetChTestTalk) return;
            Sim her = b.InstanceActor;
            sPetChTestSaid = "EA's answer " + sPetChResult.GetValue(b) + ", she is at " + her.SynchronizationLevel + " with exit reason " + her.ExitReason + ", the starter at " + sPetChPet.SynchronizationLevel + " with "
                + sPetChPet.ExitReason + " doing " + (sPetChPet.CurrentInteraction == null ? "nothing" : sPetChPet.CurrentInteraction.GetType().Name) + ", still linked " + (b.LinkedInteractionInstance != null);
        }

        static bool PetChTestDone(SocialInteraction b, bool met)
        {
            if (b == sPetChTestTalk && sPetChTestEnd == "waits") sPetChTestEnd = met ? "met" : "given up";
            return met;
        }

        public class PetChReceiveHook
        {
            public bool RecvHook()
            {
                bool placedHere = PetChUnplaced((SocialInteraction)(object)this);
                if (sPetChTest != null) PetChTestPlace((SocialInteraction)(object)this);
                bool met = RecvOrig();
                int how = met ? kPetChNoCase : PetChJigAgain((SocialInteraction)(object)this, placedHere);
                if (how == kPetChByPlan || how == kPetChByPlace)
                {
                    met = RecvOrig();
                    PetChJigCount(how, met);
                    if (sPetChTest != null) PetChTestNote((SocialInteraction)(object)this);
                }
                return PetChTestDone((SocialInteraction)(object)this, met);
            }
            public bool RecvOrig() { return false; } // receives SocialInteraction.ReceiveSocialInteraction (or the hook put in before this one)
        }
    }
}
