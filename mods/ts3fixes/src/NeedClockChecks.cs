using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12800, forced checks of needclock and petlonghomeall: make, force, clean and result, each in its own LoopTask. The repro asks until the answer is there.
    public static partial class Fixes
    {
        delegate string NclStep();
        delegate void NclAsk();

        const string kNclName = "Ncltester";
        const int kNclGallopMinutes = 75;  // from 25 to 100 the need takes 36 minutes at the pace of a gallop somebody sees (NclMinutes)
        const float kNclGallopNeed = 25f;
        const int kNclFields = 40, kNclTries = 8, kNclLastTry = 240;  // places looked at; gallops that ran; no new gallop after this many sim-minutes
        const float kNclMoved = 120f, kNclMovedLate = 20f;  // metres in the whole time (two gallops of 60 m) and in the last 15 minutes: a horse that stands stuck shows nothing
        const float kNclNear = 15f;  // the horse is set down this close to the chosen place
        const float kNclStep = 20f, kNclGrid = 60f, kNclAway = 300f, kNclApart = 150f;  // a leg of the game's gallop is 20 m at most
        const int kNclOpenLeast = 3, kNclOpenMost = 8;  // steps of 20 m in each of eight directions
        const int kNclWalkMinutes = 8;
        static readonly List<SimDescription> sNclMade = new List<SimDescription>();
        static Lot sNclFrom, sNclTo;
        static string sNclSaid = "", sNclAsked = "", sNclCleanKey;
        static bool sNclBusy;
        static Sim sNclLent;  // a stray of the town, used when the pool has no room for a new one

        static Sim NclSim(int i) { return i < sNclMade.Count ? sNclMade[i].CreatedSim : null; }

        static void NclNoFires()
        {
            foreach (Lot lot in LotManager.Lots)
            {
                if (lot == null) continue;
                foreach (Fire f in lot.GetObjects<Fire>()) if (f != null && !f.HasBeenDestroyed) f.Destroy();
            }
        }

        static bool NclLotOk(Lot lot)
        {
            return lot != null && !lot.IsWorldLot && lot.IsResidentialLot && PlaLotOk(lot) && FarFromViewers(lot.Position) && FarFromViewers(lot.EntryPoint()) && UfGoalUnseen(lot.EntryPoint());
        }

        // The two unseen houses that are farthest from each other, from the first one on.
        static bool NclLots()
        {
            sNclFrom = sNclTo = null;
            float far = 0f;
            foreach (Lot lot in LotManager.Lots) if (NclLotOk(lot)) { sNclFrom = lot; break; }
            if (sNclFrom == null) return false;
            foreach (Lot lot in LotManager.Lots)
            {
                if (lot == sNclFrom || !NclLotOk(lot)) continue;
                float d = (lot.Position - sNclFrom.Position).Length();
                if (d > far) { far = d; sNclTo = lot; }
            }
            return sNclTo != null && far > Instantiator.kPetLongHomeMeters + 60f;
        }

        static bool NclPut(Sim s, Lot lot) { return NclPut(s, lot.EntryPoint()); }

        static bool NclPut(Sim s, Vector3 at)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(at), out pos, out fwd)) return false;
            PlaceSim(s, pos, fwd);
            return true;
        }

        static string NclMake()
        {
            NclNoFires();
            if (!NclLots()) return "no two unseen houses far from each other; verdict: SETUP";
            Household h = Household.Create();
            h.Name = kNclName;
            sNclMade.Add(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue));
            sNclMade.Add(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse));
            sNclMade.Add(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Raccoon));
            string[] first = { "Ada", "Luna", "Rocky" };
            string line = "";
            bool all = true;
            for (int i = 0; i < 3; i++)
            {
                sNclMade[i].FirstName = first[i];
                sNclMade[i].LastName = kNclName;
                h.Add(sNclMade[i]);
                Sim s = sNclMade[i].Instantiate(sNclFrom.EntryPoint());
                if (s != null) s.Autonomy.IncrementAutonomyDisabled();
                bool there = s != null && NclPut(s, sNclFrom);
                all &= there;
                line += first[i] + " " + there + ", ";
            }
            return line + "houses " + (int)(sNclTo.Position - sNclFrom.Position).Length() + " m apart, ready " + all;
        }

        static string NclMissing()
        {
            for (int i = 0; i < 3; i++) if (NclSim(i) == null || NclSim(i).HasBeenDestroyed) return "test Sim " + i + " is not there, \"make\" comes first; verdict: SETUP";
            return null;
        }

        static InteractionInstance NclOrder(InteractionDefinition def, Sim s, GameObject target)
        {
            InteractionInstance ii = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            return s.InteractionQueue.Add(ii) ? ii : null;
        }

        static Vector3 NclGround(float x, float z) { return new Vector3(x, World.GetTerrainHeight(x, z, false), z); }

        // Open land between the lots: there GameObject.ValidRoamingPathPoint finds no lot's edge and no water to stop a gallop.
        static bool NclOpen(Vector3 p, Rect town)
        {
            if (p.x < town.TopLeft.x || p.x > town.BottomRight.x || p.z < town.TopLeft.y || p.z > town.BottomRight.y) return false;
            TerrainType ground = World.GetTerrainType(p);
            if (ground == TerrainType.WorldSea || ground == TerrainType.WorldPond) return false;
            Lot lot = LotManager.GetLotAtPoint(p);
            return lot != null && lot.IsWorldLot;
        }

        // Open steps in all eight directions together; 0 when one of them is too short.
        static int NclRoom(Vector3 from, Rect town)
        {
            int sum = 0;
            for (int d = 0; d < 8; d++)
            {
                float dx = (float)Math.Cos(d * Math.PI / 4), dz = (float)Math.Sin(d * Math.PI / 4), y = from.y;
                int n = 0;
                while (n < kNclOpenMost)
                {
                    Vector3 p = NclGround(from.x + dx * kNclStep * (n + 1), from.z + dz * kNclStep * (n + 1));
                    if (Math.Abs(p.y - y) > 5f || !NclOpen(p, town)) break;
                    y = p.y;
                    n++;
                }
                if (n < kNclOpenLeast) return 0;
                sum += n;
            }
            return sum;
        }

        // The widest unseen fields of the town, the widest first.
        static List<Vector3> NclFields(Sim horse)
        {
            List<Vector3> all = new List<Vector3>(), best = new List<Vector3>();
            List<int> rooms = new List<int>();
            Rect town = World.GetTerrainExtents();
            Sim played = Sim.ActiveActor;
            for (float x = town.TopLeft.x + kNclGrid; x < town.BottomRight.x; x += kNclGrid)
            {
                for (float z = town.TopLeft.y + kNclGrid; z < town.BottomRight.y; z += kNclGrid)
                {
                    Vector3 p = NclGround(x, z);
                    if (!NclOpen(p, town) || !FarFromViewers(p) || !UfGoalUnseen(p)) continue;
                    if (played != null && (played.Position - p).Length() < kNclAway) continue;
                    int room = NclRoom(p, town), at = 0;
                    if (room == 0) continue;
                    while (at < rooms.Count && rooms[at] >= room) at++;
                    rooms.Insert(at, room);
                    all.Insert(at, p);
                }
                Simulator.Sleep(0u);
            }
            int asked = 0;
            foreach (Vector3 p in all)
            {
                bool near = false;
                foreach (Vector3 q in best) near |= (p - q).Length() < kNclApart;
                if (near) continue;
                // The widest open land is often a mountain side, where the map forbids walking: take only ground the game would set a horse down on.
                World.FindGoodLocationParams where = new World.FindGoodLocationParams(p);
                where.BooleanConstraints |= FindGoodLocationBooleans.AllowOnSlopes;
                where.MaximumSearchRadius = kNclNear;
                Vector3 pos, fwd;
                if (++asked % 10 == 0) Simulator.Sleep(0u);
                if (asked > 400 || horse.HasBeenDestroyed) break;
                if (!GlobalFunctions.FindGoodLocation(horse, where, out pos, out fwd) || (pos - p).Length() > kNclNear + 5f) continue;
                best.Add(p);
                if (best.Count == kNclFields) break;
            }
            return best;
        }

        // A Sim on the active lot counts as seen, and the active lot can be the land between the lots, where the horse stands. Then the camera goes to the played house.
        static bool NclWorldActive()
        {
            Lot home = Household.ActiveHouseholdLot;
            for (int i = 0; i < 20; i++)
            {
                if (LotManager.ActiveLot == null || !LotManager.ActiveLot.IsWorldLot) return false;
                if (i == 0 && home != null) Camera.FocusOnGivenPosition(home.Position, 1f);
                Simulator.Sleep(30);
            }
            return true;
        }

        // The game's own search for a way, three times from where the horse stands.
        static bool NclWays(Sim horse, GameObject.RunAroundPathLengthTuning legs)
        {
            Vector3 f = horse.ForwardVector;
            Vector3[] ahead = { f, new Vector3(-f.x, f.y, -f.z), new Vector3(f.z, f.y, -f.x) };
            foreach (Vector3 dir in ahead)
            {
                Route way = horse.CreateRoamingPath(legs, null, 0uL, 0uL, horse.PositionOnFloor, Vector3.Invalid, dir, Vector3.Invalid);
                bool ok = way != null && way.PlanResult.Succeeded();
                if (way != null) way.Dispose();
                if (!ok || horse.HasBeenDestroyed) return false;
            }
            return true;
        }

        // Sets the horse down on the field. Null: ready for the gallop, else why this field shows nothing.
        static string NclReady(Sim horse, Vector3 field, GameObject.RunAroundPathLengthTuning legs)
        {
            horse.InteractionQueue.CancelAllInteractions();
            DateAndTime asked = SimClock.CurrentTime();
            while (!horse.HasBeenDestroyed && horse.InteractionQueue.Count > 0 && SimClock.ElapsedTime(TimeUnit.Minutes, asked) < 10f) Simulator.Sleep(10);
            if (horse.HasBeenDestroyed) return "horse gone";
            if (horse.InteractionQueue.Count > 0) return "old order does not end";
            World.FindGoodLocationParams where = new World.FindGoodLocationParams(field);
            where.BooleanConstraints |= FindGoodLocationBooleans.AllowOnSlopes;
            where.MaximumSearchRadius = kNclNear;
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(horse, where, out pos, out fwd)) { pos = field; fwd = Vector3.UnitZ; }  // the field was chosen as open ground; the search for a way below decides
            if ((pos - field).Length() > kNclNear + 5f || !NclOpen(pos, World.GetTerrainExtents())) return "place too far off";
            if (!FarFromViewers(pos) || !UfGoalUnseen(pos)) return "in view";
            PlaceSim(horse, pos, fwd);
            for (int i = 0; i < 6 && !horse.HasBeenDestroyed && (horse.LotCurrent == null || !horse.LotCurrent.IsWorldLot); i++) Simulator.Sleep(5);
            if (horse.HasBeenDestroyed) return "horse gone";
            if (horse.LotCurrent == null || !horse.LotCurrent.IsWorldLot) return "not on open land";
            if (!NclWays(horse, legs)) return horse.HasBeenDestroyed ? "horse gone" : "no way";
            Simulator.Sleep(70);  // the game keeps its answer about high detail for 60 ticks
            if (horse.HasBeenDestroyed) return "horse gone";
            return horse.Autonomy.IsSufficientlyOnScreenForHighLODSimulation ? "high detail" : null;
        }

        // The game's own gallop of a horse nobody sees, on open land. The game also ends a gallop when it finds no way on; such a try shows nothing and the next field is taken.
        // Judged by the order and the need, in the first try that lasted or that ended with a full need.
        static string NclGallopForce()
        {
            string miss = NclMissing();
            if (miss != null) return miss;
            FieldInfo f = typeof(Sim.GallopAround).GetField("kPathLengthTuning", BindingFlags.Static | BindingFlags.NonPublic);
            GameObject.RunAroundPathLengthTuning legs = f == null ? null : f.GetValue(null) as GameObject.RunAroundPathLengthTuning;
            if (legs == null) return "the lengths of a gallop were not found; verdict: SETUP";
            if (NclWorldActive()) return "active lot is world, every horse on open land counts as seen; verdict: SETUP";
            Sim horse = NclSim(1);
            List<Vector3> fields = NclFields(horse);
            Dictionary<string, int> skipped = new Dictionary<string, int>();
            DateAndTime begin = SimClock.CurrentTime();
            string tries = "";
            int ran = 0, looked = 0;
            while (looked < fields.Count && ran < kNclTries && SimClock.ElapsedTime(TimeUnit.Minutes, begin) < kNclLastTry)
            {
                string line, no = NclReady(horse, fields[looked], legs);
                looked++;
                if (no == "horse gone") return "the horse is gone" + tries + "; verdict: SETUP";
                if (no != null)
                {
                    int n;
                    skipped.TryGetValue(no, out n);
                    skipped[no] = n + 1;
                    continue;
                }
                int end = NclGallopTry(horse, out line);
                if (end < 0) return line + tries + "; verdict: SETUP";
                if (end > 0) return line + "; tries before it " + ran + tries + NclSkipped(fields.Count, looked, skipped) + "; verdict: " + (end == 1 ? "BROKEN" : ShortcutOn("needclock") ? "FIXED" : "NOBUG");
                ran++;
                tries += "; try " + ran + ": " + line;
            }
            return "no gallop of an unseen horse lasted, tries " + ran + NclSkipped(fields.Count, looked, skipped) + tries + "; verdict: SETUP";
        }

        static string NclSkipped(int fields, int looked, Dictionary<string, int> skipped)
        {
            string line = "; fields " + fields + ", looked at " + looked + ", skipped";
            if (skipped.Count == 0) return line + " 0";
            foreach (KeyValuePair<string, int> k in skipped) line += " " + k.Value + " (" + k.Key + ")";
            return line;
        }

        // 1: still galloping after the whole time, 2: over with a full need, 0: shows nothing, -1: the horse is gone
        static int NclGallopTry(Sim horse, out string line)
        {
            CommodityKind[] calm = { CommodityKind.Hunger, CommodityKind.HorseThirst, CommodityKind.Energy };  // a hungry, thirsty or tired horse ends its gallop
            foreach (CommodityKind k in calm) horse.Motives.SetValue(k, horse.Motives.GetMax(k));
            horse.Motives.SetValue(CommodityKind.HorseExercise, kNclGallopNeed);
            bool on = ShortcutOn("needclock"), stress = Sim.GallopAround.HorseHasStressBuffs(horse);
            int slot = on ? kNeedClockSlot + 1 : kNeedClockSlot, before = PatchCounters()[slot];
            InteractionInstance ii = NclOrder(Sim.GallopAround.Singleton as InteractionDefinition, horse, horse);
            if (ii == null) { line = "the gallop was not taken, stressed " + stress; return 0; }
            DateAndTime start = SimClock.CurrentTime();
            bool ran = false, over = false, seen = false, way = false;
            float passed = 0f, metres = 0f, early = 0f, game = 0f, due = 0f, age = 0f, need = kNclGallopNeed;
            ExitReason why = ExitReason.None;
            Vector3 last = horse.Position;
            while (passed < kNclGallopMinutes && !over && !seen)
            {
                Simulator.Sleep(5);
                if (horse.HasBeenDestroyed) { line = "the horse is gone"; return -1; }
                passed = SimClock.ElapsedTime(TimeUnit.Minutes, start);
                seen = horse.Autonomy.IsSufficientlyOnScreenForHighLODSimulation;
                over = !horse.InteractionQueue.HasInteraction(ii);
                metres += (horse.Position - last).Length();
                last = horse.Position;
                if (passed <= kNclGallopMinutes - 15) early = metres;
                bool now = horse.CurrentInteraction == ii;
                ran |= now;
                // Also in the pass in which the order is gone: it ends right after its last exit reason, and that stays until the next order starts.
                if (now || over) { why |= horse.ExitReason; need = horse.Motives.GetValue(CommodityKind.HorseExercise); }
                CommodityStage stage = ii.ActiveStage as CommodityStage;
                if (!now || stage == null) continue;
                way = true;
                game = stage.TotalTime();
                due = NclMinutes(stage, CommodityKind.HorseExercise);
                age = SimClock.ElapsedTime(TimeUnit.Minutes, (DateAndTime)sNclStart.GetValue(stage));
            }
            int asked = PatchCounters()[slot] - before;
            bool full = need >= 90f;
            line = "gallop of an unseen horse, autonomous " + ii.Autonomous + ", ran " + ran + ", way found " + way + ", seen " + seen + ", over " + over + " after " + (int)passed + " sim-min and " + (int)metres
                + " m (" + (int)(metres - early) + " m in the last 15), exit " + why + ", exercise " + (int)need + ", stressed " + stress + " then " + Sim.GallopAround.HorseHasStressBuffs(horse)
                + ", due after " + (int)due + " sim-min, the order's own time " + (int)game + ", " + (on ? "ended by the fix " : "would end ") + asked;
            if (!ran || !way || seen) return 0;
            if (!over) return !full && age > due && metres >= kNclMoved && metres - early >= kNclMovedLate ? 1 : 0;
            return full && passed >= 30f && (!on || asked > 0) ? 2 : 0;
        }

        // An order of a played Sim on an animal. It stands in the queue while one question is asked and is taken out again before anything else runs.
        [DoesntRequireTuning]
        public sealed class NclPlayedOrder : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, NclPlayedOrder>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Test order"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }

            protected override bool Run() { return true; }
        }

        // Asks with such an order in the queue. False: no played Sim took it.
        static bool NclWithOrder(Sim animal, NclAsk ask)
        {
            if (Household.ActiveHousehold == null) return false;
            foreach (Sim m in Household.ActiveHousehold.AllActors)
            {
                if (m == null || m.HasBeenDestroyed || m.InteractionQueue == null) continue;
                InteractionInstance order = NclPlayedOrder.Singleton.CreateInstance(animal, m, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!m.InteractionQueue.Add(order)) continue;
                try { ask(); }
                finally { m.InteractionQueue.CancelInteraction(order, false); }
                return true;
            }
            return false;
        }

        static bool NclAt(Sim s, Lot lot) { return LotManager.GetLotAtPoint(s.Position) == lot; }

        static Sim NclStray()
        {
            Sim s = null;
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            d.FirstName = "Mia";
            d.LastName = kNclName;
            if (PetPoolManager.AddPet(PetPoolType.StrayCat, d))
            {
                sNclMade.Add(d);
                s = d.Instantiate(sNclFrom.EntryPoint());
            }
            else
            {
                d.Dispose();
                List<SimDescription> pool = PetPoolManager.GetPetsByType(PetPoolType.StrayCat);
                if (pool != null)
                    foreach (SimDescription p in pool)
                        if (p != null && p.CreatedSim == null) { s = sNclLent = p.Instantiate(sNclFrom.EntryPoint()); break; }
            }
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            return NclPut(s, sNclFrom) ? s : null;
        }

        // The watchdog's question about a stray on its way out, asked directly. null = asked, else why not.
        static string NclStrayForce(out bool kept, out bool gone)
        {
            kept = gone = false;
            Sim s = NclStray();
            if (s == null) return "no stray cat to be had";
            Simulator.Sleep(5);
            if (!s.SimDescription.IsStray || !TownieUnseen(s, null)) return "the cat is no unseen stray";
            InteractionInstance way = Sim.GoToVirtualHome.GoToVirtualHomeInternal.Singleton.CreateInstance(sNclTo, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            bool faded = false;
            if (!NclWithOrder(s, delegate { faded = PlaStray(s, way); })) return "no played Sim took the order";
            kept = !faded;
            if (!faded) PlaStray(s, way);
            DateAndTime start = SimClock.CurrentTime();
            while (!s.HasBeenDestroyed && SimClock.ElapsedTime(TimeUnit.Minutes, start) < 5f) Simulator.Sleep(10);
            gone = s.HasBeenDestroyed;
            return null;
        }

        // The raccoon by the game's own order; the horse's visit by the question alone, because a visit needs someone at home.
        static string NclWalkForce()
        {
            string miss = NclMissing();
            if (miss != null) return miss;
            Sim horse = NclSim(1), rac = NclSim(2);
            sPlaLast.Remove(horse.ObjectId.Value);
            sPlaLast.Remove(rac.ObjectId.Value);
            if (!NclPut(horse, sNclFrom) || !NclPut(rac, sNclFrom)) return "no place for the animals; verdict: SETUP";
            Simulator.Sleep(5);
            if (!NclLotOk(sNclTo) || !TownieUnseen(horse, null) || !TownieUnseen(rac, null)) return "somebody looks at the animals or the house; verdict: SETUP";
            PlaBefore(horse, sNclTo, false, "visitlot", null);
            bool company = NclAt(horse, sNclTo);  // with followers: never
            if (!NclWithOrder(horse, delegate { PlaBefore(horse, sNclTo, true, "visitlot", null); })
                || !NclWithOrder(rac, delegate { PlaBefore(rac, sNclTo, true, "gotolot", null); })) return "no played Sim took the order; verdict: SETUP";
            bool wanted = NclAt(horse, sNclTo) || NclAt(rac, sNclTo);  // a played Sim has an order on them: never
            PlaBefore(rac, sNclTo, true, "gotolot", GoToLot.Singleton.CreateInstance(sNclTo, rac, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            bool sent = NclAt(rac, sNclTo);  // the player's own order to the animal: never
            PlaBefore(horse, sNclTo, true, "visitlot", null);
            bool visit = NclAt(horse, sNclTo);
            if (!NclPut(horse, sNclFrom)) return "no place for the horse; verdict: SETUP";
            PlaBefore(horse, sNclTo, true, "visitlot", null);
            bool again = NclAt(horse, sNclTo);  // a second time within 6 hours: never
            InteractionInstance ii = NclOrder(GoToLot.Singleton, rac, sNclTo);
            if (ii == null) return "the raccoon did not take the order; verdict: SETUP";
            DateAndTime start = SimClock.CurrentTime();
            bool ran = false, there = false;
            while (!there && SimClock.ElapsedTime(TimeUnit.Minutes, start) < kNclWalkMinutes)
            {
                Simulator.Sleep(10);
                if (rac.HasBeenDestroyed) return "the raccoon is gone; verdict: SETUP";
                ran |= rac.CurrentInteraction == ii;
                there = NclAt(rac, sNclTo);
            }
            string walk = (int)SimClock.ElapsedTime(TimeUnit.Minutes, start) + " sim-min";
            bool kept, gone;
            string no = NclStrayForce(out kept, out gone);
            if (no != null) return no + "; verdict: SETUP";
            string line = "raccoon " + (int)(sNclTo.Position - sNclFrom.Position).Length() + " m from its goal, ran " + ran + ", there " + there + " after " + walk
                + "; visiting horse there " + visit + ", stray gone " + gone + "; must be False: with company " + company + ", wanted by a played Sim " + wanted + ", stray wanted " + !kept
                + ", sent by the player " + sent + ", again " + again;
            if (!ran && !there) return line + "; verdict: SETUP";
            return line + "; verdict: " + (company || wanted || sent || again || !kept || there != visit || there != gone ? "MIXED" : !there ? "BROKEN" : ShortcutOn("petlonghomeall") ? "FIXED" : "NOBUG");
        }

        static string NclClean()
        {
            int bad = 0, n = sNclMade.Count;
            for (int i = n - 1; i >= 0; i--)
                try
                {
                    SimDescription d = sNclMade[i];
                    Sim s = d.CreatedSim;
                    if (d.Household != null && d.Household.IsPetHousehold) PetPoolManager.RemovePet(PetPoolType.StrayCat, d);  // never the household of all strays
                    else if (d.Household != null) d.Household.Remove(d);  // the last one takes the test family along
                    if (s != null && !s.HasBeenDestroyed) { sPlaLast.Remove(s.ObjectId.Value); MovedSims().Remove(s.FullName); s.Destroy(); }
                    d.Dispose();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; DiagLine("needclock clean: " + e.GetType().Name + " " + e.Message); }
            sNclMade.Clear();
            if (sNclLent != null && !sNclLent.HasBeenDestroyed) sNclLent.Destroy();  // back to the pool, as before
            sNclLent = null;
            NclNoFires();
            sNclFrom = sNclTo = null;
            sNclSaid = sNclAsked = "";
            return "cleaned " + n + " test Sims, failed " + bad;
        }

        static object NclCheck(string sw, string what, int slot, NclStep force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sNclBusy)
            {
                if (what == "clean" && sNclAsked != key) sNclCleanKey = key;
                return head + "running";
            }
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "make" && what != "force" && what != "clean") return head + "unknown word";
            if (sNclSaid.Length > 0 && sNclAsked == key) return head + sNclSaid;
            sNclBusy = true;
            sNclCleanKey = null;
            sNclAsked = key;
            sNclSaid = "";
            Simulator.AddObject(new LoopTask(delegate
            {
                try
                {
                    NclRun(head, key, what, slot, force);
                    if (sNclCleanKey != null) NclRun("needclock clean at the end of the step: ", sNclCleanKey, "clean", slot, null);
                }
                finally { sNclBusy = false; }
            }));
            return head + "running";
        }

        static void NclRun(string head, string key, string what, int slot, NclStep force)
        {
            string r;
            try
            {
                if (what == "clean") r = NclClean();
                else if (what == "make") { NclClean(); r = NclMake(); }
                else
                {
                    int[] c = PatchCounters();
                    c[slot] = c[slot + 1] = c[slot + 2] = 0;
                    r = force();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            sNclSaid = r;
            sNclAsked = key;
            DiagLine(head + r);
        }

        public static object NeedClockCheck(string what) { return NclCheck("needclock", what, kNeedClockSlot, NclGallopForce); }
        public static object PetLongHomeAllCheck(string what) { return NclCheck("petlonghomeall", what, kPetAllSlot, NclWalkForce); }
    }
}
