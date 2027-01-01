using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // vehresetpocket / vehresetpockethh / ageupvehkeep harness check (docs/2662). "run" and the result ops are read-only.
    public static partial class Fixes
    {
        // VehResetPocketCheck run          the rule tables
        //                     result       vehresetpocket counters; also written to ts3native.log
        //                     hhresult     vehresetpockethh counters; also written to ts3native.log
        //                     ageupresult  ageupvehkeep counters; also written to ts3native.log
        //                     sweep        one hourly pass now (acts as the hourly alarm does)
        //                     engine       an empty fire engine with the flag on, two hourly passes: it stays while a firefighter's way back is
        //                                  still set, and is freed when it is not. The job is put on a Sim for this call only.
        static string VrpEngine()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.CareerManager == null) return "no selected Sim; verdict: SETUP";
            BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo job = typeof(CareerManager).GetField("mJob", any), alarm = typeof(ActiveFireFighter).GetField("mReturnToStationAlarm", any);
            if (job == null || alarm == null) return "EA's fields not found; verdict: SETUP";
            FireEngine e = GlobalFunctions.CreateObjectOutOfWorld("carFireEngine", ProductVersion.EP2, null, null) as FireEngine;
            if (e == null) return "no fire engine (Ambitions); verdict: SETUP";
            object had = job.GetValue(me.CareerManager);
            List<ulong> seen = new List<ulong>(sVrpSeen.Keys);
            int[] c = PatchCounters();
            int err = c[kVrpErrors];
            try
            {
                Vector3 pos = me.Position, fwd = me.ForwardVector;
                e.SetPosition(pos);
                e.SetForward(fwd);
                e.AddToWorld();
                ActiveFireFighter f = new ActiveFireFighter();
                f.OwnerDescription = me.SimDescription;
                f.mEmergencyVehicleGuid = e.ObjectId;
                job.SetValue(me.CareerManager, f);
                alarm.SetValue(f, new AlarmHandle(1uL, 4294967295u));
                e.PendingUse = true;
                VrpSweep(); VrpSweep();
                bool stays = e.PendingUse && !e.InInventory;
                alarm.SetValue(f, AlarmHandle.kInvalidHandle);
                bool over = f.CurrentJob == null;
                VrpSweep(); VrpSweep();
                bool freed = !e.PendingUse;
                err = c[kVrpErrors] - err;
                return "crew on the way back: engine stays " + stays + "; call over " + over + ": engine freed " + freed + ", errors " + err
                    + "; verdict: " + (!over || !freed || err != 0 ? "UNEXPECTED" : stays ? "FIXED" : "BROKEN");
            }
            finally
            {
                job.SetValue(me.CareerManager, had);
                e.Destroy();
                sVrpSeen.Clear();
                foreach (ulong id in seen) sVrpSeen[id] = true;
            }
        }

        public static object VehResetPocketCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result" || what == "hhresult" || what == "ageupresult")
            {
                string sw = what == "result" ? "vehresetpocket" : what == "hhresult" ? "vehresetpockethh" : "ageupvehkeep";
                int would = what == "result" ? kVrpWould : what == "hhresult" ? kVrpWouldHh : kAvkWould, fixedSlot = what == "result" ? kVrpPocket : what == "hhresult" ? kVrpPocketHh : kAvkHome;
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + fixedSlot + "=" + c[fixedSlot]
                    + ", errors " + kVrpErrors + "=" + c[kVrpErrors] + ", flag only " + kVrpFlag + "=" + c[kVrpFlag] + ", kept " + kVrpKept + "=" + c[kVrpKept]
                    + ", hourly " + kVrpSweep + "=" + c[kVrpSweep] + ", hourly would " + kVrpSweepWould + "=" + c[kVrpSweepWould] + ", ageup kept " + kAvkKept + "=" + c[kAvkKept];
                DiagLine(line);
                return line;
            }
            if (what == "sweep") { VrpSweep(); return "vehresetpocket sweep: healed " + c[kVrpSweep] + ", would " + c[kVrpSweepWould] + ", remembered " + sVrpSeen.Count; }
            if (what == "engine")
            {
                string line = "vehresetpocket engine (switch " + (ShortcutOn("vehresetpocket") ? "on" : "off") + "): " + VrpEngine();
                DiagLine(line);
                return line;
            }
            if (what != "run") return "vehresetpocket <run|engine|result|hhresult|ageupresult|sweep>";
            // VrpAction(ownable, gone, othersInIt, loose, flagged, driverHasInventory, driversOwn)
            bool rows = VrpAction(true, false, false, true, true, true, true) == 2 && VrpAction(true, false, false, true, false, true, true) == 2
                && VrpAction(true, false, false, false, true, true, true) == 1 && VrpAction(true, false, false, false, false, true, true) == 0
                && VrpAction(true, false, true, true, true, true, true) == 0 && VrpAction(false, false, false, true, true, true, true) == 0
                && VrpAction(true, true, false, true, true, true, true) == 0 && VrpAction(true, false, false, true, true, false, true) == 1
                && VrpAction(true, false, false, true, true, true, false) == 1
                // VrpSweepAction(flagged, gone, hasDriver, inUse, seenLastPass)
                && VrpSweepAction(true, false, false, false, false) == 1 && VrpSweepAction(true, false, false, false, true) == 2
                && VrpSweepAction(false, false, false, false, true) == 0 && VrpSweepAction(true, false, true, false, true) == 0
                && VrpSweepAction(true, false, false, true, true) == 0 && VrpSweepAction(true, true, false, false, true) == 0
                // AvkBring(clearing, selectable, ownable, gone, ownedByHome, usableBySim, inInventory, inUse, atHome)
                && AvkBring(true, true, true, false, true, false, false, false, false) && !AvkBring(false, true, true, false, true, false, false, false, false)
                && !AvkBring(true, false, true, false, true, false, false, false, false) && !AvkBring(true, true, true, false, true, true, false, false, false)
                && !AvkBring(true, true, true, false, true, false, true, false, false) && !AvkBring(true, true, true, false, true, false, false, true, false)
                && !AvkBring(true, true, true, false, true, false, false, false, true) && !AvkBring(true, true, true, false, false, false, false, false, false);
            bool on = ShortcutOn("vehresetpocket"), hh = ShortcutOn("vehresetpockethh"), age = ShortcutOn("ageupvehkeep");
            return "vehresetpocket check (vehresetpocket " + (on ? "on" : "off") + ", vehresetpockethh " + (hh ? "on" : "off") + ", ageupvehkeep " + (age ? "on" : "off") + "): rows=" + rows
                + ", hooked=" + sVrpHooked + "; verdict: " + (!rows ? "UNEXPECTED" : on && hh && age ? "FIXED" : "BROKEN") + "; pocketed " + c[kVrpPocket] + ", household pocketed " + c[kVrpPocketHh]
                + ", flag only " + c[kVrpFlag] + ", would " + c[kVrpWould] + ", household would " + c[kVrpWouldHh] + ", errors " + c[kVrpErrors];
        }
    }
}
