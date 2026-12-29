using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Six more slips in EA's code (docs/12603), each with its own switch, all on. [verified, decompiled]
    //   petinvestigate: Sim.CatDogInvestigate gives up when the pet HAS reached the thing it wants to look at; the animation only plays when the way was blocked.
    //   wildtraits: TraitManager.GetRandomElement also draws hidden traits (vampire, fairy, simbot ...). "Going wild" takes three traits and cannot give a hidden one back.
    //   tattootime: Tattooing.GetTimeToTattoo uses Min(0, skill) for the upper bound: the longest time never gets shorter.
    //   streaktime: Sim.Streak ends after the time of a dance (tuned 30) instead of the time to streak (60), and a dance swallows the player's cancel.
    //   gemrecord: Collecting.Collected writes the raw value of a new gem over the most expensive cut in the journal.
    //   buildcase: Skill.GetSuccessChance divides whole numbers (Logic 4 of 7 = always), and a case that succeeds shows the text of a failed one.
    // Counters: three each (would / put right / errors) from petinvestigate [120882], wildtraits [120885], tattootime [120888], streaktime [120891], gemrecord [120894], buildcase [120897-120899].
    public static partial class Fixes
    {
        const int kSmPet = 120882, kSmWild = 120885, kSmInk = 120888, kSmStreak = 120891, kSmGem = 120894, kSmCase = 120897;
        const BindingFlags kSmInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, kSmStat = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const ulong kSmCaseWon = 0xb0efddbf370c3aa8UL;  // EA's own text of the police work: "Your undercover work is a great step towards building a case ... a job performance boost"
        delegate GameObject SmFind(Vector3 at, GameObject.GetObjectForCommonInteractionAdditionalTest test);
        static readonly Type sSmLook = typeof(Sim).GetNestedType("CatDogInvestigate", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly MethodInfo sSmFindM = typeof(GameObject).GetMethod("GetObjectForCommonInteraction", kSmStat, null, new Type[] { typeof(Vector3), typeof(GameObject.GetObjectForCommonInteractionAdditionalTest) }, null);
        static readonly MethodInfo sSmDance = typeof(Sim.Streak).GetMethod("DanceLoop", kSmInst);
        static readonly FieldInfo sSmRadio = typeof(Sim.Streak).GetField("mRadioToDanceWith", kSmInst);
        static readonly FieldInfo sSmChecked = typeof(Sim.Streak).GetField("mLastPoliceCheckTime", kSmInst);
        static readonly FieldInfo sSmCaught = typeof(Sim.Streak).GetField("mChanceToBeCaught", kSmInst);
        static readonly FieldInfo sSmGems = typeof(Collecting).GetField("mGemData", kSmInst);
        static readonly Type sSmGemT = typeof(Collecting).GetNestedType("GemStats", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sSmCut = sSmGemT == null ? null : sSmGemT.GetField("mostExpensiveCutValue", kSmInst);
        static readonly FieldInfo sSmLeft = typeof(LawEnforcement.BuildCaseTone).GetField("mIndependentTaskTimeLeft", kSmInst);

        static object SmNum(Type t, string name) { return t.GetField(name, kSmStat).GetValue(null); }

        static void ApplySixMore()
        {
            if (sSmLook != null && sSmFindM != null) Patch(sSmLook, "Run", Type.EmptyTypes, typeof(SmLookHook), "LookHook", "LookOrig");
            else AppliedLog().Add("petinvestigate: Sim.CatDogInvestigate not found, not patched");
            Patch(typeof(TraitManager), "GetRandomElement", Type.EmptyTypes, typeof(SmTraitHook), "DrawHook", "DrawOrig");
            Patch(typeof(BuffGoingWild), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(SmWildHook), "OverHook", "OverOrig");
            Patch(typeof(Tattooing), "GetTimeToTattoo", new Type[] { typeof(Sim) }, typeof(SmInkHook), "InkHook", "InkOrig");
            if (sSmDance != null && sSmRadio != null && sSmChecked != null && sSmCaught != null)
                Patch(typeof(Sim.Streak), "StreakLoop", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(SmStreakHook), "RunHook", "RunOrig");
            else AppliedLog().Add("streaktime: Sim.Streak has other fields, not patched");
            if (sSmGems != null && sSmCut != null) Patch(typeof(Collecting), "Collected", new Type[] { typeof(RockGemMetalBase), typeof(bool).MakeByRefType() }, typeof(SmGemHook), "GemHook", "GemOrig");
            else AppliedLog().Add("gemrecord: Collecting.mGemData not found, not patched");
            Patch(typeof(Skill), "GetSuccessChance", new Type[] { typeof(int), typeof(int), typeof(int) }, typeof(SmChanceHook), "ChanceHook", "ChanceOrig");
            if (sSmLeft != null) Patch(typeof(LawEnforcement.BuildCaseTone), "OnTimePassed", new Type[] { typeof(InteractionInstance), typeof(float), typeof(float) }, typeof(SmCaseHook), "CaseHook", "CaseOrig");
            else AppliedLog().Add("buildcase: BuildCaseTone.mIndependentTaskTimeLeft not found, only the chance is patched");
        }

        // what the pets of a test did (harness only)
        static int sSmPlayed, sSmWalked;

        // beside the hook: the hook waits, and a save may not hold a type of ours among its variables
        static GameObject SmThing(Sim pet)
        {
            Lot lot = pet.LotCurrent;
            SmFind find = (SmFind)Delegate.CreateDelegate(typeof(SmFind), sSmFindM); // bind-ok: static method
            return find(pet.Position, delegate(GameObject o) { return o.LotCurrent == lot; });
        }

        public abstract class SmLookHook : Interaction<Sim, Sim>
        {
            public bool LookHook()
            {
                if (!ShortcutOn("petinvestigate"))
                {
                    Vector3 from = Actor.Position;
                    PatchCounters()[kSmPet]++;
                    bool r = LookOrig();
                    if (!r && (Actor.Position - from).Length() > 0.5f) sSmWalked++;
                    return r;
                }
                GameObject thing = SmThing(Actor);
                if (thing == null || !Actor.RouteToObjectRadius(thing, RandomUtil.GetFloat(1f, 3f))) return false;
                EnterStateMachine("catdoginvestigate", "Enter", "x");
                BeginCommodityUpdates();
                AnimateSim("Investigate");
                EndCommodityUpdates(true);
                AnimateSim("Exit");
                sSmPlayed++;
                PatchCounters()[kSmPet + 1]++;
                return true;
            }

            public bool LookOrig() { return false; } // receives Sim.CatDogInvestigate.Run
        }

        public class SmTraitHook
        {
            // callers: going wild, death by the mummy's curse (twice), a new simbot: all of them make room for a visible trait
            public Trait DrawHook()
            {
                if (!ShortcutOn("wildtraits")) { PatchCounters()[kSmWild]++; return DrawOrig(); }
                TraitManager tm = (TraitManager)(object)this;
                List<Trait> seen = new List<Trait>();
                foreach (Trait t in tm.List) if (t.IsVisible) seen.Add(t);
                if (seen.Count == 0) return DrawOrig();
                PatchCounters()[kSmWild + 1]++;
                return RandomUtil.GetRandomObjectFromList(seen);
            }

            public Trait DrawOrig() { return null; } // receives TraitManager.GetRandomElement
        }

        public class SmWildHook
        {
            // for a Sim who is wild right now, or in a save: EA's AddElement refuses hidden traits
            public void OverHook(BuffManager bm, BuffInstance bi)
            {
                OverOrig(bm, bi);
                if (!ShortcutOn("wildtraits")) return;
                BuffGoingWild.BuffInstanceGoingWild wild = bi as BuffGoingWild.BuffInstanceGoingWild;
                if (wild == null || bm.Actor == null) return;
                TraitManager tm = bm.Actor.TraitManager;
                for (int i = 0; i < wild.TraitsRemoved.Count; i++)
                    if (!tm.HasElement(wild.TraitsRemoved[i]) && tm.AddHiddenElement(wild.TraitsRemoved[i])) PatchCounters()[kSmWild + 1]++;
            }

            public void OverOrig(BuffManager bm, BuffInstance bi) { } // receives BuffGoingWild.OnRemoval
        }

        public class SmInkHook
        {
            public static float InkHook(Sim actor)
            {
                if (!ShortcutOn("tattootime")) { PatchCounters()[kSmInk]++; return InkOrig(actor); }
                Type t = typeof(Tattooing);
                int max = SkillManager.GetStaticSkill(SkillNames.Tattooing).MaxSkillLevel;
                int level = Math.Max(0, actor.SkillManager.GetSkillLevel(SkillNames.Tattooing));
                float from = MathHelpers.LinearInterpolate(0f, max, (float)SmNum(t, "kTimeMinTattooAtMinSkill"), (float)SmNum(t, "kTimeMinTattooAtMaxSkill"), level);
                float to = MathHelpers.LinearInterpolate(0f, max, (float)SmNum(t, "kTimeMaxTattooAtMinSkill"), (float)SmNum(t, "kTimeMaxTattooAtMaxSkill"), level);
                PatchCounters()[kSmInk + 1]++;
                return RandomUtil.RandomFloatGaussianDistribution(from, to);
            }

            public static float InkOrig(Sim actor) { return 0f; } // receives Tattooing.GetTimeToTattoo
        }

        // the last round of the last streaker (harness only)
        static float sSmRound;

        public abstract class SmStreakHook : Interaction<Sim, Sim>
        {
            public void RunHook(StateMachineClient smc, LoopData ld)
            {
                sSmRound = ld.mLifeTime;
                if (!ShortcutOn("streaktime")) { PatchCounters()[kSmStreak]++; RunOrig(smc, ld); return; }
                Type t = typeof(Sim.Streak);
                bool over = ld.mLifeTime > (float)SmNum(t, "kTimeToStreak");
                if (over || Actor.LotCurrent.IsTeenOrYoungerOnLot() || Actor.LotCurrent.IsPoliceOnLot()) { Actor.AddExitReason(ExitReason.Finished); return; }
                if (ld.mLifeTime > (int)SmNum(t, "kTimeToDance")) PatchCounters()[kSmStreak + 1]++;
                if (ld.mLifeTime - (float)sSmChecked.GetValue(this) > (float)SmNum(t, "kPoliceCheckTimer"))
                {
                    if (RandomUtil.RandomChance01((float)sSmCaught.GetValue(this)))
                    {
                        CaughtSituation caught = CaughtSituation.Create(Actor.LotCurrent, Actor, TNSNames.BustedStreaking);
                        caught.FineAmount = (int)SmNum(t, "kFineForStreaking");
                        Actor.AddExitReason(ExitReason.Finished);
                        Actor.BuffManager.AddElement(BuffNames.BeingWatched, Origin.FromGettingCaught);
                        return;
                    }
                    sSmChecked.SetValue(this, ld.mLifeTime);
                }
                if (RandomUtil.RandomChance01((float)SmNum(t, "kChanceToTryToDance")))
                {
                    IStereo radio = null;
                    foreach (IStereo s in Actor.LotCurrent.GetObjects<IStereo>()) if (s.IsTurnedOn()) { radio = s; break; }
                    sSmRadio.SetValue(this, radio);
                    if (radio != null && Actor.RouteToObjectRadialRange(radio, (float)SmNum(t, "kMinRadiusToDance"), (float)SmNum(t, "kMaxRadiusToDance")))
                    {
                        EnterStateMachine("stereo", "Enter", "x");
                        AnimateSim("Dance_PosA");
                        DoLoop(ExitReason.Default, (InsideLoopFunction)Bind(typeof(InsideLoopFunction), this, sSmDance), mCurrentStateMachine);
                        bool stop = Actor.HasExitReason(ExitReason.UserCanceled);
                        Actor.ClearExitReasons();
                        AnimateSim("Exit");
                        if (stop) { Actor.AddExitReason(ExitReason.UserCanceled); return; }
                    }
                }
                Route route = Actor.CreateRoute();
                route.SetOption(Route.RouteOption.DoLineOfSightCheckUserOverride, true);
                int tries = (int)SmNum(t, "kMaxRouteAttempts");
                while (!route.PlanToPoint(Actor.LotCurrent.GetRandomPosition(true, true)).Succeeded())
                    if (tries-- <= 0) { Actor.AddExitReason(ExitReason.RouteFailed); return; }
                Actor.DoRoute(route);
            }

            public void RunOrig(StateMachineClient smc, LoopData ld) { } // receives Sim.Streak.StreakLoop
        }

        public class SmGemHook
        {
            static object Stats(Collecting c, RockGemMetalBase item)
            {
                System.Collections.IDictionary all = sSmGems.GetValue(c) as System.Collections.IDictionary;
                return all == null || !all.Contains(item.Guid) ? null : all[item.Guid];
            }

            public void GemHook(RockGemMetalBase item, out bool done)
            {
                Collecting c = (Collecting)(object)this;
                object stats = Stats(c, item);
                float best = stats == null ? 0f : (float)sSmCut.GetValue(stats);
                GemOrig(item, out done);
                if (stats == null || (float)sSmCut.GetValue(stats) >= best) return;
                if (!ShortcutOn("gemrecord")) { PatchCounters()[kSmGem]++; return; }
                sSmCut.SetValue(stats, best);
                PatchCounters()[kSmGem + 1]++;
            }

            public void GemOrig(RockGemMetalBase item, out bool done) { done = false; } // receives Collecting.Collected(RockGemMetalBase, out bool)
        }

        public class SmChanceHook
        {
            public static float ChanceHook(int from, int to, int level)
            {
                if (!ShortcutOn("buildcase")) { PatchCounters()[kSmCase]++; return ChanceOrig(from, to, level); }
                // the comment at the tuning: 0 % at the lower level, 100 % at the upper one, a straight line between them
                if (to <= from || level <= from) return 0f;
                return level >= to ? 100f : 100f * (level - from) / (to - from);
            }

            public static float ChanceOrig(int from, int to, int level) { return 0f; } // receives Skill.GetSuccessChance(int, int, int)
        }

        static string sSmText;

        public class SmCaseHook
        {
            public void CaseHook(InteractionInstance work, float total, float delta)
            {
                LawEnforcement.BuildCaseTone tone = (LawEnforcement.BuildCaseTone)(object)this;
                if (!ShortcutOn("buildcase") || tone.Career == null || (float)sSmLeft.GetValue(tone) > delta) { CaseOrig(work, total, delta); return; }
                Type t = typeof(LawEnforcement.BuildCaseTone);
                SimDescription me = tone.Career.OwnerDescription;
                int logic = me.SkillManager.GetSkillLevel(SkillNames.Logic);
                bool won = logic >= 1 && RandomUtil.RandomChance(Skill.GetSuccessChance((int)SmNum(t, "kMinimumLogicSkillForSuccess"), (int)SmNum(t, "kMaximumLogicSkillForSuccess"), logic));
                if (!won) { SmLost(tone, me); work.CurrentTone = null; return; }
                sSmLeft.SetValue(tone, 0f);
                tone.Career.AddPerformance((float)SmNum(t, "kPerformanceChangeOnSuccess"));
                sSmText = Localization.HasLocalizationString(kSmCaseWon) ? Localization.LocalizeString(kSmCaseWon) : null;
                if (!string.IsNullOrEmpty(sSmText)) tone.Career.ShowOccupationTNS(sSmText);
                work.CurrentTone = null;
                PatchCounters()[kSmCase + 1]++;
            }

            static void SmLost(LawEnforcement.BuildCaseTone tone, SimDescription me)
            {
                sSmLeft.SetValue(tone, 0f);
                sSmText = Localization.LocalizeString(me.IsFemale, "Gameplay/Careers/LawEnforcement/BuildCaseTone:BuildCaseSuccessText");  // EA's name for it, the text is the one of a failure
                tone.Career.ShowOccupationTNS(sSmText);
                foreach (Relationship r in Relationship.GetRelationships(me))
                {
                    SimDescription other = r.GetOtherSimDescription(me);
                    if (other != null && other.CareerManager != null && other.CareerManager.Occupation is LawEnforcement)
                        r.LTR.UpdateLiking((float)SmNum(typeof(LawEnforcement.BuildCaseTone), "kRelationshipChangeOnFailure"));
                }
            }

            public void CaseOrig(InteractionInstance work, float total, float delta) { } // receives LawEnforcement.BuildCaseTone.OnTimePassed
        }
    }
}
