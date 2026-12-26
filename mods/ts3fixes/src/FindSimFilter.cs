using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // findsimfilter (tuning kFindSimFilter, ON by default: exact; docs/3508).
    //
    // [verified, decompiled SocialComponent.FindSimOfRelationshipType(6 args)] used to pick opportunity sources and targets (and
    // by the 1- and 3-arg overloads). After FindAllSimsOfRelationshipType it filters pets, ghosts, service mummies, gender and home
    // world by walking the list and, on every reject, list.Remove(current) and a new enumerator from the start: O(n) per
    // removal, O(k * n) in all, with re-tests of entries already kept. With a large town most relationships fail the home-world
    // or ghost tests, so the walk restarts many times.
    // Fix: a swap of that overload (installed only when on at load): TimeTraveler runs EA's body (it waits for a situation);
    // otherwise EA's FindAllSimsOfRelationshipType, Remove(disallowedSim) once as EA does, then one List.RemoveAll with EA's
    // predicate (pure reads), then EA's RandomUtil.GetRandomObjectFromList. RemoveAll keeps the order, so the list and the random
    // draw are the same as EA's. On an exception in the one-pass part (EA's body would throw too) EA's body runs.
    //
    // Counters: [34664] would (a call, runtime switch off), [34665] one-pass calls, [34666] entries removed, [34667] errors.
    // 34668-34671 spare. Check: FindSimFilterChecks.cs.
    public static partial class Fixes
    {
        const int kFsfWould = 34664, kFsfFast = 34665, kFsfRemoved = 34666, kFsfErrors = 34667;

        static void ApplyFindSimFilter()
        {
            if (!ShortcutOn("findsimfilter")) return;
            Patch(typeof(SocialComponent), "FindSimOfRelationshipType",
                new Type[] { typeof(OpportunityRelationshipTypes), typeof(object[]), typeof(LongTermRelationshipTypes), typeof(Sim), typeof(CASAgeGenderFlags), typeof(bool) },
                typeof(FsfHook), "FindHook", "FindOrig");
        }

        // Pure (also used by the check): EA's reject test, one entry.
        internal static bool FsfReject(bool isPet, bool isGhost, bool playableGhost, bool ghostType, bool isMummy, bool isService,
            bool genderOk, bool mustLiveHere, bool livesHere)
        {
            return isPet || (isGhost && !playableGhost && !ghostType) || (!isGhost && ghostType) || (isMummy && isService) || !genderOk || (mustLiveHere && !livesHere);
        }

        public class FsfHook
        {
            public Sim FindHook(OpportunityRelationshipTypes simType, object[] data, LongTermRelationshipTypes targetLTR, Sim disallowedSim, CASAgeGenderFlags genderRequirement, bool mustLiveInCurrentWorld)
            {
                if (simType == OpportunityRelationshipTypes.TimeTraveler) return FindOrig(simType, data, targetLTR, disallowedSim, genderRequirement, mustLiveInCurrentWorld);
                if (!ShortcutOn("findsimfilter")) { PatchCounters()[kFsfWould]++; return FindOrig(simType, data, targetLTR, disallowedSim, genderRequirement, mustLiveInCurrentWorld); }
                List<Sim> list;
                int removed;
                try
                {
                    object self = this;
                    SocialComponent sc = (SocialComponent)self;
                    list = sc.FindAllSimsOfRelationshipType(simType, data, targetLTR, disallowedSim);
                    list.Remove(disallowedSim);
                    WorldName world = GameUtils.GetCurrentWorld();
                    bool ghostType = simType == OpportunityRelationshipTypes.GhostAcquaintanceOrHigher;
                    List<Sim> keep = new List<Sim>(list.Count);  // a loop, no RemoveAll: its closure would be held while FindOrig waits, and the game cannot save it
                    for (int i = 0; i < list.Count; i++)
                    {
                        Sim s = list[i];
                        SimDescription d = s.SimDescription;
                        if (!FsfReject(s.IsPet, d.IsGhost, d.IsPlayableGhost, ghostType, d.IsMummy, d.IsServicePerson,
                            (d.Gender & genderRequirement) != 0, mustLiveInCurrentWorld, d.HomeWorld == world)) keep.Add(s);
                    }
                    removed = list.Count - keep.Count;
                    list = keep;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFsfErrors]++; return FindOrig(simType, data, targetLTR, disallowedSim, genderRequirement, mustLiveInCurrentWorld); }
                int[] c = PatchCounters();
                c[kFsfFast]++;
                c[kFsfRemoved] += removed;
                return list.Count > 0 ? RandomUtil.GetRandomObjectFromList(list) : null;
            }
            public Sim FindOrig(OpportunityRelationshipTypes simType, object[] data, LongTermRelationshipTypes targetLTR, Sim disallowedSim, CASAgeGenderFlags genderRequirement, bool mustLiveInCurrentWorld) { return null; } // receives EA's body
        }
    }
}
