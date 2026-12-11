using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // npcstallendlog (tuning kNpcStallEndLog, default off; docs/719 §9). Log only, nothing in the game changes.
    // [measured, 1,303 run logs 11-15..12-11] 716 of npcstallend's cancels did not take (321 runs): WorkOut Strength 339,
    // Guitar / Piano / Drums / Bass Jam 377; about half of those Sims show no later activity. [verified, decompiled] EA's
    // InteractionQueue.CancelInteraction(head, false) -> CancelNthInteraction sets Cancelled / CancelledReason, then for a
    // running head with the head lock held (mIsHeadInteractionLocked) or a posture transition open only adds
    // ExitReason.CanceledByScript to the Sim (the running loop must test it), else removes the instance (Cleanup, the running
    // task is not told). WorkOut.Run (DoLoop(ExitReason.Default)) and the Jam play loop test a mask that holds CanceledByScript,
    // so the code alone does not say why the instance stays.
    // This log, for each npcstallend cancel: before / after CancelInteraction the instance's state (queued, head, running,
    // Run entered, StandardExit called, Cancelled + reason), the queue (head lock, open transition and running interaction),
    // EA's path (deferred / removed), the Sim's posture and exit reason and whether a Default-mask loop would see it; then
    // every sim-minute for kNpcStallEndLogMinutes a token when anything changed (head, exit reason, posture, routing, moved),
    // and one line with the verdict: took (minute), still there with the exit reason still set, or still there with it cleared.
    // Called from NpcStallEnd.cs around its cancel; one repeating 1 sim-minute alarm while records are open, removed when
    // none are. Counters 6933-6940: [6933] cancels logged, [6934] deferred, [6935] removed at once, [6936] took,
    // [6937] still there, exit reason set, [6938] still there, exit reason cleared, [6939] not queued at the cancel, [6940] errors.
    public static partial class Fixes
    {
        const int kNsl = 6933;
        const float kNslLimitMinutes = 10f;  // npcstallend's next pass: the window its "did not take" verdict looks at
        const int kNslTokens = 12, kNslMaxOpen = 32, kNslMaxLines = 200;

        sealed class NslRec
        {
            public WeakReference Sim, Head;
            public string Name, Def, Before, Cancel, After, Last;
            public List<string> Steps = new List<string>();
            public long Start;
            public Vector3 Pos;
        }

        static readonly List<NslRec> sNsl = new List<NslRec>();
        static AlarmHandle sNslAlarm = AlarmHandle.kInvalidHandle;
        static FieldInfo sNslLock;
        static bool sNslLockLooked;
        static int sNslLines;

        static void NslWorldLoad()
        {
            sNsl.Clear();
            if (sNslAlarm != AlarmHandle.kInvalidHandle && AlarmManager.Global != null) AlarmManager.Global.RemoveAlarm(sNslAlarm);
            sNslAlarm = AlarmHandle.kInvalidHandle;
        }

        // EA keeps the head lock private; read only, cached once. -1: not readable in this build.
        static int NslHeadLocked(InteractionQueue q)
        {
            if (!sNslLockLooked)
            {
                sNslLockLooked = true;
                sNslLock = typeof(InteractionQueue).GetField("mIsHeadInteractionLocked", BindingFlags.Instance | BindingFlags.NonPublic);
            }
            if (sNslLock == null || q == null) return -1;
            return (bool)sNslLock.GetValue(q) ? 1 : 0;
        }

        static string NslName(InteractionInstance ii)
        {
            if (ii == null) return "none";
            try { return ii.InteractionDefinition != null ? ii.InteractionDefinition.GetType().Name : ii.GetType().Name; }
            catch (Exception) { return ii.GetType().Name; }
        }

        // The instance and the queue as EA's cancel reads them.
        static string NslState(Sim s, InteractionInstance head, out int path)
        {
            InteractionQueue q = s.InteractionQueue;
            bool queued = q != null && q.HasInteraction(head);
            bool isHead = q != null && object.ReferenceEquals(q.GetHeadInteraction(), head);
            bool running = q != null && q.IsRunning(head, true);
            int locked = NslHeadLocked(q);
            InteractionInstance tr = q != null ? q.TransitionInteraction : null;
            path = NpcLoopExitCore.CancelPath(queued, running, locked == 1, tr != null);
            int er = (int)s.ExitReason;
            return "queued " + (queued ? 1 : 0) + " head " + (isHead ? 1 : 0) + " running " + (running ? 1 : 0)
                + " run " + (head.StandardEntryCalled ? 1 : 0) + " exit " + (head.StandardExitCalled ? 1 : 0)
                + " cancelled " + (head.Cancelled ? head.CancelledReason.ToString() : "no")
                + ", queue " + (q != null ? q.Count : 0) + " lock " + (locked < 0 ? "?" : locked.ToString()) + " transition " + NslName(tr)
                + " running " + NslName(q != null ? q.RunningInteraction : null)
                + ", posture " + (s.Posture == null ? "none" : s.Posture.GetType().Name)
                + ", sim exit 0x" + er.ToString("X") + (NpcLoopExitCore.LoopSees(er) ? " (a Default loop sees it)" : " (a Default loop does not see it)");
        }

        // From NpcStallEnd.cs just before its CancelInteraction. Null when the log is off.
        static NslRec NslBefore(Sim s, InteractionInstance head, string def)
        {
            if (!ShortcutOn("npcstallendlog")) return null;
            try
            {
                int path;
                NslRec r = new NslRec { Sim = new WeakReference(s), Head = new WeakReference(head), Name = s.FullName, Def = def, Pos = s.Position };
                r.Before = NslState(s, head, out path);
                r.Cancel = path == NpcLoopExitCore.kCancelDeferred ? "deferred (exit reason only)" : path == NpcLoopExitCore.kCancelRemoved ? "removed from the queue" : "not queued";
                return r;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNsl + 7]++; return null; }
        }

        // From NpcStallEnd.cs just after its CancelInteraction.
        static void NslAfter(NslRec r, Sim s, InteractionInstance head)
        {
            if (r == null) return;
            try
            {
                int[] c = PatchCounters();
                int path;
                r.After = NslState(s, head, out path);
                c[kNsl]++;
                c[r.Cancel.StartsWith("deferred") ? kNsl + 1 : r.Cancel.StartsWith("removed") ? kNsl + 2 : kNsl + 6]++;
                r.Start = SimClock.CurrentTicks;
                if (sNsl.Count >= kNslMaxOpen) NslEnd(sNsl[0], "dropped (too many open)");
                sNsl.Add(r);
                if (sNslAlarm == AlarmHandle.kInvalidHandle && AlarmManager.Global != null)
                    sNslAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate { try { NslMinute(); } catch (Exception) { PatchCounters()[kNsl + 7]++; } },
                        1f, TimeUnit.Minutes, "Ts3Fixes.NpcStallEndLog", AlarmType.NeverPersisted, null);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNsl + 7]++; }
        }

        static void NslMinute()
        {
            long now = SimClock.CurrentTicks;
            foreach (NslRec r in new List<NslRec>(sNsl))
            {
                try { NslStep(r, now); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNsl + 7]++; NslEnd(r, "error"); }
            }
            if (sNsl.Count == 0 && sNslAlarm != AlarmHandle.kInvalidHandle)
            {
                AlarmManager.Global.RemoveAlarm(sNslAlarm);
                sNslAlarm = AlarmHandle.kInvalidHandle;
            }
        }

        static void NslStep(NslRec r, long now)
        {
            Sim s = r.Sim.Target as Sim;
            InteractionInstance cancelled = r.Head.Target as InteractionInstance;
            double min = SimClock.ConvertFromTicks(now - r.Start, TimeUnit.Minutes);
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) { NslEnd(r, "Sim gone at minute " + min.ToString("0")); return; }
            InteractionInstance head = s.InteractionQueue.GetHeadInteraction();
            bool same = cancelled != null && object.ReferenceEquals(head, cancelled);
            int er = (int)s.ExitReason;
            string tok = (same ? "same" : NslName(head)) + (same ? (cancelled.StandardExitCalled ? " exiting" : "") : "") + " exit 0x" + er.ToString("X")
                + " " + (s.Posture == null ? "none" : s.Posture.GetType().Name) + (s.IsRouting ? " routing" : "")
                + ((s.Position - r.Pos).Length() > 1f ? " moved" : "");
            if (NpcLoopExitCore.KeepToken(r.Last, tok, r.Steps.Count, kNslTokens)) { r.Steps.Add("m" + min.ToString("0") + " " + tok); r.Last = tok; }
            int v = NpcLoopExitCore.StepVerdict(same, min, kNslLimitMinutes, er);
            if (v == NpcLoopExitCore.kStepWait) return;
            int[] c = PatchCounters();
            if (v == NpcLoopExitCore.kStepTook) { c[kNsl + 3]++; NslEnd(r, "took by minute " + min.ToString("0") + ", now " + NslName(head)); return; }
            c[v == NpcLoopExitCore.kStepStuckSet ? kNsl + 4 : kNsl + 5]++;
            NslEnd(r, "still the head after " + min.ToString("0") + " sim-min, exit reason " + (v == NpcLoopExitCore.kStepStuckSet ? "still set (the running code does not test it)" : "cleared")
                + "; now " + NslState(s, cancelled, out v));
        }

        static void NslEnd(NslRec r, string verdict)
        {
            sNsl.Remove(r);
            if (sNslLines++ < kNslMaxLines)
                DiagLine("npcstallendlog: " + r.Name + " " + r.Def + ": before " + r.Before + "; cancel " + r.Cancel + "; after " + r.After
                    + "; next " + (r.Steps.Count == 0 ? "-" : string.Join(", ", r.Steps.ToArray())) + "; " + verdict);
        }
    }
}
