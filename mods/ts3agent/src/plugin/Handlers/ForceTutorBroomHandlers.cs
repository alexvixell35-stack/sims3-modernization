using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repro for docs/12254 (one agent step; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // tutorwait is SIMULATED in one command: EA's own orders lie in the lists of two NPCs and EA's own methods are called.
    public static partial class Handlers
    {
        static void RegisterForceTutorBroom()
        {
            Dispatcher.Register("tutorwait_force", delegate (Args a) { return FtubRun(a, 0); });
        }

        static readonly string[] kFtubSwitch = { "tutorwait" };
        static readonly int[] kFtubWould = { 115310 };
        const BindingFlags kFtubAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtubBase;
        static bool sFtubSet;
        static readonly Sim[] sFtubSims = new Sim[2];        // tutor, pupil
        // An idle human NPC on a lot, not one of these; who doesn't walk. A pupil has a school.
        static Sim FtubPick(bool pupil, params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || Array.IndexOf(not, s) >= 0 || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.IsSleeping || s.Household == null || s.Parent != null || s.IsRouting || s.LotCurrent == null || s.LotCurrent.IsWorldLot) continue;
                SimDescription d = s.SimDescription;
                if (d.IsPregnant || d.IsGhost || d.IsRobot || d.IsMummy || d.IsImaginaryFriend || s.Service != null || d.AssignedRole != null) continue;
                if (pupil ? !(d.ChildOrAbove && d.TeenOrBelow && s.School != null) : !d.YoungAdultOrAbove || d.Elder) continue;
                return s;
            }
            throw new McpException("no idle " + (pupil ? "child or teen of a school" : "adult") + " NPC on a lot (setup failure)");
        }

        // ---- tutorwait: three endings, each with a tutoring of its own ---------------------------------------------------------

        static readonly string[] kFtubEnding = { "lesson taken out, tutor waits on for nobody", "tutor stops, pupil's present order broken off", "tutor stops, his lesson stays on the pupil's list" };
        static readonly string[] kFtubMarks = { "mIsHeadInteractionActive", "mIsHeadInteractionLocked", "mInteractionTimerRunning", "mBabyOrToddlerTransitionTargetInteraction" };
        static string sFtubSeen;
        static bool sFtubBug, sFtubMixed;  // all broken; the endings disagree, or one of them counted neither way

        static InteractionInstance FtubOrder(string cls, TutorObject t, Sim s)
        {
            FieldInfo f = typeof(TutorObject).GetNestedType(cls, kFtubAll).GetField("Singleton", kFtubAll);
            return ((InteractionDefinition)f.GetValue(null)).CreateInstance(t, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // Puts the order at the head of the emptied list, as the one at work.
        static void FtubAtWork(Sim s, InteractionInstance order)
        {
            InteractionQueue q = s.InteractionQueue;
            if (!q.Add(order)) throw new McpException("setup: EA's test refuses " + order.GetType().Name);
            typeof(InteractionQueue).GetField(kFtubMarks[0], kFtubAll).SetValue(q, true);
            typeof(InteractionQueue).GetField(kFtubMarks[1], kFtubAll).SetValue(q, true);
            order.InteractionStartedAt = SimClock.CurrentTime();
            if (s.CurrentInteraction != order) throw new McpException("setup: " + order.GetType().Name + " does not count as the order at work");
        }

        // EA's once-a-minute look of the waiting tutor (the fix hooks it).
        static void FtubLook(InteractionInstance tutors)
        {
            MethodInfo m = tutors.GetType().GetMethod("WaitForStudentLoopDel", kFtubAll);
            if (m == null) throw new McpException("setup: the tutor's look was not found");
            ((InteractionInstance.InsideLoopFunction)Delegate.CreateDelegate(typeof(InteractionInstance.InsideLoopFunction), tutors, m))(null, default(InteractionInstance.LoopData));  // bind-ok: concrete method of a sealed class
        }

        // SIMULATED, within this one command: the lists of both Sims are laid aside; the tutor's order and an order of the pupil lie at the head as
        // the ones at work, and EA's AddNext puts the lesson behind the pupil's, as TutorSim.Run does. Run itself can't be called: EA refuses its
        // walk outside the Sim's own task. Nobody walks or teaches; lists, marks, exit reasons and levels are put back at the end.
        static bool FtubEnding(int part)
        {
            Sim tutor = sFtubSims[0], pupil = sFtubSims[1];
            Sim[] both = { tutor, pupil };
            FieldInfo lf = typeof(InteractionQueue).GetField("mInteractionList", kFtubAll);
            if (lf == null) throw new McpException("setup: the list of orders was not found");
            FieldInfo[] marks = new FieldInfo[kFtubMarks.Length];
            for (int i = 0; i < marks.Length; i++)
                if ((marks[i] = typeof(InteractionQueue).GetField(kFtubMarks[i], kFtubAll)) == null) throw new McpException("setup: " + kFtubMarks[i] + " was not found");
            List<InteractionInstance>[] lists = new List<InteractionInstance>[2], kept = new List<InteractionInstance>[2];
            object[][] was = new object[2][];
            ExitReason[] reasons = new ExitReason[2];
            Sim.SyncLevel[] levels = new Sim.SyncLevel[2];
            TutorObject t = GlobalFunctions.CreateObjectOutOfWorld("TutorObject") as TutorObject;
            if (t == null) throw new McpException("setup: the game made no tutor object");
            for (int k = 0; k < 2; k++)
            {
                lists[k] = (List<InteractionInstance>)lf.GetValue(both[k].InteractionQueue);
                kept[k] = new List<InteractionInstance>(lists[k]);
                was[k] = new object[marks.Length];
                for (int i = 0; i < marks.Length; i++) was[k][i] = marks[i].GetValue(both[k].InteractionQueue);
                reasons[k] = both[k].ExitReason;
                levels[k] = both[k].SynchronizationLevel;
            }
            try
            {
                foreach (List<InteractionInstance> l in lists) l.Clear();
                foreach (Sim s in both) s.ClearExitReasons();
                t.Tutor = tutor;
                t.Student = pupil;
                InteractionInstance teaches = FtubOrder("TutorSim", t, tutor), lesson = FtubOrder("GetTutored", t, pupil);
                InteractionInstance present = Sim.WaitToBeTalkedTo.Singleton.CreateInstance(tutor, pupil, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                FtubAtWork(tutor, teaches);
                FtubAtWork(pupil, present);
                pupil.SynchronizationLevel = Sim.SyncLevel.NotStarted;  // as EA's Run leaves them
                tutor.SynchronizationLevel = Sim.SyncLevel.Routed;
                if (!pupil.InteractionQueue.AddNext(lesson)) throw new McpException("setup: EA's test refuses the lesson");
                if (pupil.CurrentInteraction != present || lists[1].IndexOf(lesson) != 1 || pupil.HasExitReason() || tutor.HasExitReason())
                    throw new McpException("setup: the lesson does not wait behind the pupil's present order");

                if (part == 0)
                {
                    pupil.InteractionQueue.CancelInteraction(lesson.Id, ExitReason.UserCanceled);
                    if (lists[1].Contains(lesson)) throw new McpException("setup: the lesson is still on the list");
                    FtubLook(teaches);
                    return !tutor.HasExitReason();
                }
                tutor.InteractionQueue.CancelInteraction(teaches.Id, ExitReason.UserCanceled);
                if (!tutor.HasExitReason(ExitReason.UserCanceled)) throw new McpException("setup: the tutor's order was not cancelled");
                if (part == 1)
                {
                    FtubLook(teaches);
                    if (t.Student != null) t.Student.AddExitReason(ExitReason.Canceled);  // the next step of EA's Run, copied: it stands in the middle of Run
                    bool cut = pupil.HasExitReason(ExitReason.CanceledByScript);         // what ends his present order
                    tutor.InteractionQueue.DeQueue(false);
                    return cut;
                }
                tutor.InteractionQueue.DeQueue(false);  // EA's end of an order, with its clean-up; no look before it, as in the first minute
                if (lists[0].Contains(teaches)) throw new McpException("setup: the tutor's order is still on the list");
                return lists[1].Contains(lesson) && lesson.Test();  // EA lets him begin it
            }
            finally
            {
                for (int k = 0; k < 2; k++)
                {
                    lists[k].Clear();
                    lists[k].AddRange(kept[k]);
                    for (int i = 0; i < marks.Length; i++) marks[i].SetValue(both[k].InteractionQueue, was[k][i]);
                    both[k].ClearExitReasons();
                    if (reasons[k] != ExitReason.None) both[k].AddExitReason(reasons[k]);
                    both[k].SynchronizationLevel = levels[k];
                }
                if (!t.HasBeenDestroyed) t.Destroy();
            }
        }

        static void FtubEndings(int[] c)
        {
            foreach (Sim s in sFtubSims) if (s == null || s.HasBeenDestroyed || s.IsRouting) throw new McpException("setup: a test Sim is gone or walks");
            string seen = "";
            int broken = 0, repaired = 0;
            for (int h = 0; h < 3; h++)
            {
                int would = c[kFtubWould[0]], fixd = c[kFtubWould[0] + 1];
                bool bad = FtubEnding(h);
                would = c[kFtubWould[0]] - would; fixd = c[kFtubWould[0] + 1] - fixd;
                bool b = bad && would > 0 && fixd == 0, f = !bad && fixd > 0 && would == 0;
                if (b) broken++;
                if (f) repaired++;
                seen += (h == 0 ? "SIMULATED, " : "; ") + kFtubEnding[h] + " " + bad + " (" + (b ? "broken" : f ? "fixed" : "neither: would " + would + ", fixed " + fixd) + ")";
            }
            sFtubBug = broken == 3;
            sFtubMixed = broken < 3 && repaired < 3;
            sFtubSeen = seen;
        }

        static object FtubRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtubSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtubUndo(); sFtubSet = true; FtubSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtubSet; FtubUndo(); return r; }
            if (!sFtubSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115312) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtubBase = (int[])c.Clone(); FtubTrigger(part, c); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtubBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtubWould[part];
            int would = c[ws] - sFtubBase[ws], fixd = c[ws + 1] - sFtubBase[ws + 1], err = c[ws + 2] - sFtubBase[ws + 2];
            bool bug, mixed;
            string detail = FtubRead(part, out bug, out mixed);
            bool? on = ModOn(sw);
            string verdict = err > 0 || mixed ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtubSetup(int part, Dictionary<string, object> r)
        {
            for (int k = 0; k < 2; k++) sFtubSims[k] = FtubPick(k == 1, sFtubSims);
        }

        static void FtubTrigger(int part, int[] c)
        {
            FtubEndings(c);
        }

        static string FtubRead(int part, out bool bug, out bool mixed)
        {
            if (sFtubSeen == null) throw new McpException("setup: the trigger did not come to its end, no verdict");
            bug = sFtubBug;
            mixed = sFtubMixed;
            return sFtubSeen;
        }

        static void FtubUndo()
        {
            Array.Clear(sFtubSims, 0, 2); sFtubBug = sFtubMixed = false;
            sFtubSet = false; sFtubBase = null; sFtubSeen = null;
        }
    }
}
