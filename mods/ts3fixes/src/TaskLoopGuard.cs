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
    // patched; lines 6067, errors 6066 (shared with AutGuard.cs).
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
            if (!ShortcutOn(family == 3 ? "taskloopsim" : "taskloopguard")) return -1;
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
                    try { LoopOrig(); return; }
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
    }
}
