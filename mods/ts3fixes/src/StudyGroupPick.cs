using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // studygrouppick (docs/12546, on by default: EA bug fix). [read in decompiled Sim.CreateStudyGroup, CreateStudyGroupSocial, GroupingSituation]
    // "Create Study Group" offers every student on the lot the Sim knows, also one who is out with another group or on a date, or who
    // cannot be socialised with; the social version refuses both. Its window also lets the player choose as many guests as a whole
    // group holds, and the leader comes on top.
    // Fix: the two tests of the social version on EA's finished list, and the window's maximum = EA's group size less the leader (as
    // the group invitations on the phone do it). The list has one caller, which opens the window straight after it, with no yield between.
    // [120523] would (switch off), [120524] fixed (lists with a Sim taken out), [120525] errors
    public static partial class Fixes
    {
        const int kStgpWould = 120523;
        static readonly Type sSgpPick = typeof(Sim).GetNestedType("CreateStudyGroup", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sSgpMax = sSgpPick == null ? null : sSgpPick.GetField("sNumberOfSimsForGroupStudy", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static int sSgpEa = -1, sSgpSet = -1;  // the window's maximum as the game has it / as we left it

        // from ApplyTuned
        static void ApplyStudyGroupPick()
        {
            if (!ShortcutOn("studygrouppick")) return;
            if (sSgpPick == null) { AppliedLog().Add("studygrouppick: not found: Sim.CreateStudyGroup"); return; }
            if (sSgpMax == null) AppliedLog().Add("studygrouppick: not found: sNumberOfSimsForGroupStudy (list only)");
            Patch(sSgpPick, "GetPotentialGroupStudySims", new Type[] { typeof(Sim) }, typeof(SgpHook), "PickHook", "PickOrig");
        }

        // Pure: guests the window may take; never more than the game's own maximum, never less than one
        internal static int SgpRoom(int window, int groupSize)
        {
            return Math.Max(1, Math.Min(window, groupSize - 1));
        }

        // Set before each window; with the switch off the game's own value comes back.
        static void SgpWindow(bool on)
        {
            if (sSgpMax == null) return;
            int now = (int)sSgpMax.GetValue(null);
            if (now != sSgpSet) sSgpEa = now;  // first time, or somebody else changed it since
            sSgpSet = on ? SgpRoom(sSgpEa, GroupingSituation.kMaxNumberSims) : sSgpEa;
            if (sSgpSet != now) sSgpMax.SetValue(null, sSgpSet);
        }

        static List<Sim> SgpFilter(List<Sim> all)
        {
            try
            {
                bool on = ShortcutOn("studygrouppick");
                SgpWindow(on);
                if (all == null) return all;
                List<Sim> free = new List<Sim>(all.Count);
                foreach (Sim s in all) if (!s.IsInGroupingSituation() && s.CanBeSocializedWith) free.Add(s);
                if (free.Count == all.Count) return all;
                PatchCounters()[on ? kStgpWould + 1 : kStgpWould]++;
                return on ? free : all;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStgpWould + 2]++; return all; }
        }

        public class SgpHook
        {
            public static List<Sim> PickHook(Sim actor) { return SgpFilter(PickOrig(actor)); }
            public static List<Sim> PickOrig(Sim actor) { return new List<Sim>(); } // receives Sim.CreateStudyGroup.GetPotentialGroupStudySims
        }
    }
}
