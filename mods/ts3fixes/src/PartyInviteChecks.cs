using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of PartyInvite.cs (docs/12593). force: the selected Sim plans a party that starts in 36 minutes (the first guest is called at once), the phone is asked
    // for the option before and after, then a second guest is invited through EA's own function. result: where that guest is now.
    public static partial class Fixes
    {
        static HouseParty sPiParty;
        static Sim sPiLate;

        public static object PartyinviteCheck(string what)
        {
            string line;
            try { line = what == "result" ? PiResult() : what == "force" ? PiForce() : "partyinvite <force|result>"; }
            catch (Exception ex) { line = "partyinvite " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            finally { sPiTest = false; }
            DiagLine(line);
            return line;
        }

        static string PiResult()
        {
            int[] c = PatchCounters(); int s = kPiSlot;
            string where = sPiLate == null || sPiParty == null ? "none" : sPiLate.LotCurrent == sPiParty.Lot ? "at the party lot" : "elsewhere";
            string r = "partyinvite result (switch " + (ShortcutOn("partyinvite") ? "on" : "off") + "): late guest " + where + ", would " + s + "=" + c[s] + ", phones " + c[s + 1] + ", counted " + (s + 2) + "=" + c[s + 2]
                + ", called " + (s + 3) + "=" + c[s + 3] + ", errors " + (s + 4) + "=" + c[s + 4];
            if (sPiParty != null) { try { sPiParty.Exit(); } catch (Exception) { r += ", party did not close"; } }
            sPiParty = null; sPiLate = null;
            return r;
        }

        // "no" when the phone does not have it, "hidden", or its name
        static string PiShown(Sim a, Phone p)
        {
            foreach (InteractionObjectPair iop in p.Interactions)
            {
                if (iop.InteractionDefinition != Phone.InviteToPartyCall.Singleton) continue;
                InteractionInstanceParameters q = new InteractionInstanceParameters(iop, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                GreyedOutTooltipCallback tip = null;
                InteractionTestResult t = iop.InteractionDefinition.Test(ref q, ref tip);
                return t == InteractionTestResult.Pass ? "'" + iop.InteractionDefinition.GetInteractionName(ref q) + "'" : "hidden";
            }
            return "no";
        }

        static string PiForce()
        {
            bool on = ShortcutOn("partyinvite");
            string head = "partyinvite force (switch " + (on ? "on" : "off") + "): ";
            Sim a = PlumbBob.SelectedActor;
            if (a == null || a.LotHome == null) return head + "no selected Sim with a home; verdict: UNKNOWN";
            Phone phone = a.Inventory.Find<Phone>();
            if (phone == null) return head + "no phone; verdict: UNKNOWN";
            List<SimDescription> two = new List<SimDescription>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (two.Count == 2) break;
                if (s.Household == a.Household || !s.IsHuman || s.SimDescription.ChildOrBelow || s.LotHome == null || s.SimDescription.HasActiveRole || s.Service != null || s.SimDescription.IsPregnant) continue;
                if (s.CurrentInteraction != null && s.CurrentInteraction.GetPriority().Level >= InteractionPriorityLevel.UserDirected) continue;
                if (!PiCanCome(s.SimDescription)) continue;
                two.Add(s.SimDescription);
            }
            if (two.Count < 2) return head + "no guests found; verdict: UNKNOWN";
            string before = PiShown(a, phone);
            List<SimDescription> first = new List<SimDescription>();
            first.Add(two[0]);
            HouseParty hp = new HouseParty(a.LotHome, a, first, OutfitCategories.Everyday, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Minutes, 36f));
            sPiParty = hp;
            string planned = PiShown(a, phone);
            bool firstCalled = two[0].CreatedSim != null && hp.Guests.Contains(two[0].CreatedSim);
            sPiTest = true;
            hp.InviteNewSim(two[1]);
            sPiTest = false;
            sPiLate = two[1].CreatedSim;
            int count = Party.GetNumberOfInvitedGuests(a);
            bool called = sPiLate != null && hp.Guests.Contains(sPiLate);
            sPiCount.SetValue(hp, Party.GetMaxNumberOfGuestsAllowed());
            string full = PiShown(a, phone);
            sPiCount.SetValue(hp, count);
            bool shown = planned.Length > 3 && planned[0] == '\'' && planned.IndexOf("Gameplay/") < 0 && planned.IndexOf("Phone:") < 0;
            string v = !firstCalled ? "UNKNOWN" : before == "hidden" && shown && count == 2 && called && full == "hidden" ? "FIXED" : before == "hidden" && planned == "hidden" && count == 1 && !called ? "BROKEN" : "WRONG";
            return head + "option without a party " + before + ", with a party " + planned + ", with a full one " + full + "; first guest called " + (firstCalled ? "yes" : "no") + "; after one more: counted " + count
                + ", called " + (called ? "yes" : "no") + "; verdict: " + v;
        }
    }
}
