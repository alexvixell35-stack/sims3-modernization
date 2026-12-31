using System;
using System.Text;

namespace Ts3Fixes
{
    // the game's Mono 2.0 mscorlib has no Func or Action
    public delegate uint BgtNow();
    public delegate bool BgtBool();
    public delegate void BgtVoid();
    public delegate object BgtObj();
    public delegate void BgtObjVoid(object o);
    public delegate string BgtObjStr(object o);
    public delegate void BgtInt(int i);

    // Fold / rebuild rule of buffgridtick (BuffGridTick.cs, docs/1040), free of game types so the offline test
    // (tools/selftest/buffgridtick/run.ts) runs the code that ships. Everything the game supplies comes in as a delegate.
    // Rule and Trace are test-only: reached by reflect_call (BuffGridTickCheck "rule0".."rule2" / "trace"), OFF in every shipped ini.
    public sealed class BuffGridTickCore
    {
        public const uint StaleUs = 250000;  // rule 1: a queued rebuild older than this (real time) is not folded onto
        // rule 0: a queued rebuild still unrun after this many watchdog steps (task-loop rounds) is stale. EA's task walk resumes
        // in hash-bucket order under a real-time budget, so a busy or slow sim thread can leave a ready task unrun for many
        // frames (docs/1040, 1220); a round count does not trip on that, and a save that blocks the sim adds no rounds.
        public const int StaleSteps = 3;

        public BgtNow Now;                // free-running microseconds, wraps (unchecked differences)
        public BgtBool TaskAlive;          // the queued rebuild task still exists
        public BgtVoid QueueRun, QueueWatch, ClearTask;
        public BgtObj Current;           // the model's GetCurrentSimInfo() (null: no model or no current Sim)
        public BgtObjVoid RebuildNow;     // the game's own SimDisplay.OnBuffsChanged (ChangedOrig)
        public BgtObjStr Update;   // HudModel.UpdateSimInfo(info, BuffsChange); null = ok, else the reason it did not run (EA ignores a SimInfo that is not the current one)
        public BgtInt Count;             // 0 queued, 1 folded, 2 failed

        // mutant: ["other Sim touches the queued rebuild","if (cur == null || !ReferenceEquals(cur, info))","if (cur == null)"]
        // mutant: ["fold onto a stale task","if (Rule == 2 || (Rule == 0 ? WatchSteps < StaleSteps : unchecked(Now() - QueuedUs) < StaleUs)) { Info = info;","if (true) { Info = info;"]
        // mutant: ["watchdog runs for every rule","if (!Pending || Rule != 0 || gen != Gen) return false;","if (!Pending || gen != Gen) return false;"]
        // mutant: ["watchdog runs before the stale rounds","if (++WatchSteps < StaleSteps) return true;","if (false) return true;"]
        // mutant: ["an old watchdog counts rounds of a newer rebuild","if (!Pending || Rule != 0 || gen != Gen) return false;","if (!Pending || Rule != 0) return false;"]
        // mutant: ["update runs on the old Sim","if (Rule == 0) i = Current() ?? i;","if (false) i = Current() ?? i;"]
        // mutant: ["failed update error not kept","LastError = err;","LastError = null;"]
        // mutant: ["direct rebuild for every rule","if (Rule != 0) return;","if (false) return;"]
        public int Rule;                      // test-only: 0 ours; 1 PR 1178 (stale drop, stored SimInfo, no filter); 2 v0.3.5 (fold onto any live task)
        public bool Trace;                    // test-only: keep the last events in Log
        public object Info;                   // rule 1 and 2: the SimInfo the queued rebuild updates; rule 0: only non-null while a rebuild is pending
        public bool Pending;                  // a rebuild is queued and has not run
        public uint QueuedUs;
        public int WatchSteps;                // rule 0: watchdog steps since the pending rebuild was queued
        public int Gen;                       // rule 0: number of the pending rebuild; a watchdog of an earlier one stops
        public string LastError;
        readonly string[] ring = new string[24];
        int ringN;

