using System;
using System.Collections.Generic;
using System.Reflection;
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
    public static partial class Fixes
    {
        const int kPetChFoal = 124400;   // own choices of a person who will refuse: let through (off) / left out (on) / errors
        const int kPetChFloor = 124410;  // own choices of a person on a floor the horse has failed to reach: let through (off) / left out (on) / errors / floors noted / floors forgotten
        const int kPetChBed = 124420;    // lie-downs within the hour after a failure: EA's place (off) / where the pet is (on) / errors / failures noted

        const float kPetChFloorHours = 3f, kPetChBedHours = 1f;
        const int kPetChNotes = 64;

        static void ApplyPetChoices()
        {
            Type foal = typeof(Sim.BottleFeedFoal).GetNestedType("FoalActorDefinition", BindingFlags.NonPublic | BindingFlags.Public);
            if (foal != null)
                Patch(foal, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PetChFoalHook), "TestHook", "TestOrig");
            Patch(typeof(PetSurfacePosture.LayDownHere), "CreateAndRouteToJig", new Type[] { typeof(Vector3) }, typeof(PetChLieHook), "JigHook", "JigOrig");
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
        // A zombie: the person's half is no IZombieAllowedDefinition (InteractionDefinitionUtilities.CommonTests).
        static bool PetChRefuses(Sim foal, Sim person)
        {
            if (person.SimDescription != null && person.SimDescription.IsZombie && GameUtils.IsInstalled(ProductVersion.EP7)) return true;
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
    }
}
