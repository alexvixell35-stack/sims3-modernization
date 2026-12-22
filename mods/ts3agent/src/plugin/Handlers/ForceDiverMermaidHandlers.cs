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
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Scuba;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/11101 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs (one is made a mermaid and human again), the houseboat is one of another household. Only diveagain uses the
    // active Sim, because it is for Sims of the player; the Sim is put back where he stood.
    public static partial class Handlers
    {
        static void RegisterForceDiverMermaid()
        {
            Dispatcher.Register("mermaidleaveboat_force", delegate (Args a) { return DmfRun(a, 0); });
            Dispatcher.Register("divetired_force", delegate (Args a) { return DmfRun(a, 1); });
            Dispatcher.Register("diveagain_force", delegate (Args a) { return DmfRun(a, 2); });
        }

        static readonly string[] kDmfSwitch = { "mermaidleaveboat", "divetired", "diveagain" };
        static readonly int[] kDmfWould = { 98030, 98033, 98036 };
        const BindingFlags kDmfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sDmfBase;
        static bool sDmfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim DmfPick(params Sim[] not)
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
        static T DmfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sDmfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sDmfMade = new List<GameObject>();
        delegate void DmfVoidFn();
        static object DmfGet(object o, Type t, string f) { return t.GetField(f, kDmfAll).GetValue(o); }
        static void DmfSet(object o, Type t, string f, object v) { t.GetField(f, kDmfAll).SetValue(o, v); }
        static Delegate DmfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kDmfAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance DmfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kDmfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sDmfSim;
        static Houseboat sDmfHouse;
        static Lot sDmfLand;
        static Vector3 sDmfWas;
        static bool sDmfBug, sDmfSea, sDmfPlan, sDmfMade1, sDmfOwn;
        static string sDmfWhat;
        delegate bool DmfTestFn(Sim a, Sim t, bool autonomous, ref GreyedOutTooltipCallback cb);
        delegate void DmfStatusFn(Houseboat.Status s);

        static MethodInfo DmfFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kDmfAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static void DmfStatus(Houseboat.Status st) { ((DmfStatusFn)DmfFn(typeof(DmfStatusFn), sDmfHouse, typeof(Houseboat), "SetStatus"))(st); }

        // A houseboat that is not the player's and does not sail; one that lies at sea first.
        static void DmfHouse()
        {
            Houseboat docked = null;
            foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
            {
                Lot l = h.GetHouseboatLot();
                if (l == null || l.Household != null && l.Household.IsActive || h.CurrentRoute != null || h.IsAutopiloting || h.GetHouseboatJig() == null) continue;
                if (h.CurrentStatus == Houseboat.Status.StationaryAtSea) { sDmfHouse = h; return; }
                if (docked == null) docked = h;
            }
            sDmfHouse = docked;
            if (docked == null) throw new McpException("no idle houseboat of another household (Isla Paradiso needed)");
        }

        // An adult NPC, made a mermaid for the test (as a reward, so EA rolls no trait; no outfits are made).
        static void DmfMermaid()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot
                    && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Household != null && s.Parent == null && !s.DoesSimHaveTransformationBuff())
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (!s.OccultManager.AddOccultType(OccultTypes.Mermaid, false, true, false)) continue;
                    sDmfSim = s; sDmfMade1 = true; sDmfWas = s.Position;
                    AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", s.SimDescription.SimDescriptionId.ToString() }, { "enabled", false } }));
                    return;
                }
            throw new McpException("no adult NPC without an occult on a lot");
        }

        // The active Sim at a dive lot, swimming on the surface (diveagain is for Sims of the player only; EA's own surface posture).
        static void DmfDiver()
        {
            Sim s = Util.ActiveSim();
            Lot dive = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsDivingLot && l.RequiredDivingLevel == 0) { dive = l; break; }
            if (dive == null) throw new McpException("no dive lot for beginners in this world (Isla Paradiso needed)");
            if (!ScubaDiving.ScubaTest(s, dive)) throw new McpException("the active Sim cannot dive (teen or older, human, not pregnant)");
            s.SkillManager.AddElement(Sims3.Gameplay.Skills.SkillNames.ScubaDiving);
            sDmfSim = s; sDmfWas = s.Position; sDmfOwn = true;
            s.InteractionQueue.CancelAllInteractions();
            AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", s.SimDescription.SimDescriptionId.ToString() }, { "enabled", false } }));
            Vector3 at = dive.Position;
            at.y = World.GetSeaLevel();
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                for (int n = 0; n < 200 && s.CurrentInteraction != null; n++) Simulator.Sleep(10u);
                s.SetPosition(at);
                SwimmingInPool sw = new SwimmingInPool(Ocean.Singleton, s);
                s.Posture = sw;
                s.RequestWalkStyle(Sim.WalkStyle.SwimInPool);
                sw.StartSwimmingUpdates(false);
            }));
        }

        static object DmfRun(Args a, int part)
        {
            RequireLive();
            string sw = kDmfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { DmfUndo(); sDmfSet = true; DmfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sDmfSet; DmfUndo(); return r; }
            if (!sDmfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 98038) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sDmfBase = (int[])c.Clone(); DmfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sDmfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kDmfWould[part];
            int would = c[ws] - sDmfBase[ws], fixd = c[ws + 1] - sDmfBase[ws + 1], err = c[ws + 2] - sDmfBase[ws + 2];
            bool bug;
            string detail = DmfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void DmfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kDmfSwitch[part];
            switch (sw)
            {
                case "mermaidleaveboat":
                {
                    DmfHouse();
                    DmfMermaid();
                    sDmfSea = sDmfHouse.CurrentStatus == Houseboat.Status.Docked;
                    if (sDmfSea) DmfStatus(Houseboat.Status.StationaryAtSea);  // as if it had sailed: no gangway, only the ladder or a boat
                    if (!sDmfHouse.PlaceSimAtEntrance(sDmfSim)) sDmfSim.SetPosition(sDmfHouse.GetHouseboatJig().GetPositionOfSlot(Slot.RoutingSlot_2));
                    break;
                }
                case "divetired":
                {
                    sDmfSim = DmfPick();
                    break;
                }
                case "diveagain":
                {
                    DmfDiver();
                    break;
                }
            }
        }

        static void DmfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kDmfSwitch[part];
            switch (sw)
            {
                case "mermaidleaveboat":
                {
                    Sim s = sDmfSim;
                    Lot boat = sDmfHouse.GetHouseboatLot(), land = null;
                    if (s.LotCurrent != boat) throw new McpException("mermaidleaveboat_force: the mermaid is not on the houseboat lot");
                    if (!s.SimDescription.IsMatureMermaid) throw new McpException("mermaidleaveboat_force: the Sim is no grown mermaid");
                    float best = float.MaxValue;
                    foreach (Lot l in LotManager.AllLots)
                        if (l != null && !l.IsWorldLot && l.IsCommunityLot && !l.IsHouseboatLot() && !l.IsDivingLot && l.CommercialLotSubType != CommercialLotSubType.kEP10_Port && (l.Position - s.Position).LengthSqr() < best) { best = (l.Position - s.Position).LengthSqr(); land = l; }
                    if (land == null) throw new McpException("mermaidleaveboat_force: no community lot on land");
                    Route r1 = s.CreateRoute();
                    land.PlanToLot(r1);
                    sDmfPlan = r1.PlanResult.Succeeded();  // the question of the lead: is there any way at all?
                    sDmfLand = land;
                    if (!s.InteractionQueue.Add(VisitCommunityLot.Singleton.CreateInstance(land, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) sDmfWhat = "the visit was refused";
                    break;
                }
                case "divetired":
                {
                    Sim s = sDmfSim;
                    s.BuffManager.RemoveElement(BuffNames.Exhausted);
                    s.BuffManager.AddElement(BuffNames.Exhausted, Origin.None);
                    if (!s.BuffManager.HasElement(BuffNames.Exhausted)) throw new McpException("divetired_force: the Sim did not get tired");
                    Type t = typeof(Sims3.Gameplay.Scuba.ScubaDive).GetNestedType("Definition", kDmfAll);
                    GreyedOutTooltipCallback why = null;
                    DmfTestFn test = (DmfTestFn)Delegate.CreateDelegate(typeof(DmfTestFn), Sims3.Gameplay.Scuba.ScubaDive.Singleton, t.GetMethod("Test", kDmfAll, null, new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null));  // bind-ok: EA's concrete method
                    bool own = test(s, s, true, ref why), order = test(s, s, false, ref why);
                    s.BuffManager.RemoveElement(BuffNames.Exhausted);
                    sDmfBug = own || !order;
                    sDmfWhat = "an exhausted Sim: may dive of his own free will " + own + ", on an order " + order;
                    break;
                }
                case "diveagain":
                {
                    Sim s = sDmfSim;
                    if (!(s.Posture is SwimmingInPool)) throw new McpException("diveagain_force: the Sim does not swim at the dive lot (posture " + s.Posture.GetType().Name + ")");
                    s.BuffManager.RemoveElement(BuffNames.Repressurizing);
                    foreach (CommodityKind k in kShownMotives) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
                    sDmfBug = true; sDmfWhat = "the first dive has not begun";
                    if (!s.InteractionQueue.Add(Sims3.Gameplay.Scuba.ScubaDive.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("diveagain_force: the dive was refused");
                    MethodInfo look = DmfFixes("DvmLook");
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 900 && !(s.Posture is ScubaDiving && s.CurrentInteraction == null); n++) Simulator.Sleep(10u);
                        if (!(s.Posture is ScubaDiving)) { sDmfWhat = "the first dive never began"; return; }
                        s.BuffManager.AddElement(BuffNames.GaspingForAir, Origin.FromScubaDiving);
                        Type up = typeof(ScubaDiving).Assembly.GetType("Sims3.Gameplay.Scuba.EndScubaDive");
                        InteractionInstance end = ((InteractionDefinition)up.GetField("Singleton", kDmfAll).GetValue(null)).CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                        s.InteractionQueue.AddNext(end);  // what EA's Gasping For Air moodlet does
                        for (int n = 0; n < 900 && !(s.Posture is SwimmingInPool && s.CurrentInteraction == null); n++) Simulator.Sleep(10u);
                        if (!(s.Posture is SwimmingInPool)) { sDmfWhat = "the Sim never came up"; return; }
                        foreach (CommodityKind k in kShownMotives) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
                        s.BuffManager.RemoveElement(BuffNames.Repressurizing);  // the pause is over
                        look.Invoke(null, null);
                        bool again = s.InteractionQueue.HasInteractionOfType(Sims3.Gameplay.Scuba.ScubaDive.Singleton);
                        sDmfBug = !again;
                        sDmfWhat = "after the pause for breath of an ordered dive: dives again " + again;
                    }));
                    break;
                }
            }
        }

        static string DmfRead(int part, out bool bug)
        {
            if (kDmfSwitch[part] == "mermaidleaveboat")
            {
                bool left = sDmfSim.LotCurrent != sDmfHouse.GetHouseboatLot();
                sDmfBug = !sDmfPlan && !left;  // BROKEN only when the plan fails and the ordered trip fails too: this is what the lead claims
                sDmfWhat = "a mermaid on a houseboat at sea: a way to " + (sDmfLand != null ? sDmfLand.Name : "land") + " exists " + sDmfPlan + ", after the order to visit it she left the boat " + left + (sDmfSea ? " (boat docked, set to at sea for the test)" : "")
                    + (sDmfPlan || left ? "" : ", she cannot leave");
            }
            bug = sDmfBug;
            return sDmfWhat;
        }

        static void DmfUndo()
        {
            if (sDmfSim != null && !sDmfSim.HasBeenDestroyed)
            {
                sDmfSim.InteractionQueue.CancelAllInteractions();
                if (sDmfSim.Posture is ScubaDiving || sDmfSim.Posture is SwimmingInPool) sDmfSim.SetObjectToReset();
                if (sDmfMade1 && sDmfSim.OccultManager.HasOccultType(OccultTypes.Mermaid)) sDmfSim.OccultManager.RemoveOccultType(OccultTypes.Mermaid);
                if (sDmfMade1 || sDmfOwn)
                {
                    sDmfSim.SetPosition(sDmfWas);
                    AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", sDmfSim.SimDescription.SimDescriptionId.ToString() }, { "enabled", true } }));
                }
            }
            if (sDmfSea && sDmfHouse != null && sDmfHouse.CurrentStatus == Houseboat.Status.StationaryAtSea) DmfStatus(Houseboat.Status.Docked);
            foreach (GameObject g in sDmfMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sDmfMade.Clear();
            sDmfSim = null; sDmfHouse = null; sDmfLand = null; sDmfWhat = null; sDmfBug = sDmfSea = sDmfPlan = sDmfMade1 = sDmfOwn = false;
            sDmfSet = false; sDmfBase = null;
        }
    }
}
