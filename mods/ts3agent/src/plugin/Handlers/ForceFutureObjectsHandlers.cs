using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Plumbing;

namespace Ts3Agent
{
    // Forced repros for docs/8405 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sims are NPCs, the machines are made for the test. Only almanacqueststeps asks about the active Sim, whose list of
    // opportunities is put back in the same call.
    public static partial class Handlers
    {
        static void RegisterForceFutureObjects()
        {
            Dispatcher.Register("hologroupgenre_force", delegate (Args a) { return FfoRun(a, 0); });
            Dispatcher.Register("hologroupprice_force", delegate (Args a) { return FfoRun(a, 1); });
            Dispatcher.Register("synthprogramdone_force", delegate (Args a) { return FfoRun(a, 2); });
            Dispatcher.Register("synthautonew_force", delegate (Args a) { return FfoRun(a, 3); });
            Dispatcher.Register("futureupgradecarry_force", delegate (Args a) { return FfoRun(a, 4); });
            Dispatcher.Register("sonicjetreset_force", delegate (Args a) { return FfoRun(a, 5); });
            Dispatcher.Register("cleanupbase_force", delegate (Args a) { return FfoRun(a, 6); });
            Dispatcher.Register("almanacqueststeps_force", delegate (Args a) { return FfoRun(a, 7); });
        }

        static readonly string[] kFfoSwitch = { "hologroupgenre", "hologroupprice", "synthprogramdone", "synthautonew", "futureupgradecarry", "sonicjetreset", "cleanupbase", "almanacqueststeps" };
        static readonly int[] kFfoWould = { 71130, 71133, 71136, 71139, 71142, 71145, 71148, 71151 };
        const BindingFlags kFfoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFfoBase;
        static bool sFfoSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FfoPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FfoObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFfoMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFfoMade = new List<GameObject>();
        delegate void FfoVoidFn();
        static object FfoGet(object o, Type t, string f) { return t.GetField(f, kFfoAll).GetValue(o); }
        static void FfoSet(object o, Type t, string f, object v) { t.GetField(f, kFfoAll).SetValue(o, v); }
        static Delegate FfoFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFfoAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FfoMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFfoAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFfoSims = new Sim[2];
        static FutureTheatre sFfoTheatre;
        static FutureFoodSynthesizer sFfoSynth;
        static SonicShower sFfoShower;
        static bool sFfoBug;
        static string sFfoWhat;
        delegate bool FfoBoolFn();
        delegate string FfoNameFn(Sim a, ShowVenue v, InteractionObjectPair p);

