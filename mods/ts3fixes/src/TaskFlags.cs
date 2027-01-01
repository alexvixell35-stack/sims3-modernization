using System;
using System.Collections.Generic;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // flagpertask (docs/12682), ON by default (a bug of our own). "One of our own calls is running" belongs to the script task that set it.
    // slotretry, blockeduse's way out, stairadj and unseenfbleave each kept one flag for the whole town so that the calls they make themselves are
    // not handled again. The calls wait (a walk, a fade, a plan on a route job), and in that time every other Sim's own failed walk was taken for
    // such a call and got no help. A flag set when the world was left stayed set for good.
    // The task's own mark is always kept here. TfRead gives the old flag the right answer for the running task just before it is read, so the
    // released bodies, in which a Sim can be saved asleep, stay as they are. Off: the old flag as it stands.
    // Nothing is saved. Counters: kTfl would (off: another Sim's call would be turned away) / done (on: it was not) / errors / then per place.
    public static partial class Fixes
    {
        const int kTfl = 122250, kTflPlace = kTfl + 3;
        const int kTfSlot = 0, kTfOut = 1, kTfStair = 2, kTfLeg = 3, kTfKinds = 4;

        static readonly Dictionary<ulong, bool>[] sTfMarks =
            { new Dictionary<ulong, bool>(), new Dictionary<ulong, bool>(), new Dictionary<ulong, bool>(), new Dictionary<ulong, bool>() };

        // The fronts of slotretry on this task's stack. Only under one may SlrDecide mark the task: a Sim saved asleep in the released
        // body wakes up with no front, and nobody would take his mark away.
        static UrTaskDepth sTfFronts = new UrTaskDepth();

        static void ApplyTaskFlags()
        {
            World.OnWorldQuitEventHandler -= TfWorldQuit;
            World.OnWorldQuitEventHandler += TfWorldQuit;
        }

        static void TfMark(int kind) { sTfMarks[kind][Simulator.CurrentTask.Value] = true; }
        static void TfClear(int kind) { sTfMarks[kind].Remove(Simulator.CurrentTask.Value); }

        // slotretry's fronts: in before the released body, out after it. True = this task was in its second tries already.
        static bool TfEnter()
        {
            ulong task = Simulator.CurrentTask.Value;
            if (sTfFronts.Enter(task) == 1) sTfMarks[kTfSlot].Remove(task);
            bool nested = sTfMarks[kTfSlot].ContainsKey(task);
            TfRead(kTfSlot, ref sSlrBusy);
            return nested;
        }
        static void TfLeave(bool nested)
        {
            sTfFronts.Exit(Simulator.CurrentTask.Value);
            if (!nested) TfClear(kTfSlot);
        }
        static void TfSlotTries() { if (sTfFronts.Depth(Simulator.CurrentTask.Value) > 0) TfMark(kTfSlot); }

        // UfPlan's depth count. Enter comes right before UfPlanBody, which reads sUfInLeg: the flag gets its answer here, so that no
        // frame of ours is added under the plan (docs/130 §11).
        sealed class TfPlanDepth
        {
            readonly UrTaskDepth mDepth = new UrTaskDepth();
            public int Enter(ulong task) { TfRead(kTfLeg, ref sUfInLeg); return mDepth.Enter(task); }
            public void Exit(ulong task) { mDepth.Exit(task); }
            public int Depth(ulong task) { return mDepth.Depth(task); }
        }

        // Does one of our own calls of this kind run in this task? flag: the old one for all; on: it gets this answer.
        static bool TfRead(int kind, ref bool flag)
        {
            Dictionary<ulong, bool> marks = sTfMarks[kind];
            if (!flag && marks.Count == 0) return false;
            bool mine = marks.ContainsKey(Simulator.CurrentTask.Value), other = marks.Count > (mine ? 1 : 0);
            int[] c = PatchCounters();
            if (!ShortcutOn("flagpertask"))
            {
                if (flag && !mine) { c[kTfl]++; c[kTflPlace + kind]++; }
                return flag;
            }
            if (other && !mine) { c[kTfl + 1]++; c[kTflPlace + kind]++; }
            flag = mine || (flag && !other);  // set and nobody's mark: another part of ours set it, believe it
            return flag;
        }

        // The tasks end with the world, without their finally.
        static void TfWorldQuit(object sender, EventArgs e)
        {
            try
            {
                foreach (Dictionary<ulong, bool> marks in sTfMarks) marks.Clear();
                sTfFronts = new UrTaskDepth();
                if (ShortcutOn("flagpertask")) sSlrBusy = sBuBusy = sSnrBusy = sUfInLeg = false;
            }
            catch (Exception) { PatchCounters()[kTfl + 2]++; }
        }
    }
}
