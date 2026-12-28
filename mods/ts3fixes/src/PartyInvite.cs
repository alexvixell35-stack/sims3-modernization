using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Controllers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // partyinvite (docs/12593, on): Phone.InviteToPartyCall (ring one more guest for a party that is planned) is complete in EA's code but on no phone. It is put on
    // every phone here, and shown only while its Sim has a party planned with room left. EA left out four things, added here: the name (EA's translated "Invite Friend"),
    // the count of guests (HostedSituation.InviteNewSim does not raise it, so EA's limit never closed), the invitation events, and guests rung after the others were called.
    // Counters [120757] would (off) / [120758] phones / [120759] late guests counted / [120760] called at once / [120761] errors.
    public static partial class Fixes
    {
        const int kPiSlot = 120757;
        static FieldInfo sPiCount;
        static MethodInfo sPiDress;
        static bool sPiTest;            // the check stands in for the running interaction

        static void ApplyPartyInvite()
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
            sPiCount = typeof(Party).GetField("NumberOfInvitedGuests", f);
            sPiDress = typeof(HouseParty).GetMethod("PushSwitchOutfit", f, null, new Type[] { typeof(Sim) }, null);
            Type def = typeof(Phone.InviteToPartyCall).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
            if (sPiCount == null || sPiDress == null || def == null) { AppliedLog().Add("partyinvite: a member was not found, off"); return; }
            bool ok = Patch(def, "Test", new Type[] { typeof(Sim), typeof(Phone), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PiDefHook), "TestHook", "TestOrig");
            ok &= Patch(def, "GetInteractionName", new Type[] { typeof(Sim), typeof(Phone), typeof(InteractionObjectPair) }, typeof(PiDefHook), "NameHook", "NameOrig");
            ok &= Patch(typeof(HostedSituation), "InviteNewSim", new Type[] { typeof(SimDescription) }, typeof(PiInviteHook), "InviteHook", "InviteOrig");
            if (!ok) return;
            Patch(typeof(Phone), "OnStartup", Type.EmptyTypes, typeof(PiPhoneHook), "StartHook", "StartOrig");
            Patch(typeof(PhoneCell), "OnStartup", Type.EmptyTypes, typeof(PiPhoneHook), "CellHook", "CellOrig");  // has its own list, never calls Phone's
        }

        // The party left without the new guest: the count and the events of Party's constructor, and the call when the others were called already.
        static void PiAdded(Party party, SimDescription who)
        {
            int[] c = PatchCounters();
            Sim host = party.Host;
            sPiCount.SetValue(party, (int)sPiCount.GetValue(party) + 1);
            c[kPiSlot + 2]++;
            EventTracker.SendEvent(new PartyEvent(EventTypeId.kInvitedSimToParty, host, who, party));
            if (host.Occupation != null && host.Occupation.Coworkers != null && host.Occupation.Coworkers.Contains(who))
                EventTracker.SendEvent(new PartyEvent(EventTypeId.kInvitedCoworkerToParty, host, who, party));
            EventTracker.SendEvent(new SimDescriptionTargetEvent(EventTypeId.kInvitedSimOver, host, who));

            HouseParty hp = party as HouseParty;
            if (hp == null || !PiOthersCalled(hp) || !PiCanCome(who)) return;
            Sim guest = who.CreatedSim ?? who.Instantiate(hp.Lot);
            if (guest == null || hp.Guests.Contains(guest)) return;
            hp.Guests.Add(guest);
            guest.AssignRole(hp);
            sPiDress.Invoke(hp, new object[] { guest });
            if (guest.LotCurrent != hp.Lot) hp.PushComeToParty(guest);
            else hp.OnRouteToPartySucceeded(guest, 0f);
            c[kPiSlot + 3]++;
        }

        // EA calls all guests of the list once, in the Prepare stage, HoursBeforePartyToInvite before the start; until then a new name in the list is enough.
        static bool PiOthersCalled(HouseParty hp)
        {
            Situation stage = hp.Child;
            if (stage == null || stage is HouseParty.DeliverInvitations || stage is HouseParty.WaitForPreparations) return false;
            if (hp.Guests.Count > 0 || !(stage is HouseParty.Prepare)) return true;
            float left = SimClock.ElapsedTime(TimeUnit.Hours, SimClock.CurrentTime(), hp.StartTime);
            return left < hp.GetParams().HoursBeforePartyToInvite - 0.02f;
        }

        // HouseParty.Prepare.SimAvailableForParty
        static bool PiCanCome(SimDescription d)
        {
            if (d.DeathStyle != SimDescription.DeathType.None) return d.IsPlayableGhost;
            Sim s = d.CreatedSim;
            if (s == null) return true;
            if (DaycareSituation.GetDaycareSituationForSim(s) != null) return false;
            return !ResortManager.IsResortWorker(s) || s.GetSituationOfType<ServiceSituation>() == null;
        }

        public class PiPhoneHook
        {
            public void StartHook()
            {
                StartOrig();
                try
                {
                    Phone p = (Phone)(object)this;
                    p.AddInteraction(Phone.InviteToPartyCall.Singleton);
                    PatchCounters()[kPiSlot + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPiSlot + 4]++; }
            }
            public void StartOrig() { }

            public void CellHook()
            {
                CellOrig();
                try
                {
                    ((Phone)(object)this).AddInventoryInteraction(Phone.InviteToPartyCall.Singleton);
                    PatchCounters()[kPiSlot + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPiSlot + 4]++; }
            }
            public void CellOrig() { }
        }

        public class PiDefHook
        {
            // EA's tooltips have no text in the game's files: the option is not shown when it cannot be used.
            public bool TestHook(Sim a, Phone target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (isAutonomous) return false;
                GreyedOutTooltipCallback none = null;
                if (!TestOrig(a, target, false, ref none)) return false;
                if (ShortcutOn("partyinvite")) return true;
                PatchCounters()[kPiSlot]++;
                return false;
            }
            public bool TestOrig(Sim a, Phone target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }

            public string NameHook(Sim actor, Phone target, InteractionObjectPair iop)
            {
                return Localization.LocalizeString("Gameplay/Objects/Electronics/Phone:InviteFriends");
            }
            public string NameOrig(Sim actor, Phone target, InteractionObjectPair iop) { return null; }
        }

        public class PiInviteHook
        {
            public void InviteHook(SimDescription simDescription)
            {
                InviteOrig(simDescription);
                try
                {
                    Party p = (object)this as Party;
                    if (p == null || p.Host == null || simDescription == null) return;
                    if (!sPiTest && !(p.Host.CurrentInteraction is Phone.InviteToPartyCall)) return;  // the police of a kegger party use the same function
                    if (!ShortcutOn("partyinvite")) { PatchCounters()[kPiSlot]++; return; }
                    PiAdded(p, simDescription);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPiSlot + 4]++; }
            }
            public void InviteOrig(SimDescription simDescription) { }
        }
    }
}
