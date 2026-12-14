using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Service NPC fixes (docs/2040). Eight EA defects in the police, burglar, maid, repo man, butler and firefighter
    // code; simler90's core has the same code in every place [verified, decompiled]. A fix that can act on the played
    // household has a base switch (never a household, selected or unknown-scope Sim or household) and an `...hh` switch
    // that widens it; the others act on service NPCs and their situations only. Rules: ServiceFixCore.cs,
    // tools/selftest/servicefix. No counters, nothing saved; the numbers are statics read by ServiceFixCheck.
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
    //    visit waits until the household is played again; the request stays.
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
        static readonly FieldInfo sSvfPrankFlag = typeof(PoliceSituation).GetField("mPickingUpPrankster", kInstAll);
        static readonly Type sSvfCallOverType = typeof(PoliceSituation).GetNestedType("CallOverTeens", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sSvfCallOver = sSvfCallOverType == null ? null : sSvfCallOverType.GetField("Singleton", kStaticAll);
        static readonly MethodInfo sSvfCalledOver = typeof(PoliceSituation.RoundUpTeens).GetMethod("OnCalledOver", kInstAll);
        static readonly MethodInfo sSvfPathetic = typeof(RepomanSituation.RepoWithRegularRouting).GetMethod("CheckIfHouseholdIsPathetic", kInstAll);
        static readonly FieldInfo sSvfFinish = typeof(MaidSituation).GetField("mTimeToFinishHandle", kInstAll);
        static readonly MethodInfo sSvfExtinguish = typeof(FirefighterSituation).GetMethod("SetStateExtinguishSim", kInstAll);
        static readonly MethodInfo sSvfRemoveFires = typeof(Lot).GetMethod("RemoveAllFires", kInstAll, null, Type.EmptyTypes, null);
        static int sSvfPrank, sSvfNight, sSvfBurglar, sSvfMaid, sSvfRepo, sSvfButler, sSvfTimer, sSvfQuit, sSvfFire, sSvfErrors;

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

        // ---- 5. policeprankcurfew ----------------------------------------------------------------------------------
        // B13RuHook.InitHook (Batch593Logic.cs), before EA's RoundUpTeens.Init: true = handled, EA's day branch ran here.
        static bool SvfNightPrank(PoliceSituation.RoundUpTeens me, PoliceSituation parent)
        {
            Sim rs = null;
            InteractionDefinition callOver = null;
            Callback calledOver = null;
            try
            {
                if (parent == null || !ShortcutOn("policeprankcurfew") || sSvfPrankFlag == null || sSvfCallOver == null || sSvfCalledOver == null) return false;
                bool night = SimClock.IsTimeBetweenTimes(Sim.TeenBreakCurfewHour, Sim.TeenEndCurfewHour);
                if (!night) return false;  // EA's own prankster branch
                rs = SvfPrankster(parent);
                if (rs == null) return false;
                Sim active = Sim.ActiveActor;
                bool ours = active != null && rs.Household != null && rs.Household == active.Household;
                bool teen = rs.SimDescription.Age == CASAgeGenderFlags.Teen;
                bool takes = ServiceFixCore.CurfewTakes(ours, teen, ours && teen && rs.IsSupervised());
                if (!ServiceFixCore.NightPrank(night, true, takes)) return false;
                if (!ServiceFixCore.Applies(ShortcutOn("policeprankcurfew"), ShortcutOn("policeprankcurfewhh"), IsPlayerSim(rs))) return false;
                callOver = sSvfCallOver.GetValue(null) as InteractionDefinition;
                calledOver = (Callback)Bind(typeof(Callback), me, sSvfCalledOver);
                if (callOver == null || calledOver == null) return false;
            }
            catch (Exception) { sSvfErrors++; return false; }
            try
            {
                // EA's day branch and the end of RoundUpTeens.Init
                parent.AddTeen(rs);
                sSvfPrankFlag.SetValue(parent, true);
                sSvfNight++;
                if (parent.Teens.Count == 0) parent.SetState(new PoliceSituation.Leave(parent));
                else me.ForceSituationSpecificInteraction(parent.Teens[0], parent.Worker, callOver, null, calledOver, calledOver);
            }
            catch (Exception)
            {
                sSvfErrors++;
                try { parent.SetState(new PoliceSituation.Leave(parent)); } catch (Exception) { }
            }
            return true;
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
        // Counts checks held (EA asks every assignment pass while the request waits).
        static bool SvfMaidWaits(Service svc, Lot lot)
        {
            if (lot == null || !ShortcutOn("maidactiveonly")) return false;
            Household h = lot.Household, act = Household.ActiveHousehold;
            if (!ServiceFixCore.MaidWaits(svc.IsServiceRequested(lot), lot.MoveInScenario != null, h != null && h == act)) return false;
            if (!ServiceFixCore.Applies(ShortcutOn("maidactiveonly"), ShortcutOn("maidactiveonlyhh"), SvfPlayerHh(h))) return false;
            sSvfMaid++;
            return true;
        }

        public class SvfMaidHook
        {
            public bool NeedsHook(Lot lot)
            {
                bool wait = false;
                try { wait = SvfMaidWaits((Service)(object)this, lot); } catch (Exception) { sSvfErrors++; wait = false; }
                if (wait) return false;  // the request stays: the maid comes when the household is played again
                return NeedsOrig(lot);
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

        // ---- 6. butlerweeklyactive ---------------------------------------------------------------------------------
        static bool SvfButlerQuiet(ButlerSituation me)
        {
            if (!ShortcutOn("butlerweeklyactive")) return false;
            Lot lot = me.Lot;
            return !ServiceFixCore.ButlerNotice(true, SvfPlayerHh(lot == null ? null : lot.Household));
        }

        public class SvfButlerHook
        {
            public bool ChargeHook()
            {
                ButlerSituation me = (ButlerSituation)(object)this;
                bool quiet = false;
                try { quiet = SvfButlerQuiet(me); } catch (Exception) { sSvfErrors++; quiet = false; }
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
                    sSvfButler++;
                }
                return true;
            }
            public bool ChargeOrig() { return false; } // receives ButlerSituation.ChargeForServiceWhileActive's original header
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

        // ---- 9. firefightercharge1 ---------------------------------------------------------------------------------
        static bool SvfFireOn(ServiceSituation me) { return ShortcutOn("firefightercharge1") && !IsPlayerSim(me.Worker); }

        // Derives from FirefighterSituation's base class only so that base.ChargeForService is EA's ServiceSituation charge
        // called directly, as FirefighterSituation's body calls it. Abstract, never instantiated.
        public abstract class SvfFireHook : LimitedAutonomyServiceSituation
        {
            public void ChargeHook(Callback callbackOnCompletion)
            {
                bool fix = false;
                try { fix = SvfFireOn(this); } catch (Exception) { sSvfErrors++; fix = false; }
                if (!fix) { ChargeOrig(callbackOnCompletion); return; }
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
                if (!ServiceFixCore.FireTail(true, handed)) { sSvfFire++; return; }
                if (callbackOnCompletion != null) callbackOnCompletion(Worker, 0f);
            }
            public void ChargeOrig(Callback callbackOnCompletion) { } // receives FirefighterSituation.ChargeForService's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string SvfSw(string name, bool hh) { return (ShortcutOn(name) ? "1" : "0") + (hh ? (ShortcutOn(name + "hh") ? "1" : "0") : ""); }

        // 'status': hooks in place (9 on a full install: the 8 swaps of ApplyServiceFix and B13RuHook, which runs
        // policeprankcurfew) and, per fix, how often it acted this session: prank lectures turned into a pick-up, night
        // pranksters picked up, burglar requests dropped, maid checks held, debts settled on leaving, butler notices
        // left out, maid finish alarms kept, quit maids handed off, firefighter callbacks not run twice.
        public static string ServiceFixCheck(string op)
        {
            if (op != "status") return "servicefix <status>";
            int hooks = EpSwapCount(typeof(SvfLectureHook)) + EpSwapCount(typeof(B13RuHook)) + EpSwapCount(typeof(SvfBurglarHook)) + EpSwapCount(typeof(SvfMaidHook))
                + EpSwapCount(typeof(SvfRepoHook)) + EpSwapCount(typeof(SvfButlerHook)) + EpSwapCount(typeof(SvfCleanHook)) + EpSwapCount(typeof(SvfQuitHook))
                + EpSwapCount(typeof(SvfFireHook));
            string missing = (sSvfPrankFlag == null ? " PoliceSituation.mPickingUpPrankster" : "") + (sSvfCallOver == null ? " CallOverTeens.Singleton" : "")
                + (sSvfCalledOver == null ? " RoundUpTeens.OnCalledOver" : "") + (sSvfPathetic == null ? " CheckIfHouseholdIsPathetic" : "")
                + (sSvfFinish == null ? " MaidSituation.mTimeToFinishHandle" : "") + (sSvfExtinguish == null ? " SetStateExtinguishSim" : "")
                + (sSvfRemoveFires == null ? " Lot.RemoveAllFires" : "");
            return "servicefix: status hooks=" + hooks + "/9 policeprank=" + sSvfPrank + " policeprankcurfew=" + sSvfNight + " burglarcriminal=" + sSvfBurglar
                + " maidactiveonly=" + sSvfMaid + " repoarrivesettle=" + sSvfRepo + " butlerweeklyactive=" + sSvfButler + " carpoolreset=" + sSvfTimer
                + " maidbonehildaquit=" + sSvfQuit + " firefightercharge1=" + sSvfFire + " errors=" + sSvfErrors
                + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + SvfSw("policeprank", true) + SvfSw("policeprankcurfew", true) + SvfSw("burglarcriminal", true) + SvfSw("maidactiveonly", true)
                + SvfSw("repoarrivesettle", true) + SvfSw("butlerweeklyactive", false) + SvfSw("carpoolreset", false) + SvfSw("maidbonehildaquit", false)
                + SvfSw("firefightercharge1", false);
        }
    }
}
