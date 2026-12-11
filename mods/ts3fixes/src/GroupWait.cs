using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // groupwaitbound / groupwaitboundhh (kGroupWaitBound / kGroupWaitBoundHh, default off; docs/602). Built from code, not run.
    // LeaderGoHereWith.Run loops while its GoHereWithSituation runs; the situation's child states wait on mInteractionsLeft
    // and on follower lists. EA's only bound is the 5-minute alarm TimeoutTimerCallback (60 sim-min since the last
    // ResetTimeoutTimer); the logs show leaders held 18 sim-h, so that bound fails. A watcher (FlagWait pattern) reads the
    // situation while a leader's or follower's Run is on the stack and uses EA's own exits only:
    //   a follower destroyed / without a queue for the grace -> Situation.NotifyParticipantDeleted (EA's drop);
    //   mInteractionsLeft > 0 with none of the pushed interactions in any queue for the grace -> the count is cleared, as
    //     the missing ending callbacks would have (GoHereWithChildSituation.OnParticipantDeleted removes them, no decrement);
    //   the leader destroyed / without a queue for the grace -> NotifyParticipantDeleted(leader), EA's leader-deleted exit;
    //   a follower (GoHereWithHoldingInteraction.Run, 32 of the 35 logged stalls) still in its Run after the situation
    //     ended for the grace -> ExitReason.CanceledByScript once (EA's cancel; its loop reads IsRunning only at the top);
    //   EA's timeout stamp overdue by the slack, or the hard cap since first seen -> Situation.Exit (what EA's alarm calls).
    // No teleport: a situation with an OnFailBehavior (Teleport / RemoveFromWorld) is left to EA's alarm, only counted.
    // A group with a household or selected Sim in it needs groupwaitboundhh. The hook installs only when groupwaitbound
    // is on at load.
    public static partial class Fixes
    {
        static FieldInfo sGwSit, sGwStamp, sGwMummy, sGwFlags, sGwFail, sGwLeft, sGwPushed, sGwEaMin, sGwEaMult;
        static PropertyInfo sGwChild;
        static bool sGwReady, sGwRunning;
        static long sGwBeat;
        static int sGwGen;
        static readonly List<object> sGwSeen = new List<object>();
        static readonly List<GwEntry> sGwList = new List<GwEntry>();

        sealed class GwEntry { public InteractionInstance Inst; public Sim Leader; public bool Follower, Told; public long First, Count = -1, LeaderGone = -1, Ended = -1; public Dictionary<Sim, long> Gone = new Dictionary<Sim, long>(); }

        static void ApplyGroupWait()
        {
            if (!ShortcutOn("groupwaitbound")) { AppliedLog().Add("groupwaitbound: off at load, not patched"); return; }
            Type t = typeof(GoHereWithSituation), c = t.GetNestedType("GoHereWithChildSituation", kFwAll);
            sGwSit = typeof(LeaderGoHereWith).GetField("mSituation", kFwAll);
            sGwStamp = t.GetField("mTimeoutTimestamp", kFwAll); sGwMummy = t.GetField("mMummyPresent", kFwAll);
            sGwFlags = t.GetField("mGoHereWithFlags", kFwAll); sGwFail = t.GetField("mOnFailBehavior", kFwAll);
            sGwEaMin = t.GetField("kMinutesToTimeout", kFwAll); sGwEaMult = t.GetField("kMinutesToTimeoutMummyMultiplier", kFwAll);
            sGwChild = t.GetProperty("Child", kFwAll);
            if (c != null) { sGwLeft = c.GetField("mInteractionsLeft", kFwAll); sGwPushed = c.GetField("mPushedInteractions", kFwAll); }
            if (sGwSit == null || sGwStamp == null || sGwMummy == null || sGwFlags == null || sGwFail == null || sGwEaMin == null || sGwEaMult == null)
            { AppliedLog().Add("groupwaitbound: EA members not found, not patched"); return; }
            Patch(typeof(LeaderGoHereWith), "Run", Type.EmptyTypes, typeof(GwLeaderHook), "Hook", "Orig");
            Patch(typeof(GoHereWithHoldingInteraction), "Run", Type.EmptyTypes, typeof(GwFollowerHook), "Hook", "Orig");
            sGwReady = EpLive(typeof(GwLeaderHook), 1).Length == 0 && EpLive(typeof(GwFollowerHook), 1).Length == 0;
        }

        static long GwTicks(float minutes, float min) { return SimClock.ConvertToTicks(Math.Max(min, minutes), TimeUnit.Minutes); }
        static void GwLog(string s) { int[] c = PatchCounters(); if (c[9322] + c[9323] + c[9324] + c[9325] <= 20) DiagLine("groupwaitbound: " + s); }

        static GwEntry GwAdd(InteractionInstance ii, bool follower)
        {
            Sim w = ii != null ? ii.InstanceActor : null;
            if (w == null || !ShortcutOn("groupwaitbound")) return null;
            GwEntry e = new GwEntry();
            e.Inst = ii; e.Leader = w; e.Follower = follower; e.First = SimClock.CurrentTicks;
            sGwList.Add(e);
            PatchCounters()[follower ? 9331 : 9320]++;
            long now = SimClock.CurrentTicks;
            if (!sGwRunning || WaitBoundCore.WatcherDead(now, sGwBeat, WaitBoundCore.kWatcherLimitTicks))
            {
                sGwRunning = true; sGwBeat = now; sGwGen++;
                Simulator.AddObject(new LoopTask(GwWatch));
            }
            return e;
        }

        static void GwWatch()
        {
            int gen = sGwGen;
            try
            {
                while (sGwList.Count > 0 && gen == sGwGen)
                {
                    PatchCounters()[9321]++;
                    long now = sGwBeat = SimClock.CurrentTicks;
                    sGwSeen.Clear();
                    for (int i = sGwList.Count - 1; i >= 0; i--)
                    {
                        try { GwPass(sGwList[i], now); }
                        catch (Exception) { PatchCounters()[9327]++; sGwList.RemoveAt(i); }
                    }
                    Simulator.Sleep(30u);
                }
            }
            finally { if (gen == sGwGen) sGwRunning = false; }
        }

        static void GwPass(GwEntry e, long now)
        {
            GoHereWithSituation sit;
            int[] c = PatchCounters();
            long grace = GwTicks(Instantiator.kGroupWaitBoundGraceMinutes, 0.5f);
            if (e.Follower)
            {
                PropertyInfo pp = e.Inst.GetType().GetProperty("Parent", kFwAll);
                sit = pp != null ? pp.GetValue(e.Inst, null) as GoHereWithSituation : null;
                // the situation ended and the follower's Run has not come back to its loop (it reads IsRunning only there):
                // EA's cancel (the exit reason every wait and route reads), once, Sims the player does not control only
                if (sit == null || !sit.IsRunning)
                {
                    if (!e.Told && sit != null && GroupWaitCore.HeldFor(true, now, grace, ref e.Ended) && !FwGone(e.Leader))
                    {
                        e.Told = true;
                        if (!GroupWaitCore.InScope(IsPlayerSim(e.Leader), true, ShortcutOn("groupwaitboundhh"))) { c[9326]++; return; }
                        e.Leader.AddExitReason(ExitReason.CanceledByScript);
                        c[9329]++;
                        GwLog(e.Leader.FullName + ": follower still in its run after the situation ended, cancel sent");
                    }
                    return;
                }
                e.Ended = -1;
            }
            else sit = sGwSit.GetValue(e.Inst) as GoHereWithSituation;
            if (sit == null || !sit.IsRunning || sGwSeen.Contains(sit)) return;
            sGwSeen.Add(sit);
            bool player = IsPlayerSim(e.Leader) || (sit.Owner != null && IsPlayerSim(sit.Owner));
            List<Sim> followers = new List<Sim>(sit.Followers);
            foreach (Sim f in followers) if (!FwGone(f) && IsPlayerSim(f)) player = true;
            if (!GroupWaitCore.InScope(player, ShortcutOn("groupwaitbound"), ShortcutOn("groupwaitboundhh"))) { c[9326]++; return; }

            // 0. the leader is destroyed or has no queue: EA's leader-deleted exit ends the situation for the followers
            if (GroupWaitCore.HeldFor(FwGone(sit.Leader), now, grace, ref e.LeaderGone))
            {
                c[9330]++;
                GwLog("leader gone, " + sit.Followers.Count + " followers, situation ended");
                if (sit.Leader != null) { try { sit.NotifyParticipantDeleted(sit.Leader); } catch (Exception) { c[9327]++; } }
                if (sit.IsRunning) sit.Exit();
                return;
            }

            // 1. dead followers: EA's drop
            foreach (Sim f in followers)
            {
                long since;
                if (f == null || !e.Gone.TryGetValue(f, out since)) since = -1;
                bool drop = GroupWaitCore.DropFollower(FwGone(f), now, grace, ref since);
                if (f == null) { if (drop || FwGone(f)) { sit.Followers.Remove(f); c[9322]++; } continue; }
                e.Gone[f] = since;
                if (!drop) continue;
                e.Gone.Remove(f);
                try { sit.NotifyParticipantDeleted(f); } catch (Exception) { c[9327]++; }
                if (sit.Followers.Contains(f)) sit.Followers.Remove(f);  // EA's RemoveFollower threw before its RemoveAt
                c[9322]++;
                GwLog("dead follower dropped, " + sit.Followers.Count + " left");
            }
            if (!sit.IsRunning) return;

            // 2. mInteractionsLeft with no pushed interaction left in any queue
            object child = sGwChild != null ? sGwChild.GetValue(sit, null) : null;
            if (child != null && sGwLeft != null && sGwPushed != null && sGwLeft.DeclaringType.IsInstanceOfType(child))
            {
                int left = (int)sGwLeft.GetValue(child), inQueues = 0;
                if (left > 0)
                {
                    foreach (KeyValuePair<Sim, List<InteractionInstance>> kv in (Dictionary<Sim, List<InteractionInstance>>)sGwPushed.GetValue(child))
                    {
                        if (FwGone(kv.Key)) continue;
                        foreach (InteractionInstance q in kv.Key.InteractionQueue.InteractionList) if (kv.Value.Contains(q)) inQueues++;
                    }
                }
                if (GroupWaitCore.ClearCount(left, inQueues, now, grace, ref e.Count))
                {
                    sGwLeft.SetValue(child, 0);
                    e.Count = -1; c[9325]++;
                    GwLog("mInteractionsLeft " + left + " with no pushed interaction in any queue, cleared");
                }
            }
            else e.Count = -1;

            // 3. EA's timeout overdue, or the hard cap
            bool slow = (bool)sGwMummy.GetValue(sit) || (Convert.ToInt32(sGwFlags.GetValue(sit)) & 0x21) != 0;  // HorseInGroup | SwimHereWith
            float ea = GroupWaitCore.EaTimeout((float)sGwEaMin.GetValue(null), (float)sGwEaMult.GetValue(null), slow);
            long sinceStamp = SimClock.ConvertToTicks(SimClock.ElapsedTime(TimeUnit.Minutes, (DateAndTime)sGwStamp.GetValue(sit)), TimeUnit.Minutes);
            int v = GroupWaitCore.Step(true, sinceStamp, GwTicks(ea, 1f), GwTicks(Instantiator.kGroupWaitBoundSlackMinutes, 10f), now, e.First,
                GwTicks(GroupWaitCore.EaTimeout(Instantiator.kGroupWaitBoundCapMinutes, (float)sGwEaMult.GetValue(null), slow), ea));
            if (v != GroupWaitCore.kOverdue && v != GroupWaitCore.kCap) return;
            if (Convert.ToInt32(sGwFail.GetValue(sit)) != 0) { c[9328]++; return; }  // Teleport / RemoveFromWorld: EA's alarm only
            c[v == GroupWaitCore.kCap ? 9324 : 9323]++;
            GwLog((v == GroupWaitCore.kCap ? "waited past the cap" : "EA's timeout overdue") + ", " + sit.Followers.Count + " followers, situation ended" + GwWho(sit, e, sinceStamp, now));
            sit.Exit();
        }

        // The ended group as it stood (combo1211g npc IP: one cap line with no names; whether that group still moved could not
        // be read): the watched entry's age, EA's stamp age, the child state, the leader and each follower (interaction, place).
        static string GwWho(GoHereWithSituation sit, GwEntry e, long sinceStamp, long now)
        {
            try
            {
                float perMin = SimClock.ConvertToTicks(1f, TimeUnit.Minutes);
                object child = sGwChild != null ? sGwChild.GetValue(sit, null) : null;
                string t = ": watched " + ((now - e.First) / perMin).ToString("0") + " sim-min (" + (e.Follower ? "a follower's run" : "the leader's run")
                    + "), EA's stamp " + (sinceStamp / perMin).ToString("0") + " sim-min old, state " + (child != null ? child.GetType().Name : "none");
                Sim l = sit.Leader;
                if (l != null && !FwGone(l)) t += "; leader " + l.FullName + " (" + SwfIa(l) + " at " + V(l.Position) + ")";
                foreach (Sim f in sit.Followers)
                    if (f != null && !FwGone(f)) t += "; follower " + f.FullName + " (" + SwfIa(f) + " at " + V(f.Position) + ", " + (l != null && !FwGone(l) ? (f.Position - l.Position).Length().ToString("0.0") + " m from the leader" : "no leader") + ")";
                return t;
            }
            catch (Exception) { PatchCounters()[9327]++; return ""; }
        }

        public class GwLeaderHook
        {
            public bool Hook()
            {
                GwEntry e = GwAdd((object)this as InteractionInstance, false);
                if (e == null) return Orig();
                try { return Orig(); } finally { sGwList.Remove(e); }
            }
            public bool Orig() { return false; } // receives LeaderGoHereWith.Run's original body
        }

        public class GwFollowerHook
        {
            public bool Hook()
            {
                GwEntry e = GwAdd((object)this as InteractionInstance, true);
                if (e == null) return Orig();
                try { return Orig(); } finally { sGwList.Remove(e); }
            }
            public bool Orig() { return false; } // receives GoHereWithHoldingInteraction.Run's original body
        }

        public static string GroupWaitCheck(string what)
        {
            int[] c = PatchCounters();
            long s = -1, t = -1;
            bool rule = GroupWaitCore.Step(true, 80, 60, 15, 0, 0, 0) == GroupWaitCore.kOverdue && GroupWaitCore.Step(true, 70, 60, 15, 0, 0, 0) == GroupWaitCore.kWait
                && !GroupWaitCore.InScope(true, true, false) && !GroupWaitCore.DropFollower(true, 5, 2, ref s) && GroupWaitCore.DropFollower(true, 7, 2, ref s)
                && !GroupWaitCore.ClearCount(1, 1, 0, 2, ref t);
            return "groupwaitbound check: hooks live " + sGwReady + ", rule " + (rule ? "ok" : "BROKEN") + ", groupwaitbound " + (ShortcutOn("groupwaitbound") ? "on" : "off")
                + ", groupwaitboundhh " + (ShortcutOn("groupwaitboundhh") ? "on" : "off") + ", watched now " + sGwList.Count + "; leaders " + c[9320] + ", followers " + c[9331] + ", leader gone " + c[9330] + ", follower cancels " + c[9329] + ", dropped " + c[9322]
                + ", overdue " + c[9323] + ", cap " + c[9324] + ", count cleared " + c[9325] + ", player groups skipped " + c[9326] + ", fail behaviour kept " + c[9328] + ", errors " + c[9327];
        }
    }
}
