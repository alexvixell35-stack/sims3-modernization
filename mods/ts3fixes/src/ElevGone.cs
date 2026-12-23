using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Elevator state a Sim leaves behind, and cancels the doors' line swallows (docs/996). Both default off; rules in
    // ElevGoneCore.cs.
    //
    // elevgone / elevgonehh
    //   [verified, ilspycmd RoutingComponent.OnReset, PortalAction.OnReset, PortalComponent.AcquireLaneRouteAction]
    //   A Sim's reset runs OnReset only on its current route action (mRouteActions[0]), then clears the list. The
    //   elevator's cleanup (ElevatorDoorsPortalComponent.OnPortalActionReset: the car's entry, the column's use lists, the
    //   doors' line; PortalAction.OnReset: the lane row) hangs on the portal action. A Sim reset or destroyed while
    //   another action is current keeps that state:
    //     - in the lane wait (AcquireLaneRouteAction, no OnReset of its own): its record in ElevatorDoors.Line. Every Sim
    //       that stands farther from the doors than the record's Sim then waits out the line's whole timeout (15
    //       sim-minutes) before each try for the lane;
    //     - between the lane wait and the portal action: its row in the doors' lane table. An elevator door has one
    //       lane and the row closes it for everybody;
    //     - walking inside the car between the doors' action and the ride: its entries in the use lists of the other
    //       floors' cars, which read as "car in use" on every other floor (the doors give no start slots).
    //   Fix: when a Sim asks the doors' line or the doors' lanes, state of Sims that no longer belong to this elevator
    //   (ElevGoneCore.Stale: object gone; or alive but not registered in a car of the column, no current route through
    //   the column, no elevator interaction), seen so on two looks half a sim-minute apart, is removed with the game's
    //   own calls (line record out; FreeRoutingLane; RemoveElevatorColumnFromUseList). Nobody is moved.
    //   Scope: the asking Sim. Sims the player does not control; household and selected Sims with elevgonehh (ON by
    //   default, acts only with elevgone).
    //
    // elevcancelkeep / elevcancelkeephh
    //   [verified, ilspycmd AcquireLaneRouteAction.WaitInLine] When the line answers no, WaitInLine tries the teleport
    //   skip and then calls Sim.ClearExitReasons(): every exit reason goes, not only the line's own two (object in use,
    //   timed out). A cancel (the player's X, a script's cancel, a higher-priority push) that arrived while the Sim stood
    //   in the line is lost: the interaction stays marked cancelled and runs on. crowdport and elevskip answer the line
    //   "timed out" themselves, so with them on this happens after every answer.
    //   Fix: the other reasons the Sim holds when the line answers no are put back when the game asks for the lane in
    //   the same tick (the next thing WaitInLine's caller does). The route's own interrupt rules then end the walk as
    //   after any cancel. Scope: the Sim itself; household and selected Sims with elevcancelkeephh (ON by default,
    //   acts only with elevcancelkeep).
    //
    // Counters 7360-7372. Check: the ElevSkipCheck result line ends with ElgCheck(); ElevGoneCheck / ElevCancelKeepCheck
    // result log "elevgone result (switch on|off): would 7364=n, fixed 7362=n, errors 7366=n, ..." and "elevcancelkeep
    // result (switch on|off): would 7370=n, fixed 7369=n, errors 7366=n, ..." (errors shared). Forced repros elevgone-force,
    // elevcancelkeep-force.
    public static partial class Fixes
    {
        const int kElgLooks = 7360, kElgLine = 7361, kElgLane = 7362, kElgUse = 7363, kElgWould = 7364, kElgExempt = 7365, kElgErrors = 7366,
            kElgDestroyed = 7367, kElgPending = 7368, kEckKept = 7369, kEckWould = 7370, kEckExempt = 7371, kEckDropped = 7372;
        const ExitReason kEckLine = ExitReason.ObjectInUse | ExitReason.TimedOut | ExitReason.MidRoutePushRequested;

        sealed class ElgSeen { public long First, Last; }
        static readonly Dictionary<ulong, ElgSeen> sElgSeen = new Dictionary<ulong, ElgSeen>();   // per (Sim, doors, kind): the watch on a live Sim's state
        static ulong sEckSim; static long sEckTick; static ExitReason sEckReasons;                    // the last line answer with reasons to keep
        static string sElgLast = "", sEckLast = "";

        static void ElgError(Exception e)
        {
            int[] c = PatchCounters();
            c[kElgErrors]++;
            if (c[kElgErrors] <= 3) DiagLine("elevgone: error: " + e.GetType().Name + ": " + e.Message);
        }

        static bool ElgValid(Sim o)
        {
            return o != null && !o.HasBeenDestroyed && Sims3.SimIFace.Objects.IsValid(o.ObjectId) && o.SimDescription != null;
        }

        // The Sim's current route has a path through one of these objects.
        static bool ElgRouteThrough(Sim o, ObjectGuid a, ObjectGuid b, List<IElevatorObject> column)
        {
            Route r = o.RoutingComponent == null ? null : o.RoutingComponent.GetCurrentRoute();
            if (r == null) return false;
            uint n = r.GetNumPaths();
            for (uint i = 0; i < n; i++)
            {
                ObjectGuid id = r.GetPathData(i).ObjectId;
                if (id == ObjectGuid.InvalidObjectGuid) continue;
                if (id == a || id == b) return true;
                if (column != null) foreach (IElevatorObject x in column) if (x != null && x.ObjectId == id) return true;
            }
            return false;
        }

        static bool ElgInCar(Sim o, ElevatorInterior car, List<IElevatorObject> column)
        {
            if (car != null && car.ElevatorPortal != null && car.ElevatorPortal.IsSimInElevator(o)) return true;
            if (column != null)
                foreach (IElevatorObject x in column)
                {
                    ElevatorInterior other = x as ElevatorInterior;
                    if (other != null && other.ElevatorPortal != null && other.ElevatorPortal.IsSimInElevator(o)) return true;
                }
            return false;
        }

        // ElevGoneCore.Stale for one holder; the column is read (once per look, `column` is filled then) only for a live
        // Sim that the cheap tests on this floor's doors and car did not clear.
        static bool ElgStale(Sim o, Sim asker, ElevatorDoors doors, ElevatorInterior car, ref List<IElevatorObject> column)
        {
            if (o == null) return false;
            if (object.ReferenceEquals(o, asker)) return false;
            if (!ElgValid(o)) return true;
            InteractionInstance ia = o.CurrentInteraction;
            bool elevIa = ia != null && (ia.Target is ElevatorDoors || ia.Target is ElevatorInterior);
            ObjectGuid carId = car == null ? ObjectGuid.InvalidObjectGuid : car.ObjectId;
            if (elevIa || ElgInCar(o, car, null) || ElgRouteThrough(o, doors.ObjectId, carId, null)) return false;
            if (column == null) column = ElevatorInterior.GetElevatorColumnObjects(doors, false);
            return ElevGoneCore.Stale(true, false, true, ElgInCar(o, car, column), ElgRouteThrough(o, doors.ObjectId, carId, column), false);
        }

        // Second look on a live Sim's left-over state (ElevGoneCore.Confirmed). kind: 0 line, 1 lane, 2 use list.
        static bool ElgConfirmed(Sim o, ElevatorDoors doors, int kind)
        {
            if (!ElgValid(o)) return true;
            ulong key = o.ObjectId.Value ^ (doors.ObjectId.Value * 31UL) ^ ((ulong)(kind + 1) << 60);
            float now = SimClock.ConvertFromTicks(SimClock.CurrentTicks, TimeUnit.Minutes);
            ElgSeen s;
            float first = -1f, last = -1f;
            if (sElgSeen.TryGetValue(key, out s))
            {
                first = SimClock.ConvertFromTicks(s.First, TimeUnit.Minutes);
                last = SimClock.ConvertFromTicks(s.Last, TimeUnit.Minutes);
            }
            if (ElevGoneCore.Restart(first, last, now))
            {
                if (sElgSeen.Count > 128) sElgSeen.Clear();  // bounded; a cleared watch only costs one more look
                s = new ElgSeen(); s.First = SimClock.CurrentTicks; s.Last = s.First;
                sElgSeen[key] = s;
                return false;
            }
            s.Last = SimClock.CurrentTicks;
            if (!ElevGoneCore.Confirmed(true, first, last, now)) return false;
            sElgSeen.Remove(key);
            return true;
        }

        static string ElgName(Sim o) { return ElgValid(o) ? o.FullName : "(gone)"; }

        // What the look found and whether it may act: kFree, or the count for the other verdicts (one per look).
        static bool ElgAct(Sim asker, int confirmed, int pending)
        {
            int[] c = PatchCounters();
            int d = ElevGoneCore.Decide(confirmed, pending, ShortcutOn("elevgone"), ShlScope(asker, ShortcutOn("elevgonehh")));
            if (d == ElevGoneCore.kKeep) return false;
            if (d == ElevGoneCore.kPending) { c[kElgPending]++; return false; }
            c[kElgLooks]++;
            if (d == ElevGoneCore.kWould) { c[kElgWould]++; return false; }
            if (d == ElevGoneCore.kExempt) { c[kElgExempt]++; return false; }
            return true;
        }

        static void ElgLine(Sim asker, ElevatorDoors doors, string what)
        {
            sElgLast = "elevgone: " + asker.FullName + " " + ShlWho(asker) + " at ElevatorDoors 0x" + doors.ObjectId.Value.ToString("X") + ": " + what;
            int[] c = PatchCounters();
            if (c[kElgLine] + c[kElgLane] + c[kElgUse] <= 12 || ShortcutOn("lanewaitlog") || ShortcutOn("elevtriplog")) DiagLine(sElgLast);
        }

        // Before the game looks for a lane (ShlLaneHook.FreeLaneHook, every portal): the kept exit reasons go back, and at
        // elevator doors left-over lane rows and car use-list entries are removed.
        static void ElgBeforeLaneSearch(PortalComponent pc, Sim asker)
        {
            if (asker == null || pc == null) return;
            EckRestore(asker);
            ElevatorDoors doors = pc.Owner as ElevatorDoors;
            if (doors == null || !(pc is ElevatorDoors.ElevatorDoorsPortalComponent)) return;
            int[] c = PatchCounters();
            try
            {
                ElevatorInterior car = doors.InteriorObj;
                List<IElevatorObject> column = null;
                // lane rows
                IDictionary rows = sShlLocked == null ? null : sShlLocked.GetValue(pc) as IDictionary;
                if (rows != null && rows.Count > 0)
                {
                    List<Sim> stale = null; int pending = 0;
                    foreach (DictionaryEntry e in rows)
                    {
                        Sim o = e.Key as Sim;
                        if (!ElgStale(o, asker, doors, car, ref column)) continue;
                        if (!ElgConfirmed(o, doors, 1)) { pending++; continue; }
                        (stale ?? (stale = new List<Sim>())).Add(o);
                    }
                    if (ElgAct(asker, stale == null ? 0 : stale.Count, pending))
                        foreach (Sim o in stale)
                        {
                            bool valid = ElgValid(o);
                            try
                            {
                                if (valid) pc.FreeRoutingLane(o);  // the game's own: unlock hook, row out, route-end handler off
                                else
                                {
                                    PortalComponent.LaneInfo li = (PortalComponent.LaneInfo)rows[o];
                                    try { pc.OnLaneUnlocked(o, li); } finally { rows.Remove(o); }  // the game's order; its elevator hook expects a gone Sim here
                                }
                            }
                            catch (ResetException) { throw; }
                            catch (Exception ex) { ElgError(ex); if (rows.Contains(o)) rows.Remove(o); }
                            c[kElgLane]++; if (!valid) c[kElgDestroyed]++;
                            ElgLine(asker, doors, "freed the lane row of " + ElgName(o) + (valid ? " (no route through this elevator)" : ""));
                        }
                }
                // car use list: Sims boarding or riding on other floors
                if (car != null && car.ActorsUsingMe != null && car.ActorsUsingMe.Count > 0)
                {
                    List<Sim> stale = null; int pending = 0;
                    foreach (Sim o in car.ActorsUsingMe)
                    {
                        if (!ElgStale(o, asker, doors, car, ref column)) continue;
                        if (!ElgConfirmed(o, doors, 2)) { pending++; continue; }
                        (stale ?? (stale = new List<Sim>())).Add(o);
                    }
                    if (ElgAct(asker, stale == null ? 0 : stale.Count, pending))
                        foreach (Sim o in stale)
                        {
                            bool valid = ElgValid(o);
                            try
                            {
                                if (valid) car.RemoveElevatorColumnFromUseList(o, false);  // the game's own, every object of the column
                                else
                                {
                                    if (column == null) column = ElevatorInterior.GetElevatorColumnObjects(doors, false);
                                    foreach (IElevatorObject x in column) if (x != null && x.IsActorUsingMe(o)) x.RemoveFromUseList(o);
                                    if (car.IsActorUsingMe(o)) car.RemoveFromUseList(o);
                                }
                            }
                            catch (ResetException) { throw; }
                            catch (Exception ex) { ElgError(ex); }
                            c[kElgUse]++; if (!valid) c[kElgDestroyed]++;
                            ElgLine(asker, doors, "took " + ElgName(o) + " out of the column's use lists" + (valid ? " (not riding, no route through this elevator)" : ""));
                        }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { ElgError(ex); }
        }

        // The names in the car's use list, for the lanewait line of a refusal with no lane holder ("car in use").
        static string ElgCarUsers(GameObject portal, Sim s)
        {
            try
            {
                ElevatorDoors doors = portal as ElevatorDoors;
                ElevatorInterior car = doors == null ? null : doors.InteriorObj;
                if (car == null) return "";
                string names = "";
                foreach (Sim o in car.ActorsUsingMe)
                    if (o != s && names.Length < 120) names += (names.Length > 0 ? ", " : "") + ElgName(o);
                bool riding = s != null && car.ElevatorPortal != null && car.ElevatorPortal.IsSimInElevator(s);
                return (names.Length > 0 ? " (no lane holder; car in use on other floors by: " + names + ")" : " (no lane holder, car free)") + (riding ? ", the Sim is in the car" : "");
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { ElgError(ex); return ""; }
        }

        // ---- elevcancelkeep ---------------------------------------------------------------------------------------------

        // LdsQueueHook.WaitHook: the doors' line answered no to WaitInLine's call. The reasons to keep are remembered.
        static void EckLineRefused(InteractionInstance interaction, IGameObject target, SimQueue line, SimQueue.WaitBehavior behavior)
        {
            try
            {
                ElevatorDoors doors = target as ElevatorDoors;
                Sim a = interaction == null ? null : interaction.InstanceActor;
                if (doors == null || a == null || behavior != (SimQueue.WaitBehavior.DontPlayRouteFail | SimQueue.WaitBehavior.OrderByProximity)
                    || !object.ReferenceEquals(doors.Line, line)) return;
                sEckSim = 0;
                if ((a.ExitReason & ExitReason.MidRoutePushRequested) != 0 && (a.ExitReason & ExitReason.TimedOut) == 0) return;  // the caller leaves without clearing
                int keep = ElevGoneCore.KeepReasons((int)a.ExitReason, (int)kEckLine);
                if (keep == 0) return;
                sEckSim = a.ObjectId.Value; sEckTick = SimClock.CurrentTicks; sEckReasons = (ExitReason)keep;
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { ElgError(ex); }
        }

        static void EckRestore(Sim s)
        {
            if (sEckSim == 0) return;
            int[] c = PatchCounters();
            try
            {
                bool same = s.ObjectId.Value == sEckSim;
                long since = SimClock.CurrentTicks - sEckTick;
                if (!same && since == 0) return;  // another Sim's lane search in the same tick: the answer stays on record
                ExitReason kept = sEckReasons;
                sEckSim = 0;
                if (!same || since != 0) { c[kEckDropped]++; return; }
                ExitReason missing = kept & ~s.ExitReason;
                if (missing == ExitReason.None) return;  // the game did not clear them (teleport skip, mid-route push)
                bool on = ShortcutOn("elevcancelkeep"), scope = ShlScope(s, ShortcutOn("elevcancelkeephh"));
                if (!ElevGoneCore.Restore(on, scope, (int)missing, same, since))
                {
                    if (!on) c[kEckWould]++; else c[kEckExempt]++;
                    return;
                }
                s.AddExitReason(missing);
                c[kEckKept]++;
                sEckLast = "elevcancelkeep: " + s.FullName + " " + ShlWho(s) + ", " + SwfIa(s) + ": " + missing + " kept through the elevator line";
                if (c[kEckKept] <= 12 || ShortcutOn("linewaitlog")) DiagLine(sEckLast);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { ElgError(ex); }
        }

        // ElevGoneCheck run|result (docs/996): result also writes the line to the log (queue logRequire reads ts3native.log).
        // fixed = lane rows freed (the forced repro's case); line records and use-list entries follow as their own fields.
        public static object ElevGoneCheck(string what)
        {
            int[] c = PatchCounters();
            string line = "elevgone result (switch " + (ShortcutOn("elevgone") ? "on" : "off") + "): would " + kElgWould + "=" + c[kElgWould]
                + ", fixed " + kElgLane + "=" + c[kElgLane] + ", errors " + kElgErrors + "=" + c[kElgErrors] + ", exempt " + kElgExempt + "=" + c[kElgExempt]
                + ", line records " + kElgLine + "=" + c[kElgLine] + ", use list " + kElgUse + "=" + c[kElgUse] + ", destroyed " + kElgDestroyed + "=" + c[kElgDestroyed]
                + ", first looks " + kElgPending + "=" + c[kElgPending] + "; hh " + (ShortcutOn("elevgonehh") ? "on" : "off");
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "elevgone <run|result>";
            return ElgCheck();
        }

        // ElevCancelKeepCheck run|result (docs/996); errors are elevgone's shared slot (ElgError).
        public static object ElevCancelKeepCheck(string what)
        {
            int[] c = PatchCounters();
            string line = "elevcancelkeep result (switch " + (ShortcutOn("elevcancelkeep") ? "on" : "off") + "): would " + kEckWould + "=" + c[kEckWould]
                + ", fixed " + kEckKept + "=" + c[kEckKept] + ", errors " + kElgErrors + "=" + c[kElgErrors] + ", exempt " + kEckExempt + "=" + c[kEckExempt]
                + ", dropped " + kEckDropped + "=" + c[kEckDropped] + "; hh " + (ShortcutOn("elevcancelkeephh") ? "on" : "off");
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "elevcancelkeep <run|result>";
            return ElgCheck();
        }

        static string ElgCheck()
        {
            int[] c = PatchCounters();
            return "elevgone " + (ShortcutOn("elevgone") ? "on" : "off") + (ShortcutOn("elevgonehh") ? " (+hh)" : "")
                + ": looks with left-over state " + c[kElgLooks] + ", line records out " + c[kElgLine] + ", lane rows freed " + c[kElgLane] + ", use-list entries out " + c[kElgUse]
                + " (of destroyed Sims " + c[kElgDestroyed] + "), would " + c[kElgWould] + ", exempt " + c[kElgExempt] + ", first looks " + c[kElgPending] + ", errors " + c[kElgErrors]
                + (sElgLast.Length > 0 ? "; last: " + sElgLast : "")
                + "; elevcancelkeep " + (ShortcutOn("elevcancelkeep") ? "on" : "off") + (ShortcutOn("elevcancelkeephh") ? " (+hh)" : "")
                + ": reasons kept " + c[kEckKept] + ", would " + c[kEckWould] + ", exempt " + c[kEckExempt] + ", dropped (no lane search in the tick) " + c[kEckDropped]
                + (sEckLast.Length > 0 ? "; last: " + sEckLast : "");
        }
    }
}
