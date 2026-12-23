using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12350: two learning bonuses of traits. Read per call; the hooks always go in. [verified, IL]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   bandtraitskill  [117991-117993], repaired after a load [117994], ON: Artistic and Virtuoso gained or lost in play count for piano,
    //                   bass, drums and laser harp too, as EA has it for guitar and xylophone
    //   avantgardeskill [117995-117997], OFF: the shipped 15 of Avant Garde's street art bonus is read as 15 % and not as the factor 15
    public static partial class Fixes
    {
        const int kBtskBand = 117991, kBtskHealed = 117994, kBtskArt = 117995;
        const float kBtskEps = 1e-3f;
        // Number of ours: a street art factor above it is meant as percent. EA's own factors for skills lie between 0.5 and 2.
        const float kBtskPercentFrom = 10f;

        static readonly SkillNames[] kBtskSkills = { SkillNames.Piano, SkillNames.BassGuitar, SkillNames.Drums, SkillNames.LaserHarp };
        static readonly SkillCategory[] kBtskCats = { SkillCategory.Musical, SkillCategory.Artistic, SkillCategory.Creative, SkillCategory.Mental, SkillCategory.Physical };

        static void ApplyTraitSkill1223()
        {
            Type[] args = { typeof(SimDescription), typeof(TraitNames) };
            Patch(typeof(TraitManager), "AddTraitSkillGainModifiers", args, typeof(BtskGainHook), "Hook", "Orig");
            Patch(typeof(TraitManager), "RemoveTraitSkillGainModifiers", args, typeof(BtskLoseHook), "Hook", "Orig");
            Patch(typeof(SkillManager), "GetSkillGainModifier", new Type[] { typeof(SkillNames) }, typeof(BtskReadHook), "Hook", "Orig");
            World.OnWorldLoadFinishedEventHandler += delegate { BtskHeal(); };
        }

        static void BtskError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- bandtraitskill

        static bool BtskIs(float a, float b) { return Math.Abs(a - b) < kBtskEps; }

        // BandSkill.OnSkillAddition gives these two shares to whichever band instrument is learned
        static float BtskShare(TraitNames t)
        {
            return (t == TraitNames.Artistic ? TraitTuning.ArtisticTraitSimGuitarSkillMultiplier : TraitTuning.VirtuosoTraitSimGuitarSkillMultiplier) - 1f;
        }

        // Pure: what a gained or lost trait changes on one learned instrument. now: its sum without what is not from the two traits; NaN when
        // that is not known. Known sums tell whether the share is in already (left from before) or was never given.
        internal static float BtskStep(bool gained, float now, float share, float other)
        {
            bool known = !float.IsNaN(now) && !BtskIs(share, other) && !BtskIs(share, 0f);
            bool with = known && (BtskIs(now, share) || BtskIs(now, share + other));
            bool without = known && !with && (BtskIs(now, 0f) || BtskIs(now, other));
            return gained ? with ? 0f : share : without ? 0f : -share;
        }

        // Pure: the repair of a saved sum: only one that is exactly made of the two shares, but not of those of his traits.
        internal static float BtskRepair(float now, bool artistic, bool virtuoso, float a, float v)
        {
            if (float.IsNaN(now) || BtskIs(a, v)) return 0f;
            float want = (artistic ? a : 0f) + (virtuoso ? v : 0f);
            if (BtskIs(now, want) || !(BtskIs(now, 0f) || BtskIs(now, a) || BtskIs(now, v) || BtskIs(now, a + v))) return 0f;
            return want - now;
        }

        // What now lies on his band instruments that is not from the traits (a vampire's nights, Sleepy and other moodlets go to every
        // musical skill, learned or not): read from the ones he has not learned, which never get a trait's share. NaN: not known.
        static float BtskBase(SkillManager sm, Skill like)
        {
            float found = float.NaN;
            bool zero = false;
            foreach (SkillNames n in kBtskSkills)
            {
                Skill st = SkillManager.GetStaticSkill(n);
                if (st == null || !(st is BandSkill)) continue;
                foreach (SkillCategory c in kBtskCats) if (st.HasCategory(c) != like.HasCategory(c)) { st = null; break; }
                if (st == null) continue;
                float x = sm.GetSkillGainModifier(n);
                if (sm.HasElement(n)) { zero |= BtskIs(x, 0f); continue; }
                if (!float.IsNaN(found) && !BtskIs(found, x)) return float.NaN;
                found = x;
            }
            if (float.IsNaN(found)) return zero ? 0f : float.NaN;  // he plays them all: one at 0 shows that nothing else is on them
            float a = BtskShare(TraitNames.Artistic), v = BtskShare(TraitNames.Virtuoso);
            return BtskIs(found, a) || BtskIs(found, v) || BtskIs(found, a + v) ? float.NaN : found;  // looks like a share: can't be told apart
        }

        static void BtskTrait(SimDescription d, TraitNames trait, bool gained)
        {
            if (trait != TraitNames.Artistic && trait != TraitNames.Virtuoso || d == null || d.SkillManager == null) return;
            try
            {
                SkillManager sm = d.SkillManager;
                float share = BtskShare(trait), other = BtskShare(trait == TraitNames.Artistic ? TraitNames.Virtuoso : TraitNames.Artistic);
                float[] steps = new float[kBtskSkills.Length];
                for (int i = 0; i < steps.Length; i++)
                {
                    BandSkill k = sm.GetElement(kBtskSkills[i]) as BandSkill;  // not learned: EA gives the share when he learns it
                    if (k == null) continue;
                    float rest = BtskBase(sm, k);
                    if (!gained && float.IsNaN(rest)) rest = 0f;  // not known: at least nothing is taken from a sum without the share
                    steps[i] = BtskStep(gained, sm.GetSkillGainModifier(kBtskSkills[i]) - rest, share, other);
                }
                bool on = ShortcutOn("bandtraitskill");
                for (int i = 0; i < steps.Length; i++)
                {
                    if (steps[i] == 0f) continue;
                    PatchCounters()[on ? kBtskBand + 1 : kBtskBand]++;
                    if (on) sm.ChangeSkillGainModifier(kBtskSkills[i], steps[i]);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BtskError("bandtraitskill", kBtskBand, e); }
        }

        public class BtskGainHook
        {
            public void Hook(SimDescription actor, TraitNames guid) { Orig(actor, guid); BtskTrait(actor, guid, true); }
            public void Orig(SimDescription actor, TraitNames guid) { }
        }

        public class BtskLoseHook
        {
            public void Hook(SimDescription actor, TraitNames guid) { Orig(actor, guid); BtskTrait(actor, guid, false); }
            public void Orig(SimDescription actor, TraitNames guid) { }
        }

        // Once after a load, for the Sims in the world: sums that EA left wrong in the save.
        static void BtskHeal()
        {
            if (!ShortcutOn("bandtraitskill")) return;
            Sim[] sims;
            try { sims = Sims3.Gameplay.Queries.GetObjects<Sim>(); }
            catch (ResetException) { throw; }
            catch (Exception e) { BtskError("bandtraitskill", kBtskBand, e); return; }
            foreach (Sim s in sims)
            {
                try  // each for himself: one broken Sim must not keep the others from it
                {
                    SimDescription d = s == null ? null : s.SimDescription;
                    if (d != null && d.SkillManager != null && d.TraitManager != null) BtskHealOne(d);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { BtskError("bandtraitskill", kBtskBand, e); }
            }
        }

        static void BtskHealOne(SimDescription d)
        {
            SkillManager sm = d.SkillManager;
            bool art = d.TraitManager.HasElement(TraitNames.Artistic), virt = d.TraitManager.HasElement(TraitNames.Virtuoso);
            float[] steps = new float[kBtskSkills.Length];
            for (int i = 0; i < steps.Length; i++)
            {
                BandSkill k = sm.GetElement(kBtskSkills[i]) as BandSkill;
                if (k != null) steps[i] = BtskRepair(sm.GetSkillGainModifier(kBtskSkills[i]) - BtskBase(sm, k), art, virt, BtskShare(TraitNames.Artistic), BtskShare(TraitNames.Virtuoso));
            }
            for (int i = 0; i < steps.Length; i++)
            {
                if (steps[i] == 0f) continue;
                sm.ChangeSkillGainModifier(kBtskSkills[i], steps[i]);
                PatchCounters()[kBtskHealed]++;
            }
        }

        // ---- avantgardeskill

        // Pure: EA adds the tuned value less 1 to the Sim's sum; a value that is meant as percent gives a hundredth of it.
        internal static float BtskPercent(float now, float tuned)
        {
            if (!(tuned > kBtskPercentFrom) || now < (tuned - 1f) / 2f) return now;  // the second: his sum has no share (trait from Create a Sim)
            return now - (tuned - 1f) + tuned / 100f;
        }

        // The stored sum stays as EA has it: switched off or without the mod, everything is as before.
        public class BtskReadHook
        {
            public float Hook(SkillNames skill)
            {
                float now = Orig(skill);
                if (skill != SkillNames.StreetArt || now == 0f) return now;
                try
                {
                    float then = BtskPercent(now, TraitTuning.BoostEarningStreetArtSkillWithAvantGardeTrait);
                    if (then == now) return now;
                    SimDescription d = ((SkillManager)(object)this).ActorDescription;
                    if (d == null || d.TraitManager == null || !d.TraitManager.HasElement(TraitNames.AvantGarde)) return now;
                    bool on = ShortcutOn("avantgardeskill");
                    PatchCounters()[on ? kBtskArt + 1 : kBtskArt]++;
                    return on ? then : now;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { BtskError("avantgardeskill", kBtskArt, e); return now; }
            }
            public float Orig(SkillNames skill) { return 0f; }
        }
    }
}
