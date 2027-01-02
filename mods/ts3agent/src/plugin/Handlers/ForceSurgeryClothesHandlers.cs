using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // cas_surgery_force (docs/2318, ts3fixes SurgeryClothes.cs), with NRaas MasterController Integration:
    //   {"op":"start"}: a grown-up of the household in outdoor clothes starts the mod's own step for a face operation. {"op":"state"}: is the operation screen open, what did the step answer, what does the Sim wear?
    public static partial class Handlers
    {
        delegate bool SgfStart(Sim sim, Hospital.SurgeryTypes type);
        static SgfStart sSgfStart;
        static Sim sSgfSim;
        static string sSgfAnswer = "not started";

        static void RegisterForceSurgeryClothes()
        {
            Dispatcher.Register("cas_surgery_force", CasSurgeryForce);
        }

        static object CasSurgeryForce(Args a)
        {
            if (a.Str("op") == "start")
            {
                RequireLive();
                MethodInfo m = null;
                foreach (Assembly x in AppDomain.CurrentDomain.GetAssemblies())
                    if (x.GetName().Name == "NRaasMasterControllerIntegration") m = x.GetType("NRaas.MasterControllerSpace.Interactions.PlasticSurgeryEx").GetMethod("StartPlasticSurgeryCAS");
                if (m == null) throw new Exception("needs NRaas MasterController Integration");
                sSgfStart = (SgfStart)Delegate.CreateDelegate(typeof(SgfStart), m);   // bind-ok: a static method of the mod, signature above
                sSgfSim = null;
                foreach (Sim s in Household.ActiveHousehold.Sims) if (s.IsHuman && s.SimDescription.YoungAdultOrAbove) { sSgfSim = s; break; }
                if (sSgfSim == null) throw new Exception("no grown-up in the household");
                sSgfSim.InteractionQueue.CancelAllInteractions();
                sSgfSim.SwitchToOutfitWithoutSpin(OutfitCategories.Outerwear);
                sSgfAnswer = "waiting";
                Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(SgfRun));
            }
            Dictionary<string, object> r = new Dictionary<string, object>();
            bool open = GameStates.NextInWorldStateId != Sims3.Gameplay.InWorldState.SubState.LiveMode;
            r["open"] = open;
            r["answer"] = sSgfAnswer;
            r["line"] = "surgeryclothes: screen " + (open ? "open" : "closed") + ", step " + sSgfAnswer + ", " + (sSgfSim == null ? "no Sim" : sSgfSim.FullName + " wears " + sSgfSim.CurrentOutfitCategory);
            return r;
        }

        static void SgfRun()
        {
            try { sSgfAnswer = "answered " + sSgfStart(sSgfSim, Hospital.SurgeryTypes.PlasticSurgeryFaceCheap); }
            catch (Exception e) { sSgfAnswer = "threw " + e.GetType().Name + " " + e.Message; }
        }
    }
}
