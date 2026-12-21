using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/938 §6 taskloopguard / taskloopsim (tunings kTaskLoopGuard / kTaskLoopSim, both off). Siblings of autmgrguard found by
    // the semgrep rule task-loop-reset-only: a service task whose Simulate is try { while (true) { ... } } catch (ResetException),
    // with no handler for anything else. [verified, decompiled] ScriptProxy.Simulate resets and rethrows any other exception
    // (ScriptErrorWindow.DisplayScriptError returns false in the shipped game), so one exception from one item ends that system
    // for the session: role filling (RoleManagerTask: bartenders, bouncers, servers, vendors), ambient traffic and food trucks,
    // the ice-cream truck, delayed disposal (FinalizerTask; the rest of that batch is never disposed), the reference watchdog
    // (idle in release builds: its RegisterObject is debug-only), UI feedback balloons, map tags and tooltips (MapTagController's private
    // MapTagVisibilityUpdate is left out: no typeof for a private nested type in the swap audit, and its loop ends on its own); taskloopsim: one
    // Sim's SimUpdate (environment, blend shapes, LOD hide), so that Sim's update stops.
    // None of these loops has code before its while (true) [verified], so running Simulate again is the loop's next pass.
    // Fix: Simulate's hook runs the game's Simulate; on a non-reset exception it logs, sleeps 1, 2, 4 ... 60 sim-minutes and runs
    // it again; after 10 caught exceptions on one task (AutGuardCore.TaskLoopSleepMinutes) it gives up and rethrows (EA's end), so a
    // loop that throws every pass costs at most 10 restarts. SimUpdate gives up at once when its Sim is destroyed. ResetException is
    // never caught. Off: the exception goes on as in EA.
    // Counters: 6093 roles, 6094 traffic + ice cream, 6095 finalizer + watchdog, 6096 SimUpdate, 6097 UI, 6098 gave up, 6099 not
    // patched; lines 6067, errors 6066 (shared with AutGuard.cs); 26054 taskloopguard would, 26055 taskloopsim would (a loop's
    // exception went on to EA's end with the switch off: counted in the catch before the rethrow, read-only).
    // Forced repros taskloopguard-force / taskloopsim-force: TaskLoopCheck below.
    public static partial class Fixes
    {
        static readonly ThrowMemo sTlgThrows = new ThrowMemo(4096);
        static FieldInfo sTlgSimField;

        static void ApplyTaskLoopGuard()
        {
            sTlgSimField = typeof(SimUpdate).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic);
            TlgNote(Patch(typeof(Sims3.Gameplay.Roles.RoleManagerTask), "Simulate", Type.EmptyTypes, typeof(TlgRoleHook), "LoopHook", "LoopOrig"), "roles");
            TlgNote(Patch(typeof(Sims3.Gameplay.Objects.Vehicles.TrafficManager.UpdateTrafficTask), "Simulate", Type.EmptyTypes, typeof(TlgTrafficHook), "LoopHook", "LoopOrig"), "traffic");
            TlgNote(Patch(typeof(Sims3.Gameplay.Objects.Vehicles.IceCreamTruckManager.UpdateIceCreamTruckTask), "Simulate", Type.EmptyTypes, typeof(TlgIceCreamHook), "LoopHook", "LoopOrig"), "icecream");
            TlgNote(Patch(typeof(Sims3.SimIFace.FinalizerTask), "Simulate", Type.EmptyTypes, typeof(TlgFinalizerHook), "LoopHook", "LoopOrig"), "finalizer");
            TlgNote(Patch(typeof(Sims3.Gameplay.Utilities.ReferenceWatchdog), "Simulate", Type.EmptyTypes, typeof(TlgWatchdogHook), "LoopHook", "LoopOrig"), "refwatchdog");
            TlgNote(Patch(typeof(Sims3.Gameplay.Actors.SimUpdate), "Simulate", Type.EmptyTypes, typeof(TlgSimUpdateHook), "LoopHook", "LoopOrig"), "simupdate");
            TlgNote(Patch(typeof(Sims3.UI.FeedbackBalloonManager), "Simulate", Type.EmptyTypes, typeof(TlgBalloonHook), "LoopHook", "LoopOrig"), "balloons");
            TlgNote(Patch(typeof(Sims3.UI.MapTagController), "Simulate", Type.EmptyTypes, typeof(TlgMapTagHook), "LoopHook", "LoopOrig"), "maptags");
            TlgNote(Patch(typeof(Sims3.UI.TooltipManager), "Simulate", Type.EmptyTypes, typeof(TlgTooltipHook), "LoopHook", "LoopOrig"), "tooltips");
        }

        static void TlgNote(bool ok, string name)
        {
            if (!ok)
            {
                PatchCounters()[6099]++;
                AppliedLog().Add("taskloopguard: " + name + " Simulate not patched");
            }
        }

        // sim-minutes to sleep before the loop runs again, or -1: let the exception go on (switch off, or given up)
        static int TlgCaught(int family, string name, object task, Exception e)
        {
            if (!ShortcutOn(family == 3 ? "taskloopsim" : "taskloopguard")) { PatchCounters()[family == 3 ? 26055 : 26054]++; return -1; }  // would: EA's end
            int[] c = PatchCounters();
            c[6093 + family]++;
            int min = AutGuardCore.TaskLoopSleepMinutes(sTlgThrows.Hit(task));
            if (family == 3 && min >= 0)
            {
                try
                {
                    Sim s = sTlgSimField != null ? sTlgSimField.GetValue(task) as Sim : null;
                    if (s == null || s.HasBeenDestroyed) min = -1;
                }
                catch (Exception) { c[6066]++; }
            }
            if (min < 0) c[6098]++;
            AgLog("taskloopguard: " + name + " " + e.GetType().Name + ": " + e.Message + " [" + AgFrame(e) + "], "
                + (min < 0 ? "gave up (EA's end of the task)" : "runs again in " + min + " sim-min"));
            return min;
        }

        public class TlgRoleHook
        {
            public void LoopHook()
            {
                while (true)
                {
                    try { LoopOrig(); return; }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        int min = TlgCaught(0, "roles", this, e);
                        if (min < 0) throw;  // switch off or given up: EA's end of the task
                        Simulator.Sleep((uint)SimClock.ConvertToTicks(min, TimeUnit.Minutes));
                    }
                }
            }
            public void LoopOrig() { } // receives roles's Simulate original header
        }

        public class TlgTrafficHook
        {
            public void LoopHook()
            {
                while (true)
                {
                    try { LoopOrig(); return; }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        int min = TlgCaught(1, "traffic", this, e);
                        if (min < 0) throw;  // switch off or given up: EA's end of the task
                        Simulator.Sleep((uint)SimClock.ConvertToTicks(min, TimeUnit.Minutes));
                    }
                }
            }
            public void LoopOrig() { } // receives traffic's Simulate original header
        }

        public class TlgIceCreamHook
        {
            public void LoopHook()
            {
                while (true)
                {
                    try { LoopOrig(); return; }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        int min = TlgCaught(1, "icecream", this, e);
                        if (min < 0) throw;  // switch off or given up: EA's end of the task
                        Simulator.Sleep((uint)SimClock.ConvertToTicks(min, TimeUnit.Minutes));
                    }
                }
            }
            public void LoopOrig() { } // receives icecream's Simulate original header
        }

        public class TlgFinalizerHook
        {
            public void LoopHook()
            {
                while (true)
                {
                    try { LoopOrig(); return; }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        int min = TlgCaught(2, "finalizer", this, e);
                        if (min < 0) throw;  // switch off or given up: EA's end of the task
                        Simulator.Sleep((uint)SimClock.ConvertToTicks(min, TimeUnit.Minutes));
                    }
                }
            }
            public void LoopOrig() { } // receives finalizer's Simulate original header
        }

        public class TlgWatchdogHook
        {
            public void LoopHook()
            {
                while (true)
                {
                    try { LoopOrig(); return; }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        int min = TlgCaught(2, "refwatchdog", this, e);
                        if (min < 0) throw;  // switch off or given up: EA's end of the task
                        Simulator.Sleep((uint)SimClock.ConvertToTicks(min, TimeUnit.Minutes));
                    }
                }
            }
            public void LoopOrig() { } // receives refwatchdog's Simulate original header
        }

        public class TlgSimUpdateHook
        {
            public void LoopHook()
            {
                while (true)
                {
                    try
                    {
                        if (sTlgInject != null && ReferenceEquals(sTlgInject, this)) { sTlgInject = null; throw new InvalidOperationException("taskloop check: injected"); }
                        LoopOrig(); return;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        int min = TlgCaught(3, "simupdate", this, e);
                        if (min < 0) throw;  // switch off or given up: EA's end of the task
                        Simulator.Sleep((uint)SimClock.ConvertToTicks(min, TimeUnit.Minutes));
                    }
                }
            }
            public void LoopOrig() { } // receives simupdate's Simulate original header
        }

        public class TlgBalloonHook
        {
            public void LoopHook()
            {
                while (true)
                {
                    try { LoopOrig(); return; }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        int min = TlgCaught(4, "balloons", this, e);
                        if (min < 0) throw;  // switch off or given up: EA's end of the task
                        Simulator.Sleep((uint)SimClock.ConvertToTicks(min, TimeUnit.Minutes));
                    }
                }
            }
            public void LoopOrig() { } // receives balloons's Simulate original header
        }

        public class TlgMapTagHook
        {
            public void LoopHook()
            {
                while (true)
                {
                    try { LoopOrig(); return; }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        int min = TlgCaught(4, "maptags", this, e);
                        if (min < 0) throw;  // switch off or given up: EA's end of the task
                        Simulator.Sleep((uint)SimClock.ConvertToTicks(min, TimeUnit.Minutes));
                    }
                }
            }
            public void LoopOrig() { } // receives maptags's Simulate original header
        }

        public class TlgTooltipHook
        {
            public void LoopHook()
            {
                while (true)
                {
                    try { LoopOrig(); return; }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        int min = TlgCaught(4, "tooltips", this, e);
                        if (min < 0) throw;  // switch off or given up: EA's end of the task
                        Simulator.Sleep((uint)SimClock.ConvertToTicks(min, TimeUnit.Minutes));
                    }
                }
            }
            public void LoopOrig() { } // receives tooltips's Simulate original header
        }

        // ---- forced checks (ts3agent reflect_call Ts3Fixes.Fixes.TaskLoopCheck) ----
        // taskloopguard-force, EA's own FinalizerTask loop: "finalizer" queues one IDisposable whose Dispose throws
        // (FinalizerTask.DelayFinalization, as EA's objects do); FinalizerTask.Simulate's while (true) runs mQueue.DisposeAll and
        // the throw leaves it (its catch is ResetException only). "probe" then queues a marker; "finalizerread": marker disposed =
        // the loop runs again (FIXED), not disposed = the task ended (BROKEN). "restore" (after an off arm or in cleanup): if the
        // marker was never disposed, a new FinalizerTask takes over the old queue (EA's StaticInitialize + the queue it held), so
        // the session keeps delayed disposal.
        // taskloopsim-force: "simupdate" starts a second SimUpdate for an NPC (as Sim.cs does) whose first pass throws once
        // (injected in the hook, before EA's loop; the restart path is the one a real throw takes); "simupdateread": the task's
        // mLastTime moved (EA's loop ran after the restart) = FIXED, still where it was = the task ended (BROKEN); then the extra
        // task is destroyed. "result": the counter line per switch (also to the log).
        static object sTlgInject;
        static TlgMarker sTlgMarker;
        static object sTlgFinal;           // the FinalizerTask the check ran on
        static SimUpdate sTlgSimTask;
        static ObjectGuid sTlgSimId = ObjectGuid.InvalidObjectGuid;
        static float sTlgSimT0;
        static int sTlgW0, sTlgF0;

        public class TlgThrower : IDisposable { public void Dispose() { throw new InvalidOperationException("taskloop check: throwing Dispose"); } }
        public class TlgMarker : IDisposable { public bool Done; public void Dispose() { Done = true; } }

        static string TlgOnOff(string sw) { return ShortcutOn(sw) ? "switch on" : "switch off"; }

        public static object TaskLoopCheck(string what)
        {
            int[] c = PatchCounters();
            const BindingFlags kS = BindingFlags.Static | BindingFlags.NonPublic, kI = BindingFlags.Instance | BindingFlags.NonPublic;
            if (what == "result")
            {
                string a = "taskloopguard result (" + TlgOnOff("taskloopguard") + "): would 26054=" + c[26054] + ", fixed 6093-6097=" + (c[6093] + c[6094] + c[6095] + c[6097])
                    + ", errors 6066=" + c[6066] + ", gave up 6098=" + c[6098] + ", not patched 6099=" + c[6099];
                string b = "taskloopsim result (" + TlgOnOff("taskloopsim") + "): would 26055=" + c[26055] + ", fixed 6096=" + c[6096] + ", errors 6066=" + c[6066];
                DiagLine(a); DiagLine(b);
                return a + "\n" + b;
            }
            if (what == "finalizer")
            {
                FieldInfo fi = typeof(FinalizerTask).GetField("sInstance", kS);
                sTlgFinal = fi != null ? fi.GetValue(null) : null;
                if (sTlgFinal == null) throw new InvalidOperationException("taskloopguard force: no FinalizerTask instance");
                sTlgW0 = c[26054]; sTlgF0 = c[6095]; sTlgMarker = null;
                if (!FinalizerTask.DelayFinalization(new TlgThrower())) throw new InvalidOperationException("taskloopguard force: DelayFinalization refused");
                return "taskloopguard force setup: throwing item queued on the FinalizerTask";
            }
            if (what == "probe")
            {
                sTlgMarker = new TlgMarker();
                FinalizerTask.DelayFinalization(sTlgMarker);
                return "taskloopguard force probe: marker queued";
            }
            if (what == "finalizerread")
            {
                if (sTlgMarker == null) throw new InvalidOperationException("taskloopguard force: run finalizer and probe first");
                bool done = sTlgMarker.Done;
                return "taskloopguard force (" + TlgOnOff("taskloopguard") + "): FinalizerTask marker " + (done ? "disposed (loop ran again)" : "not disposed (task ended)")
                    + ", deltas would " + (c[26054] - sTlgW0) + " fixed " + (c[6095] - sTlgF0) + "; verdict: " + (done ? "FIXED" : "BROKEN");
            }
            if (what == "restore")
            {
                if (sTlgMarker == null || sTlgMarker.Done) return "taskloopguard restore: not needed";
                FieldInfo fi = typeof(FinalizerTask).GetField("sInstance", kS);
                FieldInfo qi = typeof(FinalizerTask).GetField("mQueue", kI);
                if (fi == null || qi == null) throw new InvalidOperationException("taskloopguard restore: FinalizerTask fields not found");
                object old = fi.GetValue(null);
                FinalizerTask t = new FinalizerTask();
                if (old != null) qi.SetValue(t, qi.GetValue(old));
                fi.SetValue(null, t);
                Simulator.AddObject(t);
                sTlgMarker = null;
                return "taskloopguard restore: new FinalizerTask took over the queue";
            }
            if (what == "simupdate")
            {
                Sim npc = AgPickSim(false, null);
                if (npc == null) throw new InvalidOperationException("taskloopsim force: no NPC in the world");
                if (sTlgSimTask != null) TlgKillSimTask();
                sTlgW0 = c[26055]; sTlgF0 = c[6096];
                SimUpdate t = new SimUpdate(npc);
                FieldInfo lt = typeof(SimUpdate).GetField("mLastTime", kI);
                if (lt == null) throw new InvalidOperationException("taskloopsim force: SimUpdate.mLastTime not found");
                sTlgSimTask = t; sTlgSimT0 = (float)lt.GetValue(t);
                sTlgInject = t;
                sTlgSimId = Simulator.AddObject(t);
                return "taskloopsim force setup: second SimUpdate for npc " + npc.FullName + " started, first pass throws";
            }
            if (what == "simupdateread")
            {
                if (sTlgSimTask == null) throw new InvalidOperationException("taskloopsim force: run simupdate first");
                FieldInfo lt = typeof(SimUpdate).GetField("mLastTime", kI);
                float t1 = (float)lt.GetValue(sTlgSimTask);
                bool ran = t1 > sTlgSimT0, thrown = sTlgInject == null;
                TlgKillSimTask();
                return "taskloopsim force (" + TlgOnOff("taskloopsim") + "): injected throw " + (thrown ? "fired" : "not reached") + ", EA loop "
                    + (ran ? "ran after it" : "never ran (task ended)") + ", deltas would " + (c[26055] - sTlgW0) + " fixed " + (c[6096] - sTlgF0)
                    + "; verdict: " + (!thrown ? "NOBUG" : ran ? "FIXED" : "BROKEN");
            }
            return "taskloopcheck <finalizer|probe|finalizerread|restore|simupdate|simupdateread|result>";
        }

        static void TlgKillSimTask()
        {
            ObjectGuid id = sTlgSimId;
            sTlgSimTask = null; sTlgInject = null; sTlgSimId = ObjectGuid.InvalidObjectGuid;
            try { if (id != ObjectGuid.InvalidObjectGuid) Simulator.DestroyObject(id); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[6066]++; }
        }
    }
}
