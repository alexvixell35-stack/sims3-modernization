using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using Sims3.UI;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // piecachefacts (tuning kPieCacheFacts, ON by default, performance; docs/4405).
    //
    // [verified, decompiled InteractionDefinition<TActor,TTarget,TInteraction>.Test] every base Test calls
    // actor.Autonomy.UpdateCacheIfNeeded(target), which, outside an autonomy search (mUseCachedValues false), runs the private
    // Autonomy.CacheValuesToOptimizeTestFunctions(target): nine facts about the actor (on fire, baby coming, Neat, party guest,
    // grouping situation, scuba, fire near the actor on the target's lot, tomb room, the selected Sim's household list).
    // A pie build tests every interaction of the clicked object, so these nine facts are recomputed once per Test with the
    // same actor and target. EA's own searches (FindBestSocial, ScoreInteractionsOnObjects) compute them once and hold them.
    // Fix: inside one GameObject.OnPick (the synchronous pie build) a recompute for the same Autonomy and the same target
    // lot as the last one in that click is skipped: the fields still hold the values just computed. The first one in each
    // click, a different lot and anything outside a click run EA's method. The scope is dropped when the click returns.
    // The hooks go in only when the switch is on at load.
    //
    // Counters: [40050] recompute skipped, NPC actor, [40051] the same for a household or selected actor (the pie actor),
    // [40052] errors (also probe mismatches), [40053] would (switch off: a repeat recompute within one pie build).
    public static partial class Fixes
    {
        const int kPcfFixed = 40050, kPcfFixedHh = 40051, kPcfErrors = 40052, kPcfWould = 40053;
        static Dictionary<AutonomyT, object> sPcfLast;  // autonomy -> target lot of its last recompute; non-null only inside one click
        static int sPcfDepth;
        static readonly object sPcfNoLot = new object();

        static void ApplyPieCacheFacts()
        {
            if (!ShortcutOn("piecachefacts")) return;
            if (!Patch(typeof(GameObject), "OnPick", new Type[] { typeof(UIMouseEventArgs), typeof(GameObjectHit) }, typeof(PcfPickHook), "PickHook", "PickOrig")) return;
            Patch(typeof(AutonomyT), "CacheValuesToOptimizeTestFunctions", new Type[] { typeof(IGameObject) }, typeof(PcfCacheHook), "CacheHook", "CacheOrig");
        }

        internal static void PcfBegin() { if (sPcfDepth++ == 0) sPcfLast = new Dictionary<AutonomyT, object>(); }
        internal static void PcfEnd() { if (--sPcfDepth <= 0) { sPcfDepth = 0; sPcfLast = null; } }

        // Pure (also used by the check): may this recompute be skipped? Only a repeat for the same target lot in one click.
        internal static bool PcfSkip(bool inScope, bool seen, bool sameLot) { return inScope && seen && sameLot; }

        public class PcfPickHook
        {
            public void PickHook(UIMouseEventArgs eventArgs, GameObjectHit gameObjectHit)
            {
                PcfBegin();
                try { PickOrig(eventArgs, gameObjectHit); }
                finally { PcfEnd(); }
            }
            public void PickOrig(UIMouseEventArgs eventArgs, GameObjectHit gameObjectHit) { } // the original
        }

        public class PcfCacheHook
        {
            public void CacheHook(IGameObject obj)
            {
                Dictionary<AutonomyT, object> last = sPcfLast;
                AutonomyT self = (AutonomyT)(object)this;
                if (last == null) { CacheOrig(obj); return; }
                object lot = (obj != null ? (object)obj.LotCurrent : null) ?? sPcfNoLot;
                object prev;
                bool seen = last.TryGetValue(self, out prev);
                if (PcfSkip(true, seen, seen && prev == lot))
                {
                    if (ShortcutOn("piecachefacts"))
                    {
                        PatchCounters()[IsPlayerSim(self.Actor) ? kPcfFixedHh : kPcfFixed]++;
                        return;
                    }
                    PatchCounters()[kPcfWould]++;
                }
                CacheOrig(obj);
                last[self] = lot;
            }
            public void CacheOrig(IGameObject obj) { } // the original
        }

        static readonly string[] kPcfFields = { "IsOnFire", "BabyIsComing", "IsNeat", "IsGuestAtAParty", "ActorsGroupSituation", "IsActorScubaDiving", "IsFireOnLot", "IsActorInTombRoom", "CachedSimHouseholdMembers" };

        static object[] PcfSnapshot(AutonomyT a)
        {
            object[] v = new object[kPcfFields.Length];
            for (int i = 0; i < kPcfFields.Length; i++)
            {
                FieldInfo f = typeof(AutonomyT).GetField(kPcfFields[i], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                v[i] = f != null ? f.GetValue(a) : null;
            }
            return v;
        }

        // The pie build of a click on target by actor without the UI (the repro's trigger): EA's GetAllInteractionsForActor and
        // each pair's Test as PieMenu.TestAndBringUpPieMenu runs it, inside one click scope. The nine facts held at the end are
        // then compared with a fresh EA recompute outside the scope; a difference counts as a mismatch (error).
        // Returns "pairs P, facts mismatched M".
        public static string PieCacheFactsProbe(Sim actor, IGameObject target)
        {
            int pairs = 0;
            PcfBegin();
            try
            {
                List<InteractionObjectPair> list = target.GetAllInteractionsForActor(actor);
                pairs = list.Count;
                foreach (InteractionObjectPair p in list)
                {
                    InteractionInstanceParameters ip = new InteractionInstanceParameters(p, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected),
                        AutonomySearchType.None, InteractionFlags.UserDirected, new GameObjectHit(GameObjectHitType.Object), null, false);
                    GreyedOutTooltipCallback cb = null;
                    try { p.InteractionDefinition.Test(ref ip, ref cb); }
                    catch (ResetException) { throw; }
                    catch (Exception) { }
                }
            }
            finally { PcfEnd(); }
            object[] held = PcfSnapshot(actor.Autonomy);
            actor.Autonomy.UpdateCacheIfNeeded(target);  // EA's recompute (outside any scope)
            object[] fresh = PcfSnapshot(actor.Autonomy);
            int mismatches = 0;
            for (int i = 0; i < held.Length; i++) if (!Equals(held[i], fresh[i])) mismatches++;
            if (mismatches > 0) PatchCounters()[kPcfErrors] += mismatches;
            return "pairs " + pairs + ", facts mismatched " + mismatches;
        }

        // PieCacheFactsCheck run|result (docs/4405). Read-only.
        public static object PieCacheFactsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("piecachefacts");
            string line = "piecachefacts result (switch " + (on ? "on" : "off") + "): would 40053=" + c[kPcfWould] + ", fixed 40050=" + c[kPcfFixed]
                + ", fixed hh 40051=" + c[kPcfFixedHh] + ", errors 40052=" + c[kPcfErrors];
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "piecachefacts <run|result>";
            bool rows = PcfSkip(true, true, true) && !PcfSkip(false, true, true) && !PcfSkip(true, false, false) && !PcfSkip(true, true, false);
            return "piecachefacts check: rows=" + rows + ", scope depth " + sPcfDepth + ", fields " + kPcfFields.Length + "; " + line;
        }
    }
}
