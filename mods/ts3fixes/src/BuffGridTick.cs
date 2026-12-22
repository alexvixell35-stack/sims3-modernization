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
    // SimDisplay.OnBuffsChanged for the selected Sim queues one task for the next simulator frame and later calls in the same frame fold
    // into it; the task runs the game's own buffs update for the Sim selected then (HudModel.UpdateSimInfo with BuffsChange, which reads
    // the Sim's buffs again and calls SimDisplay.OnBuffsChanged). HudModel.UpdateSimInfo raises the buff event for every household Sim and
    // visitor and EA's handler ignores all but the selected one, so a call for another Sim passes straight through: it must not overwrite
    // or drop the selected Sim's queued rebuild (docs/1040). The rule lives in BuffGridTickCore.cs (offline test buffgridtick). (Calling the private OnBuffsChanged by reflection fails in game: TargetException, bgt-1212b.) Other PopulateBuffGrid callers (a Sim switch, a panel opening) stay immediate. The task runs
    // while the game is paused too (a simulator task, not an alarm). Counters [kBgtQueued] rebuilds queued, [kBgtFolded]
    // calls folded into a queued one, [kBgtFailed] queued rebuilds that threw, found no HudModel, or had not run after 3
    // task-loop rounds (BuffGridTickCore.StaleSteps; was 250 ms of real time until 1220, docs/1040) (the grid is then rebuilt).
    public static partial class Fixes
    {
        const int kBgtQueued = 9283, kBgtFolded = 9284, kBgtFailed = 9285;  // contributor block 9200-9999 (registry, #1054)
        static bool sBuffGridTickReady;

        static void ApplyBuffGridTick()
        {
            sBuffGridTickReady = Patch(typeof(SimDisplay), "OnBuffsChanged", new Type[] { typeof(SimInfo) }, typeof(BuffGridTickHook), "ChangedHook", "ChangedOrig");
            if (!sBuffGridTickReady) AppliedLog().Add("BuffGridTick: off");
        }

        // Test-only (reflect_call BuffGridTickCheck "hold" / "release"): the queued rebuild task stays alive without running, the stuck
        // case the stale-round rule and the watchdog exist for. Never set in play.
        static volatile bool sBgtHold;

        public class BuffGridTickHook
        {
            static ObjectGuid sTask;      // the queued task: a world quit kills it unrun, so a plain "queued" flag would stay set and the panel would never rebuild again
            static bool sRunning;
            static BuffGridTickCore sCore;
            static bool sOrigCalled;  // the original was entered for this event: a throw from it is EA's, never run it a second time
            static BuffGridTickHook sSelf;  // the real hooked SimDisplay (this of the last ChangedHook): the original reads this.mHudModel, so a fresh dummy object cannot call it

            // the model SimInfo.OnBuffsChanged itself calls (the PR compiled Responder.Instance.HudModel; the static read names HudController.Instance.Model, which does not compile here: unverified which one the live game uses, same object per the PR), through the interface (a cast to the gameplay HudModel would
            // drop the rebuild silently if the model is another IHudModel)
            static IHudModel Model()
            {
                return Sims3.Gameplay.UI.Responder.Instance == null ? null : Sims3.Gameplay.UI.Responder.Instance.HudModel;
            }

            internal static BuffGridTickCore Core()
            {
                if (sCore != null) return sCore;
                BuffGridTickCore c = new BuffGridTickCore();
                c.Now = SrcNowUs;
                c.TaskAlive = delegate { return TaskAlive(sTask); };
                c.ClearTask = delegate { sTask = ObjectGuid.InvalidObjectGuid; };
                c.QueueRun = delegate { sTask = Simulator.AddObject(new LoopTask(Run)); };
                c.QueueWatch = delegate { int g = c.Gen; Simulator.AddObject(new LoopTask(delegate { Watch(g); })); };
                c.Count = delegate(int k) { PatchCounters()[kBgtQueued + k]++; };
                c.Current = delegate { IHudModel hm = Model(); return hm == null ? null : hm.GetCurrentSimInfo(); };
                c.RebuildNow = delegate(object i) { BuffGridTickHook self = sSelf; sOrigCalled = true; if (self != null && (sBgtInstance == null || ReferenceEquals(sBgtInstance.GetValue(null), self))) self.ChangedOrig((SimInfo)i); };  // no event seen yet: nothing to call, the rebuild is skipped
                c.Update = delegate(object i)
                {
                    IHudModel hm = Model();
                    if (hm == null) return "no HudModel";
                    sRunning = true;
                    try { hm.UpdateSimInfo((SimInfo)i, SimUpdateContext.BuffsChange); return null; }  // -> SimDisplay.OnBuffsChanged -> ChangedHook, which passes it on while sRunning
                    catch (Exception e)
                    {
                        Exception x = e.InnerException ?? e;
                        return x.GetType().Name + ": " + x.Message + " at " + (x.StackTrace ?? "").Replace('\n', ' ');
                    }
                    finally { sRunning = false; }
                };
                sCore = c;
                return c;
            }

            public void ChangedHook(SimInfo info)
            {
                sSelf = this; sOrigCalled = false;
                if (sRunning || !sBuffGridTickReady || !ShortcutOn("buffgridtick")) { ChangedOrig(info); return; }
                try { Core().Changed(info); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBgtFailed]++; if (sOrigCalled) throw; ChangedOrig(info); }  // our fault: the game's own rebuild; its own throw goes on as it was
            }

            static void Run()
            {
                while (sBgtHold) Simulator.Sleep(0); // selftest-pure-ok: game sleep, read as text by buffgridtick/run.ts
                Core().Run();
            }

            static void Watch(int gen)  // one per queued rebuild; ends as soon as that rebuild has run (normally the next frame) or a newer one is queued
            {
                BuffGridTickCore c = Core();
                while (c.WatchStep(gen)) Simulator.Sleep(0); // selftest-pure-ok: game sleep, read as text by buffgridtick/run.ts
            }

            // ChangedHook as released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md, docs/1032). Frozen: its code stays as released (tools/selftest/hookbodies). sInfo only lets it compile; the live ChangedHook (BuffGridTickCore rule) is the current one, this body is never queued.
            static SimInfo sInfo;
            public void ChangedHook_v035(SimInfo info)
            {
                if (sRunning || !sBuffGridTickReady || !ShortcutOn("buffgridtick")) { ChangedOrig(info); return; }
                int[] c = PatchCounters();
                sInfo = info;
                if (TaskAlive(sTask)) { c[kBgtFolded]++; return; }
                c[kBgtQueued]++;
                sTask = Simulator.AddObject(new LoopTask(Run));
            }

            public void ChangedOrig(SimInfo info) { } // receives SimDisplay.OnBuffsChanged's original header
        }

        // Check (reflect_call Ts3Fixes.Fixes.BuffGridTickCheck "time"|"grid", harness repro ui-buffgridtick). "time": on the selected
        // Sim, three rounds of add Inspired + remove Inspired, each call timed (it changes that Sim's moodlets: test saves only);
        // "grid": does the moodlet grid show the selected Sim's moodlets, same count and order (run it a frame or more later).
        static readonly FieldInfo sBgtGrid = typeof(SimDisplay).GetField("mMoodletItemGrid", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sBgtModel = typeof(SimDisplay).GetField("mHudModel", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sBgtInstance = typeof(SimDisplay).GetField("sInstance", BindingFlags.Static | BindingFlags.NonPublic);

        static void BgtToggle(Sims3.Gameplay.Actors.Sim s, Sims3.Gameplay.ActorSystems.BuffNames bn, Sims3.Gameplay.ActorSystems.Origin og, bool removeOnly)
        {
            if (s.BuffManager.HasElement(bn)) s.BuffManager.RemoveElement(bn);
            else if (!removeOnly) s.BuffManager.AddElement(bn, og);
        }

        public static string BuffGridTickCheck(string mode)
        {
            int[] c = PatchCounters();
            string ctr = "; switch " + ShortcutOn("buffgridtick") + ", ready " + sBuffGridTickReady + ", queued " + c[kBgtQueued] + ", folded " + c[kBgtFolded] + ", failed " + c[kBgtFailed] + (BuffGridTickHook.Core().LastError == null ? "" : ", last error " + (BuffGridTickHook.Core().LastError.Length > 600 ? BuffGridTickHook.Core().LastError.Substring(0, 600) : BuffGridTickHook.Core().LastError));
            Sims3.Gameplay.Actors.Sim sim = Sims3.Gameplay.Actors.Sim.ActiveActor;
            if (sim == null || sim.BuffManager == null) return "buffgridtick: no selected Sim" + ctr;
            BuffGridTickCore core = BuffGridTickHook.Core();
            // test-only modes (queues bgt-*): none of them runs in play
            if (mode == "hold") { sBgtHold = true; return "buffgridtick: queued rebuilds are held (task alive, never runs)" + ctr; }
            if (mode == "release") { sBgtHold = false; return "buffgridtick: held rebuilds released" + ctr; }
            if (mode == "rule0" || mode == "rule1" || mode == "rule2") { core.Rule = mode[4] - '0'; return "buffgridtick: rule " + core.Rule + " (0 ours, 1 PR 1178, 2 v0.3.5)" + ctr; }
            if (mode == "trace") { core.Trace = true; return "buffgridtick: trace on" + ctr; }
            if (mode == "late")
            {
                // test-only: a live rebuild made late in real time, not in task rounds: change, block this frame 400 ms, change again.
                // Rounds rule (docs/1040): the second change folds, failed stays; the old 250 ms rule rebuilt at once (failed + 1).
                Sims3.Gameplay.ActorSystems.BuffNames lb = Sims3.Gameplay.ActorSystems.BuffNames.Inspired;
                int f0 = c[kBgtFailed];
                BgtToggle(sim, lb, Sims3.Gameplay.ActorSystems.Origin.None, false);
                uint ls = SrcNowUs();
                while (unchecked(SrcNowUs() - ls) < 400000) { }
                BgtToggle(sim, lb, Sims3.Gameplay.ActorSystems.Origin.None, false);
                return "buffgridtick late: two changes 400 ms apart in one frame, failed +" + (c[kBgtFailed] - f0) + ctr;
            }
            if (mode == "log") return "buffgridtick log (rule " + core.Rule + "): " + core.Log() + ctr;
            if (mode == "prep" || mode == "ab" || mode == "ba" || mode == "cleanup")
            {
                // test-only: the selected Sim A and another Sim B of the household; HudModel raises the buff event for both (docs/1040)
                Sims3.Gameplay.Actors.Sim other = null;
                if (sim.Household != null) foreach (Sims3.Gameplay.Actors.Sim s in sim.Household.Sims) if (s != sim && s.BuffManager != null) { other = s; break; }
                if (other == null) return "buffgridtick " + mode + ": no second Sim in the household" + ctr;
                Sims3.Gameplay.ActorSystems.BuffNames bn = Sims3.Gameplay.ActorSystems.BuffNames.Inspired;
                Sims3.Gameplay.ActorSystems.Origin og = Sims3.Gameplay.ActorSystems.Origin.None;
                // every mode changes both Sims for sure (toggle: a buff already there is removed, else added), so the repro never
                // depends on what the Sim had before; the order is the point (A = selected, B = other)
                if (mode == "ab" || mode == "ba") core.ClearLog();   // the log after this call holds only this step events
                if (mode == "prep" || mode == "ab") { BgtToggle(sim, bn, og, false); BgtToggle(other, bn, og, false); }
                else if (mode == "ba") { BgtToggle(other, bn, og, false); BgtToggle(sim, bn, og, false); }
                else { BgtToggle(sim, bn, og, true); BgtToggle(other, bn, og, true); }
                return "buffgridtick " + mode + ": A " + sim.FullName + " (" + sim.BuffManager.Count + " buffs), B " + other.FullName + " (" + other.BuffManager.Count + " buffs)" + ctr;
            }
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
            bool mgr = items.Count == sim.BuffManager.Count;  // the panel against the selected Sim's own BuffManager (by buff guid), not only against its SimInfo
            if (mgr) foreach (Sims3.UI.ItemGridCellItem it in items) { Sims3.Gameplay.ActorSystems.BuffInstance bi = it.mTag as Sims3.Gameplay.ActorSystems.BuffInstance; if (bi == null || sim.BuffManager.GetElement(bi.BuffGuid) == null) mgr = false; }
            return "buffgridtick grid: matches " + same + " (grid " + items.Count + ", SimInfo " + info.mBuffs.Count + ", Sim " + sim.BuffManager.Count + " buffs, cells bad " + bad + ")" + ctr
                + "; reuse " + ShortcutOn("buffgridreuse") + ": rebuilds " + c[kBgrRebuilds] + ", kept " + c[kBgrKept] + ", loaded " + c[kBgrLoaded] + ", failed " + c[kBgrFailed]
                + "; us: reuse rebuild avg " + (sBgrUs[5] == 0 ? 0 : sBgrUs[3] / sBgrUs[5]) + " (n " + sBgrUs[5] + "; clear " + sBgrUs[0] + ", load " + sBgrUs[1] + ", additem " + sBgrUs[2] + " total)"
                + ", game rebuild avg " + (sBgrUs[6] == 0 ? 0 : sBgrUs[4] / sBgrUs[6]) + " (n " + sBgrUs[6] + ")" + "; BuffManager " + mgr + (core.Trace ? "; events " + core.Log() : "");
        }
    }
}
