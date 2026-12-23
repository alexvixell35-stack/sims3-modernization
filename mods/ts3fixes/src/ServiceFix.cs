using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Service NPC fixes (docs/2040). Eight EA defects in the police, burglar, maid, repo man, butler and firefighter
    // code; simler90's core has the same code in every place [verified, decompiled]. A fix that can act on the played
    // household has a base switch (never a household, selected or unknown-scope Sim or household) and an `...hh` switch
    // that widens it; the others act on service NPCs and their situations only. Rules: ServiceFixCore.cs,
    // tools/selftest/servicefix. Nothing saved.
    // Counters (block 23000-23039, PatchCounters slots; ServiceFixCheck "status" and "result" read them): per fix would (the
    // case was seen and EA's code ran because the runtime switch, or the hh switch for a household case, was off), fixed
    // (npc / hh split where the fix has an hh switch) and errors:
    //   policeprank 23000 would, 23001 fixed, 23002 fixed hh, 23003 errors; policeprankcurfew 23004-23007 (same order);
    //   burglarcriminal 23008-23011; maidactiveonly 23012-23015; repoarrivesettle 23016-23019;
    //   butlerweeklyactive 23020 would, 23021 fixed, 23022 errors; carpoolreset 23023-23025; maidbonehildaquit 23026-23028;
    //   firefightercharge1 23029-23031; 23032-23039 spare.
    // The would detection is the on path's own read-only test (field reads, one household loop on a request that EA already
    // accepted), so it runs with the switch off at the same cost.
    //
    // 1. policeprank: a prank on the active household's home (egg throwing, flaming bag, stink bomb) calls the police to
    //    a lot that household owns, so PoliceSituation takes EA's prank-call path: DontPlayWithThePhone lectures the
    //    prankster (or, when the prankster left the lot, the nearest household adult) and charges the victim household
    //    the police fee (or steals an object). For a prank request the officer takes EA's prankster path instead:
    //    RoundUpTeens, which picks the prankster up and drives them home (no charge on that path).
    // 5. policeprankcurfew: RoundUpTeens takes the prankster only outside curfew hours; at curfew hours it rounds up
    //    unsupervised teens of the active household and the prankster goes free. For a prank request whose requester
    //    the curfew loop would not take, EA's day branch runs (B13RuHook in Batch593Logic.cs calls SvfNightPrank).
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
    // 6. butlerweeklyactive: ButlerSituation.ChargeForServiceWhileActive shows the weekly payment notice for any
    //    household. EA's body runs with the notice left out for a household that is not the player's.
    // 7. carpoolreset: ServiceSituation.RouteToLot.OnRouteSucceeded moves every worker of the service on the lot to the
    //    next state, so a second maid's arrival starts the first maid's StartCleaning again, and OnStartCleaning
    //    overwrites mTimeToFinishHandle with a new alarm, the old one still live. A finish alarm that still runs is kept.
    // 8. maidbonehildaquit: QuitCauseOfBonehilda ends the maid with Service.EndService, which drops her from the pool
    //    without EA's FireSim hand-off (preferred maid entry, FakeMetaAutonomy ownership). After EA's Init the hook
    //    calls EA's FireSim for her.
    // 9. firefightercharge1: FirefighterSituation.ChargeForService hands the callback to the base charge on a false
    //    alarm, then runs it again itself. EA's body runs with its last line skipped when the base charge had it.
    public static partial class Fixes
    {
        static int sSvfErrors;  // of v0.3.6, used only by the kept released bodies
        static readonly FieldInfo sSvfPrankFlag = typeof(PoliceSituation).GetField("mPickingUpPrankster", kInstAll);
        static readonly Type sSvfCallOverType = typeof(PoliceSituation).GetNestedType("CallOverTeens", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sSvfCallOver = sSvfCallOverType == null ? null : sSvfCallOverType.GetField("Singleton", kStaticAll);
        static readonly MethodInfo sSvfCalledOver = typeof(PoliceSituation.RoundUpTeens).GetMethod("OnCalledOver", kInstAll);
        static readonly MethodInfo sSvfPathetic = typeof(RepomanSituation.RepoWithRegularRouting).GetMethod("CheckIfHouseholdIsPathetic", kInstAll);
        static readonly FieldInfo sSvfFinish = typeof(MaidSituation).GetField("mTimeToFinishHandle", kInstAll);
        static readonly MethodInfo sSvfExtinguish = typeof(FirefighterSituation).GetMethod("SetStateExtinguishSim", kInstAll);
        static readonly MethodInfo sSvfRemoveFires = typeof(Lot).GetMethod("RemoveAllFires", kInstAll, null, Type.EmptyTypes, null);
        // base slot per fix: +0 would, +1 fixed, +2 fixed hh (hh fixes only), +3 errors; the three others: +0 would, +1 fixed, +2 errors
        const int kSvfPrank = 23000, kSvfNight = 23004, kSvfBurglar = 23008, kSvfMaid = 23012, kSvfRepo = 23016;
        static int sSvfMaidCap;  // maid waits that reached kMaidActiveOnlyCapHours, this session
        const int kSvfButler = 23020, kSvfTimer = 23023, kSvfQuit = 23026, kSvfFire = 23029;

        // Counts a case: would when the fix is off for it (Applies false), else fixed (npc / hh). True = the fix acts.
        static bool SvfCount(int at, bool on, bool hhOn, bool player)
        {
            int[] c = PatchCounters();
            if (!ServiceFixCore.Applies(on, hhOn, player)) { c[at]++; return false; }
            c[at + (player ? 2 : 1)]++;
            return true;
        }
        static void SvfErr(int errAt) { PatchCounters()[errAt]++; }

        static void ApplyServiceFix()
        {
            if (sSvfPrankFlag == null || sSvfCallOver == null || sSvfCalledOver == null)
                AppliedLog().Add("policeprankcurfew: not found: PoliceSituation.mPickingUpPrankster / CallOverTeens.Singleton / RoundUpTeens.OnCalledOver (off)");
            Patch(typeof(PoliceSituation.LectureSim), "Init", new Type[] { typeof(PoliceSituation) }, typeof(SvfLectureHook), "InitHook", "InitOrig");
            Patch(typeof(Maid), "NeedsAssignment", new Type[] { typeof(Lot) }, typeof(SvfMaidHook), "NeedsHook", "NeedsOrig");
            Patch(typeof(ButlerSituation), "ChargeForServiceWhileActive", Type.EmptyTypes, typeof(SvfButlerHook), "ChargeHook", "ChargeOrig");
            Patch(typeof(MaidSituation.QuitCauseOfBonehilda), "Init", new Type[] { typeof(MaidSituation) }, typeof(SvfQuitHook), "InitHook", "InitOrig");
            Type burglar = typeof(Service).Assembly.GetType("Sims3.Gameplay.Services.Burglar");  // internal class
            if (burglar != null) Patch(burglar, "NeedsAssignment", new Type[] { typeof(Lot) }, typeof(SvfBurglarHook), "NeedsHook", "NeedsOrig");
            else AppliedLog().Add("burglarcriminal: not found: Sims3.Gameplay.Services.Burglar");
            if (sSvfPathetic != null) Patch(typeof(RepomanSituation.RepoWithRegularRouting), "SetStateToLeave", Type.EmptyTypes, typeof(SvfRepoHook), "LeaveHook", "LeaveOrig");
            else AppliedLog().Add("repoarrivesettle: not found: RepoWithRegularRouting.CheckIfHouseholdIsPathetic");
            if (sSvfFinish != null) Patch(typeof(MaidSituation), "OnStartCleaning", Type.EmptyTypes, typeof(SvfCleanHook), "StartHook", "StartOrig");
            else AppliedLog().Add("carpoolreset: not found: MaidSituation.mTimeToFinishHandle");
            if (sSvfExtinguish != null && sSvfRemoveFires != null) Patch(typeof(FirefighterSituation), "ChargeForService", new Type[] { typeof(Callback) }, typeof(SvfFireHook), "ChargeHook", "ChargeOrig");
            else AppliedLog().Add("firefightercharge1: not found: FirefighterSituation.SetStateExtinguishSim / Lot.RemoveAllFires");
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
            if (!(me is PoliceSituation.DontPlayWithThePhone) || parent == null) return false;
            Sim rs = SvfPrankster(parent);
            if (rs == null) return false;
            return SvfCount(kSvfPrank, ShortcutOn("policeprank"), ShortcutOn("policeprankhh"), false);
        }

        public class SvfLectureHook
        {
            public void InitHook(PoliceSituation parent)
            {
                bool prank = false;
                try { prank = SvfPrankLecture((PoliceSituation.LectureSim)(object)this, parent); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { SvfErr(kSvfPrank + 3); prank = false; }
                if (prank) parent.SetState(new PoliceSituation.RoundUpTeens(parent));  // EA's prankster path (RouteDone's other branch)
                else InitOrig(parent);
            }

            // InitHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void InitHook_v036(PoliceSituation parent)
            {
                bool prank = false;
                try { prank = SvfPrankLecture((PoliceSituation.LectureSim)(object)this, parent); } catch (Exception) { sSvfErrors++; prank = false; }
                if (prank) parent.SetState(new PoliceSituation.RoundUpTeens(parent));  // EA's prankster path (RouteDone's other branch)
                else InitOrig(parent);
            }
            public void InitOrig(PoliceSituation parent) { } // receives PoliceSituation.LectureSim.Init's original header
        }

        // ---- 5. policeprankcurfew ----------------------------------------------------------------------------------
        // B13RuHook.InitHook (Batch593Logic.cs), before EA's RoundUpTeens.Init: true = handled, EA's day branch ran here.
        static bool SvfNightPrank(PoliceSituation.RoundUpTeens me, PoliceSituation parent)
        {
            Sim rs = null;
            InteractionDefinition callOver = null;
            Callback calledOver = null;
            try
            {
                if (parent == null || sSvfPrankFlag == null || sSvfCallOver == null || sSvfCalledOver == null) return false;
                bool night = SimClock.IsTimeBetweenTimes(Sim.TeenBreakCurfewHour, Sim.TeenEndCurfewHour);
                if (!night) return false;  // EA's own prankster branch
                rs = SvfPrankster(parent);
                if (rs == null) return false;
                Sim active = Sim.ActiveActor;
                bool ours = active != null && rs.Household != null && rs.Household == active.Household;
                bool teen = rs.SimDescription.Age == CASAgeGenderFlags.Teen;
                bool takes = ServiceFixCore.CurfewTakes(ours, teen, ours && teen && rs.IsSupervised());
                if (!ServiceFixCore.NightPrank(night, true, takes)) return false;
                if (!SvfCount(kSvfNight, ShortcutOn("policeprankcurfew"), ShortcutOn("policeprankcurfewhh"), IsPlayerSim(rs))) return false;
                callOver = sSvfCallOver.GetValue(null) as InteractionDefinition;
                calledOver = (Callback)Bind(typeof(Callback), me, sSvfCalledOver);
                if (callOver == null || calledOver == null) return false;
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception) { SvfErr(kSvfNight + 3); return false; }
            try
            {
                // EA's day branch and the end of RoundUpTeens.Init
                parent.AddTeen(rs);
                sSvfPrankFlag.SetValue(parent, true);
                if (parent.Teens.Count == 0) parent.SetState(new PoliceSituation.Leave(parent));
                else me.ForceSituationSpecificInteraction(parent.Teens[0], parent.Worker, callOver, null, calledOver, calledOver);
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception)
            {
                SvfErr(kSvfNight + 3);
                try { parent.SetState(new PoliceSituation.Leave(parent)); } catch (Exception) { }
            }
            return true;
        }

        // ---- 2. burglarcriminal ------------------------------------------------------------------------------------
        static bool SvfCriminal(Lot lot)
        {
            if (lot == null) return false;
            Household h = lot.EffectiveHousehold;
            if (h == null) return false;
            bool criminal = false;
            foreach (Sim sim in h.Sims)
            {
                if (sim.Occupation is Criminal) { criminal = true; break; }  // EA's household test (Burglar.CanSimBeAssignedToLot)
            }
            if (!criminal) return false;
            return SvfCount(kSvfBurglar, ShortcutOn("burglarcriminal"), ShortcutOn("burglarcriminalhh"), SvfPlayerHh(h));
        }

        public class SvfBurglarHook
        {
            public bool NeedsHook(Lot lot)
            {
                if (!NeedsOrig(lot)) return false;
                bool block = false;
                try { block = SvfCriminal(lot); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { SvfErr(kSvfBurglar + 3); block = false; }
                if (!block) return true;
                try { ((Service)(object)this).ClearServiceForLot(lot); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { SvfErr(kSvfBurglar + 3); }  // EA's own request clear
                return false;
            }

            // NeedsHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool NeedsHook_v036(Lot lot)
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
        // 0 = not the case (or EA decides), 1 = the case with the switch off, 2 = hold (the fix acts). Not counted here: fixed
        // counts checks held (EA asks every assignment pass while the request waits), would counts only a pass where EA then sends her.
        // The wait per lot (LotId -> Sim tick of
        // its first held check, or ServiceFixCore.MaidReleased) lives only in this session, never in the save; a lot that
        // no longer waits (played again, request gone, move-in, out of scope, switch off) drops it. At the cap
        // (kMaidActiveOnlyCapHours of Sim time) EA's method decides until it sends the maid (sSvfMaidCap counts the waits
        // that reached it). An entry left from before a load only brings the cap sooner, or restarts when the clock is
        // behind it [guess: whether these statics outlive a load is not checked].
        static readonly Dictionary<ulong, long> sSvfMaidSince = new Dictionary<ulong, long>();

        static bool SvfMaidWaits(Service svc, Lot lot) { return SvfMaidWait(svc, lot) == 2; }  // the call shape NeedsHook_v036 was released with

        static int SvfMaidWait(Service svc, Lot lot)
        {
            if (lot == null) return 0;
            bool on = ShortcutOn("maidactiveonly");
            if (!on && sSvfMaidSince.Count > 0) sSvfMaidSince.Clear();
            Household h = lot.Household, act = Household.ActiveHousehold;
            // The active household's home and unknown scope never reach the wait, also with maidactiveonlyhh on: EA's method,
            // as vanilla (decision 2026-12-14).
            if (!ServiceFixCore.MaidWaits(svc.IsServiceRequested(lot), lot.MoveInScenario != null, h != null && h == act)
                || !ServiceFixCore.MaidApplies(true, SvfPlayerHh(h)))
            {
                if (sSvfMaidSince.Count > 0) sSvfMaidSince.Remove(lot.LotId);
                return 0;
            }
            if (!on) return 1;
            ulong id = lot.LotId;
            long since, now = SimClock.CurrentTicks;
            bool known = sSvfMaidSince.TryGetValue(id, out since);
            long cap = SimClock.ConvertToTicks(ServiceFixCore.MaidCapHours(Instantiator.kMaidActiveOnlyCapHours), TimeUnit.Hours);
            switch (ServiceFixCore.MaidStep(known, since, now, cap))
            {
                case ServiceFixCore.MaidStart: sSvfMaidSince[id] = now; break;
                case ServiceFixCore.MaidHold: break;
                case ServiceFixCore.MaidCapped: sSvfMaidSince[id] = ServiceFixCore.MaidReleased; sSvfMaidCap++; return 0;
                default: return 0;  // MaidEa: the cap was reached, EA decides
            }
            PatchCounters()[kSvfMaid + 1]++;
            return 2;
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
                int wait = 0;
                try { wait = SvfMaidWait((Service)(object)this, lot); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { SvfErr(kSvfMaid + 3); wait = 0; }
                if (wait == 2) return false;  // the request stays: the maid comes when the household is played again or at the cap
                bool r = NeedsOrig(lot);
                if (r && wait == 1) PatchCounters()[kSvfMaid]++;  // would: EA sends the maid to a home not being played
                if (r) { try { SvfMaidSent(lot); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { SvfErr(kSvfMaid + 3); } }
                return r;
            }

            // NeedsHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool NeedsHook_v036(Lot lot)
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
            Lot lot = me.Lot;
            Household h = lot == null ? null : lot.Household;
            if (h == null || !ServiceFixCore.SettleDue(h.DelinquentFunds)) return;  // EA's own early returns: settled already
            if (!SvfCount(kSvfRepo, ShortcutOn("repoarrivesettle"), ShortcutOn("repoarrivesettlehh"), SvfPlayerHh(h))) return;
            sSvfPathetic.Invoke(me, null);  // EA's settle: the debt from the funds when they cover it, else "YouSuck"; debt 0
        }

        public class SvfRepoHook
        {
            public void LeaveHook()
            {
                try { SvfRepoSettle((RepomanSituation.RepoWithRegularRouting)(object)this); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { SvfErr(kSvfRepo + 3); }
                LeaveOrig();
            }

            // LeaveHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void LeaveHook_v036()
            {
                try { SvfRepoSettle((RepomanSituation.RepoWithRegularRouting)(object)this); } catch (Exception) { sSvfErrors++; }
                LeaveOrig();
            }
            public void LeaveOrig() { } // receives RepomanSituation.RepoWithRegularRouting.SetStateToLeave's original header
        }

        // ---- 6. butlerweeklyactive ---------------------------------------------------------------------------------
        static bool SvfButlerQuiet(ButlerSituation me)
        {
            Lot lot = me.Lot;
            if (ServiceFixCore.ButlerNotice(true, SvfPlayerHh(lot == null ? null : lot.Household))) return false;  // the player's: EA's notice
            if (ShortcutOn("butlerweeklyactive")) return true;
            if (me.CostTotal() > 0) PatchCounters()[kSvfButler]++;  // would: EA shows the weekly notice for a household not played
            return false;
        }

        public class SvfButlerHook
        {
            public bool ChargeHook()
            {
                ButlerSituation me = (ButlerSituation)(object)this;
                bool quiet = false;
                try { quiet = SvfButlerQuiet(me); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { SvfErr(kSvfButler + 2); quiet = false; }
                if (!quiet) return ChargeOrig();
                // EA's ButlerSituation.ChargeForServiceWhileActive without the WeeklyPayment:Butler notice
                int num = me.CostTotal();
                if (num > 0)
                {
                    if (me.Lot.Household.FamilyFunds < num)
                    {
                        me.SetToFire(me.Worker, me.Worker);
                        return false;
                    }
                    me.Lot.Household.ModifyFamilyFunds(-num);
                    PatchCounters()[kSvfButler + 1]++;
                }
                return true;
            }
            public bool ChargeOrig() { return false; } // receives ButlerSituation.ChargeForServiceWhileActive's original header
        }

        // ---- 7. carpoolreset ---------------------------------------------------------------------------------------
        static bool SvfKeepTimer(MaidSituation me)
        {
            AlarmHandle h = (AlarmHandle)sSvfFinish.GetValue(me);
            if (!ServiceFixCore.KeepTimer(AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes))) return false;  // first start, or it fired
            int[] c = PatchCounters();
            if (!ShortcutOn("carpoolreset")) { c[kSvfTimer]++; return false; }  // would: EA arms a second finish alarm, the old one live
            c[kSvfTimer + 1]++;
            return true;
        }

        public class SvfCleanHook
        {
            public void StartHook()
            {
                bool keep = false;
                try { keep = SvfKeepTimer((MaidSituation)(object)this); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { SvfErr(kSvfTimer + 2); keep = false; }
                if (!keep) StartOrig();  // kept: the running finish alarm and start time stay; EA's StartCleaning goes on to Cleaning
            }

            // StartHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void StartHook_v036()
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
            if (svc == null || w == null) return;
            SimDescription d = w.SimDescription;
            if (d == null || d.Service != null) return;  // EA's quit did not run (a child maid), or she has a service again
            if (IsPlayerSim(w)) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("maidbonehildaquit")) { c[kSvfQuit]++; return; }  // would: she left the pool without EA's hand-off
            svc.FireSim(w);  // EA's hand-off: preferred maid entry removed, FakeMetaAutonomy owns a service-household Sim
            c[kSvfQuit + 1]++;
        }

        public class SvfQuitHook
        {
            public void InitHook(MaidSituation parent)
            {
                Sim w = null;
                Service svc = null;
                try { w = parent.Worker; svc = w == null ? null : w.Service; } catch (Exception) { SvfErr(kSvfQuit + 2); w = null; svc = null; }
                InitOrig(parent);
                try { SvfQuitHandOff(svc, w); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { SvfErr(kSvfQuit + 2); }
            }

            // InitHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void InitHook_v036(MaidSituation parent)
            {
                Sim w = null;
                Service svc = null;
                try { w = parent.Worker; svc = w == null ? null : w.Service; } catch (Exception) { sSvfErrors++; w = null; svc = null; }
                InitOrig(parent);
                try { SvfQuitHandOff(svc, w); } catch (Exception) { sSvfErrors++; }
            }
            public void InitOrig(MaidSituation parent) { } // receives MaidSituation.QuitCauseOfBonehilda.Init's original header
        }

        // ---- 9. firefightercharge1 ---------------------------------------------------------------------------------
        static bool SvfFireOn(ServiceSituation me) { return ShortcutOn("firefightercharge1") && !IsPlayerSim(me.Worker); }

        // Switch off (would): EA's body will hand the callback to the base charge and then run it again. Read-only: the
        // same tests as EA's body, before it runs (the last firefighter on a false alarm, a callback given).
        static void SvfFireWould(FirefighterSituation me, Callback cb)
        {
            Firefighter.FirefighterInformation v = null;
            if (cb == null || IsPlayerSim(me.Worker) || Firefighter.sFirefighterDictionary == null
                || !Firefighter.sFirefighterDictionary.TryGetValue(me.Lot.LotId, out v) || v == null) return;
            if (!v.KnownUnreachableFiresLeftOnLot && FirefighterSituation.DoesFireExistOnLot(me.Lot)) return;
            if (v.ValidFirefighterRequest || v.FirefightersActiveOnLot.Count != 1 || !v.FirefightersActiveOnLot.Contains(me.Worker)) return;
            PatchCounters()[kSvfFire]++;
        }

        // Derives from FirefighterSituation's base class only so that base.ChargeForService is EA's ServiceSituation charge
        // called directly, as FirefighterSituation's body calls it. Abstract, never instantiated.
        public abstract class SvfFireHook : LimitedAutonomyServiceSituation
        {
            public void ChargeHook(Callback callbackOnCompletion)
            {
                bool fix = false;
                try { fix = SvfFireOn(this); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { SvfErr(kSvfFire + 2); fix = false; }
                if (!fix)
                {
                    try { if (!ShortcutOn("firefightercharge1")) SvfFireWould((FirefighterSituation)(object)this, callbackOnCompletion); }
                    catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { SvfErr(kSvfFire + 2); }
                    ChargeOrig(callbackOnCompletion);
                    return;
                }
                // EA's FirefighterSituation.ChargeForService; its last line is skipped when the base charge had the callback
                bool handed = false;
                Firefighter.FirefighterInformation value = null;
                if (Firefighter.sFirefighterDictionary.TryGetValue(Lot.LotId, out value))
                {
                    if (!value.KnownUnreachableFiresLeftOnLot && FirefighterSituation.DoesFireExistOnLot(Lot))
                    {
                        sSvfExtinguish.Invoke(this, new object[] { null });  // SetStateExtinguishSim(null)
                        value.ValidFirefighterRequest = true;
                        return;
                    }
                    if (value.FirefightersActiveOnLot.Remove(Worker) && value.FirefightersActiveOnLot.Count == 0)
                    {
                        if (!value.ValidFirefighterRequest)
                        {
                            base.ChargeForService(callbackOnCompletion);
                            handed = true;
                        }
                        value.HasBeenRequestedOnce = false;
                        if (value.KnownUnreachableFiresLeftOnLot)
                        {
                            sSvfRemoveFires.Invoke(Lot, null);  // Lot.RemoveAllFires (internal)
                            value.KnownUnreachableFiresLeftOnLot = false;
                        }
                    }
                }
                if (!ServiceFixCore.FireTail(true, handed)) { PatchCounters()[kSvfFire + 1]++; return; }
                if (callbackOnCompletion != null) callbackOnCompletion(Worker, 0f);
            }
            public void ChargeOrig(Callback callbackOnCompletion) { } // receives FirefighterSituation.ChargeForService's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string SvfSw(string name, bool hh) { return (ShortcutOn(name) ? "1" : "0") + (hh ? (ShortcutOn(name + "hh") ? "1" : "0") : ""); }

        // 'status': hooks in place (9 on a full install: the 8 swaps of ApplyServiceFix and B13RuHook, which runs
        // policeprankcurfew) and, per fix, how often it acted this session (fixed npc + hh): prank lectures turned into a
        // pick-up, night pranksters picked up, burglar requests dropped, maid checks held, debts settled on leaving, butler
        // notices left out, maid finish alarms kept, quit maids handed off, firefighter callbacks not run twice.
        // 'result <sw>' (or 'result' for all nine): one line per fix "<sw> result (switch on|off): would <slot>=<n>, fixed
        // <slot>=<n>[, fixed hh <slot>=<n>], errors <slot>=<n>", also to ts3native.log (DiagLine) for the queue's logRequire.
        static readonly string[] sSvfNames = { "policeprank", "policeprankcurfew", "burglarcriminal", "maidactiveonly", "repoarrivesettle",
            "butlerweeklyactive", "carpoolreset", "maidbonehildaquit", "firefightercharge1" };
        static readonly int[] sSvfBase = { kSvfPrank, kSvfNight, kSvfBurglar, kSvfMaid, kSvfRepo, kSvfButler, kSvfTimer, kSvfQuit, kSvfFire };

        static string SvfResult(int k)
        {
            int[] c = PatchCounters();
            int b = sSvfBase[k];
            bool hh = k < 5;
            int err = b + (hh ? 3 : 2);
            string line = sSvfNames[k] + " result (switch " + (ShortcutOn(sSvfNames[k]) ? "on" : "off") + "): would " + b + "=" + c[b]
                + ", fixed " + (b + 1) + "=" + c[b + 1] + (hh ? ", fixed hh " + (b + 2) + "=" + c[b + 2] : "") + ", errors " + err + "=" + c[err];
            DiagLine(line);
            return line;
        }

        static int SvfFixed(int k) { int[] c = PatchCounters(); int b = sSvfBase[k]; return c[b + 1] + (k < 5 ? c[b + 2] : 0); }

        public static string ServiceFixCheck(string op)
        {
            if (op != null && op.StartsWith("result"))
            {
                string sw = op.Length > 7 ? op.Substring(7).Trim() : "";
                string all = "";
                for (int k = 0; k < sSvfNames.Length; k++)
                {
                    if (sw.Length == 0) all += (all.Length == 0 ? "" : " | ") + SvfResult(k);
                    else if (sSvfNames[k] == sw) return SvfResult(k);
                }
                return sw.Length == 0 ? all : "servicefix: result: unknown switch " + sw;
            }
            if (op != "status") return "servicefix <status|result [switch]>";
            int[] cc = PatchCounters();
            int errors = 0;
            for (int k = 0; k < sSvfBase.Length; k++) errors += cc[sSvfBase[k] + (k < 5 ? 3 : 2)];
            int hooks = EpSwapCount(typeof(SvfLectureHook)) + EpSwapCount(typeof(B13RuHook)) + EpSwapCount(typeof(SvfBurglarHook)) + EpSwapCount(typeof(SvfMaidHook))
                + EpSwapCount(typeof(SvfRepoHook)) + EpSwapCount(typeof(SvfButlerHook)) + EpSwapCount(typeof(SvfCleanHook)) + EpSwapCount(typeof(SvfQuitHook))
                + EpSwapCount(typeof(SvfFireHook));
            string missing = (sSvfPrankFlag == null ? " PoliceSituation.mPickingUpPrankster" : "") + (sSvfCallOver == null ? " CallOverTeens.Singleton" : "")
                + (sSvfCalledOver == null ? " RoundUpTeens.OnCalledOver" : "") + (sSvfPathetic == null ? " CheckIfHouseholdIsPathetic" : "")
                + (sSvfFinish == null ? " MaidSituation.mTimeToFinishHandle" : "") + (sSvfExtinguish == null ? " SetStateExtinguishSim" : "")
                + (sSvfRemoveFires == null ? " Lot.RemoveAllFires" : "");
            return "servicefix: status hooks=" + hooks + "/9 policeprank=" + SvfFixed(0) + " policeprankcurfew=" + SvfFixed(1) + " burglarcriminal=" + SvfFixed(2)
                + " maidactiveonly=" + SvfFixed(3) + " maidactiveonlycap=" + sSvfMaidCap + " repoarrivesettle=" + SvfFixed(4) + " butlerweeklyactive=" + SvfFixed(5) + " carpoolreset=" + SvfFixed(6)
                + " maidbonehildaquit=" + SvfFixed(7) + " firefightercharge1=" + SvfFixed(8) + " errors=" + errors
                + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + SvfSw("policeprank", true) + SvfSw("policeprankcurfew", true) + SvfSw("burglarcriminal", true) + SvfSw("maidactiveonly", true)
                + SvfSw("repoarrivesettle", true) + SvfSw("butlerweeklyactive", false) + SvfSw("carpoolreset", false) + SvfSw("maidbonehildaquit", false)
                + SvfSw("firefightercharge1", false);
        }
    }
}
