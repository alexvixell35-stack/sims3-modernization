using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.Toys;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The round through the garden (docs/10100). Three switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   forbiddenkeep  [88000-88002] a chain or a helper does not pick the ripe Forbidden Fruit; an order on that tree still does
    //   tendanyplant   [88003-88005] "Tend Garden" is offered on every plant while one on the lot needs it, and starts with the worst
    //   tendorder      [88006-88008] the next plant (toy, bookshelf) is the nearest in the room, then on the floor, busy ones last
    //
    // How a chain picks: at the end of a plant EA asks the test of the order (TendTest, WaterTest, ...) for every plant of the lot
    // and takes the closest that passes. The class is generic and is not touched; the hooks sit on the tests. While a Sim runs such
    // an order and asks about other plants, the test passes for one plant only, the one that should be next.
    public static partial class Fixes
    {
        const int kGrnFruit = 88000, kGrnAny = 88003, kGrnOrder = 88006;
        const BindingFlags kGrnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). GrnDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool GrnTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void GrnDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool GrnHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        const int kGrnTend = 0, kGrnHarvest = 1, kGrnWater = 2, kGrnWeed = 3, kGrnFeed = 4;
        delegate bool GrnTest(Plant p, Sim s);

        static readonly Type sGrnFeedType = typeof(Plant).GetNestedType("DoFertilize", kGrnAll);
        static Sim sGrnTest;                     // the forced repro asks for this Sim from outside his own task
        static int sGrnRaw;                      // > 0: a hook of ours asks, EA's answer is wanted
        static int sGrnFind;                     // > 0: inside GetAPlantThatNeedsTending
        static InteractionInstance sGrnFor;      // the running order the choice below belongs to
        static Plant sGrnNext;
        static InteractionInstance sGrnIdle;     // an order given on a plant that needed nothing
        static readonly Dictionary<Sim, GrnRound> sGrnRounds = new Dictionary<Sim, GrnRound>();

        class GrnRound
        {
            public ulong Group;
            public readonly List<Plant> Busy = new List<Plant>(), Again = new List<Plant>();  // left because in use; taken up once more
        }

        static void ApplyGardenRound()
        {
            bool fruit = ShortcutOn("forbiddenkeep"), any = ShortcutOn("tendanyplant"), order = ShortcutOn("tendorder");
            Type[] ask = { typeof(Plant), typeof(Sim) };
            if (fruit)
            {
                Patch(typeof(HarvestPlant), "HarvestTest", ask, typeof(GrnFruitHook), "TestHook", "TestOrig");  // for forbiddenkeep
                Patch(typeof(HarvestPlant), "OnSuctioned", new Type[] { typeof(Sim), typeof(bool) }, typeof(GrnSuckHook), "SuckHook", "SuckOrig");  // for forbiddenkeep
            }
            if (fruit || order)
                Patch(typeof(Plant), "GetAPlantThatNeedsTending", new Type[] { typeof(Sim) }, typeof(GrnFindHook), "FindHook", "FindOrig");  // for forbiddenkeep, tendorder
            if (any || order) Patch(typeof(Plant), "TendTest", ask, typeof(GrnTendHook), "TestHook", "TestOrig");  // for tendanyplant, tendorder
            if (!order) return;
            Patch(typeof(HarvestPlant), "HarvestTestWorldLot", ask, typeof(GrnWildHook), "TestHook", "TestOrig");  // for tendorder
            Patch(typeof(HarvestPlant), "HarvestTest", ask, typeof(GrnPickHook), "TestHook", "TestOrig");  // for tendorder
            Patch(typeof(Plant), "WaterTest", ask, typeof(GrnWaterHook), "TestHook", "TestOrig");  // for tendorder
            Patch(typeof(Plant), "WaterTestDisregardGardeningSkill", ask, typeof(GrnWetHook), "TestHook", "TestOrig");  // for tendorder
            Patch(typeof(Plant), "WeedTest", ask, typeof(GrnWeedHook), "TestHook", "TestOrig");  // for tendorder
            Patch(typeof(Plant.FertilizePlant), "CanActorFertilize", ask, typeof(GrnFeedHook), "TestHook", "TestOrig");  // for tendorder
            Patch(typeof(ToyBox), "GetToysEligibleForPutAway", new Type[] { typeof(Sim), typeof(List<ToyBoxToy>) }, typeof(GrnToyHook), "ToysHook", "ToysOrig");  // for tendorder
            Patch(typeof(Bookshelf), "FindClosestBookshelf", new Type[] { typeof(Sim), typeof(Book), typeof(bool) }, typeof(GrnShelfHook), "ShelfHook", "ShelfOrig");  // for tendorder
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is a before b? Free ones first, then the same room, then the same floor, then the distance.
        internal static bool GrnBefore(bool busyA, int tierA, float farA, bool busyB, int tierB, float farB)
        {
            if (busyA != busyB) return !busyA;
            if (tierA != tierB) return tierA < tierB;
            return farA < farB;
        }
        internal static int GrnTier(bool sameRoom, bool sameFloor) { return !sameFloor ? 2 : sameRoom ? 0 : 1; }

        // Which plant needs it most? A wilting one, then the driest; the distance decides between equals.
        internal static bool GrnWorse(bool wiltA, float wetA, float farA, bool wiltB, float wetB, float farB)
        {
            if (wiltA != wiltB) return wiltA;
            if (wetA != wetB) return wetA < wetB;
            return farA < farB;
        }

        // May the Forbidden Fruit be picked? Only by an order the player gave on this very tree.
        internal static bool GrnMayPick(bool onThisTree, bool orderOfPlayer, bool partOfChain) { return onThisTree && orderOfPlayer && !partOfChain; }

        // ---- the round -------------------------------------------------------------------------------------------------------

        static int GrnKind(InteractionInstance i)
        {
            if (i is Plant.ITendGarden) return kGrnTend;
            if (i is HarvestPlant.Harvest) return kGrnHarvest;
            if (i is Plant.WaterPlant) return kGrnWater;
            if (i is Plant.WeedPlant) return kGrnWeed;
            return i != null && i.GetType() == sGrnFeedType ? kGrnFeed : -1;
        }

        // The garden order this Sim runs right now, asked from inside that order. The menu and a click of the player run elsewhere.
        static InteractionInstance GrnRunning(Sim s)
        {
            if (s == null || s.InteractionQueue == null || s != sGrnTest && Simulator.CurrentTask != s.ObjectId) return null;
            InteractionInstance i = s.CurrentInteraction;
            return i != null && GrnKind(i) >= 0 ? i : null;
        }

        public static void GrnPretend(Sim s) { sGrnTest = s; }

        static bool GrnIgnored(InteractionInstance i, Plant p)
        {
            Plant.ChainableGardeningInteraction<HarvestPlant> h = i as Plant.ChainableGardeningInteraction<HarvestPlant>;
            if (h != null) return h.IgnorePlants == null || h.IgnorePlants.Contains(p as HarvestPlant);
            Plant.ChainableGardeningInteraction<Plant> g = i as Plant.ChainableGardeningInteraction<Plant>;
            return g == null || g.IgnorePlants == null || g.IgnorePlants.Contains(p);
        }

        static void GrnUnignore(InteractionInstance i, Plant p)
        {
            Plant.ChainableGardeningInteraction<HarvestPlant> h = i as Plant.ChainableGardeningInteraction<HarvestPlant>;
            if (h != null) { h.IgnorePlants.Remove(p as HarvestPlant); return; }
            Plant.ChainableGardeningInteraction<Plant> g = i as Plant.ChainableGardeningInteraction<Plant>;
            if (g != null) g.IgnorePlants.Remove(p);
        }

        // Picks the plant that comes after the one the Sim is at. ea: the one EA would take.
        static Plant GrnChoose(InteractionInstance i, Sim s, GrnTest test, out Plant ea)
        {
            ea = null;
            Plant best = null, at = i.Target as Plant;
            Lot lot = at == null ? null : at.LotCurrent;
            if (lot == null) return null;
            GrnRound r;
            if (!sGrnRounds.TryGetValue(s, out r) || r.Group != i.GroupId)
            {
                if (sGrnRounds.Count > 32) sGrnRounds.Clear();
                sGrnRounds[s] = r = new GrnRound();
                r.Group = i.GroupId;
            }
            if (s.HasExitReason(ExitReason.ObjectInUse) && !r.Again.Contains(at) && !r.Busy.Contains(at)) r.Busy.Add(at);
            bool worst = i == sGrnIdle, busyB = false, wiltB = false;
            float farB = 0f, wetB = 0f, farE = float.MaxValue;
            int tierB = 0;
            foreach (Plant p in lot.GetObjects<Plant>())
            {
                if (p == at || !p.InWorld || !(p is HarvestPlant) && i is Plant.ChainableGardeningInteraction<HarvestPlant> || !test(p, s) || GrnIgnored(i, p)) continue;
                float far = p.GetDistanceToObject(s), wet = p.WaterLevel;
                bool busy = p.InUse, wilt = worst && p.GetHealth() == PlantHealth.Wilted;
                int tier = GrnTier(p.RoomId == s.RoomId, p.Level == s.Level);
                if (far < farE) { farE = far; ea = p; }
                if (best == null || (worst ? busy == busyB ? GrnWorse(wilt, wet, far, wiltB, wetB, farB) : !busy : GrnBefore(busy, tier, far, busyB, tierB, farB)))
                { best = p; busyB = busy; tierB = tier; farB = far; wiltB = wilt; wetB = wet; }
            }
            if (best != null && !busyB || !ShortcutOn("tendorder")) return best;
            // nothing free is left: back to the plants somebody else was at
            foreach (Plant p in r.Busy)
                if (p != at && !p.HasBeenDestroyed && p.InWorld && !p.InUse && test(p, s))
                {
                    r.Busy.Remove(p);
                    r.Again.Add(p);
                    GrnUnignore(i, p);
                    return p;
                }
            return best;
        }

        // The answer of a test that a running order asks about another plant; null: not such a question.
        static bool? GrnRoundAnswer(int kind, Plant p, Sim s, GrnTest test)
        {
            if (sGrnRaw > 0 || p == null) return null;
            InteractionInstance i = GrnRunning(s);
            if (i == null || GrnKind(i) != kind || i.Target == p) return null;
            if (sGrnFor != i)
            {
                Plant ea = null, next = null;
                sGrnRaw++;
                try { next = GrnChoose(i, s, test, out ea); }
                finally { sGrnRaw--; }
                sGrnFor = i;
                sGrnNext = null;
                if (next != null && next != ea)
                {
                    bool worst = i == sGrnIdle;  // counted when the order was given
                    if (worst || GrnTry("tendorder", kGrnOrder)) { sGrnNext = next; if (!worst) GrnDone(true, kGrnOrder); }
                }
                if (i == sGrnIdle) sGrnIdle = null;
            }
            if (sGrnNext == null) return null;
            if (p != sGrnNext) return false;
            return null;  // EA's test says yes for this one
        }

        // One hook per test: EA's answer, unless the round has chosen another plant.
        static bool GrnAsk(int kind, Plant p, Sim s, GrnTest orig, GrnTest whole)
        {
            try { bool? a = GrnRoundAnswer(kind, p, s, whole); if (a.HasValue) return a.Value; }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGrnOrder + 2]++; }
            return orig(p, s);
        }

        public class GrnTendHook
        {
            public static bool TestHook(Plant p, Sim s)
            {
                if (GrnAsk(kGrnTend, p, s, TestOrig, Plant.TendTest)) return true;
                return sGrnRaw == 0 && GrnAnyPlant(p, s);
            }
            public static bool TestOrig(Plant p, Sim s) { return false; }
        }
        public class GrnPickHook
        {
            public static bool TestHook(Plant p, Sim s) { return GrnAsk(kGrnHarvest, p, s, TestOrig, HarvestPlant.HarvestTest); }
            public static bool TestOrig(Plant p, Sim s) { return false; }
        }
        // outside the lots EA picks within a few metres only
        public class GrnWildHook
        {
            public static bool TestHook(Plant p, Sim s) { return GrnAsk(kGrnHarvest, p, s, TestOrig, HarvestPlant.HarvestTestWorldLot); }
            public static bool TestOrig(Plant p, Sim s) { return false; }
        }
        public class GrnWaterHook
        {
            public static bool TestHook(Plant p, Sim s) { return GrnAsk(kGrnWater, p, s, TestOrig, Plant.WaterTest); }
            public static bool TestOrig(Plant p, Sim s) { return false; }
        }
        public class GrnWetHook
        {
            public static bool TestHook(Plant p, Sim s) { return GrnAsk(kGrnWater, p, s, TestOrig, Plant.WaterTestDisregardGardeningSkill); }
            public static bool TestOrig(Plant p, Sim s) { return false; }
        }
        public class GrnWeedHook
        {
            public static bool TestHook(Plant p, Sim s) { return GrnAsk(kGrnWeed, p, s, TestOrig, Plant.WeedTest); }
            public static bool TestOrig(Plant p, Sim s) { return false; }
        }
        public class GrnFeedHook
        {
            public static bool TestHook(Plant p, Sim s) { return GrnAsk(kGrnFeed, p, s, TestOrig, Plant.FertilizePlant.CanActorFertilize); }
            public static bool TestOrig(Plant p, Sim s) { return false; }
        }

        // The first plant of the lot is taken by the garden order of a Plumbot and the social that asks for it.
        public class GrnFindHook
        {
            public static Plant FindHook(Sim s)
            {
                sGrnFind++;
                try
                {
                    Plant first = FindOrig(s);
                    if (first == null || s.CurrentInteraction == null) return first;  // a test of autonomy only wants to know if there is one
                    try
                    {
                        Plant best = first;
                        float farB = first.GetDistanceToObject(s);
                        int tierB = GrnTier(first.RoomId == s.RoomId, first.Level == s.Level);
                        bool busyB = first.InUse;
                        foreach (Plant p in s.LotHome.GetObjects<Plant>())
                        {
                            float far = p.GetDistanceToObject(s);
                            int tier = GrnTier(p.RoomId == s.RoomId, p.Level == s.Level);
                            if (p == first || !p.InWorld || !GrnBefore(p.InUse, tier, far, busyB, tierB, farB) || !Plant.TendTest(p, s)) continue;
                            best = p; farB = far; tierB = tier; busyB = p.InUse;
                        }
                        if (best == first || !GrnTry("tendorder", kGrnOrder)) return first;
                        GrnDone(true, kGrnOrder);
                        return best;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kGrnOrder + 2]++; }
                    return first;
                }
                finally { sGrnFind--; }
            }
            public static Plant FindOrig(Sim s) { return null; }
        }

        // ---- tendanyplant --------------------------------------------------------------------------------------------------

        // EA's test said no for this plant. The menu, the click and the start of the order may go on when another one needs it.
        static bool GrnAnyPlant(Plant p, Sim s)
        {
            if (sGrnFind > 0 || p == null || s == null || !s.IsSelectable || !p.InWorld || GrnRunning(s) != null) return false;
            try
            {
                Lot lot = p.LotCurrent;
                if (lot == null || lot.IsWorldLot) return false;
                bool other = false;
                sGrnRaw++;
                try { foreach (Plant o in lot.GetObjects<Plant>()) if (o != p && o.InWorld && Plant.TendTest(o, s)) { other = true; break; } }
                finally { sGrnRaw--; }
                if (!other || !GrnTry("tendanyplant", kGrnAny)) return false;
                GrnDone(true, kGrnAny);
                InteractionInstance head = Simulator.CurrentTask == s.ObjectId && s.CurrentInteraction == null ? s.InteractionQueue.GetHeadInteraction() : null;
                if (head is Plant.ITendGarden && head.Target == p) sGrnIdle = head;  // it starts now
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGrnAny + 2]++; }
            return false;
        }

        // ---- forbiddenkeep ---------------------------------------------------------------------------------------------------

        static bool GrnFruitLeft(Plant p, Sim s)
        {
            if (!(p is ForbiddenFruitTree)) return false;
            if (s != null && sGrnFind == 0)
            {
                InteractionInstance i = GrnRunning(s);
                if (i == null || GrnKind(i) != kGrnTend && GrnKind(i) != kGrnHarvest) return false;  // the menu, a scientist, the order for the baby
                InteractionInstanceParameters q = i.GetInteractionParameters();
                if (GrnMayPick(i.Target == p, q.UserDirected, q.Continuation)) return false;
            }
            return true;
        }

        public class GrnFruitHook
        {
            public static bool TestHook(Plant p, Sim s)
            {
                if (!TestOrig(p, s)) return false;
                try
                {
                    if (GrnFruitLeft(p, s) && GrnTry("forbiddenkeep", kGrnFruit)) { GrnDone(true, kGrnFruit); return false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGrnFruit + 2]++; }
                return true;
            }
            public static bool TestOrig(Plant p, Sim s) { return false; }
        }

        // The Harvester and the dragon take whatever is near.
        public class GrnSuckHook
        {
            public bool SuckHook(Sim s, bool wild)
            {
                try
                {
                    ForbiddenFruitTree t = (object)this as ForbiddenFruitTree;
                    if (t != null && HarvestPlant.FindSlottedHarvestable(t) != null && GrnTry("forbiddenkeep", kGrnFruit)) { GrnDone(true, kGrnFruit); return false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGrnFruit + 2]++; }
                return SuckOrig(s, wild);
            }
            public bool SuckOrig(Sim s, bool wild) { return false; }
        }

        // ---- tendorder: toys and bookshelves -------------------------------------------------------------------------------

        static T GrnNearest<T>(IEnumerable<T> all, IGameObject from, out T ea) where T : class, IGameObject
        {
            T best = null;
            ea = null;
            float farB = 0f, farE = float.MaxValue;
            int tierB = 0;
            foreach (T o in all)
            {
                if (o == null) continue;
                float far = o.GetDistanceToObject(from);
                int tier = GrnTier(o.RoomId == from.RoomId, o.Level == from.Level);
                if (far < farE) { farE = far; ea = o; }
                if (best == null || GrnBefore(false, tier, far, false, tierB, farB)) { best = o; farB = far; tierB = tier; }
            }
            return best;
        }

        public class GrnToyHook
        {
            public List<ToyBoxToy> ToysHook(Sim s, List<ToyBoxToy> ignore)
            {
                List<ToyBoxToy> all = ToysOrig(s, ignore);
                if (ignore == null || all == null || all.Count < 2 || s == null) return all;  // null: the menu only wants to know if there are any
                try
                {
                    ToyBoxToy ea, best = GrnNearest(all, s, out ea);
                    if (best == null || best == ea || !GrnTry("tendorder", kGrnOrder)) return all;
                    all.Clear();
                    all.Add(best);  // EA takes the closest of the list
                    GrnDone(true, kGrnOrder);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGrnOrder + 2]++; }
                return all;
            }
            public List<ToyBoxToy> ToysOrig(Sim s, List<ToyBoxToy> ignore) { return null; }
        }

        public class GrnShelfHook
        {
            public static Bookshelf ShelfHook(Sim s, Book b, bool carried)
            {
                Bookshelf ea = ShelfOrig(s, b, carried);
                if (ea == null) return null;
                try
                {
                    Bookshelf near, best = GrnNearest(carried ? s.LotCurrent.GetObjects<Bookshelf>() : b.LotCurrent.GetObjects<Bookshelf>(), carried ? (IGameObject)s : b, out near);
                    if (best == null || best == ea || best == near || !GrnTry("tendorder", kGrnOrder)) return ea;
                    GrnDone(true, kGrnOrder);
                    return best;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGrnOrder + 2]++; }
                return ea;
            }
            public static Bookshelf ShelfOrig(Sim s, Book b, bool carried) { return null; }
        }
    }
}
