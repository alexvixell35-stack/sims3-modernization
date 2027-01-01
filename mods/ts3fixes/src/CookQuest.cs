using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three faults of opportunities (docs/12689), ON by default (EA bugs). No tuning change, nothing new in a save. Logic only, the checks are in CookQuestChecks.cs.
    //
    // groupservings: the cook's "make group servings of ..." has a Recipe as target. AcceptOpportunity takes every target that is no body for the small
    //   description of a Sim ((CustomTarget as MiniSimDescription).SimDescriptionId) and stops with an error after the listeners, before the quest is entered.
    //   Here: EA's method runs once from start to end with that target out of the way, and the texts in the history are written again with the recipe.
    //   The panel asks the turn-in test inside that method, which reads the recipe for every group dish the Sim carries: it gets the last count until the recipe is back.
    //   Import (TravelFixup): EA draws a new recipe and then refuses the quest, as such a target has no world. Here it gets the recipe of the stored name.
    // questflagleft: accepting a quest puts a protection flag on its target. While the body is gone EA keeps the target in mSuspendedSim, RemoveProtection asks the body
    //   only. Here one flag is taken off, if there are more than the other running quests of the family need. A quest that ended in the same update is still in the list.
    // refusedgoods: ingredients, elixirs and the kind of book of a quest are given before the window asks. Here they are given when the quest is accepted.
    public static partial class Fixes
    {
        const int kCqs = 122590;  // groupservings: accepts that stop (off) / accepted (on) / errors / imported with their recipe
        const int kCqf = 122600;  // questflagleft: flags left (off) / taken off (on) / errors / kept for another quest
        const int kCqg = 122610;  // refusedgoods: given before the answer (off) / given on acceptance (on) / errors / held back
        static readonly FieldInfo sCqSuspended = typeof(Opportunity).GetField("mSuspendedSim", kInstAll), sCqFlags = typeof(MiniSimDescription).GetField("mProtectionFlags", kInstAll);
        static readonly FieldInfo sCqAsk = typeof(Opportunity).GetField("mInventoryChanged", kInstAll);  // false: the turn-in test answers with the last count
        static readonly List<Opportunity> sCqEnded = new List<Opportunity>();  // ended, but still in their Sim's list (UpdateOpportunities clears it last)
        static readonly List<Opportunity> sCqHeld = new List<Opportunity>();  // quests whose goods wait for the answer, one per Sim and category

        static void ApplyCookQuest()
        {
            Type info = typeof(OpportunityManager.OpportunityPropagateInfo);
            if (sOaShared == null || sOaValues == null || sCqAsk == null) AppliedLog().Add("groupservings, refusedgoods: not found: GenericManager.sDictionary, mValues or Opportunity.mInventoryChanged");
            // the goods are held back only where the accept is ours too
            else if (Patch(typeof(OpportunityManager), "AcceptOpportunity", new Type[] { typeof(Opportunity), info, info }, typeof(CqHook), "AcceptHook", "AcceptOrig"))
            {
                Patch(typeof(OpportunityManager), "SetupObjectsPreAcceptance", new Type[] { typeof(Opportunity) }, typeof(CqHook), "GoodsHook", "GoodsOrig");
                Patch(typeof(OpportunityManager), "AddOpportunityFromTravel", typeof(CqTripHook), "TripHook", "TripOrig");
            }
            if (sCqSuspended == null || sCqFlags == null) AppliedLog().Add("questflagleft: not found: Opportunity.mSuspendedSim or MiniSimDescription.mProtectionFlags");
            else Patch(typeof(Opportunity), "RemoveProtection", Type.EmptyTypes, typeof(CqFlagHook), "FlagHook", "FlagOrig");
        }

        // ---- groupservings ----

        // Does EA's accept stop at this target? A Sim with a body is read before it, a Sim without one is a MiniSimDescription.
        internal static bool CqStops(Opportunity o) { return !(o.TargetObject is Sim) && o.CustomTarget != null && !(o.CustomTarget is MiniSimDescription); }

        // EA returns at once: no such quest, or the Sim has one of this kind already.
        static bool CqEarly(OpportunityManager m, Opportunity o)
        {
            Dictionary<ulong, Opportunity> shared = sOaShared.GetValue(null) as Dictionary<ulong, Opportunity>, running = sOaValues.GetValue(m) as Dictionary<ulong, Opportunity>;
            Opportunity v = null;
            if (shared != null) shared.TryGetValue((ulong)o.Guid, out v);
            return OaEarly(v != null, v != null && running != null && running.ContainsKey((ulong)v.OpportunityCategory));
        }

        // EA wrote the texts into the history while the recipe was out of the way.
        static void CqTexts(OpportunityManager m, Opportunity o)
        {
            OpportunityHistory.OpportunityExportInfo e = m.Actor.SimDescription.OpportunityHistory.GetCurrentOpportunity(o.OpportunityCategory);
            if (e == null || e.Guid != o.Guid || m.GetActiveOpportunity(o.OpportunityCategory) != o) return;
            e.LocalizedName = o.Name;
            e.LocalizedDescription = o.Description;
            OpportunityTrackerModel.FireOpportunitiesChanged();
            PatchCounters()[kCqs + 1]++;
        }

        // The recipe a stored quest was about, by the name EA stores with it. null: not such a quest, or the name is not found (another language).
        static Recipe CqStored(OpportunityHistory.OpportunityExportInfo e, Opportunity plan)
        {
            if (e == null || plan == null || plan.SharedData.mTargetType != OpportunityTargetTypes.RandomKnownRecipe || string.IsNullOrEmpty(e.SavedTargetName)) return null;
            foreach (Recipe r in Recipe.Recipes) if (r.GenericName == e.SavedTargetName) return r;
            return null;
        }

        // ---- refusedgoods ----

        // Goods that EA cannot take back after a refusal (Cleanup knows SetupObject only). A treasure spawner is emptied by Cleanup.
        internal static bool CqLoose(Opportunity o)
        {
            OpportunityObjectTypes t = o.SetupObjectType;
            return o.SetupObject == null && (t == OpportunityObjectTypes.UnlockGenre || t == OpportunityObjectTypes.AlchemyObject || (t == OpportunityObjectTypes.Harvestable && string.IsNullOrEmpty(o.SetupObjectTreasureSpawner)));
        }

        static void CqHold(Opportunity o)
        {
            for (int i = sCqHeld.Count - 1; i >= 0; i--)  // the one before was refused
            {
                Opportunity h = sCqHeld[i];
                if (h.Actor == null || h.Actor.HasBeenDestroyed || (h.Actor == o.Actor && h.OpportunityCategory == o.OpportunityCategory)) sCqHeld.RemoveAt(i);
            }
            sCqHeld.Add(o);
            PatchCounters()[kCqg + 3]++;
        }

        public class CqHook
        {
            public void GoodsHook(Opportunity toAdd)
            {
                bool held = false;
                try
                {
                    if (toAdd != null && CqLoose(toAdd))
                    {
                        if (ShortcutOn("refusedgoods")) { CqHold(toAdd); held = true; }
                        else PatchCounters()[kCqg]++;
                    }
                }
                catch (Exception) { PatchCounters()[kCqg + 2]++; }
                if (!held) GoodsOrig(toAdd);
            }
            public void GoodsOrig(Opportunity toAdd) { } // receives OpportunityManager.SetupObjectsPreAcceptance

            public void AcceptHook(Opportunity toAdd, OpportunityManager.OpportunityPropagateInfo prevSource, OpportunityManager.OpportunityPropagateInfo prevTarget)
            {
                OpportunityManager m = (OpportunityManager)(object)this;
                int[] c = PatchCounters();
                bool early = true, stops = false;
                try { early = toAdd == null || CqEarly(m, toAdd); stops = !early && CqStops(toAdd); }
                catch (Exception) { c[kCqs + 2]++; }
                if (toAdd != null && sCqHeld.Remove(toAdd) && !early)
                {
                    // before the listeners, as in EA's order
                    try { GoodsOrig(toAdd); c[kCqg + 1]++; }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kCqg + 2]++; }
                }
                if (!stops) { AcceptOrig(toAdd, prevSource, prevTarget); return; }
                if (!ShortcutOn("groupservings")) { c[kCqs]++; AcceptOrig(toAdd, prevSource, prevTarget); return; }
                object target = toAdd.CustomTarget;
                string saved = toAdd.SavedTargetName;
                try
                {
                    toAdd.SavedTargetName = toAdd.GetTargetName();  // what EA shows when the target itself is not there
                    toAdd.CustomTarget = null;
                    sCqAsk.SetValue(toAdd, false);
                    AcceptOrig(toAdd, prevSource, prevTarget);
                }
                finally { toAdd.CustomTarget = target; toAdd.SavedTargetName = saved; sCqAsk.SetValue(toAdd, true); }
                try { CqTexts(m, toAdd); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCqs + 2]++; }
            }
            public void AcceptOrig(Opportunity toAdd, OpportunityManager.OpportunityPropagateInfo prevSource, OpportunityManager.OpportunityPropagateInfo prevTarget) { } // receives OpportunityManager.AcceptOpportunity(toAdd, info, info)
        }

        public class CqTripHook
        {
            public bool TripHook(OpportunityHistory.OpportunityExportInfo exportInfo, OpportunityNames guid, OpportunityManager.OpportunityPropagateInfo source, OpportunityManager.OpportunityPropagateInfo target, List<OpportunityNames> opportunityChain, bool allowReject)
            {
                bool ours = false;
                try
                {
                    Recipe r = target != null || !ShortcutOn("groupservings") || ((OpportunityManager)(object)this).HasOpportunity(guid) ? null : CqStored(exportInfo, OpportunityManager.GetStaticOpportunity(guid));
                    if (r != null)
                    {
                        Opportunity.SourceOrTargetInfo here = new Opportunity.SourceOrTargetInfo();
                        here.WorldId = GameUtils.GetCurrentWorld();  // EA refuses a target that is no object and of no world
                        target = new OpportunityManager.OpportunityPropagateInfo(null, null, OpportunityTargetTypes.RandomKnownRecipe, r, here);
                        ours = true;
                    }
                }
                catch (Exception) { PatchCounters()[kCqs + 2]++; }
                bool added = TripOrig(exportInfo, guid, source, target, opportunityChain, allowReject);
                if (ours && added) PatchCounters()[kCqs + 3]++;
                return added;
            }
            public bool TripOrig(OpportunityHistory.OpportunityExportInfo exportInfo, OpportunityNames guid, OpportunityManager.OpportunityPropagateInfo source, OpportunityManager.OpportunityPropagateInfo target, List<OpportunityNames> opportunityChain, bool allowReject) { return false; } // receives OpportunityManager.AddOpportunityFromTravel
        }

        // ---- questflagleft ----

        static int CqFlagCount(MiniSimDescription mini)
        {
            int n = 0;
            if (mini != null) foreach (MiniSimDescription.ProtectionFlag f in (List<MiniSimDescription.ProtectionFlag>)sCqFlags.GetValue(mini)) if (f == MiniSimDescription.ProtectionFlag.FullFromOpportunities) n++;
            return n;
        }

        static bool CqListed(Opportunity o) { return o.Actor != null && !o.Actor.HasBeenDestroyed && o.Actor.OpportunityManager != null && o.Actor.OpportunityManager.GetActiveOpportunity(o.OpportunityCategory) == o; }

        // RemoveProtection runs only when a quest ends. UpdateOpportunities ends all that are due and takes them off the list and the history afterwards.
        static void CqEnd(Opportunity o)
        {
            for (int i = sCqEnded.Count - 1; i >= 0; i--) if (!CqListed(sCqEnded[i])) sCqEnded.RemoveAt(i);
            if (CqListed(o) && !sCqEnded.Contains(o)) sCqEnded.Add(o);
        }

        static bool CqHasEnded(SimDescription d, OpportunityNames guid)
        {
            foreach (Opportunity o in sCqEnded) if (o.Guid == guid && CqListed(o) && o.Actor.SimDescription == d) return true;
            return false;
        }

        // Flags the other quests of this family hold on that Sim, by the ids in their history (it has the quests that wait for another world too).
        static int CqNeeded(Opportunity ending, ulong id)
        {
            int n = 0;
            Household h = ending.Actor == null ? null : ending.Actor.Household;
            if (h == null) return 0;
            foreach (SimDescription d in h.AllSimDescriptions)
            {
                if (d.OpportunityHistory == null) continue;
                foreach (OpportunityHistory.OpportunityExportInfo e in d.OpportunityHistory.GetCurrentOpportunities())
                {
                    if (e == null || (d == ending.Actor.SimDescription && e.Guid == ending.Guid) || CqHasEnded(d, e.Guid)) continue;
                    if (e.SourceSimDescriptionId == id) n++;
                    if (e.TargetSimDescriptionId == id) n++;
                }
            }
            return n;
        }

        static void CqTakeOff(Opportunity o)
        {
            int[] c = PatchCounters();
            SimDescription d = sCqSuspended.GetValue(o) as SimDescription;
            if (d == null || o.TargetObject is Sim || GameStates.IsGameShuttingDown) return;
            if (o.Actor != null && o.Actor.SimDescription != null && o.Actor.SimDescription.NeedsOpportunityImport) return;  // her history stays: CancelAllOpportunities takes the flag off by it
            MiniSimDescription mini = MiniSimDescription.Find(d.SimDescriptionId);  // the flag is on it: no record, no flag
            int flags = CqFlagCount(mini);
            if (flags == 0) return;
            if (flags <= CqNeeded(o, d.SimDescriptionId)) { c[kCqf + 3]++; return; }
            if (!ShortcutOn("questflagleft")) { c[kCqf]++; return; }
            mini.RemoveProtection(MiniSimDescription.ProtectionFlag.FullFromOpportunities);
            c[kCqf + 1]++;
        }

        public class CqFlagHook
        {
            public void FlagHook()
            {
                FlagOrig();
                try { CqEnd((Opportunity)(object)this); CqTakeOff((Opportunity)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCqf + 2]++; }
            }
            public void FlagOrig() { } // receives Opportunity.RemoveProtection
        }
    }
}
