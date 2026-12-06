using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Named object models of docs/350 §6.2 (FO-6, docs/358 §11). Each is a pure function of its object row, the class
    // tuning (J5), the world-history input (J6) and the span (from, to]: Eval advances the row in place and logs every
    // edge with its nominal tick. No EA types, no float, no RandomUtil (D9): compiled into tools/selftest/farobj.
    // A model fires nothing and writes nothing to EA. Applying its result at promote (fields through EA's setters, events
    // in order, timers Rearm / Remove) is FO-7, so a parked lot still promotes on its first due timer (docs/358 §9.2).
    public static class FarObjClasses
    {
        // machine ids of the named models, docs/350 §6.2 order
        public const int None = 0, CPlant = 1, CHarvest = 2, CSpawner = 3, CWildflower = 4, CFood = 5, CDish = 6, CTrash = 7,
            CFishingSpot = 8, CFishTank = 9, CPuddle = 10, CFire = 11, CTree = 12, CPet = 13, kClasses = 14;
        public static readonly string[] Names = { "none", "Plant", "HarvestPlant", "ObjectSpawner", "Wildflower", "PreparedFood", "ServingContainer",
            "TrashPile", "FishingSpot", "FishTank", "PuddleManager", "Fire", "TreeOfProsperity", "MinorPet" };
        // classes whose model is built (docs/358 §11)
        public static bool Built(int c) { return c >= CPlant && c <= CFishingSpot || c == CTree || c == CFire; }  // CFire: FO-11, FarObjFire.cs
        public const int BuiltCount = 10;

        // Declaring type of a timer callback (simple name) -> machine id; class-machine CSV rows with an N-* machine.
        public static int ClassOf(string type)
        {
            switch (type)
            {
                case "Plant": return CPlant;
                case "HarvestPlant": return CHarvest;
                case "ObjectSpawner": return CSpawner;
                case "Wildflower": return CWildflower;
                case "PreparedFood": return CFood;
                case "ServingContainer": case "ServingContainerGroup": case "ServingContainerSingle": return CDish;
                case "TrashPile": case "LitterPile": return CTrash;
                case "FishingSpot": return CFishingSpot;
                case "FishTank": case "FishBowlBase": return CFishTank;
                case "PuddleManager": return CPuddle;
                case "Fire": case "Fireplace": case "FireManager": return CFire;
                case "TreeOfProsperity": return CTree;
                case "MinorPet": return CPet;
            }
            return None;
        }

        public const long TicksPerMin2 = 75, TicksPerHour = 2250, TicksPerDay = 54000;  // 37.5 ticks per sim minute [verified, FarSimModel.cs]
        public static long Min(long minutes) { return minutes * TicksPerMin2 / 2; }

        // Edge log: a running hash over the edges of every Eval (FarObjModel.TraceMix, object line) and a count.
        // why = class << 4 | edge kind; from / to = the class-local values the edge changes.
        public static ulong Hash;
        public static int Edges;
        public static int Mutate;  // selftests only: the class whose model takes its one seeded mutation
        public static List<long> Cap;  // FO-7: the nominal tick of every edge while set (FarObjApply.Run)
        static void Edge(long tick, ulong lot, ulong obj, int c, int kind, int from, int to)
        {
            Edges++;
            if (Cap != null) Cap.Add(tick);
            Hash = FarObjModel.TraceMix(Hash, tick, lot, obj, (ulong)(uint)from << 32 | (ulong)(uint)to << 8 | (uint)(c << 4 | kind));
        }
        public static void Reset() { Hash = 0; Edges = 0; Mutate = None; }

        // Every row: Due = nominal due tick of the class's armed timer (NoDue = none). EA fires a timer on the first tick
        // past its due and a callback's AddAlarm counts from that tick [verified, FO-4 §9.1 G2], so fire = due + 1 and a
        // one-shot re-armed in its callback is next due at fire + delay. An Eval takes every fire with fire <= to, so
        // Eval(r, t1) then Eval(r, t2) equals Eval(r, t2) (D5). Facts below: EA bodies read 2026-12-04 [verified
        // decompiled] unless marked; tuning values are J5 inputs, the defaults are EA's compiled ones.
        public const long NoDue = long.MaxValue;
        const uint kPpm = 1000000;  // a chance is parts per million, compared against Range(draw, kPpm)
        static bool Roll(ulong seed, ulong slot, long f, int k, int ppm) { return FarObjModel.Range(FarObjModel.Draw(seed, slot, (ulong)f, (ulong)k), kPpm) < (uint)ppm; }
        static int Pick(ulong seed, ulong slot, long f, int k, int n) { return (int)FarObjModel.Range(FarObjModel.Draw(seed, slot, (ulong)f, (ulong)k), (uint)n); }
        // Gaussian stand-in: mean of four uniform draws in [lo, hi]. EA's RandomFloatGaussianDistribution shape [inferred];
        // FO-13's calibration judges the distribution (docs/350 §13.2: no draw-for-draw compare).
        static int Gauss(ulong seed, ulong slot, long f, int k, int lo, int hi)
        {
            long s = 0;
            for (int i = 0; i < 4; i++) s += Pick(seed, slot, f, k * 4 + i, hi - lo + 1);
            return lo + (int)(s / 4);
        }

        // ---- Plant + HarvestPlant (seeded, docs/350 §6.2 rows 1-2) ------------------------------------------------------
        // A plant on a lot whose household is not the active one (and not an owned property) takes EA's auto-grow path:
        // every far lot this machine parks. Daily alarm (AddAlarmDay 05:00 + a jitter drawn once at creation, repeating):
        // seasonal state first (frost > kDormantFrostThreshold = dormant; indoor and greenhouse plants never), a dormant
        // plant skips the day; else revive if dead (not a death-flower bush), weeds, fertilizer cleared, water 50,
        // progress 0, then with kNextGrowthStateChanceForAutoGrowLots (0.5): in Harvest delete the harvestables, else
        // stage + 1 (Mycelium skipped for a non-mushroom). Entering Harvest creates harvestables (HarvestPlant): yield
        // round(Gauss(NumHarvestablesMin, Max)) clamped to the lifetime left (an auto-grow lot never counts it up),
        // mushrooms their own count when the yield is above 0, at most one per empty slot; quality Gauss(q - 0.1, q + 0.1) each
        // with q = plant quality + the growth region's boost (kHarvestableQualityBoost: Good 0.05 or Great 0.1, never Average:
        // GetGrowthPerformanceRegion) + the Green Thumb bonus (kGreenThumbPlantOffspringQualityBonus 0.1) when the planter had
        // it; then a delete timer in GetFloat(HarvestStateDurationMin, Max) days. A delete fades the children and 1 sim minute
        // later destroys them; with no children it ends at once. The end, and a revive while in Harvest (PostReviveSuccess),
        // leave Harvest (SetGrowthStateFromHarvestToNext): Mature (Mycelium for mushrooms) while lifetime is left, else the plant
        // turns barren and dead and stays in Harvest (a later revive keeps it there). Not modelled: the leafless-visual
        // dormancy flip, the non-auto-grow path (water, weeds, death by performance: a lot that has it is a household or owned
        // lot and never parks).
        public sealed class PlantRow
        {
            public ulong Obj, Seed;
            public long Due = NoDue, HarvDue = NoDue, EndAt = NoDue;  // daily evaluation, harvest delete timer, end of a delete fade
            public int Stage, Yield, LifeUsed, Slots = 3, ShroomYield, Days;  // Days: auto-grow days run (water / weeds / fertilizer reset)
            public int Boost = 5;  // x100, the growth region's quality boost read at park (5 Good, 10 Great)
            public bool Alive = true, Dormant, Indoor, NoRevive, GreenThumb, Barren;  // GreenThumb: PlantedByGreenThumbSim
            public readonly int[] Qual = new int[3];  // quality x100 of each harvestable created
        }
        public sealed class PlantTune
        {
            public int Harvest = 5, Mature = 4, Mycelium = -1, GrowPpm = 500000;   // stage ordinals; kNextGrowthStateChanceForAutoGrowLots
            public int YieldMin = 1, YieldMax = 3, Lifetime = 10, FadeMinMin = 1440, FadeMaxMin = 2880, QualX100 = 300, GreenThumbX100 = 10;
        }
        // ht / hv / hn: J6 frost history, value at t = the last entry with tick <= t; bit 0 = frost above the threshold.
        public static void EvalPlant(PlantRow r, PlantTune t, long[] ht, int[] hv, int hn, ulong lot, long to)
        {
            while (true)
            {
                long fd = r.Due == NoDue ? NoDue : r.Due + 1, fh = r.HarvDue == NoDue ? NoDue : r.HarvDue + 1;
                long f = Math.Min(fd, Math.Min(fh, r.EndAt));
                if (f == NoDue || f > to) return;
                if (f == r.EndAt)
                {
                    r.EndAt = NoDue;
                    if (r.Alive) FromHarvest(r, t, lot, f);
                    continue;
                }
                if (f == fh) { PlantDelete(r, t, lot, f); continue; }
                r.Due += TicksPerDay;
                int v = 0;
                for (int i = 0; i < hn && ht[i] <= f; i++) v = hv[i];
                bool d = !r.Indoor && (v & 1) != 0;
                if (d != r.Dormant) { Edge(f, lot, r.Obj, CPlant, 2, r.Dormant ? 1 : 0, d ? 1 : 0); r.Dormant = d; }
                if (d) continue;
                r.Days++;
                if (!r.Alive && !r.NoRevive) { r.Alive = true; Edge(f, lot, r.Obj, CPlant, 3, 0, 1); FromHarvest(r, t, lot, f); }  // SetAlive -> PostReviveSuccess
                if (!r.Alive || !Roll(r.Seed, Mutate == CPlant ? 0x10UL : 0x11UL, f, 0, t.GrowPpm)) continue;
                if (r.Stage == t.Harvest) PlantDelete(r, t, lot, f);
                else { int s = r.Stage + 1; if (s == t.Mycelium && r.ShroomYield == 0) s++; PlantStage(r, t, lot, f, s); }
            }
        }
        // SetGrowthStateFromHarvestToNext: only from Harvest; barren and dead once the lifetime is spent (a barren plant stays).
        static void FromHarvest(PlantRow r, PlantTune t, ulong lot, long f)
        {
            if (r.Stage != t.Harvest) return;
            if (r.LifeUsed < t.Lifetime) PlantStage(r, t, lot, f, r.ShroomYield > 0 && t.Mycelium >= 0 ? t.Mycelium : t.Mature);
            else if (!r.Barren) { r.Barren = true; r.Alive = false; Edge(f, lot, r.Obj, CPlant, 3, 1, 0); }
        }
        static void PlantStage(PlantRow r, PlantTune t, ulong lot, long f, int s)
        {
            Edge(f, lot, r.Obj, CPlant, 1, r.Stage, s);
            r.Stage = s;
            if (s != t.Harvest) return;
            int y = (Gauss(r.Seed, 0x12, f, 0, t.YieldMin * 100, t.YieldMax * 100) + 50) / 100;
            y = Math.Max(0, Math.Min(y, t.Lifetime - r.LifeUsed));
            if (r.ShroomYield > 0 && y > 0) y = r.ShroomYield;  // EA's mushroom count replaces a yield above 0 only (GetYield gates it)
            y = Math.Min(y, Math.Min(r.Slots, r.Qual.Length));
            int q = t.QualX100 + r.Boost + (r.GreenThumb ? t.GreenThumbX100 : 0);
            for (int i = 0; i < y; i++) r.Qual[i] = Gauss(r.Seed, 0x13, f, i, q - 10, q + 10);
            r.Yield = y;
            if (y == 0) return;
            Edge(f, lot, r.Obj, CHarvest, 1, 0, y);
            r.HarvDue = f + Min(t.FadeMinMin + Pick(r.Seed, 0x14, f, 0, t.FadeMaxMin - t.FadeMinMin + 1));
        }
        static void PlantDelete(PlantRow r, PlantTune t, ulong lot, long f)
        {
            r.HarvDue = NoDue;
            if (r.EndAt != NoDue || r.Stage != t.Harvest) return;  // a delete already fading, or no longer in Harvest
            int y = r.Yield;
            Edge(f, lot, r.Obj, CHarvest, 2, y, 0);
            r.Yield = 0;
            if (y > 0) r.EndAt = f + Min(1);  // kGlobalObjectFadeTime
            else if (r.Alive) FromHarvest(r, t, lot, f);  // nothing to fade: DeleteHarvestablesEnd runs at once
        }

        // ---- ObjectSpawner (seeded, row 3) ---------------------------------------------------------------------------
        // One one-shot at a time: below MaxSpawnCapacity (5) a spawn roll in GetFloat(SpawnFrequency[0], [1]) hours
        // ({0.5, 3}); at capacity a delete of the oldest untaken item in DeleteUntakenObjectFrequency hours (3; < 0 none).
        // A roll spawns with SpawnChance + PercentChanceBoost (0.9). Each callback re-arms by the count after it. Items
        // older than the park (Pre) go first on a delete. No Sim on a parked lot: no Gatherer modifier, nothing in use.
        // Spawn spot and success of the placement are EA's at go-near [inferred: the model counts a roll as one item].
        public sealed class SpawnerRow { public ulong Obj, Seed; public long Due = NoDue; public int Pre, New; public bool DeleteArmed; }
        public static void EvalSpawner(SpawnerRow r, int cap, int loMin, int hiMin, int chancePpm, int deleteMin, ulong lot, long to)
        {
            while (r.Due != NoDue && r.Due + 1 <= to)
            {
                long f = r.Due + 1;
                int n = r.Pre + r.New;
                if (r.DeleteArmed) { if (n > 0) { if (r.Pre > 0) r.Pre--; else r.New--; Edge(f, lot, r.Obj, CSpawner, 2, n, n - 1); } }
                else if (chancePpm > 0 && Roll(r.Seed, Mutate == CSpawner ? 0x20UL : 0x21UL, f, 0, chancePpm)) { r.New++; Edge(f, lot, r.Obj, CSpawner, 1, n, n + 1); }
                n = r.Pre + r.New;
                r.DeleteArmed = n >= cap;
                if (r.DeleteArmed) r.Due = deleteMin >= 0 ? f + Min(deleteMin) : NoDue;
                else r.Due = f + Min(loMin + Pick(r.Seed, 0x20, f, 0, Math.Max(loMin, hiMin) - loMin + 1));
            }
        }

        // ---- Wildflower (closed form + event, row 4) -------------------------------------------------------------------
        // Base lifespan (kBaseLifespan 10 days) then the flower's own mLifespanJitter (2-5 days, drawn by EA at creation,
        // read from the object: no draw of ours), then fade and destroy. The winter season transition (J6) ends the base
        // lifespan of every flower on its tick (the jitter starts again from there). Collected flowers are not on the lot.
        public sealed class FlowerRow { public ulong Obj; public long Due = NoDue, Jitter, At; public int Phase; }  // 0 base, 1 jitter, 2 dead
        public static void EvalFlower(FlowerRow r, long winterAt, ulong lot, long to)
        {
            while (r.Phase < 2)
            {
                long f = r.Due == NoDue ? NoDue : r.Due + 1;
                if (winterAt > r.At && winterAt <= to && winterAt < f)
                {
                    Edge(winterAt, lot, r.Obj, CWildflower, 2, r.Phase, 1);
                    r.Phase = 1; r.Due = winterAt + r.Jitter; r.At = winterAt;
                    continue;
                }
                if (f > to) break;
                Edge(f, lot, r.Obj, CWildflower, 1, r.Phase, r.Phase + 1);
                r.Phase++; r.At = f;
                r.Due = r.Phase == 1 ? f + (Mutate == CWildflower ? 0 : r.Jitter) : NoDue;
            }
            if (to > r.At) r.At = to;
        }

        // ---- PreparedFood (closed form, row 5) ------------------------------------------------------------------------
        // ForceSpoil per fire: quality steps to Bad, Foul, Putrid, Horrifying (Stage 1-4; 0 = not spoiled) and re-arms in
        // BaseTimeToNextSpoilageStage hours (8; cakes 24) x the fridge multiplier when in a fridge, none after Horrifying.
        // Mult (J11, the lot's shared fridge multiplier): -1 = no spoilage, EA removes the timer [the model re-arms none].
        public sealed class FoodRow { public ulong Obj; public long Due = NoDue; public int Stage, Mult = 1; public bool InFridge; }
        public static void EvalFood(FoodRow r, int baseMin, ulong lot, long to)
        {
            while (r.Due != NoDue && r.Due + 1 <= to)
            {
                long f = r.Due + 1;
                int s = Math.Min(r.Stage + 1, 4), m = r.InFridge && Mutate != CFood ? r.Mult : 1;
                Edge(f, lot, r.Obj, CFood, 1, r.Stage, s);
                r.Stage = s;
                r.Due = s == 4 || m <= 0 ? NoDue : f + Min((long)baseMin * m);
            }
        }

        // ---- ServingContainer* (closed form, row 6) -------------------------------------------------------------------
        // AddDirtyCallback once, kMinutesUntilDirty after eating (single 45, group 90): IsDirty, no re-arm.
        public sealed class DishRow { public ulong Obj; public long Due = NoDue; public bool Dirty; }
        public static void EvalDish(DishRow r, ulong lot, long to)
        {
            if (r.Due == NoDue || r.Due + 1 > to) return;
            Edge(r.Due + 1, lot, r.Obj, CDish, 1, r.Dirty ? 1 : 0, 1);
            r.Dirty = Mutate != CDish;
            r.Due = NoDue;
        }

        // ---- TrashPile, LitterPile (closed form, row 7) ---------------------------------------------------------------
        // TrashPile: Fresh -> Old in kMinutesToOld, Old -> Ancient kMinutesToAncient later, then nothing. Both [Tunable]: the code's
        // 30 / 90 are overridden by the game's XML (120 / 480 in the 1205k inputs line); the caller passes the runtime value.
        // LitterPile: one stink effect kMinutesToStartStinkEffect (60) after creation (Age 0 -> 1), nothing else.
        public sealed class TrashRow { public ulong Obj; public long Due = NoDue; public int Age; public bool Litter; }
        public static void EvalTrash(TrashRow r, int ancientMin, ulong lot, long to)
        {
            while (r.Due != NoDue && r.Due + 1 <= to)
            {
                long f = r.Due + 1;
                int a = Math.Min(r.Age + 1, r.Litter ? 1 : 2);
                Edge(f, lot, r.Obj, CTrash, r.Litter ? 2 : 1, r.Age, a);
                r.Age = a;
                r.Due = !r.Litter && a == 1 ? f + Min(Mutate == CTrash ? ancientMin + 1 : ancientMin) : NoDue;
            }
        }

        // ---- FishingSpot (closed form, row 8) -------------------------------------------------------------------------
        // Three daily alarms (AddAlarmDay, every day): DepleteSpot at HourDepletionStarts (+0.01 h when equal to the active
        // hour), ActivateSpot at HourActive (active, depletion count off), DeactivateSpot at HourInactive. Times in minutes of
        // the day, -1 = none; HourActive -1 = no alarms. Player catches (the early deactivation) need a Sim: none while parked.
        // Day 0 of the tick count starts at midnight [inferred].
        public sealed class SpotRow { public ulong Obj; public long At; public bool Active, Depl; }
        public static void EvalSpot(SpotRow r, int activeMin, int depleteMin, int inactiveMin, ulong lot, long to)
        {
            if (activeMin >= 0)
            {
                long[] off = { depleteMin < 0 ? -1 : Min(depleteMin) + (depleteMin == activeMin ? 22 : 0), Min(activeMin), inactiveMin < 0 ? -1 : Min(inactiveMin) };
                int[] kind = { 0, 1, 2 };
                for (int i = 0; i < 3; i++) for (int j = i + 1; j < 3; j++) if (off[j] < off[i]) { long o = off[i]; off[i] = off[j]; off[j] = o; int k = kind[i]; kind[i] = kind[j]; kind[j] = k; }
                for (long day = r.At / TicksPerDay; day * TicksPerDay <= to; day++)
                    for (int i = 0; i < 3; i++)
                    {
                        long f = day * TicksPerDay + off[i] + 1;
                        if (off[i] < 0 || f <= r.At || f > to) continue;
                        bool a = kind[i] == 1 ? true : kind[i] == 2 ? false : r.Active, d = kind[i] == 0 ? true : kind[i] == 1 && Mutate != CFishingSpot ? false : r.Depl;
                        if (a != r.Active) Edge(f, lot, r.Obj, CFishingSpot, 1, r.Active ? 1 : 0, a ? 1 : 0);
                        if (d != r.Depl) Edge(f, lot, r.Obj, CFishingSpot, 2, r.Depl ? 1 : 0, d ? 1 : 0);
                        r.Active = a; r.Depl = d;
                    }
            }
            if (to > r.At) r.At = to;
        }

        // ---- TreeOfProsperity (seeded, row 12; own thread, its pause hook is FO-10) ------------------------------------
        // ChangeFruitCallback every kHoursToTreeReset (a one-shot re-armed by ChangeFruit; 0.1 h while a catalyst is on):
        // the next fruit is the next entry of a 5-entry shuffled array; Abundance is skipped outside kAbundanceHourRange
        // unless a wishing well is on the lot; past the end, or with a forced next fruit, EA reshuffles with RandomUtil.
        // docs/350 §6.2 says "no draws": EA draws, so the model draws (slot 0x48 `fruit`, a new slot: docs/358 §11).
        // A forced fruit not in the array throws in EA and ends the chain: the model ends it too.
        public sealed class TreeRow { public ulong Obj, Seed; public long Due = NoDue; public int Idx, Next, Force = -1; public int[] Arr = new int[5]; public bool Catalyst, Well; }
        public static void EvalTree(TreeRow r, int periodMin, int abundance, int abLo, int abHi, ulong lot, long to)
        {
            while (r.Due != NoDue && r.Due + 1 <= to)
            {
                long f = r.Due + 1;
                if (r.Catalyst) { r.Due = f + Min(6); continue; }
                int h = (int)(f % TicksPerDay / TicksPerHour), k = 0;
                bool shuffle = r.Idx >= r.Arr.Length || r.Force >= 0;
                if (!shuffle && r.Arr[r.Idx] == abundance && !r.Well && (abLo > abHi ? h < abLo && h >= abHi : h < abLo || h >= abHi)) shuffle = ++r.Idx >= r.Arr.Length;
                if (shuffle)
                {
                    int first = 0;
                    if (r.Force >= 0) { while (first < r.Arr.Length && r.Arr[first] != r.Force) first++; r.Force = -1; }
                    else do first = Pick(r.Seed, 0x48, f, k++, 4); while (r.Arr[first] == abundance && k < 64);  // EA GetInt(3) is 0..3 inclusive
                    if (first >= r.Arr.Length) { r.Due = NoDue; return; }
                    for (int j = 0; j < r.Arr.Length; j++) { int s = j == 0 ? first : 1 + Pick(r.Seed, 0x48, f, k++, 4), x = r.Arr[s]; r.Arr[s] = r.Arr[j]; r.Arr[j] = x; }
                    r.Idx = 0;
                }
                Edge(f, lot, r.Obj, CTree, 1, r.Next, r.Arr[r.Idx]);
                r.Next = r.Arr[r.Idx++];
                r.Due = f + Min(Mutate == CTree ? periodMin - 1 : periodMin);
            }
        }

        // In-game check (FarParkCheck "models"): the seeded models over 30 days from fixed rows; the selftest pins kVector.
        // Re-pinned 2026-12-04 (was 0x996329a8cb0c1f9f): ModelVersion 2 seeds, and the tree draws 0..3 as EA GetInt(3) (FO-9).
        public const ulong kVector = 0x1b8f3ecd9c1e1b1bUL;
        public static ulong Vector()
        {
            ulong h0 = Hash, s = FarObjModel.SeedObj(0x9c41d2e07b53a611UL, 6493412208435789842UL, 1111198233795652UL, FarObjModel.ModelVersion);
            int e0 = Edges;
            Hash = 0;
            long t0 = 10 * TicksPerDay, to = t0 + 30 * TicksPerDay;
            PlantRow p = new PlantRow(); p.Obj = 1111198233795652UL; p.Seed = s; p.Stage = 2; p.Alive = false; p.Due = t0 + Min(307);
            EvalPlant(p, new PlantTune(), new long[] { t0 + 20 * TicksPerDay, t0 + 23 * TicksPerDay }, new int[] { 1, 0 }, 2, 6493412208435789842UL, to);
            SpawnerRow sp = new SpawnerRow(); sp.Obj = 1111198233795653UL; sp.Seed = s ^ 1; sp.Pre = 2; sp.Due = t0 + Min(60);
            EvalSpawner(sp, 5, 30, 180, 900000, 180, 6493412208435789842UL, to);
            TreeRow tr = new TreeRow(); tr.Obj = 1111198233795654UL; tr.Seed = s ^ 2; tr.Arr = new int[] { 1, 2, 3, 4, 5 }; tr.Due = t0 + Min(100);
            EvalTree(tr, 1440, 5, 20, 4, 6493412208435789842UL, to);
            ulong v = Hash;
            Hash = h0; Edges = e0;
            return v;
        }
    }
}
