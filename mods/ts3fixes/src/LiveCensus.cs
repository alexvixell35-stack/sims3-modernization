using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // livecensus (docs/1002 §4, build notes docs/1003; test-only diagnostic, default off in every shipped ini): the
    // world-liveness census the ON/OFF ratio queue reads. Two NeverPersisted global alarms from world load: every
    // kSampleMin sim minutes one sample (NPCs within kRadiusM of the camera target, of those on the street, NPCs on
    // community lots at peak hours, live non-household actors, far-held records); every kPollMin sim minutes the arrival
    // poll (NPCs on the household home lot, VisitSituations hosted there). Hourly and at world quit one end line.
    // Read-only: it reads Sims, lots, situations and the far tables and writes nothing; household, selected and unknown
    // scope Sims are never counted (IsPlayerSim: unknown counts as household). Rules: LiveCensusCore.cs.
    public static partial class Fixes
    {
        static readonly LiveCensusCore sLc = new LiveCensusCore();
        static AlarmHandle sLcSampleH = AlarmHandle.kInvalidHandle, sLcPollH = AlarmHandle.kInvalidHandle, sLcHourH = AlarmHandle.kInvalidHandle;
        static float sLcDay0 = -1f;
        static int sLcErrors;

        static void ApplyLiveCensus()
        {
            World.OnWorldLoadFinishedEventHandler -= LcWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += LcWorldLoaded;
            World.OnWorldQuitEventHandler -= LcWorldQuit;
            World.OnWorldQuitEventHandler += LcWorldQuit;
        }

        static void LcLog(string s) { ShortcutLog(s); DiagLine(s); }

        static void LcWorldLoaded(object sender, EventArgs e)
        {
            if (!ShortcutOn("livecensus")) return;
            try
            {
                LcStop();
                sLc.Reset(); sLcErrors = 0;
                sLcDay0 = (float)SimClock.ElapsedTime(TimeUnit.Days);
                sLcSampleH = AlarmManager.Global.AddAlarmRepeating(LiveCensusCore.kSampleMin, TimeUnit.Minutes, LcSampleSafe, LiveCensusCore.kSampleMin, TimeUnit.Minutes, "Ts3Fixes.LiveCensus", AlarmType.NeverPersisted, null);
                sLcPollH = AlarmManager.Global.AddAlarmRepeating(LiveCensusCore.kPollMin, TimeUnit.Minutes, LcPollSafe, LiveCensusCore.kPollMin, TimeUnit.Minutes, "Ts3Fixes.LiveCensusPoll", AlarmType.NeverPersisted, null);
                sLcHourH = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Hours, delegate { LcEnd("hour"); }, 1f, TimeUnit.Hours, "Ts3Fixes.LiveCensusHour", AlarmType.NeverPersisted, null);
                LcLog("livecensus: on (docs/1002), radius " + LiveCensusCore.kRadiusM + " m, sample " + LiveCensusCore.kSampleMin + " min, poll " + LiveCensusCore.kPollMin + " min; read-only");
            }
            catch (Exception x) { LcLog("livecensus: start threw " + x.GetType().Name + ": " + x.Message); }
        }

        static void LcWorldQuit(object sender, EventArgs e) { if (sLcDay0 >= 0f) LcEnd("end"); LcStop(); }

        static void LcStop()
        {
            AlarmHandle[] hs = { sLcSampleH, sLcPollH, sLcHourH };
            foreach (AlarmHandle h in hs) if (h != AlarmHandle.kInvalidHandle) { try { AlarmManager.Global.RemoveAlarm(h); } catch (Exception) { } }
            sLcSampleH = sLcPollH = sLcHourH = AlarmHandle.kInvalidHandle;
            sLcDay0 = -1f;
        }

        static void LcEnd(string why)
        {
            double days = sLcDay0 < 0f ? 0.0 : SimClock.ElapsedTime(TimeUnit.Days) - sLcDay0;
            LcLog(sLc.Line(why, days) + " errors " + sLcErrors);
        }

        // agent "livecensus" (status): the end line now
        public static string LiveCensusStatus() { return sLcDay0 < 0f ? "livecensus: off" : sLc.Line("now", SimClock.ElapsedTime(TimeUnit.Days) - sLcDay0) + " errors " + sLcErrors; }

        static void LcSampleSafe() { try { LcSample(); } catch (Exception) { sLcErrors++; } LcMirror(); }
        static void LcPollSafe() { try { LcPoll(); } catch (Exception) { sLcErrors++; } LcMirror(); }
        // [9216-9227] livecensus (fixes-9200): LiveCensusCore.K (Samples .. StreetPeak), then errors; read by the harness.
        const int kLcSlots = 9216;
        static void LcMirror() { KMirror(sLc.K, kLcSlots, LiveCensusCore.N); PatchCounters()[kLcSlots + LiveCensusCore.N] = sLcErrors; }

        static void LcSample()
        {
            Vector3 cam = CameraController.GetTarget();
            bool peak = LiveCensusCore.PeakHour(SimClock.HoursPassedOfDay);
            int near = 0, street = 0, actors = 0, venue = 0;
            float r2 = LiveCensusCore.kRadiusM * LiveCensusCore.kRadiusM;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || IsPlayerSim(s)) continue;
                actors++;
                Lot lc = s.LotCurrent;
                if (peak && lc != null && !lc.IsWorldLot && lc.IsCommunityLot) venue++;
                if ((s.Position - cam).LengthSqr() > r2) continue;
                near++;
                if (lc == null || lc.IsWorldLot) street++;
            }
            int far = sFt4.Count + (sFpCore != null ? sFpCore.Count : 0);
            sLc.Sample(near, street, actors, far, peak, venue);
        }

        static void LcPoll()
        {
            Household act = Household.ActiveHousehold;
            Lot home = act != null ? act.LotHome : null;
            if (home == null) return;
            List<ulong> on = new List<ulong>();
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.LotCurrent == home && !IsPlayerSim(s)) on.Add(s.SimDescription.SimDescriptionId);
            sLc.PollArrivals(on);
            List<ulong> vs = new List<ulong>();
            foreach (Situation x in new List<Situation>(Situation.sAllSituations))
                if (x is VisitSituation && x.Lot == home) vs.Add((ulong)(uint)RuntimeHelpers.GetHashCode(x));  // shortcut: identity hash may collide between two live visits (undercount by one), fine for a ratio census
            sLc.PollVisits(vs);
        }
    }
}
