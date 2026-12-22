using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // careerhhevent (tuning kCareerHhEvent, ON by default, restores EA's intended job pool; docs/3400).
    //
    // [verified, decompiled Stylist.StylistEventListener.ProcessEvent, InteriorDesigner.InteriorDesignerEventListener
    // .ProcessEvent, HouseholdUpdateEvent] Both Ambitions handlers find the client Sim from `e as SimDescriptionEvent`,
    // else from `(e.Actor as Sim).SimDescription`. A HouseholdUpdateEvent is built with `base(id, null, null)` and carries
    // only a Household field, so for it the client is null and the switch that picks the job never runs. The ids EA
    // registers and handles that are only ever sent as HouseholdUpdateEvent:
    //   Stylist           kFamilyMovedToTown (CreateHousehold)                       -> StylistFamilyMovedToTown
    //   Interior Designer kHouseholdMerged (GameplayMovingModel),
    //                     kStoryProgressionMergedHouseholds (MergeHouseholds)        -> NewRoommateAddition / Redesign
    // (The designer also registers kHouseholdCreated, kHouseholdSplit and kFamilyMovedInToNewHouse, but its switch has no
    // case for them, so a client would not make a job; they are left to EA's body.) These job kinds are never queued.
    // Fix: for a HouseholdUpdateEvent of a handled id, EA's handler gets a SimDescriptionEvent of the same id for one
    // member of the household (the first young adult or older, else the first member; EA's own SelectParentAsClient
    // handles a child), and EA's body then runs its own tests (NPC household, valid, has a home lot), its duplicate
    // test and its queue cap unchanged.
    // Sibling in the same handlers: `(e.Actor as Sim).SimDescription` throws for an actor that is not a Sim, and the
    // tracker then removes the static listener for the rest of the session (every event-driven job of that career is
    // gone until a load). With the switch on such an event answers Keep, as EA's body would for an event without a client.
    //
    // Counters: [34000] would (a handled household event, runtime switch off: no client), [34001] fixed (the event given
    // a member as client), [34002] errors (EA's body then runs with the event as sent), [34003] non-Sim actor answered
    // Keep (on), [34004] would-throw (a non-Sim actor, switch off). 34005-34009 spare. Check: CareerHhEventChecks.cs.
    public static partial class Fixes
    {
        const int kChWould = 34000, kChFixed = 34001, kChErrors = 34002, kChGuard = 34003, kChGuardWould = 34004;
        static readonly int kSwCareerHhEvent = SwSlot("careerhhevent");

        static void ApplyCareerHhEvent()
        {
            if (!ShortcutOn("careerhhevent")) return;
            Type sty = typeof(Stylist).GetNestedType("StylistEventListener", BindingFlags.NonPublic | BindingFlags.Public);
            Type des = typeof(InteriorDesigner).GetNestedType("InteriorDesignerEventListener", BindingFlags.NonPublic | BindingFlags.Public);
            if (sty == null || des == null) { AppliedLog().Add("careerhhevent: Stylist / InteriorDesigner event listener class not found, not patched"); return; }
            Patch(sty, "ProcessEvent", new Type[] { typeof(Event) }, typeof(ChHook), "StyHook", "StyOrig");
            Patch(des, "ProcessEvent", new Type[] { typeof(Event) }, typeof(ChHook), "DesHook", "DesOrig");
        }

        // Pure (also used by the check). What the hook does with one event:
        //   0 EA's body with the event as sent, 1 EA's body with a member as client, 2 answer Keep (non-Sim actor).
        internal static int ChAct(bool householdEvent, bool handledId, bool hasMember, bool sdEvent, bool actorNonSim, bool on)
        {
            if (!on) return 0;
            if (householdEvent) return handledId && hasMember ? 1 : 0;
            return !sdEvent && actorNonSim ? 2 : 0;
        }

        internal static bool ChHandled(EventTypeId id, bool designer)
        {
            return designer ? id == EventTypeId.kHouseholdMerged || id == EventTypeId.kStoryProgressionMergedHouseholds
                            : id == EventTypeId.kFamilyMovedToTown;
        }

        // The member EA's switch gets as client: the first young adult or older, else the first member.
        internal static SimDescription ChMember(Household h)
        {
            if (h == null) return null;
            List<SimDescription> all = h.AllSimDescriptions;
            if (all == null || all.Count == 0) return null;
            foreach (SimDescription sd in all) if (sd != null && sd.YoungAdultOrAbove) return sd;
            foreach (SimDescription sd in all) if (sd != null) return sd;
            return null;
        }

        // The event to hand to EA's body, or null for "answer Keep".
        static Event ChEvent(Event e, bool designer)
        {
            try
            {
                if (e == null) return e;
                HouseholdUpdateEvent hu = e as HouseholdUpdateEvent;
                bool handled = hu != null && ChHandled(e.Id, designer);
                SimDescription member = handled ? ChMember(hu.Household) : null;
                bool sdEvent = e is SimDescriptionEvent;
                bool nonSim = hu == null && !sdEvent && e.Actor != null && !(e.Actor is Sim);
                if (!handled && !nonSim) return e;   // the common case: EA's body as it is
                int[] c = PatchCounters();
                bool on = SwOn(kSwCareerHhEvent);
                int act = ChAct(hu != null, handled, member != null, sdEvent, nonSim, on);
                if (act == 1) { c[kChFixed]++; return new SimDescriptionEvent(e.Id, member); }
                if (act == 2) { c[kChGuard]++; return null; }
                if (!on) c[handled ? kChWould : kChGuardWould]++;
                return e;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kChErrors]++; return e; }
        }

        public class ChHook
        {
            public ListenerAction StyHook(Event e)
            {
                Event x = ChEvent(e, false);
                return x == null ? ListenerAction.Keep : StyOrig(x);
            }
            public ListenerAction StyOrig(Event e) { return ListenerAction.Keep; } // receives Stylist.StylistEventListener.ProcessEvent's body

            public ListenerAction DesHook(Event e)
            {
                Event x = ChEvent(e, true);
                return x == null ? ListenerAction.Keep : DesOrig(x);
            }
            public ListenerAction DesOrig(Event e) { return ListenerAction.Keep; } // receives InteriorDesigner.InteriorDesignerEventListener.ProcessEvent's body
        }
    }
}
