using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Two things lost without a word (docs/12246). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   traitcancel    [115080-115082] ON  Escape or Cancel in the trait dialog of a birthday or a birth asks EA's own question first
    //   fundraiserhost [115083-115085] ON  the trait Legendary Host counts at a campaign fundraiser as at EA's other parties
    public static partial class Fixes
    {
        const int kTrcCancel = 115080, kTrcHost = 115083;
        const BindingFlags kTrcAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static FieldInfo sTrcInCas, sTrcChange, sTrcSlot, sTrcMax, sTrcCurrent, sTrcAdded;
        static TraitsPickerDialog sTrcCancelled;  // the dialog whose player pressed Escape and now reads EA's question
        delegate float TrcLiking(Sim guest);
        static MethodInfo sTrcLiking;

        static bool TrcHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplyTraitCancel()
        {
            if (ShortcutOn("traitcancel"))
            {
                Type t = typeof(TraitsPickerDialog);
                sTrcInCas = t.GetField("mbInCAS", kTrcAll);
                sTrcChange = t.GetField("mbCanChangeCurrentTraits", kTrcAll);
                sTrcSlot = t.GetField("mTraitSlot", kTrcAll);
                sTrcMax = t.GetField("mMaxTraits", kTrcAll);
                sTrcCurrent = t.GetField("mCurrentTraits", kTrcAll);
                sTrcAdded = t.GetField("mAddedTraits", kTrcAll);
                if (TrcHave("traitcancel", sTrcInCas, "mbInCAS") && TrcHave("traitcancel", sTrcChange, "mbCanChangeCurrentTraits") && TrcHave("traitcancel", sTrcSlot, "mTraitSlot")
                    && TrcHave("traitcancel", sTrcMax, "mMaxTraits") && TrcHave("traitcancel", sTrcCurrent, "mCurrentTraits") && TrcHave("traitcancel", sTrcAdded, "mAddedTraits"))
                    Patch(typeof(TraitsPickerDialog), "OnEnd", new Type[] { typeof(uint) }, typeof(TrcEndHook), "EndHook", "EndOrig");
            }
            if (ShortcutOn("fundraiserhost"))
            {
                sTrcLiking = typeof(HostedSituation).GetMethod("ApplyLikingChange", kTrcAll, null, new Type[] { typeof(Sim) }, null);
                if (TrcHave("fundraiserhost", sTrcLiking, "HostedSituation.ApplyLikingChange"))
                    Patch(typeof(CampaignFundraiser), "OnSimGoingHome", new Type[] { typeof(Sim) }, typeof(TrcGuestHook), "HomeHook", "HomeOrig");
            }
        }

        // ---- pure rule (also used by the check) --------------------------------------------------------------------------

        // Is a trait lost for good when this end of the dialog closes it? 0 is the Cancel button, 12 the cancel key. Not in Create a Sim
        // and not where the dialog changes traits the Sim already has: there cancel means "leave it as it is".
        internal static bool TrcLost(uint endId, bool inCas, bool changes, bool normalSlot, int current, int max)
        {
            return (endId == 0u || endId == 12u) && !inCas && !changes && normalSlot && current < max;
        }

        // ---- traitcancel -------------------------------------------------------------------------------------------------

        static bool TrcLostHere(TraitsPickerDialog d, uint endId)
        {
            if (endId != 0u && endId != 12u) return false;
            Dictionary<ulong, ITraitEntryInfo> current = (Dictionary<ulong, ITraitEntryInfo>)sTrcCurrent.GetValue(d);
            return current != null && TrcLost(endId, (bool)sTrcInCas.GetValue(d), (bool)sTrcChange.GetValue(d), (TraitSlot)sTrcSlot.GetValue(d) == TraitSlot.Normal,
                current.Count, (int)sTrcMax.GetValue(d));
        }

        public class TrcEndHook
        {
            public bool EndHook(uint endID)
            {
                TraitsPickerDialog d = (TraitsPickerDialog)(object)this;
                List<ITraitEntryInfo> added = null, picks = null;
                try
                {
                    if (endID == 2u && ReferenceEquals(sTrcCancelled, d))
                    {
                        // "Continue" after Escape: cancel stays cancel, a pick that was not confirmed is dropped as EA does
                        sTrcCancelled = null;
                        ((List<ITraitEntryInfo>)sTrcAdded.GetValue(d)).Clear();
                        return EndOrig(endID);
                    }
                    if (endID == 1u) sTrcCancelled = null;
                    if (!TrcLostHere(d, endID)) return EndOrig(endID);
                    if (!ShortcutOn("traitcancel")) { PatchCounters()[kTrcCancel]++; return EndOrig(endID); }
                    added = (List<ITraitEntryInfo>)sTrcAdded.GetValue(d);
                    picks = new List<ITraitEntryInfo>(added);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrcCancel + 2]++; return EndOrig(endID); }
                // EA's own way of OK with a free slot: its question, in EA's words. A pick is put aside meanwhile, so that the slot counts
                // as free, and is back when the player chooses "Go Back".
                added.Clear();
                bool ends;
                try { ends = EndOrig(1u); }
                finally { added.AddRange(picks); }
                if (!ends) sTrcCancelled = d;
                PatchCounters()[ends ? kTrcCancel + 2 : kTrcCancel + 1]++;
                return ends;
            }
            public bool EndOrig(uint endID) { return true; }
        }

        // ---- fundraiserhost ----------------------------------------------------------------------------------------------

        public class TrcGuestHook
        {
            // After EA's body, so that the donation is counted from the mood and the liking EA counts it from.
            public void HomeHook(Sim sim)
            {
                HomeOrig(sim);
                try
                {
                    CampaignFundraiser party = (CampaignFundraiser)(object)this;
                    if (sim == null || sim.HasBeenDestroyed || party.Host == null || party.Host == sim || !party.Host.HasTrait(TraitNames.LegendaryHost)) return;
                    if (!ShortcutOn("fundraiserhost")) { PatchCounters()[kTrcHost]++; return; }
                    ((TrcLiking)Bind(typeof(TrcLiking), party, sTrcLiking))(sim);  // the shipped ratio is 0 here, so this is the trait's least gain alone
                    sim.BuffManager.AddElement(BuffNames.AwesomeParty, Origin.FromParty);
                    PatchCounters()[sim.BuffManager.HasElement(BuffNames.AwesomeParty) ? kTrcHost + 1 : kTrcHost + 2]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrcHost + 2]++; }
            }
            public void HomeOrig(Sim sim) { }
        }
    }
}
