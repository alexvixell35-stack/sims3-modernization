using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // repro_ltrtraitmult {change?: -10} (repro-1221; forced repro ltrtraitmult-forced).
    //   Builds "a Nurturing adult loses liking with a child" with EA's own methods, on fresh NPCs (not in the active household,
    //   so the ltrtraitmult scope, not ltrtraitmulthh, decides):
    //   1. Sim.MakeRandomSim adult + child 5-6 m from the active Sim; the adult gets EA's TraitManager.AddElement(Nurturing).
    //   2. Relationship.Get(adult, child, create) and one EA LongTermRelationship.UpdateLiking(change) (a loss by default):
    //      EA's CheckForTraitSpecificMultiplers applies the Nurturing gain multiplier to the loss as well; ts3fixes' hook
    //      judges that change there (off: would-fix, on: corrected).
    //   3. Both Sims are destroyed (their descriptions stay, as for any NPC).
    //   Answer {"nurturing":<adult has the trait>,"kid":<child is TeenOrBelow>,"before":..,"after":..,"called":true}.
    //   The switches are flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproLtrTraitMult() { Dispatcher.Register("repro_ltrtraitmult", ReproLtrTraitMult); }

        const ulong kRltNurturing = 15630868647917566385uL;  // EA's CheckForTraitSpecificMultiplers constant (Nurturing)

        static object ReproLtrTraitMult(Args a)
        {
            RequireLive();
            float change = (float)a.Double("change", -10.0);
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_ltrtraitmult: no active Sim");
            Dictionary<string, object> r = Util.Obj();
            Sim adult = null, kid = null;
            try
            {
                adult = Sim.MakeRandomSim(me.Position + new Vector3(5f, 0f, 5f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
                kid = Sim.MakeRandomSim(me.Position + new Vector3(6f, 0f, 5f), CASAgeGenderFlags.Child, CASAgeGenderFlags.Male);
                if (adult == null || kid == null) throw new McpException("repro_ltrtraitmult: the game made no Sim");
                SimDescription ad = adult.SimDescription, kd = kid.SimDescription;
                if (!ad.HasTrait(kRltNurturing)) ad.TraitManager.AddElement((TraitNames)kRltNurturing);
                r["nurturing"] = ad.HasTrait(kRltNurturing);
                r["kid"] = kd.TeenOrBelow;
                Relationship rel = Relationship.Get(ad, kd, true);
                if (rel == null || rel.LTR == null) throw new McpException("repro_ltrtraitmult: no relationship");
                r["before"] = Math.Round(rel.LTR.Liking, 3);
                rel.LTR.UpdateLiking(change);
                r["after"] = Math.Round(rel.LTR.Liking, 3);
                r["called"] = true;
                return r;
            }
            finally
            {
                if (adult != null && !adult.HasBeenDestroyed) adult.Destroy();
                if (kid != null && !kid.HasBeenDestroyed) kid.Destroy();
            }
        }
    }
}
