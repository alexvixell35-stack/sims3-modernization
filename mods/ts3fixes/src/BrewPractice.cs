using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Brewing and spell practice go on as the player asked (docs/10802). Two switches, both ON by default. No tuning value changes.
    // [verified, decompiled; values from the shipped tuning]. Counters are would / fixed / errors.
    //
    //   brewretry    [95060-95062] a brew that failed is tried again with the same recipe
    //   practiceon   [95063-95065] spell practice that the player ordered goes on after EA's 60 minutes
    //
    // Both end when another order waits, when a need is so low that EA ends work for it, when the player cancels, and with EA's own ends.
    public static partial class Fixes
    {
        const int kBrpBrew = 95060, kBrpPractice = 95063;
        const BindingFlags kBrpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). BrpDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool BrpTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void BrpDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool BrpHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sBrpMix = typeof(AlchemyStation).GetNestedType("MixPotion", kBrpAll);
        static FieldInfo BrpF(Type t, string f) { return t == null ? null : t.GetField(f, kBrpAll); }
        static readonly FieldInfo sBrpRecipe = BrpF(sBrpMix, "mChosenRecipe"), sBrpPotion = BrpF(sBrpMix, "mCreatedPotion"), sBrpGot = BrpF(sBrpMix, "mCreatedPotionWasAddedToInventory"), sBrpReal = BrpF(sBrpMix, "mRequireIngredients"),
            sBrpChance = BrpF(typeof(AlchemyStation), "kCreationChanceOfSuccess");

        sealed class BrpNote { public InteractionInstance Next; public string Key; }
        static readonly Dictionary<ulong, BrpNote> sBrpNotes = new Dictionary<ulong, BrpNote>();  // by Sim: the next try and its recipe
        static InteractionInstance sBrpCounted;

        static void ApplyBrewPractice()
        {
            if (ShortcutOn("brewretry") && BrpHave("brewretry", sBrpRecipe, "MixPotion.mChosenRecipe") && BrpHave("brewretry", sBrpPotion, "MixPotion.mCreatedPotion") && BrpHave("brewretry", sBrpGot, "MixPotion.mCreatedPotionWasAddedToInventory")
                && BrpHave("brewretry", sBrpReal, "MixPotion.mRequireIngredients") && BrpHave("brewretry", sBrpChance, "AlchemyStation.kCreationChanceOfSuccess"))
            {
                if (Patch(sBrpMix, "ShowMixPotionDialog", new Type[] { typeof(SpellcraftSkill) }, typeof(BrpMixHook), "DialogHook", "DialogOrig"))
                    Patch(sBrpMix, "Run", Type.EmptyTypes, typeof(BrpMixHook), "RunHook", "RunOrig");
                World.OnWorldQuitEventHandler += delegate { sBrpNotes.Clear(); };
            }
            if (ShortcutOn("practiceon"))
                Patch(typeof(MagicWand.PracticeSpellCasting), "LoopDel", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(BrpLoopHook), "LoopHook", "LoopOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Did the brew run to its end, with nothing but its own end to stop it? Finished is EA's mark for "the time is over".
        internal static bool BrpEnded(ExitReason exit) { return (exit & ExitReason.Finished) != 0 && (exit & ExitReason.Default & ~ExitReason.Finished) == 0; }

        // Is there anything against going on?
        internal static bool BrpGoesOn(bool orderWaits, bool urgentNeed, float chance) { return !orderWaits && !urgentNeed && chance > 0f; }

        // ---- brewretry ---------------------------------------------------------------------------------------------------

        // After a failure EA gives every ingredient back and ends the order all the same. Pushes the same order again, with the recipe noted.
        // There is no limit of ours: each try keeps EA's odds (60 percent at level 1) and time, so the row ends by itself, with the
        // ingredients (used up or taken by somebody), or with a need. Public: the forced repro calls it.
        public static void BrpAfter(InteractionInstance i)
        {
            Sim s = i.InstanceActor;
            AlchemyRecipe rec = (AlchemyRecipe)sBrpRecipe.GetValue(i);
            if (s == null || s.HasBeenDestroyed || i.Autonomous || rec == null || sBrpPotion.GetValue(i) == null || (bool)sBrpGot.GetValue(i) || !(bool)sBrpReal.GetValue(i) || !BrpEnded(s.ExitReason)) return;
            float[] odds = (float[])sBrpChance.GetValue(null);
            Skill k = s.SkillManager.GetElement(SkillNames.Spellcraft);
            float chance = k == null || k.SkillLevel < 0 || k.SkillLevel >= odds.Length ? 0f : odds[k.SkillLevel] - (s.HasTrait(TraitNames.SupernaturalSkeptic) ? TraitTuning.SupernaturalSkepticTraitPotionFailBump / 100f : 0f);
            if (!BrpGoesOn(s.InteractionQueue.Count > 1, UrgentStress(s) || s.BuffManager.HasElement(BuffNames.OnFire), chance) || !BrpTry("brewretry", kBrpBrew)) return;
            BrpNote n = new BrpNote();
            n.Next = i.InteractionDefinition.CreateInstance(i.Target, s, i.GetPriority(), false, true);
            n.Key = rec.Key;
            sBrpNotes[s.SimDescription.SimDescriptionId] = n;
            BrpDone(s.InteractionQueue.PushAsContinuation(n.Next, false), kBrpBrew);
        }

        // The recipe of this try, "Invalid" (EA's own cancel) when an ingredient is gone, null: not one of ours.
        static string BrpKey(InteractionInstance i)
        {
            Sim s = i.InstanceActor;
            BrpNote n;
            if (s == null || !sBrpNotes.TryGetValue(s.SimDescription.SimDescriptionId, out n) || n.Next != i) return null;
            sBrpNotes.Remove(s.SimDescription.SimDescriptionId);
            AlchemyRecipe rec = AlchemyRecipe.GetAlchemyRecipe(n.Key);
            if (rec == null) return "Invalid";
            foreach (AlchemyRecipe.AlchemyIngredientInfo l in rec.IngredientInfo)
                if (l != null && !string.IsNullOrEmpty(l.mIngredientName) && ((AlchemyStation)i.Target).FindAlchemyIngredient(s, l) == null) return "Invalid";
            return n.Key;
        }

        public class BrpMixHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try { BrpAfter((InteractionInstance)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBrpBrew + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }

            public string DialogHook(SpellcraftSkill spellcraftSkill)
            {
                string key = null;
                try { key = BrpKey((InteractionInstance)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBrpBrew + 2]++; }
                return key ?? DialogOrig(spellcraftSkill);
            }
            public string DialogOrig(SpellcraftSkill spellcraftSkill) { return null; }
        }

        // ---- practiceon --------------------------------------------------------------------------------------------------

        // EA's note for kDefaultPracticeTime: "Time, in minutes, that a Sim will practice spellcasting, unless the player drags the
        // interaction". Nothing reads such a wish, so an order ended after 60 minutes, too. What the Sim chose himself still does.
        public class BrpLoopHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim s = i.InstanceActor;
                bool over = s.HasExitReason(ExitReason.Finished);
                LoopOrig(smc, loopData);
                try
                {
                    if (over || i.Autonomous || !s.HasExitReason(ExitReason.Finished)) return;
                    Skill k = s.SkillManager.GetElement(SkillNames.Spellcasting);
                    if (s.InteractionQueue.Count > 1 || k != null && k.SkillLevel >= k.MaxSkillLevel) return;  // another order waits, or there is nothing left to learn
                    if (!ShortcutOn("practiceon")) { BrpTry("practiceon", kBrpPractice); return; }
                    s.RemoveExitReason(ExitReason.Finished);
                    if (UrgentStress(s)) s.AddExitReason(ExitReason.MoodFailure);  // the end EA gives work for a need, so skillreturn (docs/10102) knows it
                    if (sBrpCounted == i) return;
                    sBrpCounted = i;
                    BrpDone(!s.HasExitReason(ExitReason.Finished), kBrpPractice);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBrpPractice + 2]++; }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }
    }
}
