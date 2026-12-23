using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Household-move hang fixes (docs/2048). The walk of a move (MovingSituation) can end with the Sims where they stand, or
    // never end; the code is the same in simler90's core [verified, decompiled]. Each fix is a base switch (never a household,
    // selected or unknown-scope Sim) plus an `...hh` switch that widens it; moveflagkeep has no hh switch. Rules:
    // MoveHangCore.cs, tools/selftest/movehang. Nothing saved; the watchdog alarm is NeverPersisted and started at every world
    // load. Counters (block 23320-23359, read by MoveHangCheck "status" / "result [<switch>]"): [23320] movefinish would (a
    // mover the sweep would move, seen with the runtime switch off: EA leaves it where it stands), [23321] movefinish fixed
    // (teleported), [23322] placed (toddler / baby), [23323] near-skips, [23324] watchdog-arrive, [23325] watchdog-exit,
    // [23326] orphans, [23327] deleted, [23328] watchdog would (a pass with the switch off saw a move it would end; counted
    // per pass), [23329] passes; [23330] movereachguard would (a callback threw with the switch off: EA's throw kept),
    // [23331] movereachguard fixed (caught), [23332] guard-exits; [23333] moveflagkeep would (EA cleared the flag while
    // another move still walks, switch off), [23334] moveflagkeep fixed (flag kept); [23335] automovelotpick acted for a
    // household Sim's move (automovelotpickhh, MoveFix.cs); errors per fix: [23336] movefinish, [23337] movereachguard,
    // [23338] moveflagkeep. The detection that feeds the
    // would slots is read-only and runs the same way on and off.
    //
    // 1. movefinish: MovingSituation.CleanUp ends the move wherever the movers stand (a reset, cancel or failed route of the
    //    leader runs the arrival callback with nobody arrived; the followers stop where they are). Before EA's body every
    //    mover farther than kMoveFinishNearMeters (15) from the move's lot gets EA's GoHereWith timeout teleport to the lot's
    //    mailbox, unless EA is fading it out. A watchdog alarm (every 30 sim-minutes, first pass one sim-minute after a world
    //    load) ends a move alive past kMoveFinishMinutes (240, never below EA's 180-minute horse walk timeout + 60) with its
    //    state's own EA arrival (ReachedLot / ReachedOffscreen, else EA's Exit()), and finishes a move whose Exit stopped in a child's
    //    CleanUp (exited, never cleaned up: roles, autonomy, socials and the moving mark stay on the Sims) with the root
    //    CleanUp body. OnParticipantDeleted restores the three fields of a deleted mover (EA removes the role only).
    // 2. movereachguard: an exception in an arrival or wave callback (four ReachedLot, ReachedOffscreen, WaveFinished) leaves
    //    the move alive with no interaction left to end it. It is logged like moveapplyguard (docs/2022) and EA's Exit() ends
    //    the move.
    // 3. moveflagkeep: CleanUp sets MovingSituation.sbMovingInProgress false while the marriage move's second situation
    //    still walks. It stays set while another live MovingSituation exists.
    public static partial class Fixes
    {
        const BindingFlags kMvhNested = BindingFlags.Public | BindingFlags.NonPublic;
        const float kMvhPassMinutes = 30f;  // watchdog pass, sim-minutes
        const int kMvhMaxLines = 24;        // log lines per caught exception (moveapplyguard's)
        static readonly Type sMvhToNpcLot = typeof(MovingSituation).GetNestedType("ActiveSimsMovingToNPCLot", kMvhNested);
        static readonly Type sMvhSomeToActive = typeof(MovingSituation).GetNestedType("SomeActiveSimsMovingToActiveLot", kMvhNested);
        static readonly Type sMvhAllToActive = typeof(MovingSituation).GetNestedType("AllActiveSimsMovingToActiveLot", kMvhNested);
        static readonly Type sMvhNpcsToActive = typeof(MovingSituation).GetNestedType("NPCsMovingToActiveLot", kMvhNested);
        // each leaf's own arrival, run by the watchdog (MvhWatchEnd); the hooks below are swapped into them
        static readonly Type[] kMvhCb = { typeof(Sim), typeof(float) };
        const BindingFlags kMvhInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly MethodInfo sMvhNpcLotArrive = sMvhToNpcLot == null ? null : sMvhToNpcLot.GetMethod("ReachedLot", kMvhInst, null, kMvhCb, null);
        static readonly MethodInfo sMvhOffscreenArrive = sMvhToNpcLot == null ? null : sMvhToNpcLot.GetMethod("ReachedOffscreen", kMvhInst, null, kMvhCb, null);
        static readonly MethodInfo sMvhSomeArrive = sMvhSomeToActive == null ? null : sMvhSomeToActive.GetMethod("ReachedLot", kMvhInst, null, kMvhCb, null);
        static readonly MethodInfo sMvhAllArrive = sMvhAllToActive == null ? null : sMvhAllToActive.GetMethod("ReachedLot", kMvhInst, null, kMvhCb, null);
        static readonly MethodInfo sMvhNpcsArrive = sMvhNpcsToActive == null ? null : sMvhNpcsToActive.GetMethod("ReachedLot", kMvhInst, null, kMvhCb, null);
        // EA's fade-outs pending on a Sim: AlarmManager's owner index and timers, Timer.CallBack (read only)
        static readonly FieldInfo sMvhAlarmIndex = typeof(AlarmManager).GetField("mGameObjectIndex", kMvhInst);
        static readonly FieldInfo sMvhAlarmTimers = typeof(AlarmManager).GetField("mTimers", kMvhInst);
        static readonly Type sMvhTimer = typeof(AlarmManager).GetNestedType("Timer", kMvhNested);
        static readonly FieldInfo sMvhTimerCb = sMvhTimer == null ? null : sMvhTimer.GetField("CallBack", kMvhInst);
        // this session only: when the watchdog first saw each move, and the exited ones its last pass saw
        static readonly Dictionary<MovingSituation, long> sMvhSeen = new Dictionary<MovingSituation, long>();
        static readonly List<MovingSituation> sMvhExitSeen = new List<MovingSituation>();
        static AlarmHandle sMvhAlarm = AlarmHandle.kInvalidHandle;
        static int sMvhLogFrom = -1, sMvhLogTo = -1;  // ApplyMoveHang's Patch lines in the applied log
        const int kMvhFinishWould = 23320, kMvhSwept = 23321, kMvhPlaced = 23322, kMvhNear = 23323, kMvhArrived = 23324, kMvhExited = 23325,
            kMvhOrphans = 23326, kMvhDeleted = 23327, kMvhWatchWould = 23328, kMvhPasses = 23329, kMvhGuardWould = 23330, kMvhCaught = 23331,
            kMvhGuardExits = 23332, kMvhFlagWould = 23333, kMvhFlagKept = 23334, kMvhFinishErrors = 23336,
            kMvhGuardErrors = 23337, kMvhFlagErrors = 23338;
        internal const int kMvhLotPickHh = 23335;  // automovelotpick acted for a household Sim's move (MoveFix.cs MvfPickLot)
        static string sMvhLast = "";

        static string MvhMissing()
        {
            return (sMvhToNpcLot == null ? " MovingSituation+ActiveSimsMovingToNPCLot" : "") + (sMvhSomeToActive == null ? " MovingSituation+SomeActiveSimsMovingToActiveLot" : "")
                + (sMvhAllToActive == null ? " MovingSituation+AllActiveSimsMovingToActiveLot" : "") + (sMvhNpcsToActive == null ? " MovingSituation+NPCsMovingToActiveLot" : "")
                + (sMvFlag == null ? " MovingSituation.sbMovingInProgress" : "");
        }

        static void ApplyMoveHang()
        {
            string missing = MvhMissing();
            if (missing.Length > 0) AppliedLog().Add("movefinish, movereachguard, moveflagkeep: not found:" + missing);
            Type[] cb = { typeof(Sim), typeof(float) };
            sMvhLogFrom = AppliedLog().Count;
            Patch(typeof(MovingSituation), "CleanUp", Type.EmptyTypes, typeof(MvhSitHook), "CleanHook", "CleanOrig");
            Patch(typeof(MovingSituation), "OnParticipantDeleted", new Type[] { typeof(Sim) }, typeof(MvhSitHook), "DeletedHook", "DeletedOrig");
            Patch(sMvhToNpcLot, "WaveFinished", cb, typeof(MvhReachHook), "WaveHook", "WaveOrig");
            Patch(sMvhToNpcLot, "ReachedLot", cb, typeof(MvhReachHook), "NpcLotHook", "NpcLotOrig");
            Patch(sMvhToNpcLot, "ReachedOffscreen", cb, typeof(MvhReachHook), "OffscreenHook", "OffscreenOrig");
            Patch(sMvhSomeToActive, "ReachedLot", cb, typeof(MvhReachHook), "SomeHook", "SomeOrig");
            Patch(sMvhAllToActive, "ReachedLot", cb, typeof(MvhReachHook), "AllHook", "AllOrig");
            Patch(sMvhNpcsToActive, "ReachedLot", cb, typeof(MvhReachHook), "NpcsHook", "NpcsOrig");
            sMvhLogTo = AppliedLog().Count;
        }

        // ---- shared ----------------------------------------------------------------------------------------------------
        // The household gate for a whole move: its hh switch when any of its Sims is a household, selected or unknown-scope Sim.
        static bool MvhApplies(MovingSituation m, List<Sim> holders, bool hhOn)
        {
            bool player = false;
            if (m.MovingSims != null) foreach (Sim s in m.MovingSims) if (IsPlayerSim(s)) { player = true; break; }
            if (!player && holders != null) foreach (Sim s in holders) if (IsPlayerSim(s)) { player = true; break; }
            return FamilyFixCore.Applies(true, hhOn, player);
        }

        static bool MvhOtherLive(MovingSituation self)
        {
            foreach (Situation s in Situation.sAllSituations)
                if (MoveHangCore.OtherLive(s is MovingSituation, s == self, s != null && s.SituationExited)) return true;
            return false;
        }

        static string MvhState(MovingSituation m)
        {
            try
            {
                Situation leaf = m.GetLeaf();
                Lot lot = m.Lot;
                return "state " + (leaf == null || leaf == m ? "none" : leaf.GetType().Name) + ", lot " + (lot != null ? lot.LotId.ToString("X") : "none")
                    + ", " + (m.MovingSims != null ? m.MovingSims.Count : 0) + " movers, MovingInProgress " + MovingSituation.MovingInProgress;
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { return "state unreadable (" + ex.GetType().Name + ")"; }
        }

        static void MvhLine(string text)
        {
            sMvhLast = text;
            ShortcutLog(text);
            DiagLine(text);
        }

        // The catch of the MvhSitHook bodies (kept as released, hookbodies): movefinish's errors; moveflagkeep and movereachguard
        // count their own errors before an exception gets there.
        static void MvhError(Exception e) { MvhError(kMvhFinishErrors, e); }

        // An error of one fix, counted in that fix's errors slot (kMvhFinishErrors / kMvhGuardErrors / kMvhFlagErrors).
        static void MvhError(int slot, Exception e)
        {
            if (++PatchCounters()[slot] <= 3)
                DiagLine((slot == kMvhGuardErrors ? "movereachguard" : slot == kMvhFlagErrors ? "moveflagkeep" : "movefinish") + ": error: " + e.GetType().Name + ": " + e.Message);
        }

        // ---- 1. movefinish ---------------------------------------------------------------------------------------------
        // Arrival sweep, before EA's CleanUp: EA's GoHereWith timeout handling (HandleGoHereFailure -> GoHereFailureHelper:
        // CreateTeleportInteractionInstance to the lot's mailbox, AddNext) for each mover off the lot.
        static void MvhSweep(MovingSituation m)
        {
            Lot lot = m.Lot;
            if (lot == null || m.MovingSims == null) return;  // the detection below is read-only and runs with the switch off too
            bool on = ShortcutOn("movefinish"), hh = ShortcutOn("movefinishhh"), haveDest = false;
            float near = MoveHangCore.NearLimit(Instantiator.kMoveFinishNearMeters);
            Vector3 dest = Vector3.Invalid;
            foreach (Sim s in new List<Sim>(m.MovingSims))
            {
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || s.SimDescription == null) continue;
                if (!MoveHangCore.Teleport(true, s.LotCurrent == lot, s.RabbitHoleCurrent != null || s.SimInRabbitHolePosture, s.IsDying(),
                    s.InteractionQueue.HasInteractionOfType(typeof(Terrain.TeleportMeHere)), MvhFading(s))) continue;
                if (on && !FamilyFixCore.Applies(true, hh, IsPlayerSim(s))) continue;
                if (MoveHangCore.NearLot(lot.GetDistanceToLotBoundary(s.Position), near)) { if (on) PatchCounters()[kMvhNear]++; continue; }  // EA's own lot distance
                if (!on) { PatchCounters()[kMvhFinishWould]++; continue; }  // runtime switch off: EA leaves the mover where it stands
                if (s.SimDescription.ToddlerOrBelow && !(s.Posture is Sim.StandingPosture))
                {
                    GoHereWithSituation.PlaceSimInSafeLocation(s, 0f);  // EA's own case for a carried toddler or baby (HandleGoHereFailure)
                    PatchCounters()[kMvhPlaced]++;
                    continue;
                }
                if (!haveDest)
                {
                    Mailbox mb = Mailbox.GetMailboxOnLot(lot);  // EA's destination, CreateGoToLotWithFollowersInstance (:484)
                    dest = mb != null ? mb.Position : lot.Position;
                    haveDest = true;
                }
                InteractionInstance tp = GoHereWithSituation.CreateTeleportInteractionInstance(s, dest, new InteractionPriority(InteractionPriorityLevel.High));
                if (s.InteractionQueue.AddNext(tp)) PatchCounters()[kMvhSwept]++;
            }
        }

        // Is EA fading the Sim out with a destroy, or with a GoHereWith failure's teleport or safe spot still to come? A
        // Global alarm the Sim owns with one of those callbacks (GameObject.FadeOut :3090-3108). Read only.
        static bool MvhFading(Sim s)
        {
            AlarmManager am = AlarmManager.Global;
            if (am == null || sMvhAlarmIndex == null || sMvhAlarmTimers == null || sMvhTimerCb == null) return false;
            System.Collections.IDictionary index = sMvhAlarmIndex.GetValue(am) as System.Collections.IDictionary;
            System.Collections.IDictionary timers = sMvhAlarmTimers.GetValue(am) as System.Collections.IDictionary;
            if (index == null || timers == null || !index.Contains(s)) return false;
            System.Collections.IEnumerable handles = index[s] as System.Collections.IEnumerable;
            if (handles == null) return false;
            foreach (object h in handles)
            {
                System.Collections.IEnumerable list = timers.Contains(h) ? timers[h] as System.Collections.IEnumerable : null;
                if (list == null) continue;
                foreach (object t in list)
                {
                    Delegate cb = t == null ? null : sMvhTimerCb.GetValue(t) as Delegate;
                    if (cb != null && MoveHangCore.FadeCallback(cb.Method.Name, cb.Method.DeclaringType != null ? cb.Method.DeclaringType.Name : "")) return true;
                }
            }
            return false;
        }

        // The watchdog's end of a live move: the leaf's own arrival with EA's leader (CreateGoToLotWithFollowersInstance
        // :436-453), as the walk's failure runs it (IQ :1197-1203); its hook guards it when movereachguard acts. A throw that
        // reaches here is logged as movereachguard logs one and EA's Exit() ends the move.
        static void MvhWatchEnd(MovingSituation m, float alive)
        {
            string state = MvhState(m);
            Situation leaf = m.GetLeaf();
            Type lt = leaf == null ? null : leaf.GetType();
            Sim leader = null;
            if (m.MovingSims != null)
            {
                if (Sim.ActiveActor != null && m.MovingSims.Contains(Sim.ActiveActor) && Sim.ActiveActor.SimDescription.YoungAdultOrAbove) leader = Sim.ActiveActor;
                foreach (Sim s in m.MovingSims) if (leader == null && s != null && s.SimDescription != null && s.IsHuman && s.SimDescription.TeenOrAbove) leader = s;
                foreach (Sim s in m.MovingSims) if (leader == null && s != null) leader = s;
            }
            if (leader != null && (leader.HasBeenDestroyed || leader.Household == null)) leader = null;
            int how = MoveHangCore.WatchEnd(lt != null && (lt == sMvhToNpcLot || lt == sMvhSomeToActive || lt == sMvhAllToActive || lt == sMvhNpcsToActive),
                lt == sMvhToNpcLot, m.Lot != null, leader != null);
            MethodInfo arrive = how == 2 ? sMvhOffscreenArrive : how == 0 ? null : lt == sMvhToNpcLot ? sMvhNpcLotArrive
                : lt == sMvhSomeToActive ? sMvhSomeArrive : lt == sMvhAllToActive ? sMvhAllArrive : sMvhNpcsArrive;
            if (arrive != null)
            {
                int caught = PatchCounters()[kMvhCaught];
                try { arrive.Invoke(leaf, new object[] { leader, 0f }); }
                catch (TargetInvocationException e)
                {
                    if (e.InnerException is ResetException) throw e.InnerException;
                    MvhCaught(m, lt.Name + "." + arrive.Name + " (watchdog)", "EA's Exit() ends the move", e.InnerException ?? e);
                }
                if (m.SituationExited)  // a throw after EA's Exit, or one the guard caught (it ran EA's Exit): a watchdog-exit
                {
                    bool clean = PatchCounters()[kMvhCaught] == caught;
                    PatchCounters()[clean ? kMvhArrived : kMvhExited]++;
                    MvhLine("movefinish: " + state + ": alive " + (int)alive + " sim-minutes since first seen, ended with EA's "
                        + (clean ? arrive.Name : "Exit after " + arrive.Name + " threw"));
                    return;
                }
            }
            m.Exit();  // EA's own end; the CleanUp hook teleports the movers off the lot first
            PatchCounters()[kMvhExited]++;
            MvhLine("movefinish: " + state + ": alive " + (int)alive + " sim-minutes since first seen, ended with EA's Exit");
        }

        // A deleted mover: EA's OnParticipantDeleted (:363-374) removes the role only; the CleanUp fields come back here.
        static void MvhDeleted(MovingSituation m, Sim p)
        {
            if (p == null || m.MovingSims == null || !m.MovingSims.Contains(p) || !ShortcutOn("movefinish")) return;
            SimDescription d = p.SimDescription;
            if (!FamilyFixCore.Applies(true, ShortcutOn("movefinishhh"), IsPlayerDesc(d))) return;
            if (p.Autonomy != null) p.Autonomy.DecrementAutonomyDisabled();
            if (d != null) d.ShowSocialsOnSim = true;  // saved on the description: EA clears it only in ClearSpecialFlags
            p.MovingToOtherLot = false;
            PatchCounters()[kMvhDeleted]++;
        }

        // The root CleanUp body (:378-385) for a move whose Exit stopped in a child's CleanUp, for each Sim that still holds
        // the role; then Exit's last step (Dispose: out of Situation.sAllSituations) and the moveflagkeep rule.
        static void MvhFinishOrphan(MovingSituation m, List<Sim> holders)
        {
            string state = MvhState(m);
            MvhSweep(m);
            List<Sim> sims = holders == null ? new List<Sim>() : new List<Sim>(holders);
            if (m.MovingSims != null) foreach (Sim s in m.MovingSims) if (s != null && !sims.Contains(s)) sims.Add(s);
            int n = 0;
            foreach (Sim s in sims)
            {
                if (s == null || s.Autonomy == null || s.Autonomy.SituationComponent == null || !s.Autonomy.SituationComponent.Situations.Contains(m)) continue;
                s.RemoveRole(m);
                s.Autonomy.DecrementAutonomyDisabled();
                if (s.SimDescription != null) s.SimDescription.ShowSocialsOnSim = true;
                s.MovingToOtherLot = false;
                n++;
            }
            m.Dispose();
            if (sMvFlag != null) sMvFlag.SetValue(null, ShortcutOn("moveflagkeep") && MvhOtherLive(m));
            PatchCounters()[kMvhOrphans]++;
            MvhLine("movefinish: " + state + ": exited, never cleaned up; the root CleanUp body for " + n + " Sims");
        }

        // Watchdog pass: every move, listed or held only by a Sim's role list (a load drops an exited one from the list).
        static void MvhPass()
        {
            if (!GameStates.IsLiveState) return;  // with the switch off the pass only looks (watchdog would)
            bool on = ShortcutOn("movefinish");
            if (on) PatchCounters()[kMvhPasses]++;
            long now = SimClock.CurrentTicks;
            float limit = MoveHangCore.Limit(Instantiator.kMoveFinishMinutes);
            Dictionary<MovingSituation, List<Sim>> found = new Dictionary<MovingSituation, List<Sim>>();
            foreach (Situation s in Situation.sAllSituations)
            {
                MovingSituation m = s as MovingSituation;
                if (m != null && !found.ContainsKey(m)) found[m] = new List<Sim>();
            }
            foreach (Sim sim in LotManager.Actors)
            {
                if (sim == null || sim.Autonomy == null || sim.Autonomy.SituationComponent == null || sim.Autonomy.SituationComponent.Situations == null) continue;
                foreach (Situation s in sim.Autonomy.SituationComponent.Situations)
                {
                    MovingSituation m = s as MovingSituation;
                    if (m == null) continue;
                    List<Sim> l;
                    if (!found.TryGetValue(m, out l)) found[m] = l = new List<Sim>();
                    l.Add(sim);
                }
            }
            List<MovingSituation> exitSeen = new List<MovingSituation>();
            foreach (KeyValuePair<MovingSituation, List<Sim>> kv in found)
            {
                MovingSituation m = kv.Key;
                long first;
                if (!sMvhSeen.TryGetValue(m, out first)) sMvhSeen[m] = first = now;
                float alive = SimClock.ConvertFromTicks(now - first, TimeUnit.Minutes);
                int act = MoveHangCore.Watch(m.SituationExited, Situation.sAllSituations.Contains(m), sMvhExitSeen.Contains(m), alive, limit);
                if (m.SituationExited) exitSeen.Add(m);
                if (act == 0) continue;
                if (!on) { PatchCounters()[kMvhWatchWould]++; continue; }  // runtime switch off: EA leaves the move as it is
                if (!MvhApplies(m, kv.Value, ShortcutOn("movefinishhh"))) continue;
                try
                {
                    if (act == 2) MvhFinishOrphan(m, kv.Value);
                    else MvhWatchEnd(m, alive);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhError(kMvhFinishErrors, e); }  // an Exit that threw leaves it exited and listed: finished two passes later
            }
            foreach (MovingSituation m in new List<MovingSituation>(sMvhSeen.Keys)) if (!found.ContainsKey(m)) sMvhSeen.Remove(m);
            sMvhExitSeen.Clear();
            sMvhExitSeen.AddRange(exitSeen);
        }

        // Every world load (from UfTpCleanupWorldLoad, sim thread). NeverPersisted: nothing of ours goes into the save.
        static void MoveHangWorldLoad()
        {
            sMvhSeen.Clear();
            sMvhExitSeen.Clear();
            if (AlarmManager.Global == null) return;
            if (sMvhAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sMvhAlarm);
            sMvhAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate { try { MvhPass(); } catch (ResetException) { throw; } catch (Exception e) { MvhError(kMvhFinishErrors, e); } },
                kMvhPassMinutes, TimeUnit.Minutes, "Ts3Fixes.MoveHang", AlarmType.NeverPersisted, null);
        }

        // ---- 3. moveflagkeep (after EA's CleanUp) -------------------------------------------------------------------------
        static void MvhFlagKeep(MovingSituation m)
        {
            try
            {
                if (sMvFlag == null || MovingSituation.MovingInProgress || !MvhOtherLive(m)) return;  // read-only, runs with the switch off too
                if (!ShortcutOn("moveflagkeep")) { PatchCounters()[kMvhFlagWould]++; return; }  // runtime switch off: EA's cleared flag kept
                sMvFlag.SetValue(null, true);
                PatchCounters()[kMvhFlagKept]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MvhError(kMvhFlagErrors, e); }
        }

        // ---- 2. movereachguard -----------------------------------------------------------------------------------------
        // The move of a child state's callback when the guard acts on it, else null (EA's call, no try).
        static MovingSituation MvhGuardRoot(object child)
        {
            try
            {
                Situation s = child as Situation;
                while (s != null && s.GenericParent != null) s = s.GenericParent;
                MovingSituation m = s as MovingSituation;
                return m != null && ShortcutOn("movereachguard") && MvhApplies(m, null, ShortcutOn("movereachguardhh")) ? m : null;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMvhGuardErrors]++; return null; }
        }

        // A callback threw and the guard did not act: with the runtime switch off that is the bug seen (EA's throw goes on).
        static void MvhGuardWould(object child, Exception e)
        {
            try
            {
                if (e is ResetException || ShortcutOn("movereachguard")) return;
                Situation s = child as Situation;
                while (s != null && s.GenericParent != null) s = s.GenericParent;
                if (s is MovingSituation) PatchCounters()[kMvhGuardWould]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMvhGuardErrors]++; }
        }

        // Type, message and stack of the exception and of every inner exception (moveapplyguard's format, docs/2022).
        internal static string MvhText(Exception e)
        {
            StringBuilder b = new StringBuilder();
            for (int depth = 0; e != null && depth < 8; e = e.InnerException, depth++)
                b.Append(depth == 0 ? "" : " ; INNER: ").Append(e.GetType().FullName).Append(": ").Append(e.Message).Append(" ; ").Append(e.StackTrace);
            return b.ToString().Replace("\r", "").Replace("\n", " | ");
        }

        // Logged as moveapplyguard does: a head line, the exception in 470-character pieces, EA's own script error file.
        static void MvhCaught(MovingSituation m, string where, string outcome, Exception e)
        {
            try
            {
                int n0 = ++PatchCounters()[kMvhCaught];
                string head = "movereachguard: MovingSituation " + where + " threw (" + n0 + " this session); " + outcome + ". " + MvhState(m);
                sMvhLast = head + " ; " + e.GetType().FullName + ": " + e.Message;
                ShortcutLog(head);
                DiagLine(head);
                int n = 0;
                foreach (string piece in CloudedCore.DiagPieces("movereachguard: " + MvhText(e), CloudedCore.kDiagMax))
                {
                    if (n++ >= kMvhMaxLines) break;
                    ShortcutLog(piece);
                    DiagLine(piece);
                }
                try { new ScriptError(null, e, 0).WriteMiniScriptError(); } catch (Exception) { }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMvhGuardErrors]++; }
        }

        static void MvhGuardEnd(MovingSituation m, bool returned)
        {
            if (!MoveHangCore.GuardExit(returned, m.SituationExited)) return;
            try { m.Exit(); PatchCounters()[kMvhGuardExits]++; }
            catch (ResetException) { throw; }
            catch (Exception e) { MvhCaught(m, "Exit after the guard", "the move stays exited, not cleaned up; the movefinish watchdog finishes it when that switch is on", e); }
        }

        const string kMvhExits = "EA's Exit() ends the move";

        // ---- hooks -----------------------------------------------------------------------------------------------------
        // Instance hooks of MovingSituation; `this` is the MovingSituation.
        public class MvhSitHook
        {
            public void CleanHook()
            {
                MovingSituation m = (MovingSituation)(object)this;
                try { MvhSweep(m); } catch (ResetException) { throw; } catch (Exception e) { MvhError(e); }
                CleanOrig();
                try { MvhFlagKeep(m); } catch (ResetException) { throw; } catch (Exception e) { MvhError(e); }
            }
            public void CleanOrig() { } // receives MovingSituation.CleanUp's original header

            public void DeletedHook(Sim participant)
            {
                try { MvhDeleted((MovingSituation)(object)this, participant); } catch (ResetException) { throw; } catch (Exception e) { MvhError(e); }
                DeletedOrig(participant);
            }
            public void DeletedOrig(Sim participant) { } // receives MovingSituation.OnParticipantDeleted's original header
        }

        // The callbacks of MovingSituation's private child states; `this` is the child state. A callback that does not
        // return (an exception, logged, or a reset, rethrown) is followed by EA's Exit().
        public class MvhReachHook
        {
            public void WaveHook(Sim s, float x)
            {
                MovingSituation m = MvhGuardRoot(this);
                if (m == null) { try { WaveOrig(s, x); } catch (Exception e) { MvhGuardWould(this, e); throw; } return; }
                bool returned = false;
                try { WaveOrig(s, x); returned = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhCaught(m, "ActiveSimsMovingToNPCLot.WaveFinished", kMvhExits, e); }
                finally { MvhGuardEnd(m, returned); }
            }
            public void WaveOrig(Sim s, float x) { } // receives MovingSituation+ActiveSimsMovingToNPCLot.WaveFinished's original header

            public void NpcLotHook(Sim s, float x)
            {
                MovingSituation m = MvhGuardRoot(this);
                if (m == null) { try { NpcLotOrig(s, x); } catch (Exception e) { MvhGuardWould(this, e); throw; } return; }
                bool returned = false;
                try { NpcLotOrig(s, x); returned = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhCaught(m, "ActiveSimsMovingToNPCLot.ReachedLot", kMvhExits, e); }
                finally { MvhGuardEnd(m, returned); }
            }
            public void NpcLotOrig(Sim s, float x) { } // receives MovingSituation+ActiveSimsMovingToNPCLot.ReachedLot's original header

            public void OffscreenHook(Sim s, float x)
            {
                MovingSituation m = MvhGuardRoot(this);
                if (m == null) { try { OffscreenOrig(s, x); } catch (Exception e) { MvhGuardWould(this, e); throw; } return; }
                bool returned = false;
                try { OffscreenOrig(s, x); returned = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhCaught(m, "ActiveSimsMovingToNPCLot.ReachedOffscreen", kMvhExits, e); }
                finally { MvhGuardEnd(m, returned); }
            }
            public void OffscreenOrig(Sim s, float x) { } // receives MovingSituation+ActiveSimsMovingToNPCLot.ReachedOffscreen's original header

            public void SomeHook(Sim s, float x)
            {
                MovingSituation m = MvhGuardRoot(this);
                if (m == null) { try { SomeOrig(s, x); } catch (Exception e) { MvhGuardWould(this, e); throw; } return; }
                bool returned = false;
                try { SomeOrig(s, x); returned = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhCaught(m, "SomeActiveSimsMovingToActiveLot.ReachedLot", kMvhExits, e); }
                finally { MvhGuardEnd(m, returned); }
            }
            public void SomeOrig(Sim s, float x) { } // receives MovingSituation+SomeActiveSimsMovingToActiveLot.ReachedLot's original header

            public void AllHook(Sim s, float x)
            {
                MovingSituation m = MvhGuardRoot(this);
                if (m == null) { try { AllOrig(s, x); } catch (Exception e) { MvhGuardWould(this, e); throw; } return; }
                bool returned = false;
                try { AllOrig(s, x); returned = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhCaught(m, "AllActiveSimsMovingToActiveLot.ReachedLot", kMvhExits, e); }
                finally { MvhGuardEnd(m, returned); }
            }
            public void AllOrig(Sim s, float x) { } // receives MovingSituation+AllActiveSimsMovingToActiveLot.ReachedLot's original header

            public void NpcsHook(Sim s, float x)
            {
                MovingSituation m = MvhGuardRoot(this);
                if (m == null) { try { NpcsOrig(s, x); } catch (Exception e) { MvhGuardWould(this, e); throw; } return; }
                bool returned = false;
                try { NpcsOrig(s, x); returned = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhCaught(m, "NPCsMovingToActiveLot.ReachedLot", kMvhExits, e); }
                finally { MvhGuardEnd(m, returned); }
            }
            public void NpcsOrig(Sim s, float x) { } // receives MovingSituation+NPCsMovingToActiveLot.ReachedLot's original header

            // The hooks as released in v0.3.6, kept unused: a Sim saved asleep in one lands here by its IL checksum (SsRemap,
            // docs/1021-old-hook-bodies.md). Frozen: their code stays as released (tools/selftest/hookbodies checks it).
            public void WaveHook_v036(Sim s, float x)
            {
                MovingSituation m = MvhGuardRoot(this);
                if (m == null) { WaveOrig(s, x); return; }
                bool returned = false;
                try { WaveOrig(s, x); returned = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhCaught(m, "ActiveSimsMovingToNPCLot.WaveFinished", kMvhExits, e); }
                finally { MvhGuardEnd(m, returned); }
            }

            public void NpcLotHook_v036(Sim s, float x)
            {
                MovingSituation m = MvhGuardRoot(this);
                if (m == null) { NpcLotOrig(s, x); return; }
                bool returned = false;
                try { NpcLotOrig(s, x); returned = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhCaught(m, "ActiveSimsMovingToNPCLot.ReachedLot", kMvhExits, e); }
                finally { MvhGuardEnd(m, returned); }
            }

            public void OffscreenHook_v036(Sim s, float x)
            {
                MovingSituation m = MvhGuardRoot(this);
                if (m == null) { OffscreenOrig(s, x); return; }
                bool returned = false;
                try { OffscreenOrig(s, x); returned = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhCaught(m, "ActiveSimsMovingToNPCLot.ReachedOffscreen", kMvhExits, e); }
                finally { MvhGuardEnd(m, returned); }
            }

            public void SomeHook_v036(Sim s, float x)
            {
                MovingSituation m = MvhGuardRoot(this);
                if (m == null) { SomeOrig(s, x); return; }
                bool returned = false;
                try { SomeOrig(s, x); returned = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhCaught(m, "SomeActiveSimsMovingToActiveLot.ReachedLot", kMvhExits, e); }
                finally { MvhGuardEnd(m, returned); }
            }

            public void AllHook_v036(Sim s, float x)
            {
                MovingSituation m = MvhGuardRoot(this);
                if (m == null) { AllOrig(s, x); return; }
                bool returned = false;
                try { AllOrig(s, x); returned = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhCaught(m, "AllActiveSimsMovingToActiveLot.ReachedLot", kMvhExits, e); }
                finally { MvhGuardEnd(m, returned); }
            }

            public void NpcsHook_v036(Sim s, float x)
            {
                MovingSituation m = MvhGuardRoot(this);
                if (m == null) { NpcsOrig(s, x); return; }
                bool returned = false;
                try { NpcsOrig(s, x); returned = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { MvhCaught(m, "NPCsMovingToActiveLot.ReachedLot", kMvhExits, e); }
                finally { MvhGuardEnd(m, returned); }
            }
        }

        // ---- check -----------------------------------------------------------------------------------------------------
        // the swaps Patch refused, with its reason ("Target.Method: reason"; "; " between them)
        static string MvhMissed()
        {
            if (sMvhLogFrom < 0 || sMvhLogTo < sMvhLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> missed = new List<string>();
            for (int i = sMvhLogFrom; i < sMvhLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) missed.Add(s);
            }
            return missed.Count == 0 ? "none" : string.Join("; ", missed.ToArray());
        }

        static string MvhSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // 'status': hooks in place (8 on a full install: the 8 Patch calls of ApplyMoveHang), the swaps refused (missed=), the
        // watchdog (alarm, limit in sim-minutes, passes, moves alive now and watched) and, per fix, how often it acted.
        // 'result [<switch>]': per fix "<switch> result (switch on|off): would <slot>=n, fixed <slot>=n, errors <slot>=n[, ...]",
        // also written to ts3native.log (the queue's logRequire reads it there).
        static readonly string[] kMvhFinishExtra = { "placed", "near", "arrived", "exited", "orphans", "deleted", "watchwould", "passes" };  // slots 23322-23329
        static readonly string[] kMvhNames = { "movefinish", "movereachguard", "moveflagkeep" };
        public static string MoveHangCheck(string op)
        {
            int[] c = PatchCounters();
            if (op == "result" || op.StartsWith("result "))
            {
                string only = op.Length > 7 ? op.Substring(7).Trim() : "", all = "";
                foreach (string sw in kMvhNames)
                {
                    if (only.Length > 0 && only != sw) continue;
                    int w = sw == "movefinish" ? kMvhFinishWould : sw == "movereachguard" ? kMvhGuardWould : kMvhFlagWould;
                    int f = sw == "movefinish" ? kMvhSwept : sw == "movereachguard" ? kMvhCaught : kMvhFlagKept;
                    int e = sw == "movefinish" ? kMvhFinishErrors : sw == "movereachguard" ? kMvhGuardErrors : kMvhFlagErrors;
                    string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + w + "=" + c[w] + ", fixed " + f + "=" + c[f]
                        + ", errors " + e + "=" + c[e];
                    if (sw == "movefinish")
                        for (int i = kMvhPlaced; i <= kMvhPasses; i++)
                            line += ", " + kMvhFinishExtra[i - kMvhPlaced] + " " + i + "=" + c[i];
                    if (sw == "movereachguard") line += ", guardexits " + kMvhGuardExits + "=" + c[kMvhGuardExits];
                    DiagLine(line);
                    all += (all.Length > 0 ? "\n" : "") + line;
                }
                return all.Length > 0 ? all : "movehang result [" + string.Join("|", kMvhNames) + "]";
            }
            if (op != "status") return "movehang <status|result [<switch>]>";
            int hooks = EpSwapCount(typeof(MvhSitHook)) + EpSwapCount(typeof(MvhReachHook));
            int moving = 0;
            foreach (Situation s in Situation.sAllSituations) if (s is MovingSituation) moving++;
            string missing = MvhMissing();
            return "movehang: status hooks=" + hooks + "/8 missed=" + MvhMissed() + " alarm=" + (sMvhAlarm != AlarmHandle.kInvalidHandle ? "on" : "off")
                + " limit=" + MoveHangCore.Limit(Instantiator.kMoveFinishMinutes) + " passes=" + c[kMvhPasses] + " moving=" + moving + " watched=" + sMvhSeen.Count
                + " teleported=" + c[kMvhSwept] + " placed=" + c[kMvhPlaced] + " near-skips=" + c[kMvhNear] + " watchdog-arrive=" + c[kMvhArrived]
                + " watchdog-exit=" + c[kMvhExited] + " orphans=" + c[kMvhOrphans] + " deleted=" + c[kMvhDeleted]
                + " caught=" + c[kMvhCaught] + " guard-exits=" + c[kMvhGuardExits] + " flag-kept=" + c[kMvhFlagKept] + " errors=" + c[kMvhFinishErrors] + "/" + c[kMvhGuardErrors] + "/" + c[kMvhFlagErrors]
                + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + MvhSw("movefinish") + MvhSw("movereachguard") + (ShortcutOn("moveflagkeep") ? "1" : "0")
                + " last=" + (sMvhLast == "" ? "(none)" : sMvhLast);
        }
    }
}
