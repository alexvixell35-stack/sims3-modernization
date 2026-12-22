using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // robotrepairshock (tuning kRobotRepairShock, ON by default, restores EA intent; docs/5502). A robot whose electrical
    // repair fails is Energized, as on every other object, instead of singed.
    //
    // [verified, decompiled; every Origin.FromFailedRepair site checked for an IsRobot branch] TV, Stereo, WallMountedSpeaker,
    // Dishwasher, KaraokeMachine, ScienceResearchStation, VendingMachine, TrashCompactor, HotTub, TimeMachine, Teleporter and the
    // store objects (Pinball, Gumball, SleepPod, FootMassageChair, PetFeedingStation, RoutineMachine) branch on
    // SimDescription.IsRobot and give BuffNames.Energized (Origin.FromElectricity) instead of BuffSinged.SingeViaInteraction.
    // Four repair interactions have no such branch and singe a robot (Singed outfit, SingedElectricity):
    // Computer.RepairComputer, WashingMachine+Repair, NectarMaker+Repair and TattooChair+RepairBase.
    // Fix: BuffSinged.SingeViaInteraction, when called with Origin.FromFailedRepair by one of those four for a robot, gives
    // Energized (EA's own AddElement call of the majority) instead. The site keeps its own animation. Other callers
    // (ElectroDanceSphere's non-repair shocks, which also pass FromFailedRepair) are left to EA. No tuning value changes.
    // Applies to all Sims (a buff choice, not a teleport, a fake or a save-format change; docs/1024).
    //
    // Counters: [46630] would (robot singed by one of the four, switch off), [46631] Energized instead, [46632] errors.
    // Check: RobotRepairShockChecks.cs.
    public static partial class Fixes
    {
        const int kRrsWould = 46630, kRrsFixed = 46631, kRrsErrors = 46632;
        static Type[] sRrsTypes;

        static void ApplyRobotRepairShock()
        {
            if (!ShortcutOn("robotrepairshock")) return;
            BindingFlags nb = BindingFlags.Public | BindingFlags.NonPublic;
            Type wm = typeof(WashingMachine).GetNestedType("Repair", nb), nm = typeof(NectarMaker).GetNestedType("Repair", nb),
                tc = typeof(TattooChair).GetNestedType("RepairBase", nb);
            string miss = SpNames("WashingMachine+Repair", wm, "NectarMaker+Repair", nm, "TattooChair+RepairBase", tc);
            if (miss.Length > 0) AppliedLog().Add("robotrepairshock: not found (left to EA): " + miss);
            sRrsTypes = new Type[] { typeof(Computer.RepairComputer), wm, nm, tc };
            Patch(typeof(BuffSinged), "SingeViaInteraction", new Type[] { typeof(IOutfitChangeInteraction), typeof(Origin), typeof(IGameObject) },
                typeof(RrShockHook), "SingeHook", "SingeOrig");
        }

        // Pure (also used by the check): Energized instead of the singe?
        internal static bool RrsEnergize(bool failedRepair, bool robot, bool outlier) { return failedRepair && robot && outlier; }

        internal static bool RrsOutlier(object oci)
        {
            if (oci == null || sRrsTypes == null) return false;
            Type t = oci.GetType();
            foreach (Type o in sRrsTypes) if (o != null && o.IsAssignableFrom(t)) return true;
            return false;
        }

        public class RrShockHook
        {
            public static void SingeHook(IOutfitChangeInteraction oci, Origin origin, IGameObject singedByObject)
            {
                int[] c = PatchCounters();
                try
                {
                    InteractionInstance ii = oci as InteractionInstance;
                    Sim a = ii != null ? ii.InstanceActor : null;
                    if (a != null && a.SimDescription != null && a.BuffManager != null
                        && RrsEnergize(origin == Origin.FromFailedRepair, a.SimDescription.IsRobot, RrsOutlier(oci)))
                    {
                        if (ShortcutOn("robotrepairshock"))
                        {
                            a.BuffManager.AddElement(BuffNames.Energized, Origin.FromElectricity);
                            c[kRrsFixed]++;
                            return;
                        }
                        c[kRrsWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRrsErrors]++; }
                SingeOrig(oci, origin, singedByObject);
            }
            public static void SingeOrig(IOutfitChangeInteraction oci, Origin origin, IGameObject singedByObject) { }
        }
    }
}
