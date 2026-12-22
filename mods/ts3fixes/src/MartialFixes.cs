using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Martial arts (docs/7500). Eleven switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    //   boardgems        [64000-64002] an advanced board breaker rolls one to three gems per space rock and gets only the last; the others stay
    //     in the save out of the world. Every rolled gem is put next to the board breaker.
    //   sparwinkeep      [64003-64005] cancelling while the last animation plays turns a won match into a loss. A decided match stays decided.
    //   sparwatchend     [64006-64008] spectators of a match that ended without a winner stay for up to three hours. They leave.
    //   sparpregnant     [64009-64011] a tournament challenge can be made with a visibly pregnant Sim, but the match is refused.
    //   boardwatch       [64012-64014] watching a board breaker who has just left throws. The watcher does something else.
    //   dummytrainers    [64015-64017] a second trainer at a training dummy never stops. One trainer at a time; coaching ends with the practice.
    //   dummycancel      [64018-64020] cancelling training while the Sim falls is ignored. The player's cancel counts.
    //   zenfocuskeep     [64021-64023] a Zeniport to a spot that is no longer free costs the whole Meditative Focus. It is kept.
    //   giage            [64024-64026] growing up gives the uniforms of the old age. The new age's are used.
    //   catacombsafe     [64027-64029] martial arts level 6 unlocks "immune to bad catacomb events" and nothing reads it. It works.
    //   toyplayrate      [64030-64032] an adult who has to give up before playing lowers the toddler's learning rate for good. It stays.
    // 64033-64039 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kWmGems = 64000, kWmWin = 64003, kWmAud = 64006, kWmPreg = 64009, kWmLook = 64012, kWmTwo = 64015, kWmFall = 64018, kWmZen = 64021, kWmGi = 64024, kWmTomb = 64027, kWmToy = 64030;
        const BindingFlags kWmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sWmSpar = typeof(MartialArts).GetNestedType("Spar", kWmAll), sWmAud = typeof(MartialArts).GetNestedType("WatchSparMatch", kWmAll), sWmMed = typeof(MartialArts).GetNestedType("Meditate", kWmAll),
            sWmBoard = typeof(BoardBreaker).GetNestedType("Watch", kWmAll), sWmTomb = typeof(Mausoleum).GetNestedType("Explore", kWmAll),
            sWmXyl = typeof(Xylophone).GetNestedType("PlayWith", kWmAll), sWmPeg = typeof(ToyPegBox).GetNestedType("PlayWith", kWmAll);
        static readonly FieldInfo sWmState = WmField(sWmSpar, "mCurrentSparState"), sWmWinner = WmField(sWmAud, "mWinner"), sWmPair = WmField(sWmAud == null ? null : sWmAud.GetNestedType("WatchSparMatchDefinition", kWmAll), "mSparringSims"),
            sWmJig = WmField(sWmMed, "mSitOnFloorJig"), sWmDest = WmField(sWmMed, "mTeleportationDestination"), sWmFade = typeof(MartialArts).GetField("kFadeInAndOutTimeForMeditationTeleportation", kWmAll),
            sWmTrainee = typeof(TrainingDummy).GetField("mTrainee", kWmAll), sWmCoached = typeof(TrainingDummy.Train).GetField("mTrainee", kWmAll), sWmFell = typeof(TrainingDummy.Practice).GetField("mExitPlayFailureAnims", kWmAll),
            sWmLevels = typeof(MartialArts).GetField("sMartialArtsSkillData", kWmAll), sWmSeen = WmField(sWmTomb, "TriggeredEvents"),
            sWmXylKid = WmField(sWmXyl, "mToddler"), sWmPegKid = WmField(sWmPeg, "mToddler"), sWmXylRan = WmField(sWmXyl, "mbHasRun"), sWmPegRan = WmField(sWmPeg, "mbHasRun");
        static readonly MethodInfo sWmOutfit = typeof(MartialArts).GetMethod("BuildOrLookupSimOutfitCache", kWmAll);

        static FieldInfo WmField(Type t, string name) { return t == null ? null : t.GetField(name, kWmAll); }

        static bool WmAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // As WmAct, for a change that can fail: counts only "would". WmDone counts fixed, or errors when the changed state read back is not there.
        static bool WmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        // Pure: is the match decided?
        internal static bool WmDecided(string state) { return state == "ActorWinsMatch" || state == "TargetWinsMatch"; }

        // Pure: the uniform set of an age, as EA's GetUniform picks it; -1 none.
        internal static int WmAgeSet(CASAgeGenderFlags age)
        {
            return age == CASAgeGenderFlags.Teen ? 0 : age == CASAgeGenderFlags.YoungAdult || age == CASAgeGenderFlags.Adult ? 1 : age == CASAgeGenderFlags.Elder ? 2 : -1;
        }

        // Pure: should this trainer stop? practising = the trainee trains at this dummy; replaced = another trainer has taken over.
        internal static bool WmCoachDone(bool practising, bool replaced) { return !practising || replaced; }

        static bool WmHave(string sw, params object[] parts)
        {
            foreach (object p in parts) if (p == null) { AppliedLog().Add(sw + ": EA member not found"); return false; }
            return true;
        }

        static void ApplyMartialFixes()
        {
            Type cb = typeof(GreyedOutTooltipCallback).MakeByRefType(), smc = typeof(StateMachineClient), loop = typeof(InteractionInstance.LoopData);
            if (ShortcutOn("boardgems"))
            {
                Patch(typeof(MartialArts), "UpdateBoardBreakerStatisticsAndProvideRewards", new Type[] { typeof(MartialArts.BoardType), typeof(int) }, typeof(WmRollHook), "RollHook", "RollOrig");
                Patch(typeof(RockGemMetalBase), "GetGemInPriceRange", new Type[] { typeof(float), typeof(float), typeof(bool) }, typeof(WmGemHook), "GemHook", "GemOrig");
                Patch(typeof(BoardBreaker), "SpawnGemAroundMe", new Type[] { typeof(IGameObject) }, typeof(WmSpawnHook), "SpawnHook", "SpawnOrig");
            }
            if (ShortcutOn("sparwinkeep") && WmHave("sparwinkeep", sWmSpar, sWmState))
                Patch(sWmSpar, "CheckIfSomeoneBailedOutOfTheMatch", Type.EmptyTypes, typeof(WmWinHook), "BailHook", "BailOrig");
            if (ShortcutOn("sparwatchend") && WmHave("sparwatchend", sWmSpar, sWmAud, sWmWinner, sWmPair))
                Patch(sWmAud, "WatchDelegate", new Type[] { smc, loop }, typeof(WmAudienceHook), "LoopHook", "LoopOrig");
            if (ShortcutOn("sparpregnant"))
                Patch(typeof(SocialTest), "TestChallengeSpar", new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), cb }, typeof(WmPregnantHook), "TestHook", "TestOrig");
            if (ShortcutOn("boardwatch") && WmHave("boardwatch", sWmBoard))
                Patch(sWmBoard, "Run", Type.EmptyTypes, typeof(WmBoardHook), "RunHook", "RunOrig");
            if (ShortcutOn("dummytrainers") && WmHave("dummytrainers", sWmTrainee, sWmCoached))
            {
                Patch(typeof(TrainingDummy.Train.Definition), "Test", new Type[] { typeof(Sim), typeof(TrainingDummy), typeof(bool), cb }, typeof(WmTrainTestHook), "TestHook", "TestOrig");
                Patch(typeof(TrainingDummy.Train), "TrainLoopDelegate", new Type[] { smc, loop }, typeof(WmTrainLoopHook), "LoopHook", "LoopOrig");
            }
            if (ShortcutOn("dummycancel") && WmHave("dummycancel", sWmFell))
                Patch(typeof(TrainingDummy.Practice), "Cleanup", Type.EmptyTypes, typeof(WmFallHook), "CleanHook", "CleanOrig");
            if (ShortcutOn("zenfocuskeep") && WmHave("zenfocuskeep", sWmMed, sWmJig, sWmDest, sWmFade))
                Patch(sWmMed, "PostTeleportCallback", new Type[] { smc, typeof(IEvent) }, typeof(WmZenHook), "PostHook", "PostOrig");
            if (ShortcutOn("giage") && WmHave("giage", sWmLevels, sWmOutfit))
                Patch(typeof(MartialArts), "GetSimUniforms", new Type[] { typeof(CASAgeGenderFlags) }, typeof(WmGiHook), "GiHook", "GiOrig");
            if (ShortcutOn("catacombsafe") && WmHave("catacombsafe", sWmTomb, sWmSeen))
                Patch(sWmTomb, "TriggerExplorationEvent", typeof(WmTombHook), "EventHook", "EventOrig");
            if (ShortcutOn("toyplayrate") && WmHave("toyplayrate", sWmXyl, sWmPeg, sWmXylKid, sWmPegKid, sWmXylRan, sWmPegRan))
            {
                Patch(sWmXyl, "Cleanup", Type.EmptyTypes, typeof(WmXylHook), "CleanHook", "CleanOrig");
                Patch(sWmPeg, "Cleanup", Type.EmptyTypes, typeof(WmPegHook), "CleanHook", "CleanOrig");
            }
        }

        // ---- boardgems ----
        // EA rolls all gems itself; the ones it overwrites are noted while it rolls and put down right after the one it returns. The roll and
        // the spawn follow each other without a pause.
        static List<IGameObject> sWmRolled, sWmRest;

        public class WmRollHook
        {
            public IGameObject RollHook(MartialArts.BoardType board, int stackSize)
            {
                if (sWmRest != null) foreach (IGameObject g in sWmRest) g.Destroy();  // never put down (EA's caller always does)
                sWmRest = null;
                sWmRolled = new List<IGameObject>();
                List<IGameObject> rolled;
                IGameObject last;
                try { last = RollOrig(board, stackSize); }
                finally { rolled = sWmRolled; sWmRolled = null; }
                if (last != null) rolled.Remove(last);
                if (rolled.Count > 0 && WmTry("boardgems", kWmGems)) sWmRest = rolled;  // counted when they lie there
                return last;
            }
            public IGameObject RollOrig(MartialArts.BoardType board, int stackSize) { return null; }
        }

        public class WmGemHook
        {
            public static IGameObject GemHook(float minimum, float maximum, bool setCollected)
            {
                IGameObject g = GemOrig(minimum, maximum, setCollected);
                if (g != null && sWmRolled != null) sWmRolled.Add(g);
                return g;
            }
            public static IGameObject GemOrig(float minimum, float maximum, bool setCollected) { return null; }
        }

        public class WmSpawnHook
        {
            public void SpawnHook(IGameObject gem)
            {
                List<IGameObject> rest = sWmRest;
                sWmRest = null;
                SpawnOrig(gem);
                if (rest == null) return;
                bool all = true;
                foreach (IGameObject g in rest) { SpawnOrig(g); if (g.HasBeenDestroyed || !g.InWorld) all = false; }  // EA destroys a gem it finds no place for
                WmDone(all, kWmGems);
            }
            public void SpawnOrig(IGameObject gem) { }
        }

        // ---- sparwinkeep ----
        public class WmWinHook
        {
            public void BailHook()
            {
                Interaction<Sim, Sim> i = (Interaction<Sim, Sim>)(object)this;
                if (WmDecided(sWmState.GetValue(this).ToString()) && (i.Actor.HasExitReason(ExitReason.UserCanceled) || i.Target.HasExitReason(ExitReason.UserCanceled)) && WmAct("sparwinkeep", kWmWin)) return;
                BailOrig();
            }
            public void BailOrig() { }
        }

        // ---- sparwatchend ----
        static bool WmFights(SimDescription d)
        {
            Sim s = d == null ? null : d.CreatedSim;
            return s != null && s.InteractionQueue != null && (sWmSpar.IsInstanceOfType(s.InteractionQueue.RunningInteraction) || sWmSpar.IsInstanceOfType(s.CurrentInteraction));
        }

        public class WmAudienceHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                LoopOrig(smc, loopData);
                Interaction<Sim, Sim> i = (Interaction<Sim, Sim>)(object)this;
                if (sWmWinner.GetValue(this) != null || i.Actor.HasExitReason(ExitReason.Finished)) return;
                SimDescription[] pair = sWmPair.GetValue(i.InteractionDefinition) as SimDescription[];
                if (pair == null || WmFights(pair[0]) || WmFights(pair[1])) return;
                if (WmTry("sparwatchend", kWmAud)) { i.Actor.AddExitReason(ExitReason.Finished); WmDone(i.Actor.HasExitReason(ExitReason.Finished), kWmAud); }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        // ---- sparpregnant ----
        public class WmPregnantHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback);
                if (r && (actor.SimDescription.IsVisuallyPregnant || target.SimDescription.IsVisuallyPregnant) && WmAct("sparpregnant", kWmPreg)) return false;
                return r;
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- boardwatch ----
        public class WmBoardHook
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                catch (ArgumentOutOfRangeException)
                {
                    // EA reads ActorsUsingMe[0] right after the walk; nothing has started yet
                    Interaction<Sim, BoardBreaker> i = (Interaction<Sim, BoardBreaker>)(object)this;
                    if (i.StandardEntryCalled || i.Target == null || i.Target.ActorsUsingMe.Count > 0 || !WmAct("boardwatch", kWmLook)) throw;
                    return false;
                }
            }
            public bool RunOrig() { return false; }
        }

        // ---- dummytrainers ----
        static TrainingDummy.Practice WmPractice(Sim trainee, TrainingDummy dummy)
        {
            if (trainee == null || trainee.HasBeenDestroyed) return null;
            TrainingDummy.Practice p = trainee.CurrentInteraction as TrainingDummy.Practice;
            return p != null && p.Target == dummy ? p : null;
        }

        public class WmTrainTestHook
        {
            public bool TestHook(Sim a, TrainingDummy target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                TrainingDummy.Practice p = WmPractice(sWmTrainee.GetValue(target) as Sim, target);
                TrainingDummy.Train other = p == null ? null : p.LinkedInteractionInstance as TrainingDummy.Train;
                return other == null || other.Actor == a || !WmAct("dummytrainers", kWmTwo);
            }
            public bool TestOrig(Sim a, TrainingDummy target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class WmTrainLoopHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                LoopOrig(smc, loopData);
                TrainingDummy.Train i = (TrainingDummy.Train)(object)this;
                TrainingDummy.Practice p = WmPractice(sWmCoached.GetValue(i) as Sim, i.Target);
                TrainingDummy.Train now = p == null ? null : p.LinkedInteractionInstance as TrainingDummy.Train;
                if (WmCoachDone(p != null, now != null && now != i) && !i.Actor.HasExitReason(ExitReason.Finished) && WmTry("dummytrainers", kWmTwo))
                {
                    i.Actor.AddExitReason(ExitReason.Finished);
                    WmDone(i.Actor.HasExitReason(ExitReason.Finished), kWmTwo);
                }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        // ---- dummycancel ----
        public class WmFallHook
        {
            public void CleanHook()
            {
                TrainingDummy.Practice i = (TrainingDummy.Practice)(object)this;
                bool cancelled = (bool)sWmFell.GetValue(i) && (i.Actor.HasExitReason(ExitReason.UserCanceled) || (i.Cancelled && i.CancelledReason == ExitReason.UserCanceled));
                CleanOrig();
                if (!cancelled || i.Actor.InteractionQueue == null) return;
                InteractionInstance again = null;  // the one EA pushed after the fall; a practice the player queued has its own group
                foreach (InteractionInstance q in i.Actor.InteractionQueue.InteractionList)
                    if (q != i && q is TrainingDummy.Practice && q.PushedAsContinuation && q.GroupId == i.GroupId) again = q;
                if (again == null || !WmTry("dummycancel", kWmFall)) return;
                i.Actor.InteractionQueue.RemoveInteractionByRef(again);
                WmDone(!i.Actor.InteractionQueue.HasInteraction(again), kWmFall);
            }
            public void CleanOrig() { }
        }

        // ---- zenfocuskeep ----
        public class WmZenHook
        {
            public void PostHook(StateMachineClient sender, IEvent evt)
            {
                Interaction<Sim, Sim> i = (Interaction<Sim, Sim>)(object)this;
                GameObject jig = sWmJig.GetValue(this) as GameObject;
                if (jig == null || World.TestObjectPlacement(jig.ObjectId, TestObjectPlacementBooleans.Routable, (Vector3)sWmDest.GetValue(this)) || !WmTry("zenfocuskeep", kWmZen)) { PostOrig(sender, evt); return; }
                i.Actor.FadeIn(false, (float)sWmFade.GetValue(null));  // EA's steps without the removal of the moodlet; Run resumes it
                i.Actor.AddExitReason(ExitReason.Finished);
                WmDone(i.Actor.HasExitReason(ExitReason.Finished), kWmZen);
            }
            public void PostOrig(StateMachineClient sender, IEvent evt) { }
        }

        // ---- giage ----
        public class WmGiHook
        {
            public List<SimOutfit> GiHook(CASAgeGenderFlags age)
            {
                MartialArts m = (MartialArts)(object)this;
                int set = WmAgeSet(age);
                IDictionary levels = sWmLevels.GetValue(null) as IDictionary;
                if (set == -1 || levels == null || set == WmAgeSet(m.SkillOwner.Age) || !WmTry("giage", kWmGi)) return GiOrig(age);
                List<SimOutfit> list = null;
                for (int level = m.SkillLevel; level >= 1; level--)
                {
                    if (!levels.Contains(level)) continue;
                    SimOutfit o = (SimOutfit)sWmOutfit.Invoke(m, new object[] { levels[level], set });
                    if (o == null) continue;
                    if (list == null) list = new List<SimOutfit>();
                    list.Add(o);
                }
                WmDone(list != null, kWmGi);  // none: no uniform of the next age could be made
                return list;
            }
            public List<SimOutfit> GiOrig(CASAgeGenderFlags age) { return null; }
        }

        // ---- catacombsafe ----
        const int kWmHorrified = 6;  // Mausoleum.ExplorationEvents.Horrified (private enum)

        public class WmTombHook
        {
            public void EventHook(int eventToTrigger)
            {
                if (eventToTrigger == kWmHorrified)
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    MartialArts m = s.SkillManager.GetSkill<MartialArts>(SkillNames.MartialArts);
                    // a mummy has EA's own good outcome here
                    if (m != null && m.ImmuneToBadCatacombEvents && !s.SimDescription.IsMummy && WmAct("catacombsafe", kWmTomb))
                    {
                        ((List<int>)sWmSeen.GetValue(this)).Add(eventToTrigger);
                        return;
                    }
                }
                EventOrig(eventToTrigger);
            }
            public void EventOrig(int eventToTrigger) { }
        }

        // ---- toyplayrate ----
        // EA adds the boost after StandardEntry and takes it back whenever mbHasRun is set, which happens earlier.
        static void WmToy(InteractionInstance i, FieldInfo ran, FieldInfo kid)
        {
            if ((bool)ran.GetValue(i) && !i.StandardEntryCalled && kid.GetValue(i) != null && WmTry("toyplayrate", kWmToy)) { kid.SetValue(i, null); WmDone(kid.GetValue(i) == null, kWmToy); }
        }

        public class WmXylHook
        {
            public void CleanHook() { WmToy((InteractionInstance)(object)this, sWmXylRan, sWmXylKid); CleanOrig(); }
            public void CleanOrig() { }
        }

        public class WmPegHook
        {
            public void CleanHook() { WmToy((InteractionInstance)(object)this, sWmPegRan, sWmPegKid); CleanOrig(); }
            public void CleanOrig() { }
        }
    }
}
