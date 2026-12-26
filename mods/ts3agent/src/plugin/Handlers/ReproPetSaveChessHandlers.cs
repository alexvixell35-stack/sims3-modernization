using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;

namespace Ts3Agent
{
    // repro_petsavechess {mode: "arm" | "poll"} (repro-1221; forced repro petsavechess-forced, docs/2172).
    //   Builds EA's "pet save after a chess match" state on a real Grim Reaper situation (a Sim killed with kill_sim first):
    //   arm:  forgets the last firing and notes the graves the live GrimReaperSituations already hold, so only a reap after
    //         this step counts. Answer {"armed":true,"situations":N,"fires":0}.
    //   poll: fires once per arm, on the first GrimReaperSituation whose reap is done: its Worker is live, LastGraveCreated
    //         is a grave made after "arm" that holds the dead Sim, no chess and no pet save is pending, and the situation has
    //         left the reap (state Socializing, Leave or UseVendingMachine, the states ReapSoul's CheckIfEveryoneIsReaped
    //         callback picks). Then, as on EA's path: PetSavior is set as CheckAndSetPetSavior sets it on a won 10 percent
    //         roll (a pet in the world, else the active Sim; nothing reads it before Init's grave access) and EA's
    //         ClearChessData(Worker, 0) runs, the end of every chess match: it nulls LastGraveCreated and calls
    //         CheckIfEveryoneIsReaped, which enters PetSaveFromDeath with PetSavior set. Switch off: EA's Init throws on the
    //         null grave (caught here, "ea_threw": true; ts3fixes counts would-fix), and the step then does what the fix
    //         does (PetSavior = null, EA's CheckIfEveryoneIsReaped) so the reaper is not left on the lot. Switch on: the hook
    //         drops the pet save (fixed counted) and EA picks the next state.
    //   Answer {"fires":0|1,"sim":<dead Sim>,"savior":..,"state_before":..,"ea_threw":bool,"error":..,"state_after":..};
    //   fires 0 while no situation is ready (poll it with `until`). The switch is flipped by the repro's `patches` steps.
    public static partial class Handlers
    {
        static void RegisterReproPetSaveChess() { Dispatcher.Register("repro_petsavechess", ReproPetSaveChess); }

        static Dictionary<string, object> sPscLast;
        static readonly List<Urnstone> sPscOld = new List<Urnstone>();

        static string PscState(Situation s)
        {
            Situation leaf = s != null && s.Child != null ? s.Child : null;
            return leaf != null ? leaf.GetType().Name : "none";
        }

        static object ReproPetSaveChess(Args a)
        {
            RequireLive();
            string mode = a.Str("mode", "poll");
            List<GrimReaperSituation> sits = Situation.GetSituations<GrimReaperSituation>() ?? new List<GrimReaperSituation>();
            if (mode == "arm")
            {
                sPscLast = null;
                sPscOld.Clear();
                foreach (GrimReaperSituation g in sits) if (g.LastGraveCreated != null) sPscOld.Add(g.LastGraveCreated);
                Dictionary<string, object> ar = Util.Obj();
                ar["armed"] = true;
                ar["situations"] = sits.Count;
                ar["fires"] = 0;
                return ar;
            }
            if (mode != "poll") throw new McpException("repro_petsavechess: mode arm|poll");
            if (sPscLast != null) return sPscLast;
            Dictionary<string, object> r = Util.Obj();
            r["fires"] = 0;
            r["situations"] = sits.Count;
            foreach (GrimReaperSituation g in sits)
            {
                Sim w = g.Worker;
                Urnstone grave = g.LastGraveCreated;
                string st = PscState(g);
                r["state"] = st;
                if (w == null || w.HasBeenDestroyed || grave == null || sPscOld.Contains(grave) || grave.DeadSimsDescription == null) continue;
                if (g.ChessOpponent != null || g.PetSavior != null) continue;
                if (st != "Socializing" && st != "Leave" && st != "UseVendingMachine") continue;
                Sim savior = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != w && s.IsPet && !s.HasBeenDestroyed) { savior = s; break; }
                if (savior == null) savior = Util.ActiveSim();
                if (savior == null) throw new McpException("repro_petsavechess: no pet and no active Sim to stand in as the savior");
                r["fires"] = 1;
                r["sim"] = grave.DeadSimsDescription.FullName;
                r["savior"] = savior.FullName + (savior.IsPet ? " (pet)" : " (active Sim)");
                r["state_before"] = st;
                g.PetSavior = savior;
                bool threw = false;
                try { g.ClearChessData(w, 0f); }
                catch (Exception e)
                {
                    threw = true;
                    r["error"] = e.GetType().Name;
                    // EA's run would end here with the situation stuck in PetSaveFromDeath; recover as the fix does
                    try { g.PetSavior = null; g.CheckIfEveryoneIsReaped(w, 0f); }
                    catch (Exception e2) { r["recover_error"] = e2.GetType().Name; }
                }
                r["ea_threw"] = threw;
                r["state_after"] = PscState(g);
                r["savior_after"] = g.PetSavior != null;
                sPscLast = r;
                return r;
            }
            return r;
        }
    }
}
