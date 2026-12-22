using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Two fixes for what a lost trait leaves behind (docs/6802), each behind its own switch, both ON by default. No tuning value
    // changes. Counters: would / fixed / errors. [verified, decompiled] each.
    //   traitmoodletend [57040-57042] Past Bed Time and It's Too Early (Night Owl) and Anxious to Advance (Ambitious) have no timeout,
    //     and the only code that ends them needs the trait (or the trait's alarm). They end with the trait; at load, those of Sims
    //     without the trait are removed.
    //   skepticskill    [57043-57045] Supernatural Skeptic's skill share is counted only when a skill is learned. It now follows the
    //     trait, for the learned skills: added when the trait is gained, taken back when it is lost.
    public static partial class Fixes
    {
        const int kTlvMood = 57040, kTlvSkill = 57043;
        const float kTlvEps = 1e-4f;
        static readonly SkillNames[] kTlvSkills = { SkillNames.Spellcraft, SkillNames.Spellcasting };
        static readonly FieldInfo sTlvDesc = typeof(TraitManager).GetField("mSimDescription", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        // One would / fixed count; true when the switch is on.
        static bool TlvOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplyTraitLeftovers()
        {
            bool mood = ShortcutOn("traitmoodletend"), skill = ShortcutOn("skepticskill");
            if (mood)
            {
                if (sTlvDesc == null) AppliedLog().Add("traitmoodletend: not found: TraitManager.mSimDescription");
                else Patch(typeof(TraitManager), "RemoveElement", new Type[] { typeof(ulong) }, typeof(TlvMoodHook), "RemoveHook", "RemoveOrig");
            }
            if (skill)
            {
                Type[] a = new Type[] { typeof(SimDescription), typeof(TraitNames) };
                Patch(typeof(TraitManager), "AddTraitSkillGainModifiers", a, typeof(TlvSkillHook), "AddHook", "AddOrig");
                Patch(typeof(TraitManager), "RemoveTraitSkillGainModifiers", a, typeof(TlvSkillHook), "RemoveHook", "RemoveOrig");
            }
            if (mood || skill)
            {
                World.OnWorldLoadFinishedEventHandler -= TlvWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += TlvWorldLoaded;
            }
        }

        // ---- traitmoodletend ----
        // Ends the moodlet if it came from the trait. True when there was one (and, with the switch on, it is gone).
        static bool TlvEnd(BuffManager bm, BuffNames buff, Origin from)
        {
            BuffInstance b = bm.GetElement(buff);
            if (b == null || b.BuffOrigin != from || !TlvOn("traitmoodletend", kTlvMood)) return false;
            bm.RemoveElement(buff);
            return true;
        }

        static void TlvEndFor(Sim s, TraitNames trait)
        {
            if (s == null || s.HasBeenDestroyed || s.BuffManager == null) return;
            if (trait == TraitNames.NightOwlTrait)
            {
                TlvEnd(s.BuffManager, BuffNames.PastBedTime, Origin.FromNightOwlTrait);
                TlvEnd(s.BuffManager, BuffNames.ItsTooEarly, Origin.FromNightOwlTrait);
            }
            else if (trait == TraitNames.Ambitious) TlvEnd(s.BuffManager, BuffNames.AnxiousToAdvance, Origin.FromLackOfProgress);
        }

        public class TlvMoodHook
        {
            // every way to lose a trait ends here, also those that skip RemoveTraitEffects (temporary traits, boarding school)
            public void RemoveHook(ulong guid)
            {
                RemoveOrig(guid);
                TraitNames t = (TraitNames)guid;
                if (t != TraitNames.NightOwlTrait && t != TraitNames.Ambitious) return;
                try
                {
                    SimDescription d = sTlvDesc.GetValue(this) as SimDescription;
                    if (d != null && !d.TraitManager.HasElement(t)) TlvEndFor(d.CreatedSim, t);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTlvMood + 2]++; }
            }
            public void RemoveOrig(ulong guid) { } // TraitManager.RemoveElement(ulong)
        }

        // ---- skepticskill ----
        // Pure: how the modifier changes. share is EA's (tuned factor - 1, negative). gained: the trait was just gained.
        // The share is only counted for a learned skill, because EA's OnSkillAddition adds it for one learned later.
        internal static float TlvStep(bool gained, bool learned, float now, float share)
        {
            if (gained) return learned ? share : 0f;
            if (Math.Abs(now - share) < kTlvEps) return -share;             // exactly the share, learned or forgotten
            return learned && Math.Abs(now) >= kTlvEps ? -share : 0f;       // mixed with other bonuses; 0 = it was never counted
        }

        static void TlvSkill(SimDescription d, bool gained)
        {
            try
            {
                if (d == null || d.SkillManager == null) return;
                float share = TraitTuning.SupernaturalSkepticTraitSpellcraftingSkillMultiplier - 1f;
                foreach (SkillNames s in kTlvSkills)
                {
                    float step = TlvStep(gained, d.SkillManager.HasElement(s), d.SkillManager.GetSkillGainModifier(s), share);
                    if (step != 0f && TlvOn("skepticskill", kTlvSkill)) d.SkillManager.ChangeSkillGainModifier(s, step);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTlvSkill + 2]++; }
        }

        public class TlvSkillHook
        {
            public void AddHook(SimDescription actor, TraitNames guid)
            {
                AddOrig(actor, guid);
                if (guid == TraitNames.SupernaturalSkeptic) TlvSkill(actor, true);
            }
            public void AddOrig(SimDescription actor, TraitNames guid) { } // TraitManager.AddTraitSkillGainModifiers

            public void RemoveHook(SimDescription actor, TraitNames guid)
            {
                RemoveOrig(actor, guid);
                if (guid == TraitNames.SupernaturalSkeptic) TlvSkill(actor, false);
            }
            public void RemoveOrig(SimDescription actor, TraitNames guid) { } // TraitManager.RemoveTraitSkillGainModifiers
        }

        // ---- saves ----
        // Pure: the repair of a saved modifier. Only the two cases that cannot mean anything else: exactly the share without the trait,
        // and nothing at all with the trait and the skill.
        internal static float TlvRepair(bool trait, bool learned, float now, float share)
        {
            if (!trait) return Math.Abs(now - share) < kTlvEps ? -share : 0f;
            return learned && Math.Abs(now) < kTlvEps ? share : 0f;
        }

        static void TlvWorldLoaded(object sender, EventArgs e)
        {
            if (ShortcutOn("traitmoodletend"))
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    try
                    {
                        if (s == null || s.TraitManager == null) continue;
                        if (!s.TraitManager.HasElement(TraitNames.NightOwlTrait)) TlvEndFor(s, TraitNames.NightOwlTrait);
                        if (!s.TraitManager.HasElement(TraitNames.Ambitious)) TlvEndFor(s, TraitNames.Ambitious);
                    }
                    catch (Exception) { PatchCounters()[kTlvMood + 2]++; }
            if (!ShortcutOn("skepticskill")) return;
            float share = TraitTuning.SupernaturalSkepticTraitSpellcraftingSkillMultiplier - 1f;
            if (Math.Abs(share) < kTlvEps) return;
            foreach (SimDescription d in new List<SimDescription>(Household.EverySimDescription()))
                try
                {
                    if (d == null || d.SkillManager == null || d.TraitManager == null) continue;
                    bool trait = d.TraitManager.HasElement(TraitNames.SupernaturalSkeptic);
                    foreach (SkillNames s in kTlvSkills)
                    {
                        float step = TlvRepair(trait, d.SkillManager.HasElement(s), d.SkillManager.GetSkillGainModifier(s), share);
                        if (step == 0f) continue;
                        d.SkillManager.ChangeSkillGainModifier(s, step);
                        PatchCounters()[kTlvSkill + 1]++;
                    }
                }
                catch (Exception) { PatchCounters()[kTlvSkill + 2]++; }
        }
    }
}
