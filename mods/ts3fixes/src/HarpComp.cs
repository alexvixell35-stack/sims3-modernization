using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // harpcomp (tuning kHarpComp, ON by default, restores EA's intended wish event; docs/3403).
    //
    // [verified, decompiled BandSkill.SkillLeveledUp, BandInstrument.DestroyBook, LaserHarpSkill,
    // DreamsAndPromisesDelegateFunctions] On a band skill level-up EA adds the level's compositions to mKnownCompositions
    // and sends one BandEvent per new composition. The id is picked by the composition's instrument: Bass ->
    // kLearnedBassComposition, Drums -> kLearnedDrumsComposition, Piano -> kLearnedPianoComposition, anything else ->
    // kLearnedComposition (the guitar id). LaserHarp (SkillNames 134) has no case, so a laser harp composition learned by
    // level-up is sent as kLearnedComposition. LaserHarpSkill does not override SkillLeveledUp. EA's other path,
    // BandInstrument.DestroyBook (learning from sheet music), does map LaserHarp to kLearnedLaserHarpComposition, which
    // the laser harp wishes ("Learn a new Laser Harp composition") listen for. So level-ups never count for those wishes.
    // Fix: a swap of BandSkill.SkillLeveledUp (installed only when the switch is on at load). For a LaserHarpSkill it
    // counts the known compositions before EA's body and, after it, sends BandEvent(kLearnedLaserHarpComposition, Sim,
    // null, LaserHarp) for each laser harp composition EA added, as DestroyBook does. EA's own kLearnedComposition
    // event is left as EA sends it (its listeners read the skill on the event). Other band skills: EA's body only.
    //
    // Counters: [34030] would (laser harp compositions learned by level-up, runtime switch off), [34031] fixed (events
    // sent), [34032] errors. 34033-34039 spare. Check: HarpCompChecks.cs.
    public static partial class Fixes
    {
        const int kHcWould = 34030, kHcFixed = 34031, kHcErrors = 34032;
        static readonly int kSwHarpComp = SwSlot("harpcomp");

        static void ApplyHarpComp()
        {
            if (!ShortcutOn("harpcomp")) return;
            Patch(typeof(BandSkill), "SkillLeveledUp", Type.EmptyTypes, typeof(HcHook1493), "LevelHook", "LevelOrig");
        }

        static int HcKnown(BandSkill s)
        {
            ICollection<Guitar.Composition> k = s.KnownCompositions;
            return k == null ? 0 : k.Count;
        }

        // After EA's level-up: the laser harp compositions added since `before` get EA's laser harp event. Public: the repro
        // calls it. Returns the events sent.
        public static int HcAfter(BandSkill skill, int before)
        {
            try
            {
                if (!(skill is LaserHarpSkill) || skill.SkillOwner == null) return 0;
                Sim sim = skill.SkillOwner.CreatedSim;
                List<Guitar.Composition> known = new List<Guitar.Composition>(skill.KnownCompositions ?? new List<Guitar.Composition>());
                int added = 0;
                for (int i = Math.Max(0, before); i < known.Count; i++)
                    if (known[i] != null && known[i].InstrumentSkillNameKey == SkillNames.LaserHarp) added++;
                if (added == 0 || sim == null) return 0;   // EA sends nothing without a Sim either
                int[] c = PatchCounters();
                if (!SwOn(kSwHarpComp)) { c[kHcWould] += added; return 0; }
                for (int i = 0; i < added; i++) EventTracker.SendEvent(new BandEvent(EventTypeId.kLearnedLaserHarpComposition, sim, null, SkillNames.LaserHarp));
                c[kHcFixed] += added;
                return added;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHcErrors]++; return 0; }
        }

        public class HcHook1493
        {
            public void LevelHook()
            {
                BandSkill self = (BandSkill)(object)this;
                if (!(self is LaserHarpSkill)) { LevelOrig(); return; }
                int before = 0;
                try { before = HcKnown(self); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHcErrors]++; }
                LevelOrig();
                HcAfter(self, before);
            }
            public void LevelOrig() { } // receives BandSkill.SkillLeveledUp's body
        }
    }
}
