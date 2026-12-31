using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // ghostpool_force (docs/2286): the home lot has a Pool object that stands for no pool, next to a real one (EA's Bridgeport, "Air Spray").
    //   {op: "ask"}   gives one of the household the pool lounger bought before, puts the Sim next to the other object, and
    //                 orders EA's "Relax" on the lounger, as a player does
    //   {op: "look"}  is the Sim in the water?
    public static partial class Handlers
    {
        static Sim sGploSim;
        static PoolLounger sGploRaft;
        static Vector3 sGploAt;
        static string sGploDid;   // what the Sim did since the order
        static bool sGploSwam;
        static int sGploOrder;

        static void RegisterForceGhostPool() { Dispatcher.Register("ghostpool_force", GploRun); }

        static bool GploDry(Pool p) { return p.GetType() == typeof(Pool) && p.PoolPortalComponent.GetNumLanes() == 0; }

        // a Sim who swam can be out again at the next look: note every change for the two sim hours after the order
        static void GploWatch()
        {
            int order = ++sGploOrder; string last = null; sGploDid = ""; sGploSwam = false;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                for (int n = 0; n < 450 && order == sGploOrder; n++)
                {
                    sGploSwam |= sGploSim.Posture is SwimmingInPool || sGploSim.Posture is PoolLounger.RelaxingPosture;
                    InteractionInstance i = sGploSim.CurrentInteraction;
                    string now = (i == null ? "nothing" : i.GetType().Name) + "/" + (sGploSim.Posture == null ? "no posture" : sGploSim.Posture.GetType().Name);
                    if (now != last && sGploDid.Length < 600) sGploDid += (last == null ? "" : ", ") + now + " at " + sGploSim.Position;
                    last = now;
                    Simulator.Sleep(10);
                }
            }));
        }

        static object GploRun(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            Lot home = Util.ActiveSim().LotHome;
            if (a.Str("op", "look") == "look")
            {
                if (sGploSim == null) throw new McpException("ghostpool_force: op ask first");
                r["line"] = "Relax on a pool lounger (switch " + (ModOn("ghostpool") == true ? "on" : "off") + "): " + sGploSim.FullName
                    + (sGploSwam ? " got into the pool; verdict: FIXED" : " never went in; verdict: BROKEN");
                r["did"] = sGploDid;
                return r;
            }
            Pool wet = null, dry = null;
            foreach (Pool p in home.GetObjects<Pool>()) { if (GploDry(p)) dry = p; else wet = p; }
            r["pool objects at home"] = home.GetObjects<Pool>().Length + ", pools the engine knows " + World.GetPoolRooms(home.LotId).Length + ", object without a pool " + (dry == null ? "none" : "at " + dry.Position);
            if (wet == null) throw new McpException("ghostpool_force: no real pool at home");
            if (sGploSim == null)
            {
                if (dry == null) throw new McpException("ghostpool_force: no object without a pool at home");
                PoolLounger[] rafts = home.GetObjects<PoolLounger>();
                if (rafts.Length == 0) throw new McpException("ghostpool_force: no pool lounger bought");
                // one of the household: a lounger given to anybody else in town is gone within seconds. The save's active Sim wears a skinny dipper's towel
                foreach (Sim s in Household.ActiveHousehold.Sims) if (s.SimDescription.TeenOrAbove && s.CurrentOutfitCategory != OutfitCategories.SkinnyDippingTowel) sGploSim = s;
                if (sGploSim == null) throw new McpException("ghostpool_force: nobody at home can swim");
                sGploRaft = rafts[0];
                if (!sGploSim.Inventory.TryToAdd(sGploRaft)) throw new McpException("ghostpool_force: the lounger does not fit");
                Vector3 fwd;
                World.FindGoodLocationParams spot = new World.FindGoodLocationParams(dry.Position);
                spot.RequiredRoomID = 0;   // outside
                if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocation(sGploSim, spot, out sGploAt, out fwd) || (sGploAt - dry.Position).LengthSqr() >= (sGploAt - wet.Position).LengthSqr()) sGploAt = Vector3.Zero;
                if (sGploAt == Vector3.Zero) throw new McpException("ghostpool_force: no free spot next to it");
            }
            if (sGploSim.LotCurrent != home || (sGploSim.Position - sGploAt).LengthSqr() > 1f)
            {
                sGploSim.InteractionQueue.CancelAllInteractions();
                sGploSim.SetPosition(sGploAt);
                throw new McpException("ghostpool_force: " + sGploSim.FullName + " is not counted on the lot yet");   // the game does that on its next tick
            }
            sGploSim.InteractionQueue.CancelAllInteractions();
            sGploSim.ClearExitReasons();
            sGploSim.GreetSimOnLot(home);
            Pool near = Sims3.Gameplay.GlobalFunctions.GetClosestObject<Pool>(sGploSim, false, true, null, null);
            r["nearest pool for EA"] = near == null ? "none" : near == dry ? "the object without a pool" : "the real pool";
            // EA's own definition, not the Singleton: mods put their own action there
            InteractionDefinition relax = (InteractionDefinition)Activator.CreateInstance(typeof(PoolLounger).GetNestedType("EnterRelaxing", BindingFlags.Public | BindingFlags.NonPublic).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic), true);
            InteractionInstance i = relax.CreateInstance(sGploRaft, sGploSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            string no = ForceHelp.Refused(i);
            if (no != null || !sGploSim.InteractionQueue.AddNext(i)) throw new McpException("ghostpool_force: " + sGploSim.FullName + " cannot be sent yet: " + no + (sGploRaft.HasBeenDestroyed ? "; the lounger is gone" : ""));
            GploWatch();
            r["sent"] = sGploSim.FullName + " from " + sGploAt;
            return r;
        }
    }
}
