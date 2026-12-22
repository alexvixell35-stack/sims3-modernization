using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;

namespace Ts3Fixes
{
    // traitskilldouble (docs/2911), default ON (restores EA intent): a trait's skill gain share counted twice.
    //
    // EA's code [verified, decompiled]: TraitManager.AddTraitSkillGainModifiers (trait path; from TraitManager.AddTraitEffects, so
    // SimDescription.AddTrait and the other gameplay trait adds) adds a trait's share (multiplier - 1) to the saved
    // SkillManager.mSkillModifiers for every linked skill, learned or not; RemoveTraitSkillGainModifiers takes it back once. The
    // skill's own OnSkillAddition (skill path; from SkillManager.AddElement / AddAutomaticSkill) adds the same share again when the Sim
    // has the trait, and LogicSkill.SkillLeveledUp does it at level 1 for Genius and Perceptive. A Sim that got the trait through the
    // trait path and learns the skill afterwards gets the share twice (Artistic painting: +0.5 instead of +0.25), and removing the trait
    // takes back only one. A Sim whose trait came without the trait path (CAS, genetics: TraitManager.AddElement alone) gets it once.
    //
    // Fix, at the source: when a skill is first added, the Sim's gain modifier for it is read before EA's add. If it is exactly the
    // sum of the trait path shares of some of the Sim's traits (one answer only), the skill path shares of those traits are taken back
    // right after EA's add: each pair counts once. A modifier of 0 means the trait path never ran (counted, EA's add kept). Anything
    // else (a temporary or third-party change mixed in) is ambiguous: EA's result is kept and counted. Logic: the answer is kept from
    // the add to the level-1 level-up, where EA adds the share. No load repair: a saved sum cannot be split into trait shares,
    // temporaries and other sources safely. Excluded: HatesJumpingPet (EA's trait path has the wrong sign, docs/2021) and LazyHorse
    // (lazyracing, docs/2038) take part in the sum but are never taken back.
    public static partial class Fixes
    {
        const int kTsdFixed = 30680, kTsdWould = 30681, kTsdSingle = 30682, kTsdAmbiguous = 30683, kTsdErrors = 30684;
        const float kTsdEps = 1e-4f;

        // One trait-path share on a skill: the trait, its share, and whether the skill path adds it again.
        public struct TsdShare { public TraitNames Trait; public float Share; public bool SkillPath; }

        // Logic adds waiting for the level-1 level-up: the traits whose share the trait path already added.
        static readonly Dictionary<SkillManager, List<TraitNames>> sTsdLogic = new Dictionary<SkillManager, List<TraitNames>>();

        static void ApplyTraitSkillDouble()
        {
            if (!ShortcutOn("traitskilldouble")) return;
            Patch(typeof(SkillManager), "AddElement", new Type[] { typeof(SkillNames) }, typeof(TsdAddHook), "AddHook", "AddOrig");
            Patch(typeof(SkillManager), "AddAutomaticSkill", new Type[] { typeof(SkillNames) }, typeof(TsdAutoHook), "AutoHook", "AutoOrig");
            Patch(typeof(LogicSkill), "SkillLeveledUp", Type.EmptyTypes, typeof(TsdLogicHook), "LevelHook", "LevelOrig");
        }

        static void TsdAdd(List<TsdShare> l, TraitNames t, float share, bool skillPath)
        {
            if (Math.Abs(share) > kTsdEps) l.Add(new TsdShare { Trait = t, Share = share, SkillPath = skillPath });
        }

