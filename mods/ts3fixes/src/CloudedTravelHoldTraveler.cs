// node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedTravelHoldTraveler.cs --check "node tools/selftest/travelhold/run.ts"
// mutant: ["a changed household is not warned about", "!ThReselect(h)) ThWarnChanged();", "!ThReselect(h)) { }"]
// mutant: ["one missing method stops the other hooks", "sThTrGap |= !ok;", "if (!ok) throw new Exception();"]
// mutant: ["a second world load hooks again", "sThTrDone = true;", ""]
// mutant: ["a missing hook does not start the fallback", "sThTrGap |= !ok;", ""]
// mutant: ["the switch is not read", "ThOn() && Instantiator.kCloudedTravelHoldTraveler", "ThOn()"]
// mutant: ["a car trip does not go", "GoOrig(world, ids, length, days); ok = true;", "ok = true;"]
// mutant: ["a thrown trip keeps the short wait", "CloudedCore.TripWait = false; if", "if"]
// mutant: ["the boarding of a trip that never came swallows the next request", "if (m < 0f || m > kThGoMinutes) sThBoarded = false;", ""]
// mutant: ["the fallback runs every frame", "if (!rose || ", "if ("]
// mutant: ["the fallback runs with every hook in", "!(sThTrGap && ThTrOn())", "false"]
// mutant: ["a boarding without the trip hook has no page-in", "else ThFallStart();", ";"]
// mutant: ["the flag back after Traveler's save starts the fallback again", "if (rose && sThBoarded) { sThBoarded = false; return; }", ""]
// mutant: ["a household switch during the hold sends the new household", "if (h != null && !ThReselect(h)) ThWarnChanged();", "if (false) ThWarnChanged();"]
// mutant: ["a throw in the Traveler hold drops the trip", "catch (Exception x) { ThLog(\"STUCK travel threw \"", "catch (Exception x) { throw; ThLog(\"STUCK travel threw \""]
// mutant: ["two holds run at once when the board hook is missing", "sThBusy = true; sThOk = false; sThTask = sThFall;", ""]
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // kCloudedTravelHoldTraveler (docs/1001 section 11): NRaas Traveler starts trips with methods of its own, so EA's never run and the
    // page-in of CloudedTravelHold.cs is passed by. The same hold goes onto its three methods, found by name and signature at run time.
    // It never refuses a trip. Nothing of the mod is referenced: without it, or with another version, only a log line differs.
    public static partial class Fixes
    {
        static bool sThTrGap;   // a trip hook of Traveler's is missing: ThFallback
        static bool sThTrDone, sThAsked;
        static bool sThBoarded;   // a trip passed its boarding check and GoHook will hold it: the request flag coming back is no new request
        static DateAndTime sThBoardAt;   // when. A trip that never comes (Traveler's alarm threw) must not swallow a later request
        const float kThGoMinutes = 3f;   // Traveler's portal goes two sim-minutes after its boarding check
        static ObjectGuid sThFall = ObjectGuid.InvalidObjectGuid;   // the fallback's task
        static readonly Dictionary<string, bool> sThHooks = new Dictionary<string, bool>();

        static bool ThTrOn() { return ThOn() && Instantiator.kCloudedTravelHoldTraveler; }

        // 1 installed, 0 NOT installed (Traveler is loaded), -1 Traveler is not loaded. Names: Traveler board, Traveler go, Traveler home
        internal static int ThHookState(string name)
        {
            bool ok;
            if (sThHooks.TryGetValue(name, out ok)) return ok ? 1 : 0;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "NRaasTraveler") return 0;
            return -1;
        }

        // from ApplyCompatPrecedence: at tuning time and at each world load, a script mod may load after us. Once.
        static void ThTraveler(List<string> names, List<Assembly> asms)
        {
            int i = names.IndexOf("NRaasTraveler");
            if (sThTrDone || i < 0) return;
            if (!sThIn) { sThHooks["Traveler board"] = sThHooks["Traveler go"] = sThHooks["Traveler home"] = false; return; }   // loaded, ours not in: state 0
            sThTrDone = true;
            ThTrPut("Traveler board", asms[i], "TravelUtilEx", "FinalBoardingCall", new Type[] { typeof(Household), typeof(List<Sim>), typeof(WorldName), typeof(bool), typeof(string).MakeByRefType() }, "BoardHook", "BoardOrig");
            ThTrPut("Traveler go", asms[i], "GameStatesEx", "TravelToVacationWorld", new Type[] { typeof(WorldName), typeof(List<ulong>), typeof(int), typeof(int) }, "GoHook", "GoOrig");
            ThTrPut("Traveler home", asms[i], "GameStatesEx", "ReturnFromVacationWorld", Type.EmptyTypes, "HomeHook", "HomeOrig");
        }

        // the line waits for ts3native.log until the world load (CompatPrecedenceLog)
        static void ThTrPut(string name, Assembly a, string type, string method, Type[] args, string hook, string stub)
        {
            bool ok = false;
            try
            {
                Type t = a.GetType("NRaas.TravelerSpace.Helpers." + type, false);
                ok = t != null && Patch(t, method, args, typeof(ThTrHooks), hook, stub);
            }
            catch (Exception x) { AppliedLog().Add("travel-hold: Traveler " + method + " threw " + x.GetType().Name); }
            sThHooks[name] = ok;
            string l = "travel-hold: hook " + name + (ok ? " installed" : " NOT installed, the others go on");
            AppliedLog().Add(l); sCrLines.Add(l);
            sThTrGap |= !ok;
        }

        // The page-in for a trip out. Never refuses: a hold at its limit has warned itself (ThHold). Fare 0: the watcher never pays.
        static void ThTrHold(Household h, List<ulong> ids)
        {
            bool asked = TravelUtil.PlayerMadeTravelRequest, was = sThOut;
            int fare = 0;
            List<ulong> mine = new List<ulong>();   // travellers of h before the wait. Loops, no lambda: a closure class of ours could be saved
            if (ids != null) foreach (ulong id in ids) if (ThHasSim(h, id)) mine.Add(id);
            sThOut = true;
            try
            {
                bool work = ThWork();
                if (work && Simulator.CheckYieldingContext(false)) fare = ThFareStart(h, 0);   // its watcher clears the flag behind a waiter that is gone
                ThWaitTry("travel", fare);
                // the wait takes minutes and Traveler sends whoever is active then. Its call takes no household, so select h again, else warn and go on
                if (h != null && !ThReselect(h)) ThWarnChanged();
                else foreach (ulong id in mine)
                        if (!ThHasSim(h, id)) { ThLog("travel: a traveller left the household during the hold, goes anyway"); break; }
                if (work) ThLog("traveler released sims=" + mine.Count);
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { ThLog("STUCK travel threw " + x.GetType().Name + ": " + x.Message + ", goes anyway"); }   // GoOrig still runs
            finally
            {
                if (!was) sThOut = false;
                if (fare != 0) ThFareEnd(fare, h, true);
                if (!asked) ThFlagDrop();
            }
        }

        static void ThWarnChanged()
        {
            ThLog("travel: the active household changed during the hold, goes anyway");
            try { StyledNotification.Show(new StyledNotification.Format("The active household changed while lots were loading. The trip goes on with the household that is active now.", StyledNotification.NotificationStyle.kSystemMessage)); }
            catch (Exception x) { ThLog("notice threw " + x.GetType().Name); }
        }

        static bool ThHasSim(Household h, ulong id)
        {
            if (h != null)
                foreach (SimDescription d in h.AllSimDescriptions)
                    if (d != null && d.SimDescriptionId == id) return true;
            return false;
        }

        static class ThTrHooks
        {
            // Never waits: a save could write a sleeping frame with the by-reference `reason`. GoHook holds, on every route.
            public static bool BoardHook(Household household, List<Sim> sims, WorldName world, bool move, ref string reason)
            {
                bool yes = BoardOrig(household, sims, world, move, ref reason);
                if (move || !ThTrOn()) return yes;   // the town move was saved and judged before
                if (yes)
                {
                    if (ThHookState("Traveler go") == 1) { sThBoarded = true; sThBoardAt = SimClock.CurrentTime(); }
                    else ThFallStart();   // the time machine never sets the request flag
                }
                ThLog("Traveler board " + (yes ? "ok, held before it starts" : "refused by Traveler"));
                return yes;
            }
            public static bool BoardOrig(Household household, List<Sim> sims, WorldName world, bool move, ref string reason) { return false; }   // TravelUtilEx.FinalBoardingCall

            // the last moment before anything changes: the time portal goes two sim-minutes after its boarding check, an empty traveller list had none
            public static void GoHook(WorldName world, List<ulong> ids, int length, int days)
            {
                sThBoarded = false;
                if (!ThTrOn()) { GoOrig(world, ids, length, days); return; }
                ThTrHold(Household.ActiveHousehold, ids);
                SaveFreeze("travel");
                bool ok = false;
                try { GoOrig(world, ids, length, days); ok = true; }
                finally { if (!ok) { CloudedCore.TripWait = false; if (!SbBusy()) SaveThaw(); } }
            }
            public static void GoOrig(WorldName world, List<ulong> ids, int length, int days) { }   // GameStatesEx.TravelToVacationWorld

            public static void HomeHook()
            {
                // Traveler does nothing without its travelling household: no hold and no freeze for that
                if (Household.ActiveHousehold == null || GameStates.TravelHousehold != Household.ActiveHousehold) { sThDays.Clear(); HomeOrig(); return; }
                ThHooks.ThHomeAsk(true);
            }
            public static void HomeOrig() { }   // GameStatesEx.ReturnFromVacationWorld
        }

        // Each frame. A trip hook of Traveler's is missing: when a trip is asked for, every lot comes in and re-clouding stops.
        // SbSweep thaws a minute after the request is over, past the two sim-minutes Traveler still waits.
        // shortcut: a normal save between the request and the trip thaws again, then only the travel save's own retry is left
        static void ThFallback()
        {
            bool now = TravelUtil.PlayerMadeTravelRequest, rose = now && !sThAsked;
            sThAsked = now;
            if (sThBoarded)
            {
                float m = SimClock.ElapsedTime(TimeUnit.Minutes, sThBoardAt);
                if (m < 0f || m > kThGoMinutes) sThBoarded = false;
            }
            if (rose && sThBoarded) { sThBoarded = false; return; }   // Traveler's save prompt drops the flag and sets it again
            if (!rose || !ThOn() || !(sThTrGap && ThTrOn()) || sThBusy || sThFares.Count > 0 || Simulator.GetTask(sThHome) != null) return;
            ThFallStart();
        }

        static void ThFallStart()
        {
            if (Simulator.GetTask(sThFall) != null || sThBusy && Simulator.GetTask(sThTask) != null || sSaveBarrier && !ThWork()) return;   // a hold runs, or its work still stands
            sThFall = Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(ThFallbackTask));
            sThBusy = true; sThOk = false; sThTask = sThFall;   // one hold at a time: GoHook's ThWait joins this one
        }

        static void ThFallbackTask()
        {
            try
            {
                sThOk = ThTry("travel, a hook is missing");
                if (sThOk) SaveFreeze("travel, a hook is missing");   // also when the request is over by now: the car clears it before the trip
                else if (!SbBusy()) SaveThaw();
            }
            catch (Sims3.SimIFace.ResetException) { ThCut(); SaveFreeze("travel, a hook is missing"); throw; }
            finally { sThBusy = false; }
        }
    }
}
