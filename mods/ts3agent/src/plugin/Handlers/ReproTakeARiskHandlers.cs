using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // repro_takeariskscale {} (repro takeariskscale-forced, docs/2220). Test step: picks the nearest townie career (a Sim in
    // the world, not of the active household, not selectable, with a Career), calls EA's Political.PoliticalTakeARisk(career)
    // once (a compiled call, so the swapped method runs as from the Take a Risk tone) and puts the career's ShouldPromote back.
    // The outcome's liking change stays (test session). Answer: {owner, career, promote_restored}. takeariskscale off: EA's
    // 0-1 comparison (would 16253); on: the draw is compared with the scaled chances (scaled 12100).
    public static partial class Handlers
    {
        static void RegisterReproTakeARisk() { Dispatcher.Register("repro_takeariskscale", ReproTakeARisk); }

        static object ReproTakeARisk(Args a)
        {
            RequireLive();
            Household act = Household.ActiveHousehold;
            Career c = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                SimDescription d = s.SimDescription;
                if (d == null || s.IsSelectable || (act != null && d.Household == act) || d.CareerManager == null) continue;
                c = d.CareerManager.OccupationAsCareer;
                if (c != null) break;
            }
            if (c == null) throw new McpException("repro_takeariskscale: no townie with a career in the world");
            bool promote = c.ShouldPromote;
            try { Political.PoliticalTakeARisk(c); }
            finally { c.ShouldPromote = promote; }
            Dictionary<string, object> r = Util.Obj();
            r["owner"] = c.OwnerDescription.FullName;
            r["career"] = c.GetType().Name;
            r["promote_restored"] = true;
            return r;
        }
    }
}
