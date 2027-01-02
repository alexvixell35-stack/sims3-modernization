using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // smallkeeps_force (docs/2328, ts3fixes SmallKeeps.cs). For a scratch save. {"case": "all"|"notice"|"plant", "op": ...}
    //   notice: a teen a day and a half before the birthday. The night, EA's day pass and NRaas Overwatch's check every four hours are real.
    //   plant: one Sim fertilizes a tomato with unicorn fertilizer; the chance for a Life Fruit plant is set to 1 for that. "load" is the check EA makes at the end of a load.
    public static partial class Handlers
    {
        static void RegisterForceSmallKeeps() { Dispatcher.Register("smallkeeps_force", SmallKeepsForce); }

        const BindingFlags kSkf = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static SimDescription sSkfTeen;
        static Plant sSkfOld, sSkfNew;
        static Vector3 sSkfAt;
        static InteractionInstance sSkfAct;
        static bool sSkfArmed;
        static float sSkfChance;

        static object SmallKeepsForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            bool? bad = null;
            switch (a.Str("case") + " " + a.Str("op"))
            {
                case "all setup":
                {
                    Household h = Household.ActiveHousehold;
                    sSkfTeen = Genetics.MakeSim(CASAgeGenderFlags.Teen, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    if (sSkfTeen == null) throw new McpException("no test Sim");
                    sSkfTeen.FirstName = "Birthday";
                    sSkfTeen.LastName = "Test";
                    h.Add(sSkfTeen);
                    if (sSkfTeen.Instantiate(h.LotHome) == null) throw new McpException("the test Sim got no body");
                    r["line"] = "a teen lives in the household, aging is " + (AgingManager.Singleton.Enabled ? "on" : "off");
                    break;
                }
                case "all ready": r["ready"] = sSkfTeen.CreatedSim != null && sSkfTeen.CreatedSim.SkillManager != null && sSkfTeen.AgingState != null; break;
                case "notice start":
                {
                    AgingManager m = AgingManager.Singleton;
                    if (!m.Enabled) throw new McpException("aging is off in this save");
                    AgingState s = sSkfTeen.AgingState;
                    typeof(AgingState).GetProperty("AgingYearsPassedSinceLastTransition", kSkf).SetValue(s, m.GetCurrentAgingStageLength(sSkfTeen) - m.SimDaysToAgingYears(2.5f), null);
                    SkfSet(s, "AgeTransitionEarlyMessagesGiven", CASAgeGenderFlags.None);
                    SkfSet(s, "AgeTransitionMessagesGiven", CASAgeGenderFlags.None);
                    SkfSet(s, "GraduationEarlyMessageGiven", false);
                    sSkfArmed = false;
                    r["line"] = "after midnight a day and a half are left";
                    break;
                }
                case "notice ready":
                {
                    AgingState s = sSkfTeen.AgingState;
                    if ((AlarmHandle)SkfGet(s, "AgeTransitionEarlyMessageAlarm") != AlarmHandle.kInvalidHandle && (AlarmHandle)SkfGet(s, "GraduationEarlyMessageAlarm") != AlarmHandle.kInvalidHandle) sSkfArmed = true;
                    float hour = SimClock.HoursPassedOfDay;
                    r["line"] = "hour " + hour + ", both notices waiting so far " + sSkfArmed;
                    r["ready"] = sSkfArmed && hour > 7.3f && hour < 12f;
                    break;
                }
                case "notice read":
                {
                    AgingState s = sSkfTeen.AgingState;
                    bool birthday = (CASAgeGenderFlags)SkfGet(s, "AgeTransitionEarlyMessagesGiven") != CASAgeGenderFlags.None, graduation = (bool)SkfGet(s, "GraduationEarlyMessageGiven");
                    bad = !birthday && !graduation;
                    r["line"] = "in the morning: birthday notice shown " + birthday + ", graduation notice shown " + graduation;
                    if (birthday != graduation) throw new McpException((string)r["line"]);
                    break;
                }
                case "plant start": r["line"] = SkfFeed(); break;
                case "plant ready":
                {
                    Sim s = sSkfTeen.CreatedSim;
                    r["ready"] = s.CurrentInteraction != sSkfAct && !s.InteractionQueue.HasInteraction(sSkfAct);
                    break;
                }
                case "plant made":
                    SkfChance(sSkfChance);
                    sSkfNew = null;
                    foreach (Plant p in sSkfTeen.CreatedSim.Household.LotHome.GetObjects<Plant>()) if (p != sSkfOld && !p.HasBeenDestroyed && (p.Position - sSkfAt).LengthSqr() < 0.25f) sSkfNew = p;
                    if (sSkfNew == null) throw new McpException("no Life Fruit plant was made, the old one is gone " + sSkfOld.HasBeenDestroyed);
                    r["line"] = "the plant is now " + sSkfNew.PlantDef.PlantName + ", its seed exists " + SkfSeed();
                    break;
                case "plant load":   // the plant is gone only a moment after the check
                    r["line"] = "seed before the check " + SkfSeed();
                    GameObject.ValidateDataDrivenObjects();
                    break;
                case "plant read":
                    bad = sSkfNew.HasBeenDestroyed;
                    r["line"] = "after the check at the end of a load the plant is there " + !bad.Value + (bad.Value ? "" : ", its seed " + SkfSeed());
                    if (!bad.Value) { sSkfNew.Destroy(); sSkfNew = null; }
                    break;
                default: throw new McpException("smallkeeps_force: unknown case or op");
            }
            if (bad.HasValue) r["verdict"] = bad.Value ? "verdict: BROKEN" : "verdict: FIXED";
            return r;
        }

        static object SkfGet(AgingState s, string field) { return typeof(AgingState).GetField(field, kSkf).GetValue(s); }
        static void SkfSet(AgingState s, string field, object v) { typeof(AgingState).GetField(field, kSkf).SetValue(s, v); }
        static bool SkfSeed() { return sSkfNew.Seed != null && !sSkfNew.Seed.HasBeenDestroyed; }

        static float SkfChance(float v)
        {
            FieldInfo f = typeof(OccultUnicorn).GetField("kChanceForLifeFruit", kSkf);
            float was = (float)f.GetValue(null);
            f.SetValue(null, v);
            return was;
        }

        static string SkfFeed()
        {
            Sim s = sSkfTeen.CreatedSim;
            Skill g = s.SkillManager.AddElement(SkillNames.Gardening);
            for (int i = 0; i < 20 && g.SkillLevel < 5; i++) g.ForceGainPointsForLevelUp();
            Vector3 dir;
            if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(s.Household.LotHome.GetRandomPosition(false, true)), out sSkfAt, out dir)) throw new McpException("no place for a plant");
            Soil soil = Soil.Create(false);
            soil.SetPosition(sSkfAt);
            soil.AddToWorld();
            soil.SetOwnerLot(s.Household.LotHome);
            soil.SetPlanted();
            sSkfOld = Plant.CreatePlantFromSeed(Ingredient.Create(IngredientData.NameToDataMap["Tomato"]), soil, s);
            if (sSkfOld == null) throw new McpException("no tomato plant");
            sSkfOld.UpdateHealth();
            sSkfAt = sSkfOld.Position;
            HorseFertilizer food = Ingredient.Create(IngredientData.NameToDataMap["unicornFertilizer"]) as HorseFertilizer;   // as BoxStall does
            if (food == null) throw new McpException("no unicorn fertilizer");
            food.Quality = Sims3.Gameplay.Objects.Quality.Perfect;
            if (!s.Inventory.TryToAdd(food)) throw new McpException("the fertilizer does not go into the pocket");
            sSkfChance = SkfChance(1f);
            InteractionDefinition feed = (InteractionDefinition)typeof(Plant).GetNestedType("DoFertilize", kSkf).GetField("SingletonFertilizeAll", kSkf).GetValue(null);
            s.InteractionQueue.CancelAllInteractions();
            sSkfAct = feed.CreateInstance(sSkfOld, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!s.InteractionQueue.Add(sSkfAct)) throw new McpException("the fertilizing was not taken: alive " + sSkfOld.Alive + ", lot is home " + sSkfOld.LotCurrent.CanSimTreatAsHome(s) + ", gardening " + g.SkillLevel + ", effect " + FertilizerComponent.GetFertilizerEffectiveness(food));
            return "a Sim fertilizes a tomato with unicorn fertilizer";
        }
    }
}
