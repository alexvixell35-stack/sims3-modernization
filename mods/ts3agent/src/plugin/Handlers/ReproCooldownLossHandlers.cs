using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CelebritySystem;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // repro_cooldownloss {kind: "convention" | "deflect"} (repro-1221; forced repros conventioncooldown-forced, deflectcooldown-forced).
    //   Builds the "cooldown alarm lost with the Sim object" state with EA's own methods only, on a fresh NPC (not in the
    //   active household, so the hh switches do not gate it):
    //   1. Sim.MakeRandomSim (adult) 6 m from the active Sim.
    //   2. convention: AcquireOccupation(FortuneTeller) then FortuneTellerCareer.OnConventionCompleted(Good, 0), which sets the
    //      saved flag mPsychicConventionOnCooldown and adds its 2-day clearing alarm with OwnerSim.AddAlarm.
    //      deflect: CelebrityManager.SetDeflectScandalCooldown(600), which keeps the handle of a Sim-owned alarm.
    //   3. Sim.Destroy + SimDescription.Instantiate at the same spot: AlarmManager.OnDispose drops the old Sim object's alarms,
    //      as GameStates.ImportTravellingHousehold does on the return from a trip. The flag / handle outlives it.
    //   4. Reads EA's getter once (PsychicConventionOnCooldown / CanDeflectScandal); ts3fixes' hook judges it there.
    //   Answer: {"kind":..,"sim":..,"career":..,"before":true,"recreated":true,"stale_read":<EA getter after re-creation>}.
    //   before = the cooldown was set before the re-creation (else the repro is hollow). The switch itself is flipped by the
    //   repro's `patches` steps, never here. The NPC is destroyed at the end (its description stays, as for any NPC).
    public static partial class Handlers
    {
        static void RegisterReproCooldownLoss() { Dispatcher.Register("repro_cooldownloss", ReproCooldownLoss); }

        static object ReproCooldownLoss(Args a)
        {
            RequireLive();
            string kind = a.Str("kind", "convention");
            if (kind != "convention" && kind != "deflect") throw new McpException("repro_cooldownloss: kind convention|deflect");
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_cooldownloss: no active Sim");
            Dictionary<string, object> r = Util.Obj();
            r["kind"] = kind;
            Sim s = Sim.MakeRandomSim(me.Position + new Vector3(6f, 0f, 6f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
            if (s == null) throw new McpException("repro_cooldownloss: the game made no Sim");
            SimDescription d = s.SimDescription;
            r["sim"] = s.FullName;
            try
            {
                bool before;
                FortuneTellerCareer teller = null;
                if (kind == "convention")
                {
                    Career st = CareerManager.GetStaticCareer(OccupationNames.FortuneTeller);
                    if (st == null) throw new McpException("repro_cooldownloss: no Fortune Teller career (Showtime needed)");
                    bool place = st.Locations != null && st.Locations.Count > 0;
                    if (place)
                    {
                        d.AcquireOccupation(new AcquireOccupationParameters(st.Locations[0], false, false));
                        teller = d.Occupation as FortuneTellerCareer;
                    }
                    else
                    {
                        // SIMULATED: no workplace in this town. EA's own copy of the career with this Sim as its owner (as CareerManager.TryGetNewCareer
                        // makes it); it is not put in her CareerManager, whose code wants a workplace. The flag, the alarm and the getter need only the owner.
                        teller = st.Clone() as FortuneTellerCareer;
                        if (teller != null) teller.OwnerDescription = d;
                    }
                    r["workplace"] = place;
                    FortuneTellerCareer ft = teller;
                    r["career"] = ft != null ? ft.GetType().Name : "none";
                    if (ft == null) throw new McpException("repro_cooldownloss: the game gave no FortuneTellerCareer");
                    ft.OnConventionCompleted(FortuneTellerCareer.FortuneTellerEventQuality.Good, 0);
                    before = ft.PsychicConventionOnCooldown;
                }
                else
                {
                    if (d.CelebrityManager == null) throw new McpException("repro_cooldownloss: no CelebrityManager (Late Night needed)");
                    r["career"] = "none";
                    d.CelebrityManager.SetDeflectScandalCooldown(600f);
                    before = !d.CelebrityManager.CanDeflectScandal();
                }
                r["before"] = before;
                Vector3 p = s.Position;
                // Sim.Dispose (which drops the alarms and unsets CreatedSim) runs only after this script yields.
                Sim old = s;
                s.Destroy();
                int waited = 0;
                while (!old.HasBeenDestroyed && waited < 120) { Sims3.SimIFace.Simulator.Sleep(0); waited++; }
                r["old_gone"] = old.HasBeenDestroyed;
                if (!old.HasBeenDestroyed) throw new McpException("repro_cooldownloss: the old Sim object is still there after " + waited + " ticks");
                s = d.Instantiate(p);
                r["recreated"] = s != null;
                if (kind == "convention")
                {
                    bool stale = teller.PsychicConventionOnCooldown;
                    r["stale_read"] = stale;
                    r["line"] = "convention cooldown: set " + before + ", new Sim object " + (s != null && s != old) + ", still greyed " + stale;
                }
                else r["stale_read"] = !d.CelebrityManager.CanDeflectScandal();
                return r;
            }
            finally
            {
                if (s != null && !s.HasBeenDestroyed) s.Destroy();
            }
        }
    }
}
