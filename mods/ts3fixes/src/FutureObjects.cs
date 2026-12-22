using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI;

namespace Ts3Fixes
{
    // Objects of Into the Future (docs/8405). Eight switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   hologroupgenre      [71130-71132] a holo-adventure with a group or a date has its genre, so it gives its moodlet and sound
    //   hologroupprice      [71133-71135] the group price of a holo-adventure is the sum of what each Sim pays
    //   synthprogramdone    [71136-71138] a cancelled "Program Recipe" teaches the food synthesizer nothing
    //   synthautonew        [71139-71141] a Sim who programs a recipe by himself takes one the machine does not know yet
    //   futureupgradecarry  [71142-71144] synthesizer and sonic shower keep their upgrades when they are packed
    //   sonicjetreset       [71145-71147] a reset turns off all jets of the sonic shower
    //   cleanupbase         [71148-71150] the shower upgrade and the sleeping bag run the end of EA's base class
    //   almanacqueststeps   [71151-71153] the almanac knows the later steps of a future quest too
    public static partial class Fixes
    {
        const int kFwoGenre = 71130, kFwoPrice = 71133, kFwoProgram = 71136, kFwoNew = 71139, kFwoCarry = 71142, kFwoJets = 71145, kFwoBase = 71148, kFwoQuest = 71151;
        const BindingFlags kFwoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FwoDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FwoTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FwoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FwoHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void FwoVoidFn();
        static readonly FieldInfo sFwoGenre = typeof(FutureTheatre.AttendHoloAdventure).GetField("mAdventureGenre", kFwoAll), sFwoTime = typeof(FutureFoodSynthesizer).GetField("kProgramRecipeTime", kFwoAll),
            sFwoJet = typeof(SonicShower).GetField("mShowerSideJetFx", kFwoAll), sFwoJet2 = typeof(SonicShower).GetField("mShowerSideJetFx2", kFwoAll);
        static readonly Type sFwoGroup = typeof(FutureTheatre).GetNestedType("AttendHoloAdventureWithGroup", kFwoAll), sFwoUpgrade = typeof(SonicShower).GetNestedType("UpgradePowerCleanse", kFwoAll),
            sFwoUi = typeof(CauseEffectService).GetNestedType("CauseEffectUiData", kFwoAll);

