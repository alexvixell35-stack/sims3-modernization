using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Fixes
{
    // sprinklerbasement (tuning kSprinklerBasement, default off; docs/745). Player report: a sprinkler in a basement room sprays
    // the soil bed, but the plants wilt. EA's Sprinkler.SetPuddles sends each sprayed tile to PlacePuddleIfSprayable, which walks
    // from the tile's level down to level 0 and, on every level in the sprinkler's own LightBlocking room, calls
    // ISprinklable.OnSprinkled (Soil: plant WaterLevel 100; Fire: put out) and sets a puddle on the first solid floor
    // [verified IL: `ldloc.0; ldc.i4.0; bge` loop head, the loop starts at loc.mLevel]. A basement tile has mLevel < 0, so the loop
    // never runs: nothing in a basement is watered, no basement fire is put out, no puddle appears there. EA's intent is plain from
    // the room test against the sprinkler's own room. The auto-water upgrade (TurnOnUpgradedSprinkler -> TurnOnSprinkler ->
    // ProcessSprinklerCallback -> SpawnPuddles) and the debug Add/Remove Puddles take the same path.
    // Fix, switch on: after EA's body, a tile below ground gets the same walk on the levels EA skipped (down to min(0, level),
    // i.e. its own level): same room test, same OnSprinkled calls, same puddle rule (a basement level is never terrain, so
    // EA's `b != 0 || terrain` part is always true there). Spray range and water amounts are EA's. Not a household behaviour (no hh
    // switch): it acts on objects, the same for every lot.
    // Counters: [8060] basement tiles walked (on) / [8061] would (off) / [8062] sprinklables sprinkled below ground /
    // [8063] of which soil (plants watered) / [8064] puddles set or cleared below ground / [8065] errors. 8066-8069 spare.
    public static partial class Fixes
    {
        public class SprinklerBasementHook
        {
            public void PlaceHook(ulong lotID, LotLocation loc, Vector3 pos, bool set, short startingRoomId)
            {
                PlaceOrig(lotID, loc, pos, set, startingRoomId);
                if (loc.mLevel >= 0) return;  // EA's walk covered it: the common case, no switch lookup
                SpbBelow(lotID, loc, set, startingRoomId);
            }
            public void PlaceOrig(ulong lotID, LotLocation loc, Vector3 pos, bool set, short startingRoomId) { } // receives EA's original header
        }

        static void ApplySprinklerBasement()
        {
            if (!Instantiator.kSprinklerBasement) return;  // swapped only when on at load
            Patch(typeof(Sprinkler), "PlacePuddleIfSprayable", new Type[] { typeof(ulong), typeof(LotLocation), typeof(Vector3), typeof(bool), typeof(short) },
                typeof(SprinklerBasementHook), "PlaceHook", "PlaceOrig");
        }

        // The levels EA's loop skipped for a tile below ground, with EA's own body.
        static void SpbBelow(ulong lotID, LotLocation loc, bool set, short startingRoomId)
        {
            int[] c = PatchCounters();
            int d = SprinklerBasementCore.Decide(ShortcutOn("sprinklerbasement"), loc.mLevel);
            if (d == SprinklerBasementCore.kWould) { c[8061]++; return; }
            if (d != SprinklerBasementCore.kRun) return;
            c[8060]++;
            try
            {
                foreach (int b in SprinklerBasementCore.Levels(loc.mLevel))
                {
                    LotLocation l = new LotLocation(loc.mX, loc.mZ, (sbyte)b, 0);
                    if (World.GetRoomId(lotID, l, eRoomDefinition.LightBlocking) != startingRoomId) continue;
                    foreach (ObjectGuid g in World.GetObjects(lotID, l))
                    {
                        ISprinklable s = g.ObjectFromId<ISprinklable>();
                        if (s == null) continue;
                        s.OnSprinkled();
                        c[8062]++;
                        if (s is Soil) c[8063]++;
                    }
                    if (World.HasSolidFloor(lotID, l))
                    {
                        if (PuddleManager.IsValidPuddleLocation(lotID, l)) { World.SetPuddle(lotID, l, set); c[8064]++; }
                        break;
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                c[8065]++;
                ShortcutLog("sprinklerbasement: error " + e.GetType().Name + ": " + e.Message);
            }
        }

        // Agent check (repro sprinkler-basement). One start and one read per arm and level:
        //   "off L-1" | "on L-1" | "off L0" | "on L0": sets the switch and starts a task of its own (a short stack: the first run,
        //   s2430, called EA's sprinkler path from inside the agent's reflect_call and hit the interpreter's stack depth limit) that
        //   finds an interior tile of a room on that level of a lot with a basement (the active household's first), puts a catalog
        //   sprinkler there and a planted soil one tile over (same room), sets the plant's water to 10, runs EA's TurnOnSprinkler +
        //   ProcessSprinklerCallback (the alarm's own call) + TurnOffSprinkler + SetPuddles(false), reads the water and removes
        //   what it placed.
        //   "result": that task's answer, "sprinklerbasement L<level> <arm>: WATERED|DRY ...", or the stage it failed in.
        static string sSpbResult = "not run", sSpbStage = "";

        public static string SprinklerBasementCheck(string what)
        {
            if (what == "result") return sSpbResult;
            string[] w = what.Split(' ');
            if (w.Length != 2 || (w[0] != "on" && w[0] != "off") || !w[1].StartsWith("L")) return "usage: on|off L-1|L0|result";
            int level = int.Parse(w[1].Substring(1));
            string arm = w[0];
            SwTable();
            sSwitches["sprinklerbasement"] = arm == "on";
            SwitchesChanged();
            sSpbResult = "running L" + level + " " + arm;
            sSpbStage = "start";
            Simulator.AddObject(new LoopTask(delegate
            {
                try { sSpbResult = SpbRun(level, arm); }
                catch (Exception e)
                {
                    string t = e.ToString();
                    sSpbResult = "sprinklerbasement L" + level + " " + arm + ": FAILED at " + sSpbStage + ": " + (t.Length > 1500 ? t.Substring(0, 1500) : t);
                }
            }));
            return "started L" + level + " " + arm;
        }

        static string SpbRun(int level, string armName)
        {
            string[] w = { armName };
            sSpbStage = "lot";
            Lot lot = SpbLot();
            if (lot == null) return "sprinklerbasement L" + level + " " + w[0] + ": NO LOT (no lot with a basement)";
            int tx, tz;
            sSpbStage = "tile";
            if (!SpbTile(lot, level, out tx, out tz)) return "sprinklerbasement L" + level + " " + w[0] + ": NO TILE (no free interior room tile on " + lot.Name + ")";
            int[] c = PatchCounters();
            int c0 = c[8060], c1 = c[8061], c3 = c[8063], c4 = c[8064];
            Sprinkler spr = null;
            Soil soil = null;
            Plant plant = null;
            IGameObject seed = null;
            try
            {
                Vector3 ps = Vector3.Zero, pp = Vector3.Zero;
                World.GetWorldPosition(lot.LotId, new LotLocation(tx, tz, (sbyte)level, 0), ref ps);
                World.GetWorldPosition(lot.LotId, new LotLocation(tx + 1, tz, (sbyte)level, 0), ref pp);
                sSpbStage = "sprinkler";
                spr = SpbSprinkler(ps, level);
                if (spr == null) return "sprinklerbasement L" + level + " " + w[0] + ": NO SPRINKLER (none in the catalog)";
                sSpbStage = "plant";
                seed = PlantHelper.CreateRandomPlantable(PlantRarity.Common, Quality.Neutral, true, PlayerDisclosure.Exposed);
                soil = GlobalFunctions.CreateObject("GardenSoil", pp, level, Vector3.UnitZ) as Soil;
                if (seed == null || soil == null) return "sprinklerbasement L" + level + " " + w[0] + ": NO PLANT (seed " + (seed != null) + ", soil " + (soil != null) + ")";
                soil.SetPlantDef(PlantHelper.GetPlantDefinition(seed));
                soil.SetPlanted();
                plant = Plant.CreatePlantFromSeed(seed, soil, null);
                if (plant == null) return "sprinklerbasement L" + level + " " + w[0] + ": NO PLANT (CreatePlantFromSeed)";
                plant.WaterLevel = 10f;
                LotLocation sl = LotLocation.Invalid, pl = LotLocation.Invalid;
                World.GetLotLocation(spr.PositionOnFloor, ref sl);
                World.GetLotLocation(soil.Position, ref pl);
                short sr = World.GetRoomId(lot.LotId, sl, eRoomDefinition.LightBlocking), pr = World.GetRoomId(lot.LotId, pl, eRoomDefinition.LightBlocking);
                sSpbStage = "turn on";
                spr.TurnOnSprinkler();
                sSpbStage = "spray";
                spr.ProcessSprinklerCallback();
                float after = plant.WaterLevel;
                sSpbStage = "turn off";
                spr.TurnOffSprinkler();
                sSpbStage = "puddles off";
                spr.SetPuddles(false);
                bool watered = after >= 99f;
                return "sprinklerbasement L" + level + " " + w[0] + ": " + (watered ? "WATERED" : "DRY") + " water 10 -> " + after
                    + "; lot " + lot.Name + " tile " + tx + "," + tz + "; sprinkler L" + sl.mLevel + " room " + sr + ", soil L" + pl.mLevel + " room " + pr
                    + "; tiles walked +" + (c[8060] - c0) + ", would +" + (c[8061] - c1) + ", soil +" + (c[8063] - c3) + ", puddles +" + (c[8064] - c4) + ", errors " + c[8065];
            }
            finally
            {
                sSpbStage += " (cleanup)";
                if (plant != null) plant.Destroy();
                if (soil != null) soil.Destroy();
                if (spr != null) spr.Destroy();
                if (seed != null) seed.Destroy();
            }
        }

        static Lot SpbLot()
        {
            Household hh = Household.ActiveHousehold;
            if (hh != null && hh.LotHome != null && hh.LotHome.HasBasement) return hh.LotHome;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.HasBasement) return l;
            return null;
        }

        // A tile whose 3 x 4 block (x-1..x+2, z-1..z+1) lies in one room with a room id, with nothing on (x,z) and (x+1,z).
        static bool SpbTile(Lot lot, int level, out int tx, out int tz)
        {
            Corners k = lot.Corners;
            Vector2 o = k.GetVector2Corner(Corner.Origin);
            int nx = (int)(k.GetVector2Corner(Corner.XAxis) - o).Length(), nz = (int)(k.GetVector2Corner(Corner.YAxis) - o).Length();
            for (int x = 1; x + 2 < nx; x++)
                for (int z = 1; z + 1 < nz; z++)
                {
                    short r = World.GetRoomId(lot.LotId, new LotLocation(x, z, (sbyte)level, 0), eRoomDefinition.LightBlocking);
                    if (r <= 0) continue;
                    bool ok = true;
                    for (int dx = -1; ok && dx <= 2; dx++)
                        for (int dz = -1; ok && dz <= 1; dz++)
                            ok = World.GetRoomId(lot.LotId, new LotLocation(x + dx, z + dz, (sbyte)level, 0), eRoomDefinition.LightBlocking) == r;
                    if (!ok) continue;
                    if (World.GetObjects(lot.LotId, new LotLocation(x, z, (sbyte)level, 0)).Length != 0) continue;
                    if (World.GetObjects(lot.LotId, new LotLocation(x + 1, z, (sbyte)level, 0)).Length != 0) continue;
                    tx = x; tz = z;
                    return true;
                }
            tx = tz = -1;
            return false;
        }

        static Sprinkler SpbSprinkler(Vector3 pos, int level)
        {
            foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                if (p == null) continue;
                string n = p.ObjectInstanceName;
                if (n == null || n.ToLowerInvariant().IndexOf("sprinkler") < 0) continue;
                IGameObject g = GlobalFunctions.CreateObject(p.ProductResourceKey, pos, level, Vector3.UnitZ);
                Sprinkler s = g as Sprinkler;
                if (s != null) return s;
                if (g != null) g.Destroy();
            }
            return null;
        }
    }
}
