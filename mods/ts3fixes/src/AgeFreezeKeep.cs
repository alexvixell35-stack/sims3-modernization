using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // agefreezekeep [120550-120552] (docs/12563), ON by default. The Age Freeze potion switches a Sim's aging off and gives him the
    // trait ForeverYoung. Every way back from death switches aging on again for everybody but bots: Urnstone.KillSim.Cleanup (a death that
    // was cancelled) and Urnstone.GhostToSim, both also through SimDescription.SetDeathStyle(None). After EA's code a living human with
    // the trait is frozen again: at the end of Cleanup (own hook) and of GhostToSim (LsfMarry of LsfGhostHook, LifeStageFix.cs).
    // The trait alone tells it: the potion gives it; buying the reward gives the potion, not the trait (HudModel.AddRewardTraits).
    // Counters: would / fixed / errors. No tuning value changes, nothing new is saved. [verified, decompiled]
    public static partial class Fixes
    {
        const int kAfkWould = 120550;

        static void ApplyAgeFreezeKeep()
        {
            Patch(typeof(Urnstone.KillSim), "Cleanup", Type.EmptyTypes, typeof(AfkCleanupHook), "CleanupHook", "CleanupOrig");
        }

        // Pure (also used by the check): is this a Sim the potion froze, alive, whose aging is on?
        static bool AfkThawed(bool human, bool potion, bool aging, bool dead, bool neverAges) { return human && potion && aging && !dead && !neverAges; }

        static void AfkKeep(SimDescription d)
        {
            try
            {
                if (d == null || !d.AgingEnabled || d.TraitManager == null) return;
                if (!AfkThawed(d.IsHuman, d.TraitManager.HasElement(TraitNames.ForeverYoung), d.AgingEnabled, d.IsGhost || d.DeathStyle != SimDescription.DeathType.None,
                    d.IsEP11Bot || d.IsGenie || d.IsImaginaryFriend || d.IsTimeTraveler)) return;
                if (!ShortcutOn("agefreezekeep")) { PatchCounters()[kAfkWould]++; return; }
                d.AgingEnabled = false;
                PatchCounters()[kAfkWould + 1]++;
                HudModel hud = Sims3.UI.Responder.Instance == null ? null : Sims3.UI.Responder.Instance.HudModel as HudModel;
                if (hud != null && d.CreatedSim != null) hud.OnSimAgeChanged(d.CreatedSim.ObjectId);  // as the potion does
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAfkWould + 2]++; }
        }

        public class AfkCleanupHook
        {
            public void CleanupHook()
            {
                Urnstone.KillSim kill = (object)this as Urnstone.KillSim;
                Sim s = kill != null && kill.CancelDeath ? kill.InstanceActor : null;
                CleanupOrig();
                if (s != null) AfkKeep(s.SimDescription);
            }
            public void CleanupOrig() { } // receives Urnstone.KillSim.Cleanup
        }
    }
}
