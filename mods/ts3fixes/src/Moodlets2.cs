using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Moodlets that EA's own code gives or takes away, but not in every place it should (docs/12245). No tuning value changes and
    // no number of ours. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   massagebackache [115050-115052] ON  a Deep Tissue or Swedish massage on the massage table also cures Backache and Overworked
    //                                       when the Sim is not Sore, as the day spa does
    //   vibrateamused   [115053-115055] ON  the vibrating bed gives EA's Amused with a time limit, not the one that belongs to the Fun bar
    //   prankamused     [115056-115058] ON  the same for a booby trap, a fairy trap and mixology advice from a bartender
    public static partial class Fixes
    {
        const int kMduBack = 115050, kMduBed = 115053, kMduPrank = 115056;
        const BindingFlags kMduAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). MduDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool MduTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void MduDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool MduHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sMduGive = typeof(MassageTable).GetNestedType("GiveMassage", kMduAll);
        static readonly FieldInfo sMduWhat = sMduGive == null ? null : sMduGive.GetField("mMassInfo", kMduAll);
        static readonly FieldInfo sMduWho = sMduGive == null ? null : sMduGive.GetField("mMassagee", kMduAll);

        static void ApplyMoodlets2()
        {
            if (ShortcutOn("massagebackache") && MduHave("massagebackache", sMduWhat, "GiveMassage.mMassInfo") && MduHave("massagebackache", sMduWho, "GiveMassage.mMassagee"))
                Patch(sMduGive, "GiveLoopDelegate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(MduMassageHook), "LoopHook", "LoopOrig");
            if (ShortcutOn("vibrateamused") || ShortcutOn("prankamused"))
                Patch(typeof(BuffManager), "AddBuff", new Type[] { typeof(BuffNames), typeof(int), typeof(float), typeof(bool), typeof(MoodAxis), typeof(Origin), typeof(bool) }, typeof(MduBedHook), "AddHook", "AddOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA's test for a massage that ended normally: the time is over and nothing else stopped one of the two.
        internal static bool MduEnded(ExitReason giver, ExitReason getter)
        {
            const ExitReason stop = ExitReason.TimedOut | ExitReason.MoodFailure | ExitReason.HigherPriorityNext | ExitReason.UserCanceled | ExitReason.PriorityOverride;
            return (giver & ExitReason.StageComplete) != 0 && ((giver | getter) & stop) == 0;
        }

        // The kinds for which EA removes the three moodlets.
        internal static bool MduHeals(MassageTable.MassageType t) { return t == MassageTable.MassageType.DeepTissue || t == MassageTable.MassageType.Swedish; }

        internal static bool MduBedAmused(BuffNames guid, Origin origin) { return guid == BuffNames.Amused && origin == Origin.FromVibratingBed; }

        // The origins of EA's other places that give Amused for one event. The Fun bar's own has the origin None.
        internal static bool MduPrankAmused(BuffNames guid, Origin origin)
        {
            return guid == BuffNames.Amused && (origin == Origin.FromPrankWhoopeeCushion || origin == Origin.FromPrankComputer || origin == Origin.FromFairy || origin == Origin.FromBartenderMixologyAdvice);
        }

        // ---- massagebackache ---------------------------------------------------------------------------------------------

        public class MduMassageHook
        {
            // The last call of the loop sets StageComplete; EA then gives the moodlets, and removes the three only when Sore is there.
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                LoopOrig(smc, loopData);
                try
                {
                    Sim giver = ((InteractionInstance)(object)this).InstanceActor, getter = (Sim)sMduWho.GetValue(this);
                    if (giver == null || getter == null || !MduEnded(giver.ExitReason, getter.ExitReason) || !MduHeals(((MassageTable.MassageInfo)sMduWhat.GetValue(this)).mType)) return;
                    BuffManager bm = getter.BuffManager;
                    if (bm.HasElement(BuffNames.Sore) || !bm.HasAnyElement(BuffNames.Overworked, BuffNames.Backache) || !MduTry("massagebackache", kMduBack)) return;
                    bm.RemoveElement(BuffNames.Overworked);
                    bm.RemoveElement(BuffNames.Backache);
                    MduDone(!bm.HasAnyElement(BuffNames.Overworked, BuffNames.Backache), kMduBack);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMduBack + 2]++; }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        // ---- vibrateamused, prankamused ---------------------------------------------------------------------------------

        public class MduBedHook
        {
            // BedVibrate and CuddleRelaxingVibrate are the only two that use this origin.
            public bool AddHook(BuffNames guid, int moodValue, float timeoutLength, bool timeoutPaused, MoodAxis axisEffected, Origin origin, bool considerDelayTimer)
            {
                bool bed = MduBedAmused(guid, origin);
                int would = bed ? kMduBed : kMduPrank;
                // Refused: EA's table lets a Plumbot with the humor chip have Amused, and no Plumbot the timed one. Then EA's own stays.
                if (!(bed || MduPrankAmused(guid, origin)) || !MduTry(bed ? "vibrateamused" : "prankamused", would)
                    || !AddOrig(BuffNames.AmusedWithTimeout, moodValue, timeoutLength, timeoutPaused, axisEffected, origin, considerDelayTimer))
                    return AddOrig(guid, moodValue, timeoutLength, timeoutPaused, axisEffected, origin, considerDelayTimer);
                MduDone(((BuffManager)(object)this).HasElement(BuffNames.AmusedWithTimeout), would);
                // Told true, the bartender talk looks up Amused by name to see whether it is a bad moodlet, and would find null. Told
                // false, it counts the talk as a good one, which is what EA does with Amused.
                return origin != Origin.FromBartenderMixologyAdvice;
            }
            public bool AddOrig(BuffNames guid, int moodValue, float timeoutLength, bool timeoutPaused, MoodAxis axisEffected, Origin origin, bool considerDelayTimer) { return false; }
        }
    }
}
