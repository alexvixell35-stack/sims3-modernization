using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Three unicorn fixes (docs/7401), each with its own switch, all ON by default (EA bug fixes). Every Sim (docs/1024).
    // All causes [verified, decompiled].
    //   unicornhomelot: UnicornPool.HasNegativeLTRWithOnePet also answers yes when the Sim and a pet have no relationship at all. Household.Add
    //     makes one for every member, babies too, but not for an NPC roommate (IsNPCRoommate) who moves in with a family that has pets,
    //     until he meets each pet. One yes keeps the unicorn off the home lot. Now only a real negative liking counts, as in
    //     EA's test for the same rule at the invitation (SocialTest.UnicornInviteAcceptProcTest).
    //   unicornadoptstay: the 5 AM leave interaction (OccultUnicorn.UnicornDespawn) can wait behind the invitation talk. The talk makes
    //     the unicorn a household member, and then the interaction fades it out and destroys it. Now it does nothing for a unicorn that
    //     is no longer in EA's pool.
    //   unicornwildgone: OccultUnicorn.UnicornReturnToWild.ExecuteReturnToWild leaves the description without a household, but valid, with
    //     its partner and aging. Now it is disposed, as EA's other pets that leave for good are (story progression, RemovePet).
    // Counters: would / fixed / errors each: [63040-63042] unicornhomelot, [63043-63045] unicornadoptstay, [63046-63048] unicornwildgone.
    // 63049-63059 spare.
    public static partial class Fixes
    {
        const int kUfxHome = 63040, kUfxStay = 63043, kUfxWild = 63046;

        static void ApplyUnicornFixes()
        {
            if (ShortcutOn("unicornhomelot")) Patch(typeof(UnicornPool), "HasNegativeLTRWithOnePet", new Type[] { typeof(Sim) }, typeof(UfxHomeHook), "BadHook", "BadOrig");
            if (ShortcutOn("unicornadoptstay")) Patch(typeof(OccultUnicorn.UnicornDespawn), "Run", Type.EmptyTypes, typeof(UfxStayHook), "RunHook", "RunOrig");
            if (ShortcutOn("unicornwildgone"))
                Patch(typeof(OccultUnicorn.UnicornReturnToWild), "ExecuteReturnToWild", new Type[] { typeof(Sim), typeof(bool), typeof(SacsEventHandler), typeof(SacsEventHandler) },
                    typeof(UfxWildHook), "WildHook", "WildOrig");
        }

        static void UfxCount(string sw, int slot) { PatchCounters()[ShortcutOn(sw) ? slot + 1 : slot]++; }

        // Pure (also used by the check): does this liking keep the unicorn away? null = the two have never met.
        internal static bool UfxBadLiking(float? liking) { return liking.HasValue && liking.Value < 0f; }

        static bool UfxDislikesAPet(Sim s)
        {
            foreach (Sim pet in s.Household.GetSimsOfType(CASAGSAvailabilityFlags.AllAnimalsMask))
            {
                Relationship r = Relationship.Get(s, pet, false);
                if (UfxBadLiking(r == null ? (float?)null : r.LTR.Liking)) return true;
            }
            return false;
        }

        public class UfxHomeHook
        {
            public static bool BadHook(Sim sim)
            {
                if (!BadOrig(sim)) return false;
                try
                {
                    if (UfxDislikesAPet(sim)) return true;
                    UfxCount("unicornhomelot", kUfxHome);
                    return !ShortcutOn("unicornhomelot");
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUfxHome + 2]++; return true; }
            }
            public static bool BadOrig(Sim sim) { return false; }
        }

        public class UfxStayHook
        {
            public bool RunHook()
            {
                Sim a = ((InteractionInstance)(object)this).InstanceActor as Sim;
                if (a != null && a.Household != null && !a.Household.IsPetHousehold && !OccultUnicorn.IsNPCPoolUnicorn(a))
                {
                    UfxCount("unicornadoptstay", kUfxStay);
                    if (ShortcutOn("unicornadoptstay")) return false;
                }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        public class UfxWildHook
        {
            public static void WildHook(Sim unicorn, bool bExitingGame, SacsEventHandler vfx, SacsEventHandler ability)
            {
                SimDescription d = unicorn.SimDescription;
                WildOrig(unicorn, bExitingGame, vfx, ability);
                try
                {
                    if (d == null || d.Household != null || !d.IsValidDescription) return;
                    UfxCount("unicornwildgone", kUfxWild);
                    if (ShortcutOn("unicornwildgone")) d.Dispose(true, false, true);  // EA's own arguments in RemovePet: relatives keep the family tree entry
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUfxWild + 2]++; }
            }
            public static void WildOrig(Sim unicorn, bool bExitingGame, SacsEventHandler vfx, SacsEventHandler ability) { }
        }
    }
}
