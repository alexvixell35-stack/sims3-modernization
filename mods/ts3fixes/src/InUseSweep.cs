using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // inusesweep / inusesweephh / inusesweeplog (docs/961; the two fixes on, the log off). EA bug fix: objects stay "in use"
    // after the Sim that took it stopped using it.
    //
    // [verified, decompiled] Two hold kinds:
    //   use list   GameObject.AddToUseList(Sim) adds to mActorsUsingMe; only RemoveFromUseList (or ClearUseList, or the
    //              object's own reset) takes it out. InteractionInstance.Cleanup releases only its Target, and only while
    //              mInteractionState is still StandardEntry, plus the objects named through AddObjectToClearInUseList. Every
    //              other AddToUseList (a second object, a Target added without StandardEntry, a Target after a state
    //              change) is released only on the interaction's normal path, so a cancel, an exception or a Cleanup that
    //              does not release leaves it. docs/961 §5: 186 such sites (tools/static/inuse-siblings.semgrep.yml).
    //   part       PartData.SetContainedSim(Sim) (SittingHelpers.ReserveSittable, beds, ...) names the Sim in a part;
    //              PartData.CanBeUsedBy refuses that part to every other Sim until SetContainedSim(null).
    //   Sim.DoReset resets only the current interaction's Target (when the Sim is on its use list) and the posture
    //   containers, so holds on other objects survive a reset too. A stale use-list entry also drags its Sim into the next
    //   reset of that object (GameObject.DoReset resets every Sim on the list).
    // Gone Sims (destroyed) are already taken off use lists by deadrefsweep phase 10 (docs/517); this sweep handles holds of
    // live Sims who no longer use the object, on use lists only (parts: see IusObject).
    //
    // Sweep: every kInUseSweepMinutes, and at least kIusMinRealMs of real time after the last pass started, a script task
    // walks the world's objects in ~1 ms slices. A hold whose Sim does not
    // refer to the object (IusBusy) is marked; at a later pass, still orphaned, the mark at
    // least kInUseSweepMinutes old and the Sim with no interaction at all (IusActing), it is released through EA's own calls
    // (RemoveFromUseList: also the SimLine and science component).
    // A Sim on another lot and more than kIusAwayM from the object cannot use it: that hold goes although the Sim is busy
    // and although other Sims changed the list since the mark (2026-12-29, docs/961 section 8). A played Sim nearly always does
    // something, so its holds stayed for days.
    // Scope (HhSharedCore.Scope): inusesweep = Sims the player does not control, inusesweephh = household and selected
    // Sims; toddlers and babies are never touched (a carer's interaction holds them); a Sim of unknown scope counts as
    // household. No player order is redirected: only a hold nothing uses any more is dropped.
    // inusesweephh edits a use list that is saved, for household Sims too (the owner 2026-12-24, docs/1024): an EA bug fix that
    // only removes a hold EA's own cleanup should have released, with the list-version and idle-Sim checks. inusesweeplog logs each
    // release, and with the fix off runs the pass count-only ("would") as a census.
    //
    // Counters 6340-6355 (kIus*). Check: InUseSweepCheck (run | force | pass | result).
    public static partial class Fixes
    {
        const int kIusPasses = 6340, kIusStopped = 6341, kIusHolds = 6342, kIusMarked = 6343, kIusUseFreed = 6344, kIusPartFreed = 6345,
                  kIusWould = 6346, kIusExempt = 6347, kIusErrors = 6348, kIusLines = 6349, kIusMarksHigh = 6350, kIusOverflows = 6351,
                  kIusObjects = 6352, kIusSliceUs = 6353, kIusCheckErrors = 6354, kIusFreedHh = 6355;

        static readonly InUseSweepCore.Marks sIusMarks = new InUseSweepCore.Marks();
        static readonly FieldInfo sIusRunning = typeof(InteractionQueue).GetField("mRunningInteractions", kInstAll);
        static readonly FieldInfo sIusExtra = typeof(InteractionInstance).GetField("mAdditionalObjcectsToClearInUse", kInstAll);
        static readonly FieldInfo sIusListVersion = typeof(List<Sim>).GetField("_version", kInstAll);

        // changes of the object's use list (List<T>._version); -1 = unreadable
        static int IusVersion(GameObject o)
        {
            List<Sim> users = o.ActorsUsingMe;
            return users == null || sIusListVersion == null ? -1 : (int)sIusListVersion.GetValue(users);
        }
        static AlarmHandle sIusAlarm = AlarmHandle.kInvalidHandle;
        static ObjectGuid sIusTask = ObjectGuid.InvalidObjectGuid;
        static StopWatch sIusWatch;
        static bool sIusThrew;
        // Real-time floor between passes: at ultra speed 30 sim-minutes are ~5 s, and each pass starts with a whole-world
        // GetObjects (Icopolis ~27k objects; measured 250-490 ms frames with a forced GC, 12 passes a minute).
        const uint kIusMinRealMs = 60000;
        static StopWatch sIusRealWatch;
        static uint sIusLastMs;
        static bool sIusRan;

        static bool IusAny() { return ShortcutOn("inusesweep") || ShortcutOn("inusesweephh") || ShortcutOn("inusesweeplog"); }

        // world load (Instantiator): a new world, old marks name objects of the old one
        public static void InUseSweepWorldLoad()
        {
            sIusMarks.Clear();
            sTgCap.Clear();  // #918 review: tiles captured on a task of the old world
            sIusTask = ObjectGuid.InvalidObjectGuid;
            sIusRan = false;
            if (AlarmManager.Global == null) return;
            if (sIusAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sIusAlarm);
            float every = InUseSweepCore.MinMinutes(Instantiator.kInUseSweepMinutes);
            sIusAlarm = AlarmManager.Global.AddAlarmRepeating(every, TimeUnit.Minutes, IusStart, every, TimeUnit.Minutes, "Ts3Fixes.InUseSweep", AlarmType.NeverPersisted, null);
        }

        static string IusUnsafe()
        {
            if (WorldGone() || GameStates.IsGameShuttingDown) return "no world";
            if (GameStates.IsTravelling) return "travelling";
            if (SaveInProgress() || !GameStates.IsLiveState) return "saving or not live";
            return null;
        }

        static void IusStart()
        {
            if (!IusAny() || TaskAlive(sIusTask) || IusUnsafe() != null) return;
            if (sIusRealWatch == null) { sIusRealWatch = StopWatch.Create(StopWatch.TickStyles.Milliseconds); sIusRealWatch.Start(); }
            uint nowMs = sIusRealWatch.GetElapsedTime();
            if (sIusRan && nowMs - sIusLastMs < kIusMinRealMs) return;  // unchecked uint difference: wraps after ~49 days
            sIusRan = true;
            sIusLastMs = nowMs;
            sIusTask = Simulator.AddObject(new LoopTask(IusRun));
        }

        // One spread pass. A pass cut short (save, CAS, travel) keeps its marks and does not sweep them.
        static void IusRun()
        {
            int[] c = PatchCounters();
            try
            {
                if (sIusWatch == null) sIusWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                sIusWatch.Restart();  // the world query is part of the first slice (kIusSliceUs)
                GameObject[] all = Sims3.Gameplay.Queries.GetObjects<GameObject>();
                sIusMarks.BeginPass();
                float minMin = InUseSweepCore.MinMinutes(Instantiator.kInUseSweepMinutes);
                for (int i = 0; i < all.Length; i++)
                {
                    if ((i & 7) == 7 && sIusWatch.GetElapsedTime() > 1000)
                    {
                        long us = sIusWatch.GetElapsedTime();
                        if (us > c[kIusSliceUs]) c[kIusSliceUs] = (int)Math.Min(us, int.MaxValue);
                        Simulator.Sleep(0);
                        if (IusUnsafe() != null || !IusAny()) { c[kIusStopped]++; return; }
                        sIusWatch.Restart();
                    }
                    IusObject(all[i], minMin, c, false);
                }
                sIusMarks.Sweep();
                c[kIusPasses]++;
                c[kIusObjects] = all.Length;
                c[kIusMarksHigh] = sIusMarks.High;
                c[kIusOverflows] = sIusMarks.Overflows;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kIusErrors]++; PassThrewOnce(ref sIusThrew, "inusesweep", e); }
        }

        // All holds of one object.
        static void IusObject(GameObject o, float minMin, int[] c, bool forced)
        {
            try
            {
                if (o == null || o.HasBeenDestroyed || o is Sim || o.InInventory || InUseSweepCore.SkipType(o.GetType().Name)) return;
                List<Sim> users = o.ActorsUsingMe;
                if (users != null && users.Count > 0)
                {
                    Sim[] copy = users.ToArray();  // a release changes the list
                    for (int i = 0; i < copy.Length; i++) IusHold(o, copy[i], InUseSweepCore.kUseList, minMin, c, forced);
                }
                // seat and bed holds (parts) stay EA's: a part stores only its Sim, so a retaken hold cannot be told from the marked one (docs/961)
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kIusErrors]++; }
        }

        // One hold: mark, wait, or release.
        static int IusHold(GameObject o, Sim s, int kind, float minMin, int[] c, bool forced)
        {
            if (s == null || s.HasBeenDestroyed) return InUseSweepCore.kKeep;  // gone Sims: deadrefsweep's (use list); parts keep EA's
            c[kIusHolds]++;
            ulong oid = o.ObjectId.Value, sid = s.ObjectId.Value;
            bool busy = IusBusy(s, o);
            InteractionInstance head = s.InteractionQueue == null ? null : s.InteractionQueue.GetHeadInteraction();
            int ver = IusVersion(o);
            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
            InUseSweepCore.Marks.Mark old = default(InUseSweepCore.Marks.Mark);
            bool marked = false;
            if (busy) sIusMarks.Forget(oid, sid, kind);
            else marked = sIusMarks.Seen(oid, sid, kind, now, out old, ver);
            if (!busy && !marked) c[kIusMarked]++;
            bool away = marked && !forced && IusAway(s, o);
            bool acting = !forced && !away && IusActing(s);  // the forced check steps a busy selected Sim too
            bool young = s.SimDescription == null || s.SimDescription.ToddlerOrBelow;
            bool player = IsPlayerSim(s);
            int scope = HhSharedCore.Scope(true, !young, player, ShortcutOn("inusesweep"), ShortcutOn("inusesweephh"));
            int v = InUseSweepCore.Decide(busy, marked, acting, marked ? now - old.At : float.NaN, minMin, scope, marked && !away && InUseSweepCore.Retaken(old.Ver, ver));
            if (marked && v == InUseSweepCore.kMark)  // retaken: the mark starts over
            {
                InUseSweepCore.Marks.Mark gone;
                sIusMarks.Forget(oid, sid, kind);
                sIusMarks.Seen(oid, sid, kind, now, out gone, ver);
                c[kIusMarked]++;
            }
            if (v == InUseSweepCore.kRelease)
            {
                o.RemoveFromUseList(s);
                c[kIusUseFreed]++;
                if (player) c[kIusFreedHh]++;
                sIusMarks.Forget(oid, sid, kind);
            }
            else if (v == InUseSweepCore.kWould) c[kIusWould]++;
            else if (v == InUseSweepCore.kExempt) c[kIusExempt]++;
            if ((v == InUseSweepCore.kRelease || v == InUseSweepCore.kWould || v == InUseSweepCore.kExempt) && ShortcutOn("inusesweeplog") && c[kIusLines] < Instantiator.kInUseSweepLogLines)
            {
                string line = "inusesweep: " + InUseSweepCore.kNames[v] + " " + (kind == InUseSweepCore.kUseList ? "use list" : "part") + " of " + o.GetType().Name + " 0x" + oid.ToString("X")
                    + " held by " + s.FullName + (s == PlumbBob.SelectedActor ? " selected" : player ? " household" : " npc") + (young ? " (toddler or below)" : "")
                    + ", head " + (head == null ? "none" : head.GetType().Name) + ", orphaned " + (now - old.At).ToString("0") + " sim-min, at " + V(o.Position);
                if (DiagLine(line)) c[kIusLines]++;
            }
            return v;
        }

        const float kIusAwayM = 20f;  // a lot border can run between a Sim and what it uses (mailbox, car at the curb)

        static bool IusAway(Sim s, GameObject o)
        {
            Lot at = o.LotCurrent;
            return o.InWorld && at != null && !at.IsWorldLot && s.LotCurrent != null && !object.ReferenceEquals(s.LotCurrent, at)
                && (s.Position - o.Position).LengthSqr() > kIusAwayM * kIusAwayM;
        }

        // Any interaction at all: queued, transition or running. Any doubt counts as acting.
        static bool IusActing(Sim s)
        {
            try
            {
                InteractionQueue q = s.InteractionQueue;
                if (q == null || q.GetHeadInteraction() != null || q.TransitionInteraction != null) return true;
                ICollection running = sIusRunning == null ? null : sIusRunning.GetValue(q) as ICollection;
                return running == null || running.Count != 0;
            }
            catch (ResetException) { throw; }
            catch (Exception) { return true; }
        }

        static bool IusRefers(IGameObject x, GameObject o)
        {
            if (x == null) return false;
            if (object.ReferenceEquals(x, o)) return true;
            IGameObject xp = x.Parent, op = o.Parent;
            return object.ReferenceEquals(xp, o) || (op != null && object.ReferenceEquals(op, x));
        }

        static bool IusIiRefers(InteractionInstance ii, GameObject o, InteractionInstance skip)
        {
            if (ii == null || object.ReferenceEquals(ii, skip)) return false;
            if (IusRefers(ii.Target, o)) return true;
            IList extra = sIusExtra == null ? null : sIusExtra.GetValue(ii) as IList;
            if (extra != null && extra.Contains(o)) return true;
            InteractionInstance linked = ii.LinkedInteractionInstance;
            return linked != null && !object.ReferenceEquals(linked, ii) && IusRefers(linked.Target, o);
        }

        // Does the Sim still refer to the object: an interaction on it (queued, running, transition), its posture chain,
        // slotted to it or carrying it. Any doubt (an exception) counts as busy.
        static bool IusBusy(Sim s, GameObject o) { return IusBusy(s, o, null); }

        // skip: an interaction that is ending now (the direct fixes ask from its Run's finally) does not count.
        static bool IusBusy(Sim s, GameObject o, InteractionInstance skip)
        {
            try
            {
                if (object.ReferenceEquals(s.Parent, o) || object.ReferenceEquals(o.Parent, s)) return true;
                int n = 0;
                for (Posture p = s.Posture; p != null && n < 8; p = p.PreviousPosture, n++) if (IusRefers(p.Container, o)) return true;
                InteractionQueue q = s.InteractionQueue;
                if (q == null) return true;
                foreach (InteractionInstance ii in q.InteractionList) if (IusIiRefers(ii, o, skip)) return true;
                if (IusIiRefers(q.TransitionInteraction, o, skip)) return true;
                IEnumerable running = sIusRunning == null ? null : sIusRunning.GetValue(q) as IEnumerable;
                if (running != null) foreach (object x in running) if (IusIiRefers(x as InteractionInstance, o, skip)) return true;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { return true; }
        }

        // InUseSweepCheck:
        //   run     the decision table with controls (read-only). off BROKEN = orphaned hold kept; on FIXED = released.
        //   force   a forced stale hold: the selected Sim is put on the use list of an object on its lot it does not use,
        //           marked as orphaned since before, and the hold is stepped once. On (with inusesweephh for the selected
        //           Sim): released; off: kept ("would" / "exempt"). Any hold left is removed again.
        //   away    the same with an object on another lot while the selected Sim is busy, and the list changed after the mark
        //           (section 8): not forced, so the rules of a real pass decide.
        //   pass    one whole pass now, not spread (harness).
        //   result  the counters.
        public static object InUseSweepCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "inusesweep: passes " + c[kIusPasses] + " (stopped " + c[kIusStopped] + "), objects " + c[kIusObjects] + ", holds checked " + c[kIusHolds]
                + ", marked " + c[kIusMarked] + ", released use list " + c[kIusUseFreed] + " part " + c[kIusPartFreed] + " (household " + c[kIusFreedHh] + "), would " + c[kIusWould]
                + ", exempt " + c[kIusExempt] + ", errors " + c[kIusErrors] + ", lines " + c[kIusLines] + ", marks high " + c[kIusMarksHigh] + " overflows " + c[kIusOverflows]
                + ", longest slice us " + c[kIusSliceUs] + ", check errors " + c[kIusCheckErrors] + " (6340-6355)";
            try
            {
                bool on = ShortcutOn("inusesweep"), hh = ShortcutOn("inusesweephh");
                switch (what)
                {
                    case "result": return counters;
                    case "run":
                    {
                        int npc = HhSharedCore.Scope(true, true, false, on, hh), plr = HhSharedCore.Scope(true, true, true, on, hh);
                        int bug = InUseSweepCore.Decide(false, true, false, 60f, 30f, npc), bugHh = InUseSweepCore.Decide(false, true, false, 60f, 30f, plr);
                        bool control = InUseSweepCore.Decide(true, true, false, 60f, 30f, HhSharedCore.kGo) != InUseSweepCore.kKeep
                            || InUseSweepCore.Decide(false, true, true, 60f, 30f, HhSharedCore.kGo) != InUseSweepCore.kWait
                            || InUseSweepCore.Decide(false, true, false, 10f, 30f, HhSharedCore.kGo) != InUseSweepCore.kWait
                            || InUseSweepCore.Decide(false, false, false, 0f, 30f, HhSharedCore.kGo) != InUseSweepCore.kMark
                            || HhSharedCore.Scope(true, false, false, true, true) != HhSharedCore.kExempt;
                        bool fixedNpc = bug == InUseSweepCore.kRelease;
                        string verdict = control ? "UNEXPECTED" : !on ? (fixedNpc ? "UNEXPECTED" : "BROKEN") : (fixedNpc ? "FIXED" : "UNEXPECTED");
                        return "inusesweep check (inusesweep " + (on ? "on" : "off") + ", hh " + (hh ? "on" : "off") + "): npc orphaned hold " + InUseSweepCore.kNames[bug]
                            + ", household " + InUseSweepCore.kNames[bugHh] + ", controls " + (control ? "FAILED" : "ok") + "; verdict: " + verdict + "; " + counters;
                    }
                    case "pass":
                    {
                        float minMin = InUseSweepCore.MinMinutes(Instantiator.kInUseSweepMinutes);
                        sIusMarks.BeginPass();
                        foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>()) IusObject(o, minMin, c, false);
                        sIusMarks.Sweep();
                        c[kIusPasses]++;
                        return "pass done; " + counters;
                    }
                    case "force": return IusForce(on, hh, c, false) + "; " + counters;
                    case "away": return IusForce(on, hh, c, true) + "; " + counters;
                }
                return "InUseSweepCheck <run|force|away|pass|result>";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kIusCheckErrors]++; return "error: " + e.Message + "; " + counters; }
        }

        static string IusForce(bool on, bool hh, int[] c, bool away)
        {
            Sim s = PlumbBob.SelectedActor;
            if (s == null || s.LotCurrent == null) return "no selected Sim on a lot";
            GameObject pick = null;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (pick != null) break;
                if (lot.IsWorldLot || away == object.ReferenceEquals(lot, s.LotCurrent)) continue;
                foreach (GameObject o in lot.GetObjects<GameObject>())
                    if (o != null && !(o is Sim) && !(o is Lot) && !o.InInventory && o.ActorsUsingMe.Count == 0 && !IusBusy(s, o) && (!away || IusAway(s, o))) { pick = o; break; }
            }
            if (pick == null) return "no free object";
            if (away && !IusActing(s))
                s.InteractionQueue.Add(s.SimRoutingComponent.CreateRouteAway(1f, 3f, false, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true, false, RouteDistancePreference.PreferNearestToRouteOrigin));
            bool acting = IusActing(s);
            float minMin = InUseSweepCore.MinMinutes(Instantiator.kInUseSweepMinutes);
            pick.AddToUseList(s);
            InUseSweepCore.Marks.Mark old;
            sIusMarks.Forget(pick.ObjectId.Value, s.ObjectId.Value, InUseSweepCore.kUseList);
            sIusMarks.Seen(pick.ObjectId.Value, s.ObjectId.Value, InUseSweepCore.kUseList, SimClock.ElapsedTime(TimeUnit.Minutes) - minMin - 1f, out old, IusVersion(pick));
            if (away) { pick.RemoveFromUseList(s); pick.AddToUseList(s); }
            int v = IusHold(pick, s, InUseSweepCore.kUseList, minMin, c, !away);
            bool held = pick.IsActorUsingMe(s);
            if (held) pick.RemoveFromUseList(s);
            sIusMarks.Forget(pick.ObjectId.Value, s.ObjectId.Value, InUseSweepCore.kUseList);
            bool wantFix = hh;  // the selected Sim is in the household scope
            string verdict = wantFix ? (!held && v == InUseSweepCore.kRelease ? "FIXED" : "UNEXPECTED") : (held ? "BROKEN" : "UNEXPECTED");
            if (away && !acting) verdict = "NOBUG";  // an idle Sim's hold was released before too
            return (away ? "away: " : "force: ") + pick.GetType().Name + " held by selected " + s.FullName + (acting ? " (busy): " : " (idle): ") + InUseSweepCore.kNames[v] + ", still held " + held + " (undone); verdict: " + verdict
                + " (inusesweep " + (on ? "on" : "off") + ", hh " + (hh ? "on" : "off") + ")";
        }
    }
}
