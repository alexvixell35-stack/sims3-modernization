using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // shortoutalone (tuning kShortOutAlone, ON by default, restores EA intent; docs/2560).
    //
    // [verified, decompiled BuffShortOut] OnAddition gives a shorted-out SimBot EA's short timeout
    // kTimeOutLengthIfAlone (60 min, tuning comment: "used if the only member of the household is a Frankenstein")
    // only when actor.Household.NumMembers == 1; otherwise the buff keeps its XML timeout (240 min) so a housemate can
    // repair it (RepairFrankenstein). NumMembers is mMembers.Count, which counts every description: humans AND pets
    // (Household.Members.Add puts pets in mPetSimDescriptions but also in mAllSimDescriptions, and Count reads that).
    // A SimBot living alone with a cat, dog or horse therefore waits 240 min although nobody can repair it.
    // Fix: after EA's OnAddition, when EA did not apply the alone timeout (NumMembers != 1) and the household has
    // exactly one non-pet member (NumMembers minus the pet descriptions, so EA's IntroTutorial hidden count is kept),
    // set the same field to EA's kTimeOutLengthIfAlone. EA's value is read at use; nothing else changes.
    // Applies to all Sims (a buff timeout is not a teleport, a fake or a save change; CLAUDE.md, docs/1024).
    //
    // Counters: [13500] alone timeout applied (NPC), [13501] applied (household or selected Sim), [13502] errors,
    //   [14360] would: switch off at run time (hook in), a Sim alone but for pets kept EA's long timeout (same read-only test).
    // Check: ShortOutAloneChecks.cs.
    public static partial class Fixes
    {
        const int kSoaNpc = 13500, kSoaHh = 13501, kSoaErrors = 13502, kSoaWould = 14360;

        static void ApplyShortOutAlone()
        {
            if (!ShortcutOn("shortoutalone")) return;
            Patch(typeof(BuffShortOut), "OnAddition", typeof(SoaHook), "OnAdditionHook", "OnAdditionOrig");
        }

        // Pure (also used by the check): should the alone timeout go in where EA's own test did not put it?
        // numMembers = EA's NumMembers, pets = the pet descriptions among them.
        internal static bool SoaAlone(int numMembers, int pets)
        {
            return numMembers != 1 && pets > 0 && numMembers - pets == 1;
        }

        static int SoaPets(Household h)
        {
            return h.AllSimDescriptions.Count - h.SimDescriptions.Count;
        }

        public class SoaHook
        {
            public void OnAdditionHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                OnAdditionOrig(bm, bi, travelReaddition);
                try
                {
                    Sim a = bm == null ? null : bm.Actor;
                    Household h = a == null ? null : a.Household;
                    if (h == null || bi == null) return;
                    if (!SoaAlone(h.NumMembers, SoaPets(h))) return;
                    // Read-only test above (household counts); OnAddition runs only when ShortOut is added.
                    if (!ShortcutOn("shortoutalone")) { PatchCounters()[kSoaWould]++; return; }
                    bi.mTimeoutCount = BuffShortOut.kTimeOutLengthIfAlone;
                    PatchCounters()[IsPlayerSim(a) ? kSoaHh : kSoaNpc]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSoaErrors]++; }
            }
            public void OnAdditionOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffShortOut.OnAddition's original body
        }
    }
}
