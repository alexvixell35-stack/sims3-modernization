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
using Sims3.Gameplay.Pools;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/9903 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // One NPC at home walks in from the garden in swimwear; op undo gives him his clothes back and puts him where he was.
    public static partial class Handlers
    {
        static void RegisterForceSwimIndoors()
        {
            Dispatcher.Register("swimindoors_force", delegate (Args a) { return FsiRun(a, 0); });
        }

        static readonly string[] kFsiSwitch = { "swimindoors" };
        static readonly int[] kFsiWould = { 86060 };
        const BindingFlags kFsiAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsiBase;
        static bool sFsiSet;
        static Sim sFsiSim;
        static Vector3 sFsiAt, sFsiTo;
        static OutfitCategories sFsiCat;
        static int sFsiIndex;
        static bool sFsiMoved;

        static object FsiGet(object o, Type t, string f) { return t == null ? null : t.GetField(f, kFsiAll).GetValue(o); }

        // an ordinary NPC at home without an indoor pool, and a place inside: beside a piece of furniture in a room
        static void FsiFind()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.SimDescription.AssignedRole != null || s.Parent != null || s.IsSleeping
                    || s.LotHome == null || s.LotCurrent != s.LotHome || s.LotHome.IsHouseboatLot() || s.LotHome.CountObjects<Pool>() > 0 || s.HasTrait(TraitNames.Inappropriate) || s.HasTrait(TraitNames.Insane) || s.SimDescription.IsMermaid
                    || s.OccultManager.DisallowClothesChange() || s.BuffManager.DisallowClothesChange() || (s.Occupation != null && s.Occupation.IsAtWork)) continue;
                foreach (GameObject o in s.LotHome.GetObjects<GameObject>())
                {
                    if (o is Sim || o.IsOutside || o.Level != 0 || o.RoomId == 0 || !(o is Sims3.Gameplay.Objects.Seating.ChairDining || o is Sims3.Gameplay.Objects.Beds.Bed)) continue;
                    Vector3 to = o.PositionOnFloor, f = Vector3.UnitZ;
                    if (!GlobalFunctions.FindGoodLocationNearby(s, ref to, ref f) || World.IsPositionOutside(to) || !s.CreateRoute().PlanToPoint(to).Succeeded()) continue;
                    sFsiSim = s; sFsiTo = to;
                    return;
                }
            }
            throw new McpException("no ordinary NPC at home with a furnished room");
        }

        static object FsiRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsiSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsiUndo(); sFsiSet = true; FsiSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsiSet; FsiUndo(); return r; }
            if (!sFsiSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 86062) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsiBase = (int[])c.Clone(); FsiTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsiBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsiWould[part];
            int would = c[ws] - sFsiBase[ws], fixd = c[ws + 1] - sFsiBase[ws + 1], err = c[ws + 2] - sFsiBase[ws + 2];
            bool bug;
            string detail = FsiRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsiSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsiSwitch[part];
            switch (sw)
            {
                case "swimindoors":
                {
                    FsiFind();
                    sFsiSim.InteractionQueue.CancelAllInteractions();
                    sFsiCat = sFsiSim.CurrentOutfitCategory; sFsiIndex = sFsiSim.CurrentOutfitIndex; sFsiAt = sFsiSim.Position; sFsiMoved = true;
                    Dictionary<ulong, DateAndTime> done = FsiGet(null, FindType("Ts3Fixes.Fixes"), "sSwiDone") as Dictionary<ulong, DateAndTime>;
                    if (done != null) done.Remove(sFsiSim.SimDescription.SimDescriptionId);  // the arm before counts as another day
                    Dictionary<ulong, DateAndTime> other = FsiGet(null, FindType("Ts3Fixes.Fixes"), "sSwiOther") as Dictionary<ulong, DateAndTime>;
                    if (other != null) other[sFsiSim.SimDescription.SimDescriptionId] = SimClock.CurrentTime();
                    Vector3 yard = sFsiSim.LotCurrent.GetRandomPosition(false, true, TerrainType.LotTerrain | TerrainType.LotFloor, 0);
                    if (yard == Vector3.Invalid) throw new McpException("swimindoors_force: found no free place in the garden; run setup again");
                    sFsiSim.SetPosition(yard);
                    sFsiSim.Autonomy.IncrementAutonomyDisabled();
                    break;
                }
            }
        }

        static void FsiTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsiSwitch[part];
            switch (sw)
            {
                case "swimindoors":
                {
                    bool out1 = sFsiSim.IsOutside;
                    if (!out1 || !sFsiSim.CreateRoute().PlanToPoint(sFsiTo).Succeeded())
                    {
                        Vector3 yard = sFsiSim.LotCurrent.GetRandomPosition(false, true, TerrainType.LotTerrain | TerrainType.LotFloor, 0);
                        if (yard != Vector3.Invalid) sFsiSim.SetPosition(yard);
                        throw new McpException("swimindoors_force: he does not stand outside with a way in yet (outside " + out1 + ")");
                    }
                    sFsiSim.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.Force, OutfitCategories.Swimwear);
                    if (sFsiSim.CurrentOutfitCategory != OutfitCategories.Swimwear) throw new McpException("swimindoors_force: he has no swimwear");
                    InteractionInstance ii = Terrain.GoHere.GetSingleton(sFsiSim, sFsiTo).CreateInstance(Terrain.Singleton, sFsiSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    ((Terrain.GoHere)ii).SetDestination(sFsiTo, false);
                    SetClickHit(ii, sFsiTo);
                    sFsiSim.InteractionQueue.Add(ii);
                    break;
                }
            }
        }

        static string FsiRead(int part, out bool bug)
        {
            if (sFsiSim.IsOutside) throw new McpException("swimindoors_force: he is still outside, in " + sFsiSim.CurrentOutfitCategory);
            OutfitCategories now = sFsiSim.CurrentOutfitCategory;
            bug = now == OutfitCategories.Swimwear;
            return "a Sim comes in from the garden in swimwear: he wears " + now + ", inside " + !sFsiSim.IsOutside;
        }

        static void FsiUndo()
        {
            if (sFsiMoved && sFsiSim != null && !sFsiSim.HasBeenDestroyed)
            {
                sFsiSim.InteractionQueue.CancelAllInteractions();
                sFsiSim.Autonomy.DecrementAutonomyDisabled();
                sFsiSim.SwitchToOutfitWithoutSpin(sFsiCat, sFsiIndex);
                sFsiSim.SetPosition(sFsiAt);
            }
            sFsiMoved = false; sFsiSim = null;
            sFsiSet = false; sFsiBase = null;
        }
    }
}
