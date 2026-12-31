using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Fixes
{
    // Basement sweep (docs/728): EA code that assumes floor levels are 0 and up. Two fixes, both default off, not household
    // behaviour (they act on lots and objects, the same for every lot), so no hh switch:
    //
    // randposbasement (tuning kRandPosBasement): Lot.GetRandomPosition with no floor list picks among EA's static list
    // sRandomLevels = 0..4, so a random inside spot never lands in a basement (rodent / fire / flood scenarios, firefighter
    // job, cat hunting, minor pets, toys, spirits, party spots, ...). EA's intent is "any floor of the lot": the list holds every
    // floor EA thought of. Switch on, a call that allows inside spots and gives no floor list gets EA's 0..4 plus the lot's
    // basement levels (lowest display level .. -1); EA's own body does the pick. A basement point that is not inside a room
    // (an "outside" tile below ground) is never returned: the call is redone with EA's own list.
    // Counters: [8090] calls given basement levels (on) / [8091] would (off) / [8092] basement points returned /
    // [8093] basement "outside" points refused (redone with EA's list).
    //
    // sprinklersnowshelter (tuning kSprinklerSnowShelter): Sprinkler.TurnOnUpgradedSprinkler (the 5 am auto-water alarm) does
    // nothing while any snow lies, for a sprinkler in a greenhouse or basement too. EA's shelter rule for plants
    // (Plant.UpdateSeasonalState: greenhouse, or not outside and under a roof or floor) keeps those plants growing in winter,
    // so they wilt. Switch on, after EA's body: a sheltered auto-water sprinkler that EA left off under snow is turned on the
    // way EA does it (TurnOnSprinkler, AutoTurnedOn so the 8 am alarm turns it off). Outdoor sprinklers keep EA's skip.
    // Counters: [8094] sheltered sprinklers turned on under snow (on) / [8095] would (off) / [8096] outdoor ones left off
    // (EA's skip) / [8097] errors. 8098-8099 spare.
    //
    // basementgreet / basementgreethh (tunings kBasementGreet / kBasementGreetHh, docs/748): EA's Sim.RoomChanged greets a
    // visitor who walks inside a residential lot it does not own (GreetSimOnLot: the household counts as greeted there, allowed
    // rooms recalculated) only when `Level >= 0`. A visitor who comes in through a basement door (walk-out basement, sunken
    // entry) stays ungreeted, kept out of the house's other rooms, until it reaches level 0. Switch on, after EA's body (the
    // single Sim.RoomChanged swap is AptLeave's AlRoomHook, which calls BgAfter): EA's own test with the level part read as
    // "level 0 and up, or a basement level of this lot", the Sim not in water (a swimmer is on level -1: EA's skip kept), then
    // EA's GreetSimOnLot. basementgreet covers NPC visitors, basementgreethh the player's household Sims.
    // Counters: [8200] basement visitors greeted (on) / [8201] would (off) / [8202] swimmers left to EA / [8203] errors /
    // [8204] household Sims greeted (of 8200). 8205-8209 spare.
    public static partial class Fixes
    {
        public class RandPosBasementHook
        {
            public Vector3 RandHook(bool insideValid, bool outsideValid, TerrainType validTypes, Corners corners, sbyte[] validFloors)
            {
                Vector3 p = RandHook_v037(insideValid, outsideValid, validTypes, corners, validFloors);
                if (!OsfAgain((Lot)(object)this, outsideValid, validFloors, p)) return p;  // outsidefloor (OutsideFloor.cs, docs/12622)
                Vector3 g = RandOrig(insideValid, outsideValid, validTypes, corners, sOsfGround);
                return g == Vector3.Invalid ? p : g;
            }
            // RandHook as released in v0.3.7: a Sim saved asleep in it lands here by its IL checksum (docs/1021). Still in use, above.
            public Vector3 RandHook_v037(bool insideValid, bool outsideValid, TerrainType validTypes, Corners corners, sbyte[] validFloors)
            {
                if (!insideValid || (validFloors != null && validFloors.Length > 0))
                    return RandOrig(insideValid, outsideValid, validTypes, corners, validFloors);  // EA's case: no lookup
                Lot lot = (Lot)(object)this;
                sbyte[] lv = RpbLevels(lot);
                if (lv == null) return RandOrig(insideValid, outsideValid, validTypes, corners, validFloors);
                Vector3 p = RandOrig(insideValid, outsideValid, validTypes, corners, lv);
                if (p == Vector3.Invalid) return p;
                LotLocation l = LotLocation.Invalid;
                ulong id = World.GetLotLocation(p, ref l);
                if (l.mLevel >= 0) return p;
                int[] c = PatchCounters();
                if (BasementSweepCore.KeepBasementPoint(l.mLevel, World.GetRoomId(id, l, eRoomDefinition.LightBlocking))) { c[8092]++; return p; }
                c[8093]++;
                return RandOrig(insideValid, outsideValid, validTypes, corners, validFloors);
            }
            public Vector3 RandOrig(bool insideValid, bool outsideValid, TerrainType validTypes, Corners corners, sbyte[] validFloors) { return Vector3.Invalid; }
        }

        public class SprinklerSnowHook
        {
            public void AutoHook()
            {
                AutoOrig();
                if (!SeasonsManager.Enabled || SeasonsManager.CurrentSnowLevel == SnowLevel.None) return;  // EA's path ran
                SssAfter((Sprinkler)(object)this);
            }
            public void AutoOrig() { }  // receives EA's original header
        }

        static readonly FieldInfo sSssOn = typeof(Sprinkler).GetField("TurnedOn", kInstAll);
        static readonly FieldInfo sSssChanging = typeof(Sprinkler).GetField("OnOffChanging", kInstAll);
        static readonly FieldInfo sSssAuto = typeof(Sprinkler).GetField("AutoTurnedOn", kInstAll);

        static void ApplyBasementSweep()
        {
            Patch(typeof(Lot), "GetRandomPosition", new Type[] { typeof(bool), typeof(bool), typeof(TerrainType), typeof(Corners), typeof(sbyte[]) },
                typeof(RandPosBasementHook), "RandHook", "RandOrig");
            Patch(typeof(Sprinkler), "TurnOnUpgradedSprinkler", new Type[0], typeof(SprinklerSnowHook), "AutoHook", "AutoOrig");
        }

        // The lot's lowest display level (< 0 = it has a basement); 0 for no lot or the world lot.
        static int BswLowest(Lot lot)
        {
            return lot == null || lot.IsWorldLot ? 0 : World.LotGetDisplayLevelInfo(lot.LotId).mMin;
        }

        // basementgreet(hh): runs after EA's Sim.RoomChanged (AptLeave's AlRoomHook). EA's greeting test (Sim.RoomChanged):
        // IsInside && Level >= 0 && !IsResidentialOwnedBy && IsResidentialLot && !IsOnAGreetedLot && !IsInPublicResidentialRoom.
        static void BgAfter(Sim sim)
        {
            if (sim.Level >= 0 || !GameStates.IsInWorld()) return;  // EA's test covered it
            int[] c = PatchCounters();
            try
            {
                Lot lot = sim.LotCurrent;
                if (lot == null || lot.IsWorldLot || !lot.IsResidentialLot || sim.Household == null || sim.IsOnAGreetedLot
                    || lot.IsResidentialOwnedBy(sim) || sim.IsInPublicResidentialRoom) return;
                Vector3 p = sim.Position;
                if (!GlobalFunctions.IsInside(p.x, p.y, p.z, 0f)) return;
                bool water = sim.Posture is IWaterPosture || World.IsInPool(p);
                bool hh = IsPlayerSim(sim);
                int d = BasementSweepCore.DecideGreet(ShortcutOn(hh ? "basementgreethh" : "basementgreet"), sim.Level, BswLowest(lot), water);
                if (d == BasementSweepCore.kEa) { if (water) c[8202]++; return; }
                if (d == BasementSweepCore.kWould) { c[8201]++; return; }
                sim.GreetSimOnLot(lot);
                c[8200]++;
                if (hh) c[8204]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                c[8203]++;
                ShortcutLog("basementgreet: error " + e.GetType().Name + ": " + e.Message);
            }
        }

        // The floor list for a lot with a basement, switch on; null = EA's own list (no basement, or switch off: counted).
        static sbyte[] RpbLevels(Lot lot)
        {
            int lowest = BswLowest(lot);
            int d = BasementSweepCore.DecideRandPos(ShortcutOn("randposbasement"), false, true, lowest);
            if (d == BasementSweepCore.kEa) return null;
            int[] c = PatchCounters();
            if (d == BasementSweepCore.kWould) { c[8091]++; return null; }
            c[8090]++;
            return BasementSweepCore.Levels(lowest);
        }

        static bool SssSheltered(Sprinkler s)
        {
            return World.IsPosInsideGreenhouse(s.Position) || (!s.IsOutside && SeasonsManager.IsShelteredFromPrecipitation(s));
        }

        static void SssAfter(Sprinkler s)
        {
            int[] c = PatchCounters();
            try
            {
                if (s.Upgradable == null || !s.Upgradable.AutoWater || (bool)sSssOn.GetValue(s) || (bool)sSssChanging.GetValue(s)) return;
                bool sheltered = SssSheltered(s);
                int d = BasementSweepCore.DecideSnow(ShortcutOn("sprinklersnowshelter"), true, true, true, sheltered);
                if (d == BasementSweepCore.kEa) { c[8096]++; return; }
                if (d == BasementSweepCore.kWould) { c[8095]++; return; }
                s.TurnOnSprinkler();
                if ((bool)sSssOn.GetValue(s)) { sSssAuto.SetValue(s, true); c[8094]++; }
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                c[8097]++;
                ShortcutLog("sprinklersnowshelter: error " + e.GetType().Name + ": " + e.Message);
            }
        }

        // Agent check (repro basement-sweep), on a lot with a basement (the active household's first). One start and one read per arm:
        //   "randpos off|on": sets randposbasement and draws kBswDraws points for each of EA's inside call shapes
        //     (inside only; inside + outside; inside only on floors, the scenario shape), and reports the levels hit and any
        //     basement point not in a room.
        //   "snow off|on": sets sprinklersnowshelter, puts a catalog sprinkler with the auto-water upgrade in a basement room and
        //     one outdoors, sets deep snow (EA's debug setter), runs EA's TurnOnUpgradedSprinkler (the alarm's call) on both, reads
        //     whether each turned on, runs TurnOffUpgradedSprinkler, restores the snow level and removes both.
        //   "greet off|on": sets basementgreet, takes an NPC Sim (AlPickNpc) that is not greeted on the lot and puts it in a
        //     ground-floor room, then in a basement room; at each, the engine's own Sim.RoomChanged runs, and the check reads
        //     whether the Sim is greeted and how often BgAfter saw the case (hook +n). Ground = EA's path (greeted in both arms). Restores the Sim's
        //     place and greeted state.
        //   "result": the task's answer.
        const int kBswDraws = 60;
        static string sBswResult = "not run", sBswStage = "";

        public static string BasementSweepCheck(string what)
        {
            if (what == "result") return sBswResult;
            string[] w = what.Split(' ');
            if (w.Length != 2 || (w[0] != "randpos" && w[0] != "snow" && w[0] != "greet") || (w[1] != "on" && w[1] != "off")) return "usage: randpos|snow|greet on|off, or result";
            string kind = w[0], arm = w[1];
            SwTable();
            sSwitches[kind == "randpos" ? "randposbasement" : kind == "snow" ? "sprinklersnowshelter" : "basementgreet"] = arm == "on";
            SwitchesChanged();
            sBswResult = "running " + what;
            sBswStage = "start";
            Simulator.AddObject(new LoopTask(delegate
            {
                try { sBswResult = kind == "randpos" ? BswRandPos(arm) : kind == "snow" ? BswSnow(arm) : BswGreet(arm); }
                catch (Exception e)
                {
                    string t = e.ToString();
                    sBswResult = "basementsweep " + what + ": FAILED at " + sBswStage + ": " + (t.Length > 1500 ? t.Substring(0, 1500) : t);
                }
            }));
            return "started " + what;
        }

        static Lot BswLot()
        {
            Household hh = Household.ActiveHousehold;
            if (hh != null && hh.LotHome != null && hh.LotHome.HasBasement) return hh.LotHome;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.HasBasement) return l;
            return null;
        }

        static string BswRandPos(string arm)
        {
            sBswStage = "lot";
            Lot lot = BswLot();
            if (lot == null) return "basementsweep randpos " + arm + ": NO LOT (no lot with a basement)";
            int[] c = PatchCounters();
            int c0 = c[8090], c1 = c[8091], c2 = c[8092], c3 = c[8093];
            StringBuilder sb = new StringBuilder("basementsweep randpos " + arm + ": lot " + lot.Name + " lowest " + BswLowest(lot));
            int basementAll = 0, badAll = 0;
            for (int shape = 0; shape < 3; shape++)
            {
                sBswStage = "shape " + shape;
                SortedDictionary<int, int> levels = new SortedDictionary<int, int>();
                int none = 0, bad = 0;
                for (int i = 0; i < kBswDraws; i++)
                {
                    Vector3 p = shape == 0 ? lot.GetRandomPosition(true, false)
                        : shape == 1 ? lot.GetRandomPosition(true, true)
                        : lot.GetRandomPosition(true, false, TerrainType.LotFloor);
                    if (p == Vector3.Invalid) { none++; continue; }
                    LotLocation l = LotLocation.Invalid;
                    ulong id = World.GetLotLocation(p, ref l);
                    int n;
                    levels.TryGetValue(l.mLevel, out n);
                    levels[l.mLevel] = n + 1;
                    if (l.mLevel < 0)
                    {
                        basementAll++;
                        if (World.GetRoomId(id, l, eRoomDefinition.LightBlocking) <= 0) { bad++; badAll++; }
                    }
                }
                sb.Append("; ").Append(shape == 0 ? "inside" : shape == 1 ? "both" : "floor").Append(" [");
                foreach (KeyValuePair<int, int> kv in levels) sb.Append("L").Append(kv.Key).Append(":").Append(kv.Value).Append(" ");
                sb.Append("none:").Append(none).Append(" notroom:").Append(bad).Append("]");
            }
            sb.Append("; basement points ").Append(basementAll).Append(", not in a room ").Append(badAll)
              .Append(" -> ").Append(basementAll > 0 ? "BASEMENT" : "NOBASEMENT")
              .Append("; given +").Append(c[8090] - c0).Append(", would +").Append(c[8091] - c1)
              .Append(", kept +").Append(c[8092] - c2).Append(", refused +").Append(c[8093] - c3);
            return sb.ToString();
        }

        static string BswSnow(string arm)
        {
            sBswStage = "lot";
            Lot lot = BswLot();
            if (lot == null) return "basementsweep snow " + arm + ": NO LOT (no lot with a basement)";
            if (!SeasonsManager.Enabled) return "basementsweep snow " + arm + ": NO SEASONS";
            int lowest = BswLowest(lot);
            sBswStage = "spots";
            Vector3 inside = BswRoomSpot(lot, lowest);
            Vector3 outside = lot.GetRandomPosition(false, true, TerrainType.LotTerrain);
            if (inside == Vector3.Invalid || outside == Vector3.Invalid) return "basementsweep snow " + arm + ": NO SPOT (basement " + (inside != Vector3.Invalid) + ", outdoors " + (outside != Vector3.Invalid) + ")";
            SnowLevel before = SeasonsManager.CurrentSnowLevel;
            int[] c = PatchCounters();
            int c4 = c[8094], c5 = c[8095], c6 = c[8096];
            Sprinkler sIn = null, sOut = null;
            try
            {
                sBswStage = "sprinklers";
                sIn = BswSprinkler(inside, lowest);
                sOut = BswSprinkler(outside, 0);
                if (sIn == null || sOut == null) return "basementsweep snow " + arm + ": NO SPRINKLER";
                sIn.Upgradable.CurrentUpgrade = Upgrade.AutoWater;
                sOut.Upgradable.CurrentUpgrade = Upgrade.AutoWater;
                sBswStage = "snow";
                SeasonsManager.Debug_SetSnowLevel(SnowLevel.Deep);
                sBswStage = "alarm";
                sIn.TurnOnUpgradedSprinkler();
                sOut.TurnOnUpgradedSprinkler();
                bool onIn = (bool)sSssOn.GetValue(sIn), onOut = (bool)sSssOn.GetValue(sOut);
                bool shIn = SssSheltered(sIn), shOut = SssSheltered(sOut);
                sBswStage = "off alarm";
                sIn.TurnOffUpgradedSprinkler();
                sOut.TurnOffUpgradedSprinkler();
                bool offIn = !(bool)sSssOn.GetValue(sIn);
                return "basementsweep snow " + arm + ": basement " + (onIn ? "ON" : "OFF") + ", outdoors " + (onOut ? "ON" : "OFF")
                    + "; basement L" + sIn.Level + " room " + sIn.RoomId + " sheltered " + shIn + ", outdoors L" + sOut.Level + " sheltered " + shOut
                    + ", off alarm turned basement off " + offIn + "; snow " + before + " -> Deep; turned on +" + (c[8094] - c4) + ", would +" + (c[8095] - c5)
                    + ", outdoor skips +" + (c[8096] - c6) + ", errors " + c[8097];
            }
            finally
            {
                sBswStage += " (cleanup)";
                SeasonsManager.Debug_SetSnowLevel(before);
                if (sIn != null) sIn.Destroy();
                if (sOut != null) sOut.Destroy();
            }
        }

        static string BswGreet(string arm)
        {
            string head = "basementsweep greet " + arm + ": ";
            sBswStage = "lot";
            Lot lot = BswLot();
            if (lot == null) return head + "NO LOT (no lot with a basement)";
            int lowest = BswLowest(lot);
            sBswStage = "spots";
            Vector3 ground = BswRoomSpot(lot, 0), basement = BswRoomSpot(lot, lowest);
            if (ground == Vector3.Invalid || basement == Vector3.Invalid) return head + "NO SPOT (ground " + (ground != Vector3.Invalid) + ", basement " + (basement != Vector3.Invalid) + ")";
            sBswStage = "npc";
            Sim npc = AlPickNpc(lot);
            if (npc == null || npc.Household == null) return head + "NO NPC";
            Vector3 home = npc.Position;
            bool greetedBefore = npc.IsGreetedOnLot(lot);
            int[] c = PatchCounters();
            int c0 = c[8200], c1 = c[8201];
            StringBuilder sb = new StringBuilder(head);
            string basementWord = "?";
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    bool atBasement = i == 1;
                    sBswStage = atBasement ? "basement" : "ground";
                    npc.RemoveSimGreetedOnLot(lot);
                    int seen = c[8200] + c[8201];
                    AlPlace(npc, atBasement ? basement : ground);
                    Simulator.Sleep(30);
                    bool greeted = npc.IsGreetedOnLot(lot);
                    seen = c[8200] + c[8201] - seen;
                    Vector3 p = npc.Position;
                    sb.Append(atBasement ? "basement" : "ground").Append(" L").Append(npc.Level).Append(" room ").Append(npc.RoomId)
                      .Append(" onlot ").Append(npc.LotCurrent == lot).Append(" inside ").Append(GlobalFunctions.IsInside(p.x, p.y, p.z, 0f))
                      .Append(" hook +").Append(seen).Append(" -> ").Append(greeted ? "GREETED" : "NOTGREETED").Append("; ");
                    if (atBasement) basementWord = npc.Level >= 0 ? "NOT IN BASEMENT" : greeted ? "GREETED" : "NOTGREETED";
                }
            }
            finally
            {
                sBswStage += " (cleanup)";
                npc.RemoveSimGreetedOnLot(lot);
                if (greetedBefore) npc.GreetSimOnLot(lot);
                AlPlace(npc, home);
            }
            return sb.Append("npc ").Append(npc.FullName).Append(", lowest ").Append(lowest).Append(", basement ").Append(basementWord)
                .Append("; greeted +").Append(c[8200] - c0).Append(", would +").Append(c[8201] - c1).Append(", errors ").Append(c[8203]).ToString();
        }

        // The centre of a free tile inside a room on that level whose 3 x 3 block is all that room.
        static Vector3 BswRoomSpot(Lot lot, int level)
        {
            Corners k = lot.Corners;
            Vector2 o = k.GetVector2Corner(Corner.Origin);
            int nx = (int)(k.GetVector2Corner(Corner.XAxis) - o).Length(), nz = (int)(k.GetVector2Corner(Corner.YAxis) - o).Length();
            for (int x = 1; x + 1 < nx; x++)
                for (int z = 1; z + 1 < nz; z++)
                {
                    short r = World.GetRoomId(lot.LotId, new LotLocation(x, z, (sbyte)level, 0), eRoomDefinition.LightBlocking);
                    if (r <= 0) continue;
                    bool ok = true;
                    for (int dx = -1; ok && dx <= 1; dx++)
                        for (int dz = -1; ok && dz <= 1; dz++)
                            ok = World.GetRoomId(lot.LotId, new LotLocation(x + dx, z + dz, (sbyte)level, 0), eRoomDefinition.LightBlocking) == r;
                    if (!ok || World.GetObjects(lot.LotId, new LotLocation(x, z, (sbyte)level, 0)).Length != 0) continue;
                    Vector3 p = Vector3.Zero;
                    World.GetWorldPosition(lot.LotId, new LotLocation(x, z, (sbyte)level, 0), ref p);
                    return p;
                }
            return Vector3.Invalid;
        }

        static Sprinkler BswSprinkler(Vector3 pos, int level)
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
