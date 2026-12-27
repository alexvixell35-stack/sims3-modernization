using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // repro_takeariskscale {} (repro takeariskscale-forced, docs/2220). Test step: picks a townie career (a Sim in the world
    // with a household that is not the active one, with a boss if there is one), calls EA's Political.PoliticalTakeARisk 40
    // times (compiled calls, so the swapped method runs as from the Take a Risk tone) and reads after each what the game did:
    // promoted, the boss likes the Sim more, or less. Promotion flag, boss, co-workers and liking are put back.
    // Verdict BROKEN: all 40 failed (EA's 0-1 chances against a 1-100 draw). FIXED: good and bad outcomes both came up.
    public static partial class Handlers
    {
        static void RegisterReproTakeARisk() { Dispatcher.Register("repro_takeariskscale", ReproTakeARisk); }

        const int kRtrCalls = 40;  // with EA's chances 40 failures, or none, in a row cannot be luck (0.2^40; 0.8^40 = 0.0001)

        static object ReproTakeARisk(Args a)
        {
            RequireLive();
            Household act = Household.ActiveHousehold;
            if (act == null) throw new McpException("repro_takeariskscale: no active household");
            Career c = null;
            SimDescription spare = null;  // stands in as the boss when the picked career has none
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                SimDescription d = s.SimDescription;
                // a Sim without a household counts as a player's Sim in the fix (RiskHousehold), so it cannot show this switch
                if (d == null || !d.IsHuman || !d.IsValidDescription || s.IsSelectable || d.Household == null || d.Household == act || d.CareerManager == null) continue;
                Career own = d.CareerManager.OccupationAsCareer;
                if (own != null && own.OwnerDescription == d && (c == null || (c.Boss == null && own.Boss != null))) c = own;
            }
            if (c == null) throw new McpException("repro_takeariskscale: no townie with a career in the world");
            SimDescription owner = c.OwnerDescription, boss = c.Boss;
            if (boss == null)
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s.SimDescription != null && s.SimDescription != owner && s.SimDescription.IsHuman && s.SimDescription.IsValidDescription && s.SimDescription.Household != act) { spare = s.SimDescription; break; }
                if (spare == null) throw new McpException("repro_takeariskscale: nobody to stand in as the boss");
            }
            Relationship rel = owner.GetRelationship(boss ?? spare, true);
            if (rel == null || rel.LTR == null) throw new McpException("repro_takeariskscale: no relationship with the boss");
            bool promote = c.ShouldPromote;
            List<SimDescription> mates = c.Coworkers;
            float liking = rel.LTR.Liking;
            int research = 0, better = 0, worse = 0;
            try
            {
                c.Boss = boss ?? spare;
                c.Coworkers = new List<SimDescription>();
                for (int i = 0; i < kRtrCalls; i++)
                {
                    c.ShouldPromote = false;
                    rel.LTR.SetLiking(0f);
                    Political.PoliticalTakeARisk(c);
                    if (c.ShouldPromote) research++;
                    else if (rel.LTR.Liking > 0f) better++;
                    else if (rel.LTR.Liking < 0f) worse++;
                }
            }
            finally
            {
                c.Boss = boss;
                c.Coworkers = mates;
                c.ShouldPromote = promote;
                rel.LTR.SetLiking(liking);
            }
            Dictionary<string, object> r = Util.Obj();
            r["career"] = c.GetType().Name;
            r["own_boss"] = boss != null;
            r["line"] = "takeariskscale: " + kRtrCalls + " risks, promoted " + research + ", boss likes more " + better + ", boss likes less " + worse
                + "; verdict: " + (worse == kRtrCalls ? "BROKEN" : research + better > 0 && worse > 0 ? "FIXED" : "NOBUG");
            return r;
        }
    }
}
