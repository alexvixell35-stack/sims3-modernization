using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12775, switch "petstandend" (default on). [seen in three long runs] The family dog stands for 3 to 12 hours just in
    // front of the lower end of the house steps, its walk still counts as active, and it neither sleeps nor eats.
    // [verified, decompiled] A walk sleeps without an end in FollowRouteAction.PerformRoute until the engine says "arrived" or
    // "stopped". The other waits of a route are short ones of their own (stand and wait, a lane: 20 minutes at most).
    // While the dog stood, the steps were not in use. A Sim on the way to a lane, or on the steps, holds the lane and is on the
    // use list, so what sleeps there is not the walk TO the steps but most likely the walk that begins right after them.
    // What the engine waits for is NOT known. The log line below is there to show it.
    //   Every 5 sim-minutes the animals with an active walk are looked at. One that sleeps in the same walk and has stood on the
    //   same spot for kPsdMinutes (20 to 25 with the looks in between) gets EA's cancel of that walk (FollowRouteAction.Kill(Cancel)); when the engine does not answer
    //   in kPsdAnswer minutes, the walk is woken with EA's own OnStopEventSent. The order ends as after any cancelled walk.
    //   A walk marked ended already (stopped by the game, the answer never came) is only woken, and EA goes on from there.
    //   A player's order: only such a marked walk is woken (as frozenwalk, docs/12713), else it is left to the player. A ridden horse counts as that.
    //   An order the game gave by itself is no player's order, however high its priority: EA gives a pet's reaction level High, above
    //   UserDirected, as an autonomous one (seen: 12 hours in ReactNeutralPet). So NpcStallEndCore.Ordered is not the question here.
    //   Standing again on the same spot within kPsdAgain minutes: the order itself is cancelled too.
    //   Waits of other kinds (stand and wait, a lane, a push, the steps themselves) are never ended, only logged after an hour.
    //   A walk in no list (the list is empty) is frozenwalk's. People are not touched. Nobody is moved.
    // Counters 125540 stands seen (off) / 125541 ended (on) / 125542 errors / 125543 woken, no answer from the engine / 125544 other
    // waits over an hour / 125545 player's orders left / 125546 orders cancelled (same spot again) (125547-125569 spare).
    public static partial class Fixes
    {
        const int kPsd = 125540;
        // 19.5, not 20: four looks of the alarm are 748 ticks, 19.95 minutes
        const float kPsdMinutes = 19.5f, kPsdAnswer = 2f, kPsdAgain = 180f, kPsdSpot = 0.3f, kPsdOther = 60f;

        internal sealed class PsdNote
        {
            public Sim Who;
            public FollowRouteAction Act;   // the sleeping walk, null when something else runs
            public Vector3 Pos;
            public float Since, WalkSince;  // on this spot / in this walk on this spot
            public bool Told, ToldOther, Ended;
        }
        internal sealed class PsdSpotNote { public Vector3 Pos; public float At; }

        static readonly Dictionary<ulong, PsdNote> sPsdNotes = new Dictionary<ulong, PsdNote>();
        static readonly Dictionary<ulong, PsdSpotNote> sPsdLast = new Dictionary<ulong, PsdSpotNote>();   // where the last walk of the animal was ended
        // walks to end, each has its alarm: the animal, its walk, and its order when that is to be cancelled too
        static readonly List<Sim> sPsdWho = new List<Sim>();
        static readonly List<FollowRouteAction> sPsdWalk = new List<FollowRouteAction>();
        static readonly List<InteractionInstance> sPsdHead = new List<InteractionInstance>();
        static AlarmHandle sPsdAlarm = AlarmHandle.kInvalidHandle;
        static int sPsdLines;
        static readonly FieldInfo sPsdList = typeof(RoutingComponent).GetField("mRouteActions", kInstAll);
        static readonly FieldInfo sPsdSleeper = typeof(FollowRouteAction).GetField("mSleepingThread", kInstAll);
        static readonly FieldInfo sPsdStopSent = typeof(FollowRouteAction).GetField("mStopEventSent", kInstAll);

        static void ApplyPetStand()
        {
            if (sPsdList == null || sPsdSleeper == null) AppliedLog().Add("petstandend: RoutingComponent.mRouteActions or FollowRouteAction.mSleepingThread not found, off");
        }

        // The handle is only a number: in the next town the same number is another alarm.
        internal static void PsdWorldQuit() { sPsdNotes.Clear(); sPsdLast.Clear(); sPsdWho.Clear(); sPsdWalk.Clear(); sPsdHead.Clear(); sPsdAlarm = AlarmHandle.kInvalidHandle; }

        static void PsdWorldLoad()
        {
            if (AlarmManager.Global != null && sPsdAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sPsdAlarm);   // still ours: no world quit since
            PsdWorldQuit();
            sPsdLines = 0;
            if (AlarmManager.Global == null || sPsdList == null || sPsdSleeper == null) return;
            sPsdAlarm = AlarmManager.Global.AddAlarmRepeating(5f, TimeUnit.Minutes, delegate { try { PsdPass(); } catch (Exception) { PatchCounters()[kPsd + 2]++; } },
                5f, TimeUnit.Minutes, "Ts3Fixes.PetStand", AlarmType.NeverPersisted, null);
        }

        static List<RouteAction> PsdListOf(Sim s)
        {
            return s == null || s.HasBeenDestroyed || s.RoutingComponent == null ? null : sPsdList.GetValue(s.RoutingComponent) as List<RouteAction>;
        }

        static ObjectGuid PsdThread(FollowRouteAction a) { return (ObjectGuid)sPsdSleeper.GetValue(a); }

        // the walk that runs now, when it sleeps in PerformRoute
        static FollowRouteAction PsdSleeping(Sim s)
        {
            List<RouteAction> list = PsdListOf(s);
            FollowRouteAction a = list == null || list.Count == 0 ? null : list[0] as FollowRouteAction;
            return a != null && PsdThread(a) != ObjectGuid.InvalidObjectGuid ? a : null;
        }

        static void PsdPass()
        {
            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
            Dictionary<ulong, bool> walks = new Dictionary<ulong, bool>();
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.IsHuman || s.RoutingComponent == null || !s.IsRouting
                        || s.Parent != null || s.RoutingComponent.RoutingParent != null) continue;   // on a lead, in a car, in someone's arms: another one's walk
                    walks[s.ObjectId.Value] = true;
                    PsdLook(s, now);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPsd + 2]++; }
            }
            foreach (ulong id in new List<ulong>(sPsdNotes.Keys)) if (!walks.ContainsKey(id)) sPsdNotes.Remove(id);
            foreach (ulong id in new List<ulong>(sPsdLast.Keys)) if (now - sPsdLast[id].At > kPsdAgain || sPsdLast[id].At > now) sPsdLast.Remove(id);
        }

        static void PsdLook(Sim s, float now)
        {
            int[] c = PatchCounters();
            PsdNote n;
            FollowRouteAction a = PsdSleeping(s);
            if (!sPsdNotes.TryGetValue(s.ObjectId.Value, out n) || n.Since > now || n.WalkSince > now || (s.Position - n.Pos).Length() > kPsdSpot)
            {
                n = new PsdNote();
                n.Who = s; n.Act = a; n.Pos = s.Position; n.Since = n.WalkSince = now;
                sPsdNotes[s.ObjectId.Value] = n;
                return;
            }
            if (a != n.Act) { n.Act = a; n.WalkSince = now; n.Told = false; n.Ended = false; }
            if (a == null || now - n.WalkSince < kPsdMinutes)
            {
                // walks that begin and end on the spot, or a wait that is no walk
                if (now - n.Since >= kPsdOther && !n.ToldOther) { n.ToldOther = true; c[kPsd + 4]++; PsdTell(s, n, now, "another wait, left alone"); }
                return;
            }
            if (n.Ended) return;   // PsdFinish has it
            InteractionInstance head = s.InteractionQueue == null ? null : s.InteractionQueue.GetHeadInteraction();
            bool marked = a.RouteKillType != FollowRouteAction.KillType.None, ordered = PsdOrdered(s, head), on = ShortcutOn("petstandend");
            bool left = ordered && !marked;
            if (!n.Told)
            {
                n.Told = true;
                PsdTell(s, n, now, left ? "the player's order, left alone" : on ? marked ? "woken" : "walk cancelled" : "switch off");
                if (left) c[kPsd + 5]++; else if (!on) c[kPsd]++;
            }
            if (left || !on) return;
            n.Ended = true;
            c[kPsd + 1]++;
            PsdSpotNote last;
            bool again = sPsdLast.TryGetValue(s.ObjectId.Value, out last) && (last.Pos - s.Position).Length() < 1f && now - last.At <= kPsdAgain;
            last = new PsdSpotNote(); last.Pos = s.Position; last.At = now;
            sPsdLast[s.ObjectId.Value] = last;
            if (marked) { PsdWake(s, a); return; }
            // Ending a walk and cancelling an order can sleep in EA's code, so both are done on their own, with nothing of ours on the stack.
            sPsdWho.Add(s); sPsdWalk.Add(a); sPsdHead.Add(again && !ordered ? head : null);
            AlarmManager.Global.AddAlarm(0.1f, TimeUnit.Minutes, PsdEndNext, "Ts3Fixes.PetStandEnd", AlarmType.NeverPersisted, null);
            AlarmManager.Global.AddAlarm(kPsdAnswer, TimeUnit.Minutes, delegate { PsdFinish(n); }, "Ts3Fixes.PetStandWake", AlarmType.NeverPersisted, null);
        }

        // One alarm for each entry. The walk is ended when the animal still sleeps in it, its order when a second stand on the same spot asks for that.
        static void PsdEndNext()
        {
            if (sPsdWho.Count == 0) return;
            Sim s = sPsdWho[0];
            FollowRouteAction a = sPsdWalk[0];
            InteractionInstance head = sPsdHead[0];
            sPsdWho.RemoveAt(0); sPsdWalk.RemoveAt(0); sPsdHead.RemoveAt(0);
            try
            {
                if (s.HasBeenDestroyed || PsdSleeping(s) != a) return;   // it goes on by itself
                a.AddFailureExplanation(RouteAction.FailureExplanation.CancelledByScript);
                a.Kill(FollowRouteAction.KillType.Cancel, StopMode.kStop_Hard);
                if (head == null || s.HasBeenDestroyed || s.InteractionQueue == null || s.InteractionQueue.GetHeadInteraction() != head) return;
                PatchCounters()[kPsd + 6]++;
                s.InteractionQueue.CancelInteraction(head, false);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPsd + 2]++; }
        }

        // The engine had its time to say "stopped".
        static void PsdFinish(PsdNote n)
        {
            try
            {
                if (n.Who.HasBeenDestroyed || n.Act == null || PsdThread(n.Act) == ObjectGuid.InvalidObjectGuid || n.Act.RouteKillType == FollowRouteAction.KillType.None) return;
                PatchCounters()[kPsd + 3]++;
                if (sPsdLines < 40) { sPsdLines++; DiagLine("petstandend: " + PsdName(n.Who) + ": no answer from the engine to the cancel, walk woken"); }
                PsdWake(n.Who, n.Act);
            }
            catch (Exception) { PatchCounters()[kPsd + 2]++; }
        }

        static void PsdWake(Sim s, FollowRouteAction a)
        {
            List<RouteAction> list = PsdListOf(s);
            if (list == null || list.Count > 0 && list[0] != a) return;   // another walk has begun
            if (list.Count == 0) list.Add(a);   // DoRoute reads the first entry right after the walk returns
            a.OnStopEventSent();
        }

        static bool PsdOrdered(Sim s, InteractionInstance head)
        {
            if (s.IsInBeingRiddenPosture) return true;   // the rider's walk: whose order it is, is not asked
            if (head == null) return false;
            return PsdByPlayer(head) || PsdByPlayer(head.LinkedInteractionInstance);
        }

        // EA's mark of a player's order, or a level that high without the autonomous mark. What cannot be read counts as the player's.
        static bool PsdByPlayer(InteractionInstance ii)
        {
            try { return ii != null && (ii.GetInteractionParameters().UserDirected || ii.GetPriority().Level >= InteractionPriorityLevel.UserDirected && !ii.Autonomous); }
            catch (ResetException) { throw; }
            catch (Exception) { return true; }
        }

        // What stairflow or stairchain did with the start animation of the walk after this portal, and after the one before it.
        static string PsdStartAnim(Sim s, SflUse u)
        {
            return ", start anim after it dropped " + (u.StartDropped && u.NoStart ? "marked, not asked yet" : u.StartDropped.ToString())
                + ", after the portal before it dropped " + (u.BeforeDropped && sSchExitOf.ContainsKey(s.ObjectId.Value) ? "marked, not asked yet" : u.BeforeDropped.ToString());
        }

        // Not FullName: with the names translated, the getter can sleep for one special Sim of the game.
        static string PsdName(Sim s) { return s.SimDescription.FirstNameUnlocalized + " " + s.SimDescription.LastNameUnlocalized; }

        // One line with all that can name the cause: order, walk and its marks, path, what the engine says, last steps used, who is near, the thread.
        static void PsdTell(Sim s, PsdNote n, float now, string what)
        {
            if (sPsdLines++ >= 40) return;
            StringBuilder b = new StringBuilder("petstandend: ");
            try
            {
                b.Append(PsdName(s)).Append(' ').Append(s.SimDescription.Species).Append(' ').Append(s.SimDescription.Age).Append(" at ").Append(V(s.Position)).Append(" stands ").Append((now - n.Since).ToString("0"))
                    .Append(" min, in this walk ").Append((now - n.WalkSince).ToString("0")).Append(": ").Append(what);
                InteractionInstance head = s.InteractionQueue == null ? null : s.InteractionQueue.GetHeadInteraction();
                bool ordered;
                b.Append("; order ").Append(head == null ? "none" : NseDefName(head) + " " + NseOrdered(head, out ordered)).Append(", exit ").Append(s.ExitReason).Append(", posture ").Append(s.Posture == null ? "none" : s.Posture.GetType().Name);
                PsdTellWalk(s, n, b);
                PsdTellNear(s, b);
                PsdTellStack(s, n, b);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { b.Append(" [").Append(e.GetType().Name).Append(']'); }
            DiagLine(b.ToString());
        }

        static void PsdTellWalk(Sim s, PsdNote n, StringBuilder b)
        {
            List<RouteAction> list = PsdListOf(s);
            b.Append("; actions");
            for (int i = 0; list != null && i < list.Count && i < 4; i++) b.Append(i == 0 ? " " : " > ").Append(list[i] == null ? "null" : list[i].GetType().Name);
            RouteAction before = s.RoutingComponent.GetPreviousRouteAction();
            b.Append(", before ").Append(before == null ? "none" : before.GetType().Name);
            FollowRouteAction a = list == null || list.Count == 0 ? null : list[0] as FollowRouteAction;
            if (a != null)
            {
                b.Append(", marked ").Append(a.RouteKillType).Append(", stop answered ").Append(sPsdStopSent == null ? "?" : sPsdStopSent.GetValue(a).ToString()).Append(", sleeps ").Append(PsdThread(a) != ObjectGuid.InvalidObjectGuid).Append(", style ").Append(a.mWalkStyle);
                PortalAction pa = a as PortalAction;
                if (pa != null && pa.PortalObject != null)
                {
                    PortalComponent.LaneInfo lane;
                    b.Append(", portal ").Append(pa.PortalObject.GetType().Name).Append(" lane ").Append(pa.PortalObject.PortalComponent.GetLaneInfo(s, out lane) ? lane.mLaneIndex.ToString() : "none")
                        .Append(", used by ").Append(pa.PortalObject.UseCount);
                }
                Route r = a.RouteToBeFollowed;
                if (r != null)
                {
                    uint paths = r.GetNumPaths();
                    Vector3 p = Vector3.Zero, d = Vector3.Zero;
                    b.Append(", paths ").Append(paths);
                    for (uint i = 0; i < paths && i < 3; i++) b.Append(i == 0 ? " " : " > ").Append(r.GetPathData(i).PathType).Append(' ').Append(r.GetPathLength(i).ToString("0.0")).Append(" m");
                    if (paths > 0) { r.GetPathStartDirection(0u, ref d); b.Append(", turn to its start ").Append(SflAngle(s.ForwardVector, d).ToString("0")).Append(" deg"); }
                    if (r.GetDestPoint(out p)) b.Append(", goal ").Append(V(p));
                }
            }
            Vector3 pos = Vector3.Zero, vel = Vector3.Zero;
            bool engine = Route.IsObjectRouting(s.ObjectId, ref pos, ref vel);
            b.Append("; engine walks ").Append(engine).Append(engine ? " at " + V(pos) + " speed " + vel.Length().ToString("0.00") : "");
            SflUse u;
            if (sSflUseOf.TryGetValue(s.ObjectId.Value, out u) && u != null)
                b.Append("; last portal ").Append(u.Kind).Append(u.Up ? " up" : " down").Append(u.Action == before ? " (right before)" : "").Append(", over ").Append(u.Done)
                    .Append(u.TEnd >= 0f ? ", " + (SflNow() - u.TEnd).ToString("0.0") + " min ago" : "").Append(", stop anim dropped ").Append(u.NoStop).Append(PsdStartAnim(s, u)).Append(", exit angle ").Append(u.ExitDeg.ToString("0")).Append(" deg");
            b.Append("; stairflow ").Append(ShortcutOn("stairflow") ? "on" : "off").Append(" hh ").Append(ShortcutOn("stairflowhh") ? "on" : "off");
        }

        static void PsdTellNear(Sim s, StringBuilder b)
        {
            b.Append("; near");
            int k = 0;
            foreach (Sim o in new List<Sim>(LotManager.Actors))
                if (o != null && o != s && !o.HasBeenDestroyed && (o.Position - s.Position).Length() < 2f && k++ < 4)
                    b.Append(' ').Append(PsdName(o)).Append('@').Append(V(o.Position)).Append(o.IsRouting ? " walking" : "");
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>(s.Position, 1f))
                if (g != null && !(g is Sim) && !(g is Lot) && k++ < 8) b.Append(' ').Append(g.GetType().Name).Append('@').Append(V(g.Position));
            if (k == 0) b.Append(" nobody");
        }

        // innermost first
        static void PsdTellStack(Sim s, PsdNote n, StringBuilder b)
        {
            ObjectGuid id = n.Act == null ? s.ObjectId : PsdThread(n.Act);
            ScriptCore.TaskContext c;
            b.Append("; thread ").Append(id == s.ObjectId ? "own" : "another");
            if (SaveStackMap.Refused != 0 || !SmReadHook.ContextOrig(id.Value, false, out c) || c.mFrames == null) { b.Append(", no stack"); return; }
            for (int i = c.mFrames.Length - 1, k = 0; i >= 0 && k < 10; i--, k++)
            {
                MethodBase m = null;
                try { m = MethodBase.GetMethodFromHandle(c.mFrames[i].mMethodHandle); } catch (Exception) { }
                b.Append(k == 0 ? " " : " < ").Append(m == null ? "?" : (m.DeclaringType == null ? "" : m.DeclaringType.Name + ".") + m.Name);
            }
        }
    }
}
