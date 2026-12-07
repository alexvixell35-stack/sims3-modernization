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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Wish content fixes (docs/923), eight EA bugs in single wishes, each default off. Each one makes a wish do what EA's own code
    // next to it does: nothing is skipped, cut or added. Rules: WishContentCore.cs. Counters 5520-5540, 5544-5546.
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
    //   wishgolfrange     "Break a Driving Range Record at $object" completes only at that tee, the one its check function
    //                     tests; EA's completion function accepted a record at any tee.
    //   wishlifetimeload  a lifetime wish that a load dropped from promise slot 0 (its tree changed: a patch, an expansion, a
    //                     tree mod) is put back with EA's TryAddLifetimeWish once the world has loaded.
    //   wishmealsubject   a meal-quality wish about one meal ("Make a perfect $meal" after "Cook $meal", "Eat a perfect
    //                     Peanut Butter and Jelly") completes only with that meal, as EA's CookAMealFeedbackFunction already
    //                     requires; EA's quality functions accepted any meal of the quality.
    public static partial class Fixes
    {
        const BindingFlags kWcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // ---- wishlikingempty [5520-5523]: 5520 wishes EA never offered (zero-liking exclusion) now scored, 5521 wishes whose
        // liking weight counted 0 now scored, 5522 lists put back at switch off, 5523 errors.
        static readonly FieldInfo sWcRelList = typeof(DreamNodeInstance).GetField("mRelationshipsList", kWcAll);
        static readonly FieldInfo sWcRelMin = typeof(DreamNodeInstance).GetField("mMinRelationship", kWcAll);
        static readonly FieldInfo sWcRelMax = typeof(DreamNodeInstance).GetField("mMaxRelationship", kWcAll);
        static readonly FieldInfo sWcTrees = typeof(DreamsAndPromisesManager).GetField("sDreamTrees", kWcAll);
        static readonly List<KeyValuePair<DreamNodeInstance, object>> sWcNulled = new List<KeyValuePair<DreamNodeInstance, object>>();
        // for the check's switch-off sample: up to 8 instances EA scored with an empty list while the switch was off (the walk
        // over sDreamTrees did not reach the scored instances in wishcontent-1207, 12-07). Looked for in the first 20000
        // switch-off calls only, so a session with none pays the flag test alone after that.
        static readonly List<DreamNodeInstance> sWcSeenEmpty = new List<DreamNodeInstance>();
        static int sWcSeenCalls;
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

        static void WcLikingSeen(object self)
        {
            try
            {
                DreamNodeInstance n = self as DreamNodeInstance;
                ICollection l = n != null ? sWcRelList.GetValue(n) as ICollection : null;
                if (l != null && l.Count == 0 && !sWcSeenEmpty.Contains(n)) sWcSeenEmpty.Add(n);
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
                else
                {
                    if (sWcNulled.Count > 0) WcLikingPutBack();
                    if (sWcSeenEmpty.Count < 8 && sWcSeenCalls < 20000) { sWcSeenCalls++; WcLikingSeen(this); }
                }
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

        // ---- wishgolfrange [5535-5537]: 5535 completions refused (the record was at another tee; switch on), 5536 the same case
        // with the switch off (EA's completion kept), 5537 errors (EA's answer kept).
        static void ApplyWishGolfRange()
        {
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "GolfRecordHolderFeedbackFunction", new Type[] { typeof(Event), typeof(ActiveDreamNode) },
                typeof(WcGolfHook), "GolfHook", "GolfOrig");
        }

        public class WcGolfHook
        {
            public static FeedbackResult GolfHook(Event e, ActiveDreamNode node)
            {
                FeedbackResult r = GolfOrig(e, node);
                try
                {
                    if (r == null || !r.Result) return r;
                    ActiveNodeBase.NodeSubject s = node != null ? node.Subject : null;
                    bool hasTee = s != null && s.mType == DreamNodePrimitive.InputSubjectType.Object && s.mObject != null;
                    if (WishContentCore.GolfCounts(true, hasTee, hasTee && (object)s.mObject == (object)e.TargetObject)) return r;
                    bool on = ShortcutOn("wishgolfrange");
                    PatchCounters()[on ? 5535 : 5536]++;
                    return on ? new FeedbackResult(false) : r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5537]++; return r; }
            }
            public static FeedbackResult GolfOrig(Event e, ActiveDreamNode node) { return null; }  // receives GolfRecordHolderFeedbackFunction
        }

        // ---- wishlifetimeload [5538-5540]: 5538 lifetime wishes put back (switch on), 5539 lifetime wishes a load dropped with the
        // switch off (slot 0 left empty, as EA), 5540 errors. OnLoadFixup drops every node of a tree whose hash changed, the
        // lifetime wish in promise slot 0 included, and leaves LifetimeWishNode on the dropped node. TryAddLifetimeWish runs after
        // the world load, not inside OnLoadFixup: it tests the wish and sends events while other objects are still loading.
        static readonly FieldInfo sWcPromise = typeof(DreamsAndPromisesManager).GetField("mPromiseNodes", kWcAll);
        static readonly List<DreamsAndPromisesManager> sWcLifetimeDropped = new List<DreamsAndPromisesManager>();

        static void ApplyWishLifetimeLoad()
        {
            if (sWcPromise == null) { AppliedLog().Add("wishlifetimeload: not found: mPromiseNodes"); return; }
            Patch(typeof(DreamsAndPromisesManager), "OnLoadFixup", new Type[] { typeof(Dictionary<ulong, ulong>) }, typeof(WcLoadHook), "LoadHook", "LoadOrig");
            World.OnWorldLoadFinishedEventHandler -= WcWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += WcWorldLoaded;
        }

        static ActiveDreamNode WcSlot0(DreamsAndPromisesManager m)
        {
            ActiveDreamNode[] p = sWcPromise.GetValue(m) as ActiveDreamNode[];
            return p != null && p.Length > 0 ? p[0] : null;
        }

        static void WcWorldLoaded(object sender, EventArgs e)
        {
            List<DreamsAndPromisesManager> todo = new List<DreamsAndPromisesManager>(sWcLifetimeDropped);
            sWcLifetimeDropped.Clear();
            foreach (DreamsAndPromisesManager m in todo)
            {
                try
                {
                    SimDescription d = m.Actor != null ? m.Actor.SimDescription : null;
                    // Still empty, and a wish EA knows: for an id it does not know, TryAddLifetimeWish picks a random new one.
                    if (d == null || d.HasCompletedLifetimeWish || m.Actor.DreamsAndPromisesManager != m || WcSlot0(m) != null
                        || !DreamsAndPromisesManager.sMajorWishes.ContainsKey(d.LifetimeWish)) continue;
                    m.TryAddLifetimeWish();
                    PatchCounters()[5538]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5540]++; }
            }
        }

        public class WcLoadHook
        {
            public void LoadHook(Dictionary<ulong, ulong> refreshTrees)
            {
                DreamsAndPromisesManager m = (DreamsAndPromisesManager)(object)this;
                ActiveDreamNode before = null;
                try { before = WcSlot0(m); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5540]++; }
                LoadOrig(refreshTrees);
                try
                {
                    if (!WishContentCore.LifetimeDropped(before != null && before.IsMajorWish, WcSlot0(m) != null)) return;
                    if (ShortcutOn("wishlifetimeload")) sWcLifetimeDropped.Add(m);
                    else PatchCounters()[5539]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5540]++; }
            }
            public void LoadOrig(Dictionary<ulong, ulong> refreshTrees) { }  // receives DreamsAndPromisesManager.OnLoadFixup
        }

        // ---- wishmealsubject [5544-5546]: 5544 meal-quality completions refused (another meal than the wish's), 5545 the same
        // case with the switch off (EA completes it), 5546 errors. IsMealAtQualityOrBetter (used by "Make / Eat a perfect $meal",
        // "Serve a great / perfect $meal", "Make a great / outstanding or better $meal") and
        // CookAMealWithPerfectIngredientsFeedbackFunction test the quality only; CookAMealFeedbackFunction and the other meal
        // functions test the wish's meal with RecipeMatchesSubject. A wish with no meal subject keeps EA's answer.
        static void ApplyWishMealSubject()
        {
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "IsMealAtQualityOrBetter", new Type[] { typeof(Event), typeof(Quality), typeof(ActiveDreamNode) },
                typeof(WcMealHook), "QualityHook", "QualityOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "CookAMealWithPerfectIngredientsFeedbackFunction", new Type[] { typeof(Event), typeof(ActiveDreamNode) },
                typeof(WcMealHook), "IngredientsHook", "IngredientsOrig");
        }

        public class WcMealHook
        {
            public static FeedbackResult QualityHook(Event e, Quality q, ActiveDreamNode node) { return MealCheck(QualityOrig(e, q, node), e, node); }
            public static FeedbackResult QualityOrig(Event e, Quality q, ActiveDreamNode node) { return null; }  // receives IsMealAtQualityOrBetter
            public static FeedbackResult IngredientsHook(Event e, ActiveDreamNode node) { return MealCheck(IngredientsOrig(e, node), e, node); }
            public static FeedbackResult IngredientsOrig(Event e, ActiveDreamNode node) { return null; }  // receives CookAMealWithPerfectIngredientsFeedbackFunction

            static FeedbackResult MealCheck(FeedbackResult r, Event e, ActiveDreamNode node)
            {
                try
                {
                    if (r == null || !r.Result) return r;
                    ActiveNodeBase.NodeSubject s = node != null ? node.Subject : null;
                    bool hasMeal = s != null && s.mType == DreamNodePrimitive.InputSubjectType.Meal && !string.IsNullOrEmpty(s.KeyValue);
                    ServingContainer sc = e != null ? e.TargetObject as ServingContainer : null;
                    string key = sc != null && sc.CookingProcess != null && sc.CookingProcess.Recipe != null ? sc.CookingProcess.Recipe.Key : null;
                    if (WishContentCore.MealCounts(true, hasMeal, hasMeal && key == s.KeyValue)) return r;
                    bool on = ShortcutOn("wishmealsubject");
                    PatchCounters()[on ? 5544 : 5545]++;
                    return on ? new FeedbackResult(false) : r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5546]++; return r; }
            }
        }

        // ---- wishgatedweighthh [5560-5562]: 5560 weights raised to 1 (switch on), 5561 the same case with the switch off (EA's
        // 0.01 kept), 5562 errors (EA's weight kept). ActiveDreamNode.CalculateWeight gives a wish with all six weights 0 the
        // weight 1, but when the wish has a required or excluded trait or a zero check it runs those tests and returns that 1
        // divided by 100, the scale of a weighted sum. The pick draws among a completed wish's children by these weights, so such
        // a wish comes up 1/100 as often as a plain weightless sibling (docs/923 §9). Household-visible.
        static void ApplyWishGatedWeight()
        {
            Patch(typeof(ActiveDreamNode), "CalculateWeight", new Type[] { typeof(ActiveNodeBase), typeof(ActiveDreamNode.WeightData).MakeByRefType() },
                typeof(WcGatedHook), "WeightHook", "WeightOrig");
        }

        static float WcWeightSum(DreamNodeInstance n)
        {
            return n.SkillsWeight + n.AgeWeight + n.CareersWeight + n.TraitsWeight + n.MoodWeight + n.RelationshipWeight;
        }

        public class WcGatedHook
        {
            public float WeightHook(ActiveNodeBase parentNode, out ActiveDreamNode.WeightData weightData)
            {
                float w = WeightOrig(parentNode, out weightData);
                try
                {
                    DreamNodeInstance n = ((ActiveDreamNode)(object)this).NodeInstance;
                    if (n == null) return w;
                    float g = WishContentCore.GatedWeight(true, WcWeightSum(n), w);
                    if (g == w) return w;
                    bool on = ShortcutOn("wishgatedweighthh");
                    PatchCounters()[on ? 5560 : 5561]++;
                    return on ? g : w;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5562]++; return w; }
            }
            public float WeightOrig(ActiveNodeBase parentNode, out ActiveDreamNode.WeightData weightData)  // receives ActiveDreamNode.CalculateWeight
            {
                weightData = default(ActiveDreamNode.WeightData);
                return 0f;
            }
        }

        // WishContentLiveCheck: every switch's live path (hooks swapped in, reflection handles usable) and the counters 5520-5540, 5544-5546, 5560-5562.
        public static object WishContentLiveCheck(string what)
        {
            string[] names = { "wishlikingempty", "wishfortunebranch", "wishfightwinner", "wishcaninelittle", "wishfashionadvice", "wishgolfrange", "wishlifetimeload", "wishmealsubject", "wishgatedweighthh" };
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            bool ok = true;
            foreach (string n in names)
            {
                string live = CkLive(n);
                if (live.Length > 0) ok = false;
                b.Append(n).Append(" (switch ").Append(ShortcutOn(n) ? "on" : "off").Append(live.Length == 0 ? ") live" : ") NOT LIVE: " + live).Append("; ");
            }
            int[] c = PatchCounters();
            b.Append("counters 5520-5540, 5544-5546, 5560-5562:");
            for (int i = 5520; i <= 5546; i++) if (i <= 5540 || i >= 5544) b.Append(' ').Append(c[i]);
            for (int i = 5560; i <= 5562; i++) b.Append(' ').Append(c[i]);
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
            // the lists the hook replaced are on the instances EA scores; in the 12-07 run (wishcontent-1207) the walk over
            // sDreamTrees reached none of them (0 empty of 556 in both phases while the hook replaced 552), so they are
            // candidates too, and the line says how many of them the walk reached
            int nulledInTrees = 0, seenInTrees = 0;
            foreach (KeyValuePair<DreamNodeInstance, object> p in sWcNulled)
            {
                if (seen.ContainsKey(p.Key)) { nulledInTrees++; continue; }
                if (sWcRelList.GetValue(p.Key) == null) cands.Add(p.Key);
            }
            foreach (DreamNodeInstance n in sWcSeenEmpty)
            {
                if (seen.ContainsKey(n)) { seenInTrees++; continue; }
                ICollection l = sWcRelList.GetValue(n) as ICollection;
                if (l == null ? nulledByUs.ContainsKey(n) : l.Count == 0) cands.Add(n);
            }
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
                    // a liking range the pair is inside: above min, and not an inverted range (max < min: EA scores low
                    // liking high there, so a liked Sim scores 0 by design)
                    if (sWcRelMin == null || sWcRelMax == null) continue;
                    float rmin = Convert.ToSingle(sWcRelMin.GetValue(n)), rmax = Convert.ToSingle(sWcRelMax.GetValue(n));
                    if (liking <= rmin || rmax < rmin) continue;
                    float score = n.RelationshipScore(s.SimDescription, other);
                    fixedNow = score > 0f;
                    sample = "node " + n.PrimitiveId + " for " + s.Name + " -> " + other.FullName + " (liking " + liking + ", range " + rmin + ".." + rmax + "): score " + score;
                    break;
                }
            // no real candidate (another installed mod may turn these lists to null at load, so none is left to score): a
            // test node of our own, no relationship types and liking range -100..100, scored the same way; it is taken back
            // out of the replaced and seen lists and its counter, so the census numbers stay the game's
            if (sample == "no sample" && other != null && liking > -100f)
            {
                DreamNodeInstance.ConstructorData d = new DreamNodeInstance.ConstructorData();
                d.traits = new List<DreamNodeInstance.TraitInfo>(); d.skills = new List<Sims3.Gameplay.Skills.SkillNames>(); d.careers = new List<Sims3.Gameplay.Careers.OccupationNames>();
                d.moodFlavors = new List<Sims3.Gameplay.ActorSystems.MoodFlavor>(); d.relationships = new List<Sims3.UI.Controller.LongTermRelationshipTypes>();
                d.relationshipWeight = 1f; d.minRelationship = -100; d.maxRelationship = 100;
                DreamNodeInstance t = new DreamNodeInstance(d, false);
                int nb = sWcNulled.Count;
                float score = t.RelationshipScore(s.SimDescription, other);
                if (sWcNulled.Count > nb && ReferenceEquals(sWcNulled[sWcNulled.Count - 1].Key, t)) { sWcNulled.RemoveAt(sWcNulled.Count - 1); PatchCounters()[5521]--; }
                sWcSeenEmpty.Remove(t);
                fixedNow = score > 0f;
                sample = "test node (no relationship types, liking -100..100) for " + s.Name + " -> " + other.FullName + " (liking " + liking + "): score " + score;
            }
            return B582Line("wishlikingempty", on, "liking scored (" + empty + " of " + withLiking + " liking wishes have an empty list, "
                + emptyExcl + " of them never offered while it scores 0; " + ours + " read as any now; replaced " + sWcNulled.Count + ", "
                + nulledInTrees + " of them reached from sDreamTrees; seen empty while off " + sWcSeenEmpty.Count + ", " + seenInTrees
                + " reached; " + sample + ")", fixedNow,
                "every replaced list was empty", controls, sWcLMissing, counters);
        }

        // WishGatedWeightCheck: walks every wish tree and counts the visible wishes with no weights, with and without a trait test
        // or zero check. For the selected Sim it makes one gated wish the Sim passes (none that takes a liking, skill or career
        // from its parent; the node is only created, no listener) and asks EA for its advertisement, which runs CalculateWeight.
        // Switch off: weight 0.01 (BROKEN). On: weight 1 (FIXED).
        //   Control: a visible weightless wish with no trait test or zero check gets EA's weight 1 either way.
        public static object WishGatedWeightCheck(string what)
        {
            string miss = sWcTrees == null ? "sDreamTrees" : "";
            string counters = B582Counters("wishgatedweighthh", 5560, new[] { "weights raised to 1", "left at 0.01 with the switch off", "errors" }, miss);
            if (what == "result") return counters;
            if (what != "run") return "wishgatedweighthh <run|result>";
            bool on = ShortcutOn("wishgatedweighthh");
            Sim sim = PlumbBob.SelectedActor;
            if (miss.Length > 0 || sim == null) return B582Line("wishgatedweighthh", on, "gated weight", false, "no selected Sim or no trees", false, miss.Length > 0 ? miss : "no selected Sim", counters);
            int gated = 0, plain = 0, tried = 0;
            bool fixedNow = false, controls = false, haveSample = false, haveControl = false;
            string sample = "no sample", control = "no control";
            Dictionary<DreamNodeInstanceBase, bool> seen = new Dictionary<DreamNodeInstanceBase, bool>();
            Stack<DreamNodeInstanceBase> todo = new Stack<DreamNodeInstanceBase>();
            IDictionary trees = sWcTrees.GetValue(null) as IDictionary;
            if (trees != null) foreach (object tr in trees.Values) { DreamTree t = tr as DreamTree; if (t != null && t.Root != null) todo.Push(t.Root); }
            int slot = on ? 5560 : 5561;
            while (todo.Count > 0)
            {
                DreamNodeInstanceBase b = todo.Pop();
                if (b == null || seen.ContainsKey(b)) continue;
                seen[b] = true;
                foreach (DreamNodeInstanceBase c in b.Children) todo.Push(c);
                DreamNodeInstance n = b as DreamNodeInstance;
                if (n == null || !n.IsVisible || WcWeightSum(n) != 0f) continue;
                bool gatedNode = n.HasRequiredOrExcludedTraits || n.ZeroCheckFlags != DreamNodeInstance.ZeroCheckExclusionFlags.None;
                if (gatedNode) gated++; else plain++;
                if (gatedNode ? haveSample || tried >= 200 : haveControl) continue;
                if (n.InheritsSkill || n.InheritsCareer || n.ZeroRelationshipExclusionCheck) continue;
                if (gatedNode) tried++;
                ActiveDreamNode a = ActiveDreamNode.CreateNodeForPotentialStartTesting(sim, n);
                float wt, lw;
                ActiveDreamNode.WeightData wd;
                int before = PatchCounters()[slot];
                float ad = a.CalculateAdvertisement(a, out wt, out lw, out wd);
                if (PatchCounters()[slot] > before) PatchCounters()[slot]--;  // the check's own call is not play
                if (ad < 0f) continue;  // the Sim fails a test of this wish
                string line = "node " + n.PrimitiveId + " for " + sim.Name + ": weight " + wt + ", ad " + ad + " (range " + n.MinAdvertisement + ".." + n.MaxAdvertisement + ")";
                if (gatedNode) { haveSample = true; fixedNow = wt == 1f; sample = line; }
                else { haveControl = true; controls = wt == 1f; control = line; }
            }
            return B582Line("wishgatedweighthh", on, "gated weight (" + gated + " visible weightless wishes with a trait test or zero check, " + plain
                + " without; tried " + tried + "; " + sample + ")", fixedNow, "plain weightless wish at weight 1: " + control, controls, miss, counters);
        }
    }
}
