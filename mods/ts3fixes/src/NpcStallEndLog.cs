using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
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
    // Late follow (docs/719 §10, fix/stallcancel-1211). [measured, 527 distinct logs with npcstallend lines] Sims whose cancel
    // "did not take" show later activity and later stalls as often as Sims whose cancel took (Strength 77% / 80%, Jam 75% /
    // 84%; a new stall later 23% / 22% and 36% / 38%): the cancel takes, later than the 10 sim-minute window. [verified,
    // decompiled] The steps after the loop test no exit reason: WorkOut.Run's Target.RequestWorkOutExit (a yielding state
    // request; only WorkoutBench queues animation switches during the loop), PlayInstrument.DoPlayInstrument's StopPlaying
    // (JamController.RemoveJammer waits for the first jammer's loop event) and its wait for the watchers (up to
    // LongestWatcherWaitTimeMinutes, 120). So every state and token carries a phase read from the instance (NslPhase), and a
    // record that is still the head at 10 sim-minutes is followed, one check a sim-minute, until the instance leaves the
    // head or kNslLateMinutes (the watchdog's sim-day) pass: one more "late:" line with the minute and the phases seen.
    // Counters 6944-6947: [6944] late follow-ups opened, [6945] left the head late, [6946] still the head at the cap,
    // [6947] ended otherwise (Sim gone, dropped).
    public static partial class Fixes
    {
        const int kNsl = 6933;
        const float kNslLimitMinutes = 10f;  // npcstallend's next pass: the window its "did not take" verdict looks at
        const int kNslTokens = 12, kNslMaxOpen = 32, kNslMaxLines = 200;
        const int kNslLate = 6944, kNslLatePhases = 8;
        const float kNslLateMinutes = 1440f;  // the watchdog's stationary rule resets the Sim after a sim-day
        const BindingFlags kNslDeclared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        sealed class NslRec
        {
            public WeakReference Sim, Head;
            public string Name, Def, Before, Cancel, After, Last;
            public List<string> Steps = new List<string>();
            public long Start;
            public Vector3 Pos;
            public bool Late;  // past the 10 sim-minute verdict: followed until the instance leaves the head
            public string LastPhase;
            public List<string> Phases = new List<string>();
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

        // A private instance field of EA's interaction, looked up along its base types (generic bases included). Read only.
        static object NslField(object o, string name)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, kNslDeclared);
                if (f != null) return f.GetValue(o);
            }
            return null;
        }

        // Where EA's Run is, for the two kinds whose cancels look "not taken": "" for any other interaction.
        static string NslPhase(Sim s, InteractionInstance head)
        {
            try
            {
                if (head is AthleticGameObject.WorkOut)
                {
                    object start = NslField(head, "mWorkoutStartTime"), switches = NslField(head, "mAnimLoopCounter");
                    return NpcLoopExitCore.WorkOutPhase(head.StandardEntryCalled, start is DateAndTime && ((DateAndTime)start).Ticks != 0,
                        switches is int ? (int)switches : 0, head.StandardExitCalled);
                }
                object stop = NslField(head, "mStopShouldBeCalled");
                if (!(stop is bool)) return "";  // not a PlayInstrument
                object playing = NslField(head, "mPlaying");
                Delegate ev = NslField(head, "PerformanceFinishedEvent") as Delegate;
                int listeners = ev == null ? 0 : ev.GetInvocationList().Length;
                string phase = NpcLoopExitCore.InstrumentPhase(playing is bool && (bool)playing, (bool)stop, listeners);
                if (listeners > 0) phase += " listeners " + listeners;
                BandInstrument inst = head.Target as BandInstrument;
                JamController jam = inst != null ? inst.JamController : null;
                JamInfo info = jam != null ? jam.GetJammerInfo(s) : null;
                if (info != null) phase += " jam " + info.CurrentPlayState + " of " + jam.NumJammers;
                return phase;
            }
            catch (ResetException) { throw; }
            catch (Exception) { return "?"; }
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
            string phase = NslPhase(s, head);
            return (phase.Length == 0 ? "" : "phase " + phase + ", ") + "queued " + (queued ? 1 : 0) + " head " + (isHead ? 1 : 0) + " running " + (running ? 1 : 0)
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
            if (r.Late) { NslLateStep(r, s, cancelled, head, same, min); return; }
            int er = (int)s.ExitReason;
            string phase = same ? NslPhase(s, cancelled) : "";
            string tok = (same ? "same" : NslName(head)) + (same ? (cancelled.StandardExitCalled ? " exiting" : "") : "") + " exit 0x" + er.ToString("X")
                + " " + (s.Posture == null ? "none" : s.Posture.GetType().Name) + (s.IsRouting ? " routing" : "")
                + ((s.Position - r.Pos).Length() > 1f ? " moved" : "") + (phase.Length == 0 ? "" : " " + phase);
            if (NpcLoopExitCore.KeepToken(r.Last, tok, r.Steps.Count, kNslTokens)) { r.Steps.Add("m" + min.ToString("0") + " " + tok); r.Last = tok; }
            int v = NpcLoopExitCore.StepVerdict(same, min, kNslLimitMinutes, er);
            if (v == NpcLoopExitCore.kStepWait) return;
            int[] c = PatchCounters();
            if (v == NpcLoopExitCore.kStepTook) { c[kNsl + 3]++; NslEnd(r, "took by minute " + min.ToString("0") + ", now " + NslName(head)); return; }
            c[v == NpcLoopExitCore.kStepStuckSet ? kNsl + 4 : kNsl + 5]++;
            NslLine(r, "still the head after " + min.ToString("0") + " sim-min, exit reason "
                + (v == NpcLoopExitCore.kStepStuckSet ? "still set (not tested yet, or EA's steps after the loop are running: see the phase)" : "cleared")
                + "; now " + NslState(s, cancelled, out v) + "; followed late");
            r.Late = true;
            r.LastPhase = phase;
            c[kNslLate]++;
        }

        // Past the 10 sim-minute verdict: when does the cancelled instance leave the head, and through which phases.
        static void NslLateStep(NslRec r, Sim s, InteractionInstance cancelled, InteractionInstance head, bool same, double min)
        {
            string phase = same ? NslPhase(s, cancelled) : "";
            if (same && NpcLoopExitCore.KeepToken(r.LastPhase, phase, r.Phases.Count, kNslLatePhases)) { r.Phases.Add("m" + min.ToString("0") + " " + phase); r.LastPhase = phase; }
            int v = NpcLoopExitCore.LateVerdict(same, min, kNslLateMinutes);
            if (v == NpcLoopExitCore.kLateWait) return;
            PatchCounters()[v == NpcLoopExitCore.kLateLeft ? kNslLate + 1 : kNslLate + 2]++;
            NslEnd(r, v == NpcLoopExitCore.kLateLeft ? "left the head at minute " + min.ToString("0") + ", now " + NslName(head)
                : "still the head at minute " + min.ToString("0") + ", exit 0x" + ((int)s.ExitReason).ToString("X") + (phase.Length == 0 ? "" : ", phase " + phase));
        }

        static void NslEnd(NslRec r, string verdict)
        {
            sNsl.Remove(r);
            if (!r.Late) { NslLine(r, verdict); return; }
            if (!verdict.StartsWith("left the head") && !verdict.StartsWith("still the head")) PatchCounters()[kNslLate + 3]++;  // Sim gone, dropped, error
            if (sNslLines++ < kNslMaxLines)
                DiagLine("npcstallendlog: " + r.Name + " " + r.Def + ": late: " + verdict + "; phases " + (r.Phases.Count == 0 ? "-" : string.Join(", ", r.Phases.ToArray())));
        }

        static void NslLine(NslRec r, string verdict)
        {
            if (sNslLines++ < kNslMaxLines)
                DiagLine("npcstallendlog: " + r.Name + " " + r.Def + ": before " + r.Before + "; cancel " + r.Cancel + "; after " + r.After
                    + "; next " + (r.Steps.Count == 0 ? "-" : string.Join(", ", r.Steps.ToArray())) + "; " + verdict);
        }
    }
}
