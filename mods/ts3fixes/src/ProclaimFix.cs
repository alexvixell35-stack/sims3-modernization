using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // "Proclaim Love" with a megaphone, and the listeners of a lecture (docs/12315). Three switches, all ON by default. No
    // tuning value changes. [verified, decompiled]. Counters are would / fixed / errors. Selling what has left the inventory: sellscienceguard
    // (RabbitErrands.cs, docs/11602).
    //
    //   proclaimwait   [116756-116758] the proclaimer reads the answer once the listener has given it; 116765 = no answer came
    //   proclaimaway   [116759-116761] only Sims on the lot of the megaphone can be picked; with none there the order is not offered
    //   lecturelisten  [116762-116764] only Sims who are watching now are on the watcher list of a podium or of training posts
    public static partial class Fixes
    {
        const int kSpkgWait = 116756, kSpkgAway = 116759, kSpkgListen = 116762, kSpkgNoAnswer = 116765;
        const BindingFlags kSpkgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static FieldInfo SpkgField(Type t, string name) { return t == null ? null : t.GetField(name, kSpkgAll); }

        static readonly Type sSpkgProclaim = typeof(Megaphone).GetNestedType("ProclaimLove", kSpkgAll);
        static readonly Type sSpkgLecture = typeof(Podium).GetNestedType("GiveLecture", kSpkgAll);
        static readonly Type sSpkgWatchLecture = typeof(Podium).GetNestedType("WatchLecture", kSpkgAll);
        static readonly FieldInfo sSpkgLinked = SpkgField(sSpkgProclaim, "mLinkedInteraction");
        static readonly FieldInfo sSpkgLoved = SpkgField(sSpkgProclaim, "mProclaimationTarget");
        static readonly FieldInfo sSpkgAnswer = SpkgField(typeof(Megaphone).GetNestedType("ListenToLoveProclaimation", kSpkgAll), "mAcceptedProclaimation");
        static readonly FieldInfo sSpkgLimit = SpkgField(sSpkgProclaim, "kMaxSyncTime");
        static readonly FieldInfo sSpkgCheer = typeof(TrainingPosts).GetField("mWatchers", kSpkgAll);

        // Every hook goes in always; the switches are read at each call. Nothing here may throw: it would keep every fix after this one from
        // going in. Patch catches its own errors.
        static void ApplyProclaim()
        {
            Type def = sSpkgProclaim == null ? null : sSpkgProclaim.GetNestedType("Definition", kSpkgAll);
            if (sSpkgProclaim != null) Patch(sSpkgProclaim, "HandleJealousSimReactions", new Type[] { typeof(bool) }, typeof(SpkgWaitHook), "WaitHook", "WaitOrig");
            if (def != null)
            {
                Patch(def, "Test", null, typeof(SpkgTestHook), "TestHook", "TestOrig");
                Patch(def, "PopulatePieMenuPicker", null, typeof(SpkgMenuHook), "MenuHook", "MenuOrig");
                Patch(def, "GetSims", new Type[] { typeof(Sim) }, typeof(SpkgListHook), "ListHook", "ListOrig");
            }
            if (sSpkgLecture != null) Patch(sSpkgLecture, "LectureLoop", null, typeof(SpkgLectureHook), "LectureHook", "LectureOrig");
            Patch(typeof(TrainingPosts), "ProdWatchers", new Type[] { typeof(Sim) }, typeof(SpkgProdHook), "ProdHook", "ProdOrig");
        }

        static void SpkgError(string sw, int would, Exception e)
        {
            if (PatchCounters()[would + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // An answer is there once the listener stands with the proclaimer; without the order in its queue none will come any more.
        internal static bool SpkgWaits(bool inQueue, bool answered, bool stopped, float waited, float limit) { return inQueue && !answered && !stopped && waited < limit; }

        // EA's order of the answers: RejectFail, RejectNotSingle, AlreadySmitten, AcceptChangeStatus.
        internal static bool SpkgRejected(int answer) { return answer < 2; }

        // ---- proclaimwait ------------------------------------------------------------------------------------------------

        static bool SpkgAnswered(Sim actor, Sim loved)
        {
            // The listener sets this level right before it works out the answer, with no pause between the two.
            return loved.SynchronizationTarget == actor && loved.SynchronizationRole == Sim.SyncRole.Receiver && loved.SynchronizationLevel >= Sim.SyncLevel.Routed;
        }

        public class SpkgWaitHook
        {
            // EA calls this between the fixed proclaiming time and its own reading of the answer. The Sim is still in the proclaiming
            // animation here. A Sim who is reset loses this wait with the order; nothing of ours outlives it.
            public void WaitHook(bool rejected)
            {
                try
                {
                    InteractionInstance listen = (InteractionInstance)sSpkgLinked.GetValue(this);
                    Sim actor = (Sim)((InteractionInstance)(object)this).InstanceActor, loved = (Sim)sSpkgLoved.GetValue(this);
                    if (listen != null && loved != null)
                    {
                        // EA's own longest wait between the two (shipped 30 sim-minutes). EA uses it only on the listener's side.
                        float limit = (int)sSpkgLimit.GetValue(null);
                        bool waited = false;
                        int minutes = 0;
                        DateAndTime from = SimClock.CurrentTime();
                        while (SpkgWaits(!loved.HasBeenDestroyed && loved.InteractionQueue != null && loved.InteractionQueue.HasInteraction(listen), SpkgAnswered(actor, loved),
                            actor.HasExitReason(ExitReason.Default), SimClock.ElapsedTime(TimeUnit.Minutes, from), limit))
                        {
                            if (!waited)
                            {
                                waited = true;
                                if (!ShortcutOn("proclaimwait")) { PatchCounters()[kSpkgWait]++; break; }
                            }
                            // as EA's own loop does once a minute: the order's own reasons to end (stress, for example) still count
                            if (SimClock.ElapsedTime(TimeUnit.Minutes, from) >= minutes + 1) { minutes++; ((InteractionInstance)(object)this).UpdateLoop(); }
                            Simulator.Sleep(0u);
                        }
                        if (waited && ShortcutOn("proclaimwait"))
                        {
                            bool there = !loved.HasBeenDestroyed && SpkgAnswered(actor, loved);
                            PatchCounters()[there ? kSpkgWait + 1 : kSpkgNoAnswer]++;
                            rejected = SpkgRejected(Convert.ToInt32(sSpkgAnswer.GetValue(listen)));
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SpkgError("proclaimwait", kSpkgWait, e); }
                WaitOrig(rejected);
            }
            public void WaitOrig(bool rejected) { }
        }

        // ---- proclaimaway ------------------------------------------------------------------------------------------------

        static Megaphone sSpkgMenu;  // the megaphone whose list is being made; set and cleared within one call

        // The lot where the order runs: EA has a megaphone that lies in the world picked up first and used right there.
        static Lot SpkgLot(Sim actor, Megaphone m) { return m == null || m.InInventory || m.LotCurrent == null ? actor.LotCurrent : m.LotCurrent; }

        static bool SpkgAnyone(Sim actor, Lot lot)
        {
            foreach (Relationship r in actor.SocialComponent.Relationships)
            {
                SimDescription d = r.GetOtherSimDescription(actor.SimDescription);
                if (d != null && d.CreatedSim != null && d.CreatedSim.LotCurrent == lot && d.CanHaveRomanceWith(actor.SimDescription)) return true;
            }
            return false;
        }

        public class SpkgTestHook
        {
            // As EA's stuffed animal: nobody on the lot to pick, then no such order in the menu.
            public bool TestHook(Sim a, Megaphone target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ok = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try
                {
                    if (ok && ShortcutOn("proclaimaway") && !SpkgAnyone(a, SpkgLot(a, target))) return false;
                }
                catch (Exception e) { SpkgError("proclaimaway", kSpkgAway, e); }
                return ok;
            }
            public bool TestOrig(Sim a, Megaphone target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class SpkgMenuHook
        {
            public void MenuHook(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            {
                sSpkgMenu = parameters.Target as Megaphone;
                try { MenuOrig(ref parameters, out listObjs, out headers, out NumSelectableRows); }
                finally { sSpkgMenu = null; }
            }
            public void MenuOrig(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            { listObjs = null; headers = null; NumSelectableRows = 0; }
        }

        public class SpkgListHook
        {
            public List<Sim> ListHook(Sim actor)
            {
                List<Sim> all = ListOrig(actor);
                try
                {
                    Lot lot = SpkgLot(actor, sSpkgMenu);
                    List<Sim> here = new List<Sim>();
                    int away = 0;
                    foreach (Sim s in all)
                    {
                        if (s == null) continue;  // not in town: EA's menu leaves these out itself
                        if (s.LotCurrent == lot) here.Add(s); else away++;
                    }
                    if (away == 0) return all;
                    bool on = ShortcutOn("proclaimaway");
                    PatchCounters()[on ? kSpkgAway + 1 : kSpkgAway]++;
                    if (on) return here;
                }
                catch (Exception e) { SpkgError("proclaimaway", kSpkgAway, e); }
                return all;
            }
            public List<Sim> ListOrig(Sim actor) { return null; }
        }

        // ---- lecturelisten -----------------------------------------------------------------------------------------------

        // A Sim is taken off EA's watcher list only at the normal end of the watching, not by a reset. The next lecture (or the next jump at
        // the training posts) then gives an exit reason to a Sim who does something else. Such a Sim is dropped before the list is used.
        static bool SpkgWatching(InteractionInstance i, Type watching, object at) { return i != null && watching.IsInstanceOfType(i) && object.ReferenceEquals(i.Target, at); }

        static void SpkgListen(List<Sim> watchers, Type watching, object at)
        {
            try
            {
                if (watchers == null || watchers.Count == 0) return;
                bool on = ShortcutOn("lecturelisten");
                int stale = 0;
                for (int i = watchers.Count - 1; i >= 0; i--)
                {
                    Sim s = watchers[i];
                    // the order at the head of the queue, or the one that runs inside it
                    InteractionQueue q = s == null || s.HasBeenDestroyed ? null : s.InteractionQueue;
                    if (q != null && (SpkgWatching(q.GetCurrentInteraction(), watching, at) || SpkgWatching(q.RunningInteraction, watching, at)) && watchers.IndexOf(s) == i) continue;
                    stale++;
                    if (on) watchers.RemoveAt(i);
                }
                if (stale > 0) PatchCounters()[on ? kSpkgListen + 1 : kSpkgListen]++;
            }
            catch (Exception e) { SpkgError("lecturelisten", kSpkgListen, e); }
        }

        public class SpkgLectureHook
        {
            public void LectureHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                Podium p = ((InteractionInstance)(object)this).Target as Podium;
                if (p != null) SpkgListen(p.mWatchers, sSpkgWatchLecture, p);
                LectureOrig(smc, loopData);
            }
            public void LectureOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        public class SpkgProdHook
        {
            public void ProdHook(Sim horse)
            {
                SpkgListen((List<Sim>)sSpkgCheer.GetValue(this), typeof(TrainingPosts.Watch), this);
                ProdOrig(horse);
            }
            public void ProdOrig(Sim horse) { }
        }
    }
}
