// The Traveler part and the trip-home/no-wait methods of the travel hold, compiled against model game types (run.ts).
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.UI;

namespace Sims3.Gameplay { public delegate void Fn(); public class OneShotFunctionTask { public Fn Run; public OneShotFunctionTask(Fn f) { Run = f; } } }
namespace Sims3.Gameplay.Actors { public class Sim { public Sims3.Gameplay.CAS.Household Home; } }
namespace Sims3.Gameplay.CAS
{
    public class SimDescription { public ulong SimDescriptionId; }
    public class Household { public static Household ActiveHousehold; public List<Sim> Sims = new List<Sim>(); public List<SimDescription> AllSimDescriptions = new List<SimDescription>(); }
}
namespace Sims3.Gameplay.Utilities
{
    public struct DateAndTime { public float M; }
    public enum TimeUnit { Minutes }
    public static class SimClock { public static float Now; public static DateAndTime CurrentTime() { DateAndTime d; d.M = Now; return d; } public static float ElapsedTime(TimeUnit u, DateAndTime s) { return Now - s.M; } }
}
namespace Sims3.Gameplay.Visa { public static class TravelUtil { public static bool PlayerMadeTravelRequest; } }
namespace Sims3.SimIFace
{
    public enum WorldName { China }
    public class ResetException : Exception { }
    public struct ObjectGuid { public int V; public static ObjectGuid InvalidObjectGuid; }
    public static class Simulator
    {
        public static List<Sims3.Gameplay.OneShotFunctionTask> Tasks = new List<Sims3.Gameplay.OneShotFunctionTask>();
        public static ObjectGuid AddObject(Sims3.Gameplay.OneShotFunctionTask t) { Tasks.Add(t); ObjectGuid g; g.V = Tasks.Count; return g; }
        public static object GetTask(ObjectGuid g) { return g.V == 0 ? null : Tasks[g.V - 1]; }
        public static bool CheckYieldingContext(bool b) { return true; }
        public static void Sleep(uint t) { }
    }
}
namespace Sims3.UI
{
    public static class StyledNotification
    {
        public enum NotificationStyle { kSystemMessage }
        public class Format { public string Text; public Format(string t, NotificationStyle s) { Text = t; } }
        public static List<string> Shown = new List<string>();
        public static void Show(Format f) { Shown.Add(f.Text); }
    }
}

namespace Ts3Fixes
{
    public static class Instantiator { public static bool kCloudedTravelHoldTraveler = true; }
    public static class CloudedCore { public static bool TripWait; public static Fn TripSign; public static int Starts; public static void TripStart() { TripWait = true; Starts++; } public delegate void Fn(); }
    public static class GameStates { public static Household TravelHousehold; public static bool IsTravelling, IsWorldShuttingDown, IsGameShuttingDown; }
    class SaveRun { public static int Saves; public static int Hold() { return 0; } public static void Back(int y) { } }

