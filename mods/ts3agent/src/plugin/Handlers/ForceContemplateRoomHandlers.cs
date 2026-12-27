using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // contemplateroom_force (repro contemplateroom-force, docs/2430): ContemplateSomethingAutonomous+Definition.Test passes for a
    // Genius Sim whenever any other GameObject is within GeniusTraitContemplateDistance, even when none of Terrain.Contemplate's
    // candidates (CanBeRepossessed, not a Jig) is in the Sim's room, so autonomy picks a Contemplate whose every plan fails.
    //   {op: "setup"}   the active Sim (Genius added when missing, removed by undo) and an outdoor spot of its current lot
    //                   (residential or a venue, as EA's Test asks) with at least one other object within EA's distance and
    //                   no candidate in the spot's room: the same predicate as the fix (ContemplateRoom.cs CtrSameRoom).
    //   {op: "trigger"} in one call: the Sim's interactions cancelled, the Sim set down on the spot, the counters taken, EA's
    //                   Definition.Test(sim, lot, autonomous: true) called once through a bind-ok delegate (the hooked
    //                   body), the counters taken again.
    //   {op: "read"}    line "contemplateroom force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's deltas.
    //                   BROKEN = EA's true kept and would up; FIXED = the test refused (false) and fixed (12960 or 12961) up.
    //                   The active Sim is a household Sim: the on arm needs contemplateroomhh too.
    //   {op: "undo"}    the Sim back to its first spot, Genius removed when setup added it.
    public static partial class Handlers
    {
        const int kCtfNpc = 12960, kCtfHh = 12961, kCtfWould = 12962, kCtfErr = 12963;
        delegate bool CtfTestFn(Sim a, Lot target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        static Sim sCtfSim;
        static bool sCtfAddedGenius;
        static TraitNames sCtfDroppedTrait;  // a visible trait set aside so Genius fits a full trait list; put back at undo
        static bool sCtfDropped;
        static Vector3 sCtfHome, sCtfSpot;
        static int sCtfSpotRoom;
        static string sCtfFacts;
        static int[] sCtfBase, sCtfAfter;

        static void RegisterForceContemplateRoom() { Dispatcher.Register("contemplateroom_force", ForceContemplateRoom); }

        static int[] CtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCtfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without ContemplateRoom.cs counters)");
            return c;
        }

        // the fix's predicate at a spot: other objects within EA's distance, and how many of Run's candidates share the spot's room
        static void CtfScan(Sim sim, Vector3 p, int room, out int others, out int sameRoom)
        {
            others = 0; sameRoom = 0;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(p, TraitTuning.GeniusTraitContemplateDistance))
            {
                if (o == null || o == sim) continue;
                others++;
                if (o.RoomId == room && !(o is Jig) && o.CanBeRepossessed(false)) sameRoom++;
            }
        }

        static object ForceContemplateRoom(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                bool moved = false, removed = false;
                if (sCtfSim != null && !sCtfSim.HasBeenDestroyed)
                {
                    if (sCtfAfter != null) { sCtfSim.SetPosition(sCtfHome); moved = true; }
                    if (sCtfAddedGenius && sCtfSim.TraitManager != null) { sCtfSim.TraitManager.RemoveElement(TraitNames.Genius); removed = !sCtfSim.TraitManager.HasElement(TraitNames.Genius); }
                    if (sCtfDropped && sCtfSim.TraitManager != null) u["trait_restored"] = sCtfSim.TraitManager.AddElement(sCtfDroppedTrait);
                }
                sCtfAddedGenius = false; sCtfDropped = false; sCtfAfter = null;
                u["moved_back"] = moved; u["genius_removed"] = removed;
                return u;
            }
            if (op == "setup")
            {
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.HasBeenDestroyed || !sim.InWorld || sim.TraitManager == null) throw new McpException("contemplateroom_force: no active Sim in the world");
                Lot lot = sim.LotCurrent;
                if (lot == null || lot.IsWorldLot || !(lot.IsResidentialLot || lot.GetMetaAutonomyVenueType() != MetaAutonomyVenueType.None))
                    throw new McpException("contemplateroom_force: the active Sim is not on a residential or venue lot (EA's Test refuses there)");
                sCtfSim = sim; sCtfHome = sim.Position; sCtfBase = null; sCtfAfter = null; sCtfFacts = null;
                sCtfAddedGenius = false; sCtfDropped = false;
                if (!sim.TraitManager.HasElement(TraitNames.Genius))
                {
                    if (!sim.TraitManager.AddElement(TraitNames.Genius))
                    {
                        // a full trait list refuses Genius: set one visible, non-reward trait aside (put back at undo) and retry
                        foreach (Trait t in new List<Trait>(sim.TraitManager.List))
                        {
                            if (t == null || !t.IsVisible || t.IsReward || t.Guid == TraitNames.Genius) continue;
                            sCtfDroppedTrait = t.Guid; sim.TraitManager.RemoveElement(t.Guid); sCtfDropped = !sim.TraitManager.HasElement(t.Guid);
                            break;
                        }
                        if (!sCtfDropped || !sim.TraitManager.AddElement(TraitNames.Genius))
                        {
                            if (sCtfDropped) sim.TraitManager.AddElement(sCtfDroppedTrait);
                            sCtfDropped = false;
                            throw new McpException("contemplateroom_force: the game refused the Genius trait (also with one trait set aside)");
                        }
                    }
                    sCtfAddedGenius = true;
                }
                bool found = false; int tried = 0, others = 0, same = 0;
                for (int r = 2; r <= 24 && !found; r++)
                    for (int k = 0; k < 16 && !found; k++)
                    {
                        double ang = k * Math.PI / 8.0;
                        Vector3 p = new Vector3(sCtfHome.x + (float)(Math.Cos(ang) * r), 0f, sCtfHome.z + (float)(Math.Sin(ang) * r));
                        p.y = World.GetTerrainHeight(p.x, p.z);
                        if (LotManager.GetLotAtPoint(p) != lot) continue;
                        int room = World.GetRoomId(p);
                        if (room != 0) continue;  // outdoors only: the reported case is a Sim outside with the candidates indoors
                        tried++;
                        CtfScan(sim, p, room, out others, out same);
                        if (others >= 1 && same == 0) { found = true; sCtfSpot = p; sCtfSpotRoom = room; }
                    }
                if (!found) throw new McpException("contemplateroom_force: no outdoor spot of " + lot.Name + " with an object near and no candidate in its room (" + tried + " spots tried)");
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["lot"] = lot.Name; r0["genius_added"] = sCtfAddedGenius; r0["trait_set_aside"] = sCtfDropped ? sCtfDroppedTrait.ToString() : "none";
                r0["spot"] = sCtfSpot.x.ToString("F1") + "," + sCtfSpot.z.ToString("F1"); r0["objects_near"] = others; r0["spots_tried"] = tried;
                return r0;
            }
            if (sCtfSim == null || sCtfSim.HasBeenDestroyed) throw new McpException("contemplateroom_force: run op setup first");
            if (op == "trigger")
            {
                Type t = typeof(Terrain).Assembly.GetType("Sims3.Gameplay.Core.ContemplateSomethingAutonomous");
                Type def = t == null ? null : t.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo single = t == null ? null : t.GetField("Singleton", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                object inst = single == null ? null : single.GetValue(null);
                MethodInfo test = def == null ? null : def.GetMethod("Test", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null,
                    new Type[] { typeof(Sim), typeof(Lot), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
                if (inst == null || test == null) throw new McpException("contemplateroom_force: ContemplateSomethingAutonomous+Definition.Test or its Singleton not found");
                CtfTestFn fn = (CtfTestFn)Delegate.CreateDelegate(typeof(CtfTestFn), inst, test);  // bind-ok: the Definition's own (DeclaredOnly) concrete override; Invoke on the swapped body throws TargetException
                if (sCtfSim.InteractionQueue != null) sCtfSim.InteractionQueue.CancelAllInteractions();
                sCtfSim.SetPosition(sCtfSpot);
                int others, same;
                CtfScan(sCtfSim, sCtfSim.Position, sCtfSim.RoomId, out others, out same);
                GreyedOutTooltipCallback cb = null;
                sCtfBase = (int[])CtfCounters().Clone();
                bool res = fn(sCtfSim, sCtfSim.LotCurrent, true, ref cb);
                sCtfAfter = (int[])CtfCounters().Clone();
                sCtfFacts = "lot " + (sCtfSim.LotCurrent == null ? "?" : sCtfSim.LotCurrent.Name) + ", Sim room " + sCtfSim.RoomId + " (spot room " + sCtfSpotRoom + "), objects near "
                    + others + ", candidates in the room " + same + ", test returned " + res;
                Dictionary<string, object> tr = Util.Obj();
                tr["facts"] = sCtfFacts; tr["test"] = res;
                return tr;
            }
            if (op != "read") throw new McpException("contemplateroom_force: op setup|trigger|read|undo");
            if (sCtfAfter == null) throw new McpException("contemplateroom_force: run op trigger before read");
            int would = sCtfAfter[kCtfWould] - sCtfBase[kCtfWould], err = sCtfAfter[kCtfErr] - sCtfBase[kCtfErr];
            int fixd = sCtfAfter[kCtfNpc] - sCtfBase[kCtfNpc] + sCtfAfter[kCtfHh] - sCtfBase[kCtfHh];
            bool? on = ModOn("contemplateroom");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res2 = Util.Obj();
            res2["line"] = "contemplateroom force (switch " + (on == true ? "on" : "off") + "): " + sCtfSim.FullName + ", " + sCtfFacts
                + "; case seen and EA's true kept " + would + ", fix refused " + fixd + ", errors " + err + "; verdict: " + verdict;
            res2["would_" + kCtfWould] = would; res2["fixed_" + kCtfNpc + "_" + kCtfHh] = fixd; res2["errors_" + kCtfErr] = err;
            return res2;
        }
    }
}
