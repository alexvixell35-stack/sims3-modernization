using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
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
    //   wishphotosalehh   a photo sale sends kSoldObject with its price (an IncrementalEvent, as EA's tips and bake sales do),
    //                     the event "Make $n simoleans from photos" counts; EA's plain event left the wish unable to complete.
    //   wishfullmoonhh    "Is Full Moon" listens as a third party, as EA's other wishes on an event with no actor do: EA's
    //                     moonrise event reaches it, so the Lunar Cycle and Werewolf full-moon wishes come back. EA's node
    //                     waited for good after a night without a full moon and blocked every later copy.
    //   wishpetgatehh     a "Have Pet / Dog / Cat / Horse" gate whose Sim has no such pet is thrown away (EA's "Have No
    //                     <pet>" answer), so the daily parent tests it again; EA's gate has no trigger and waited for good,
    //                     so a household that got a pet later never had the pet wishes. Waiting gates are swept at load.
    //   wishdateroothh    a child's "Go on 1st date" (the root of Dating Progression) waits instead of dropping the tree
    //                     for good at the child's wish setup; a Sim missing the tree gets it set up at load.
    //   wishschoolgatehh  at the toddler -> child age-up the child gets its school before its wishes are set up, so the
    //                     school gates of the child trees are not thrown away.
    //   wishpromisedecayhh a pinned wish completed after its SatisfactionTime still offers its follow-up wishes (EA's
    //                     promise test reads the new child, not the parent).
    //   wishgeyserrifthh  "Explore a Geyser Rift" listens for the event its completion function waits for, so exploring a
    //                     rift completes it.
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

        // ---- wishphotosalehh [5567-5569]: 5567 photo sales sent as an IncrementalEvent with the sale price (switch on), 5568
        // photo sales with the switch off (EA's plain event), 5569 errors (EA's event sent). EA's GameObject.SendObjectSoldEvent
        // sends kSoldObject as a plain Event and drops the price it is given; "Make $n simoleans from photos"
        // (MakeNSimoleonsFromPhotosFeedbackFunction) counts only an IncrementalEvent on a Photograph, so it never completes.
        static void ApplyWishPhotoSale()
        {
            Patch(typeof(Sims3.Gameplay.Abstracts.GameObject), "SendObjectSoldEvent", new Type[] { typeof(Sim), typeof(float) }, typeof(WcPhotoSaleHook), "SoldHook", "SoldOrig");
        }

        public class WcPhotoSaleHook
        {
            public void SoldHook(Sim seller, float valueUsed)
            {
                object self = this;
                bool photo = self is Sims3.Gameplay.Objects.HobbiesSkills.Photograph;
                bool on = photo && ShortcutOn("wishphotosalehh");
                if (!on)
                {
                    if (photo) PatchCounters()[5568]++;
                    SoldOrig(seller, valueUsed);
                    return;
                }
                IncrementalEvent e;
                try { e = new IncrementalEvent(EventTypeId.kSoldObject, seller, (Sims3.Gameplay.Interfaces.IGameObject)self, valueUsed); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5569]++; SoldOrig(seller, valueUsed); return; }
                // EA's one event, now with the price: IncrementalEvent is an Event, so every other kSoldObject listener reads the
                // same Actor and TargetObject. EA's second event (SoldHarvestablesEvent) is for fruit and vegetables only.
                PatchCounters()[5567]++;
                EventTracker.SendEvent(e);
            }
            public void SoldOrig(Sim seller, float valueUsed) { }  // receives GameObject.SendObjectSoldEvent(Sim, float)
        }

        // ---- wishfullmoonhh [5570-5572]: 5570 "Is Full Moon" listeners made third-party (switch on), 5571 the same with the
        // switch off (EA's owner listener kept), 5572 errors (EA's answer kept). LunarCycleManager.TriggerLunarEvents sends
        // kMoonRise as a LunarCycleEvent, which has no actor (Event.Key 0), and EventTracker.ProcessEvent hands a key-0 event
        // only to listeners with no owner. EA marks every other wish on an event with no actor SatisfiableByThirdParty (Become
        // Daytime, Become Nighttime, Apply Holiday House Lights, Clean entire house) but not "Is Full Moon" (203587021), so
        // ActiveDreamNode.ResetListener keys its listener by the owner and the moonrise never reaches it. The node is hidden
        // (RetestVisibleNodes never re-runs its check), not repeatable and has no satisfy time: made at nightfall on a night
        // without a full moon it waits for good, and IsNodeAlreadyActive throws away every later copy, so the Lunar Cycle
        // tree's 14 and the Werewolf tree's 3 full-moon wishes stop. On: the primitive reads as third-party; the next full
        // moon's moonrise completes it (its feedback checks night and full moon). A node already waiting is re-registered
        // by EA's OnLoadFixup at the next load (it calls ResetListener for third-party nodes).
        static void ApplyWishFullMoon()
        {
            Patch(typeof(DreamNodePrimitive), "get_IsSatisfiableByThirdParty", Type.EmptyTypes, typeof(WcMoonHook), "ThirdHook", "ThirdOrig");
        }

        public class WcMoonHook
        {
            public bool ThirdHook()
            {
                bool ea = ThirdOrig();
                if (ea) return true;
                try
                {
                    object self = this;
                    DreamNodePrimitive p = self as DreamNodePrimitive;
                    if (p == null || p.Id != WishContentCore.kFullMoonPrimitive) return false;
                    bool on = ShortcutOn("wishfullmoonhh");
                    PatchCounters()[on ? 5570 : 5571]++;
                    return WishContentCore.FullMoonThirdParty(on, false, p.Id);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5572]++; return false; }
            }
            public bool ThirdOrig() { return false; }  // receives DreamNodePrimitive.get_IsSatisfiableByThirdParty
        }

        // ---- wishpetgatehh [5573-5577]: 5573 pet gates thrown away (switch on), 5574 the same case with the switch off (EA's
        // gate waits), 5575 errors (EA's answer kept), 5576 waiting gates removed at a sync, 5577 waiting gates completed at a
        // sync (the pet is there now). EA's pet gates "Have Pet / Dog / Cat / Horse" (202586680-202586683) have no trigger
        // event: their check (HaveA<Pet>CheckFunction) completes them when the household has that pet and answers
        // kBecomeActive when not. A waiting node with no trigger can never complete, and it is hidden, so RetestVisibleNodes
        // never tests it again. They hang under repeatable parents ("Come home from work" in the Dog / Cat Person, Animal
        // Lover and Equestrian trait trees, "Wakeup after at least 5 hours" in "Sim - Cat Objects" and "Sim - Horse Objects"),
        // are not repeatable and have no satisfy time: the first time the parent completes without the pet the gate waits
        // for good, and IsNodeAlreadyActive throws away every later copy, so a household that gets the pet later never gets
        // those wishes. EA's own "Have No <pet>" gates answer kThrowAway for their miss. Fix: the same for these; the parent's
        // next completion tests the gate again. At world load (and at each check run) the gates already waiting are tested
        // again: completed when the pet is there, else removed so the parent can make a new one.
        static readonly uint[] kWcPetGates = { 202586680u, 202586681u, 202586682u, 202586683u };  // Have Pet, Dog, Cat, Horse

        static void ApplyWishPetGate()
        {
            Type[] a = new Type[] { typeof(ActiveDreamNode) };
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "HaveAPetCheckFunction", a, typeof(WcPetGateHook), "PetHook", "PetOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "HaveADogCheckFunction", a, typeof(WcPetGateHook), "DogHook", "DogOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "HaveACatCheckFunction", a, typeof(WcPetGateHook), "CatHook", "CatOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "HaveAHorseCheckFunction", a, typeof(WcPetGateHook), "HorseHook", "HorseOrig");
            World.OnWorldLoadFinishedEventHandler -= WcPetGateHook.WorldLoaded;
            World.OnWorldLoadFinishedEventHandler += WcPetGateHook.WorldLoaded;
        }

        static ActiveNodeBase.CheckResult WcPetGate(ActiveNodeBase.CheckResult ea)
        {
            if (ea != ActiveNodeBase.CheckResult.kBecomeActive) return ea;
            try
            {
                bool on = ShortcutOn("wishpetgatehh");
                PatchCounters()[on ? 5573 : 5574]++;
                return WishContentCore.PetGateThrowAway(on, true) ? ActiveNodeBase.CheckResult.kThrowAway : ea;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5575]++; return ea; }
        }

        // The gates waiting on every instantiated Sim, tested again with the switch on: { removed, completed }.
        static int[] WcPetGateSync(bool on)
        {
            int[] r = new int[2];
            if (!on) return r;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                DreamsAndPromisesManager m = s != null ? s.DreamsAndPromisesManager : null;
                if (m == null) continue;
                List<ActiveDreamNode> gates = new List<ActiveDreamNode>();
                foreach (object o in m.ActiveNodes)
                {
                    ActiveDreamNode n = o as ActiveDreamNode;
                    if (n != null && n.NodeInstance != null && !n.IsComplete && Array.IndexOf(kWcPetGates, n.NodeInstance.PrimitiveId) >= 0) gates.Add(n);
                }
                foreach (ActiveDreamNode n in gates)
                {
                    try
                    {
                        int act = WishContentCore.PetGateSweep(on, n.RunCheckFunction() == ActiveNodeBase.CheckResult.kAutoSatisfy);
                        if (act == 2) { n.SetDebugComplete(ActiveDreamNode.DebugCompleteReasons.kGeneral); m.SetToUpdate(true, false); r[1]++; PatchCounters()[5577]++; }
                        else if (act == 1) { m.RemoveActiveNode(n); r[0]++; PatchCounters()[5576]++; }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[5575]++; }
                }
            }
            return r;
        }

        public class WcPetGateHook
        {
            public static ActiveNodeBase.CheckResult PetHook(ActiveDreamNode node) { return WcPetGate(PetOrig(node)); }
            public static ActiveNodeBase.CheckResult PetOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives HaveAPetCheckFunction
            public static ActiveNodeBase.CheckResult DogHook(ActiveDreamNode node) { return WcPetGate(DogOrig(node)); }
            public static ActiveNodeBase.CheckResult DogOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives HaveADogCheckFunction
            public static ActiveNodeBase.CheckResult CatHook(ActiveDreamNode node) { return WcPetGate(CatOrig(node)); }
            public static ActiveNodeBase.CheckResult CatOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives HaveACatCheckFunction
            public static ActiveNodeBase.CheckResult HorseHook(ActiveDreamNode node) { return WcPetGate(HorseOrig(node)); }
            public static ActiveNodeBase.CheckResult HorseOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives HaveAHorseCheckFunction

            public static void WorldLoaded(object sender, EventArgs e)
            {
                try { WcPetGateSync(ShortcutOn("wishpetgatehh")); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5575]++; }
            }
        }

        // ---- wishdateroothh [5589-5592]: 5589 dating roots left waiting for a child (switch on), 5590 the same case with the
        // switch off (EA throws the tree away), 5591 errors (EA's answer kept), 5592 Dating Progression trees set up at a sync.
        // EA sets up a Sim's wish trees only in SetupForNewSim (a new Sim, a child at the toddler -> child age-up, a selectable
        // Sim with no wish manager yet, the reset-wishes cheat), and again at a load only for trees that are new or whose hash
        // changed. ActivateTreeForSim tests the root; kThrowAway drops the tree. "Go on 1st date" (root of Dating Progression,
        // no potential start node) uses CanGoOnDateCheckFunction, written for the date wishes, which throws a child away, so a
        // Sim set up as a child (every child raised in the household) never gets the tree. EA's other age-gated roots wait
        // (kBecomeActiveButNonVisible): "Learn $skill" for a skill the age cannot use yet. Fix: the same answer at this root;
        // the Sim's first date completes it (GoOnNthDateWithSimHelper). At world load (and at each check run) a Sim whose
        // manager has no node of Dating Progression gets it set up with EA's ActivateTreeForSim, as OnLoadFixup sets up a
        // changed tree; a root that still answers kThrowAway is not set up (EA's call would leave its listener).
        const uint kWcDateRoot = 1466009180u;  // Go on 1st date
        static readonly FieldInfo sWcDreamTrees = typeof(DreamsAndPromisesManager).GetField("sDreamTrees", kWcAll);
        static readonly MethodInfo sWcAddActiveList = typeof(DreamsAndPromisesManager).GetMethod("AddActiveNode", kWcAll, null, new Type[] { typeof(List<ActiveNodeBase>) }, null);

        static void ApplyWishDateRoot()
        {
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "CanGoOnDateCheckFunction", new Type[] { typeof(ActiveDreamNode) }, typeof(WcDateRootHook), "DateHook", "DateOrig");
            World.OnWorldLoadFinishedEventHandler -= WcDateRootHook.WorldLoaded;
            World.OnWorldLoadFinishedEventHandler += WcDateRootHook.WorldLoaded;
        }

        // The tree whose root is "Go on 1st date" (sDreamTrees is EA's table; read, never written).
        static DreamTree WcDateTree()
        {
            IDictionary trees = sWcDreamTrees == null ? null : sWcDreamTrees.GetValue(null) as IDictionary;
            if (trees == null) return null;
            foreach (DictionaryEntry de in trees)
            {
                DreamTree t = de.Value as DreamTree;
                if (t != null && t.Root != null && t.Root.PrimitiveId == kWcDateRoot) return t;
            }
            return null;
        }

        // True when the manager holds a node of the tree (active or sleeping); root: only the tree's root counts.
        static bool WcHasTree(DreamsAndPromisesManager m, ulong tree, bool root)
        {
            foreach (ActiveNodeBase n in m.ActiveNodes) { DreamNodeInstanceBase i = n == null ? null : n.GetNodeInstance(); if (i != null && i.OwnerTreeId == tree && (!root || i.IsRootNode)) return true; }
            foreach (ActiveDreamNode n in m.SleepingNodes) { DreamNodeInstanceBase i = n == null ? null : n.GetNodeInstance(); if (i != null && i.OwnerTreeId == tree && (!root || i.IsRootNode)) return true; }
            return false;
        }

        // Sets up Dating Progression on every instantiated Sim with wishes whose manager has no node of it. Returns the count
        // set up. Switch off: nothing.
        static int WcDateRootSync(bool on)
        {
            DreamTree t = on ? WcDateTree() : null;
            if (t == null || sWcAddActiveList == null) return 0;
            int added = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                DreamsAndPromisesManager m = s != null ? s.DreamsAndPromisesManager : null;
                if (m == null || s.SimDescription == null || WcHasTree(m, t.Id, false)) continue;
                try
                {
                    ActiveNodeBase r = t.Root.CreateNode(s, null, false);
                    if (r == null) continue;
                    ActiveNodeBase.CheckResult res = r.Test();
                    r.RemoveListenerFromTracker();
                    if (res == ActiveNodeBase.CheckResult.kThrowAway || res == ActiveNodeBase.CheckResult.kNotSupported) continue;
                    List<ActiveNodeBase> l = t.ActivateTreeForSim(s);
                    if (l == null || l.Count == 0) continue;
                    ((Action<List<ActiveNodeBase>>)Fixes.Bind(typeof(Action<List<ActiveNodeBase>>), m, sWcAddActiveList))(l);  // bound, not Invoke: AddActiveNode is swapped (WishDispatch.cs)
                    added++; PatchCounters()[5592]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5591]++; }
            }
            return added;
        }

        public class WcDateRootHook
        {
            public static ActiveNodeBase.CheckResult DateHook(ActiveDreamNode node)
            {
                ActiveNodeBase.CheckResult ea = DateOrig(node);
                if (ea != ActiveNodeBase.CheckResult.kThrowAway) return ea;
                try
                {
                    if (node == null || node.NodeInstance == null || !node.NodeInstance.IsRootNode || node.Owner == null || node.Owner.SimDescription == null) return ea;
                    if (node.Subject != null && node.Subject.mSim == node.Owner) return ea;
                    bool child = node.Owner.SimDescription.ChildOrBelow;
                    if (!child) return ea;
                    bool on = ShortcutOn("wishdateroothh");
                    PatchCounters()[on ? 5589 : 5590]++;
                    return WishContentCore.DateRootWaits(on, true, true, child) ? ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible : ea;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5591]++; return ea; }
            }
            public static ActiveNodeBase.CheckResult DateOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kThrowAway; }  // receives CanGoOnDateCheckFunction

            public static void WorldLoaded(object sender, EventArgs e)
            {
                try { WcDateRootSync(ShortcutOn("wishdateroothh")); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5591]++; }
            }
        }

        // ---- wishschoolgatehh [5593-5595]: 5593 schools assigned before a child's wish setup (switch on), 5594 the same case
        // with the switch off (EA sets up the wishes first), 5595 errors.
        // AgingState.AgeTransitionCompleted, at the toddler -> child age-up of a selectable Sim, calls
        // Sim.SetupManagersOnBecomingChild (the wish setup: the "Is Born" roots complete and their children wait for the next
        // update), then GrantSpecialObjects, whose phone gift sends kInventoryObjectAdded; EventTracker.SendEvent runs every
        // pending wish update at its end, so the roots' children are tested there. Only after that comes AssignSchool. Hidden
        // gates under "Is Born" roots that need the school (HasSchoolCheckFunction, DoHomeworkCheckFunction,
        // GetAnAInSchoolCheckFunction answer kThrowAway with no school) are thrown away for good, and the root is removed
        // once complete. Fix: the school first (SimDescription.AssignSchool, which does nothing for a child that has one, so
        // EA's own call after it changes nothing).
        static readonly uint[] kWcSchoolGates = { 1245164340u, 3927725457u, 3321009569u };  // Stay on the honor role (Child and Teen Lifetime Dreams), Do homework (EP9 lifetime), Get an A (AfterSchoolActivities)
        static readonly FieldInfo sWcSchool = typeof(CareerManager).GetField("mSchool", kWcAll);

        static void ApplyWishSchoolGate()
        {
            Patch(typeof(Sim), "SetupManagersOnBecomingChild", Type.EmptyTypes, typeof(WcSchoolGateHook), "Hook", "Orig");
        }

        // The hook's step before EA's wish setup: a human child with no school gets one (switch on).
        static void WcSchoolFirst(Sim s)
        {
            SimDescription d = s == null ? null : s.SimDescription;
            if (d == null || !d.IsHuman || !d.Child || d.CareerManager == null || d.CareerManager.School != null) return;
            bool on = ShortcutOn("wishschoolgatehh");
            PatchCounters()[on ? 5593 : 5594]++;
            if (WishContentCore.SchoolFirst(on, true, true)) d.AssignSchool();
        }

        // The school gates the manager holds (active or sleeping).
        static int WcCountGates(DreamsAndPromisesManager m)
        {
            int k = 0;
            foreach (ActiveNodeBase n in m.ActiveNodes) { DreamNodeInstanceBase i = n == null ? null : n.GetNodeInstance(); if (i != null && Array.IndexOf(kWcSchoolGates, i.NodeId) >= 0) k++; }
            foreach (ActiveDreamNode n in m.SleepingNodes) { DreamNodeInstanceBase i = n == null ? null : n.GetNodeInstance(); if (i != null && Array.IndexOf(kWcSchoolGates, i.NodeId) >= 0) k++; }
            return k;
        }

        public class WcSchoolGateHook
        {
            public void Hook()
            {
                try { WcSchoolFirst((Sim)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5595]++; }
                Orig();
            }
            public void Orig() { }  // receives Sim.SetupManagersOnBecomingChild
        }

        // ---- wishgeyserrifthh [5606-5608]: 5606 geyser wishes re-armed on kExploredGeyserRift (switch on), 5607 re-armed back
        // on EA's trigger (switch off after an on), 5608 not found / errors. Into the Future's "Explore a Geyser Rift" (tree
        // "Cause and Effect Outcomes") listens on kInteractionSuccess, but its feedback function
        // (ExploreAGeyserRiftFeedbackFunction) passes only for kExploredGeyserRift, the event GeyserRift's explore interaction
        // sends when it succeeds. EventTracker hands a listener only events of its own id, so the wish never completes
        // (docs/923 §17). Fix: the primitive's trigger becomes kExploredGeyserRift and the Sims' active geyser wishes are
        // re-armed on it, at world load and at each check run. Switch off: nothing is written unless an earlier sync with
        // the switch on did; then the trigger goes back to kInteractionSuccess. Household-visible.
        static DreamNodePrimitive sWcGeyserPrim;  // found once (null: not looked yet, or Into the Future not installed)
        static bool sWcGeyserLooked, sWcGeyserPatched;

        static void ApplyWishGeyserRift()
        {
            if (sWcPrimTrigger == null) { AppliedLog().Add("wishgeyserrifthh: not found: DreamNodePrimitive.mTriggerEvent"); return; }
            World.OnWorldLoadFinishedEventHandler -= WcGeyserHook.WorldLoaded;
            World.OnWorldLoadFinishedEventHandler += WcGeyserHook.WorldLoaded;
        }

        static DreamNodePrimitive WcGeyserPrimitive()
        {
            if (sWcGeyserLooked) return sWcGeyserPrim;
            sWcGeyserLooked = true;
            foreach (DreamNodePrimitive p in DreamsAndPromisesManager.sNodePrimitves.Values)
                if (p != null && p.FeedbackFunction != null && p.FeedbackFunction.Method.Name == "ExploreAGeyserRiftFeedbackFunction") { sWcGeyserPrim = p; break; }
            return sWcGeyserPrim;
        }

        // Writes the trigger for the switch and re-arms the Sims' active geyser wishes on it. Returns the wishes re-armed.
        static int WcGeyserSync(bool on)
        {
            DreamNodePrimitive p = WcGeyserPrimitive();
            if (p == null || sWcPrimTrigger == null) return 0;
            int act = WishContentCore.GeyserTriggerAction(on, sWcGeyserPatched, p.TriggerEvent == EventTypeId.kInteractionSuccess, p.TriggerEvent == EventTypeId.kExploredGeyserRift);
            if (act == 0) return 0;
            sWcPrimTrigger.SetValue(p, act == 1 ? EventTypeId.kExploredGeyserRift : EventTypeId.kInteractionSuccess);
            if (act == 1) sWcGeyserPatched = true;
            int n = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                DreamsAndPromisesManager m = s != null ? s.DreamsAndPromisesManager : null;
                if (m == null) continue;
                List<ActiveDreamNode> nodes = new List<ActiveDreamNode>();
                foreach (object o in m.ActiveNodes) { ActiveDreamNode a = o as ActiveDreamNode; if (a != null && a.NodeInstance != null && a.NodeInstance.PrimitiveId == p.Id && !a.IsComplete) nodes.Add(a); }
                foreach (ActiveDreamNode a in nodes) { a.ResetListener(); n++; PatchCounters()[act == 1 ? 5606 : 5607]++; }
            }
            return n;
        }

        public class WcGeyserHook
        {
            public static void WorldLoaded(object sender, EventArgs e)
            {
                try { WcGeyserSync(ShortcutOn("wishgeyserrifthh")); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5608]++; }
            }
        }

        // ---- wishpromisedecayhh [5596-5598]: 5596 follow-ups given the full scale under a promised parent (switch on), 5597
        // the same case with the switch off (EA's decayed value kept), 5598 errors (EA's value kept).
        // ActiveDreamNode.CalculateAdvertisement (its only caller is DreamsAndPromisesManager.ScoreChildren, on a child it has
        // just made) scales the child by lifeTimeWeight = (parent SatisfyTime - parent mTimeActive) / SatisfyTime (the repeat
        // time and repeat timer for a repeatable child) and means to skip that under a promise: `num == 0f || IsPromised`.
        // IsPromised there is the new child's, never true. Update exempts a promised node from its SatisfyTime timeout, so a
        // pinned wish completed after its SatisfactionTime (30 h for "Grow a great/outstanding $plantable", 96 h for "Catch a
        // great/excellent $fish", 48 h for "Make an outstanding or better $meal") gives lifeTimeWeight < 0, an advertisement
        // <= 0, and ScoreChildren drops the follow-up ("Grow a perfect $plantable"). The parent is scored before its
        // OnCompletion and Reset, so its promise still holds there. Fix: a promised parent gives the scale 1, as EA's test meant.
        static readonly FieldInfo sWcTimeActive = typeof(ActiveDreamNode).GetField("mTimeActive", kWcAll);

        static void ApplyWishPromiseDecay()
        {
            Type f = typeof(float).MakeByRefType();
            Patch(typeof(ActiveDreamNode), "CalculateAdvertisement", new Type[] { typeof(ActiveNodeBase), f, f, typeof(ActiveDreamNode.WeightData).MakeByRefType() },
                typeof(WcPromiseDecayHook), "AdHook", "AdOrig");
        }

        public class WcPromiseDecayHook
        {
            public float AdHook(ActiveNodeBase parentNode, out float weight, out float lifeTimeWeight, out ActiveDreamNode.WeightData weightData)
            {
                float ea = AdOrig(parentNode, out weight, out lifeTimeWeight, out weightData);
                try
                {
                    ActiveDreamNode p = parentNode as ActiveDreamNode;
                    if (p == null || !p.IsPromised || weight < 0f || lifeTimeWeight == 1f) return ea;
                    DreamNodeInstance ni = ((ActiveDreamNode)(object)this).NodeInstance;
                    if (ni == null) return ea;
                    bool on = ShortcutOn("wishpromisedecayhh");
                    PatchCounters()[on ? 5596 : 5597]++;
                    float r = WishContentCore.PromisedParentAd(on, true, weight, ni.MinAdvertisement, ni.MaxAdvertisement, lifeTimeWeight, ea);
                    if (on) lifeTimeWeight = 1f;
                    return r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5598]++; return ea; }
            }
            public float AdOrig(ActiveNodeBase parentNode, out float weight, out float lifeTimeWeight, out ActiveDreamNode.WeightData weightData)
            {
                weight = 0f; lifeTimeWeight = 0f; weightData = null; return 0f;  // receives ActiveDreamNode.CalculateAdvertisement
            }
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

        // ---- wishtraitroothh [5560-5563]: 5560 trait roots set to wait for kTraitGained (switch on), 5561 roots completed at
        // a sync because the Sim has the trait (switch on), 5562 roots seen at a sync with the switch off (left as EA), 5563
        // errors. A trait tree starts at a hidden root "Have <X> Trait": at a Sim's setup its check completes it when the Sim
        // has the trait, or leaves it waiting for its primitive's TriggerEvent (kTraitGained) and feedback function. In EA's
        // data four of 93 "Have <X> Trait" primitives have neither (Daredevil, and World Adventures' Adventurous, Disciplined
        // and Photographer's Eye): they wait for kEventNone, so a Sim who gains the trait later (an age-up) never opens the
        // subtree (docs/923 §9). Fix: such a primitive gets kTraitGained and a feedback function that passes when the Sim has
        // the trait: EA's own Have<X>TraitFeedbackFunction where the code has one (Daredevil), else WcTraitRootFeedback,
        // which is EA's HaveTraitFeedbackHelperFunction run through the root's own check; at world load (and at each check run) the
        // waiting roots are re-armed, and a root whose Sim already has the trait completes the way EA's setup completes it
        // (SetDebugComplete kGeneral + SetToUpdate). Switch off: the trigger goes back to kEventNone and the roots are re-armed
        // on it; the trait feedback function stays (on kEventNone it never runs). Household-visible.
        // shortcut: a Sim not in the world at a sync is caught up at the next world load, not when it is instantiated.
        static readonly FieldInfo sWcPrimTrigger = typeof(DreamNodePrimitive).GetField("mTriggerEvent", kWcAll);
        static readonly FieldInfo sWcPrimFeedback = typeof(DreamNodePrimitive).GetField("mFeedbackFunction", kWcAll);
        static List<DreamNodePrimitive> sWcRoots;  // the primitives this fix found (null: not looked yet)
        static List<Delegate> sWcRootFb;            // their feedback functions, same order
        static bool sWcRootPatched;                 // a sync with the switch on has written them

        static void ApplyWishTraitRoot()
        {
            if (sWcPrimTrigger == null || sWcPrimFeedback == null) { AppliedLog().Add("wishtraitroothh: not found: DreamNodePrimitive.mTriggerEvent / mFeedbackFunction"); return; }
            World.OnWorldLoadFinishedEventHandler -= WcRootHook.WorldLoaded;
            World.OnWorldLoadFinishedEventHandler += WcRootHook.WorldLoaded;
        }

        // The trait roots EA's data left without a trigger: named "Have <X> Trait", with a check function and kEventNone.
        // Found once, from the loaded primitives; nothing is written here.
        static List<DreamNodePrimitive> WcRootPrims()
        {
            if (sWcRoots != null) return sWcRoots;
            List<DreamNodePrimitive> found = new List<DreamNodePrimitive>();
            List<Delegate> fbs = new List<Delegate>();
            Type fns = typeof(DreamsAndPromisesDelegateFunctions);
            foreach (DreamNodePrimitive p in DreamsAndPromisesManager.sNodePrimitves.Values)
            {
                if (p == null || p.CheckFunction == null || p.TriggerEvent != EventTypeId.kEventNone || !WishContentCore.IsTraitRootName(p.Name)) continue;
                string trait = WishContentCore.TraitFromCheckName(p.CheckFunction.Method.Name);
                MethodInfo mi = trait == null ? null : fns.GetMethod("Have" + trait + "TraitFeedbackFunction", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                Delegate fb = mi != null ? Delegate.CreateDelegate(typeof(DreamsAndPromisesFeedbackFunctionDelegate), null, mi)  // static, as EA binds it by name
                    : new DreamsAndPromisesFeedbackFunctionDelegate(WcTraitRootFeedback);
                found.Add(p);
                fbs.Add(fb);
            }
            sWcRootFb = fbs;
            return sWcRoots = found;
        }

        // Switch on: the found primitives get kTraitGained and their trait's feedback function, and every waiting root in the
        // world is re-armed (or completed, when its Sim has the trait). Switch off: nothing is written unless an earlier sync
        // with the switch on did; then the trigger goes back to kEventNone (the feedback function stays: it never runs on
        // kEventNone) and the roots are re-armed on it. Returns roots re-armed, roots completed, roots seen with the switch off.
        static int[] WcRootSync(bool on)
        {
            int[] r = new int[3];
            List<DreamNodePrimitive> prims = WcRootPrims();
            if (prims.Count == 0) return r;
            Dictionary<uint, bool> ids = new Dictionary<uint, bool>();
            for (int i = 0; i < prims.Count; i++)
            {
                ids[prims[i].Id] = true;
                if (on) { sWcPrimFeedback.SetValue(prims[i], sWcRootFb[i]); sWcPrimTrigger.SetValue(prims[i], EventTypeId.kTraitGained); }
                else if (sWcRootPatched) sWcPrimTrigger.SetValue(prims[i], EventTypeId.kEventNone);
            }
            if (on) sWcRootPatched = true;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                DreamsAndPromisesManager m = s != null ? s.DreamsAndPromisesManager : null;
                if (m == null) continue;
                List<ActiveDreamNode> roots = new List<ActiveDreamNode>();
                foreach (object o in m.ActiveNodes) { ActiveDreamNode n = o as ActiveDreamNode; if (n != null && n.NodeInstance != null && ids.ContainsKey(n.NodeInstance.PrimitiveId) && !n.IsComplete) roots.Add(n); }
                foreach (ActiveDreamNode n in roots)
                {
                    try
                    {
                        int act = WishContentCore.TraitRootAction(on, n.RunCheckFunction() == ActiveNodeBase.CheckResult.kAutoSatisfy);
                        if (act == 0) { if (sWcRootPatched) n.ResetListener(); r[2]++; PatchCounters()[5562]++; }
                        else if (act == 1) { n.ResetListener(); r[0]++; PatchCounters()[5560]++; }
                        else { n.SetDebugComplete(ActiveDreamNode.DebugCompleteReasons.kGeneral); m.SetToUpdate(true, false); r[1]++; PatchCounters()[5561]++; }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[5563]++; }
                }
            }
            return r;
        }

        // The gain test: the first instantiated Sim with a waiting root of the primitive whose check is `check` that accepts the
        // trait. A Sim at its trait cap has one ordinary trait taken off for the test and put back after. tested: a Sim took
        // the trait; completed: that root completed on the trait's kTraitGained.
        static string WcGainTest(Sims3.Gameplay.ActorSystems.TraitNames trait, string check, out bool tested, out bool completed)
        {
            tested = completed = false;
            uint prim = 0;
            foreach (DreamNodePrimitive p in DreamsAndPromisesManager.sNodePrimitves.Values)
                if (p != null && p.CheckFunction != null && p.CheckFunction.Method.Name == check) { prim = p.Id; break; }
            if (prim == 0) return trait + ": no primitive with " + check;
            int tried = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                DreamsAndPromisesManager m = s != null ? s.DreamsAndPromisesManager : null;
                if (m == null || s.TraitManager == null || s.TraitManager.HasElement(trait)) continue;
                ActiveDreamNode root = null;
                foreach (object o in m.ActiveNodes) { ActiveDreamNode n = o as ActiveDreamNode; if (n != null && n.NodeInstance != null && n.NodeInstance.PrimitiveId == prim && !n.IsComplete) { root = n; break; } }
                if (root == null) continue;
                tried++;
                Sims3.Gameplay.ActorSystems.Trait spare = null;
                sWcProbeHits = 0;
                int keep0 = PatchCounters()[3525], keepOff0 = PatchCounters()[3526];
                EventListener probe = EventTracker.AddListener(EventTypeId.kTraitGained, WcProbe, s);
                WcWrap(root);
                if (!s.TraitManager.AddElement(trait))
                {
                    // at the cap (or a conflicting trait): free a slot with an ordinary trait, put it back if that does not help
                    foreach (Sims3.Gameplay.ActorSystems.Trait t in s.TraitManager.List) if (t != null && !t.IsReward && t.CasGroup != TraitGroup.None) { spare = t; break; }
                    if (spare == null) { EventTracker.RemoveListener(probe); WcUnwrap(); continue; }
                    s.TraitManager.RemoveElement(spare.Guid);
                    if (!s.TraitManager.AddElement(trait)) { s.TraitManager.AddElement(spare.Guid); EventTracker.RemoveListener(probe); WcUnwrap(); continue; }
                }
                tested = true;
                // Completion is read where EA decides it: AddElement's kTraitGained reaches the root's listener (wrapped for the
                // test) inside SendEvent, and an answer of Remove is EA's completion (RunFeedbackFunction sets the completion
                // event and hands the node to the manager). The root's state cannot be read after: the manager processes the
                // completion in the same SendEvent and a repeatable root is reset at once, with a new listener (1208i).
                int callsA = sWcRootCalls;
                string lastA = sWcRootLast;
                completed = (callsA > 0 && lastA == "Remove") || WcRootDone(m, root);
                FieldInfo lfNow = typeof(ActiveDreamNode).GetField("mEventListener", kWcAll);
                bool replaced = lfNow != null && sWcWrapDl != null && !ReferenceEquals(lfNow.GetValue(root), sWcWrapDl);
                string why = "EA's dispatch called the root's listener " + callsA + " times (answer " + lastA + ", kTraitGained events at the Sim "
                    + sWcProbeHits + "), root repeatable " + root.IsRepeatable + ", listener replaced after " + replaced
                    + ", feedback throws kept (wishfeedbackkeep 3525) +" + (PatchCounters()[3525] - keep0) + ", passed on +" + (PatchCounters()[3526] - keepOff0)
                    + (completed ? "" : "; " + WcTrackerState(s) + "; " + WcGainWhy(s, root, sWcProbeHits));
                bool active = false;
                foreach (object o in m.ActiveNodes) if (o == root) { active = true; break; }
                EventTracker.RemoveListener(probe); WcUnwrap();
                s.TraitManager.RemoveElement(trait);
                if (spare != null) s.TraitManager.AddElement(spare.Guid);
                return trait + " given to " + s.SimDescription.FullName + (spare != null ? " (" + spare.Guid + " off for the test)" : "") + ", " + tried + " Sims tried: its waiting root completed=" + completed + " (IsComplete " + root.IsComplete + ", still active " + active + "; " + why + ")";
            }
            return trait + ": no Sim with a waiting root took the trait (" + tried + " tried)";
        }

        // Gain-test wrap: the root's own listener delegate (DelegateListener.mProcessEvent) is wrapped for the test, to see
        // whether EventTracker's dispatch calls it and what it answers; put back right after.
        static DelegateListener sWcWrapDl;
        static ProcessEventDelegate sWcWrapOrig;
        static int sWcRootCalls;
        static string sWcRootLast = "none";
        static void WcWrap(ActiveDreamNode root)
        {
            sWcRootCalls = 0; sWcRootLast = "none"; sWcWrapDl = null; sWcWrapOrig = null;
            FieldInfo lf = typeof(ActiveDreamNode).GetField("mEventListener", kWcAll);
            FieldInfo pf = typeof(DelegateListener).GetField("mProcessEvent", kWcAll);
            DelegateListener dl = lf == null ? null : lf.GetValue(root) as DelegateListener;
            ProcessEventDelegate orig = dl == null || pf == null ? null : pf.GetValue(dl) as ProcessEventDelegate;
            if (orig == null) { sWcRootLast = dl == null ? "no DelegateListener" : "no mProcessEvent"; return; }
            sWcWrapDl = dl; sWcWrapOrig = orig;
            pf.SetValue(dl, new ProcessEventDelegate(delegate (Event e)
            {
                sWcRootCalls++;
                try { ListenerAction a = orig(e); sWcRootLast = a.ToString(); return a; }
                catch (Exception ex) { sWcRootLast = "threw " + ex.GetType().Name + ": " + ex.Message; throw; }
            }));
        }
        static void WcUnwrap()
        {
            FieldInfo pf = typeof(DelegateListener).GetField("mProcessEvent", kWcAll);
            if (sWcWrapDl != null && sWcWrapOrig != null && pf != null) pf.SetValue(sWcWrapDl, sWcWrapOrig);
            sWcWrapDl = null; sWcWrapOrig = null;
        }
        // EventTracker's dispatch state: lists being dispatched (mActiveList) and removals it still holds back (mRemoveList).
        static string WcTrackerState(Sim s)
        {
            try
            {
                EventTracker t = EventTracker.Instance;
                if (t == null) return "no tracker";
                FieldInfo af = typeof(EventTracker).GetField("mActiveList", kWcAll), rf = typeof(EventTracker).GetField("mRemoveList", kWcAll), mf = typeof(EventTracker).GetField("mListeners", kWcAll);
                IEnumerable act = af == null ? null : af.GetValue(t) as IEnumerable;
                ICollection rem = rf == null ? null : rf.GetValue(t) as ICollection;
                IDictionary byId = mf == null ? null : mf.GetValue(t) as IDictionary;
                IDictionary byKey = byId != null && byId.Contains((ulong)EventTypeId.kTraitGained) ? byId[(ulong)EventTypeId.kTraitGained] as IDictionary : null;
                object simList = byKey != null && byKey.Contains(s.ObjectId.Value) ? byKey[s.ObjectId.Value] : null;
                int n = 0, mine = 0;
                if (act != null) foreach (object o in act) { n++; if (o == simList) mine++; }
                return "tracker: lists in dispatch " + n + " (the Sim's kTraitGained list " + mine + " times), removals held " + (rem == null ? 0 : rem.Count)
                    + ", the Sim's kTraitGained listeners " + (simList is ICollection ? ((ICollection)simList).Count.ToString() : "none");
            }
            catch (Exception ex) { return "tracker: " + ex.GetType().Name; }
        }

        static bool WcRootDone(DreamsAndPromisesManager m, ActiveDreamNode root)
        {
            bool active = false;
            foreach (object o in m.ActiveNodes) if (o == root) { active = true; break; }
            return root.IsComplete || root.CompletionEvent != null || !active;
        }

        // Gain-test probe: a listener on kTraitGained for the test Sim counts the events that reach the Sim's key.
        static int sWcProbeHits;
        static ListenerAction WcProbe(Event e) { sWcProbeHits++; return ListenerAction.Keep; }

        // Why a waiting root did or did not take the event: its listener (event, registered in EventTracker under its key),
        // what its own check and feedback say now, and how many kTraitGained events reached the Sim (the probe).
        static string WcGainWhy(Sim s, ActiveDreamNode root, int probeHits)
        {
            try
            {
                FieldInfo lf = typeof(ActiveDreamNode).GetField("mEventListener", kWcAll);
                EventListener l = lf == null ? null : lf.GetValue(root) as EventListener;
                string reg = "?";
                FieldInfo mf = typeof(EventTracker).GetField("mListeners", kWcAll);
                IDictionary byId = mf == null || EventTracker.Instance == null ? null : mf.GetValue(EventTracker.Instance) as IDictionary;
                if (l != null && byId != null)
                {
                    IDictionary byKey = byId.Contains((ulong)l.EventId) ? byId[(ulong)l.EventId] as IDictionary : null;
                    IList list = byKey != null && byKey.Contains(l.Key) ? byKey[l.Key] as IList : null;
                    reg = list == null ? "no list" : list.Contains(l).ToString();
                }
                string fb = "?", wrap = "?", run = "?";
                DreamNodeInstance ni = root.NodeInstance;
                Event ev = new Event(EventTypeId.kTraitGained, s);
                try { FeedbackResult r = ni.FeedbackFunction(ev, root); fb = r == null ? "null" : r.Result.ToString(); }
                catch (Exception ex) { fb = "threw " + ex.GetType().Name; }
                // EA's wrapper (sFeedbackWrapper) through its public entry point, then the listener body the way
                // EventTracker.ProcessEvent calls it (Remove = the root completes)
                try { wrap = root.RunStandaloneFeedbackFunction(ev).ToString(); }
                catch (Exception ex) { wrap = "threw " + ex.GetType().Name; }
                try { run = l == null ? "no listener" : l.ProcessEvent(ev).ToString(); }
                catch (Exception ex) { run = "threw " + ex.GetType().Name + (ex.InnerException != null ? "/" + ex.InnerException.GetType().Name : ""); }
                return "listener " + (l == null ? "none" : l.EventId + " key " + l.Key + " (Sim " + s.ObjectId.Value + ") registered " + reg)
                    + ", check " + (ni != null && ni.CheckFunction != null ? ni.CheckFunction(root).ToString() : "?") + ", feedback " + fb
                    + ", wrapper " + wrap + ", listener body " + run + ", owner " + (root.Owner == s ? "this Sim" : root.Owner == null ? "null" : "another Sim object")
                    + ", kTraitGained events at the Sim " + probeHits;
            }
            catch (Exception ex) { return "why: " + ex.GetType().Name; }
        }

        // EA's HaveTraitFeedbackHelperFunction for a root whose trait has no Have<X>TraitFeedbackFunction: passes when the
        // root's own check (HaveTraitHelperFunction for its trait) says the Sim has the trait.
        static FeedbackResult WcTraitRootFeedback(Event e, ActiveDreamNode node)
        {
            return new FeedbackResult(node != null && node.NodeInstance != null && node.NodeInstance.CheckFunction != null
                && node.NodeInstance.CheckFunction(node) == ActiveNodeBase.CheckResult.kAutoSatisfy);
        }

        public class WcRootHook
        {
            public static void WorldLoaded(object sender, EventArgs e)
            {
                try { WcRootSync(ShortcutOn("wishtraitroothh")); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5563]++; }
                try { WcNurturingSync(ShortcutOn("wishnurturinghh")); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5566]++; }
                try { WcLearnSkillSync(ShortcutOn("wishlearnskillhh")); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5612]++; }
                try { WcNoListSync(ShortcutOn("wishnolisthh")); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5615]++; }
            }
        }

        // ---- wishnurturinghh [5564-5566]: 5564 trait entries put to Nurturing (switch on), 5565 put back to Perceptive (switch
        // off, after an on), 5566 entries not found / errors. EA's "Trait - Nurturing" tree (Generations) hangs under "Have
        // Nurturing Trait", and its three wishes (Learn Cooking, Learn Charisma, Join the Daycare career) each require
        // Perceptive, an Ambitions trait with no tie to them; no other trait tree asks every wish for a second trait. A
        // Nurturing Sim who is not also Perceptive gets none of its tree's wishes (docs/923 §10). Fix: the entry names
        // Nurturing, the trait its tree is about (the root already requires it). The instances are the ones EA scores
        // (DreamsAndPromisesManager.GetNodeInstance, as ActiveDreamNode.SetupNodeInstance finds them). Switch off: nothing is
        // written unless an earlier on changed them; then they go back to Perceptive. Household-visible.
        const ulong kWcNurturingTree = 0xE6061062CA07D31EUL;
        static readonly uint[] kWcNurturingNodes = { 3599321090u, 1756314376u, 1347892204u };  // Learn Cooking, Learn Charisma, Join Daycare
        static readonly FieldInfo sWcTraitList = typeof(DreamNodeInstance).GetField("mTraitsList", kWcAll);
        static bool sWcNurturingDone;  // an on-sync changed the entries

        // Returns entries changed by this sync.
        static int WcNurturingSync(bool on)
        {
            int changed = 0;
            foreach (uint id in kWcNurturingNodes)
            {
                IList l = WcTraitEntries(kWcNurturingTree, id);
                if (l == null || l.Count != 1) { PatchCounters()[5566]++; continue; }
                DreamNodeInstance.TraitInfo t = (DreamNodeInstance.TraitInfo)l[0];
                int act = WishContentCore.TraitEntryAction(on, sWcNurturingDone, t.Required, t.Excluded, t.Trait == Sims3.Gameplay.ActorSystems.TraitNames.Perceptive, t.Trait == Sims3.Gameplay.ActorSystems.TraitNames.Nurturing);
                if (act == 0) continue;
                t.Trait = act == 1 ? Sims3.Gameplay.ActorSystems.TraitNames.Nurturing : Sims3.Gameplay.ActorSystems.TraitNames.Perceptive;
                l[0] = t;
                changed++;
                PatchCounters()[act == 1 ? 5564 : 5565]++;
            }
            if (on && changed > 0) sWcNurturingDone = true;
            return changed;
        }

        // The trait list EA scores for a tree's node; null when the node or the field is not there.
        static IList WcTraitEntries(ulong tree, uint node)
        {
            DreamNodeInstance n = DreamsAndPromisesManager.GetNodeInstance(node, tree) as DreamNodeInstance;
            return n == null || sWcTraitList == null ? null : sWcTraitList.GetValue(n) as IList;
        }

        static string WcTraitText(IList l)
        {
            if (l == null) return "(not found)";
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            foreach (object o in l) { DreamNodeInstance.TraitInfo t = (DreamNodeInstance.TraitInfo)o; b.Append(t.Trait).Append(t.Required ? "+" : t.Excluded ? "-" : "").Append(' '); }
            return b.ToString().Trim();
        }

        // ---- wishlearnskillhh [5610-5612]: 5610 skill zero checks cleared (switch on), 5611 put back (switch off, after an on),
        // 5612 nodes not found / errors. Ten trait-tree "Learn $skill" wishes (primitive 2707355146: Athletic, Handy,
        // Charismatic, Artistic x5, Angler, Savvy Sculptor) carry a skill zero check with the range 0..0, which EA's
        // SkillScoreHelper passes only for a listed skill at level 1 or more. Their own check, LearnSkillCheckFunction, throws
        // the wish away once the Sim has the skill it teaches at level 1 (SkillManager.IsPlayerVisible). Eight list Handiness
        // whatever skill they teach; Handy's and Savvy Sculptor's list the skill they teach, so no Sim passes both gates and
        // those two are never offered (docs/923 §18). Fix: the skill zero check is cleared; the check function still offers
        // the wish only before the skill is learned. Household-visible.
        static readonly ulong[] kWcLearnTrees = { 0x4AD07D5FAFC085B3UL, 0xFAD58DC5241BC2D1UL, 0x9BF1F389CFAD814FUL, 0xDBF2101074A577B9UL,
            0x05AA8CAA71A42B70UL, 0x05AA8CAA71A42B70UL, 0x05AA8CAA71A42B70UL, 0x05AA8CAA71A42B70UL, 0x05AA8CAA71A42B70UL, 0x5806F34294447E64UL };
        static readonly uint[] kWcLearnNodes = { 1571047158u, 3652729251u, 2245150994u, 948547589u, 97539526u, 1362087763u, 1740182230u,
            2378619820u, 3385330815u, 1130280721u };  // Savvy Sculptor, Athletic, Handy, Charismatic, Artistic x5, Angler
        const int kWcZcSkills = 8, kWcZcCareers = 0x10;  // DreamNodeInstance.ZeroCheckExclusionFlags
        static readonly FieldInfo sWcZeroFlags = typeof(DreamNodeInstance).GetField("mZeroCheckFlags", kWcAll);
        static bool sWcLearnDone;  // an on-sync changed a node

        static int WcZeroFlags(DreamNodeInstance n) { return Convert.ToInt32(sWcZeroFlags.GetValue(n)); }
        static void WcSetZeroFlags(DreamNodeInstance n, int v) { sWcZeroFlags.SetValue(n, Enum.ToObject(sWcZeroFlags.FieldType, v)); }

        // Returns nodes changed by this sync.
        static int WcLearnSkillSync(bool on)
        {
            int changed = 0;
            for (int i = 0; i < kWcLearnNodes.Length; i++)
            {
                DreamNodeInstance n = DreamsAndPromisesManager.GetNodeInstance(kWcLearnNodes[i], kWcLearnTrees[i]) as DreamNodeInstance;
                if (n == null || sWcZeroFlags == null || n.PrimitiveId != 2707355146u) { PatchCounters()[5612]++; continue; }
                int f = WcZeroFlags(n);
                int act = WishContentCore.DataAction(on, sWcLearnDone, (f & kWcZcSkills) != 0, (f & kWcZcSkills) == 0);
                if (act == 0) continue;
                WcSetZeroFlags(n, act == 1 ? f & ~kWcZcSkills : f | kWcZcSkills);
                changed++;
                PatchCounters()[act == 1 ? 5610 : 5611]++;
            }
            if (on && changed > 0) sWcLearnDone = true;
            return changed;
        }

        // ---- wishnolisthh [5613-5615]: 5613 nodes fixed (switch on), 5614 put back (switch off, after an on), 5615 nodes not
        // found / errors. Seven wishes score a skill or a career with no list and no inherit, so EA's SkillScore or CareerScore is
        // always 0: with a zero check the wish is never offered, with only a weight its advertisement stays at its minimum, 0
        // here, and ScoreChildren drops it (docs/923 §19). Each gets what its own data shows was meant:
        //   Mixology Advancement "Master $skill" (9..8, zero check): inherit the skill, as the tree's other skill wishes do;
        //   France Visit "Catch a $fish" (4..4, zero check): list Fishing;
        //   Couch Potato's and Sickness and Allergies' "Call In Sick" (career 1..1, zero check: a job at level 1 or more): list
        //     every job (OccupationNames but Undefined);
        //   Cooking Use's and Cooking Advancement's "Join $career" (Culinary, career weight 100, 10..1): the career weight goes
        //     to 0 (no list can say "no job or a low level"; EA's JoinACareerCheckFunction already offers it only to a Sim not
        //     in the career);
        //   In Band "Do Sweet Move at Gig": the career zero check is cleared. The same 5..10 range sits on its skill zero check
        //     over the four band instruments, and EA's sweet move needs an instrument at kMinLevelForAvailability 5.
        // Left as EA: Cooking Advancement's "Null Dream" (a null node, never offered). Household-visible.
        const int kWcNlInherit = 0, kWcNlFishing = 1, kWcNlAnyJob = 2, kWcNlNoCareerWeight = 3, kWcNlNoCareerZc = 4;
        static readonly ulong[] kWcNlTrees = { 0x58E5CB2C54A6E515UL, 0xD4E9C9ED28505E05UL, 0x1AF37A00BB46249EUL, 0x673B50C92C5AD97DUL,
            0x4A5C0BB761B61DB2UL, 0xCF8FF88F3A5B83B1UL, 0xDD1EF34ECF2ACF29UL };
        static readonly uint[] kWcNlNodes = { 4039344678u, 2125545668u, 3823564927u, 2785119286u, 1812364801u, 542708616u, 3029483594u };
        static readonly int[] kWcNlKind = { kWcNlInherit, kWcNlFishing, kWcNlAnyJob, kWcNlAnyJob, kWcNlNoCareerWeight, kWcNlNoCareerWeight, kWcNlNoCareerZc };
        static readonly FieldInfo sWcNiFlags = typeof(DreamNodeInstance).GetField("mFlags", kWcAll);
        static readonly FieldInfo sWcSkillList = typeof(DreamNodeInstance).GetField("mSkillsList", kWcAll);
        static readonly FieldInfo sWcCareerList = typeof(DreamNodeInstance).GetField("mCareersList", kWcAll);
        static readonly FieldInfo sWcCareerWeight = typeof(DreamNodeInstance).GetField("mCareersWeight", kWcAll);
        static List<Sims3.Gameplay.Skills.SkillNames> sWcFishingList;
        static List<OccupationNames> sWcAnyJob;
        static bool sWcNoListDone;  // an on-sync changed a node

        static string WcNoListMissing()
        {
            return sWcNiFlags == null || sWcSkillList == null || sWcCareerList == null || sWcCareerWeight == null || sWcZeroFlags == null
                ? "DreamNodeInstance.mFlags / mSkillsList / mCareersList / mCareersWeight / mZeroCheckFlags" : "";
        }

        // 1 the node holds EA's value, 2 ours, 0 neither (another mod's: left alone).
        static int WcNoListState(DreamNodeInstance n, int kind)
        {
            switch (kind)
            {
                case kWcNlInherit: return (Convert.ToInt32(sWcNiFlags.GetValue(n)) & 8) == 0 ? 1 : 2;  // FlagsField.InheritsSkill
                case kWcNlFishing: { object l = sWcSkillList.GetValue(n); return l == null ? 1 : (l == (object)sWcFishingList ? 2 : 0); }
                case kWcNlAnyJob: { object l = sWcCareerList.GetValue(n); return l == null ? 1 : (l == (object)sWcAnyJob ? 2 : 0); }
                case kWcNlNoCareerWeight: { int w = Convert.ToInt32(sWcCareerWeight.GetValue(n)); return w == 100 ? 1 : (w == 0 ? 2 : 0); }
                default: return (WcZeroFlags(n) & kWcZcCareers) != 0 ? 1 : 2;
            }
        }

        static void WcNoListWrite(DreamNodeInstance n, int kind, bool fix)
        {
            switch (kind)
            {
                case kWcNlInherit: { int f = Convert.ToInt32(sWcNiFlags.GetValue(n)); sWcNiFlags.SetValue(n, Enum.ToObject(sWcNiFlags.FieldType, fix ? f | 8 : f & ~8)); break; }
                case kWcNlFishing: sWcSkillList.SetValue(n, fix ? sWcFishingList : null); break;
                case kWcNlAnyJob: sWcCareerList.SetValue(n, fix ? sWcAnyJob : null); break;
                case kWcNlNoCareerWeight: sWcCareerWeight.SetValue(n, (byte)(fix ? 0 : 100)); break;
                default: { int f = WcZeroFlags(n); WcSetZeroFlags(n, fix ? f & ~kWcZcCareers : f | kWcZcCareers); break; }
            }
        }

        // Returns nodes changed by this sync.
        static int WcNoListSync(bool on)
        {
            if (WcNoListMissing().Length > 0) { PatchCounters()[5615]++; return 0; }
            if (sWcFishingList == null) { sWcFishingList = new List<Sims3.Gameplay.Skills.SkillNames>(); sWcFishingList.Add(Sims3.Gameplay.Skills.SkillNames.Fishing); }
            if (sWcAnyJob == null)
            {
                sWcAnyJob = new List<OccupationNames>();
                foreach (OccupationNames o in Enum.GetValues(typeof(OccupationNames))) if (o != OccupationNames.Undefined) sWcAnyJob.Add(o);
            }
            int changed = 0;
            for (int i = 0; i < kWcNlNodes.Length; i++)
            {
                DreamNodeInstance n = DreamsAndPromisesManager.GetNodeInstance(kWcNlNodes[i], kWcNlTrees[i]) as DreamNodeInstance;
                if (n == null) { PatchCounters()[5615]++; continue; }
                int st = WcNoListState(n, kWcNlKind[i]);
                int act = WishContentCore.DataAction(on, sWcNoListDone, st == 1, st == 2);
                if (act == 0) continue;
                WcNoListWrite(n, kWcNlKind[i], act == 1);
                changed++;
                PatchCounters()[act == 1 ? 5613 : 5614]++;
            }
            if (on && changed > 0) sWcNoListDone = true;
            return changed;
        }

        // WishLearnSkillCheck: syncs the ten nodes to the switch (the same sync as at world load) and reads their zero checks
        // back from the instances EA scores. Off: each has the skill zero check (BROKEN). On: none has (FIXED).
        //   Control: Book Worm's "Write a novel" (1455236455) keeps its Writing zero check (EA's "has the skill", left as EA).
        public static object WishLearnSkillCheck(string what)
        {
            string miss = sWcZeroFlags == null ? "DreamNodeInstance.mZeroCheckFlags" : "";
            string counters = B582Counters("wishlearnskillhh", 5610, new[] { "skill zero checks cleared", "put back", "not found / errors" }, miss);
            if (what == "result") return counters;
            if (what != "run") return "wishlearnskillhh <run|result>";
            bool on = ShortcutOn("wishlearnskillhh");
            if (miss.Length > 0) return B582Line("wishlearnskillhh", on, "Learn wishes", false, "members missing", false, miss, counters);
            int changed = WcLearnSkillSync(on), found = 0, gated = 0;
            for (int i = 0; i < kWcLearnNodes.Length; i++)
            {
                DreamNodeInstance n = DreamsAndPromisesManager.GetNodeInstance(kWcLearnNodes[i], kWcLearnTrees[i]) as DreamNodeInstance;
                if (n == null) continue;
                found++;
                if (n.ZeroSkillsExclusionCheck) gated++;
            }
            DreamNodeInstance ctl = DreamsAndPromisesManager.GetNodeInstance(1455236455u, 0x988C11CD92058927UL) as DreamNodeInstance;
            return B582Line("wishlearnskillhh", on, "trait Learn wishes found " + found + " of " + kWcLearnNodes.Length + ", with the skill zero check "
                + gated + " (this sync changed " + changed + ")", found == kWcLearnNodes.Length && gated == 0,
                "Book Worm Write a novel skill zero check " + (ctl == null ? "not found" : ctl.ZeroSkillsExclusionCheck.ToString()),
                ctl != null && ctl.ZeroSkillsExclusionCheck, miss, counters);
        }

        // WishNoListCheck: syncs the seven nodes to the switch and reads each back: EA (BROKEN, off) or fixed (FIXED, on).
        //   Control: Mixology Advancement's "Improve at $skill" (523538591) still inherits its skill (EA's, untouched).
        public static object WishNoListCheck(string what)
        {
            string miss = WcNoListMissing();
            string counters = B582Counters("wishnolisthh", 5613, new[] { "nodes fixed", "put back", "not found / errors" }, miss);
            if (what == "result") return counters;
            if (what != "run") return "wishnolisthh <run|result>";
            bool on = ShortcutOn("wishnolisthh");
            if (miss.Length > 0) return B582Line("wishnolisthh", on, "no-list wishes", false, "members missing", false, miss, counters);
            int changed = WcNoListSync(on), found = 0, ours = 0;
            System.Text.StringBuilder s = new System.Text.StringBuilder();
            for (int i = 0; i < kWcNlNodes.Length; i++)
            {
                DreamNodeInstance n = DreamsAndPromisesManager.GetNodeInstance(kWcNlNodes[i], kWcNlTrees[i]) as DreamNodeInstance;
                if (n == null) { s.Append(kWcNlNodes[i]).Append(" not found; "); continue; }
                found++;
                int st = WcNoListState(n, kWcNlKind[i]);
                if (st == 2) ours++;
                s.Append(kWcNlNodes[i]).Append(st == 1 ? " EA" : st == 2 ? " fixed" : " other").Append("; ");
            }
            DreamNodeInstance ctl = DreamsAndPromisesManager.GetNodeInstance(523538591u, 0x58E5CB2C54A6E515UL) as DreamNodeInstance;
            return B582Line("wishnolisthh", on, "no-list wishes found " + found + " of " + kWcNlNodes.Length + ", fixed " + ours + " (" + s
                + "this sync changed " + changed + ")", found == kWcNlNodes.Length && ours == kWcNlNodes.Length,
                "Mixology Improve at $skill inherits " + (ctl == null ? "not found" : ctl.InheritsSkill.ToString()), ctl != null && ctl.InheritsSkill, miss, counters);
        }

        // WishContentLiveCheck: every switch's live path (hooks swapped in, reflection handles usable) and the counters 5520-5540, 5544-5546, 5560-5577, 5589-5598, 5606-5608, 5610-5615.
        public static object WishContentLiveCheck(string what)
        {
            string[] names = { "wishlikingempty", "wishfortunebranch", "wishfightwinner", "wishcaninelittle", "wishfashionadvice", "wishgolfrange", "wishlifetimeload", "wishmealsubject", "wishtraitroothh", "wishnurturinghh", "wishphotosalehh", "wishfullmoonhh", "wishpetgatehh", "wishdateroothh", "wishschoolgatehh", "wishpromisedecayhh", "wishgeyserrifthh", "wishlearnskillhh", "wishnolisthh" };
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            bool ok = true;
            foreach (string n in names)
            {
                string live = CkLive(n);
                if (live.Length > 0) ok = false;
                b.Append(n).Append(" (switch ").Append(ShortcutOn(n) ? "on" : "off").Append(live.Length == 0 ? ") live" : ") NOT LIVE: " + live).Append("; ");
            }
            int[] c = PatchCounters();
            b.Append("counters 5520-5540, 5544-5546, 5560-5577, 5589-5598, 5606-5608, 5610-5615:");
            for (int i = 5520; i <= 5546; i++) if (i <= 5540 || i >= 5544) b.Append(' ').Append(c[i]);
            for (int i = 5560; i <= 5577; i++) b.Append(' ').Append(c[i]);
            for (int i = 5589; i <= 5598; i++) b.Append(' ').Append(c[i]);
            for (int i = 5606; i <= 5608; i++) b.Append(' ').Append(c[i]);
            for (int i = 5610; i <= 5615; i++) b.Append(' ').Append(c[i]);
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

        // WishTraitRootCheck: lists the trait roots EA's data left without a trigger and syncs them to the switch (the same
        // sync as at world load). Switch off: their trigger is kEventNone (BROKEN: a Sim who gains the trait never opens the
        // tree). On: kTraitGained with a trait feedback function, EA's or WcTraitRootFeedback (FIXED).
        //   Control: "Have Evil Trait" keeps EA's kTraitGained and HaveEvilTraitFeedbackFunction either way.
        public static object WishTraitRootCheck(string what)
        {
            string miss = sWcPrimTrigger == null || sWcPrimFeedback == null ? "DreamNodePrimitive.mTriggerEvent / mFeedbackFunction" : "";
            string counters = B582Counters("wishtraitroothh", 5560, new[] { "roots re-armed on kTraitGained", "roots completed (the Sim has the trait)", "roots left as EA (switch off)", "errors" }, miss);
            if (what == "result") return counters;
            if (what != "run" && what != "gain") return "wishtraitroothh <run|gain|result>";
            bool on = ShortcutOn("wishtraitroothh");
            if (miss.Length > 0) return B582Line("wishtraitroothh", on, "trait roots", false, "members missing", false, miss, counters);
            int[] r = WcRootSync(on);
            if (what == "gain")
            {
                // A Sim whose Daredevil root waits gains the trait (EA's TraitManager.AddElement sends kTraitGained), and the
                // root is read back: completed means the tree opened. The trait is taken off again; the opened tree stays
                // (a test session is not saved). Control: the same for Evil, whose primitive has EA's trigger.
                bool dTested, dare, eTested, evilDone;
                string d = WcGainTest(Sims3.Gameplay.ActorSystems.TraitNames.Daredevil, "HaveDaredevilTraitCheckFunction", out dTested, out dare);
                string ev = WcGainTest(Sims3.Gameplay.ActorSystems.TraitNames.Evil, "HaveEvilTraitCheckFunction", out eTested, out evilDone);
                // an untested Daredevil case is no BROKEN: it fails the controls
                return B582Line("wishtraitroothh", on, "gain test: " + d, dare, "gain test: " + ev, dTested && eTested && evilDone, miss, counters);
            }
            List<DreamNodePrimitive> prims = WcRootPrims();
            System.Text.StringBuilder names = new System.Text.StringBuilder();
            bool fixedNow = prims.Count > 0;
            foreach (DreamNodePrimitive p in prims)
            {
                string fb = p.FeedbackFunction != null ? p.FeedbackFunction.Method.Name : "none";
                names.Append(p.Name).Append(" (").Append(p.TriggerEvent).Append(", ").Append(fb).Append("); ");
                if (p.TriggerEvent != EventTypeId.kTraitGained || (fb != "WcTraitRootFeedback" && !fb.EndsWith("TraitFeedbackFunction"))) fixedNow = false;
            }
            DreamNodePrimitive evil = null;
            foreach (DreamNodePrimitive p in DreamsAndPromisesManager.sNodePrimitves.Values)
                if (p != null && p.CheckFunction != null && p.CheckFunction.Method.Name == "HaveEvilTraitCheckFunction") { evil = p; break; }
            bool controls = evil != null && evil.TriggerEvent == EventTypeId.kTraitGained && evil.FeedbackFunction != null && evil.FeedbackFunction.Method.Name == "HaveEvilTraitFeedbackFunction";
            return B582Line("wishtraitroothh", on, "trait roots (" + prims.Count + " without a trigger in EA's data: " + names + "this sync: re-armed " + r[0]
                + ", completed " + r[1] + ", left as EA " + r[2] + ")", fixedNow, "Have Evil Trait keeps " + (evil == null ? "(not found)" : evil.TriggerEvent + " / " + (evil.FeedbackFunction != null ? evil.FeedbackFunction.Method.Name : "none")), controls, miss, counters);
        }

        // WishNurturingCheck: syncs the three entries to the switch (the same sync as at world load) and reads them back from
        // the instances EA scores. Off: Perceptive required (BROKEN: a Nurturing Sim needs Perceptive too). On: Nurturing.
        //   Control: a Diva-tree purchase wish that requires Snob (left as EA, docs/923 "Checked and left out") keeps Snob.
        public static object WishNurturingCheck(string what)
        {
            string miss = sWcTraitList == null ? "DreamNodeInstance.mTraitsList" : "";
            string counters = B582Counters("wishnurturinghh", 5564, new[] { "entries put to Nurturing", "entries put back to Perceptive", "not found / errors" }, miss);
            if (what == "result") return counters;
            if (what != "run") return "wishnurturinghh <run|result>";
            bool on = ShortcutOn("wishnurturinghh");
            if (miss.Length > 0) return B582Line("wishnurturinghh", on, "Nurturing tree", false, "members missing", false, miss, counters);
            int changed = WcNurturingSync(on);
            System.Text.StringBuilder s = new System.Text.StringBuilder();
            bool fixedNow = true;
            foreach (uint id in kWcNurturingNodes)
            {
                IList l = WcTraitEntries(kWcNurturingTree, id);
                string t = WcTraitText(l);
                s.Append(id).Append(' ').Append(t).Append("; ");
                if (t != "Nurturing+") fixedNow = false;
            }
            string ctl = WcTraitText(WcTraitEntries(0xC3A5E3C21FBC83F4UL, 3608424274u));
            return B582Line("wishnurturinghh", on, "Nurturing tree wishes (" + s + "this sync changed " + changed + ")", fixedNow,
                "Diva tree TV wish 3608424274 " + ctl, ctl == "Snob+", miss, counters);
        }

        // WishPhotoSaleCheck: sells a photo made out of world (as the cell phone makes one) twice for 250 through EA's
        // SendObjectSoldEvent and reads the kSoldObject events. Each event goes through EA's own feedback for the wish
        // ("Make $n simoleans from photos", primitive 3455235203, made with EA's DebugCreateOneOffDream for 400, not
        // listening): DreamsAndPromisesManager.RunFeedbackFunction. Fixed: the wish completes on the second sale (250 + 250).
        // Off: never (BROKEN).
        //   Control: exactly one kSoldObject event per sale (the hook replaces EA's event, it never adds a second one).
        static List<Event> sWcPhotoEvents;
        static Sims3.Gameplay.Objects.HobbiesSkills.Photograph sWcPhotoTarget;
        static ListenerAction WcPhotoListen(Event e)
        {
            if (sWcPhotoEvents != null && e != null && e.TargetObject == sWcPhotoTarget) sWcPhotoEvents.Add(e);
            return ListenerAction.Keep;
        }

        public static object WishPhotoSaleCheck(string what)
        {
            string counters = B582Counters("wishphotosalehh", 5567, new[] { "photo sales sent with the price", "photo sales left as EA (switch off)", "errors" }, "");
            if (what == "result") return counters;
            if (what != "run") return "wishphotosalehh <run|result>";
            bool on = ShortcutOn("wishphotosalehh");
            Sim s = PlumbBob.SelectedActor;
            if (s == null) return B582Line("wishphotosalehh", on, "photo sale", false, "no active Sim", false, "PlumbBob.SelectedActor", counters);
            Sims3.Gameplay.Objects.HobbiesSkills.Photograph p = null;
            EventListener l = null;
            try
            {
                Sims3.Gameplay.Objects.HobbiesSkills.PhotographInitParameters init = new Sims3.Gameplay.Objects.HobbiesSkills.PhotographInitParameters(s,
                    ResourceKey.kInvalidResourceKey, 250, Sims3.Gameplay.Skills.PhotographSize.Small, PaintingStyle.PhotoPlain, null,
                    new Sims3.Gameplay.Skills.SubjectScoringFunctionResult(true), GameUtils.GetCurrentWorld(), Sims3.Gameplay.Careers.OccupationNames.Undefined,
                    Sims3.Gameplay.Careers.JobId.Invalid);
                p = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("PhotographFrameB", ProductVersion.BaseGame, null, init) as Sims3.Gameplay.Objects.HobbiesSkills.Photograph;
                if (p == null) return B582Line("wishphotosalehh", on, "photo sale", false, "no photo made", false, "PhotographFrameB", counters);
                sWcPhotoEvents = new List<Event>();
                sWcPhotoTarget = p;
                ActiveDreamNode wish = s.DreamsAndPromisesManager == null ? null : s.DreamsAndPromisesManager.DebugCreateOneOffDream(3455235203u, 400, 0f,
                    ActiveNodeBase.NodeSubject.Create(), default(SocialNodeInstance.SocialAction));
                if (wish == null) return B582Line("wishphotosalehh", on, "photo sale", false, "no wish node", false, "DebugCreateOneOffDream(3455235203)", counters);
                l = EventTracker.AddListener(EventTypeId.kSoldObject, WcPhotoListen);
                p.SendObjectSoldEvent(s, 250f);
                int first = sWcPhotoEvents.Count;
                p.SendObjectSoldEvent(s, 250f);
                List<Event> got = sWcPhotoEvents;
                string kinds = "", done = "";
                bool fixedNow = got.Count == 2;
                for (int k = 0; k < got.Count; k++)
                {
                    Event e = got[k];
                    bool c = DreamsAndPromisesManager.RunFeedbackFunction(wish, e, true);
                    kinds += e.GetType().Name + (e is IncrementalEvent ? " " + ((IncrementalEvent)e).Increment : "") + "; ";
                    done += (k == 0 ? "" : ", ") + c;
                    if (c != (k == 1)) fixedNow = false;  // 250 < 400 after the first sale, 500 >= 400 after the second
                }
                return B582Line("wishphotosalehh", on, "photo sales (" + kinds + "EA's wish completes after sale 1, 2: " + done + ", count " + wish.InternalCount + ")", fixedNow,
                    "kSoldObject events per sale " + first + ", " + (got.Count - first), first == 1 && got.Count == 2, "", counters);
            }
            finally
            {
                if (l != null) EventTracker.RemoveListener(l);
                sWcPhotoEvents = null;
                sWcPhotoTarget = null;
                if (p != null) p.Destroy();
            }
        }

        // WishFullMoonCheck: EA's "Is Full Moon" node (DebugCreateOneOffDream, no listener yet) registered by EA's own
        // ResetListener, then where its listener sits in EventTracker: under key 0 the moonrise (a LunarCycleEvent, Key 0)
        // reaches it (FIXED); under the owner's key it never does (BROKEN). Controls: EA's moonrise event has Key 0, and a node
        // of EA's third-party "Become Nighttime" (202586695) sits under key 0 both ways. Also reports the selected Sim's own
        // "Is Full Moon" nodes and their listener keys (left as they are; EA's OnLoadFixup re-registers them at a load).
        public static object WishFullMoonCheck(string what)
        {
            string counters = B582Counters("wishfullmoonhh", 5570, new[] { "Is Full Moon listeners made third-party", "Is Full Moon listeners left as EA (switch off)", "errors" }, "");
            if (what == "result") return counters;
            if (what != "run") return "wishfullmoonhh <run|result>";
            bool on = ShortcutOn("wishfullmoonhh");
            Sim s = PlumbBob.SelectedActor;
            DreamsAndPromisesManager m = s == null ? null : s.DreamsAndPromisesManager;
            if (m == null) return B582Line("wishfullmoonhh", on, "moonrise reaches Is Full Moon", false, "no active Sim with wishes", false, "PlumbBob.SelectedActor", counters);
            FieldInfo lf = typeof(ActiveDreamNode).GetField("mEventListener", kWcAll);
            FieldInfo tf = typeof(EventTracker).GetField("mListeners", kWcAll);
            if (lf == null || tf == null) return B582Line("wishfullmoonhh", on, "moonrise reaches Is Full Moon", false, "members missing", false, "mEventListener / mListeners", counters);
            ActiveDreamNode moon = null, night = null;
            try
            {
                moon = m.DebugCreateOneOffDream(WishContentCore.kFullMoonPrimitive, 0, 0f, ActiveNodeBase.NodeSubject.Create(), default(SocialNodeInstance.SocialAction));
                night = m.DebugCreateOneOffDream(202586695u, 0, 0f, ActiveNodeBase.NodeSubject.Create(), default(SocialNodeInstance.SocialAction));
                if (moon == null || night == null) return B582Line("wishfullmoonhh", on, "moonrise reaches Is Full Moon", false, "no wish node", false, "DebugCreateOneOffDream(203587021 / 202586695)", counters);
                moon.ResetListener();
                night.ResetListener();
                IDictionary all = tf.GetValue(EventTracker.Instance) as IDictionary;
                ulong moonKey = WcListenerKey(all, EventTypeId.kMoonRise, lf.GetValue(moon) as EventListener);
                ulong nightKey = WcListenerKey(all, EventTypeId.kBecameNighttime, lf.GetValue(night) as EventListener);
                Event rise = new LunarCycleEvent(EventTypeId.kMoonRise, (Sims3.Gameplay.Controllers.LunarCycleManager.LunarPhase)World.GetLunarPhase());
                string own = "";
                foreach (ActiveNodeBase b in m.ActiveNodes)
                {
                    ActiveDreamNode n = b as ActiveDreamNode;
                    if (n == null || n.NodeInstance == null || n.NodeInstance.PrimitiveId != WishContentCore.kFullMoonPrimitive) continue;
                    ulong k = WcListenerKey(all, EventTypeId.kMoonRise, lf.GetValue(n) as EventListener);
                    own += (own.Length == 0 ? "" : ", ") + (k == ulong.MaxValue ? "none" : k == 0 ? "key 0" : "owner key");
                }
                bool fixedNow = moonKey == 0;
                return B582Line("wishfullmoonhh", on, "moonrise reaches Is Full Moon (its listener under " + (moonKey == ulong.MaxValue ? "no key" : moonKey == 0 ? "key 0" : "the owner's key") + ")", fixedNow,
                    "EA's moonrise Key " + rise.Key + ", Become Nighttime under " + (nightKey == 0 ? "key 0" : "key " + nightKey) + "; the Sim's own Is Full Moon nodes: " + (own.Length == 0 ? "none" : own),
                    rise.Key == 0 && nightKey == 0 && moonKey != ulong.MaxValue, "", counters);
            }
            finally
            {
                if (moon != null) moon.RemoveListenerFromTracker();
                if (night != null) night.RemoveListenerFromTracker();
            }
        }

        // WishPetGateCheck: EA's gate for a pet the selected Sim's household has none of (Cat, else Dog, else Horse: the first
        // whose EA "Have No <pet>" gate completes), made with DebugCreateOneOffDream (never added to the manager) and tested:
        // off EA's check answers kBecomeActive and the gate has no trigger, so it would wait for good (BROKEN); on it answers
        // kThrowAway (FIXED). Controls: "Have No <pet>" completes (kAutoSatisfy) both ways, and the gate's trigger is
        // kEventNone. Then the sync of world load: the gates waiting on every Sim are tested again (switch on: removed, or
        // completed when the pet is there; off: left).
        public static object WishPetGateCheck(string what)
        {
            string counters = B582Counters("wishpetgatehh", 5573, new[] { "pet gates thrown away", "pet gates left waiting (switch off)", "errors", "waiting gates removed at a sync", "waiting gates completed at a sync" }, "");
            if (what == "result") return counters;
            if (what != "run") return "wishpetgatehh <run|result>";
            bool on = ShortcutOn("wishpetgatehh");
            Sim s = PlumbBob.SelectedActor;
            DreamsAndPromisesManager m = s == null ? null : s.DreamsAndPromisesManager;
            if (m == null || s.Household == null) return B582Line("wishpetgatehh", on, "pet gate thrown away", false, "no active Sim with wishes", false, "PlumbBob.SelectedActor", counters);
            string[] pets = { "Cat", "Dog", "Horse" };
            uint[] gate = { 202586682u, 202586681u, 202586683u }, none = { 202586904u, 202586903u, 202586905u };
            ActiveDreamNode cat = null;
            ActiveNodeBase.CheckResult nc = ActiveNodeBase.CheckResult.kNotSupported;
            string pet = "none";
            for (int i = 0; i < 3 && cat == null; i++)
            {
                ActiveDreamNode no = m.DebugCreateOneOffDream(none[i], 0, 0f, ActiveNodeBase.NodeSubject.Create(), default(SocialNodeInstance.SocialAction));
                if (no == null || no.RunCheckFunction() != ActiveNodeBase.CheckResult.kAutoSatisfy) continue;
                nc = ActiveNodeBase.CheckResult.kAutoSatisfy; pet = pets[i];
                cat = m.DebugCreateOneOffDream(gate[i], 0, 0f, ActiveNodeBase.NodeSubject.Create(), default(SocialNodeInstance.SocialAction));
            }
            if (cat == null) return B582Line("wishpetgatehh", on, "pet gate thrown away", false, "no pet the household lacks, or no wish node (" + pet + ")", false, "DebugCreateOneOffDream(Have / Have No Cat, Dog, Horse)", counters);
            ActiveNodeBase.CheckResult c = cat.RunCheckFunction();
            EventTypeId trig = cat.NodeInstance.TriggerEvent;
            int waiting = 0;
            foreach (object o in m.ActiveNodes)
            {
                ActiveDreamNode n = o as ActiveDreamNode;
                if (n != null && n.NodeInstance != null && !n.IsComplete && Array.IndexOf(kWcPetGates, n.NodeInstance.PrimitiveId) >= 0) waiting++;
            }
            int[] sync = WcPetGateSync(on);
            return B582Line("wishpetgatehh", on, "Have " + pet + " with no " + pet + " answers " + c + " (trigger " + trig + "); this Sim's waiting pet gates " + waiting
                + "; sync: removed " + sync[0] + ", completed " + sync[1], c == ActiveNodeBase.CheckResult.kThrowAway,
                "Have No " + pet + " answers " + nc, nc == ActiveNodeBase.CheckResult.kAutoSatisfy && trig == EventTypeId.kEventNone, "",
                B582Counters("wishpetgatehh", 5573, new[] { "pet gates thrown away", "pet gates left waiting (switch off)", "errors", "waiting gates removed at a sync", "waiting gates completed at a sync" }, ""));  // read after the test and the sync
        }

        // WishDateRootCheck: EA's own wish setup run for a human child in the world that has no wish manager (Sim.ResetDnP, the
        // reset-wishes path: a new manager and SetupForNewSim), then Dating Progression looked up in the new manager: off its
        // root is missing (EA threw the tree away: BROKEN), on it is there, waiting (FIXED). With the switch on the check then
        // takes the tree's nodes off again and runs the world-load sync, which must set the tree up again. The child's manager
        // is dropped at the end (Sim.NullDnPManager, which clears its listeners). Controls: the dating root answers
        // kBecomeActive for the selected Sim (a young adult or older) both ways, and EA's setup gave the child other trees.
        public static object WishDateRootCheck(string what)
        {
            string[] labels = { "dating roots left waiting (child)", "dating roots thrown away (switch off)", "errors", "trees set up at a sync" };
            string missing = sWcDreamTrees == null ? "DreamsAndPromisesManager.sDreamTrees" : sWcAddActiveList == null ? "DreamsAndPromisesManager.AddActiveNode(List)" : "";
            if (what == "result") return B582Counters("wishdateroothh", 5589, labels, missing);
            if (what != "run") return "wishdateroothh <run|result>";
            bool on = ShortcutOn("wishdateroothh");
            Sim s = PlumbBob.SelectedActor;
            DreamTree date = WcDateTree();
            Sim child = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && c.SimDescription != null && c.SimDescription.IsHuman && c.SimDescription.Child && c.DreamsAndPromisesManager == null) { child = c; break; }
            if (s == null || s.SimDescription == null || !s.SimDescription.YoungAdultOrAbove || date == null || child == null)
                return B582Line("wishdateroothh", on, "Dating Progression set up for a child", false, "selected young adult or older " + (s != null) + ", tree " + (date != null) + ", a child with no wish manager " + (child != null), false,
                    EpJoin(missing, date == null ? "the Dating Progression tree" : ""), B582Counters("wishdateroothh", 5589, labels, missing));
            ActiveNodeBase.CheckResult ra = ActiveNodeBase.CheckResult.kNotSupported, rc = ActiveNodeBase.CheckResult.kNotSupported;
            ActiveNodeBase n0 = date.Root.CreateNode(s, null, false); if (n0 != null) { ra = n0.Test(); n0.RemoveListenerFromTracker(); }
            bool rootKept = false, resynced = false;
            int trees = 0, synced = 0;
            try
            {
                child.ResetDnP();
                DreamsAndPromisesManager m = child.DreamsAndPromisesManager;
                if (m != null)
                {
                    n0 = date.Root.CreateNode(child, null, false); if (n0 != null) { rc = n0.Test(); n0.RemoveListenerFromTracker(); }
                    Dictionary<ulong, bool> seen = new Dictionary<ulong, bool>();
                    foreach (ActiveNodeBase n in m.ActiveNodes) { DreamNodeInstanceBase i = n == null ? null : n.GetNodeInstance(); if (i != null) seen[i.OwnerTreeId] = true; }
                    trees = seen.Count;
                    rootKept = WcHasTree(m, date.Id, true);
                    if (on && rootKept)
                    {
                        List<ActiveNodeBase> drop = new List<ActiveNodeBase>();
                        foreach (ActiveNodeBase n in m.ActiveNodes) { DreamNodeInstanceBase i = n == null ? null : n.GetNodeInstance(); if (i != null && i.OwnerTreeId == date.Id) drop.Add(n); }
                        foreach (ActiveNodeBase n in drop) m.RemoveActiveNode(n);
                        synced = WcDateRootSync(on);
                        resynced = WcHasTree(m, date.Id, true);
                    }
                }
            }
            finally { child.NullDnPManager(); }
            bool fixedNow = rootKept && rc == ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible && resynced;
            return B582Line("wishdateroothh", on, "after EA's wish setup for child " + child.SimDescription.FullName + " its dating root answers " + rc + ", Dating Progression root kept " + rootKept
                + (on ? "; taken off and set up again by the sync " + resynced + " (trees set up " + synced + ")" : ""), fixedNow,
                "dating root for " + s.SimDescription.FullName + " answers " + ra + "; EA's setup gave the child " + trees + " trees", ra == ActiveNodeBase.CheckResult.kBecomeActive && trees > 100,
                missing, B582Counters("wishdateroothh", 5589, labels, missing));
        }

        // WishSchoolGateCheck: replays the age-up order on a human child in the world that has a school and no wish manager:
        // its school taken off (CareerManager.mSchool), the hook's step (switch on: AssignSchool), EA's wish setup
        // (CreateAndIntitForSim), the pending wish update (the one the age-up's phone gift runs), then the school put back.
        // Off: fewer school gates than the same setup with the school in place (BROKEN); on: as many (FIXED). A school the
        // check assigned leaves again (LeaveJob, EA's call when it replaces a school), and the child's manager is dropped.
        public static object WishSchoolGateCheck(string what)
        {
            string[] labels = { "schools assigned before a child's wish setup", "the same case with the switch off", "errors" };
            string missing = sWcSchool == null ? "CareerManager.mSchool" : "";
            if (what == "result") return B582Counters("wishschoolgatehh", 5593, labels, missing);
            if (what != "run") return "wishschoolgatehh <run|result>";
            bool on = ShortcutOn("wishschoolgatehh");
            Sim child = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                SimDescription d = c == null ? null : c.SimDescription;
                if (d != null && d.IsHuman && d.Child && c.DreamsAndPromisesManager == null && d.CareerManager != null && d.CareerManager.School != null && d.CareerManager.School.CareerLoc != null) { child = c; break; }
            }
            if (child == null || sWcSchool == null)
                return B582Line("wishschoolgatehh", on, "school gates after a child's wish setup with no school", false, "a child with a school and no wish manager " + (child != null), false,
                    missing, B582Counters("wishschoolgatehh", 5593, labels, missing));
            CareerManager cm = child.SimDescription.CareerManager;
            School old = cm.School;
            int kept = -1, control = -1;
            bool assigned = false;
            try
            {
                sWcSchool.SetValue(cm, null);
                WcSchoolFirst(child);
                assigned = cm.School != null;
                DreamsAndPromisesManager.CreateAndIntitForSim(child);
                DreamsAndPromisesManager m = child.DreamsAndPromisesManager;
                if (m != null) { m.Update(); DreamsAndPromisesManager.sNeedToUpdateList.Remove(m); kept = WcCountGates(m); }
            }
            finally
            {
                if (cm.School != null && cm.School != old) cm.School.LeaveJob(false, Career.LeaveJobReason.kDebug);
                sWcSchool.SetValue(cm, old);
                child.NullDnPManager();
            }
            try
            {
                DreamsAndPromisesManager.CreateAndIntitForSim(child);
                DreamsAndPromisesManager m = child.DreamsAndPromisesManager;
                if (m != null) { m.Update(); DreamsAndPromisesManager.sNeedToUpdateList.Remove(m); control = WcCountGates(m); }
            }
            finally { child.NullDnPManager(); }
            return B582Line("wishschoolgatehh", on, "child " + child.SimDescription.FullName + " set up with no school: school assigned first " + assigned + ", school gates kept " + kept + " of " + control, control > 0 && kept == control,
                "the same setup with its school in place keeps " + control + " gates; the child's school is back " + (cm.School == old), control > 0 && cm.School == old,
                missing, B582Counters("wishschoolgatehh", 5593, labels, missing));
        }

        // WishGeyserRiftCheck: syncs the primitive to the switch (the same sync as at world load) and makes a geyser wish node
        // for the selected Sim as ScoreChildren does (no listener, no manager). A test listener on the node's trigger runs EA's
        // feedback function on each event it gets; then the event GeyserRift's explore sends on success
        // (EventTracker.SendEvent(kExploredGeyserRift, Sim)) is sent once. Off: the listener sits on kInteractionSuccess and gets
        // nothing, so the wish would not complete (BROKEN). On: it gets the event and EA's feedback passes (FIXED).
        //   Control: a second test listener on kExploredGeyserRift gets the event once either way (it is sent and handed out).
        static int sWcGeyserGot, sWcGeyserPassed, sWcGeyserCtl;
        static ActiveDreamNode sWcGeyserNode;
        static ListenerAction WcGeyserListen(Event e)
        {
            sWcGeyserGot++;
            if (sWcGeyserNode != null && sWcGeyserNode.RunStandaloneFeedbackFunction(e)) sWcGeyserPassed++;
            return ListenerAction.Keep;
        }
        static ListenerAction WcGeyserControl(Event e) { sWcGeyserCtl++; return ListenerAction.Keep; }

        // The first instance of a primitive in EA's trees (null: none).
        static DreamNodeInstance WcFindInstance(uint prim)
        {
            IDictionary trees = sWcDreamTrees == null ? null : sWcDreamTrees.GetValue(null) as IDictionary;
            if (trees == null) return null;
            foreach (DictionaryEntry de in trees)
            {
                DreamTree t = de.Value as DreamTree;
                if (t == null || t.Root == null) continue;
                List<DreamNodeInstanceBase> todo = new List<DreamNodeInstanceBase>();
                Dictionary<uint, bool> seen = new Dictionary<uint, bool>();
                todo.Add(t.Root);
                while (todo.Count > 0)
                {
                    DreamNodeInstanceBase b = todo[todo.Count - 1];
                    todo.RemoveAt(todo.Count - 1);
                    if (b == null || seen.ContainsKey(b.NodeId)) continue;
                    seen[b.NodeId] = true;
                    DreamNodeInstance d = b as DreamNodeInstance;
                    if (d != null && d.PrimitiveId == prim) return d;
                    foreach (DreamNodeInstanceBase c in b.Children) todo.Add(c);
                }
            }
            return null;
        }

        public static object WishGeyserRiftCheck(string what)
        {
            string[] labels = { "geyser wishes re-armed on kExploredGeyserRift", "geyser wishes re-armed back on kInteractionSuccess", "not found / errors" };
            string missing = sWcPrimTrigger == null ? "DreamNodePrimitive.mTriggerEvent" : sWcDreamTrees == null ? "DreamsAndPromisesManager.sDreamTrees" : "";
            string counters = B582Counters("wishgeyserrifthh", 5606, labels, missing);
            if (what == "result") return counters;
            if (what != "run") return "wishgeyserrifthh <run|result>";
            bool on = ShortcutOn("wishgeyserrifthh");
            if (missing.Length > 0) return B582Line("wishgeyserrifthh", on, "geyser wish", false, "members missing", false, missing, counters);
            int rearmed = WcGeyserSync(on);
            DreamNodePrimitive p = WcGeyserPrimitive();
            Sim s = Sim.ActiveActor;
            DreamNodeInstance ni = p == null ? null : WcFindInstance(p.Id);
            ActiveDreamNode node = ni == null || s == null ? null : ni.CreateNode(s, null, false) as ActiveDreamNode;
            if (node == null)
            {
                PatchCounters()[5608]++;
                return B582Line("wishgeyserrifthh", on, "no geyser wish node (primitive " + (p == null ? "not found" : "found") + ", active Sim " + (s != null) + ")", false, "not run", false, missing, counters);
            }
            EventTypeId trig = node.NodeInstance.TriggerEvent;
            sWcGeyserNode = node;
            sWcGeyserGot = sWcGeyserPassed = sWcGeyserCtl = 0;
            EventListener l1 = EventTracker.AddListener(trig, WcGeyserListen, s);
            EventListener l2 = EventTracker.AddListener(EventTypeId.kExploredGeyserRift, WcGeyserControl, s);
            try { EventTracker.SendEvent(EventTypeId.kExploredGeyserRift, s); }
            finally { EventTracker.RemoveListener(l1); EventTracker.RemoveListener(l2); sWcGeyserNode = null; }
            return B582Line("wishgeyserrifthh", on, "\"" + p.Name + "\" for " + s.SimDescription.FullName + ": listens on " + trig
                + "; the explore event reached it " + sWcGeyserGot + " time(s), EA's feedback passed " + sWcGeyserPassed
                + " (this sync re-armed " + rearmed + " active geyser wishes)", sWcGeyserPassed > 0,
                "a listener on kExploredGeyserRift got the event " + sWcGeyserCtl + " time(s)", sWcGeyserCtl == 1, missing, counters);
        }

        // WishPromiseDecayCheck: on the selected Sim, finds a visible wish with a SatisfactionTime whose visible, non-repeatable child
        // scores for the Sim (weight >= 0, MaxAdvertisement > MinAdvertisement), makes both nodes as ScoreChildren does (no
        // listener) and asks the child's advertisement. Control: the parent fresh (EA's full scale). Case: the parent promised
        // and active for twice its SatisfactionTime. Off: the follow-up's value is EA's negative scale (BROKEN); on: the fresh
        // value (FIXED). Second control: the parent not promised and active for half its time keeps EA's half scale both ways.
        public static object WishPromiseDecayCheck(string what)
        {
            string[] labels = { "follow-ups given the full scale under a promised parent", "the same case with the switch off", "errors" };
            string missing = sWcDreamTrees == null ? "DreamsAndPromisesManager.sDreamTrees" : sWcTimeActive == null ? "ActiveDreamNode.mTimeActive" : "";
            if (what == "result") return B582Counters("wishpromisedecayhh", 5596, labels, missing);
            if (what != "run") return "wishpromisedecayhh <run|result>";
            bool on = ShortcutOn("wishpromisedecayhh");
            Sim s = Sim.ActiveActor;
            IDictionary trees = sWcDreamTrees == null ? null : sWcDreamTrees.GetValue(null) as IDictionary;
            string found = null;
            float fresh = 0f, late = 0f, half = 0f, halfEa = 0f;
            if (s != null && trees != null && sWcTimeActive != null)
            {
                foreach (DictionaryEntry de in trees)
                {
                    DreamTree t = de.Value as DreamTree;
                    if (t == null || t.Root == null) continue;
                    List<DreamNodeInstanceBase> todo = new List<DreamNodeInstanceBase>();
                    Dictionary<uint, bool> seen = new Dictionary<uint, bool>();
                    todo.Add(t.Root);
                    while (todo.Count > 0 && found == null)
                    {
                        DreamNodeInstanceBase b = todo[todo.Count - 1];
                        todo.RemoveAt(todo.Count - 1);
                        if (b == null || seen.ContainsKey(b.NodeId)) continue;
                        seen[b.NodeId] = true;
                        foreach (DreamNodeInstanceBase c in b.Children) todo.Add(c);
                        DreamNodeInstance pi = b as DreamNodeInstance;
                        if (pi == null || !pi.IsVisible || pi.SatisfyTime <= 0f) continue;  // a wish the player can pin
                        foreach (DreamNodeInstanceBase cb in pi.Children)
                        {
                            DreamNodeInstance ci = cb as DreamNodeInstance;
                            if (ci == null || !ci.IsVisible || ci.IsRepeatable || ci.MaxAdvertisement <= ci.MinAdvertisement) continue;
                            ActiveDreamNode pn = pi.CreateNode(s, null, false) as ActiveDreamNode;
                            ActiveDreamNode cn = pn == null ? null : ci.CreateNode(s, pn, false) as ActiveDreamNode;
                            if (cn == null) continue;
                            float w, l;
                            ActiveDreamNode.WeightData wd;
                            sWcTimeActive.SetValue(pn, 0f);
                            float f0 = cn.CalculateAdvertisement(pn, out w, out l, out wd);
                            if (w < 0f || f0 <= 0f) continue;
                            pn.PromiseDream();
                            sWcTimeActive.SetValue(pn, 2f * pi.SatisfyTime);
                            late = cn.CalculateAdvertisement(pn, out w, out l, out wd);
                            ActiveDreamNode pn2 = pi.CreateNode(s, null, false) as ActiveDreamNode;
                            if (pn2 == null) continue;
                            sWcTimeActive.SetValue(pn2, 0.5f * pi.SatisfyTime);
                            half = cn.CalculateAdvertisement(pn2, out w, out l, out wd);
                            halfEa = w * (ci.MaxAdvertisement - ci.MinAdvertisement) * 0.5f + ci.MinAdvertisement;
                            fresh = f0;
                            found = "\"" + (pi.Primitive == null ? pi.PrimitiveId.ToString() : pi.Primitive.Name) + "\" (SatisfactionTime " + pi.SatisfyTime + " h) -> \""
                                + (ci.Primitive == null ? ci.PrimitiveId.ToString() : ci.Primitive.Name) + "\"";
                            break;
                        }
                    }
                    if (found != null) break;
                }
            }
            if (found == null)
                return B582Line("wishpromisedecayhh", on, "a follow-up under a promised parent completed late", false, "a parent with a SatisfactionTime and a child that scores for " + (s == null ? "no selected Sim" : s.SimDescription.FullName) + " found False", false,
                    missing, B582Counters("wishpromisedecayhh", 5596, labels, missing));
            return B582Line("wishpromisedecayhh", on, found + " for " + s.SimDescription.FullName + ": parent pinned and completed after twice its time gives the follow-up " + late + " (offered only above 0; fresh " + fresh + ")",
                fresh > 0f && Math.Abs(late - fresh) < 0.001f,
                "the parent not pinned, half its time gone: " + half + " (EA's half scale " + halfEa + ")", Math.Abs(half - halfEa) < 0.001f,
                missing, B582Counters("wishpromisedecayhh", 5596, labels, missing));
        }

        // The key EventTracker files a listener under for an event (ulong.MaxValue: not registered).
        static ulong WcListenerKey(IDictionary all, EventTypeId id, EventListener l)
        {
            IDictionary byKey = all == null || l == null ? null : all[(ulong)id] as IDictionary;
            if (byKey == null) return ulong.MaxValue;
            foreach (DictionaryEntry kv in byKey)
            {
                IList list = kv.Value as IList;
                if (list != null && list.Contains(l)) return (ulong)kv.Key;
            }
            return ulong.MaxValue;
        }
    }
}
