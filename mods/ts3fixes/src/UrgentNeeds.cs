using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;

namespace Ts3Fixes
{
    // "Has this Sim an urgent need?", one answer for all fixes that let a Sim carry on with something (docs/9103, 9203, 9602, 10102).
    // An occult or a robot has other needs in the place of ours, so a list of hunger, sleep and bladder does not see them. EA's own
    // moodlets and thresholds [verified, shipped tuning]. No switch: each fix that asks has its own. This file is the same, byte for
    // byte, on every branch that has it, so the branches merge in any order.
    public static partial class Fixes
    {
        // What EA shows for food, sleep, the toilet, and what stands in their place: a vampire's thirst, a mermaid's skin, an alien's
        // brain power, a Plumbot's battery and upkeep, a PlantSim's water. SimBots have our needs, and a short circuit.
        static readonly BuffNames[] sUrnMoodlets = { BuffNames.Hungry, BuffNames.VeryHungry, BuffNames.Starving, BuffNames.Sleepy, BuffNames.Tired, BuffNames.Exhausted, BuffNames.HasToPee, BuffNames.ReallyHasToPee,
            BuffNames.Thirsty, BuffNames.VeryThirsty, BuffNames.MadlyThirsty, BuffNames.MermaidChapped, BuffNames.MermaidFlakey, BuffNames.MermaidDehydrated, BuffNames.DryingUp,
            BuffNames.ABPNeedRestoration, BuffNames.ABPRestorationRequired, BuffNames.ABPMentallyRavenous, BuffNames.BatteriesRunningLow, BuffNames.BatteriesDepleted, BuffNames.NeedsRepairs, BuffNames.Malfunctioning,
            BuffNames.PlantSimDehydrated, BuffNames.ShortOut, BuffNames.OnFire };
        // EA has no limit at which a dry mermaid stops working: her second moodlet begins at -61, where a human stops for food (-62).
        static readonly BuffNames[] sUrnDry = { BuffNames.MermaidFlakey, BuffNames.MermaidDehydrated, BuffNames.DryingUp };
        static readonly CommodityKind[] sUrnKinds = { CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.Energy, CommodityKind.Hygiene, CommodityKind.VampireThirst, CommodityKind.MermaidDermalHydration,
            CommodityKind.AlienBrainPower, CommodityKind.BatteryPower, CommodityKind.Maintenence };
        static readonly FieldInfo sUrnHunger = typeof(Motives).GetField("kStressExitHunger", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        // EA shows a moodlet for a low need: no new work of his own choice now.
        internal static bool UrgentNeed(Sim s) { return s.BuffManager.HasAnyElement(sUrnMoodlets) || s.Motives.InMotiveDistress; }

        // So low that EA ends work for it (its stress test), and the same for the needs which that test does not know.
        internal static bool UrgentStress(Sim s) { return s.Motives.StressInteractionTest() || UrgentThirst(s) || s.BuffManager.HasAnyElement(sUrnDry); }

        // A vampire's thirst at the limit EA has for hunger.
        internal static bool UrgentThirst(Sim s) { return sUrnHunger != null && UrnThirsty(s.Motives.HasMotive(CommodityKind.VampireThirst), s.Motives.GetValue(CommodityKind.VampireThirst), (float)sUrnHunger.GetValue(null)); }

        // Does this action see to a need?
        internal static bool SeesToNeed(InteractionInstance i)
        {
            if (i != null) foreach (CommodityKind k in sUrnKinds) if (i.IsInteractionProvidingSatiableMotive(k)) return true;
            return false;
        }

        // Pure rows, for the checks of the fixes that use this.
        internal static bool UrnThirsty(bool has, float thirst, float limit) { return has && thirst <= limit; }
        internal static bool UrnRows() { return UrnThirsty(true, -62f, -62f) && !UrnThirsty(true, -61f, -62f) && !UrnThirsty(false, -100f, -62f); }
    }
}
