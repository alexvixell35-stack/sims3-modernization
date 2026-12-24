using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Daily life with babies and toddlers (docs/10400). Six switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   infantexitfair   [91000-91002] a child ends what an adult chose himself only when that adult can do something for it now
    //   letthemsleep     [91003-91005] nobody plays with, teaches or reads to a sleeping baby or toddler by free will
    //   servefoodhungry  [91006-91008] food is served at the high chair by how hungry the toddler is
    //   cribchoice       [91009-91011] crib and high chair: free ones nobody is heading for first, same floor first, the next one when the way fails
    //   toddlerbookgone  [91012-91014] reading to a toddler ends when somebody else took the book
    //   nokidsfast       [91015-91017] "which small children am I responsible for?" is answered at once for a Sim without any
    //                    [91018-91019] its shadow count: same answer as EA / another answer
    //
    // Player orders are never refused, changed or cancelled.
    public static partial class Fixes
    {
        const int kChcExit = 91000, kChcSleep = 91003, kChcServe = 91006, kChcCrib = 91009, kChcBook = 91012, kChcNone = 91015, kChcSame = 91018, kChcOther = 91019;
        const BindingFlags kChcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ChcDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ChcTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ChcDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ChcHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Assembly sChcGs = typeof(ChildUtils).Assembly;
        static Type ChcKid(string name) { return sChcGs.GetType("Sims3.Gameplay.ActorSystems.Children." + name); }
        static readonly Type sChcPutCrib = ChcKid("PutChildInCrib"), sChcFeed = ChcKid("FeedToddlerInHighChair"), sChcShelfRead = sChcGs.GetType("Sims3.Gameplay.Objects.Bookshelf_ReadToToddler"),
            sChcInCrib = typeof(Crib).GetNestedType("PutCarriedChildInCrib", kChcAll), sChcInChair = typeof(HighChairBase).GetNestedType("PutCarriedChildInChair", kChcAll);
        static Type ChcDef(string name) { Type t = ChcKid(name); return t == null ? null : t.GetNestedType("Definition", kChcAll); }
        static readonly Type sChcSnuggleDef = ChcDef("Snuggle"), sChcPlayWithDef = ChcDef("PlayWith"), sChcTickleDef = ChcDef("Tickle"), sChcTossInAirDef = ChcDef("TossInAir"), sChcAttackWithClawDef = ChcDef("AttackWithClaw"), sChcTeachToTalkDef = ChcDef("TeachToTalk"), sChcTeachToWalkDef = ChcDef("TeachToWalk"), sChcStealCandyDef = ChcDef("StealCandy"), sChcToddlerHugDef = ChcDef("ToddlerHug"), sChcPlayPeekAbooDef = ChcDef("PlayPeekAboo"),
            sChcShelfDef = sChcShelfRead == null ? null : sChcShelfRead.GetNestedType("Definition", kChcAll);
        static readonly FieldInfo sChcFeedInst = sChcFeed == null ? null : sChcFeed.GetField("mFeedInst", kChcAll);
        static readonly MethodInfo sChcFeedBack = sChcFeed == null ? null : sChcFeed.GetMethod("FeedInChairCallback", kChcAll);
        static readonly FieldInfo sChcHunger = typeof(Motives).GetField("kToddlerCauseExitHunger", kChcAll), sChcSocial = typeof(Motives).GetField("kToddlerCauseExitSocial", kChcAll),
            sChcEnergy = typeof(Motives).GetField("kToddlerCauseExitEnergy", kChcAll), sChcBrain = typeof(Motives).GetField("kToddlerCauseExitAlienBrainPower", kChcAll);

        static bool sChcServeArmed;  // servefoodhungry was on at load

        // From Apply, before EA's start-up binds every [ScoringFunction] to a delegate (Autonomy.FindAllScoringFunctions); from ApplyTuned the hook is refused as
        // "already compiled". The tuning is not read yet: EA's score until ApplyChildCare arms it.
        static void ApplyServeFoodScore()
        {
            Patch(typeof(ScoringFunctionsForBabiesAndToddlers), "ServeFoodMultiplier", new Type[] { typeof(Sim), typeof(InteractionObjectPair) }, typeof(ChcServeHook), "ServeHook", "ServeOrig");
        }

        static void ApplyChildCare()
        {
            if (ShortcutOn("infantexitfair") && ChcHave("infantexitfair", sChcHunger, "Motives.kToddlerCauseExitHunger") && ChcHave("infantexitfair", sChcSocial, "Motives.kToddlerCauseExitSocial")
                && ChcHave("infantexitfair", sChcEnergy, "Motives.kToddlerCauseExitEnergy") && ChcHave("infantexitfair", sChcBrain, "Motives.kToddlerCauseExitAlienBrainPower"))
                Patch(typeof(Motives), "IsSimLeavingInfantUnattended", new Type[] { typeof(Sim), typeof(Sim) }, typeof(ChcExitHook), "LeaveHook", "LeaveOrig");
            if (ShortcutOn("letthemsleep"))
            {
                Type[] a = { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
                if (ChcHave("letthemsleep", sChcSnuggleDef, "Snuggle")) Patch(sChcSnuggleDef, "Test", a, typeof(ChcSnuggleHook), "TestHook", "TestOrig");
                if (ChcHave("letthemsleep", sChcPlayWithDef, "PlayWith")) Patch(sChcPlayWithDef, "Test", a, typeof(ChcPlayWithHook), "TestHook", "TestOrig");
                if (ChcHave("letthemsleep", sChcTickleDef, "Tickle")) Patch(sChcTickleDef, "Test", a, typeof(ChcTickleHook), "TestHook", "TestOrig");
                if (ChcHave("letthemsleep", sChcTossInAirDef, "TossInAir")) Patch(sChcTossInAirDef, "Test", a, typeof(ChcTossInAirHook), "TestHook", "TestOrig");
                if (ChcHave("letthemsleep", sChcAttackWithClawDef, "AttackWithClaw")) Patch(sChcAttackWithClawDef, "Test", a, typeof(ChcAttackWithClawHook), "TestHook", "TestOrig");
                if (ChcHave("letthemsleep", sChcTeachToTalkDef, "TeachToTalk")) Patch(sChcTeachToTalkDef, "Test", a, typeof(ChcTeachToTalkHook), "TestHook", "TestOrig");
                if (ChcHave("letthemsleep", sChcTeachToWalkDef, "TeachToWalk")) Patch(sChcTeachToWalkDef, "Test", a, typeof(ChcTeachToWalkHook), "TestHook", "TestOrig");
                if (ChcHave("letthemsleep", sChcStealCandyDef, "StealCandy")) Patch(sChcStealCandyDef, "Test", a, typeof(ChcStealCandyHook), "TestHook", "TestOrig");
                if (ChcHave("letthemsleep", sChcToddlerHugDef, "ToddlerHug")) Patch(sChcToddlerHugDef, "Test", a, typeof(ChcToddlerHugHook), "TestHook", "TestOrig");
                if (ChcHave("letthemsleep", sChcPlayPeekAbooDef, "PlayPeekAboo")) Patch(sChcPlayPeekAbooDef, "Test", a, typeof(ChcPlayPeekAbooHook), "TestHook", "TestOrig");
                Patch(typeof(ChildUtils), "StartObjectInteractionWithChild", new Type[] { typeof(InteractionInstance), typeof(Sim), typeof(CommodityKind), typeof(string) }, typeof(ChcTakeHook), "TakeHook", "TakeOrig");
                if (ChcHave("letthemsleep", sChcShelfRead, "Bookshelf_ReadToToddler"))
                {
                    Patch(sChcShelfDef, "Test", new Type[] { typeof(Sim), typeof(Bookshelf), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(ChcShelfHook), "ShelfHook", "ShelfOrig");
                    Patch(sChcShelfRead, "IsToddler", new Type[] { typeof(IGameObject), typeof(float).MakeByRefType() }, typeof(ChcPickHook), "PickHook", "PickOrig");
                }
            }
            sChcServeArmed = ShortcutOn("servefoodhungry");
            if (ShortcutOn("cribchoice") && ChcHave("cribchoice", sChcPutCrib, "PutChildInCrib") && ChcHave("cribchoice", sChcFeedInst, "FeedToddlerInHighChair.mFeedInst") && ChcHave("cribchoice", sChcFeedBack, "FeedToddlerInHighChair.FeedInChairCallback")
                && ChcHave("cribchoice", sChcInCrib, "Crib+PutCarriedChildInCrib") && ChcHave("cribchoice", sChcInChair, "HighChairBase+PutCarriedChildInChair"))
            {
                Patch(sChcPutCrib, "Run", Type.EmptyTypes, typeof(ChcCribHook), "RunHook", "RunOrig");
                Patch(sChcFeed, "Run", Type.EmptyTypes, typeof(ChcChairHook), "RunHook", "RunOrig");
                Patch(sChcInCrib, "Run", Type.EmptyTypes, typeof(ChcInCribHook), "RunHook", "RunOrig");
                Patch(sChcInChair, "Run", Type.EmptyTypes, typeof(ChcInChairHook), "RunHook", "RunOrig");
                World.OnWorldLoadFinishedEventHandler -= ChcWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += ChcWorldLoaded;
            }
            if (ShortcutOn("toddlerbookgone") && ChcHave("toddlerbookgone", sChcShelfRead, "Bookshelf_ReadToToddler"))
                Patch(sChcShelfRead, "Run", Type.EmptyTypes, typeof(ChcBookHook), "BookHook", "BookOrig");
            if (ShortcutOn("nokidsfast"))
                Patch(typeof(Sim), "get_BabiesAndToddlersIAmCurrentlyResponsibleFor", Type.EmptyTypes, typeof(ChcKidsHook), "KidsHook", "KidsOrig");
        }

        static void ChcWorldLoaded(object sender, EventArgs e) { sChcWay.Clear(); }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does the child call this adult? other: a need besides hygiene is at EA's mark; care: EA's score for a diaper change.
        internal static bool ChcCalls(bool canCare, bool other, bool crying, float care) { return canCare && (other || crying || care > 0f); }

        // The order among free cribs or chairs: nobody heading there, then the same floor, then EA's distance.
        internal static bool ChcBetter(bool taken, bool floor, float dist, bool bestTaken, bool bestFloor, float best)
        {
            if (taken != bestTaken) return !taken;
            if (floor != bestFloor) return floor;
            return dist < best;
        }

        // ---- infantexitfair ----------------------------------------------------------------------------------------------

        static bool ChcCallsNow(Sim actor, Sim infant)
        {
            Motives m = infant.Motives;
            bool other = m.GetValue(CommodityKind.Hunger) <= (float)sChcHunger.GetValue(null) || m.GetValue(CommodityKind.Social) <= (float)sChcSocial.GetValue(null) || m.GetValue(CommodityKind.Energy) <= (float)sChcEnergy.GetValue(null)
                || infant.SimDescription.IsAlien && m.GetValue(CommodityKind.AlienBrainPower) <= (float)sChcBrain.GetValue(null);
            return ChcCalls(!actor.IsEP11Bot || actor.TraitManager.HasElement(TraitNames.RoboNannyChip), other, infant.IdleManager != null && infant.IdleManager.IsCrying,
                other ? 0f : ScoringFunctionsForBabiesAndToddlers.ConvertValueToMultiplier(infant, CommodityKind.Hygiene));
        }

        // EA ends the activity so that the Sim goes and helps. Its answer only gets narrower here, so the hook of babyoneclaim on the
        // same method can lie above or below this one.
        public class ChcExitHook
        {
            public static bool LeaveHook(Sim actor, Sim infant)
            {
                bool r = LeaveOrig(actor, infant);
                try
                {
                    if (!r || ChcCallsNow(actor, infant) || !ChcTry("infantexitfair", kChcExit)) return r;
                    PatchCounters()[kChcExit + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcExit + 2]++; }
                return r;
            }
            public static bool LeaveOrig(Sim actor, Sim infant) { return false; }
        }

        // ---- letthemsleep ------------------------------------------------------------------------------------------------

        // r: EA's test of an action that needs the child awake.
        static bool ChcAwake(bool r, Sim child, bool isAutonomous)
        {
            if (!r || !isAutonomous || child == null || !child.IsSleeping || !child.SimDescription.ToddlerOrBelow || !ChcTry("letthemsleep", kChcSleep)) return r;
            PatchCounters()[kChcSleep + 1]++;
            return false;
        }

        // One class per action: a stub can hold one original only.
        public class ChcSnuggleHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try { return ChcAwake(r, target, isAutonomous); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
        public class ChcPlayWithHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try { return ChcAwake(r, target, isAutonomous); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
        public class ChcTickleHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try { return ChcAwake(r, target, isAutonomous); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
        public class ChcTossInAirHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try { return ChcAwake(r, target, isAutonomous); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
        public class ChcAttackWithClawHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try { return ChcAwake(r, target, isAutonomous); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
        public class ChcTeachToTalkHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try { return ChcAwake(r, target, isAutonomous); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
        public class ChcTeachToWalkHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try { return ChcAwake(r, target, isAutonomous); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
        public class ChcStealCandyHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try { return ChcAwake(r, target, isAutonomous); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
        public class ChcToddlerHugHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try { return ChcAwake(r, target, isAutonomous); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
        public class ChcPlayPeekAbooHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try { return ChcAwake(r, target, isAutonomous); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // Is this action one of those above, or the reading of a book that was chosen for this child?
        static bool ChcPlay(InteractionInstance i)
        {
            PostureTransitionProxyInteraction p = i as PostureTransitionProxyInteraction;  // the book: "get the child first"
            if (p != null) return p.InteractionToPushOnActor is BookToddler_ReadWithMenu;
            Type t = i.GetType();
            return t.Namespace == "Sims3.Gameplay.ActorSystems.Children" && Array.IndexOf(kChcPlay, t.Name) >= 0;
        }
        static readonly string[] kChcPlay = { "Snuggle", "PlayWith", "Tickle", "TossInAir", "AttackWithClaw", "TeachToTalk", "TeachToWalk", "StealCandy", "ToddlerHug", "PlayPeekAboo" };

        // The child fell asleep while the adult was on the way to take it out of the crib or up from the floor. EA would wake it,
        // or wait half an hour beside it when its sleep ranks higher. Getting the child for anything else, or for an order, stays.
        public class ChcTakeHook
        {
            public static bool TakeHook(InteractionInstance interactionA, Sim child, CommodityKind childPosture, string receptiveInteractionNameKey)
            {
                try
                {
                    Sim s = interactionA == null ? null : interactionA.InstanceActor;
                    if (s != null && child != null && child.IsSleeping && s.InteractionQueue != null && s.InteractionQueue.TransitionInteraction == interactionA)
                    {
                        InteractionInstance head = s.InteractionQueue.GetHeadInteraction();
                        if (head != null && head.Autonomous && ChcPlay(head) && ChcTry("letthemsleep", kChcSleep))
                        {
                            PatchCounters()[kChcSleep + 1]++;
                            return false;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return TakeOrig(interactionA, child, childPosture, receptiveInteractionNameKey);
            }
            public static bool TakeOrig(InteractionInstance interactionA, Sim child, CommodityKind childPosture, string receptiveInteractionNameKey) { return false; }
        }

        // Reading from the bookcase: EA takes the nearest toddler, asleep or not.
        public class ChcShelfHook
        {
            public bool ShelfHook(Sim a, Bookshelf target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = ShelfOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try
                {
                    if (!r || !isAutonomous) return r;
                    foreach (Sim s in target.LotCurrent.GetSims()) if (s.SimDescription.Toddler && !s.IsSleeping) return r;
                    if (!ChcTry("letthemsleep", kChcSleep)) return r;
                    PatchCounters()[kChcSleep + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return r;
            }
            public bool ShelfOrig(Sim a, Bookshelf target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class ChcPickHook
        {
            public bool PickHook(IGameObject obj, ref float score)
            {
                bool r = PickOrig(obj, ref score);
                try { return ChcAwake(r, obj as Sim, ((InteractionInstance)(object)this).Autonomous); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcSleep + 2]++; }
                return r;
            }
            public bool PickOrig(IGameObject obj, ref float score) { return false; }
        }

        // ---- servefoodhungry ---------------------------------------------------------------------------------------------

        // The function reads its target as a Sim. Serving at the high chair is an action on the chair, so it always said 1. The two
        // other ways to feed there use EA's function for the chair.
        public class ChcServeHook
        {
            // a hooked method shows its hook's attributes: without this EA does not find the score (Autonomy.FindAllScoringFunctions)
            [Sims3.Gameplay.Autonomy.ScoringFunction]
            public static float ServeHook(Sim Actor, InteractionObjectPair interactionObjectPair)
            {
                float r = ServeOrig(Actor, interactionObjectPair);
                try
                {
                    HighChair c = interactionObjectPair.Target as HighChair;
                    if (!sChcServeArmed || c == null || c.Toddler == null) return r;
                    float right = HighChair.GiveBottleHighChairMultiplier(Actor, interactionObjectPair);
                    if (right == r || !ChcTry("servefoodhungry", kChcServe)) return r;
                    PatchCounters()[kChcServe + 1]++;
                    return right;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcServe + 2]++; }
                return r;
            }
            public static float ServeOrig(Sim Actor, InteractionObjectPair interactionObjectPair) { return 1f; }
        }

        // ---- cribchoice --------------------------------------------------------------------------------------------------

        // The way of a Sim to a crib or chair that EA (or this fix) picked for him, until the child is in it. Not kept in a save.
        sealed class ChcWay { public Sim Child; public IGameObject To; public ulong Action; public InteractionInstance Feed; }
        static readonly Dictionary<ulong, ChcWay> sChcWay = new Dictionary<ulong, ChcWay>();  // by Sim

        static bool ChcEmpty(IGameObject o)
        {
            ICrib c = o as ICrib;
            return c != null ? c.IsEmpty() : ((IHighChair)o).IsEmpty();
        }

        // ea: the nearest free one, as EA takes it. Returns the better one (see ChcBetter), without the one that could not be reached.
        static IGameObject ChcSeek(Sim actor, Sim child, bool chair, IGameObject not, out IGameObject ea)
        {
            ea = null;
            IGameObject best = null;
            float eaDist = float.MaxValue, bestDist = float.MaxValue;
            bool bestTaken = true, bestFloor = false;
            IGameObject[] all = chair ? (IGameObject[])Sims3.Gameplay.Queries.GetObjects<IHighChair>(child.LotCurrent) : Sims3.Gameplay.Queries.GetObjects<ICrib>(child.LotCurrent);
            foreach (IGameObject o in all)
            {
                if (o == not || !ChcEmpty(o)) continue;
                float d = (o.Position - child.Position).LengthSqr();
                if (d < eaDist) { eaDist = d; ea = o; }
                bool taken = ChcHeading(actor, o), floor = o.Level == child.Level;
                if (best == null || ChcBetter(taken, floor, d, bestTaken, bestFloor, bestDist)) { best = o; bestDist = d; bestTaken = taken; bestFloor = floor; }
            }
            return best;
        }

        // Has somebody else an action for this crib or chair?
        static bool ChcHeading(Sim me, IGameObject o)
        {
            foreach (Sim s in o.LotCurrent.GetSims())
            {
                if (s == me || !s.IsHuman || s.InteractionQueue == null) continue;  // a dog may guard a crib
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && !i.Cancelled && i.Target == o) return true;
            }
            return false;
        }

        // Before EA's choice runs: the crib or chair to take instead, null = EA's own.
        static IGameObject ChcInstead(InteractionInstance i, bool chair)
        {
            try
            {
                Sim child = i.Target as Sim;
                if (i.InstanceActor == null || child == null) return null;
                IGameObject ea, best = ChcSeek(i.InstanceActor, child, chair, null, out ea);
                if (best == null || best == ea || !ChcTry("cribchoice", kChcCrib)) return null;
                PatchCounters()[kChcCrib + 1]++;
                return best;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kChcCrib + 2]++; }
            return null;
        }

        // After the choice: which action takes the child there.
        static void ChcNote(InteractionInstance i, bool chair)
        {
            try
            {
                Sim s = i.InstanceActor;
                if (sChcWay.Count >= 64) sChcWay.Clear();
                sChcWay.Remove(s.ObjectId.Value);
                foreach (InteractionInstance n in s.InteractionQueue.InteractionList)
                {
                    if (n == i || n.Cancelled || n.GetType() != (chair ? sChcInChair : sChcInCrib)) continue;
                    ChcWay w = new ChcWay();
                    w.Child = (Sim)i.Target; w.To = n.Target; w.Action = n.Id; w.Feed = chair ? i : null;
                    sChcWay[s.ObjectId.Value] = w;
                    return;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kChcCrib + 2]++; }
        }

        static InteractionInstance ChcInChair(InteractionInstance feed, Sim actor, IHighChair chair)
        {
            InteractionInstance entry = chair.PutInChair(actor, (Callback)Bind(typeof(Callback), feed, sChcFeedBack));
            sChcFeedInst.SetValue(feed, chair.FeedToddlerInChair(actor));
            return entry;
        }

        // The way there failed: the next one, once. A crib or chair the player clicked himself is not noted, so it stays as ordered.
        static void ChcAgain(InteractionInstance i)
        {
            try
            {
                Sim s = i.InstanceActor;
                ChcWay w;
                if (s == null || !sChcWay.TryGetValue(s.ObjectId.Value, out w) || w.Action != i.Id) return;
                sChcWay.Remove(s.ObjectId.Value);
                if (s.CarryingChildPosture == null || s.CarryingChildPosture.Child != w.Child || i.Cancelled || s.HasExitReason(ExitReason.Canceled | ExitReason.HigherPriorityNext | ExitReason.SuspensionRequested | ExitReason.InterruptionRequested)) return;
                IGameObject ea, next = ChcSeek(s, w.Child, w.Feed != null, w.To, out ea);
                if (next == null || !ChcTry("cribchoice", kChcCrib)) return;
                ChcDone(s.InteractionQueue.PushAsContinuation(w.Feed != null ? ChcInChair(w.Feed, s, (IHighChair)next) : ((ICrib)next).PutInCrib(s), true), kChcCrib);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kChcCrib + 2]++; }
        }

        public abstract class ChcCribHook : Interaction<Sim, Sim>
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                ICrib c = (ICrib)ChcInstead(i, false);
                if (c == null) { if (!RunOrig()) return false; }
                else
                {
                    BeginCommodityUpdates();
                    Actor.InteractionQueue.PushAsContinuation(c.PutInCrib(Actor), true);
                    EndCommodityUpdates(true);
                }
                ChcNote(i, false);
                return true;
            }
            public bool RunOrig() { return false; }
        }

        public abstract class ChcChairHook : Interaction<Sim, Sim>
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                IHighChair c = (IHighChair)ChcInstead(i, true);
                if (c == null) { if (!RunOrig()) return false; }
                else
                {
                    BeginCommodityUpdates();
                    Actor.InteractionQueue.AddNext(ChcInChair(i, Actor, c));
                    EndCommodityUpdates(true);
                }
                ChcNote(i, true);
                return true;
            }
            public bool RunOrig() { return false; }
        }

        public class ChcInCribHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                if (!r) ChcAgain((InteractionInstance)(object)this);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class ChcInChairHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                if (!r) ChcAgain((InteractionInstance)(object)this);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- toddlerbookgone ---------------------------------------------------------------------------------------------

        // The book the player picked. A Sim's own choice picks one at the shelf, so it is always there.
        static BookToddler ChcBook(InteractionInstance i)
        {
            List<object> l = i.Autonomous ? null : i.SelectedObjects;
            return l == null || l.Count == 0 ? null : l[0] as BookToddler;
        }

        static bool ChcGone(InteractionInstance i, BookToddler book)
        {
            try
            {
                if (((Bookshelf)i.Target).Inventory.Contains(book) || !ChcTry("toddlerbookgone", kChcBook)) return false;
                PatchCounters()[kChcBook + 1]++;
                i.InstanceActor.AddExitReason(ExitReason.FailedToStart);  // as EA does when no book is picked
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kChcBook + 2]++; }
            return false;
        }

        public class ChcBookHook
        {
            // EA waits for the bookcase, finds the book gone, ends the action and then goes on with it all the same. The wait is done
            // here first (EA's own answers "it is your turn" at once), because the one in front may be the one who takes the book.
            public bool BookHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                BookToddler book = ChcBook(i);
                Bookshelf shelf = i.Target as Bookshelf;
                if (book != null && shelf != null)
                {
                    if (ShortcutOn("toddlerbookgone") && !shelf.Line.WaitForTurn(i, SimQueue.WaitBehavior.CutAheadOfLowerPrioritySims, ExitReason.Default, Bookshelf.kTimeToWaitInLine)) return false;
                    if (ChcGone(i, book)) return false;
                }
                return BookOrig();
            }
            public bool BookOrig() { return false; }
        }

        // ---- nokidsfast --------------------------------------------------------------------------------------------------

        static readonly int kSwChcNone = SwSlot("nokidsfast");
        static List<Sim> sChcNobody = new List<Sim>();
        public static bool sChcShadow;  // set by the repro: every quick answer is compared with EA's

        // True only when EA's list would be empty: no small child of his own, none in the household, no childcare service, no
        // situation of the daycare. Anything unusual is left to EA's method.
        static bool ChcNobodySmall(Sim s)
        {
            SimDescription d = s.SimDescription;
            Household h = s.Household;
            if (d == null || h == null || d.Service != null || d.Genealogy == null || s.Autonomy == null || s.Autonomy.SituationComponent == null) return false;
            List<Genealogy> own = d.Genealogy.Children;
            for (int i = own.Count - 1; i >= 0; i--)
            {
                IMiniSimDescription c = own[i] == null ? null : own[i].IMiniSimDescription;
                if (c == null || c.ToddlerOrBelow) return false;
            }
            if (!d.TeenOrAbove) return true;
            List<Sim> all = h.Sims;
            for (int i = all.Count - 1; i >= 0; i--) if (all[i] == null || all[i].SimDescription == null || all[i].SimDescription.ToddlerOrBelow) return false;
            List<Situation> situations = s.Autonomy.SituationComponent.Situations;
            for (int i = situations.Count - 1; i >= 0; i--) if (situations[i] is Sims3.Gameplay.ActiveCareer.ActiveCareers.DaycareSituation) return false;
            return true;
        }

        public class ChcKidsHook
        {
            public List<Sim> KidsHook()
            {
                bool nobody = false;
                try { nobody = ChcNobodySmall((Sim)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChcNone + 2]++; }
                if (!nobody || !SwOn(kSwChcNone)) { if (nobody) PatchCounters()[kChcNone]++; return KidsOrig(); }
                int[] c = PatchCounters();
                c[kChcNone + 1]++;
                if (sChcShadow) c[KidsOrig().Count == 0 ? kChcSame : kChcOther]++;
                if (sChcNobody.Count > 0) sChcNobody = new List<Sim>();  // somebody wrote into the shared list
                return sChcNobody;
            }
            public List<Sim> KidsOrig() { return null; }
        }
    }
}