        // The trait path shares EA's AddTraitSkillGainModifiers gives skill s (all traits, the Sim's checked by the caller).
        public static List<TsdShare> TsdTable(SkillNames s, bool mental)
        {
            List<TsdShare> l = new List<TsdShare>();
            switch (s)
            {
                case SkillNames.Painting:
                    TsdAdd(l, TraitNames.Artistic, TraitTuning.ArtisticTraitSimPaintingSkillMultiplier - 1f, true);
                    TsdAdd(l, TraitNames.BroodingTrait, TraitTuning.BroodingTraitPaintingSkillMultiplier - 1f, false); break;
                case SkillNames.Guitar:
                    TsdAdd(l, TraitNames.Artistic, TraitTuning.ArtisticTraitSimGuitarSkillMultiplier - 1f, true);
                    TsdAdd(l, TraitNames.Virtuoso, TraitTuning.VirtuosoTraitSimGuitarSkillMultiplier - 1f, true); break;
                case SkillNames.Writing:
                    TsdAdd(l, TraitNames.Artistic, TraitTuning.ArtisticTraitSimWritingSkillMultiplier - 1f, true);
                    TsdAdd(l, TraitNames.BroodingTrait, TraitTuning.BroodingTraitWritingSkillMultiplier - 1f, false);
                    TsdAdd(l, TraitNames.AbsentMinded, TraitTuning.AbsentMindedTraitSimSkillMultiplier - 1f, true); break;
                case SkillNames.Xylophone:
                    TsdAdd(l, TraitNames.Artistic, TraitTuning.ArtisticTraitSimXylophoneSkillMultiplier - 1f, true);
                    TsdAdd(l, TraitNames.Virtuoso, TraitTuning.VirtuosoTraitSimXylophoneSkillMultiplier - 1f, true); break;
                case SkillNames.Athletic:
                    TsdAdd(l, TraitNames.Athletic, TraitTuning.AthleticTraitSimSkillMultiplier - 1f, true);
                    TsdAdd(l, TraitNames.LycanthropyHuman, TraitTuning.LycanthropyHumanTraitSimSkillMultiplier - 1f, true); break;
                case SkillNames.Charisma: TsdAdd(l, TraitNames.Charismatic, TraitTuning.CharismaticTraitSimSkillMultiplier - 1f, true); break;
                case SkillNames.Gardening: TsdAdd(l, TraitNames.GreenThumb, TraitTuning.GardeningTraitSimSkillMultiplier - 1f, true); break;
                case SkillNames.Handiness:
                    TsdAdd(l, TraitNames.Handy, TraitTuning.HandyTraitSimHandinessSkillMultiplier - 1f, true);
                    TsdAdd(l, TraitNames.AbsentMinded, TraitTuning.AbsentMindedTraitSimSkillMultiplier - 1f, true); break;
                case SkillNames.Hacking: TsdAdd(l, TraitNames.AbsentMinded, TraitTuning.AbsentMindedTraitSimSkillMultiplier - 1f, true); break;
                case SkillNames.Logic:
                    TsdAdd(l, TraitNames.Perceptive, TraitTuning.PerceptiveLogicSkillMultiplier - 1f, true);
                    TsdAdd(l, TraitNames.AbsentMinded, TraitTuning.AbsentMindedTraitSimSkillMultiplier - 1f, true); break;
                case SkillNames.Photography: TsdAdd(l, TraitNames.PhotographersEye, TraitTuning.PhotographersEyeSkillMultiplier - 1f, true); break;
                case SkillNames.Sculpting: TsdAdd(l, TraitNames.SavvySculptor, TraitTuning.SavvySculptorSkillMultiplier - 1f, true); break;
                case SkillNames.MartialArts: TsdAdd(l, TraitNames.Disciplined, TraitTuning.kDisciplinedTraitsMartialArtsSkillMultiplier - 1f, true); break;
                case SkillNames.Inventing: TsdAdd(l, TraitNames.Eccentric, TraitTuning.EccentricSkillMultiplier - 1f, true); break;
                case SkillNames.Racing:
                    TsdAdd(l, TraitNames.FastPet, TraitTuning.FastPetRacingSkillMultiplier - 1f, true);
                    TsdAdd(l, TraitNames.LazyHorse, TraitTuning.LazyPetRacingSkillMultiplier - 1f, false); break;  // lazyracing's
                case SkillNames.Jumping:
                    TsdAdd(l, TraitNames.AgilePet, TraitTuning.AgilePetJumpingSkillMultiplier - 1f, true);
                    TsdAdd(l, TraitNames.HatesJumpingPet, 1f - TraitTuning.HatesJumpingSkillMultiplier, false); break;  // EA's sign, docs/2021
                case SkillNames.CatHunting: TsdAdd(l, TraitNames.HunterPet, TraitTuning.HunterPetTraitCatHuntingSkillMultiplier - 1f, true); break;
                case SkillNames.DogHunting: TsdAdd(l, TraitNames.HunterPet, TraitTuning.HunterPetTraitDogHuntingSkillMultiplier - 1f, true); break;
                case SkillNames.WildlifeFriend:
                    TsdAdd(l, TraitNames.LovesTheOutdoors, TraitTuning.LovesOutdoorsTraitWildlifeFriendSkillMultiplier - 1f, true);
                    TsdAdd(l, TraitNames.AnimalLover, TraitTuning.kAnimalLoverTraitWildlifeFriendSkillMultiplier - 1f, true); break;
                case SkillNames.Riding: TsdAdd(l, TraitNames.Equestrian, TraitTuning.kEquestrianRidingSkillMultiplier - 1f, true); break;
            }
            if (mental)
            {
                bool sp = s == SkillNames.Chess || s == SkillNames.Dominoes || s == SkillNames.Hacking || s == SkillNames.Mooch || s == SkillNames.Logic;
                TsdAdd(l, TraitNames.Genius, TraitTuning.GeniusTraitSimSkillMultiplier - 1f, sp);
            }
            return l;
        }

