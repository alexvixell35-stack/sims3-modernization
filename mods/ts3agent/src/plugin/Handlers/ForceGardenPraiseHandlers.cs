using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for docs/12564. ops:
    //   setup    a living plant on the played home (one is planted if there is none), a townsperson outdoors there
    //   bare     the same townsperson outdoors on another home, one without a plant
    //   run      the topic EA gives a guest who arrives outdoors, then EA's test of "Compliment Garden" with the selected Sim as host
    //   control  the same with a resident of the home without a plant: false in both arms
    //   undo     townsperson back, planted plant gone
    // An object is found by EA's searches a moment after it was made, so the reading is a step of its own.
    // Lines: "gardenpraise force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", "gardenpraise control, switch off|on: ...; verdict: OK|WRONG".
    public static partial class Handlers
    {
        const int kFgpWould = 120553;
        const string kFgpTopic = "Compliment Garden";
        static Sim sFgpGuest, sFgpBareHost;
        static Plant sFgpPlant;

        static void RegisterForceGardenPraise() { Dispatcher.Register("gardenpraise_force", ForceGardenPraise); }

        static object ForceGardenPraise(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "run");
            if (op == "undo") { FgpUndo(); r["undone"] = true; return r; }
            Sim host = PlumbBob.SelectedActor;
            if (host == null || host.LotHome == null || host.LotHome.IsWorldLot) throw new McpException("setup: no selected Sim with a home");
            if (op == "setup" || op == "bare")
            {
                try { r["line"] = op == "setup" ? FgpGarden(host) : FgpBare(host.LotHome); }
                catch (Exception) { FgpUndo(); throw; }
                return r;
            }
            if (op != "run" && op != "control") throw new McpException("op: setup | bare | run | control | undo");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFgpWould + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            bool control = op == "control";
            if (control) host = sFgpBareHost;
            if (sFgpGuest == null || sFgpGuest.HasBeenDestroyed || host == null || host.HasBeenDestroyed) throw new McpException("setup: op setup" + (control ? " and op bare" : "") + " first");
            Lot lot = host.LotHome;
            int alive = FgpAlive(lot);
            bool there = sFgpGuest.LotCurrent == lot && LotManager.RoomIdIsOutside(sFgpGuest.RoomId);
            if (!there || (control ? lot.CountObjects<Plant>() != 0 : alive == 0)) throw new McpException("setup: guest outdoors on the lot " + there + ", living plants " + alive);

            int would = c[kFgpWould], fix = c[kFgpWould + 1], err = c[kFgpWould + 2];
            bool own, praise;
            SocialComponent sc = sFgpGuest.SocialComponent;
            ActiveTopic topic = sc.GetActiveTopic(kFgpTopic);
            bool had = topic != null;
            try
            {
                if (!had)
                {
                    ActiveTopic.AddToSim(sFgpGuest, kFgpTopic, sFgpGuest, sFgpGuest);  // as VisitSituation does for a guest who is outdoors
                    topic = sc.GetActiveTopic(kFgpTopic);
                }
                if (topic == null) throw new McpException("setup: the guest did not get the topic");
                own = topic.Parameter == sFgpGuest.SimDescription;
                GreyedOutTooltipCallback tip = null;
                praise = SocialTest.TestComplimentGarden(sFgpGuest, host, topic, false, ref tip);
            }
            finally { if (!had && topic != null) sc.RemoveEventTopic(topic); }
            would = c[kFgpWould] - would; fix = c[kFgpWould + 1] - fix; err = c[kFgpWould + 2] - err;
            bool on = ModOn("gardenpraise") == true;
            string tail = ": guest outdoors, living plants " + alive + ", topic names the guest " + own + ", can praise " + praise + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: ";
            if (control) r["line"] = "gardenpraise control, switch " + (on ? "on" : "off") + tail + (own && !praise && would == 0 && fix == 0 && err == 0 ? "OK" : "WRONG");
            else r["line"] = "gardenpraise force (switch " + (on ? "on" : "off") + ")" + tail
                + (!own || err != 0 ? "NOBUG" : !on && !praise && would == 1 && fix == 0 ? "BROKEN" : on && praise && would == 0 && fix == 1 ? "FIXED" : "NOBUG");
            return r;
        }

        static int FgpAlive(Lot lot)
        {
            int n = 0;
            foreach (Plant p in lot.GetObjects<Plant>()) if (p != null && !p.HasBeenDestroyed && p.Alive) n++;
            return n;
        }

        static string FgpGarden(Sim host)
        {
            Lot home = host.LotHome;
            if (sFgpGuest == null)
            {
                Sim s = FbonTownies(1, false)[0];
                if (s.LotHome == home) throw new McpException("setup: the townsperson lives with the selected Sim");
                sFgpGuest = s;
            }
            int before = FgpAlive(home);
            if (before == 0 && sFgpPlant == null) FgpPlant(home, host);
            FgpStand(home);
            return "gardenpraise setup: living plants before " + before + ", planted " + (sFgpPlant != null) + ", guest placed outdoors on the played home";
        }

        static void FgpPlant(Lot lot, Sim gardener)
        {
            IngredientData data;
            if (!IngredientData.NameToDataMap.TryGetValue("Tomato", out data)) throw new McpException("setup: no tomato in the game");
            Soil soil = Soil.Create(false);
            if (soil == null) throw new McpException("setup: no soil");
            Ingredient seed = null;
            try
            {
                TstgPlace(soil, lot);
                soil.AddToWorld();
                soil.SetOwnerLot(lot);
                soil.SetPlanted();
                seed = Ingredient.Create(data, Quality.Neutral, true, PlayerDisclosure.Exposed);
                if (seed != null) sFgpPlant = Plant.CreatePlantFromSeed(seed, soil, gardener);
                if (sFgpPlant == null) throw new McpException("setup: no plant from the seed");
            }
            catch (Exception)
            {
                if (sFgpPlant == null) { if (seed != null) seed.Destroy(); soil.Destroy(); }
                throw;
            }
        }

        static string FgpBare(Lot home)
        {
            if (sFgpGuest == null) throw new McpException("setup: op setup first");
            string last = "none has no plant";
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || !s.IsHuman || s == sFgpGuest) continue;
                Lot lot = s.LotHome;
                if (lot == null || lot.IsWorldLot || lot == home || lot == sFgpGuest.LotHome || lot.CountObjects<Plant>() != 0) continue;
                try { FgpStand(lot); }
                catch (McpException e) { last = e.Message; continue; }
                sFgpBareHost = s;
                return "gardenpraise bare: guest placed outdoors on a home without a plant";
            }
            throw new McpException("setup: no other home for the control (" + last + ")");
        }

        static void FgpStand(Lot lot)
        {
            TstgHold(sFgpGuest, false);
            TstgPlace(sFgpGuest, lot);
        }

        static void FgpUndo()
        {
            if (sFgpGuest != null && !sFgpGuest.HasBeenDestroyed)
            {
                VisitSituation v = VisitSituation.FindVisitSituationInvolvingGuest(sFgpGuest);
                if (v != null) v.Exit();  // begun by standing on the lot
            }
            TstgBack();
            if (sFgpPlant != null && !sFgpPlant.HasBeenDestroyed) sFgpPlant.Destroy();  // takes its soil and seed with it
            sFgpPlant = null; sFgpGuest = null; sFgpBareHost = null;
        }
    }
}
