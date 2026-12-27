using System;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12566, two EA bug fixes, on by default. [read in decompiled BuffWalkOfShame, BuffInstance, Sim, Lifeguard, Interaction]
    // walkshamehome: Walk of Shame ends when the Sim comes home, by a listener the one Buff object of all Sims puts on
    //   Sim.OnLotChangedEvent. The first Sim who loses the moodlet takes it off for everybody, and a load does not put it on again
    //   (BuffInstance.OnLoadFixup never calls OnAddition). Our own listener does the same for every Sim, from load to quit; it stays
    //   out while EA's is there. [120570-120572] would / fixed / errors
    // cprwait: an injured beach visitor gets up after kInjuryTimeout minutes although a lifeguard is running to him; the drowning Sim
    //   keeps waiting while his rescuer is on the way. The injured one now waits as well, up to three times EA's time.
    //   LoopData is a struct that DoLoop fills again each round, so not calling EA's method is what keeps him down (EA's own
    //   "mLifeTime = 0f" in DrownDelegate has no other effect). [120573-120575] would / fixed / errors, once per injury
    public static partial class Fixes
    {
        const int kWshSlot = 120570, kCpwSlot = 120573, kCpwTimes = 3;
        const BindingFlags kShoreAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sWshEvent = typeof(Sim).GetField("sOnLotChangedDelegates", kShoreAll);
        static readonly FieldInfo sCpwRescued = typeof(Lifeguard.FakeInjury).GetField("mWasRescued", kShoreAll);
        static readonly FieldInfo sCpwTimeout = typeof(Lifeguard.FakeInjury).GetField("kInjuryTimeout", kShoreAll);
        static ulong sCpwCounted;  // the injured Sim whose wait is counted already

        // from ApplyTuned
        static void ApplyShoreLife()
        {
            // Not behind its switch: the listener counts what it would do when off.
            if (sWshEvent == null) AppliedLog().Add("walkshamehome: Sim.sOnLotChangedDelegates not found, not listening");
            else
            {
                World.OnWorldLoadFinishedEventHandler -= WshLoaded;
                World.OnWorldLoadFinishedEventHandler += WshLoaded;
                World.OnWorldQuitEventHandler -= WshQuit;
                World.OnWorldQuitEventHandler += WshQuit;
            }
            if (!ShortcutOn("cprwait")) return;
            if (sCpwRescued == null || sCpwTimeout == null) AppliedLog().Add("cprwait: Lifeguard.FakeInjury.mWasRescued or kInjuryTimeout not found, not patched");
            else Patch(typeof(Lifeguard.FakeInjury), "InjuryDelegate", typeof(CprWaitHook), "InjuryHook", "InjuryOrig");
        }

        // ---- walkshamehome ----
        static void WshLoaded(object sender, EventArgs e)
        {
            Sim.OnLotChangedEvent -= WshArrived;
            Sim.OnLotChangedEvent += WshArrived;
        }

        static void WshQuit(object sender, EventArgs e)
        {
            Sim.OnLotChangedEvent -= WshArrived;
            sCpwCounted = 0;
        }

        // Runs for every lot change in town, so the lot is compared first.
        static void WshArrived(Sim sim, Lot oldLot, Lot newLot)
        {
            try
            {
                if (newLot == null || sim == null || newLot != sim.LotHome) return;
                BuffManager buffs = sim.BuffManager;
                if (buffs == null || !buffs.HasElement(BuffNames.WalkOfShame) || WshEaListens()) return;
                if (!ShortcutOn("walkshamehome")) { PatchCounters()[kWshSlot]++; return; }
                buffs.RemoveElement(BuffNames.WalkOfShame);
                PatchCounters()[kWshSlot + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWshSlot + 2]++; }
        }

        // EA's listener may come after ours in the same event; it serves every Sim while it is there.
        static bool WshEaListens()
        {
            Delegate all = sWshEvent.GetValue(null) as Delegate;
            if (all == null) return false;
            foreach (Delegate d in all.GetInvocationList()) if (d.Target is BuffWalkOfShame) return true;
            return false;
        }

        // ---- cprwait ----
        // Time is up, nobody has reached him, and the longest wait is not over.
        internal static bool CpwLate(bool rescued, float life, float timeout) { return !rescued && life >= timeout && life < timeout * kCpwTimes; }

        // Is a Sim on his way to him (running, not only queued)?
        static bool CpwHelpComes(Sim hurt)
        {
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s == hurt) continue;
                Lifeguard.GiveCPR cpr = s.CurrentInteraction as Lifeguard.GiveCPR;
                if (cpr != null && cpr.Target == hurt) return true;
            }
            return false;
        }

        // True: he stays down for this round of the loop.
        static bool CpwWait(Lifeguard.FakeInjury injury, float life)
        {
            try
            {
                Sim hurt = injury.Actor;
                ulong id = hurt.SimDescription.SimDescriptionId;
                if (!CpwLate((bool)sCpwRescued.GetValue(injury), life, (float)sCpwTimeout.GetValue(null)))
                {
                    if (sCpwCounted == id) sCpwCounted = 0;  // rescued, given up, or a new injury
                    return false;
                }
                bool comes = CpwHelpComes(hurt), on = ShortcutOn("cprwait");
                if (comes && sCpwCounted != id) PatchCounters()[on ? kCpwSlot + 1 : kCpwSlot]++;
                if (comes && on) { sCpwCounted = id; return true; }
                if (sCpwCounted == id) sCpwCounted = 0;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCpwSlot + 2]++; return false; }
        }

        public class CprWaitHook
        {
            public void InjuryHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                if (!CpwWait((Lifeguard.FakeInjury)(object)this, loopData.mLifeTime)) InjuryOrig(smc, loopData);
            }
            public void InjuryOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { } // receives Lifeguard.FakeInjury.InjuryDelegate
        }
    }
}
