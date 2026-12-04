using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // idlegaplog (docs/935, default off, census only: changes nothing). Where the active household's dead time goes.
    // Every 0.2 sim-minutes (alarm) each Sim of the active household is put in one bucket (IdleGapCore.Classify):
    //   empty queue: autonomy off / waiting in AutonomyManager's queue / EA's autonomy delay (Sim.DoInteraction: 5 sim-min
    //     after a player's action, 7 talking with the active Sim, ...; split "active window" / "EA delay" by nextplan's rule)
    //     / ready (EA adds it to the manager at its next loop);
    //   head not active yet (wake, child put-down); a posture transition runs;
    //   inside the running interaction: walking (busy), a wait loop that calls Sim.LoopIdle (social partner, SimQueue line,
    //     other; by the loop's caller, read once per call from the stack while the switch is on), the partner's linked half
    //     not running (StartSync waits with Sleep(0), no LoopIdle), or busy.
    // [verified, decompiled] 306 EA wait loops call Sim.LoopIdle (SimQueue.WaitForTurn, SocialInteraction.BeginSocialInteraction /
    // ReceiveSocialInteraction, postures, elevators, rabbit holes ...); our LoopIdleHook sees every call. A LoopIdle mark is
    // live while the next sample comes within 1.5x the gap between the Sim's last two calls (min 8 ticks) [inferred bound].
    // Report: dead sim-seconds per Sim-hour by bucket, actions started per Sim-hour, top wait-loop callers, top dead heads,
    // dead spells >= 60 sim-min (stuck). Counters 6020-6024. Check: IdleGapCheck("result" | "reset" | "run").
    public static partial class Fixes
    {
        const int kIgSamples = 6020, kIgMarks = 6021, kIgErrors = 6022, kIgCallerReads = 6023, kIgStuck = 6024;

        sealed class IgMark { public long Last, Prev; public InteractionInstance Ii; public string Caller = ""; public int Kind = 3; }
        static readonly IdleGapCore sIg = new IdleGapCore();
        static readonly Dictionary<ulong, IgMark> sIgMarks = new Dictionary<ulong, IgMark>();
        static AlarmHandle sIgAlarm = AlarmHandle.kInvalidHandle;
        static long sIgSince;
        static string sIgLastError = "";
        const float kIgSampleMin = 0.2f;

        // world load (UfTpCleanupWorldLoad ride): the sampler alarm; it reads nothing while the switch is off
        static void IdleGapWorldLoad()
        {
            sIgMarks.Clear(); sIg.ClearOpen();
            if (AlarmManager.Global == null) return;
            if (sIgAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sIgAlarm);
            sIgAlarm = AlarmManager.Global.AddAlarmRepeating(kIgSampleMin, TimeUnit.Minutes, delegate { try { IgPass(); } catch (ResetException) { throw; } catch (Exception e) { IgError(e); } },
                kIgSampleMin, TimeUnit.Minutes, "Ts3Fixes.IdleGap", AlarmType.NeverPersisted, null);
        }

        // Sim.LoopIdle step, before the idle (LoopIdleHook.cs): a LoopIdle inside a running interaction is a wait loop
        static void IgIdleMark(Sim me)
        {
            if (!ShortcutOn("idlegaplog")) return;
            try
            {
                InteractionQueue q = me.InteractionQueue;
                InteractionInstance run = q != null ? q.RunningInteraction : null;
                if (run == null || q.TransitionInteraction != null || !IsPlayerSim(me)) return;
                ulong id = me.ObjectId.Value;
                IgMark m;
                if (!sIgMarks.TryGetValue(id, out m)) { if (sIgMarks.Count >= 64) sIgMarks.Clear(); m = new IgMark(); sIgMarks[id] = m; }
                long now = Simulator.TicksElapsed();
                if (m.Ii != run) { m.Ii = run; m.Prev = 0; } else m.Prev = m.Last;
                m.Last = now;
                Type t; string caller = IgCaller(out t);
                m.Caller = caller; m.Kind = IdleGapCore.WaitKind(t != null ? t.Name : null, t != null ? t.Namespace : null);
                int[] c = PatchCounters(); c[kIgMarks]++; c[kIgCallerReads]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { IgError(e); }
        }

        // the first frame above LoopIdle that is not ours
        static string IgCaller(out Type type)
        {
            type = null;
            StackTrace st = new StackTrace(2, false);
            for (int i = 0; i < st.FrameCount && i < 8; i++)
            {
                MethodBase mb = st.GetFrame(i).GetMethod();
                if (mb == null) continue;
                Type dt = mb.DeclaringType;
                if (dt == null || mb.Name == "LoopIdle" || (dt.Namespace != null && dt.Namespace.StartsWith("Ts3Fixes", StringComparison.Ordinal))) continue;
                type = dt;
                return dt.Name + "." + mb.Name;
            }
            return "?";
        }

        static void IgPass()
        {
            if (!ShortcutOn("idlegaplog")) return;
            Household hh = Household.ActiveHousehold;
            if (hh == null) return;
            if (sIgSince == 0) sIgSince = SimClock.CurrentTicks;
            long now = Simulator.TicksElapsed();
            int[] c = PatchCounters();
            foreach (Sim s in hh.AllActors)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                InteractionQueue q = s.InteractionQueue;
                if (q == null) continue;
                c[kIgSamples]++;
                bool empty = q.Count == 0, transition = q.TransitionInteraction != null;
                InteractionInstance head = q.GetCurrentInteraction();
                Autonomy a = s.Autonomy;
                bool autoOn = a != null && AutonomyRestrictions.IsAnyAutonomyEnabled(s);
                bool inMgr = a != null && a.InAutonomyManagerQueue, eaNow = false, keepWindow = false;
                if (empty && autoOn && !inMgr && sNpCanRun != null && sNpExit != null) eaNow = NpEaNow(s, out keepWindow);
                int kind = 0; string caller = "";
                IgMark m;
                InteractionInstance run = q.RunningInteraction;
                if (run != null && sIgMarks.TryGetValue(s.ObjectId.Value, out m) && m.Ii == run)
                {
                    long gap = m.Prev > 0 ? m.Last - m.Prev : 0;
                    long win = Math.Max(8L, gap + gap / 2);
                    if (now - m.Last <= win) { kind = m.Kind; caller = m.Caller; }
                }
                bool sync = false;
                if (!empty && head != null && run != null && kind == 0)
                {
                    InteractionInstance linked = run.LinkedInteractionInstance;
                    Sim partner = linked != null ? linked.InstanceActor : null;
                    if (partner != null && partner != s && partner.InteractionQueue != null)
                    {
                        InteractionQueue pq = partner.InteractionQueue;
                        sync = pq.RunningInteraction != linked && pq.GetCurrentInteraction() != linked;
                    }
                }
                int b = IdleGapCore.Classify(empty, autoOn, inMgr, eaNow, head != null, transition, s.IsRouting, kind, sync);
                string hn = b == IdleGapCore.kDelay ? (keepWindow ? "(active window)" : "(EA delay)")
                    : b == IdleGapCore.kPosture ? q.TransitionInteraction.GetType().Name
                    : empty ? "" : (head != null ? head.GetType().Name : (q.GetHeadInteraction() != null ? q.GetHeadInteraction().GetType().Name : ""));
                int st0 = sIg.StuckSpells;
                sIg.Add(s.ObjectId.Value, s == PlumbBob.SelectedActor ? 0 : 1, b, kIgSampleMin, head, hn, caller, s.FullName);
                if (sIg.StuckSpells > st0)
                {
                    c[kIgStuck]++;
                    DiagLine("idlegap: stuck >= " + sIg.StuckMin.ToString("0") + " sim-min: " + s.FullName + " in " + IdleGapCore.Names[b] + " " + hn + (caller.Length > 0 ? " (" + caller + ")" : ""));
                }
            }
        }

        static void IgError(Exception e)
        {
            int n = PatchCounters()[kIgErrors]++;
            sIgLastError = "idlegap: error: " + e.GetType().Name + ": " + e.Message + NpWhere(e);
            if (n < 3) DiagLine(sIgLastError);
        }

        static string IgReport()
        {
            int[] c = PatchCounters();
            return "idlegap: all " + sIg.Report(-1) + " | active " + sIg.Report(0) + " | others " + sIg.Report(1)
                + " | stuck spells " + sIg.StuckSpells + " (open " + sIg.StuckOpen + "), longest dead " + sIg.LongestDeadMin.ToString("0.0") + " sim-min (" + sIg.LongestDead + ")"
                + " | top wait callers (sim-min): " + IdleGapCore.Top(sIg.Callers, 12)
                + " | top dead heads (sim-min): " + IdleGapCore.Top(sIg.Heads, 16)
                + " | samples " + c[kIgSamples] + ", wait marks " + c[kIgMarks] + ", errors " + c[kIgErrors] + (sIgLastError.Length > 0 ? " (last: " + sIgLastError + ")" : "");
        }

        // IdleGapCheck result: the census; reset: start over; run: the rules with fixed cases
        public static object IdleGapCheck(string what)
        {
            if (what == "result") return IgReport();
            if (what == "reset") { sIg.Reset(); sIgMarks.Clear(); sIgSince = 0; return "idlegap: reset"; }
            if (what != "run") return "idlegap <run|result|reset>";
            bool ok = IdleGapCore.Classify(true, true, false, false, false, false, false, 0, false) == IdleGapCore.kDelay
                && IdleGapCore.Classify(false, true, false, false, true, false, false, 2, false) == IdleGapCore.kWaitLine
                && IdleGapCore.Classify(false, true, false, false, true, false, true, 2, false) == IdleGapCore.kWalk
                && IdleGapCore.Classify(false, true, false, false, true, true, false, 0, false) == IdleGapCore.kPosture
                && IdleGapCore.WaitKind("SocialInteraction", "Sims3.Gameplay.Socializing") == 1;
            return "idlegap check (switch " + (ShortcutOn("idlegaplog") ? "on" : "off") + "): rules " + (ok ? "ok" : "FAIL") + "; " + IgReport();
        }
    }
}
