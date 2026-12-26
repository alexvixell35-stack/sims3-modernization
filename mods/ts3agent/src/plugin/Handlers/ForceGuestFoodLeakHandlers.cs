using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for ts3fixes guestfoodleak (docs/2543, repro guestfoodleak-force). Builds the party-guest food trip the way
    // EA's HouseParty.PushComeToParty does when ShouldGuestBringFood rolls true (Recipe.GetListOfKnownGroupMeals(guest, 10),
    // Recipe.CreateRandomFood(..., true): a finished group meal out of the world, kept only by TakeFoodToLot.Definition), queues
    // it on an NPC guest and cancels it at once with EA's InteractionQueue.RemoveInteractionByRef, before TakeFoodToLot.Run
    // (the only code that puts the food down or destroys it). EA then calls Cleanup only, so the meal stays out of the world.
    // guestfoodleak_force {op: "setup", sim?}: pick an NPC guest (teen or older human, not selectable, not of the active
    //   household; ShouldGuestBringFood's rule) and note the counters.
    // {op: "trigger"}: make the meal, queue the trip, cancel it.
    // {op: "read"}: line "guestfoodleak force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas; then
    //   destroys a meal the off arm leaked, so nothing stays behind.
    public static partial class Handlers
    {
        static void RegisterForceGuestFoodLeak() { Dispatcher.Register("guestfoodleak_force", ForceGuestFoodLeak); }

        static Sim sGfGuest;
        static GameObject sGfFood;
        static bool sGfQueued, sGfRemoved;
        static int[] sGfBase;
        static readonly int[] kGfSlots = { 14180, 13425, 13427, 13426 };   // would, fixed, errors, kept
        static readonly string[] kGfNames = { "would", "fixed", "errors", "kept" };

        static int[] GfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kGfSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kGfSlots[i] ? c[kGfSlots[i]] : 0;
            return r;
        }

        static bool GfQueued(Sim g, InteractionInstance ii)
        {
            foreach (InteractionInstance o in g.InteractionQueue.InteractionList) if (o == ii) return true;
            return false;
        }

        static object ForceGuestFoodLeak(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim g = a.Has("sim") ? Util.FindSim(a, "sim") : null;
                if (g == null)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || !s.IsHuman || s.InteractionQueue == null) continue;
                        if (s.SimDescription == null || s.SimDescription.ChildOrBelow || s.Household == Household.ActiveHousehold) continue;
                        g = s;
                        break;
                    }
                if (g == null || g.IsSelectable || g.SimDescription.ChildOrBelow)
                    throw new McpException("guestfoodleak_force setup: no NPC guest in the world (teen or older human, not selectable, not of the active household)");
                sGfGuest = g;
                sGfFood = null;
                sGfQueued = sGfRemoved = false;
                sGfBase = GfCounters();
                r["guest"] = "found";
                return r;
            }
            if (sGfGuest == null || sGfBase == null) throw new McpException("guestfoodleak_force: run op setup first");
            if (op == "trigger")
            {
                Sim g = sGfGuest;
                if (g.HasBeenDestroyed || g.InteractionQueue == null) throw new McpException("guestfoodleak_force trigger: the guest left the world");
                List<Recipe> meals = Recipe.GetListOfKnownGroupMeals(g, 10);
                IFoodContainer food = Recipe.CreateRandomFood(g, meals, true);
                sGfFood = food as GameObject;
                if (sGfFood == null) throw new McpException("guestfoodleak_force trigger: CreateRandomFood made no group meal (" + meals.Count + " recipes)");
                Lot target = LotManager.ActiveLot ?? g.LotHome;
                if (target == null) throw new McpException("guestfoodleak_force trigger: no party lot (no active lot)");
                TakeFoodToLot.Definition d = new TakeFoodToLot.Definition(food, null);
                InteractionInstance ii = d.CreateInstance(target, g, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                sGfQueued = g.InteractionQueue.Add(ii) && GfQueued(g, ii);
                if (!sGfQueued)
                {
                    sGfFood.Destroy();
                    throw new McpException("guestfoodleak_force trigger: the queue refused the TakeFoodToLot trip");
                }
                g.InteractionQueue.RemoveInteractionByRef(ii);   // cancelled before Run: EA calls Cleanup only
                sGfRemoved = !GfQueued(g, ii);
                r["guest"] = "found";
                r["food"] = sGfFood.GetType().Name;
                r["queued"] = sGfQueued;
                r["removed"] = sGfRemoved;
                return r;
            }
            if (op != "read") throw new McpException("guestfoodleak_force: op setup|trigger|read");
            if (sGfFood == null) throw new McpException("guestfoodleak_force read: run op trigger first");
            bool on = ModOn("guestfoodleak") == true;
            bool destroyed = sGfFood.HasBeenDestroyed;
            // InWorld stays true for an object made at Vector3.OutOfWorld (only RemoveFromWorld clears it): its position decides
            Vector3 p = destroyed ? Vector3.OutOfWorld : sGfFood.Position;
            bool placed = !destroyed && sGfFood.InWorld && (Math.Abs(p.x - Vector3.OutOfWorld.x) > 1f || Math.Abs(p.z - Vector3.OutOfWorld.z) > 1f);
            string where = destroyed ? "gone" : "InWorld " + sGfFood.InWorld + " at " + (int)p.x + "/" + (int)p.y + "/" + (int)p.z;
            bool leaked = !destroyed && !placed && !sGfFood.InInventory && sGfFood.Parent == null;
            int[] now = GfCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                r[kGfNames[i]] = now[i] - sGfBase[i];
                deltas += (i > 0 ? ", " : "") + kGfNames[i] + " " + kGfSlots[i] + "+" + (now[i] - sGfBase[i]);
            }
            string verdict = !sGfRemoved ? "NOBUG" : leaked ? "BROKEN" : destroyed ? "FIXED" : "NOBUG";
            r["line"] = "guestfoodleak force (switch " + (on ? "on" : "off") + "): trip queued " + sGfQueued
                + ", cancelled before Run " + sGfRemoved + ", meal destroyed " + destroyed + ", meal left out of the world " + leaked + " (" + where + "); " + deltas + "; verdict: " + verdict;
            if (leaked) { try { sGfFood.Destroy(); r["leftover_destroyed"] = true; } catch (Exception e) { r["leftover_error"] = e.Message; } }
            return r;
        }
    }
}
