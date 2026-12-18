using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // revivemarry (tuning kReviveMarry, default off; docs/2090). EA bug [verified, decompiled]: Urnstone.FinalizeSimDeath sets
    // Contactable = false and Marryable = false on the dead Sim. Urnstone.GhostToSim (Ambrosia, the genie wish, the
    // Resurrect-o-Nomitron, a wand, the grave's resurrect, SimDescription's ghost-to-Sim) undoes the death: death style, ghost
    // state, never-selectable, aging and Contactable = true, but never Marryable. SocialTest refuses the engagement and marriage
    // socials while either Sim has !Marryable, so a revived Sim can never marry again. EA's own GhostToPlayableGhost sets
    // Marryable = true when it brings a ghost into a household.
    // Fix: after EA's GhostToSim body, a human Sim who is alive again and not a lamp-bound genie gets Marryable = true. Every
    // Sim (EA bug fix: the flag is what EA restores in its other revive path; nothing is pushed or moved).
    // Counters [9970] restored, [9971] would restore (switch off), [9972] errors.
    public static partial class Fixes
    {
        static void ApplyReviveMarry()
        {
            Patch(typeof(Urnstone), "GhostToSim", new Type[] { typeof(Sim), typeof(bool), typeof(bool) }, typeof(RmGhostHook), "GhostToSimHook", "GhostToSimOrig");
        }

        static void RmAfter(Sim sim)
        {
            try
            {
                SimDescription d = sim != null ? sim.SimDescription : null;
                if (d == null) return;
                OccultGenie genie = d.OccultManager != null ? d.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie : null;
                int v = ReviveMarryCore.Decide(ShortcutOn("revivemarry"), d.IsHuman, d.Marryable, d.IsDead, genie != null && genie.IsTiedToLamp);
                if (v == ReviveMarryCore.kWould) { PatchCounters()[9971]++; return; }
                if (v != ReviveMarryCore.kRestore) return;
                d.Marryable = true;
                PatchCounters()[9970]++;
            }
            catch (Exception) { PatchCounters()[9972]++; }
        }

        // Agent check (repro revivemarry-check): hook in place, switch and counters. The live case needs a dead human Sim
        // brought back with GhostToSim (docs/2090 §3).
        public static string ReviveMarryCheck(string what)
        {
            int[] c = PatchCounters();
            return "revivemarry " + what + ": hooks=" + EpSwapCount(typeof(RmGhostHook)) + "/1 switch=" + (ShortcutOn("revivemarry") ? 1 : 0)
                + " restored=" + c[9970] + " would=" + c[9971] + " errors=" + c[9972];
        }

        // Swapped onto Urnstone.GhostToSim: `this` is the dead Sim's grave.
        public class RmGhostHook
        {
            public void GhostToSimHook(Sim sim, bool bResetAge, bool modifyHousehold) { GhostToSimOrig(sim, bResetAge, modifyHousehold); RmAfter(sim); }
            public void GhostToSimOrig(Sim sim, bool bResetAge, bool modifyHousehold) { } // receives Urnstone.GhostToSim
        }
    }
}