        // Pure decision. shares: the Sim's traits' trait-path shares on the skill. pre: the modifier before EA's skill add.
        // Returns 1 and the traits to take back (trait path ran for them and the skill path adds them again), 0 when pre is 0 (trait
        // path never ran, nothing to take back), -1 when no subset or more than one answer matches (ambiguous).
        public static int TsdDecide(List<TsdShare> shares, float pre, List<TraitNames> back)
        {
            back.Clear();
            if (Math.Abs(pre) < kTsdEps) return 0;
            int n = shares.Count;
            if (n == 0 || n > 8) return -1;
            int found = -1, answer = 0;
            for (int mask = 1; mask < (1 << n); mask++)
            {
                float sum = 0f; int c = 0;
                for (int i = 0; i < n; i++)
                    if ((mask & (1 << i)) != 0) { sum += shares[i].Share; if (shares[i].SkillPath) c |= 1 << i; }
                if (Math.Abs(sum - pre) >= kTsdEps) continue;
                if (found >= 0 && c != answer) return -1;
                found = mask; answer = c;
            }
            if (found < 0) return -1;
            for (int i = 0; i < n; i++) if ((answer & (1 << i)) != 0) back.Add(shares[i].Trait);
            return back.Count == 0 ? 0 : 1;
        }

        static List<TsdShare> TsdSimShares(SimDescription sd, SkillNames s)
        {
            Skill st = SkillManager.GetStaticSkill(s);
            List<TsdShare> all = TsdTable(s, st != null && st.HasCategory(SkillCategory.Mental));
            List<TsdShare> mine = new List<TsdShare>();
            foreach (TsdShare x in all) if (sd.TraitManager.HasElement(x.Trait)) mine.Add(x);
            return mine;
        }

        static float TsdSum(List<TsdShare> shares, List<TraitNames> back, SimDescription sd)
        {
            float sum = 0f;
            foreach (TsdShare x in shares) if (back.Contains(x.Trait) && sd.TraitManager.HasElement(x.Trait)) sum += x.Share;
            return sum;
        }

        // Before EA's skill add. Returns the traits to take back after it (null: nothing to do).
        static List<TraitNames> TsdBefore(SkillManager sm, SkillNames s)
        {
            try
            {
                SimDescription sd = sm.ActorDescription;
                if (sd == null || sd.TraitManager == null || sm.HasElement(s)) return null;
                List<TsdShare> shares = TsdSimShares(sd, s);
                if (shares.Count == 0) return null;
                List<TraitNames> back = new List<TraitNames>();
                int r = TsdDecide(shares, sm.GetSkillGainModifier(s), back);
                int[] c = PatchCounters();
                if (r == 0) { bool any = false; foreach (TsdShare x in shares) any |= x.SkillPath; if (any) c[kTsdSingle]++; return null; }
                if (r < 0) { c[kTsdAmbiguous]++; return null; }
                if (s == SkillNames.Logic) { sTsdLogic[sm] = back; return null; }  // the share comes at level 1
                return back;
            }
            catch (Exception) { PatchCounters()[kTsdErrors]++; return null; }
        }

        static void TsdTakeBack(SkillManager sm, SkillNames s, List<TraitNames> back)
        {
            try
            {
                SimDescription sd = sm.ActorDescription;
                float sum = TsdSum(TsdSimShares(sd, s), back, sd);
                if (Math.Abs(sum) < kTsdEps) return;
                if (!ShortcutOn("traitskilldouble")) { PatchCounters()[kTsdWould]++; return; }
                sm.ChangeSkillGainModifier(s, -sum);
                PatchCounters()[kTsdFixed]++;
            }
            catch (Exception) { PatchCounters()[kTsdErrors]++; }
        }

        public class TsdAddHook
        {
            public Skill AddHook(SkillNames guid)
            {
                SkillManager sm = (SkillManager)(object)this;
                List<TraitNames> back = TsdBefore(sm, guid);
                Skill r = AddOrig(guid);
                if (back != null && r != null) TsdTakeBack(sm, guid, back);
                return r;
            }
            public Skill AddOrig(SkillNames guid) { return null; } // receives SkillManager.AddElement(SkillNames)
        }

        public class TsdAutoHook
        {
            public void AutoHook(SkillNames skillNames)
            {
                SkillManager sm = (SkillManager)(object)this;
                List<TraitNames> back = TsdBefore(sm, skillNames);
                AutoOrig(skillNames);
                if (back != null && sm.HasElement(skillNames)) TsdTakeBack(sm, skillNames, back);
            }
            public void AutoOrig(SkillNames skillNames) { } // receives SkillManager.AddAutomaticSkill
        }

        public class TsdLogicHook
        {
            public void LevelHook()
            {
                LogicSkill self = (LogicSkill)(object)this;
                List<TraitNames> back = null;
                SkillManager sm = null;
                try
                {
                    sm = self.SkillOwner == null ? null : self.SkillOwner.SkillManager;
                    if (sm != null && self.SkillLevel == 1 && sTsdLogic.TryGetValue(sm, out back)) sTsdLogic.Remove(sm);
                }
                catch (Exception) { PatchCounters()[kTsdErrors]++; }
                LevelOrig();
                if (back != null) TsdTakeBack(sm, SkillNames.Logic, back);
            }
            public void LevelOrig() { } // receives LogicSkill.SkillLeveledUp
        }
    }
}
