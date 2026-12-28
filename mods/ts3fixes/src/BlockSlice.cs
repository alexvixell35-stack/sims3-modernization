using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2970: two background loops of EA's that ran in one go, now with a pause after every 5 ms of work.
    //
    // storyslice (kStorySlice): StoryProgressionService.TryOneAction sleeps before it scores each candidate, but makes the candidates
    // (Demographics.GenerateActions: 10 draws x 5 actions, each a scan over the Sims in town) without a pause. SpGenerate is EA's loop with a
    // pause between two candidates. EA uses the same collected numbers across its later sleeps and asks IsValid again before it executes, so an
    // older candidate is a case it handles. Only the service's own round pauses. Called from BSpTryHook (Batch588Logic.cs): needs sprecheck.
    //
    // alarmslice (kAlarmSlice): AlarmManager.Simulate runs every due alarm of a lot in one go, inside that lot's task. The pause sits in
    // PriorityQueue.Count, which EA's loop reads before it takes the next alarm: it holds nothing there and reads the queue again afterwards.
    // Alarm callbacks sleep already (docs/141), so the task may. Around it: FhAlarmHook (FarHold.cs).
    public static partial class Fixes
    {
        const uint kBslUs = 5000;

        static readonly MethodInfo sSslBad = typeof(Demographics).GetMethod("GetBadDemographic", kInstAll);
        static readonly FieldInfo sSslDraws = typeof(Demographics).GetField("kNumDemographicDraws", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sSslEach = typeof(Demographics).GetField("kNumActionsPerDemographic", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static int sSslPauses;

        static List<StoryAction> SpGenerate(Demographics demo, bool ignore)
        {
            if (ignore || !ShortcutOn("storyslice") || sSslBad == null || sSslDraws == null || sSslEach == null) return demo.GenerateActions(ignore);
            Simulator.Sleep(0u);  // after Collect
            List<StoryAction> list = new List<StoryAction>();
            float[] weights = new float[demo.DemographicList.Count];
            for (int i = 0; i < weights.Length; i++) weights[i] = 1f;
            int draws = (int)sSslDraws.GetValue(null), each = (int)sSslEach.GetValue(null);
            uint t0 = SrcNowUs();
            for (int j = 0; j < draws; j++)
            {
                Demographics.Demographic bad = (Demographics.Demographic)sSslBad.Invoke(demo, new object[] { weights, ignore });
                if (bad == null || !bad.IsEnabledInOptions()) continue;
                for (int k = 0; k < each; k++)
                {
                    StoryAction a = bad.GetActionItem();
                    if (a != null && a.IsValid()) list.Add(a);
                    if (unchecked(SrcNowUs() - t0) < kBslUs) continue;
                    sSslPauses++;
                    Simulator.Sleep(0u);
                    t0 = SrcNowUs();
                }
            }
            return list;
        }

        static readonly int kSlAlarmSlice = SwSlot("alarmslice");
        static object sAlsQueue;       // the queue whose Simulate runs; a pause of one lot leaves room for another's
        static ObjectGuid sAlsTask;
        static uint sAlsT0;
        static long sAlsTick;
        static int sAlsPauses;
        static FieldInfo sAlsQueueF;

        static void ApplyAlarmSlice()
        {
            sAlsQueueF = typeof(AlarmManager).GetField("mTimerQueue", kInstAll);
            if (sAlsQueueF == null || !sFhIn) { AppliedLog().Add("alarmslice: AlarmManager.mTimerQueue or its Simulate hook not found, alarms run in one go"); sAlsQueueF = null; return; }
            if (!Patch(typeof(Sims3.Collections.PriorityQueue), "get_Count", Type.EmptyTypes, typeof(AlsCountHook), "CountHook", "CountOrig")) sAlsQueueF = null;
        }

        // around AlarmManager.Simulate; false = run it as it is
        static bool AlsBegin(object manager)
        {
            if (sAlsQueueF == null || !SwOn(kSlAlarmSlice) || !Simulator.CheckYieldingContext(false)) return false;
            AlsOwn(sAlsQueueF.GetValue(manager));
            return true;
        }

        static void AlsOwn(object queue)
        {
            sAlsQueue = queue; sAlsTask = Simulator.CurrentTask; sAlsTick = Simulator.TicksElapsed(); sAlsT0 = SrcNowUs();
        }

        static void AlsEnd() { if (sAlsQueue != null && Simulator.CurrentTask == sAlsTask) sAlsQueue = null; }

        public class AlsCountHook
        {
            public int CountHook()
            {
                if (sAlsQueue != null && (object)this == sAlsQueue && Simulator.CurrentTask == sAlsTask) AlsCheck(this);
                return CountOrig();
            }
            public int CountOrig() { return 0; }  // receives PriorityQueue.Count's original header
        }

        static void AlsCheck(object queue)
        {
            if (Simulator.TicksElapsed() == sAlsTick)  // else the last alarm slept
            {
                if (unchecked(SrcNowUs() - sAlsT0) < kBslUs) return;
                sAlsPauses++;
                Simulator.Sleep(0u);
            }
            AlsOwn(queue);
        }
    }
}
