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
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/11102 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The houseboat and the Sims are of another household. The boat is set to "at sea" and given the upgrade for the test only.
    public static partial class Handlers
    {
        static void RegisterForceHouseboatPilot()
        {
            Dispatcher.Register("autopilotport_force", delegate (Args a) { return HpfRun(a, 0); });
            Dispatcher.Register("autopilothome_force", delegate (Args a) { return HpfRun(a, 1); });
            Dispatcher.Register("autopilotreach_force", delegate (Args a) { return HpfRun(a, 2); });
            Dispatcher.Register("hbleavenotice_force", delegate (Args a) { return HpfRun(a, 3); });
        }

        static readonly string[] kHpfSwitch = { "autopilotport", "autopilothome", "autopilotreach", "hbleavenotice" };
        static readonly int[] kHpfWould = { 98050, 98053, 98056, 98059 };
        const BindingFlags kHpfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sHpfBase;
        static bool sHpfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim HpfPick(params Sim[] not)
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
        static T HpfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sHpfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sHpfMade = new List<GameObject>();
        delegate void HpfVoidFn();
        static object HpfGet(object o, Type t, string f) { return t.GetField(f, kHpfAll).GetValue(o); }
        static void HpfSet(object o, Type t, string f, object v) { t.GetField(f, kHpfAll).SetValue(o, v); }
        static Delegate HpfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kHpfAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance HpfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kHpfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sHpfSim;
        static Houseboat sHpfHouse;
        static Houseboat.Status sHpfWas;
        static bool sHpfBug, sHpfUpgrade, sHpfUp;
        static string sHpfWhat;
        delegate void HpfStatusFn(Houseboat.Status s);
        delegate InteractionTestResult HpfTestFn(ref InteractionInstanceParameters p, ref GreyedOutTooltipCallback cb, Vector3 d);

        static MethodInfo HpfFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kHpfAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static void HpfStatus(Houseboat.Status st) { ((HpfStatusFn)HpfFn(typeof(HpfStatusFn), sHpfHouse, typeof(Houseboat), "SetStatus"))(st); }

        static Helm HpfHelm()
        {
            foreach (Helm h in sHpfHouse.GetHouseboatLot().GetObjects<Helm>()) if (h != null && !h.HasBeenDestroyed) return h;
            throw new McpException("the houseboat has no helm");
        }

        // An idle houseboat of another household with a port and a resident in the world; at sea for the test, with the upgrade when asked.
        static void HpfHouse(bool upgrade)
        {
            foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
            {
                Lot l = h.GetHouseboatLot();
                if (l == null || l.Household == null || l.Household.IsActive || h.CurrentRoute != null || h.IsAutopiloting || h.GetPortGangway() == null || h.GetHouseboatJig() == null || l.CountObjects<Helm>() == 0) continue;
                foreach (Sim s in l.Household.Sims)
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.TeenOrAbove && s.Parent == null && !s.IsSleeping)
                    {
                        sHpfHouse = h; sHpfSim = s; sHpfWas = h.CurrentStatus;
                        s.InteractionQueue.CancelAllInteractions();
                        if (sHpfWas == Houseboat.Status.Docked) HpfStatus(Houseboat.Status.StationaryAtSea);
                        if (upgrade) { sHpfUpgrade = true; sHpfUp = h.HasAutoPilotUpgrade; h.HasAutoPilotUpgrade = true; }
                        return;
                    }
            }
            throw new McpException("no idle houseboat of another household with a port, a helm and a resident in the world (Isla Paradiso needed)");
        }

        // The resident swims a few metres off the ladder.
        static void HpfSwim()
        {
            Sim s = sHpfSim;
            Vector3 at = sHpfHouse.GetPositionOfSlot(Slot.RoutingSlot_0) - sHpfHouse.GetForwardOfSlot(Slot.RoutingSlot_0) * 4f;
            at.y = World.GetSeaLevel();
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                for (int n = 0; n < 200 && s.CurrentInteraction != null; n++) Simulator.Sleep(10u);
                s.SetPosition(at);
                SwimmingInPool sw = new SwimmingInPool(Ocean.Singleton, s);
                s.Posture = sw;
                sw.StartSwimmingUpdates(false);
            }));
        }

        // Sea water the player can click on and no houseboat gets within 10 m of.
        static Vector3 HpfShallow()
        {
            Vector3 from = Util.ActiveSim().Position;
            Route r = sHpfHouse.CreateRoute();
            for (float rad = 20f; rad <= 900f; rad += 6f)
                for (int i = 0; i < 32; i++)
                {
                    double a = i * Math.PI / 16;
                    Vector3 p = from + new Vector3((float)Math.Cos(a), 0f, (float)Math.Sin(a)) * rad;
                    if ((TerrainType)World.GetTerrainType(p.x, p.z, 0) != TerrainType.WorldSea || !World.IsCameraRoutable(p.x, p.z) || r.IsPointRoutable(p)) continue;
                    bool open = false;
                    for (int k = 0; k < 16 && !open; k++) { double b = k * Math.PI / 4; float d = k < 8 ? 5f : 10f; open = r.IsPointRoutable(p + new Vector3((float)Math.Cos(b) * d, 0f, (float)Math.Sin(b) * d)); }
                    if (!open) { p.y = World.GetSeaLevel(); return p; }
                }
            throw new McpException("autopilotreach_force: no water near the active Sim that a houseboat cannot reach");
        }

        static object HpfRun(Args a, int part)
        {
            RequireLive();
            string sw = kHpfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { HpfUndo(); sHpfSet = true; HpfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sHpfSet; HpfUndo(); return r; }
            if (!sHpfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 98061) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sHpfBase = (int[])c.Clone(); HpfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sHpfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kHpfWould[part];
            int would = c[ws] - sHpfBase[ws], fixd = c[ws + 1] - sHpfBase[ws + 1], err = c[ws + 2] - sHpfBase[ws + 2];
            bool bug;
            string detail = HpfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void HpfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kHpfSwitch[part];
            switch (sw)
            {
                case "autopilotport":
                {
                    HpfHouse(true);
                    break;
                }
                case "autopilothome":
                {
                    HpfHouse(true);
                    if (sHpfSim.LotCurrent != sHpfHouse.GetHouseboatLot()) sHpfHouse.PlaceSimAtEntrance(sHpfSim);
                    break;
                }
                case "autopilotreach":
                {
                    HpfHouse(false);
                    break;
                }
                case "hbleavenotice":
                {
                    HpfHouse(false);
                    HpfSwim();
                    break;
                }
            }
        }

        static void HpfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kHpfSwitch[part];
            switch (sw)
            {
                case "autopilotport":
                {
                    Helm helm = HpfHelm();
                    InteractionDefinition offer = null;
                    foreach (InteractionObjectPair o in helm.Interactions) if (o.InteractionDefinition.GetType().FullName.Contains("HbpPortOnAutopilot")) offer = o.InteractionDefinition;
                    bool may = false;
                    if (offer != null)
                    {
                        InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(offer, helm), sHpfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                        GreyedOutTooltipCallback why = null;
                        may = offer.Test(ref p, ref why) == InteractionTestResult.Pass;
                        if (may) offer.CreateInstance(helm, sHpfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).RunInteraction();
                    }
                    sHpfBug = !may || !sHpfHouse.IsAutopiloting;
                    sHpfWhat = "a houseboat at sea with the autopilot upgrade: entry on the helm " + (offer != null) + ", offered " + may + ", the autopilot sails to the port " + sHpfHouse.IsAutopiloting;
                    break;
                }
                case "autopilothome":
                {
                    Sims3.Gameplay.UI.HudModel hud = Sims3.UI.Responder.Instance.HudModel as Sims3.Gameplay.UI.HudModel;
                    if (hud == null) throw new McpException("autopilothome_force: no HUD");
                    if (sHpfSim.LotCurrent != sHpfSim.LotHome) throw new McpException("autopilothome_force: the resident is not on the boat");
                    object was = HpfGet(hud, typeof(Sims3.Gameplay.UI.HudModel), "mSavedCurrentSim");
                    Sims3.UI.Hud.PushInteractionErrorCode res;
                    try
                    {
                        HpfSet(hud, typeof(Sims3.Gameplay.UI.HudModel), "mSavedCurrentSim", sHpfSim);  // the button acts for this resident once
                        res = hud.PushGoHome();
                    }
                    finally { HpfSet(hud, typeof(Sims3.Gameplay.UI.HudModel), "mSavedCurrentSim", was); }
                    bool helmOrder = sHpfSim.InteractionQueue.HasInteractionOfType(Helm.ReturnToPort.Singleton);
                    sHpfBug = !sHpfHouse.IsAutopiloting;
                    sHpfWhat = "the Home button at sea with the autopilot upgrade: answer " + res + ", a Sim is sent to the helm " + helmOrder + ", the autopilot sails " + sHpfHouse.IsAutopiloting;
                    break;
                }
                case "autopilotreach":
                {
                    if (sHpfSim.LotCurrent != sHpfHouse.GetHouseboatLot()) sHpfHouse.PlaceSimAtEntrance(sHpfSim);
                    Vector3 at = HpfShallow();
                    GameObjectHit hit = new GameObjectHit(GameObjectHitType.WaterSea);
                    hit.mPoint = at;
                    InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(Helm.CruiseHere.Singleton, Terrain.Singleton), sHpfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected, hit, null, false);  // as the pie menu makes them
                    GreyedOutTooltipCallback why = null;
                    InteractionTestResult res = ((HpfTestFn)HpfFn(typeof(HpfTestFn), null, typeof(Helm), "SharedCruiseHereTerrainTests"))(ref p, ref why, at);
                    sHpfBug = res == InteractionTestResult.Pass;
                    sHpfWhat = "a cruise order to water the houseboat cannot reach: " + (sHpfBug ? "offered" : "greyed out, text " + (why != null ? why() : "none"));
                    break;
                }
                case "hbleavenotice":
                {
                    if (!(sHpfSim.Posture is SwimmingInPool)) throw new McpException("hbleavenotice_force: the resident does not swim (posture " + sHpfSim.Posture.GetType().Name + ")");
                    HpfFixes("HbpAsPlayer").Invoke(null, new object[] { sHpfSim.Household });
                    try
                    {
                        HpfStatus(Houseboat.Status.Routing);  // the step every departure takes
                        HpfStatus(Houseboat.Status.StationaryAtSea);
                        HpfStatus(Houseboat.Status.Routing);  // a second leg of the same trip: no second notice
                        HpfStatus(Houseboat.Status.StationaryAtSea);
                    }
                    finally { HpfFixes("HbpAsPlayer").Invoke(null, new object[] { null }); }
                    break;
                }
            }
        }

        static string HpfRead(int part, out bool bug)
        {
            if (kHpfSwitch[part] == "hbleavenotice")
            {
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                int shown = c[kHpfWould[part] + 1] - sHpfBase[kHpfWould[part] + 1];
                sHpfBug = shown != 1;
                sHpfWhat = "the houseboat sails (two legs) while a resident swims beside it: notices " + shown;
            }
            bug = sHpfBug;
            return sHpfWhat;
        }

        static void HpfUndo()
        {
            if (sHpfSim != null && !sHpfSim.HasBeenDestroyed)
            {
                sHpfSim.InteractionQueue.CancelAllInteractions();
                if (sHpfSim.Posture is SwimmingInPool) sHpfSim.SetObjectToReset();
            }
            if (sHpfHouse != null && !sHpfHouse.HasBeenDestroyed)
            {
                if (sHpfUpgrade) sHpfHouse.HasAutoPilotUpgrade = sHpfUp;
                if (sHpfHouse.IsAutopiloting) sHpfHouse.SetObjectToReset();  // EA's own reset ends the autopilot
                else if (sHpfWas == Houseboat.Status.Docked && sHpfHouse.CurrentStatus == Houseboat.Status.StationaryAtSea) HpfStatus(Houseboat.Status.Docked);
            }
            foreach (GameObject g in sHpfMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sHpfMade.Clear();
            sHpfSim = null; sHpfHouse = null; sHpfWhat = null; sHpfBug = sHpfUpgrade = sHpfUp = false;
            sHpfSet = false; sHpfBase = null;
        }
    }
}
