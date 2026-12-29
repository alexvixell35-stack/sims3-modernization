using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of SaveUnlock.cs (docs/12611). Real: EA's lock, EA's deletion of a townsperson, EA's save check. SIMULATED: the locked
    // action (turning into a PlantSim) is made but does not run. Nothing is saved.
    public static partial class Fixes
    {
        static InteractionInstance sSuGone;
        const string kSuKey = "Gameplay/ActorSystems/PlantSimTransform:DisableSave";

        public static object SaveUnlockCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("saveunlock");
            string line = "saveunlock " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                if (what == "result") line += "would " + kSuWould + "=" + (c[kSuWould] > 0 ? 1 : 0) + ", done " + (kSuWould + 1) + "=" + (c[kSuWould + 1] > 0 ? 1 : 0) + ", errors " + (kSuWould + 2) + "=" + c[kSuWould + 2];
                else if (what == "order") line += SuOrder();
                else line += SuForce(on);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string SuOrder()
        {
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.IsSelectable || s.InteractionQueue == null || s.SimDescription.ChildOrBelow) continue;
                sSuGone = Sim.BecomePlantSim.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, false);
                Sims3.Gameplay.Gameflow.Singleton.DisableSave(sSuGone, kSuKey);
                s.Destroy();
                return "a townsperson blocks saving and is deleted";
            }
            return "nobody to delete";
        }

        static string SuAsk()
        {
            string key;
            try { return Sims3.Gameplay.Gameflow.Singleton.IsSaveDisabled(out key) ? "blocked" : "free"; }
            catch (NullReferenceException) { return "crash"; }
        }

        static string SuForce(bool on)
        {
            if (sSuGone == null || sSuGone.InstanceActor == null) return "no deleted Sim; verdict: SETUP";
            bool queue = sSuGone.InstanceActor.InteractionQueue != null;
            string gone = SuAsk(), again = SuAsk();
            Sims3.Gameplay.Gameflow.Singleton.EnableSave(sSuGone);
            sSuGone = null;
            // control: a lock of an action that runs keeps blocking
            string live = "nobody busy";
            foreach (Sim s in LotManager.Actors)
            {
                InteractionInstance i = s == null || s.InteractionQueue == null ? null : s.CurrentInteraction;
                if (i == null || i.InstanceActor != s || !s.InteractionQueue.IsInteractionRunning(i)) continue;
                Sims3.Gameplay.Gameflow.Singleton.DisableSave(i, kSuKey);
                live = SuAsk();
                Sims3.Gameplay.Gameflow.Singleton.EnableSave(i);
                break;
            }
            string after = SuAsk();
            string v = queue ? "SETUP" : live != "blocked" || after != "free" ? "WRONG" : gone == "crash" && again == "crash" ? "BROKEN" : gone == "free" && again == "free" ? "FIXED" : "WRONG";
            return "after the Sim is deleted the save check says " + gone + ", again " + again + "; while another Sim's action runs " + live + ", without locks " + after + "; verdict: " + v;
        }
    }
}
