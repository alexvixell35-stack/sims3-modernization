using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of CopCarRider.cs (docs/12624). Real: EA's arrest with its own officer and police car, the back seat (Vehicle.PutIn), the reset of
    // the officer and everything that follows from it. Forced: the Sim is seated at once in place of walking to the car.
    public static partial class Fixes
    {
        static Sim sCcrSim;
        static SimArrestSituation sCcrSit;

        static string CcrMake()
        {
            sCcrSim = null; sCcrSit = null;
            RabbitHole hole = null;
            foreach (IPoliceStation p in Sims3.Gameplay.Queries.GetObjects<IPoliceStation>()) { hole = p as RabbitHole; if (hole != null) break; }
            if (hole == null) return "no police station";
            Sim who = null;
            foreach (Sim s in LotManager.Actors)
                if (s != null && s.IsNPC && s.IsHuman && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.SimDescription.AssignedRole == null
                    && s.Household != null && !s.Household.IsSpecialHousehold && s.Parent == null && s.Posture == s.Standing && s.LotCurrent != null && !s.LotCurrent.IsWorldLot) { who = s; break; }
            if (who == null) return "no Sim";
            SimArrestSituation sit = SimArrestSituation.Create(who.LotCurrent, who, hole);
            if (sit.Cop == null || sit.CopCar == null) return "no officer or car";
            typeof(Vehicle).GetMethod("PutIn", BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(Sim), typeof(bool) }, null).Invoke(sit.CopCar, new object[] { who, false });
            bool seated = who.Parent == sit.CopCar && who.Posture is SittingInVehicle;
            if (!seated) return "not seated";
            sCcrSim = who; sCcrSit = sit;
            // the stage in which the officer drives to the station with the arrested Sim; it is private in the game
            Type stage = typeof(SimArrestSituation).GetNestedType("GetCulpritInCar", BindingFlags.NonPublic);
            sit.SetState((Sims3.Gameplay.Autonomy.Situation)stage.GetConstructor(new Type[] { typeof(SimArrestSituation) }).Invoke(new object[] { sit }));
            // his first order, the drive to the arrest, has not begun yet: out of the queue, its place in the story is over
            foreach (Sims3.Gameplay.Interactions.InteractionInstance i in new List<Sims3.Gameplay.Interactions.InteractionInstance>(sit.Cop.InteractionQueue.InteractionList))
                if (i is SimArrestSituation.GoToCulpritsLocation) { i.InteractionObjectPair.ClearCallbacks(); sit.Cop.InteractionQueue.RemoveInteractionByRef(i); }  // its end would start the next stage
            return "seated in the police car: True";
        }

        // once the officer carries out that order he is reset, as the game or the player may do at any time
        static string CcrReset()
        {
            if (sCcrSim == null || sCcrSit == null || sCcrSit.Cop == null) return "nobody was seated";
            Sims3.Gameplay.Interactions.InteractionInstance now = sCcrSit.Cop.CurrentInteraction;
            bool busy = now is SimArrestSituation.GetInPoliceCar, seated = sCcrSim.Posture is SittingInVehicle && sCcrSim.Parent == sCcrSit.CopCar;
            if (busy && seated) sCcrSit.Cop.SetObjectToReset();
            return "officer busy with the drive: " + busy + ", arrested Sim in the car: " + seated + (busy ? "" : ", he does " + (now == null ? "nothing" : now.GetType().Name));
        }

        static string CcrForce()
        {
            if (sCcrSim == null || sCcrSit == null) return "nobody was seated; verdict: SETUP";
            bool car = sCcrSit.CopCar == null, gone = sCcrSim.HasBeenDestroyed || !Sims3.SimIFace.Objects.IsValid(sCcrSim.ObjectId);
            bool seated = !gone && sCcrSim.Posture is SittingInVehicle;
            string r = "police car removed: " + car + ", arrested Sim still in town: " + !gone + ", still in the car: " + seated;
            if (!gone) DiagLine("copcarrider numbers: posture " + sCcrSim.Posture.GetType().Name + ", position " + sCcrSim.Position);
            sCcrSim = null; sCcrSit = null;
            return r + "; verdict: " + (!car ? "SETUP" : gone || seated ? "BROKEN" : "FIXED");
        }

        public static object CopCarRiderCheck(string what)
        {
            string line = "copcarrider " + what + " (switch " + (ShortcutOn("copcarrider") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kCcrWould + "=" + (c[kCcrWould] > 0 ? 1 : 0) + ", done " + (kCcrWould + 1) + "=" + (c[kCcrWould + 1] > 0 ? 1 : 0) + ", errors " + (kCcrWould + 2) + "=" + c[kCcrWould + 2];
                else if (what == "make")
                {
                    for (int i = 0; i < 3; i++) c[kCcrWould + i] = 0;
                    line += CcrMake();
                }
                else if (what == "reset") line += CcrReset();
                else line += CcrForce();
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
