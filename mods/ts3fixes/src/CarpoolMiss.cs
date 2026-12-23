using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // carpoolmisshh (kCarpoolMissHh, default off; docs/962). Household Sims only: EA schedules carpools and the school bus
    // only for selectable Sims. [verified, decompiled]
    // For a selectable Sim whose level has a carpool, Occupation.RegularWorkDayTwoHourBeforeStartAlarmHandler shows the
    // "carpool is coming" notice INSTEAD of CreateGoToWorkHandle, so that day the carpool's GetInCarpool push is the only
    // thing that sends the Sim to work. EA re-pushes the work interaction for two cases only: a Sim that should skip the
    // car (CheckIfSimShouldSkipCarpool) and a Sim that still references the car when it leaves
    // (DoCarpoolPickupAndDropoff.Run, mArrivedDelegate). Not covered:
    //   A  GetInCarpool.Run fails before the Sim holds the car (route to the car fails, the seat is refused): the
    //      interaction is gone, the Sim is not in the car's reference list, nothing else is queued. The Sim stays home.
    //   B  the car never reaches the lot (CarNpcManager.DriveToLotInServiceCarWithinTime false): Run returns false before
    //      any rider is asked. Every rider stays home.
    // Fix: in both cases the Sim gets what EA gives a Sim without a carpool: the career's (school's) own work interaction,
    // added at the END of the queue (EA's RegularWorkDayGoToWorkHandle uses the same Add), or, when it is too early for
    // that interaction's test, EA's go-to-work alarm (Occupation.CreateGoToWorkHandle). Nothing queued is moved or
    // cancelled; a ride the player cancelled, or that a more urgent interaction or a script ended, is left alone
    // (CarpoolMissCore.Rider). No Sim is moved. The Sim then travels as EA's WorkInRabbitHole / GoToSchoolInRabbitHole do.
    // Hooks are installed only when the package has kCarpoolMissHh True. Both hooks yield (swap-stack-audit rows).
    // Counters: [6920] work pushed after a failed ride, [6921] would (switch off), [6922] left alone: chosen exit,
    // [6923] left alone: not a work ride / day off / already queued, [6924] riders handled after a car that never arrived,
    // [6925] cars that never arrived, [6926] go-to-work alarm set (too early), [6927] queue refused the push, [6928] errors.
    // Check: CarpoolMissCheck run|result (result also writes "carpoolmisshh result (switch on|off): would 6921=n, fixed 6920=n,
    // errors 6928=n, alarm 6926=n, ..." to the log). Forced repro carpoolmisshh-force (agent step carpoolmisshh_force).
    public static partial class Fixes
    {
        const int kCmPushed = 6920, kCmWould = 6921, kCmChosen = 6922, kCmNotWork = 6923, kCmDriveRiders = 6924, kCmDriveFails = 6925, kCmAlarm = 6926, kCmRefused = 6927, kCmErrors = 6928;
        const BindingFlags kCmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static FieldInfo sCmIsPickUp, sCmData, sCmRiders;
        static MethodInfo sCmGoToWorkAlarm;
        static Type sCmPickup;

        static string CmMissing()
        {
            sCmIsPickUp = typeof(CarpoolManager.GetInCarpool).GetField("mbIsPickUp", kCmAll);
            sCmPickup = typeof(CarpoolManager.CarpoolData).GetNestedType("DoCarpoolPickupAndDropoff", kCmAll);
            sCmData = sCmPickup != null ? sCmPickup.GetField("mData", kCmAll) : null;
            sCmRiders = sCmPickup != null ? sCmPickup.GetField("mRiderList", kCmAll) : null;
            sCmGoToWorkAlarm = typeof(Occupation).GetMethod("CreateGoToWorkHandle", kCmAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            return ((sCmIsPickUp == null ? "GetInCarpool.mbIsPickUp " : "") + (sCmPickup == null ? "CarpoolData.DoCarpoolPickupAndDropoff " : "")
                + (sCmData == null ? "DoCarpoolPickupAndDropoff.mData " : "") + (sCmRiders == null ? "DoCarpoolPickupAndDropoff.mRiderList " : "")
                + (sCmGoToWorkAlarm == null ? "Occupation.CreateGoToWorkHandle" : "")).Trim();
        }

        static void ApplyCarpoolMiss()
        {
            if (!Instantiator.kCarpoolMissHh) return;  // installed only when the package turns it on (called from ApplyTuned)
            string missing = CmMissing();
            if (missing.Length != 0) { AppliedLog().Add("carpoolmisshh: EA members not found (" + missing + "), not patched"); return; }
            Patch(typeof(CarpoolManager.GetInCarpool), "Run", Type.EmptyTypes, typeof(CmRideHook), "Hook", "Orig");
            Patch(sCmPickup, "Run", Type.EmptyTypes, typeof(CmDriveHook), "Hook", "Orig");
            TunedLog("kCarpoolMissHh", EpSwapCount(typeof(CmRideHook)) > 0 && EpSwapCount(typeof(CmDriveHook)) > 0, "carpoolmisshh hooks");
        }

        public class CmRideHook
        {
            public bool Hook()
            {
                bool r = Orig();
                if (!r) { try { CmRideFailed((CarpoolManager.GetInCarpool)(object)this); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kCmErrors]++; } }
                return r;
            }
            public bool Orig() { return false; }  // receives CarpoolManager.GetInCarpool.Run's original body
        }

        public class CmDriveHook
        {
            public bool Hook()
            {
                bool r = Orig();
                if (!r) { try { CmDriveFailed(this); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kCmErrors]++; } }
                return r;
            }
            public bool Orig() { return false; }  // receives CarpoolData.DoCarpoolPickupAndDropoff.Run's original body
        }

        // A: the Sim's own GetInCarpool ended without a seat.
        static void CmRideFailed(CarpoolManager.GetInCarpool g)
        {
            Sim a = g.Actor;
            if (a == null || a.HasBeenDestroyed || sCmIsPickUp == null) return;
            bool pickUp = (bool)sCmIsPickUp.GetValue(g);
            CmHandle(a, g.Target is CarBusSchool, pickUp, (int)a.ExitReason, false);
        }

        // B: the car never reached the start lot; no rider was asked.
        static void CmDriveFailed(object pickup)
        {
            if (sCmData == null || sCmRiders == null) return;
            CarpoolManager.CarpoolData data = sCmData.GetValue(pickup) as CarpoolManager.CarpoolData;
            List<Sim> riders = sCmRiders.GetValue(pickup) as List<Sim>;
            if (data == null || riders == null) return;
            PatchCounters()[kCmDriveFails]++;
            Lot start = LotManager.GetLot(data.StartLotId);
            bool school = data.CarType == CarNpcManager.NpcCars.CarBusSchool;
            foreach (Sim s in new List<Sim>(riders))
            {
                if (s == null || s.HasBeenDestroyed) continue;
                // exit reasons belong to whatever the rider is doing now, not to a ride: none passed
                if (CmHandle(s, school, start != null && s.LotHome == start, 0, true)) PatchCounters()[kCmDriveRiders]++;
            }
        }

        // true: the Sim got a push or an alarm
        static bool CmHandle(Sim a, bool school, bool pickUp, int exitReasons, bool fromDrive)
        {
            int[] c = PatchCounters();
            Career job = school ? (Career)a.School : a.OccupationAsCareer;
            bool hasJob = job != null && job.CareerLoc != null && job.CareerLoc.Owner != null && job.CurLevel != null && job.OwnerDescription == a.SimDescription;
            bool seated = a.Posture is SittingInVehicle;
            InteractionInstance work = null;
            bool queued = false;
            if (hasJob)
            {
                work = job.CreateWorkInteractionInstance();
                queued = work == null || a.InteractionQueue == null || a.InteractionQueue.HasInteractionOfType(work.InteractionDefinition);
            }
            int what = CarpoolMissCore.Rider(ShortcutOn("carpoolmisshh"), false, pickUp, a.IsSelectable, exitReasons, seated, PromSituation.IsHeadedToProm(a),
                hasJob, hasJob && (job.IsDayOff || job.SpecialWorkDay), hasJob && job.IsAllowedToWork(), queued);
            switch (what)
            {
                case CarpoolMissCore.kWould: c[kCmWould]++; return false;
                case CarpoolMissCore.kChosenExit: c[kCmChosen]++; return false;
                case CarpoolMissCore.kNotWork: c[kCmNotWork]++; return false;
                case CarpoolMissCore.kAlarm:
                    ((Sims3.Gameplay.Function)Bind(typeof(Sims3.Gameplay.Function), job, sCmGoToWorkAlarm))();  // not Invoke: worktripmeasure (#1444) hooks it
                    c[kCmAlarm]++;
                    return true;
                case CarpoolMissCore.kPush:
                    if (a.InteractionQueue.Add(work)) { if (!fromDrive) c[kCmPushed]++; return true; }
                    c[kCmRefused]++;
                    return false;
                default: return false;
            }
        }

        // CarpoolMissCheck run: the rules on stand-in values (offline twin: tools/selftest/career), members named.
        //   Fixed: a household Sim whose route to the car failed gets the work push. Controls: a ride the player cancelled,
        //   a take-home ride, a Sim in the car, a day off and an already queued work interaction are left alone; too early
        //   sets EA's alarm.
        public static object CarpoolMissCheck(string what)
        {
            int[] c = PatchCounters();
            string missing = CmMissing();
            string live = Instantiator.kCarpoolMissHh ? EpJoin(EpLive(typeof(CmRideHook), 1), EpLive(typeof(CmDriveHook), 1)) : "hooks not installed (package has kCarpoolMissHh False)";
            string counters = "carpoolmisshh: pushed 6920=" + c[kCmPushed] + ", would 6921=" + c[kCmWould] + ", chosen exit 6922=" + c[kCmChosen] + ", not work 6923=" + c[kCmNotWork]
                + ", riders after no car 6924=" + c[kCmDriveRiders] + ", cars that never arrived 6925=" + c[kCmDriveFails] + ", alarm 6926=" + c[kCmAlarm] + ", refused 6927=" + c[kCmRefused]
                + ", errors 6928=" + c[kCmErrors] + (missing.Length != 0 ? "; MISSING " + missing : "") + (live.Length != 0 ? "; " + live : "");
            if (what == "result")
            {
                // one log line per ask (queue logRequire reads ts3native.log): "would" = a failed ride seen with the switch off (EA left
                // the Sim at home), "fixed" = work pushed after a failed ride, "alarm" = EA's go-to-work alarm set instead (too early)
                string line = "carpoolmisshh result (switch " + (ShortcutOn("carpoolmisshh") ? "on" : "off") + "): would " + kCmWould + "=" + c[kCmWould]
                    + ", fixed " + kCmPushed + "=" + c[kCmPushed] + ", errors " + kCmErrors + "=" + c[kCmErrors] + ", alarm " + kCmAlarm + "=" + c[kCmAlarm]
                    + ", chosen exit " + kCmChosen + "=" + c[kCmChosen] + ", not work " + kCmNotWork + "=" + c[kCmNotWork] + ", riders after no car " + kCmDriveRiders + "=" + c[kCmDriveRiders]
                    + ", cars that never arrived " + kCmDriveFails + "=" + c[kCmDriveFails] + ", refused " + kCmRefused + "=" + c[kCmRefused]
                    + (missing.Length != 0 ? "; MISSING " + missing : "") + (live.Length != 0 ? "; " + live : "");
                DiagLine(line);
                return line;
            }
            if (what != "run") return "carpoolmisshh <run|result>";
            bool on = ShortcutOn("carpoolmisshh");
            const int rf = CarpoolMissCore.kRouteFailed;
            bool ok = CarpoolMissCore.Rider(on, false, true, true, rf, false, false, true, false, true, false) == CarpoolMissCore.kPush;
            bool ctl = CarpoolMissCore.Rider(on, false, true, true, rf | 0x20, false, false, true, false, true, false) == CarpoolMissCore.kChosenExit
                && CarpoolMissCore.Rider(on, false, false, true, rf, false, false, true, false, true, false) == CarpoolMissCore.kNone
                && CarpoolMissCore.Rider(on, true, true, true, 0, false, false, true, false, true, false) == CarpoolMissCore.kNone
                && CarpoolMissCore.Rider(on, false, true, true, rf, true, false, true, false, true, false) == CarpoolMissCore.kNone
                && CarpoolMissCore.Rider(on, false, true, true, rf, false, false, true, true, true, false) == CarpoolMissCore.kNotWork
                && CarpoolMissCore.Rider(on, false, true, true, rf, false, false, true, false, true, true) == CarpoolMissCore.kNotWork
                && CarpoolMissCore.Rider(on, false, true, false, rf, false, false, true, false, true, false) == CarpoolMissCore.kNone;
            return "carpoolmisshh check (switch " + (on ? "on" : "off") + "): work pushed after a failed ride=" + ok + "; controls ok=" + ctl
                + "; verdict: " + GlVerdict(on, ok, ctl, missing.Length == 0) + "; " + counters;
        }
    }
}
