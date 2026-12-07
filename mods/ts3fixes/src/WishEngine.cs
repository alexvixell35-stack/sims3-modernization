using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Wish engine fixes (docs/924), each default off. Rules: WishEngineCore.cs. Counters 5541-5543, 5547-5559.
    //   wishweightscalehh ActiveDreamNode.CalculateWeight: a wish with no weights and a gate (zero-check flag, required or
    //                     excluded trait) that the Sim passes gets weight 1, as one with no weights and no gate already does.
    //                     EA gives it 0.01, 100 times less likely than a plain sibling (docs/924 §5.1: 3,319 of EA's 8,386
    //                     visible wishes take that path). Changes which wishes household Sims are offered: household rule,
    //                     hence the hh name; the owner's call after an in-load A/B on the offered wishes.
    //   wishretirehh      docs/924 M2. A wish that leaves the offered list without being promised (purged at its
    //                     DisplayTime, or replaced by an exact match) stays an active node: its listener stays, it can
    //                     complete unseen days later, and while it lives IsNodeAlreadyActive stops its tree from offering
    //                     it again. With the switch on, such a wish is removed with EA's RemoveActiveNode when nothing
    //                     would follow it: no non-promise-link children (a chain stays) and not repeatable (EA's sleep
    //                     and return stays). Household rule: hh. Shares WishListenerFixes' WlMgr Update hook.
    //                     The same rule for a wish that is never offered: SelectDreamsToDisplay picks a scored wish, then
    //                     drops it when an equivalent is promised or shown (NodeIsAlreadyDisplayed) and picks again. The
    //                     dropped wish leaves the scored list, so EA's cleanup after the pick (RemoveActiveNode for every
    //                     unselected wish with no children) skips it: it stays active and listening, never offered.
    public static partial class Fixes
    {
        static void ApplyWishWeightScale()
        {
            Patch(typeof(ActiveDreamNode), "CalculateWeight", new Type[] { typeof(ActiveNodeBase), typeof(ActiveDreamNode.WeightData).MakeByRefType() },
                typeof(WeWeightHook), "WeightHook", "WeightOrig");
        }

        // docs/924's counters on one line, for repros (reflect_call Ts3Fixes.Fixes.WishEngineCounters): a repro step log keeps
        // 160 chars of a patches answer, which lost them in wish-census-1207 (12-07). 5544-5546 are WishContent.cs (PR #1013).
        public static string WishEngineCounters()
        {
            int[] c = PatchCounters();
            System.Text.StringBuilder b = new System.Text.StringBuilder("wishengine");
            for (int i = 5541; i <= 5559; i++)
                if (i < 5544 || i > 5546) b.Append(' ').Append(i).Append('=').Append(c != null && c.Length > i ? c[i] : -1);
            return b.ToString();
        }

        static void ApplyWishDroppedPick()
        {
            if (sWeScored != null)
                Patch(typeof(DreamsAndPromisesManager), "SelectDreamsToDisplay", new Type[] { typeof(Dictionary<,>).MakeGenericType(typeof(Event), typeof(List<>).MakeGenericType(sWeScored)) },
                    typeof(WeSelectHook), "SelectHook", "SelectOrig");
        }

        // ---- wishretirehh on a dropped pick [5558-5559], counted with the switch off too: 5558 dropped picks retired (on),
        // 5559 the same with the switch off (kept); errors 5551. ScoredNode is EA's nested type: read through reflection.
        static readonly Type sWeScored = typeof(DreamsAndPromisesManager).GetNestedType("ScoredNode", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly PropertyInfo sWeScoredNode = sWeScored != null ? sWeScored.GetProperty("Node", kInstAll) : null;
        static readonly FieldInfo sWeScoredSel = sWeScored != null ? sWeScored.GetField("WasSelected", kInstAll) : null;

        // every scored wish of every event, before EA picks (it takes dropped picks out of these lists)
        static List<object> WeBeforeSelect(object completedNodes)
        {
            try
            {
                IDictionary d = completedNodes as IDictionary;
                if (d == null || sWeScoredNode == null || sWeScoredSel == null) return null;
                List<object> all = new List<object>();
                foreach (object v in d.Values) { IList l = v as IList; if (l != null) foreach (object s in l) all.Add(s); }
                return all;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5551]++; return null; }
        }

        static void WeAfterSelect(DreamsAndPromisesManager mgr, object completedNodes, List<object> before, bool on)
        {
            if (mgr == null || before == null || before.Count == 0) return;
            try
            {
                Dictionary<object, bool> still = new Dictionary<object, bool>();
                foreach (object v in ((IDictionary)completedNodes).Values) { IList l = v as IList; if (l != null) foreach (object s in l) still[s] = true; }
                int[] c = null;
                foreach (object s in before)
                {
                    ActiveDreamNode n = sWeScoredNode.GetValue(s, null) as ActiveDreamNode;
                    if (n == null || !WishEngineCore.DroppedPick((bool)sWeScoredSel.GetValue(s), still.ContainsKey(s), n.IsNullNode, n.Children.Count)) continue;
                    if (c == null) c = PatchCounters();
                    if (on) { mgr.RemoveActiveNode(n); c[5558]++; }
                    else c[5559]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5551]++; }
        }

        // ---- wishretirehh [5547-5553], counted with the switch off too (docs/924 Q2): 5547 wishes retired (on), 5548 the
        // same case with the switch off (kept), 5549 left the offered list unpromised and kept for their children, 5550 kept
        // as repeatable, 5551 errors, 5552 completions of a wish past its DisplayTime that was neither offered nor promised
        // (an unseen completion), 5553 the ones of those that roll children.
        static readonly FieldInfo sWeOffered = typeof(DreamsAndPromisesManager).GetField("mDreamNodes", kInstAll);
        static readonly FieldInfo sWeActive = typeof(DreamsAndPromisesManager).GetField("mActiveNodes", kInstAll);
        static readonly FieldInfo sWeCompleted = typeof(DreamsAndPromisesManager).GetField("mCompletedNodes", kInstAll);
        static readonly FieldInfo sWeDisplayed = typeof(DreamsAndPromisesManager).GetField("mDisplayedDreamNodes", kInstAll);

        // ---- panel census for M3 (docs/924 Q3), log only, the active household Sim's panel: 5554 offered wishes that left
        // the offered list never shown in the panel, 5555 ones that left after being shown, 5556 sim-minutes the shown ones
        // waited in the offered list before their first showing (sum), 5557 wishes shown for the first time.
        // shortcut: a wish shown while another Sim was active is not seen; the set is cleared past 4096 entries (a manager
        // dropped without its wishes leaving).
        static readonly Dictionary<ActiveDreamNode, bool> sWeShown = new Dictionary<ActiveDreamNode, bool>();

        // before EA's Update: the offered list as it was, and the unseen completions this Update will process.
        // shortcut: only removals inside Update are seen (the purge and SelectDreamsToDisplay's exact-match swap both run
        // there); a removal from outside Update is left as EA leaves it.
        static object WeBeforeUpdate(DreamsAndPromisesManager mgr)
        {
            try
            {
                if (mgr == null || sWeOffered == null || sWeActive == null || sWeCompleted == null) return null;
                List<ActiveDreamNode> offered = sWeOffered.GetValue(mgr) as List<ActiveDreamNode>;
                List<ActiveDreamNode> done = sWeCompleted.GetValue(mgr) as List<ActiveDreamNode>;
                int[] c = PatchCounters();
                if (done != null) foreach (ActiveDreamNode n in done)
                {
                    DreamNodeInstance ni = n != null ? n.NodeInstance : null;
                    if (ni == null || !n.IsVisible || n.IsPromised || (offered != null && offered.Contains(n)) || n.TimeActive <= ni.DisplayTime) continue;
                    c[5552]++;
                    if (n.GetNonPromiseLinkChildren().Count > 0) c[5553]++;
                }
                return offered != null && offered.Count > 0 ? new List<ActiveDreamNode>(offered) : null;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5551]++; return null; }
        }

        // after EA's Update: each wish that left the offered list is sorted by WishEngineCore.LeftPanel.
        static void WeAfterUpdate(DreamsAndPromisesManager mgr, object before)
        {
            List<ActiveDreamNode> was = before as List<ActiveDreamNode>;
            if (was == null) return;
            try
            {
                List<ActiveDreamNode> offered = sWeOffered.GetValue(mgr) as List<ActiveDreamNode>;
                List<ActiveNodeBase> active = sWeActive.GetValue(mgr) as List<ActiveNodeBase>;
                if (offered == null || active == null) return;
                int[] c = PatchCounters();
                bool on = ShortcutOn("wishretirehh");
                bool panel = mgr == DreamsAndPromisesManager.ActiveDreamsAndPromisesManager;
                List<ActiveDreamNode> shown = panel && sWeDisplayed != null ? sWeDisplayed.GetValue(mgr) as List<ActiveDreamNode> : null;
                if (shown != null)
                {
                    if (sWeShown.Count > 4096) sWeShown.Clear();
                    foreach (ActiveDreamNode n in shown)
                        if (n != null && !sWeShown.ContainsKey(n)) { sWeShown[n] = true; c[5556] += (int)(n.TimeActive * 60f); c[5557]++; }
                }
                foreach (ActiveDreamNode n in was)
                {
                    if (n == null || offered.Contains(n)) continue;
                    if (panel) c[sWeShown.Remove(n) ? 5555 : 5554]++;
                    int k = WishEngineCore.LeftPanel(n.IsVisible, false, active.Contains(n), n.IsComplete, n.IsPromised,
                        n.GetNonPromiseLinkChildren().Count, n.IsRepeatable);
                    if (k == WishEngineCore.KeepChain) c[5549]++;
                    else if (k == WishEngineCore.KeepRepeat) c[5550]++;
                    else if (k == WishEngineCore.Retire)
                    {
                        if (!on) { c[5548]++; continue; }
                        mgr.RemoveActiveNode(n);
                        c[5547]++;
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5551]++; }
        }

        public class WeWeightHook
        {
            public float WeightHook(ActiveNodeBase parentNode, out ActiveDreamNode.WeightData weightData)
            {
                float w = WeightOrig(parentNode, out weightData);
                try
                {
                    ActiveDreamNode n = (object)this as ActiveDreamNode;
                    DreamNodeInstance ni = n != null ? n.NodeInstance : null;
                    if (ni == null) return w;
                    float sum = ni.SkillsWeight + ni.AgeWeight + ni.CareersWeight + ni.TraitsWeight + ni.MoodWeight + ni.RelationshipWeight;
                    if (!WishEngineCore.GatedZeroWeight(sum, w)) return w;
                    bool on = ShortcutOn("wishweightscalehh");
                    PatchCounters()[on ? 5541 : 5542]++;
                    return WishEngineCore.Weight(on, sum, w);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5543]++; return w; }
            }
            public float WeightOrig(ActiveNodeBase parentNode, out ActiveDreamNode.WeightData weightData) { weightData = null; return 0f; } // receives ActiveDreamNode.CalculateWeight
        }

        public class WeSelectHook
        {
            public bool SelectHook(object completedNodes)
            {
                List<object> scored = WeBeforeSelect(completedNodes);
                bool r = SelectOrig(completedNodes);
                if (scored != null) WeAfterSelect((object)this as DreamsAndPromisesManager, completedNodes, scored, ShortcutOn("wishretirehh"));
                return r;
            }
            public bool SelectOrig(object completedNodes) { return false; } // receives DreamsAndPromisesManager.SelectDreamsToDisplay
        }
    }
}
