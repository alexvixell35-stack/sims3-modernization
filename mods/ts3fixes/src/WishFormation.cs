using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Wish formation (docs/2906): seven improvements to how wishes are picked and shown, each behind its own switch.
    // [verified, decompiled DreamsAndPromisesManager / ActiveDreamNode / DreamsAndPromisesModel / Sim, patch 1.67]
    //
    // 1. wishpossiblenow (ON, EA-plausible): EA runs a wish's check (ActiveDreamNode.Test -> RunCheckFunction, which tests the
    //    subject: none, the owner, not contactable, dead, wrong species, object gone, and the node's own check function) when
    //    the wish is scored, and again only at the 2-hour RetestVisibleNodes in the home world. A wish waits in mDreamNodes
    //    until a panel slot frees (oldest first), so it can be shown hours after its check. Before RefreshDisplayedDreams /
    //    Refresh show a waiting wish, EA's Test runs again and EA's own RetestNode answer is applied: kThrowAway /
    //    kNotSupported -> RemoveActiveNode, kBecomeActiveButNonVisible -> CancelDream, else shown as EA shows it.
    // 2. wishrecentmemory (ON, beyond EA): per Sim, the last kWfMemMax shown wishes (primitive + subject + number) are kept in
    //    memory for one sim-day; at SelectDreamsToDisplay a candidate with the same key has its weight halved (shown) or
    //    quartered (dismissed with a right click, DreamsAndPromisesModel.DreamRemoved). In memory only, no save data.
    // 3. wishdedupmeaning (ON, EA-plausible): EA's duplicate test (NodeIsAlreadyDisplayed) runs only when a wish is picked; a
    //    wish equivalent to one promised or shown later still waits and is shown next to it (docs/924 §5.5), and a Sim subject
    //    compares by subject kind too (EA's constructor turns a Sim subject into an OutOfWorldSim one down a chain, docs/924
    //    §5.9). Before a waiting wish is shown it is dropped from the panel list (CancelDream, the node keeps listening as EA's
    //    own exact-match replace leaves it) when it matches a promised or shown wish, or one placed before it in this pass, by
    //    EA's IsNodeEquivalent or by the same primitive + number + the same Sim. EA's parent exception is kept.
    // 4. wishretestaway (ON, EA-plausible): RetestVisibleNodes runs only when the current world is the owner's home world, so
    //    in a travel world offered wishes are never retested. There the offered, unpromised wishes go through EA's own
    //    RetestNode after EA's body. Promised wishes are left alone (a promised wish about a home Sim must survive the trip).
    // 5. wishrelevance (ON, beyond EA): EA's LinkedWishes table (DreamsAndPromisesManager.IsHelperDream) names the wishes that
    //    help a lifetime wish; EA uses it only for the fulfilment bonus. At SelectDreamsToDisplay a candidate that helps the
    //    owner's open lifetime wish gets kWfRelevanceBoost (1.5) times its weight. No EA tunable read or changed.
    // 6. wishltwpicker (OFF, beyond EA, modal): SetupForNewSim gives a young adult or older Sim without a lifetime wish a
    //    random one in silence. When that happens to one Sim of the active household alone (a move-in, not a household switch
    //    or a new household: two or more in one batch are skipped), EA's HudModel.ShowLifetimeWishDialog (cancel allowed: the
    //    random wish stays) is offered once, from a one-shot task, only when UIUtils.IsOkayToStartModalDialog says so and no
    //    modal is up (retried for a few sim-hours, then dropped).
    // 7. wishkeepswitchhh (OFF, beyond EA, household-visible): Sim.NullSelectableSimManagers drops a Sim's wish manager when it
    //    stops being selectable (household switch); the next SetupSelectableSimManagers in the home world builds a new one.
    //    With the switch on, a Sim with promised wishes is exported first with EA's DnPExportData(SimDescription), kept in
    //    memory only (never on the SimDescription, so nothing is saved), and when it becomes selectable again in the same world
    //    and session EA's own travel restore (DreamsAndPromisesManager.CreateFromExportData) builds the manager from it.
    //    Overlap: NRaas DreamCatcher keeps wishes across switches too; nothing of it was read or copied.
    //
    // Counters (docs/2906): 30530-30533 possiblenow, 30535-30539 recentmemory, 30540-30542 dedupmeaning, 30545-30548
    // retestaway, 30550-30552 relevance, 30555-30558 ltwpicker, 30560-30563 keepswitchhh. Checks: WishFormationChecks.cs.
    public static partial class Fixes
    {
        const int kWfPossFixed = 30530, kWfPossWould = 30531, kWfPossErr = 30532, kWfPossTested = 30533;
        const int kWfMemFixed = 30535, kWfMemWould = 30536, kWfMemErr = 30537, kWfMemShown = 30538, kWfMemDismissed = 30539;
        const int kWfDedupFixed = 30540, kWfDedupWould = 30541, kWfDedupErr = 30542;
        const int kWfAwayFixed = 30545, kWfAwayWould = 30546, kWfAwayErr = 30547, kWfAwayDropped = 30548;
        const int kWfRelFixed = 30550, kWfRelWould = 30551, kWfRelErr = 30552;
        const int kWfLtwFixed = 30555, kWfLtwWould = 30556, kWfLtwErr = 30557, kWfLtwSkipped = 30558;
        const int kWfKeepFixed = 30560, kWfKeepWould = 30561, kWfKeepErr = 30562, kWfKeepStored = 30563;

        const int kWfMemMax = 12;                 // shown wishes remembered per Sim
        const int kWfMemSims = 200;               // Sims remembered at most (oldest Sim dropped)
        const float kWfMemMinutes = 24f * 60f;    // one sim-day
        const float kWfMemShownFactor = 0.5f, kWfMemDismissedFactor = 0.25f;
        const float kWfRelevanceBoost = 1.5f;
        const int kWfKeepMax = 64;                // exported managers kept at most
        const int kWfLtwTries = 12;               // picker retries, 30 sim-minutes apart

        static readonly FieldInfo sWfDreamNodes = typeof(DreamsAndPromisesManager).GetField("mDreamNodes", kInstAll);
        static readonly FieldInfo sWfDisplayed = typeof(DreamsAndPromisesManager).GetField("mDisplayedDreamNodes", kInstAll);
        static readonly FieldInfo sWfPromise = typeof(DreamsAndPromisesManager).GetField("mPromiseNodes", kInstAll);
        static readonly FieldInfo sWfRetestFlag = typeof(DreamsAndPromisesManager).GetField("mSouldRetestVisibleNodes", kInstAll);
        static readonly FieldInfo sWfMgrActor = typeof(DreamsAndPromisesManager).GetField("mActor", kInstAll);
        static readonly MethodInfo sWfRetestNode = typeof(DreamsAndPromisesManager).GetMethod("RetestNode", kInstAll, null,
            new Type[] { typeof(ActiveDreamNode), typeof(int), typeof(List<ActiveNodeBase>), typeof(List<ActiveNodeBase>) }, null);
        static readonly FieldInfo sWfUiModal = typeof(UIManager).GetField("mIsModal", kStaticAll);

        // the test manager of the forced repros (WishFormationChecks.cs): treated as the active manager by the display pass
        internal static DreamsAndPromisesManager sWfTestMgr;
        internal static bool sWfForceAway;  // forced repro of wishretestaway: "the retest flag is set, and this is a travel world"

        static void ApplyWishFormation()
        {
            bool poss = ShortcutOn("wishpossiblenow"), dedup = ShortcutOn("wishdedupmeaning"), mem = ShortcutOn("wishrecentmemory"),
                rel = ShortcutOn("wishrelevance"), away = ShortcutOn("wishretestaway"), ltw = ShortcutOn("wishltwpicker"), keep = ShortcutOn("wishkeepswitchhh");
            World.OnWorldQuitEventHandler += delegate { WfLtwWorldQuit(); };
            if (!(poss || dedup || mem || rel || away || ltw || keep)) return;
            if (sWfDreamNodes == null || sWfDisplayed == null || sWfPromise == null || sWfRetestFlag == null || sWfMgrActor == null || sWfRetestNode == null)
            { AppliedLog().Add("wishformation: DreamsAndPromisesManager members not found, not patched"); return; }
            Type m = typeof(DreamsAndPromisesManager);
            if (poss || dedup || mem)
            {
                Patch(m, "RefreshDisplayedDreams", Type.EmptyTypes, typeof(WfMgrHook), "RefreshHook", "RefreshOrig");
                Patch(m, "Refresh", Type.EmptyTypes, typeof(WfMgrHook), "FullRefreshHook", "FullRefreshOrig");
            }
            if (mem || rel)
                Patch(m, "SelectDreamsToDisplay", new Type[] { typeof(Dictionary<Event, List<DreamsAndPromisesManager.ScoredNode>>) }, typeof(WfMgrHook), "SelectHook", "SelectOrig");
            if (mem)
                Patch(typeof(DreamsAndPromisesModel), "DreamRemoved", new Type[] { typeof(IDreamAndPromise) }, typeof(WfModelHook), "RemovedHook", "RemovedOrig");
            if (away)
                Patch(m, "RetestVisibleNodes", new Type[] { typeof(List<ActiveNodeBase>), typeof(List<ActiveNodeBase>) }, typeof(WfMgrHook), "RetestHook", "RetestOrig");
            if (ltw)
                Patch(m, "SetupForNewSim", Type.EmptyTypes, typeof(WfMgrHook), "NewSimHook", "NewSimOrig");
            if (keep)
            {
                Patch(m, "CreateAndIntitForSim", new Type[] { typeof(Sim) }, typeof(WfInitHook), "InitHook", "InitOrig");
                Patch(typeof(Sim), "NullSelectableSimManagers", Type.EmptyTypes, typeof(WfSimHook), "NullHook", "NullOrig");
                Patch(typeof(Sim), "SetupSelectableSimManagers", Type.EmptyTypes, typeof(WfSimHook), "SetupHook", "SetupOrig");
            }
        }

        // ---- shared ---------------------------------------------------------------------------------------------------------
        static List<ActiveDreamNode> WfList(FieldInfo f, DreamsAndPromisesManager m) { return m == null ? null : f.GetValue(m) as List<ActiveDreamNode>; }
        static ActiveDreamNode[] WfPromised(DreamsAndPromisesManager m) { return m == null ? null : sWfPromise.GetValue(m) as ActiveDreamNode[]; }
        static Sim WfActor(DreamsAndPromisesManager m) { return m == null ? null : sWfMgrActor.GetValue(m) as Sim; }

        // A subject's meaning: the Sim (any Sim kind), the object, or EA's own value fields. Null: no usable subject.
        internal static string WfSubjectKey(ActiveNodeBase.NodeSubject s)
        {
            if (s == null) return null;
            switch (s.mType)
            {
                case DreamNodePrimitive.InputSubjectType.None: return "-";
                case DreamNodePrimitive.InputSubjectType.Sim:
                case DreamNodePrimitive.InputSubjectType.Pet:
                case DreamNodePrimitive.InputSubjectType.SimOrPet:
                case DreamNodePrimitive.InputSubjectType.OutOfWorldSim:
                    return s.mSimDescriptionId == 0 ? null : "s" + s.mSimDescriptionId;
                case DreamNodePrimitive.InputSubjectType.Object:
                    return s.mObjectId == ObjectGuid.InvalidObjectGuid ? null : "o" + s.mObjectId.Value;
                default:
                    return ((int)s.mType) + ":" + s.KeyValue + ":" + s.EnumValue;
            }
        }

        // primitive + subject + number: the wish as the player reads it
        internal static string WfWishKey(ActiveDreamNode n)
        {
            if (n == null || n.NodeInstance == null) return null;
            string sk = n.NodeInstance.SubjectType == DreamNodePrimitive.InputSubjectType.None ? "-" : WfSubjectKey(n.Subject);
            return sk == null ? null : n.NodeInstance.PrimitiveId + "|" + sk + "|" + n.NodeInstance.InputNumber;
        }

        // wishdedupmeaning: a and b mean the same wish. EA's IsNodeEquivalent (exact or listed equivalents), or the same wish key;
        // EA's exception (a is a follow-up of b in the same tree) kept.
        internal static bool WfSameMeaning(ActiveDreamNode a, ActiveDreamNode b)
        {
            if (a == null || b == null || a == b || a.NodeInstance == null || b.NodeInstance == null) return false;
            if (a.NodeInstance.ParentInstanceId == b.NodeInstance.NodeId && a.NodeInstance.OwnerTreeId == b.NodeInstance.OwnerTreeId) return false;
            if (a.IsNodeEquivalent(b) != ActiveDreamNode.EquivalentType.kNotEquivalent) return true;
            string ka = WfWishKey(a);
            return ka != null && ka == WfWishKey(b);
        }

        internal static bool WfIsDisplayTarget(DreamsAndPromisesManager m)
        {
            return m != null && (m == sWfTestMgr || m == DreamsAndPromisesManager.ActiveDreamsAndPromisesManager);
        }

        // ---- 1 + 3: the pass before a waiting wish is shown --------------------------------------------------------------
        // Runs before EA's RefreshDisplayedDreams / Refresh. Returns the nodes shown before (for the memory of 2).
        static List<ActiveDreamNode> WfBeforeShow(DreamsAndPromisesManager m)
        {
            List<ActiveDreamNode> shownBefore = null;
            if (!WfIsDisplayTarget(m)) return null;
            int[] c = PatchCounters();
            List<ActiveDreamNode> waiting = WfList(sWfDreamNodes, m), shown = WfList(sWfDisplayed, m);
            if (waiting == null || shown == null) return null;
            shownBefore = new List<ActiveDreamNode>(shown);
            if (waiting.Count == 0) return shownBefore;
            bool possOn = ShortcutOn("wishpossiblenow"), dedupOn = ShortcutOn("wishdedupmeaning");
            List<ActiveDreamNode> todo = new List<ActiveDreamNode>(waiting);
            todo.Sort(DreamsAndPromisesManager.SortDisplayedDreams);  // EA's display order: the first ones are shown
            List<ActiveDreamNode> placed = new List<ActiveDreamNode>(shown);
            ActiveDreamNode[] promised = WfPromised(m);
            if (promised != null) foreach (ActiveDreamNode p in promised) if (p != null) placed.Add(p);
            foreach (ActiveDreamNode n in todo)
            {
                if (n == null || shown.Contains(n) || n.NodeInstance == null) continue;
                try
                {
                    ActiveNodeBase.CheckResult r = n.Test();
                    c[kWfPossTested]++;
                    bool gone = r == ActiveNodeBase.CheckResult.kThrowAway || r == ActiveNodeBase.CheckResult.kNotSupported;
                    if (gone || r == ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible)
                    {
                        if (!possOn) c[kWfPossWould]++;
                        else
                        {
                            if (gone) m.RemoveActiveNode(n); else m.CancelDream(n);  // EA's RetestNode answers
                            c[kWfPossFixed]++;
                            continue;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kWfPossErr]++; }
                try
                {
                    bool dup = false;
                    foreach (ActiveDreamNode p in placed) if (WfSameMeaning(n, p)) { dup = true; break; }
                    if (dup)
                    {
                        if (!dedupOn) c[kWfDedupWould]++;
                        else { m.CancelDream(n); c[kWfDedupFixed]++; continue; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kWfDedupErr]++; }
                placed.Add(n);
            }
            return shownBefore;
        }

        static void WfAfterShow(DreamsAndPromisesManager m, List<ActiveDreamNode> shownBefore)
        {
            if (shownBefore == null) return;
            List<ActiveDreamNode> shown = WfList(sWfDisplayed, m);
            Sim a = WfActor(m);
            if (shown == null || a == null || a.SimDescription == null) return;
            try
            {
                foreach (ActiveDreamNode n in shown)
                    if (n != null && !shownBefore.Contains(n) && WfMemNote(a.SimDescription.SimDescriptionId, WfWishKey(n), false)) PatchCounters()[kWfMemShown]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWfMemErr]++; }
        }

        // ---- 2: recent-offer memory ---------------------------------------------------------------------------------------
        class WfMemEntry { public string Key; public float At; public bool Dismissed; }
        static readonly Dictionary<ulong, List<WfMemEntry>> sWfMem = new Dictionary<ulong, List<WfMemEntry>>();
        static readonly List<ulong> sWfMemOrder = new List<ulong>();
        static string sWfMemWorld;

        static float WfNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }

        static void WfMemWorldCheck()
        {
            string w = GameUtils.GetCurrentWorld().ToString();
            if (sWfMemWorld == w) return;
            sWfMemWorld = w; sWfMem.Clear(); sWfMemOrder.Clear();  // a new world (or a load) starts with an empty memory
        }

        // Notes a shown or dismissed wish. Returns true when written.
        internal static bool WfMemNote(ulong sim, string key, bool dismissed)
        {
            if (sim == 0 || key == null) return false;
            WfMemWorldCheck();
            List<WfMemEntry> list;
            if (!sWfMem.TryGetValue(sim, out list))
            {
                if (sWfMemOrder.Count >= kWfMemSims) { sWfMem.Remove(sWfMemOrder[0]); sWfMemOrder.RemoveAt(0); }
                list = new List<WfMemEntry>();
                sWfMem[sim] = list;
                sWfMemOrder.Add(sim);
            }
            float now = WfNow();
            for (int i = 0; i < list.Count; i++)
                if (list[i].Key == key) { list[i].At = now; list[i].Dismissed = list[i].Dismissed || dismissed; return true; }
            if (list.Count >= kWfMemMax) list.RemoveAt(0);
            WfMemEntry e = new WfMemEntry(); e.Key = key; e.At = now; e.Dismissed = dismissed;
            list.Add(e);
            return true;
        }

        internal static void WfMemForget(ulong sim, string key)
        {
            List<WfMemEntry> list;
            if (key == null || !sWfMem.TryGetValue(sim, out list)) return;
            list.RemoveAll(delegate (WfMemEntry e) { return e.Key == key; });
        }

        // Pure: the weight factor for an entry seen `age` sim-minutes ago (1 = no memory).
        internal static float WfMemFactorFor(bool found, float age, bool dismissed)
        {
            if (!found || age < 0f || age > kWfMemMinutes) return 1f;
            return dismissed ? kWfMemDismissedFactor : kWfMemShownFactor;
        }

        static float WfMemFactor(ulong sim, string key)
        {
            List<WfMemEntry> list;
            if (key == null || !sWfMem.TryGetValue(sim, out list)) return 1f;
            float now = WfNow();
            foreach (WfMemEntry e in list) if (e.Key == key) return WfMemFactorFor(true, now - e.At, e.Dismissed);
            return 1f;
        }

        // ---- 2 + 5: weights before EA's pick --------------------------------------------------------------------------------
        static void WfBeforePick(DreamsAndPromisesManager m, Dictionary<Event, List<DreamsAndPromisesManager.ScoredNode>> nodes)
        {
            if (m == null || nodes == null) return;
            Sim a = WfActor(m);
            SimDescription d = a == null ? null : a.SimDescription;
            if (d == null) return;
            int[] c = PatchCounters();
            bool memOn = ShortcutOn("wishrecentmemory"), relOn = ShortcutOn("wishrelevance");
            bool ltwOpen = d.LifetimeWish != 0 && !d.HasCompletedLifetimeWish;
            WfMemWorldCheck();
            foreach (List<DreamsAndPromisesManager.ScoredNode> list in nodes.Values)
            {
                if (list == null) continue;
                foreach (DreamsAndPromisesManager.ScoredNode sn in list)
                {
                    ActiveDreamNode n = sn == null ? null : sn.Node as ActiveDreamNode;
                    if (n == null || n.IsNullNode || n.NodeInstance == null || sn.Weight <= 0f) continue;
                    float w = sn.Weight;
                    try
                    {
                        float f = WfMemFactor(d.SimDescriptionId, WfWishKey(n));
                        if (f < 1f) { if (memOn) { w *= f; c[kWfMemFixed]++; } else c[kWfMemWould]++; }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kWfMemErr]++; }
                    try
                    {
                        if (ltwOpen && DreamsAndPromisesManager.IsHelperDream(n, d.LifetimeWish))
                        { if (relOn) { w *= kWfRelevanceBoost; c[kWfRelFixed]++; } else c[kWfRelWould]++; }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kWfRelErr]++; }
                    if (w != sn.Weight) sn.SetTotalWeight(w);
                }
            }
        }

        static void WfDismissed(IDreamAndPromise dream)
        {
            ActiveDreamNode n = dream as ActiveDreamNode;
            DreamsAndPromisesManager m = DreamsAndPromisesManager.ActiveDreamsAndPromisesManager;
            Sim a = WfActor(m);
            if (n == null || a == null || a.SimDescription == null) return;
            try { if (WfMemNote(a.SimDescription.SimDescriptionId, WfWishKey(n), true)) PatchCounters()[kWfMemDismissed]++; }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWfMemErr]++; }
        }

        // ---- 4: retest in travel worlds -------------------------------------------------------------------------------------
        delegate void WfRetestNodeFn(ActiveDreamNode node, int i, List<ActiveNodeBase> timeoutList, List<ActiveNodeBase> completedList);

        static bool WfAway(DreamsAndPromisesManager m)
        {
            if (sWfForceAway) return true;
            Sim a = WfActor(m);
            return a != null && a.SimDescription != null && GameUtils.GetCurrentWorld() != a.SimDescription.HomeWorld;
        }

        static void WfRetestAway(DreamsAndPromisesManager m, bool flagWas, List<ActiveNodeBase> timeoutList, List<ActiveNodeBase> completedList)
        {
            if (!flagWas || timeoutList == null || completedList == null || !WfAway(m)) return;
            int[] c = PatchCounters();
            try
            {
                List<ActiveDreamNode> waiting = WfList(sWfDreamNodes, m);
                if (waiting == null || waiting.Count == 0) return;
                bool on = ShortcutOn("wishretestaway");
                // EA's RetestNode, with wishnodelife's hook when that fix is in too. Bound, not Invoke: Invoke on a hooked method
                // throws TargetException (12-22 load, errors 1).
                WfRetestNodeFn retest = (WfRetestNodeFn)Bind(typeof(WfRetestNodeFn), m, sWfRetestNode);
                foreach (ActiveDreamNode n in new List<ActiveDreamNode>(waiting))
                {
                    if (n == null || n.IsPromised) continue;  // promised wishes keep EA's travel behaviour
                    if (!on) { c[kWfAwayWould]++; continue; }
                    int before = timeoutList.Count + completedList.Count;
                    bool wasWaiting = waiting.Contains(n);
                    retest(n, -1, timeoutList, completedList);
                    c[kWfAwayFixed]++;
                    if (timeoutList.Count + completedList.Count != before || (wasWaiting && !waiting.Contains(n))) c[kWfAwayDropped]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWfAwayErr]++; }
        }

        // ---- 6: lifetime wish picker -----------------------------------------------------------------------------------------
        class WfLtwAsk { public ulong Sim; public ulong Household; public uint Wish; public int Tries; }
        static readonly List<WfLtwAsk> sWfLtwBatch = new List<WfLtwAsk>();
        static readonly List<WfLtwAsk> sWfLtwQueue = new List<WfLtwAsk>();
        static readonly Dictionary<ulong, bool> sWfLtwAsked = new Dictionary<ulong, bool>();
        static AlarmHandle sWfLtwAlarm = AlarmHandle.kInvalidHandle;

        // Pure: ask for the picker? (before = no LTW and young adult or older; after = a wish set by EA's random pick)
        internal static bool WfLtwWants(bool before, bool after, bool inActiveHousehold, bool bot) { return before && after && inActiveHousehold && !bot; }
        // Pure: a batch of new random wishes in one household is a household switch or a new household, not a move-in.
        internal static bool WfLtwBatchOk(int sameHouseholdInBatch) { return sameHouseholdInBatch == 1; }

        static void WfLtwAfterSetup(Sim a, bool hadNone)
        {
            SimDescription d = a == null ? null : a.SimDescription;
            if (d == null) return;
            int[] c = PatchCounters();
            try
            {
                Household hh = Household.ActiveHousehold;
                bool inActive = hh != null && d.Household == hh;
                if (!WfLtwWants(hadNone, d.HasLifetimeWish, inActive, a.IsEP11Bot)) return;
                if (!ShortcutOn("wishltwpicker")) { c[kWfLtwWould]++; return; }
                if (sWfLtwAsked.ContainsKey(d.SimDescriptionId)) return;
                WfLtwAsk ask = new WfLtwAsk(); ask.Sim = d.SimDescriptionId; ask.Household = hh.HouseholdId; ask.Wish = d.LifetimeWish;
                sWfLtwBatch.Add(ask);
                WfLtwArm(1f);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWfLtwErr]++; }
        }

        // An earlier save has the same Sims, not asked yet. An alarm number left set would also keep the pass from ever starting again.
        static void WfLtwWorldQuit()
        {
            if (sWfLtwAlarm != AlarmHandle.kInvalidHandle && AlarmManager.Global != null) AlarmManager.Global.RemoveAlarm(sWfLtwAlarm);
            sWfLtwAlarm = AlarmHandle.kInvalidHandle;
            sWfLtwAsked.Clear(); sWfLtwBatch.Clear(); sWfLtwQueue.Clear();
        }

        static void WfLtwArm(float minutes)
        {
            if (sWfLtwAlarm != AlarmHandle.kInvalidHandle || AlarmManager.Global == null) return;
            sWfLtwAlarm = AlarmManager.Global.AddAlarm(minutes, TimeUnit.Minutes, delegate { sWfLtwAlarm = AlarmHandle.kInvalidHandle; WfLtwPass(); },
                "Ts3Fixes.wishltwpicker", AlarmType.NeverPersisted, null);
        }

        static void WfLtwPass()
        {
            int[] c = PatchCounters();
            try
            {
                // a closed batch: Sims of one household that got a random wish together were a switch or a new household
                foreach (WfLtwAsk a in sWfLtwBatch)
                {
                    int same = 0;
                    foreach (WfLtwAsk b in sWfLtwBatch) if (b.Household == a.Household) same++;
                    if (WfLtwBatchOk(same)) sWfLtwQueue.Add(a);
                    else c[kWfLtwSkipped]++;
                    sWfLtwAsked[a.Sim] = true;
                }
                sWfLtwBatch.Clear();
                if (sWfLtwQueue.Count == 0) return;
                WfLtwAsk ask = sWfLtwQueue[0];
                SimDescription d = SimDescription.Find(ask.Sim);
                Sim s = d == null ? null : d.CreatedSim;
                bool valid = s != null && !s.HasBeenDestroyed && s.IsSelectable && Household.ActiveHousehold != null && d.Household == Household.ActiveHousehold
                    && d.LifetimeWish == ask.Wish && !d.HasCompletedLifetimeWish && s.DreamsAndPromisesManager != null;
                if (!valid) { sWfLtwQueue.RemoveAt(0); c[kWfLtwSkipped]++; }
                else if (GameStates.IsLiveState && UIUtils.IsOkayToStartModalDialog(true) && !(sWfUiModal != null && (bool)sWfUiModal.GetValue(null)))
                {
                    sWfLtwQueue.RemoveAt(0);
                    c[kWfLtwFixed]++;
                    Simulator.AddObject(new Sims3.UI.OneShotFunctionWithParams(WfLtwShow, s));  // EA's own pattern (HudModel reward LTW)
                }
                else if (++ask.Tries >= kWfLtwTries) { sWfLtwQueue.RemoveAt(0); c[kWfLtwSkipped]++; }
                if (sWfLtwQueue.Count > 0) WfLtwArm(30f);  // one dialog at a time, never stacked
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWfLtwErr]++; sWfLtwQueue.Clear(); sWfLtwBatch.Clear(); }
        }

        static void WfLtwShow(object o)
        {
            Sim s = o as Sim;
            try { if (s != null && !s.HasBeenDestroyed) HudModel.ShowLifetimeWishDialog(0, s, true); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWfLtwErr]++; }
        }

        // ---- 7: wishes kept across a household switch ------------------------------------------------------------------------
        static readonly Dictionary<ulong, DnPExportData> sWfKeep = new Dictionary<ulong, DnPExportData>();
        static readonly List<ulong> sWfKeepOrder = new List<ulong>();
        static string sWfKeepWorld;
        static Sim sWfSetupSim;  // the Sim inside Sim.SetupSelectableSimManagers (sim thread only)

        // Pure: export this Sim's wishes when it stops being selectable?
        internal static bool WfKeepWants(bool alive, bool childOrAbove, bool hasManager, bool homeWorld, bool travel, bool eaExportPending, int promised)
        {
            return alive && childOrAbove && hasManager && homeWorld && !travel && !eaExportPending && promised > 0;
        }

        static int WfPromisedCount(DreamsAndPromisesManager m)
        {
            ActiveDreamNode[] p = WfPromised(m);
            int n = 0;
            if (p != null) for (int i = 1; i < p.Length; i++) if (p[i] != null) n++;  // slot 0 is the lifetime wish
            return n;
        }

        static void WfKeepWorldCheck()
        {
            string w = GameUtils.GetCurrentWorld().ToString();
            if (sWfKeepWorld == w) return;
            sWfKeepWorld = w; sWfKeep.Clear(); sWfKeepOrder.Clear();
        }

        static void WfKeepBeforeNull(Sim s)
        {
            int[] c = PatchCounters();
            try
            {
                SimDescription d = s == null ? null : s.SimDescription;
                DreamsAndPromisesManager m = s == null ? null : s.DreamsAndPromisesManager;
                if (d == null || m == null) return;
                WfKeepWorldCheck();
                bool want = WfKeepWants(!s.HasBeenDestroyed && !d.IsDead, d.ChildOrAbove, true, GameUtils.GetCurrentWorld() == d.HomeWorld,
                    GameUtils.IsAnyTravelBasedWorld(), d.DnPExportData != null, WfPromisedCount(m));
                if (!want) return;
                if (!ShortcutOn("wishkeepswitchhh")) { c[kWfKeepWould]++; return; }
                DnPExportData data = new DnPExportData(d);  // EA's export of the live manager
                if (!sWfKeep.ContainsKey(d.SimDescriptionId))
                {
                    if (sWfKeepOrder.Count >= kWfKeepMax) { sWfKeep.Remove(sWfKeepOrder[0]); sWfKeepOrder.RemoveAt(0); }
                    sWfKeepOrder.Add(d.SimDescriptionId);
                }
                sWfKeep[d.SimDescriptionId] = data;
                c[kWfKeepStored]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWfKeepErr]++; }
        }

        // true: the manager was built from the kept export (EA's CreateFromExportData); false: EA's CreateAndIntitForSim runs
        static bool WfKeepRestore(Sim actor)
        {
            if (actor == null || sWfSetupSim != actor || actor.SimDescription == null) return false;
            int[] c = PatchCounters();
            try
            {
                WfKeepWorldCheck();
                ulong id = actor.SimDescription.SimDescriptionId;
                DnPExportData data;
                if (!sWfKeep.TryGetValue(id, out data)) return false;
                if (!ShortcutOn("wishkeepswitchhh")) return false;  // runtime off: EA's fresh manager, the export stays unused
                sWfKeep.Remove(id); sWfKeepOrder.Remove(id);
                if (data == null || GameUtils.GetCurrentWorld() != actor.SimDescription.HomeWorld) return false;
                DreamsAndPromisesManager.CreateFromExportData(actor, data);
                if (actor.DreamsAndPromisesManager == null) return false;
                c[kWfKeepFixed]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception)
            {
                c[kWfKeepErr]++;
                try { actor.NullDnPManager(); } catch (Exception) { }  // a half-built manager drops its listeners; EA's fresh one follows
                return false;
            }
        }

        internal static bool WfKeepHas(ulong id) { return sWfKeep.ContainsKey(id); }
        internal static void WfKeepDrop(ulong id) { sWfKeep.Remove(id); sWfKeepOrder.Remove(id); }

        // ---- hooks -----------------------------------------------------------------------------------------------------------
        public class WfMgrHook
        {
            public void RefreshHook()
            {
                DreamsAndPromisesManager m = (DreamsAndPromisesManager)(object)this;
                List<ActiveDreamNode> before = null;
                try { before = WfBeforeShow(m); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWfPossErr]++; }
                RefreshOrig();
                WfAfterShow(m, before);
            }
            public void RefreshOrig() { } // receives DreamsAndPromisesManager.RefreshDisplayedDreams

            public void FullRefreshHook()
            {
                DreamsAndPromisesManager m = (DreamsAndPromisesManager)(object)this;
                List<ActiveDreamNode> before = null;
                try { before = WfBeforeShow(m); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWfPossErr]++; }
                FullRefreshOrig();
                WfAfterShow(m, before);
            }
            public void FullRefreshOrig() { } // receives DreamsAndPromisesManager.Refresh

            public bool SelectHook(Dictionary<Event, List<DreamsAndPromisesManager.ScoredNode>> completedNodes)
            {
                try { WfBeforePick((DreamsAndPromisesManager)(object)this, completedNodes); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWfMemErr]++; }
                return SelectOrig(completedNodes);
            }
            public bool SelectOrig(Dictionary<Event, List<DreamsAndPromisesManager.ScoredNode>> completedNodes) { return false; } // receives DreamsAndPromisesManager.SelectDreamsToDisplay

            public void RetestHook(List<ActiveNodeBase> timeoutList, List<ActiveNodeBase> completedList)
            {
                DreamsAndPromisesManager m = (DreamsAndPromisesManager)(object)this;
                bool flag = false;
                try { flag = (bool)sWfRetestFlag.GetValue(m); } catch (Exception) { PatchCounters()[kWfAwayErr]++; }
                if (sWfForceAway && m == sWfTestMgr) { flag = true; try { sWfRetestFlag.SetValue(m, false); } catch (Exception) { } }  // forced repro: EA's body skips as in a travel world
                RetestOrig(timeoutList, completedList);  // clears the flag
                WfRetestAway(m, flag, timeoutList, completedList);
            }
            public void RetestOrig(List<ActiveNodeBase> timeoutList, List<ActiveNodeBase> completedList) { } // receives DreamsAndPromisesManager.RetestVisibleNodes

            public void NewSimHook()
            {
                Sim a = WfActor((DreamsAndPromisesManager)(object)this);
                SimDescription d = a == null ? null : a.SimDescription;
                bool hadNone = d != null && d.YoungAdultOrAbove && !d.HasLifetimeWish;
                NewSimOrig();
                if (hadNone) WfLtwAfterSetup(a, true);
            }
            public void NewSimOrig() { } // receives DreamsAndPromisesManager.SetupForNewSim
        }

        public class WfModelHook
        {
            public void RemovedHook(IDreamAndPromise dream)
            {
                WfDismissed(dream);  // noted only; EA's removal runs unchanged
                RemovedOrig(dream);
            }
            public void RemovedOrig(IDreamAndPromise dream) { } // receives DreamsAndPromisesModel.DreamRemoved
        }

        public static class WfInitHook
        {
            public static void InitHook(Sim actor)
            {
                if (WfKeepRestore(actor)) return;
                InitOrig(actor);
            }
            public static void InitOrig(Sim actor) { } // receives DreamsAndPromisesManager.CreateAndIntitForSim
        }

        public class WfSimHook
        {
            public void NullHook()
            {
                WfKeepBeforeNull((Sim)(object)this);
                NullOrig();
            }
            public void NullOrig() { } // receives Sim.NullSelectableSimManagers

            public void SetupHook()
            {
                Sim prev = sWfSetupSim;
                sWfSetupSim = (Sim)(object)this;
                try { SetupOrig(); }
                finally { sWfSetupSim = prev; }
            }
            public void SetupOrig() { } // receives Sim.SetupSelectableSimManagers
        }
    }
}
