using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // workpushretry (tuning kWorkPushRetry, ON by default: EA-plausible quality of life, docs/2816).
    //
    // [verified, decompiled Occupation / Career] Two hours before a work day Occupation.RegularWorkDayTwoHourBeforeStartAlarmHandler
    // calls CreateGoToWorkHandle (for every Sim without a carpool, NPCs included); that adds one alarm at
    // StartTime - AverageTimeToReachWork whose callback, Career.RegularWorkDayGoToWorkHandle, queues the work interaction once
    // (autonomy level Two or an NPC, not the host of an NPC party, no work interaction queued yet). InteractionQueue.Add runs the
    // entry's Test at insert and the result is ignored. Nothing asks again: WorkInRabbitHole has no autonomy commodity, so when
    // that one entry fails its Test, is cancelled by script, fails its route or is pushed out, the Sim stays home and misses the
    // shift (Career.kSimMinutesToConsiderSkippingWork later counts it as skipped).
    // Fix: after EA's CreateGoToWorkHandle, one NeverPersisted alarm per Sim watches from the push time until StartTime +
    // kSimMinutesToConsiderSkippingWork. Every 15 sim-minutes, when the Sim is not at work and no work interaction is queued or
    // running, it calls EA's own push again (Career.RegularWorkDayGoToWorkHandle, with EA's conditions and the gotoworkstale guard).
    // Never when the queue holds a player-ordered entry (a selectable Sim's non-autonomous entry), never for a guest at a party (he is asked when it ends), never after the player cancelled
    // the work interaction, never cancels anything, no teleport. The watch ends when the Sim reaches work, the career changes, the
    // Sim is gone, the day is off or the window closes; an older watch of the same Sim is replaced, dead ones are pruned and a world
    // quit clears them all (UserDiag.DiagWorldQuit). The hook goes in only when the switch is on at load.
    // Scope: plain Career subclasses (jobs and schools whose push comes through CreateGoToWorkHandle); ActiveCareer (fire fighter,
    // university) has its own push and is left alone. School's inline copy of CreateGoToWorkHandle (School's two-hour handler, already
    // swapped by SeasonFix1214's snow-day hook) is not covered: a sibling lead (docs/2816).
    //
    // Counters (30260-30269): [30260] would (runtime switch off: a re-ask would have been made; once per watch), [30261] fixed NPC
    // (re-asked and now queued), [30262] fixed household or selected Sim, [30263] errors, [30264] watches started, [30265] re-asks
    // made, [30266] re-asks EA refused (nothing queued), [30267] fires skipped for a player-ordered entry, [30268] watches ended by
    // the player's cancel of the work interaction, [30269] watches ended (at work, career changed, Sim gone, day off, window over).
    // Check: WorkPushRetryChecks.cs.
    public static partial class Fixes
    {
        const int kWprWould = 30260, kWprNpc = 30261, kWprHh = 30262, kWprErrors = 30263, kWprArmed = 30264, kWprAsked = 30265,
            kWprRefused = 30266, kWprPlayer = 30267, kWprUserCancel = 30268, kWprEnded = 30269;
        internal const float kWprStepMinutes = 15f;
        delegate void WprPushFn();
        static MethodInfo sWprPush;      // Occupation.RegularWorkDayGoToWorkHandle (protected virtual, see WprPush)
        static PropertyInfo sWprWorkDef; // Career.WorkInteractionDefinition (protected virtual)
        static readonly Dictionary<ulong, WprWatch> sWpr = new Dictionary<ulong, WprWatch>();

        internal class WprWatch
        {
            public Career Career;
            public SimDescription Desc;
            public AlarmManager Mgr;
            public AlarmHandle Alarm = AlarmHandle.kInvalidHandle;
            public long DeadlineTicks, ArmedTicks;
            public bool Observe = true;       // the first fire (1 sim-minute after EA's push) only looks
            public bool WouldCounted, FixedCounted;
            public InteractionInstance Seen;  // the last work interaction seen queued, to tell a player's cancel
            public WprAct Did;                // what the last fire did (read by the check)
        }

        static void ApplyWorkPushRetry()
        {
            if (!ShortcutOn("workpushretry")) return;
            if (!WprBind()) { AppliedLog().Add("workpushretry: not found: Occupation.RegularWorkDayGoToWorkHandle / Career.WorkInteractionDefinition"); return; }
            ApplyPlayerClick();
            Patch(typeof(Occupation), "CreateGoToWorkHandle", Type.EmptyTypes, typeof(WprHook), "CreateHook", "CreateOrig");
        }

        // The career's own override, bound at each call. gotoworkstale swaps Career's body, and MethodInfo.Invoke on a swapped method
        // throws "Unable to invoke an invalid target" (tools/selftest/swapinvoke).
        static void WprPush(Career c)
        {
            ((WprPushFn)Bind(typeof(WprPushFn), c, BodyOn(c.GetType(), sWprPush)))();
        }

        internal static bool WprBind()
        {
            if (sWprPush != null && sWprWorkDef != null) return true;
            sWprPush = typeof(Occupation).GetMethod("RegularWorkDayGoToWorkHandle", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
            sWprWorkDef = typeof(Career).GetProperty("WorkInteractionDefinition", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return sWprPush != null && sWprWorkDef != null;
        }

        // Pure (also used by the check): minutes from now to EA's push and to the end of the window, the way CreateGoToWorkHandle
        // computes the push: hours to start = (start - hour + 24) % 24, push lead = that - travel, at least 0.
        internal static void WprWindow(float hourNow, float startTime, float travelHours, float skipMinutes, out float pushMinutes, out float endMinutes)
        {
            float toStart = (startTime - hourNow + 24f) % 24f;
            float lead = toStart - travelHours;
            if (lead < 0f) lead = 0f;
            pushMinutes = lead * 60f;
            endMinutes = toStart * 60f + skipMinutes;
        }

        internal enum WprAct { Drop, End, UserCancel, Wait, Player, Would, Ask }

        // Pure (also used by the check): what one fire does. Drop = a stale watch (silent), End = the watch is over, UserCancel = the
        // player cancelled the work interaction, Wait = look again in 15 minutes, Player = wait (a player-ordered entry is queued),
        // Would = wait and count (switch off), Ask = call EA's push.
        internal static WprAct WprDecide(bool stale, bool goneOrNewCareer, bool atWork, bool pastEnd, bool dayOff, bool userCancelled,
            bool instantiated, bool workQueued, bool observe, bool playerOrder, bool allowed, bool eaConditions, bool on)
        {
            if (stale) return WprAct.Drop;
            if (goneOrNewCareer || atWork || pastEnd || dayOff) return WprAct.End;
            if (userCancelled) return WprAct.UserCancel;
            if (!instantiated || workQueued || observe) return WprAct.Wait;
            if (playerOrder) return WprAct.Player;
            if (!allowed || !eaConditions) return WprAct.Wait;
            return on ? WprAct.Ask : WprAct.Would;
        }

        // A selectable Sim's non-autonomous entry (other than the work interaction itself) counts as a player order.
        internal static bool WprPlayerOrder(Sim s, InteractionDefinition workDef)
        {
            if (s == null || s.IsNPC || s.InteractionQueue == null) return false;
            Type wt = workDef == null ? null : workDef.GetType();
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && !i.Autonomous && (wt == null || i.InteractionDefinition == null || i.InteractionDefinition.GetType() != wt)) return true;
            return false;
        }

        internal static InteractionInstance WprQueuedWork(Sim s, InteractionDefinition workDef)
        {
            if (s == null || s.InteractionQueue == null || workDef == null) return null;
            Type wt = workDef.GetType();
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && i.InteractionDefinition != null && i.InteractionDefinition.GetType() == wt) return i;
            return null;
        }

        // EA's own conditions in Career.RegularWorkDayGoToWorkHandle, and the one of the work interaction's Test that lasts for hours: a
        // guest at a party stays there. EA's push shows its "has to leave" notice before that Test, so asking again repeated it.
        static bool WprEaConditions(Sim s)
        {
            bool npc = s.IsNPC;
            return (AutonomyRestrictions.GetLevel() >= AutonomyLevel.Two || npc) && (!npc || !NpcParty.IsHostAtNpcParty(s)) && (s.IsSelectable || !Party.IsGuestAtAParty(s));
        }

        static void WprRemoveAlarm(WprWatch w)
        {
            if (w.Alarm != AlarmHandle.kInvalidHandle && w.Mgr != null && w.Mgr == AlarmManager.Global) w.Mgr.RemoveAlarm(w.Alarm);
            w.Alarm = AlarmHandle.kInvalidHandle;
        }

        // Drops the watches of another world or a past window (their alarms are gone with the old manager or already fired).
        static void WprPrune(long now)
        {
            if (sWpr.Count == 0) return;
            List<ulong> dead = null;
            foreach (KeyValuePair<ulong, WprWatch> kv in sWpr)
                if (kv.Value.Mgr != AlarmManager.Global || now > kv.Value.DeadlineTicks || kv.Value.Desc == null || kv.Value.Desc.CareerManager == null)
                    (dead ?? (dead = new List<ulong>())).Add(kv.Key);
            if (dead == null) return;
            foreach (ulong k in dead) { WprRemoveAlarm(sWpr[k]); sWpr.Remove(k); }
        }

        // World quit (UserDiag.DiagWorldQuit): every watch belongs to the world that ends.
        internal static void WprClear()
        {
            foreach (WprWatch w in sWpr.Values) WprRemoveAlarm(w);
            sWpr.Clear();
        }

        internal static int WprCount() { return sWpr.Count; }

        static void WprArm(Career c, float pushMinutes, float endMinutes)
        {
            SimDescription d = c.OwnerDescription;
            if (d == null || AlarmManager.Global == null) return;
            float first = pushMinutes + 1f;
            if (first >= endMinutes) return;
            long now = SimClock.CurrentTicks;
            WprPrune(now);
            WprWatch old;
            if (sWpr.TryGetValue(d.SimDescriptionId, out old)) WprRemoveAlarm(old);
            WprWatch w = new WprWatch();
            w.Career = c; w.Desc = d; w.Mgr = AlarmManager.Global;
            w.ArmedTicks = now;
            w.DeadlineTicks = now + SimClock.ConvertToTicks(endMinutes, TimeUnit.Minutes);
            sWpr[d.SimDescriptionId] = w;
            w.Alarm = w.Mgr.AddAlarm(first, TimeUnit.Minutes, delegate { WprFire(w); }, "Ts3Fixes.WorkPushRetry", AlarmType.NeverPersisted, d);
            PatchCounters()[kWprArmed]++;
        }

        static void WprFire(WprWatch w)
        {
            int[] c = PatchCounters();
            w.Alarm = AlarmHandle.kInvalidHandle;
            try
            {
                WprWatch cur;
                bool stale = !sWpr.TryGetValue(w.Desc == null ? 0UL : w.Desc.SimDescriptionId, out cur) || cur != w || w.Mgr != AlarmManager.Global;
                SimDescription d = w.Desc;
                bool gone = d == null || d.CareerManager == null || d.CareerManager.Occupation != w.Career || w.Career.CurLevel == null || w.Career.CareerLoc == null;
                Sim s = gone ? null : d.CreatedSim;
                bool inst = s != null && !s.HasBeenDestroyed && s.InteractionQueue != null;
                InteractionDefinition def = gone ? null : sWprWorkDef.GetValue(w.Career, null) as InteractionDefinition;
                InteractionInstance queued = inst ? WprQueuedWork(s, def) : null;
                // by his click, not by the exit reason: EA's own CancelAllInteractions leaves UserCanceled too (PlayerClick.cs)
                bool userCancelled = queued == null && d != null && def != null && (PlcByPlayer(w.Seen) || PlcByPlayer(d.SimDescriptionId, def.GetType(), w.ArmedTicks));
                WprAct act = WprDecide(stale, gone || def == null, !gone && w.Career.IsAtWork, SimClock.CurrentTicks >= w.DeadlineTicks,
                    !gone && w.Career.IsDayOff, userCancelled, inst, queued != null, w.Observe, inst && WprPlayerOrder(s, def),
                    !gone && (w.Career.IsAllowedToWork() || w.Career.ShouldBeAtWork()), inst && WprEaConditions(s), ShortcutOn("workpushretry"));
                w.Observe = false;
                w.Did = act;
                if (queued != null) w.Seen = queued;
                switch (act)
                {
                    case WprAct.Drop: return;
                    case WprAct.End: c[kWprEnded]++; sWpr.Remove(d.SimDescriptionId); return;
                    case WprAct.UserCancel: c[kWprUserCancel]++; sWpr.Remove(d.SimDescriptionId); return;
                    case WprAct.Player: c[kWprPlayer]++; break;
                    case WprAct.Would: if (!w.WouldCounted) { w.WouldCounted = true; c[kWprWould]++; } break;
                    case WprAct.Ask:
                        c[kWprAsked]++;
                        WprPush(w.Career); // EA's own push (Career.RegularWorkDayGoToWorkHandle, gotoworkstale's guard when on)
                        queued = WprQueuedWork(s, def);
                        if (queued == null) c[kWprRefused]++;
                        else
                        {
                            w.Seen = queued;
                            if (!w.FixedCounted) { w.FixedCounted = true; c[IsPlayerSim(s) ? kWprHh : kWprNpc]++; }
                        }
                        break;
                }
                long left = w.DeadlineTicks - SimClock.CurrentTicks;
                if (left <= 0) { c[kWprEnded]++; sWpr.Remove(d.SimDescriptionId); return; }
                w.Alarm = w.Mgr.AddAlarm(kWprStepMinutes, TimeUnit.Minutes, delegate { WprFire(w); }, "Ts3Fixes.WorkPushRetry", AlarmType.NeverPersisted, d);
            }
            catch (ResetException) { throw; }
            catch (Exception)
            {
                c[kWprErrors]++;
                try { if (w.Desc != null) { WprWatch cur; if (sWpr.TryGetValue(w.Desc.SimDescriptionId, out cur) && cur == w) sWpr.Remove(w.Desc.SimDescriptionId); } } catch (Exception) { }
            }
        }

        public class WprHook
        {
            public void CreateHook()
            {
                CreateOrig();
                try
                {
                    Career c = ((object)this) as Career;
                    if (c == null || c.OwnerDescription == null) return; // ActiveCareer: its own push, left alone
                    float push, end;
                    WprWindow(SimClock.CurrentTime().Hour, c.StartTime, c.AverageTimeToReachWork, Career.kSimMinutesToConsiderSkippingWork, out push, out end);
                    WprArm(c, push, end);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWprErrors]++; }
            }
            public void CreateOrig() { } // the original
        }
    }
}
