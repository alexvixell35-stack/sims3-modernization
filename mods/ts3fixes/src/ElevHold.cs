using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // elevhold / elevholdhh / (elevtriplog lines): a boarded car waits for riders who can still come, not for nobody
    // (docs/952, default off). Rules: ElevHoldCore.cs.
    //
    // [verified, decompiled ElevatorInterior.ElevatorPortalComponent] RegisterSim starts (or keeps) the hold alarm,
    // kMinutesToHoldElevator (5 sim-min) per rider, and as long again at a floor that called the car on its way
    // (mbElevatorRequested, set by a refused Sim at the doors and cleared only by a rider registering there or by its
    // 30 sim-min give-up alarm: a requester that gave up, replanned or was set through by elevskip still holds every car
    // passing its floor). Riders sit in OnPortalStart's loop until OnSimApproachTimeout sets the launch flag and every
    // rider sleeps. While the car is held, every other floor of the column is refused (AddElevatorColumnToUseList).
    //
    // Fix: while riders sit in a held car, every kStepMinutes the car asks who could still board here: a Sim on this
    // floor, not in the car, whose current route rides these doors in the car's direction, with its straight-line walk
    // as the ETA. Nobody, or nobody EA's hold or a short stretch could catch: once the last rider has sat kMinHoldMinutes,
    // EA's own OnSimApproachTimeout runs now (the riders launch the game's way, effects and all). A joiner EA's hold
    // would just miss: the hold alarm is moved to its ETA + kJoinMarginMinutes, at most kExtendMaxMinutes more per car,
    // so both ride together (grouping). A joiner EA's hold catches: EA's code. Nothing moves a Sim, no door or lock
    // changes; the only things touched are EA's own hold alarm and launch.
    //
    // Scope: elevhold when every rider is an NPC; elevholdhh lifts it for cars with household or selected riders.
    // Off = compare mode: one "would" per held car, counted, with the sim-minutes it would save.
    // Counters 6180-6189. Check: ElevHoldCheck. No swap of its own: the arm call is in ElevSkip.cs EskRideHook.
    public static partial class Fixes
    {
        const int kEhdLaunched = 6180, kEhdExtended = 6181, kEhdWould = 6182, kEhdExempt = 6183, kEhdSavedX10 = 6184,
            kEhdWouldSavedX10 = 6185, kEhdChecks = 6186, kEhdKept = 6187, kEhdErrors = 6188, kEhdHolds = 6189;

        sealed class EhdHold
        {
            public ElevatorInterior Car;
            public AlarmHandle Alarm = AlarmHandle.kInvalidHandle;
            public long LastSeat, Scheduled;
            public float Extended;
            public bool Would, Exempt, Kept;
        }

        static readonly Dictionary<ulong, EhdHold> sEhdHolds = new Dictionary<ulong, EhdHold>();  // per car (one per floor)
        static FieldInfo sEhdAlarmField, sEhdFlagField, sEhdRidersField;
        static MethodInfo sEhdTimeout;
        static bool sEhdReflected;
        static string sEhdLast = "", sEhdLastError = "";

        static bool EhdReflect()
        {
            if (!sEhdReflected)
            {
                sEhdReflected = true;
                Type t = typeof(ElevatorInterior.ElevatorPortalComponent);
                sEhdAlarmField = t.GetField("mAlarmHandle", kInstAll);
                sEhdFlagField = t.GetField("mbRequiredTimeElapsedBeforeLaunch", kInstAll);
                sEhdRidersField = t.GetField("mAssignedSims", kInstAll);
                sEhdTimeout = t.GetMethod("OnSimApproachTimeout", kInstAll, null, Type.EmptyTypes, null);
                if (sEhdAlarmField == null || sEhdFlagField == null || sEhdRidersField == null || sEhdTimeout == null) sEhdLastError = "elevhold: EA members not found";
            }
            return sEhdAlarmField != null && sEhdFlagField != null && sEhdRidersField != null && sEhdTimeout != null;
        }

        static void EhdError(Exception e)
        {
            PatchCounters()[kEhdErrors]++;
            sEhdLastError = "elevhold: error: " + e.GetType().Name + ": " + e.Message;
            DiagLine(sEhdLastError);
        }

        static void EhdLine(string text)
        {
            sEhdLast = "elevhold: " + text;
            if (ShortcutOn("elevtriplog") && sEskCap.Take(System.Environment.TickCount)) DiagLine(sEhdLast);
        }

        // From EskRideHook: rider s is about to sit in car portal ep. Starts this car's checks (one alarm per car).
        static void EhdArm(ElevatorInterior.ElevatorPortalComponent ep, Sim s)
        {
            try
            {
                ElevatorInterior car = ep == null ? null : ep.Owner as ElevatorInterior;
                if (car == null || s == null || !ep.IsSimInElevator(s) || !EhdReflect()) return;
                ulong id = car.ObjectId.Value;
                EhdHold h;
                if (sEhdHolds.TryGetValue(id, out h) && (!object.ReferenceEquals(h.Car, car) || OjsMinutes(h.Scheduled) > 4f * ElevHoldCore.kStepMinutes))
                {
                    EhdDrop(id, h);  // an entry of an earlier world (ids are reused) or an alarm that never fired: start over
                    h = null;
                }
                if (h == null)
                {
                    if (sEhdHolds.Count >= 128) EhdDropAll();  // cars of an unloaded world
                    h = new EhdHold(); h.Car = car; sEhdHolds[id] = h;
                    PatchCounters()[kEhdHolds]++;
                }
                h.LastSeat = SimClock.CurrentTicks;
                if (h.Alarm == AlarmHandle.kInvalidHandle) EhdSchedule(id, h);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { EhdError(e); }
        }

        static void EhdSchedule(ulong id, EhdHold h)
        {
            h.Scheduled = SimClock.CurrentTicks;
            h.Alarm = h.Car.AddAlarm(ElevHoldCore.kStepMinutes, TimeUnit.Minutes, delegate { EhdTick(id); }, "ts3fixes elevhold", AlarmType.NeverPersisted);
        }

        static void EhdDrop(ulong id, EhdHold h)
        {
            sEhdHolds.Remove(id);
            if (h.Alarm != AlarmHandle.kInvalidHandle && h.Car != null && !h.Car.HasBeenDestroyed) h.Car.RemoveAlarm(h.Alarm);
            h.Alarm = AlarmHandle.kInvalidHandle;
        }

        // world load (Instantiator): the cars of the old world are gone with their alarms
        public static void ElevHoldWorldLoad() { sEhdHolds.Clear(); }

        static void EhdDropAll()
        {
            foreach (KeyValuePair<ulong, EhdHold> kv in new List<KeyValuePair<ulong, EhdHold>>(sEhdHolds)) EhdDrop(kv.Key, kv.Value);
        }

        static void EhdTick(ulong id)
        {
            EhdHold h;
            if (!sEhdHolds.TryGetValue(id, out h)) return;
            h.Alarm = AlarmHandle.kInvalidHandle;  // a one-shot alarm: gone after it fired
            bool again = false;
            try { again = EhdCheck(h); }
            catch (ResetException) { throw; }
            catch (Exception e) { EhdError(e); }
            if (again && h.Car != null && !h.Car.HasBeenDestroyed) EhdSchedule(id, h);
            else EhdDrop(id, h);
        }

        // One check of a held car. True: check again in a step.
        static bool EhdCheck(EhdHold h)
        {
            ElevatorInterior car = h.Car;
            ElevatorInterior.ElevatorPortalComponent ep = car == null || car.HasBeenDestroyed ? null : car.ElevatorPortal;
            if (ep == null || ep.IsElevatorEmpty()) return false;  // launched on, or everyone out
            int[] c = PatchCounters();
            c[kEhdChecks]++;
            AlarmHandle eaAlarm = (AlarmHandle)sEhdAlarmField.GetValue(ep);
            bool eaDue = (bool)sEhdFlagField.GetValue(ep) || eaAlarm == AlarmHandle.kInvalidHandle;
            float eaLeft = eaDue ? 0f : car.GetTimeLeft(eaAlarm, TimeUnit.Minutes);
            int riders = 0, player = 0;
            System.Collections.IDictionary assigned = sEhdRidersField.GetValue(ep) as System.Collections.IDictionary;
            if (assigned == null) return false;
            foreach (object k in assigned.Keys)
            {
                SimDescription sd = k as SimDescription;
                riders++;
                if (sd == null || sd.CreatedSim == null || IsPlayerSim(sd.CreatedSim)) player++;  // unknown counts as household
            }
            bool inScope = ElevHoldCore.InScope(riders, player, ShortcutOn("elevholdhh"));
            float joinEta = EhdJoiner(car, ep);
            float extendTo;
            int d = ElevHoldCore.Decide(ShortcutOn("elevhold"), inScope, ep.IsElevatorReadyForLaunch(), eaDue, OjsMinutes(h.LastSeat), joinEta, eaLeft, h.Extended, out extendTo);
            string where = "level " + EskLevel(car) + ", " + riders + " rider" + (riders == 1 ? "" : "s") + (player > 0 ? " (household)" : "") + ", EA's hold left " + eaLeft.ToString("0.0") + " sim-min";
            switch (d)
            {
                case ElevHoldCore.kNone: return false;
                case ElevHoldCore.kKeep:
                    if (joinEta < ElevHoldCore.kInfinite && !h.Kept) { h.Kept = true; c[kEhdKept]++; }
                    return true;
                case ElevHoldCore.kLaunch:
                    sEhdTimeout.Invoke(ep, null);  // EA's own end of the hold: launch flag, alarm removed
                    c[kEhdLaunched]++;
                    c[kEhdSavedX10] += (int)(eaLeft * 10f + 0.5f);
                    EhdLine("car launched now, " + where + (joinEta < ElevHoldCore.kInfinite ? ", joiner too far (" + joinEta.ToString("0.0") + " sim-min)" : ", nobody to wait for"));
                    return false;
                case ElevHoldCore.kExtend:
                    car.SetNewAlarmTime(eaAlarm, extendTo, TimeUnit.Minutes);
                    h.Extended += extendTo - eaLeft;
                    c[kEhdExtended]++;
                    EhdLine("hold stretched to " + extendTo.ToString("0.0") + " sim-min for a joiner " + joinEta.ToString("0.0") + " sim-min away, " + where);
                    return true;
                case ElevHoldCore.kWould:
                    if (!h.Would)
                    {
                        h.Would = true; c[kEhdWould]++;
                        if (extendTo <= 0f) c[kEhdWouldSavedX10] += (int)(eaLeft * 10f + 0.5f);
                        EhdLine("would " + (extendTo > 0f ? "stretch the hold for a joiner" : "launch now") + " (off), " + where);
                    }
                    return true;
                case ElevHoldCore.kExempt:
                    if (!h.Exempt) { h.Exempt = true; c[kEhdExempt]++; }
                    return true;
            }
            return true;
        }

        // The soonest Sim that could still board this car here: on this floor's lot and level, not riding, its current
        // route rides these doors, going the car's way. Straight-line walk in sim-minutes; kInfinite for none.
        static float EhdJoiner(ElevatorInterior car, ElevatorInterior.ElevatorPortalComponent ep)
        {
            ElevatorDoors doors = car.DoorsObj;
            Lot lot = doors == null ? null : doors.LotCurrent;
            if (lot == null) return ElevHoldCore.kInfinite;
            ObjectGuid doorsId = doors.ObjectId, carId = car.ObjectId;
            int level = EskLevel(car);
            bool up = ep.IsElevatorGoingUp();
            float best = ElevHoldCore.kInfinite;
            foreach (Sim s in lot.GetAllActors())
            {
                if (s == null || s.HasBeenDestroyed || s.RoutingComponent == null || s.SimDescription == null || ep.IsSimInElevator(s)) continue;
                if (s.SimDescription.ToddlerOrBelow || s.IsKitten || s.IsPuppy) continue;  // never board (OnApproachingPortalObject)
                Route r = s.RoutingComponent.GetCurrentRoute();
                if (r == null || s.Level != level) continue;
                bool rides = false;
                uint n = r.GetNumPaths();
                for (uint i = 0; i < n && i < 64u; i++)
                {
                    PathData p = r.GetPathData(i);
                    if (p.PathType == PathType.PortalPath && (p.ObjectId == doorsId || p.ObjectId == carId)) { rides = true; break; }
                }
                if (!rides || ep.IsSimGoingUp(s) != up) continue;
                float eta = ElevHoldCore.JoinEta((s.Position - doors.Position).Length());
                if (eta < best) best = eta;
            }
            return best;
        }

        static string EhdCounters()
        {
            int[] c = PatchCounters();
            return "elevhold: held cars " + c[kEhdHolds] + ", launched now " + c[kEhdLaunched] + " (saved " + (c[kEhdSavedX10] / 10f).ToString("0.0") + " sim-min), stretched for a joiner " + c[kEhdExtended]
                + ", kept for a joiner " + c[kEhdKept] + "; would, off " + c[kEhdWould] + " (" + (c[kEhdWouldSavedX10] / 10f).ToString("0.0") + " sim-min), household exempt " + c[kEhdExempt]
                + ", checks " + c[kEhdChecks] + ", errors " + c[kEhdErrors] + (sEhdLast.Length > 0 ? "; last: " + sEhdLast : "") + (sEhdLastError.Length > 0 ? "; " + sEhdLastError : "");
        }

        // ElevHoldCheck: run = the rules with controls (read-only); anything else = counters and the last line.
        public static object ElevHoldCheck(string what)
        {
            try
            {
                if (what == "run")
                {
                    float x;
                    bool fix = ElevHoldCore.Decide(true, true, true, false, 2f, ElevHoldCore.kInfinite, 3f, 0f, out x) == ElevHoldCore.kLaunch;
                    bool off = ElevHoldCore.Decide(false, true, true, false, 2f, ElevHoldCore.kInfinite, 3f, 0f, out x) == ElevHoldCore.kWould;
                    bool ctl = ElevHoldCore.Decide(true, true, true, false, 2f, 1f, 3f, 0f, out x) == ElevHoldCore.kKeep
                        && ElevHoldCore.Decide(true, true, true, false, 2f, 3.5f, 3f, 0f, out x) == ElevHoldCore.kExtend
                        && ElevHoldCore.Decide(true, false, true, false, 2f, ElevHoldCore.kInfinite, 3f, 0f, out x) == ElevHoldCore.kExempt
                        && ElevHoldCore.Decide(true, true, false, false, 2f, ElevHoldCore.kInfinite, 3f, 0f, out x) == ElevHoldCore.kKeep
                        && ElevHoldCore.Decide(true, true, true, true, 2f, ElevHoldCore.kInfinite, 0f, 0f, out x) == ElevHoldCore.kNone
                        && EhdReflect();
                    bool on = ShortcutOn("elevhold");
                    return "ElevHoldCheck run: verdict " + (on ? (fix ? "FIXED" : "BROKEN") : (off ? "BROKEN" : "?")) + ", controls ok=" + ctl + "; " + EhdCounters();
                }
                return EhdCounters();
            }
            catch (Exception e) { return "ElevHoldCheck: " + e.GetType().Name + ": " + e.Message; }
        }
    }
}
