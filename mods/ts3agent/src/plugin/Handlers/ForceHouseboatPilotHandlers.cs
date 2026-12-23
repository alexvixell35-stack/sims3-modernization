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
            Dispatcher.Register("autopilotport_force", delegate (Args a) { return HpfqRun(a, 0); });
            Dispatcher.Register("autopilothome_force", delegate (Args a) { return HpfqRun(a, 1); });
            Dispatcher.Register("autopilotreach_force", delegate (Args a) { return HpfqRun(a, 2); });
            Dispatcher.Register("hbleavenotice_force", delegate (Args a) { return HpfqRun(a, 3); });
        }

        static readonly string[] kHpfqSwitch = { "autopilotport", "autopilothome", "autopilotreach", "hbleavenotice" };
        static readonly int[] kHpfqWould = { 98050, 98053, 98056, 98059 };
        const BindingFlags kHpfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sHpfqBase;
        static bool sHpfqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim HpfqPick(params Sim[] not)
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
        static T HpfqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sHpfqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sHpfqMade = new List<GameObject>();
        delegate void HpfqVoidFn();
        static object HpfqGet(object o, Type t, string f) { return t.GetField(f, kHpfqAll).GetValue(o); }
        static void HpfqSet(object o, Type t, string f, object v) { t.GetField(f, kHpfqAll).SetValue(o, v); }
        static Delegate HpfqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kHpfqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance HpfqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kHpfqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sHpfqSim;
        static Houseboat sHpfqHouse;
        static Houseboat.Status sHpfqWas;
        static bool sHpfqBug, sHpfqUpgrade, sHpfqUp;
        static string sHpfqWhat;
        delegate void HpfqStatusFn(Houseboat.Status s);
        delegate InteractionTestResult HpfqTestFn(ref InteractionInstanceParameters p, ref GreyedOutTooltipCallback cb, Vector3 d);

        static MethodInfo HpfqFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kHpfqAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static void HpfqStatus(Houseboat.Status st) { ((HpfqStatusFn)HpfqFn(typeof(HpfqStatusFn), sHpfqHouse, typeof(Houseboat), "SetStatus"))(st); }

        static Helm HpfqHelm()
        {
            foreach (Helm h in sHpfqHouse.GetHouseboatLot().GetObjects<Helm>()) if (h != null && !h.HasBeenDestroyed) return h;
            throw new McpException("the houseboat has no helm");
        }

        // An idle houseboat of another household with a port and a resident in the world; at sea for the test, with the upgrade when asked.
        static void HpfqHouse(bool upgrade)
        {
            foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
            {
                Lot l = h.GetHouseboatLot();
                if (l == null || l.Household == null || l.Household.IsActive || h.CurrentRoute != null || h.IsAutopiloting || h.GetPortGangway() == null || h.GetHouseboatJig() == null || l.CountObjects<Helm>() == 0) continue;
                foreach (Sim s in l.Household.Sims)
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.TeenOrAbove && s.Parent == null && !s.IsSleeping)
                    {
                        sHpfqHouse = h; sHpfqSim = s; sHpfqWas = h.CurrentStatus;
                        s.InteractionQueue.CancelAllInteractions();
                        if (sHpfqWas == Houseboat.Status.Docked) HpfqStatus(Houseboat.Status.StationaryAtSea);
                        if (upgrade) { sHpfqUpgrade = true; sHpfqUp = h.HasAutoPilotUpgrade; h.HasAutoPilotUpgrade = true; }
                        return;
                    }
            }
            throw new McpException("no idle houseboat of another household with a port, a helm and a resident in the world (Isla Paradiso needed)");
        }

        // The resident swims a few metres off the ladder.
        static void HpfqSwim()
        {
            Sim s = sHpfqSim;
            Vector3 at = sHpfqHouse.GetPositionOfSlot(Slot.RoutingSlot_0) - sHpfqHouse.GetForwardOfSlot(Slot.RoutingSlot_0) * 4f;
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
        static Vector3 HpfqShallow()
        {
            Vector3 from = Util.ActiveSim().Position;
            Route r = sHpfqHouse.CreateRoute();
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

        static object HpfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kHpfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { HpfqUndo(); sHpfqSet = true; HpfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sHpfqSet; HpfqUndo(); return r; }
            if (!sHpfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 98061) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sHpfqBase = (int[])c.Clone(); HpfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sHpfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kHpfqWould[part];
            int would = c[ws] - sHpfqBase[ws], fixd = c[ws + 1] - sHpfqBase[ws + 1], err = c[ws + 2] - sHpfqBase[ws + 2];
            bool bug;
            string detail = HpfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void HpfqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kHpfqSwitch[part];
            switch (sw)
            {
                case "autopilotport":
                {
                    HpfqHouse(true);
                    break;
                }
                case "autopilothome":
                {
                    HpfqHouse(true);
                    if (sHpfqSim.LotCurrent != sHpfqHouse.GetHouseboatLot()) sHpfqHouse.PlaceSimAtEntrance(sHpfqSim);
                    break;
                }
                case "autopilotreach":
                {
                    HpfqHouse(false);
                    break;
                }
                case "hbleavenotice":
                {
                    HpfqHouse(false);
                    HpfqSwim();
                    break;
                }
            }
        }

        static void HpfqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kHpfqSwitch[part];
            switch (sw)
            {
                case "autopilotport":
                {
                    Helm helm = HpfqHelm();
                    InteractionDefinition offer = null;
                    foreach (InteractionObjectPair o in helm.Interactions) if (o.InteractionDefinition.GetType().FullName.Contains("HbpPortOnAutopilot")) offer = o.InteractionDefinition;
                    bool may = false;
                    if (offer != null)
                    {
                        InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(offer, helm), sHpfqSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                        GreyedOutTooltipCallback why = null;
                        may = offer.Test(ref p, ref why) == InteractionTestResult.Pass;
                        if (may) offer.CreateInstance(helm, sHpfqSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).RunInteraction();
                    }
                    sHpfqBug = !may || !sHpfqHouse.IsAutopiloting;
                    sHpfqWhat = "a houseboat at sea with the autopilot upgrade: entry on the helm " + (offer != null) + ", offered " + may + ", the autopilot sails to the port " + sHpfqHouse.IsAutopiloting;
                    break;
                }
                case "autopilothome":
                {
                    Sims3.Gameplay.UI.HudModel hud = Sims3.UI.Responder.Instance.HudModel as Sims3.Gameplay.UI.HudModel;
                    if (hud == null) throw new McpException("autopilothome_force: no HUD");
                    if (sHpfqSim.LotCurrent != sHpfqSim.LotHome) throw new McpException("autopilothome_force: the resident is not on the boat");
                    object was = HpfqGet(hud, typeof(Sims3.Gameplay.UI.HudModel), "mSavedCurrentSim");
                    Sims3.UI.Hud.PushInteractionErrorCode res;
                    try
                    {
                        HpfqSet(hud, typeof(Sims3.Gameplay.UI.HudModel), "mSavedCurrentSim", sHpfqSim);  // the button acts for this resident once
                        res = hud.PushGoHome();
                    }
                    finally { HpfqSet(hud, typeof(Sims3.Gameplay.UI.HudModel), "mSavedCurrentSim", was); }
                    bool helmOrder = sHpfqSim.InteractionQueue.HasInteractionOfType(Helm.ReturnToPort.Singleton);
                    sHpfqBug = !sHpfqHouse.IsAutopiloting;
                    sHpfqWhat = "the Home button at sea with the autopilot upgrade: answer " + res + ", a Sim is sent to the helm " + helmOrder + ", the autopilot sails " + sHpfqHouse.IsAutopiloting;
                    break;
                }
                case "autopilotreach":
                {
                    if (sHpfqSim.LotCurrent != sHpfqHouse.GetHouseboatLot()) sHpfqHouse.PlaceSimAtEntrance(sHpfqSim);
                    Vector3 at = HpfqShallow();
                    GameObjectHit hit = new GameObjectHit(GameObjectHitType.WaterSea);
                    hit.mPoint = at;
                    InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(Helm.CruiseHere.Singleton, Terrain.Singleton), sHpfqSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected, hit, null, false);  // as the pie menu makes them
                    GreyedOutTooltipCallback why = null;
                    InteractionTestResult res = ((HpfqTestFn)HpfqFn(typeof(HpfqTestFn), null, typeof(Helm), "SharedCruiseHereTerrainTests"))(ref p, ref why, at);
                    sHpfqBug = res == InteractionTestResult.Pass;
                    sHpfqWhat = "a cruise order to water the houseboat cannot reach: " + (sHpfqBug ? "offered" : "greyed out, text " + (why != null ? why() : "none"));
                    break;
                }
                case "hbleavenotice":
                {
                    if (!(sHpfqSim.Posture is SwimmingInPool)) throw new McpException("hbleavenotice_force: the resident does not swim (posture " + sHpfqSim.Posture.GetType().Name + ")");
                    HpfqFixes("HbpAsPlayer").Invoke(null, new object[] { sHpfqSim.Household });
                    try
                    {
                        HpfqStatus(Houseboat.Status.Routing);  // the step every departure takes
                        HpfqStatus(Houseboat.Status.StationaryAtSea);
                        HpfqStatus(Houseboat.Status.Routing);  // a second leg of the same trip: no second notice
                        HpfqStatus(Houseboat.Status.StationaryAtSea);
                    }
                    finally { HpfqFixes("HbpAsPlayer").Invoke(null, new object[] { null }); }
                    break;
                }
            }
        }

        static string HpfqRead(int part, out bool bug)
        {
            if (kHpfqSwitch[part] == "hbleavenotice")
            {
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                int shown = c[kHpfqWould[part] + 1] - sHpfqBase[kHpfqWould[part] + 1];
                sHpfqBug = shown != 1;
                sHpfqWhat = "the houseboat sails (two legs) while a resident swims beside it: notices " + shown;
            }
            bug = sHpfqBug;
            return sHpfqWhat;
        }

        static void HpfqUndo()
        {
            if (sHpfqSim != null && !sHpfqSim.HasBeenDestroyed)
            {
                sHpfqSim.InteractionQueue.CancelAllInteractions();
                if (sHpfqSim.Posture is SwimmingInPool) sHpfqSim.SetObjectToReset();
            }
            if (sHpfqHouse != null && !sHpfqHouse.HasBeenDestroyed)
            {
                if (sHpfqUpgrade) sHpfqHouse.HasAutoPilotUpgrade = sHpfqUp;
                if (sHpfqHouse.IsAutopiloting) sHpfqHouse.SetObjectToReset();  // EA's own reset ends the autopilot
                else if (sHpfqWas == Houseboat.Status.Docked && sHpfqHouse.CurrentStatus == Houseboat.Status.StationaryAtSea) HpfqStatus(Houseboat.Status.Docked);
            }
            foreach (GameObject g in sHpfqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sHpfqMade.Clear();
            sHpfqSim = null; sHpfqHouse = null; sHpfqWhat = null; sHpfqBug = sHpfqUpgrade = sHpfqUp = false;
            sHpfqSet = false; sHpfqBase = null;
        }
    }
}
