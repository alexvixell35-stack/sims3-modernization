using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using T4 = Ts3Fixes.FarSimT4Core;
using UD = Ts3Fixes.UnloadDesimCore;

namespace Ts3Fixes
{
    // cloudedvisit: EA greys a visit when no resident Sim is at home, which on a home our unload stub emptied is our doing. The refused
    // menu test only remembers the lot; clouddesimreturn's own pass then pages it in and makes the resident, and the next menu is
    // judged by EA's test. The answer is never changed. Memory only.
    public static partial class Fixes
    {
        const long kVstUs = 30000000;
        static ulong sVstLot;    // shortcut: the last refused home only; a list when a player reports a second home left grey
        static long sVstUntil;
        static int sVstWants;   // harness: wants taken this world
        static bool sVstAsked, sVstLogged, sVstThrew;   // one page-in request and one log line per want

        static void ApplyVisitWant()
        {
            TunedLog("kCloudedVisit", Patch(typeof(VisitLot.Definition), "Test", new Type[] { typeof(Sim), typeof(Lot), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(VstTestHook), "TestHook", "TestOrig"), "VisitLot.Definition.Test");
        }

        static void VstReset() { sVstWants = 0; sVstLot = 0; sVstUntil = 0; sVstAsked = sVstLogged = sVstThrew = false; }
        static bool VstLive() { return sVstLot != 0 && UD.VisitLive(CbNowUs(), sVstUntil); }
        static string VstHold(ulong id) { return id == sVstLot && VstLive() ? "visit wanted" : null; }

        // EA refused a player's visit. Menus ask often: no scan and no allocation here, the tick looks for the residents.
        static void VstRefused(Sim a, Lot target)
        {
            if (!UD.VisitWants(ShortcutOn("cloudedvisit") && DrOn(), false, IsPlayerSim(a), sDs.Count > 0 || sUdRsLater.Count > 0 || sFt4.Count > 0) || !UD.VisitRecord(target.LotId, sVstLot, CbIndex(target.LotId) >= 0)) return;
            if (target.LotId == sVstLot && VstLive()) return;
            sVstWants++;
            sVstLot = target.LotId;
            sVstUntil = CbNowUs() + kVstUs;
            sVstAsked = sVstLogged = false;
        }

        static ulong VstVirtual(Sims3.Gameplay.CAS.SimDescription d) { Lot v = d.VirtualLotHome; return v == null ? 0 : v.LotId; }
        // The wanted home gets no stricter camera rule: its spots are at the home, so a player watching it would never get the resident.
        // DrOne's gate stays (FrbWaits: after kFrbWaitS it builds at the least visible spot, maybe in view).
        // NRaas GoHere's VisitLotEx.Definition.Test calls base.Test, so the patch above covers it.
        // shortcut: DrOne pages in DsHome; a menu on the other lot of a two-lot home is matched but that lot is not asked for
        static bool VstKeeps(Sims3.Gameplay.CAS.SimDescription d, ulong home) { return !sVstAsked && VstLive() && UD.VisitHome(sVstLot, home, VstVirtual(d)); }

        // DrTick: a resident of the wanted home goes first
        static void VstFront()
        {
            if (!VstLive()) return;
            for (int i = 0; i < sUdRsLater.Count; i++)
            {
                KeyValuePair<Sims3.Gameplay.CAS.SimDescription, Lot> e = sUdRsLater[i];
                Lot home = DsHome(e.Key);
                if (home == null) continue;
                if (!UD.VisitHome(sVstLot, home.LotId, VstVirtual(e.Key))) continue;
                sUdRsLater.RemoveAt(i);
                sUdRsLater.Insert(0, e);
                if (!sVstLogged) { sVstLogged = true; DrLog("visit wanted lot=0x" + sVstLot.ToString("X16") + " for=" + e.Key.FullName); }
                return;
            }
        }

        // DrTick: a resident far-Sim holds is not on the list above (RetClaim). The home comes in first, then far-Sim's own wake
        // ends the hold and builds the Sim (never bypassed). One wake per pass; shortcut: a take still fading is met a pass later.
        static void VstFar(long us)
        {
            if (!VstLive() || sFt4.Count == 0) return;
            foreach (ulong id in sFt4.Ids())
            {
                Sims3.Gameplay.CAS.SimDescription d;
                if (!sFt4Desc.TryGetValue(id, out d) || d == null) continue;
                Lot home = DsHome(d);
                if (home == null || !UD.VisitHome(sVstLot, home.LotId, VstVirtual(d))) continue;
                ulong hid = home.LotId;
                bool homeIn = !UD.HomeNotIn(CbIndex(hid) >= 0, SpiLoading(hid));
                int s = UD.VisitFar(true, DrReturnable(d), d.CreatedSim != null, DrHomeBusy(hid), homeIn, homeIn && UD.LaterReady(CbLive(), SpiPipeline(hid), sCbChecks.Exists(k => k.Id == hid)));
                // the far hold's own placeholder on the home is the resident, not an absence; school, vacation and passport still count
                if (s == UD.kVfNone || UD.VisitAway(UdAway(d, null), UdAway(d, home), sFt4Ph.ContainsKey(id))) continue;
                if (s == UD.kVfPageIn)
                {
                    if (sVstAsked || us < sDrPageAt || CbBackedOff(hid) || SpiPipeline(hid)) return;
                    sVstAsked = true;
                    sDrPageAt = us + UD.kRetPageGapS * 1000000L;
                    DrLog("visit wanted lot=0x" + sVstLot.ToString("X16") + " far for=" + d.FullName + " pagein");
                    if (SpiOn() && !CslDeferred(hid)) SpiWantLot(hid, CloudedSlicedCore.kPrioRing, us, 0, false, "desim return"); else CbPageIn(hid, "desim return");
                    return;
                }
                Vector3 at; if (!sFt4Pos.TryGetValue(id, out at)) at = Vector3.Zero;
                if (FrbOn() && FrbWaits(d, at, Ft4OwnFirst(false, id, at))) continue;
                DrLog("visit wanted lot=0x" + sVstLot.ToString("X16") + " far wake for=" + d.FullName);
                Ft4Wake(d, T4.KNear);
                return;
            }
        }

        public class VstTestHook
        {
            public bool TestHook(Sim a, Lot target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ea = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (ea || isAutonomous) return ea;
                try { if (a != null && target != null) VstRefused(a, target); }
                catch (Exception x) { if (!sVstThrew) { sVstThrew = true; DiagLine("desimreturn: visit test threw " + x.GetType().Name + " (logged once)"); } }
                return ea;
            }
            public bool TestOrig(Sim a, Lot target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives VisitLot.Definition.Test
        }

        static ulong sVstTest, sVstTestSim;

        // test only, "visittest:<lotId>|claim|claimfar|again": the selected Sim's menu test of VisitLot, nothing is queued. claim: the clouded home
        // of a removed resident, so a repro needs no lot id; claimfar: of a far-held one; again: the same lot. Then for later steps: lot (hex), lotid (decimal), who.
        static string VstHarness(string arg)
        {
            if (arg == "claim")
            {
                sVstTest = 0;
                foreach (DsRec rec in sDs.Values) { Lot h = DsHome(rec.D); if (h != null && CbIndex(h.LotId) >= 0 && DrReturnable(rec.D)) { sVstTest = h.LotId; sVstTestSim = rec.D.SimDescriptionId; break; } }
            }
            if (arg == "claimfar")   // a resident far-Sim holds, not one the stub removed
            {
                sVstTest = 0;
                Sim me = Sim.ActiveActor;
                foreach (ulong id in sFt4.Ids())
                {
                    Sims3.Gameplay.CAS.SimDescription d;
                    if (!sFt4Desc.TryGetValue(id, out d) || d == null || d.CreatedSim != null || !DrReturnable(d)) continue;
                    Lot h = DsHome(d);
                    if (h == null || me == null || h == me.LotHome || !h.IsResidentialLot || CbIndex(h.LotId) < 0) continue;
                    sVstTest = h.LotId; sVstTestSim = id; break;
                }
                if (sVstTest == 0) return "visittest: no far-held resident";
            }
            if (arg == "lot") return "0x" + sVstTest.ToString("X16");
            if (arg == "lotid") return sVstTest.ToString();
            if (arg == "who")
            {
                int n = 0;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.SimDescriptionId == sVstTestSim) n++;
                Lot home = LotManager.GetLot(sVstTest);
                Sim me = Sim.ActiveActor;
                bool here = me != null && home != null;
                return "visitwho: sim=" + sVstTestSim + " bodies=" + n + " at=" + (here && me.LotCurrent == home ? 1 : 0)
                    + " greeted=" + (here && me.IsGreetedOnLot(home) ? 1 : 0) + " wants=" + sVstWants;
            }
            List<ulong> ids = arg == "claim" || arg == "claimfar" || arg == "again" ? new List<ulong> { sVstTest } : RcParseList(arg);
            Lot lot = ids == null || ids.Count != 1 || ids[0] == 0 ? null : LotManager.GetLot(ids[0]);
            Sim a = Sim.ActiveActor;
            if (lot == null || a == null) return "visittest: no " + (lot == null ? "lot" : "selected Sim");
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(VisitLot.Singleton, lot), a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            GreyedOutTooltipCallback why = null;
            InteractionTestResult r = VisitLot.Singleton.Test(ref p, ref why);
            return "visittest: lot=0x" + lot.LotId.ToString("X16") + " allowed=" + (r == InteractionTestResult.Pass ? 1 : 0) + " test=" + r + " wanted=" + (VstHold(lot.LotId) != null ? 1 : 0)
                + " why=" + (why == null ? "" : why());
        }
    }
}
