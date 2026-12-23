namespace Ts3Fixes
{
    // simalarmstale harness check (docs/2410). Read-only, except "startup", which runs EA's HealthManager.Startup of the active Sim once.
    public static partial class Fixes
    {
        // SimAlarmStaleCheck run: a saved HealthManager / ActiveFireFighter / InventingSkill alarm handle whose alarm died with the Sim object is reset
        //   before EA's gated re-arm (NPC: simalarmstale, household: simalarmstalehh).
        //   Rows: handle set + no timer of this owner's callback -> stale; a timer of this owner's callback, an unset handle,
        //   an unreadable table or another owner's timer under the number -> as listed.
        //   off BROKEN = handle kept; on FIXED = reset.
        //   live: instantiated Sims with a HealthManager, how many hold a stale sick-check / incubation handle.
        //   result  counters 12900-12904
        public static object SimAlarmStaleCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "simalarmstale: reset 12900=" + c[12900] + ", reset hh 12901=" + c[12901] + ", hh left to EA 12902=" + c[12902]
                + ", seen off 12903=" + c[12903] + ", errors 12904=" + c[12904];
            if (what == "result") return counters;
            if (what == "startup")  // for the forced repro: EA's Startup, called directly because a hooked method can't be called by reflection
            {
                Sims3.Gameplay.Actors.Sim a = Sims3.Gameplay.Actors.Sim.ActiveActor;
                if (a == null || a.SimDescription == null || a.SimDescription.HealthManager == null) return "simalarmstale startup: no active Sim with a HealthManager";
                a.SimDescription.HealthManager.Startup();
                return "simalarmstale startup: called; " + counters;
            }
            if (what != "run") return "simalarmstale <run|result|startup>";
            bool on = ShortcutOn("simalarmstale"), onHh = ShortcutOn("simalarmstalehh");
            bool npc = SasDecide(on, onHh, false, true) == 1;
            bool hh = SasDecide(on, onHh, true, true) == 1;
            const string cb = "TimedSickCheck";
            bool rows = SasStale(true, true, new string[0], new bool[0], cb)                          // handle gone from the table
                && SasStale(true, true, new string[] { cb }, new bool[] { false }, cb)                // number reused by another owner
                && !SasStale(true, true, new string[] { cb }, new bool[] { true }, cb)                // pending: left to EA
                && !SasStale(false, true, new string[0], new bool[0], cb)                             // unset
                && !SasStale(true, false, new string[0], new bool[0], cb);                            // table unreadable
            bool control = SasDecide(on, onHh, false, false) != 0 || SasDecide(on, onHh, true, false) != 0 || !rows;
            int sims = 0, staleCheck = 0, staleInc = 0;
            if (sSasTimers != null && sSasSickCheck != null && sSasIncubation != null)
                foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
                {
                    Sims3.Gameplay.CAS.SimDescription d = s == null ? null : s.SimDescription;
                    Sims3.Gameplay.ActorSystems.HealthManager m = d == null ? null : d.HealthManager;
                    if (m == null) continue;
                    sims++;
                    if (SasHandleStale(m, sSasSickCheck, "TimedSickCheck")) staleCheck++;
                    if (SasHandleStale(m, sSasIncubation, "ActivateSickness")) staleInc++;
                }
            bool fixedAll = npc == on && hh == onHh;
            string verdict = control ? "UNEXPECTED" : !on && !onHh ? (npc || hh ? "UNEXPECTED" : "BROKEN") : (fixedAll ? "FIXED" : "UNEXPECTED");
            return "simalarmstale check (switch " + (on ? "on" : "off") + ", hh " + (onHh ? "on" : "off") + "): stale handle reset npc=" + npc + " household=" + hh
                + ", controls=" + control + "; live: " + sims + " Sims with a HealthManager, " + staleCheck + " stale sick-check, " + staleInc + " stale incubation; verdict: " + verdict + "; " + counters;
        }
    }
}
