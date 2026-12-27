using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12564, two EA bug fixes, both on by default. [read in decompiled VisitSituation, SocialTest, Urnstone, KillSim]
    // gardenpraise: a guest who starts his visit outdoors gets the topic "Compliment Garden" with himself as its parameter;
    //   EA's test compares the host's home with the parameter's home, so it is false for every host. After EA's answer: true when
    //   the target lives on the lot where the guest is and a living plant stands there. [120553-120555] would / fixed / errors
    // housematemourn: story progression takes the dead Sim out of his household before Urnstone.FinalizeSimDeath, so "same
    //   household" never holds there and a housemate he was not close to does not mourn. After EA's two-argument method (the
    //   three-argument one is hooked by SimbotWater.cs; its only direct caller, the Grim Reaper, still has the dead Sim in his
    //   household): EA's Mourning for the original household. [120556-120558] would / fixed / errors
    public static partial class Fixes
    {
        const int kVmGarden = 120553, kVmMourn = 120556;

        // from ApplyTuned
        static void ApplyVisitMourn()
        {
            if (ShortcutOn("gardenpraise"))
                Patch(typeof(SocialTest), "TestComplimentGarden", new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(VmGardenHook), "PraiseHook", "PraiseOrig");
            if (ShortcutOn("housematemourn"))
                Patch(typeof(Urnstone), "FinalizeSimDeath", new Type[] { typeof(SimDescription), typeof(Household) }, typeof(VmDeathHook), "MateHook", "MateOrig");
        }

        // Counts first (no array); the array is made only on a lot that has plants.
        static bool VmGarden(Lot lot)
        {
            if (lot.CountObjects<Plant>() == 0) return false;
            foreach (Plant p in lot.GetObjects<Plant>()) if (p != null && p.Alive) return true;
            return false;
        }

        // Pure: does this member of the household get EA's Mourning?
        internal static bool VmMourns(bool isDead, bool hasBody, bool aliveOrPlayableGhost, bool knowsDead, bool mournsHim, bool heartBrokenForHim)
        {
            return !isDead && hasBody && aliveOrPlayableGhost && knowsDead && !mournsHim && !heartBrokenForHim;
        }

        static void VmMate(SimDescription d, SimDescription dead)
        {
            Sim s = d.CreatedSim;
            if (d == dead || s == null || s.BuffManager == null) return;
            BuffMourning.BuffInstanceMourning m = s.BuffManager.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
            BuffHeartBroken.BuffInstanceHeartBroken h = s.BuffManager.GetElement(BuffNames.HeartBroken) as BuffHeartBroken.BuffInstanceHeartBroken;
            if (!VmMourns(false, true, d.DeathStyle == SimDescription.DeathType.None || d.IsPlayableGhost, Relationship.Get(d, dead, false) != null,
                m != null && m.MissedSim == dead, h != null && h.MissedSim == dead)) return;
            if (!ShortcutOn("housematemourn")) { PatchCounters()[kVmMourn]++; return; }
            // as EA's own branch does it
            s.BuffManager.AddElement(BuffNames.Mourning, Urnstone.CalculateMourningMoodStrength(s, dead), Origin.FromWitnessingDeath);
            m = s.BuffManager.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
            if (m == null) return;
            m.MissedSim = dead;
            PatchCounters()[kVmMourn + 1]++;
        }

        public class VmGardenHook
        {
            public static bool PraiseHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (PraiseOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try
                {
                    if (actor == null || target == null || topic == null || topic.Parameter != actor.SimDescription) return false;
                    Lot lot = actor.LotCurrent;
                    if (lot == null || target.LotHome != lot || !VmGarden(lot)) return false;
                    bool on = ShortcutOn("gardenpraise");
                    PatchCounters()[on ? kVmGarden + 1 : kVmGarden]++;
                    return on;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmGarden + 2]++; return false; }
            }
            public static bool PraiseOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SocialTest.TestComplimentGarden
        }

        public class VmDeathHook
        {
            public static void MateHook(SimDescription deadSim, Household originalHousehold)
            {
                MateOrig(deadSim, originalHousehold);
                if (deadSim == null || originalHousehold == null) return;
                try { foreach (SimDescription d in originalHousehold.AllSimDescriptions) if (d != null) VmMate(d, deadSim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmMourn + 2]++; }
            }
            public static void MateOrig(SimDescription deadSim, Household originalHousehold) { } // receives Urnstone.FinalizeSimDeath (two arguments)
        }
    }
}
