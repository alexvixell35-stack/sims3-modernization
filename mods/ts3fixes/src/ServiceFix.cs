using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Service NPC fixes (docs/2040). Six EA defects in the police, burglar, maid and repo man code; simler90's core has the same code in every place [verified, decompiled]. A fix that can act on the played
    // household has a base switch (never a household, selected or unknown-scope Sim or household) and an `...hh` switch
    // that widens it; the others act on service NPCs and their situations only. Rules: ServiceFixCore.cs,
    // tools/selftest/servicefix. No counter slots, nothing saved; the numbers are statics read by ServiceFixCheck.
    //
    // 1. policeprank: a prank on the active household's home (egg throwing, flaming bag, stink bomb) calls the police to
    //    a lot that household owns, so PoliceSituation takes EA's prank-call path: DontPlayWithThePhone lectures the
    //    prankster (or, when the prankster left the lot, the nearest household adult) and charges the victim household
    //    the police fee (or steals an object). For a prank request the officer takes EA's prankster path instead:
    //    RoundUpTeens, which picks the prankster up and drives them home (no charge on that path).
    // 2. burglarcriminal: Burglar.CanSimBeAssignedToLot refuses every burglar for a household with a Criminal, but
    //    Service.FindSimForAssignment then makes a new burglar without the test. Burglar.NeedsAssignment applies EA's
    //    household test and drops the request through EA's ClearServiceForLot.
    // 3. maidactiveonly (default OFF, design): Maid.NeedsAssignment sends the maid to every lot with a request, homes of
    //    households not being played included (a free visit: ChargeForService charges the active household only). The
    //    visit waits until the household is played again; the request stays. The wait has a maximum in Sim time
    //    (kMaidActiveOnlyCapHours, 72 Sim hours): when it is reached EA's method decides again until it sends the maid.
    //    Unknown scope (no household, no active household) counts as household and never waits; maidactiveonlyhh does
    //    not widen this fix (it has no effect on the maid).
    // 4. repoarrivesettle: RepoWithRegularRouting leaves through SetStateToLeave. Its two callback paths settle the rest
    //    of the debt first (CheckIfHouseholdIsPathetic); Init's "nothing to take" path, which every repossession routed
    //    through RepoWhileRoutingThrough / RepoTeleport also ends in, does not, so the debt stays and adds to the next
    //    one. The hook settles before every leave; EA's own second call then finds no debt.
    // 7. carpoolreset: ServiceSituation.RouteToLot.OnRouteSucceeded moves every worker of the service on the lot to the
    //    next state, so a second maid's arrival starts the first maid's StartCleaning again, and OnStartCleaning
    //    overwrites mTimeToFinishHandle with a new alarm, the old one still live. A finish alarm that still runs is kept.
    // 8. maidbonehildaquit: QuitCauseOfBonehilda ends the maid with Service.EndService, which drops her from the pool
    //    without EA's FireSim hand-off (preferred maid entry, FakeMetaAutonomy ownership). After EA's Init the hook
    //    calls EA's FireSim for her.
    public static partial class Fixes
    {
        static readonly MethodInfo sSvfPathetic = typeof(RepomanSituation.RepoWithRegularRouting).GetMethod("CheckIfHouseholdIsPathetic", kInstAll);
        static readonly FieldInfo sSvfFinish = typeof(MaidSituation).GetField("mTimeToFinishHandle", kInstAll);
        static int sSvfPrank, sSvfBurglar, sSvfMaid, sSvfMaidCap, sSvfRepo, sSvfTimer, sSvfQuit, sSvfErrors;

        static void ApplyServiceFix()
        {
            Patch(typeof(PoliceSituation.LectureSim), "Init", new Type[] { typeof(PoliceSituation) }, typeof(SvfLectureHook), "InitHook", "InitOrig");
            Patch(typeof(Maid), "NeedsAssignment", new Type[] { typeof(Lot) }, typeof(SvfMaidHook), "NeedsHook", "NeedsOrig");
            Patch(typeof(MaidSituation.QuitCauseOfBonehilda), "Init", new Type[] { typeof(MaidSituation) }, typeof(SvfQuitHook), "InitHook", "InitOrig");
            Type burglar = typeof(Service).Assembly.GetType("Sims3.Gameplay.Services.Burglar");  // internal class
            if (burglar != null) Patch(burglar, "NeedsAssignment", new Type[] { typeof(Lot) }, typeof(SvfBurglarHook), "NeedsHook", "NeedsOrig");
            else AppliedLog().Add("burglarcriminal: not found: Sims3.Gameplay.Services.Burglar");
            if (sSvfPathetic != null) Patch(typeof(RepomanSituation.RepoWithRegularRouting), "SetStateToLeave", Type.EmptyTypes, typeof(SvfRepoHook), "LeaveHook", "LeaveOrig");
            else AppliedLog().Add("repoarrivesettle: not found: RepoWithRegularRouting.CheckIfHouseholdIsPathetic");
            if (sSvfFinish != null) Patch(typeof(MaidSituation), "OnStartCleaning", Type.EmptyTypes, typeof(SvfCleanHook), "StartHook", "StartOrig");
            else AppliedLog().Add("carpoolreset: not found: MaidSituation.mTimeToFinishHandle");
        }

        // A household's scope (ServiceFixCore.PlayerHousehold): the active household, or unknown.
        static bool SvfPlayerHh(Household h)
        {
            Household act = Household.ActiveHousehold;
            return ServiceFixCore.PlayerHousehold(h != null, act != null, h != null && h == act);
        }

        // ---- 1. policeprank ----------------------------------------------------------------------------------------
        // The requester of a prank request (ServiceFixCore.PrankRequest), else null. Situation.Immediate is set from the
        // request's bImmediate when the situation is made, before the officer arrives.
        static Sim SvfPrankster(PoliceSituation p)
        {
            Sim rs = p.RequestingSim;
            bool live = rs != null && !rs.HasBeenDestroyed && rs.Autonomy != null && rs.SimDescription != null;
            Lot lot = p.Lot;
            Household lotHh = lot == null ? null : lot.EffectiveHousehold;
            if (!ServiceFixCore.PrankRequest(p.Immediate, live, live && lotHh != null && rs.Household == lotHh, live && rs.LotHome != null)) return null;
            return rs;
        }

        static bool SvfPrankLecture(PoliceSituation.LectureSim me, PoliceSituation parent)
        {
            if (!(me is PoliceSituation.DontPlayWithThePhone) || parent == null || !ShortcutOn("policeprank")) return false;
            Sim rs = SvfPrankster(parent);
            if (rs == null) return false;
            if (!ServiceFixCore.Applies(ShortcutOn("policeprank"), ShortcutOn("policeprankhh"), IsPlayerSim(rs) || SvfPlayerHh(parent.Lot.EffectiveHousehold))) return false;
            sSvfPrank++;
            return true;
        }

        public class SvfLectureHook
        {
            public void InitHook(PoliceSituation parent)
            {
                bool prank = false;
                try { prank = SvfPrankLecture((PoliceSituation.LectureSim)(object)this, parent); } catch (Exception) { sSvfErrors++; prank = false; }
                if (prank) parent.SetState(new PoliceSituation.RoundUpTeens(parent));  // EA's prankster path (RouteDone's other branch)
                else InitOrig(parent);
            }
            public void InitOrig(PoliceSituation parent) { } // receives PoliceSituation.LectureSim.Init's original header
        }

        // ---- 2. burglarcriminal ------------------------------------------------------------------------------------
        static bool SvfCriminal(Lot lot)
        {
            if (lot == null || !ShortcutOn("burglarcriminal")) return false;
            Household h = lot.EffectiveHousehold;
            if (h == null) return false;
            bool criminal = false;
            foreach (Sim sim in h.Sims)
            {
                if (sim.Occupation is Criminal) { criminal = true; break; }  // EA's household test (Burglar.CanSimBeAssignedToLot)
            }
            if (!criminal) return false;
            if (!ServiceFixCore.Applies(ShortcutOn("burglarcriminal"), ShortcutOn("burglarcriminalhh"), SvfPlayerHh(h))) return false;
            sSvfBurglar++;
            return true;
        }

        public class SvfBurglarHook
        {
            public bool NeedsHook(Lot lot)
            {
                if (!NeedsOrig(lot)) return false;
                bool block = false;
                try { block = SvfCriminal(lot); } catch (Exception) { sSvfErrors++; block = false; }
                if (!block) return true;
                try { ((Service)(object)this).ClearServiceForLot(lot); } catch (Exception) { sSvfErrors++; }  // EA's own request clear
                return false;
            }
            public bool NeedsOrig(Lot lot) { return false; } // receives Burglar.NeedsAssignment's original header
        }

        // ---- 3. maidactiveonly -------------------------------------------------------------------------------------
        // Counts checks held (EA asks every assignment pass while the request waits). The wait per lot (LotId -> Sim tick of
        // its first held check, or ServiceFixCore.MaidReleased) lives only in this session, never in the save; a lot that
        // no longer waits (played again, request gone, move-in, out of scope, switch off) drops it. At the cap
        // (kMaidActiveOnlyCapHours of Sim time) EA's method decides until it sends the maid (sSvfMaidCap counts the waits
        // that reached it). An entry left from before a load only brings the cap sooner, or restarts when the clock is
        // behind it [guess: whether these statics outlive a load is not checked].
        static readonly Dictionary<ulong, long> sSvfMaidSince = new Dictionary<ulong, long>();

        static bool SvfMaidWaits(Service svc, Lot lot)
        {
            if (lot == null) return false;
            if (!ShortcutOn("maidactiveonly")) { if (sSvfMaidSince.Count > 0) sSvfMaidSince.Clear(); return false; }
            Household h = lot.Household, act = Household.ActiveHousehold;
            // The active household's home and unknown scope never reach the wait, also with maidactiveonlyhh on: EA's method,
            // as vanilla (decision 2026-12-14).
            if (!ServiceFixCore.MaidWaits(svc.IsServiceRequested(lot), lot.MoveInScenario != null, h != null && h == act)
                || !ServiceFixCore.MaidApplies(ShortcutOn("maidactiveonly"), SvfPlayerHh(h)))
            {
                if (sSvfMaidSince.Count > 0) sSvfMaidSince.Remove(lot.LotId);
                return false;
            }
            ulong id = lot.LotId;
            long since, now = SimClock.CurrentTicks;
            bool known = sSvfMaidSince.TryGetValue(id, out since);
            long cap = SimClock.ConvertToTicks(ServiceFixCore.MaidCapHours(Instantiator.kMaidActiveOnlyCapHours), TimeUnit.Hours);
            switch (ServiceFixCore.MaidStep(known, since, now, cap))
            {
                case ServiceFixCore.MaidStart: sSvfMaidSince[id] = now; break;
                case ServiceFixCore.MaidHold: break;
                case ServiceFixCore.MaidCapped: sSvfMaidSince[id] = ServiceFixCore.MaidReleased; sSvfMaidCap++; return false;
                default: return false;  // MaidEa: the cap was reached, EA decides
            }
            sSvfMaid++;
            return true;
        }

        // EA's method sent the maid: the wait is over; the next held check starts a new one.
        static void SvfMaidSent(Lot lot)
        {
            if (lot != null && sSvfMaidSince.Count > 0) sSvfMaidSince.Remove(lot.LotId);
        }

        public class SvfMaidHook
        {
            public bool NeedsHook(Lot lot)
            {
                bool wait = false;
                try { wait = SvfMaidWaits((Service)(object)this, lot); } catch (Exception) { sSvfErrors++; wait = false; }
                if (wait) return false;  // the request stays: the maid comes when the household is played again or at the cap
                bool needs = NeedsOrig(lot);
                if (needs) { try { SvfMaidSent(lot); } catch (Exception) { sSvfErrors++; } }
                return needs;
            }
            public bool NeedsOrig(Lot lot) { return false; } // receives Maid.NeedsAssignment's original header
        }

        // ---- 4. repoarrivesettle -----------------------------------------------------------------------------------
        static void SvfRepoSettle(RepomanSituation.RepoWithRegularRouting me)
        {
            if (!ShortcutOn("repoarrivesettle")) return;
            Lot lot = me.Lot;
            Household h = lot == null ? null : lot.Household;
            if (h == null || !ServiceFixCore.SettleDue(h.DelinquentFunds)) return;  // EA's own early returns: settled already
            if (!ServiceFixCore.Applies(ShortcutOn("repoarrivesettle"), ShortcutOn("repoarrivesettlehh"), SvfPlayerHh(h))) return;
            sSvfPathetic.Invoke(me, null);  // EA's settle: the debt from the funds when they cover it, else "YouSuck"; debt 0
            sSvfRepo++;
        }

        public class SvfRepoHook
        {
            public void LeaveHook()
            {
                try { SvfRepoSettle((RepomanSituation.RepoWithRegularRouting)(object)this); } catch (Exception) { sSvfErrors++; }
                LeaveOrig();
            }
            public void LeaveOrig() { } // receives RepomanSituation.RepoWithRegularRouting.SetStateToLeave's original header
        }

        // ---- 7. carpoolreset ---------------------------------------------------------------------------------------
        static bool SvfKeepTimer(MaidSituation me)
        {
            if (!ShortcutOn("carpoolreset")) return false;
            AlarmHandle h = (AlarmHandle)sSvfFinish.GetValue(me);
            if (!ServiceFixCore.KeepTimer(AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes))) return false;  // first start, or it fired
            if (IsPlayerSim(me.Worker)) return false;
            sSvfTimer++;
            return true;
        }

        public class SvfCleanHook
        {
            public void StartHook()
            {
                bool keep = false;
                try { keep = SvfKeepTimer((MaidSituation)(object)this); } catch (Exception) { sSvfErrors++; keep = false; }
                if (!keep) StartOrig();  // kept: the running finish alarm and start time stay; EA's StartCleaning goes on to Cleaning
            }
            public void StartOrig() { } // receives MaidSituation.OnStartCleaning's original header
        }

        // ---- 8. maidbonehildaquit ----------------------------------------------------------------------------------
        static void SvfQuitHandOff(Service svc, Sim w)
        {
            if (svc == null || w == null || !ShortcutOn("maidbonehildaquit")) return;
            SimDescription d = w.SimDescription;
            if (d == null || d.Service != null) return;  // EA's quit did not run (a child maid), or she has a service again
            if (IsPlayerSim(w)) return;
            svc.FireSim(w);  // EA's hand-off: preferred maid entry removed, FakeMetaAutonomy owns a service-household Sim
            sSvfQuit++;
        }

        public class SvfQuitHook
        {
            public void InitHook(MaidSituation parent)
            {
                Sim w = null;
                Service svc = null;
                try { w = parent.Worker; svc = w == null ? null : w.Service; } catch (Exception) { sSvfErrors++; w = null; svc = null; }
                InitOrig(parent);
                try { SvfQuitHandOff(svc, w); } catch (Exception) { sSvfErrors++; }
            }
            public void InitOrig(MaidSituation parent) { } // receives MaidSituation.QuitCauseOfBonehilda.Init's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string SvfSw(string name, bool hh) { return (ShortcutOn(name) ? "1" : "0") + (hh ? (ShortcutOn(name + "hh") ? "1" : "0") : ""); }

        // 'status': hooks in place (6 on a full install) and, per fix, how often it acted this session: prank lectures
        // turned into a pick-up, burglar requests dropped, maid checks held (maidactiveonlycap: maid waits that reached the
        // cap), debts settled on leaving, maid finish alarms kept, quit maids handed off.
        public static string ServiceFixCheck(string op)
        {
            if (op != "status") return "servicefix <status>";
            int hooks = EpSwapCount(typeof(SvfLectureHook)) + EpSwapCount(typeof(SvfBurglarHook)) + EpSwapCount(typeof(SvfMaidHook))
                + EpSwapCount(typeof(SvfRepoHook)) + EpSwapCount(typeof(SvfCleanHook)) + EpSwapCount(typeof(SvfQuitHook));
            string missing = (sSvfPathetic == null ? " CheckIfHouseholdIsPathetic" : "") + (sSvfFinish == null ? " MaidSituation.mTimeToFinishHandle" : "");
            return "servicefix: status hooks=" + hooks + "/6 policeprank=" + sSvfPrank + " burglarcriminal=" + sSvfBurglar
                + " maidactiveonly=" + sSvfMaid + " maidactiveonlycap=" + sSvfMaidCap + " repoarrivesettle=" + sSvfRepo + " carpoolreset=" + sSvfTimer
                + " maidbonehildaquit=" + sSvfQuit + " errors=" + sSvfErrors
                + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + SvfSw("policeprank", true) + SvfSw("burglarcriminal", true) + SvfSw("maidactiveonly", true)
                + SvfSw("repoarrivesettle", true) + SvfSw("carpoolreset", false) + SvfSw("maidbonehildaquit", false);
        }
    }
}
