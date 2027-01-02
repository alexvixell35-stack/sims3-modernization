using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of SearchOnce.cs (docs/12762). Every step runs in a task of its own: ask the same step again until the answer is there.
    // fglnonce "force": searches that must fail everywhere (the engine walks the whole lot, every spot is refused), by EA's own body and by ours, counted and timed.
    // fglnonce "compare": many ordinary searches from many starts; EA's body, ours with the switch as if off, ours as it is; the spot must be the same
    // in all three, except where another switch of ours takes another one on purpose (then only found or not). Nothing is put into the world. With the switch off it answers at once.
    // passoutonce "force": a test Sim collapses without room (the search is answered "no"), then with room. No tuning value, clock or setting of the game is touched.
    public static partial class Fixes
    {
        delegate string FgoStep();

        sealed class FgoSpec
        {
            public string Name; public int S; public FindGoodLocationBooleans B;
            public FgoSpec(string name, int s, FindGoodLocationBooleans b) { Name = name; S = s; B = b; }
        }

        struct FgoAnswer { public bool Found; public Vector3 At; public int N; public uint Us; }

        static readonly List<ObjectGuid> sFgoThings = new List<ObjectGuid>();
        static SimDescription sFgqWho;
        static string sFgoSaid = "", sFgoAsked = "";
        static bool sFgoBusy;
        const uint kFgoGapUs = 35000;            // ts3native [FglMemo] forgets failed tests after 30 ms: no arm may live on the one before
        const uint kFgoBudgetUs = 45000000;      // "compare" ends after this much search time, an equal part for each lot

        static object FgoCheck(string sw, string what, int slot, FgoStep make, FgoStep force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (sFgoBusy) return head + "running";
            if (sFgoAsked == key) return head + sFgoSaid;  // asked again: the same answer
            FgoStep step = what == "make" ? make : what == "force" ? force : what == "clean" ? new FgoStep(FgoClean) : what == "compare" && sw == "fglnonce" ? new FgoStep(FgoCompare) : null;
            if (step == null) return head + "make, force, compare, result or clean";
            sFgoBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { FgoRun(head, key, what, slot, step); }
                finally { sFgoBusy = false; }
            }));
            return head + "running";
        }

        static void FgoRun(string head, string key, string what, int slot, FgoStep step)
        {
            string r;
            try
            {
                if (what == "make") { FgoClean(); Simulator.Sleep(1u); }
                if (what == "force") for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                r = step();
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sFgoDeaf = false; sFgoAsBefore = false; sFgqTest = null; }
            sFgoSaid = r;
            sFgoAsked = key;
            DiagLine(head + r);
        }

        static Lot FgoHome() { return Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome; }

        static string FgoClean()
        {
            string bad = "";
            int n = sFgoThings.Count;
            foreach (ObjectGuid id in sFgoThings)
                try
                {
                    GameObject o = GameObject.GetObject(id) as GameObject;
                    if (o != null && !o.HasBeenDestroyed) o.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " thing " + e.GetType().Name; }
            sFgoThings.Clear();
            if (sFgqWho != null)
                try
                {
                    n++;
                    Sim s = sFgqWho.CreatedSim;
                    if (sFgqWho.Household != null) sFgqWho.Household.Remove(sFgqWho);
                    if (s != null) s.Destroy();
                    sFgqWho.Dispose();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " Sim " + e.GetType().Name; }
            sFgqWho = null;
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // ---- fglnonce ------------------------------------------------------------------------------------------------------

        const FindGoodLocationBooleans kFgoUsual = FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable;
        const int kFgoAll = 0x7F;   // FindGoodLocationStrategies.All
        static readonly string[] sFgoNames = new string[] { "dogDigHole", "SocialJigTwoPerson", "SleepingJig", "igloo" };

        static IGameObject FgoThing(string name)
        {
            for (int i = 0; i < sFgoNames.Length; i++)
                if (sFgoNames[i] == name) return i < sFgoThings.Count ? GameObject.GetObject(sFgoThings[i]) as IGameObject : null;
            return null;
        }

        static string FgoMake()
        {
            string got = "";
            bool all = true;
            foreach (string name in sFgoNames)
            {
                IGameObject o = name == "dogDigHole" ? GlobalFunctions.CreateObjectOutOfWorld(name, ProductVersion.EP5) as IGameObject
                    : name == "igloo" ? GlobalFunctions.CreateObjectOutOfWorld(name, ProductVersion.EP8) as IGameObject : GlobalFunctions.CreateObjectOutOfWorld(name) as IGameObject;
                bool right = o != null && !(o is FailureObject);
                sFgoThings.Add(o == null ? ObjectGuid.InvalidObjectGuid : o.ObjectId);
                got += name + " " + right + ", ";
                all &= right;
            }
            bool home = FgoHome() != null, hooks = sFgoReady && sFibNearbyReady, sane = ShortcutOn("fglnsaneany") && ShortcutOn("fglnsaneanyhh");
            return got + "a home lot " + home + ", both swaps in place " + hooks + ", fglnsaneany on " + sane + "; ready " + (all && home && hooks && sane);
        }

        static void FgoGap() { uint t = SrcNowUs(); while (unchecked(SrcNowUs() - t) < kFgoGapUs) { } }

        // arm 0 EA's own body, 1 ours with the switch as if off, 2 ours as it is
        static FgoAnswer FgoAsk(int arm, IGameObject o, Vector3 start, int s, FindGoodLocationBooleans b)
        {
            FgoAnswer a = new FgoAnswer();
            Vector3 p = start, f = Vector3.UnitZ;
            sFgfMemo.Clear();   // fglnmemo (FglFamily.cs) would let one arm answer for the next
            int n0 = sFgoNative;
            uint t0 = SrcNowUs();
            sFgoAsBefore = arm == 1;
            try
            {
                a.Found = arm == 0 ? FibNearbyHook.NearbyOrig(o, null, ref p, ref f, 0f, (GlobalFunctions.FindGoodLocationStrategies)s, b)
                    : GlobalFunctions.FindGoodLocationNearby(o, null, ref p, ref f, 0f, (GlobalFunctions.FindGoodLocationStrategies)s, b);
            }
            finally { sFgoAsBefore = false; }
            a.Us = unchecked(SrcNowUs() - t0);
            a.N = sFgoNative - n0;
            a.At = p;
            return a;
        }

        static int FgoRoom(Vector3 p)
        {
            LotLocation l = LotLocation.Invalid;
            ulong lot = World.GetLotLocation(p, ref l);
            return lot == 0 ? -1 : World.GetRoomId(lot, l, eRoomDefinition.LightBlocking);
        }

        static Vector3 FgoPoint(Lot lot, int corner, float f)
        {
            Vector3 mid = lot.GetCenterPosition(), k = lot.Corners[corner];
            float x = mid.x + (k.x - mid.x) * f, z = mid.z + (k.z - mid.z) * f;
            return new Vector3(x, World.GetTerrainHeight(x, z), z);
        }

        // A point under a house with a foundation has room 0 as well, so the level above must be open too.
        static bool FgoGarden(Vector3 p)
        {
            LotLocation l = LotLocation.Invalid;
            ulong lot = World.GetLotLocation(p, ref l);
            if (lot == 0 || World.GetRoomId(lot, l, eRoomDefinition.LightBlocking) != 0 || !World.IsPositionOutside(p)) return false;
            return World.GetRoomId(lot, new LotLocation(l.mX, l.mZ, (sbyte)(l.mLevel + 1), 0), eRoomDefinition.LightBlocking) <= 0;
        }

        // Where things stand in up to two rooms of the lot: terrain height would be under the floor of a house on a foundation.
        static List<Vector3> FgoRooms(Lot lot)
        {
            List<Vector3> l = new List<Vector3>();
            List<int> seen = new List<int>();
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(lot))
            {
                if (o == null || o is Sim || o.HasBeenDestroyed || !o.InWorld || o.RoomId <= 0 || o.Parent != null || seen.Contains(o.RoomId)) continue;
                Vector3 p = World.SnapToFloor(o.Position);
                if (FgoRoom(p) <= 0 || LotManager.GetLotAtPoint(p) != lot) continue;
                seen.Add(o.RoomId);
                l.Add(p);
                if (l.Count == 2) break;
            }
            return l;
        }

        // Up to five points in the garden and two in rooms, in turns, so that a search budget that ends early still has both.
        static List<Vector3> FgoStarts(Lot lot)
        {
            List<Vector3> l = new List<Vector3>(), rooms = FgoRooms(lot);
            int garden = 0;
            for (int k = 0; k < 5; k++)
            {
                for (int i = 0; i < 3; i++)
                {
                    Vector3 p = FgoPoint(lot, k % 4, k == 4 ? 0.1f * i : 0.8f - 0.15f * i);
                    if (!FgoGarden(p)) continue;
                    l.Add(p); garden++;
                    break;
                }
                if (k < rooms.Count) l.Add(rooms[k]);
            }
            return l;
        }

        static string FgoForce()
        {
            Lot home = FgoHome();
            if (home == null) return "no played family with a home; verdict: NOT TESTED";
            Vector3 outside = Vector3.Invalid, inside = Vector3.Invalid;
            bool hasOut = false, hasIn = false;
            foreach (Vector3 p in FgoStarts(home))
            {
                int room = FgoRoom(p);
                if (room <= 0 && !hasOut) { outside = p; hasOut = true; }
                if (room > 0 && !hasIn) { inside = p; hasIn = true; }
            }
            if (!hasOut) return "no start in the garden of the home lot; verdict: NOT TESTED";
            int s = kFgoAll & ~FglFamilyCore.kSamePosition;     // as a dog that digs by itself
            string line = "";
            bool premise = true, never = true, more = false, fewer = true;
            int[] c = PatchCounters();
            for (int i = 0; i < 4; i++)
            {
                string name = i == 0 ? "dogDigHole" : i == 1 ? "SocialJigTwoPerson" : i == 2 ? "SleepingJig" : "SocialJigTwoPerson";
                if (i == 3 && !hasIn) break;    // said in the line below
                IGameObject o = FgoThing(name);
                if (o == null) return name + " is gone; verdict: NOT TESTED";
                FindGoodLocationBooleans b = i == 0 ? kFgoUsual | FindGoodLocationBooleans.LocatorMustBeOnGrassDirtOrSand : kFgoUsual;
                Vector3 at = i == 3 ? inside : outside;
                FgoAnswer ea, before, now;
                int last0 = c[kFgfSaneEa];
                sFgoDeaf = true;
                try
                {
                    FgoGap(); ea = FgoAsk(0, o, at, s, b);
                    FgoGap(); before = FgoAsk(1, o, at, s, b);
                    FgoGap(); now = FgoAsk(2, o, at, s, b);
                }
                finally { sFgoDeaf = false; }
                line += name + (i == 3 ? " from a room" : " from the garden") + ": game " + ea.N + " searches " + ea.Us / 1000 + " ms, as before " + before.N + " in " + before.Us / 1000 + " ms, now "
                    + now.N + " in " + now.Us / 1000 + " ms; ";
                never &= !ea.Found && !before.Found && !now.Found;
                if (i < 3) { premise &= ea.N == 4 && c[kFgfSaneEa] - last0 >= 2; more |= now.N > ea.N; fewer &= now.N <= ea.N && now.N < before.N; }
                else fewer &= now.N < before.N;
                Simulator.Sleep(1u);
            }
            line += "the case from a room ran " + hasIn + ", nothing found by any " + never + ", last stage reached " + premise + "; verdict: ";
            if (!premise || !never) return line + "NOT TESTED";
            return line + (more ? "BROKEN" : fewer ? "FIXED" : "NOBUG");
        }

        static List<FgoSpec> FgoSpecs(string name)
        {
            List<FgoSpec> l = new List<FgoSpec>();
            int far = FglFamilyCore.kSameRoom | FglFamilyCore.kOutdoors | FglFamilyCore.kAnywhere, noSpot = kFgoAll & ~FglFamilyCore.kSamePosition;
            if (name == "dogDigHole") l.Add(new FgoSpec("dig", noSpot, kFgoUsual | FindGoodLocationBooleans.LocatorMustBeOnGrassDirtOrSand));
            if (name == "SocialJigTwoPerson")
            {
                l.Add(new FgoSpec("usual", kFgoAll, kFgoUsual));
                l.Add(new FgoSpec("not routable", noSpot, FindGoodLocationBooleans.PreferEmptyTiles));
                l.Add(new FgoSpec("lot only", FglFamilyCore.kSameLot, kFgoUsual | FindGoodLocationBooleans.TemporaryPlacement));
            }
            if (name == "SleepingJig") l.Add(new FgoSpec("collapse", kFgoAll, kFgoUsual));
            if (name == "igloo")
            {
                l.Add(new FgoSpec("usual", noSpot, FindGoodLocationBooleans.Routable));
                l.Add(new FgoSpec("grass", far, FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.LocatorMustBeOnGrass));
            }
            else l.Add(new FgoSpec("carpet outdoors", far & ~FglFamilyCore.kSameRoom, kFgoUsual | FindGoodLocationBooleans.LocatorMustBeOnCarpet));  // no carpet out there: only the last stage finds a spot
            return l;
        }

        static bool FgoNear(FgoAnswer a, FgoAnswer b) { return a.Found == b.Found && (!a.Found || (a.At - b.At).Length() < 0.05f); }

        // The home lot and five more, evenly picked from all lots of the town.
        static List<Lot> FgoLots(Lot home)
        {
            List<Lot> l = new List<Lot>(), all = new List<Lot>();
            l.Add(home);
            foreach (Lot x in LotManager.AllLots) if (x != null && x != home && !x.IsWorldLot && !x.IsDivingLot && x.LotType != LotType.Tutorial) all.Add(x);
            for (int i = 0; i < 5 && all.Count >= 5; i++) l.Add(all[i * all.Count / 5]);
            return l;
        }

        // Is "want" one of the answers this arm gives? The engine may have two equal spots, one of them rarely, so the same question is put up to 40 times more.
        // 0 yes, its first answer; 1 yes, a later one; 2 never. foundOnly: found or not is enough.
        static int FgoSeen(int arm, IGameObject o, Vector3 at, FgoSpec q, FgoAnswer first, FgoAnswer want, bool foundOnly, ref uint spent)
        {
            FgoAnswer a = first;
            for (int i = 0; ; i++)
            {
                if (foundOnly ? a.Found == want.Found : FgoNear(a, want)) return i == 0 ? 0 : 1;
                if (i == 40) return 2;
                a = FgoAsk(arm, o, at, q.S, q.B);
                spent += a.Us;
            }
        }

        // What "compare" has counted so far.
        sealed class FgoTally
        {
            public int Cases, Indoor, None, Last, Sane, Adjoin, Different, AsGame, Other, Loose, CheapNo, CheapWrong, Lots;
            public int[] N = new int[3];
            public string First = "";
        }

        static bool FgoCase(FgoTally y, string name, FgoSpec q, Vector3 at, int room, ref uint spent)
        {
            IGameObject o = FgoThing(name);
            if (o == null) return false;
            int[] c = PatchCounters();
            FgoAnswer ea = FgoAsk(0, o, at, q.S, q.B), was = FgoAsk(1, o, at, q.S, q.B);
            int saneFound = c[kFgfSaneFound], lastRun = c[kFgfSaneEa], adj = c[kFgfAdjFound], near = sFglnStops;
            FgoAnswer now = FgoAsk(2, o, at, q.S, q.B);
            spent += ea.Us + was.Us + now.Us;
            bool bySane = c[kFgfSaneFound] > saneFound, byLast = c[kFgfSaneEa] > lastRun && now.Found;
            // switches that take another spot than the game on purpose: fglnsaneany, fglnadjroom (docs/931), fglnnearspot (docs/675)
            bool byAdj = c[kFgfAdjFound] > adj, meant = bySane || byAdj || sFglnStops > near;
            int old = FgoSeen(1, o, at, q, was, now, false, ref spent), game = FgoSeen(0, o, at, q, ea, now, meant, ref spent);
            // the question of docs/12762 that is still open: does one search without any condition foresee a miss?
            Vector3 p, f;
            uint t0 = SrcNowUs();
            bool cheap = World.FindGoodLocation(o.ObjectId, new World.FindGoodLocationParams(at, FindGoodLocationBooleans.None), null, out p, out f);
            spent += unchecked(SrcNowUs() - t0);
            if (!cheap) { y.CheapNo++; if (ea.Found || now.Found) y.CheapWrong++; }
            y.Cases++;
            if (room > 0) y.Indoor++;
            if (!ea.Found) y.None++;
            if (byLast) y.Last++;
            if (bySane) y.Sane++;
            else if (meant) y.Adjoin++;
            if (old == 1 || game == 1) y.Loose++;
            // The engine tries the facings of a tile from a random one on, so two answers a metre apart can both be right. The measure is the
            // game's own body: an answer that is the game's spot is right, also when our chain as before gave the other one.
            bool asGame = old == 2 && game != 2 && !meant;
            if (asGame) y.AsGame++;
            else if (old == 2) y.Different++;
            if (game == 2) y.Other++;
            y.N[0] += ea.N; y.N[1] += was.N; y.N[2] += now.N;
            if ((old == 2 && !asGame || game == 2) && y.First.Length == 0)
                y.First = name + " " + q.Name + " at " + at.x.ToString("0.0") + "," + at.z.ToString("0.0") + " room " + room + ": game " + FgoSay(ea) + ", as before " + FgoSay(was) + ", now " + FgoSay(now);
            return true;
        }

        // The walk through lots, starts, things and questions lives in fields: FgoCompare sleeps between two questions, and a task that
        // sleeps may not hold our own types or an enumerator on its stack.
        static FgoTally sFgoTally;
        static List<Lot> sFgoCmpLots;
        static List<Vector3> sFgoCmpStarts;
        static List<FgoSpec> sFgoCmpSpecs;
        static int sFgoLotAt, sFgoStartAt, sFgoNameAt, sFgoSpecAt, sFgoLotCases;
        static uint sFgoSpent, sFgoShare;
        static string sFgoStop = "";

        static string FgoCompare()
        {
            if (!ShortcutOn("fglnonce")) return "switch off, nothing to compare; enough True, different 0, other spot than the game 0";
            if (!FgoCompareStart()) return "no played family with a home; verdict: NOT TESTED";
            while (FgoCompareNext()) Simulator.Sleep(0u);
            string said = sFgoStop.Length > 0 ? sFgoStop : FgoCompareLine(sFgoTally);
            sFgoTally = null; sFgoCmpLots = null; sFgoCmpStarts = null; sFgoCmpSpecs = null;
            return said;
        }

        static bool FgoCompareStart()
        {
            Lot home = FgoHome();
            if (home == null) return false;
            sFgoTally = new FgoTally();
            sFgoCmpLots = new List<Lot>(FgoLots(home));
            sFgoShare = kFgoBudgetUs / (uint)sFgoCmpLots.Count;      // so that one big lot cannot use it all
            sFgoCmpStarts = null; sFgoCmpSpecs = null;
            sFgoLotAt = 0; sFgoStop = "";
            return true;
        }

        // Asks one question. False = all done, or a test thing is gone (sFgoStop).
        static bool FgoCompareNext()
        {
            while (sFgoLotAt < sFgoCmpLots.Count)
            {
                if (sFgoCmpStarts == null)
                {
                    sFgoCmpStarts = new List<Vector3>(FgoStarts(sFgoCmpLots[sFgoLotAt]));
                    sFgoStartAt = 0; sFgoNameAt = 0; sFgoSpecAt = 0; sFgoCmpSpecs = null; sFgoSpent = 0; sFgoLotCases = sFgoTally.Cases;
                }
                if (sFgoStartAt >= sFgoCmpStarts.Count || sFgoSpent > sFgoShare)
                {
                    if (sFgoTally.Cases > sFgoLotCases) sFgoTally.Lots++;
                    sFgoCmpStarts = null; sFgoLotAt++;
                    continue;
                }
                if (sFgoNameAt >= sFgoNames.Length) { sFgoNameAt = 0; sFgoStartAt++; continue; }
                string name = sFgoNames[sFgoNameAt];
                if (sFgoCmpSpecs == null) { sFgoCmpSpecs = new List<FgoSpec>(FgoSpecs(name)); sFgoSpecAt = 0; }
                if (sFgoSpecAt >= sFgoCmpSpecs.Count) { sFgoCmpSpecs = null; sFgoNameAt++; continue; }
                Vector3 at = sFgoCmpStarts[sFgoStartAt];
                if (FgoCase(sFgoTally, name, sFgoCmpSpecs[sFgoSpecAt++], at, FgoRoom(at), ref sFgoSpent)) return true;
                sFgoStop = name + " is gone; verdict: NOT TESTED";
                return false;
            }
            return false;
        }

        static string FgoCompareLine(FgoTally y)
        {
            string line = y.Cases + " searches on " + y.Lots + " lots, " + y.Indoor + " from a room, " + y.None + " without any spot, " + y.Last + " answered by the last stage, " + y.Sane
                + " by our routable spot, " + y.Adjoin + " by our adjoining rooms or near spot; engine searches: game " + y.N[0] + ", as before " + y.N[1] + ", now " + y.N[2]
                + "; asked again because the engine had two answers " + y.Loose + ", the game's spot but not ours as before " + y.AsGame + "; one search without conditions said no " + y.CheapNo + " times, wrong " + y.CheapWrong + " times; enough "
                + (y.Cases >= 60 && y.Lots >= 4 && y.Indoor > 0 && y.Last > 0) + ", different " + y.Different + ", other spot than the game " + y.Other;
            return line + (y.First.Length == 0 ? "" : " (first: " + y.First + ")");
        }

        static string FgoSay(FgoAnswer a) { return a.Found ? a.At.x.ToString("0.0") + "," + a.At.y.ToString("0.0") + "," + a.At.z.ToString("0.0") : "none"; }

        // ---- passoutonce ---------------------------------------------------------------------------------------------------

        static string FgqMake()
        {
            Lot home = FgoHome();
            if (home == null) return "a played family with a home False; ready False";
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            sFgqWho = d;
            d.FirstName = "Wendy";
            d.LastName = "Fgqrest";
            Household h = Household.Create();
            h.Name = "Fgqrest";
            h.Add(d);
            Sim s = d.Instantiate(home.GetCenterPosition());
            if (s == null) return "a test Sim False; ready False";
            s.Autonomy.IncrementAutonomyDisabled();
            bool there = false;
            for (int k = 0; k < 8 && !there; k++)
            {
                Vector3 p = FgoPoint(home, k % 4, k < 4 ? 0.8f : 0.55f), f = Vector3.UnitZ;
                if (!FgoGarden(p) || !GlobalFunctions.FindGoodLocationNearby(s, ref p, ref f) || LotManager.GetLotAtPoint(p) != home || !FgoGarden(p)) continue;
                s.SetPosition(p);
                s.SetForward(f);
                there = true;
            }
            return "a played family with a home True, a test Sim True, in the garden " + there + ", swap in place " + sFibNearbyReady + "; ready " + (there && sFibNearbyReady);
        }

        // One collapse as the alarm of the moodlet orders it. Says whether it was taken, ended, and whether she slept.
        static void FgqCollapse(Sim s, out bool taken, out bool ended, out bool slept)
        {
            slept = false; ended = false;
            BuffExhausted.PassOut i = BuffExhausted.PassOut.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, false) as BuffExhausted.PassOut;
            taken = false;
            if (i == null) return;
            i.IgnoreExhaustedBuff = true;       // she is not exhausted; a knock-out orders it the same way
            i.PassOutMinutesOverride = 3f;
            taken = s.InteractionQueue.AddNext(i);
            DateAndTime start = SimClock.CurrentTime();
            while (taken && !ended && SimClock.ElapsedTime(TimeUnit.Minutes, start) < 120f)
            {
                Simulator.Sleep(1u);
                if (s.HasBeenDestroyed) return;
                slept |= s.IsSleeping && s.CurrentInteraction == i;
                ended = !s.InteractionQueue.HasInteraction(i);
            }
        }

        static string FgqForce()
        {
            Sim s = sFgqWho == null ? null : sFgqWho.CreatedSim;
            if (s == null || s.HasBeenDestroyed) return "the test Sim is gone; verdict: NOT TESTED";
            int[] c = PatchCounters();
            bool taken, ended, slept;
            Vector3 from = s.Position;
            sFgqAsked = 0; sFgqAgain = 0;
            sFgqTest = s;
            try { FgqCollapse(s, out taken, out ended, out slept); }
            finally { sFgqTest = null; }
            int asked = sFgqAsked, again = sFgqAgain, skipped = c[kFgqDone];
            float walked = s.HasBeenDestroyed ? -1f : (s.Position - from).Length();
            string line = "without room: order taken " + taken + ", over " + ended + ", fell asleep " + slept + ", searches " + asked + ", again from the same place " + again + ", repeats spared " + skipped
                + ", walked " + walked.ToString("0.0") + " m; ";
            bool premise = taken && ended && !slept && asked > 0;
            if (!premise) return line + "verdict: NOT TESTED";
            bool taken2, ended2, slept2;
            int would0 = c[kFgqWould] + c[kFgqDone];
            FgqCollapse(s, out taken2, out ended2, out slept2);
            bool room = taken2 && ended2 && slept2 && c[kFgqWould] + c[kFgqDone] == would0;
            line += "with room: order taken " + taken2 + ", over " + ended2 + ", fell asleep " + slept2 + "; as the game does it " + room + "; verdict: ";
            if (!room) return line + "NOT TESTED";
            return line + (again > 0 ? "BROKEN" : skipped > 0 ? "FIXED" : "NOBUG");
        }

        public static object FglnOnceCheck(string what) { return FgoCheck("fglnonce", what, kFgoWould, FgoMake, FgoForce); }
        public static object PassOutOnceCheck(string what) { return FgoCheck("passoutonce", what, kFgqWould, FgqMake, FgqForce); }
    }
}
