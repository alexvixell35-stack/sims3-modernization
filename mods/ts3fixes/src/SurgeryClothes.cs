using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/2318 surgeryclothes: with NRaas MasterController Integration plastic surgery only works in everyday, formal, sleep, swim or sports clothes. A Sim in a work uniform, outdoor clothes or a costume gets a message and the money back.
    // Here such a Sim wears the everyday clothes during the operation.
    public static partial class Fixes
    {
        static bool sSgcTried;

        static void SurgeryClothesPatch()   // with the other mod methods, once the mod is there
        {
            if (sSgcTried) return;
            Assembly mod = GameAssembly("NRaasMasterControllerIntegration");
            Type t = mod == null ? null : mod.GetType("NRaas.MasterControllerSpace.Interactions.PlasticSurgeryEx");
            if (t == null) return;
            sSgcTried = true;
            Patch(t, "StartPlasticSurgeryCAS", new Type[] { typeof(Sim), typeof(Hospital.SurgeryTypes) }, typeof(SurgeryClothesHook), "StartHook", "StartOrig");
        }

        public class SurgeryClothesHook
        {
            public static bool StartHook(Sim sim, Hospital.SurgeryTypes type)
            {
                const OutfitCategories fine = OutfitCategories.Everyday | OutfitCategories.Formalwear | OutfitCategories.Sleepwear | OutfitCategories.Swimwear | OutfitCategories.Athletic;   // the mod's own list
                if (sim == null || sim.SimDescription == null || (sim.CurrentOutfitCategory & fine) != 0 || !ShortcutOn("surgeryclothes")) return StartOrig(sim, type);
                OutfitCategories was = sim.CurrentOutfitCategory;
                int index = sim.CurrentOutfitIndex;
                sim.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
                try { return StartOrig(sim, type); }
                finally { if (!sim.HasBeenDestroyed) sim.SwitchToOutfitWithoutSpin(was, index); }
            }

            public static bool StartOrig(Sim sim, Hospital.SurgeryTypes type) { return false; }   // receives the mod's body
        }
    }
}
