using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Misc;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // futuremail (tuning kFutureMail, ON by default, restores EA intent + crash guard; docs/1057).
    //
    // 1. [verified, decompiled Mailbox, GameStates, TravelUtil] On arrival in a travel world EA subscribes the travellers' home-lot
    //    mailbox to GameStates.PreReturnHome (TravelUtil.ProcessDeedsAndMoveInHousehold for World Adventures and the Future
    //    world, the University move-in for University). That handler is what hands the mailbox's contents to the active Sim
    //    when the trip ends. The event is a plain static: it is not saved. EA re-subscribes on every load in
    //    Mailbox.OnPostWorldLoad, but only for WorldType.Vacation and WorldType.University: WorldType.Future is missing. Save
    //    in the Future world, load, go home: what waits in that mailbox stays behind.
    //    Fix: after EA's OnPostWorldLoad, in the Future world, the active Sim's home-lot mailbox is subscribed the way EA does
    //    it for the other two travel worlds (EA's own StopListenToReturnFromWorld + ListenToReturnFromWorld).
    // 2. [verified] Mailbox.PreReturnHome reads Sim.ActiveActor with no null test, though its caller
    //    (GameStates.ReturnFromVacationWorld) handles a missing active household. With no active Sim and anything in the
    //    mailbox it throws out of ReturnFromVacationWorld (try / finally, no catch) with the loading screen up, and the other
    //    PreReturnHome listeners never run.
    //    Guard: with no active Sim the contents go to the first Sim of the travelling household (EA's own fallback
    //    ActiveHousehold ?? sOldActiveHousehold); with no such Sim the mailbox only unsubscribes and keeps its contents.
    // Only the travelling (active) household's mailbox is involved; nothing is teleported, faked or saved differently.
    // The hooks go in only when the switch is on at load.
    //
    // Counters: [28736] would (switch off: a mailbox EA left unsubscribed, or a return with no active Sim), [28737] fixed
    // (re-subscribed, or the return handled without an active Sim), [28738] errors. Check: FutureMailCheck (below).
    public static partial class Fixes
    {
        const int kFmWould = 28736, kFmFixed = 28737, kFmErrors = 28738;
        static readonly FieldInfo sFmEvent = typeof(GameStates).GetField("PreReturnHome", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyFutureMail()
        {
            if (!ShortcutOn("futuremail")) return;
            if (sFmEvent == null) AppliedLog().Add("futuremail: not found: GameStates.PreReturnHome");
            Patch(typeof(Mailbox), "OnPostWorldLoad", Type.EmptyTypes, typeof(FmHook), "LoadHook", "LoadOrig");
            Patch(typeof(Mailbox), "PreReturnHome", Type.EmptyTypes, typeof(FmHook), "ReturnHook", "ReturnOrig");
        }

        // Pure (also used by the check): does EA's per-load step leave this world's home mailbox unsubscribed?
        internal static bool FmEaSkips(WorldType w) { return w == WorldType.Future; }

        // Pure: what a return does. 0 = EA's handler (there is an active Sim, or the switch is off), 1 = hand over to the
        // fallback Sim, 2 = no Sim to take the items: unsubscribe only.
        internal static int FmReturnPlan(bool activeActor, bool on, bool fallback)
        {
            return activeActor || !on ? 0 : fallback ? 1 : 2;
        }

        // Is this mailbox's PreReturnHome on the event? null when the event field cannot be read.
        static bool? FmListed(Mailbox m)
        {
            if (sFmEvent == null) return null;
            Delegate d = sFmEvent.GetValue(null) as Delegate;
            if (d == null) return false;
            foreach (Delegate one in d.GetInvocationList())
                if (ReferenceEquals(one.Target, m) && one.Method.Name == "PreReturnHome") return true;
            return false;
        }

        // The step EA's OnPostWorldLoad runs for Vacation and University. True when the mailbox was (or would be) subscribed.
        static bool FmRelisten(Mailbox m)
        {
            int[] c = PatchCounters();
            if (m == null || FmListed(m) != false) return false;
            if (!ShortcutOn("futuremail")) { c[kFmWould]++; return false; }
            m.StopListenToReturnFromWorld();
            m.ListenToReturnFromWorld();
            c[kFmFixed]++;
            return true;
        }

        // The first Sim of the travelling household, EA's own fallback order (GameStates.ReturnFromVacationWorld).
        static Sim FmFallbackSim()
        {
            Household h = Household.ActiveHousehold ?? GameStates.sOldActiveHousehold;
            if (h == null) return null;
            foreach (Sim s in h.AllActors)
                if (s != null && !s.HasBeenDestroyed && s.Inventory != null) return s;
            return null;
        }

        // EA's hand-over (Mailbox.PreReturnHome) with the taker given: love letters stay out, an attraction gift gets its
        // removal callback, everything else goes into the taker's inventory; the travel data notes that items were added.
        static void FmHandOver(Mailbox m, Sim to)
        {
            m.StopListenToReturnFromWorld();
            List<IGameObject> items = m.Inventory.FindAll<IGameObject>(false);
            bool any = items.Count > 0 || m.InvisibleObjectList.Count > 0;
            foreach (IGameObject o in items)
            {
                if (!m.Inventory.TryToRemove(o) || o is LoveLetter) continue;
                if (o is AttractionGift)
                {
                    IAmPutInMailbox p = o as IAmPutInMailbox;
                    if (p != null) p.OnRemovalFromMailbox(to);
                }
                else to.Inventory.TryToAdd(o);
            }
            foreach (IGameObject o in m.InvisibleObjectList)
                if (!(o is LoveLetter)) to.Inventory.TryToAdd(o);
            GameStates.ItemsAddedToTraveller = any;
        }

        public class FmHook
        {
            public static void LoadHook()
            {
                LoadOrig();
                try
                {
                    Sim a = Sim.ActiveActor;
                    if (a != null && FmEaSkips(GameUtils.GetCurrentWorldType())) FmRelisten(Mailbox.GetMailboxOnHomeLot(a));
                }
                catch (Exception) { PatchCounters()[kFmErrors]++; }
            }
            public static void LoadOrig() { } // receives Mailbox.OnPostWorldLoad

            public void ReturnHook()
            {
                int plan = 0;
                Sim to = null;
                int[] c = PatchCounters();
                try
                {
                    if (Sim.ActiveActor == null)
                    {
                        bool on = ShortcutOn("futuremail");
                        if (!on) c[kFmWould]++;
                        else { to = FmFallbackSim(); plan = FmReturnPlan(false, true, to != null); }
                    }
                }
                catch (Exception) { c[kFmErrors]++; plan = 0; }
                if (plan == 0) { ReturnOrig(); return; }
                try
                {
                    Mailbox m = (Mailbox)(object)this;
                    if (plan == 1) FmHandOver(m, to); else m.StopListenToReturnFromWorld();
                    c[kFmFixed]++;
                }
                catch (Exception) { c[kFmErrors]++; }  // never out of GameStates.ReturnFromVacationWorld: the loading screen is up
            }
            public void ReturnOrig() { } // receives Mailbox.PreReturnHome
        }

        // FutureMailCheck (harness, docs/1057).
        //   force   forced repro, any world: the active Sim's home-lot mailbox is taken off GameStates.PreReturnHome (the state
        //           after a load in the Future world), then the per-load step runs on it. One line "futuremail force (switch
        //           off|on): ...; verdict: BROKEN|FIXED|NOBUG". The mailbox's subscription is put back as it was.
        //   result  one line "futuremail result (switch on|off): would 28736=, fixed 28737=, errors 28738=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object FutureMailCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("futuremail");
            if (what == "result")
            {
                string line = "futuremail result (switch " + (on ? "on" : "off") + "): would " + kFmWould + "=" + c[kFmWould] + ", fixed " + kFmFixed + "=" + c[kFmFixed]
                    + ", errors " + kFmErrors + "=" + c[kFmErrors];
                DiagLine(line);
                return line;
            }
            if (what != "force") return "futuremail <force|result>";
            bool rows = FmEaSkips(WorldType.Future) && !FmEaSkips(WorldType.Vacation) && !FmEaSkips(WorldType.University) && !FmEaSkips(WorldType.Base)
                && FmReturnPlan(true, true, true) == 0 && FmReturnPlan(false, false, true) == 0 && FmReturnPlan(false, true, true) == 1
                && FmReturnPlan(false, true, false) == 2;
            Sim a = Sim.ActiveActor;
            Mailbox m = a == null ? null : Mailbox.GetMailboxOnHomeLot(a);
            if (m == null) return "futuremail force (switch " + (on ? "on" : "off") + "): no active Sim with a home-lot mailbox; verdict: NOBUG";
            bool? was = FmListed(m);
            if (was == null) return "futuremail force (switch " + (on ? "on" : "off") + "): GameStates.PreReturnHome not readable; verdict: NOBUG";
            int w0 = c[kFmWould], f0 = c[kFmFixed], e0 = c[kFmErrors];
            bool after;
            try
            {
                m.StopListenToReturnFromWorld();
                FmRelisten(m);
                after = FmListed(m) == true;
            }
            finally
            {
                m.StopListenToReturnFromWorld();
                if (was == true) m.ListenToReturnFromWorld();
            }
            int would = c[kFmWould] - w0, fixd = c[kFmFixed] - f0, err = c[kFmErrors] - e0;
            string verdict = !rows || err > 0 ? "NOBUG" : would > 0 && fixd == 0 && !after ? "BROKEN" : fixd > 0 && would == 0 && after ? "FIXED" : "NOBUG";
            return "futuremail force (switch " + (on ? "on" : "off") + "): rows=" + rows + ", home mailbox unsubscribed then the per-load step: subscribed after=" + after
                + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
        }
    }
}
