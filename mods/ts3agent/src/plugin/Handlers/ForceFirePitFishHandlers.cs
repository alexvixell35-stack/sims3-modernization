using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12262 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Test Sims are NPCs.
    // firepitfish: EA's own skewer and clean-up, with the fish taken out of an inventory the way Roast does it. No Sim sits down and eats.
    // petbathhere: EA's own menu entry for a tub placed where the NPC is; nobody is bathed.
    public static partial class Handlers
    {
        static void RegisterForceFirePitFish()
        {
            Dispatcher.Register("firepitfish_force", delegate (Args a) { return FfptRun(a, 0); });
            Dispatcher.Register("petbathhere_force", delegate (Args a) { return FfptRun(a, 1); });
        }

        static readonly string[] kFfptSwitch = { "firepitfish", "petbathhere" };
        static readonly int[] kFfptWould = { 115523, 115526 };
        const BindingFlags kFfptAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFfptBase;
        static bool sFfptSet, sFfptBad;
        static readonly List<FirePit.Skewer> sFfptSkewers = new List<FirePit.Skewer>();
        static Fish[] sFfptFish;
        static string sFfptLine;
        static Sim sFfptSim, sFfptCat, sFfptDog;
        static readonly List<GameObject> sFfptMade = new List<GameObject>();

        // An adult human NPC on a lot; away: not on his own, and with no pet at home.
        static Sim FfptPick(bool away)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && s.Household != null && !s.Household.IsSpecialHousehold && s.LotHome != null && s.Parent == null
                    && (!away || s.LotCurrent != s.LotHome && s.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Cat) && s.LotHome.GetPetsCount() == 0)) return s;
            throw new McpException(away ? "setup: no NPC away from a home without pets" : "setup: no adult NPC on a lot");
        }

        static GameObject FfptReal(Type t, string hint)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!t.IsInstanceOfType(o)) { o.Destroy(); continue; }
                sFfptMade.Add(o);
                return o;
            }
            throw new McpException("setup: no " + t.Name + " in the catalogue (pack missing?)");
        }

        static Sim FfptPet(CASAgeGenderFlags species, Household h, Vector3 pos)
        {
            SimDescription sd = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            if (sd == null) throw new McpException("setup: the game made no " + species + " (Pets not installed?)");
            GeneticsPet.AssignRandomTraits(sd);
            h.Add(sd);
            SpawnedSims().Add(sd.SimDescriptionId);  // remove_sims gets it even when undo is not reached
            Sim s = sd.Instantiate(pos);
            if (s == null) throw new McpException("setup: the " + species + " was not instantiated");
            return s;
        }

        static object FfptRun(Args a, int part)
        {
            RequireLive();
            string sw = kFfptSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FfptUndo(); sFfptSet = true; FfptSetup(part); return r; }
            if (op == "undo") { r["undone"] = sFfptSet; FfptUndo(); return r; }
            if (!sFfptSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115529) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFfptBase = (int[])c.Clone(); sFfptLine = null; sFfptBad = false; if (part == 0) FfptRoast(); else FfptMenu(); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (part == 0 && sFfptFish != null) FfptLook();
            if (sFfptBase == null || sFfptLine == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFfptWould[part];
            int would = c[ws] - sFfptBase[ws], fixd = c[ws + 1] - sFfptBase[ws + 1], err = c[ws + 2] - sFfptBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFfptBad ? "BROKEN" : fixd > 0 && would == 0 && !sFfptBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFfptLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FfptSetup(int part)
        {
            sFfptSim = FfptPick(part == 1);
            if (part == 0) return;
            GameObject tub = FfptReal(typeof(Bathtub), "bathtub");
            World.FindGoodLocationParams at = new World.FindGoodLocationParams(sFfptSim.Position);
            if (!GlobalFunctions.PlaceAtGoodLocation(tub, at, false)) throw new McpException("setup: no room for the tub near the test Sim");
            sFfptCat = FfptPet(CASAgeGenderFlags.Cat, sFfptSim.Household, sFfptSim.LotHome.EntryPoint());
            sFfptDog = FfptPet(CASAgeGenderFlags.LittleDog, sFfptSim.Household, sFfptSim.Position);
        }

        // ---- firepitfish -------------------------------------------------------------------------------------------------------

        // One meal: a fish goes on a skewer and EA's clean-up follows. inHand: the fish comes from the inventory (as in Roast.RunInternal).
        static Fish FfptMeal(FirePit pit, bool inHand, bool roasted, bool backFirst)
        {
            Fish f = Fish.CreateFishOfRandomWeight(FishType.Goldfish);
            if (f == null) throw new McpException("setup: no goldfish");
            sFfptMade.Add(f);
            if (inHand)
            {
                // TryToAdd destroys the item of a Sim nobody plays and still says yes
                if (!sFfptSim.Inventory.TryToAddTemporary(f) || !sFfptSim.Inventory.Contains(f)) throw new McpException("setup: the fish does not fit into the inventory");
                sFfptSim.Inventory.RemoveByForce(f);
                f.AddToWorld();
            }
            else { f.SetPosition(sFfptSim.Position); f.AddToWorld(); }
            FirePit.Skewer s = GlobalFunctions.CreateObjectOutOfWorld("FirePitSkewer") as FirePit.Skewer;
            if (s == null) throw new McpException("setup: no skewer");
            sFfptMade.Add(s);
            if (!s.AddItem(f)) throw new McpException("setup: the skewer has no slot for the fish");
            s.Roasted = roasted;
            if (backFirst) sFfptSim.Inventory.TryToAddTemporary(f);  // EA's own way back when the order ends before the food is roasted
            InteractionInstance i = FirePit.Roast.Singleton.CreateInstance(pit, sFfptSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            typeof(FirePit.Roast).GetField("Skewer", kFfptAll).SetValue(i, s);
            i.Cleanup();
            sFfptSkewers.Add(s);
            return f;
        }

        static void FfptRoast()
        {
            FirePit[] pits = Sims3.Gameplay.Queries.GetObjects<FirePit>();
            FirePit pit = pits.Length > 0 ? pits[0] : (FirePit)FfptReal(typeof(FirePit), "firepit");
            sFfptSkewers.Clear();
            sFfptFish = new Fish[] { FfptMeal(pit, true, true, false), FfptMeal(pit, true, false, true), FfptMeal(pit, false, true, false) };
        }

        // In a later step than the clean-up: the game takes destroyed objects away only at the end of the tick.
        static void FfptLook()
        {
            foreach (FirePit.Skewer s in sFfptSkewers) if (!s.HasBeenDestroyed) throw new McpException("control: EA's clean-up left a skewer");
            Fish eaten = sFfptFish[0], back = sFfptFish[1], down = sFfptFish[2];
            if (back.HasBeenDestroyed || !back.InInventory) throw new McpException("control: the fish that was not roasted is not in the inventory");
            if (down.HasBeenDestroyed) throw new McpException("control: the fish that was put down is gone");
            sFfptBad = !eaten.HasBeenDestroyed;
            sFfptLine = "eaten fish still an object " + sFfptBad + " (at " + (sFfptBad ? "x " + (int)eaten.Position.x : "no place") + "), unroasted fish back True, fish put down kept True";
        }

        // ---- petbathhere -------------------------------------------------------------------------------------------------------

        static void FfptMenu()
        {
            Bathtub tub = null;
            foreach (GameObject o in sFfptMade) if (o is Bathtub) tub = (Bathtub)o;
            if (tub == null || tub.LotCurrent == null || tub.LotCurrent == sFfptSim.LotHome || tub.LotCurrent.IsWorldLot) throw new McpException("setup: the tub is not on a lot away from home");
            if (sFfptCat.LotCurrent != sFfptSim.LotHome) throw new McpException("setup: the cat is not at home");
            if (sFfptDog.LotCurrent != tub.LotCurrent) throw new McpException("setup: the dog is not on the tub's lot");
            List<InteractionObjectPair> got = new List<InteractionObjectPair>();
            Bathtub.BathePet.Singleton.AddInteractions(new InteractionObjectPair(Bathtub.BathePet.Singleton, tub), sFfptSim, got);
            if (got.Count != 1) throw new McpException("setup: the tub has " + got.Count + " bath entries");
            InteractionDefinition d = got[0].InteractionDefinition;
            Sim offered = d.GetType().GetField("PetToBathe", kFfptAll).GetValue(d) as Sim;
            string who = offered == sFfptCat ? "the cat at home" : offered == sFfptDog ? "the dog that is there" : offered == null ? "a list" : "another pet";
            sFfptBad = offered == sFfptCat;
            if (!sFfptBad && offered != sFfptDog) throw new McpException("setup: other pets are about, the tub offers " + who);
            sFfptLine = "a tub away from home offers " + who;
        }

        static void FfptUndo()
        {
            foreach (GameObject o in sFfptMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFfptMade.Clear(); sFfptSkewers.Clear(); sFfptFish = null;
            foreach (Sim p in new Sim[] { sFfptCat, sFfptDog })
            {
                if (p == null) continue;
                SimDescription sd = p.SimDescription;
                if (sd == null || !SpawnedSims().Remove(sd.SimDescriptionId)) continue;
                if (sd.Household != null) sd.Household.Remove(sd);
                sd.Dispose(true, false, true);
            }
            sFfptSim = sFfptCat = sFfptDog = null;
            sFfptSet = false; sFfptBase = null; sFfptLine = null;
        }
    }
}
