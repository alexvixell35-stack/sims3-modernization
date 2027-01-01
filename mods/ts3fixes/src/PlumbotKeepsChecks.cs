using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of PlumbotKeeps.cs (docs/12709). Test game only, never saved. make: a test Plumbot, one step before. force: everything in one step, counters set
    // to 0 first. result: the counters. clean: the Plumbot goes.
    public static partial class Fixes
    {
        delegate string PkForce(Sim me);

        static Sim sPkBot;

        static object PkCheck(string sw, string what, int slot, PkForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += "Plumbot taken away " + PkClean();
                else if (!GameUtils.IsInstalled(ProductVersion.EP11)) line += "Into the Future is not installed; verdict: SETUP";
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else if (what == "make")
                {
                    PkClean();
                    SimDescription d = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, RobotForms.Humanoid);
                    Household.NpcHousehold.Add(d);
                    sPkBot = d.Instantiate(me.Position);
                    if (sPkBot != null) sPkBot.Autonomy.IncrementAutonomyDisabled();
                    line += "ready " + (sPkBot != null && d.TraitChipManager != null);
                }
                else
                {
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: WRONG"; }
            DiagLine(line);
            return line;
        }

        static bool PkClean()
        {
            Sim s = sPkBot;
            sPkBot = null;
            if (s == null || s.HasBeenDestroyed) return false;
            SimDescription d = s.SimDescription;
            s.Destroy();
            d.Dispose();
            return true;
        }

        static SimDescription PkDesc() { return sPkBot == null || sPkBot.HasBeenDestroyed ? null : sPkBot.SimDescription; }

        static bool PkChip(SimDescription d, TraitChipName chip, int slot)
        {
            TraitChip t = TraitChipManager.CreateTraitChip(chip);
            return t != null && d.TraitChipManager.AddTraitChip(t, slot);
        }

        static void PkChipOut(SimDescription d, int slot)
        {
            TraitChip t = d.TraitChipManager.RemoveTraitChip(slot);
            if (t != null) t.Destroy();
        }

        static int PkChips(SimDescription d) { return d.TraitChipManager.GetInstalledTraitChips().Count; }

        // ---- chipskills ----------------------------------------------------------------------------------------------
        static readonly FieldInfo sCkpFish = typeof(Fishing).GetField("mNumberFishCaught", kInstAll), sCkpFood = typeof(FutureSkill).GetField("mFoodSynthesized", kInstAll);

        static int CkpCount(SimDescription d, SkillNames name, FieldInfo f)
        {
            Skill s = d.SkillManager.GetElement(name);
            return s == null ? -1 : (int)f.GetValue(s);
        }

        static string CkpForce(Sim me)
        {
            SimDescription d = PkDesc();
            if (d == null || d.TraitChipManager == null) return "no Plumbot from the step before; verdict: SETUP";
            if (sCkpFish == null || sCkpFood == null) return "count of the skill found: fish " + (sCkpFish != null) + ", food " + (sCkpFood != null) + "; verdict: SETUP";
            SkillManager k = d.SkillManager;
            // Every slot full (the shipped data start with 3), so that EA's move does not add its own Ability To Learn chip.
            bool fisher = PkChip(d, TraitChipName.FisherBot, 0), learn = PkChip(d, TraitChipName.AbilityToLearn, 1);
            if (d.TraitChipManager.GetOpenTraitChipSlot() == 2) PkChip(d, TraitChipName.Cleaner, 2);
            Skill fish = k.GetElement(SkillNames.Fishing), future = k.GetElement(SkillNames.Future);
            bool f1 = CkpFromChip(fish), f2 = CkpFromChip(future);
            int open = d.TraitChipManager.GetOpenTraitChipSlot();
            if (!fisher || !learn || !f1 || !f2 || open != -1)
                return "before: Fisher chip " + fisher + ", Ability To Learn chip " + learn + ", fishing from the chip " + f1 + ", future skill as EA gives it " + f2 + ", open slot " + open + "; verdict: SETUP";
            sCkpFish.SetValue(fish, 50);
            sCkpFood.SetValue(future, 20);

            Household.AddServobotToHouseholdFixup(sPkBot);      // what every move runs
            k.AddRobotOverrideSkill(SkillNames.Future);         // what every new body runs
            int fishes = CkpCount(d, SkillNames.Fishing, sCkpFish), food = CkpCount(d, SkillNames.Future, sCkpFood);
            bool full = CkpFromChip(k.GetElement(SkillNames.Fishing)) && CkpFromChip(k.GetElement(SkillNames.Future));

            // Controls: a skill he learned himself goes aside for the chip and comes back; a chip that is taken out takes its skill along, and starts at 0 again.
            int extra = d.TraitChipManager.NumTraitSlots;
            d.TraitChipManager.UpgradeNumTraitChips(extra + 1);
            Skill own = k.AddElement(SkillNames.Cooking);
            if (own != null) own.ForceGainPointsForLevelUp();
            float points = own == null ? 0f : own.SkillPoints;
            bool chef = PkChip(d, TraitChipName.Chef, extra), over = CkpFromChip(k.GetElement(SkillNames.Cooking));
            if (points <= 0f || !chef || !over) return "learned cooking points " + points + ", Chef chip " + chef + ", cooking from the chip " + over + "; verdict: SETUP";
            PkChipOut(d, extra);
            bool back = object.ReferenceEquals(k.GetElement(SkillNames.Cooking), own) && own.SkillPoints == points;
            PkChipOut(d, 0);
            bool gone = k.GetElement(SkillNames.Fishing) == null;
            bool again = PkChip(d, TraitChipName.FisherBot, 0) && CkpCount(d, SkillNames.Fishing, sCkpFish) == 0;
            string verdict = !full || !back || !gone || !again ? "WRONG" : fishes == 50 && food == 20 ? "FIXED" : fishes == 0 && food == 0 ? "BROKEN" : "WRONG";
            return "after a move: fish caught " + fishes + " of 50, food made on a new body " + food + " of 20, both skills still full " + full + "; own cooking back after the Chef chip " + back
                + "; Fisher chip out: skill gone " + gone + ", in again: starts at 0 " + again + "; verdict: " + verdict;
        }

        public static object ChipSkillsCheck(string what) { return PkCheck("chipskills", what, kCkp, CkpForce); }

        // ---- chipmood ------------------------------------------------------------------------------------------------
        static string PmdSay(Sim s)
        {
            string[] n = { "happy", "sad", "angry" };
            string b = "", t = "";
            for (int i = 0; i < 3; i++)
            {
                if (s.BuffManager.HasElement(sPmdBuffs[i])) b += (b == "" ? "" : "+") + n[i];
                if (s.TraitManager.HasElement(sPmdTraits[i])) t += (t == "" ? "" : "+") + n[i];
            }
            return "moodlet " + (b == "" ? "none" : b) + ", trait " + (t == "" ? "none" : t);
        }

        static string PmdForce(Sim me)
        {
            SimDescription d = PkDesc();
            if (d == null || d.TraitChipManager == null) return "no Plumbot from the step before; verdict: SETUP";
            Sim s = sPkBot;
            bool chip = PkChip(d, TraitChipName.HumanEmotion, 0), learn = PkChip(d, TraitChipName.AbilityToLearn, 1);
            string fresh = PmdSay(s);
            if (!chip || !learn || !PmdTogether(s, 0)) return "before: Human Emotion chip " + chip + ", Ability To Learn chip " + learn + ", new chip: " + fresh + "; verdict: SETUP";

            Household.AddServobotToHouseholdFixup(s);           // what every move runs
            string move = PmdSay(s);
            bool m1 = PmdTogether(s, 0);

            // Sad mode, then what a new body has: the traits of the description, no moodlets. OccultRobot.SetupInstantiatedSim puts the chips on with this call.
            PmdSet(s, 1);
            bool sad = PmdTogether(s, 1);
            s.BuffManager.RemoveElement(BuffNames.ServobotSadMode);
            if (!sad || PmdBuff(s) != -1 || PmdTrait(s) != 1) return "sad mode set " + sad + ", then without the moodlet: " + PmdSay(s) + "; verdict: SETUP";
            d.TraitChipManager.ResetAllInstalledChips();
            string trip = PmdSay(s);
            bool m2 = PmdTogether(s, 1), mixed = PmdBuff(s) == 0 && s.TraitManager.HasElement(sPmdTraits[0]) && s.TraitManager.HasElement(sPmdTraits[1]);

            // The trip home on the body that stayed: happy from before, the traits of the trip say sad. GameStates then hands over the moodlets of the trip.
            PmdSet(s, 0);
            s.TraitManager.RemoveElement(sPmdTraits[0]);
            s.TraitManager.AddHiddenElement(sPmdTraits[1]);
            if (PmdBuff(s) != 0 || PmdTrait(s) != 1 || s.TraitManager.HasElement(sPmdTraits[0])) return "trip home, before: " + PmdSay(s) + "; verdict: SETUP";
            SimDescription import = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, RobotForms.Humanoid);
            s.BuffManager.LoadBuffsFromTravel(import);
            import.Dispose();
            string home = PmdSay(s);
            bool m3 = PmdTogether(s, 1);

            // Sad, Broke Emotion and the repair: EA shows him happy. Then the trip home with what he has now, and the next new body: still happy.
            PmdSet(s, 1);
            s.Motives.SetMax(CommodityKind.Maintenence);
            s.BuffManager.AddElement(BuffNames.ServobotBrokeEmotion, Origin.FromHumanEmotionChip);
            bool b1 = s.BuffManager.HasElement(BuffNames.ServobotBrokeEmotion);
            string during = PmdSay(s);
            bool none = PmdTogether(s, -1);
            s.BuffManager.RemoveElement(BuffNames.ServobotBrokeEmotion);
            string repaired = PmdSay(s);
            if (!b1 || s.BuffManager.HasElement(BuffNames.ServobotBrokeEmotion) || PmdBuff(s) != 0)
                return "Broke Emotion added " + b1 + ", gone again " + !s.BuffManager.HasElement(BuffNames.ServobotBrokeEmotion) + ", maintenance " + s.Motives.GetMotiveValue(CommodityKind.Maintenence) + ", after it: " + repaired + "; verdict: SETUP";
            import = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, RobotForms.Humanoid);
            s.BuffManager.LoadBuffsFromTravel(import);
            import.Dispose();
            string home2 = PmdSay(s);
            none &= PmdTogether(s, 0);
            s.BuffManager.RemoveElement(BuffNames.ServobotHappyMode);
            d.TraitChipManager.ResetAllInstalledChips();
            string trip2 = PmdSay(s);
            none &= PmdTogether(s, 0);

            // An older save: happy with the sad trait left over. The load step makes him happy.
            PmdSet(s, 0);
            s.TraitManager.RemoveElement(sPmdTraits[0]);
            s.TraitManager.AddHiddenElement(sPmdTraits[1]);
            if (PmdBuff(s) != 0 || PmdTrait(s) != 1) return "older save, before: " + PmdSay(s) + "; verdict: SETUP";
            PmdLoaded(null, null);
            string old = PmdSay(s);
            bool m4 = none && PmdTogether(s, 0);

            // Controls: no mode comes back while the Broke Emotion moodlet is there; a chip that is taken out takes both parts along.
            s.BuffManager.AddElement(BuffNames.ServobotBrokeEmotion, Origin.FromHumanEmotionChip);
            bool broke = s.BuffManager.HasElement(BuffNames.ServobotBrokeEmotion);
            d.TraitChipManager.ResetAllInstalledChips();
            bool quiet = !broke || PmdBuff(s) == -1;
            s.BuffManager.RemoveElement(BuffNames.ServobotBrokeEmotion);
            PkChipOut(d, 0);
            bool gone = PmdBuff(s) == -1 && PmdTrait(s) == -1;
            string verdict = !quiet || !gone ? "WRONG" : m1 && m2 && m3 && m4 ? "FIXED" : !m1 && mixed && !m3 ? "BROKEN" : "WRONG";
            return "happy, after a move: " + move + "; sad, on a new body: " + trip + "; sad chosen on the trip, back home: " + home + "; no mode during Broke Emotion " + quiet + " (added " + broke + "), chip out: both gone " + gone + "; verdict: " + verdict
                + " (sad, then Broke Emotion: " + during + "; repaired: " + repaired + "; then back home: " + home2 + "; on a new body: " + trip2 + "; older save after loading: " + old + ")";
        }

        public static object ChipMoodCheck(string what) { return PkCheck("chipmood", what, kPmd, PmdForce); }

        // ---- townbotchips --------------------------------------------------------------------------------------------
        static SimUtils.SimCreationSpec TbcSpec()
        {
            SimUtils.SimCreationSpec p = new SimUtils.SimCreationSpec();
            p.Age = CASAgeGenderFlags.Adult;
            p.Gender = CASAgeGenderFlags.Female;
            p.IsEP11Bot = true;
            p.Normalize();
            return p;
        }

        static SimDescription TbcBot(Household h, int quality)
        {
            SimDescription d = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, RobotForms.Humanoid);
            ((CASRobotData)d.SupernaturalData).BotQualityLevel = quality;  // EA draws 0 to 10: nothing may hang on it
            h.Add(d);
            d.HomeWorld = WorldName.FutureWorld;  // after Add, which sets the town we are in
            return d;
        }

        // One set: 3 to 5 chips, each in a slot of its own.
        static bool TbcOneSet(SimDescription d)
        {
            int inSlots = 0;
            foreach (TraitChip t in d.TraitChipManager.GetAllTraitChips()) if (t != null) inSlots++;
            int n = PkChips(d);
            return n >= 3 && n <= 5 && inSlots == n;
        }

        static string TbcForce(Sim me)
        {
            FieldInfo spec = sTbcStory == null ? null : sTbcStory.GetField("mSim", kInstAll);
            if (sTbcPlayed == null) return "PlumbBob.sCurrentNonNullHousehold found False; verdict: SETUP";
            if (sTbcHome == null || spec == null) return "AddServoBot found " + (sTbcStory != null) + ", its household " + (sTbcHome != null) + ", its Plumbot " + (spec != null) + "; verdict: SETUP";
            Household h = null;
            SimDescription mine = null;
            try
            {
                // EA's maker of households, with one Plumbot in it
                SimUtils.HouseholdCreationSpec house = new SimUtils.HouseholdCreationSpec();
                house.Sims.Add(TbcSpec());
                h = house.Instantiate();
                SimDescription made = h == null || h.AllSimDescriptions.Count != 1 ? null : h.AllSimDescriptions[0];
                if (made == null || !made.IsEP11Bot || made.TraitChipManager == null || !TbcTown(h)) return "household made " + (h != null) + ", with a Plumbot " + (made != null && made.IsEP11Bot) + ", a town household " + TbcTown(h) + "; verdict: SETUP";
                bool first = TbcOneSet(made);
                int n1 = PkChips(made);

                // EA's story action, aimed at this household
                StoryAction act = (StoryAction)sTbcStory.GetConstructors(kInstAll)[0].Invoke(new object[] { null });
                sTbcHome.SetValue(act, h.HouseholdId);
                spec.SetValue(act, TbcSpec());
                act.Execute();
                if (h.AllSimDescriptions.Count != 2) return "story action: members " + h.AllSimDescriptions.Count + " of 2; verdict: SETUP";
                SimDescription told = h.AllSimDescriptions[1];
                int n2 = PkChips(told);

                // Residents from before: one without chips, one whose chip EA dropped because he has no body, one whose only chip was taken out, one that somebody built,
                // two that were bought (children of the buyer: one by EA's own step, one as before this fix, without the mark), and one of the played family.
                SimDescription bare = TbcBot(h, 10), gone = TbcBot(h, 5), taken = TbcBot(h, 0), built = TbcBot(h, 0), bought = TbcBot(h, 0), shop = TbcBot(h, 0);
                bool dropped = PkChip(gone, TraitChipName.Cleaner, 0);
                gone.TraitChipManager.CleanupTraitChips();
                bool bodies = taken.Instantiate(me.Position) != null && Genetics.InstantiateRobotAndGrantPhone(bought, me.Position) != null;
                bool chip = PkChip(taken, TraitChipName.Cleaner, 0);
                PkChipOut(taken, 0);
                ((CASRobotData)built.SupernaturalData).CreatorSim = me.SimDescription.SimDescriptionId;
                me.Genealogy.AddChild(bought.Genealogy);  // as PurchaseBot does
                me.Genealogy.AddChild(shop.Genealogy);
                if (shop.Genealogy.Parents.Count != 1 || bare.Genealogy.Parents.Count != 0 || made.Genealogy.Parents.Count != 0 || told.Genealogy.Parents.Count != 0)
                    return "parents: bought " + shop.Genealogy.Parents.Count + " of 1, resident " + bare.Genealogy.Parents.Count + ", new household " + made.Genealogy.Parents.Count + ", story " + told.Genealogy.Parents.Count + " of 0; verdict: SETUP";
                if (!bodies || !dropped || PkChips(gone) != 0 || PkChips(bought) != 0)
                    return "bodies " + bodies + ", chip put in " + dropped + " and dropped " + (PkChips(gone) == 0) + ", bought one without chips " + (PkChips(bought) == 0) + "; verdict: SETUP";
                mine = TbcBot(me.Household, 0);
                if (!chip || PkChips(taken) != 0 || PkChips(bare) != 0 || !TbcBare(mine)) return "residents: chip put in " + chip + ", taken out " + (PkChips(taken) == 0) + ", other without chips " + (PkChips(bare) == 0) + ", one of the family without chips " + TbcBare(mine) + "; verdict: SETUP";
                // The same family as the one that was played last (a save made in Edit Town): nobody gets any.
                Household last = TbcPlayed();
                bool spared;
                try
                {
                    sTbcPlayed.SetValue(null, h);
                    TbcLoaded(null, null);
                    spared = PkChips(bare) == 0 && PkChips(gone) == 0;
                }
                finally { sTbcPlayed.SetValue(null, last); }
                TbcLoaded(null, null);
                bool healed = TbcOneSet(bare) && TbcOneSet(gone);
                int n3 = PkChips(bare), n4 = PkChips(gone);
                TbcLoaded(null, null);
                bool once = PkChips(bare) == n3 && PkChips(gone) == n4 && PkChips(made) == n1 && PkChips(told) == n2, left = PkChips(taken) == 0 && PkChips(built) == 0 && PkChips(bought) == 0 && PkChips(shop) == 0 && PkChips(mine) == 0;
                bool on = ShortcutOn("townbotchips");
                bool story = n2 == 0 && !on || TbcOneSet(told);  // with the switch off a core mod may have given him his chips
                string verdict = !once || !left || !spared || !story ? "WRONG" : first && healed ? "FIXED" : n1 == 0 && n3 == 0 && n4 == 0 ? "BROKEN" : "WRONG";
                return "one set of chips: in a new household " + first + ", residents from before (one lost his body) " + healed + "; story Plumbot never two sets " + story + "; a second load adds none " + once
                    + "; chip taken out, built, bought, played family: none given " + left + ", family played last: none " + spared + "; verdict: " + verdict + " (qualities " + ((CASRobotData)made.SupernaturalData).BotQualityLevel + ", " + ((CASRobotData)told.SupernaturalData).BotQualityLevel + ", 10 and 5; chips " + n1 + ", story " + n2 + ", residents " + n3 + " and " + n4 + ")";
            }
            finally
            {
                if (mine != null) { me.Household.Remove(mine); mine.Dispose(); }
                if (h != null)
                {
                    foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions))
                    {
                        if (d.Genealogy != null && me.Genealogy.Children.Contains(d.Genealogy)) me.Genealogy.RemoveDirectRelation(d.Genealogy);
                        if (d.CreatedSim != null) d.CreatedSim.Destroy();
                        d.Dispose();
                    }
                    if (!h.HasBeenDestroyed) h.Destroy();
                }
            }
        }

        public static object TownBotChipsCheck(string what) { return PkCheck("townbotchips", what, kTbc, TbcForce); }
    }
}