        static object FfoRun(Args a, int part)
        {
            RequireLive();
            string sw = kFfoSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FfoUndo(); sFfoSet = true; FfoSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFfoSet; FfoUndo(); return r; }
            if (!sFfoSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 71153) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFfoBase = (int[])c.Clone(); FfoTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFfoBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFfoWould[part];
            int would = c[ws] - sFfoBase[ws], fixd = c[ws + 1] - sFfoBase[ws + 1], err = c[ws + 2] - sFfoBase[ws + 2];
            bool bug;
            string detail = FfoRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FfoSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFfoSwitch[part];
            switch (sw)
            {
                case "hologroupgenre":
                {
                    sFfoSims[0] = FfoPick();
                    sFfoTheatre = GlobalFunctions.CreateObjectOutOfWorld("TheaterEP11", ProductVersion.EP11) as FutureTheatre;
                    if (sFfoTheatre == null) foreach (FutureTheatre t in Sims3.Gameplay.Queries.GetObjects<FutureTheatre>()) { sFfoTheatre = t; break; }
                    if (sFfoTheatre == null) throw new McpException("no holo theatre (Into the Future is not installed)");
                    break;
                }
                case "hologroupprice":
                {
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h.IsActive || h.IsSpecialHousehold || h.Sims.Count < 2) continue;
                        List<Sim> two = new List<Sim>();
                        foreach (Sim s in h.Sims) if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.InWorld && s.Service == null && !s.HasTrait(TraitNames.ComplimentaryEntertainment) && s.GetSituationOfType<GroupingSituation>() == null) two.Add(s);
                        if (two.Count >= 2) { sFfoSims[0] = two[0]; sFfoSims[1] = two[1]; break; }
                    }
                    if (sFfoSims[1] == null) throw new McpException("hologroupprice_force: no other household with two adults in town");
                    sFfoSims[1].TraitManager.AddHiddenElement(TraitNames.ComplimentaryEntertainment);  // the second one gets in free
                    List<Sim> with = new List<Sim>(); with.Add(sFfoSims[1]);
                    GroupingSituation.StartGroupingSitatuationWithFollowers(sFfoSims[0], with);
                    break;
                }
                case "synthprogramdone":
                {
                    sFfoSims[0] = FfoPick();

                    sFfoSynth = FfoObj<FutureFoodSynthesizer>("foodSynthesizer");

                    Vector3 at = sFfoSims[0].Position, to = Vector3.UnitZ;
                    if (!GlobalFunctions.FindGoodLocationNearby(sFfoSynth, ref at, ref to)) throw new McpException("no room for a food synthesizer next to the NPC");
                    sFfoSynth.SetPosition(at); sFfoSynth.SetForward(to); sFfoSynth.AddToWorld();
                    break;
                }
                case "synthautonew":
                {
                    sFfoSims[0] = FfoPick();

                    sFfoSynth = FfoObj<FutureFoodSynthesizer>("foodSynthesizer");
                    break;
                }
                case "futureupgradecarry":
                {
                    sFfoSynth = FfoObj<FutureFoodSynthesizer>("foodSynthesizer");
                    break;
                }
                case "sonicjetreset":
                {
                    sFfoSims[0] = FfoPick();
                    sFfoShower = FfoObj<SonicShower>("sonicShower");
                    sFfoShower.SetPosition(sFfoSims[0].Position); sFfoShower.AddToWorld();
                    break;
                }
                case "cleanupbase":
                {
                    sFfoSims[0] = FfoPick();
                    sFfoShower = FfoObj<SonicShower>("sonicShower");
                    break;
                }
            }
        }

        static void FfoTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFfoSwitch[part];
            switch (sw)
            {
                case "hologroupgenre":
                {
                    Sim s = sFfoSims[0];
                    Type group = typeof(FutureTheatre).GetNestedType("AttendHoloAdventureWithGroup", kFfoAll), def = group.GetNestedType("AttendAdventureWithDefinition", kFfoAll);
                    Type genre = def.GetField("AdventureGenre", kFfoAll).FieldType;
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(def, new object[] { "test", "test", Enum.ToObject(genre, 1), false });
                    InteractionInstance i = d.CreateInstance(sFfoTheatre, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    FfoBoolFn show = (FfoBoolFn)FfoFn(typeof(FfoBoolFn), i, typeof(FutureTheatre.AttendHoloAdventure), "InRabbitHole");
                    s.BuffManager.RemoveElement(BuffNames.SawGreatHoloAdventure); s.BuffManager.RemoveElement(BuffNames.SawTerribleHoloAdventure);
                    sFfoWhat = "the show has not ended";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        s.AddExitReason(ExitReason.Finished);  // a show that has run to its end
                        bool ok = show();
                        s.ClearExitReasons();
                        bool mood = s.BuffManager.HasElement(BuffNames.SawGreatHoloAdventure) || s.BuffManager.HasElement(BuffNames.SawTerribleHoloAdventure);
                        sFfoBug = ok && !mood;
                        sFfoWhat = "after a holo-adventure with a group: seen to the end " + ok + ", genre " + FfoGet(i, typeof(FutureTheatre.AttendHoloAdventure), "mAdventureGenre") + ", moodlet " + mood;
                    }));
                    break;
                }
                case "hologroupprice":
                {
                    if (sFfoSims[0].GetSituationOfType<GroupingSituation>() == null) throw new McpException("hologroupprice_force: the group did not form");
                    Type group = typeof(FutureTheatre).GetNestedType("AttendHoloAdventureWithGroup", kFfoAll);
                    string text = (string)((FfoNameFn)FfoFn(typeof(FfoNameFn), null, group, "GetInteractionNameShared"))(sFfoSims[0], null, null);
                    int one = FutureTheatre.CalculateAdventurePrice(sFfoSims[0]);
                    sFfoBug = text.IndexOf((2 * one).ToString()) >= 0;
                    sFfoWhat = "one Sim pays " + one + ", the other gets in free; the menu says '" + text.Replace("\"", "") + "'";
                    break;
                }
                case "synthprogramdone":
                {
                    Sim s = sFfoSims[0];
                    FutureFoodSynthesizer m = sFfoSynth;
                    FutureSkill f = s.SkillManager.AddElement(SkillNames.Future) as FutureSkill;
                    int was = f.FoodSynthesized;
                    string key = m.mUnlockableRecipes[0].mRecipeName;
                    Type def = typeof(FutureFoodSynthesizer.ProgramRecipe).GetNestedType("Definition", kFfoAll);
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(def, new object[] { m.mUnlockableRecipes[0] });
                    InteractionInstance i = d.CreateInstance(m, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    s.InteractionQueue.Add(i);
                    sFfoWhat = "the work has not begun";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 900 && !(s.CurrentInteraction == i && i.StandardEntryCalled); n++) Simulator.Sleep(10u);
                        if (!i.StandardEntryCalled) { sFfoWhat = "the NPC did not reach the machine"; return; }
                        s.AddExitReason(ExitReason.UserCanceled);  // the player cancels at once
                        for (int n = 0; n < 900 && s.CurrentInteraction == i; n++) Simulator.Sleep(10u);
                        bool knows = m.IsRecipeProgrammed(key);
                        int more = f.FoodSynthesized - was;
                        f.FoodSynthesized = was;
                        sFfoBug = knows || more != 0;
                        sFfoWhat = "after a cancelled Program Recipe: the machine knows it " + knows + ", counted for the challenge " + more;
                    }));
                    break;
                }
                case "synthautonew":
                {
                    Sim s = sFfoSims[0];
                    FutureFoodSynthesizer m = sFfoSynth;
                    Skill f = s.SkillManager.AddElement(SkillNames.Future);
                    while (f.SkillLevel < f.MaxSkillLevel) f.ForceSkillLevelUp(f.SkillLevel + 1);
                    for (int n = 1; n < m.mUnlockableRecipes.Length; n++) m.RecipeUnlocked(m.mUnlockableRecipes[n].mRecipeName);  // the machine knows all but the first
                    int old = 0;
                    for (int n = 0; n < 20; n++)
                    {
                        InteractionInstance i = FutureFoodSynthesizer.ProgramRecipe.Singleton.CreateInstance(m, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                        i.ConfigureInteraction();
                        FutureFoodSynthesizer.UnlockableRecipe got = (FutureFoodSynthesizer.UnlockableRecipe)i.InteractionDefinition.GetType().GetProperty("RecipeChosen", kFfoAll).GetValue(i.InteractionDefinition, null);
                        if (m.IsRecipeProgrammed(got.mRecipeName)) old++;
                    }
                    sFfoBug = old > 0;
                    sFfoWhat = "of 20 choices of his own the Sim took a recipe the machine knows already " + old + " times";
                    break;
                }
                case "futureupgradecarry":
                {
                    FutureFoodSynthesizer m = sFfoSynth;
                    m.RecipeUnlocked(m.mUnlockableRecipes[0].mRecipeName);
                    m.ImproveMealQualityIndex = 2;
                    FutureFoodSynthesizer copy = m.Clone() as FutureFoodSynthesizer;  // writes the machine out and reads it into another one, as packing does
                    if (copy == null) throw new McpException("futureupgradecarry_force: the machine could not be written out and read back");
                    sFfoMade.Add(copy);
                    bool knows = copy.IsRecipeProgrammed(m.mUnlockableRecipes[0].mRecipeName);
                    sFfoBug = !knows || copy.ImproveMealQualityIndex != 2;
                    sFfoWhat = "after packing: the recipe is still known " + knows + ", meal quality step " + copy.ImproveMealQualityIndex + " of 2";
                    break;
                }
                case "sonicjetreset":
                {
                    SonicShower b = sFfoShower;
                    b.PlayFullShowerFX(null, null);
                    b.SetObjectToReset();
                    sFfoWhat = "the reset has not come";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        Simulator.Sleep(60u);
                        bool front = FfoGet(b, typeof(SonicShower), "mShowerJetFx") != null, side = FfoGet(b, typeof(SonicShower), "mShowerSideJetFx") != null;
                        sFfoBug = side;
                        sFfoWhat = "after a reset of the shower: front jet on " + front + ", side jets on " + side;
                        b.StopFullShowerFX(null, null);
                    }));
                    break;
                }
                case "cleanupbase":
                {
                    InteractionInstance i = FfoMake(typeof(SonicShower).GetNestedType("UpgradePowerCleanse", kFfoAll), sFfoShower, sFfoSims[0]);
                    i.StandardEntry(true);  // the work has begun
                    i.Cleanup();  // and is broken off by an error or a reset
                    sFfoBug = sFfoShower.IsActorUsingMe(sFfoSims[0]);
                    sFfoWhat = "after a broken off upgrade the shower is still in use " + sFfoBug;
                    break;
                }
                case "almanacqueststeps":
                {
                    Sim s = Sim.ActiveActor;
                    if (s == null || s.OpportunityManager == null) throw new McpException("no active Sim");
                    System.Collections.IDictionary now = (System.Collections.IDictionary)typeof(OpportunityManager).BaseType.GetField("mValues", kFfoAll).GetValue(s.OpportunityManager);
                    Opportunity step = OpportunityManager.GetStaticOpportunity(OpportunityNames.EP11_Trigger_DystopiaFuture3);
                    if (step == null) throw new McpException("almanacqueststeps_force: the quest is not there (Into the Future is not installed)");
                    object key = (ulong)OpportunityCategory.Special, was = now.Contains(key) ? now[key] : null;
                    bool busy;
                    try
                    {
                        now[key] = step;  // he is on the third step of the quest, for the length of this question
                        busy = CauseEffectService.GetInstance().GetTimeAlmanacCauseEffectData().IsDystopiaWorldOppInProgress(s.ObjectId);
                    }
                    finally { if (was != null) now[key] = was; else now.Remove(key); }
                    sFfoBug = !busy;
                    sFfoWhat = "on the third step of the dystopia quest the almanac says it is in progress " + busy;
                    break;
                }
            }
        }

        static string FfoRead(int part, out bool bug)
        {
            bug = sFfoBug;
            return sFfoWhat;
        }

        static void FfoUndo()
        {
            if (sFfoSims[1] != null && !sFfoSims[1].HasBeenDestroyed)
            {
                sFfoSims[1].TraitManager.RemoveElement(TraitNames.ComplimentaryEntertainment);
                GroupingSituation g = sFfoSims[1].GetSituationOfType<GroupingSituation>();
                if (g != null) g.Exit();
            }
            if (sFfoSims[0] != null && !sFfoSims[0].HasBeenDestroyed) sFfoSims[0].InteractionQueue.CancelAllInteractions();
            if (sFfoTheatre != null && !sFfoTheatre.InWorld) sFfoTheatre.Destroy();
            foreach (GameObject o in sFfoMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFfoMade.Clear();
            sFfoSims[0] = null; sFfoSims[1] = null;
            sFfoTheatre = null; sFfoSynth = null; sFfoShower = null; sFfoWhat = null; sFfoBug = false;
            sFfoSet = false; sFfoBase = null;
        }
    }
}