        void Note(string what)
        {
            if (!Trace) return;
            ring[ringN++ % ring.Length] = what + " age=" + (Pending ? (unchecked(Now() - QueuedUs) / 1000).ToString() : "-") + "ms";
        }

        public void ClearLog() { ringN = 0; }   // test-only: the event log of one repro step, not the whole run

        public string Log()
        {
            StringBuilder b = new StringBuilder();
            for (int i = Math.Max(0, ringN - ring.Length); i < ringN; i++) b.Append(ring[i % ring.Length]).Append(" | ");
            return b.ToString();
        }

        public void Changed(object info)
        {
            if (Trace) { object c0 = Current(); Note(c0 != null && ReferenceEquals(c0, info) ? "event selected" : "event other"); }  // proof the other Sim event reached the hook
            if (Rule == 0)
            {
                // HudModel.UpdateSimInfo raises the buff event for every household Sim and visitor, EA's handler ignores all but the
                // selected one: another Sim never touches the queued rebuild (it would overwrite the selected Sim's SimInfo)
                object cur = Current();
                if (cur == null || !ReferenceEquals(cur, info)) { Note("other sim"); RebuildNow(info); return; }
            }
            if (Pending && TaskAlive())
            {
                // Fold only onto a task that has not missed StaleSteps task-loop rounds (rule 1: StaleUs of real time). A task that
                // has not run by then (held, skipped or stuck) is dropped and the grid is rebuilt now, so the panel never waits for it (stale moodlets, 1218).
                if (Rule == 2 || (Rule == 0 ? WatchSteps < StaleSteps : unchecked(Now() - QueuedUs) < StaleUs)) { Info = info; Count(1); Note("fold"); return; }
                Note("drop stale");
                Pending = false; Info = null;
                Count(2);
                LastError = (Rule == 0 ? "queued rebuild did not run in " + StaleSteps + " task rounds" : "queued rebuild did not run within " + (StaleUs / 1000) + " ms") + "; rebuilt at once";
                RebuildNow(info);
                return;
            }
            Info = info; Pending = true; QueuedUs = Now(); WatchSteps = 0; Gen++;
            Count(0);
            QueueRun();
            if (Rule == 0) QueueWatch();
            Note("queue");
        }

        public void Run()
        {
            object i = Info;
            if (i == null || !Pending) { Note("run skipped"); return; }  // dropped by Changed or the watchdog (rebuilt already)
            Note("run");
            Finish(i);
        }

        // One step of the watchdog task of rebuild number gen (BuffGridTick.cs: one step per task-loop round, Sleep(0)): true = keep going.
        // A rebuild nobody ran within StaleSteps rounds is run here, so a lost rebuild with no later buff change does not leave the panel stale.
        public bool WatchStep(int gen)
        {
            if (!Pending || Rule != 0 || gen != Gen) return false;
            if (++WatchSteps < StaleSteps) return true;
            object i = Info;
            Note("watchdog");
            Count(2);
            LastError = "queued rebuild did not run in " + StaleSteps + " task rounds; run by the watchdog";
            Finish(i);
            return false;
        }

        void Finish(object i)
        {
            Info = null; Pending = false; ClearTask();
            if (Rule == 0) i = Current() ?? i;  // the Sim selected now, not the one that was selected when the change came
            string err = Update(i);
            if (err == null) return;
            Count(2);
            LastError = err;
            Note("update failed");
            // the game's own update did not run: rebuild the grid directly so the panel is not left stale until the next change
            if (Rule != 0) return;  // PR 1178 and v0.3.5 stop here (the panel stays stale until the next change)
            try { RebuildNow(i); }
            catch (Exception e) { LastError = err + "; direct rebuild: " + e.GetType().Name; }
        }
    }
}
