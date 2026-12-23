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
            Dispatcher.Register("stayfamily_force", delegate (Args a) { return FsfRun(a, 0); });
            Dispatcher.Register("rudeasleep_force", delegate (Args a) { return FsfRun(a, 1); });
        }

        static readonly string[] kFsfSwitch = { "stayfamily", "rudeasleep" };
        static readonly int[] kFsfWould = { 114920, 114923 };
        static int[] sFsfBase;
        static bool sFsfSet, sFsfBug;
        static string sFsfWhat;
        static Lot sFsfLot;
        static Sim sFsfHost;
        static readonly List<Sim> sFsfGuests = new List<Sim>();
        static readonly List<Vector3> sFsfWas = new List<Vector3>();
        static readonly List<VisitSituation> sFsfVisits = new List<VisitSituation>();

        static object FsfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsfUndo(); sFsfSet = true; FsfSetup(); r["done"] = true; return r; }
            if (op == "undo") { r["undone"] = sFsfSet; FsfUndo(); return r; }
            if (!sFsfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114925) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                FsfVisit();
                sFsfBase = (int[])c.Clone();
                if (part == 0) FsfFamily(); else FsfRude();
                r["done"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsfBase == null || sFsfWhat == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsfWould[part];
            int would = c[ws] - sFsfBase[ws], fixd = c[ws + 1] - sFsfBase[ws + 1], err = c[ws + 2] - sFsfBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFsfBug ? "BROKEN" : fixd > 0 && would == 0 && !sFsfBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFsfWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static bool FsfFree(Lot l)
        {
            Sim me = Sim.ActiveActor;
            return l.Household != null && !l.IsActive && l != me.LotCurrent && l.Household != me.Household && !l.IsApartmentLot && !l.IsDormitoryLot && !l.IsHouseboatLot();
        }

        // Teen or older, at home, human, no ghost, no service.
        static List<Sim> FsfGrown(Lot l)
        {
            List<Sim> found = new List<Sim>();
            foreach (Sim s in l.Household.Sims)
                if (s.IsAtHome && s.SimDescription.TeenOrAbove && !s.SimDescription.IsGhost && s.Service == null) found.Add(s);
            return found;
        }

        static void FsfSetup()
        {
            if (Sim.ActiveActor == null || Sim.ActiveActor.LotCurrent == null) throw new McpException("no active Sim on a lot");
            Lot from = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (!FsfFree(l)) continue;
                List<Sim> grown = FsfGrown(l);
                if (from == null && grown.Count >= 2) { from = l; sFsfGuests.Add(grown[0]); sFsfGuests.Add(grown[1]); }
                else if (sFsfLot == null && grown.Count >= 1) { sFsfLot = l; sFsfHost = grown[0]; }
            }
            if (from == null || sFsfLot == null) throw new McpException("no neighbour family with two grown Sims at home, or no second house with a host");
            foreach (Sim s in sFsfGuests)
            {
                sFsfWas.Add(s.Position);
                s.InteractionQueue.CancelAllInteractions();
                Vector3 pos, fwd;
                s.SetPosition(GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(sFsfLot.EntryPoint()), out pos, out fwd) ? pos : sFsfLot.EntryPoint());
            }
        }

        static void FsfVisit()
        {
            foreach (Sim s in sFsfGuests)
            {
                if (s.LotCurrent != sFsfLot) throw new McpException("a guest is not on the lot of the hosts");
                s.InteractionQueue.CancelAllInteractions();
                s.GreetSimOnLot(sFsfLot);
                VisitSituation v = VisitSituation.FindVisitSituationInvolvingGuest(s) ?? VisitSituation.Create(s, sFsfLot);
                if (v == null || v.Lot != sFsfLot || !v.IsHost(sFsfHost)) throw new McpException("no visit with a host at home came about");
                v.AllowedToStayOver = false;
                sFsfVisits.Add(v);
            }
        }

        static bool FsfLeaves(Sim s) { return s.InteractionQueue.HasInteractionOfType(GoOutside.Singleton) || s.InteractionQueue.HasInteractionOfType(GoHome.Singleton); }

        // The second guest's visit is over because of the hour, the first may stay. Then the same for bad manners.
        static void FsfFamily()
        {
            Sim stays = sFsfGuests[0], goes = sFsfGuests[1];
            sFsfVisits[0].AllowedToStayOver = true;
            VisitSituation.MakeGuestHouseholdExitToYard(sFsfLot, sFsfHost, goes, VisitSituation.GuestLeaveReason.TooLate, false);
            sFsfBug = FsfLeaves(stays);
            if (!FsfLeaves(goes)) throw new McpException("the guest without permission is not sent out");
            foreach (Sim s in sFsfGuests) s.InteractionQueue.CancelAllInteractions();
            VisitSituation.MakeGuestHouseholdExitToYard(sFsfLot, sFsfHost, goes, VisitSituation.GuestLeaveReason.InappropriateBehavior, false);
            bool rude = FsfLeaves(stays);
            if (!rude) throw new McpException("after bad manners the guest with permission is not sent out");
            sFsfWhat = "too late for one of two guests of a family: the one who may stay the night is sent out " + sFsfBug + ", the other True; after bad manners both True";
        }

        // A guest misbehaves while the host has EA's sleeping mark; then once more with the host awake.
        static void FsfRude()
        {
            VisitSituation v = sFsfVisits[0];
            bool was = sFsfHost.IsSleeping;
            sFsfHost.InteractionQueue.CancelAllInteractions();
            sFsfHost.BuffManager.RemoveElement(BuffNames.RudeGuest);
            bool mood;
            try
            {
                sFsfHost.SetIsSleeping(true, false);
                v.DoGuestBehavingInappropriately(null, null);
                sFsfBug = sFsfHost.InteractionQueue.HasInteractionOfType(Sim.AskToBehave.Singleton);
                mood = sFsfHost.BuffManager.HasElement(BuffNames.RudeGuest);
                if (mood != sFsfBug) throw new McpException("sent " + sFsfBug + " but moodlet " + mood);
                sFsfHost.InteractionQueue.CancelAllInteractions();
                sFsfHost.SetIsSleeping(false, false);
                v.DoGuestBehavingInappropriately(null, null);
                if (!sFsfHost.InteractionQueue.HasInteractionOfType(Sim.AskToBehave.Singleton)) throw new McpException("a host who is awake is not sent to the guest");
                if (!v.IsHost(sFsfHost)) throw new McpException("the host list was not put back");
            }
            finally { sFsfHost.SetIsSleeping(was, false); }
            sFsfWhat = "a guest misbehaves, the host sleeps: sent to him " + sFsfBug + ", moodlet " + mood + "; host awake: sent True";
        }

        static void FsfUndo()
        {
            foreach (VisitSituation v in sFsfVisits) if (!v.SituationExited) v.Exit();
            for (int i = 0; i < sFsfWas.Count; i++)
            {
                Sim s = sFsfGuests[i];
                if (s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.SetPosition(sFsfWas[i]);
                if (sFsfLot != null) s.RemoveSimGreetedOnLot(sFsfLot);
            }
            if (sFsfHost != null && !sFsfHost.HasBeenDestroyed)
            {
                sFsfHost.InteractionQueue.CancelAllInteractions();
                sFsfHost.BuffManager.RemoveElement(BuffNames.RudeGuest);
            }
            sFsfVisits.Clear(); sFsfGuests.Clear(); sFsfWas.Clear();
            sFsfLot = null; sFsfHost = null; sFsfWhat = null; sFsfBug = false; sFsfSet = false; sFsfBase = null;
        }
    }
}
