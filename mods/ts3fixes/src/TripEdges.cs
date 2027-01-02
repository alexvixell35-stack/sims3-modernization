using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Everyday things that a trip cuts off (docs/12252). All ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   partytripend      [115250-115252] a party that is on when the trip or term ends gets EA's own result
    //   foreignvisittrip  [115253-115255] a booked visit from abroad waits at home until the family is back
    //   svctravelreorder  [115256-115258] a repairman or pizza on the way when the family leaves is ordered again
    public static partial class Fixes
    {
        const int kTpeParty = 115250, kTpeVisit = 115253, kTpeOrder = 115256;
        const BindingFlags kTpeAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TpeDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TpeTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TpeDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TpeHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sTpeFinished = typeof(HouseParty).GetField("mbPartyFinishedCalled", kTpeAll);
        static readonly List<TpeNote> sTpeNotes = new List<TpeNote>();  // from the way home to the first minute at home; never saved
        static bool sTpeMoving, sTpeGoing;
        // foreignvisitdup (docs/2753, its own pull request) brings a guest who is in town already to the visit. The name is unknown to
        // a build without it, and then the answer is off. Its hook goes in only when it is on at load, so both moments count.
        const string kTpeDup = "foreignvisitdup";
        static bool sTpeDup, sTpeUnpack;  // at load: foreignvisitdup was on; our hook on UnpackForeignVisitors was asked for

        class TpeNote
        {
            public HouseParty Party;
            public ulong Host;
            public Party.PartyOutcomes Outcome;
            public bool Failed;
            public bool HasMood;
            public BuffNames Mood;
            public Origin From;
        }

        static void ApplyTripEdges()
        {
            if ((ShortcutOn("partytripend") && TpeHave("partytripend", sTpeFinished, "HouseParty.mbPartyFinishedCalled")) || ShortcutOn("foreignvisittrip"))
                Patch(typeof(GameStates), "ReturnFromVacationWorld", Type.EmptyTypes, typeof(TpeReturnHook), "ReturnHook", "ReturnOrig");
            if (ShortcutOn("foreignvisittrip"))
            {
                Patch(typeof(ForeignVisitorsSituation), "ForceKillForeignVisitorsSituation", Type.EmptyTypes, typeof(TpeVisitHook), "KillHook", "KillOrig");
                Patch(typeof(ForeignVisitorsSituation), "UnpackForeignVisitors", Type.EmptyTypes, typeof(TpeVisitHook), "UnpackHook", "UnpackOrig");
                sTpeDup = ShortcutOn(kTpeDup);
                sTpeUnpack = true;
            }
            if (ShortcutOn("svctravelreorder"))
                Patch(typeof(Service), "DestroyAllServiceSimsBeforeSwitchingWorlds", Type.EmptyTypes, typeof(TpeOrderHook), "OrderHook", "OrderOrig");
            if (ShortcutOn("foreignvisittrip") || ShortcutOn("svctravelreorder"))
                Patch(typeof(GameStates), "MoveToNewWorld", new Type[] { typeof(string), typeof(List<ulong>), typeof(bool), typeof(bool) }, typeof(TpeMoveHook), "MoveHook", "MoveOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does this party get a result now? Not before a guest came, and not twice.
        internal static bool TpeDue(bool ownHost, bool guestCame, bool finished, bool exited) { return ownHost && guestCame && !finished && !exited; }

        // Does a booked visit outlive the trip? Only with a host, while no guest has been made, and never when the family moves away.
        internal static bool TpeKeep(bool moving, bool host, int guests, int unpacked, bool arrived, bool exited) { return !moving && host && guests == 0 && unpacked == 0 && !arrived && !exited; }

        // Does a booked guest stay on the list? One who is in town already only as a visitor, and only while foreignvisitdup uses the
        // Sim who is here; without it EA would make a second copy of him.
        internal static bool TpeStay(bool inTown, bool visitor, bool dup) { return !inTown || (visitor && dup); }

        // Is there still work for the worker? A repairman is ordered again only while something at home is broken.
        internal static bool TpeAgain(bool onTheWay, bool repair, bool broken) { return onTheWay && (!repair || broken); }

        // ---- partytripend ------------------------------------------------------------------------------------------------

        public class TpeReturnHook
        {
            public static void ReturnHook()
            {
                // A second call for the same way home keeps the notes of the first; notes of a way home that was broken off go.
                bool again = sTpeGoing || GameStates.IsTravelling;
                ResetException reset = null;
                sTpeGoing = true;
                try
                {
                    if (!again) sTpeNotes.Clear();
                    // Before EA's loading screen: a dialog that an opportunity or a wish might open is closed by EA's own first step there.
                    try { TpeEndParties(); }
                    catch (ResetException e) { reset = e; }  // the way home goes on first
                    if (!again)
                    {
                        GameStates.TravelComplete -= TpeHome;
                        GameStates.TravelComplete += TpeHome;
                    }
                    ReturnOrig();
                }
                finally { sTpeGoing = false; }
                if (reset != null) throw reset;
            }
            public static void ReturnOrig() { }
        }

        // Public for the forced repro, which cannot start a real way home.
        public static void TpeEndParties()
        {
            try
            {
                Household h = Household.ActiveHousehold;
                if (h == null || sTpeFinished == null) return;
                foreach (HouseParty p in new List<HouseParty>(Situation.GetSituations<HouseParty>()))
                {
                    if (p == null || !TpeDue(p.Host != null && p.Host.Household == h, p.SomeGuestsHaveArrived, (bool)sTpeFinished.GetValue(p), p.SituationExited)) continue;
                    if (!TpeTry("partytripend", kTpeParty)) continue;
                    try
                    {
                        TpeEnd(p);
                        TpeDone((bool)sTpeFinished.GetValue(p), kTpeParty);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTpeParty + 2]++; }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTpeParty + 2]++; }
        }

        static void TpeEnd(HouseParty p)
        {
            Sim host = p.Host;
            // EA's score counts only guests who left, so those who are here leave first, through EA's own step. Family members
            // among the guests become hosts, as in EA's own check of a running party.
            foreach (Sim g in new List<Sim>(p.Guests))
            {
                if (g == null || g.HasBeenDestroyed) continue;
                bool family = g.Household == host.Household;
                if (!family && g.LotCurrent != p.Lot) continue;
                p.RemoveGuest(g, false);
                if (!family) continue;
                p.SimsWhoLeftParty.Remove(g);
                p.OtherHosts.Add(g);
            }
            TpeNote n = new TpeNote();
            n.Party = p;
            n.Host = host.SimDescription.SimDescriptionId;
            n.Outcome = p.GetPartyOutcome();
            n.Failed = p.GetSpecialPartyOutcome() == Party.SpecialPartyOutcome.kSpecialConditionsFailed;
            p.SetState(new HouseParty.AllHostsHaveLeft(p));
            BuffInstance i = TpeMood(n.Failed ? Party.PartyOutcomes.kBadParty : n.Outcome, out n.Mood) ? host.BuffManager.GetElement(n.Mood) : null;
            n.HasMood = i != null;
            if (i != null) n.From = i.BuffOrigin;
            sTpeNotes.Add(n);
        }

        // The moodlet EA's result step gives for an outcome; none for a neutral party.
        static bool TpeMood(Party.PartyOutcomes o, out BuffNames b)
        {
            b = BuffNames.ThrewLameParty;
            switch (o)
            {
                case Party.PartyOutcomes.kBadParty: return true;
                case Party.PartyOutcomes.kGoodParty: b = BuffNames.ThrewAGreatParty; return true;
                case Party.PartyOutcomes.kAmazingParty: b = BuffNames.ThrewAnAmazingParty; return true;
                case Party.PartyOutcomes.kKillerParty: b = BuffNames.ThrewAKillerParty; return true;
                case Party.PartyOutcomes.kRagingParty: b = BuffNames.ThrewARagingParty; return true;
            }
            return false;
        }

        // EA empties the notices with the world, and of the five moodlets only "Threw a Great Party" is marked to travel.
        static void TpeHome()
        {
            GameStates.TravelComplete -= TpeHome;
            if (GameUtils.IsAnyTravelBasedWorld()) { sTpeNotes.Clear(); return; }  // the way out of another trip
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, TpeAtHome, "Party result after a trip", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTpeParty + 2]++; }
        }

        static void TpeAtHome()
        {
            TpeTell();
            TpeDropVisits();
        }

        static void TpeTell()
        {
            List<TpeNote> notes = new List<TpeNote>(sTpeNotes);
            sTpeNotes.Clear();
            foreach (TpeNote n in notes)
            {
                try
                {
                    SimDescription d = SimDescription.Find(n.Host);
                    Sim host = d == null ? null : d.CreatedSim;
                    if (host == null) continue;  // did not come home
                    if (n.HasMood && !host.BuffManager.HasElement(n.Mood)) host.BuffManager.AddElement(n.Mood, n.From);
                    n.Party.Host = host;
                    if (n.Failed) n.Party.ShowSpecialFailureTNS();
                    else n.Party.ShowPartyEndTNS(n.Outcome);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTpeParty + 2]++; }
            }
        }

        // ---- foreignvisittrip --------------------------------------------------------------------------------------------

        public class TpeVisitHook
        {
            public static void KillHook()
            {
                List<ForeignVisitorsSituation> keep = new List<ForeignVisitorsSituation>();
                try
                {
                    // No enumerator in this hook: EA's method waits while it packs up the guests, and a save cannot write one.
                    List<ForeignVisitorsSituation> all = Situation.GetSituations<ForeignVisitorsSituation>();
                    for (int i = 0; i < all.Count; i++)
                    {
                        ForeignVisitorsSituation v = all[i];
                        if (v != null && TpeKeep(sTpeMoving, TpeHosted(v), v.Guests.Count, v.InvitedGuests().Count, v.SomeGuestsHaveArrived, v.SituationExited) && TpeTry("foreignvisittrip", kTpeVisit)) keep.Add(v);
                    }
                    // EA's loop asks this list; what is not in it is not ended.
                    for (int i = 0; i < keep.Count; i++) Situation.sAllSituations.Remove(keep[i]);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTpeVisit + 2]++; }
                try { KillOrig(); }
                finally
                {
                    for (int i = 0; i < keep.Count; i++)
                    {
                        ForeignVisitorsSituation v = keep[i];
                        if (!Situation.sAllSituations.Contains(v)) Situation.sAllSituations.Add(v);
                        TpeDone(!v.SituationExited, kTpeVisit);
                    }
                }
            }
            public static void KillOrig() { }

            // The trip may have replaced the guest's record, and he may have died or come to town meanwhile.
            public bool UnpackHook()
            {
                try { if (ShortcutOn("foreignvisittrip")) TpeFresh(((ForeignVisitorsSituation)(object)this).GuestMiniDescriptions); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTpeVisit + 2]++; }
                return UnpackOrig();
            }
            public bool UnpackOrig() { return false; }
        }

        static bool TpeHosted(ForeignVisitorsSituation v) { return v.Host != null && !v.Host.HasBeenDestroyed && v.Host.Household != null; }

        // EA ends a visit when the host's body goes. A host who died on the trip and has a grave at home keeps his body and only
        // leaves the family: his booked visit is ended here, by EA's own Exit.
        static void TpeDropVisits()
        {
            if (!ShortcutOn("foreignvisittrip")) return;
            foreach (ForeignVisitorsSituation v in Situation.GetSituations<ForeignVisitorsSituation>())
            {
                try { if (v != null && !v.SituationExited && !TpeHosted(v)) v.Exit(); }
                catch (ResetException) { throw; }
                catch (Exception)
                {
                    PatchCounters()[kTpeVisit + 2]++;
                    Situation.sAllSituations.Remove(v);
                }
            }
        }

        static void TpeFresh(List<MiniSimDescription> guests)
        {
            bool dup = sTpeDup && ShortcutOn(kTpeDup);
            for (int i = guests.Count - 1; i >= 0; i--)
            {
                MiniSimDescription old = guests[i], now = old == null ? null : MiniSimDescription.Find(old.SimDescriptionId) ?? old;
                SimDescription here = now == null ? null : SimDescription.Find(now.SimDescriptionId);
                // EA keeps every foreign Sim who is in town for a while (tourist, graduation guest) in the tourist household.
                bool visitor = here != null && here.Household != null && here.Household.IsTouristHousehold;
                if (now == null || now.IsDead || !TpeStay(here != null, visitor, dup)) guests.RemoveAt(i);
                else guests[i] = now;
            }
        }

        // A family that moves away for good leaves no visit and no order behind.
        public class TpeMoveHook
        {
            public static void MoveHook(string world, List<ulong> travelers, bool saved, bool pack)
            {
                sTpeMoving = true;
                try
                {
                    try { if (ShortcutOn("foreignvisittrip")) ForeignVisitorsSituation.ForceKillForeignVisitorsSituation(); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTpeVisit + 2]++; }
                    MoveOrig(world, travelers, saved, pack);
                }
                finally { sTpeMoving = false; }
            }
            public static void MoveOrig(string world, List<ulong> travelers, bool saved, bool pack) { }
        }

        // ---- svctravelreorder --------------------------------------------------------------------------------------------

        public class TpeOrderHook
        {
            public static void OrderHook()
            {
                List<ServiceSituation> open = null;
                try { if (!sTpeMoving && !GameUtils.IsAnyTravelBasedWorld()) open = TpeOpenOrders(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTpeOrder + 2]++; }
                OrderOrig();
                for (int i = 0; open != null && i < open.Count; i++)
                {
                    try
                    {
                        ServiceSituation s = open[i];
                        if (!s.SituationExited) s.Exit();
                        s.Service.MakeServiceRequest(s.Lot, true, ObjectGuid.InvalidObjectGuid);
                        TpeDone(s.Service.IsServiceRequested(s.Lot), kTpeOrder);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTpeOrder + 2]++; }
                }
            }
            public static void OrderOrig() { }
        }

        // One-time orders of the family whose worker is on the way: nothing was done and nothing was paid.
        static List<ServiceSituation> TpeOpenOrders()
        {
            List<ServiceSituation> r = new List<ServiceSituation>();
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) return r;
            foreach (ServiceSituation s in Situation.GetSituations<ServiceSituation>())
            {
                if (s == null || s.Lot != h.LotHome || s.Service == null || s.Service.IsRecurrent()) continue;
                PizzaDeliverySituation z = s as PizzaDeliverySituation;
                bool onTheWay = z != null
                    ? !z.DeliveredPizza && (z.Child is PizzaDeliverySituation.WaitToRoute || z.Child is PizzaDeliverySituation.RouteToLot || z.Child is PizzaDeliverySituation.Waiting)
                    : s is RepairmanSituation && (s.Child is RepairmanSituation.WaitToRoute || s.Child is ServiceSituation.RouteToLot<RepairmanSituation, RepairmanSituation.Fixing>);
                if (TpeAgain(onTheWay, z == null, z == null && s.Lot.FindBrokenObject() != null) && TpeTry("svctravelreorder", kTpeOrder)) r.Add(s);
            }
            return r;
        }
    }
}
