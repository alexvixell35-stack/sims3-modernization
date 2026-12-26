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
    //   same loop; a throwing pair stays until it has thrown for two different actors or kStkqMaxThrows times in all (then EA's
    //   removal). For the rest of the search it is skipped anyway (mHasBeenScored already holds it; the loop moves on).
    //   Records are capped (kStkqMaxRecords, then cleared) and cleared on world quit. Counters [32848] throws, [32849] kept,
    //   [32850] removed by the rule, [32851] would (switch off: EA removed on the first throw what the rule keeps), [32852]
    //   records cleared at the cap.
    // Check: ScoreThrowKeepChecks.cs.
    public static partial class Fixes
    {
        const int kStkqThrows = 32848, kStkqKept = 32849, kStkqRemoved = 32850, kStkqWould = 32851, kStkqCapped = 32852;
        const int kStkqMaxThrows = 5, kStkqMaxRecords = 2048;

        class StkqRec { public ulong First; public bool Multi; public int Throws; }
        static readonly Dictionary<InteractionObjectPair, StkqRec> sStkqRecs = new Dictionary<InteractionObjectPair, StkqRec>();

        static void ApplyScoreThrowKeep()
        {
            if (!ShortcutOn("scorethrowkeep")) return;
            if (Patch(typeof(AutonomyT), "ScoreInteractionsForCommodity", new Type[] { typeof(CommodityInteractionMap), typeof(CommodityKind) }, typeof(StkqHook), "ScoreHook", "ScoreOrig"))
                World.OnWorldQuitEventHandler += delegate { sStkqRecs.Clear(); };
        }

        // Pure: keep the pair after this throw? (EA: never.)
        internal static bool StkqRule(bool multi, int throws)
        {
            return !multi && throws < kStkqMaxThrows;
        }

        // One throw of pair iop for actor id: records it; true = keep the pair (the caller moves on), false = EA's removal.
        internal static bool StkqKeep(InteractionObjectPair iop, ulong actor)
        {
            int[] c = PatchCounters();
            c[kStkqThrows]++;
            if (sStkqRecs.Count >= kStkqMaxRecords) { sStkqRecs.Clear(); c[kStkqCapped]++; }
            StkqRec r;
            if (!sStkqRecs.TryGetValue(iop, out r)) { r = new StkqRec(); r.First = actor; sStkqRecs[iop] = r; }
            else if (r.First != actor) r.Multi = true;
            r.Throws++;
            if (!StkqRule(r.Multi, r.Throws)) { sStkqRecs.Remove(iop); c[kStkqRemoved]++; return false; }
            if (!ShortcutOn("scorethrowkeep")) { sStkqRecs.Remove(iop); c[kStkqWould]++; return false; }
            c[kStkqKept]++;
            return true;
        }

        internal delegate void StkqScore(InteractionObjectPair iop);

        // EA's loop with the keep rule in its catch.
        internal static void StkqLoop(CommodityInteractionMap map, CommodityKind ck, ulong actor, StkqScore score)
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
                    if (StkqKeep(iop, actor)) num++;
                    else map.RemoveInteractionForObject(iop);
                }
            }
        }

        public class StkqHook
        {
            public void ScoreHook(CommodityInteractionMap commodityInteractionMap, CommodityKind c)
            {
                AutonomyT a = (AutonomyT)(object)this;
                Sim s = a.Actor;
                ulong id = s != null && s.SimDescription != null ? s.SimDescription.SimDescriptionId : 0uL;
                StkqLoop(commodityInteractionMap, c, id, a.CalculateScoreAndAddToCandidates);
            }
            public void ScoreOrig(CommodityInteractionMap commodityInteractionMap, CommodityKind c) { } // receives Autonomy.ScoreInteractionsForCommodity's body (unused while swapped; kept for the stub contract)
        }
    }
}
