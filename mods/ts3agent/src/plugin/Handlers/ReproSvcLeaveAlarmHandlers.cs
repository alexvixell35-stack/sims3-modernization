using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    public static partial class Handlers
    {
        static void RegisterReproSvcLeaveAlarm() { Dispatcher.Register("repro_svcleavealarm", ReproSvcLeaveAlarm); }

        // repro_svcleavealarm {} (repro svcleavealarm-forced, docs/12100): live mode on the active household's home lot. Makes a
        // new adult NPC Sim, hires her as the lot's maid with EA's MaidSituation(Maid.Instance, lot, worker, 0) constructor,
        // dismisses her with EA's MaidSituation.SetToLeave (state LeaveLot`1, as the player's "dismiss" does), then fires EA's
        // finish-alarm callback MaidSituation.TimeToFinish (the method the 2-6 h alarm of OnStartCleaning calls; CleanUp is the
        // only place that removes that alarm, so it still fires after a dismissal). EA's callback cleans the lot and replaces
        // the running LeaveLot with a new one (the leave restarts); the fix skips it. The switch is flipped by the repro's
        // patches steps, not here. Afterwards the step ends the situation (EA's EndService) and destroys the Sim.
        // Answer: {"line":"repro_svcleavealarm state=<child state> restarted=<true|false>", state, restarted}.
        static object ReproSvcLeaveAlarm(Args a)
        {
            RequireLive();
            Household hh = Household.ActiveHousehold;
            Lot lot = hh != null ? hh.LotHome : null;
            if (lot == null) throw new McpException("repro_svcleavealarm: no active home lot");
            if (Maid.Instance == null) throw new McpException("repro_svcleavealarm: no Maid service");
            MethodInfo finish = typeof(MaidSituation).GetMethod("TimeToFinish", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (finish == null) throw new McpException("repro_svcleavealarm: MaidSituation.TimeToFinish not found");
            Sim worker = Sim.MakeRandomSim(lot.GetCenterPosition(), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
            if (worker == null) throw new McpException("repro_svcleavealarm: the game made no Sim");
            Dictionary<string, object> r = Util.Obj();
            MaidSituation sit = null;
            try
            {
                sit = new MaidSituation(Maid.Instance, lot, worker, 0);
                sit.SetToLeave();
                Situation before = sit.Child;
                string state = before != null ? before.GetType().Name : "";
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sit, finish))();  // bind-ok: concrete; hooked, so Invoke would throw
                bool restarted = sit.Child != before;
                r["state"] = state;
                r["restarted"] = restarted;
                r["line"] = "repro_svcleavealarm state=" + state + " restarted=" + (restarted ? "true" : "false");
            }
            finally
            {
                try { if (sit != null && !sit.SituationExited) sit.EndService(); } catch (Exception) { }
                try { SimDescription sd = worker.SimDescription; worker.Destroy(); if (sd != null) sd.Dispose(); } catch (Exception) { }
            }
            return r;
        }
    }
}
