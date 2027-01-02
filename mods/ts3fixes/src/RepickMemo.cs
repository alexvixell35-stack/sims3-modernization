using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // repickmemo / repickmemohh / rolerepush (docs/994; all default off). Autonomy picks the same action again right after
    // it failed: the Sim stands, fails, re-picks.
    //
    // [verified, decompiled] EA's only failure memory is per object for every Sim: InteractionQueue.ShouldUpdateBlockTime
    // marks the target (GameObject.UpdateBlockTime) only when an ExitReason.CausesBlocking bit is set (TimedOut,
    // FailedToStart, RouteFailed, ObjectInUse, CanceledByScript, FailedToRemoveFromInventory, NullValueFound); IsBlocked
    // refuses autonomous tests for 1 sim-minute (kBlockingTimeToTestOut), then GetBlockingScore scales the score back up over
    // 30 sim-minutes. A score multiplier does not stop a pick that is the best one left, a failed RunTest or posture path
    // sets no bit at all (autonomyfailblock covers posture), and an NPC whose last autonomous action failed runs autonomy
    // again at once (Sim.CanRunAutonomyImmediately). Ours: autonomyfailcooldown (NPC route failures, ON), objfailmemo (NPC
    // route plans to objects, ON), autonomyinuseblock (in use, EA's 1-minute mark), lockvisit (locked lots, #922),
    // reachskip (#889), paparazzicooldown (docs/648). Not covered before this file: household Sims at all; failures that
    // are not route failures (in use, failed to start, test failed at run, null value, timed out); a social to a Sim behind
    // a locked door (autonomyfailcooldown never counts a failure right after a locked door, to spare privacy-locked
    // toilets); and role pushes (Bartender's Tend: a script push, never scored, so no autonomy memo sees it).
    //
    // repickmemo (NPCs) / repickmemohh (household, selected and unknown-scope Sims; never a player order):
    // - Record (InteractionQueue.DeQueue(false), AibHook, before autonomyfailcooldown reads its plan memo): the head was
    //   picked by an autonomy search (search type not None), is Autonomous, not Hidden, not cancelled, no CancelExternal
    //   exit bit, and its target is not Terrain or a Lot. RepickMemoCore.Classify: a non-route failure counts; a route
    //   failure counts for household Sims, and for NPCs only when it is a Sim target right after a locked door (other NPC
    //   route failures stay autonomyfailcooldown's); a route failure right after a locked door on an object never counts.
    //   Key (Sim, definition type, target). kRpmFails (2) within kRpmWinMin (30) sim-minutes block the pick for kRpmLenMin
    //   (20) sim-minutes: short, so a real change is retried soon.
    // - Refuse (InteractionObjectPair.TestAndCalculateScore, AutonomyFailCooldownHook): score 0 only for autonomy's own
    //   offers (Autonomous flag, not UserDirected): pie menus and player orders never pass this test. One int read when
    //   nothing is blocked.
    // - Drop a row: the pick succeeded (DeQueue(true)); the target changed (stamp: position to 0.25 m, level, room, lot, in
    //   world, and for objects whether another Sim holds it; for Sim targets only room and lot); a player order for the Sim
    //   (InteractionQueue.InsertInteraction of a non-autonomous UserDirected entry, CcQueue); build/buy exit; world quit.
    // rolerepush (NPC with an assigned role): a role push (search type None, not autonomous) whose route failed twice on the
    // same target within kRrpWinMin (60) sim-minutes: the role's next pushes of the same (definition, target) are refused at
    // InsertInteraction for kRrpLenMin (30) sim-minutes the way EA refuses a push whose Test fails (CallCallbackOnFailure,
    // false). Evidence: Bartending.SimulateRole re-pushes BarAdvanced's Tend on every role pass while the bartender is off
    // the bar's lot. PianistPerform is left to autonomyfailcooldown's Pianist.TakeABreak.
    // Household Sims: never touched by repickmemo or rolerepush; only repickmemohh refuses their autonomous offers.
    // Rows are recorded with the switches off too (counted as "would refuse"), refused only with the switch on.
    // Counters 6760-6799 (docs/registry.md). Log "repickmemo: ..." / "rolerepush: ..." per new block, first kRpmLines.
    public static partial class Fixes
    {
        static readonly int kSwRepickMemo = SwSlot("repickmemo"), kSwRepickMemoHh = SwSlot("repickmemohh"), kSwRoleRepush = SwSlot("rolerepush");
        const float kRpmWinMin = 30f, kRpmLenMin = 20f, kRrpWinMin = 60f, kRrpLenMin = 30f;
        const int kRpmFails = 2, kRpmLines = 200;
        static readonly RepickMemoCore sRpm = new RepickMemoCore();   // scored picks (repickmemo, repickmemohh)
        static readonly RepickMemoCore sRrp = new RepickMemoCore();   // role pushes (rolerepush)
        static int sRpmLogged;
        static bool sRpmEvents;

        // called from ApplyAutonomyFailCooldown (EaFixes.cs): the hooks are AibHook, AutonomyFailCooldownHook and CcQueue
        static void ApplyRepickMemo()
        {
            if (sRpmEvents) return;
            sRpmEvents = true;
            World.OnWorldQuitEventHandler += delegate { sRpm.Clear(); sRrp.Clear(); };
            LotManager.ExitingBuildBuyMode += RpmBuildBuy;
        }

        static void RpmBuildBuy()
        {
            if (sRpm.Count == 0 && sRrp.Count == 0) return;
            sRpm.Clear();
            sRrp.Clear();
            PatchCounters()[6767]++;
        }

        static long RpmTicks(float minutes) { return SimClock.ConvertToTicks(minutes, TimeUnit.Minutes); }

        // the target's picture: a different one later drops the row ("any change to the target")
        static long RpmStamp(IGameObject t, Sim actor)
        {
            long lot = 0;
            Lot l = t.LotCurrent;
            if (l != null) lot = (long)(l.LotId & 0xFFFFFFF);
            long s = lot * 131 + t.RoomId;
            if (!t.InWorld) s ^= 0x40000000;
            if (t is Sim) return s;  // a Sim walks: only its room and lot count (a Sim behind a locked door stays put)
            Vector3 p = t.Position;
            s = s * 8191 + (long)Math.Floor(p.x * 4f);
            s = s * 8191 + (long)Math.Floor(p.z * 4f);
            s = s * 31 + t.Level;
            GameObject go = t as GameObject;
            if (go != null && AibTakenByOther(go, actor, null)) s ^= 0x20000000;  // taken or freed by another Sim
            return s;
        }

        static void RpmLog(string s)
        {
            if (sRpmLogged >= kRpmLines) return;
            sRpmLogged++;
            DiagLine(s);
        }

        // AibHook.DeQueueHook (AutonomyInUseBlock.cs): before EA's DeQueue(ok) and before AfcDeQueue (the plan memo is read, not taken)
        static void RpmDeQueue(InteractionQueue q, bool ok)
        {
            if (ok && sRpm.Count == 0 && sRrp.Count == 0) return;
            int[] c = PatchCounters();
            try
            {
                InteractionInstance i = q.GetHeadInteraction();
                Sim a = i != null ? i.InstanceActor : null;
                IGameObject t = i != null ? i.Target : null;
                InteractionDefinition d = i != null ? i.InteractionDefinition : null;
                if (a == null || t == null || d == null || t.ObjectId.Value == 0) return;
                ulong sid = a.ObjectId.Value, tid = t.ObjectId.Value;
                Type dt = d.GetType();
                if (ok)
                {
                    if (sRpm.Count > 0 && sRpm.Ok(sid, dt, tid)) c[6768]++;
                    if (sRrp.Count > 0) sRrp.Ok(sid, dt, tid);
                    return;
                }
                RoutePlanResultType pf;
                bool planFail = RpmPlanFailed(a, i, out pf);
                bool routeFailed = planFail || a.HasExitReason(ExitReason.RouteFailed);
                long lockAt;
                bool lockRecent = sAfcLock.Count > 0 && sAfcLock.TryGetValue(sid, out lockAt) && SimClock.CurrentTicks - lockAt < RpmTicks(kAfcLockMin);
                bool household = HouseholdExempt(a) || IsPlayerSim(a);
                bool fromSearch = AfcFromSearch(i);
                bool rolePush = !fromSearch && !i.Autonomous && a.SimDescription != null && a.SimDescription.AssignedRole != null
                    && dt.FullName != "Sims3.Gameplay.Objects.HobbiesSkills.Piano+PianistPerform+Definition";
                int kind = RepickMemoCore.Classify(i.Autonomous, i.Hidden, fromSearch, i.Cancelled, a.HasExitReason(ExitReason.CancelExternal),
                    routeFailed, lockRecent, t is Sim, t is Terrain || t is Lot, household, rolePush);
                if (kind == RepickMemoCore.kSkip) { if (fromSearch && i.Autonomous) c[6770]++; return; }
                if (kind == RepickMemoCore.kLeftToAfc) { c[6769]++; return; }
                long now = SimClock.CurrentTicks;
                long stamp = RpmStamp(t, a);
                int fails;
                if (kind == RepickMemoCore.kRolePush)
                {
                    c[6780]++;
                    if (sRrp.Record(sid, dt, tid, stamp, now, RpmTicks(kRrpWinMin), RpmTicks(kRrpLenMin), kRpmFails, out fails) != RepickMemoCore.kBlocked) return;
                    c[6781]++;
                    RpmLog("rolerepush: " + a.FullName + " " + i.GetType().Name + " on " + t.GetType().Name + " 0x" + tid.ToString("X")
                        + ": role push failed its route " + fails + " times, further pushes " + (SwOn(kSwRoleRepush) ? "refused" : "would be refused (switch off)")
                        + " for " + kRrpLenMin + " sim-minutes");
                    return;
                }
                c[household ? 6761 : 6760]++;
                if (sRpm.Record(sid, dt, tid, stamp, now, RpmTicks(kRpmWinMin), RpmTicks(kRpmLenMin), kRpmFails, out fails) != RepickMemoCore.kBlocked) return;
                c[6762]++;
                bool on = SwOn(household ? kSwRepickMemoHh : kSwRepickMemo);
                string why = kind == RepickMemoCore.kRoute ? (planFail ? pf.ToString() : "RouteFailed") : (a.ExitReason == ExitReason.None ? "no exit reason (Run false, test or posture)" : a.ExitReason.ToString());
                RpmLog("repickmemo: " + (household ? "household " : "npc ") + a.FullName + " " + i.GetType().Name + " on " + t.GetType().Name + " 0x" + tid.ToString("X")
                    + " failed " + fails + " times within " + kRpmWinMin + " sim-minutes (last " + why + "), autonomous offers "
                    + (on ? "refused" : "would be refused (switch off)") + " for " + kRpmLenMin + " sim-minutes");
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[6771]++; }
        }

        // autonomyfailcooldown's plan memo (AfcPlan): the Sim's last plan failed while this interaction was the head
        static bool RpmPlanFailed(Sim a, InteractionInstance i, out RoutePlanResultType r)
        {
            r = RoutePlanResultType.Unknown;
            System.Collections.Generic.KeyValuePair<InteractionInstance, RoutePlanResultType> kv;
            if (sAfcPlanFail.Count == 0 || !sAfcPlanFail.TryGetValue(a, out kv) || kv.Key != i) return false;
            r = kv.Value;
            return true;
        }

        // AutonomyFailCooldownHook.ScoreHook: true = answer 0 (refused). Called only while a row is blocked.
        static bool RpmRefuse(InteractionObjectPair p, AutonomyT a, AutonomySearchType search, InteractionFlags flags)
        {
            try
            {
                if (a == null || p == null) return false;
                if (a.OverrideInteractionParameters.HasValue) flags |= a.OverrideInteractionParameters.Value.Flags;  // as EA's body does
                if (search != AutonomySearchType.Autonomy) return false;  // a click on a need moodlet asks with the Autonomous flag too, but with another type
                if (!RepickMemoCore.AutonomousOffer((flags & InteractionFlags.Autonomous) != 0, (flags & InteractionFlags.UserDirected) != 0)) return false;
                Sim s = a.Actor;
                IGameObject t = p.Target;
                InteractionDefinition d = p.InteractionDefinition;
                if (s == null || t == null || d == null) return false;
                ulong sid = s.ObjectId.Value, tid = t.ObjectId.Value;
                Type dt = d.GetType();
                if (!sRpm.IsBlocked(sid, dt, tid)) return false;  // dictionary only; the target's picture is read for a blocked row
                int[] c = PatchCounters();
                int r = sRpm.Test(sid, dt, tid, RpmStamp(t, s), SimClock.CurrentTicks);
                if (r == RepickMemoCore.kChanged) { c[6765]++; return false; }
                if (r != RepickMemoCore.kRefuse) return false;
                bool household = HouseholdExempt(s) || IsPlayerSim(s);
                if (!SwOn(household ? kSwRepickMemoHh : kSwRepickMemo)) { c[household ? 6773 : 6764]++; return false; }
                c[household ? 6772 : 6763]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[6771]++; return false; }
        }

        // CcQueue.InsertHook (CallCensus.cs): a player order drops the Sim's rows; a blocked role push is refused (true:
        // InsertInteraction answers false after EA's failure callback, as for a push whose Test failed).
        static bool RpmInsert(InteractionInstance entry)
        {
            if (entry == null || sRpm.Count == 0 && sRrp.Count == 0) return false;
            try
            {
                Sim a = entry.InstanceActor;
                if (a == null || entry.Autonomous) return false;
                int[] c = PatchCounters();
                ulong sid = a.ObjectId.Value;
                if (entry.GetPriority().Level == InteractionPriorityLevel.UserDirected)
                {
                    int n = sRpm.ClearSim(sid) + sRrp.ClearSim(sid);
                    if (n > 0) c[6766] += n;
                    return false;  // a player order is never refused
                }
                IGameObject t = entry.Target;
                InteractionDefinition d = entry.InteractionDefinition;
                if (t == null || d == null || !sRrp.IsBlocked(sid, d.GetType(), t.ObjectId.Value)) return false;
                int r = sRrp.Test(sid, d.GetType(), t.ObjectId.Value, RpmStamp(t, a), SimClock.CurrentTicks);
                if (r == RepickMemoCore.kChanged) { c[6784]++; return false; }
                if (r != RepickMemoCore.kRefuse) return false;
                if (HouseholdExempt(a) || IsPlayerSim(a)) { c[6786]++; return false; }
                if (!SwOn(kSwRoleRepush)) { c[6783]++; return false; }
                c[6782]++;
                entry.CallCallbackOnFailure(a);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[6785]++; return false; }
        }

        // RepickMemoCheck run|result (docs/994, docs/995): one line per fix; result also writes them to the log (queue logRequire
        // reads ts3native.log). would = a blocked pick / push / reusable plan seen with the switch off (EA ran), fixed = refused / reused.
        public static object RepickMemoCheck(string what)
        {
            int[] c = PatchCounters();
            string a = "repickmemo result (switch " + OnOff("repickmemo") + "): would 6764=" + c[6764] + ", fixed 6763=" + c[6763] + ", errors 6771=" + c[6771]
                + ", blocks 6762=" + c[6762] + "; hh (switch " + OnOff("repickmemohh") + "): would 6773=" + c[6773] + ", fixed 6772=" + c[6772];
            string b = "rolerepush result (switch " + OnOff("rolerepush") + "): would 6783=" + c[6783] + ", fixed 6782=" + c[6782] + ", errors 6785=" + c[6785]
                + ", blocks 6781=" + c[6781] + ", hh left 6786=" + c[6786];
            string f = "firereplanmemo result (switch " + OnOff("firereplanmemo") + "): would 6794=" + c[6794] + ", fixed 6790=" + c[6790] + ", errors 6795=" + c[6795]
                + ", recorded 6792=" + c[6792] + ", planned 6791=" + c[6791] + "; hh (switch " + OnOff("firereplanmemohh") + ")";
            if (what == "result") { DiagLine(a); DiagLine(b); DiagLine(f); return a + " | " + b + " | " + f; }
            if (what != "run") return "repickmemo <run|result>";
            return a + " | " + b + " | " + f;
        }

        static string OnOff(string sw) { return ShortcutOn(sw) ? "on" : "off"; }
    }
}
