using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/12328, one command per switch of SkillStart.cs: ops setup|trigger|stop|read|undo. Two NPCs do the same order of
    // EA's: the first lacks the skill, the second has it (control). "played" cases put the order in the queue. The others make the order with
    // EA's CreateInstance and call its own BeginCommodityUpdates / EndCommodityUpdates without playing it: they prove the gain, not the order's way there.
    // read prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger.
    public static partial class Handlers
    {
        sealed class FsksCase
        {
            public string Switch; public int Would; public bool Played; public bool AddsLater;  // AddsLater: EA adds the skill right after the updates began
            public string[] Orders; public SkillNames[] Skills;                                  // the first one whose object can be had is used
        }

        const string kFsksObj = "Sims3.Gameplay.Objects.";
        const BindingFlags kFsksAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FsksCase[] kFsksCases =
        {
            new FsksCase { Switch = "skillsport", Would = 117131, Orders = new string[] { "Sims3.Gameplay.Abstracts.Door+BreakDownDoor" }, Skills = new SkillNames[] { SkillNames.Athletic } },
            new FsksCase { Switch = "skillcontest", Would = 117134, Orders = new string[] { kFsksObj + "RabbitHoles.Arboretum+EnterGardeningCompetition", kFsksObj + "RabbitHoles.VaultOfAntiquity+EnterTriviaCompetition" },
                Skills = new SkillNames[] { SkillNames.Gardening, SkillNames.Logic } },
            new FsksCase { Switch = "skillcampus", Would = 117137, Played = true, Orders = new string[] { kFsksObj + "Academic.Whiteboard+SolveEquation" }, Skills = new SkillNames[] { SkillNames.Logic } },
            new FsksCase { Switch = "skillfood", Would = 117140, Orders = new string[] { kFsksObj + "Appliances.FutureBar+OrderDrinks", "Sims3.Store.Objects.IceCreamMaker+MakeIceCream" },
                Skills = new SkillNames[] { SkillNames.Future, SkillNames.Cooking } },
            new FsksCase { Switch = "skillopen", Would = 117143, Played = true, Orders = new string[] { kFsksObj + "Electronics.Aromainator+Meditate" }, Skills = new SkillNames[] { SkillNames.MartialArts } },
            new FsksCase { Switch = "skillrepair", Would = 117146, AddsLater = true, Orders = new string[] { "Sims3.Store.Objects.SleepPodFuture+Repair" }, Skills = new SkillNames[] { SkillNames.Handiness } },
        };

        static int sFsksCase = -1;                              // the case that is set up
        static int sFsksRow;
        static int[] sFsksBase;
        static readonly Sim[] sFsksSims = new Sim[2];           // without the skill, with the skill
        static readonly GameObject[] sFsksAt = new GameObject[2];
        static readonly InteractionInstance[] sFsksOrders = new InteractionInstance[2];
        static readonly float[] sFsksRate = new float[2];       // gain per minute right after the updates began, only when not played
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
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsEP11Bot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null
                    && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Household != null && s.Parent == null && !s.SkillManager.HasElement(skill) && SkillManager.SimCanLearnSkill(skill, s.SimDescription))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("setup: no idle adult NPC without the skill " + skill + " on a lot");
        }

        // One from the catalogue; near = placed there, null = left out of the world (enough when the order is not played).
        static GameObject FsksMake(Type type, Sim near)
        {
            string hint = type.Name.ToLowerInvariant();
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!type.IsInstanceOfType(o)) { o.Destroy(); continue; }
                sFsksMade.Add(o);
                if (near == null) return o;
                World.FindGoodLocationParams at = new World.FindGoodLocationParams(near.Position);
                if (!GlobalFunctions.PlaceAtGoodLocation(o, at, false)) throw new McpException("setup: no room for " + type.Name + " near the test Sim");
                return o;
            }
            return null;
        }

        static GameObject FsksFind(Type type, Sim near)
        {
            if (near == null)
                foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                    if (o != null && !o.HasBeenDestroyed && type.IsInstanceOfType(o)) return o;
            return FsksMake(type, near);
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

        static float FsksPoints(Sim s, SkillNames skill) { Skill k = s.SkillManager.GetElement(skill); return k == null ? -1f : k.SkillPoints + 100000f * k.SkillLevel; }
        static float FsksGain(Sim s, SkillNames skill) { Skill k = s.SkillManager.GetElement(skill); return k == null ? 0f : k.SkillGainRate; }
        static string FsksText(float v) { return v < 0f ? "no skill" : v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }
        static bool FsksRuns(int k) { return sFsksOrders[k] != null && sFsksSims[k].CurrentInteraction == sFsksOrders[k]; }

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
                    sFsksAt[0] = FsksFind(obj, t.Played ? sFsksSims[0] : null);
                    if (sFsksAt[0] == null) continue;
                    sFsksAt[1] = t.Played ? FsksFind(obj, sFsksSims[1]) : sFsksAt[0];
                    if (sFsksSims[1].SkillManager.AddElement(t.Skills[k]) == null) throw new McpException("setup: the control Sim did not get the skill");
                    r["order"] = t.Orders[k];
                    return r;
                }
                throw new McpException("setup: no object for " + t.Switch + " in the world or the catalogue (pack or store item missing)");
            }
            if (sFsksCase != part || sFsksAt[1] == null) throw new McpException(t.Switch + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117148) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            SkillNames skill = t.Skills[sFsksRow];
            Type order = FsksType(t.Orders[sFsksRow]);
            if (op == "trigger")
            {
                if (order == null) throw new McpException("setup: order class " + t.Orders[sFsksRow] + " not found");
                InteractionInstance[] made = { FsksOrder(order, skill, sFsksAt[0], sFsksSims[0]), FsksOrder(order, skill, sFsksAt[1], sFsksSims[1]) };
                if (FsksPoints(sFsksSims[0], skill) >= 0f) throw new McpException("setup: the first Sim has the skill already");
                sFsksBase = (int[])c.Clone();
                for (int k = 0; k < 2; k++)
                {
                    sFsksOrders[k] = made[k];
                    if (t.Played)
                    {
                        if (!sFsksSims[k].InteractionQueue.Add(made[k])) throw new McpException("setup: the order " + order.Name + " was not taken into the queue");
                        continue;
                    }
                    made[k].BeginCommodityUpdates();
                    if (t.AddsLater) sFsksSims[k].SkillManager.AddElement(skill);  // EA's next step (RepairableComponent.StartRepair)
                    sFsksRate[k] = FsksGain(sFsksSims[k], skill);
                }
                return r;
            }
            if (sFsksBase == null) throw new McpException(t.Switch + "_force: run op trigger first");
            if (op == "stop")
            {
                for (int k = 0; k < 2; k++)
                    if (!t.Played) { if (sFsksOrders[k] != null) sFsksOrders[k].EndCommodityUpdates(true); }
                    else if (FsksRuns(k)) sFsksSims[k].InteractionQueue.CancelAllInteractions();
                return r;
            }
            if (op != "read") throw new McpException(t.Switch + "_force: op setup|trigger|stop|read|undo");
            if (t.Played && (FsksRuns(0) || FsksRuns(1))) throw new McpException("the test Sims still do the order (no verdict yet)");
            int ws = t.Would;
            int would = c[ws] - sFsksBase[ws], fixd = c[ws + 1] - sFsksBase[ws + 1], err = c[ws + 2] - sFsksBase[ws + 2];
            float p1 = FsksPoints(sFsksSims[0], skill), p2 = FsksPoints(sFsksSims[1], skill);
            bool still = FsksGain(sFsksSims[0], skill) == 0f && FsksGain(sFsksSims[1], skill) == 0f;
            bool same = t.Played || Math.Abs(sFsksRate[0] - sFsksRate[1]) < 0.001f;  // both at EA's rate
            bool? on = ModOn(t.Switch);
            string verdict = err > 0 || !still || p2 <= 0f ? "NOBUG" : would > 0 && fixd == 0 && p1 <= 0f ? "BROKEN" : fixd > 0 && would == 0 && p1 > 0f && same ? "FIXED" : "NOBUG";
            r["line"] = t.Switch + " force (switch " + (on == true ? "on" : "off") + "): " + order.Name + (t.Played ? " played" : " updates only") + ", points in " + skill + ": Sim without the skill no skill > " + FsksText(p1)
                + ", Sim with the skill 0.00 > " + FsksText(p2) + "; gain stopped=" + still + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsksUndo()
        {
            bool played = sFsksCase >= 0 && kFsksCases[sFsksCase].Played;
            for (int k = 0; k < 2; k++)
            {
                Sim s = sFsksSims[k];
                if (s != null && !s.HasBeenDestroyed)
                {
                    if (sFsksOrders[k] != null)
                    {
                        if (played) s.InteractionQueue.CancelAllInteractions();
                        else sFsksOrders[k].EndCommodityUpdates(false);  // nothing left to end after op stop
                    }
                    // the picked Sims lacked the skill before the test
                    SkillNames skill = kFsksCases[sFsksCase].Skills[sFsksRow];
                    if (s.SkillManager.HasElement(skill)) s.SkillManager.RemoveElement(skill);
                }
                sFsksSims[k] = null; sFsksOrders[k] = null; sFsksAt[k] = null; sFsksRate[k] = 0f;
            }
            foreach (GameObject o in sFsksMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFsksMade.Clear();
            sFsksBase = null; sFsksCase = -1; sFsksRow = 0;
        }
    }
}
