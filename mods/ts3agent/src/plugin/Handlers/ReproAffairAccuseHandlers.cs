using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // repro_affairaccuse (repro-1221; forced repro affairaccuse-forced). No args.
    //   Builds the "affair over, Cheating mark left" state with EA's own methods only, on three fresh NPCs (no household change):
    //   1. Sim.MakeRandomSim x3 (young adults) 5-7 m from the active Sim (same lot as each other); StoneHearted / NoJealousy
    //      are removed first (EA's RegisterToAccuseCheatingSim skips such couples).
    //   2. A-B LongTermRelationship.ForceChangeState(Partner): EA's UpdateRomanceVisibilityForBrandNewRomance makes the
    //      RomanceVisibilityState (Virtuous both ways).
    //   3. A-C ForceChangeState(Partner): EA's UpdateRomanceStateIfSimIsCheating(A) calls SetRomanceToCheating on A-B, which
    //      marks A's direction Cheating and adds the kEventSimMovedToLotOfType listeners on A and B.
    //   4. A-C ForceChangeState(Friend): the affair ends; EA never clears A-B's Cheating mark.
    //   5. EventTracker.SendEvent(GuidEvent<CommercialLotSubType>(kEventSimMovedToLotOfType, A, ..)), as Sim does on a lot
    //      move: EA's CheckIfCoupleNeedsToAccuseEachOther fires (ts3fixes' hook judges it there).
    //   Answer: {"a":..,"b":..,"c":..,"cheating":true,"armed":true,"affair_over":true,"fired":true}. cheating = A-B has a
    //   Cheating direction before the event, armed = EA's listener fields are set (else the repro is hollow). The switch is
    //   flipped by the repro's `patches` steps, never here. The three NPCs are destroyed at the end.
    public static partial class Handlers
    {
        static void RegisterReproAffairAccuse() { Dispatcher.Register("repro_affairaccuse", ReproAffairAccuse); }

        static object ReproAffairAccuse(Args a)
        {
            RequireLive();
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_affairaccuse: no active Sim");
            Dictionary<string, object> r = Util.Obj();
            List<Sim> made = new List<Sim>();
            try
            {
                Sim sa = Sim.MakeRandomSim(me.Position + new Vector3(5f, 0f, 5f), CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Male);
                if (sa != null) made.Add(sa);
                Sim sb = Sim.MakeRandomSim(me.Position + new Vector3(6f, 0f, 5f), CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
                if (sb != null) made.Add(sb);
                Sim sc = Sim.MakeRandomSim(me.Position + new Vector3(7f, 0f, 5f), CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
                if (sc != null) made.Add(sc);
                if (sa == null || sb == null || sc == null) throw new McpException("repro_affairaccuse: the game made no Sim");
                r["a"] = sa.FullName; r["b"] = sb.FullName; r["c"] = sc.FullName;
                foreach (Sim s in made)
                {
                    if (s.TraitManager.HasElement(TraitNames.StoneHearted)) s.TraitManager.RemoveElement(TraitNames.StoneHearted);
                    if (s.TraitManager.HasElement(TraitNames.NoJealousy)) s.TraitManager.RemoveElement(TraitNames.NoJealousy);
                }
                Relationship ab = Relationship.Get(sa.SimDescription, sb.SimDescription, true);
                ab.LTR.ForceChangeState(LongTermRelationshipTypes.Partner);
                Relationship ac = Relationship.Get(sa.SimDescription, sc.SimDescription, true);
                ac.LTR.ForceChangeState(LongTermRelationshipTypes.Partner);
                ac.LTR.ForceChangeState(LongTermRelationshipTypes.Friend);
                LTRData dac = LTRData.Get(ac.LTR.CurrentLTR);
                r["affair_over"] = dac == null || !dac.IsRomantic;
                const BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                object rvs = typeof(Relationship).GetField("RomanceVisibilityState", inst).GetValue(ab);
                bool cheating = false, armed = false;
                if (rvs != null)
                {
                    Type t = rvs.GetType();
                    cheating = Convert.ToInt32(t.GetField("mSimAToSimB", inst).GetValue(rvs)) == 2
                        || Convert.ToInt32(t.GetField("mSimBToSimA", inst).GetValue(rvs)) == 2;  // RomanceVisibilityStateType.Cheating
                    armed = t.GetField("mSimAChangedLotListener", inst).GetValue(rvs) != null
                        && t.GetField("mSimBChangedLotListener", inst).GetValue(rvs) != null;
                }
                r["cheating"] = cheating;
                r["armed"] = armed;
                CommercialLotSubType sub = sa.LotCurrent != null ? sa.LotCurrent.CommercialLotSubType : default(CommercialLotSubType);
                EventTracker.SendEvent(new GuidEvent<CommercialLotSubType>(EventTypeId.kEventSimMovedToLotOfType, sa, sub));
                r["fired"] = true;
                return r;
            }
            finally
            {
                foreach (Sim s in made) if (s != null && !s.HasBeenDestroyed) s.Destroy();
            }
        }
    }
}
