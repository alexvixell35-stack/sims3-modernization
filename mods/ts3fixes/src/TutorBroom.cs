using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two orders that belong together and do not notice when the other Sim is gone (docs/12254). Both ON by default. No tuning value
    // changes, no waiting limit. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   tutorwait      [115310-115312] school tutoring: tutor and pupil notice when the other one drops out
    //   broomtipgone   [115313-115315] nobody pays a broom rider who left while the spectator walked to the tip jar
    //
    // tutorwait: the tutor's order puts the lesson into the pupil's queue, not linked, and waits. EA's own answers are used: the tutor's
    //   wait ends by itself when the lesson has no pupil (Target.Student == null), and EA's "break off what the pupil does" is skipped then.
    public static partial class Fixes
    {
        const int kTubrTutor = 115310, kTubrTip = 115313;
        const BindingFlags kTubrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const ExitReason kTubrDone = ExitReason.Finished | ExitReason.StageComplete;  // what EA's loop counts as a good end

        static readonly Type sTubrTutor = typeof(TutorObject).GetNestedType("TutorSim", kTubrAll), sTubrLesson = typeof(TutorObject).GetNestedType("GetTutored", kTubrAll);
        static readonly FieldInfo sTubrRider = typeof(MagicBroomArena).GetField("mCurrentPerformer", kTubrAll);

        static void ApplyTutorBroom()
        {
            if (ShortcutOn("tutorwait"))
            {
                if (sTubrTutor == null || sTubrLesson == null) AppliedLog().Add("tutorwait: not found: TutorObject+TutorSim or +GetTutored");
                else
                {
                    Patch(sTubrTutor, "WaitForStudentLoopDel", null, typeof(TubrWaitHook), "WaitHook", "WaitOrig");
                    Patch(sTubrTutor, "Cleanup", Type.EmptyTypes, typeof(TubrTutorEndHook), "TutorEndHook", "TutorEndOrig");
                    Patch(sTubrLesson, "Cleanup", Type.EmptyTypes, typeof(TubrPupilEndHook), "PupilEndHook", "PupilEndOrig");
                }
            }
            if (ShortcutOn("broomtipgone"))
            {
                if (sTubrRider == null) AppliedLog().Add("broomtipgone: not found: MagicBroomArena.mCurrentPerformer");
                else Patch(typeof(MagicBroomArena), "RouteToTipJar", new Type[] { typeof(Sim) }, typeof(TubrTipHook), "JarHook", "JarOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The tutor waits and the lesson is neither in the pupil's queue nor begun: it will never come.
        internal static bool TubrLost(bool pupil, bool queued, bool begun) { return pupil && !queued && !begun; }

        // The pupil's lesson is over: does the tutor still have to be told? Not when EA has told him that the lesson is done. A tutor who
        // still waits is told in any case: a "done" would only start a lesson with nobody.
        internal static bool TubrTellTutor(bool waits, bool done) { return waits || !done; }

        // The spectator stands at the jar: is there anybody to pay?
        internal static bool TubrNoTip(bool atJar, bool rider) { return atJar && !rider; }

        // ---- tutorwait -----------------------------------------------------------------------------------------------------

        static bool TubrTry(int would)
        {
            if (ShortcutOn("tutorwait")) return true;
            PatchCounters()[would]++;
            return false;
        }

        // The lesson of this tutoring in the pupil's queue (waiting or running), or null.
        static InteractionInstance TubrLessonOf(Sim pupil, TutorObject t)
        {
            if (pupil == null || pupil.HasBeenDestroyed || pupil.InteractionQueue == null) return null;
            foreach (InteractionInstance i in pupil.InteractionQueue.InteractionList)
                if (i != null && i.Target == t && sTubrLesson.IsInstanceOfType(i)) return i;
            return null;
        }

        // The tutor is gone. A lesson that still waits in the pupil's queue is taken out; what the pupil does now goes on. A pupil who is
        // in the lesson and does not know yet gets EA's own signal.
        static void TubrTutorGone(TutorObject t, Sim pupil)
        {
            InteractionInstance lesson = TubrLessonOf(pupil, t);
            if (lesson == null) return;
            if (pupil.CurrentInteraction == lesson)
            {
                if (pupil.HasExitReason() || !TubrTry(kTubrTutor)) return;
                pupil.AddExitReason(ExitReason.Canceled);
            }
            else
            {
                if (!TubrTry(kTubrTutor)) return;
                t.Student = null;
                pupil.InteractionQueue.RemoveInteractionByRef(lesson);
            }
            PatchCounters()[kTubrTutor + 1]++;
        }

        // One look of the waiting tutor, before EA's own.
        static void TubrLook(TutorObject t)
        {
            Sim pupil = t.Student;
            if (!TubrLost(pupil != null, TubrLessonOf(pupil, t) != null, pupil != null && pupil.SynchronizationLevel == Sim.SyncLevel.Started) || !TubrTry(kTubrTutor)) return;
            t.Student = null;  // EA's look ends the wait
            PatchCounters()[kTubrTutor + 1]++;
        }

        static void TubrError(int slot, string sw, Exception e)
        {
            int[] c = PatchCounters();
            if (c[slot]++ < 5) DiagLine(sw + ": " + e.GetType().Name + ": " + e.Message);
        }

        public class TubrWaitHook
        {
            // EA's loop calls this once a sim-minute. From the first call on the wait goes on in here, at the same pace, because EA's loop
            // breaks off the pupil's present order as soon as it sees that the tutor stops.
            public void WaitHook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                InteractionInstance me = (InteractionInstance)(object)this;
                Sim tutor = me.InstanceActor;
                TutorObject t = me.Target as TutorObject;
                if (tutor == null || t == null) { WaitOrig(smc, data); return; }
                InteractionTuning tun = me.InteractionObjectPair.Tuning;
                ExitReason ends = ExitReason.Default;
                if (tun != null && tun.mTradeoff != null && tun.mTradeoff.StressExit) ends |= ExitReason.MoodFailure;  // as EA's loop does
                while (true)
                {
                    try { TubrLook(t); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { TubrError(kTubrTutor + 2, "tutorwait", e); }
                    WaitOrig(smc, data);
                    if (!ShortcutOn("tutorwait")) return;
                    if (tutor.HasExitReason(ends)) break;
                    me.UpdateLoop();
                    if (tutor.WaitForExitReason(Sim.kWaitForExitReasonDefaultTime, ends)) break;
                    EventTracker.SendEvent(EventTypeId.kUsedObect, tutor, t);
                }
                if (tutor.HasExitReason(kTubrDone)) return;
                try
                {
                    Sim pupil = t.Student;
                    InteractionInstance lesson = TubrLessonOf(pupil, t);
                    if (pupil == null || lesson != null && pupil.CurrentInteraction == lesson) return;  // EA's signal goes to the lesson: right
                    if (lesson != null) TubrTutorGone(t, pupil);
                    else t.Student = null;  // he is at his next order already
                }
                catch (ResetException) { throw; }
                catch (Exception e) { TubrError(kTubrTutor + 2, "tutorwait", e); }
            }
            public void WaitOrig(StateMachineClient smc, InteractionInstance.LoopData data) { }
        }

        // Pure: did this order start? Only then the lesson is its own (EA notes the start time before Run).
        internal static bool TubrRan(long startedTicks) { return startedTicks != 0; }

        // Every end of a tutor's order that had started, a reset too. A second one, ordered at the book, that is cancelled while it waits
        // leaves the running lesson alone.
        public class TubrTutorEndHook
        {
            public void TutorEndHook()
            {
                try
                {
                    InteractionInstance me = (InteractionInstance)(object)this;
                    TutorObject t = TubrRan(me.InteractionStartedAt.Ticks) ? me.Target as TutorObject : null;
                    if (t != null) TubrTutorGone(t, t.Student);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { TubrError(kTubrTutor + 2, "tutorwait", e); }
                TutorEndOrig();
            }
            public void TutorEndOrig() { }
        }

        // Every end of the lesson in the pupil's queue, also when it never ran.
        public class TubrPupilEndHook
        {
            public void PupilEndHook()
            {
                try
                {
                    TutorObject t = ((InteractionInstance)(object)this).Target as TutorObject;
                    Sim tutor = t != null && t.Student != null ? t.Tutor : null;  // no pupil: the tutor has ended it himself
                    InteractionInstance his = tutor != null && !tutor.HasBeenDestroyed ? tutor.CurrentInteraction : null;
                    if (his != null && his.Target == t && sTubrTutor.IsInstanceOfType(his)
                        && TubrTellTutor(tutor.SynchronizationLevel != Sim.SyncLevel.Started, tutor.HasExitReason(kTubrDone)) && TubrTry(kTubrTutor))
                    {
                        t.Student = null;
                        tutor.AddExitReason(ExitReason.Canceled);
                        PatchCounters()[kTubrTutor + 1]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { TubrError(kTubrTutor + 2, "tutorwait", e); }
                PupilEndOrig();
            }
            public void PupilEndOrig() { }
        }

        // ---- broomtipgone: EA's watcher looks for the rider only after this walk, and pays before he does --------------------

        public class TubrTipHook
        {
            public bool JarHook(Sim sim)
            {
                bool there = JarOrig(sim);
                if (!TubrNoTip(there, sTubrRider.GetValue(this) != null)) return there;
                int[] c = PatchCounters();
                if (!ShortcutOn("broomtipgone")) { c[kTubrTip]++; return there; }
                c[kTubrTip + 1]++;
                return false;  // as when the walk fails: no tip, and EA's next line ends the watching because nobody rides
            }
            public bool JarOrig(Sim sim) { return false; }
        }
    }
}
