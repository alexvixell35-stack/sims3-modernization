using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/12328, one command per switch of SkillStart.cs: ops setup|trigger|read|undo. Two NPCs get the same order of
    // EA's: the first lacks the skill, the second has it (control). SIMULATED: nobody plays the order. EA's CreateInstance makes it, EA's
    // BeginCommodityUpdates starts the gain, EA's Skill.UpdateSkill gets kFsksMinutes minutes by hand, EA's EndCommodityUpdates ends it, all in
    // one call. The game's own update is of no use here: for a Sim nobody watches it comes hours late and pays them all at once, or not at all.
    // read prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger.
    public static partial class Handlers
    {
        sealed class FsksCase
        {
            public string Switch; public int Would; public bool AddsLater;  // AddsLater: EA adds the skill right after the updates began
            public string[] Orders; public SkillNames[] Skills;                                  // the first one whose object can be had is used
        }

        const string kFsksObj = "Sims3.Gameplay.Objects.";
        const float kFsksMinutes = 30f;                         // our number: only the length of the test
        static readonly FsksCase[] kFsksCases =
        {
            new FsksCase { Switch = "skillsport", Would = 117131, Orders = new string[] { "Sims3.Gameplay.Abstracts.Door+BreakDownDoor" }, Skills = new SkillNames[] { SkillNames.Athletic } },
            new FsksCase { Switch = "skillcontest", Would = 117134, Orders = new string[] { kFsksObj + "RabbitHoles.Arboretum+EnterGardeningCompetition", kFsksObj + "RabbitHoles.VaultOfAntiquity+EnterTriviaCompetition" },
                Skills = new SkillNames[] { SkillNames.Gardening, SkillNames.Logic } },
            new FsksCase { Switch = "skillcampus", Would = 117137, AddsLater = true, Orders = new string[] { kFsksObj + "Academic.Whiteboard+SolveEquation" }, Skills = new SkillNames[] { SkillNames.Logic } },
            new FsksCase { Switch = "skillfood", Would = 117140, Orders = new string[] { kFsksObj + "Appliances.FutureBar+OrderDrinks", "Sims3.Store.Objects.IceCreamMaker+MakeIceCream" },
                Skills = new SkillNames[] { SkillNames.Future, SkillNames.Cooking } },
            new FsksCase { Switch = "skillopen", Would = 117143, Orders = new string[] { kFsksObj + "Electronics.Aromainator+Meditate" }, Skills = new SkillNames[] { SkillNames.MartialArts } },
            new FsksCase { Switch = "skillrepair", Would = 117146, AddsLater = true, Orders = new string[] { "Sims3.Store.Objects.SleepPodFuture+Repair" }, Skills = new SkillNames[] { SkillNames.Handiness } },
        };

        static int sFsksCase = -1;                              // the case that is set up
        static int sFsksRow;
        static int[] sFsksBase;
        static readonly Sim[] sFsksSims = new Sim[2];           // without the skill, with the skill
        static GameObject sFsksAt;
        static readonly InteractionInstance[] sFsksOrders = new InteractionInstance[2];
        static readonly float[] sFsksRate = new float[2];       // gain per minute right after the updates began
        static readonly List<GameObject> sFsksMade = new List<GameObject>();

        static void RegisterForceSkillStart()
        {
            Dispatcher.Register("skillsport_force", delegate (Args a) { return FsksRun(a, 0); });
            Dispatcher.Register("skillcontest_force", delegate (Args a) { return FsksRun(a, 1); });
            Dispatcher.Register("skillcampus_force", delegate (Args a) { return FsksRun(a, 2); });
            Dispatcher.Register("skillfood_force", delegate (Args a) { return FsksRun(a, 3); });
            Dispatcher.Register("skillopen_force", delegate (Args a) { return FsksRun(a, 4); });
            Dispatcher.Register("skillrepair_force", delegate (Args a) { return FsksRun(a, 5); });
        }

        static Type FsksType(string name)
        {
            foreach (Assembly m in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = m.GetType(name, false);
                if (t != null) return t;
            }
            return null;
        }

        // An idle adult human NPC on a lot who lacks the skill and may learn it; his actions are cancelled.
        static Sim FsksPick(SkillNames skill, Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsEP11Bot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && !(s.SimDescription.Occupation is Sims3.Gameplay.Careers.XpBasedCareer) && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null
                    && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Household != null && s.Parent == null && !s.SkillManager.HasElement(skill) && SkillManager.SimCanLearnSkill(skill, s.SimDescription))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("setup: no idle adult NPC without the skill " + skill + " on a lot");
        }

        // Any object of the class: one in the world, else one from the catalogue or by its key in the pack, left out of the world.
        static GameObject FsksFind(Type type)
        {
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                if (o != null && !o.HasBeenDestroyed && type.IsInstanceOfType(o)) return o;
            // Here the object is only the name the order's tuning is looked up by: a bare one without a place, a script or an id in the game. The sleep
            // pod is Store content: EA's class and the tuning of its orders come with the game, the object itself does not.
            if (typeof(RabbitHole).IsAssignableFrom(type) || type.FullName == "Sims3.Store.Objects.SleepPodFuture")
            {
                GameObject bare = (GameObject)Activator.CreateInstance(type);
                GC.SuppressFinalize(bare);  // nothing to take down
                if (!(bare is RabbitHole))
                {
                    // EA's repair order asks this part of the pod how long the repair takes, for the bar in the queue
                    BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                    RepairableComponent part = new RepairableComponent();
                    typeof(RepairableComponent).GetField("mRepairTime", all).SetValue(part, kFsksMinutes);
                    typeof(GameObject).GetField("mObjComponents", all).SetValue(bare, new List<ObjectComponent> { part });
                }
                return bare;
            }
            if (type.FullName == kFsksObj + "Electronics.Aromainator") return FsksTake(type, new ResourceKey(0x98D13CuL, 0x319E4F1Du, 0x58000000u));  // Pets
            string hint = type.Name.ToLowerInvariant();
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject o = FsksTake(type, p.ProductResourceKey);
                if (o != null) return o;
            }
            return null;
        }

        static GameObject FsksTake(Type type, ResourceKey key)
        {
            GameObject o = null;
            try { o = GlobalFunctions.CreateObjectOutOfWorld(key) as GameObject; } catch (Exception) { }
            if (o == null) return null;
            if (!type.IsInstanceOfType(o)) { o.Destroy(); return null; }
            sFsksMade.Add(o);
            return o;
        }

        // EA's own order for this Sim, with the first of its definitions whose loaded tuning gives the skill.
        static InteractionInstance FsksOrder(Type order, SkillNames skill, GameObject at, Sim actor)
        {
            foreach (FieldInfo f in order.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (!typeof(InteractionDefinition).IsAssignableFrom(f.FieldType)) continue;
                InteractionDefinition d = f.GetValue(null) as InteractionDefinition;
                if (d == null) continue;
                InteractionInstance i = d.CreateInstance(at, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (i == null || !order.IsInstanceOfType(i) || i.InteractionObjectPair.Tuning == null || i.InteractionObjectPair.Tuning.mTradeoff == null) continue;
                foreach (CommodityChange c in i.InteractionObjectPair.Tuning.mTradeoff.mOutputs)
                {
                    SkillNames gives;
                    if (c.mActualValue > 0f && SkillManager.SkillCommodityMap.TryGetValue(c.Commodity, out gives) && gives == skill) return i;
                }
            }
            throw new McpException("setup: no definition of " + order.Name + " has loaded tuning that gives " + skill);
        }

        static float FsksPoints(Sim s, SkillNames skill) { Skill k = s.SkillManager.GetElement(skill); return k == null ? -1f : k.SkillPoints; }
        static float FsksGain(Sim s, SkillNames skill) { Skill k = s.SkillManager.GetElement(skill); return k == null ? 0f : k.SkillGainRate; }
        static string FsksText(float v) { return v < 0f ? "no skill" : v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }

        static object FsksRun(Args a, int part)
        {
            RequireLive();
            FsksCase t = kFsksCases[part];
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFsksCase >= 0; FsksUndo(); return r; }
            if (op == "setup")
            {
                FsksUndo();
                sFsksCase = part;
                for (int k = 0; k < t.Orders.Length; k++)
                {
                    Type obj = FsksType(t.Orders[k].Substring(0, t.Orders[k].IndexOf('+')));
                    if (obj == null) continue;
                    sFsksRow = k;
                    sFsksSims[0] = FsksPick(t.Skills[k], null);
                    sFsksSims[1] = FsksPick(t.Skills[k], sFsksSims[0]);
                    sFsksAt = FsksFind(obj);
                    if (sFsksAt == null) continue;
                    if (sFsksSims[1].SkillManager.AddElement(t.Skills[k]) == null) throw new McpException("setup: the control Sim did not get the skill");
                    r["order"] = t.Orders[k];
                    return r;
                }
                throw new McpException("setup: no object for " + t.Switch + " in the world or the catalogue (pack or store item missing)");
            }
            if (sFsksCase != part || sFsksAt == null) throw new McpException(t.Switch + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117148) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            SkillNames skill = t.Skills[sFsksRow];
            Type order = FsksType(t.Orders[sFsksRow]);
            if (op == "trigger")
            {
                if (order == null) throw new McpException("setup: order class " + t.Orders[sFsksRow] + " not found");
                InteractionInstance[] made = { FsksOrder(order, skill, sFsksAt, sFsksSims[0]), FsksOrder(order, skill, sFsksAt, sFsksSims[1]) };
                if (FsksPoints(sFsksSims[0], skill) >= 0f) throw new McpException("setup: the first Sim has the skill already");
                sFsksBase = (int[])c.Clone();
                for (int k = 0; k < 2; k++)
                {
                    sFsksOrders[k] = made[k];
                    made[k].BeginCommodityUpdates();
                    if (t.AddsLater) sFsksSims[k].SkillManager.AddElement(skill);  // EA's next step (RepairableComponent.StartRepair, Whiteboard.GrantSkill)
                    sFsksRate[k] = FsksGain(sFsksSims[k], skill);
                    Skill own = sFsksSims[k].SkillManager.GetElement(skill);
                    if (own != null) own.UpdateSkill(kFsksMinutes, sFsksSims[k].SkillManager.OverallModifier);
                    made[k].EndCommodityUpdates(true);
                }
                return r;
            }
            if (sFsksBase == null) throw new McpException(t.Switch + "_force: run op trigger first");
            if (op != "read") throw new McpException(t.Switch + "_force: op setup|trigger|read|undo");
            int ws = t.Would;
            int would = c[ws] - sFsksBase[ws], fixd = c[ws + 1] - sFsksBase[ws + 1], err = c[ws + 2] - sFsksBase[ws + 2];
            float p1 = FsksPoints(sFsksSims[0], skill), p2 = FsksPoints(sFsksSims[1], skill);
            bool still = FsksGain(sFsksSims[0], skill) == 0f && FsksGain(sFsksSims[1], skill) == 0f;
            bool same = Math.Abs(sFsksRate[0] - sFsksRate[1]) < 0.001f;  // both at EA's rate
            bool? on = ModOn(t.Switch);
            string verdict = err > 0 || !still || p2 <= 0f ? "NOBUG" : would > 0 && fixd == 0 && p1 <= 0f ? "BROKEN" : fixd > 0 && would == 0 && p1 > 0f && same ? "FIXED" : "NOBUG";
            r["line"] = t.Switch + " force (switch " + (on == true ? "on" : "off") + "): " + order.Name + ", SIMULATED (EA's updates called for " + FsksText(kFsksMinutes) + " minutes, not played), points in " + skill + ": Sim without the skill no skill > " + FsksText(p1)
                + ", Sim with the skill 0.00 > " + FsksText(p2) + "; gain per minute " + FsksText(sFsksRate[0]) + " and " + FsksText(sFsksRate[1]) + "; gain stopped=" + still + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsksUndo()
        {
            for (int k = 0; k < 2; k++)
            {
                Sim s = sFsksSims[k];
                if (s != null && !s.HasBeenDestroyed)
                {
                    if (sFsksOrders[k] != null) sFsksOrders[k].EndCommodityUpdates(false);  // nothing left to end unless trigger broke off
                    // the picked Sims lacked the skill before the test
                    SkillNames skill = kFsksCases[sFsksCase].Skills[sFsksRow];
                    if (s.SkillManager.HasElement(skill)) s.SkillManager.RemoveElement(skill);
                }
                sFsksSims[k] = null; sFsksOrders[k] = null; sFsksRate[k] = 0f;
            }
            foreach (GameObject o in sFsksMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFsksMade.Clear(); sFsksAt = null;
            sFsksBase = null; sFsksCase = -1; sFsksRow = 0;
        }
    }
}
