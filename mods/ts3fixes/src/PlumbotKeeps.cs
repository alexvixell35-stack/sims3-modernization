using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12709, three EA bugs with Plumbots (Into the Future), all ON by default. No tuning change.
    // chipskills: EA puts every chip on again after a move, on a new body and after loading, and the skill of the chip is then replaced by a fresh one: counts and
    //   finished challenges are gone. Here a skill that is the chip's already stays. The Future skill of every Plumbot the same way. A chip that is taken out takes its skill along, as EA does.
    // chipmood: the mode of the Human Emotion chip is a moodlet and a hidden trait. The move takes only the trait, a trip only the moodlet, and the chip then does not see what is missing.
    //   Here both are made equal after the chip is put on: the moodlet decides, without one the trait. Coming home from a trip the old body keeps its old moodlet and
    //   gets the traits of the trip: there the trait decides. Broke Emotion, which takes and brings back only the moodlet, takes and brings the trait too.
    // townbotchips: the Plumbots that the game makes for townspeople get no chips, those of its services and roles do. Here they get them by the same EA method.
    //   Residents without any get them once, after loading.
    public static partial class Fixes
    {
        const int kCkp = 123270;  // chip skills about to be replaced by a fresh one (off) / kept (on) / errors
        const int kPmd = 123280;  // modes that came apart (off) / put together (on) / errors
        const int kTbc = 123290;  // town Plumbots without chips (off) / given chips (on) / errors / of these residents from before, after loading (on)

        static readonly FieldInfo sCkpLearned = typeof(SkillManager).GetField("mRobotLearnedSkills", kInstAll);
        static readonly Type sTbcStory = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.AddServoBot");
        static readonly FieldInfo sTbcHome = sTbcStory == null ? null : sTbcStory.GetField("mHouseholdId", kInstAll);
        static readonly FieldInfo sTbcPlayed = typeof(PlumbBob).GetField("sCurrentNonNullHousehold", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyChipSkills()
        {
            Patch(typeof(SkillManager), "AddRobotOverrideSkill", new Type[] { typeof(SkillNames) }, typeof(CkpHook), "SkillHook", "SkillOrig");
        }

        static void ApplyChipMood()
        {
            Patch(typeof(TraitChip), "AddTraitChipToSim", new Type[] { typeof(SimDescription) }, typeof(PmdHook), "ChipHook", "ChipOrig");
            Patch(typeof(BuffManager), "LoadBuffsFromTravel", new Type[] { typeof(SimDescription) }, typeof(PmdHomeHook), "HomeHook", "HomeOrig");
            Patch(typeof(BuffServobotBrokeEmotion), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(PmdBrokeHook), "AddedHook", "AddedOrig");
            Patch(typeof(BuffServobotBrokeEmotion), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(PmdBrokeHook), "RemovedHook", "RemovedOrig");
            World.OnWorldLoadFinishedEventHandler -= PmdLoaded;
            World.OnWorldLoadFinishedEventHandler += PmdLoaded;
        }

        static void ApplyTownBotChips()
        {
            Patch(typeof(SimUtils.HouseholdCreationSpec), "Instantiate", new Type[] { typeof(WorldName), typeof(List<SimDescription>) }, typeof(TbcMakeHook), "MakeHook", "MakeOrig");
            if (sTbcHome != null) Patch(sTbcStory, "Execute", Type.EmptyTypes, typeof(TbcStoryHook), "StoryHook", "StoryOrig");
            else AppliedLog().Add("townbotchips: not found: AddServoBot.mHouseholdId");
            Patch(typeof(TraitChipManager), "RemoveTraitChip", new Type[] { typeof(int) }, typeof(TbcOutHook), "OutHook", "OutOrig");
            Patch(typeof(Genetics), "InstantiateRobotAndGrantPhone", new Type[] { typeof(SimDescription), typeof(Vector3) }, typeof(TbcBuyHook), "BuyHook", "BuyOrig");
            World.OnWorldLoadFinishedEventHandler -= TbcLoaded;
            if (sTbcPlayed != null) World.OnWorldLoadFinishedEventHandler += TbcLoaded;
            else AppliedLog().Add("townbotchips: not found: PlumbBob.sCurrentNonNullHousehold, residents from before stay as they are");
        }

        // ---- chipskills ----------------------------------------------------------------------------------------------

        // A skill as AddRobotOverrideSkill leaves it: full level without a single point. One the Plumbot learned himself has points.
        // SkillManager.IsRobotOverrideSkill asks the same, but says no for the Future skill.
        static bool CkpFromChip(Skill s) { return s != null && s.SkillPoints == 0f && s.SkillLevel > 0 && s.SkillLevel == s.MaxSkillLevel; }

        public class CkpHook
        {
            public void SkillHook(SkillNames skillName)
            {
                int[] c = PatchCounters();
                Skill had = null;
                try
                {
                    had = ((SkillManager)(object)this).GetElement(skillName);
                    if (!CkpFromChip(had)) had = null;
                    else if (!ShortcutOn("chipskills")) { c[kCkp]++; had = null; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCkp + 2]++; had = null; }
                if (had == null) { SkillOrig(skillName); return; }
                c[kCkp + 1]++;
                // EA does this for the fresh Future skill; for the kept one it only ends the newcomer's moodlet on a new body, his holo pets are unlocked already.
                if (skillName == SkillNames.Future) had.SkillLeveledUp();
            }
            public void SkillOrig(SkillNames skillName) { } // receives SkillManager.AddRobotOverrideSkill
        }

        // ---- chipmood ------------------------------------------------------------------------------------------------

        static readonly BuffNames[] sPmdBuffs = { BuffNames.ServobotHappyMode, BuffNames.ServobotSadMode, BuffNames.ServobotAngryMode };
        static readonly TraitNames[] sPmdTraits = { TraitNames.BotHappyModeHiddenTrait, TraitNames.BotSadModeHiddenTrait, TraitNames.BotAngryModeHiddenTrait };

        static int PmdBuff(Sim s)
        {
            for (int i = 0; i < 3; i++) if (s.BuffManager.HasElement(sPmdBuffs[i])) return i;
            return -1;
        }

        // Sad and angry first: happy is what the chip sets by itself.
        static int PmdTrait(Sim s)
        {
            for (int i = 2; i >= 0; i--) if (s.TraitManager.HasElement(sPmdTraits[i])) return i;
            return -1;
        }

        static bool PmdTogether(Sim s, int mode)
        {
            for (int i = 0; i < 3; i++)
                if (s.BuffManager.HasElement(sPmdBuffs[i]) != (i == mode) || s.TraitManager.HasElement(sPmdTraits[i]) != (i == mode)) return false;
            return true;
        }

        // As the three "Enter ... Mode" actions of EA do it. -1: no mode at all.
        static void PmdSet(Sim s, int mode)
        {
            for (int i = 0; i < 3; i++) if (i != mode && s.BuffManager.HasElement(sPmdBuffs[i])) s.BuffManager.RemoveElement(sPmdBuffs[i]);
            if (mode >= 0 && !s.BuffManager.HasElement(sPmdBuffs[mode])) s.BuffManager.AddElement(sPmdBuffs[mode], Origin.FromHumanEmotionChip);
            if (mode >= 0 && !s.TraitManager.HasElement(sPmdTraits[mode])) s.TraitManager.AddHiddenElement(sPmdTraits[mode]);
            for (int i = 0; i < 3; i++) if (i != mode && s.TraitManager.HasElement(sPmdTraits[i])) s.TraitManager.RemoveElement(sPmdTraits[i]);
        }

        // The mode both parts should have: 0 to 2, -1 none (Broke Emotion is there), -2 no part says anything.
        static int PmdWant(Sim s, bool traitFirst)
        {
            if (s.BuffManager.HasElement(BuffNames.ServobotBrokeEmotion)) return -1;
            int mode = traitFirst ? PmdTrait(s) : PmdBuff(s);
            if (mode < 0) mode = traitFirst ? PmdBuff(s) : PmdTrait(s);
            return mode < 0 ? -2 : mode;
        }

        static void PmdMend(Sim s, int mode, bool on)
        {
            if (mode < -1 || PmdTogether(s, mode)) return;
            int[] c = PatchCounters();
            if (!on) { c[kPmd]++; return; }
            PmdSet(s, mode);
            c[kPmd + 1]++;
        }

        // A Plumbot with a body and the Human Emotion chip.
        static bool PmdHas(Sim s)
        {
            return s != null && s.SimDescription != null && s.SimDescription.IsEP11Bot && s.BuffManager != null && s.TraitManager != null
                && s.SimDescription.TraitChipManager != null && s.SimDescription.TraitChipManager.GetElement(TraitChipName.HumanEmotion) != null;
        }

        // Pairs that came apart before this fix: what the player sees, the moodlet, decides, and a later trip takes the right trait along.
        static void PmdLoaded(object sender, EventArgs e)
        {
            foreach (Household h in new List<Household>(Household.sHouseholdList))
            {
                if (h == null) continue;
                foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions))
                {
                    try { if (d != null && PmdHas(d.CreatedSim)) PmdMend(d.CreatedSim, PmdWant(d.CreatedSim, false), ShortcutOn("chipmood")); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPmd + 2]++; }
                }
            }
        }

        public class PmdHook
        {
            public void ChipHook(SimDescription simDesc)
            {
                Sim s = null;
                int mode = -2;
                try
                {
                    if (((TraitChip)(object)this).TraitChipName == TraitChipName.HumanEmotion && simDesc != null) s = simDesc.CreatedSim;
                    if (s != null && s.BuffManager != null && s.TraitManager != null) mode = PmdWant(s, false);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPmd + 2]++; mode = -2; }
                ChipOrig(simDesc);
                if (mode < -1) return;  // no mode yet: EA has just set both parts of Happy
                try { PmdMend(s, mode, ShortcutOn("chipmood")); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPmd + 2]++; }
            }
            public void ChipOrig(SimDescription simDesc) { } // receives TraitChip.AddTraitChipToSim
        }

        // Broke Emotion takes the mode's moodlet away and brings Happy's back after a repair, both without the trait. A trait left over from before would be taken for the
        // chosen mode on the next new body. brokeemotionmode (docs/2058) does the same: whoever comes second finds both parts equal.
        public class PmdBrokeHook
        {
            public void AddedHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                AddedOrig(bm, bi, travelReaddition);
                try { if (bm != null && PmdHas(bm.Actor)) PmdMend(bm.Actor, -1, ShortcutOn("chipmood")); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPmd + 2]++; }
            }
            public void AddedOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffServobotBrokeEmotion.OnAddition

            public void RemovedHook(BuffManager bm, BuffInstance bi)
            {
                RemovedOrig(bm, bi);
                try { if (bm != null && PmdHas(bm.Actor) && bm.HasElement(BuffNames.ServobotHappyMode)) PmdMend(bm.Actor, 0, ShortcutOn("chipmood")); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPmd + 2]++; }
            }
            public void RemovedOrig(BuffManager bm, BuffInstance bi) { } // receives BuffServobotBrokeEmotion.OnRemoval
        }

        // GameStates calls this for a traveler who still has his body at home, right after SimDescription.MergeTravelInformation gave him the traits of the trip.
        // A new body calls it with its own description, and its chips come later.
        public class PmdHomeHook
        {
            public void HomeHook(SimDescription simDesc)
            {
                HomeOrig(simDesc);
                try
                {
                    Sim s = ((BuffManager)(object)this).Actor;
                    if (PmdHas(s) && s.SimDescription != simDesc) PmdMend(s, PmdWant(s, true), ShortcutOn("chipmood"));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPmd + 2]++; }
            }
            public void HomeOrig(SimDescription simDesc) { } // receives BuffManager.LoadBuffsFromTravel
        }

        // ---- townbotchips --------------------------------------------------------------------------------------------

        // A Plumbot as the game makes one for the town, never given anything: no chip, no slot above those he starts with (EA's method adds some, so nobody gets chips twice),
        // nobody built or bought him (EA makes him a child of that Sim; the town's have no parents. His quality says nothing, EA draws it from 0 to 10 for everybody),
        // he learned nothing by himself, and he has no mark (TbcOutHook, TbcBuyHook and EA's own Sentience chip leave "" in that name).
        static bool TbcBare(SimDescription d)
        {
            if (d == null || !d.IsEP11Bot || d.TraitChipManager == null || d.SkillManager == null) return false;
            TraitChipManager m = d.TraitChipManager;
            if (m.GetInstalledTraitChips().Count != 0 || m.NumTraitSlots > TraitChipManager.kStartingNumTraitChipSlots || m.mNonSentientName != null) return false;
            CASRobotData r = d.SupernaturalData as CASRobotData;
            if (r == null || r.CreatorSim != 0 || d.Genealogy != null && d.Genealogy.Parents.Count > 0) return false;
            IDictionary learned = sCkpLearned == null ? null : sCkpLearned.GetValue(d.SkillManager) as IDictionary;
            return learned == null || learned.Count == 0;
        }

        // The family that was played last. It stays known in a save made in Edit Town, where no Sim is selected.
        static Household TbcPlayed() { return sTbcPlayed == null ? null : sTbcPlayed.GetValue(null) as Household; }

        static bool TbcTown(Household h)
        {
            return h != null && !h.IsSpecialHousehold && !h.IsActive && h != Household.ActiveHousehold && h != GameStates.TravelHousehold && h != TbcPlayed();
        }

        static void TbcGive(Household h, bool loaded, bool on)
        {
            int[] c = PatchCounters();
            try
            {
                if (!TbcTown(h)) return;
                foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions))
                {
                    if (!TbcBare(d) || loaded && d.HomeWorld != WorldName.FutureWorld) continue;
                    if (!on) { c[kTbc]++; continue; }
                    Service.AddRobotTraitChips(d);
                    c[kTbc + 1]++;
                    if (loaded) c[kTbc + 3]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTbc + 2]++; }
        }

        static void TbcLoaded(object sender, EventArgs e)
        {
            // Nobody known as the player's family: then nobody can be told from it either.
            if (TbcPlayed() == null && Household.ActiveHousehold == null && GameStates.TravelHousehold == null) return;
            bool on = ShortcutOn("townbotchips");
            foreach (Household h in new List<Household>(Household.sHouseholdList)) TbcGive(h, true, on);
        }

        static void TbcMark(SimDescription d)
        {
            if (d != null && d.TraitChipManager != null && d.TraitChipManager.mNonSentientName == null) d.TraitChipManager.mNonSentientName = "";
        }

        public class TbcMakeHook
        {
            public Household MakeHook(WorldName homeWorld, List<SimDescription> ancestors)
            {
                Household h = MakeOrig(homeWorld, ancestors);
                TbcGive(h, false, ShortcutOn("townbotchips"));
                return h;
            }
            public Household MakeOrig(WorldName homeWorld, List<SimDescription> ancestors) { return null; } // receives HouseholdCreationSpec.Instantiate
        }

        // After the whole story action: a core mod may give chips in it, and then there is nothing left to do.
        public class TbcStoryHook
        {
            public void StoryHook()
            {
                StoryOrig();
                Household h = null;
                try { h = Household.Find((ulong)sTbcHome.GetValue(this)); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTbc + 2]++; }
                TbcGive(h, false, ShortcutOn("townbotchips"));
            }
            public void StoryOrig() { } // receives AddServoBot.Execute
        }

        // The last chip was taken out of a Plumbot who is there. EA reads the name only through IsNullOrEmpty, and its own Sentience chip leaves the same "".
        // Without a body it is EA's clean-up (Sim.Dispose clears CreatedSim first and then drops all chips), and nobody chose that.
        public class TbcOutHook
        {
            public TraitChip OutHook(int slot)
            {
                TraitChip t = OutOrig(slot);
                try
                {
                    TraitChipManager m = (TraitChipManager)(object)this;
                    if (t != null && m.OwnerSim != null && m.GetInstalledTraitChips().Count == 0 && ShortcutOn("townbotchips")) TbcMark(m.Owner);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTbc + 2]++; }
                return t;
            }
            public TraitChip OutOrig(int slot) { return null; } // receives TraitChipManager.RemoveTraitChip
        }

        // Every Plumbot a Sim buys at the pedestal or builds comes to life here, those of the town do not. His family tree can be lost (EA clears it with a deleted
        // household and for distant relatives), the mark stays.
        public class TbcBuyHook
        {
            public static Sim BuyHook(SimDescription simDescription, Vector3 pos)
            {
                Sim s = BuyOrig(simDescription, pos);
                try { if (ShortcutOn("townbotchips")) TbcMark(simDescription); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTbc + 2]++; }
                return s;
            }
            public static Sim BuyOrig(SimDescription simDescription, Vector3 pos) { return null; } // receives Genetics.InstantiateRobotAndGrantPhone
        }
    }
}
