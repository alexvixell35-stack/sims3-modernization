using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12713, switch "frozenwalk" (default on). A Sim's walk sleeps without an end in FollowRouteAction.PerformRoute until
    // its own action is told that it is over. While it sleeps, the action stands first in RoutingComponent.mRouteActions.
    // Seen in one run: asleep there for hours, the list empty. What emptied it is NOT shown. In the code:
    //   a) RoutingComponent.OnReset empties the list, marks the walk cancelled and takes its listener for the "stopped" event
    //      off, but leaves the sleeper alone: in a reset of the Sim the game ends his thread itself. NRaas ErrorTrap calls it
    //      alone in its clean-up a minute after a load, when a left-over reference to a destroyed object leads to the Sim's
    //      routing (DerefRoutingComponent). Then a cancel has no effect, as in that run: the walk is marked already.
    //   b) RoutingComponent.DoRoute empties the list when it begins, so a second walk of the same Sim drops the first one.
    //      But the first one's listener stays on, and the events of the second walk wake it: no stall of hours by this road.
    //   1. Such a walk (asleep, the Sim's list empty) that is marked ended already, or was put back (2.) and has not helped:
    //      when the Sim has not moved for kFrwMinutes, the walk is woken with EA's own calls, FollowRouteAction.Kill(Cancel)
    //      and OnStopEventSent, and DoRoute ends it as a cancelled walk. Nobody is moved.
    //   2. A walk that is not marked ended was only taken out of the list: it is put back, and goes on.
    //   Before a wake the action is put back too: DoRoute reads mRouteActions[0] right after the action returns, and only
    //   then tests for an empty list, which is an exception.
    //   Looked at every 10 sim-minutes from the alarm of NpcStallEnd.cs, only the walks that run at that moment.
    //   A second walk of the same Sim does not replace the note of one that still sleeps (sFrwOld). Nothing is touched while
    //   another walk stands in the list.
    //   The first look at a frozen walk writes one log line: marked ended Cancel (a) or None (not a, cause unknown), and the time since the town began.
    // Counters 123430 frozen walks seen (off) / 123431 ended (on) / 123432 errors / 123433 put back in the list (on).
    public static partial class Fixes
    {
        const int kFrw = 123430;
        const float kFrwMinutes = 1f;

        internal sealed class FrwWalk
        {
            public FollowRouteAction Act;
            public Sim Who;
            public Vector3 Pos;
            public float Since = -1f;   // sim-minute of the first look that found it frozen at Pos
            public bool Counted, PutBack, Awake, Logged;
        }

        static readonly Dictionary<ulong, FrwWalk> sFrwWalks = new Dictionary<ulong, FrwWalk>();   // per Sim: the walk that runs now
        static readonly List<FrwWalk> sFrwOld = new List<FrwWalk>();   // walks that still slept when their Sim began another one
        static float sFrwLoadAt;
        static int sFrwLines;
        static readonly FieldInfo sFrwList = typeof(RoutingComponent).GetField("mRouteActions", kInstAll);
        static readonly FieldInfo sFrwSleeper = typeof(FollowRouteAction).GetField("mSleepingThread", kInstAll);

        // The hook on FollowRouteAction.PerformRoute is StairFlow.cs' SflRouteHook.
        static void ApplyFrozenWalk()
        {
            if (sFrwList == null || sFrwSleeper == null) AppliedLog().Add("frozenwalk: RoutingComponent.mRouteActions or FollowRouteAction.mSleepingThread not found, off");
        }

        static void FrwWorldQuit() { sFrwWalks.Clear(); sFrwOld.Clear(); }

        // A walk that was under way when the town was saved did not come through the hook. One that was frozen already is in
        // no list, so it is not found here.
        static void FrwWorldLoad()
        {
            try
            {
                FrwWorldQuit();
                sFrwLoadAt = SimClock.ElapsedTime(TimeUnit.Minutes); sFrwLines = 0;
                foreach (Sim s in new List<Sim>(Sims3.Gameplay.Core.LotManager.Actors))
                {
                    if (s == null || s.HasBeenDestroyed || s.RoutingComponent == null) continue;
                    FollowRouteAction a = s.RoutingComponent.GetCurrentRouteAction() as FollowRouteAction;
                    if (a != null) FrwStart(a);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFrw + 2]++; }
        }

        // runs at the start of every walk, before it sleeps
        internal static void FrwStart(FollowRouteAction a)
        {
            try
            {
                if (sFrwList == null || sFrwSleeper == null) return;
                Sim s = a.RoutingObject as Sim;
                if (s == null) return;
                FrwWalk w;
                if (sFrwWalks.TryGetValue(s.ObjectId.Value, out w))
                {
                    if (w.Act == a) return;   // the same action again: its note stays
                    if (FrwSleeps(w.Act)) sFrwOld.Add(w);
                }
                w = new FrwWalk();
                w.Act = a; w.Who = s;
                sFrwWalks[s.ObjectId.Value] = w;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFrw + 2]++; }
        }

        static List<RouteAction> FrwListOf(Sim s)
        {
            return s == null || s.HasBeenDestroyed || s.RoutingComponent == null ? null : sFrwList.GetValue(s.RoutingComponent) as List<RouteAction>;
        }

        static bool FrwSleeps(FollowRouteAction a) { return (ObjectGuid)sFrwSleeper.GetValue(a) != ObjectGuid.InvalidObjectGuid; }

        // the walk sleeps and its Sim's list is empty
        static bool FrwLost(FrwWalk w)
        {
            List<RouteAction> list = FrwListOf(w.Who);
            return list != null && list.Count == 0 && FrwSleeps(w.Act);
        }

        static bool FrwOtherWalk(FrwWalk w)
        {
            List<RouteAction> list = FrwListOf(w.Who);
            return list != null && list.Count > 0 && list[0] != w.Act;
        }

        static void FrwWake(FrwWalk w)
        {
            List<RouteAction> list = FrwListOf(w.Who);
            if (list != null && list.Count == 0) list.Add(w.Act);
            w.Act.AddFailureExplanation(RouteAction.FailureExplanation.CancelledByScript);
            w.Act.Kill(FollowRouteAction.KillType.Cancel, StopMode.kStop_Hard);   // no effect when it is marked ended already
            w.Act.OnStopEventSent();
        }

        static void FrwPass()
        {
            if (sFrwWalks.Count == 0 && sFrwOld.Count == 0) return;
            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
            foreach (FrwWalk w in new List<FrwWalk>(sFrwOld)) if (FrwLook(w, now)) sFrwOld.Remove(w);
            foreach (KeyValuePair<ulong, FrwWalk> p in new List<KeyValuePair<ulong, FrwWalk>>(sFrwWalks)) if (FrwLook(p.Value, now)) sFrwWalks.Remove(p.Key);
        }

        // true: nothing more to look at
        static bool FrwLook(FrwWalk w, float now)
        {
            int[] c = PatchCounters();
            try
            {
                if (w.Who.HasBeenDestroyed || w.Awake && !FrwSleeps(w.Act)) return true;   // over
                w.Awake = !FrwSleeps(w.Act);   // about to sleep, or over: known at the next look
                if (w.Awake) return false;
                if (FrwOtherWalk(w)) { w.Since = -1f; return false; }   // the Sim walks with another action: not now
                bool lost = FrwLost(w);
                if (!lost && !w.PutBack) return false;
                bool on = ShortcutOn("frozenwalk");
                if (lost && !w.Logged)
                {
                    w.Logged = true;
                    if (sFrwLines++ < 20) DiagLine("frozenwalk: a walk sleeps in no list, marked ended " + w.Act.RouteKillType + ", " + (now - sFrwLoadAt).ToString("0") + " min after the town began, "
                        + (w.Who.CurrentInteraction == null ? "no order" : w.Who.CurrentInteraction.GetType().Name));
                }
                Vector3 at = w.Who.Position;
                if (w.Since < 0f || w.Since > now || (at - w.Pos).Length() > 0.05f)   // the first look, or it still moves: never ended here
                {
                    w.Since = now; w.Pos = at;
                    if (on && lost && w.Act.RouteKillType == FollowRouteAction.KillType.None) { FrwListOf(w.Who).Add(w.Act); w.PutBack = true; c[kFrw + 3]++; }
                    return false;
                }
                if (now - w.Since < kFrwMinutes) return false;
                if (!on) { if (!w.Counted) { w.Counted = true; c[kFrw]++; } return false; }
                FrwWake(w);
                c[kFrw + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFrw + 2]++; return false; }
        }
    }
}
