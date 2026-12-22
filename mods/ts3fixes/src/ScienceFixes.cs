using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Academic;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine;
using Sims3.Gameplay.Objects.HobbiesSkills.Science;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Science, whiteboard and study objects (docs/8502). Eight switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   helpercolor      [72060-72062] a helper called to the group science project charges the colour of the Sim who called
    //   boardpresent     [72063-72065] a whiteboard whose presentation was cut off is free again
    //   studyitemback    [72066-72068] a skeleton or a specimen put down from the pocket goes back there when the work does not begin or is reset
    //   melderphone      [72069-72071] the smartphone of a reset Mind Melder worker is removed
    //   testsubjectgone  [72072-72074] the researcher stops waiting for a test subject who is not coming
    //   samplestation    [72075-72077] a sample is taken to a research station that works and is free
    //   samplenobody     [72078-72080] a DNA sample of a Sim who no longer exists is not cloned
    //   studytestfast    [72081-72083] the autonomy tests of whiteboard and brain machine ask the cheap questions first
    public static partial class Fixes
    {
        const int kSciColor = 72060, kSciBoard = 72063, kSciBack = 72066, kSciPhone = 72069, kSciWait = 72072, kSciStation = 72075, kSciNobody = 72078, kSciFast = 72081;
        const BindingFlags kSciAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SciDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SciTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SciDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SciHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sSciMelder = typeof(MindMelderModule.InterfaceWithMelderModule).GetField("mColorOverride", kSciAll), sSciPad = typeof(PadTieNode.StudyPadTieNode).GetField("mColorOverride", kSciAll),
            sSciArray = typeof(MagneticPulseArray.AdjustMagneticPulseArray).GetField("mColorOverride", kSciAll), sSciVfx = typeof(MindMelderModule.InterfaceWithMelderModule).GetField("mSmartPhoneVFX", kSciAll);
        static readonly MethodInfo sSciFlags = typeof(InteractionInstance).GetMethod("SetFlags", kSciAll, null, new Type[] { typeof(InteractionFlags), typeof(bool) }, null);
        static readonly FieldInfo sSciInUse = typeof(Whiteboard).GetField("mPresentationInProgress", kSciAll), sSciDrawing = typeof(Whiteboard).GetField("mLargeImageOnTheBoard", kSciAll),
            sSciLecture = typeof(AcademicLectureSituation).GetField("mWhiteboards", kSciAll);
        static readonly Type sSciWatch = typeof(Whiteboard).GetNestedType("WatchPresentation", kSciAll), sSciBone = typeof(AnatomySkeleton).GetNestedType("BoneUp", kSciAll), sSciSkeletal = typeof(AnatomySkeleton).GetNestedType("TestSkeletal", kSciAll);
        static readonly MethodInfo sSciNoOwner = typeof(AnatomySkeleton).GetMethod("ClearOwner", kSciAll);
        static readonly FieldInfo sSciPocket = typeof(AnatomySkeleton).GetField("mRunFromInventory", kSciAll);
        static readonly FieldInfo sSciClone = typeof(ScientificSample.CloneFromSample).GetField("mResearchStation", kSciAll), sSciResearch = typeof(ScientificSample.ResearchSample).GetField("mResearchStation", kSciAll);
        static readonly Type sSciPresent = typeof(Whiteboard.GivePresentation).GetNestedType("Definition", kSciAll), sSciSeePerson = typeof(BrainEnhancingMachine.ObservePersonalityProgramming).GetNestedType("Definition", kSciAll),
            sSciSeeIq = typeof(BrainEnhancingMachine.ObserveGeniusIQ).GetNestedType("Definition", kSciAll), sSciSeeBrain = typeof(BrainEnhancingMachine.ObserveBrainEnhancement).GetNestedType("Definition", kSciAll);

        static void ApplyScienceFixes()
        {
            Type[] loop = new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) };
            if (ShortcutOn("helpercolor") && SciHave("helpercolor", sSciMelder, "InterfaceWithMelderModule.mColorOverride") && SciHave("helpercolor", sSciPad, "StudyPadTieNode.mColorOverride")
                && SciHave("helpercolor", sSciArray, "AdjustMagneticPulseArray.mColorOverride") && SciHave("helpercolor", sSciFlags, "InteractionInstance.SetFlags"))
            {
                Patch(typeof(MindMelderModule.InterfaceWithMelderModule), "LoopDel", loop, typeof(SciMelderHook), "LoopHook", "LoopOrig");
                Patch(typeof(PadTieNode.StudyPadTieNode), "LoopDel", loop, typeof(SciPadHook), "LoopHook", "LoopOrig");
                Patch(typeof(MagneticPulseArray.AdjustMagneticPulseArray), "LoopDel", loop, typeof(SciArrayHook), "LoopHook", "LoopOrig");
            }
            if (ShortcutOn("boardpresent") && SciHave("boardpresent", sSciInUse, "Whiteboard.mPresentationInProgress") && SciHave("boardpresent", sSciLecture, "AcademicLectureSituation.mWhiteboards") && SciHave("boardpresent", sSciWatch, "Whiteboard+WatchPresentation"))
            {
                Patch(typeof(Whiteboard), "IsActuallyInUse", Type.EmptyTypes, typeof(SciBoardHook), "InUseHook", "InUseOrig");
                Patch(sSciWatch, "WatchLoop", loop, typeof(SciWatchHook), "LoopHook", "LoopOrig");
            }
            if (ShortcutOn("studyitemback") && SciHave("studyitemback", sSciPocket, "AnatomySkeleton.mRunFromInventory") && SciHave("studyitemback", sSciBone, "AnatomySkeleton+BoneUp")
                && SciHave("studyitemback", sSciSkeletal, "AnatomySkeleton+TestSkeletal") && SciHave("studyitemback", sSciNoOwner, "AnatomySkeleton.ClearOwner"))
            {
                Patch(sSciBone, "RunFromInventory", Type.EmptyTypes, typeof(SciBoneHook), "RunHook", "RunOrig");
                Patch(sSciBone, "Cleanup", Type.EmptyTypes, typeof(SciBoneHook), "CleanupHook", "CleanupOrig");
                Patch(sSciSkeletal, "RunFromInventory", Type.EmptyTypes, typeof(SciSkeletalHook), "RunHook", "RunOrig");
                Patch(sSciSkeletal, "Cleanup", Type.EmptyTypes, typeof(SciSkeletalHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(ScienceSkill.ScienceAnalyze), "Run", Type.EmptyTypes, typeof(SciAnalyzeHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("melderphone") && SciHave("melderphone", sSciVfx, "InterfaceWithMelderModule.mSmartPhoneVFX"))
                Patch(typeof(MindMelderModule.InterfaceWithMelderModule), "Cleanup", Type.EmptyTypes, typeof(SciPhoneHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("testsubjectgone"))
                Patch(typeof(BrainEnhancingMachine.ObserveBase), "Run", Type.EmptyTypes, typeof(SciObserveHook), "RunHook", "RunOrig");
            if (ShortcutOn("samplestation") || ShortcutOn("samplenobody"))
                if (SciHave("samplestation", sSciClone, "CloneFromSample.mResearchStation") && SciHave("samplestation", sSciResearch, "ResearchSample.mResearchStation"))
                {
                    Patch(typeof(ScientificSample.CloneFromSample), "RunFromInventory", Type.EmptyTypes, typeof(SciCloneHook), "RunHook", "RunOrig");  // for samplestation
                    Patch(typeof(ScientificSample.ResearchSample), "RunFromInventory", Type.EmptyTypes, typeof(SciResearchHook), "RunHook", "RunOrig");  // for samplestation
                }
            if (ShortcutOn("studytestfast") && SciHave("studytestfast", sSciPresent, "GivePresentation+Definition") && SciHave("studytestfast", sSciDrawing, "Whiteboard.mLargeImageOnTheBoard")
                && SciHave("studytestfast", sSciSeePerson, "ObservePersonalityProgramming+Definition") && SciHave("studytestfast", sSciSeeIq, "ObserveGeniusIQ+Definition") && SciHave("studytestfast", sSciSeeBrain, "ObserveBrainEnhancement+Definition"))
            {
                Type tip = typeof(GreyedOutTooltipCallback).MakeByRefType();
                Type[] machine = new Type[] { typeof(Sim), typeof(BrainEnhancingMachine), typeof(bool), tip };
                Patch(sSciPresent, "Test", new Type[] { typeof(Sim), typeof(Whiteboard), typeof(bool), tip }, typeof(SciPresentTest), "TestHook", "TestOrig");
                Patch(sSciSeePerson, "Test", machine, typeof(SciPersonTest), "TestHook", "TestOrig");
                Patch(sSciSeeIq, "Test", machine, typeof(SciIqTest), "TestHook", "TestOrig");
                Patch(sSciSeeBrain, "Test", machine, typeof(SciBrainTest), "TestHook", "TestOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this a called helper whose colour EA stored and then does not use?
        internal static bool SciHelper(bool autonomous, int color) { return !autonomous && color != 0; }

        // Is the "presentation" mark of a board left behind?
        internal static bool SciStale(bool marked, bool presenter, bool lecture) { return marked && !presenter && !lecture; }

        // Which station: the first that works and is free, else the first that works, else -1.
        internal static int SciPick(bool[] broken, bool[] busy)
        {
            int works = -1;
            for (int i = 0; i < broken.Length; i++) { if (broken[i]) continue; if (!busy[i]) return i; if (works < 0) works = i; }
            return works;
        }

        // ---- helpercolor -------------------------------------------------------------------------------------------------

        // True when the flag was set for this tick and must be taken off again.
        static bool SciAsHelper(object interaction, FieldInfo color)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)interaction;
                if (!SciHelper(i.Autonomous, Convert.ToInt32(color.GetValue(interaction))) || !SciTry("helpercolor", kSciColor)) return false;
                i.SetAutonomous();  // EA's loop takes the stored colour and the helper's rate for these only
                SciDone(i.Autonomous, kSciColor);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSciColor + 2]++; }
            return false;
        }

        delegate void SciVoidFn();
        delegate void SciFlagFn(InteractionFlags f, bool add);
        static void SciNoHelper(object interaction) { ((SciFlagFn)Bind(typeof(SciFlagFn), interaction, sSciFlags))(InteractionFlags.Autonomous, false); }

        public class SciMelderHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                bool set = SciAsHelper(this, sSciMelder);
                try { LoopOrig(smc, ld); }
                finally { if (set) SciNoHelper(this); }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        public class SciPadHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                bool set = SciAsHelper(this, sSciPad);
                try { LoopOrig(smc, ld); }
                finally { if (set) SciNoHelper(this); }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        public class SciArrayHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                bool set = SciAsHelper(this, sSciArray);
                try { LoopOrig(smc, ld); }
                finally { if (set) SciNoHelper(this); }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        // ---- boardpresent ------------------------------------------------------------------------------------------------

        static void SciFreeBoard(Whiteboard w)
        {
            try
            {
                if (!(bool)sSciInUse.GetValue(w)) return;
                bool presenter = false;
                foreach (Sim s in w.ActorsUsingMe) if (s != null && !s.HasBeenDestroyed && s.CurrentInteraction is Whiteboard.GivePresentation && s.CurrentInteraction.Target == w) presenter = true;
                AcademicLectureSituation l = AcademicLectureSituation.Instance;
                List<IWhiteboard> held = l != null ? (List<IWhiteboard>)sSciLecture.GetValue(l) : null;
                if (!SciStale(true, presenter, held != null && held.Contains(w)) || !SciTry("boardpresent", kSciBoard)) return;
                w.PresentationInProgress = false;
                SciDone(!w.PresentationInProgress, kSciBoard);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSciBoard + 2]++; }
        }

        public class SciBoardHook
        {
            public bool InUseHook() { SciFreeBoard((Whiteboard)(object)this); return InUseOrig(); }
            public bool InUseOrig() { return false; }
        }

        public class SciWatchHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                SciFreeBoard(((InteractionInstance)(object)this).Target as Whiteboard);
                LoopOrig(smc, ld);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        // ---- studyitemback -----------------------------------------------------------------------------------------------

        // Puts an item that came from the pocket back, unless it is there, gone, or used by someone else.
        static void SciBack(InteractionInstance i)
        {
            try
            {
                GameObject o = i.Target as GameObject;
                Sim s = i.InstanceActor;
                if (o == null || o.HasBeenDestroyed || o.InInventory || !o.InWorld || s == null || s.HasBeenDestroyed || s.Inventory == null) return;
                foreach (Sim u in o.ActorsUsingMe) if (u != null && u != s) return;
                if (!SciTry("studyitemback", kSciBack)) return;
                if (o.InUse) o.RemoveFromUseList(s);
                AnatomySkeleton a = o as AnatomySkeleton;
                if (a != null)
                {
                    // EA ends both at the normal end only: passers-by would go on watching
                    if (a.mWatchBroadcaster != null) { a.mWatchBroadcaster.Dispose(); a.mWatchBroadcaster = null; }
                    ((SciVoidFn)Bind(typeof(SciVoidFn), a, sSciNoOwner))();
                    a.SimLine.RemoveFromQueue(s);
                }
                s.TryAddObjectToInventory(o);
                SciDone(o.InInventory, kSciBack);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSciBack + 2]++; }
        }

        // Still marked as "from the pocket" at the clean-up: the work was reset.
        static void SciBackOnReset(object interaction)
        {
            InteractionInstance i = (InteractionInstance)interaction;
            if (i.Target is AnatomySkeleton && i.StandardEntryCalled && (bool)sSciPocket.GetValue(i.Target)) SciBack(i);
        }

        public class SciBoneHook
        {
            public bool RunHook() { bool r = RunOrig(); SciBack((InteractionInstance)(object)this); return r; }
            public bool RunOrig() { return false; }
            public void CleanupHook() { SciBackOnReset(this); CleanupOrig(); }
            public void CleanupOrig() { }
        }

        public class SciSkeletalHook
        {
            public bool RunHook() { bool r = RunOrig(); SciBack((InteractionInstance)(object)this); return r; }
            public bool RunOrig() { return false; }
            public void CleanupHook() { SciBackOnReset(this); CleanupOrig(); }
            public void CleanupOrig() { }
        }

        public class SciAnalyzeHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                GameObject o = i.Target as GameObject;
                bool pocket = o != null && o.InInventory;
                bool r = RunOrig();
                if (pocket) SciBack(i);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- melderphone -------------------------------------------------------------------------------------------------

        public class SciPhoneHook
        {
            public void CleanupHook()
            {
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    // EA's normal end drops the glow of the phone; still there = the work was reset
                    if (sSciVfx.GetValue(this) != null && i.InstanceActor != null)
                        foreach (Phone p in Sims3.Gameplay.Queries.GetObjects<Phone>())
                            if (p.InWorld && !p.InInventory && p.ActorsUsingMe.Contains(i.InstanceActor) && SciTry("melderphone", kSciPhone))
                            {
                                p.RemoveFromUseList(i.InstanceActor);
                                p.RemoveFromWorld();
                                p.Destroy();
                                SciDone(p.HasBeenDestroyed, kSciPhone);
                            }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSciPhone + 2]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- testsubjectgone ---------------------------------------------------------------------------------------------

        // Has the test subject nothing more to do with this machine?
        public static bool SciSubjectGone(BrainEnhancingMachine m)
        {
            SimDescription d = SimDescription.Find(m.mTestSubject);
            Sim s = d != null ? d.CreatedSim : null;
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return true;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.Target == m) return false;
            return s.SynchronizationLevel != Sim.SyncLevel.Completed;
        }

        // Every five sim-minutes while the researcher waits (also from the forced repro).
        public static void SciCheckSubject(InteractionInstance i)
        {
            try
            {
                Sim a = i.InstanceActor;
                BrainEnhancingMachine m = i.Target as BrainEnhancingMachine;
                if (a == null || a.HasBeenDestroyed || m == null || !SciSubjectGone(m) || !SciTry("testsubjectgone", kSciWait)) return;
                a.AddExitReason(ExitReason.CanceledByScript);
                SciDone(a.HasExitReason(ExitReason.CanceledByScript), kSciWait);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSciWait + 2]++; }
        }

        public class SciObserveHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                AlarmHandle h = i.InstanceActor.AddAlarmRepeating(5f, TimeUnit.Minutes, delegate { if (i.InstanceActor.CurrentInteraction == i) SciCheckSubject(i); }, "ts3fixes: is the test subject coming", AlarmType.NeverPersisted);
                try { return RunOrig(); }
                finally { if (!i.InstanceActor.HasBeenDestroyed) i.InstanceActor.RemoveAlarm(h); }
            }
            public bool RunOrig() { return false; }
        }

        // ---- samplestation, samplenobody ---------------------------------------------------------------------------------

        // EA asks for the stations that work and then takes the first of all stations.
        static void SciStation(InteractionInstance i, FieldInfo field)
        {
            try
            {
                if (field.GetValue(i) != null || i.InstanceActor.LotCurrent == null) return;  // started at a station: that one
                IResearchStation[] all = Sims3.Gameplay.Queries.GetObjects<IResearchStation>(i.InstanceActor.LotCurrent);
                bool[] broken = new bool[all.Length], busy = new bool[all.Length];
                for (int n = 0; n < all.Length; n++) { broken[n] = all[n].Repairable != null && all[n].Repairable.Broken; busy[n] = all[n].InUse; }
                int pick = SciPick(broken, busy);
                if (pick <= 0 || !SciTry("samplestation", kSciStation)) return;  // the first one is right, or none works: EA's way
                field.SetValue(i, all[pick]);
                SciDone(field.GetValue(i) == all[pick], kSciStation);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSciStation + 2]++; }
        }

        public class SciCloneHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                try
                {
                    ScientificSample s = i.Target as ScientificSample;
                    if (s != null && s.ScientificSampleType == ScientificSample.SampleType.Dna && !s.IsDataValid() && SciTry("samplenobody", kSciNobody))
                    {
                        i.InstanceActor.AddExitReason(ExitReason.FailedToStart);  // as EA when there is no station; the sample stays in the pocket
                        SciDone(i.InstanceActor.HasExitReason(ExitReason.FailedToStart), kSciNobody);
                        return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSciNobody + 2]++; }
                SciStation(i, sSciClone);
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        public class SciResearchHook
        {
            public bool RunHook() { SciStation((InteractionInstance)(object)this, sSciResearch); return RunOrig(); }
            public bool RunOrig() { return false; }
        }

        // ---- studytestfast -----------------------------------------------------------------------------------------------

        // Autonomy only: the answer is the same "no" EA finds after building its lists; the menu keeps its own reasons.
        static bool SciNo(bool isAutonomous, bool no)
        {
            if (!isAutonomous || !no || !SciTry("studytestfast", kSciFast)) return false;
            SciDone(true, kSciFast);
            return true;
        }

        public class SciPresentTest
        {
            public bool TestHook(Sim a, Whiteboard target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (isAutonomous && target != null && SciNo(true, sSciDrawing.GetValue(target) == null)) return false;
                return TestOrig(a, target, isAutonomous, ref tip);
            }
            public bool TestOrig(Sim a, Whiteboard target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SciPersonTest
        {
            public bool TestHook(Sim a, BrainEnhancingMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (isAutonomous && target != null && SciNo(true, !target.DoesActorHaveValidObserveTarget(a))) return false;
                return TestOrig(a, target, isAutonomous, ref tip);
            }
            public bool TestOrig(Sim a, BrainEnhancingMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SciIqTest
        {
            public bool TestHook(Sim a, BrainEnhancingMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (isAutonomous && target != null && SciNo(true, !target.DoesActorHaveValidObserveTarget(a))) return false;
                return TestOrig(a, target, isAutonomous, ref tip);
            }
            public bool TestOrig(Sim a, BrainEnhancingMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SciBrainTest
        {
            public bool TestHook(Sim a, BrainEnhancingMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (isAutonomous && target != null && SciNo(true, !target.DoesActorHaveValidObserveTarget(a))) return false;
                return TestOrig(a, target, isAutonomous, ref tip);
            }
            public bool TestOrig(Sim a, BrainEnhancingMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }
    }
}
