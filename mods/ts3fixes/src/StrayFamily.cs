using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // roommatebin, ensorcelhome (docs/12663), both ON by default (EA bugs). No tuning change, nothing new in a save.
    // roommatebin: an NPC roommate is a member of the household with IsNeverSelectable set, and SimDescription.ExportContent writes that flag. A copy from the
    // library has new Sim ids, so the roommate list does not know him: nobody can select him and nobody can dismiss him. Here the flag is down while the family is
    // written. A trip needs the flag (same ids after it). For a move to another town moveroommate (docs/12485) lets the roommates go first,
    // but not from an apartment, as in EA: there the flag is down here too. Any other move is left alone.
    // ensorcelhome: a local under a genie's Ensorcel is a member of her household for four hours. GameStates.ReturnFromVacationWorld takes the whole household home,
    // him too, for good. Only when another playable member is there: without one the locals are left in the family, as in EA, or it would have no Sim of its own. For the World Adventures towns EA ends the spell first (TravelUtil.GatherReturnHomeAttributes); here it is ended the same way on every way home.
    public static partial class Fixes
    {
        const int kSfmBin = 121500, kSfmHome = 121504;  // roommatebin, ensorcelhome: would (off) / done (on) / errors

        static void ApplyStrayFamily()
        {
            // HouseholdContents.ExportContent and not Bin.ExportHousehold: that one sleeps with the family in the world, this one only writes.
            Patch(typeof(HouseholdContents), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(SfmBinHook), "ExportHook", "ExportOrig");
            // partytripend and futuretrips (pull requests of their own) hook this method too: hooks of several classes stack, and none depends on the order.
            Patch(typeof(GameStates), "ReturnFromVacationWorld", Type.EmptyTypes, typeof(SfmHomeHook), "ReturnHook", "ReturnOrig");
        }

        // ---- roommatebin ----

        // The roommates whose flag is taken down now; null: none, or the switch is off.
        static List<SimDescription> SfmFlagsDown(Household h)
        {
            List<SimDescription> down = null;
            try
            {
                RoommateManager rm = Household.RoommateManager;
                if (h == null || rm == null || GameStates.IsTravelling || GameStates.IsMovingWorlds && (h.LotHome == null || !h.LotHome.IsApartmentLot)) return null;
                bool on = ShortcutOn("roommatebin");
                foreach (SimDescription d in h.AllSimDescriptions)
                {
                    if (d == null || !d.IsNeverSelectable || !rm.IsNPCRoommate(d)) continue;
                    if (!on) { PatchCounters()[kSfmBin]++; continue; }
                    if (down == null) down = new List<SimDescription>();
                    down.Add(d);
                }
                if (down != null) foreach (SimDescription d in down) d.IsNeverSelectable = false;
            }
            catch (ResetException) { SfmFlagsUp(down); throw; }
            catch (Exception) { PatchCounters()[kSfmBin + 2]++; }
            return down;
        }

        static void SfmFlagsUp(List<SimDescription> down)
        {
            if (down != null) foreach (SimDescription d in down) d.IsNeverSelectable = true;
        }

        public class SfmBinHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                List<SimDescription> down = SfmFlagsDown(((HouseholdContents)(object)this).Household);
                bool written = false;
                try { written = ExportOrig(resKeyTable, objIdTable, writer); }
                finally
                {
                    SfmFlagsUp(down);
                    if (down != null) PatchCounters()[written ? kSfmBin + 1 : kSfmBin + 2] += down.Count;
                }
                return written;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; } // receives HouseholdContents.ExportContent
        }

        // ---- ensorcelhome ----

        // Another member the player can play on with: not a roommate, not under a spell from another household. Null: nobody.
        static Sim SfmStays(Household h)
        {
            foreach (Sim s in h.AllActors)
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && !s.SimDescription.IsNeverSelectable && s.BuffManager != null && SfmSpell(h, s) == null) return s;
            return null;
        }

        // The spell that holds a Sim of another household in h; null: he is free, or a member of h itself.
        static BuffEnsorcelled.BuffInstanceEnsorcelled SfmSpell(Household h, Sim s)
        {
            BuffEnsorcelled.BuffInstanceEnsorcelled spell = s == null || s.BuffManager == null ? null : s.BuffManager.GetElement(BuffNames.Ensorcelled) as BuffEnsorcelled.BuffInstanceEnsorcelled;
            return spell == null || spell.FromHousehold == h ? null : spell;
        }

        // The step before the way home; also called by the forced check, which cannot start a real one.
        static void SfmGiveBack(Household h)
        {
            try
            {
                // Without a selected Sim EA's OnRemoval gives nobody back. And with no other playable member the family that goes home must not lose its last Sim: as in EA.
                if (h == null || GameStates.IsGameShuttingDown || Sim.ActiveActor == null) return;
                Sim stays = SfmStays(h);
                if (stays == null) return;
                bool on = ShortcutOn("ensorcelhome");
                foreach (Sim s in new List<Sim>(h.AllActors)) SfmGiveBack(h, s, stays, on);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSfmHome + 2]++; }  // the way home goes on as in EA
        }

        static void SfmGiveBack(Household h, Sim s, Sim stays, bool on)
        {
            try
            {
                BuffEnsorcelled.BuffInstanceEnsorcelled spell = SfmSpell(h, s);
                if (spell == null) return;
                if (!on) { PatchCounters()[kSfmHome]++; return; }
                // A genie who died or left early: EA then selects just anybody, maybe the next Sim under the spell. Here the Sim who stays takes the genie's place,
                // so EA selects him if the local is the selected Sim, and the household on its way home stays the active one.
                if (spell.ControllingGenie == null || !spell.ControllingGenie.IsSelectable || SfmSpell(h, spell.ControllingGenie) != null) spell.ControllingGenie = stays;
                s.BuffManager.RemoveElement(BuffNames.Ensorcelled);
                PatchCounters()[h.Contains(s.SimDescription) ? kSfmHome + 2 : kSfmHome + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSfmHome + 2]++; }
        }

        public static class SfmHomeHook
        {
            public static void ReturnHook()
            {
                SfmGiveBack(Household.ActiveHousehold);
                ReturnOrig();
            }
            public static void ReturnOrig() { } // receives GameStates.ReturnFromVacationWorld
        }
    }
}
