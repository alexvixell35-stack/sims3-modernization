using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Wish engine fixes (docs/924), each default off. Rules: WishEngineCore.cs. Counters 5541-5543, 5547-5559, 5580-5588, 5609.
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
    //                     and return stays), and the IsNodeAlreadyActive hook keeps it from being offered again for a
    //                     sim-day (the cooldown is not saved: after a reload it can come back at once, as in EA).
    //                     Household rule: hh. Shares WishListenerFixes' WlMgr Update hook and WeActiveHook.
    //                     Not handled: the wish SelectDreamsToDisplay picks and then drops (docs/924 M2 third case). A hook
    //                     on SelectDreamsToDisplay with an object parameter for EA's Dictionary<Event, List<ScoredNode>>
    //                     broke EA's callers (MissingMethodException, 2026-12-07): never patch it that way.
    //   wishlifetimehh    docs/924 §5.10. CalculateAdvertisement's lifetime factor: EA picks the parent's timer by the
    //                     child's repeat flag; this uses the parent's own flag and keeps the factor in 0..1. 5580 counts
    //                     the scorings that differ (switch off too). Household rule: hh.
    //   wishunseencopyhh  docs/924 §5.6. A visible child is no longer thrown away for an unseen copy of itself (visible,
    //                     active, not offered, not promised): the copy is removed and the child scored. 5581 counts the
    //                     blocks (switch off too). Household rule: hh.
    //   wishtraitexcludehh docs/924 §5.7. A trait EA excludes from a wish in at least half of the wish's nodes (and
    //                     requires in none) is applied to the wish's other nodes: CalculateWeight scores -1 for a Sim with
    //                     it. 5582 counts the cases (switch off too). Household rule: hh. Shares the CalculateWeight hook.
    //   wishstalebranchhh docs/924 §5.8-5.9. A new node (wish or hidden node) is thrown away, as an already active one
    //                     is (the IsNodeAlreadyActive hook, WeActiveHook), while a gate of its branch is closed. A gate is
    //                     a hidden ancestor below the node's first visible ancestor or start node, and not above a
    //                     one-time hidden event that can end its state (WishEngineCore.EventEndsGate), whose EA check holds
    //                     exactly while a state does (a trait, a life stage, no job, the season, a holiday, a
    //                     relationship, the other Sim's age, an occult: WishEngineCore.StateGate), re-tested, with the
    //                     node's own subject when the check reads one; or a festival or First Snow Day node, held in its
    //                     season. EA opens such branches and never closes them, so a trait tree keeps offering after the
    //                     trait is gone and wake-up hubs offer snowmen in spring. The hub stays, so the branch comes back
    //                     with the state. 5584 (state) and 5583 (season) count the cases (switch off too). Household
    //                     rule: hh. Replaces wishseasonhh (12-08).
    //   wishpanelfillhh   docs/924 §5.5. EA's full Update purges shown wishes past their DisplayTime but calls
    //                     RefreshDisplayedDreams only when something else changed, so a freed panel slot can stay empty
    //                     while offered wishes wait. With the switch on, the active Sim's panel is refilled after any
    //                     manager Update (full or partial, the hook wraps both) that ends so. Household rule: hh. Shares
    //                     the WlMgr Update hook; read with WishEngineCounters.
    //   wishrepeatcounthh docs/924 §5.11. A repeatable node's count (InternalCount) starts again at 0 when EA resets it
    //                     after a completion; EA kept it, so a counting hub fired on every later event. 5586-5588.
    //                     Household rule: hh.
    //   wishtraitgatehh   docs/924 §5.4. DreamNodeInstance.TraitsScore counts only plain trait entries as matches, so a wish
    //                     whose list is only "requires X" or "excludes Y" (MinTraitsMatch above 0) scores 0 for every Sim
    //                     who passes it: with TraitsZeroCheck it is never offered, and a TraitsWeight is never earned (58
    //                     visible wishes dead, 19 more at their minimum advertisement). With the switch on, a Sim who
    //                     passes the gates scores 1. Household rule: hh. Counter 5559 (the case, either mode), errors 5543.
    //   wishskillfloorhh  docs/924 §5.12. DreamNodeInstance.SkillScoreHelper scores a listed skill only at level 1 or more,
    //                     so a backwards range (MinSkills above MaxSkills: lower levels score higher) never scores its own
    //                     top, a skill at level 0 or not learned ("Train For Jumps" 3..0 for a horse that never jumped,
    //                     "Order pizza" 5..3 Cooking for a Sim who never cooked). With the switch on, such a level scores as
    //                     level 0. Household rule: hh. Counter 5609 (the case, either mode), errors 5543.
    public static partial class Fixes
    {
        static void ApplyWishWeightScale()
        {
            Patch(typeof(ActiveDreamNode), "CalculateWeight", new Type[] { typeof(ActiveNodeBase), typeof(ActiveDreamNode.WeightData).MakeByRefType() },
                typeof(WeWeightHook), "WeightHook", "WeightOrig");
            Patch(typeof(DreamNodeInstance), "TraitsScore", new Type[] { typeof(Sims3.Gameplay.Actors.Sim) },
                typeof(WeTraitsHook), "TraitsHook", "TraitsOrig");  // wishtraitgatehh, docs/924 §5.4
            Patch(typeof(DreamNodeInstance), "SkillScoreHelper", new Type[] { typeof(Sims3.Gameplay.Actors.Sim), typeof(float),
                typeof(Sims3.Gameplay.Skills.SkillNames) }, typeof(WeSkillHook), "SkillHook", "SkillOrig");  // wishskillfloorhh, docs/924 §5.12
            Patch(typeof(ActiveDreamNode), "CalculateAdvertisement", new Type[] { typeof(ActiveNodeBase), typeof(float).MakeByRefType(),
                typeof(float).MakeByRefType(), typeof(ActiveDreamNode.WeightData).MakeByRefType() },
                typeof(WeAdvHook), "AdvHook", "AdvOrig");  // wishlifetimehh, docs/924 §5.10
            Patch(typeof(DreamsAndPromisesManager), "IsNodeAlreadyActive", new Type[] { typeof(ActiveNodeBase) },
                typeof(WeActiveHook), "ActiveHook", "ActiveOrig");  // wishunseencopyhh, wishstalebranchhh, wishretirehh (docs/924 §5.6, §5.9, M2)
            Patch(typeof(ActiveDreamNode), "Reset", new Type[] { typeof(bool) }, typeof(WeResetHook), "ResetHook", "ResetOrig");  // wishrepeatcounthh, docs/924 §5.11
        }

        // wishrepeatcounthh (docs/924 §5.11): EA's ActiveDreamNode.Reset clears the promise, the debug flags, the repeat timer
        // and the subject, but keeps InternalCount, so a repeatable counting node ("Collect $n Gems", "Earn $n simoleons")
        // completes again on every later event once it has counted to $n. Reset runs only after a completion (the repeat in
        // DreamsAndPromisesManager's update, and the wake of a sleeping node), so the count starts again at 0. EA's two money
        // wishes (2004388412, 3609988628) keep theirs: it is a target set when the node is made. 5586 counts zeroed (switch
        // on), 5587 counts kept with the switch off (EA), 5588 errors.
        public class WeResetHook
        {
            public void ResetHook(bool resetListener)
            {
                ResetOrig(resetListener);
                object self = this;
                ActiveDreamNode n = self as ActiveDreamNode;
                if (n == null || n.InternalCount == 0f) return;
                try
                {
                    uint prim = n.NodeInstance == null ? 0u : n.NodeInstance.PrimitiveId;
                    if (prim == 2004388412u || prim == 3609988628u) return;
                    if (!ShortcutOn("wishrepeatcounthh")) { PatchCounters()[5587]++; return; }
                    n.InternalCount = 0f;
                    PatchCounters()[5586]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5588]++; }
            }
            public void ResetOrig(bool resetListener) { }  // receives ActiveDreamNode.Reset(bool)
        }

        // WishRepeatCountCheck: EA's generic counting wish ("Inventing - Detonate $n objects", primitive 153251678,
        // CountFeedbackFunction) made for 3 with EA's DebugCreateOneOffDream (not listening). Events go through EA's
        // DreamsAndPromisesManager.RunFeedbackFunction: three complete it; then EA's Reset(false), as after a repeatable
        // completion; then one more. Off: that one event completes it again (count 4 of 3, BROKEN). On: it does not (count
        // 1 of 3, FIXED). Control: the first round completes on the third event and not before.
        public static object WishRepeatCountCheck(string what)
        {
            string counters = B582Counters("wishrepeatcounthh", 5586, new[] { "counts zeroed at a reset", "counts kept at a reset (switch off)", "errors" }, "");
            if (what == "result") return counters;
            if (what != "run") return "wishrepeatcounthh <run|result>";
            bool on = ShortcutOn("wishrepeatcounthh");
            Sims3.Gameplay.Actors.Sim s = Sims3.Gameplay.Core.PlumbBob.SelectedActor;
            ActiveDreamNode n = s == null || s.DreamsAndPromisesManager == null ? null : s.DreamsAndPromisesManager.DebugCreateOneOffDream(153251678u, 3, 0f,
                ActiveNodeBase.NodeSubject.Create(), default(SocialNodeInstance.SocialAction));
            if (n == null) return B582Line("wishrepeatcounthh", on, "repeat count", false, "no wish node", false, "DebugCreateOneOffDream(153251678)", counters);
            string first = "";
            bool ctl = true;
            for (int k = 1; k <= 3; k++)
            {
                bool c = DreamsAndPromisesManager.RunFeedbackFunction(n, new Event(EventTypeId.kDetonatedObject, s, null), true);
                first += (k == 1 ? "" : ", ") + c;
                if (c != (k == 3)) ctl = false;
            }
            n.Reset(false);
            float after = n.InternalCount;
            bool again = DreamsAndPromisesManager.RunFeedbackFunction(n, new Event(EventTypeId.kDetonatedObject, s, null), true);
            return B582Line("wishrepeatcounthh", on, "one event after the reset (count after reset " + after + ", completes again " + again
                + ", count " + n.InternalCount + ")", !again && after == 0f, "first round completes on events 1-3: " + first, ctl, "", counters);
        }

        // docs/924's counters on one line, for repros (reflect_call Ts3Fixes.Fixes.WishEngineCounters): a repro step log keeps
        // 160 chars of a patches answer, which lost them in wish-census-1207 (12-07). 5544-5546 and 5560-5566 are WishContent.cs
        // (PR #1013); this file's 5560-5564 moved to 5580-5584 on 12-08.
        public static string WishEngineCounters()
        {
            int[] c = PatchCounters();
            System.Text.StringBuilder b = new System.Text.StringBuilder("wishengine");
            for (int i = 5541; i <= 5588; i++)
                if ((i < 5544 || i > 5546) && (i < 5560 || i > 5579)) b.Append(' ').Append(i).Append('=').Append(c != null && c.Length > i ? c[i] : -1);
            b.Append(" 5609=").Append(c != null && c.Length > 5609 ? c[5609] : -1);  // wishskillfloorhh (docs/924 §5.12)
            b.Append("; new offers (human Sims) by parent: promised ").Append(sWeOrigin[0]).Append(", on the list ").Append(sWeOrigin[1])
                .Append(", unseen leftover ").Append(sWeOrigin[2]).Append(", hidden node ").Append(sWeOrigin[3]).Append(", none in this Update ").Append(sWeOrigin[4]);
            b.Append("; retired wishes kept from a re-offer for a sim-day ").Append(sWeRetireBlocked).Append(", on cooldown now ").Append(sWeRetired.Count);
            b.Append("; unseen completions by source: left the panel and kept ").Append(sWeUnseenSrc[1])
                .Append(", never offered ").Append(sWeUnseenSrc[2]).Append(" (debug-completed ").Append(sWeUnseenSrc[3]).Append(")");
            b.Append("; panel: Updates ending with a free slot while wishes wait ").Append(sWeSlotIdle).Append(" (refilled ").Append(sWeSlotFilled)
                .Append("), shown pairs EA counts as equivalent ").Append(sWePanelTwins);
            List<KeyValuePair<string, int>> hubs = new List<KeyValuePair<string, int>>(sWeOriginHub);
            hubs.Sort(delegate (KeyValuePair<string, int> x, KeyValuePair<string, int> y) { return y.Value.CompareTo(x.Value); });
            if (hubs.Count > 0) b.Append("; hidden parents (trigger):");
            for (int i = 0; i < hubs.Count && i < 15; i++) b.Append(' ').Append(hubs[i].Key).Append(" x").Append(hubs[i].Value).Append(';');
            return b.ToString();
        }

        // docs/924 §6 Q6, trait reactivity live (reflect_call Ts3Fixes.Fixes.WishTraitShare): each instantiated Sim's offered
        // wishes (mDreamNodes) sorted by their tie to the Sim's traits. "tree": the wish hangs under a "Have <X> Trait" root
        // (the Sim reached a trait tree); "gate": outside one, it requires a trait the Sim has; "plain": neither. A snapshot
        // (no hook); "reset" starts a tally: a sim-time alarm scans every 10 sim-minutes until "stop", and each scan (and
        // each "read") adds the wishes newly offered (by node), at any game speed. shortcut: an offer that comes and goes
        // within 10 sim-minutes is missed, and a repeatable wish offered again is the same node (counted once).
        static readonly Dictionary<ActiveDreamNode, bool> sWeTallySeen = new Dictionary<ActiveDreamNode, bool>();
        static readonly int[] sWeTally = new int[3];  // new offers: tree, gate, plain
        static int sWeTallyScans;
        static readonly Dictionary<string, int> sWeTallyWish = new Dictionary<string, int>();  // new offers by wish
        // EA's draw history (DreamsAndPromisesManager.sSaveHistory, the -SaveDnPHistory switch): on from WishTraitShare reset
        // to stop, drained into sWdh by every scan so it never grows. Test reading only.
        static readonly FieldInfo sWeSaveHist = typeof(DreamsAndPromisesManager).GetField("sSaveHistory", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sWeHist = typeof(DreamsAndPromisesManager).GetField("mNodeHistory", kInstAll);
        static readonly int[] sWdh = new int[26];
        static Sims3.Gameplay.Utilities.AlarmHandle sWeTallyAlarm = Sims3.Gameplay.Utilities.AlarmHandle.kInvalidHandle;
        public static string WishTraitShare(string what)
        {
            if (what == "reset" || what == "stop")
            {
                if (sWeTallyAlarm != Sims3.Gameplay.Utilities.AlarmHandle.kInvalidHandle) Sims3.Gameplay.Utilities.AlarmManager.Global.RemoveAlarm(sWeTallyAlarm);
                sWeTallyAlarm = Sims3.Gameplay.Utilities.AlarmHandle.kInvalidHandle;
            }
            if (what == "reset")
            {
                sWeTallySeen.Clear(); sWeTally[0] = sWeTally[1] = sWeTally[2] = 0; sWeTallyScans = 0; sWeTallyWish.Clear();
                Array.Clear(sWdh, 0, sWdh.Length); WdhSet(true);
                sWeTallyAlarm = Sims3.Gameplay.Utilities.AlarmManager.Global.AddAlarmRepeating(10f, Sims3.Gameplay.Utilities.TimeUnit.Minutes,
                    delegate { try { WishTraitShareScan(); } catch (Exception) { } }, 10f, Sims3.Gameplay.Utilities.TimeUnit.Minutes,
                    "Ts3Fixes.WishTraitShare", Sims3.Gameplay.Utilities.AlarmType.NeverPersisted, null);
            }
            else if (what != "read" && what != "stop") return "WishTraitShare <reset|read|stop>";
            string r = WishTraitShareScan();
            if (what == "stop") WdhSet(false);
            if (what != "stop" || sWeTallyWish.Count == 0) return r;
            List<KeyValuePair<string, int>> top = new List<KeyValuePair<string, int>>(sWeTallyWish);
            top.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
            System.Text.StringBuilder sb = new System.Text.StringBuilder(r).Append("; top offers:");
            for (int i = 0; i < top.Count && i < 12; i++) sb.Append(' ').Append(top[i].Key).Append(" x").Append(top[i].Value).Append(';');
            return sb.Append(" (").Append(top.Count).Append(" distinct)").ToString();
        }

        static string WishTraitShareScan()
        {
            sWeTallyScans++;
            WdhDrain();
            int sims = 0, offered = 0, tree = 0, gate = 0;
            foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
            {
                DreamsAndPromisesManager m = s != null ? s.DreamsAndPromisesManager : null;
                IList l = m == null || sWeOffered == null ? null : sWeOffered.GetValue(m) as IList;
                if (l == null || s.TraitManager == null || s.SimDescription == null || !s.SimDescription.IsHuman) continue;  // people only (08:00)
                sims++;
                foreach (object o in l)
                {
                    ActiveDreamNode n = o as ActiveDreamNode;
                    if (n == null || n.NodeInstance == null) continue;
                    offered++;
                    int k = WeTieKind(s, n.NodeInstance);
                    if (k == 0) tree++; else if (k == 1) gate++;
                    if (!sWeTallySeen.ContainsKey(n))
                    {
                        sWeTallySeen[n] = true; sWeTally[k]++;
                        string w = (n.NodeInstance.Primitive != null ? n.NodeInstance.Primitive.Name : n.NodeInstance.PrimitiveId.ToString()) + (k == 0 ? " [tree]" : k == 1 ? " [gate]" : "");
                        int c; sWeTallyWish.TryGetValue(w, out c); sWeTallyWish[w] = c + 1;
                    }
                }
            }
            int all = sWeTally[0] + sWeTally[1] + sWeTally[2];
            return "wishtraits sims " + sims + " offered " + offered + " tree " + tree + " gate " + gate + " plain " + (offered - tree - gate)
                + " (tied to the Sim's traits " + (offered == 0 ? 0 : (tree + gate) * 100 / offered) + "%); offers since reset: tree "
                + sWeTally[0] + " gate " + sWeTally[1] + " plain " + sWeTally[2] + " (tied " + (all == 0 ? 0 : (sWeTally[0] + sWeTally[1]) * 100 / all) + "%) in "
                + sWeTallyScans + " scans" + (sWeTallyAlarm == Sims3.Gameplay.Utilities.AlarmHandle.kInvalidHandle ? "" : " (alarm on)") + WdhText();
        }

        // 0 under a trait tree's root, 1 requires a trait the Sim has, 2 plain
        static int WeTieKind(Sims3.Gameplay.Actors.Sim s, DreamNodeInstance ni)
        {
            if (WeUnderTraitRoot(ni)) return 0;
            foreach (object t in ni.TraitsList)
            {
                DreamNodeInstance.TraitInfo ti = (DreamNodeInstance.TraitInfo)t;
                if (ti.Required && s.TraitManager.HasElement(ti.Trait)) return 1;
            }
            return 2;
        }

        static void WdhSet(bool on)
        {
            if (sWeSaveHist == null || sWeHist == null) return;
            sWeSaveHist.SetValue(null, on);
            foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
            {
                IDictionary d = s != null && s.DreamsAndPromisesManager != null ? sWeHist.GetValue(s.DreamsAndPromisesManager) as IDictionary : null;
                if (d != null) d.Clear();
            }
        }

        // One HistoryNode per completion event = one draw of PartialUpdate (SelectDreamsToDisplay picks one wish per event).
        static void WdhDrain()
        {
            if (sWeHist == null) return;
            foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
            {
                DreamsAndPromisesManager m = s != null ? s.DreamsAndPromisesManager : null;
                IDictionary d = m == null ? null : sWeHist.GetValue(m) as IDictionary;
                if (d == null || d.Count == 0) continue;
                if (s.SimDescription != null && s.SimDescription.IsHuman && s.TraitManager != null)
                {
                    IList offered = sWeOffered.GetValue(m) as IList, active = sWeActive.GetValue(m) as IList;
                    foreach (object v in d.Values)
                    {
                        HistoryNode h = v as HistoryNode;
                        if (h == null) continue;
                        int cand = 0, tied = 0;
                        bool picked = false, tiedWon = false, plainWon = false;
                        foreach (CompletedNode cn in h.nodes)
                        {
                            sWdh[8]++;
                            if (!cn.ShowChildren) sWdh[9]++;
                            ActiveDreamNode par = cn.Node as ActiveDreamNode;
                            foreach (DreamsAndPromisesManager.ScoredNode c in cn.Children)
                            {
                                // CalculateAdvertisement's lifetime factor, read where EA computed it (a visible child that
                                // became active under a parent that rolled to show and completed by its event)
                                ActiveDreamNode cd = c.Node as ActiveDreamNode;
                                if (cd != null && cd.IsVisible && c.CheckResult == ActiveNodeBase.CheckResult.kBecomeActive && cn.ShowChildren && !cn.WasDebugComplete)
                                {
                                    sWdh[17]++;
                                    if (c.LifetimeWeight < 1f) sWdh[18]++;
                                    if (c.LifetimeWeight <= 0.5f) sWdh[19]++;
                                    if (c.LifetimeWeight <= 0f) sWdh[20]++;
                                    if (par != null && cd.IsRepeatable != par.IsRepeatable) { sWdh[21]++; if (c.LifetimeWeight < 1f) sWdh[22]++; }
                                }
                                if (c.Weight > 0f)
                                {
                                    cand++;
                                    ActiveDreamNode a = c.Node as ActiveDreamNode;
                                    bool t = a != null && a.NodeInstance != null && WeTieKind(s, a.NodeInstance) < 2;
                                    if (t) tied++;
                                    if (c.WasSelected) { picked = true; if (t) tiedWon = true; else plainWon = true; }
                                }
                                else if (c.CheckResult == ActiveNodeBase.CheckResult.kThrowAway)
                                {
                                    sWdh[10]++;
                                    int k = WdhCopy(c.Node, offered, active);
                                    sWdh[k]++;
                                    // blocked by an unseen copy (visible, active, not offered, not promised) where it would have
                                    // entered the draw: the parent rolled to show and completed by its event
                                    if (k == 13 && cd != null && cd.IsVisible && cn.ShowChildren && !cn.WasDebugComplete)
                                    {
                                        sWdh[23]++;
                                        ActiveDreamNode old = WdhMatch(c.Node, active) as ActiveDreamNode;
                                        if (old != null && old.NodeInstance != null && !sWeLeftAt.ContainsKey(WeLeftKey(m, old))) sWdh[24]++;
                                    }
                                }
                            }
                        }
                        if (cand == 0) continue;
                        sWdh[0]++; sWdh[3] += cand;
                        if (cand > 1) sWdh[1]++;
                        if (cand > sWdh[2]) sWdh[2] = cand;
                        if (picked) sWdh[4]++;
                        if (tied > 0) { sWdh[16]++; sWdh[5] += tied; if (tiedWon) sWdh[6]++; else if (plainWon) sWdh[7]++; }
                    }
                }
                d.Clear();
            }
        }

        // What a thrown-away child collides with now (EA's IsNodeAlreadyActive: same node, same subject): 11 the copy is
        // offered, 12 promised, 13 visible but off the list (an unseen leftover), 14 hidden, 15 no copy now (Test failed).
        static int WdhCopy(ActiveNodeBase n, IList offered, IList active)
        {
            ActiveNodeBase x = WdhMatch(n, active);
            if (x == null) return 15;
            ActiveDreamNode ad = x as ActiveDreamNode;
            if (ad == null || !ad.IsVisible) return 14;
            if (ad.IsPromised) return 12;
            return offered != null && offered.Contains(ad) ? 11 : 13;
        }

        // the active copy (same node, tree and subject) that made EA throw this child away, or null
        static ActiveNodeBase WdhMatch(ActiveNodeBase n, IList active)
        {
            DreamNodeInstanceBase ni = n != null ? n.GetNodeInstance() : null;
            if (ni == null || active == null) return null;
            foreach (object o in active)
            {
                ActiveNodeBase x = o as ActiveNodeBase;
                DreamNodeInstanceBase xi = x != null && x != n ? x.GetNodeInstance() : null;
                if (xi == null || xi.NodeId != ni.NodeId || xi.OwnerTreeId != ni.OwnerTreeId || !(x.Subject == n.Subject)) continue;
                return x;
            }
            return null;
        }

        static string WdhText()
        {
            if (sWeSaveHist == null || sWeHist == null) return "; draw history unavailable";
            return "; draws (human Sims) " + sWdh[0] + ", with 2+ wishes " + sWdh[1] + ", biggest " + sWdh[2] + ", wishes in draws " + sWdh[3]
                + ", draws shown " + sWdh[4] + "; draws with a trait wish " + sWdh[16] + " (trait wishes " + sWdh[5] + "): trait wish won "
                + sWdh[6] + ", plain wish won " + sWdh[7] + "; parents completed " + sWdh[8] + ", children not shown by the roll " + sWdh[9]
                + "; thrown away " + sWdh[10] + ": copy offered " + sWdh[11] + ", promised " + sWdh[12] + ", unseen leftover " + sWdh[13]
                + ", hidden " + sWdh[14] + ", no copy now " + sWdh[15] + "; lifetime factor computed " + sWdh[17] + ": below 1 " + sWdh[18]
                + ", 0.5 or less " + sWdh[19] + ", 0 or less " + sWdh[20] + "; child and parent repeat differently " + sWdh[21]
                + " (factor below 1 " + sWdh[22] + "); thrown away for an unseen copy where it would have entered a draw " + sWdh[23]
                + " (copy never offered " + sWdh[24] + ")";
        }

        // Is an ancestor of this node a trait tree's root? Parents by EA's own lookup (GetNodeInstance by id and tree).
        static bool WeUnderTraitRoot(DreamNodeInstanceBase n)
        {
            for (int depth = 0; n != null && depth < 64; depth++)
            {
                if (n.Primitive != null && WishEngineCore.IsTraitRootName(n.Primitive.Name)) return true;
                if (n.IsRootNode) return false;
                n = DreamsAndPromisesManager.GetNodeInstance(n.ParentInstanceId, n.OwnerTreeId);
            }
            return false;
        }

        // ---- wishretirehh [5547-5553], counted with the switch off too (docs/924 Q2): 5547 wishes retired (on: listener
        // removed, node left to EA's timeout), 5548 the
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
                    if (sWeLeftAt.ContainsKey(WeLeftKey(mgr, n))) sWeUnseenSrc[1]++;
                    else sWeUnseenSrc[2]++;
                    if (n.DebugCompleteFlags != ActiveDreamNode.DebugCompleteReasons.kNone) sWeUnseenSrc[3]++;
                }
                WeBefore wb = new WeBefore();
                wb.Offered = offered != null ? new List<ActiveDreamNode>(offered) : new List<ActiveDreamNode>();
                if (done != null) foreach (ActiveDreamNode n in done)
                {
                    if (n == null || n.NodeInstance == null) continue;
                    int k = n.IsPromised ? 0 : (offered != null && offered.Contains(n)) ? 1 : n.IsVisible ? 2 : 3;
                    string pk = WeNodeKey(n.NodeInstance.OwnerTreeId, n.NodeInstance.NodeId);
                    wb.Parents[pk] = k;
                    wb.Names[pk] = (n.NodeInstance.Primitive != null ? n.NodeInstance.Primitive.Name : n.NodeInstance.PrimitiveId.ToString())
                        + " (" + (n.NodeInstance.Primitive != null ? n.NodeInstance.Primitive.TriggerEvent.ToString() : "?") + ")";
                }
                return wb;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5551]++; return null; }
        }

        // 5558 (log only, docs/924 Status 06:06): new offers of a wish (manager, primitive) that left the offered list
        // unpromised as a retire case less than a sim-day before, with the switch on (retired) or off (kept).
        // shortcut: keyed by primitive, not subject; cleared past 4096 entries.
        static readonly Dictionary<ulong, float> sWeLeftAt = new Dictionary<ulong, float>();
        static ulong WeLeftKey(DreamsAndPromisesManager mgr, ActiveDreamNode n) { return ((ulong)(uint)mgr.GetHashCode() << 32) | (uint)n.NodeInstance.PrimitiveId; }

        // ---- offer origins (log only, docs/924 Status 2026-12-08 08:00). Each new offer of a human Sim, by the parent that
        // completed in the same Update: 0 a promised wish, 1 a wish on the offered list, 2 a visible wish no longer on the
        // list (an unseen leftover, see 5552), 3 a hidden node (root, hub, trigger), 4 no completed wish parent in this
        // Update (a timer, a chain of auto-satisfied nodes, a full refresh). Read with WishEngineCounters.
        static readonly int[] sWeOrigin = new int[5];
        sealed class WeBefore
        {
            public List<ActiveDreamNode> Offered;
            public readonly Dictionary<string, int> Parents = new Dictionary<string, int>();
            public readonly Dictionary<string, string> Names = new Dictionary<string, string>();  // parent key -> "tree: parent"
        }
        static readonly Dictionary<string, int> sWeOriginHub = new Dictionary<string, int>();  // new offers by parent node
        static string WeNodeKey(ulong tree, uint node) { return tree.ToString() + ":" + node.ToString(); }

        // wishretirehh's cooldown: (manager, node, subject) -> sim-hour retired, what EA's IsNodeAlreadyActive matches a kept
        // node by (NodeReference, Subject ==; the subject by its own hash). WeActiveHook throws away a new node of it for
        // kWeRetireHours. Static, not saved: after a reload a retired wish can come back at once, as in EA.
        const float kWeRetireHours = 24f;
        static readonly Dictionary<string, float> sWeRetired = new Dictionary<string, float>();
        static int sWeRetireBlocked;
        static string WeRetireKey(DreamsAndPromisesManager mgr, ActiveDreamNode n)
        {
            ActiveNodeBase.NodeSubject s = n.Subject;
            return mgr.GetHashCode() + ":" + WeNodeKey(n.OwnerTreeId, n.InstanceId) + ":" + n.PrimitiveId + ":" + (s == null ? "-" : (int)s.mType + "." + s.GetHashCode());
        }
        static bool WeRetiredRecently(DreamsAndPromisesManager mgr, ActiveDreamNode n, float now)
        {
            string k = WeRetireKey(mgr, n);
            float t;
            if (!sWeRetired.TryGetValue(k, out t)) return false;
            if (now - t < kWeRetireHours) return true;
            sWeRetired.Remove(k);
            return false;
        }

        // after EA's Update: each wish that left the offered list is sorted by WishEngineCore.LeftPanel.
        static void WeAfterUpdate(DreamsAndPromisesManager mgr, object before)
        {
            WeBefore wb = before as WeBefore;
            if (wb == null) return;
            List<ActiveDreamNode> was = wb.Offered;
            try
            {
                List<ActiveDreamNode> offered = sWeOffered.GetValue(mgr) as List<ActiveDreamNode>;
                List<ActiveNodeBase> active = sWeActive.GetValue(mgr) as List<ActiveNodeBase>;
                if (offered == null || active == null) return;
                int[] c = PatchCounters();
                bool on = ShortcutOn("wishretirehh");
                bool panel = mgr == DreamsAndPromisesManager.ActiveDreamsAndPromisesManager;
                float now = Sims3.Gameplay.Utilities.SimClock.ElapsedTime(Sims3.Gameplay.Utilities.TimeUnit.Hours);
                bool human = mgr.Actor != null && mgr.Actor.SimDescription != null && mgr.Actor.SimDescription.IsHuman;
                if (human) foreach (ActiveDreamNode n in offered)
                {
                    if (n == null || n.NodeInstance == null || was.Contains(n)) continue;
                    int k;
                    string pk = WeNodeKey(n.NodeInstance.OwnerTreeId, n.NodeInstance.ParentInstanceId);
                    if (!wb.Parents.TryGetValue(pk, out k)) k = 4;
                    sWeOrigin[k]++;
                    string hn;
                    if (k == 3 && wb.Names.TryGetValue(pk, out hn) && sWeOriginHub.Count < 2048) { int c0; sWeOriginHub.TryGetValue(hn, out c0); sWeOriginHub[hn] = c0 + 1; }
                }
                foreach (ActiveDreamNode n in offered)
                {
                    float t;
                    if (n == null || n.NodeInstance == null || was.Contains(n) || !sWeLeftAt.TryGetValue(WeLeftKey(mgr, n), out t)) continue;
                    if (now - t < 24f) c[5558]++;
                    sWeLeftAt.Remove(WeLeftKey(mgr, n));
                }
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
                        if (n.NodeInstance != null) { if (sWeLeftAt.Count > 4096) sWeLeftAt.Clear(); sWeLeftAt[WeLeftKey(mgr, n)] = now; }
                        if (!on) { c[5548]++; continue; }
                        // retired: removed with EA's RemoveActiveNode (listener, references, panel), and WeActiveHook keeps it
                        // from being created again for kWeRetireHours: removing it alone let a repeating parent offer it again
                        // and again (docs/924 Status 08:35). Not a listener-less node kept alive: that one is saved without
                        // its listener and, the static list gone after a reload, stayed active for good (review 12-08).
                        mgr.RemoveActiveNode(n);
                        if (sWeRetired.Count >= 4096) sWeRetired.Clear();  // shortcut: past the cap, the cooldowns restart
                        sWeRetired[WeRetireKey(mgr, n)] = now;
                        c[5547]++;
                    }
                }
                // wishpanelfillhh (docs/924 §5.5): EA's full Update purges shown wishes past their DisplayTime but refills the
                // panel only when something else changed in that Update, so a freed slot can stay empty while wishes wait.
                // Log: Updates that end so (and the refills with the switch on), and shown pairs EA counts as equivalent.
                if (shown != null)
                {
                    int waiting = 0;
                    foreach (ActiveDreamNode n in offered) if (n != null && !shown.Contains(n)) waiting++;
                    if (shown.Count < 3 && waiting > 0)
                    {
                        sWeSlotIdle++;
                        if (ShortcutOn("wishpanelfillhh") && DreamsAndPromisesModel.Singleton != null) { mgr.RefreshDisplayedDreams(); sWeSlotFilled++; }  // EA's own guard before a refresh
                    }
                    for (int i = 0; i < shown.Count; i++)
                        for (int j = i + 1; j < shown.Count; j++)
                            if (shown[i] != null && shown[j] != null && shown[i].IsNodeEquivalent(shown[j]) != ActiveDreamNode.EquivalentType.kNotEquivalent) sWePanelTwins++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5551]++; }
        }
        static int sWeSlotIdle, sWeSlotFilled, sWePanelTwins;
        static readonly int[] sWeUnseenSrc = new int[4];  // unseen completions (5552): [0] unused (muted, before 12-08), left the panel and kept, never offered; debug-completed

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
                    bool excluded = false;  // counted with the switch off too; a failure here must not skip the weight fix below
                    if (w >= 0f && !n.IsNullNode)
                    {
                        try { excluded = WeTraitExcluded(n.Owner, ni); }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[5543]++; }
                    }
                    if (excluded && ShortcutOn("wishtraitexcludehh")) return -1f;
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

        static readonly FieldInfo sWeMinTraits = typeof(DreamNodeInstance).GetField("mMinTraitsReqired", kInstAll);
        static readonly FieldInfo sWeMinSkill = typeof(DreamNodeInstance).GetField("mMinSkill", kInstAll);
        static readonly FieldInfo sWeMaxSkill = typeof(DreamNodeInstance).GetField("mMaxSkill", kInstAll);
        static readonly FieldInfo sWeTrees = typeof(DreamsAndPromisesManager).GetField("sDreamTrees", BindingFlags.Static | BindingFlags.NonPublic);

        // wishstalebranchhh (docs/924 §5.8-5.9): a node's gates, the ancestors whose state must still hold for it to be created.
        // The walk stops at the node's first visible ancestor (a follow-up of a wish the Sim did: gates above it held then, and
        // doing it can end one, as Join a career ends Have no job) and at a start node (EA's StartupTree starts it on its
        // own, whatever its ancestors), each still a gate itself. A gate above a one-time event that can end its state is
        // skipped: a hidden node that is not repeatable and waited for an event completed once, while the gates above held,
        // and the wishes below react to it (Lost Friendship's follow a friend's mean social; WishEngineCore.EventEndsGate).
        // A wake-up, a purchase or a skill level ends no trait, season or holiday: those gates stay. A repeating node above
        // the event (a hub) re-creates it, so the cycle stays gated. Offline (docs/924 §5.9): 18 of 2,084 gated wish paths.
        // A state gate (Season 0): a hidden node with an EA state check
        // (WishEngineCore.StateGate). A subject gate is kept
        // only when every node from the gate down to this one passes its subject on (SubjectType None or InheritsSubject, as
        // EA's ActiveDreamNode constructor does), so the wish's own subject is the gate's. A season gate: a season-start node
        // without a state check (WishEngineCore.SeasonOfPrimitive). One walk per node by EA's own parent lookup, cached.
        sealed class WeGate
        {
            public readonly DreamNodeInstance Node; public readonly int Season; public readonly bool Subject;
            public string Event;  // for a gate the walk skipped: the one-time event node below it that can end its state
            public WeGate(DreamNodeInstance node, int season, bool subject) { Node = node; Season = season; Subject = subject; }
        }
        static readonly Dictionary<DreamNodeInstanceBase, List<WeGate>> sWeGates = new Dictionary<DreamNodeInstanceBase, List<WeGate>>();
        static readonly Dictionary<string, int> sWeStaleNames = new Dictionary<string, int>();
        // gates the walk skipped because a one-time event that can end their state lies between them and the node (5585)
        static readonly Dictionary<DreamNodeInstanceBase, List<WeGate>> sWeEventSkips = new Dictionary<DreamNodeInstanceBase, List<WeGate>>();
        static readonly Dictionary<string, int> sWeEventKeptNames = new Dictionary<string, int>();
        static ActiveDreamNode sWeGateLast; static bool sWeGateLastClosed;  // WeActiveHook's last node and its gate result
        static bool WePassesSubject(DreamNodeInstanceBase n)
        {
            DreamNodeInstance di = n as DreamNodeInstance;
            return di != null && (di.SubjectType == DreamNodePrimitive.InputSubjectType.None || di.InheritsSubject);
        }
        static List<WeGate> WeGates(DreamNodeInstanceBase node)
        {
            List<WeGate> l;
            if (sWeGates.TryGetValue(node, out l)) return l;
            l = null;
            bool passes = WePassesSubject(node);  // every node below the current ancestor, down to this one, passes its subject on
            List<DreamNodePrimitive> evs = null;  // one-time events between the current ancestor and this node, no repeating node above them
            List<WeGate> skipped = null;
            DreamNodeInstanceBase n = node.IsRootNode ? null : DreamsAndPromisesManager.GetNodeInstance(node.ParentInstanceId, node.OwnerTreeId);
            for (int depth = 0; n != null && depth < 64; depth++)
            {
                DreamNodeInstance di = n as DreamNodeInstance;
                DreamNodePrimitive p = n.Primitive;
                if (di != null && p != null)
                {
                    int kind = !di.IsVisible && p.CheckFunction != null
                        ? WishEngineCore.StateGate(p.CheckFunction.Method.Name) : WishEngineCore.GateNone;
                    int season = WishEngineCore.SeasonOfPrimitive(n.PrimitiveId);
                    if (kind == WishEngineCore.GateOwner || (kind == WishEngineCore.GateSubject && passes))
                    {
                        WeGate gg = new WeGate(di, 0, kind == WishEngineCore.GateSubject);
                        string ck = p.CheckFunction.Method.Name;
                        if (evs != null) foreach (DreamNodePrimitive e in evs)
                            if (WishEngineCore.EventEndsGate(ck, e.TriggerEvent.ToString())) { gg.Event = e.Name; break; }
                        if (gg.Event != null) (skipped ?? (skipped = new List<WeGate>())).Add(gg);
                        else (l ?? (l = new List<WeGate>())).Add(gg);
                    }
                    else if (kind == WishEngineCore.GateNone && season != 0)
                        (l ?? (l = new List<WeGate>())).Add(new WeGate(di, season, false));  // no event ends a season
                    if (di.IsRepeatable) evs = null;
                    else if (kind == WishEngineCore.GateNone && season == 0 && !di.IsVisible && p.TriggerEvent != EventTypeId.kEventNone
                        && p.TriggerEvent != EventTypeId.kDnPSynchronizeEvent) (evs ?? (evs = new List<DreamNodePrimitive>())).Add(p);  // not the next-heartbeat glue
                }
                if (n.IsRootNode || n.PotentialStartNode || (di != null && di.IsVisible)) break;  // a visible season node still holds
                passes = passes && WePassesSubject(n);
                n = DreamsAndPromisesManager.GetNodeInstance(n.ParentInstanceId, n.OwnerTreeId);
            }
            if (sWeGates.Count < 16384) { sWeGates[node] = l; if (skipped != null) sWeEventSkips[node] = skipped; }
            return l;
        }
        // The first gate of the node that is closed for its owner (its branch is stale), or null. Called from WeActiveHook for
        // a node ScoreChildren just made (its subject already taken from its parent), and from WishStaleBranchCheck. A state
        // gate is re-tested on a throwaway node, as EA's tree setup tests start nodes (DreamTree.StartupTree.RunTest), given
        // the node's subject
        // for a subject gate; open when it auto-satisfies, when the node has no subject to give, or when EA reports the
        // check unsupported. count: 5584 (state) or 5583 (season), and the gate names.
        static DreamNodeInstance WeClosedGate(ActiveDreamNode n, bool count)
        {
            Sims3.Gameplay.Actors.Sim sim = n.Owner;
            if (sim == null || sim.SimDescription == null || n.NodeInstance == null) return null;
            List<WeGate> l = WeGates(n.NodeInstance);
            if (l == null) return null;
            foreach (WeGate g in l)
            {
                if (!WeGateClosed(n, sim, g)) continue;
                if (count)
                {
                    PatchCounters()[g.Season != 0 ? 5583 : 5584]++;
                    string k = g.Node.Primitive.Name; int c0;
                    if (sWeStaleNames.Count < 256 || sWeStaleNames.ContainsKey(k)) { sWeStaleNames.TryGetValue(k, out c0); sWeStaleNames[k] = c0 + 1; }
                }
                return g.Node;
            }
            return null;
        }
        // Is this gate closed for the node's owner? A state gate is re-tested on a throwaway node (see WeClosedGate).
        static bool WeGateClosed(ActiveDreamNode n, Sims3.Gameplay.Actors.Sim sim, WeGate g)
        {
            if (g.Season != 0)
            {
                if (!Sims3.Gameplay.Seasons.SeasonsManager.Enabled
                    || !WishEngineCore.OutOfSeason(g.Season, (int)Sims3.Gameplay.Seasons.SeasonsManager.CurrentSeason)) return false;
            }
            else
            {
                if (g.Subject)
                {
                    // EA's constructor turns a Sim subject into an OutOfWorldSim one (or back) down a chain, the only
                    // change of type: a subject of the other kind than the gate's is left open (a friendship check given
                    // an OutOfWorldSim fails while the friendship holds). A gone Sim subject (none, dead, not contactable)
                    // is left to EA: RunCheckFunction's subject pre-checks would close the gate even for wishes valid
                    // after death.
                    ActiveNodeBase.NodeSubject s = n.Subject;
                    if (s == null || s.mType == DreamNodePrimitive.InputSubjectType.None) return false;
                    if ((s.mType == DreamNodePrimitive.InputSubjectType.OutOfWorldSim) != (g.Node.SubjectType == DreamNodePrimitive.InputSubjectType.OutOfWorldSim)) return false;
                    if (s.mType == DreamNodePrimitive.InputSubjectType.Sim || s.mType == DreamNodePrimitive.InputSubjectType.Pet
                        || s.mType == DreamNodePrimitive.InputSubjectType.SimOrPet || s.mType == DreamNodePrimitive.InputSubjectType.OutOfWorldSim)
                    {
                        Sims3.UI.CAS.IMiniSimDescription sd = s.SimDescription;
                        if (sd == null || sd.IsDead || !sd.IsContactable) return false;
                    }
                }
                ActiveDreamNode t = ActiveDreamNode.CreateNodeForPotentialStartTesting(sim, g.Node);
                if (t == null) return false;
                if (g.Subject) t.SetSubject(n.Subject);
                ActiveNodeBase.CheckResult r = t.Test();
                if (r == ActiveNodeBase.CheckResult.kAutoSatisfy || r == ActiveNodeBase.CheckResult.kNotSupported) return false;
            }
            return true;
        }
        // A new node no gate closed: was it kept only because an event that can end a gate's state lies between them, and
        // that gate is closed now?
        // Counts 5585 and the gate and event names (switch off too). Called once per new node, from WeActiveHook.
        static void WeCountEventKept(ActiveDreamNode n)
        {
            Sims3.Gameplay.Actors.Sim sim = n.Owner;
            List<WeGate> l;
            if (sim == null || sim.SimDescription == null || n.NodeInstance == null || !sWeEventSkips.TryGetValue(n.NodeInstance, out l)) return;
            foreach (WeGate g in l)
            {
                if (!WeGateClosed(n, sim, g)) continue;
                PatchCounters()[5585]++;
                string k = g.Node.Primitive.Name + " < " + g.Event; int c0;
                if (sWeEventKeptNames.Count < 256 || sWeEventKeptNames.ContainsKey(k)) { sWeEventKeptNames.TryGetValue(k, out c0); sWeEventKeptNames[k] = c0 + 1; }
                return;
            }
        }
        // docs/924 §5.9 live check (reflect_call Ts3Fixes.Fixes.WishStaleBranchCheck): the selected Sim's active nodes under a
        // gate and under a closed one, by gate, the nodes thrown away so far (5583 + 5584) by gate, and the new nodes kept
        // past an event that can end the state of a gate that was closed (5585).
        public static string WishStaleBranchCheck()
        {
            Sims3.Gameplay.Actors.Sim sim = Sims3.Gameplay.Actors.Sim.ActiveActor;
            DreamsAndPromisesManager m = sim != null ? sim.DreamsAndPromisesManager : null;
            IList active = m != null && sWeActive != null ? sWeActive.GetValue(m) as IList : null;
            if (active == null) return "wishstale: no selected Sim";
            int n = 0, under = 0, stale = 0;
            Dictionary<string, int> by = new Dictionary<string, int>();
            foreach (object o in active)
            {
                ActiveDreamNode a = o as ActiveDreamNode;
                if (a == null || a.NodeInstance == null) continue;
                n++;
                if (WeGates(a.NodeInstance) == null) continue;
                under++;
                DreamNodeInstance s = WeClosedGate(a, false);
                if (s == null) continue;
                stale++;
                string subj = a.Subject != null && a.Subject.mType != DreamNodePrimitive.InputSubjectType.None
                    ? " [" + a.Subject.mType + " " + (a.Subject.SimDescription is Sims3.Gameplay.CAS.SimDescription ? ((Sims3.Gameplay.CAS.SimDescription)a.Subject.SimDescription).FullName : a.Subject.SimDescription != null ? "sim " + a.Subject.SimDescription.SimDescriptionId : a.Subject.EnumValue.ToString()) + "]" : "";
                string k = s.Primitive.Name + subj + (a.IsVisible ? "" : " (hidden node)"); int c0; by.TryGetValue(k, out c0); by[k] = c0 + 1;
            }
            System.Text.StringBuilder b = new System.Text.StringBuilder("wishstale: active nodes ").Append(n).Append(", under a gate ").Append(under)
                .Append(", under a closed gate ").Append(stale);
            foreach (KeyValuePair<string, int> e in by) b.Append("; ").Append(e.Key).Append(" x").Append(e.Value);
            b.Append(" | thrown away by gate:");
            foreach (KeyValuePair<string, int> e in sWeStaleNames) b.Append(' ').Append(e.Key).Append(" x").Append(e.Value).Append(';');
            b.Append(" | kept past an event that ends the gate (closed gate < event):");
            foreach (KeyValuePair<string, int> e in sWeEventKeptNames) b.Append(' ').Append(e.Key).Append(" x").Append(e.Value).Append(';');
            return b.ToString();
        }

        // docs/924 §5.9 forced check of the event table (reflect_call Ts3Fixes.Fixes.WishLostFriendCheck): "drop" finds a
        // household Sim's active hidden "Stop being friends with $sim" node (it waits below Lost Friendship's "Be friends with
        // $sim" gate, which completed when they became friends) whose subject is still a friend or better and ends that friendship (EA's Relationship.ForceChangeState to Acquaintance, which sends
        // kRelationshipLTRChanged, the trigger of "Stop being friends with $sim"); "after" lists that Sim's active nodes about
        // the dropped friend, with 5584 and 5585. The new nodes past the event must be kept (5585), not thrown away.
        static Sims3.Gameplay.CAS.SimDescription sWeLfOwner, sWeLfFriend;
        public static string WishLostFriendCheck(string mode)
        {
            Sims3.Gameplay.Actors.Sim act = Sims3.Gameplay.Actors.Sim.ActiveActor;
            if (act == null || act.Household == null) return "wishlostfriend: no selected Sim";
            int[] c = PatchCounters();
            string ctr = "; 5584=" + c[5584] + " 5585=" + c[5585];
            if (mode == "after")
            {
                if (sWeLfOwner == null || sWeLfOwner.CreatedSim == null) return "wishlostfriend after: no earlier drop" + ctr;
                DreamsAndPromisesManager m0 = sWeLfOwner.CreatedSim.DreamsAndPromisesManager;
                IList act0 = m0 != null ? sWeActive.GetValue(m0) as IList : null;
                System.Text.StringBuilder b0 = new System.Text.StringBuilder("wishlostfriend after: " + sWeLfOwner.FullName + " about " + sWeLfFriend.FullName + ":");
                int k0 = 0;
                if (act0 != null)
                    foreach (object o in act0)
                    {
                        ActiveDreamNode a = o as ActiveDreamNode;
                        if (a == null || a.Subject == null || a.NodeInstance == null || a.NodeInstance.Primitive == null) continue;
                        if (!object.ReferenceEquals(a.Subject.SimDescription, sWeLfFriend)) continue;
                        k0++;
                        b0.Append(' ').Append(a.NodeInstance.Primitive.Name).Append(a.IsVisible ? "" : " (hidden)").Append(';');
                    }
                return b0.Append(" nodes ").Append(k0).Append(ctr).ToString();
            }
            int hubs = 0;
            foreach (Sims3.Gameplay.Actors.Sim sim in act.Household.Sims)
            {
                DreamsAndPromisesManager m = sim != null ? sim.DreamsAndPromisesManager : null;
                IList active = m != null ? sWeActive.GetValue(m) as IList : null;
                if (active == null) continue;
                foreach (object o in active)
                {
                    ActiveDreamNode a = o as ActiveDreamNode;
                    if (a == null || a.IsVisible || a.NodeInstance == null || a.NodeInstance.Primitive == null || a.Subject == null) continue;
                    if (a.NodeInstance.Primitive.Name != "Stop being friends with $sim") continue;
                    hubs++;
                    Sims3.Gameplay.CAS.SimDescription f = a.Subject.SimDescription as Sims3.Gameplay.CAS.SimDescription;
                    if (f == null || f.CreatedSim == null || f.IsDead) continue;
                    Sims3.Gameplay.Socializing.Relationship r = Sims3.Gameplay.Socializing.Relationship.Get(sim.SimDescription, f, false);
                    if (r == null || r.LTR == null) continue;
                    Sims3.UI.Controller.LongTermRelationshipTypes was = r.LTR.CurrentLTR;
                    if (was != Sims3.UI.Controller.LongTermRelationshipTypes.Friend && was != Sims3.UI.Controller.LongTermRelationshipTypes.GoodFriend
                        && was != Sims3.UI.Controller.LongTermRelationshipTypes.BestFriend) continue;
                    if (mode != "drop") return "wishlostfriend " + mode + ": " + sim.SimDescription.FullName + " and " + f.FullName + " (" + was + ")" + ctr;
                    r.ForceChangeState(Sims3.UI.Controller.LongTermRelationshipTypes.Acquaintance);
                    sWeLfOwner = sim.SimDescription; sWeLfFriend = f;
                    return "wishlostfriend drop: " + sim.SimDescription.FullName + " and " + f.FullName + ": " + was + " -> " + r.LTR.CurrentLTR + ctr;
                }
            }
            throw new InvalidOperationException("wishlostfriend " + mode + ": no active hidden \"Stop being friends with $sim\" node with a friend now (" + hubs + " such nodes)" + ctr);
        }

        // wishtraitexcludehh (docs/924 §5.7): wish (primitive, input subject) -> traits EA excludes in at least half of the
        // wish's visible non-root nodes and requires in none; fate-ball trees left out. Built once the trees are loaded.
        static Dictionary<string, List<Sims3.Gameplay.ActorSystems.TraitNames>> sWeExcl;
        static string WeExclKey(DreamNodeInstance ni)
        {
            ActiveNodeBase.NodeSubject s = ni.InputSubject;
            return ni.PrimitiveId + ":" + (s != null ? (int)s.mType + ":" + s.EnumValue : "-");
        }
        static Dictionary<string, List<Sims3.Gameplay.ActorSystems.TraitNames>> WeExclTable()
        {
            if (sWeExcl != null) return sWeExcl;
            IDictionary trees = sWeTrees != null ? sWeTrees.GetValue(null) as IDictionary : null;
            if (trees == null || trees.Count == 0) return null;
            Dictionary<string, int> nodes = new Dictionary<string, int>();
            Dictionary<string, Dictionary<Sims3.Gameplay.ActorSystems.TraitNames, int>> exc = new Dictionary<string, Dictionary<Sims3.Gameplay.ActorSystems.TraitNames, int>>();
            Dictionary<string, Dictionary<Sims3.Gameplay.ActorSystems.TraitNames, bool>> req = new Dictionary<string, Dictionary<Sims3.Gameplay.ActorSystems.TraitNames, bool>>();
            foreach (object v in trees.Values)
            {
                DreamTree tree = v as DreamTree;
                if (tree == null || (tree.Name != null && tree.Name.Contains("MagicFateBall"))) continue;
                foreach (DreamNodeInstanceBase nb in tree.Nodes)
                {
                    DreamNodeInstance ni = nb as DreamNodeInstance;
                    if (ni == null || ni.IsRootNode || !ni.IsVisible) continue;
                    string k = WeExclKey(ni);
                    int c0; nodes.TryGetValue(k, out c0); nodes[k] = c0 + 1;
                    foreach (object o in ni.TraitsList)
                    {
                        DreamNodeInstance.TraitInfo t = (DreamNodeInstance.TraitInfo)o;
                        if (t.Excluded)
                        {
                            Dictionary<Sims3.Gameplay.ActorSystems.TraitNames, int> e; if (!exc.TryGetValue(k, out e)) exc[k] = e = new Dictionary<Sims3.Gameplay.ActorSystems.TraitNames, int>();
                            int c1; e.TryGetValue(t.Trait, out c1); e[t.Trait] = c1 + 1;
                        }
                        if (t.Required)
                        {
                            Dictionary<Sims3.Gameplay.ActorSystems.TraitNames, bool> r; if (!req.TryGetValue(k, out r)) req[k] = r = new Dictionary<Sims3.Gameplay.ActorSystems.TraitNames, bool>();
                            r[t.Trait] = true;
                        }
                    }
                }
            }
            Dictionary<string, List<Sims3.Gameplay.ActorSystems.TraitNames>> res = new Dictionary<string, List<Sims3.Gameplay.ActorSystems.TraitNames>>();
            foreach (KeyValuePair<string, Dictionary<Sims3.Gameplay.ActorSystems.TraitNames, int>> e in exc)
            {
                Dictionary<Sims3.Gameplay.ActorSystems.TraitNames, bool> r; req.TryGetValue(e.Key, out r);
                foreach (KeyValuePair<Sims3.Gameplay.ActorSystems.TraitNames, int> t in e.Value)
                    if (WishEngineCore.MajorityExcluded(t.Value, nodes[e.Key], r != null && r.ContainsKey(t.Key)))
                    {
                        List<Sims3.Gameplay.ActorSystems.TraitNames> l; if (!res.TryGetValue(e.Key, out l)) res[e.Key] = l = new List<Sims3.Gameplay.ActorSystems.TraitNames>();
                        l.Add(t.Key);
                    }
            }
            sWeExcl = res;
            return res;
        }
        // Does the Sim have a trait the wish's other nodes exclude and this node leaves open? Counts 5582 (switch off too).
        static bool WeTraitExcluded(Sims3.Gameplay.Actors.Sim sim, DreamNodeInstance ni)
        {
            if (sim == null || sim.TraitManager == null) return false;
            Dictionary<string, List<Sims3.Gameplay.ActorSystems.TraitNames>> tab = WeExclTable();
            List<Sims3.Gameplay.ActorSystems.TraitNames> l;
            if (tab == null || !tab.TryGetValue(WeExclKey(ni), out l)) return false;
            foreach (Sims3.Gameplay.ActorSystems.TraitNames t in l)
            {
                if (!sim.HasTrait(t)) continue;
                bool own = false;
                foreach (object o in ni.TraitsList) { DreamNodeInstance.TraitInfo x = (DreamNodeInstance.TraitInfo)o; if (x.Trait == t && (x.Excluded || x.Required)) own = true; }
                if (own) continue;
                PatchCounters()[5582]++;
                return true;
            }
            return false;
        }
        // docs/924 §5.7 offline check (reflect_call Ts3Fixes.Fixes.WishTraitExcludeTable): the table's size and a few rows.
        public static string WishTraitExcludeTable()
        {
            Dictionary<string, List<Sims3.Gameplay.ActorSystems.TraitNames>> tab = WeExclTable();
            if (tab == null) return "wishtraitexclude: trees not loaded";
            int n = 0; foreach (List<Sims3.Gameplay.ActorSystems.TraitNames> l in tab.Values) n += l.Count;
            System.Text.StringBuilder b = new System.Text.StringBuilder("wishtraitexclude: wishes ").Append(tab.Count).Append(", wish-trait rules ").Append(n);
            Sims3.Gameplay.Actors.Sim sim = Sims3.Gameplay.Actors.Sim.ActiveActor;
            if (sim != null && sim.TraitManager != null)
            {
                int hit = 0; System.Text.StringBuilder ex = new System.Text.StringBuilder();
                foreach (KeyValuePair<string, List<Sims3.Gameplay.ActorSystems.TraitNames>> e in tab)
                    foreach (Sims3.Gameplay.ActorSystems.TraitNames t in e.Value)
                        if (sim.HasTrait(t)) { hit++; if (hit <= 12) ex.Append(e.Key).Append(' ').Append(t).Append("; "); }
                b.Append("; rules matching the selected Sim's traits ").Append(hit).Append(": ").Append(ex.ToString());
            }
            return b.ToString();
        }

        // the node's trait entries: plain ones, and required or excluded ones (gates)
        static void WeTraitCounts(DreamNodeInstance ni, out int plain, out int gates)
        {
            plain = 0; gates = 0;
            foreach (object o in ni.TraitsList)
            {
                DreamNodeInstance.TraitInfo t = (DreamNodeInstance.TraitInfo)o;
                if (t.Required || t.Excluded) gates++; else plain++;
            }
        }

        // wishlifetimehh: EA's advertisement, then the lifetime factor by the parent's own repeat flag (0..1). 5580 counts the
        // scorings where the two differ, with the switch off too.
        public class WeAdvHook
        {
            public float AdvHook(ActiveNodeBase parentNode, out float weight, out float lifeTimeWeight, out ActiveDreamNode.WeightData weightData)
            {
                float r = AdvOrig(parentNode, out weight, out lifeTimeWeight, out weightData);
                try
                {
                    ActiveDreamNode me = (object)this as ActiveDreamNode;
                    ActiveDreamNode par = parentNode as ActiveDreamNode;
                    if (weight < 0f || me == null || par == null || me.NodeInstance == null || par.NodeInstance == null) return r;
                    float f = WishEngineCore.FixedLifeFactor(par.IsRepeatable, par.NodeInstance.RepeatTime, par.RepeatTimer,
                        par.NodeInstance.SatisfyTime, par.TimeActive, me.IsPromised);
                    if (f == lifeTimeWeight) return r;
                    PatchCounters()[5580]++;
                    if (!ShortcutOn("wishlifetimehh")) return r;
                    lifeTimeWeight = f;
                    return weight * (me.NodeInstance.MaxAdvertisement - me.NodeInstance.MinAdvertisement) * f + me.NodeInstance.MinAdvertisement;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5543]++; return r; }
            }
            public float AdvOrig(ActiveNodeBase parentNode, out float weight, out float lifeTimeWeight, out ActiveDreamNode.WeightData weightData)
            { weight = 0f; lifeTimeWeight = 1f; weightData = null; return 0f; } // receives ActiveDreamNode.CalculateAdvertisement
        }

        // wishunseencopyhh: when the copy that blocks a visible child is unseen (visible, not offered, not promised), the copy
        // goes (RemoveActiveNode: active and reference lists, offered list; the completed list EA is looping over is not
        // touched) and EA's check runs again, so the child is tested and scored as if the copy were not there. The copy's
        // progress (InternalCount, time active) is lost; the child has the same children, so a chain goes on through it.
        // 5581 counts such blocks, with the switch off too.
        public class WeActiveHook
        {
            public bool ActiveHook(ActiveNodeBase node)
            {
                bool r = ActiveOrig(node);
                if (!r)
                {
                    // EA calls this only in ScoreChildren, before Test: true throws the new node away
                    ActiveDreamNode nn = node as ActiveDreamNode;
                    DreamsAndPromisesManager mm = (object)this as DreamsAndPromisesManager;
                    if (nn == null || mm == null || nn.NodeInstance == null) return r;
                    try
                    {
                        // ScoreChildren asks again for a hidden node with children: one test and one count per node
                        if (nn != sWeGateLast)
                        {
                            sWeGateLast = nn; sWeGateLastClosed = WeClosedGate(nn, true) != null;
                            if (!sWeGateLastClosed && sWeEventSkips.Count > 0) WeCountEventKept(nn);
                        }
                        if (sWeGateLastClosed && ShortcutOn("wishstalebranchhh")) return true;  // docs/924 §5.9
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[5543]++; }
                    try
                    {
                        if (nn.IsVisible && sWeRetired.Count > 0 && ShortcutOn("wishretirehh")
                            && WeRetiredRecently(mm, nn, Sims3.Gameplay.Utilities.SimClock.ElapsedTime(Sims3.Gameplay.Utilities.TimeUnit.Hours)))
                        { sWeRetireBlocked++; return true; }  // docs/924 M2
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[5551]++; }
                    return r;
                }
                try
                {
                    DreamsAndPromisesManager mgr = (object)this as DreamsAndPromisesManager;
                    ActiveDreamNode nd = node as ActiveDreamNode;
                    if (mgr == null || nd == null || !nd.IsVisible || sWeActive == null || sWeOffered == null) return r;
                    IList active = sWeActive.GetValue(mgr) as IList, offered = sWeOffered.GetValue(mgr) as IList;
                    ActiveDreamNode old = WdhMatch(node, active) as ActiveDreamNode;
                    if (old == null || !old.IsVisible || old.IsPromised || offered == null || offered.Contains(old)) return r;
                    PatchCounters()[5581]++;
                    if (!ShortcutOn("wishunseencopyhh")) return r;
                    mgr.RemoveActiveNode(old);
                    return ActiveOrig(node);  // another copy (offered, promised) still blocks
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5543]++; return r; }
            }
            public bool ActiveOrig(ActiveNodeBase node) { return false; } // receives DreamsAndPromisesManager.IsNodeAlreadyActive
        }

        public class WeTraitsHook
        {
            public float TraitsHook(Sims3.Gameplay.Actors.Sim toCheck)
            {
                float s = TraitsOrig(toCheck);
                try
                {
                    DreamNodeInstance ni = (object)this as DreamNodeInstance;
                    if (s != 0f || ni == null || !ni.HasRequiredOrExcludedTraits || sWeMinTraits == null) return s;
                    int plain, gates;
                    WeTraitCounts(ni, out plain, out gates);
                    int min = Convert.ToInt32(sWeMinTraits.GetValue(ni));
                    if (!WishEngineCore.GateOnlyZero(s, plain, gates, min)) return s;
                    PatchCounters()[5559]++;
                    return WishEngineCore.TraitScore(ShortcutOn("wishtraitgatehh"), s, plain, gates, min);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5543]++; return s; }
            }
            public float TraitsOrig(Sims3.Gameplay.Actors.Sim toCheck) { return 0f; } // receives DreamNodeInstance.TraitsScore
        }

        // wishskillfloorhh (docs/924 §5.12): EA's SkillScoreHelper(toCheck, maxVal, skill) returns the running maximum, raised by
        // the skill's score only when its level is 1 or more. The hook reads the range only for a level of 0 or below.
        public class WeSkillHook
        {
            public float SkillHook(Sims3.Gameplay.Actors.Sim toCheck, float maxVal, Sims3.Gameplay.Skills.SkillNames skill)
            {
                float s = SkillOrig(toCheck, maxVal, skill);
                try
                {
                    if (s >= 1f || toCheck == null || toCheck.SkillManager == null || sWeMinSkill == null || sWeMaxSkill == null) return s;
                    int level = toCheck.SkillManager.GetSkillLevel(skill);
                    if (level > 0) return s;
                    DreamNodeInstance ni = (object)this as DreamNodeInstance;
                    if (ni == null) return s;
                    int min = Convert.ToInt32(sWeMinSkill.GetValue(ni)), max = Convert.ToInt32(sWeMaxSkill.GetValue(ni));
                    bool zc = ni.ZeroSkillsExclusionCheck;
                    if (!WishEngineCore.SkillFloorCase(level, min, max, zc)) return s;
                    PatchCounters()[5609]++;
                    return WishEngineCore.SkillFloor(ShortcutOn("wishskillfloorhh"), s, level, min, max, zc);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5543]++; return s; }
            }
            public float SkillOrig(Sims3.Gameplay.Actors.Sim toCheck, float maxVal, Sims3.Gameplay.Skills.SkillNames skill) { return 0f; } // receives DreamNodeInstance.SkillScoreHelper
        }

        // docs/924 §5.4 live check (reflect_call Ts3Fixes.Fixes.WishTraitGateCheck): every loaded node whose trait list is only
        // gates (MinTraitsMatch above 0), scored for the selected Sim through EA's TraitsScore (and the hook): -1 a gate fails,
        // 0 EA's dead score, 1 the switch's. Each call counts in 5559 like a live scoring.
        public static string WishTraitGateCheck()
        {
            Sims3.Gameplay.Actors.Sim sim = Sims3.Gameplay.Actors.Sim.ActiveActor;
            IDictionary trees = sWeTrees != null ? sWeTrees.GetValue(null) as IDictionary : null;
            if (sim == null || trees == null || sWeMinTraits == null) return "wishtraitgate: no selected Sim or no trees";
            int nodes = 0, vis = 0, fail = 0, zero = 0, one = 0;
            System.Text.StringBuilder ex = new System.Text.StringBuilder();
            foreach (object v in trees.Values)
            {
                DreamTree tree = v as DreamTree;
                if (tree == null) continue;
                foreach (DreamNodeInstanceBase nb in tree.Nodes)
                {
                    DreamNodeInstance ni = nb as DreamNodeInstance;
                    if (ni == null || !ni.HasRequiredOrExcludedTraits) continue;
                    int plain, gates;
                    WeTraitCounts(ni, out plain, out gates);
                    if (plain > 0 || gates == 0 || Convert.ToInt32(sWeMinTraits.GetValue(ni)) <= 0) continue;
                    nodes++;
                    if (ni.IsVisible) vis++;
                    float s = ni.TraitsScore(sim);
                    if (s < 0f) fail++; else if (s == 0f) zero++; else one++;
                    if (s >= 0f && ni.IsVisible && ex.Length < 300) ex.Append(ni.Primitive != null ? ni.Primitive.Name : ni.PrimitiveId.ToString()).Append('=').Append(s).Append("; ");
                }
            }
            return "wishtraitgate " + (ShortcutOn("wishtraitgatehh") ? "on" : "off") + ", Sim " + sim.Name + ": gate-only nodes " + nodes
                + " (visible " + vis + "): a gate fails " + fail + ", score 0 " + zero + ", score 1 " + one + "; passed: " + ex;
        }

        // docs/924 §5.12 live check (reflect_call Ts3Fixes.Fixes.WishSkillFloorCheck): every loaded node with a backwards skill
        // range and a skill list, scored for the selected Sim through EA's SkillScore (and the hook). "floor" counts the nodes
        // where the Sim has a listed skill at level 0 or not learned and no listed skill at 1 or more, and the node is the
        // case (weight only, or best end level 0): EA scores them 0 (BROKEN), the switch level 0's score (FIXED). Control:
        // the zero-check ladders whose best end is level 1 or more ("has the skill") score 0 both ways. Each scoring counts
        // in 5609 like a live one.
        public static string WishSkillFloorCheck()
        {
            Sims3.Gameplay.Actors.Sim sim = Sims3.Gameplay.Actors.Sim.ActiveActor;
            IDictionary trees = sWeTrees != null ? sWeTrees.GetValue(null) as IDictionary : null;
            if (sim == null || trees == null || sWeMinSkill == null || sWeMaxSkill == null) return "wishskillfloor: no selected Sim or no trees";
            FieldInfo list = typeof(DreamNodeInstance).GetField("mSkillsList", kInstAll);
            int nodes = 0, floor = 0, zero = 0, scored = 0, ladders = 0, laddersOpen = 0;
            System.Text.StringBuilder ex = new System.Text.StringBuilder();
            foreach (object v in trees.Values)
            {
                DreamTree tree = v as DreamTree;
                if (tree == null) continue;
                foreach (DreamNodeInstanceBase nb in tree.Nodes)
                {
                    DreamNodeInstance ni = nb as DreamNodeInstance;
                    if (ni == null || list == null) continue;
                    IList skills = list.GetValue(ni) as IList;
                    int min = Convert.ToInt32(sWeMinSkill.GetValue(ni)), max = Convert.ToInt32(sWeMaxSkill.GetValue(ni));
                    if (skills == null || skills.Count == 0 || min <= max) continue;
                    nodes++;
                    bool anyLearned = false;
                    foreach (object k in skills) if (sim.SkillManager.GetSkillLevel((Sims3.Gameplay.Skills.SkillNames)k) > 0) anyLearned = true;
                    if (anyLearned) continue;
                    float s = ni.SkillScore(sim, Sims3.Gameplay.Skills.SkillNames.None);
                    if (!WishEngineCore.SkillFloorCase(0, min, max, ni.ZeroSkillsExclusionCheck)) { ladders++; if (s > 0f) laddersOpen++; continue; }
                    floor++;
                    if (s > 0f) scored++; else zero++;
                    if (ni.IsVisible && ex.Length < 300) ex.Append(ni.Primitive != null ? ni.Primitive.Name : ni.PrimitiveId.ToString()).Append(' ').Append(min).Append("..").Append(max).Append('=').Append(s).Append("; ");
                }
            }
            return "wishskillfloor " + (ShortcutOn("wishskillfloorhh") ? "on" : "off") + ", Sim " + sim.Name + ": backwards skill nodes " + nodes
                + ", Sim at level 0 or unlearned in every listed skill, in the case " + floor + ": scored 0 " + zero + ", scored above 0 " + scored
                + "; control: zero-check ladders kept as EA " + ladders + ", opened " + laddersOpen + "; controls ok=" + (laddersOpen == 0)
                + "; verdict: " + (floor == 0 ? "NO CASE" : (laddersOpen > 0 ? "MIXED" : (zero == floor ? "BROKEN" : (scored == floor ? "FIXED" : "MIXED")))) + "; " + ex;
        }

    }
}
