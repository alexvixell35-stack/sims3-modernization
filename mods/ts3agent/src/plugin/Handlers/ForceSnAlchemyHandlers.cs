using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6900 (ops setup|trigger|read|undo; read prints "<switch> force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Each calls EA's own method on an NPC, or on a household Sim where
    // EA's method works for the player's Sims only. undo takes every change back.
    //   potionreset_force:     an NPC drinks an elixir from its inventory and is reset in the drink. BROKEN = the elixir is nowhere.
    //   elixirwhy_force:       EA's Drink or Throw test for the Young Again elixir with a toad. BROKEN = EA's general text.
    //   spikecredit_force:     an NPC drinks a spiked witch elixir made by another NPC. BROKEN = the maker gets no event.
    //   alchsharexp_force:     a household Sim gets a test alchemist job; one sale of 10 Simoleons as EA's daily alarm does it. BROKEN = 20 earned.
    //   cloneopposite_force:   a copied trait list whose first trait's opposites clash with the second, up to 40 times. BROKEN = a trait is gone.
    //   masteralchbook_force:  a household Sim knows all recipes but one and learns it as from a book. BROKEN = the challenge is not announced.
    //   alchspawnerfail_force: an alchemy station without a lot makes a spawner. BROKEN = the spawner stays outside the world.
    //   alchcandlekeep_force:  a Sim uses a lit station, another one's research is cleaned up unstarted. BROKEN = the candles are out.
    public static partial class Handlers
    {
        static readonly string[] kFsaSwitch = { "potionreset", "elixirwhy", "spikecredit", "alchsharexp", "cloneopposite", "masteralchbook", "alchspawnerfail", "alchcandlekeep" };
        const int kFsaFirst = 58000;  // would / fixed / errors, three slots a switch
        const BindingFlags kFsaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool FsaTestFn(Sim a, AlchemyPotion target, bool autonomous, ref GreyedOutTooltipCallback tip);
        delegate void FsaShareFn(float share);
        delegate ObjectSpawner FsaSpawnFn(string name, ProductVersion version, string script);

        static void RegisterForceSnAlchemy()
        {
            Dispatcher.Register("potionreset_force", delegate (Args a) { return ForceFsa(a, 0); });
            Dispatcher.Register("elixirwhy_force", delegate (Args a) { return ForceFsa(a, 1); });
            Dispatcher.Register("spikecredit_force", delegate (Args a) { return ForceFsa(a, 2); });
            Dispatcher.Register("alchsharexp_force", delegate (Args a) { return ForceFsa(a, 3); });
            Dispatcher.Register("cloneopposite_force", delegate (Args a) { return ForceFsa(a, 4); });
            Dispatcher.Register("masteralchbook_force", delegate (Args a) { return ForceFsa(a, 5); });
            Dispatcher.Register("alchspawnerfail_force", delegate (Args a) { return ForceFsa(a, 6); });
            Dispatcher.Register("alchcandlekeep_force", delegate (Args a) { return ForceFsa(a, 7); });
        }

        static Sim sFsaA, sFsaB;
        static AlchemyPotion sFsaPotion;
        static AlchemyStation sFsaStation;
        static ObjectSpawner sFsaSpawner;
        static string sFsaDrink;
        static bool sFsaSkill, sFsaToad, sFsaWitch, sFsaJobSet, sFsaReset, sFsaTip;
        static int sFsaCount, sFsaHad;
        static Occupation sFsaJob;
        static SkillBasedCareer sFsaTestJob;
        static TraitManager sFsaTraits;
        static TraitNames[] sFsaPair;
        static AlchemyRecipe sFsaLast;
        static EventListener sFsaListener;
        static int[] sFsaBase;

        static FieldInfo FsaField(Type t, string name)
        {
            for (; t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, kFsaAll | BindingFlags.DeclaredOnly); if (f != null) return f; }
            throw new McpException("force step: field " + name + " not found");
        }

        static Sim FsaPick(bool household, Sim not, SkillNames without)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.IsSelectable == household && s.Service == null
                    && s.SimDescription.AssignedRole == null && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.OccultManager != null
                    && s.OccultManager.CurrentOccultTypes == OccultTypes.None && !s.IsOutfitPending() && !s.BuffManager.HasTransformBuff() && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.SimInRabbitHolePosture
                    && s.Posture != null && s.Posture.AllowsNormalSocials() && !s.IsSleeping && (without == SkillNames.None || !s.SkillManager.HasElement(without))) return s;
            return null;
        }

        static AlchemyPotion FsaMake(string key, bool mixed, Sim maker)
        {
            AlchemyRecipe r = AlchemyRecipe.GetAlchemyRecipe(key);
            AlchemyPotion p = r != null ? AlchemyPotion.CreatePotion(r, mixed, maker != null ? maker.SimDescription.SimDescriptionId : 0uL, true) : null;
            if (p == null) throw new McpException("force step: could not create the elixir " + key + " (Supernatural not installed?)");
            return p;
        }

        // Two traits A, B that can stand together, where every opposite of A is refused as long as B is there.
        static bool FsaTrapTraits(TraitManager m, SimDescription d)
        {
            foreach (Trait a in new List<Trait>(TraitManager.GetDictionaryTraits))
            {
                if (!a.IsVisible || a.IsReward || !GameUtils.IsInstalled(a.ProductVersion) || !a.TraitValidForSimOccultType(d)) continue;
                List<Trait> others = new List<Trait>();
                foreach (Trait t in m.GetDictionaryConflictingTraits(a.Guid)) if (t.Guid != a.Guid) others.Add(t);
                if (others.Count != 1) continue;
                foreach (Trait b in m.GetDictionaryConflictingTraits(others[0].Guid))
                {
                    if (b.Guid == a.Guid || !b.IsVisible || b.IsReward || !GameUtils.IsInstalled(b.ProductVersion)) continue;
                    m.RemoveAllElements();
                    if (m.AddElement(a.Guid) && m.AddElement(b.Guid) && m.Count == 2) { sFsaPair = new TraitNames[] { a.Guid, b.Guid }; return true; }
                }
            }
            return false;
        }

        static object ForceFsa(Args a, int part)
        {
            RequireLive();
            string sw = kFsaSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFsaBase != null; FsaUndo(); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFsaFirst + 3 * kFsaSwitch.Length) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FsaUndo();
                bool household = part == 3 || part == 5;
                sFsaA = FsaPick(household, null, household ? SkillNames.Spellcraft : SkillNames.None);
                if (part == 2 || part == 7) sFsaB = FsaPick(false, sFsaA, SkillNames.None);
                if (sFsaA == null || ((part == 2 || part == 7) && sFsaB == null)) { sFsaA = null; throw new McpException(sw + "_force: not enough free adults on a lot"); }
                sFsaBase = (int[])c.Clone();
                try { FsaSetup(part); }
                catch (Exception) { FsaUndo(); throw; }
                r["sim"] = sFsaA.FullName; r["sim2"] = sFsaB != null ? sFsaB.FullName : null;
                return r;
            }
            if (sFsaA == null || sFsaBase == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger") { sFsaBase = (int[])c.Clone(); FsaTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            bool broken, ok;
            string detail;
            switch (part)
            {
                case 0:
                    broken = sFsaReset && !sFsaPotion.HasBeenDestroyed && !sFsaPotion.InInventory; ok = sFsaReset && sFsaPotion.InInventory;
                    detail = "reset in the drink " + sFsaReset + ", elixir in the inventory " + (!sFsaPotion.HasBeenDestroyed && sFsaPotion.InInventory); break;
                case 1: broken = !sFsaTip; ok = sFsaTip; detail = "the greyed-out text is the test function's " + sFsaTip; break;
                case 2: broken = sFsaCount == 0; ok = sFsaCount == 1; detail = "the drink " + sFsaDrink + ", turned-through-alchemy events of the maker " + sFsaCount; broken = broken && sFsaDrink == "worked"; break;
                case 3: sFsaHad = (int)FsaField(typeof(SkillBasedCareer), "mMoneyEarned").GetValue(sFsaTestJob); broken = sFsaHad == 20; ok = sFsaHad == 10; detail = "sale of 10, career earnings " + sFsaHad; break;
                case 4: broken = sFsaTraits.Count < 2; ok = sFsaTraits.Count == 2; detail = "traits before 2, after " + sFsaTraits.Count; break;
                case 5:
                    List<bool> shown = FsaField(typeof(Skill), "mLifetimeOppsShown").GetValue(sFsaA.SkillManager.GetElement(SkillNames.Spellcraft)) as List<bool>;
                    ok = shown != null && shown.Count > 1 && shown[1]; broken = !ok; detail = "Master Alchemist announced " + ok; break;
                case 6: ok = sFsaSpawner == null; broken = !ok && sFsaSpawner.Position == Vector3.OutOfWorld; detail = "unplaced spawner kept " + !ok; break;
                default: ok = (bool)FsaField(typeof(AlchemyStation), "mCandlesAreLit").GetValue(sFsaStation); broken = !ok; detail = "candles still lit " + ok; break;
            }
            int ws = kFsaFirst + part * 3;
            int would = c[ws] - sFsaBase[ws], fixd = c[ws + 1] - sFsaBase[ws + 1], err = c[ws + 2] - sFsaBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsaSetup(int part)
        {
            switch (part)
            {
                case 0:
                    sFsaPotion = FsaMake("VampiricSunscreenPotion", false, sFsaA);
                    foreach (AlchemyRecipe x in AlchemyRecipe.AlchemyRecipes)  // any elixir this Sim may drink
                        if (x.Category == AlchemyRecipe.AlchemyRecipeCategory.PotionDrink && x.CanSimConsumeAlchemyRecipe(sFsaA)) { sFsaPotion.Destroy(); sFsaPotion = FsaMake(x.Key, false, sFsaA); break; }
                    if (sFsaPotion.TheAlchemyRecipe.Category != AlchemyRecipe.AlchemyRecipeCategory.PotionDrink) throw new McpException("potionreset_force: no elixir this Sim can drink");
                    // TryToAdd destroys an elixir given to an NPC and still says true
                    if (!sFsaA.Inventory.TryToAddTemporary(sFsaPotion) || sFsaPotion.HasBeenDestroyed || !sFsaPotion.InInventory) throw new McpException("potionreset_force: the elixir did not stay in the inventory");
                    sFsaA.InteractionQueue.CancelAllInteractions();
                    break;
                case 1:
                    sFsaPotion = FsaMake("BottledWaterOfYouthPotion", false, sFsaA);
                    sFsaToad = sFsaA.BuffManager.AddElement(BuffNames.ToadSim, Origin.None);
                    if (!sFsaA.BuffManager.HasTransformBuff()) throw new McpException("elixirwhy_force: the toad moodlet was refused");
                    break;
                case 2:
                    sFsaPotion = FsaMake("AddWitchOccultPotion", true, sFsaB);
                    sFsaListener = EventTracker.AddListener(EventTypeId.kTurnedThroughAlchemy, delegate (Event e) { sFsaCount++; return ListenerAction.Keep; }, sFsaB);
                    break;
                case 3:
                    foreach (OccupationNames n in SkillBasedCareer.kSkillBasedCareers)
                    {
                        SkillBasedCareer st = CareerManager.GetStaticOccupation(n) as SkillBasedCareer;
                        if (st != null && st.GetCareerCorrispondingSkill() == SkillNames.Spellcraft) { sFsaTestJob = st.Clone() as SkillBasedCareer; break; }
                    }
                    if (sFsaTestJob == null) throw new McpException("alchsharexp_force: no alchemist occupation in this install");
                    sFsaTestJob.OwnerDescription = sFsaA.SimDescription;
                    FsaField(typeof(SkillBasedCareer), "mMoneyEarned").SetValue(sFsaTestJob, 0);
                    sFsaA.SkillManager.AddElement(SkillNames.Spellcraft); sFsaSkill = true;
                    FieldInfo job = FsaField(typeof(CareerManager), "mJob");
                    sFsaJob = job.GetValue(sFsaA.CareerManager) as Occupation;
                    job.SetValue(sFsaA.CareerManager, sFsaTestJob); sFsaJobSet = true;
                    sFsaPotion = FsaMake("AddWitchOccultPotion", false, sFsaA);
                    break;
                case 4:
                    foreach (Household h in Household.sHouseholdList)
                        foreach (SimDescription d in h.SimDescriptions)
                            if (d != null && d.IsHuman && d.YoungAdult && d.CreatedSim == null && d.TraitManager != null) { sFsaTraits = new TraitManager(d.TraitManager); if (FsaTrapTraits(sFsaTraits, d)) return; }
                    throw new McpException("cloneopposite_force: no Sim away from the world, or no such pair of traits");
                case 5:
                    SpellcraftSkill s = sFsaA.SkillManager.AddElement(SkillNames.Spellcraft) as SpellcraftSkill; sFsaSkill = true;
                    if (s == null) throw new McpException("masteralchbook_force: could not add the skill for the test");
                    foreach (AlchemyRecipe x in AlchemyRecipe.AlchemyRecipes)
                    {
                        if (s.KnownAlchemyRecipes.Contains(x)) continue;
                        if (s.KnownAlchemyRecipes.Count >= AlchemyRecipe.NumLearnableRecipes - 1) { sFsaLast = x; break; }
                        s.KnownAlchemyRecipes.Add(x);
                    }
                    if (sFsaLast == null) throw new McpException("masteralchbook_force: no recipe left to learn");
                    break;
                default:
                    sFsaStation = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("AlchemyStation", ProductVersion.EP7) as AlchemyStation;
                    if (sFsaStation == null) throw new McpException(kFsaSwitch[part] + "_force: could not create an alchemy station");
                    if (part == 7) { sFsaStation.StartLitCandlesVFX(); sFsaStation.AddToUseList(sFsaB); }
                    break;
            }
        }

        static void FsaTrigger(int part)
        {
            switch (part)
            {
                case 0:
                    Type t = typeof(AlchemyPotion).GetNestedType("DrinkPotion", kFsaAll);
                    InteractionDefinition def = (InteractionDefinition)t.GetField("Singleton", kFsaAll).GetValue(null);
                    if (!sFsaA.InteractionQueue.AddNext(def.CreateInstance(sFsaPotion, sFsaA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("potionreset_force: the drink was not queued");
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(FsaResetInDrink));
                    break;
                case 1:
                    Type d = typeof(AlchemyPotion).GetNestedType(sFsaPotion.TheAlchemyRecipe.Category == AlchemyRecipe.AlchemyRecipeCategory.PotionDrink ? "DrinkPotion" : "ThrowAlchemyPotion", kFsaAll).GetNestedType("Definition", kFsaAll);
                    MethodInfo m = d.GetMethod("Test", kFsaAll, null, new Type[] { typeof(Sim), typeof(AlchemyPotion), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
                    FsaTestFn f = (FsaTestFn)Delegate.CreateDelegate(typeof(FsaTestFn), Activator.CreateInstance(d, true), m);  // bind-ok: EA's concrete Test override (hooked: Invoke throws TargetException)
                    GreyedOutTooltipCallback tip = null, why = null;
                    f(sFsaA, sFsaPotion, false, ref tip);
                    AlchemyConsumptionTestFunctions.CanUseAgeDownPotion(sFsaA, sFsaA, sFsaPotion.TheAlchemyRecipe, ref why);
                    sFsaTip = tip != null && why != null && tip() == why();
                    break;
                case 2:
                    sFsaWitch = true;
                    // EA locks saving under the interaction that drinks and throws without one: any will do
                    InteractionInstance drink = Sims3.Gameplay.Core.VisitCommunityLot.Singleton.CreateInstance(sFsaA.LotCurrent, sFsaA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    sFsaDrink = "not over yet";
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate  // the change of occult can yield
                    {
                        try { sFsaDrink = sFsaPotion.DoDrinkBehavior(sFsaA, sFsaA, drink) ? "worked" : "had no effect"; }
                        catch (ResetException) { throw; }
                        catch (Exception e) { sFsaDrink = "failed with " + e.GetType().Name; }
                    }));
                    break;
                case 3:
                    ((FsaShareFn)Delegate.CreateDelegate(typeof(FsaShareFn), typeof(PotionShopConsignmentRegister).GetMethod("RewardAlchemistForConsignmentSell", kFsaAll)))(10f);  // static
                    sFsaPotion.SoldFor(10);
                    break;
                case 4:
                    Sims3.Gameplay.Function opp = (Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sFsaTraits, typeof(TraitManager).GetMethod("MakeOpposite", kFsaAll));  // bind-ok: EA's concrete internal method
                    for (int i = 0; i < 40; i++)  // EA's pick can be the trait itself, which hides the fault for one run
                    {
                        sFsaTraits.RemoveAllElements();
                        foreach (TraitNames n in sFsaPair) sFsaTraits.AddElement(n);
                        opp();
                        if (sFsaTraits.Count < 2) break;
                    }
                    break;
                case 5: (sFsaA.SkillManager.GetElement(SkillNames.Spellcraft) as SpellcraftSkill).LearnARecipe(sFsaLast); break;
                case 6:
                    MethodInfo mk = typeof(AlchemyStation).GetMethod("CreateAndPlaceSpawner", kFsaAll);
                    FsaSpawnFn g = (FsaSpawnFn)Delegate.CreateDelegate(typeof(FsaSpawnFn), sFsaStation, mk);  // bind-ok: EA's concrete private method
                    sFsaSpawner = g("AlchemyInsectSpawner", ProductVersion.EP7, "Sims3.Gameplay.Objects.Spawners.InsectSpawnerAlchemy");
                    break;
                default:
                    Type rs = typeof(AlchemyStation).GetNestedType("ResearchAlchemy", kFsaAll);
                    InteractionDefinition rd = (InteractionDefinition)rs.GetField("Singleton", kFsaAll).GetValue(null);
                    rd.CreateInstance(sFsaStation, sFsaA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Cleanup();
                    break;
            }
        }

        // Resets the Sim once EA has taken the elixir out of the inventory (at most about 60 real seconds).
        static void FsaResetInDrink()
        {
            for (int i = 0; i < 1800; i++)
            {
                Simulator.Sleep(0u);
                if (sFsaPotion == null || sFsaPotion.HasBeenDestroyed || sFsaA == null) return;
                if (sFsaPotion.InInventory) continue;
                Simulator.Sleep(0u);
                sFsaReset = true;
                sFsaA.SetObjectToReset();
                return;
            }
        }

        static void FsaUndo()
        {
            if (sFsaListener != null) EventTracker.RemoveListener(sFsaListener);
            if (sFsaA != null && !sFsaA.HasBeenDestroyed)
            {
                if (sFsaJobSet) FsaField(typeof(CareerManager), "mJob").SetValue(sFsaA.CareerManager, sFsaJob);
                if (sFsaSkill) sFsaA.SkillManager.RemoveElement(SkillNames.Spellcraft);
                if (sFsaToad) sFsaA.BuffManager.RemoveElement(BuffNames.ToadSim);
                if (sFsaWitch && sFsaA.OccultManager.HasOccultType(OccultTypes.Witch)) sFsaA.OccultManager.RemoveOccultType(OccultTypes.Witch);
            }
            if (sFsaStation != null && !sFsaStation.HasBeenDestroyed) { if (sFsaB != null) sFsaStation.RemoveFromUseList(sFsaB); sFsaStation.Destroy(); }
            if (sFsaSpawner != null && !sFsaSpawner.HasBeenDestroyed) sFsaSpawner.Destroy();
            if (sFsaPotion != null && !sFsaPotion.HasBeenDestroyed) sFsaPotion.Destroy();
            sFsaA = null; sFsaB = null; sFsaPotion = null; sFsaStation = null; sFsaSpawner = null; sFsaJob = null; sFsaTestJob = null; sFsaTraits = null; sFsaLast = null; sFsaListener = null; sFsaBase = null;
            sFsaSkill = false; sFsaToad = false; sFsaWitch = false; sFsaJobSet = false; sFsaReset = false; sFsaTip = false; sFsaCount = 0; sFsaHad = 0;
        }
    }
}
