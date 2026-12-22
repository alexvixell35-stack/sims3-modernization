using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // docs/3203: the Insane trait's random-action pass (Autonomy.TestInsaneAutonomy), three switches on one hook.
    //
    // insanepick (tuning kInsanePick, ON, performance beyond EA). EA copies every pair of the lot map and the actor's inventory
    //   map into a new list (one entry per advertised commodity: thousands on a furnished lot, more on the world lot) on every
    //   autonomy pass of an idle Insane Sim, then List.Remove's (O(n)) each failed try. The rewrite draws the same weighted
    //   entry (a random index over the summed list counts, walked in place, no copy) and skips pairs already tried this pass
    //   (EA's Remove drops one copy only, so a pair advertising several commodities could be tried again). Same Test, same
    //   push, same 'chances' tuning; a throwing pair leaves the maps as in EA, guarded for a null lot (EA's catch reads
    //   lotCurrent.Map with lotCurrent null when the pair came from the inventory). Counters [32832] passes, [32833] would
    //   (switch off), [32834] errors (EA's body runs instead), [32835] tries, [32836] null-lot throws guarded.
    // insanelocallot (tuning kInsaneLocalLot, ON, EA intent). EA uses mActor.LotCurrent; on a street or unlotted park that is
    //   the world lot, so the random action can be any world-lot object in town (long routes). Normal local autonomy
    //   (ScoreInteractionsForLocalAutonomy) uses FindClosestLotForLocalAutonomy() there; this does the same (no closest lot:
    //   no random action this pass, normal autonomy runs). An explicit override lot is kept. Counters [32837] world lot
    //   replaced, [32838] would (off).
    // insanefallback (tuning kInsaneFallback, ON, EA intent, behaviour change). kInsaneTraitChancesToTestRandomInteraction's
    //   TunableComment describes a fallback after the random tries fail ("choosing a random commodity to find the best action
    //   of") that the code never had: it returns false and normal autonomy runs. Built: a random commodity with candidates on
    //   the lot, then EA's FindBestActionForCommodityOnLot (prioritizeDistance false) and EA's push. Nothing found: the
    //   scoring table is allocated again and normal autonomy runs as before. Risk: Insane Sims act noticeably more at random
    //   (the trait's description). Counters [32839] fallback searches, [32840] found, [32841] would (off), [32842] errors.
    // Check: InsaneRandomChecks.cs.
    public static partial class Fixes
    {
        const int kInPass = 32832, kInWould = 32833, kInErrors = 32834, kInTries = 32835, kInNullLot = 32836, kIlReplaced = 32837,
            kIlWould = 32838, kIfRuns = 32839, kIfFound = 32840, kIfWould = 32841, kIfErrors = 32842;
        const BindingFlags kInAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static FieldInfo sInOverride, sInUseCached, sInScored, sInMapTable, sInForce;
        // Called through Bind, never Invoke: other hooks swap these methods (AutShadow: ConsiderPerformingAutonomousAction;
        // tombfogcache: CacheValuesToOptimizeTestFunctions), and Invoke on a swapped method throws TargetException.
        delegate void InCacheFn(IGameObject obj);
        delegate bool InConsiderFn(InteractionInstance best);
        delegate bool InTestFn(CommodityKind c, bool addToQueue);
        static MethodInfo sInCache, sInConsider, sInClosest, sInAlloc;

        static void ApplyInsaneRandom()
        {
            if (!ShortcutOn("insanepick") && !ShortcutOn("insanelocallot") && !ShortcutOn("insanefallback")) return;
            Type at = typeof(AutonomyT);
            sInOverride = at.GetField("mOverriddenLocalAutonomyLot", kInAll);
            sInUseCached = at.GetField("mUseCachedValues", kInAll);
            sInScored = at.GetField("mHasBeenScored", kInAll);
            sInForce = at.GetField("mForceRunLocalAutonomy", kInAll);
            sInMapTable = typeof(CommodityInteractionMap).GetField("mTable", kInAll);
            sInCache = at.GetMethod("CacheValuesToOptimizeTestFunctions", kInAll, null, new Type[] { typeof(IGameObject) }, null);
            sInConsider = at.GetMethod("ConsiderPerformingAutonomousAction", kInAll, null, new Type[] { typeof(InteractionInstance) }, null);
            sInClosest = at.GetMethod("FindClosestLotForLocalAutonomy", kInAll, null, Type.EmptyTypes, null);
            Type ct = at.GetNestedType("InteractionCheckTable", kInAll);
            sInAlloc = ct == null ? null : ct.GetMethod("Allocate", kInAll, null, Type.EmptyTypes, null);
            if (sInForce == null || sInOverride == null || sInUseCached == null || sInScored == null || sInMapTable == null || sInCache == null || sInConsider == null || sInClosest == null || sInAlloc == null)
            {
                AppliedLog().Add("InsaneRandom: an Autonomy member is missing, insanepick/insanelocallot/insanefallback not patched");
                return;
            }
            Patch(at, "TestInsaneAutonomy", new Type[] { typeof(CommodityKind), typeof(bool) }, typeof(InsHook), "TestHook", "TestOrig");
        }

        // EA's entry conditions for the random pass (TestInsaneAutonomy's first test).
        static bool InPre(AutonomyT aut)
        {
            Sim s = aut.Actor;
            return s != null && s.Conversation == null && !s.BuffManager.HasDebuff() && s.InteractionQueue.IsInteractionQueueEmpty() && aut.ShouldRunLocalAutonomy;
        }

        // Pure: the lot the random pass uses. eaLot = override ?? LotCurrent. 0 = EA's lot, 1 = the closest local-autonomy lot.
        internal static int InLotRule(bool hasOverride, bool eaLotIsWorld, bool on)
        {
            return on && !hasOverride && eaLotIsWorld ? 1 : 0;
        }

        // The lot for the pass (insanelocallot); counts. May return null (EA: no lot, inventory only; ours: no closest lot).
        internal static Lot InPickLot(AutonomyT aut, Lot current)
        {
            Lot over = (Lot)sInOverride.GetValue(aut);
            Lot ea = over ?? current;
            bool world = ea != null && ea.IsWorldLot;
            if (InLotRule(over != null, world, true) == 0) return ea;
            int[] c = PatchCounters();
            if (!ShortcutOn("insanelocallot")) { c[kIlWould]++; return ea; }
            c[kIlReplaced]++;
            return (Lot)sInClosest.Invoke(aut, null);
        }

        // Pure: entry index -> (list, offset) over list counts; -1 when out of range.
        internal static int InLocate(int[] counts, int r, out int offset)
        {
            for (int i = 0; i < counts.Length; i++)
            {
                if (r < counts[i]) { offset = r; return i; }
                r -= counts[i];
            }
            offset = -1;
            return -1;
        }

        // The insanepick rewrite: true = an action passed (pushed when addToQueue).
        static bool InRewrite(AutonomyT aut, Lot lot, bool addToQueue)
        {
            Sim actor = aut.Actor;
            int[] c = PatchCounters();
            List<List<InteractionObjectPair>> lists = new List<List<InteractionObjectPair>>();
            if (lot != null) foreach (List<InteractionObjectPair> l in lot.Map.Interactions) if (l.Count > 0) lists.Add(l);
            CommodityInteractionMap inv = actor.Inventory != null ? actor.Inventory.CommodityInteractionMap : null;
            if (inv != null) foreach (List<InteractionObjectPair> l in inv.Interactions) if (l.Count > 0) lists.Add(l);
            int[] counts = new int[lists.Count];
            int total = 0;
            for (int i = 0; i < counts.Length; i++) { counts[i] = lists[i].Count; total += counts[i]; }
            List<InteractionObjectPair> tried = new List<InteractionObjectPair>();
            float chances = TraitTuning.InsaneTraitChancesToTestRandomInteraction;
            int num = 0, draws = 0;
            sInUseCached.SetValue(aut, true);
            try
            {
                ((InCacheFn)Bind(typeof(InCacheFn), aut, sInCache))(actor);
                while (num < chances && total > 0 && draws < 4 * (int)chances + 8)
                {
                    draws++;
                    int off, li = InLocate(counts, RandomUtil.GetInt(total - 1), out off);
                    if (li < 0 || off >= lists[li].Count) continue; // a list shrank under us (a throw removed a pair)
                    InteractionObjectPair iop = lists[li][off];
                    if (iop == null || tried.Contains(iop)) continue;
                    tried.Add(iop);
                    c[kInTries]++;
                    InteractionInstanceParameters p = new InteractionInstanceParameters(iop, actor, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    GreyedOutTooltipCallback tip = null;
                    try
                    {
                        if (IUtil.IsPass(iop.InteractionDefinition.Test(ref p, ref tip)))
                        {
                            if (addToQueue) ((InConsiderFn)Bind(typeof(InConsiderFn), aut, sInConsider))(iop.InteractionDefinition.CreateInstanceFromParameters(ref p));
                            return true;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception)
                    {
                        if (lot != null) lot.Map.RemoveInteractionForObject(iop); else c[kInNullLot]++;
                        if (inv != null) inv.RemoveInteractionForObject(iop);
                    }
                    num++;
                }
            }
            finally { sInUseCached.SetValue(aut, false); }
            return false;
        }

        // The insanefallback: a random commodity with candidates on the lot, then EA's best action for it. Public for the check.
        public static bool InFallback(AutonomyT aut, Lot lot, bool addToQueue)
        {
            int[] c = PatchCounters();
            if (lot == null) return false;
            if (!ShortcutOn("insanefallback")) { c[kIfWould]++; return false; }
            // EA's search by commodity ends with the force flag off and the lot override empty. RunAutonomy's normal pass comes after a
            // failed fallback and reads both: put them back as they were.
            object force = sInForce.GetValue(aut), over = sInOverride.GetValue(aut);
            try
            {
                IDictionary table = sInMapTable.GetValue(lot.Map) as IDictionary;
                List<ulong> keys = new List<ulong>();
                if (table != null) foreach (DictionaryEntry e in table) { IList l = e.Value as IList; if (l != null && l.Count > 0) keys.Add((ulong)e.Key); }
                if (keys.Count == 0) return false;
                CommodityKind ck = (CommodityKind)keys[RandomUtil.GetInt(keys.Count - 1)];
                c[kIfRuns]++;
                InteractionInstance best = aut.FindBestActionForCommodityOnLot(ck, lot, false, AutonomySearchType.Autonomy);
                if (best == null)
                {
                    // EA's FindBestAction ended with ClearScoring: give RunAutonomy's normal pass its table back
                    if (sInScored.GetValue(aut) == null) sInScored.SetValue(aut, sInAlloc.Invoke(null, null));
                    return false;
                }
                c[kIfFound]++;
                if (addToQueue) ((InConsiderFn)Bind(typeof(InConsiderFn), aut, sInConsider))(best);
                return true;
            }
            catch (ResetException) { throw; }
            catch (TargetInvocationException e) { if (e.InnerException is ResetException) throw e.InnerException; c[kIfErrors]++; }
            catch (Exception) { c[kIfErrors]++; }
            finally { sInForce.SetValue(aut, force); sInOverride.SetValue(aut, over); }
            try { if (sInScored.GetValue(aut) == null) sInScored.SetValue(aut, sInAlloc.Invoke(null, null)); } catch (Exception) { c[kIfErrors]++; }
            return false;
        }

        public class InsHook
        {
            public bool TestHook(CommodityKind c, bool addToQueue)
            {
                AutonomyT aut = (AutonomyT)(object)this;
                if (!InPre(aut)) return false; // EA's own answer for these conditions
                Lot lot = InPickLot(aut, aut.Actor.LotCurrent);
                Lot over = (Lot)sInOverride.GetValue(aut);
                bool ok;
                int[] k = PatchCounters();
                if (ShortcutOn("insanepick"))
                {
                    bool done = false;
                    ok = false;
                    try { ok = InRewrite(aut, lot, addToQueue); done = true; k[kInPass]++; }
                    catch (ResetException) { throw; }
                    catch (TargetInvocationException e) { if (e.InnerException is ResetException) throw e.InnerException; k[kInErrors]++; }
                    catch (Exception) { k[kInErrors]++; }
                    if (!done) ok = EaPass(aut, lot, over, c, addToQueue);
                }
                else
                {
                    k[kInWould]++;
                    ok = EaPass(aut, lot, over, c, addToQueue);
                }
                if (ok) return true;
                return InFallback(aut, lot, addToQueue);
            }

            // EA's body, on our lot when insanelocallot replaced the world lot (through the override field it reads).
            bool EaPass(AutonomyT aut, Lot lot, Lot over, CommodityKind c, bool addToQueue)
            {
                Lot ea = over ?? aut.Actor.LotCurrent;
                if (lot == ea) return TestOrig(c, addToQueue);
                if (lot == null) return false; // no closest lot: no random action this pass
                sInOverride.SetValue(aut, lot);
                try { return TestOrig(c, addToQueue); }
                finally { sInOverride.SetValue(aut, over); }
            }
            public bool TestOrig(CommodityKind c, bool addToQueue) { return false; } // receives Autonomy.TestInsaneAutonomy's body
        }
    }
}
