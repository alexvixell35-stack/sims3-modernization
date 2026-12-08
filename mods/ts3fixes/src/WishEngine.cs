using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Wish engine fixes (docs/924), each default off. Rules: WishEngineCore.cs. Counters 5541-5543, 5547-5564.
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
    //                     Not handled: the wish SelectDreamsToDisplay picks and then drops (docs/924 M2 third case). A hook
    //                     on SelectDreamsToDisplay with an object parameter for EA's Dictionary<Event, List<ScoredNode>>
    //                     broke EA's callers (MissingMethodException, 2026-12-07): never patch it that way.
    //   wishlifetimehh    docs/924 §5.4. CalculateAdvertisement's lifetime factor: EA picks the parent's timer by the
    //                     child's repeat flag; this uses the parent's own flag and keeps the factor in 0..1. 5560 counts
    //                     the scorings that differ (switch off too). Household rule: hh.
    //   wishunseencopyhh  docs/924 §5.6. A visible child is no longer thrown away for an unseen copy of itself (visible,
    //                     active, not offered, not promised): the copy is removed and the child scored. 5561 counts the
    //                     blocks (switch off too). Household rule: hh.
    //   wishtraitexcludehh docs/924 §5.7. A trait EA excludes from a wish in at least half of the wish's nodes (and
    //                     requires in none) is applied to the wish's other nodes: CalculateWeight scores -1 for a Sim with
    //                     it. 5562 counts the cases (switch off too). Household rule: hh. Shares the CalculateWeight hook.
    //   wishstalebranchhh docs/924 §5.8-5.9. A wish scores -1 (CalculateWeight) while a gate of its branch is closed. A gate
    //                     is a hidden ancestor whose EA check holds exactly while a state does (a trait, a life stage, no
    //                     job, the season, a relationship, the other Sim's age, an occult: WishEngineCore.StateGate),
    //                     re-tested, with the wish's own subject when the check reads one; or a festival, holiday or First
    //                     Snow Day node, held in its season. EA opens such branches and never
    //                     closes them, so a trait tree keeps offering after the trait is gone and wake-up hubs offer
    //                     snowmen in spring. The hub stays, so the wishes come back with the state. 5564 (state) and 5563
    //                     (season) count the cases (switch off too). Household rule: hh. Replaces wishseasonhh (12-08).
    //   wishpanelfillhh   docs/924 §5.5. EA's full Update purges shown wishes past their DisplayTime but calls
    //                     RefreshDisplayedDreams only when something else changed, so a freed panel slot can stay empty
    //                     while offered wishes wait. With the switch on, the active Sim's panel is refilled after such an
    //                     Update. Household rule: hh. Shares the WlMgr Update hook; read with WishEngineCounters.
    //   wishtraitgatehh   docs/924 §5.4. DreamNodeInstance.TraitsScore counts only plain trait entries as matches, so a wish
    //                     whose list is only "requires X" or "excludes Y" (MinTraitsMatch above 0) scores 0 for every Sim
    //                     who passes it: with TraitsZeroCheck it is never offered, and a TraitsWeight is never earned (58
    //                     visible wishes dead, 19 more at their minimum advertisement). With the switch on, a Sim who
    //                     passes the gates scores 1. Household rule: hh. Counter 5559 (the case, either mode), errors 5543.
    public static partial class Fixes
    {
        static void ApplyWishWeightScale()
        {
            Patch(typeof(ActiveDreamNode), "CalculateWeight", new Type[] { typeof(ActiveNodeBase), typeof(ActiveDreamNode.WeightData).MakeByRefType() },
                typeof(WeWeightHook), "WeightHook", "WeightOrig");
            Patch(typeof(DreamNodeInstance), "TraitsScore", new Type[] { typeof(Sims3.Gameplay.Actors.Sim) },
                typeof(WeTraitsHook), "TraitsHook", "TraitsOrig");  // wishtraitgatehh, docs/924 §5.4
            Patch(typeof(ActiveDreamNode), "CalculateAdvertisement", new Type[] { typeof(ActiveNodeBase), typeof(float).MakeByRefType(),
                typeof(float).MakeByRefType(), typeof(ActiveDreamNode.WeightData).MakeByRefType() },
                typeof(WeAdvHook), "AdvHook", "AdvOrig");  // wishlifetimehh, docs/924 §5.4
            Patch(typeof(DreamsAndPromisesManager), "IsNodeAlreadyActive", new Type[] { typeof(ActiveNodeBase) },
                typeof(WeActiveHook), "ActiveHook", "ActiveOrig");  // wishunseencopyhh, docs/924 §5.6
        }

        // docs/924's counters on one line, for repros (reflect_call Ts3Fixes.Fixes.WishEngineCounters): a repro step log keeps
        // 160 chars of a patches answer, which lost them in wish-census-1207 (12-07). 5544-5546 are WishContent.cs (PR #1013).
        public static string WishEngineCounters()
        {
            int[] c = PatchCounters();
            System.Text.StringBuilder b = new System.Text.StringBuilder("wishengine");
            for (int i = 5541; i <= 5564; i++)
                if (i < 5544 || i > 5546) b.Append(' ').Append(i).Append('=').Append(c != null && c.Length > i ? c[i] : -1);
            b.Append("; new offers (human Sims) by parent: promised ").Append(sWeOrigin[0]).Append(", on the list ").Append(sWeOrigin[1])
                .Append(", unseen leftover ").Append(sWeOrigin[2]).Append(", hidden node ").Append(sWeOrigin[3]).Append(", none in this Update ").Append(sWeOrigin[4]);
            b.Append("; muted wishes removed after a sim-day ").Append(sWeMutedGone).Append(", muted now ").Append(sWeMuted.Count);
            b.Append("; unseen completions by source: muted ").Append(sWeUnseenSrc[0]).Append(", left the panel and kept ").Append(sWeUnseenSrc[1])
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
                                        if (old != null && sWeMuted.ContainsKey(old)) sWdh[25]++;
                                        else if (old != null && old.NodeInstance != null && !sWeLeftAt.ContainsKey(WeLeftKey(m, old))) sWdh[24]++;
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
                + " (copy never offered " + sWdh[24] + ", copy muted " + sWdh[25] + ")";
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
                    if (sWeMuted.ContainsKey(n)) sWeUnseenSrc[0]++;
                    else if (sWeLeftAt.ContainsKey(WeLeftKey(mgr, n))) sWeUnseenSrc[1]++;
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

        // after EA's Update: each wish that left the offered list is sorted by WishEngineCore.LeftPanel.
        // wishretirehh's muted wishes: node -> (manager, sim-hour muted). After kWeMutedHours the node is removed, so the wish
        // can be offered again; an entry of another manager is dropped (not removed) after twice that.
        const float kWeMutedHours = 24f;
        static readonly Dictionary<ActiveDreamNode, KeyValuePair<DreamsAndPromisesManager, float>> sWeMuted = new Dictionary<ActiveDreamNode, KeyValuePair<DreamsAndPromisesManager, float>>();
        static int sWeMutedGone;
        static void WeMutedSweep(DreamsAndPromisesManager mgr, float now, List<ActiveDreamNode> offered, List<ActiveNodeBase> active)
        {
            List<ActiveDreamNode> drop = null;
            foreach (KeyValuePair<ActiveDreamNode, KeyValuePair<DreamsAndPromisesManager, float>> e in sWeMuted)
                if (now - e.Value.Value >= kWeMutedHours && (e.Value.Key == mgr || now - e.Value.Value >= 2f * kWeMutedHours))
                    (drop ?? (drop = new List<ActiveDreamNode>())).Add(e.Key);
            if (drop == null) return;
            foreach (ActiveDreamNode n in drop)
            {
                bool mine = sWeMuted[n].Key == mgr;
                sWeMuted.Remove(n);
                if (mine && active.Contains(n) && !n.IsPromised && !offered.Contains(n)) { mgr.RemoveActiveNode(n); sWeMutedGone++; }
            }
        }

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
                if (sWeMuted.Count > 0) WeMutedSweep(mgr, now, offered, active);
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
                        // muted for a sim-day: the listener goes (no unseen completion) and the node stays, so it still
                        // blocks a re-offer of itself (IsNodeAlreadyActive); removing it at once let a repeating parent
                        // offer it again and again (docs/924 Status 08:35). EA never times it out (SatisfactionTime 0 on
                        // 7,643 of 7,708 visible wishes), so the sweep above removes it after kWeMutedHours.
                        if (sWeMuted.Count >= 4096) mgr.RemoveActiveNode(n);  // shortcut: past the cap, removed at once
                        else { n.RemoveListenerFromTracker(); sWeMuted[n] = new KeyValuePair<DreamsAndPromisesManager, float>(mgr, now); }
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
                        if (ShortcutOn("wishpanelfillhh")) { mgr.RefreshDisplayedDreams(); sWeSlotFilled++; }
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
        static readonly int[] sWeUnseenSrc = new int[4];  // unseen completions (5552): muted, left the panel and kept, never offered; debug-completed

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
                    if (w >= 0f && !n.IsNullNode && WeTraitExcluded(n.Owner, ni) && ShortcutOn("wishtraitexcludehh")) return -1f;
                    if (w >= 0f && !n.IsNullNode && WeClosedGate(n, true) != null && ShortcutOn("wishstalebranchhh")) return -1f;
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
        static readonly FieldInfo sWeTrees = typeof(DreamsAndPromisesManager).GetField("sDreamTrees", BindingFlags.Static | BindingFlags.NonPublic);

        // wishstalebranchhh (docs/924 §5.8-5.9): a node's gates, the ancestors whose state must still hold for it to be offered.
        // A state gate (Season 0): a hidden node with an EA state check (WishEngineCore.StateGate). A subject gate is kept
        // only when every node from the gate down to this one passes its subject on (SubjectType None or InheritsSubject, as
        // EA's ActiveDreamNode constructor does), so the wish's own subject is the gate's. A season gate: a season-start node
        // without a state check (WishEngineCore.SeasonOfPrimitive). One walk per node by EA's own parent lookup, cached.
        sealed class WeGate
        {
            public readonly DreamNodeInstance Node; public readonly int Season; public readonly bool Subject;
            public WeGate(DreamNodeInstance node, int season, bool subject) { Node = node; Season = season; Subject = subject; }
        }
        static readonly Dictionary<DreamNodeInstanceBase, List<WeGate>> sWeGates = new Dictionary<DreamNodeInstanceBase, List<WeGate>>();
        static readonly Dictionary<string, int> sWeStaleNames = new Dictionary<string, int>();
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
                        (l ?? (l = new List<WeGate>())).Add(new WeGate(di, 0, kind == WishEngineCore.GateSubject));
                    else if (kind == WishEngineCore.GateNone && season != 0)
                        (l ?? (l = new List<WeGate>())).Add(new WeGate(di, season, false));
                }
                if (n.IsRootNode) break;
                passes = passes && WePassesSubject(n);
                n = DreamsAndPromisesManager.GetNodeInstance(n.ParentInstanceId, n.OwnerTreeId);
            }
            if (sWeGates.Count < 16384) sWeGates[node] = l;
            return l;
        }
        // The first gate of the node that is closed for its owner (its branch is stale), or null. A state gate is re-tested
        // on a throwaway node, as EA's tree setup tests start nodes (DreamTree.StartupTree.RunTest), given the node's subject
        // for a subject gate; open when it auto-satisfies, when the node has no subject to give, or when EA reports the
        // check unsupported. count: 5564 (state) or 5563 (season), and the gate names.
        static DreamNodeInstance WeClosedGate(ActiveDreamNode n, bool count)
        {
            Sims3.Gameplay.Actors.Sim sim = n.Owner;
            if (sim == null || sim.SimDescription == null || n.NodeInstance == null) return null;
            List<WeGate> l = WeGates(n.NodeInstance);
            if (l == null) return null;
            foreach (WeGate g in l)
            {
                if (g.Season != 0)
                {
                    if (!Sims3.Gameplay.Seasons.SeasonsManager.Enabled
                        || !WishEngineCore.OutOfSeason(g.Season, (int)Sims3.Gameplay.Seasons.SeasonsManager.CurrentSeason)) continue;
                }
                else
                {
                    if (g.Subject && (n.Subject == null || n.Subject.mType == DreamNodePrimitive.InputSubjectType.None)) continue;
                    ActiveDreamNode t = ActiveDreamNode.CreateNodeForPotentialStartTesting(sim, g.Node);
                    if (t == null) continue;
                    if (g.Subject) t.SetSubject(n.Subject);
                    ActiveNodeBase.CheckResult r = t.Test();
                    if (r == ActiveNodeBase.CheckResult.kAutoSatisfy || r == ActiveNodeBase.CheckResult.kNotSupported) continue;
                }
                if (count)
                {
                    PatchCounters()[g.Season != 0 ? 5563 : 5564]++;
                    string k = g.Node.Primitive.Name; int c0;
                    if (sWeStaleNames.Count < 256 || sWeStaleNames.ContainsKey(k)) { sWeStaleNames.TryGetValue(k, out c0); sWeStaleNames[k] = c0 + 1; }
                }
                return g.Node;
            }
            return null;
        }
        // docs/924 §5.9 live check (reflect_call Ts3Fixes.Fixes.WishStaleBranchCheck): the selected Sim's active nodes under a
        // gate and under a closed one, by gate, and the closed-gate scorings so far (5563 + 5564) by gate.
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
            b.Append(" | closed-gate scorings by gate:");
            foreach (KeyValuePair<string, int> e in sWeStaleNames) b.Append(' ').Append(e.Key).Append(" x").Append(e.Value).Append(';');
            return b.ToString();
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
        // Does the Sim have a trait the wish's other nodes exclude and this node leaves open? Counts 5562 (switch off too).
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
                PatchCounters()[5562]++;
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

        // wishlifetimehh: EA's advertisement, then the lifetime factor by the parent's own repeat flag (0..1). 5560 counts the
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
                    PatchCounters()[5560]++;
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
        // 5561 counts such blocks, with the switch off too.
        public class WeActiveHook
        {
            public bool ActiveHook(ActiveNodeBase node)
            {
                bool r = ActiveOrig(node);
                if (!r) return r;
                try
                {
                    DreamsAndPromisesManager mgr = (object)this as DreamsAndPromisesManager;
                    ActiveDreamNode nd = node as ActiveDreamNode;
                    if (mgr == null || nd == null || !nd.IsVisible || sWeActive == null || sWeOffered == null) return r;
                    IList active = sWeActive.GetValue(mgr) as IList, offered = sWeOffered.GetValue(mgr) as IList;
                    ActiveDreamNode old = WdhMatch(node, active) as ActiveDreamNode;
                    if (old == null || !old.IsVisible || old.IsPromised || offered == null || offered.Contains(old)) return r;
                    PatchCounters()[5561]++;
                    if (!ShortcutOn("wishunseencopyhh")) return r;
                    mgr.RemoveActiveNode(old);
                    sWeMuted.Remove(old);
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

    }
}