    public static partial class Fixes
    {
        static bool sThIn = true, sThBusy, sThOk, sThOut, sThHomeHolding, sSaveBarrier;
        static ObjectGuid sThTask, sThHome;
        static int sSgSave;
        static readonly List<int> sThFares = new List<int>(), sCrLines0 = new List<int>();
        static readonly List<string> sCrLines = new List<string>();
        static List<ThDay> sThHeld = new List<ThDay>(), sThDays = new List<ThDay>(), sThNow;
        class ThDay { }
        // the model: what the game and the hold do
        static Household sHome = new Household(), sOther = new Household();
        static int sGo, sBack, sHolds, sLoss, sThaw, sFreeze, sBad, sN;
        static bool sWork = true, sThrow, sSelects = true;
        static int sHomeThrows, sSelectFails;
        static Household sSwitch;   // the household the player switches to during a hold
        static bool ThOn() { return true; }
        static bool ThWork() { if (sThrow) throw new InvalidOperationException(); return sWork; }
        static int ThFareStart(Household h, int f) { return 0; }
        static void ThFareEnd(int n, Household h, bool ok) { }
        static void ThFlagDrop() { }
        static bool Held() { sHolds++; if (sSwitch != null) Household.ActiveHousehold = sSwitch; return true; }
        static bool ThWaitTry(string why, int fare) { return Held(); }
        static bool ThTry(string why) { if (sReset) throw new ResetException(); return Held(); }
        static bool sReset;
        static int sUnmark, sNotice;
        static void BuUnmark() { sUnmark++; }
        static void ThLotNotice() { sNotice++; }
        static bool ThHomeHold() { return Held(); }
        static bool DsSelect(Sim s) { if (!sSelects) return false; if (sSelectFails > 0) { sSelectFails--; return false; } Household.ActiveHousehold = s.Home; return true; }
        static void SaveFreeze(string why) { sFreeze++; sSaveBarrier = true; }
        static void SaveThaw() { sThaw++; sSaveBarrier = false; }
        static bool SbBusy() { return false; }
        static bool ThAttempt() { return true; }
        static void SgTripCheck() { }
        static void SgTripLoss() { sLoss++; }
        static void ThTripSign() { }
        static void ThLog(string s) { }
        static void ThHomeOff() { Sims3.Gameplay.Visa.TravelUtil.PlayerMadeTravelRequest = false; }
        static List<ThDay> ThDaysTake() { return new List<ThDay>(); }
        static void ThDaysApply(List<ThDay> d, int sign) { }
        static bool Patch(Type t, string m, Type[] a, Type hooks, string h, string o) { return true; }
        static List<string> AppliedLog() { return sCrLines; }

        static void Ok(bool c, string s) { sN++; if (!c) { sBad++; Console.WriteLine("FAIL " + s); } }
        static void Reset()
        {
            sHome = new Household(); sOther = new Household(); Sim s = new Sim(); s.Home = sHome; sHome.Sims.Add(s);
            Household.ActiveHousehold = GameStates.TravelHousehold = sHome;
            sGo = sBack = sHolds = sLoss = sThaw = sFreeze = 0; sWork = true; sThrow = false; sSelects = true; sHomeThrows = sSelectFails = 0; sReset = false; sUnmark = sNotice = 0; GameStates.IsTravelling = false; sSwitch = null;
            sThBusy = sThTrGap = sThBoarded = sThAsked = sSaveBarrier = false; sThTask = sThFall = sThHome = ObjectGuid.InvalidObjectGuid;
            Simulator.Tasks.Clear(); StyledNotification.Shown.Clear(); Sims3.Gameplay.Visa.TravelUtil.PlayerMadeTravelRequest = true;
        }
        static void Go() { ThTrHooks.GoHook(WorldName.China, null, 1, 1); }

