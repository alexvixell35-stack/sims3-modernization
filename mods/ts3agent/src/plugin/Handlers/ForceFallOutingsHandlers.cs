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
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // Forced repros for docs/11202 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // rakeon: a real rake order in a garden; some leaves lie in a ring of counters. treatfar, treatgroup: EA's own situation, asked at the step in question.
    public static partial class Handlers
    {
        static void RegisterForceFallOutings()
        {
            Dispatcher.Register("rakeon_force", delegate (Args a) { return FofRun(a, 0); });
            Dispatcher.Register("treatfar_force", delegate (Args a) { return FofRun(a, 1); });
            Dispatcher.Register("treatgroup_force", delegate (Args a) { return FofRun(a, 2); });
        }

        static readonly string[] kFofSwitch = { "rakeon", "treatfar", "treatgroup" };
        static readonly int[] kFofWould = { 99030, 99033, 99036 };
        const BindingFlags kFofAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFofBase;
        static bool sFofSet;
        delegate Lot FofLotFn();
        static Sim sFofSim, sFofKid;
        static Vector3 sFofWas;
        static ulong sFofLot;
        static LotLocation sFofFirst, sFofShut, sFofFar;
        static readonly List<LotLocation> sFofLeaves = new List<LotLocation>();
        static bool sFofMoved;
        static object sFofLimit;
        static TrickOrTreatSituation sFofTrip;
        static Lot sFofNext;
        static string sFofAt;

        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FofPick(params Sim[] not)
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
        static T FofObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFofMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFofMade = new List<GameObject>();
        delegate void FofVoidFn();
        static object FofGet(object o, Type t, string f) { return t.GetField(f, kFofAll).GetValue(o); }
        static void FofSet(object o, Type t, string f, object v) { t.GetField(f, kFofAll).SetValue(o, v); }
        static Delegate FofFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFofAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FofMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFofAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Vector3 FofPoint(LotLocation t) { Vector3 p = Vector3.Invalid; World.GetWorldPosition(sFofLot, t, ref p); return p; }

        static bool FofReach(Sim s, Vector3 p)
        {
            Route r = s.CreateRoute();
            r.DoRouteFail = false;
            return r.PlanToPointRadius(p, 1f).Succeeded();
        }

        static readonly List<GameObject> sFofRing = new List<GameObject>();
        static Lot sFofGround;
        static DateAndTime sFofDrop;

        // EA's own step for the leaves on this tile (LeafPile.Rake.TryPlaceJig, then the walk): could he rake them?
        // place = false: only whether the marker fits on the tile itself, so that EA's search does not move it elsewhere
        static bool FofSpot(Sim s, LotLocation t, bool place)
        {
            GameObject jig = GlobalFunctions.CreateObject("rakeJig", ProductVersion.EP8, Vector3.OutOfWorld, 0, Vector3.UnitZ, null, null) as GameObject;
            if (jig == null) throw new McpException("rakeon_force: no spot marker for raking (Seasons not installed)");
            try
            {
                jig.SetOpacity(0f, 0f); jig.AddToWorld();
                Vector3 at = FofPoint(t), dir = s.ForwardVector;
                if (!GlobalFunctions.FindGoodLocationNearby(jig, new ObjectGuid[] { s.ObjectId }, ref at, ref dir, 0f, place ? GlobalFunctions.FindGoodLocationStrategies.All : GlobalFunctions.FindGoodLocationStrategies.SamePosition, FindGoodLocationBooleans.Routable)) return false;
                if (!place) return true;
                jig.SetPosition(at); jig.SetForward(dir);
                Route r = s.CreateRoute();
                r.DoRouteFail = false;
                r.AddObjectToIgnoreForRoute(jig.ObjectId);
                return r.PlanToSlot(jig, Slot.RoutingSlot_0).Succeeded();
            }
            finally { jig.Destroy(); }
        }

        static double FofWay(LotLocation a, LotLocation b) { return Math.Sqrt((a.mX - b.mX) * (a.mX - b.mX) + (a.mZ - b.mZ) * (a.mZ - b.mZ)); }

        // A ring of kitchen counters, 7 x 7 tiles with free ground inside, around the leaves
        static void FofFence(LotLocation t)
        {
            GameObject of = null;
            foreach (Sims3.Gameplay.Objects.Counters.Counter c in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Counters.Counter>()) if (c != null && !c.HasBeenDestroyed && c.InWorld) { of = c; break; }
            if (of == null) throw new McpException("rakeon_force: no kitchen counter in town to copy");
            Vector3 mid = FofPoint(t);
            for (int x = -3; x <= 3; x++)
                for (int z = -3; z <= 3; z++)
                {
                    if (Math.Abs(x) != 3 && Math.Abs(z) != 3) continue;
                    GameObject g = GlobalFunctions.CreateObject(of.GetResourceKeyForClone(false), World.SnapToFloor(new Vector3(mid.x + x, mid.y, mid.z + z)), 0, Vector3.UnitZ) as GameObject;
                    if (g == null) throw new McpException("rakeon_force: no copy of " + of.GetType().Name);
                    sFofRing.Add(g);
                }
        }

        // Leaves beside the Sim, in a ring of counters, and farther away on free ground. All other leaves are put aside.
        static void FofGarden()
        {
            int lots = 0, few = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || lot.IsHouseboatLot() || lot.Household == null) continue;
                Sim who = null;
                foreach (Sim s in lot.GetSims()) if (s != null && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.SimDescription.AssignedRole == null && !s.IsSleeping && s.Parent == null) { who = s; break; }
                if (who == null) continue;
                lots++;
                sFofLot = lot.LotId;
                List<LotLocation> free = new List<LotLocation>();
                for (int i = 0; i < 60 && free.Count < 20; i++)
                {
                    Vector3 p = lot.GetRandomPosition(false, true, TerrainType.LotTerrain, 0);
                    if (p == Vector3.Invalid) continue;
                    LotLocation t = LotLocation.Invalid;
                    if (World.GetLotLocationAtFloor(p, ref t) != sFofLot || t.mRoom != 0 || t.mLevel != 0 || free.Contains(t)) continue;
                    if (FofSpot(who, t, false) && FofReach(who, FofPoint(t))) free.Add(t);
                }
                if (free.Count < 3) { few++; continue; }
                foreach (LotLocation a in free)
                    foreach (LotLocation c in free)
                        foreach (LotLocation b in free)
                            if (FofWay(a, c) >= 7 && FofWay(a, b) >= FofWay(a, c) + 5 && FofWay(b, c) >= 7)
                            {
                                sFofSim = who; sFofFirst = a; sFofShut = c; sFofFar = b;
                                who.InteractionQueue.CancelAllInteractions();
                                sFofWas = who.Position; sFofMoved = true;
                                who.SetPosition(FofPoint(a));
                                sFofGround = lot; sFofDrop = lot.NextLeavesUpdateTime;
                                lot.NextLeavesUpdateTime = SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 48f);  // else EA drops or takes away leaves meanwhile
                                foreach (LotLocation t in World.GetLeavesTiles(sFofLot, LotLocation.Invalid)) { sFofLeaves.Add(t); World.SetLeaves(sFofLot, t, false); }
                                World.SetLeaves(sFofLot, c, true); World.SetLeaves(sFofLot, b, true);
                                FofFence(c);
                                return;
                            }
            }
            throw new McpException("rakeon_force: no garden with three free tiles far enough apart and a neighbour at home (" + lots + " lots with a neighbour, " + few + " of them with fewer than three free tiles)");
        }

        // Is it as planned? The nearest leaves are those in the ring, he cannot get to them, but to the ones farther away.
        static void FofGardenCheck()
        {
            LotLocation next = LeafPile.Rake.GetClosestLeafPuddle(sFofLot, sFofFirst);
            bool shut = !FofSpot(sFofSim, sFofShut, true), far = FofSpot(sFofSim, sFofFar, true);
            if (next != sFofShut || !shut || !far)
            {
                int inWorld = 0, open = 0;  // a counter that stands there leaves no room for a second one
                foreach (GameObject g in sFofRing)
                {
                    if (g.InWorld) inWorld++;
                    Vector3 p = g.Position, dir = Vector3.UnitZ;
                    if (GlobalFunctions.FindGoodLocationNearby(sFofRing[0], new ObjectGuid[0], ref p, ref dir, 0f, GlobalFunctions.FindGoodLocationStrategies.SamePosition, FindGoodLocationBooleans.None)) open++;
                }
                Route way = sFofSim.CreateRoute();
                way.DoRouteFail = false;
                string plan = way.PlanToPointRadius(FofPoint(sFofShut), 1f).mType + " " + way.GetDistanceRemaining().ToString("0.0") + " m from " + (sFofSim.Position - FofPoint(sFofShut)).Length().ToString("0.0") + " m; counters in the world " + inWorld + ", places open " + open;
                throw new McpException("rakeon_force: leaves in the ring there " + World.HasLeaves(sFofLot, sFofShut) + " and the nearest " + (next == sFofShut) + ", out of his reach " + shut + " (counters " + sFofRing.Count
                    + ", the spot in the ring is free " + FofSpot(sFofSim, sFofShut, false) + "); leaves farther away there " + World.HasLeaves(sFofLot, sFofFar) + ", in his reach " + far + "; way into the ring: " + plan);
            }
        }

        static object FofRun(Args a, int part)
        {
            RequireLive();
            string sw = kFofSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FofUndo(); sFofSet = true; FofSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFofSet; FofUndo(); return r; }
            if (!sFofSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 99038) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFofBase = (int[])c.Clone(); FofTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFofBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFofWould[part];
            int would = c[ws] - sFofBase[ws], fixd = c[ws + 1] - sFofBase[ws + 1], err = c[ws + 2] - sFofBase[ws + 2];
            bool bug;
            string detail = FofRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FofSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFofSwitch[part];
            switch (sw)
            {
                case "rakeon":
                {
                    FofGarden();
                    break;
                }
                case "treatfar":
                {
                    // a mod can have raised the limit until no house is out of reach: then EA's own value counts for the test
                    object mod = FofGet(null, typeof(TrickOrTreatSituation), "kTrickOrTreatMaxTravelDistance");
                    if (Convert.ToInt32(mod) > 4000) { if (sFofLimit == null) sFofLimit = mod; FofSet(null, typeof(TrickOrTreatSituation), "kTrickOrTreatMaxTravelDistance", 4000); }
                    float limit = Convert.ToSingle(FofGet(null, typeof(TrickOrTreatSituation), "kTrickOrTreatMaxTravelDistance")), most = 0f;
                    Lot home = null;
                    foreach (Lot at in LotManager.AllLots)
                        foreach (Lot l in LotManager.AllLots)
                        {
                            if (!l.IsResidentialLot || l.Household == null || l == Household.ActiveHousehold.LotHome || at.IsWorldLot) continue;
                            float way = l.GetDistanceToObjectSquared(at);
                            if (way > limit && way > most) { most = way; home = at; }
                        }
                    if (home == null) throw new McpException("treatfar_force: no house in this town is farther away than the limit of " + Math.Sqrt(limit) + " m");
                    sFofTrip = (TrickOrTreatSituation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(TrickOrTreatSituation));
                    sFofTrip.DestinationLot = home;
                    sFofTrip.VisitedLots = new List<Lot>();
                    sFofTrip.IsNPC = false;
                    foreach (Lot l in LotManager.AllLots) if (l.IsResidentialLot && l.Household != null && l.GetDistanceToObjectSquared(home) <= limit) sFofTrip.VisitedLots.Add(l);  // the street is done
                    break;
                }
                case "treatgroup":
                {
                    List<Sim> kids = new List<Sim>();
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (kids.Count < 2 && s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.IsNPC && (s.SimDescription.Child || s.SimDescription.Teen) && s.LotHome != null && s.LotCurrent != null && s.GetSituationOfType<TrickOrTreatSituation>() == null) kids.Add(s);
                    if (kids.Count < 2) throw new McpException("treatgroup_force: fewer than two NPC children or teens in this town");
                    sFofKid = kids[1];
                    sFofTrip = TrickOrTreatSituation.Create(kids, kids[1].LotHome, null);
                    if (sFofTrip.DestinationLot == null) throw new McpException("treatgroup_force: no other family to visit");
                    break;
                }
            }
        }

        static void FofTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFofSwitch[part];
            switch (sw)
            {
                case "rakeon":
                {
                    FofGardenCheck();
                    World.SetLeaves(sFofLot, sFofFirst, true);
                    LeafPile.Rake rake = LeafPile.Rake.Singleton.CreateInstance(Terrain.Singleton, sFofSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as LeafPile.Rake;
                    rake.Hit = new GameObjectHit(GameObjectHitType.LotTerrain);
                    rake.Hit.mPoint = FofPoint(sFofFirst);
                    sFofSim.InteractionQueue.Add(rake);
                    break;
                }
                case "treatfar":
                {
                    sFofNext = ((FofLotFn)FofFn(typeof(FofLotFn), sFofTrip, typeof(TrickOrTreatSituation), "GetNextLot"))();
                    break;
                }
                case "treatgroup":
                {
                    Situation step = sFofTrip.Child;
                    FieldInfo ready = step.GetType().GetField("SimsChanged", kFofAll);
                    if (ready == null) throw new McpException("treatgroup_force: the group is not changing clothes, but at " + step.GetType().Name);
                    List<Sim> l = (List<Sim>)ready.GetValue(step);
                    Sim gone = sFofTrip.TrickOrTreaters[0] == sFofKid ? sFofTrip.TrickOrTreaters[1] : sFofTrip.TrickOrTreaters[0];
                    l.Clear();
                    l.Add(sFofKid);
                    l.Add(gone);  // both have changed; one is taken away in the same moment, before the group sets out
                    sFofTrip.NotifyParticipantDeleted(gone);
                    gone.InteractionQueue.CancelAllInteractions();
                    sFofAt = sFofTrip.Child == null ? "nothing" : sFofTrip.Child.GetType().Name;
                    break;
                }
            }
        }

        static string FofRead(int part, out bool bug)
        {
            if (part == 0)
            {
                if (sFofSim.InteractionQueue.HasInteractionOfType(LeafPile.Rake.Singleton)) throw new McpException("rakeon_force: he is still raking");
                bool near = World.HasLeaves(sFofLot, sFofFirst), far = World.HasLeaves(sFofLot, sFofFar);
                bug = !near && far;
                return "leaves beside him, in a ring of counters and farther away: beside him raked " + !near + ", in the ring raked " + !World.HasLeaves(sFofLot, sFofShut) + ", farther away raked " + !far;
            }
            if (part == 1)
            {
                bug = sFofNext == null;
                return "the houses in the street are done (" + sFofTrip.VisitedLots.Count + ", limit " + FofGet(null, typeof(TrickOrTreatSituation), "kTrickOrTreatMaxTravelDistance") + (sFofTrip.IsNPC ? ", an NPC trip" : "") + "): next house " + (sFofNext == null ? "none, they go home" : "at " + (int)Math.Sqrt(sFofNext.GetDistanceToObjectSquared(sFofTrip.DestinationLot)) + " m");
            }
            bug = sFofAt == "ChangeIntoCostumes";
            return "two children changed into costumes and one is taken away: the group is at " + sFofAt;
        }

        static void FofUndo()
        {
            if (sFofLimit != null) FofSet(null, typeof(TrickOrTreatSituation), "kTrickOrTreatMaxTravelDistance", sFofLimit);
            sFofLimit = null;
            if (sFofSim != null && !sFofSim.HasBeenDestroyed)
            {
                sFofSim.InteractionQueue.CancelAllInteractions();
                if (sFofMoved) sFofSim.SetPosition(sFofWas);
                foreach (LotLocation t in new LotLocation[] { sFofFirst, sFofShut, sFofFar }) World.SetLeaves(sFofLot, t, false);
                foreach (LotLocation t in sFofLeaves) World.SetLeaves(sFofLot, t, true);
            }
            foreach (GameObject g in sFofRing) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFofRing.Clear();
            if (sFofGround != null) { sFofGround.NextLeavesUpdateTime = sFofDrop; sFofGround = null; }
            sFofLeaves.Clear(); sFofMoved = false; sFofSim = null;
            if (sFofKid != null)
            {
                if (sFofTrip != null) sFofTrip.Exit();
                if (!sFofKid.HasBeenDestroyed) sFofKid.InteractionQueue.CancelAllInteractions();
                sFofKid = null;
            }
            sFofTrip = null; sFofNext = null; sFofAt = null;
            sFofSet = false; sFofBase = null;
        }
    }
}
