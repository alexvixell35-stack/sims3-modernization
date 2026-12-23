using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Repro servicefadewalk-reaper (test only, docs/12249). kill: EA's Sim.Kill (old age) on the nearest adult townsperson of the
    // selected Sim's lot; do not save afterwards. Then a 0.25 sim-minute alarm follows the Reaper: when his situation has ended,
    // is he gone (EA) or does our walk take him to the road? state: the verdict.
    public static partial class Fixes
    {
        static AlarmHandle sSfrAlarm = AlarmHandle.kInvalidHandle;
        static Sim sSfrReaper;
        static float sSfrLeft, sSfrGone;  // sim-minutes on our count, -1 = not yet
        static float sSfrMin;
        static int sSfrWalked;

        static void SfrTick()
        {
            sSfrMin += 0.25f;
            bool active = false;
            foreach (Situation s in Situation.sAllSituations)
            {
                GrimReaperSituation g = s as GrimReaperSituation;
                if (g == null || g.Worker == null) continue;
                active = true;
                if (sSfrReaper == null) sSfrReaper = g.Worker;
            }
            if (sSfrReaper == null) return;
            if (!active && sSfrLeft < 0f) sSfrLeft = sSfrMin;
            if (sSfrReaper.HasBeenDestroyed && sSfrGone < 0f) sSfrGone = sSfrMin;
            if (sSfrGone >= 0f || sSfrMin > 600f) SfrStop();
        }

        static void SfrStop()
        {
            if (sSfrAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sSfrAlarm);
            sSfrAlarm = AlarmHandle.kInvalidHandle;
        }

        // Nobody is on the lot: a townsperson from elsewhere is put near the selected Sim.
        static Sim SfrFetch(Sim me)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && !IsPlayerSim(s) && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.SimDescription.AssignedRole == null && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsPregnant && s.Parent == null && s.Household != null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (Sims3.Gameplay.Utilities.GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(me.Position), false)) return s;
                }
            return null;
        }

        public static object ServiceFadeReaperForce(string what)
        {
            try
            {
                if (what == "kill")
                {
                    Sim me = PlumbBob.SelectedActor, dead = null;
                    if (me == null || me.LotCurrent == null || me.LotCurrent.IsWorldLot) return "reaper kill: the selected Sim is on no lot verdict: SETUP";
                    float best = float.MaxValue;
                    foreach (Sim s in me.LotCurrent.GetSims())
                    {
                        if (IsPlayerSim(s) || s.SimDescription.IsPet || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.SimDescription.IsGhost) continue;
                        float d = (s.Position - me.Position).LengthSqr();
                        if (d < best) { best = d; dead = s; }
                    }
                    if (dead == null) dead = SfrFetch(me);
                    if (dead == null) return "reaper kill: no adult townsperson on the lot verdict: SETUP";
                    SfrStop();
                    sSfrReaper = null; sSfrMin = 0f; sSfrLeft = sSfrGone = -1f;
                    sSfrWalked = PatchCounters()[8714];
                    bool ok = dead.Kill(SimDescription.DeathType.OldAge);
                    if (!ok) return "reaper kill: EA refused the death verdict: SETUP";
                    sSfrAlarm = AlarmManager.Global.AddAlarmRepeating(0.25f, TimeUnit.Minutes, SfrTick, 0.25f, TimeUnit.Minutes, "ts3fixes reaper repro", AlarmType.NeverPersisted, null);
                    return "reaper kill: done, " + (dead.Position - me.Position).Length() + " m away";
                }
                int walked = PatchCounters()[8714] - sSfrWalked;
                string r = "reaper state: seen " + (sSfrReaper != null) + ", situation over at " + sSfrLeft + ", object gone at " + sSfrGone + " (now " + sSfrMin
                    + " sim-min), walked off by us +" + walked + ", switch " + ShortcutOn("servicefadewalk") + ", hook in " + sSfwPatched;
                if (!sSfwPatched || !ShortcutOn("servicefadewalk")) return r + " verdict: SETUP";
                if (sSfrLeft < 0f) return r + " verdict: WAIT";
                if (walked > 0) return r + " verdict: BROKEN";
                if (sSfrGone < 0f) return r + (sSfrMin - sSfrLeft < 2f ? " verdict: WAIT" : " verdict: BROKEN");
                return r + " verdict: FIXED";
            }
            catch (Exception e) { return "reaper " + what + ": error " + e.GetType().Name + " " + e.Message + " verdict: SETUP"; }
        }
    }
}
