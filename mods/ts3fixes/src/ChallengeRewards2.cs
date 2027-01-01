using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Skill challenges whose promised benefit nothing in EA's code asks for, second part (docs/12226). One switch per challenge;
    // ON only where EA's text or data gives everything needed. [verified, decompiled]. No tuning value changes. Counters are
    // would / fixed / errors. EA's own counters decide, so challenges that are complete in a save count at once.
    //
    //   progreeter     [114300-114302] ON: Professional Greeter: an Excitable Sim gets the Excited moodlet for every new Sim met with the
    //                                       Sim Finder (EA's moodlet takes no other Sim)
    //   fireflyall     [114303-114305] ON: Firefly Collector: complete with all kinds of fireflies the game has (8; EA asks for 10)
    //   felinefisher   [114306-114308] OFF: Feline Fisher: rare fish weigh more (the number is our choice: EA's one for beetles)
    //   fireflycatch   [114309-114311] OFF: Firefly Collector: catching insects never fails (our choice: EA's Beetle Collector rule)
    //   neverrefuse    [114312-114314] OFF: Frequent Flyer: no refused jumps (our choice: what the refusal turns into)
    public static partial class Fixes
    {
        const int kChtGreet = 114300, kChtAll = 114303, kChtFish = 114306, kChtCatch = 114309, kChtJump = 114312;
        const BindingFlags kChtFlags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ChtDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ChtTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ChtDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ChtHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sChtGlow = typeof(Collecting).GetField("mGlowBugData", kChtFlags), sChtCatchTemp = typeof(InsectJig.CatchInsect).GetField("mTempInsect", kChtFlags),
            sChtEatTemp = typeof(InsectJig.CatchAndEat).GetField("mTempInsect", kChtFlags);
        static FieldInfo sChtBeetle;

        static void ApplyChallengeRewards2()
        {
            bool eaGlow = ShortcutOn("fireflycatch") && ChtEaFirefly();  // read before anything is swapped
            if (ShortcutOn("progreeter"))
                Patch(typeof(SocialNetworkingSkill), "AddSimsMetViaSimFinderApp", new Type[] { typeof(uint) }, typeof(ChtGreetHook), "MetHook", "MetOrig");
            if (ShortcutOn("felinefisher"))
            {
                foreach (Type t in typeof(CatHuntingComponent).GetNestedTypes(kChtFlags))
                    if (sChtBeetle == null) sChtBeetle = t.GetField("kAddedBeetleWeightCreepyCrawling", kChtFlags);
                if (ChtHave("felinefisher", sChtBeetle, "CatHuntingComponent kAddedBeetleWeightCreepyCrawling"))
                    Patch(typeof(Terrain.CatFishHere), "GetCaughtFishType", Type.EmptyTypes, typeof(ChtFishHook), "FishHook", "FishOrig");
            }
            // Also on simler90's core, whose own count is 8: EA's or his answer comes first, and this adds only what is missing.
            if (ShortcutOn("fireflyall") && ChtHave("fireflyall", sChtGlow, "Collecting.mGlowBugData"))
                Patch(typeof(Collecting), "IsGlowBugCollector", Type.EmptyTypes, typeof(ChtGlowHook), "DoneHook", "DoneOrig");
            if (ShortcutOn("fireflycatch") && ChtHave("fireflycatch", sChtCatchTemp, "CatchInsect.mTempInsect") && ChtHave("fireflycatch", sChtEatTemp, "CatchAndEat.mTempInsect"))
            {
                if (eaGlow) Patch(typeof(Collecting), "IsBeetleCollector", Type.EmptyTypes, typeof(ChtBeetleHook), "DoneHook", "DoneOrig");
                else AppliedLog().Add("fireflycatch: Collecting.IsGlowBugCollector is not EA's (simler90's core has its own benefit): not installed");
            }
            if (ShortcutOn("neverrefuse"))
            {
                // one hook class each: a stub can hold one original only. Seven of the eight bodies only return a static field, a shape
                // Patch refuses; they go in because the game never inlines them (Fixes.CallvirtOnly)
                Patch(typeof(FireWallJump), "get_JumpTuning", Type.EmptyTypes, typeof(ChtFireWallJumpHook), "TuningHook", "TuningOrig");
                Patch(typeof(GateJump), "get_JumpTuning", Type.EmptyTypes, typeof(ChtGateJumpHook), "TuningHook", "TuningOrig");
                Patch(typeof(WaterJump), "get_JumpTuning", Type.EmptyTypes, typeof(ChtWaterJumpHook), "TuningHook", "TuningOrig");
                Patch(typeof(Cavaletti), "get_JumpTuning", Type.EmptyTypes, typeof(ChtCavalettiHook), "TuningHook", "TuningOrig");
                Patch(typeof(ScaryJump), "get_JumpTuning", Type.EmptyTypes, typeof(ChtScaryJumpHook), "TuningHook", "TuningOrig");
                Patch(typeof(MultiStateJump), "get_JumpTuning", Type.EmptyTypes, typeof(ChtMultiStateJumpHook), "TuningHook", "TuningOrig");
                Patch(typeof(FireRingJump), "get_JumpTuning", Type.EmptyTypes, typeof(ChtFireRingJumpHook), "TuningHook", "TuningOrig");
                Patch(typeof(WallJump), "get_JumpTuning", Type.EmptyTypes, typeof(ChtWallJumpHook), "TuningHook", "TuningOrig");
            }
        }

        // EA's body by its IL hash (tools/autshadow-il-hashes.ts --hash-file; simler90's is another one).
        static bool ChtEaFirefly()
        {
            try
            {
                MethodInfo m = typeof(Collecting).GetMethod("IsGlowBugCollector", kChtFlags, null, Type.EmptyTypes, null);
                return m != null && AutShadowCore.MethodIlHash(AutShadowCore.SigKey(m), m, new Dictionary<Module, Dictionary<int, string>>()) == 0x4697a8ba9f536353UL;
            }
            catch (Exception) { return false; }
        }

        // The Sim whose own thread asks; null for the journal and everything else.
        static Sim ChtAsker() { return GameObject.GetObject<Sim>(Simulator.CurrentTask); }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The chance for the second pick so that both together come out as if "added" had been put on EA's weights.
        internal static float ChtFishChance(float total, float added) { return total <= 0f || added <= 0f ? 0f : added / (total + added); }

        // EA's two numbers for beetles: [0] Rare, [1] ExtraordinarilyUnusual.
        internal static float ChtFishAdded(MinorPetRarity r, int[] more)
        {
            return more == null || more.Length < 2 ? 0f : r == MinorPetRarity.Rare ? more[0] : r == MinorPetRarity.ExtraordinarilyUnusual ? more[1] : 0f;
        }

        // Every kind the game has is in the collection.
        internal static bool ChtAllFound(int kinds, int found) { return kinds > 0 && found >= kinds; }

        // ---- Professional Greeter ----------------------------------------------------------------------------------------

        // The meeting that completes the challenge does not give the moodlet yet; every one after it does. Only for Excitable Sims:
        // BuffExcited.ShouldAdd takes no others, its text is about them, and most of EA's givers ask for the trait too. Nothing is
        // counted for the others, nor when the moodlet refuses for another reason of EA's (another moodlet blocks it).
        public class ChtGreetHook
        {
            public void MetHook(uint simsMet)
            {
                SocialNetworkingSkill skill = (SocialNetworkingSkill)(object)this;
                bool done = false;
                try { done = simsMet > 0 && skill.IsProfessionalGreeter(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChtGreet + 2]++; }
                MetOrig(simsMet);
                try
                {
                    Sim s = !done || skill.SkillOwner == null ? null : skill.SkillOwner.CreatedSim;
                    if (s == null || s.BuffManager == null || s.TraitManager == null || !s.TraitManager.HasElement(TraitNames.Excitable) || !ChtTry("progreeter", kChtGreet)) return;
                    if (s.BuffManager.AddElement(BuffNames.Excited, Origin.FromPhoneCall)) ChtDone(s.BuffManager.HasElement(BuffNames.Excited), kChtGreet);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChtGreet + 2]++; }
            }
            public void MetOrig(uint simsMet) { }
        }

        // ---- Firefly Collector -------------------------------------------------------------------------------------------

        // EA's text: "Catch all the different fireflies". EA asks for 10 kinds, the game's data has 8.
        public class ChtGlowHook
        {
            public bool DoneHook()
            {
                bool done = DoneOrig();
                try
                {
                    IDictionary have = done ? null : sChtGlow.GetValue(this) as IDictionary;
                    if (have == null || have.Count == 0) return done;
                    int kinds = 0, found = 0;
                    foreach (KeyValuePair<InsectType, InsectData> d in InsectData.sData)
                        if (d.Value is GlowBugData && d.Value.ShowInCollectionJournal) { kinds++; if (have.Contains(d.Key)) found++; }
                    if (!ChtAllFound(kinds, found) || !ChtTry("fireflyall", kChtAll)) return done;
                    ChtDone(true, kChtAll);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChtAll + 2]++; }
                return done;
            }
            public bool DoneOrig() { return false; }
        }

        // EA's roll in CatchInsect and CatchAndEat is "beetle collector, or an opportunity, or the chance". The first question of
        // the catching Sim after his insect is made is that roll. Later ones, and the journal's, are about the challenge itself.
        public class ChtBeetleHook
        {
            public bool DoneHook()
            {
                bool done = DoneOrig();
                if (done) return true;
                try
                {
                    Collecting skill = (Collecting)(object)this;
                    Sim s = skill.SkillOwner == null ? null : skill.SkillOwner.CreatedSim;
                    if (s == null || Simulator.CurrentTask != s.ObjectId || !ChtRoll(s.CurrentInteraction)) return false;
                    if (!skill.IsGlowBugCollector() || !ChtTry("fireflycatch", kChtCatch)) return false;
                    ChtDone(true, kChtCatch);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChtCatch + 2]++; }
                return false;
            }
            public bool DoneOrig() { return false; }
        }

        static readonly List<InteractionInstance> sChtRolled = new List<InteractionInstance>();  // catches still going on that have rolled

        static bool ChtRoll(InteractionInstance ii)
        {
            FieldInfo f = ii is InsectJig.CatchInsect ? sChtCatchTemp : ii is InsectJig.CatchAndEat ? sChtEatTemp : null;
            if (f == null || f.GetValue(ii) == null || sChtRolled.Contains(ii)) return false;
            for (int i = sChtRolled.Count - 1; i >= 0; i--)
            {
                Sim a = sChtRolled[i].InstanceActor;
                if (a == null || a.HasBeenDestroyed || a.CurrentInteraction != sChtRolled[i]) sChtRolled.RemoveAt(i);
            }
            sChtRolled.Add(ii);
            return true;
        }

        // ---- Feline Fisher -----------------------------------------------------------------------------------------------

        public class ChtFishHook
        {
            public FishType FishHook()
            {
                FishType fish = FishOrig();
                try
                {
                    Sim cat = ((InteractionInstance)(object)this).InstanceActor;
                    CatHuntingSkill k = cat == null ? null : cat.SkillManager.GetSkill<CatHuntingSkill>(SkillNames.CatHunting);
                    if (k == null || !k.OppFelineFisherCompleted) return fish;
                    int level = cat.SkillManager.GetSkillLevel(SkillNames.CatHunting);
                    int[] more = sChtBeetle.GetValue(null) as int[];
                    List<FishType> rare = new List<FishType>();
                    List<float> weights = new List<float>();
                    float total = 0f, added = 0f;
                    foreach (KeyValuePair<FishType, FishData> d in Fish.sFishData)
                    {
                        CatHuntingComponent.PreyData p = d.Value.PreyData;
                        if (p == null || level < p.MinSkillLevel || level > p.MaxSkillLevel) continue;
                        total += MathHelpers.LinearInterpolate(p.MinSkillLevel, p.MaxSkillLevel, p.MinWeight, p.MaxWeight, level);
                        float w = ChtFishAdded(p.Rarity, more);
                        if (w <= 0f) continue;
                        added += w;
                        rare.Add(d.Key);
                        weights.Add(w);
                    }
                    float chance = ChtFishChance(total, added);
                    if (chance <= 0f || !ChtTry("felinefisher", kChtFish)) return fish;
                    if (RandomUtil.RandomChance01(chance)) fish = rare[RandomUtil.GetWeightedIndex(weights.ToArray())];
                    ChtDone(true, kChtFish);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChtFish + 2]++; }
                return fish;
            }
            public FishType FishOrig() { return FishType.None; }
        }

        // ---- Frequent Flyer ----------------------------------------------------------------------------------------------

        // EA's jump rolls against high + low success chance; what is left is the refusal. The horse's own thread gets a copy of the
        // jump's numbers in which the low success takes that rest. Everything else in the copy is EA's.
        static readonly Dictionary<HorseJumpTuning, HorseJumpTuning> sChtSure = new Dictionary<HorseJumpTuning, HorseJumpTuning>();

        internal static float[] ChtSureLow(int levels)
        {
            float[] f = new float[levels];
            for (int i = 0; i < levels; i++) f[i] = 1000f;
            return f;
        }

        static HorseJumpTuning ChtJump(HorseJumpTuning t)
        {
            try
            {
                Sim s = t == null || t.LowSuccessChances == null ? null : ChtAsker();
                if (s == null || !s.IsHorse) return t;
                Jumping k = s.SkillManager.GetSkill<Jumping>(SkillNames.Jumping);
                if (k == null || !k.IsFrequentFlyer() || !ChtTry("neverrefuse", kChtJump)) return t;
                HorseJumpTuning c;
                if (!sChtSure.TryGetValue(t, out c))
                {
                    c = t.Clone();
                    c.LowSuccessChances = ChtSureLow(t.LowSuccessChances.Length);
                    sChtSure[t] = c;
                }
                ChtDone(true, kChtJump);
                return c;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kChtJump + 2]++; }
            return t;
        }
        public class ChtFireWallJumpHook
        {
            public HorseJumpTuning TuningHook() { return ChtJump(TuningOrig()); }
            public HorseJumpTuning TuningOrig() { return null; }
        }
        public class ChtGateJumpHook
        {
            public HorseJumpTuning TuningHook() { return ChtJump(TuningOrig()); }
            public HorseJumpTuning TuningOrig() { return null; }
        }
        public class ChtWaterJumpHook
        {
            public HorseJumpTuning TuningHook() { return ChtJump(TuningOrig()); }
            public HorseJumpTuning TuningOrig() { return null; }
        }
        public class ChtCavalettiHook
        {
            public HorseJumpTuning TuningHook() { return ChtJump(TuningOrig()); }
            public HorseJumpTuning TuningOrig() { return null; }
        }
        public class ChtScaryJumpHook
        {
            public HorseJumpTuning TuningHook() { return ChtJump(TuningOrig()); }
            public HorseJumpTuning TuningOrig() { return null; }
        }
        public class ChtMultiStateJumpHook
        {
            public HorseJumpTuning TuningHook() { return ChtJump(TuningOrig()); }
            public HorseJumpTuning TuningOrig() { return null; }
        }
        public class ChtFireRingJumpHook
        {
            public HorseJumpTuning TuningHook() { return ChtJump(TuningOrig()); }
            public HorseJumpTuning TuningOrig() { return null; }
        }
        public class ChtWallJumpHook
        {
            public HorseJumpTuning TuningHook() { return ChtJump(TuningOrig()); }
            public HorseJumpTuning TuningOrig() { return null; }
        }
    }
}
