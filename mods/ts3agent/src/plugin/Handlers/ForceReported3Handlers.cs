using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12213 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // digslope places a dig site on a slope of a lot and moves an NPC next to it; treeorphan uses a stand-in for the tree's loop.
    public static partial class Handlers
    {
        static void RegisterForceReported3()
        {
            Dispatcher.Register("digslope_force", delegate (Args a) { return Frp3Run(a, 0); });
            Dispatcher.Register("tubbrokenfx_force", delegate (Args a) { return Frp3Run(a, 1); });
            Dispatcher.Register("consignlistnull_force", delegate (Args a) { return Frp3Run(a, 2); });
            Dispatcher.Register("treeorphan_force", delegate (Args a) { return Frp3Run(a, 3); });
            Dispatcher.Register("oppskillmax_force", delegate (Args a) { return Frp3Run(a, 4); });
        }

        static readonly string[] kFrp3Switch = { "digslope", "tubbrokenfx", "consignlistnull", "treeorphan", "oppskillmax" };
        static readonly int[] kFrp3Would = { 112600, 112603, 112606, 112609, 112612 };
        const BindingFlags kFrp3All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFrp3Base;
        static bool sFrp3Set;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim Frp3Pick(params Sim[] not)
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
        static T Frp3Obj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFrp3Made.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFrp3Made = new List<GameObject>();
        delegate void Frp3VoidFn();
        static object Frp3Get(object o, Type t, string f) { return t.GetField(f, kFrp3All).GetValue(o); }
        static void Frp3Set(object o, Type t, string f, object v) { t.GetField(f, kFrp3All).SetValue(o, v); }
        static Delegate Frp3Fn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFrp3All)); }  // bind-ok: EA's concrete methods
        static InteractionInstance Frp3Make(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFrp3All | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        const OpportunityNames kFrp3Opp = OpportunityNames.EP1_CareerAthletic_LearnMartialArts2;
        static readonly List<TreeOfProsperity> sFrp3Trees = new List<TreeOfProsperity>();
        static Sim sFrp3Sim;
        static DigSite sFrp3Site;
        static ShoppingRegister[] sFrp3Shops;
        static object[] sFrp3Lists;
        static TreeOfProsperity sFrp3Tree;
        static OneShotFunction sFrp3Loop;
        static string sFrp3How;
        static Skill sFrp3Skill;
        static bool sFrp3NewSkill;
        static int sFrp3Level;
        static Opportunity.OpportunitySharedData sFrp3Data;  // EA's entry of the opportunity; it asks for China, so the test lifts that until undo
        static WorldName sFrp3World;
        static ArrayList sFrp3Needs;
        static OpportunityNames sFrp3Last;
        static EventListener sFrp3Step;
        static bool sFrp3Bug;
        static string sFrp3What;

        // An object of this class with the look of a package, out of the world.
        static T Frp3New<T>(string cls) where T : GameObject
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("Package", cls, null) as GameObject;
            if (g != null) sFrp3Made.Add(g);
            if (!(g is T)) throw new McpException("no object of class " + cls);
            return (T)g;
        }

        // One that stands in town, else a new one.
        static T Frp3Any<T>() where T : GameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed) return t;
            return Frp3New<T>(typeof(T).FullName);
        }

        static void Frp3Fix(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name);
                if (m == null) continue;
                ((Frp3VoidFn)Delegate.CreateDelegate(typeof(Frp3VoidFn), m))();  // bind-ok: our own static method
                return;
            }
            throw new McpException("Fixes." + name + " not found (older ts3fixes package)");
        }

        static FieldInfo Frp3ShopField(int i)
        {
            FieldInfo f = (i == 0 ? typeof(ConsignmentRegister) : typeof(PotionShopConsignmentRegister)).GetField("sConsignedObjects", kFrp3All);
            if (f == null) throw new McpException("sConsignedObjects not found");
            return f;
        }

        static string Frp3Shelf(int i)
        {
            try { sFrp3Shops[i].ItemDictionary(Sim.ActiveActor); return "none"; }
            catch (NullReferenceException e) { return e.GetType().Name; }
        }

        static FieldInfo Frp3TreeField()
        {
            FieldInfo f = typeof(TreeOfProsperity).GetField("mTreeFunction", kFrp3All);
            if (f == null) throw new McpException("TreeOfProsperity.mTreeFunction not found");
            return f;
        }

        // Stand-in for TreeOfProsperity.SimulateTree: the same wait and the same two catches, without the effects.
        static void Frp3TreeLoop()
        {
            TreeOfProsperity tree = sFrp3Tree;
            try { while (true) Simulator.Sleep((uint)SimClock.ConvertToTicks(0.25f, TimeUnit.Minutes)); }
            catch (ResetException) { sFrp3How = "ended by a ResetException"; tree.SetObjectToReset(); }
            catch (Exception e) { sFrp3How = "ended by " + e.GetType().Name; tree.SetObjectToReset(); }
        }

        // EA's search for a standing spot (DigSite.ExcavateBase.DoRoute), with or without AllowOnSlopes.
        static bool Frp3Stand(IGameObject jig, Vector3 site, FindGoodLocationBooleans more, out Vector3 pos)
        {
            pos = site;
            for (int i = 0; i < 3; i++)
            {
                Vector3 fwd = new Vector3(0f, 0f, 1f);
                pos = site;
                if (GlobalFunctions.FindGoodLocationNearby(jig, ref pos, ref fwd, DigSite.kRouteDistance + 0.5f * i, GlobalFunctions.FindGoodLocationStrategies.SamePosition,
                    FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.TemporaryPlacement | more)) return true;
            }
            return false;
        }

        // Height difference on a ring of 0.85 m, where the Sim would stand.
        static float Frp3Rise(Vector3 p)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (int k = 0; k < 8; k++)
            {
                float h = World.GetTerrainHeight(p.x + 0.85f * (float)Math.Cos(k * Math.PI / 4), p.z + 0.85f * (float)Math.Sin(k * Math.PI / 4));
                lo = Math.Min(lo, h);
                hi = Math.Max(hi, h);
            }
            return hi - lo;
        }

        // Puts a new dig site on a lot where EA's search finds nothing and the same search with AllowOnSlopes does. The limits 0.1 m,
        // 2 m and 2000 places are of this test only. Places where the flag helps but which do not fit the test are counted too.
        static void Frp3FindSlope(Dictionary<string, object> r, out Vector3 flat)
        {
            List<KeyValuePair<float, Vector3>> steep = new List<KeyValuePair<float, Vector3>>();
            Dictionary<Lot, Vector3> level = new Dictionary<Lot, Vector3>();  // the flattest spot of the lot that EA's search accepts
            Dictionary<Lot, float> best = new Dictionary<Lot, float>();
            SocialJig jig = GlobalFunctions.CreateObjectOutOfWorld("SocialJigOnePerson") as SocialJig;
            if (jig == null) throw new McpException("no SocialJigOnePerson");
            sFrp3Made.Add(jig);
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || lot.IsHouseboatLot()) continue;
                Corners c = lot.Corners;
                Vector2 o = c.GetVector2Corner(Corner.Origin), x = c.GetVector2Corner(Corner.XAxis) - o, z = c.GetVector2Corner(Corner.YAxis) - o;
                int nx = (int)(x.Length() / 2f), nz = (int)(z.Length() / 2f);
                for (int i = 1; i < nx; i++)
                    for (int j = 1; j < nz; j++)
                    {
                        Vector2 q = o + x * ((float)i / nx) + z * ((float)j / nz);
                        Vector3 p = new Vector3(q.x, World.GetTerrainHeight(q.x, q.y), q.y), at;
                        float rise = Frp3Rise(p);
                        if (rise > 0.1f) steep.Add(new KeyValuePair<float, Vector3>(rise, p));
                        else if ((!best.ContainsKey(lot) || rise < best[lot]) && Frp3Stand(jig, p, FindGoodLocationBooleans.None, out at)) { level[lot] = at; best[lot] = rise; }
                    }
            }
            r["slope_places"] = steep.Count;
            r["lots_with_flat_spot"] = level.Count;
            if (level.Count == 0) throw new McpException("control failed: EA's search finds no spot on flat ground either");
            if (steep.Count == 0) throw new McpException("no slope on any lot of this town (use another save)");
            steep.Sort(delegate (KeyValuePair<float, Vector3> a, KeyValuePair<float, Vector3> b) { return b.Key.CompareTo(a.Key); });
            int step = Math.Max(1, steep.Count / 2000), plain = 0, none = 0, helps = 0, noflat = 0;
            for (int i = 0; i < steep.Count; i += step)
            {
                Vector3 p = steep[i].Value, at;
                if (Frp3Stand(jig, p, FindGoodLocationBooleans.None, out at)) { plain++; continue; }
                if (!Frp3Stand(jig, p, FindGoodLocationBooleans.AllowOnSlopes, out at)) { none++; continue; }
                helps++;
                DigSite d = DigSite.CreateDigSite(DigSiteType.Regular, "Ts3AgentTest", 50);
                if (d == null) throw new McpException("no dig site (World Adventures is not installed)");
                d.SetPosition(p);
                d.AddToWorld();
                if (d.LotCurrent != null && !d.LotCurrent.IsWorldLot && level.TryGetValue(d.LotCurrent, out flat)
                    && !Frp3Stand(jig, d.Position, FindGoodLocationBooleans.None, out at) && Frp3Stand(jig, d.Position, FindGoodLocationBooleans.AllowOnSlopes, out at))
                {
                    sFrp3Made.Add(d);
                    sFrp3Site = d;
                    r["rise_m"] = steep[i].Key;
                    return;
                }
                if (d.LotCurrent == null || d.LotCurrent.IsWorldLot || !level.ContainsKey(d.LotCurrent)) noflat++;
                d.Destroy();
            }
            string seen = steep.Count + " steep places, one in " + step + " tested: " + plain + " work without AllowOnSlopes, " + none + " fail with it too, " + helps + " work only with it";
            if (helps > 0) throw new McpException("the flag matters here, but no place fits the test: " + seen + "; of these " + noflat + " have no flat spot on their lot, the others change once the site stands there");
            throw new McpException("the engine does not refuse slopes here: " + seen + ", steepest " + steep[0].Key + " m");
        }

        static object Frp3Run(Args a, int part)
        {
            RequireLive();
            string sw = kFrp3Switch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { Frp3Undo(); sFrp3Set = true; Frp3Setup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFrp3Set; Frp3Undo(); return r; }
            if (!sFrp3Set) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112614) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFrp3Base = (int[])c.Clone(); Frp3Trigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFrp3Base == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFrp3Would[part];
            int would = c[ws] - sFrp3Base[ws], fixd = c[ws + 1] - sFrp3Base[ws + 1], err = c[ws + 2] - sFrp3Base[ws + 2];
            bool bug;
            string detail = Frp3Read(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void Frp3Setup(int part, Dictionary<string, object> r)
        {
            string sw = kFrp3Switch[part];
            switch (sw)
            {
                case "digslope":
                {
                    Type dig = typeof(DigSite).GetNestedType("Excavate", kFrp3All);
                    if (dig == null) throw new McpException("DigSite.Excavate not found");
                    Vector3 flat;
                    Frp3FindSlope(r, out flat);
                    sFrp3Sim = Frp3Pick();
                    sFrp3Sim.SetPosition(flat);
                    r["sim_to_site_m"] = (sFrp3Sim.Position - sFrp3Site.Position).Length();
                    break;
                }
                case "tubbrokenfx":
                {
                    foreach (string cls in new string[] { "HotTubGrottoTIGranite", "HotTubGrottoLightRim", "HotTubGrotto" })
                        Frp3New<HotTubBase>(cls == "HotTubGrotto" ? "Sims3.Gameplay.Objects.Plumbing." + cls : "Sims3.Gameplay.Objects.Plumbing.Mimics." + cls);
                    break;
                }
                case "consignlistnull":
                {
                    if (Sim.ActiveActor == null) throw new McpException("no active Sim (EA reads the lists only for his household)");
                    ConsignmentRegister a = Frp3Any<ConsignmentRegister>();
                    PotionShopConsignmentRegister b = Frp3Any<PotionShopConsignmentRegister>();
                    sFrp3Shops = new ShoppingRegister[] { a, b };
                    sFrp3Lists = new object[2];
                    for (int i = 0; i < 2; i++)
                    {
                        sFrp3Lists[i] = Frp3ShopField(i).GetValue(null);
                        if (sFrp3Lists[i] == null) throw new McpException("the list of " + sFrp3Shops[i].GetType().Name + " is null before the test");
                        string e = Frp3Shelf(i);
                        if (e != "none") throw new McpException(sFrp3Shops[i].GetType().Name + " cannot show its goods even with a list: " + e);
                    }
                    break;
                }
                case "treeorphan":
                {
                    sFrp3Tree = Frp3New<TreeOfProsperity>("Sims3.Store.Objects.TreeOfProsperity");
                    sFrp3Trees.Add(sFrp3Tree);
                    sFrp3Tree.Cleanup();  // before its own loop has run once: without the store item that loop fails before its first wait
                    sFrp3Loop = new OneShotFunction(Frp3TreeLoop);
                    sFrp3How = "still waiting";
                    Frp3TreeField().SetValue(sFrp3Tree, sFrp3Loop);
                    Simulator.AddObject(sFrp3Loop);
                    break;
                }
                case "oppskillmax":
                {
                    foreach (Sim s in new List<Sim>(Household.ActiveHousehold.Sims))
                        if (s != null && s.InWorld && s.SimDescription.YoungAdultOrAbove && s.IsHuman && s.OpportunityManager != null && s.OpportunityManager.GetActiveOpportunity(OpportunityCategory.Career) == null) { sFrp3Sim = s; break; }
                    if (sFrp3Sim == null) throw new McpException("no adult in the active household without a career opportunity");
                    sFrp3Skill = sFrp3Sim.SkillManager.GetElement(SkillNames.MartialArts);
                    sFrp3NewSkill = sFrp3Skill == null;
                    if (sFrp3NewSkill) sFrp3Skill = sFrp3Sim.SkillManager.AddElement(SkillNames.MartialArts);
                    if (sFrp3Skill == null) throw new McpException("no martial arts skill (World Adventures is not installed)");
                    sFrp3Level = sFrp3Skill.SkillLevel;
                    sFrp3Skill.SkillLevel = sFrp3Skill.MaxSkillLevel;  // no event: he reached it long ago
                    if (!sFrp3Skill.ReachedMaxLevel()) throw new McpException("the skill is not at its top");
                    break;
                }
            }
        }

        static void Frp3Trigger(int part, Dictionary<string, object> r)
        {
            string sw = kFrp3Switch[part];
            switch (sw)
            {
                case "digslope":
                {
                    InteractionInstance i = Frp3Make(typeof(DigSite).GetNestedType("Excavate", kFrp3All), sFrp3Site, sFrp3Sim);
                    if (!sFrp3Sim.InteractionQueue.Add(i)) throw new McpException("the Sim did not take the order to dig");
                    break;
                }
                case "tubbrokenfx":
                {
                    string a = ((HotTubBase)sFrp3Made[0]).BrokenFXName, b = ((HotTubBase)sFrp3Made[1]).BrokenFXName, good = ((HotTubBase)sFrp3Made[2]).BrokenFXName;
                    if ((a == good) != (b == good)) throw new McpException("only one of the two has the right name: " + a + ", " + b);
                    sFrp3Bug = a != good;
                    sFrp3What = "effect names: granite tub " + a + ", light rim tub " + b + ", the tub they are made from " + good;
                    break;
                }
                case "consignlistnull":
                {
                    for (int i = 0; i < 2; i++) Frp3ShopField(i).SetValue(null, null);
                    Frp3Fix("Rp3Lists");
                    string a = Frp3Shelf(0), b = Frp3Shelf(1);
                    if (a != b) throw new McpException("only one of the two registers fails: " + a + ", " + b);
                    sFrp3Bug = a == "NullReferenceException";
                    sFrp3What = "the goods are asked for with a list that was null: script error at the consignment register " + a + ", at the potion shop register " + b;
                    break;
                }
                case "treeorphan":
                {
                    if (Frp3TreeField().GetValue(sFrp3Tree) != (object)sFrp3Loop) throw new McpException("the test loop is gone before the tree is");
                    sFrp3Tree.Destroy();
                    break;
                }
                case "oppskillmax":
                {
                    Opportunity ea = OpportunityManager.GetStaticOpportunity(kFrp3Opp);
                    if (ea == null) throw new McpException("setup: the opportunity does not exist (World Adventures is not installed)");
                    sFrp3Data = ea.SharedData;
                    sFrp3Last = sFrp3Sim.OpportunityManager.GetLastOpportunity(OpportunityCategory.Career);
                    sFrp3World = sFrp3Data.mTargetWorldRequired;
                    sFrp3Needs = sFrp3Data.mRequirementList;
                    sFrp3Data.mTargetWorldRequired = WorldName.Undefined;
                    sFrp3Data.mRequirementList = new ArrayList();  // the career level; only the step is tested
                    r["world"] = sFrp3World.ToString(); r["needs"] = sFrp3Needs == null ? 0 : sFrp3Needs.Count;
                    if (!sFrp3Sim.OpportunityManager.AddOpportunityNow(kFrp3Opp, false, false))
                        throw new McpException("setup: EA did not give the opportunity: done before or last one " + !ea.IsAvailable(sFrp3Sim) + ", needs a world " + sFrp3World + ", needs " + r["needs"]);
                    Opportunity o = sFrp3Sim.OpportunityManager.GetActiveOpportunity(OpportunityCategory.Career);
                    if (o == null || o.Guid != kFrp3Opp) throw new McpException("the opportunity is not there");
                    foreach (EventListener l in o.GetEventAndCompletionListeners())
                        if (l != null && l.EventId == EventTypeId.kSkillLevelUp) sFrp3Step = l;
                    if (sFrp3Step == null) throw new McpException("the opportunity has no step for a skill level");
                    break;
                }
            }
        }

        static string Frp3Read(int part, out bool bug)
        {
            string sw = kFrp3Switch[part];
            if (sw == "digslope")
            {
                bool digs = sFrp3Site.ActorsUsingMe.Contains(sFrp3Sim);
                sFrp3Bug = !digs;
                sFrp3What = "a Sim is told to dig at a site on a slope: digging " + digs + ", " + (sFrp3Sim.Position - sFrp3Site.Position).Length().ToString("F1") + " m from it";
            }
            else if (sw == "treeorphan")
            {
                object now = Frp3TreeField().GetValue(sFrp3Tree);
                sFrp3Bug = now != null && now != (object)sFrp3Loop;
                sFrp3What = "a tree is removed: destroyed " + sFrp3Tree.HasBeenDestroyed + ", its loop " + sFrp3How + ", a new loop started " + sFrp3Bug;
            }
            else if (sw == "oppskillmax")
            {
                sFrp3Bug = !sFrp3Step.IsCompleted;
                sFrp3What = "a Sim at the top of martial arts gets the step 'gain a level': step met " + sFrp3Step.IsCompleted;
            }
            bug = sFrp3Bug;
            return sFrp3What;
        }

        static void Frp3Undo()
        {
            if (sFrp3Sim != null && sFrp3Site != null) sFrp3Sim.InteractionQueue.CancelAllInteractions();
            if (sFrp3Lists != null)
                for (int i = 0; i < 2; i++) if (sFrp3Lists[i] != null) Frp3ShopField(i).SetValue(null, sFrp3Lists[i]);
            // With the switch off the tree starts again after this too. The list is kept, so the undo after the switch is on ends it.
            foreach (TreeOfProsperity t in sFrp3Trees) if (Frp3TreeField().GetValue(t) != null) t.Cleanup();
            if (sFrp3Skill != null)
            {
                foreach (OpportunityNames n in new OpportunityNames[] { kFrp3Opp, OpportunityNames.EP1_CareerAthletic_LearnMartialArts3, OpportunityNames.EP1_CareerAthletic_LearnMartialArts4 })
                    if (sFrp3Sim.OpportunityManager.HasOpportunity(n)) sFrp3Sim.OpportunityManager.CancelOpportunity(n);
                sFrp3Skill.SkillLevel = sFrp3Level;
                if (sFrp3NewSkill) sFrp3Sim.SkillManager.RemoveElement(SkillNames.MartialArts);
            }
            if (sFrp3Data != null)
            {
                sFrp3Data.mTargetWorldRequired = sFrp3World;
                sFrp3Data.mRequirementList = sFrp3Needs;
                sFrp3Sim.SimDescription.OpportunityHistory.SetLastOpportunityGiven(sFrp3Last, OpportunityCategory.Career);  // EA never gives the last one twice: the on arm needs it
            }
            sFrp3Data = null; sFrp3Needs = null;
            foreach (GameObject g in sFrp3Made) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFrp3Made.Clear();
            sFrp3Sim = null; sFrp3Site = null; sFrp3Shops = null; sFrp3Lists = null; sFrp3Tree = null; sFrp3Loop = null; sFrp3How = null;
            sFrp3Skill = null; sFrp3NewSkill = false; sFrp3Step = null; sFrp3What = null; sFrp3Bug = false;
            sFrp3Set = false; sFrp3Base = null;
        }
    }
}
