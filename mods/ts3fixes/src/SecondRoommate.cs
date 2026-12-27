using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // secondroommate (docs/12541, on by default: EA bug fix). [read in decompiled SocialCallback, SocialTest, RoommateManager]
    // The first friend who accepts "Ask to be Roommate" starts the roommate service with a maximum of 1. The next friend is
    // offered the social and says yes, but AddRoommate refuses at the maximum and nobody looks at its answer.
    // Fix, at SocialCallback.OnAskToBeRoommateAccepted: with the service on, the maximum reached and room in the household by
    // EA's own check, the maximum goes up by one before EA's code runs; it goes back when EA did not add the Sim.
    // [120500-120502] would / fixed / errors
    public static partial class Fixes
    {
        const int kSrmWould = 120500;
        static readonly FieldInfo sSrmList = typeof(RoommateManager).GetField("mRoommates", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        // from ApplyTuned
        static void ApplySecondRoommate()
        {
            if (!ShortcutOn("secondroommate")) return;
            if (sSrmList == null) { AppliedLog().Add("secondroommate: not found: RoommateManager.mRoommates"); return; }
            Patch(typeof(SocialCallback), "OnAskToBeRoommateAccepted", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) },
                typeof(SrmHook), "AskHook", "AskOrig");
        }

        // Pure: the new maximum, or -1 = as EA
        internal static int SrmMax(bool playerAsked, bool serviceOn, int count, int max, bool newSim, bool room)
        {
            return playerAsked && serviceOn && count >= max && newSim && room ? count + 1 : -1;
        }

        static int SrmNewMax(Sim actor, Sim target, InteractionInstance i)
        {
            RoommateManager rm = Household.RoommateManager;
            Household h = actor != null ? actor.Household : null;
            if (rm == null || h == null || target == null || target.SimDescription == null) return -1;
            List<ulong> list = sSrmList.GetValue(rm) as List<ulong>;
            if (list == null) return -1;
            return SrmMax(h == Household.ActiveHousehold && (i == null || !i.Autonomous), rm.AcceptingRoommates, list.Count, rm.MaxNumRoommates,
                target.Household != h && !rm.IsNPCRoommate(target), h.CanAddSimDescriptionToHousehold(target.SimDescription));
        }

        public class SrmHook
        {
            public static void AskHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                int max = -1, was = 0;
                try
                {
                    max = SrmNewMax(actor, target, i);
                    if (max >= 0 && !ShortcutOn("secondroommate")) { PatchCounters()[kSrmWould]++; max = -1; }
                    if (max >= 0) { was = Household.RoommateManager.MaxNumRoommates; Household.RoommateManager.SetMaxRoommateNumber(max); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSrmWould + 2]++; max = -1; }
                if (max < 0) { AskOrig(actor, target, interaction, topic, i); return; }
                try { AskOrig(actor, target, interaction, topic, i); }
                finally
                {
                    bool added = Household.RoommateManager.IsNPCRoommate(target);
                    if (!added) Household.RoommateManager.SetMaxRoommateNumber(was);
                    PatchCounters()[kSrmWould + (added ? 1 : 2)]++;
                }
            }
            public static void AskOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives EA's method
        }
    }
}
