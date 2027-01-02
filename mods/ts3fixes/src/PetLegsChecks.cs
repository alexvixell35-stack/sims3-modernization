using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Harness check of PetLegs.cs (docs/12789). "make": a grown horse of a family of its own on an ordinary community lot, where the game finds a whole gallop in at least two of four directions. "force": EA's own order GallopAround in her own queue,
    // up to twenty times from the same place in those directions only, until enough legs were planned; each is ended once she has started to run, the first by itself if it does so soon.
    // Then one gallop is ended while she sleeps in a plan, and in another she is put 4 m aside while a later leg is planned: she must not be back at the old place. "clean" takes her
    // away. The off arm shows that plans here take long enough to tell a plan from an answer of the worker; the on arm needs it. Her legs alone are counted by watching the counters over her own planning: other horses in the
    // town are in them too, so the verdict rests on shares, not on exact numbers. No clock, weather or setting of the game is touched.
    public static partial class Fixes
    {
        const string kPlgName = "Plgtester";
        const int kPlgRounds = 20, kPlgLegs = 40, kPlgWhole = 2;  // gallops at most / legs wanted / directions with a whole gallop a place must have
        static SimDescription sPlgDesc;
        static Vector3 sPlgAt;
        static readonly List<int> sPlgGood = new List<int>();  // the directions (PlgWay) in which the game found a whole gallop from sPlgAt
        static string sPlgSaid = "", sPlgAsked = "";
        static bool sPlgBusy;
        static int sPlgRuns, sPlgAlone, sPlgNone;
        static int sPlgOffLong = -1;  // per cent of the off arm's plans of kPlgLong or more

        // "make", "force" and "clean" run in a task of their own; ask again until the answer is there.
        public static object PetLegsCheck(string what)
        {
            bool on = ShortcutOn("petlegs");
            string head = "petlegs " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            if (sPlgBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + kPlg + "=" + c[kPlg] + ", done " + (kPlg + 1) + "=" + c[kPlg + 1] + ", errors " + (kPlg + 2) + "=" + c[kPlg + 2];
                DiagLine(line);
                return line;
            }
            if (sPlgSaid.Length > 0 && sPlgAsked == key) return head + sPlgSaid;
            if (what != "make" && what != "force" && what != "clean") return head + "unknown word; verdict: SETUP";
            sPlgBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { PlgRun(head, key, what, on); }
                finally { sPlgBusy = false; }
            }));
            return head + "running";
        }

        static void PlgRun(string head, string key, string what, bool on)
        {
            string r;
            try { r = what == "clean" ? PlgClean() : what == "make" ? PlgMake() : PlgForce(on); }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sPlgWatch = null; }
            sPlgSaid = r;
            sPlgAsked = key;
            DiagLine(head + r);
        }

        static Sim PlgSim()
        {
            Sim s = sPlgDesc != null ? sPlgDesc.CreatedSim : null;
            return s == null || s.HasBeenDestroyed ? null : s;
        }

        static string PlgClean()
        {
            SimDescription d = sPlgDesc;
            sPlgDesc = null;
            sPlgGood.Clear();
            if (d == null) return "nothing to clean, failed 0";
            Sim s = d.CreatedSim;
            if (s != null) s.InteractionQueue.CancelAllInteractions();
            MovedSims().Remove(d.FirstName + " " + d.LastName);
            if (d.Household != null) d.Household.Remove(d);
            if (s != null) s.Destroy();
            return "test horse taken away, failed 0";
        }

        // Ordinary community lots, parks and beaches first: they have room.
        static List<Lot> PlgLots()
        {
            List<Lot> lots = new List<Lot>();
            int roomy = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || l == LotManager.ActiveLot || l.IsHouseboatLot() || l.IsDivingLot) continue;
                string kind = l.CommercialLotSubType.ToString();
                if (kind == "kEP10_Resort" || kind == "kEP10_Port" || kind == "kEP6_BigShow" || kind == "kEP1_HiddenTomb") continue;
                if (kind == "kSmallPark" || kind == "kBigPark" || kind == "kBeach") lots.Insert(roomy++, l);
                else lots.Add(l);
            }
            return lots;
        }

        // A free place out of doors on this lot, in the middle or halfway to a corner.
        static bool PlgSpot(Lot l, int i, Sim s, out Vector3 at)
        {
            Vector3 mid = l.GetCenterPosition(), facing;
            if (i > 0) mid = new Vector3((mid.x + l.Corners[i - 1].x) * 0.5f, 0f, (mid.z + l.Corners[i - 1].z) * 0.5f);
            mid.y = World.GetTerrainHeight(mid.x, mid.z);
            return GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(mid), out at, out facing) && LotManager.GetLotAtPoint(at) == l && World.IsPositionOutside(at);
        }

        static string PlgMake()
        {
            PlgClean();
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; verdict: SETUP";
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
            if (d == null) return "no horse made; verdict: SETUP";
            Household family = Household.Create();
            family.Name = kPlgName;
            d.FirstName = "Gina";
            d.LastName = kPlgName;
            family.Add(d);
            sPlgDesc = d;
            List<Lot> lots = PlgLots();
            if (lots.Count == 0) return "no community lot; verdict: SETUP";
            Sim s = d.Instantiate(lots[0].GetCenterPosition());
            if (s == null) return "no horse placed; verdict: SETUP";
            s.Autonomy.IncrementAutonomyDisabled();
            GameObject.RunAroundPathLengthTuning ea = PlgTuning();
            if (ea == null) return "the game's lengths of a gallop not found; verdict: SETUP";
            int tried = 0, best = 0;
            for (int n = 0; n < lots.Count && n < 20; n++)
                for (int i = 0; i < 5; i++)
                {
                    Vector3 at;
                    if (!PlgSpot(lots[n], i, s, out at)) continue;
                    s.SetPosition(at);
                    tried++;
                    Simulator.Sleep(2);  // the lot she stands on is noted a moment later
                    if (s.LotCurrent != lots[n]) continue;
                    int ways = PlgWays(s, at, ea);
                    if (ways > best) best = ways;
                    if (ways < kPlgWhole) continue;
                    sPlgAt = at;
                    return "ready True, on " + lots[n].CommercialLotSubType + ", places tried " + tried + ", directions with a whole gallop " + ways + " of 4";
                }
            return "no room for a gallop among " + tried + " places, directions with a whole gallop at the best one " + best + " of 4; verdict: SETUP";
        }

        // The order's own lengths, as the game's files set them.
        static GameObject.RunAroundPathLengthTuning PlgTuning()
        {
            FieldInfo f = typeof(Sim.GallopAround).GetField("kPathLengthTuning", kStaticAll);
            return f != null ? f.GetValue(null) as GameObject.RunAroundPathLengthTuning : null;
        }

        static Vector3 PlgWay(int turn)
        {
            Vector3 way = new Vector3(0f, 0f, 1f);
            for (int i = 0; i < turn % 4; i++) way = MathHelpers.RotateVectorNinetyDegrees(way, true);
            return way;
        }

        // Notes the directions in which the game finds a whole gallop from here, and says how many. One that stays short has met ten shut legs: it does not count, however long it is.
        // The game cuts the corners after it has added up the legs, so now and then a whole one reads a little short and is left out too.
        static int PlgWays(Sim s, Vector3 at, GameObject.RunAroundPathLengthTuning ea)
        {
            sPlgGood.Clear();
            for (int i = 0; i < 4 && sPlgGood.Count + 4 - i >= kPlgWhole; i++)
            {
                Route r = s.CreateRoamingPath(ea, null, 0uL, 0uL, at, Vector3.Invalid, PlgWay(i), Vector3.Invalid);
                if (r != null && r.PlanResult.Succeeded() && r.GetDistanceRemaining() >= ea.fTotalLengthTarget) sPlgGood.Add(i);
                Simulator.Sleep(1);
            }
            return sPlgGood.Count;
        }

        static Vector3 PlgGoodWay(int turn) { return PlgWay(sPlgGood[turn % sPlgGood.Count]); }

        static bool PlgGalloping(Sim s) { return s.CurrentInteraction is Sim.GallopAround; }

        // Back at the start without an order, looking along one of the directions with a whole gallop.
        static bool PlgReady(Sim s, int turn)
        {
            s.InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < 600 && s.InteractionQueue.Count > 0; i++) Simulator.Sleep(1);
            if (s.InteractionQueue.Count > 0) return false;
            s.Motives.MaxEverything();
            s.SetPosition(sPlgAt);
            s.SetForward(PlgGoodWay(turn));
            Simulator.Sleep(3);
            return true;
        }

        static bool PlgOrder(Sim s)
        {
            InteractionInstance i = Sim.GallopAround.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            return i != null && s.InteractionQueue.Add(i);
        }

        // One gallop, until she runs: 1 she ran, 0 the order ended without a step, -1 the order was not taken.
        static int PlgOnce(Sim s, int turn, bool whole)
        {
            if (!PlgReady(s, turn) || !PlgOrder(s)) return -1;
            bool begun = false;
            for (int i = 0; i < 900; i++)
            {
                Simulator.Sleep(1);
                begun |= PlgGalloping(s);
                if (begun && s.PositionOnFloor != sPlgAt && PlgFar(s.PositionOnFloor, sPlgAt))
                {
                    if (!whole) return 1;
                    for (int j = 0; j < 1800 && PlgGalloping(s); j++) Simulator.Sleep(1);  // about half a minute
                    if (!PlgGalloping(s)) sPlgAlone++;
                    return 1;
                }
                if (begun && !PlgGalloping(s)) return 0;
            }
            return begun ? 0 : -1;
        }

        // Orders a gallop and waits until she sleeps in the plan of this leg (1 = the first) or a later one.
        static bool PlgAsleepAt(Sim s, int turn, int leg)
        {
            if (!PlgReady(s, turn)) return false;
            sPlgWatch = s;
            sPlgSleeps = 0;
            sPlgAsleep = false;
            if (!PlgOrder(s)) return false;
            for (int i = 0; i < 900 && !(sPlgAsleep && sPlgSleeps >= leg); i++) Simulator.Sleep(0);
            return sPlgAsleep && sPlgSleeps >= leg;
        }

        // Ended while she sleeps in a plan: ticks until the order is gone, -1 = never found asleep.
        static int PlgStop(Sim s, int turn)
        {
            if (!PlgAsleepAt(s, turn, 1)) return -1;
            s.InteractionQueue.CancelAllInteractions();
            int ticks = 0;
            while (ticks < 900 && PlgGalloping(s)) { Simulator.Sleep(0); ticks++; }
            return ticks;
        }

        // Put 4 m aside while a later leg is planned, so that legs from the old place exist: 1 she stayed away from it, 0 she was back or the move was not seen, -1 = never found asleep.
        static int PlgShift(Sim s, int turn)
        {
            if (!PlgAsleepAt(s, turn, 2)) return -1;
            int before = sPlgMoves;
            Vector3 to = sPlgAt + PlgGoodWay(turn) * 4f;
            to.y = World.GetTerrainHeight(to.x, to.z);
            s.SetPosition(to);
            bool back = false;
            for (int i = 0; i < 300 && !back; i++)
            {
                Simulator.Sleep(0);
                back = !PlgFar(s.PositionOnFloor, sPlgAt);
                if (!PlgGalloping(s)) break;
            }
            return !back && sPlgMoves > before ? 1 : 0;
        }

        static string PlgForce(bool on)
        {
            Sim s = PlgSim();
            if (s == null || sPlgGood.Count < kPlgWhole) return "make first; verdict: SETUP";
            if (!ShortcutOn("routableasync") || !ShortcutOn("asyncreplan")) return "routableasync or asyncreplan is off, every leg takes the older way; verdict: SETUP";
            int[] c = PatchCounters();
            for (int i = 0; i < 10; i++) c[kPlg + i] = 0;
            sPlgChecked = sPlgRefused = 0;
            sPlgRuns = sPlgAlone = sPlgNone = sPlgLongPlans = sPlgLate = 0;
            int lost = 0, round = 0;
            for (; round < kPlgRounds && c[kPlg] + c[kPlg + 1] + c[kPlg + 3] < kPlgLegs; round++)
            {
                int got = PlgOnce(s, round, round == 0);
                if (s.HasBeenDestroyed) return "the horse is gone; verdict: SETUP";
                if (got > 0) sPlgRuns++;
                else if (got == 0) sPlgNone++;
                else lost++;
            }
            // a shut leg planned twice stays the worker's: it did answer, the second plan is our own choice and c[kPlg + 5] judges it
            int thread = c[kPlg], taken = c[kPlg + 1], twice = c[kPlg + 4], refused = c[kPlg + 3], all = thread + taken + refused;
            int late = sPlgLate, longs = sPlgLongPlans;
            if (!on) sPlgOffLong = thread == 0 ? 0 : longs * 100 / thread;
            string say = "gallops ordered " + round + ", ran " + sPlgRuns + ", no way " + sPlgNone + ", order not taken " + lost + "; legs on the worker " + (all == 0 ? 0 : taken * 100 / all) + " %"
                + ", on the worker " + taken + ", on the thread " + (thread + refused) + ", of these after an accepted start " + late + ", failed ones planned twice " + twice + ", different answers " + c[kPlg + 5]
                + ", longest plan on the thread " + (c[kPlg + 7] / 1000f).ToString("0.0") + " ms, longest answer after an accepted start " + (c[kPlg + 8] / 1000f).ToString("0.0") + " ms, plans of 3 ms or more " + longs + ", first gallop ended by itself " + (sPlgAlone > 0);
            int ticks = -1, aside = -1;
            if (on && taken > 0)
            {
                int before = c[kPlg + 6];
                for (int i = 0; i < 4 && ticks < 0; i++) ticks = PlgStop(s, i);
                say += "; told to stop while she waits for a plan: order gone after " + ticks + " ticks, further legs left out " + (c[kPlg + 6] - before);
                for (int i = 0; i < 4 && aside < 0; i++) aside = PlgShift(s, i);
                say += "; put aside while she waits for a plan: " + (aside > 0 ? "stayed there" : aside == 0 ? "BACK at the old place or not noticed" : "never found asleep");
            }
            PlgReady(s, 0);
            string v;
            if (sPlgRuns < 2 || all < 8) v = "SETUP, too few gallops or legs";
            else if (!on) v = taken + refused > 0 ? "WRONG" : sPlgOffLong >= 50 ? "BROKEN" : "NOBUG, most plans here take less than 3 ms";
            else if (refused * 10 > all || thread > 0 || c[kPlg + 5] > 0 || c[kPlg + 2] > 0 || ticks >= 900 || aside == 0) v = "WRONG";
            else if (sPlgOffLong < 50) v = "SETUP, the off arm must show first that plans here take 3 ms or more";
            else v = ticks < 0 || aside < 0 ? "SETUP, never found asleep in a plan" : "FIXED";
            return say + "; verdict: " + v;
        }
    }
}
