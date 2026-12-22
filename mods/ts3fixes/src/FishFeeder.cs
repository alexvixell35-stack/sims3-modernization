using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // fishfeeder (tuning kFishFeeder, ON by default, restores EA intent; docs/2129).
    //
    // [verified, decompiled FishBowlBase.FeedAutonomously, GameObject.AddOrResetAlarm] The autonomous "feed fish"
    // interaction keeps one global feeder: static sFeeder (set in Run) and static sClearFeederAlarmHandle (a 60 minute
    // NeverPersisted alarm owned by the bowl that was fed; its callback clears both). The autonomous Test refuses every
    // other Sim while sFeeder is set. Neither static is cleared at world quit, and the alarm dies with its bowl or with
    // the world:
    //   - a reload within the session, or selling / replacing that bowl inside the hour, leaves sFeeder set for good;
    //   - Test then fails for every other Sim (in every household), and when the feeder itself feeds again,
    //     AddOrResetAlarm only calls SetNewAlarmTime on the dead handle (a no-op), so no new alarm is ever added.
    //   Nobody else feeds fish on their own until the game is restarted.
    // Fix: both statics are cleared at world quit. In the autonomous Test, before EA's body, a stale state is cleared
    // (what EA's own ClearFeeder callback does): the feeder Sim is destroyed, or the handle names no live ClearFeeder
    // alarm any more.
    //
    // Counters: [28830] would (switch off: stale state at Test, or statics set at quit), [28831] stale state cleared at
    // Test, [28832] statics cleared at quit, [28833] errors.
    public static partial class Fixes
    {
        const int kFbfWould = 28830, kFbfCleared = 28831, kFbfQuit = 28832, kFbfErrors = 28833;
        static readonly Type sFbfType = typeof(FishBowlBase).GetNestedType("FeedAutonomously", BindingFlags.NonPublic);
        static readonly Type sFbfDef = sFbfType == null ? null : sFbfType.GetNestedType("AutonomousDefinition", BindingFlags.NonPublic);
        static readonly FieldInfo sFbfFeeder = sFbfType == null ? null : sFbfType.GetField("sFeeder", kStaticAll);
        static readonly FieldInfo sFbfHandle = sFbfType == null ? null : sFbfType.GetField("sClearFeederAlarmHandle", kStaticAll);
        static readonly FieldInfo sFbfTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
        static readonly Type sFbfTimerType = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic);
        static readonly FieldInfo sFbfCallBack = sFbfTimerType == null ? null : sFbfTimerType.GetField("CallBack", kInstAll);
        delegate bool FbfTestFn(Sim a, FishBowlBase target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        static readonly Type[] kFbfTestArgs = new Type[] { typeof(Sim), typeof(FishBowlBase), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
        static bool sFbfHooked;
        static int[] sFbfC0;
        static int sFbfStage;
        static Sim sFbfActor;

        static void ApplyFishFeeder()
        {
            if (!ShortcutOn("fishfeeder")) return;
            if (sFbfDef == null || sFbfFeeder == null || sFbfHandle == null || sFbfTimers == null || sFbfCallBack == null)
            {
                AppliedLog().Add("fishfeeder: not found: FishBowlBase.FeedAutonomously statics / AutonomousDefinition or AlarmManager.mTimers (EA's code stays)");
                return;
            }
            Patch(sFbfDef, "Test", kFbfTestArgs, typeof(FbfTestHook), "TestHook", "TestOrig");
            if (sFbfHooked) return;
            sFbfHooked = true;
            World.OnWorldQuitEventHandler += FbfWorldQuit;
        }

        // Pure (also used by the check): is the feeder state stale?
        internal static bool FbfStale(bool feederSet, bool feederGone, bool handleSet, bool alarmLive)
        {
            return (feederSet && feederGone) || (handleSet && !alarmLive);
        }

        // Does `m` hold a ClearFeeder alarm under `h`?
        static bool FbfHolds(AlarmManager m, AlarmHandle h)
        {
            IDictionary timers = m == null ? null : sFbfTimers.GetValue(m) as IDictionary;
            IList list = timers == null || !timers.Contains(h) ? null : timers[h] as IList;
            if (list == null) return false;
            foreach (object t in list)
            {
                Delegate cb = t == null ? null : sFbfCallBack.GetValue(t) as Delegate;
                if (cb != null && cb.Method.Name == "ClearFeeder" && cb.Method.DeclaringType == sFbfType) return true;
            }
            return false;
        }

        // The alarm is added by the fed bowl (its lot's alarm manager, or the global one when it has no lot).
        static bool FbfAlarmLive(AlarmHandle h, Sim feeder, FishBowlBase target)
        {
            if (target != null && target.LotCurrent != null && FbfHolds(target.LotCurrent.AlarmManager, h)) return true;
            if (feeder != null && !feeder.HasBeenDestroyed)
            {
                if (feeder.LotHome != null && FbfHolds(feeder.LotHome.AlarmManager, h)) return true;
                if (feeder.LotCurrent != null && FbfHolds(feeder.LotCurrent.AlarmManager, h)) return true;
            }
            return FbfHolds(AlarmManager.Global, h);
        }

        // Before EA's autonomous Test. Returns what it did (for the check's line).
        static string FbfBeforeTest(Sim a, FishBowlBase target)
        {
            Sim feeder = sFbfFeeder.GetValue(null) as Sim;
            AlarmHandle h = (AlarmHandle)sFbfHandle.GetValue(null);
            bool handleSet = h != AlarmHandle.kInvalidHandle;
            if (feeder == null && !handleSet) return "no feeder";
            if (feeder != null && feeder == a && !handleSet) return "own feed";   // set by this Sim's Run, no alarm yet
            bool gone = feeder != null && feeder.HasBeenDestroyed;
            if (!FbfStale(feeder != null, gone, handleSet, handleSet && FbfAlarmLive(h, feeder, target))) return "feeder live";
            if (!ShortcutOn("fishfeeder")) { PatchCounters()[kFbfWould]++; return "stale feeder left"; }
            sFbfFeeder.SetValue(null, null);
            sFbfHandle.SetValue(null, AlarmHandle.kInvalidHandle);
            PatchCounters()[kFbfCleared]++;
            return "stale feeder cleared";
        }

        static void FbfWorldQuit(object sender, EventArgs e)
        {
            try
            {
                if (sFbfFeeder.GetValue(null) == null && (AlarmHandle)sFbfHandle.GetValue(null) == AlarmHandle.kInvalidHandle) return;
                if (!ShortcutOn("fishfeeder")) { PatchCounters()[kFbfWould]++; return; }
                sFbfFeeder.SetValue(null, null);
                sFbfHandle.SetValue(null, AlarmHandle.kInvalidHandle);
                PatchCounters()[kFbfQuit]++;
            }
            catch (Exception) { PatchCounters()[kFbfErrors]++; }
        }

        // FishBowlBase.FeedAutonomously.AutonomousDefinition.Test (autonomy only: EA's Test refuses a player's order itself).
        public class FbfTestHook
        {
            public bool TestHook(Sim a, FishBowlBase target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                if (isAutonomous)
                {
                    try { FbfBeforeTest(a, target); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kFbfErrors]++; }
                }
                return TestOrig(a, target, isAutonomous, ref cb);
            }
            public bool TestOrig(Sim a, FishBowlBase target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; } // receives EA's Test
        }

        static void FbfNoop() { }

        // FishFeederCheck run|result|setup|trigger|read.
        //   setup / trigger / read: the forced repro (fishfeeder-force). setup sets sFeeder to another Sim and the handle
        //     to an alarm that was added and removed again (what a sold bowl or a reload leaves); trigger runs the step
        //     the autonomous Test runs first, for the active Sim (through EA's swapped Test when the lot has a fish bowl);
        //     read: BROKEN = the other Sim is still the feeder (EA's Test refuses everyone else), FIXED = cleared. Both
        //     statics are back at EA's initial values afterwards.
        public static object FishFeederCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("fishfeeder");
            string sw = "switch " + (on ? "on" : "off");
            string counters = "would 28830=" + c[kFbfWould] + ", fixed 28831=" + c[kFbfCleared] + ", quit 28832=" + c[kFbfQuit] + ", errors 28833=" + c[kFbfErrors];
            try
            {
                if (what == "result")
                {
                    string line = "fishfeeder result (" + sw + "): " + counters;
                    DiagLine(line);
                    return line;
                }
                if (what == "run")
                {
                    bool rows = FbfStale(true, true, false, false) && FbfStale(true, false, true, false) && !FbfStale(true, false, true, true)
                        && !FbfStale(true, false, false, false) && FbfStale(false, false, true, false) && !FbfStale(false, false, false, false);
                    return "fishfeeder check (" + sw + "): rows=" + rows + "; hooks=" + EpSwapCount(typeof(FbfTestHook)) + "/1; verdict: "
                        + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
                }
                if (sFbfDef == null || sFbfFeeder == null || sFbfHandle == null || sFbfTimers == null || sFbfCallBack == null || AlarmManager.Global == null)
                    return "fishfeeder force " + what + " refused: FeedAutonomously or AlarmManager members not found";
                if (what == "setup")
                {
                    sFbfActor = Sim.ActiveActor;
                    if (sFbfActor == null) return "fishfeeder force setup refused: no active Sim";
                    Sim other = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != sFbfActor && !s.HasBeenDestroyed) { other = s; break; }
                    if (other == null) return "fishfeeder force setup refused: no second Sim in the world";
                    AlarmHandle dead = AlarmManager.Global.AddAlarm(1f, TimeUnit.Days, FbfNoop, "fishfeeder force", AlarmType.NeverPersisted, null);
                    AlarmManager.Global.RemoveAlarm(dead);
                    sFbfFeeder.SetValue(null, other);
                    sFbfHandle.SetValue(null, dead);
                    sFbfC0 = (int[])c.Clone();
                    sFbfStage = 1;
                    return "fishfeeder force setup, " + sw + ": feeder is another Sim, its clear alarm is gone (as after a sold bowl or a reload)";
                }
                if (what == "trigger")
                {
                    if (sFbfStage != 1) return "fishfeeder force trigger refused: run setup first";
                    FishBowlBase[] bowls = Sims3.Gameplay.Queries.GetObjects<FishBowlBase>();
                    string how;
                    if (bowls != null && bowls.Length > 0 && EpSwapCount(typeof(FbfTestHook)) == 1)
                    {
                        object def = sFbfType.GetField("AutonomousSingleton", kStaticAll).GetValue(null);
                        GreyedOutTooltipCallback cb = null;
                        FbfTestFn fn = (FbfTestFn)Delegate.CreateDelegate(typeof(FbfTestFn), def, sFbfDef.GetMethod("Test", kInstAll, null, kFbfTestArgs, null));  // bind-ok: the hooked EA Test; MethodInfo.Invoke on a swapped body throws TargetException
                        fn(sFbfActor, bowls[0], true, ref cb);
                        how = "EA's autonomous Test on a fish bowl";
                    }
                    else { how = "the Test's first step (no fish bowl in the world): " + FbfBeforeTest(sFbfActor, null); }
                    sFbfStage = 2;
                    return "fishfeeder force trigger, " + sw + ": " + how;
                }
                if (what == "read")
                {
                    if (sFbfStage != 2) return "fishfeeder force read refused: run setup and trigger first";
                    object feeder = sFbfFeeder.GetValue(null);
                    bool handleSet = (AlarmHandle)sFbfHandle.GetValue(null) != AlarmHandle.kInvalidHandle;
                    int would = c[kFbfWould] - sFbfC0[kFbfWould], cleared = c[kFbfCleared] - sFbfC0[kFbfCleared], err = c[kFbfErrors] - sFbfC0[kFbfErrors];
                    string verdict = feeder != null && feeder != sFbfActor && would > 0 ? "BROKEN" : on && feeder == null && !handleSet && cleared > 0 ? "FIXED" : "NOBUG";
                    sFbfFeeder.SetValue(null, null);
                    sFbfHandle.SetValue(null, AlarmHandle.kInvalidHandle);
                    sFbfStage = 0; sFbfActor = null;
                    return "fishfeeder force (" + sw + "): feeder " + (feeder == null ? "cleared" : "still the other Sim") + ", handle " + (handleSet ? "still the dead alarm" : "cleared")
                        + "; deltas would 28830=" + would + ", fixed 28831=" + cleared + ", errors 28833=" + err + "; verdict: " + verdict;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kFbfErrors]++; return "fishfeeder " + what + " error " + e.GetType().Name + ": " + e.Message; }
            return "fishfeeder <run|result|setup|trigger|read>";
        }
    }
}
