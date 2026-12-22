using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // streakpets (tuning kStreakPets, ON by default, restores EA intent; docs/2131).
    //
    // [verified, decompiled Sim+Streak] Streak.Run starts with a world query for every Sim object within
    // kRadiusToCheckForTeens (40 m) and, at the first one whose description is teen or below, plays the Inappropriate
    // reaction at it and ends (returns true: no streak, no feedback). The query returns animals too, and a puppy, kitten
    // or foal has the Child age, so a baby animal anywhere within 40 m (the household's own, a neighbour's, a stray) stops
    // every streak. EA's other kid checks of the same interaction are human-only: the Test and the loop use
    // Lot.IsTeenOrYoungerOnLot (the lot's human Sim list) and the CheckForChild broadcaster is human by default.
    // [verified, decompiled SocialTest] FindATeenOrBelowWithinRadius (nude sketch model checks) has the same hole for
    // animals that are outside and not on the asked lot (its same-lot part reads the lot's human Sim list).
    //
    // Fix, Run: the hook looks at the same query before EA's Run. When the only teen-or-below Sims in the radius are
    // animals, EA's own Run runs with its radius field shrunk to nothing for that call (the field is read once, in the
    // first statement of Run, before anything can yield; the hook sets it before every call and puts EA's value back
    // when Run returns, so no other reader ever depends on it). With a human kid in the radius EA's Run runs unchanged.
    // Fix, FindATeenOrBelowWithinRadius: when EA's pick is an animal, the first human by EA's own rule for that part of
    // its list (teen or below, valid, outside, not on the asked lot) is returned instead, or null.
    // A player order is never blocked or redirected: the fix only removes a silent refusal. All Sims (not a teleport, a
    // fake or a save change).
    //
    // Counters: [28600] would (animal-only case seen with the runtime switch off: EA's result kept), [28601] fixed,
    // [28602] errors. Check: StreakPetsChecks.cs.
    public static partial class Fixes
    {
        const int kSkpWould = 28600, kSkpFixed = 28601, kSkpErrors = 28602;
        const float kSkpNoRadius = 0.01f;  // "nothing": a positive radius no other Sim stands in
        static FieldInfo sSkpRadius;       // Sim+Streak.kRadiusToCheckForTeens (private static tunable)
        static float sSkpEaRadius;         // EA's value, read while the field is not shrunk
        static bool sSkpShrunk;

        static void ApplyStreakPets()
        {
            if (!ShortcutOn("streakpets")) return;
            sSkpRadius = typeof(Sim.Streak).GetField("kRadiusToCheckForTeens", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (sSkpRadius == null || sSkpRadius.FieldType != typeof(float))
            {
                AppliedLog().Add("streakpets: not found: Sim+Streak.kRadiusToCheckForTeens (not patched)");
                return;
            }
            Patch(typeof(Sim.Streak), "Run", null, typeof(SkpRunHook), "RunHook", "RunOrig");
            Patch(typeof(SocialTest), "FindATeenOrBelowWithinRadius", null, typeof(SkpFindHook), "FindHook", "FindOrig");
        }

        // Pure (also used by the check): what the kid query of Streak.Run means. 0 = no teen-or-below Sim (EA streaks),
        // 1 = a human one (EA refuses, kept), 2 = only animals (EA refuses; the fix lets the streak run).
        internal static int SkpCase(bool humanKid, bool animalKid)
        {
            return humanKid ? 1 : animalKid ? 2 : 0;
        }

        // Pure: the radius EA's Run reads for this call.
        internal static float SkpRadius(int kase, bool on, float ea)
        {
            return kase == 2 && on ? kSkpNoRadius : ea;
        }

        // The Sims EA's query at Run sees, sorted into human and animal kids.
        internal static int SkpScan(Vector3 at, float radius)
        {
            bool human = false, animal = false;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(at, radius))
            {
                if (s == null || s.SimDescription == null || !s.SimDescription.TeenOrBelow) continue;
                if (s.SimDescription.IsHuman) { human = true; break; }
                animal = true;
            }
            return SkpCase(human, animal);
        }

        // EA's rule for the Sims outside its lot list, humans only: teen or below, valid, outside, not on the asked lot.
        static Sim SkpFindHuman(Vector3 position, float radius)
        {
            LotLocation loc = default(LotLocation);
            ulong lotId = World.GetLotLocation(position, ref loc);
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(position, radius))
            {
                if (s == null || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrBelow || !s.ObjectId.IsValid) continue;
                if (s.LotCurrent != null && lotId != ulong.MaxValue && s.LotCurrent.LotId == lotId) continue;
                if (s.IsOutside) return s;
            }
            return null;
        }

        public class SkpRunHook
        {
            public bool RunHook()
            {
                int[] c = PatchCounters();
                bool set = false;
                try
                {
                    Sim a = ((Sim.Streak)(object)this).Actor;
                    if (a != null && sSkpRadius != null)
                    {
                        float cur = (float)sSkpRadius.GetValue(null);
                        if (!sSkpShrunk) sSkpEaRadius = cur;
                        int kase = SkpScan(a.Position, sSkpEaRadius);
                        bool on = ShortcutOn("streakpets");
                        if (kase == 2) c[on ? kSkpFixed : kSkpWould]++;
                        float want = SkpRadius(kase, on, sSkpEaRadius);
                        sSkpRadius.SetValue(null, want);
                        sSkpShrunk = want != sSkpEaRadius;
                        set = true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSkpErrors]++; SkpRestore(); set = false; }
                try { return RunOrig(); }
                finally { if (set) SkpRestore(); }
            }
            public bool RunOrig() { return false; } // receives Sim+Streak.Run's original body
        }

        static void SkpRestore()
        {
            try { if (sSkpShrunk && sSkpRadius != null) { sSkpRadius.SetValue(null, sSkpEaRadius); sSkpShrunk = false; } }
            catch (Exception) { PatchCounters()[kSkpErrors]++; }
        }

        public class SkpFindHook
        {
            public static Sim FindHook(Vector3 position, float radius)
            {
                Sim r = FindOrig(position, radius);
                if (r == null) return null;
                int[] c = PatchCounters();
                try
                {
                    if (r.SimDescription == null || r.SimDescription.IsHuman) return r;
                    if (!ShortcutOn("streakpets")) { c[kSkpWould]++; return r; }
                    Sim human = SkpFindHuman(position, radius);
                    c[kSkpFixed]++;
                    return human;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSkpErrors]++; }
                return r;
            }
            public static Sim FindOrig(Vector3 position, float radius) { return null; } // receives SocialTest.FindATeenOrBelowWithinRadius's original body
        }
    }
}
