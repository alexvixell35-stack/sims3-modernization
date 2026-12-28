using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // finslice (docs/2982, on): the game's finalizer task lets go of a few objects a step, not of all at once.
    //
    // [verified, decompiled] Every animation state machine, effect and event queue that the collector finds dead goes on FinalizerQueue's list,
    // and FinalizerTask empties the whole list in one step. The dear part is the native release of a state machine (SACS_ReleaseDriverImpl).
    // With the switch on the task stops after 2.5 ms and goes on in the next step. Whoever else empties the list (the end of the world) gets
    // the game's body. An object whose release throws is dropped and noted; the game's loop lost the rest of the list, and the task with it.
    public static partial class Fixes
    {
        const long kFinUs = 2500;
        static readonly int kSwFinSlice = SwSlot("finslice");
        static FieldInfo sFinList, sFinTask;
        static StopWatch sFinWatch;
        static int sFinThrew;

        internal static void ApplyFinSlice()
        {
            Type queue = typeof(FinalizerTask).Assembly.GetType("Sims3.SimIFace.FinalizerQueue");
            sFinList = queue == null ? null : queue.GetField("mFinalizerList", kInstAll);
            sFinTask = typeof(FinalizerTask).GetField("sInstance", BindingFlags.Static | BindingFlags.NonPublic);
            if (sFinList == null || sFinList.FieldType != typeof(LinkedList<IDisposable>) || sFinTask == null) { AppliedLog().Add("finslice: FinalizerQueue.mFinalizerList not found, off"); return; }
            Patch(queue, "DisposeAll", Type.EmptyTypes, typeof(FinSliceHook), "DisposeHook", "DisposeOrig");
        }

        public class FinSliceHook
        {
            public void DisposeHook()
            {
                Task own = SwOn(kSwFinSlice) ? sFinTask.GetValue(null) as Task : null;
                if (own == null || !Simulator.CurrentTask.IsValid || Simulator.CurrentTask.Value != own.ObjectId.Value) { DisposeOrig(); return; }
                if (sFinWatch == null) sFinWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                sFinWatch.Restart();
                int n = 0;
                LinkedList<IDisposable> list;
                // read again after each sleep: DisposeOrig swaps the list
                while ((list = (LinkedList<IDisposable>)sFinList.GetValue(this)) != null && list.Count > 0)
                {
                    do
                    {
                        IDisposable d = list.First.Value;
                        list.RemoveFirst();
                        try { d.Dispose(); }
                        catch (ResetException) { throw; }
                        catch (Exception e) { if (sFinThrew++ < 10) DiagLine("finslice: " + d.GetType().Name + " threw " + e.GetType().Name + ": " + e.Message); }
                    }
                    while (list.Count > 0 && ((++n & 3) != 0 || sFinWatch.GetElapsedTime() < kFinUs));
                    if (list.Count == 0) break;
                    Simulator.Sleep(0u);
                    sFinWatch.Restart();
                }
            }
            public void DisposeOrig() { } // receives FinalizerQueue.DisposeAll
        }
    }
}
