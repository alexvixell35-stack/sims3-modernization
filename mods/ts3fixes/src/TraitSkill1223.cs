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
    //   avantgardeskill [117995-117997], ON: the shipped 15 of Avant Garde's street art bonus is read as 15 % (1.15, EA's code default), not as the factor 15
    public static partial class Fixes
    {
        const int kBtskBand = 117991, kBtskHealed = 117994, kBtskArt = 117995;
        const float kBtskEps = 1e-4f;  // 3 levels of Logic (0.099) must not look like Artistic (0.1)
        // The one value read as percent: EA's shipped one. A factor that a player's own tuning mod sets, 2 or 12, stays as it is.
        const float kBtskShipped = 15f;

        static readonly SkillNames[] kBtskSkills = { SkillNames.Piano, SkillNames.BassGuitar, SkillNames.Drums, SkillNames.LaserHarp };
        static readonly SkillCategory[] kBtskCats = { SkillCategory.Musical, SkillCategory.Artistic, SkillCategory.Creative, SkillCategory.Mental, SkillCategory.Physical };

        static void ApplyTraitSkill1223()
        {
            Type[] args = { typeof(SimDescription), typeof(TraitNames) };
            Patch(typeof(TraitManager), "AddTraitSkillGainModifiers", args, typeof(BtskGainHook), "Hook", "Orig");
            Patch(typeof(TraitManager), "RemoveTraitSkillGainModifiers", args, typeof(BtskLoseHook), "Hook", "Orig");
            Patch(typeof(BandSkill), "OnSkillAddition", new Type[] { typeof(bool) }, typeof(BtskLearnHook), "Hook", "Orig");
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

        // Pure: which of the two shares a learned instrument's sum holds: 1 Artistic, 2 Virtuoso, 3 both, 0 none; -1 when it can't be told.
        // now: the sum without what lies on every band instrument (NaN: not known). Each level of Logic gained since he learned the
        // instrument left a small step of its own in the sum (LogicSkill.SkillLeveledUp), at most one per level he has.
        internal static int BtskHas(float now, float a, float v, float perLevel, int levels)
        {
            if (float.IsNaN(now)) return -1;
            int has = -1;
            for (int m = 0; m < 4; m++)
                for (int l = 0; l <= levels || l == 0; l++)
                {
                    if (!BtskIs(now, ((m & 1) != 0 ? a : 0f) + ((m & 2) != 0 ? v : 0f) + l * perLevel)) continue;
                    if (has >= 0 && has != m) return -1;  // two answers
                    has = m;
                }
            return has;
        }

        // Pure: what a gained or lost trait (bit) changes on one learned instrument. Not known: plainly, as EA does for the guitar.
        internal static float BtskStep(bool gained, int has, int bit, float share)
        {
            if (gained) return has >= 0 && (has & bit) != 0 ? 0f : share;
            return has >= 0 && (has & bit) == 0 ? 0f : -share;
        }

        // Pure: the repair of a saved sum: only when it is known which shares it holds, and they are not those of his traits.
        internal static float BtskRepair(int has, int traits, float a, float v)
        {
            if (has < 0) return 0f;
            return ((traits & 1) - (has & 1)) * a + ((traits >> 1) - (has >> 1)) * v;
        }

        static int BtskHasNow(SkillManager sm, BandSkill k, float rest)
        {
            return BtskHas(sm.GetSkillGainModifier(k.Guid) - rest, BtskShare(TraitNames.Artistic), BtskShare(TraitNames.Virtuoso), LogicSkill.SkillGainModPerLevelUp, sm.GetSkillLevel(SkillNames.Logic));
        }

        static int BtskTraits(SimDescription d)
        {
            return (d.TraitManager.HasElement(TraitNames.Artistic) ? 1 : 0) + (d.TraitManager.HasElement(TraitNames.Virtuoso) ? 2 : 0);
        }

        static bool BtskBuff(SimDescription d, BuffNames b)
        {
            return d.CreatedSim != null && d.CreatedSim.BuffManager != null && d.CreatedSim.BuffManager.HasElement(b);
        }

        // What now lies on his band instruments that is not from the traits (a vampire's nights, Sleepy and other moodlets go to every
        // musical skill, learned or not): read from the ones he has not learned, which never get a trait's share. NaN: not known.
        static float BtskBase(SkillManager sm, Skill like)
        {
            if (BtskBuff(sm.ActorDescription, BuffNames.TemporarySkillMultiplier)) return float.NaN;  // a reward's own factor on one skill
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
                float share = BtskShare(trait);
                float[] steps = new float[kBtskSkills.Length];
                for (int i = 0; i < steps.Length; i++)
                {
                    BandSkill k = sm.GetElement(kBtskSkills[i]) as BandSkill;  // not learned: EA gives the share when he learns it
                    if (k == null) continue;
                    float rest = BtskBase(sm, k);
                    if (!gained && float.IsNaN(rest)) rest = 0f;  // not known: at least nothing is taken from a sum without the share
                    steps[i] = BtskStep(gained, BtskHasNow(sm, k, rest), trait == TraitNames.Artistic ? 1 : 2, share);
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

        // EA's share at learning, for an instrument that has it from the trait step already. NRaas's reset of a Sim builds all sums anew:
        // first every trait's step (with ours), then this method again for every skill he has.
        public class BtskLearnHook
        {
            public void Hook(bool suppressTNS)
            {
                float twice = BtskTwice((BandSkill)(object)this);
                Orig(suppressTNS);
                if (twice == 0f) return;
                bool on = ShortcutOn("bandtraitskill");
                PatchCounters()[on ? kBtskBand + 1 : kBtskBand]++;
                if (on) ((BandSkill)(object)this).SkillOwner.SkillManager.ChangeSkillGainModifier(((BandSkill)(object)this).Guid, -twice);
            }
            public void Orig(bool suppressTNS) { }
        }

        static float BtskTwice(BandSkill k)
        {
            try
            {
                SimDescription d = k.SkillOwner;
                if (d == null || d.SkillManager == null || d.TraitManager == null || Array.IndexOf(kBtskSkills, k.Guid) < 0) return 0f;
                int traits = BtskTraits(d);
                if (traits == 0) return 0f;
                float rest = BtskBase(d.SkillManager, k);
                if (float.IsNaN(rest) && k.SkillLevel > 0) rest = 0f;  // not a new skill, so a rebuild: only the traits' steps are in so far
                int has = BtskHasNow(d.SkillManager, k, rest);
                return has < 0 ? 0f : BtskRepair(0, has & traits, BtskShare(TraitNames.Artistic), BtskShare(TraitNames.Virtuoso));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BtskError("bandtraitskill", kBtskBand, e); return 0f; }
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
            if (BtskBuff(d, BuffNames.TemporaryTraitSwap)) return;  // a reward swaps his traits for a while and leaves the sums alone
            float[] steps = new float[kBtskSkills.Length];
            for (int i = 0; i < steps.Length; i++)
            {
                BandSkill k = sm.GetElement(kBtskSkills[i]) as BandSkill;
                if (k != null) steps[i] = BtskRepair(BtskHasNow(sm, k, BtskBase(sm, k)), BtskTraits(d), BtskShare(TraitNames.Artistic), BtskShare(TraitNames.Virtuoso));
            }
            for (int i = 0; i < steps.Length; i++)
            {
                if (steps[i] == 0f) continue;
                sm.ChangeSkillGainModifier(kBtskSkills[i], steps[i]);
                PatchCounters()[kBtskHealed]++;
            }
        }

        // ---- avantgardeskill

        // Pure: EA adds the tuned value less 1 to the Sim's sum; the shipped 15 gives a hundredth of it.
        internal static float BtskPercent(float now, float tuned)
        {
            if (!BtskIs(tuned, kBtskShipped) || now < (tuned - 1f) / 2f) return now;  // the second: his sum has no share (trait from Create a Sim)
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
