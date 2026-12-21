using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // dogdigweight_force (repro dogdigweight-force, docs/2066): EA's DogHuntingSkill.GetHuntable builds every rock / gem / metal entry
    // with (MaxWeight, MaxWeight), so the weight never follows the dog's skill level.
    //   {op: "setup"}   a dog in the world (the active household's first; pet_adopt makes one); gives it DogHuntingSkill level 5 with EA's
    //                   SkillManager.AddElement + ForceSkillLevelUp when it has less (undone by "undo"). Remembers the counters.
    //   {op: "trigger"} calls EA's skill.GetHuntable() (the call the dig interactions make) until one call reached the rock / gem / metal
    //                   entries (EA's ShouldGiveSucceedObject is a skill-scaled roll), at most 40 calls; every returned object is destroyed.
    //   {op: "read"}    line "dogdigweight force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas since setup.
    //                   BROKEN = entries with min != max weight were built flat (would up, fixed 0); FIXED = interpolated (fixed up, would 0).
    //   {op: "undo"}    puts the dog's skill back when setup raised it.
    public static partial class Handlers
    {
        static void RegisterForceDogDigWeight() { Dispatcher.Register("dogdigweight_force", ForceDogDigWeight); }

        static Sim sDdwDog;
        static bool sDdwAdded;
        static int sDdwOldLevel, sDdwCalls;
        static int[] sDdwBase;
        const int kDdwPicks = 24160, kDdwWould = 24161, kDdwFixed = 24162, kDdwEntries = 24163, kDdwErr = 24164;

        static int[] DdwCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDdwErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceDogDigWeight(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                DdwUndo();
                Sim dog = null;
                if (Household.ActiveHousehold != null)
                    foreach (Sim s in Household.ActiveHousehold.AllActors)
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsADogSpecies && s.SimDescription.Child == false) { dog = s; break; }
                if (dog == null) throw new McpException("dogdigweight_force: no adult dog of the active household in the world (run pet_adopt {active: true, species: dog} first)");
                DogHuntingSkill k = dog.SkillManager.GetSkill<DogHuntingSkill>(SkillNames.DogHunting);
                if (k == null) { k = dog.SkillManager.AddElement(SkillNames.DogHunting) as DogHuntingSkill; sDdwAdded = true; sDdwOldLevel = 0; }
                else sDdwOldLevel = k.SkillLevel;
                if (k == null) throw new McpException("dogdigweight_force: " + dog.FullName + " cannot learn DogHunting");
                if (k.SkillLevel < 5) k.ForceSkillLevelUp(5);
                sDdwDog = dog;
                sDdwCalls = 0;
                sDdwBase = (int[])DdwCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["dog"] = dog.FullName; r["level"] = k.SkillLevel; r["skill_added"] = sDdwAdded;
                return r;
            }
            if (op == "undo") { bool had = sDdwDog != null; DdwUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sDdwDog == null || sDdwBase == null) throw new McpException("dogdigweight_force: run op setup first");
            DogHuntingSkill sk = sDdwDog.SkillManager.GetSkill<DogHuntingSkill>(SkillNames.DogHunting);
            if (sk == null) throw new McpException("dogdigweight_force: the dog lost its DogHunting skill");
            if (op == "trigger")
            {
                int[] c0 = DdwCounters();
                int start = c0[kDdwWould] + c0[kDdwFixed] + c0[kDdwErr];
                for (sDdwCalls = 0; sDdwCalls < 40; )
                {
                    sDdwCalls++;
                    IGameObject o = sk.GetHuntable();
                    if (o != null && !o.HasBeenDestroyed) o.Destroy();
                    int[] c1 = DdwCounters();
                    if (c1[kDdwWould] + c1[kDdwFixed] + c1[kDdwErr] != start) break;
                }
                Dictionary<string, object> t = Util.Obj();
                t["calls"] = sDdwCalls;
                return t;
            }
            if (op != "read") throw new McpException("dogdigweight_force: op setup|trigger|read|undo");
            int[] c = DdwCounters();
            int picks = c[kDdwPicks] - sDdwBase[kDdwPicks], would = c[kDdwWould] - sDdwBase[kDdwWould], fixd = c[kDdwFixed] - sDdwBase[kDdwFixed],
                ent = c[kDdwEntries] - sDdwBase[kDdwEntries], err = c[kDdwErr] - sDdwBase[kDdwErr];
            bool? on = ModOn("dogdigweight");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 && ent > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "dogdigweight force (switch " + (on == true ? "on" : "off") + "): " + sDdwDog.FullName + " DogHunting " + sk.SkillLevel + ", GetHuntable calls "
                + sDdwCalls + ", picks " + picks + "; flat rock/gem/metal weights (EA) " + would + ", interpolated " + fixd + " (" + ent + " entries changed), errors " + err
                + "; verdict: " + verdict;
            res["picks_24160"] = picks; res["would_24161"] = would; res["fixed_24162"] = fixd; res["entries_24163"] = ent; res["errors_24164"] = err;
            return res;
        }

        static void DdwUndo()
        {
            if (sDdwDog != null && !sDdwDog.HasBeenDestroyed && sDdwDog.SkillManager != null)
            {
                if (sDdwAdded) sDdwDog.SkillManager.RemoveElement(SkillNames.DogHunting);
                else
                {
                    DogHuntingSkill k = sDdwDog.SkillManager.GetSkill<DogHuntingSkill>(SkillNames.DogHunting);
                    if (k != null && k.SkillLevel > sDdwOldLevel) { k.ResetStats(); if (sDdwOldLevel > 0) k.ForceSkillLevelUp(sDdwOldLevel); }
                }
            }
            sDdwDog = null; sDdwAdded = false; sDdwBase = null;
        }
    }
}
