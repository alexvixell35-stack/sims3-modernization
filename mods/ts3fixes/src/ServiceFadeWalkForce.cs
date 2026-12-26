using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // ---- repro helper (tools/harness/repros.json servicefadewalk-force, docs/783 §3) ----
    // Test only, never called by gameplay. A repairman is called to the active household's home lot by EA's own
    // Repairman.MakeServiceRequest (the player's phone call). "arm" polls each sim-minute; the first time the worker stands
    // on that lot, in the world, in EA's Fixing or HangAroundBeforeLeaving state (nothing broken: EA goes straight to
    // HangAroundBeforeLeaving and waits there), it calls the situation's Exit(): the one call every failure callback of the
    // service makes (RouteToLot.OnRouteFailed, LeaveLot.OnRouteFailed after DriveAwayInServiceCar, OnParticipantDeleted),
    // so EA's ServiceSituation.CleanUp then meets a standing, seen worker with no virtual home, as in the field case.
    // The game speed goes to normal at that moment so the on arm's walk can be watched in real seconds.
    // After Exit the helper samples the worker's position every 0.25 sim-minute and keeps the farthest distance moved, so a
    // walk that EA's deferred fade ends early still counts (sfwforce1211b: vhomefadewalk's on arm was gone 10 s later).
    //   request | arm | arm gone | poll (dictionary: exited, decided, gone, max_moved) | state | verdict off | verdict on | verdict gone | restore | result
    public static partial class Fixes
    {
        static AlarmHandle sSfwfAlarm = AlarmHandle.kInvalidHandle;
        static Sim sSfwfWorker;
        static Vector3 sSfwfStart;
        static bool sSfwfExited, sSfwfSeen;
        static bool sSfwfGoneFirst;  // 'arm gone': EA's DriveAwayInServiceCar.Run finally (FadeOut, RemoveFromWorld) runs before Exit
        static float sSfwfMax;
        static Vector3 sSfwfLast;  // a jump over kVfwJumpM in one sample is EA's removal, not a walk: tracking ends (VfwSample)
        static AlarmHandle sSfwfTrack = AlarmHandle.kInvalidHandle;
        static string sSfwfState = "none";
        static DateAndTime sSfwfAt;
        static int[] sSfwfBase = new int[6];

        static string SfwfCounters()
        {
            int[] c = PatchCounters();
            return "servicefadewalk: walked 8714=" + c[8714] + ", would 8715=" + c[8715] + ", unseen 8716=" + c[8716] + ", no spot 8717=" + c[8717]
                + ", deferred fades 8718=" + c[8718] + ", errors 8719=" + c[8719] + "; patched " + sSfwPatched + ", switch " + ShortcutOn("servicefadewalk");
        }

        static int SfwfDelta(int slot) { return PatchCounters()[slot] - sSfwfBase[slot - 8714]; }

        static ServiceSituation SfwfSituation(Lot lot)
        {
            if (lot == null || Repairman.Instance == null) return null;
            System.Collections.Generic.List<Sim> sims = Repairman.Instance.GetSimsAssignedToLot(lot);
            if (sims == null) return null;
            foreach (Sim s in sims)
            {
                ServiceSituation ss = s != null ? ServiceSituation.FindServiceSituationInvolving(s) : null;
                if (ss != null) return ss;
            }
            return null;
        }

        static void SfwfStop()
        {
            if (sSfwfAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sSfwfAlarm);
            sSfwfAlarm = AlarmHandle.kInvalidHandle;
        }

        static void SfwfStopTrack()
        {
            if (sSfwfTrack != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sSfwfTrack);
            sSfwfTrack = AlarmHandle.kInvalidHandle;
        }

        static bool SfwfGone() { return sSfwfWorker == null || sSfwfWorker.HasBeenDestroyed || !sSfwfWorker.InWorld; }

        static void SfwfSample()
        {
            try
            {
                if (sSfwfTrack == AlarmHandle.kInvalidHandle) return;
                if (SfwfGone()) { SfwfStopTrack(); return; }
                Vector3 at = sSfwfWorker.Position;
                if ((at - sSfwfLast).Length() > kVfwJumpM) { SfwfStopTrack(); return; }
                sSfwfLast = at;
                float d = (at - sSfwfStart).Length();
                if (d > sSfwfMax) sSfwfMax = d;
            }
            catch (ResetException) { throw; }
            catch (Exception) { SfwfStopTrack(); }
        }

        static void SfwfTick()
        {
            try
            {
                Lot lot = Household.ActiveHouseholdLot;
                ServiceSituation ss = SfwfSituation(lot);
                Sim w = ss != null ? ss.Worker : null;
                Situation st = ss != null ? ss.Child : null;
                string name = st != null ? st.GetType().Name : "none";
                if (w == null || w.HasBeenDestroyed || !w.InWorld || w.Parent != null || w.LotCurrent != lot) return;
                if (name != "Fixing" && name != "HangAroundBeforeLeaving") return;
                SfwfStop();
                sSfwfWorker = w; sSfwfStart = w.Position; sSfwfLast = sSfwfStart; sSfwfState = name;
                sSfwfSeen = UfWhy(w) != 0;
                sSfwfAt = SimClock.CurrentTime();
                Sims3.Gameplay.Gameflow.SetGameSpeed(Sims3.Gameplay.Gameflow.GameSpeed.Normal, Sims3.Gameplay.Gameflow.SetGameSpeedContext.User);
                sSfwfExited = true;
                sSfwfTrack = AlarmManager.Global.AddAlarmRepeating(0.25f, TimeUnit.Minutes, SfwfSample, 0.25f, TimeUnit.Minutes,
                    "ts3fixes servicefadewalk-force track", AlarmType.NeverPersisted, null);
                if (sSfwfGoneFirst)
                {
                    // the drive-away failure order: DriveAwayInServiceCar.Run's finally fades the worker and takes him out of the
                    // world, then OnRouteFailed -> Exit reaches CleanUp with a worker no longer in the world
                    w.FadeOut(false, false, 0f);
                    w.RemoveFromWorld();
                }
                ss.Exit();  // what the service's failure callbacks call; EA's CleanUp runs inside
                SfwfSample();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[8719]++; SfwfStop(); }
        }

        public static object ServiceFadeWalkForce(string what)
        {
            try
            {
                Lot lot = Household.ActiveHouseholdLot;
                switch (what)
                {
                    case "result": return SfwfCounters();
                    case "request":
                        {
                            if (lot == null || Repairman.Instance == null) return "error: no active home lot or no Repairman service";
                            Repairman.Instance.MakeServiceRequest(lot, false, ObjectGuid.InvalidObjectGuid);  // an earlier request withdrawn
                            Repairman.Instance.MakeServiceRequest(lot, true, ObjectGuid.InvalidObjectGuid, true);
                            return "request: repairman called to " + lot.Name + "; " + SfwfCounters();
                        }
                    case "arm":
                    case "arm gone":
                        {
                            SfwfStop(); SfwfStopTrack(); sSfwfMax = 0f; sSfwfGoneFirst = what == "arm gone";
                            for (int i = 0; i < 6; i++) sSfwfBase[i] = PatchCounters()[8714 + i];
                            sSfwfWorker = null; sSfwfExited = false; sSfwfSeen = false; sSfwfState = "none";
                            sSfwfAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, SfwfTick, 1f, TimeUnit.Minutes,
                                "ts3fixes servicefadewalk-force", AlarmType.NeverPersisted, null);
                            return "armed; " + SfwfCounters();
                        }
                    case "state": return SfwfStateLine();
                    case "poll":
                        {
                            SfwfSample();
                            bool g = sSfwfExited && SfwfGone();
                            System.Collections.Generic.Dictionary<string, object> r = new System.Collections.Generic.Dictionary<string, object>();
                            r["exited"] = sSfwfExited;
                            r["gone"] = g;
                            r["decided"] = sSfwfExited && (g || sSfwfMax >= 3f);
                            r["max_moved"] = sSfwfMax;
                            return r;
                        }
                    case "verdict off":
                    case "verdict on":
                        {
                            bool on = what == "verdict on";
                            if (sSfwfExited) SfwfSample();
                            bool gone = SfwfGone();
                            int walked = SfwfDelta(8714), would = SfwfDelta(8715), err = SfwfDelta(8719);
                            bool controls = sSfwfExited && sSfwfSeen && err == 0 && ShortcutOn("servicefadewalk") == on;
                            bool broken = gone && would >= 1 && walked == 0 && sSfwfMax < 1f;
                            bool fixedOk = sSfwfMax >= 3f && walked >= 1 && would == 0;
                            string v = !controls ? "UNEXPECTED" : on ? (fixedOk ? "FIXED" : broken ? "BROKEN" : "UNEXPECTED") : (broken ? "BROKEN" : "UNEXPECTED");
                            return "servicefadewalk-force (switch " + (on ? "on" : "off") + "): exited=" + sSfwfExited + " from " + sSfwfState + ", seen at exit=" + sSfwfSeen
                                + ", gone=" + gone + ", max moved " + sSfwfMax.ToString("0.0") + " m; walked +" + walked + ", would +" + would + ", errors +" + err
                                + "; controls ok=" + controls + "; verdict: " + v;
                        }
                    case "verdict gone":
                        {
                            // the InWorld guard (on arm only: with the switch off EA's CleanUp runs as is either way): a worker already
                            // out of the world gets EA's CleanUp unchanged; v0.3.4 sent him walking (walked) or counted no road spot
                            bool on = ShortcutOn("servicefadewalk"), gone = SfwfGone();
                            int walked = SfwfDelta(8714), would = SfwfDelta(8715), unseen = SfwfDelta(8716), noSpot = SfwfDelta(8717), err = SfwfDelta(8719);
                            bool controls = sSfwfExited && sSfwfGoneFirst && sSfwfSeen && err == 0 && on;
                            string v = !controls ? "UNEXPECTED" : (walked > 0 || noSpot > 0) ? "BROKEN" : (gone && would == 0 && unseen == 0) ? "FIXED" : "UNEXPECTED";
                            string line = "servicefadewalk gone result (switch " + (on ? "on" : "off") + "): removed before Exit=" + sSfwfGoneFirst + ", seen at exit=" + sSfwfSeen
                                + ", gone=" + gone + "; walked 8714 +" + walked + ", would 8715 +" + would + ", unseen 8716 +" + unseen + ", no spot 8717 +" + noSpot
                                + ", errors 8719 +" + err + "; controls ok=" + controls + "; verdict: " + v;
                            DiagLine(line);
                            return line;
                        }
                    case "restore":
                        {
                            SfwfStop(); SfwfStopTrack();
                            if (Repairman.Instance != null && lot != null) Repairman.Instance.MakeServiceRequest(lot, false, ObjectGuid.InvalidObjectGuid);
                            Sim w = sSfwfWorker;
                            // a worker still walking after its situation ended: EA's fade now (the servicefadewalk alarm would do it later)
                            if (w != null && !w.HasBeenDestroyed && ServiceSituation.FindServiceSituationInvolving(w) == null) { SfwStop(w.ObjectId.Value); SfwFade(w); }
                            sSfwfWorker = null; sSfwfExited = false; sSfwfGoneFirst = false;
                            return "restored; " + SfwfCounters();
                        }
                }
                return "ServiceFadeWalkForce <request|arm|arm gone|poll|state|verdict off|verdict on|verdict gone|restore|result>";
            }
            catch (Exception e) { PatchCounters()[8719]++; return "error: " + e.GetType().Name + " " + e.Message; }
        }

        static string SfwfStateLine()
        {
            Lot lot = Household.ActiveHouseholdLot;
            ServiceSituation ss = SfwfSituation(lot);
            Sim w = sSfwfWorker ?? (ss != null ? ss.Worker : null);
            bool gone = w == null || w.HasBeenDestroyed || !w.InWorld;
            string where = gone ? "" : ", on the home lot=" + (w.LotCurrent == lot) + ", moved " + (sSfwfExited ? (w.Position - sSfwfStart).Length().ToString("0.0") : "-") + " m, interaction "
                + (w.CurrentInteraction != null ? w.CurrentInteraction.GetType().Name : "none");
            return "state: situation " + (ss != null ? (ss.Child != null ? ss.Child.GetType().Name : "none") : "ended or none") + ", worker " + (w != null ? w.FullName : "none")
                + ", exited=" + sSfwfExited + ", seen at exit=" + sSfwfSeen + ", gone=" + gone + where
                + (sSfwfExited ? ", max moved " + sSfwfMax.ToString("0.0") + " m, " + SimClock.ElapsedTime(TimeUnit.Minutes, sSfwfAt).ToString("0") + " sim-min since exit" : "")
                + "; deferred fades +" + SfwfDelta(8718) + "; " + SfwfCounters();
        }
    }
}
