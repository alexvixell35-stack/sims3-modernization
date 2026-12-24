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

        // SIMULATED: for this one call the resident counts as on the given lot (null: on none). Only the field EA's LotCurrent reads is set, nobody moves.
        static void HpfqAs(Lot lot, HpfqVoidFn call)
        {
            object was = HpfqGet(sHpfqSim, typeof(GameObject), "mLotCurrent");
            try
            {
                HpfqSet(sHpfqSim, typeof(GameObject), "mLotCurrent", lot);
                if (sHpfqSim.LotCurrent != lot) throw new McpException("the resident does not count as on the lot (he is on or in something)");
                call();
            }
            finally { HpfqSet(sHpfqSim, typeof(GameObject), "mLotCurrent", was); }
        }

        // No houseboat gets within 10 m of the point.
        static bool HpfqShut(Route r, Vector3 p)
        {
            if (r.IsPointRoutable(p)) return false;
            for (int k = 0; k < 16; k++) { double b = k * Math.PI / 4; float d = k < 8 ? 5f : 10f; if (r.IsPointRoutable(p + new Vector3((float)Math.Cos(b) * d, 0f, (float)Math.Sin(b) * d))) return false; }
            return true;
        }

        // A point the camera may go to and no houseboat gets near: sea water when the grid around the boat (2 km, every 25 m) has some, else land.
        static Vector3 HpfqShutPoint(out string what)
        {
            Vector3 from = sHpfqHouse.Position, land = Vector3.Invalid;
            Route r = sHpfqHouse.CreateRoute();
            int sea = 0;
            for (int x = -40; x <= 40; x++)
                for (int z = -40; z <= 40; z++)
                {
                    Vector3 p = new Vector3(from.x + x * 25f, World.GetSeaLevel(), from.z + z * 25f);
                    if (!World.IsCameraRoutable(p.x, p.z)) continue;
                    bool wet = (TerrainType)World.GetTerrainType(p.x, p.z, 0) == TerrainType.WorldSea;
                    if (wet) sea++;
                    if (!wet && land != Vector3.Invalid || !HpfqShut(r, p)) continue;
                    if (wet) { what = "sea water"; return p; }
                    land = p;
                }
            if (land == Vector3.Invalid) throw new McpException("autopilotreach_force: the houseboat's route calls every point open (" + sea + " sea points)");
            what = "a point on land given as sea (none of " + sea + " sea points is shut to the boat)";
            return land;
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
                    object was = HpfqGet(hud, typeof(Sims3.Gameplay.UI.HudModel), "mSavedCurrentSim");
                    Sims3.UI.Hud.PushInteractionErrorCode res = Sims3.UI.Hud.PushInteractionErrorCode.NoError;
                    try
                    {
                        HpfqSet(hud, typeof(Sims3.Gameplay.UI.HudModel), "mSavedCurrentSim", sHpfqSim);  // the button acts for this resident once
                        HpfqAs(sHpfqSim.LotHome, delegate { res = hud.PushGoHome(); });
                    }
                    finally { HpfqSet(hud, typeof(Sims3.Gameplay.UI.HudModel), "mSavedCurrentSim", was); }
                    bool helmOrder = sHpfqSim.InteractionQueue.HasInteractionOfType(Helm.ReturnToPort.Singleton);
                    bool sails = sHpfqHouse.IsAutopiloting;
                    // Taken back in the same tick: nobody walks to the helm, and EA's autopilot worker finds an empty list and ends.
                    sHpfqSim.InteractionQueue.CancelAllInteractions();
                    System.Collections.IList routes = HpfqGet(sHpfqHouse, typeof(Houseboat), "mAutopilotRoutes") as System.Collections.IList;
                    if (routes != null) routes.Clear();
                    if (helmOrder == sails) throw new McpException("autopilothome_force: answer " + res + ", order to the helm " + helmOrder + ", order to the autopilot " + sails);
                    sHpfqBug = helmOrder;
                    sHpfqWhat = "SIMULATED, the Home button at sea with the autopilot upgrade: answer " + res + ", a Sim is sent to the helm " + helmOrder + ", the autopilot has the order home " + sails;
                    break;
                }
                case "autopilotreach":
                {
                    string point;
                    Vector3 at = HpfqShutPoint(out point);
                    GameObjectHit hit = new GameObjectHit(GameObjectHitType.WaterSea);
                    hit.mPoint = at;
                    InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(Helm.CruiseHere.Singleton, Terrain.Singleton), sHpfqSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected, hit, null, false);  // as the pie menu makes them
                    GreyedOutTooltipCallback why = null;
                    HpfqTestFn test = (HpfqTestFn)HpfqFn(typeof(HpfqTestFn), null, typeof(Helm), "SharedCruiseHereTerrainTests");
                    InteractionTestResult res = InteractionTestResult.Def_TestFailed;
                    HpfqAs(sHpfqHouse.GetHouseboatLot(), delegate { res = test(ref p, ref why, at); });
                    sHpfqBug = res == InteractionTestResult.Pass;
                    sHpfqWhat = "SIMULATED, a cruise order to a place the houseboat cannot reach, " + point + ": " + (sHpfqBug ? "offered" : "greyed out, text " + (why != null ? why() : "none"));
                    break;
                }
                case "hbleavenotice":
                {
                    // SIMULATED: for this call the resident is at the ladder, on no lot, with an empty swimming posture of the ocean; all put back below.
                    Sim s = sHpfqSim;
                    System.Collections.IDictionary rest = (System.Collections.IDictionary)HpfqFixes("HbpAsPlayer").DeclaringType.GetField("sHbpRest", kHpfqAll).GetValue(null);
                    Vector3 pos = s.Position;
                    object posture = HpfqGet(s, typeof(Sim), "mPosture");
                    object swim = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(SwimmingInPool));
                    HpfqSet(swim, typeof(SwimmingInPool), "mContainer", Ocean.Singleton);
                    try
                    {
                        HpfqFixes("HbpAsPlayer").Invoke(null, new object[] { s.Household });
                        rest.Remove(sHpfqHouse.ObjectId.Value);  // the other arm's stop is not a leg of this trip
                        s.SetPosition(sHpfqHouse.GetPositionOfSlot(Slot.RoutingSlot_0));
                        HpfqSet(s, typeof(Sim), "mPosture", swim);
                        HpfqAs(null, delegate
                        {
                            HpfqStatus(Houseboat.Status.Routing);  // the step every departure takes
                            HpfqStatus(Houseboat.Status.StationaryAtSea);
                            HpfqStatus(Houseboat.Status.Routing);  // a second leg of the same trip: no second notice
                            HpfqStatus(Houseboat.Status.StationaryAtSea);
                        });
                    }
                    finally
                    {
                        HpfqSet(s, typeof(Sim), "mPosture", posture);
                        s.SetPosition(pos);
                        rest.Remove(sHpfqHouse.ObjectId.Value);
                        HpfqFixes("HbpAsPlayer").Invoke(null, new object[] { null });
                    }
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
                sHpfqWhat = "SIMULATED, the houseboat begins to sail (two legs) while a resident counts as swimming beside it: notices " + shown;
            }
            bug = sHpfqBug;
            return sHpfqWhat;
        }

        static void HpfqUndo()
        {
            if (sHpfqSim != null && !sHpfqSim.HasBeenDestroyed) sHpfqSim.InteractionQueue.CancelAllInteractions();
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
