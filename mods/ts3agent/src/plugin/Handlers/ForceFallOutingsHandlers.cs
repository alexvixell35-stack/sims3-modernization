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
    // rakeon: a real rake order in a garden with a closed-in corner. treatfar, treatgroup: EA's own situation, asked at the step in question.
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

        // Cannot be reached, and nothing around it either (EA looks for a spot nearby)
        static bool FofShutIn(Sim s, Vector3 p)
        {
            if (FofReach(s, p)) return false;
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                if (FofReach(s, new Vector3(p.x + 3f * (float)Math.Cos(a), p.y, p.z + 3f * (float)Math.Sin(a)))) return false;
            }
            return true;
        }

        static int FofWay(LotLocation a, LotLocation b) { return (a.mX - b.mX) * (a.mX - b.mX) + (a.mZ - b.mZ) * (a.mZ - b.mZ); }

        // A garden with a closed-in corner: leaves beside the Sim, in the corner, and farther away on free ground. All other leaves are put aside.
        static void FofLayout()
        {
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || lot.IsHouseboatLot() || lot.Household == null) continue;
                Sim who = null;
                foreach (Sim s in lot.GetSims()) if (s != null && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.SimDescription.AssignedRole == null && !s.IsSleeping && s.Parent == null) { who = s; break; }
                if (who == null) continue;
                sFofLot = lot.LotId;
                List<LotLocation> free = new List<LotLocation>(), shut = new List<LotLocation>();
                for (int i = 0; i < 40 && (free.Count < 12 || shut.Count == 0); i++)
                {
                    Vector3 p = lot.GetRandomPosition(false, true, TerrainType.LotTerrain, 0);
                    if (p == Vector3.Invalid) continue;
                    LotLocation t = LotLocation.Invalid;
                    if (World.GetLotLocationAtFloor(p, ref t) != sFofLot || t.mRoom != 0 || t.mLevel != 0) continue;
                    if (FofReach(who, p)) free.Add(t); else if (FofShutIn(who, p)) shut.Add(t);
                }
                foreach (LotLocation c in shut)
                    foreach (LotLocation a in free)
                        foreach (LotLocation b in free)
                            if (FofWay(a, c) > 16 && FofWay(a, b) > FofWay(a, c) + 40)
                            {
                                sFofSim = who; sFofFirst = a; sFofShut = c; sFofFar = b;
                                who.InteractionQueue.CancelAllInteractions();
                                sFofWas = who.Position; sFofMoved = true;
                                who.SetPosition(FofPoint(a));
                                foreach (LotLocation t in World.GetLeavesTiles(sFofLot, LotLocation.Invalid)) { sFofLeaves.Add(t); World.SetLeaves(sFofLot, t, false); }
                                World.SetLeaves(sFofLot, a, true); World.SetLeaves(sFofLot, c, true); World.SetLeaves(sFofLot, b, true);
                                return;
                            }
            }
            throw new McpException("rakeon_force: no garden in this town has a closed-in corner and a neighbour at home (run setup again, or take another town)");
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
                    FofLayout();
                    break;
                }
                case "treatfar":
                {
                    Lot home = Household.ActiveHousehold.LotHome;
                    if (home == null) throw new McpException("treatfar_force: the played family has no home");
                    sFofTrip = (TrickOrTreatSituation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(TrickOrTreatSituation));
                    sFofTrip.DestinationLot = home;
                    sFofTrip.VisitedLots = new List<Lot>();
                    float limit = Convert.ToSingle(FofGet(null, typeof(TrickOrTreatSituation), "kTrickOrTreatMaxTravelDistance"));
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
                bool near = World.HasLeaves(sFofLot, sFofFirst), far = World.HasLeaves(sFofLot, sFofFar);
                bug = !near && far;
                return "leaves beside him, in a closed-in corner and farther away: beside him raked " + !near + ", farther away raked " + !far;
            }
            if (part == 1)
            {
                bug = sFofNext == null;
                return "the houses in the street are done (" + sFofTrip.VisitedLots.Count + "): next house " + (sFofNext == null ? "none, they go home" : "at " + (int)Math.Sqrt(sFofNext.GetDistanceToObjectSquared(sFofTrip.DestinationLot)) + " m");
            }
            bug = sFofAt == "ChangeIntoCostumes";
            return "two children changed into costumes and one is taken away: the group is at " + sFofAt;
        }

        static void FofUndo()
        {
            if (sFofSim != null && !sFofSim.HasBeenDestroyed)
            {
                sFofSim.InteractionQueue.CancelAllInteractions();
                if (sFofMoved) sFofSim.SetPosition(sFofWas);
                foreach (LotLocation t in new LotLocation[] { sFofFirst, sFofShut, sFofFar }) World.SetLeaves(sFofLot, t, false);
                foreach (LotLocation t in sFofLeaves) World.SetLeaves(sFofLot, t, true);
            }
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