        static void ApplyFutureObjects()
        {
            if (ShortcutOn("hologroupgenre") && FwoHave("hologroupgenre", sFwoGenre, "AttendHoloAdventure.mAdventureGenre"))
                Patch(typeof(FutureTheatre.AttendHoloAdventure), "InRabbitHole", Type.EmptyTypes, typeof(FwoGenreHook), "InHook", "InOrig");
            Type groupDef = sFwoGroup == null ? null : sFwoGroup.GetNestedType("AttendAdventureWithDefinition", kFwoAll);
            if (ShortcutOn("hologroupprice") && FwoHave("hologroupprice", groupDef, "AttendHoloAdventureWithGroup.AttendAdventureWithDefinition"))
            {
                Patch(typeof(FutureTheatre), "CalculateAdventurePrice", new Type[] { typeof(Sim) }, typeof(FwoPriceHook), "PriceHook", "PriceOrig");
                Patch(sFwoGroup, "GetInteractionNameShared", new Type[] { typeof(Sim), typeof(ShowVenue), typeof(InteractionObjectPair) }, typeof(FwoNameHook), "NameHook", "NameOrig");
                Patch(groupDef, "Test", new Type[] { typeof(Sim), typeof(FutureTheatre), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(FwoFundsHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("synthprogramdone") && FwoHave("synthprogramdone", sFwoTime, "FutureFoodSynthesizer.kProgramRecipeTime"))
                Patch(typeof(FutureFoodSynthesizer.ProgramRecipe), "Run", Type.EmptyTypes, typeof(FwoProgramHook), "RunHook", "RunOrig");
            if (ShortcutOn("synthautonew"))
                Patch(typeof(FutureFoodSynthesizer.ProgramRecipe), "ConfigureInteraction", Type.EmptyTypes, typeof(FwoNewHook), "ConfigureHook", "ConfigureOrig");
            if (ShortcutOn("futureupgradecarry"))
            {
                Patch(typeof(GameObject), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(FwoCarryHook), "ExportHook", "ExportOrig");
                Patch(typeof(GameObject), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(FwoCarryHook), "ImportHook", "ImportOrig");
            }
            if (ShortcutOn("sonicjetreset") && FwoHave("sonicjetreset", sFwoJet, "SonicShower.mShowerSideJetFx") && FwoHave("sonicjetreset", sFwoJet2, "SonicShower.mShowerSideJetFx2"))
                Patch(typeof(SonicShower), "DoReset", null, typeof(FwoResetHook), "ResetHook", "ResetOrig");
            if (ShortcutOn("cleanupbase") && FwoHave("cleanupbase", sFwoUpgrade, "SonicShower.UpgradePowerCleanse"))
            {
                Patch(sFwoUpgrade, "Cleanup", Type.EmptyTypes, typeof(FwoUpgradeHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(SleepingBag.Sleep), "Cleanup", Type.EmptyTypes, typeof(FwoBagHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("almanacqueststeps") && FwoHave("almanacqueststeps", sFwoUi, "CauseEffectService.CauseEffectUiData"))
            {
                Type[] id = { typeof(ObjectGuid) };
                Patch(sFwoUi, "IsDystopiaWorldOppInProgress", id, typeof(FwoDystopiaHook), "BusyHook", "BusyOrig");
                Patch(sFwoUi, "IsUtopiaWorldOppInProgress", id, typeof(FwoUtopiaHook), "BusyHook", "BusyOrig");
                Patch(sFwoUi, "IsReturnNormalOppInProgress", id, typeof(FwoNormalHook), "BusyHook", "BusyOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Recipes a machine knows as one number, a bit for each place in EA's list, and back.
        internal static int FwoPack(bool[] known) { int r = 0; for (int i = 0; i < known.Length && i < 31; i++) if (known[i]) r |= 1 << i; return r; }
        internal static bool FwoKnows(int packed, int i) { return i >= 0 && i < 31 && (packed & 1 << i) != 0; }

        // May a Sim choose this recipe by himself?
        internal static bool FwoOpen(bool known, int skill, int needs) { return !known && skill >= needs; }

        // Differs the group price? prices: what each Sim of the household pays; leader: what the one who asks pays.
        internal static bool FwoOther(int[] prices, int leader) { int s = 0; foreach (int p in prices) s += p; return s != leader * prices.Length; }

        // ---- hologroupgenre ----------------------------------------------------------------------------------------------

        public class FwoGenreHook
        {
            public bool InHook()
            {
                try
                {
                    // the group and the "with" order carry the genre in definitions of their own, which EA's InRabbitHole does not read
                    InteractionDefinition d = ((InteractionInstance)(object)this).InteractionDefinition;
                    FieldInfo f = d.GetType().DeclaringType == typeof(FutureTheatre.AttendHoloAdventure) ? null : d.GetType().GetField("AdventureGenre", kFwoAll);
                    object g = f == null ? null : f.GetValue(d);
                    if (g != null && (int)g != (int)sFwoGenre.GetValue(this) && FwoTry("hologroupgenre", kFwoGenre))
                    {
                        sFwoGenre.SetValue(this, g);
                        FwoDone((int)sFwoGenre.GetValue(this) == (int)g, kFwoGenre);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFwoGenre + 2]++; }
                return InOrig();
            }
            public bool InOrig() { return false; }
        }

        // ---- hologroupprice ----------------------------------------------------------------------------------------------

        static Queue<int> sFwoPrices;  // set only inside the two calls below, which do not sleep
        static Sim sFwoLeader;

        // EA's two loops go over the Sims of the group and ask for the leader's price each time: hand out the price of each instead.
        static void FwoAsk(Sim a)
        {
            try
            {
                GroupingSituation g = a == null ? null : a.GetSituationOfType<GroupingSituation>();
                if (g == null) return;
                List<int> p = new List<int>();
                foreach (Sim s in g.Participants) if (s != null && s.Household == a.Household) p.Add(FutureTheatre.CalculateAdventurePrice(s));
                if (!FwoOther(p.ToArray(), FutureTheatre.CalculateAdventurePrice(a)) || !FwoTry("hologroupprice", kFwoPrice)) return;
                sFwoPrices = new Queue<int>(p);
                sFwoLeader = a;
                FwoDone(true, kFwoPrice);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFwoPrice + 2]++; }
        }

        static void FwoAsked() { sFwoPrices = null; sFwoLeader = null; }

        public class FwoPriceHook
        {
            public static int PriceHook(Sim a)
            {
                if (sFwoPrices != null && a == sFwoLeader && sFwoPrices.Count > 0) return sFwoPrices.Dequeue();
                return PriceOrig(a);
            }
            public static int PriceOrig(Sim a) { return 0; }
        }

        public class FwoNameHook
        {
            public static string NameHook(Sim a, ShowVenue target, InteractionObjectPair interaction)
            {
                FwoAsk(a);
                try { return NameOrig(a, target, interaction); }
                finally { FwoAsked(); }
            }
            public static string NameOrig(Sim a, ShowVenue target, InteractionObjectPair interaction) { return null; }
        }

        public class FwoFundsHook
        {
            protected bool TestHook(Sim a, FutureTheatre target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                FwoAsk(a);
                try { return TestOrig(a, target, isAutonomous, ref tip); }
                finally { FwoAsked(); }
            }
            protected bool TestOrig(Sim a, FutureTheatre target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- synthprogramdone, synthautonew --------------------------------------------------------------------------------

        static FutureFoodSynthesizer.UnlockableRecipe FwoChosen(InteractionInstance i)
        {
            InteractionDefinition d = i.InteractionDefinition;
            return (FutureFoodSynthesizer.UnlockableRecipe)d.GetType().GetProperty("RecipeChosen", kFwoAll).GetValue(d, null);
        }

        public class FwoProgramHook : FutureFoodSynthesizer.ProgramRecipe
        {
            // EA's body with one change: what the work brings comes only when the work was finished, as in "Improve Meal Quality"
            public bool RunHook()
            {
                string key = null;
                try { key = FwoChosen(this).mRecipeName; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFwoProgram + 2]++; }
                if (key == null) return RunOrig();
                if (!ShortcutOn("synthprogramdone"))
                {
                    bool knew = Target.IsRecipeProgrammed(key), r = RunOrig();
                    if (!r && !knew && Target.IsRecipeProgrammed(key)) PatchCounters()[kFwoProgram]++;
                    return r;
                }
                if (CheckForCancelAndCleanup() || !Target.RouteToOpen(this, true)) return false;
                StandardEntry();
                BeginCommodityUpdates();
                EnterStateMachine("FoodReplicatorEP11", "FoodSynthesizerEnter", "x", "Replicator");
                AnimateSim("ProgramRecipe");
                bool done = DoTimedLoop((float)sFwoTime.GetValue(null), ExitReason.Default);
                if (done) Target.RecipeUnlocked(key);
                else PatchCounters()[kFwoProgram + 1]++;  // changed: EA gives everything below for a cancelled order too
                AnimateSim("FoodSynthesizerExit");
                if (done)
                {
                    Actor.ShowTNSIfSelectable(Localization.LocalizeString(Actor.IsFemale, "Gameplay/Objects/Appliances/SynthesizerProgram:UnlockedRecipe", Localization.LocalizeString("Gameplay/Excel/RecipeMasterList/Data:" + key)),
                        StyledNotification.NotificationStyle.kGameMessagePositive, ObjectGuid.InvalidObjectGuid, Actor.ObjectId);
                    FutureSkill f = Actor.SkillManager.AddElement(SkillNames.Future) as FutureSkill;
                    if (f != null)
                    {
                        f.FoodSynthesized++;
                        f.TestForNewLifetimeOpp();
                        if (f.SynthesizedCompleted)
                        {
                            Target.ImproveMealQualityIndex = 4;
                            EventTracker.SendEvent(EventTypeId.kImprovedFoodSynthesizer, Actor);
                        }
                    }
                }
                EndCommodityUpdates(done);
                StandardExit();
                return !CheckForCancelAndCleanup() && done;
            }
            public bool RunOrig() { return false; }
        }

        public class FwoNewHook
        {
            public void ConfigureHook()
            {
                ConfigureOrig();
                try
                {
                    FutureFoodSynthesizer.ProgramRecipe i = (FutureFoodSynthesizer.ProgramRecipe)(object)this;
                    if (!i.Autonomous && !i.AutoSolve || i.Target == null || i.Target.mUnlockableRecipes == null) return;
                    int skill = Math.Max(0, i.Actor.SkillManager.GetSkillLevel(SkillNames.Future));
                    FutureFoodSynthesizer.UnlockableRecipe was = FwoChosen(i);
                    if (FwoOpen(i.Target.IsRecipeProgrammed(was.mRecipeName), skill, was.mSkillLevelRequired)) return;
                    List<FutureFoodSynthesizer.UnlockableRecipe> open = new List<FutureFoodSynthesizer.UnlockableRecipe>();
                    foreach (FutureFoodSynthesizer.UnlockableRecipe r in i.Target.mUnlockableRecipes) if (FwoOpen(r.mIsRecipeProgrammed, skill, r.mSkillLevelRequired)) open.Add(r);
                    if (open.Count == 0 || !FwoTry("synthautonew", kFwoNew)) return;
                    InteractionDefinition d = i.InteractionDefinition;
                    d.GetType().GetProperty("RecipeChosen", kFwoAll).SetValue(d, RandomUtil.GetRandomObjectFromList(open), null);
                    FwoDone(!i.Target.IsRecipeProgrammed(FwoChosen(i).mRecipeName), kFwoNew);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFwoNew + 2]++; }
            }
            public void ConfigureOrig() { }
        }

        // ---- futureupgradecarry --------------------------------------------------------------------------------------------

        const uint kFwoKeyMeals = 0x71F0A001u, kFwoKeyRecipes = 0x71F0A002u, kFwoKeyPower = 0x71F0A003u, kFwoKeyColor = 0x71F0A004u, kFwoKeyRgb = 0x71F0A005u;  // our own keys; EA's readers skip unknown ones

        static int FwoRecipes(FutureFoodSynthesizer s)
        {
            bool[] k = new bool[s.mUnlockableRecipes == null ? 0 : s.mUnlockableRecipes.Length];
            for (int i = 0; i < k.Length; i++) k[i] = s.mUnlockableRecipes[i].mIsRecipeProgrammed;
            return FwoPack(k);
        }

        public class FwoCarryHook
        {
            public bool ExportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter w)
            {
                bool ok = ExportOrig(keys, ids, w);
                object o = this;
                if (!(o is FutureFoodSynthesizer) && !(o is SonicShower)) return ok;
                try
                {
                    FutureFoodSynthesizer s = o as FutureFoodSynthesizer;
                    SonicShower b = o as SonicShower;
                    if (s != null && (s.ImproveMealQualityIndex > 0 || FwoRecipes(s) != 0) && FwoTry("futureupgradecarry", kFwoCarry))
                    {
                        w.WriteInt32(kFwoKeyMeals, s.ImproveMealQualityIndex);
                        w.WriteInt32(kFwoKeyRecipes, FwoRecipes(s));
                    }
                    if (b != null && b.ShowerColorName != null && FwoTry("futureupgradecarry", kFwoCarry))
                    {
                        w.WriteBool(kFwoKeyPower, b.PowerCleanseUpgrade);
                        w.WriteString(kFwoKeyColor, b.ShowerColorName);
                        w.WriteInt32(kFwoKeyRgb, b.ShowerColor.Red << 16 | b.ShowerColor.Green << 8 | b.ShowerColor.Blue);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFwoCarry + 2]++; }
                return ok;
            }
            public bool ExportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter w) { return false; }

            public bool ImportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r)
            {
                bool ok = ImportOrig(keys, ids, r);
                object o = this;
                if (!(o is FutureFoodSynthesizer) && !(o is SonicShower) || !ShortcutOn("futureupgradecarry")) return ok;
                try
                {
                    FutureFoodSynthesizer s = o as FutureFoodSynthesizer;
                    SonicShower b = o as SonicShower;
                    int meals, known, rgb;
                    bool power;
                    string color;
                    if (s != null && r.ReadInt32(kFwoKeyMeals, out meals, 0) && r.ReadInt32(kFwoKeyRecipes, out known, 0))
                    {
                        s.ImproveMealQualityIndex = meals;
                        for (int i = 0; s.mUnlockableRecipes != null && i < s.mUnlockableRecipes.Length; i++) if (FwoKnows(known, i)) s.mUnlockableRecipes[i].mIsRecipeProgrammed = true;
                        FwoDone(FwoRecipes(s) == known, kFwoCarry);
                    }
                    if (b != null && r.ReadBool(kFwoKeyPower, out power, false) && r.ReadString(kFwoKeyColor, out color, null) && color != null && r.ReadInt32(kFwoKeyRgb, out rgb, 0))
                    {
                        b.PowerCleanseUpgrade = power;
                        b.ShowerColorName = color;
                        b.ShowerColor = new Color(rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
                        FwoDone(b.PowerCleanseUpgrade == power, kFwoCarry);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFwoCarry + 2]++; }
                return ok;
            }
            public bool ImportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r) { return false; }
        }

        // ---- sonicjetreset -------------------------------------------------------------------------------------------------

        public class FwoResetHook : SonicShower
        {
            protected void ResetHook(ResetInformation info)
            {
                try
                {
                    if ((sFwoJet.GetValue(this) != null || sFwoJet2.GetValue(this) != null) && FwoTry("sonicjetreset", kFwoJets))
                    {
                        StopFullShowerFX(null, null);
                        FwoDone(sFwoJet.GetValue(this) == null && sFwoJet2.GetValue(this) == null, kFwoJets);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFwoJets + 2]++; }
                ResetOrig(info);
            }
            protected void ResetOrig(ResetInformation info) { }
        }

        // ---- cleanupbase ---------------------------------------------------------------------------------------------------

        // The part of EA's Cleanup that these two leave out: progress meter, motives that still run, the use list, requested walk styles.
        static void FwoEnd(object self, Type cls)
        {
            InteractionInstance i = (InteractionInstance)self;
            MethodInfo end = null;
            try
            {
                if (!i.StandardEntryCalled || !FwoTry("cleanupbase", kFwoBase)) return;
                end = cls.BaseType.GetMethod("Cleanup", kFwoAll);
                FwoDone(end != null, kFwoBase);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFwoBase + 2]++; }
            if (end != null) ((FwoVoidFn)Bind(typeof(FwoVoidFn), i, end))();
        }

        public class FwoUpgradeHook
        {
            public void CleanupHook() { CleanupOrig(); FwoEnd(this, sFwoUpgrade); }
            public void CleanupOrig() { }
        }

        public class FwoBagHook
        {
            public void CleanupHook() { CleanupOrig(); FwoEnd(this, typeof(SleepingBag.Sleep)); }
            public void CleanupOrig() { }
        }

        // ---- almanacqueststeps ---------------------------------------------------------------------------------------------

        // The steps of each quest that EA's lists for the almanac leave out.
        static bool FwoOnStep(ObjectGuid sim, params OpportunityNames[] steps)
        {
            try
            {
                Sim s = GameObject.GetObject<Sim>(sim);
                if (s == null || s.OpportunityManager == null) return false;
                foreach (OpportunityNames o in steps)
                {
                    if (!s.OpportunityManager.HasOpportunity(o)) continue;
                    if (!FwoTry("almanacqueststeps", kFwoQuest)) return false;
                    FwoDone(true, kFwoQuest);
                    return true;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFwoQuest + 2]++; }
            return false;
        }

        public class FwoDystopiaHook
        {
            public bool BusyHook(ObjectGuid sim) { return BusyOrig(sim) || FwoOnStep(sim, OpportunityNames.EP11_Trigger_DystopiaFuture3, OpportunityNames.EP11_Trigger_DystopiaFuture4); }
            public bool BusyOrig(ObjectGuid sim) { return false; }
        }

        public class FwoUtopiaHook
        {
            public bool BusyHook(ObjectGuid sim) { return BusyOrig(sim) || FwoOnStep(sim, OpportunityNames.EP11_Trigger_UtopiaFuture3, OpportunityNames.EP11_Trigger_UtopiaFuture4); }
            public bool BusyOrig(ObjectGuid sim) { return false; }
        }

        public class FwoNormalHook
        {
            public bool BusyHook(ObjectGuid sim) { return BusyOrig(sim) || FwoOnStep(sim, OpportunityNames.EP11_TrashTalkEnvironment); }
            public bool BusyOrig(ObjectGuid sim) { return false; }
        }
    }
}
