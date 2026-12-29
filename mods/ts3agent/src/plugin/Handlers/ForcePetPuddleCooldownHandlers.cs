using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // petpuddlecooldown_force (repro petpuddlecooldown-force, docs/1024). A puddle a pet cannot reach, and what autonomy does after two tries.
    //   {op: "run", at: "x,y,z"}  a real puddle at that point of the pet's home lot. A cat or dog of the played household goes to drink from it
    //                             twice, as its own idea. EA's scoring call for the next offer of the same thing is asked before and after.
    //   {op: "read"}              BROKEN = the offer still scores after two failed routes, FIXED = it scores 0
    public static partial class Handlers
    {
        static Dictionary<string, object> sPpc;

        static void RegisterForcePetPuddleCooldown() { Dispatcher.Register("petpuddlecooldown_force", ForcePetPuddleCooldown); }

        static float PpcScore(InteractionDefinition offer, Sim pet)
        {
            pet.Motives.SetValue(CommodityKind.Hunger, -80f);  // the offer scores by hunger
            return new InteractionObjectPair(offer, pet).TestAndCalculateScore(pet.Autonomy, AutonomySearchType.Autonomy, InteractionFlags.Autonomous);
        }

        static string PpcWhy(InteractionDefinition offer, Sim pet, Vector3 at)
        {
            GreyedOutTooltipCallback tip = null;
            InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair(offer, pet), pet, new InteractionPriority(InteractionPriorityLevel.Autonomous),
                AutonomySearchType.Autonomy, InteractionFlags.Autonomous, new GameObjectHit(GameObjectHitType.Object), null, false);
            return "test " + offer.Test(ref ip, ref tip) + ", puddles on the lot " + Terrain.SplashInPuddle.GetNonRainPuddlesOnLot(pet.LotCurrent.LotId).Count + ", this one valid "
                + Terrain.SplashInPuddle.IsPuddleValid(at, true, false) + ", hunger " + pet.Motives.GetValue(CommodityKind.Hunger) + ", posture " + pet.Posture.GetType().Name + ", lot " + pet.LotCurrent.LotId.ToString("X") + ", at " + pet.Position;
        }

        // the game takes an outdoor puddle away again within some ticks: put it back until the test is over
        static bool sPpcWet;
        static void PpcKeepWet(ulong lot, LotLocation loc)
        {
            sPpcWet = true;
            RunAsync("petpuddlecooldown_force puddle", delegate
            {
                while (sPpcWet) { if (!World.HasPuddle(lot, loc)) World.SetPuddle(lot, loc, true); Simulator.Sleep(0u); }
                World.SetPuddle(lot, loc, false);
            });
        }

        static object ForcePetPuddleCooldown(Args a)
        {
            RequireLive();
            if (a.Str("op", "read") == "run")
            {
                if (sPpc != null && !sPpc.ContainsKey("done")) throw new McpException("still running");
                string[] p = a.Str("at").Split(',');
                System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
                Vector3 at = new Vector3(float.Parse(p[0], inv), float.Parse(p[1], inv), float.Parse(p[2], inv));
                Dictionary<string, object> r = sPpc = Util.Obj();
                RunAsync("petpuddlecooldown_force", delegate
                {
                    Sim pet = null;
                    LotLocation loc = LotLocation.Invalid;
                    ulong lot = 0;
                    bool off = false;
                    float food = 0f;
                    try
                    {
                        foreach (Sim s in Household.ActiveHousehold.AllActors) if (s != null && (s.IsCat || s.IsADogSpecies) && s.SimDescription.AdultOrAbove) { pet = s; break; }
                        if (pet == null) throw new McpException("setup: no cat or dog in the played household");
                        r["pet"] = pet.FullName;
                        lot = World.GetLotLocation(at, ref loc);
                        if (lot != pet.Household.LotHome.LotId) throw new McpException("setup: the point is not on the home lot");
                        PpcKeepWet(lot, loc);
                        if (!WaitReady(delegate { return World.HasPuddle(lot, loc); }, 300)) throw new McpException("setup: no puddle at the point");
                        FieldInfo f = typeof(Sim).GetNestedType("DrinkPuddle", BindingFlags.NonPublic).GetField("Singleton", BindingFlags.Public | BindingFlags.Static);
                        InteractionDefinition offer = (InteractionDefinition)f.GetValue(null);
                        pet.Autonomy.IncrementAutonomyDisabled(); off = true;
                        food = pet.Motives.GetValue(CommodityKind.Hunger);
                        pet.InteractionQueue.CancelAllInteractions();
                        if (!WaitReady(delegate { return pet.InteractionQueue.Count == 0; }, 3000)) throw new McpException("setup: the pet stays busy");
                        if (pet.LotCurrent == null || pet.LotCurrent.LotId != lot) throw new McpException("setup: the pet is not at home");
                        float before = PpcScore(offer, pet);
                        r["score before"] = before;
                        if (before <= 0f) throw new McpException("setup: the offer scores nothing before the test: " + PpcWhy(offer, pet, at));
                        int failed = 0;
                        for (int k = 1; failed < 2; k++)
                        {
                            if (k > 6) throw new McpException("setup: fewer than two failed routes in six tries");
                            pet.ClearExitReasons();  // CancelAllInteractions leaves one behind, and the next try ends at once
                            GameObjectHit hit = new GameObjectHit(GameObjectHitType.LotTerrain);
                            hit.mPoint = at;
                            InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair(Terrain.DrinkPuddle.Singleton, Terrain.Singleton), pet,
                                new InteractionPriority(InteractionPriorityLevel.Autonomous), AutonomySearchType.Autonomy, InteractionFlags.Autonomous, hit, null, false);
                            InteractionInstance go = Terrain.DrinkPuddle.Singleton.CreateInstanceFromParameters(ref ip);
                            if (go == null || !pet.InteractionQueue.Add(go)) throw new McpException("setup: the queue refused try " + k);
                            if (!WaitReady(delegate { return !pet.InteractionQueue.HasInteraction(go); }, 6000)) throw new McpException("try " + k + " did not end");
                            r["try " + k] = "ended, exit reason " + pet.ExitReason;
                            if (pet.HasExitReason(ExitReason.RouteFailed)) failed++;
                            if ((pet.Position - at).Length() < 3f) throw new McpException("setup: the pet got there");
                        }
                        // EA blocks a target for one sim-minute after a failed route, for everybody
                        Simulator.Sleep((uint)SimClock.ConvertToTicks(5f, TimeUnit.Minutes));
                        float after = PpcScore(offer, pet);
                        string why = PpcWhy(offer, pet, at);
                        r["score after two failed tries"] = after;
                        r["then"] = why;
                        if (!why.StartsWith("test Pass")) throw new McpException("setup: EA's own test refuses the offer: " + why);
                        r["ok"] = after <= 0f;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    if (off) { pet.Motives.SetValue(CommodityKind.Hunger, food); pet.Autonomy.DecrementAutonomyDisabled(); }
                    sPpcWet = false;
                    r["done"] = true;
                });
                return "started";
            }
            if (sPpc == null) throw new McpException("not started");
            if (!sPpc.ContainsKey("done")) throw new McpException("still running");
            if (sPpc.ContainsKey("error")) throw new McpException((string)sPpc["error"]);
            Dictionary<string, object> o = Util.Obj();
            foreach (KeyValuePair<string, object> k in sPpc) if (k.Key != "ok" && k.Key != "done") o[k.Key] = k.Value;
            o["line"] = "petpuddlecooldown force (switch " + (ModOn("autonomyfailcooldownimm") == true ? "on" : "off") + "); verdict: " + ((bool)sPpc["ok"] ? "FIXED" : "BROKEN");
            return o;
        }
    }
}
