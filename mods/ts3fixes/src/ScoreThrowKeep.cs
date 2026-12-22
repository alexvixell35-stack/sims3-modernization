using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // docs/3204 scorethrowkeep (tuning kScoreThrowKeep, ON, EA bug fix). Autonomy.ScoreInteractionsForCommodity catches any
    //   exception of CalculateScoreAndAddToCandidates and calls RemoveInteractionForObject on the shared map (the lot's map,
    //   a Sim's map, an inventory map): one throw caused by one actor's state (a party scoring read of host.LotCurrent, a
    //   Household read in a social multiplier) takes the ad away from every Sim until the map is rebuilt, silently. Fix: the
    //   same loop; a throwing pair stays until it has thrown for two different actors or kStkMaxThrows times in all (then EA's
    //   removal). For the rest of the search it is skipped anyway (mHasBeenScored already holds it; the loop moves on).
    //   Records are capped (kStkMaxRecords, then cleared) and cleared on world quit. Counters [32848] throws, [32849] kept,
    //   [32850] removed by the rule, [32851] would (switch off: EA removed on the first throw what the rule keeps), [32852]
    //   records cleared at the cap.
    // Check: ScoreThrowKeepChecks.cs.
    public static partial class Fixes
    {
        const int kStkThrows = 32848, kStkKept = 32849, kStkRemoved = 32850, kStkWould = 32851, kStkCapped = 32852;
        const int kStkMaxThrows = 5, kStkMaxRecords = 2048;

        class StkRec { public ulong First; public bool Multi; public int Throws; }
        static readonly Dictionary<InteractionObjectPair, StkRec> sStkRecs = new Dictionary<InteractionObjectPair, StkRec>();

        static void ApplyScoreThrowKeep()
        {
            if (!ShortcutOn("scorethrowkeep")) return;
            if (Patch(typeof(AutonomyT), "ScoreInteractionsForCommodity", new Type[] { typeof(CommodityInteractionMap), typeof(CommodityKind) }, typeof(StkHook), "ScoreHook", "ScoreOrig"))
                World.OnWorldQuitEventHandler += delegate { sStkRecs.Clear(); };
        }

        // Pure: keep the pair after this throw? (EA: never.)
        internal static bool StkRule(bool multi, int throws)
        {
            return !multi && throws < kStkMaxThrows;
        }

        // One throw of pair iop for actor id: records it; true = keep the pair (the caller moves on), false = EA's removal.
        internal static bool StkKeep(InteractionObjectPair iop, ulong actor)
        {
            int[] c = PatchCounters();
            c[kStkThrows]++;
            if (sStkRecs.Count >= kStkMaxRecords) { sStkRecs.Clear(); c[kStkCapped]++; }
            StkRec r;
            if (!sStkRecs.TryGetValue(iop, out r)) { r = new StkRec(); r.First = actor; sStkRecs[iop] = r; }
            else if (r.First != actor) r.Multi = true;
            r.Throws++;
            if (!StkRule(r.Multi, r.Throws)) { sStkRecs.Remove(iop); c[kStkRemoved]++; return false; }
            if (!ShortcutOn("scorethrowkeep")) { sStkRecs.Remove(iop); c[kStkWould]++; return false; }
            c[kStkKept]++;
            return true;
        }

        internal delegate void StkScore(InteractionObjectPair iop);

        // EA's loop with the keep rule in its catch.
        internal static void StkLoop(CommodityInteractionMap map, CommodityKind ck, ulong actor, StkScore score)
        {
            List<InteractionObjectPair> list = map.InteractionsForCommodity(ck);
            if (list == null) return;
            int num = 0;
            while (num < list.Count)
            {
                InteractionObjectPair iop = list[num];
                try { score(iop); num++; }
                catch (ResetException) { throw; }
                catch (Exception)
                {
                    if (StkKeep(iop, actor)) num++;
                    else map.RemoveInteractionForObject(iop);
                }
            }
        }

        public class StkHook
        {
            public void ScoreHook(CommodityInteractionMap commodityInteractionMap, CommodityKind c)
            {
                AutonomyT a = (AutonomyT)(object)this;
                Sim s = a.Actor;
                ulong id = s != null && s.SimDescription != null ? s.SimDescription.SimDescriptionId : 0uL;
                StkLoop(commodityInteractionMap, c, id, a.CalculateScoreAndAddToCandidates);
            }
            public void ScoreOrig(CommodityInteractionMap commodityInteractionMap, CommodityKind c) { } // receives Autonomy.ScoreInteractionsForCommodity's body (unused while swapped; kept for the stub contract)
        }
    }
}
