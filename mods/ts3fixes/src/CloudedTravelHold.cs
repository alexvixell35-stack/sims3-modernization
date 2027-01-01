// node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedTravelHold.cs --check "node tools/selftest/travelhold/run.ts"
// mutant: ["the switch is not read", "sThIn && Instantiator.kCloudedTravelHold", "sThIn"]
// mutant: ["a trip leaves with a lot out", "if (!held)", "if (false)"]
// mutant: ["a refusal for another reason counts as ok", "== kThDry;", "!= 11;"]
// mutant: ["a throwing attempt ends the hold", "ThLog(\"attempt threw \" + x.GetType().Name + \": \" + x.Message); return false;", "throw;"]
// mutant: ["a hold that threw stops the trip", "x.Message); return true; }", "x.Message); return false; }"]
// mutant: ["edit town leaves with a lot out", "{ ThEditStays(); return; }", "{ ThEditStays(); }"]
// mutant: ["edit town stays without its exit button", "m.Invoke(puck, new object[] { false });", ""]
// mutant: ["edit town stays without its height map", "if (h != null) h.SetValue(null, true);", ""]
// mutant: ["a cancelled trip leaves re-clouding frozen", "if (!go && !SbBusy()) SaveThaw();", ""]
// mutant: ["a refused town move goes on", "if (!cancel || saved)", "if (true)"]
// mutant: ["attempts of one hold count as separate saves", "sCarryRedo = true;", ""]
// mutant: ["the dry run can commit", "return kThDry;", "return 0;"]
// mutant: ["the trip home goes with a lot out", "            if (!go) return;", ""]
// mutant: ["a refused trip home can never be asked for again", "TravelUtil.PlayerMadeTravelRequest = false;", ""]
// mutant: ["the flag stays after a refused trip home", "finally { sThHomeHolding = false; if (!go) ThHomeOff(); }", "finally { }"]
// mutant: ["a throw on the way home drops the trip", "ThSay(\"The lots could not be checked", "return; ThSay(\"The lots could not be checked"]
// mutant: ["a quit during the hold leaves the request set", "if (sThBusy || sThHomeHolding) TravelUtil.PlayerMadeTravelRequest = false; ", ""]
// mutant: ["the trip home hold is not marked", "sThHomeHolding = true;", ""]
// mutant: ["a stuck hold keeps the long save wait", "if (step == CloudedTravelHoldCore.kGo) CloudedCore.TripWait = false;", "CloudedCore.TripWait = false;"]
// mutant: ["a pending drop is not progress", "if (RcDropPending(id) && !RcDropStuck(id)) stamp = CbNowUs();", ""]
// mutant: ["a thrown edit town keeps the short wait", "{ CloudedCore.TripWait = false; if (!SbBusy()) SaveThaw(); }", "{ if (!SbBusy()) SaveThaw(); }"]
// mutant: ["the hold waits the long save wait", "CloudedCore.TripSign = ThTripSign; CloudedCore.TripStart();   // short page-in wait", ""]
// mutant: ["a lot without scripts does not hold the trip", "SgOutCount() != 0 || sSgNoScript.Count > 0 || ", "SgOutCount() != 0 || "]
// mutant: ["a lot without scripts is not counted as left", " + sSgNoScript.Count + ", " + "]
// mutant: ["a trip refused by EA is silent", "\"refused \" + BoardRefusal(sims, world)", "\"refused\""]
// mutant: ["a throw in the boarding check is swallowed", "ThLog(\"board threw \" + x.GetType().Name + \": \" + x.Message); throw; }", "ThLog(\"board threw \" + x.GetType().Name + \": \" + x.Message); }"]
// mutant: ["a trip home after a household switch is dropped silently", "if (traveler && !ThReselectTwice(GameStates.TravelHousehold))", "if (false)"]
// mutant: ["no second reselect on the way home", "no save run to yield\n            return ThReselect(h);", "no save run to yield\n            return false;"]
// mutant: ["a thrown trip home gets no second try", "tried again\");\n                }\n                ThHomeGoOnce(traveler);", "tried again\");\n                }"]
// mutant: ["a second trip home starts into a changing world", "if (GameStates.IsTravelling ||", "if ("]
// mutant: ["a caller that cannot wait gets no loss warning", "SgTripLoss();   // warns as ThHold does", ""]
using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // docs/handoff/travel-save-hold-1213.md, kCloudedTravelHold: EA ignores a refused travel save, so the lots come in BEFORE the trip starts,
    // in the live game (no loading screen, travel state not set). The hold runs the normal save barrier without EA's write.
    // - a stuck lot or a failed check: a notice and the trip goes (Rodney 2026-12-27); only the urn check still holds one
    // - trip out (vacation, university, future): TravelUtil.FinalBoardingCall; held = false = EA's own cancel (message, refund)
    // - town move: its save becomes refusable (SbRun), MovingWorldUtil.TriggerTravelToOtherWorld then cancels the move
    // - trip home: GameStates.ReturnFromVacationWorld, before EA changes anything; one hold, loading beside what stands on a lot, a stuck
    //   lot = a notice and the trip goes. EA's callers count the visa days before they ask: taken off again until the trip goes. Parked
    //   urns are checked too and never hold it
    // - edit another town and back: GameStates.EditWorld, before its state is set; a stuck lot = Edit Town stays open
    public static partial class Fixes
    {
        const uint kThDry = 0xFFFFFFFE;   // the dry run's result: not 0, so nothing is committed
        static bool sThIn, sThBusy, sThOk, sThOut, sThBack;   // sThOut: the running hold tries the parked urns; sThBack: for the trip home
        sealed class ThDay { public VisaManager Visa; public WorldName World; public int Days; }
        static List<ThDay> sThDays = new List<ThDay>(), sThHeld = new List<ThDay>();   // counted by EA just now; held back for the trip home
        static List<ThDay> sThNow;   // taken off by the running HomeHook; a field, not its local: its frame may be saved
        static ObjectGuid sThTask = ObjectGuid.InvalidObjectGuid, sThHome = ObjectGuid.InvalidObjectGuid;

        static bool ThOn() { return sThIn && Instantiator.kCloudedTravelHold && !sSgOff && CbLive(); }

        static void ThInstall()   // always: the tuning is not read yet here, ThOn asks it at the call
        {
            bool ok = sCbSaveHooked;
            ok = ok && Patch(typeof(TravelUtil), "FinalBoardingCall", new Type[] { typeof(Household), typeof(List<Sim>), typeof(WorldName), typeof(bool) }, typeof(ThHooks), "BoardHook", "BoardOrig");
            ok = ok && Patch(typeof(MovingWorldUtil), "TriggerTravelToOtherWorld", new Type[] { typeof(Sim), typeof(IMovingWorldsModel), typeof(bool) }, typeof(ThHooks), "MoveHook", "MoveOrig");
            ok = ok && Patch(typeof(GameStates), "ReturnFromVacationWorld", Type.EmptyTypes, typeof(ThHooks), "HomeHook", "HomeOrig");
            ok = ok && Patch(typeof(VisaManager), "UpdateDaysSpentInWorld", new Type[] { typeof(WorldName), typeof(int) }, typeof(ThVisaHook), "DaysHook", "DaysOrig");
            ok = ok && Patch(typeof(GameStates), "EditWorld", new Type[] { typeof(WorldName), typeof(bool) }, typeof(ThHooks), "EditHook", "EditOrig");
            sThIn = ok;   // all or nothing: a hook without the others passes through
            ThLog(ok ? "hooks in" : "SKIP, a hook did not go in: travel saves keep the 30 s retry");
        }

        static void ThLog(string s) { s = "travel-hold: " + s; ShortcutLog(s); DiagLine(s); }
        static bool sThEdit;   // inside EA's EditWorld: a save there is the trip's own
        static bool sThHomeHolding;   // the trip home has its own task and no sThBusy
        static void ThReset() { if (sThBusy || sThHomeHolding) TravelUtil.PlayerMadeTravelRequest = false; sThHomeHolding = sThEdit = sThBusy = sThOk = sThLast = sThOut = sThBack = false; sThFares.Clear(); CloudedCore.TripWait = false; sThNow = null; sThDays.Clear(); sThHeld.Clear(); SaveRun.MoveReset(); sThTask = sThHome = sThFall = ObjectGuid.InvalidObjectGuid; sThBoarded = false; }

        // what CloudedCore.TripMore watches: any sign that a page-in is under way
        static void ThTripSign(out int objects, out long stamp)
        {
            objects = 0; long flight = sSpiFlightRec == null ? 0 : sSpiFlightRec.Ticks;
            stamp = unchecked((long)(sSpiFlight * 31 ^ sCbNow * 17 ^ sCbLagId) + flight * 1009 + sSpiDone.Count * 7);
            foreach (ulong id in SgOut())
            {
                objects += Math.Max(0, CloudedIc.LotCount(Lo(id), Hi(id)));
                if (RecloudCore.SinceFlushUs(id, sRcFlushedAt, CbNowUs()) < RecloudCore.kFlushSettleUs) stamp = CbNowUs();   // settling ends by itself
                if (RcDropPending(id) && !RcDropStuck(id)) stamp = CbNowUs();   // the game still lets go of the dropped objects (stuck from kDropStuckUs)
            }
        }

        // nothing out, short, unchecked or half done: the trip starts as in vanilla
        static bool ThWork()
        {
            return SgOutCount() != 0 || sSgNoScript.Count > 0 || sSgShort.Count > 0 || sCbChecks.Count > 0 || sFpoIt != null || sRcSlice != null || sSpiFlight != 0 || sSpiLoading.Count > 0 || sThOut && sBuParked.Count > 0;
        }

        static int ThLeft() { try { return SgOut().Count + sSgNoScript.Count + sSgShort.Count; } catch (Exception) { return -1; } }

        // one normal save up to EA's write; false = refused, lots still out, or it threw
        static bool ThAttempt()
        {
            int token = SaveGate.Enter(System.Environment.TickCount), carried;
            sCarryRedo = true;   // nothing carried, and the whole hold is one save for "asked before"
            try { return SbRunOnce(false, CloudedSaveGuardCore.kHold, delegate { return kThDry; }, out carried) == kThDry && ThLeft() == 0; }   // any other result: the write was not reached. Lots still out no longer refuse it, so they are counted here
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { ThLog("attempt threw " + x.GetType().Name + ": " + x.Message); return false; }   // a try without progress
            finally { sCarryRedo = false; SaveGate.Leave(token); }
        }

        // Needs a task that can yield. True = every lot is in (or the player was asked before), false = no progress any more.
        static bool ThHold(string why)
        {
            if (!ThOn() || !ThWork()) { ThLog("hold " + why + " not needed any more (on=" + (ThOn() ? 1 : 0) + ")"); return true; }   // rc1219: a silent pass hid the trips that never left
            SgTripCheck();
            CloudedCore.TripSign = ThTripSign; CloudedCore.TripStart();   // short page-in wait
            int t0 = System.Environment.TickCount, n = 0, step;
            CloudedTravelHoldCore core = new CloudedTravelHoldCore();
            int first = ThLeft();
            ThLog("hold " + why + " left=" + first);
            int held = SaveRun.Hold();
            try
            {
            sSgSave = ++SaveRun.Saves;
            do
            {
                while (SbBusy()) SaveSleep(0);   // another save; SaveGate frees a dead one after 60 s
                if (n > 0) { long w0 = CbNowUs(); while (CbNowUs() - w0 < CloudedTravelHoldCore.kRetryGapUs) SaveSleep(0); }   // a short lot's attempt is instant
                bool ok = ThAttempt();
                n++;
                int left = ThLeft();
                step = core.Step(ok, left);
                ThLog(why + " try=" + n + " ok=" + (ok ? 1 : 0) + " left=" + left + " ms=" + unchecked(System.Environment.TickCount - t0));
            } while (step == CloudedTravelHoldCore.kAgain);
            }
            finally { SaveRun.Back(held); }
            if (step == CloudedTravelHoldCore.kGo) CloudedCore.TripWait = false;   // stuck: the trip's own save does not wait again
            ThLog((step == CloudedTravelHoldCore.kGo ? "go " : "STUCK ") + why + " tries=" + n + " ms=" + unchecked(System.Environment.TickCount - t0));
            if (step != CloudedTravelHoldCore.kGo) { BuUnmark(); ThLotNotice(); }   // no urn goes; names the lots
            SgTripLoss();   // after the attempts: a lot judged short by them is named too
            return true;   // neither lots nor urns hold the player (Rodney 2026-12-27)
        }

        static void ThLotNotice()
        {
            try { List<ulong> ids = SgOut(); if (ids.Count > 0) SgNotice(CloudedSaveGuardCore.MoveNotice(SgLotNames(ids))); }
            catch (Exception x) { ThLog("notice threw " + x.GetType().Name); }
        }

        // a hold that throws never holds the player
        static bool ThTry(string why)
        {
            try { return ThHold(why); }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { ThLog("STUCK " + why + " threw " + x.GetType().Name + ": " + x.Message); return true; }
        }

        // the hold's own task was reset: its waiter goes on as from a stuck hold (no urn without its data; the trip's own save pages in,
        // with a fresh quiet window: the stale progress state would give it 0-1 passes)
        static void ThCut() { sThOk = true; if (CloudedCore.TripWait) CloudedCore.TripStart(); BuUnmark(); ThLog("STUCK: the hold task was reset, goes anyway"); ThLotNotice(); SgTripLoss(); }

        static void ThTask()
        {
            try { sThOk = ThTry("travel"); }
            catch (Sims3.SimIFace.ResetException) { ThCut(); throw; }
            finally { sThBusy = false; }
        }

        // No frames to wait in: one attempt now, as a save outside a task. Apart from ThWait, whose frame can be saved asleep.
        static bool ThOnce(string why)
        {
            bool ok;
            int held = SaveRun.Hold();
            try
            {
                sSgSave = ++SaveRun.Saves;
                SgTripCheck();
                CloudedCore.TripSign = ThTripSign; CloudedCore.TripStart();
                ok = !SbBusy() && ThAttempt();
                CloudedCore.TripWait = !ok;
            }
            finally { SaveRun.Back(held); }
            SgTripLoss();   // warns as ThHold does
            ThLog(why + ": caller cannot wait, one try ok=" + (ok ? 1 : 0));
            return true;
        }

        // The hold runs in a task of its own: a reset Sim must not end it half way. The Sim waits in frames, the game runs on.
        static bool ThWait(string why, int fare)   // fare = this trip's own number, 0 = none
        {
            if (!ThWork()) return true;
            if (!Simulator.CheckYieldingContext(false)) return ThOnce(why);
            if (!sThBusy || Simulator.GetTask(sThTask) == null)
            {
                sThBusy = true; sThOk = false;
                sThTask = Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(ThTask));
            }
            // GetTask, not GetProxy: our plain task has no proxy, GetProxy was always null, the wait ended at once and every held trip
            // was cancelled silently (rc1219). ThTask's finally ends sThBusy; a task gone without a result is logged below.
            while (sThBusy && Simulator.GetTask(sThTask) != null)
            {
                ThBeat(fare);   // by number: no object of ours in the sleeping frame
                // another trip's finally clears EA's flag mid-hold, a save then doubles the refund: EA's finally still clears it after us
                if (why == "travel" && !GameStates.IsWorldShuttingDown && !GameStates.IsGameShuttingDown) TravelUtil.PlayerMadeTravelRequest = true;
                if (why == "travel") sThAsked = true;   // our own raise is no new request for ThFallback
                SaveSleep(0);
            }
            if (sThBusy) { sThBusy = false; ThLog("STUCK " + why + ": the hold task ended without a result, goes anyway"); return true; }
            return sThOk;
        }

        static bool ThWaitTry(string why, int fare)
        {
            try { return ThWait(why, fare); }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { ThLog("STUCK " + why + " threw " + x.GetType().Name + ": " + x.Message); return true; }
        }

        // one hold, the last chance: ThTry never says no (a stuck lot warns and the trip goes), so there are no further rounds
        static bool ThHomeHold()
        {
            sThCounted.Clear();
            sThLast = sThOut = sThBack = true;
            try { ThTry("travel home"); } finally { sThLast = sThOut = sThBack = false; }
            return !GameStates.IsGameShuttingDown;
        }

        // two methods: a saved task keeps which one it runs, a static does not come back after a load
        static void ThHomeTask() { ThHomeRun(false); }
        static void ThHomeTrTask() { ThHomeRun(true); }

        static void ThHomeRun(bool traveler)
        {
            bool go = false;
            sThHomeHolding = true;
            try { go = ThHomeHold(); }
            finally { sThHomeHolding = false; if (!go) ThHomeOff(); }
            if (!go) return;
            // Traveler's trip home does nothing, and returns normally, unless the travelling household is the active one
            if (traveler && !ThReselectTwice(GameStates.TravelHousehold))
            {
                CloudedCore.TripWait = false; ThHomeOff(); if (!SbBusy()) SaveThaw();   // the days stay taken off (ThDaysTake)
                ThLog("travel home not started: the travelling household cannot be selected");
                ThSay("The trip home did not start because the travelling household could not be selected. Select one of them and go home again.");
                return;
            }
            SaveFreeze("travel home");
            bool ok = false;
            ThDaysApply(sThHeld, 1);
            try { ThHooks.ThHomeGo(traveler); ok = true; }
            finally { if (!ok) { CloudedCore.TripWait = false; ThDaysApply(sThHeld, -1); ThHomeOff(); if (!SbBusy()) SaveThaw(); ThSay("The trip home did not start. Please try to go home again."); } }   // audit F3: a trip that threw leaves no freeze and no request
            if (traveler) ThLog("traveler home released");
        }

        // a Sim that cannot be selected right after the lots came in may be one tick later
        static bool ThReselectTwice(Household h)
        {
            if (ThReselect(h)) return true;
            Simulator.Sleep(0);   // a task of its own: no save run to yield
            return ThReselect(h);
        }

        // the player can switch households while a hold sleeps: true = h is (again) the active one
        static bool ThReselect(Household h)
        {
            if (h == null) return false;
            if (Household.ActiveHousehold == h) return true;
            try { foreach (Sim s in h.Sims) if (DsSelect(s) && Household.ActiveHousehold == h) break; }
            catch (Exception x) { ThLog("reselect threw " + x.GetType().Name); }
            bool ok = Household.ActiveHousehold == h;
            ThLog("the household changed during the hold, selected again ok=" + (ok ? 1 : 0));
            return ok;
        }

        static void ThSay(string text)
        {
            try { StyledNotification.Show(new StyledNotification.Format(text, StyledNotification.NotificationStyle.kSystemMessage)); }
            catch (Exception x) { ThLog("notice threw " + x.GetType().Name); }
        }

        static void ThDaysApply(List<ThDay> days, int sign)
        {
            foreach (ThDay d in days) d.Visa.UpdateDaysSpentInWorld(d.World, sign * d.Days);
            sThDays.Clear();   // our own call is not EA counting
        }

        // what EA just counted for the household, taken off again. A Sim that left early is not in it any more: its days stay
        static List<ThDay> ThDaysTake()
        {
            List<ThDay> now = new List<ThDay>();
            Household h = Household.ActiveHousehold;
            if (h != null && sThDays.Count > 0)
                foreach (Sim s in h.AllActors)
                    foreach (ThDay d in sThDays)
                        if (d.Visa == s.VisaManager) now.Add(d);
            ThDaysApply(now, -1);
            if (now.Count > 0) { PatchCounters()[9691]++; ThLog("visa days held back entries=" + now.Count + " first=" + now[0].Days); }
            return now;
        }

        public class ThVisaHook
        {
            public void DaysHook(WorldName world, int days)
            {
                DaysOrig(world, days);
                if (days > 0 && ThOn() && (world == WorldName.China || world == WorldName.Egypt || world == WorldName.France))
                {
                    ThDay d = new ThDay(); d.Visa = (VisaManager)(object)this; d.World = world; d.Days = days;
                    sThDays.Add(d);
                }
            }
            public void DaysOrig(WorldName world, int days) { }   // VisaManager.UpdateDaysSpentInWorld
        }

        // what EA took for this trip; 0 = a free one (the time portal)
        static int ThCost(List<Sim> sims)
        {
            if (sims != null)
                foreach (Sim s in sims)
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    TravelUtil.SitInCarToTriggerTravel car = s.CurrentInteraction as TravelUtil.SitInCarToTriggerTravel;
                    if (car != null) return car.TravelCost;
                    TravelUtil.SitInMovingVanToTriggerTravelToUniversity van = s.CurrentInteraction as TravelUtil.SitInMovingVanToTriggerTravelToUniversity;
                    if (van != null) return van.TravelCost;
                }
            return 0;
        }

        static void ThPay(Household h, int amount)
        {
            if (amount == 0 || h == null) return;
            h.ModifyFamilyFunds(amount);
            if (amount > 0) PatchCounters()[9693]++;
            ThLog("travel cost " + (amount > 0 ? "refunded " : "taken again ") + amount);
        }

        // a task of its own: it goes on when the waiting Sim's does not
        sealed class ThWatch
        {
            public Household Home; public CloudedTravelFare Fare; public int No;
            public void Run()
            {
                while (!Fare.Over && !GameStates.IsWorldShuttingDown && !GameStates.IsGameShuttingDown)
                {
                    SaveSleep(0);
                    if (!sThFares.ContainsKey(No)) return;   // ended, or a frame from a loaded save: that load's refund is EA's
                    ThPay(Home, Fare.Watch());
                    if (Fare.Gone) ThFlagDrop();   // the waiter is gone, EA's finally may not have run
                }
            }
        }

        // BoardHook's frame is a Sim's and sleeps: it keeps a number, the fare and its watcher stay here
        static readonly Dictionary<int, CloudedTravelFare> sThFares = new Dictionary<int, CloudedTravelFare>();
        static int sThFareNo = System.Environment.TickCount;

        static int ThFareStart(Household household, int cost)
        {
            ThWatch w = new ThWatch(); w.Home = household; w.Fare = new CloudedTravelFare(cost);
            sThFares[w.No = ++sThFareNo] = w.Fare;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(w.Run));
            return sThFareNo;
        }

        static void ThBeat(int no)
        {
            CloudedTravelFare fare;
            if (sThFares.TryGetValue(no, out fare)) fare.Beat();
        }

        static void ThFareEnd(int no, Household household, bool returned)
        {
            CloudedTravelFare fare;
            if (!sThFares.TryGetValue(no, out fare)) return;
            sThFares.Remove(no);
            ThPay(household, fare.End(returned));
        }

        // EA's callers set this before they ask and only EA's trip home clears it: left on, every new request is greyed out and every save is refused
        static void ThHomeOff() { TravelUtil.PlayerMadeTravelRequest = false; }

        // a trip that is off or whose Sim is gone: the last one out clears the flag, never under another held trip or the trip home.
        // A request that has not reached its boarding check is not seen; EA greys a new one out while the flag is set.
        static void ThFlagDrop()
        {
            foreach (CloudedTravelFare f in sThFares.Values) if (!f.Over) return;
            if (Simulator.GetTask(sThHome) == null) TravelUtil.PlayerMadeTravelRequest = false;
        }

        static void ThNotice()   // EA's own "the trip is off" text; a closed world has no Sim to ask
        {
            try { StyledNotification.Show(new StyledNotification.Format(Sims3.Gameplay.Utilities.Localization.LocalizeString("Gameplay/Visa/TravelUtil:ForceMoveCancel"), StyledNotification.NotificationStyle.kSystemMessage)); }
            catch (Exception x) { ThLog("notice threw " + x.GetType().Name); }
        }

        // Edit Town goes on as after a declined prompt. EA's callers hid the exit button and (on the way back) drop the height map after EditWorld.
        static void ThEditStays()
        {
            if (!SbBusy()) SaveThaw();
            ThNotice();
            ThEditRestore();
        }

        static void ThEditRestore()
        {
            try
            {
                const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                Type e = typeof(GameStates).Assembly.GetType("Sims3.Gameplay.EditTownModel");
                System.Reflection.FieldInfo h = e == null ? null : e.GetField("sLoadHeightMapData", any);
                if (h != null) h.SetValue(null, true);
                Type t = typeof(Sims3.UI.Hud.HudController).Assembly.GetType("Sims3.UI.GameEntry.EditTownPuck");
                System.Reflection.PropertyInfo p = t == null ? null : t.GetProperty("Instance", any);
                object puck = p == null ? null : p.GetValue(null, null);
                System.Reflection.MethodInfo m = t == null ? null : t.GetMethod("UpdateBackButton", any);
                if (puck != null && m != null) m.Invoke(puck, new object[] { false });
                ThLog("edit other town cancelled, Edit Town stays button=" + (puck != null && m != null ? 1 : 0) + " map=" + (h != null ? 1 : 0));
            }
            catch (Exception x) { ThLog("edit other town cancelled, Edit Town not restored: " + x.GetType().Name); }
        }

        static class ThHooks
        {
            public static bool BoardHook(Household household, List<Sim> sims, WorldName world, bool move)
            {
                if (move || !ThOn()) return BoardOrig(household, sims, world, move);   // the town move was saved and judged before
                bool held, go = false, returned = false;
                int fare = 0;
                bool asked = TravelUtil.PlayerMadeTravelRequest;
                bool paid = false;
                bool was = sThOut;   // a second board that cannot wait must not clear the sleeping hold's flag
                sThOut = true;
                try
                {
                    if (ThWork() && Simulator.CheckYieldingContext(false))
                    {   // a free trip too: the watcher also clears the flag behind a waiter that is gone
                        fare = ThFareStart(household, ThCost(sims)); paid = true;
                    }
                    try { held = ThWaitTry("travel", fare); } finally { if (!was) sThOut = false; }
                    if (!held)
                    {
                        ThLog("board refused by the hold " + BoardState(household, sims));
                        // EA's caller says it
                    }
                    else
                    {
                        SaveFreeze("travel");   // no lot leaves again before the travel save
                        ThLog("board after hold " + BoardState(household, sims));   // rc1219: the trips that never left (docs/handoff/rc1219-travel-saves.md)
                        try { go = BoardOrig(household, sims, world, move); }
                        catch (Exception x) { ThLog("board threw " + x.GetType().Name + ": " + x.Message); throw; }
                        finally { if (!go && !SbBusy()) SaveThaw(); }
                        ThLog("board " + (go ? "ok" : "refused " + BoardRefusal(sims, world)) + " " + BoardState(household, sims));
                    }
                    returned = true;
                    return go;
                }
                finally
                {
                    if (!was) sThOut = false;
                    if (!go) { BuUnmark(); CloudedCore.TripWait = false; }   // the trip is cancelled: no urn goes
                    if (paid) ThFareEnd(fare, household, returned);
                    // never asked: our hold set it. A held trip that is off drops it too, `asked` may be another waiter's set
                    if (!asked || paid && !go) ThFlagDrop();
                }
            }

            // per traveller: Sim gone, Household is the travelling one, CreatedSim is this Sim, the interaction now running; logging only
            static string BoardState(Household household, List<Sim> sims)
            {
                try
                {
                    string s = "sims=" + (sims == null ? -1 : sims.Count);
                    if (sims != null)
                        foreach (Sim sim in sims)
                        {
                            if (sim == null || sim.HasBeenDestroyed) { s += " [gone]"; continue; }
                            Sims3.Gameplay.Interactions.InteractionInstance cur = sim.CurrentInteraction;
                            s += " [hh=" + (sim.Household == household ? 1 : 0) + " cs=" + (sim.SimDescription != null && sim.SimDescription.CreatedSim == sim ? 1 : 0)
                                + " act=" + (sim.Household != null && sim.Household == Household.ActiveHousehold ? 1 : 0) + " ia=" + (cur == null ? "none" : cur.GetType().Name) + "]";
                        }
                    return s;
                }
                catch (Exception x) { return "state threw " + x.GetType().Name; }
            }

            // TravelUtil.CheckForReasonsToFailTravel is private: the first EA reason (localized text, cut) or the household check
            static string BoardRefusal(List<Sim> sims, WorldName world)
            {
                try
                {
                    System.Reflection.MethodInfo m = typeof(TravelUtil).GetMethod("CheckForReasonsToFailTravel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, null,
                        new Type[] { typeof(SimDescription), typeof(WorldName), typeof(bool) }, null);
                    if (m == null || sims == null) return "no reason readable";
                    foreach (Sim sim in sims)
                    {
                        if (sim == null || sim.HasBeenDestroyed) return "a traveller is gone";
                        string why = (string)m.Invoke(null, new object[] { sim.SimDescription, world, false });
                        if (!string.IsNullOrEmpty(why)) return "reason=" + (why.Length > 80 ? why.Substring(0, 80) : why);
                    }
                    return "no EA reason: a traveller is not in the travelling household";
                }
                catch (Exception x) { return "reason threw " + x.GetType().Name; }
            }
            public static bool BoardOrig(Household household, List<Sim> sims, WorldName world, bool move) { return false; }   // TravelUtil.FinalBoardingCall

            // the move always goes, as EA's own "continue without saving": the old save is not written, so it stays whole
            public static void MoveHook(Sim sim, IMovingWorldsModel info, bool saved)
            {
                SaveRun.MoveTake(Simulator.CurrentTask.Value);   // a refusal of ours came as saved = false
                // not saved (EA refused, late, name dialog, or we refused and no separate save ran): one second try under a new name
                // mutant: ["a move EA refused gets no second try", "if (!saved) saved = MoveRedo();", ""]
                if (!saved) saved = MoveRedo();
                // mutant: ["an unsaved move is silent", "if (!saved) { ThLog(", "if (false) { ThLog("]
                if (!saved) { ThLog("town move goes on unsaved: EA keeps the old file"); SgNotice(CloudedSaveGuardCore.kMoveUnsaved); }
                MoveOrig(sim, info, saved);
            }
            // under a new name: no existing file is touched. One redo per save: none after the separate save's, and none inside this write
            // mutant: ["a move gets a second redo", "if (sSgRedone == Simulator.CurrentTask.Value) return false;", ""]
            static bool MoveRedo()
            {
                if (sSgRedone == Simulator.CurrentTask.Value) return false;
                // another save is writing: the second try starts when it has finished; SbWait has the ceiling for a hung one
                // mutant: ["the second try does not wait for another save", "SbWait(CloudedSaveGuardCore.kMove, System.Environment.TickCount, false, null);", ""]
                SbWait(CloudedSaveGuardCore.kMove, System.Environment.TickCount, false, null);
                bool moving = GameStates.WorldMoveRequested, saved = false;
                try
                {
                    ulong task = Simulator.CurrentTask.Value;
                    var m = Sims3.UI.Responder.Instance.OptionsModel;
                    string old = m.SaveName, from = string.IsNullOrEmpty(GameStates.LoadFileName) ? old : GameStates.LoadFileName;
                    string name = CloudedSaveGuardCore.SepNameIn(string.IsNullOrEmpty(from) ? "Move" : from, CnAny);
                    if (name == null) return false;
                    try
                    {
                        sSgMoveRedo = task;
                        GameStates.WorldMoveRequested = false;   // as at EA's own move save
                        m.SaveName = name + ".sims3";
                        bool ok = m.SaveGame(true, true, false);
                        // mutant: ["a refused second try counts as saved", "saved = !SaveRun.MoveTake(task) && ok;", "saved = ok;"]
                        saved = !SaveRun.MoveTake(task) && ok;
                    }
                    finally { sSgMoveRedo = 0; GameStates.WorldMoveRequested = moving; if (!saved) m.SaveName = old; }
                    if (saved) SgNotice(CloudedSaveGuardCore.MoveNewNameNotice(name));
                }
                // mutant: ["a destroyed second save goes on into the move", "catch (Sims3.SimIFace.ResetException) { throw; }   // a quit or load: no move\n", "\n"]
                catch (Sims3.SimIFace.ResetException) { throw; }   // a quit or load: no move
                catch (Exception x) { ThLog("town move second save threw " + x.GetType().Name); }
                return saved;
            }
            public static void MoveOrig(Sim sim, IMovingWorldsModel info, bool saved) { }   // MovingWorldUtil.TriggerTravelToOtherWorld

            public static void HomeHook() { ThHomeAsk(false); }

            public static void ThHomeAsk(bool traveler)
            {
                // mutant: ["a thrown trip home with the hold off stays requested", "if (!ok) { ThHomeOff(); if (!SbBusy()) SaveThaw(); }", ""]
                if (!(traveler ? ThTrOn() : ThOn())) { sThDays.Clear(); bool ok = false; try { ThHomeGo(traveler); ok = true; } finally { if (!ok) { ThHomeOff(); if (!SbBusy()) SaveThaw(); } } return; }
                sThNow = null;
                try
                {
                    sThNow = ThDaysTake();
                    bool work, was = sThOut;   // asked again while a hold sleeps: that hold keeps checking its urns
                    sThOut = true;
                    try { work = ThWork(); } finally { sThOut = was; }
                    if (work || Simulator.GetTask(sThHome) != null)   // a trip home already on its way: never a second one, lots out or not
                    {
                        if (Simulator.GetTask(sThHome) == null)
                        {
                            sThHeld = sThNow;
                            sThHome = Simulator.AddObject(traveler ? new Sims3.Gameplay.OneShotFunctionTask(ThHomeTrTask) : new Sims3.Gameplay.OneShotFunctionTask(ThHomeTask));   // own task, as EA's social worker trip end does
                        }
                        else if (sThNow.Count > 0) sThHeld = sThNow;   // already on the way: the newest request's days count
                        return;
                    }
                    ThDaysApply(sThNow, 1);
                }
                catch (Exception x)   // unknown = a lot may be out: warn and go home anyway
                {
                    ThLog("STUCK travel home threw " + x.GetType().Name + ": " + x.Message + ", goes anyway");
                    if (sThNow == null) sThDays.Clear();
                    else try { ThDaysApply(sThNow, 1); } catch (Exception y) { ThLog("visa days not given back " + y.GetType().Name); }
                    ThSay("The lots could not be checked before the trip home. The trip goes on.");
                }
                ThHomeGo(traveler);
            }
            // a throw is not our refusal: one second try, never once the world has started to change
            public static void ThHomeGo(bool traveler)
            {
                try { ThHomeGoOnce(traveler); return; }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception x)
                {
                    if (GameStates.IsTravelling || GameStates.IsWorldShuttingDown || GameStates.IsGameShuttingDown) throw;
                    ThLog("travel home threw " + x.GetType().Name + ": " + x.Message + ", tried again");
                }
                ThHomeGoOnce(traveler);
            }
            static void ThHomeGoOnce(bool traveler) { if (traveler) ThTrHooks.HomeOrig(); else HomeOrig(); }
            public static void HomeOrig() { }   // GameStates.ReturnFromVacationWorld

            public static void EditHook(WorldName world, bool back)
            {
                // a queued save dies with this world: written first, then EditWorld is asked again. Not written from here: another save is
                // running (that is why it is queued), and a sleeping frame of ours would be saved into it
                if (SbHold(delegate { GameStates.EditWorld(world, back); }, ThEditRestore)) return;
                bool froze = ThOn();
                if (froze)
                {
                    if (!ThWaitTry("edit other town", 0)) { ThEditStays(); return; }
                    SaveFreeze("edit other town");
                }
                bool ok = false;
                sThEdit = froze;
                try { EditOrig(world, back); ok = true; }
                finally
                {
                    sThEdit = false;
                    if (froze && !ok) { CloudedCore.TripWait = false; if (!SbBusy()) SaveThaw(); }   // audit F3
                }
            }
            public static void EditOrig(WorldName world, bool back) { }   // GameStates.EditWorld
        }
    }
}
