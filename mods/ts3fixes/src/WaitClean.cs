using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills.Science;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Orders that are broken off and take something with them (docs/12295). Two switches, both ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   skeletonkeep  [116383-116385] a Sim who gives up in line does not make the owner leave his anatomy skeleton on the lot
    //   samplekept    [116386-116388] a sample whose analysis is broken off goes back into the pocket, without a success message
    public static partial class Fixes
    {
        const int kWclBone = 116383, kWclSample = 116386;
        const BindingFlags kWclAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). WclDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool WclTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WclDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool WclHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static readonly Type sWclBoneUp = typeof(AnatomySkeleton).GetNestedType("BoneUp", kWclAll), sWclTest = typeof(AnatomySkeleton).GetNestedType("TestSkeletal", kWclAll);
        static readonly FieldInfo sWclPocket = typeof(AnatomySkeleton).GetField("mRunFromInventory", kWclAll);
        static readonly FieldInfo sWclCreator = typeof(ScientificSample).GetField("mCreator", kWclAll);

        static void ApplyWaitClean()
        {
            World.OnWorldLoadFinishedEventHandler -= WclWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += WclWorldLoaded;
            if (ShortcutOn("skeletonkeep") && WclHave("skeletonkeep", sWclPocket, "AnatomySkeleton.mRunFromInventory")
                && WclHave("skeletonkeep", sWclBoneUp, "AnatomySkeleton+BoneUp") && WclHave("skeletonkeep", sWclTest, "AnatomySkeleton+TestSkeletal"))
            {
                Patch(sWclBoneUp, "RunFromInventory", Type.EmptyTypes, typeof(WclBoneHook), "PocketHook", "PocketOrig");
                Patch(sWclBoneUp, "Run", Type.EmptyTypes, typeof(WclBoneHook), "RunHook", "RunOrig");
                Patch(sWclBoneUp, "Cleanup", Type.EmptyTypes, typeof(WclBoneHook), "CleanupHook", "CleanupOrig");
                Patch(sWclTest, "RunFromInventory", Type.EmptyTypes, typeof(WclTestHook), "PocketHook", "PocketOrig");
                Patch(sWclTest, "Run", Type.EmptyTypes, typeof(WclTestHook), "RunHook", "RunOrig");
                Patch(sWclTest, "Cleanup", Type.EmptyTypes, typeof(WclTestHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("samplekept"))
            {
                Patch(typeof(ScientificSample.ResearchSample), "RunFromInventory", Type.EmptyTypes, typeof(WclSampleHook), "RunHook", "RunOrig");
                Patch(typeof(ScientificSample.ResearchSample), "Cleanup", Type.EmptyTypes, typeof(WclSampleHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(Sim), "ShowTNSIfSelectable", new Type[] { typeof(string), typeof(StyledNotification.NotificationStyle) }, typeof(WclNoteHook), "NoteHook", "NoteOrig");
            }
        }

        static void WclWorldLoaded(object sender, EventArgs e) { sWclOut.Clear(); }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Set the mark again? Another order put this skeleton down from the pocket, is still busy with it, and the mark is gone.
        internal static bool WclMarkLost(bool otherPutItDown, bool marked) { return otherPutItDown && !marked; }

        // Was the analysis broken off? It began, and its loop did not reach the end.
        internal static bool WclBrokenOff(bool began, bool finished) { return began && !finished; }

        // ---- skeletonkeep ----------------------------------------------------------------------------------------------------

        static readonly List<InteractionInstance> sWclOut = new List<InteractionInstance>();  // the orders that have a skeleton out of the pocket now

        static bool WclOwnerBusy(InteractionInstance me)
        {
            foreach (InteractionInstance i in sWclOut)
            {
                if (i == me || i.Target == null || i.Target != me.Target || i.StandardExitCalled) continue;
                Sim s = i.InstanceActor;
                if (s != null && !s.HasBeenDestroyed && s.CurrentInteraction == i) return true;
            }
            return false;
        }

        static void WclMark(object o)
        {
            try
            {
                InteractionInstance me = (InteractionInstance)o;
                AnatomySkeleton a = me.Target as AnatomySkeleton;
                if (a == null || a.HasBeenDestroyed || sWclOut.Count == 0 || !WclMarkLost(WclOwnerBusy(me), (bool)sWclPocket.GetValue(a)) || !WclTry("skeletonkeep", kWclBone)) return;
                sWclPocket.SetValue(a, true);
                WclDone((bool)sWclPocket.GetValue(a), kWclBone);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWclBone + 2]++; }
        }

        public class WclBoneHook
        {
            public bool PocketHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                sWclOut.Add(i);
                try { return PocketOrig(); }
                finally { sWclOut.Remove(i); }
            }
            public bool PocketOrig() { return false; }
            public bool RunHook()
            {
                bool ok = RunOrig();
                if (!ok) WclMark(this);
                return ok;
            }
            public bool RunOrig() { return false; }
            public void CleanupHook()
            {
                CleanupOrig();
                WclMark(this);
            }
            public void CleanupOrig() { }
        }

        public class WclTestHook
        {
            public bool PocketHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                sWclOut.Add(i);
                try { return PocketOrig(); }
                finally { sWclOut.Remove(i); }
            }
            public bool PocketOrig() { return false; }
            public bool RunHook()
            {
                bool ok = RunOrig();
                if (!ok) WclMark(this);
                return ok;
            }
            public bool RunOrig() { return false; }
            public void CleanupHook()
            {
                CleanupOrig();
                WclMark(this);
            }
            public void CleanupOrig() { }
        }

        // ---- samplekept ------------------------------------------------------------------------------------------------------

        // EA destroys the sample at every end. An equal one goes into the pocket: same subject, same collector.
        static void WclGiveBack(Sim a, ScientificSample.SampleSubject subject, object creator)
        {
            if (a == null || a.HasBeenDestroyed || a.Inventory == null || subject == null || !WclTry("samplekept", kWclSample)) return;
            ScientificSample s = GlobalFunctions.CreateObjectOutOfWorld("accessoryScienceSample", ProductVersion.EP9, null, new ScientificSample.ScientificSampleInitParameters(subject)) as ScientificSample;
            if (s != null && sWclCreator != null) sWclCreator.SetValue(s, creator);
            bool there = s != null && a.Inventory.TryToAdd(s) && a.Inventory.Contains(s);
            if (!there && s != null && !s.HasBeenDestroyed) s.Destroy();
            WclDone(there, kWclSample);
        }

        public class WclSampleHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                ScientificSample s = i.Target as ScientificSample;
                ScientificSample.SampleSubject subject = s != null ? s.Subject : null;
                object creator = s != null && sWclCreator != null ? sWclCreator.GetValue(s) : null;
                bool finished = RunOrig();
                try
                {
                    if (WclBrokenOff(i.StandardExitCalled, finished)) WclGiveBack(i.InstanceActor, subject, creator);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWclSample + 2]++; }
                return finished;
            }
            public bool RunOrig() { return false; }

            // A reset in the middle: EA's Cleanup destroys the sample that is still there.
            public void CleanupHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim a = null;
                ScientificSample.SampleSubject subject = null;
                object creator = null;
                try
                {
                    ScientificSample s = i.Target as ScientificSample;
                    if (s != null && !s.HasBeenDestroyed && i.StandardEntryCalled && !i.StandardExitCalled && GameStates.IsLiveState)
                    {
                        a = i.InstanceActor;
                        subject = s.Subject;
                        creator = sWclCreator != null ? sWclCreator.GetValue(s) : null;
                    }
                }
                catch (Exception) { PatchCounters()[kWclSample + 2]++; }
                CleanupOrig();
                if (subject == null) return;
                try { WclGiveBack(a, subject, creator); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWclSample + 2]++; }
            }
            public void CleanupOrig() { }
        }

        // "The analysis went well" is not shown for one that was broken off. The only green notice that EA's order shows is this one.
        static bool WclNoNote(Sim a, StyledNotification.NotificationStyle style)
        {
            try
            {
                if (style != StyledNotification.NotificationStyle.kGameMessagePositive || a == null) return false;
                ScientificSample.ResearchSample i = a.CurrentInteraction as ScientificSample.ResearchSample;
                return i != null && WclBrokenOff(i.StandardEntryCalled && !i.StandardExitCalled, a.HasExitReason(ExitReason.Finished) || a.HasExitReason(ExitReason.StageComplete))
                    && a.HasExitReason(ExitReason.Default) && ShortcutOn("samplekept");
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWclSample + 2]++; }
            return false;
        }

        public class WclNoteHook
        {
            public StyledNotification NoteHook(string message, StyledNotification.NotificationStyle style)
            {
                return WclNoNote((Sim)(object)this, style) ? null : NoteOrig(message, style);
            }
            public StyledNotification NoteOrig(string message, StyledNotification.NotificationStyle style) { return null; }
        }
    }
}
