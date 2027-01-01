using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // University lectures and labs (docs/8501). Eight switches, all ON by default but lecturestart. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   lecturequeue     [72030-72032] the end of a lecture or lab keeps the orders the player gave
    //   professorwait    [72033-72035] the professor goes on when the student he called on no longer asks
    //   lectureload      [72036-72038] a lecture or lab loaded from a save still notices who leaves, and ends cleanly
    //   staleclassmate   [72039-72041] a name on the student list that is no student any more stops no lecture and no tone
    //   lectureretry     [72042-72044] an NPC student whose action failed goes on, as the professor does
    //   lecturenoboard   [72045-72047] a professor without a whiteboard speaks at the podium
    //   lecturechairs    [72048-72050] a hall with fewer chairs than students still works
    //   lecturestart     [72051-72053] household students set out for a lecture or lab at EA's travel time before it begins; OFF
    public static partial class Fixes
    {
        const int kLecQueue = 72030, kLecWait = 72033, kLecLoad = 72036, kLecStale = 72039, kLecRetry = 72042, kLecBoard = 72045, kLecChairs = 72048, kLecStart = 72051;
        const BindingFlags kLecAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). LecDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool LecTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void LecDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool LecHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        const int kLecTries = 3;  // EA's kMaxProfessorTries of GivingLecture
        static readonly FieldInfo sLecStudents = typeof(AcademicSituationBase).GetField("mStudents", kLecAll), sLecProf = typeof(AcademicSituationBase).GetField("mProfessor", kLecAll),
            sLecEnd = typeof(AcademicSituationBase).GetField("mEndTime", kLecAll), sLecForced = typeof(Situation).GetField("mForcedInteractions", kLecAll);
        static readonly FieldInfo sLecPodium = typeof(AcademicLectureSituation).GetField("mPodium", kLecAll), sLecBoards = typeof(AcademicLectureSituation).GetField("mWhiteboards", kLecAll),
            sLecChairs = typeof(AcademicLectureSituation).GetField("mChairs", kLecAll), sLecSeats = typeof(AcademicLectureSituation).GetField("mChairAssignments", kLecAll);
        static readonly FieldInfo sLecCleaning = typeof(AcademicLectureSituation.GivingLecture).GetField("mCleaningUp", kLecAll), sLecAsk = typeof(AskQuestion).GetField("mProfessorInteraction", kLecAll);
        static readonly FieldInfo sLecSchedule = typeof(AcademicCareer).GetField("mCourseSchedule", kLecAll);
        static readonly MethodInfo sLecGone = typeof(AcademicSituationBase).GetMethod("OnObjectPendingDestruction", kLecAll), sLecMoved = typeof(AcademicSituationBase).GetMethod("OnSimChangedLot", kLecAll),
            sLecRemove = typeof(AcademicSituationBase).GetMethod("RemoveSim", kLecAll);
        static readonly MethodInfo sLecDone = typeof(AcademicLectureSituation.GivingLecture).GetMethod("ProfessorFinished", kLecAll), sLecFail = typeof(AcademicLectureSituation.GivingLecture).GetMethod("ProfessorFailed", kLecAll);
        static readonly Dictionary<ulong, int> sLecFails = new Dictionary<ulong, int>();  // failures in a row per NPC student
        static List<ulong> sLecEnded = new List<ulong>();  // what the last lecture had pushed: its list is gone when everyone is sent home
        public static Sim sLecTest;  // forced repro: this NPC counts as a Sim of the player

        static void ApplyLectureFixes()
        {
            bool queue = ShortcutOn("lecturequeue") && LecHave("lecturequeue", sLecStudents, "AcademicSituationBase.mStudents") && LecHave("lecturequeue", sLecForced, "Situation.mForcedInteractions")
                && LecHave("lecturequeue", sLecRemove, "AcademicSituationBase.RemoveSim");
            bool load = ShortcutOn("lectureload") && LecHave("lectureload", sLecStudents, "AcademicSituationBase.mStudents") && LecHave("lectureload", sLecGone, "AcademicSituationBase.OnObjectPendingDestruction")
                && LecHave("lectureload", sLecMoved, "AcademicSituationBase.OnSimChangedLot");
            bool start = ShortcutOn("lecturestart") && LecHave("lecturestart", sLecEnd, "AcademicSituationBase.mEndTime") && LecHave("lecturestart", sLecSchedule, "AcademicCareer.mCourseSchedule");
            bool chairs = ShortcutOn("lecturechairs") && LecHave("lecturechairs", sLecChairs, "AcademicLectureSituation.mChairs") && LecHave("lecturechairs", sLecSeats, "AcademicLectureSituation.mChairAssignments");
            bool retry = ShortcutOn("lectureretry") && LecHave("lectureretry", sLecStudents, "AcademicSituationBase.mStudents") && LecHave("lectureretry", sLecCleaning, "GivingLecture.mCleaningUp");
            if (queue || load)
                Patch(typeof(AcademicLectureSituation.GivingLecture), "CleanUp", Type.EmptyTypes, typeof(LecCleanHook), "CleanHook", "CleanOrig");  // for lecturequeue
            if (queue)
                Patch(typeof(AcademicSituationBase.EverybodyLeave), "GoHomeAndQuit", Type.EmptyTypes, typeof(LecHomeHook), "HomeHook", "HomeOrig");  // for lecturequeue
            if (ShortcutOn("professorwait") && LecHave("professorwait", sLecAsk, "AskQuestion.mProfessorInteraction"))
                Patch(typeof(AnswerQuestion), "WaitingForStudent", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(LecWaitHook), "WaitHook", "WaitOrig");
            if (load)
                Patch(typeof(AcademicSituationBase), "RemoveSim", new Type[] { typeof(Sim) }, typeof(LecRemoveHook), "RemoveHook", "RemoveOrig");  // for lectureload
            if (load || start)
            {
                World.OnWorldLoadFinishedEventHandler -= LecWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += LecWorldLoaded;
            }
            if (ShortcutOn("staleclassmate"))
            {
                Patch(typeof(AcademicSituationBase.FindStudentSims), "Init", new Type[] { typeof(AcademicSituationBase) }, typeof(LecFindHook), "InitHook", "InitOrig");
                Patch(typeof(AcademicCourse.SocializeTone), "Update", new Type[] { typeof(InteractionInstance) }, typeof(LecToneHook), "UpdateHook", "UpdateOrig");
                Patch(typeof(AcademicCareer), "SetNewProfessor", new Type[] { typeof(SimDescription) }, typeof(LecProfHook), "SetHook", "SetOrig");
            }
            if (retry)
            {
                Patch(typeof(AcademicLectureSituation.GivingLecture), "StudentInteractionFailed", new Type[] { typeof(Sim), typeof(float) }, typeof(LecRetryHook), "FailHook", "FailOrig");  // for lectureretry
                Patch(typeof(AcademicLectureSituation.GivingLecture), "StudentFinished", new Type[] { typeof(Sim), typeof(float) }, typeof(LecRetryHook), "DoneHook", "DoneOrig");  // for lectureretry
                Patch(typeof(AcademicLabSituation), "LabSituationFailed", new Type[] { typeof(Sim), typeof(float) }, typeof(LecLabRetryHook), "FailHook", "FailOrig");  // for lectureretry
                Patch(typeof(AcademicLabSituation), "LabSituationFinished", new Type[] { typeof(Sim), typeof(float) }, typeof(LecLabRetryHook), "DoneHook", "DoneOrig");  // for lectureretry
            }
            if (ShortcutOn("lecturenoboard") && LecHave("lecturenoboard", sLecPodium, "AcademicLectureSituation.mPodium") && LecHave("lecturenoboard", sLecBoards, "AcademicLectureSituation.mWhiteboards")
                && LecHave("lecturenoboard", sLecProf, "AcademicSituationBase.mProfessor") && LecHave("lecturenoboard", sLecDone, "GivingLecture.ProfessorFinished") && LecHave("lecturenoboard", sLecFail, "GivingLecture.ProfessorFailed"))
                Patch(typeof(AcademicLectureSituation.GivingLecture), "PushRandomProfessorInteraction", Type.EmptyTypes, typeof(LecBoardHook), "PushHook", "PushOrig");
            if (chairs || start)
                Patch(typeof(AcademicLectureSituation.GivingLecture), "PushRandomStudentInteraction", new Type[] { typeof(Sim), typeof(bool) }, typeof(LecPushHook), "PushHook", "PushOrig");  // for lecturechairs
            if (start)
                Patch(typeof(AcademicLabSituation), "PushLabSituationInteraction", new Type[] { typeof(Sim) }, typeof(LecLabPushHook), "PushHook", "PushOrig");  // for lecturestart
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this an order of the player that the lecture did not give?
        internal static bool LecOrder(bool autonomous, ulong id, List<ulong> ours) { return !autonomous && !ours.Contains(id); }

        // Hours until the student sets out: 0 = now. untilEnd counts to the end hour, long is the length of the class.
        internal static float LecDelay(float untilEnd, float length, float travel) { float d = untilEnd - length - travel; return d > 0f && untilEnd - length < 24f ? d : 0f; }

        // Can the professor only speak at the podium?
        internal static bool LecPodiumOnly(int boards, bool atPodium, bool asked) { return boards == 0 && atPodium && !asked; }

        // ---- helpers -----------------------------------------------------------------------------------------------------

        static bool LecPlayer(Sim s) { return s != null && !s.HasBeenDestroyed && (s.IsSelectable || s == sLecTest); }

        static List<Sim> LecStudentsOf(AcademicSituationBase p) { return p != null ? (List<Sim>)sLecStudents.GetValue(p) : null; }

        // The actions this situation has pushed on its Sims.
        static List<ulong> LecOurs(Situation s)
        {
            List<ulong> r = new List<ulong>();
            foreach (Pair<Sim, ulong> x in (List<Pair<Sim, ulong>>)sLecForced.GetValue(s)) r.Add(x.Second);
            return r;
        }

        // The orders of the player that still stand. A cancelled action can stay in the queue while it winds down: it is no order any more.
        // A follow-up keeps the group of the action it follows. The answer to another Sim's radio report is put in the queue by that Sim's action.
        static List<ulong> LecOrders(Sim s, List<ulong> ours)
        {
            List<ulong> r = new List<ulong>();
            if (s.InteractionQueue != null) foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && !i.Cancelled && !(i is Sims3.Gameplay.Objects.HobbiesSkills.MobileRadioStation.RespondToRadioStation) && !ours.Contains(i.GroupId) && LecOrder(i.Autonomous, i.Id, ours)) r.Add(i.Id);
            return r;
        }

        static bool LecDead(Sim s) { return s == null || s.HasBeenDestroyed || s.InteractionQueue == null || s.Motives == null; }

        static int LecDropDead(List<Sim> l)
        {
            int n = 0;
            for (int i = l.Count - 1; i >= 0; i--) if (LecDead(l[i])) { l.RemoveAt(i); n++; }
            return n;
        }

        // ---- lecturequeue ------------------------------------------------------------------------------------------------

        public class LecCleanHook
        {
            public void CleanHook()
            {
                AcademicLectureSituation.GivingLecture g = (AcademicLectureSituation.GivingLecture)(object)this;
                List<Sim> all = null, keep = null;
                List<ulong> ours = null, orders = null;
                try
                {
                    all = LecStudentsOf(g.Parent);
                    if (all != null && all.Exists(LecDead) && LecTry("lectureload", kLecLoad)) LecDone(LecDropDead(all) > 0, kLecLoad);
                    if (all != null)
                    {
                        ours = LecOurs(g);
                        sLecEnded = ours;
                        orders = new List<ulong>();
                        foreach (Sim s in all)
                        {
                            if (!LecPlayer(s)) continue;
                            List<ulong> o = LecOrders(s, ours);
                            if (o.Count == 0 || !LecTry("lecturequeue", kLecQueue)) continue;
                            if (keep == null) keep = new List<Sim>();
                            keep.Add(s); orders.AddRange(o);
                        }
                        if (keep != null) foreach (Sim s in keep) all.Remove(s);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLecQueue + 2]++; }
                try { CleanOrig(); }
                finally { if (keep != null) all.AddRange(keep); }
                if (keep == null) return;
                try
                {
                    int left = 0;
                    foreach (Sim s in keep)
                    {
                        foreach (ulong id in ours) s.InteractionQueue.CancelInteraction(id, ExitReason.UserCanceled);  // as EA's CancelAllInteractions, but only the lecture's own
                        if (s.BuffManager != null && s.DegreeManager != null && !s.DegreeManager.HasTriggeredFirstLectureBuff)
                        {
                            s.DegreeManager.HasTriggeredFirstLectureBuff = true;
                            s.BuffManager.AddElement(BuffNames.FirstLecture, Origin.None);
                        }
                        left += LecOrders(s, ours).Count;
                    }
                    LecDone(left >= orders.Count, kLecQueue);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLecQueue + 2]++; }
            }
            public void CleanOrig() { }
        }

        // Five minutes after the end everyone is sent home (lectures and labs).
        public class LecHomeHook
        {
            public void HomeHook()
            {
                AcademicSituationBase p = ((AcademicSituationBase.EverybodyLeave)(object)this).Parent;
                try
                {
                    List<Sim> all = LecStudentsOf(p);
                    List<ulong> ours = all != null ? LecOurs(p) : null;  // a lab's last action runs until the lab itself ends, which is after this
                    if (ours != null) ours.AddRange(sLecEnded);
                    if (all != null)
                        foreach (Sim s in new List<Sim>(all))
                        {
                            if (!LecPlayer(s) || LecOrders(s, ours).Count == 0 || !LecTry("lecturequeue", kLecQueue)) continue;
                            all.Remove(s);
                            ((LecSimFn)Bind(typeof(LecSimFn), p, sLecRemove))(s);  // leaves the class as at its end: motives and role
                            EventTracker.SendEvent(new AcademicEvent(EventTypeId.kAttendedUniversityClass, s, p.Major));
                            LecDone(!all.Contains(s), kLecQueue);
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLecQueue + 2]++; }
                HomeOrig();
            }
            public void HomeOrig() { }
        }

        delegate void LecSimFn(Sim s);

        // ---- professorwait -----------------------------------------------------------------------------------------------

        public class LecWaitHook
        {
            // Runs every tick while the professor waits for the question.
            public void WaitHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                try
                {
                    AnswerQuestion a = (AnswerQuestion)(object)this;
                    if (!a.mStudentFinishedAsking && !LecStillAsks(a) && LecTry("professorwait", kLecWait))
                    {
                        a.InstanceActor.AddExitReason(ExitReason.Finished);
                        LecDone(a.InstanceActor.HasExitReason(ExitReason.Finished), kLecWait);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLecWait + 2]++; }
                WaitOrig(smc, ld);
            }
            public void WaitOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        static bool LecStillAsks(AnswerQuestion a)
        {
            Sim s = a.InteractionObjectPair.Target as Sim;
            AskQuestion q = s != null && !s.HasBeenDestroyed && s.InteractionQueue != null ? s.InteractionQueue.GetCurrentInteraction() as AskQuestion : null;
            return q != null && sLecAsk.GetValue(q) == a;
        }

        // ---- lectureload -------------------------------------------------------------------------------------------------

        static void LecWorldLoaded(object sender, EventArgs e)
        {
            sLecFails.Clear();
            LecAfterLoad(AcademicLectureSituation.Instance);
            LecAfterLoad(AcademicLabSituation.Instance);
        }

        // EA adds these two handlers in the constructor only; a loaded situation has none (world load; also from the forced repro).
        public static void LecAfterLoad(AcademicSituationBase p)
        {
            if (p == null || p.SituationExited) return;
            try
            {
                if (LecTry("lectureload", kLecLoad))
                {
                    EventHandler gone = (EventHandler)Bind(typeof(EventHandler), p, sLecGone);
                    Sim.OnLotChanged moved = (Sim.OnLotChanged)Bind(typeof(Sim.OnLotChanged), p, sLecMoved);
                    World.OnObjectPendingDestructionEventHandler -= gone;
                    World.OnObjectPendingDestructionEventHandler += gone;
                    Sim.OnLotChangedEvent -= moved;
                    Sim.OnLotChangedEvent += moved;
                    LecDone(true, kLecLoad);
                }
                if (ShortcutOn("lecturestart")) foreach (Sim s in new List<Sim>(LecStudentsOf(p))) if (LecPlayer(s)) LecSend(p, s);  // the alarm of a waiting student is not saved
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLecLoad + 2]++; }
        }

        public class LecRemoveHook
        {
            public void RemoveHook(Sim s)
            {
                if (!LecDead(s) || !LecTry("lectureload", kLecLoad)) { RemoveOrig(s); return; }
                LecDone(true, kLecLoad);  // nothing to give back to a Sim that is gone; EA throws here and the situation never ends
            }
            public void RemoveOrig(Sim s) { }
        }

        // ---- staleclassmate ----------------------------------------------------------------------------------------------

        static bool LecNoStudent(ulong id)
        {
            SimDescription d = SimDescription.Find(id);
            return d == null || d.OccupationAsAcademicCareer == null || d.OccupationAsAcademicCareer.DegreeInformation == null;
        }

        static void LecDropStale()
        {
            try
            {
                List<ulong> l = AcademicCareer.sAcademicSims;
                if (l == null || !l.Exists(LecNoStudent) || !LecTry("staleclassmate", kLecStale)) return;
                l.RemoveAll(LecNoStudent);
                LecDone(!l.Exists(LecNoStudent), kLecStale);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLecStale + 2]++; }
        }

        public class LecFindHook
        {
            public void InitHook(AcademicSituationBase parent) { LecDropStale(); InitOrig(parent); }
            public void InitOrig(AcademicSituationBase parent) { }
        }

        public class LecToneHook
        {
            public void UpdateHook(InteractionInstance i) { LecDropStale(); UpdateOrig(i); }
            public void UpdateOrig(InteractionInstance i) { }
        }

        public class LecProfHook
        {
            public static void SetHook(SimDescription d) { LecDropStale(); SetOrig(d); }
            public static void SetOrig(SimDescription d) { }
        }

        // ---- lectureretry ------------------------------------------------------------------------------------------------

        // May this student try again? NPCs only: a cancel by the player is an order.
        static bool LecAgain(AcademicSituationBase p, Sim s)
        {
            if (p == null || LecDead(s) || LecPlayer(s) || s.LotCurrent == null || p.Lot == null || s.LotCurrent != p.Lot || p.SituationExited || !LecStudentsOf(p).Contains(s)) return false;
            int n;
            sLecFails.TryGetValue(s.SimDescription.SimDescriptionId, out n);
            if (n >= kLecTries || !LecTry("lectureretry", kLecRetry)) return false;
            sLecFails[s.SimDescription.SimDescriptionId] = n + 1;
            return true;
        }

        static void LecWorked(Sim s) { if (s != null && s.SimDescription != null) sLecFails.Remove(s.SimDescription.SimDescriptionId); }

        public class LecRetryHook
        {
            public void FailHook(Sim s, float x)
            {
                FailOrig(s, x);
                try
                {
                    AcademicLectureSituation.GivingLecture g = (AcademicLectureSituation.GivingLecture)(object)this;
                    if ((bool)sLecCleaning.GetValue(this) || !LecAgain(g.Parent, s)) return;
                    g.PushRandomStudentInteraction(s, false);
                    LecDone(true, kLecRetry);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLecRetry + 2]++; }
            }
            public void FailOrig(Sim s, float x) { }
            public void DoneHook(Sim s, float x) { LecWorked(s); DoneOrig(s, x); }
            public void DoneOrig(Sim s, float x) { }
        }

        public class LecLabRetryHook
        {
            public void FailHook(Sim s, float x)
            {
                FailOrig(s, x);
                try
                {
                    AcademicLabSituation l = (AcademicLabSituation)(object)this;
                    if (!(l.Child is AcademicLabSituation.BeAtAcademicLab) || !LecAgain(l, s)) return;
                    l.PushLabSituationInteraction(s);
                    LecDone(true, kLecRetry);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLecRetry + 2]++; }
            }
            public void FailOrig(Sim s, float x) { }
            public void DoneHook(Sim s, float x) { LecWorked(s); DoneOrig(s, x); }
            public void DoneOrig(Sim s, float x) { }
        }

        // ---- lecturenoboard ----------------------------------------------------------------------------------------------

        public class LecBoardHook
        {
            public void PushHook()
            {
                try
                {
                    AcademicLectureSituation.GivingLecture g = (AcademicLectureSituation.GivingLecture)(object)this;
                    AcademicLectureSituation p = g.Parent;
                    Sim prof = p != null ? p.Professor : null;
                    IPodium podium = p != null ? (IPodium)sLecPodium.GetValue(p) : null;
                    IList boards = p != null ? (IList)sLecBoards.GetValue(p) : null;
                    if (Simulator.CheckYieldingContext(false) && prof != null && !prof.HasBeenDestroyed && podium != null && boards != null && prof.LotCurrent == p.Lot
                        && LecPodiumOnly(boards.Count, prof.RoomId == podium.RoomId, LecStudentsOf(p).Exists(LecAsks)) && LecTry("lecturenoboard", kLecBoard))
                    {
                        // EA's push of the podium half
                        InteractionInstance i = g.ForceSituationSpecificInteraction(podium, prof, podium.GetRandomLectureInteraction(), null, (Callback)Bind(typeof(Callback), g, sLecDone),
                            (Callback)Bind(typeof(Callback), g, sLecFail), new InteractionPriority(InteractionPriorityLevel.UserDirected, 1f));
                        LecDone(i != null, kLecBoard);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLecBoard + 2]++; }
                PushOrig();
            }
            public void PushOrig() { }
        }

        static bool LecAsks(Sim s) { return s != null && !s.HasBeenDestroyed && s.InteractionQueue != null && s.InteractionQueue.GetCurrentInteraction() is AskQuestion; }

        // ---- lecturechairs, lecturestart ---------------------------------------------------------------------------------

        public class LecPushHook
        {
            public void PushHook(Sim s, bool allowQuestion)
            {
                try
                {
                    AcademicLectureSituation.GivingLecture g = (AcademicLectureSituation.GivingLecture)(object)this;
                    AcademicLectureSituation p = g.Parent;
                    if (p != null && !LecDead(s) && Simulator.CheckYieldingContext(false))
                    {
                        if (s.LotCurrent != p.Lot) { if (LecPlayer(s) && !(s.CurrentInteraction is AttendAcademicLectureSituation) && LecLater(p, s)) return; }
                        else if (!s.Posture.Satisfies(CommodityKind.Sitting, s))
                        {
                            IList chairs = (IList)sLecChairs.GetValue(p);
                            Dictionary<ulong, int> seats = (Dictionary<ulong, int>)sLecSeats.GetValue(p);
                            int seat;
                            if (chairs != null && seats != null && (chairs.Count == 0 || seats.TryGetValue(s.SimDescription.SimDescriptionId, out seat) && seat >= chairs.Count) && LecTry("lecturechairs", kLecChairs))
                            {
                                seats.Remove(s.SimDescription.SimDescriptionId);  // EA then looks for a free chair
                                LecDone(!seats.ContainsKey(s.SimDescription.SimDescriptionId), kLecChairs);
                                if (chairs.Count == 0) return;
                            }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLecChairs + 2]++; }
                PushOrig(s, allowQuestion);
            }
            public void PushOrig(Sim s, bool allowQuestion) { }
        }

        public class LecLabPushHook
        {
            public void PushHook(Sim s)
            {
                try
                {
                    AcademicLabSituation l = (AcademicLabSituation)(object)this;
                    if (!LecDead(s) && s.LotCurrent != l.Lot && LecPlayer(s) && !(s.CurrentInteraction is AttendAcademicLabSituation) && Simulator.CheckYieldingContext(false) && LecLater(l, s)) return;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLecStart + 2]++; }
                PushOrig(s);
            }
            public void PushOrig(Sim s) { }
        }

        // The length of this lecture or lab in the schedule of the student, or -1.
        static float LecLength(AcademicSituationBase p, Sim s)
        {
            AcademicCareer c = s.OccupationAsAcademicCareer;
            List<AcademicCareer.CourseCreationSpec> l = c != null ? (List<AcademicCareer.CourseCreationSpec>)sLecSchedule.GetValue(c) : null;
            float end = (float)sLecEnd.GetValue(p);
            if (l != null)
                foreach (AcademicCareer.CourseCreationSpec x in l)
                    if (x.mIsSituationBased && Math.Abs(x.mJobCreationSpec.JobStaticData.JobStartTime + x.mJobCreationSpec.JobStaticData.HoursAvailable - end) < 0.01f) return x.mJobCreationSpec.JobStaticData.HoursAvailable;
            return -1f;
        }

        // Too early to set out? Then an alarm sends him at EA's travel time before the start.
        static bool LecLater(AcademicSituationBase p, Sim s)
        {
            float length = LecLength(p, s), wait = length > 0f ? LecDelay(SimClock.HoursUntil((float)sLecEnd.GetValue(p)), length, s.OccupationAsAcademicCareer.AverageTimeToReachWork) : 0f;
            if (wait <= 0f || !LecTry("lecturestart", kLecStart)) return false;
            AlarmHandle h = s.AddAlarm(wait, TimeUnit.Hours, delegate { LecSend(p, s); }, "ts3fixes: set out for class", AlarmType.NeverPersisted);
            LecDone(h != AlarmHandle.kInvalidHandle, kLecStart);
            return h != AlarmHandle.kInvalidHandle;
        }

        // Sends a waiting student now, unless he is there, on his way, or no longer part of it.
        static void LecSend(AcademicSituationBase p, Sim s)
        {
            if (LecDead(s) || p.SituationExited || !LecStudentsOf(p).Contains(s) || s.LotCurrent == p.Lot || s.InteractionQueue.HasInteractionOfType(typeof(VisitCommunityLot))) return;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                if (LecDead(s) || p.SituationExited) return;
                AcademicLectureSituation.GivingLecture g = p.Child as AcademicLectureSituation.GivingLecture;
                AcademicLabSituation l = p as AcademicLabSituation;
                if (g != null) g.PushRandomStudentInteraction(s, false);
                else if (l != null && l.Child is AcademicLabSituation.BeAtAcademicLab) l.PushLabSituationInteraction(s);
            }));
        }
    }
}