        public static int Main()
        {
            Reset(); Go(); Ok(sGo == 1 && sHolds == 1 && StyledNotification.Shown.Count == 0, "trip out goes");
            Reset(); sSwitch = sOther; Go(); Ok(sGo == 1 && Household.ActiveHousehold == sHome && StyledNotification.Shown.Count == 0, "switch on the way out: travellers selected again");
            Reset(); sSwitch = sOther; sSelects = false; Go(); Ok(sGo == 1 && StyledNotification.Shown.Count == 1, "selection fails on the way out: warns and goes");
            Reset(); sThrow = true; Go(); Ok(sGo == 1, "a throw in the hold still goes");
            Reset(); ThHomeRun(true); Ok(sBack == 1 && sThaw == 0, "trip home goes");
            Reset(); sSwitch = sOther; ThHomeRun(true); Ok(sBack == 1 && Household.ActiveHousehold == sHome, "switch on the way home: travellers selected again");
            Reset(); sSwitch = sOther; sSelects = false; ThHomeRun(true);
            Ok(sBack == 0 && sThaw == 1 && !Sims3.Gameplay.Visa.TravelUtil.PlayerMadeTravelRequest && StyledNotification.Shown.Count == 1, "selection fails on the way home: request cleared, thawed, told");
            Reset(); sSwitch = sOther; sSelectFails = 1; ThHomeRun(true); Ok(sBack == 1 && StyledNotification.Shown.Count == 0, "selection fails once on the way home: tried again");
            Reset(); sHomeThrows = 1; ThHomeRun(true); Ok(sBack == 1 && sThaw == 0 && StyledNotification.Shown.Count == 0, "trip home throws once: tried again");
            Reset(); sHomeThrows = 2; bool threw = false; try { ThHomeRun(true); } catch (InvalidOperationException) { threw = true; }
            Ok(threw && sBack == 0 && sThaw == 1 && !Sims3.Gameplay.Visa.TravelUtil.PlayerMadeTravelRequest && StyledNotification.Shown.Count == 1, "trip home throws twice: cleared, thawed, told");
            Reset(); sHomeThrows = 1; GameStates.IsTravelling = true; threw = false; try { ThHomeRun(true); } catch (InvalidOperationException) { threw = true; }
            Ok(threw && sBack == 0, "trip home throws with the world already changing: no second try");
            Reset(); sThrow = true; ThHooks.ThHomeAsk(true); Ok(sBack == 1 && StyledNotification.Shown.Count == 1, "a throw before the trip home warns and goes");
            Reset(); sWork = false; sThHome = Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(ThTripSign)); ThHooks.ThHomeAsk(true); Ok(sBack == 0 && Simulator.Tasks.Count == 1, "asked again with no lot out while the trip home is on its way: no second return");
            // the hold's own task destroyed: the waiter goes on as from a stuck hold, the reset goes on up
            Reset(); sReset = sThBusy = true; bool cut = false; try { ThTask(); } catch (ResetException) { cut = true; }
            Ok(cut && sThOk && !sThBusy && sUnmark == 1 && sNotice == 1 && sLoss == 1, "a reset of the hold task: waiter goes on, warned");
            Reset(); sReset = sThBusy = CloudedCore.TripWait = true; CloudedCore.Starts = 0; try { ThTask(); } catch (ResetException) { }
            Ok(CloudedCore.Starts == 1, "a reset of the hold task: the trip save starts a fresh quiet window");
            Reset(); sReset = sThBusy = true; CloudedCore.TripWait = false; CloudedCore.Starts = 0; try { ThTask(); } catch (ResetException) { }
            Ok(CloudedCore.Starts == 0 && !CloudedCore.TripWait, "a reset of the hold task: no short wait switched on where there was none");
            Reset(); sReset = true; ThFallStart(); cut = false; try { Simulator.Tasks[0].Run(); } catch (ResetException) { cut = true; }
            Ok(cut && sThOk && !sThBusy && sFreeze == 1 && sLoss == 1 && sNotice == 1, "a reset of the fallback hold: frozen for the trip, warned");
            Reset(); ThOnce("x"); Ok(sLoss == 1, "a caller that cannot wait is warned");

            Reset(); sThTrGap = true; ThFallback(); Ok(Simulator.Tasks.Count == 1, "missing hook: a new request starts the fallback");
            Reset(); sThTrGap = true; sThBusy = true; sThTask = Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(ThTripSign)); ThFallStart(); Ok(Simulator.Tasks.Count == 1, "a hold runs: no second one");
            Reset(); ThFallStart(); Ok(sThBusy && sThTask.V == sThFall.V, "GoHook's wait joins the fallback"); Simulator.Tasks[0].Run(); Ok(!sThBusy && sHolds == 1 && sFreeze == 1, "the fallback holds, freezes, ends");

            string no = "";
            Reset(); sThHooks["Traveler go"] = false; ThTrHooks.BoardHook(sHome, null, WorldName.China, false, ref no); Ok(Simulator.Tasks.Count == 1, "boarding without the trip hook has a page-in");
            Reset(); sThHooks["Traveler go"] = true; sThTrGap = true; ThTrHooks.BoardHook(sHome, null, WorldName.China, false, ref no);
            Ok(Simulator.Tasks.Count == 0 && sThBoarded, "boarding with the trip hook waits for it");
            Sims3.Gameplay.Utilities.SimClock.Now += 4f; Sims3.Gameplay.Visa.TravelUtil.PlayerMadeTravelRequest = false; ThFallback();
            Ok(!sThBoarded, "the boarding of a trip that never came expires");
            Sims3.Gameplay.Visa.TravelUtil.PlayerMadeTravelRequest = true; ThFallback(); Ok(Simulator.Tasks.Count == 1, "the next request is not swallowed");

            Console.WriteLine("travelhold traveler " + (sN - sBad) + "/" + sN + (sBad == 0 ? " ok" : ""));
            return sBad == 0 ? 0 : 1;
        }
    }
}
