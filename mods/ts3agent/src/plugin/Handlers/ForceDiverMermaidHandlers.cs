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
            Dispatcher.Register("mermaidleaveboat_force", delegate (Args a) { return DmfqRun(a, 0); });
            Dispatcher.Register("divetired_force", delegate (Args a) { return DmfqRun(a, 1); });
            Dispatcher.Register("diveagain_force", delegate (Args a) { return DmfqRun(a, 2); });
        }

        static readonly string[] kDmfqSwitch = { "mermaidleaveboat", "divetired", "diveagain" };
        static readonly int[] kDmfqWould = { 98030, 98033, 98036 };
        const BindingFlags kDmfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sDmfqBase;
        static bool sDmfqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim DmfqPick(params Sim[] not)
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
        static T DmfqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sDmfqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sDmfqMade = new List<GameObject>();
        delegate void DmfqVoidFn();
        static object DmfqGet(object o, Type t, string f) { return t.GetField(f, kDmfqAll).GetValue(o); }
        static void DmfqSet(object o, Type t, string f, object v) { t.GetField(f, kDmfqAll).SetValue(o, v); }
        static Delegate DmfqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kDmfqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance DmfqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kDmfqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sDmfqSim;
        static Houseboat sDmfqHouse;
        static Lot sDmfqLand;
        static Vector3 sDmfqWas;
        static bool sDmfqBug, sDmfqSea, sDmfqPlan, sDmfqMade1, sDmfqOwn;
        static string sDmfqWhat;
        delegate bool DmfqTestFn(Sim a, Sim t, bool autonomous, ref GreyedOutTooltipCallback cb);
        delegate void DmfqStatusFn(Houseboat.Status s);

        static MethodInfo DmfqFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kDmfqAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static void DmfqStatus(Houseboat.Status st) { ((DmfqStatusFn)DmfqFn(typeof(DmfqStatusFn), sDmfqHouse, typeof(Houseboat), "SetStatus"))(st); }

        // A houseboat that is not the player's and does not sail; one that lies at sea first.
        static void DmfqHouse()
        {
            Houseboat docked = null;
            foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
            {
                Lot l = h.GetHouseboatLot();
                if (l == null || l.Household != null && l.Household.IsActive || h.CurrentRoute != null || h.IsAutopiloting || h.GetHouseboatJig() == null) continue;
                if (h.CurrentStatus == Houseboat.Status.StationaryAtSea) { sDmfqHouse = h; return; }
                if (docked == null) docked = h;
            }
            sDmfqHouse = docked;
            if (docked == null) throw new McpException("no idle houseboat of another household (Isla Paradiso needed)");
        }

        // An adult NPC, made a mermaid for the test (as a reward, so EA rolls no trait; no outfits are made).
        static void DmfqMermaid()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot
                    && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Household != null && s.Parent == null && !s.DoesSimHaveTransformationBuff())
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (!s.OccultManager.AddOccultType(OccultTypes.Mermaid, false, true, false)) continue;
                    sDmfqSim = s; sDmfqMade1 = true; sDmfqWas = s.Position;
                    AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", s.SimDescription.SimDescriptionId.ToString() }, { "enabled", false } }));
                    return;
                }
            throw new McpException("no adult NPC without an occult on a lot");
        }

        // The active Sim at a dive lot, swimming on the surface (diveagain is for Sims of the player only; EA's own surface posture).
        static void DmfqDiver()
        {
            Sim s = Util.ActiveSim();
            Lot dive = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsDivingLot && l.RequiredDivingLevel == 0) { dive = l; break; }
            if (dive == null) throw new McpException("no dive lot for beginners in this world (Isla Paradiso needed)");
            if (!ScubaDiving.ScubaTest(s, dive)) throw new McpException("the active Sim cannot dive (teen or older, human, not pregnant)");
            s.SkillManager.AddElement(Sims3.Gameplay.Skills.SkillNames.ScubaDiving);
            sDmfqSim = s; sDmfqWas = s.Position; sDmfqOwn = true;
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

        static object DmfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kDmfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { DmfqUndo(); sDmfqSet = true; DmfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sDmfqSet; DmfqUndo(); return r; }
            if (!sDmfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 98038) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sDmfqBase = (int[])c.Clone(); DmfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sDmfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kDmfqWould[part];
            int would = c[ws] - sDmfqBase[ws], fixd = c[ws + 1] - sDmfqBase[ws + 1], err = c[ws + 2] - sDmfqBase[ws + 2];
            bool bug;
            string detail = DmfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void DmfqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kDmfqSwitch[part];
            switch (sw)
            {
                case "mermaidleaveboat":
                {
                    DmfqHouse();
                    DmfqMermaid();
                    sDmfqSea = sDmfqHouse.CurrentStatus == Houseboat.Status.Docked;
                    if (sDmfqSea) DmfqStatus(Houseboat.Status.StationaryAtSea);  // as if it had sailed: no gangway, only the ladder or a boat
                    if (!sDmfqHouse.PlaceSimAtEntrance(sDmfqSim)) sDmfqSim.SetPosition(sDmfqHouse.GetHouseboatJig().GetPositionOfSlot(Slot.RoutingSlot_2));
                    break;
                }
                case "divetired":
                {
                    sDmfqSim = DmfqPick();
                    break;
                }
                case "diveagain":
                {
                    DmfqDiver();
                    break;
                }
            }
        }

        static void DmfqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kDmfqSwitch[part];
            switch (sw)
            {
                case "mermaidleaveboat":
                {
                    Sim s = sDmfqSim;
                    Lot boat = sDmfqHouse.GetHouseboatLot(), land = null;
                    if (s.LotCurrent != boat) throw new McpException("mermaidleaveboat_force: the mermaid is not on the houseboat lot");
                    if (!s.SimDescription.IsMatureMermaid) throw new McpException("mermaidleaveboat_force: the Sim is no grown mermaid");
                    float best = float.MaxValue;
                    foreach (Lot l in LotManager.AllLots)
                        if (l != null && !l.IsWorldLot && l.IsCommunityLot && !l.IsHouseboatLot() && !l.IsDivingLot && l.CommercialLotSubType != CommercialLotSubType.kEP10_Port && (l.Position - s.Position).LengthSqr() < best) { best = (l.Position - s.Position).LengthSqr(); land = l; }
                    if (land == null) throw new McpException("mermaidleaveboat_force: no community lot on land");
                    Route r1 = s.CreateRoute();
                    land.PlanToLot(r1);
                    sDmfqPlan = r1.PlanResult.Succeeded();  // the question of the lead: is there any way at all?
                    sDmfqLand = land;
                    if (!s.InteractionQueue.Add(VisitCommunityLot.Singleton.CreateInstance(land, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) sDmfqWhat = "the visit was refused";
                    break;
                }
                case "divetired":
                {
                    Sim s = sDmfqSim;
                    s.BuffManager.RemoveElement(BuffNames.Exhausted);
                    s.BuffManager.AddElement(BuffNames.Exhausted, Origin.None);
                    if (!s.BuffManager.HasElement(BuffNames.Exhausted)) throw new McpException("divetired_force: the Sim did not get tired");
                    Type t = typeof(Sims3.Gameplay.Scuba.ScubaDive).GetNestedType("Definition", kDmfqAll);
                    GreyedOutTooltipCallback why = null;
                    DmfqTestFn test = (DmfqTestFn)Delegate.CreateDelegate(typeof(DmfqTestFn), Sims3.Gameplay.Scuba.ScubaDive.Singleton, t.GetMethod("Test", kDmfqAll, null, new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null));  // bind-ok: EA's concrete method
                    bool own = test(s, s, true, ref why), order = test(s, s, false, ref why);
                    s.BuffManager.RemoveElement(BuffNames.Exhausted);
                    sDmfqBug = own || !order;
                    sDmfqWhat = "an exhausted Sim: may dive of his own free will " + own + ", on an order " + order;
                    break;
                }
                case "diveagain":
                {
                    Sim s = sDmfqSim;
                    if (!(s.Posture is SwimmingInPool)) throw new McpException("diveagain_force: the Sim does not swim at the dive lot (posture " + s.Posture.GetType().Name + ")");
                    s.BuffManager.RemoveElement(BuffNames.Repressurizing);
                    foreach (CommodityKind k in kShownMotives) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
                    sDmfqBug = true; sDmfqWhat = "the first dive has not begun";
                    if (!s.InteractionQueue.Add(Sims3.Gameplay.Scuba.ScubaDive.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("diveagain_force: the dive was refused");
                    MethodInfo look = DmfqFixes("DvmLook");
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 900 && !(s.Posture is ScubaDiving && s.CurrentInteraction == null); n++) Simulator.Sleep(10u);
                        if (!(s.Posture is ScubaDiving)) { sDmfqWhat = "the first dive never began"; return; }
                        s.BuffManager.AddElement(BuffNames.GaspingForAir, Origin.FromScubaDiving);
                        Type up = typeof(ScubaDiving).Assembly.GetType("Sims3.Gameplay.Scuba.EndScubaDive");
                        InteractionInstance end = ((InteractionDefinition)up.GetField("Singleton", kDmfqAll).GetValue(null)).CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                        s.InteractionQueue.AddNext(end);  // what EA's Gasping For Air moodlet does
                        for (int n = 0; n < 900 && !(s.Posture is SwimmingInPool && s.CurrentInteraction == null); n++) Simulator.Sleep(10u);
                        if (!(s.Posture is SwimmingInPool)) { sDmfqWhat = "the Sim never came up"; return; }
                        foreach (CommodityKind k in kShownMotives) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
                        s.BuffManager.RemoveElement(BuffNames.Repressurizing);  // the pause is over
                        look.Invoke(null, null);
                        bool again = s.InteractionQueue.HasInteractionOfType(Sims3.Gameplay.Scuba.ScubaDive.Singleton);
                        sDmfqBug = !again;
                        sDmfqWhat = "after the pause for breath of an ordered dive: dives again " + again;
                    }));
                    break;
                }
            }
        }

        static string DmfqRead(int part, out bool bug)
        {
            if (kDmfqSwitch[part] == "mermaidleaveboat")
            {
                bool left = sDmfqSim.LotCurrent != sDmfqHouse.GetHouseboatLot();
                sDmfqBug = !sDmfqPlan && !left;  // BROKEN only when the plan fails and the ordered trip fails too: this is what the lead claims
                sDmfqWhat = "a mermaid on a houseboat at sea: a way to " + (sDmfqLand != null ? sDmfqLand.Name : "land") + " exists " + sDmfqPlan + ", after the order to visit it she left the boat " + left + (sDmfqSea ? " (boat docked, set to at sea for the test)" : "")
                    + (sDmfqPlan || left ? "" : ", she cannot leave");
            }
            bug = sDmfqBug;
            return sDmfqWhat;
        }

        static void DmfqUndo()
        {
            if (sDmfqSim != null && !sDmfqSim.HasBeenDestroyed)
            {
                sDmfqSim.InteractionQueue.CancelAllInteractions();
                if (sDmfqSim.Posture is ScubaDiving || sDmfqSim.Posture is SwimmingInPool) sDmfqSim.SetObjectToReset();
                if (sDmfqMade1 && sDmfqSim.OccultManager.HasOccultType(OccultTypes.Mermaid)) sDmfqSim.OccultManager.RemoveOccultType(OccultTypes.Mermaid);
                if (sDmfqMade1 || sDmfqOwn)
                {
                    sDmfqSim.SetPosition(sDmfqWas);
                    AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", sDmfqSim.SimDescription.SimDescriptionId.ToString() }, { "enabled", true } }));
                }
            }
            if (sDmfqSea && sDmfqHouse != null && sDmfqHouse.CurrentStatus == Houseboat.Status.StationaryAtSea) DmfqStatus(Houseboat.Status.Docked);
            foreach (GameObject g in sDmfqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sDmfqMade.Clear();
            sDmfqSim = null; sDmfqHouse = null; sDmfqLand = null; sDmfqWhat = null; sDmfqBug = sDmfqSea = sDmfqPlan = sDmfqMade1 = sDmfqOwn = false;
            sDmfqSet = false; sDmfqBase = null;
        }
    }
}
