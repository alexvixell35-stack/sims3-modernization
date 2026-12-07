using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Wish content fixes (docs/923), five EA bugs in single wishes, each default off. Each one makes a wish do what EA's own code
    // next to it does: nothing is skipped, cut or added. Rules: WishContentCore.cs. Counters 5520-5534.
    //   wishlikingempty   DreamNodeInstance.RelationshipScore: an empty relationship list reads as "any", as EA's constructor
    //                     already does for the careers and mood-flavor lists. Wishes with a liking condition and no relationship
    //                     types then score how much the Sim likes the subject; with ZeroRelationshipExclusionCheck they were
    //                     never offered (score 0 = excluded, ActiveDreamNode's weight function).
    //   wishfortunebranch the two Fortune Teller level-10 lifetime wish checks test their own branch (EA swapped the names).
    //   wishfightwinner   the vampire-vs-mummy and occult fight wishes read the winner as EA's FightHelper does, so a Sim that
    //                     was attacked and lost no longer fulfils them, and one that was attacked and won does.
    //   wishcaninelittle  the Canine Companion check counts little dogs, as its completion function does.
    //   wishfashionadvice a finished fashion advice sends kGaveFashionAdvice (the wish "Give fashion advice" waits for it; the
    //                     game never sends it), next to the kGaveMakeover / kGotMakeover EA sends at the same step.
    public static partial class Fixes
    {
        const BindingFlags kWcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // ---- wishlikingempty [5520-5523]: 5520 wishes EA never offered (zero-liking exclusion) now scored, 5521 wishes whose
        // liking weight counted 0 now scored, 5522 lists put back at switch off, 5523 errors.
        static readonly FieldInfo sWcRelList = typeof(DreamNodeInstance).GetField("mRelationshipsList", kWcAll);
        static readonly FieldInfo sWcRelMin = typeof(DreamNodeInstance).GetField("mMinRelationship", kWcAll);
        static readonly FieldInfo sWcTrees = typeof(DreamsAndPromisesManager).GetField("sDreamTrees", kWcAll);
        static readonly List<KeyValuePair<DreamNodeInstance, object>> sWcNulled = new List<KeyValuePair<DreamNodeInstance, object>>();
        static string sWcLMissing = "";

        static void ApplyWishLikingEmpty()
        {
            sWcLMissing = ((sWcRelList == null ? "mRelationshipsList " : "") + (sWcRelMin == null ? "mMinRelationship " : "")
                + (sWcTrees == null ? "sDreamTrees" : "")).Trim();
            if (sWcRelList == null) { AppliedLog().Add("wishlikingempty: not found: " + sWcLMissing); return; }
            Patch(typeof(DreamNodeInstance), "RelationshipScore", new Type[] { typeof(SimDescription), typeof(IMiniSimDescription) },
                typeof(WcLikingHook), "ScoreHook", "ScoreOrig");
        }

        // Before EA's RelationshipScore, switch on. Switch off costs the hook one flag test (and the put-back once after a
        // switch-off).
        static void WcLikingBefore(object self)
        {
            try
            {
                DreamNodeInstance n = self as DreamNodeInstance;
                if (n == null) return;
                ICollection l = sWcRelList.GetValue(n) as ICollection;
                if (!WishContentCore.LikingAsAny(true, l != null, l == null ? 0 : l.Count)) return;
                sWcRelList.SetValue(n, null);
                sWcNulled.Add(new KeyValuePair<DreamNodeInstance, object>(n, l));
                PatchCounters()[n.ZeroRelationshipExclusionCheck ? 5520 : 5521]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5523]++; }
        }

        static void WcLikingPutBack()
        {
            foreach (KeyValuePair<DreamNodeInstance, object> p in sWcNulled)
            {
                try
                {
                    if (sWcRelList.GetValue(p.Key) != null) continue;
                    sWcRelList.SetValue(p.Key, p.Value);
                    PatchCounters()[5522]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5523]++; }
            }
            sWcNulled.Clear();
        }

        public class WcLikingHook
        {
            public float ScoreHook(SimDescription toCheck, IMiniSimDescription target)
            {
                if (ShortcutOn("wishlikingempty")) WcLikingBefore(this);
                else if (sWcNulled.Count > 0) WcLikingPutBack();
                return ScoreOrig(toCheck, target);
            }
            public float ScoreOrig(SimDescription toCheck, IMiniSimDescription target) { return 0f; }  // receives DreamNodeInstance.RelationshipScore
        }

        // ---- wishfortunebranch [5524-5525]: 5524 Scam Artist wish checks on the ScamArtist branch, 5525 Mystic wish checks on the
        // Mystic branch (switch on). Each hook calls the other wish's original check, whose body tests the right branch.
        static void ApplyWishFortuneBranch()
        {
            Type[] a = new Type[] { typeof(ActiveDreamNode) };
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "Level10OfFortuneTellerScamArtistBranchMajorDreamCheckFunction", a, typeof(WcFortuneHook), "ScamHook", "ScamOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "Level10OfFortuneTellerMysticBranchMajorDreamCheckFunction", a, typeof(WcFortuneHook), "MysticHook", "MysticOrig");
        }

        public class WcFortuneHook
        {
            public static ActiveNodeBase.CheckResult ScamHook(ActiveDreamNode node)
            {
                if (!ShortcutOn("wishfortunebranch")) return ScamOrig(node);
                PatchCounters()[5524]++;
                return MysticOrig(node);  // EA's Mystic-wish check tests "ScamArtist"
            }
            public static ActiveNodeBase.CheckResult ScamOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives the Scam Artist wish's check

            public static ActiveNodeBase.CheckResult MysticHook(ActiveDreamNode node)
            {
                if (!ShortcutOn("wishfortunebranch")) return MysticOrig(node);
                PatchCounters()[5525]++;
                return ScamOrig(node);  // EA's Scam-Artist-wish check tests "Mystic"
            }
            public static ActiveNodeBase.CheckResult MysticOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives the Mystic wish's check
        }

        // ---- wishfightwinner [5526-5528]: 5526 answers changed (switch on), 5527 the same case with the switch off (EA's answer
        // kept), 5528 errors (EA's body ran). Only "Fight!" socials on which EA's reading and FightHelper's differ are touched.
        static readonly MethodInfo sWcOccultTarget = typeof(DreamsAndPromisesDelegateFunctions).GetMethod("IsTargetSubjectOccultFeedbackFunction",
            kWcAll, null, new Type[] { typeof(Event), typeof(ActiveDreamNode) }, null);
        static string sWcFMissing = "";

        static void ApplyWishFightWinner()
        {
            sWcFMissing = sWcOccultTarget == null ? "IsTargetSubjectOccultFeedbackFunction" : "";
            if (sWcFMissing.Length > 0) { AppliedLog().Add("wishfightwinner: not found: " + sWcFMissing); return; }
            Type[] a = new Type[] { typeof(Event), typeof(ActiveDreamNode) };
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "VampireWinsMummyFightFeedbackFunction", a, typeof(WcFightHook), "MummyHook", "MummyOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "WinAFightWithAnOccultFeedbackFunction", a, typeof(WcFightHook), "OccultHook", "OccultOrig");
        }

        // The fight event EA's reading gets wrong (null = not a "Fight!" social, or both readings agree): leave it to EA.
        // Counts the case; with the switch off returns null too.
        static SocialEvent WcFightToFix(Event e, bool on, out bool ownerWon)
        {
            ownerWon = false;
            SocialEvent se = e as SocialEvent;
            if (se == null || se.SocialName != "Fight!") return null;
            ownerWon = WishContentCore.OwnerWonFight(se.ActorWonFight, se.WasRecipient);
            if (ownerWon == se.ActorWonFight) return null;
            PatchCounters()[on ? 5526 : 5527]++;
            return on ? se : null;
        }

        public class WcFightHook
        {
            public static FeedbackResult MummyHook(Event e, ActiveDreamNode node)
            {
                SocialEvent se;
                bool won;
                try { se = WcFightToFix(e, ShortcutOn("wishfightwinner"), out won); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5528]++; se = null; won = false; }
                if (se == null) return MummyOrig(e, node);
                IMiniSimDescription t = se.TargetSimDescription;
                return new FeedbackResult(won && t != null && t.IsMummy);  // EA's test, with the winner as FightHelper reads it
            }
            public static FeedbackResult MummyOrig(Event e, ActiveDreamNode node) { return null; }  // receives VampireWinsMummyFightFeedbackFunction

            public static FeedbackResult OccultHook(Event e, ActiveDreamNode node)
            {
                SocialEvent se;
                bool won;
                try { se = WcFightToFix(e, ShortcutOn("wishfightwinner"), out won); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5528]++; se = null; won = false; }
                if (se == null) return OccultOrig(e, node);
                if (!won || node == null || node.Subject == null || node.Subject.mType != DreamNodePrimitive.InputSubjectType.OccultType)
                    return new FeedbackResult(false);
                return (FeedbackResult)sWcOccultTarget.Invoke(null, new object[] { e, node });  // EA's subject test after its winner test
            }
            public static FeedbackResult OccultOrig(Event e, ActiveDreamNode node) { return null; }  // receives WinAFightWithAnOccultFeedbackFunction
        }

        // ---- wishcaninelittle [5529-5531]: 5529 checks completed by counting little dogs (switch on), 5530 the same case with the
        // switch off, 5531 errors (EA's body ran).
        static void ApplyWishCanineLittle()
        {
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "CanineCompanionCheckFunction", new Type[] { typeof(ActiveDreamNode) },
                typeof(WcCanineHook), "CanineHook", "CanineOrig");
        }

        public class WcCanineHook
        {
            public static ActiveNodeBase.CheckResult CanineHook(ActiveDreamNode node)
            {
                bool littleDogsComplete;
                try
                {
                    Sim o = node != null ? node.Owner : null;
                    if (o == null || node.NodeInstance == null) return CanineOrig(node);
                    int need = node.NodeInstance.InputNumber;
                    int big = DreamsAndPromisesDelegateFunctions.FriendFeedbackCounter(o, CASAGSAvailabilityFlags.AllDogsMask);
                    if (big >= need) return CanineOrig(node);  // EA completes it already
                    int all = DreamsAndPromisesDelegateFunctions.FriendFeedbackCounter(o, CASAGSAvailabilityFlags.AllDogsMask | CASAGSAvailabilityFlags.AllLittleDogsMask);
                    littleDogsComplete = WishContentCore.CanineComplete(true, big, all, need);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5531]++; return CanineOrig(node); }
                if (!littleDogsComplete) return CanineOrig(node);
                bool on = ShortcutOn("wishcaninelittle");
                PatchCounters()[on ? 5529 : 5530]++;
                return on ? ActiveNodeBase.CheckResult.kMajorDreamComplete : CanineOrig(node);
            }
            public static ActiveNodeBase.CheckResult CanineOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives CanineCompanionCheckFunction
        }

        // ---- wishfashionadvice [5532-5534]: 5532 kGaveFashionAdvice sent, 5533 fashion advice finished with the switch off, 5534
        // errors.
        static void ApplyWishFashionAdvice()
        {
            Patch(typeof(Stylist.FinishGiveFashionAdvice), "OnFashionInteractionFinishing", Type.EmptyTypes, typeof(WcFashionHook), "FinishHook", "FinishOrig");
        }

        static void WcFashionAfter(object self, bool on)
        {
            try
            {
                Stylist.FinishGiveFashionAdvice i = self as Stylist.FinishGiveFashionAdvice;
                if (i == null) return;
                Sim a = i.Actor, t = i.Target;
                if (!WishContentCore.SendFashionAdvice(on, i.GetType() == typeof(Stylist.FinishGiveFashionAdvice), a != null && t != null))
                {
                    if (!on) PatchCounters()[5533]++;
                    return;
                }
                EventTracker.SendEvent(EventTypeId.kGaveFashionAdvice, a, t);  // as EA's kGaveMakeover: the stylist, then the client
                PatchCounters()[5532]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5534]++; }
        }

        public class WcFashionHook
        {
            public void FinishHook()
            {
                FinishOrig();
                WcFashionAfter(this, ShortcutOn("wishfashionadvice"));
            }
            public void FinishOrig() { }  // receives Stylist.FinishGiveFashionAdvice.OnFashionInteractionFinishing
        }

        // WishContentLiveCheck: every switch's live path (hooks swapped in, reflection handles usable) and the counters 5520-5534.
        public static object WishContentLiveCheck(string what)
        {
            string[] names = { "wishlikingempty", "wishfortunebranch", "wishfightwinner", "wishcaninelittle", "wishfashionadvice" };
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            bool ok = true;
            foreach (string n in names)
            {
                string live = CkLive(n);
                if (live.Length > 0) ok = false;
                b.Append(n).Append(" (switch ").Append(ShortcutOn(n) ? "on" : "off").Append(live.Length == 0 ? ") live" : ") NOT LIVE: " + live).Append("; ");
            }
            int[] c = PatchCounters();
            b.Append("counters 5520-5534:");
            for (int i = 5520; i <= 5534; i++) b.Append(' ').Append(c[i]);
            return (ok ? "wishcontent live: ok; " : "wishcontent live: PROBLEM; ") + b;
        }

        // WishLikingEmptyCheck: walks every wish tree. Counts the wishes with a liking condition (RelationshipWeight > 0 or the
        // zero-liking exclusion) and an empty relationship list, then scores one of them for the selected Sim and the Sim it likes
        // most. Switch off: score 0 although the liking is in range (BROKEN). On: the liking score (FIXED).
        //   Control: every list the switch replaced was empty (lists with relationship types are left alone).
        public static object WishLikingEmptyCheck(string what)
        {
            string counters = B582Counters("wishlikingempty", 5520, new[] { "never-offered wishes scored", "liking-weight wishes scored", "lists put back", "errors" }, sWcLMissing);
            if (what == "result") return counters;
            if (what != "run") return "wishlikingempty <run|result>";
            bool on = ShortcutOn("wishlikingempty");
            if (sWcLMissing.Length > 0) return B582Line("wishlikingempty", on, "liking scored", false, "members missing", false, sWcLMissing, counters);
            int withLiking = 0, empty = 0, emptyExcl = 0, ours = 0;
            List<DreamNodeInstance> cands = new List<DreamNodeInstance>();
            Dictionary<DreamNodeInstanceBase, bool> seen = new Dictionary<DreamNodeInstanceBase, bool>();
            IDictionary trees = sWcTrees.GetValue(null) as IDictionary;
            Stack<DreamNodeInstanceBase> todo = new Stack<DreamNodeInstanceBase>();
            if (trees != null) foreach (object tr in trees.Values) { DreamTree t = tr as DreamTree; if (t != null && t.Root != null) todo.Push(t.Root); }
            Dictionary<DreamNodeInstance, bool> nulledByUs = new Dictionary<DreamNodeInstance, bool>();
            foreach (KeyValuePair<DreamNodeInstance, object> p in sWcNulled) nulledByUs[p.Key] = true;
            while (todo.Count > 0)
            {
                DreamNodeInstanceBase b = todo.Pop();
                if (b == null || seen.ContainsKey(b)) continue;
                seen[b] = true;
                foreach (DreamNodeInstanceBase c in b.Children) todo.Push(c);
                DreamNodeInstance n = b as DreamNodeInstance;
                if (n == null || !(n.RelationshipWeight > 0f || n.ZeroRelationshipExclusionCheck)) continue;
                withLiking++;
                ICollection l = sWcRelList.GetValue(n) as ICollection;
                bool isOurs = l == null && nulledByUs.ContainsKey(n);
                if (!isOurs && (l == null || l.Count != 0)) continue;
                empty++;
                if (n.ZeroRelationshipExclusionCheck) emptyExcl++;
                if (isOurs) ours++;
                cands.Add(n);
            }
            bool controls = true;
            foreach (KeyValuePair<DreamNodeInstance, object> p in sWcNulled) { ICollection was = p.Value as ICollection; if (was == null || was.Count != 0) controls = false; }
            string sample = "no sample";
            bool fixedNow = false;
            Sim s = PlumbBob.SelectedActor;
            SimDescription other = null;
            float liking = float.MinValue;
            if (s != null && s.SimDescription != null)
                foreach (Relationship r in Relationship.GetRelationships(s))
                {
                    SimDescription o = r != null ? r.GetOtherSimDescription(s.SimDescription) : null;
                    if (o != null && r.LTR != null && r.LTR.Liking > liking) { liking = r.LTR.Liking; other = o; }
                }
            if (other != null)
                foreach (DreamNodeInstance n in cands)
                {
                    if (sWcRelMin == null || liking <= Convert.ToSingle(sWcRelMin.GetValue(n))) continue;
                    float score = n.RelationshipScore(s.SimDescription, other);
                    fixedNow = score > 0f;
                    sample = "node " + n.PrimitiveId + " for " + s.Name + " -> " + other.FullName + " (liking " + liking + ", min " + sWcRelMin.GetValue(n) + "): score " + score;
                    break;
                }
            return B582Line("wishlikingempty", on, "liking scored (" + empty + " of " + withLiking + " liking wishes have an empty list, "
                + emptyExcl + " of them never offered while it scores 0; " + ours + " read as any now; " + sample + ")", fixedNow,
                "every replaced list was empty", controls, sWcLMissing, counters);
        }
    }
}
