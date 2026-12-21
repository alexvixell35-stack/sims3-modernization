using System;
using System.Reflection;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Moodlet grid once per frame, switch "buffgridtick" (tuning kBuffGridTick, default OFF since 1218; was ON in v0.3.5). Every buff add or remove on the
    // selected Sim runs BuffManager.BuffsChanged -> SimInfo.OnBuffsChanged -> HudModel.UpdateSimInfo -> SimDisplay.OnBuffsChanged ->
    // PopulateBuffGrid, at once and inside the caller: one HUDMoodletGridCell layout load per moodlet, 4-7 ms a change on
    // Baseline-BP-Spring (AlcoholDrinkCost, 2026-12-12). Code that swaps one moodlet for another (remove + add) rebuilds twice
    // in the same frame, and the buffgrid switch (UiCaches.cs) cannot help: the moodlet set changed. With this switch on,
    // SimDisplay.OnBuffsChanged queues one task for the next simulator frame and later calls in the same frame only update the
    // SimInfo it will show; the task runs the game's own buffs update for that SimInfo once (HudModel.UpdateSimInfo with
    // BuffsChange, which reads the Sim's buffs again and calls SimDisplay.OnBuffsChanged), so the game's "is this still the
    // selected Sim" test decides. (Calling the private OnBuffsChanged by reflection fails in game: TargetException, bgt-1212b.) Other PopulateBuffGrid callers (a Sim switch, a panel opening) stay immediate. The task runs
    // while the game is paused too (a simulator task, not an alarm). Counters [kBgtQueued] rebuilds queued, [kBgtFolded]
    // calls folded into a queued one, [kBgtFailed] queued rebuilds that threw, found no HudModel, or had not run 250 ms
    // after they were queued (the grid is then rebuilt at once on the next change).
    public static partial class Fixes
    {
        const int kBgtQueued = 9283, kBgtFolded = 9284, kBgtFailed = 9285;  // contributor block 9200-9999 (registry, #1054)
        const uint kBgtStaleUs = 250000;  // a queued rebuild older than this (real time) is not folded onto (ChangedHook)
        static bool sBuffGridTickReady;
        static string sBgtLastError;  // the last queued rebuild's exception, for BuffGridTickCheck

        static void ApplyBuffGridTick()
        {
            sBuffGridTickReady = Patch(typeof(SimDisplay), "OnBuffsChanged", new Type[] { typeof(SimInfo) }, typeof(BuffGridTickHook), "ChangedHook", "ChangedOrig");
            if (!sBuffGridTickReady) AppliedLog().Add("BuffGridTick: off");
        }

        public class BuffGridTickHook
        {
            static SimInfo sInfo;         // the SimInfo the queued task updates (the last one this frame)
            static ObjectGuid sTask;      // the queued task: a world quit kills it unrun, so a plain "queued" flag would stay set and the panel would never rebuild again
            static bool sRunning;
            static uint sQueuedUs;        // real time the queued task was added

            public void ChangedHook(SimInfo info)
            {
                if (sRunning || !sBuffGridTickReady || !ShortcutOn("buffgridtick")) { ChangedOrig(info); return; }
                int[] c = PatchCounters();
                if (TaskAlive(sTask))
                {
                    // Fold only onto a task queued less than kBgtStaleUs ago. A task that has not run by then (held, skipped or
                    // stuck) is dropped and the grid is rebuilt now, so the panel never waits for it (stale moodlets, 1218).
                    if (unchecked(SrcNowUs() - sQueuedUs) < kBgtStaleUs) { sInfo = info; c[kBgtFolded]++; return; }
                    sTask = ObjectGuid.InvalidObjectGuid;
                    sInfo = null;
                    c[kBgtFailed]++;
                    sBgtLastError = "queued rebuild did not run within " + (kBgtStaleUs / 1000) + " ms; rebuilt at once";
                    ChangedOrig(info);
                    return;
                }
                sInfo = info;
                c[kBgtQueued]++;
                sQueuedUs = SrcNowUs();
                sTask = Simulator.AddObject(new LoopTask(Run));
            }

            static void Run()
            {
                SimInfo i = sInfo;
                if (i == null) return;  // dropped by ChangedHook (it rebuilt at once) or already run
                sInfo = null; sTask = ObjectGuid.InvalidObjectGuid;
                // the model SimInfo.OnBuffsChanged itself calls, through the interface (a cast to the gameplay HudModel would
                // drop the rebuild silently if the model is another IHudModel)
                IHudModel hm = Sims3.Gameplay.UI.Responder.Instance == null ? null : Sims3.Gameplay.UI.Responder.Instance.HudModel;
                if (hm == null) { PatchCounters()[kBgtFailed]++; sBgtLastError = "no HudModel"; return; }
                sRunning = true;
                try { hm.UpdateSimInfo(i, SimUpdateContext.BuffsChange); }  // -> SimDisplay.OnBuffsChanged -> ChangedHook, which passes it on while sRunning
                catch (Exception e)
                {
                    PatchCounters()[kBgtFailed]++;
                    Exception x = e.InnerException ?? e;
                    sBgtLastError = x.GetType().Name + ": " + x.Message + " at " + (x.StackTrace ?? "").Replace('\n', ' ');
                }
                finally { sRunning = false; }
            }

            public void ChangedOrig(SimInfo info) { } // receives SimDisplay.OnBuffsChanged's original header
        }

        // Check (reflect_call Ts3Fixes.Fixes.BuffGridTickCheck "time"|"grid", harness repro ui-buffgridtick). "time": on the selected
        // Sim, three rounds of add Inspired + remove Inspired, each call timed (it changes that Sim's moodlets: test saves only);
        // "grid": does the moodlet grid show the selected Sim's moodlets, same count and order (run it a frame or more later).
        static readonly FieldInfo sBgtGrid = typeof(SimDisplay).GetField("mMoodletItemGrid", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sBgtModel = typeof(SimDisplay).GetField("mHudModel", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sBgtInstance = typeof(SimDisplay).GetField("sInstance", BindingFlags.Static | BindingFlags.NonPublic);

        public static string BuffGridTickCheck(string mode)
        {
            int[] c = PatchCounters();
            string ctr = "; switch " + ShortcutOn("buffgridtick") + ", ready " + sBuffGridTickReady + ", queued " + c[kBgtQueued] + ", folded " + c[kBgtFolded] + ", failed " + c[kBgtFailed] + (sBgtLastError == null ? "" : ", last error " + (sBgtLastError.Length > 600 ? sBgtLastError.Substring(0, 600) : sBgtLastError));
            Sims3.Gameplay.Actors.Sim sim = Sims3.Gameplay.Actors.Sim.ActiveActor;
            if (sim == null || sim.BuffManager == null) return "buffgridtick: no selected Sim" + ctr;
            if (mode == "time")
            {
                System.Text.StringBuilder b = new System.Text.StringBuilder("buffgridtick time: " + sim.FullName + ", add/remove Inspired us:");
                for (int i = 0; i < 3; i++)
                {
                    uint t0 = SrcNowUs();
                    sim.BuffManager.AddElement(Sims3.Gameplay.ActorSystems.BuffNames.Inspired, Sims3.Gameplay.ActorSystems.Origin.None);
                    uint t1 = SrcNowUs();
                    sim.BuffManager.RemoveElement(Sims3.Gameplay.ActorSystems.BuffNames.Inspired);
                    b.Append(' ').Append(unchecked(t1 - t0)).Append('/').Append(unchecked(SrcNowUs() - t1));
                }
                return b.Append(ctr).ToString();
            }
            if (mode == "stale")
            {
                // The stale queued task (1218), on arm only (with the switch off EA rebuilds at once and no task exists): add
                // Inspired (queues the rebuild task), hold the simulator thread past kBgtStaleUs real time so the task cannot run,
                // then remove Inspired. That change must not fold onto the old task: dropped, counted in [kBgtFailed] with the
                // stale reason, grid rebuilt at once. v0.3.5 folded it (folded +1) and the panel waited for the task.
                int q0 = c[kBgtQueued], f0 = c[kBgtFolded], x0 = c[kBgtFailed];
                sBgtLastError = null;
                sim.BuffManager.AddElement(Sims3.Gameplay.ActorSystems.BuffNames.Inspired, Sims3.Gameplay.ActorSystems.Origin.None);
                uint t0 = SrcNowUs();
                while (unchecked(SrcNowUs() - t0) < kBgtStaleUs + 50000) { }
                sim.BuffManager.RemoveElement(Sims3.Gameplay.ActorSystems.BuffNames.Inspired);
                int q = c[kBgtQueued] - q0, f = c[kBgtFolded] - f0, x = c[kBgtFailed] - x0;
                bool on = ShortcutOn("buffgridtick"), stale = sBgtLastError != null && sBgtLastError.StartsWith("queued rebuild did not run");
                string v = !on ? "NOBUG" : q >= 1 && f == 0 && x == 1 && stale ? "FIXED" : f >= 1 ? "BROKEN" : "UNEXPECTED";
                string line = "buffgridtick stale result (switch " + (on ? "on" : "off") + "): queued 9283 +" + q + ", folded 9284 +" + f + ", failed 9285 +" + x
                    + ", stale drop " + stale + "; verdict: " + v;
                DiagLine(line);
                return line + ctr;
            }
            SimDisplay d = sBgtInstance == null ? null : sBgtInstance.GetValue(null) as SimDisplay;
            Sims3.UI.ItemGrid grid = d == null || sBgtGrid == null ? null : sBgtGrid.GetValue(d) as Sims3.UI.ItemGrid;
            IHudModel model = d == null || sBgtModel == null ? null : sBgtModel.GetValue(d) as IHudModel;
            SimInfo info = model == null ? null : model.GetCurrentSimInfo();
            if (grid == null || info == null) return "buffgridtick grid: no grid or no current SimInfo" + ctr;
            System.Collections.Generic.List<Sims3.UI.ItemGridCellItem> items = grid.Items;
            bool same = items.Count == info.mBuffs.Count;
            for (int i = 0; same && i < items.Count; i++) same = items[i].mTag == (object)info.mBuffs[i];
            int bad = 0;  // cells whose window lost the tag or tooltip the game set (buffgridreuse re-sets both)
            foreach (Sims3.UI.ItemGridCellItem it in items) if (it.mWin == null || it.mWin.Tag != it.mTag || BgrTip(it.mWin) == null) bad++;
            return "buffgridtick grid: matches " + same + " (grid " + items.Count + ", SimInfo " + info.mBuffs.Count + ", Sim " + sim.BuffManager.Count + " buffs, cells bad " + bad + ")" + ctr
                + "; reuse " + ShortcutOn("buffgridreuse") + ": rebuilds " + c[kBgrRebuilds] + ", kept " + c[kBgrKept] + ", loaded " + c[kBgrLoaded] + ", failed " + c[kBgrFailed]
                + "; us: reuse rebuild avg " + (sBgrUs[5] == 0 ? 0 : sBgrUs[3] / sBgrUs[5]) + " (n " + sBgrUs[5] + "; clear " + sBgrUs[0] + ", load " + sBgrUs[1] + ", additem " + sBgrUs[2] + " total)"
                + ", game rebuild avg " + (sBgrUs[6] == 0 ? 0 : sBgrUs[4] / sBgrUs[6]) + " (n " + sBgrUs[6] + ")";
        }
    }
}
