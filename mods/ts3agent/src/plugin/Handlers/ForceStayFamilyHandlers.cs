using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/12240 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Two Sims of one neighbour family are put before the house of another; undo puts them back.
    public static partial class Handlers
    {
        static void RegisterForceStayFamily()
        {
            Dispatcher.Register("stayfamily_force", delegate (Args a) { return FsfqRun(a, 0); });
            Dispatcher.Register("rudeasleep_force", delegate (Args a) { return FsfqRun(a, 1); });
        }

        static readonly string[] kFsfqSwitch = { "stayfamily", "rudeasleep" };
        static readonly int[] kFsfqWould = { 114920, 114923 };
        static int[] sFsfqBase;
        static bool sFsfqSet, sFsfqBug;
        static string sFsfqWhat;
        static Lot sFsfqLot;
        static Sim sFsfqHost;
        static readonly List<Sim> sFsfqGuests = new List<Sim>();
        static readonly List<Vector3> sFsfqWas = new List<Vector3>();
        static readonly List<VisitSituation> sFsfqVisits = new List<VisitSituation>();

        static object FsfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsfqUndo(); sFsfqSet = true; FsfqSetup(); r["done"] = true; return r; }
            if (op == "undo") { r["undone"] = sFsfqSet; FsfqUndo(); return r; }
            if (!sFsfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114925) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                FsfqVisit();
                sFsfqBase = (int[])c.Clone();
                if (part == 0) FsfqFamily(); else FsfqRude();
                r["done"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsfqBase == null || sFsfqWhat == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsfqWould[part];
            int would = c[ws] - sFsfqBase[ws], fixd = c[ws + 1] - sFsfqBase[ws + 1], err = c[ws + 2] - sFsfqBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFsfqBug ? "BROKEN" : fixd > 0 && would == 0 && !sFsfqBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFsfqWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static bool FsfqFree(Lot l)
        {
            Sim me = Sim.ActiveActor;
            // In a tower with public halls (Bridgeport) EA makes no visit for a guest who stands in the hall.
            return l.Household != null && !l.HasVirtualResidentialSlots && !l.IsActive && l != me.LotCurrent && l.Household != me.Household && !l.IsApartmentLot && !l.IsDormitoryLot && !l.IsHouseboatLot();
        }

        // Teen or older, at home, human, no ghost, no service.
        static List<Sim> FsfqGrown(Lot l)
        {
            List<Sim> found = new List<Sim>();
            foreach (Sim s in l.Household.Sims)
                if (s.IsAtHome && s.IsHuman && s.SimDescription.TeenOrAbove && !s.SimDescription.IsGhost && s.Service == null) found.Add(s);
            return found;
        }

        // The same, wherever in the town they are: the test brings them where it needs them.
        static List<Sim> FsfqAnywhere(Lot l)
        {
            List<Sim> found = FsfqGrown(l);
            foreach (Sim s in l.Household.Sims)
                if (!found.Contains(s) && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.TeenOrAbove && !s.SimDescription.IsGhost && !s.SimDescription.IsPregnant && s.Service == null && s.Parent == null && !s.IsAtWork) found.Add(s);
            return found;
        }

        static void FsfqSetup()
        {
            if (Sim.ActiveActor == null || Sim.ActiveActor.LotCurrent == null) throw new McpException("no active Sim on a lot");
            Lot from = null;
            int free = 0, most = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (!FsfqFree(l)) continue;
                List<Sim> grown = FsfqAnywhere(l);
                free++; most = Math.Max(most, grown.Count);
                if (from == null && grown.Count >= 2) { from = l; sFsfqGuests.Add(grown[0]); sFsfqGuests.Add(grown[1]); }
                else if (sFsfqLot == null && grown.Count >= 1) { sFsfqLot = l; sFsfqHost = grown[0]; }
            }
            if (from == null || sFsfqLot == null) throw new McpException("setup: no neighbour family with two grown Sims in the town, or no second house with a host (houses " + free + ", most grown Sims of one family " + most + ")");
            TstgHold(sFsfqHost, true);
            TstgPlace(sFsfqHost, sFsfqLot);  // at home, and in the open
            foreach (Sim s in sFsfqGuests)
            {
                sFsfqWas.Add(s.Position);
                TstgHold(s, true);
                TstgPlace(s, sFsfqLot);
            }
        }

        static void FsfqVisit()
        {
            if (sFsfqHost.LotCurrent != sFsfqLot) TstgPlace(sFsfqHost, sFsfqLot);
            foreach (Sim s in sFsfqGuests)
            {
                s.InteractionQueue.CancelAllInteractions();
                if (s.LotCurrent != sFsfqLot) TstgPlace(s, sFsfqLot);  // gone again since setup: everything from here on happens in this one step
                TstgGreet(s, sFsfqLot);
                if (s.LotCurrent != sFsfqLot) throw new McpException("setup: a guest is not on the lot of the hosts (on a lot " + (s.LotCurrent != null && !s.LotCurrent.IsWorldLot) + ", stands inside its borders " + (LotManager.GetLotAtPoint(s.Position) == sFsfqLot) + ")");
                VisitSituation v = VisitSituation.FindVisitSituationInvolvingGuest(s);
                if (v == null || v.Lot != sFsfqLot) v = VisitSituation.Create(s, sFsfqLot);
                if (v == null) throw new McpException("setup: EA makes no visit here (guest in a public hall " + s.IsInPublicResidentialRoom + ", host at home " + sFsfqHost.IsAtHome + ")");
                // The host may have left since setup: then another grown one of the family who is a host of this visit.
                if (!v.IsHost(sFsfqHost)) sFsfqHost = FsfqGrown(sFsfqLot).Find(delegate (Sim h) { return v.IsHost(h); }) ?? sFsfqHost;
                if (!v.IsHost(sFsfqHost)) throw new McpException("setup: the visit has no grown host (host at home " + sFsfqHost.IsAtHome + ")");
                v.AllowedToStayOver = false;
                sFsfqVisits.Add(v);
            }
        }

        static bool FsfqLeaves(Sim s) { return s.InteractionQueue.HasInteractionOfType(GoOutside.Singleton) || s.InteractionQueue.HasInteractionOfType(GoHome.Singleton); }

        // The second guest's visit is over because of the hour, the first may stay. Then the same for bad manners.
        static void FsfqFamily()
        {
            Sim stays = sFsfqGuests[0], goes = sFsfqGuests[1];
            sFsfqVisits[0].AllowedToStayOver = true;
            VisitSituation.MakeGuestHouseholdExitToYard(sFsfqLot, sFsfqHost, goes, VisitSituation.GuestLeaveReason.TooLate, false);
            sFsfqBug = FsfqLeaves(stays);
            if (!FsfqLeaves(goes)) throw new McpException("the guest without permission is not sent out");
            foreach (Sim s in sFsfqGuests) s.InteractionQueue.CancelAllInteractions();
            VisitSituation.MakeGuestHouseholdExitToYard(sFsfqLot, sFsfqHost, goes, VisitSituation.GuestLeaveReason.InappropriateBehavior, false);
            bool rude = FsfqLeaves(stays);
            if (!rude) throw new McpException("after bad manners the guest with permission is not sent out");
            sFsfqWhat = "too late for one of two guests of a family: the one who may stay the night is sent out " + sFsfqBug + ", the other True; after bad manners both True";
        }

        // A guest misbehaves while the host has EA's sleeping mark; then once more with the host awake.
        static void FsfqRude()
        {
            VisitSituation v = sFsfqVisits[0];
            bool was = sFsfqHost.IsSleeping;
            sFsfqHost.InteractionQueue.CancelAllInteractions();
            sFsfqHost.BuffManager.RemoveElement(BuffNames.RudeGuest);
            bool mood;
            try
            {
                sFsfqHost.SetIsSleeping(true, false);
                v.DoGuestBehavingInappropriately(null, null);
                sFsfqBug = sFsfqHost.InteractionQueue.HasInteractionOfType(Sim.AskToBehave.Singleton);
                mood = sFsfqHost.BuffManager.HasElement(BuffNames.RudeGuest);
                if (mood != sFsfqBug) throw new McpException("sent " + sFsfqBug + " but moodlet " + mood);
                sFsfqHost.InteractionQueue.CancelAllInteractions();
                sFsfqHost.SetIsSleeping(false, false);
                v.DoGuestBehavingInappropriately(null, null);
                if (!sFsfqHost.InteractionQueue.HasInteractionOfType(Sim.AskToBehave.Singleton)) throw new McpException("a host who is awake is not sent to the guest");
                if (!v.IsHost(sFsfqHost)) throw new McpException("the host list was not put back");
            }
            finally { sFsfqHost.SetIsSleeping(was, false); }
            sFsfqWhat = "a guest misbehaves, the host sleeps: sent to him " + sFsfqBug + ", moodlet " + mood + "; host awake: sent True";
        }

        static void FsfqUndo()
        {
            foreach (VisitSituation v in sFsfqVisits) if (!v.SituationExited) v.Exit();
            for (int i = 0; i < sFsfqWas.Count; i++)
            {
                Sim s = sFsfqGuests[i];
                if (s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.SetPosition(sFsfqWas[i]);
                if (sFsfqLot != null) s.RemoveSimGreetedOnLot(sFsfqLot);
            }
            if (sFsfqHost != null && !sFsfqHost.HasBeenDestroyed)
            {
                sFsfqHost.InteractionQueue.CancelAllInteractions();
                sFsfqHost.BuffManager.RemoveElement(BuffNames.RudeGuest);
            }
            TstgBack();
            sFsfqVisits.Clear(); sFsfqGuests.Clear(); sFsfqWas.Clear();
            sFsfqLot = null; sFsfqHost = null; sFsfqWhat = null; sFsfqBug = false; sFsfqSet = false; sFsfqBase = null;
        }
    }
}
