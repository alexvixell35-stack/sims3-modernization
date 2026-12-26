using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // carryboostexit / carryboostonce (tunings kCarryBoostExit / kCarryBoostOnce, ON by default; docs/4100). EA bug fixes in
    // the "socialize with the Sim you carry" autonomy bonus.
    //
    // [verified, decompiled] CarryingChildPosture.AddSocialBoost adds the tuned CarriedChildAutonomyBoost (100, "the bonus to
    // give interactions with the child a Sim IS CARRYING") to the parent's SocialComponent short-term desire for the child;
    // AddShortTermDesireToSocializeWith ADDS to the stored value. The bonus is removed only by EA's floor put-down
    // (ChildUtils PutDown), ExitPostureViaCurrentInteraction (potty, playground ride) and the walker, playpen, swing and high
    // chair put-ins. The crib put-down (Crib+PutCarriedChildInCrib: Actor.Posture = Actor.Standing), the rabbit hole and tower
    // carry-ins and a reset end the carry without it, so the parent keeps the bonus after the carry and every later pick-up
    // adds to it (200, 400, 600 ... per crib put-down). The pet twin is worse: CarryingPetPosture.RemoveSocialBoost is called
    // only from its ExitPostureViaCurrentInteraction, which nothing calls, so Sim+PutDownPet (Actor.Posture = Actor.Standing)
    // leaves CarriedPetAutonomyBoost (100) for every pet ever carried. SocialComponent.ScoreSocialsOnSims adds the stored value
    // to every social score with that child or pet.
    //   carryboostexit: when a carrying posture is exited (Sim.Posture's setter calls OnExitPosture for every posture it
    //     leaves, a reset included: Sim.DoReset sets Posture to Standing), EA's own RemoveSocialBoost runs if the bonus is
    //     still there. EA's own put-downs already removed it, so for them nothing changes.
    //   carryboostonce: ChildUtils.StartCarry calls AddSocialBoost twice in a row (around DisableDynamicFootprint), so the
    //     tuned 100 acts as 200; the pet path adds it once. The second call on the same posture is skipped, so the tuned value
    //     applies. AddSocialBoost has no other caller.
    // Scoring only, no teleport, fake or save change (the dictionary is not saved), so it applies to every Sim (docs/1024).
    //
    // Counters: [38200] exit leaks removed (child), [38201] exit leaks removed (pet), [38202] second add skipped,
    // [38203] would (exit leak seen, carryboostexit off), [38204] would (second add, carryboostonce off), [38205] errors.
    // Check: CarryBoostChecks.cs.
    public static partial class Fixes
    {
        const int kCbExitChild = 38200, kCbExitPet = 38201, kCbOnce = 38202, kCbWouldExit = 38203, kCbWouldOnce = 38204, kCbErrors = 38205;

        static CarryingChildPosture sCbLast;  // the posture whose AddSocialBoost ran last (StartCarry's back-to-back pair)

        static void ApplyCarryBoost()
        {
            if (ShortcutOn("carryboostexit"))
            {
                Patch(typeof(CarryingChildPosture), "OnExitPosture", Type.EmptyTypes, typeof(CbChildExitHook), "ExitHook", "ExitOrig");
                Patch(typeof(CarryingPetPosture), "OnExitPosture", Type.EmptyTypes, typeof(CbPetExitHook), "ExitHook", "ExitOrig");
            }
            if (ShortcutOn("carryboostonce"))
                Patch(typeof(CarryingChildPosture), "AddSocialBoost", Type.EmptyTypes, typeof(CbOnceHook), "AddHook", "AddOrig");
        }

        // Pure (also used by the check). Exit: 0 = nothing left, 1 = remove (EA's RemoveSocialBoost), 2 = would (switch off).
        internal static int CbExitDecide(bool on, float left)
        {
            if (left == 0f) return 0;
            return on ? 1 : 2;
        }

        // Pure. Add: 0 = EA's add, 1 = skip (second add on the same posture), 2 = would (switch off, EA's add).
        internal static int CbOnceDecide(bool on, bool samePosture)
        {
            if (!samePosture) return 0;
            return on ? 1 : 2;
        }

        static float CbLeft(Sim parent, Sim other)
        {
            if (parent == null || other == null || parent.SocialComponent == null) return 0f;
            return parent.SocialComponent.ShortTermDesireToSocializeWith(other);
        }

        public class CbChildExitHook
        {
            public void ExitHook()
            {
                CarryingChildPosture p = (CarryingChildPosture)(object)this;
                ExitOrig();
                int[] c = PatchCounters();
                try
                {
                    if (sCbLast == p) sCbLast = null;
                    int d = CbExitDecide(ShortcutOn("carryboostexit"), CbLeft(p.Parent, p.Child));
                    if (d == 2) c[kCbWouldExit]++;
                    else if (d == 1) { p.RemoveSocialBoost(); c[kCbExitChild]++; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCbErrors]++; }
            }
            public void ExitOrig() { } // receives CarryingChildPosture.OnExitPosture's original body
        }

        public class CbPetExitHook
        {
            public void ExitHook()
            {
                CarryingPetPosture p = (CarryingPetPosture)(object)this;
                ExitOrig();
                int[] c = PatchCounters();
                try
                {
                    int d = CbExitDecide(ShortcutOn("carryboostexit"), CbLeft(p.Parent, p.CarriedPet));
                    if (d == 2) c[kCbWouldExit]++;
                    else if (d == 1) { p.RemoveSocialBoost(); c[kCbExitPet]++; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCbErrors]++; }
            }
            public void ExitOrig() { } // receives CarryingPetPosture.OnExitPosture's original body
        }

        public class CbOnceHook
        {
            public void AddHook()
            {
                CarryingChildPosture p = (CarryingChildPosture)(object)this;
                int d = 0;
                int[] c = PatchCounters();
                try
                {
                    d = CbOnceDecide(ShortcutOn("carryboostonce"), sCbLast == p);
                    sCbLast = p;
                    if (d == 1) { c[kCbOnce]++; return; }
                    if (d == 2) c[kCbWouldOnce]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCbErrors]++; }
                AddOrig();
            }
            public void AddOrig() { } // receives CarryingChildPosture.AddSocialBoost's original body
        }
    }
}
