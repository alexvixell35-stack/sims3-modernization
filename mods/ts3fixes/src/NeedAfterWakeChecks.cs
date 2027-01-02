using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of NeedAfterWake.cs (docs/12802). The steps, the test animals and the chairs are those of ScratchAgainChecks.cs (SccCheck); each step runs in a task of its own.
    public static partial class Fixes
    {
        public static object NeedAfterWakeCheck(string what) { return SccCheck("needafterwake", what, kNaw); }
        public static object ScratchWantedCheck(string what) { return SccCheck("scratchwanted", what, kNaw + 2); }
        public static object DigFromGroundCheck(string what) { return SccCheck("digfromground", what, kNaw + 4); }

        static bool NawHasMoodlet(Sim a, CommodityKind c)
        {
            foreach (BuffInstance b in a.BuffManager.List) if (b.mBuff != null && b.mBuff.SolveCommodity == c && b.mBuff.AttemptAutoSolve) return true;
            return false;
        }

        static bool NawAnyBusy(Sim a)
        {
            foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (NawBusy(i)) return true;
            return false;
        }

        // A cat relieves itself (an order during which the game does not look for cures); meanwhile the need to scratch falls from -55 to -100. Then: is there an order for it in the queue the moment the cat is free?
        static string NawCheckWake(Sim cat)
        {
            const CommodityKind c = CommodityKind.CatScratch;
            if (ScaHasPost(cat.LotHome)) return "there is a scratching post or condo on the lot; verdict: SETUP";
            string how = "";
            for (int round = 1; round <= 4; round++)
            {
                SccIdle(cat);
                SccPut(cat, sSccThings[0].Position + Vector3.UnitZ * 2f);
                cat.Motives.MaxEverything();
                SccNeed(cat, CommodityKind.Bladder, -60f);
                SccNeed(cat, c, -55f);
                Simulator.Sleep(30u);
                InteractionInstance pee = Sim.CatPee.PeeOutdoorSingleton.CreateInstance(cat, cat, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                if (pee == null || !NawBusy(pee)) return "the order to relieve itself does not count as one in the game's tables; verdict: SETUP";
                sNawRows.Clear();
                int would = PatchCounters()[kNaw], done = PatchCounters()[kNaw + 1];
                cat.Autonomy.DecrementAutonomyDisabled();
                bool free = true;
                try
                {
                    if (!AutonomyRestrictions.IsAutoSolveEnabled(cat, true)) return "free will is off for this cat; verdict: SETUP";
                    if (!cat.InteractionQueue.Add(pee)) { how = "the order was not taken"; continue; }
                    int start = System.Environment.TickCount;
                    while (!NawBusy(cat.CurrentInteraction) && System.Environment.TickCount - start < 20000) Simulator.Sleep(1u);
                    if (!NawBusy(cat.CurrentInteraction)) { how = "the order did not begin"; continue; }
                    cat.Motives.SetValue(c, -100f);
                    bool during = false, early = false;
                    while (NawAnyBusy(cat) && System.Environment.TickCount - start < 90000)
                    {
                        during |= NawHasMoodlet(cat, c);
                        early |= cat.InteractionQueue.GetInteractionSatisfying(c) != null;
                        Simulator.Sleep(1u);
                    }
                    if (NawAnyBusy(cat)) { how = "the order did not end"; continue; }
                    // the fix looks at the end of the same call that takes the order out of the queue; that call can sleep in between
                    for (int i = 0; i < 30 && PatchCounters()[kNaw] == would && PatchCounters()[kNaw + 1] == done; i++) Simulator.Sleep(1u);
                    would = PatchCounters()[kNaw] - would;
                    done = PatchCounters()[kNaw + 1] - done;
                    if (!during && would + done == 0) { how = "the moodlet came too late"; continue; }
                    InteractionInstance cure = cat.InteractionQueue.GetInteractionSatisfying(c);
                    string line = "cat at -100 after relieving itself: moodlet came in the meantime " + during + ", game looked in the meantime " + early + ", order for the need when free " + (cure == null ? "none" : cure.GetType().Name);
                    if (early) { how = "the game looked in the meantime"; continue; }
                    if (cure == null && done > 0) { how = "the search ran and found nothing"; continue; }
                    if (cure == null && would == 0)   // the fix did not count at all: it was not asked, or it refused; this says nothing about the game without it
                    {
                        BuffInstance m;
                        NawRow r;
                        how = "the fix did not look: " + (sNawRows.TryGetValue(cat.ObjectId.Value, out r) ? "due " + r.Due + ", now " + (NawWhyNot(cat, c, cat.Motives.GetValue(c), r, out m) ?? "it may") : "no note of the cat") + ", queue";
                        foreach (InteractionInstance i in cat.InteractionQueue.InteractionList) how += " " + i.GetType().Name + (i.Autonomous ? "" : " not autonomous") + " " + i.GetPriority().Level;
                        DiagLine("needafterwake force: round " + round + ": " + how);
                        continue;
                    }
                    if (cure == null) return line + SccVerdict(true, false);
                    if (done == 0) { how = "the cat had the idea by herself"; continue; }
                    cat.Autonomy.IncrementAutonomyDisabled();   // from here on only this order counts
                    free = false;
                    for (start = System.Environment.TickCount; cat.InteractionQueue.HasInteraction(cure) && System.Environment.TickCount - start < 150000; ) Simulator.Sleep(5u);
                    float need = cat.Motives.GetValue(c);
                    line += ", need after it (only told) " + SccN(need);   // the game draws the thing by chance, and a whole one may break and end the order early
                    SccIdle(cat);
                    return line + NawLimits(cat, c, true);
                }
                finally { if (free) cat.Autonomy.IncrementAutonomyDisabled(); }
            }
            return "no round worked, last: " + how + "; verdict: SETUP";
        }

        // The cases in which nothing may be looked for, asked of the same test the fix asks.
        static string NawLimits(Sim cat, CommodityKind c, bool good)
        {
            string said = NawLimitsAsked(cat, c, good);
            SccIdle(cat);   // not in the finally below: a pause is refused there
            return said;
        }

        static string NawLimitsAsked(Sim cat, CommodityKind c, bool good)
        {
            SccNeed(cat, c, -100f);
            for (int i = 0; i < 60 && !NawHasMoodlet(cat, c); i++) Simulator.Sleep(10u);
            SccIdle(cat);
            RepairableComponent whole = sSccThings[1].Repairable;   // the player may order to scratch only a whole thing, and what she scratched before may have broken this one
            if (whole.Broken) whole.ForceRepaired(cat);
            cat.Autonomy.DecrementAutonomyDisabled();
            try
            {
                BuffInstance m;
                string free = NawWhyNot(cat, c, -100f, new NawRow(), out m) ?? "yes", mild = NawWhyNot(cat, c, -40f, new NawRow(), out m);
                NawRow row = new NawRow();
                row.Next = SimClock.CurrentTicks + 1000;
                string hour = NawWhyNot(cat, c, -100f, row, out m);
                row = new NawRow();
                row.Tries = kNawTries;
                row.Need = -100f;
                string tries = NawWhyNot(cat, c, -100f, row, out m);
                // no pause from here on: the queue stays as it is set. The player clicks such an order away: nothing in the same moment, nothing for an hour
                InteractionInstance gone = ScratchObject.Singleton.CreateInstance(sSccThings[0], cat, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                gone.Cancelled = true;
                gone.CancelledReason = ExitReason.UserCanceled;
                sNawRows.Clear();
                int ran = PatchCounters()[kNaw + 1];
                NawEnded(cat, gone, false);
                bool quiet = gone.SatisfiesCommodity(c) && sNawRows.TryGetValue(cat.ObjectId.Value, out row) && !row.Due && NawWhyNot(cat, c, -100f, row, out m) == "hour"
                    && PatchCounters()[kNaw + 1] == ran && cat.InteractionQueue.GetInteractionSatisfying(c) == null;
                // The game's table takes an order to relieve itself only at -40 or lower and never from the player (run multi-30a: both orders here were refused, the queue was empty and the answer "yes" meant nothing).
                if (cat.InteractionQueue.Count > 0) return "; the cat has an order of her own before the limits: " + NwlName(cat.CurrentInteraction) + "; verdict: SETUP";
                // the other half of a social that another animal began by itself
                cat.Motives.SetValue(CommodityKind.Bladder, -60f);
                InteractionInstance half = Sim.CatPee.PeeOutdoorSingleton.CreateInstance(cat, cat, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true), lead = Sim.CatPee.PeeOutdoorSingleton.CreateInstance(cat, cat, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                half.LinkedInteractionInstance = lead;
                if (!cat.InteractionQueue.Add(half) || !cat.InteractionQueue.HasInteraction(half)) return "; the half of a social was not taken into the queue; verdict: SETUP";
                string led = NawWhyNot(cat, c, -100f, new NawRow(), out m);
                half.LinkedInteractionInstance = null;
                cat.InteractionQueue.RemoveInteractionByRef(half);
                cat.Motives.SetValue(CommodityKind.Bladder, 100f);
                if (cat.InteractionQueue.Count > 0) return "; the half of a social did not leave the queue; verdict: SETUP";
                // the player's order: scratch the whole chair (allowed to the player in the game's table)
                InteractionInstance mine = ScratchObject.Singleton.CreateInstance(sSccThings[1], cat, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (mine == null || !cat.InteractionQueue.Add(mine) || !cat.InteractionQueue.HasInteraction(mine))
                    return "; no order of the player was taken into the queue (first chair broken " + sSccThings[0].Repairable.Broken + ", second " + whole.Broken + ", in use " + sSccThings[1].InUse + "); verdict: SETUP";
                string order = NawWhyNot(cat, c, -100f, new NawRow(), out m);
                if (free != "yes") return "; the cat may not look even without anything in the way: " + free + "; verdict: SETUP";   // else the refusals below mean nothing
                good &= quiet && led == "order" && mild == "need" && hour == "hour" && tries == "tries" && order == "order";
                return "; may look: free " + free + ", at -40 " + (mild ?? "yes") + ", within the hour " + (hour ?? "yes") + ", fourth time " + (tries ?? "yes") + ", with an order of the player " + (order ?? "yes") + ", led by another " + (led ?? "yes") + ", quiet after the player stopped it " + quiet + SccVerdict(false, good);
            }
            finally { cat.Autonomy.IncrementAutonomyDisabled(); }
        }

        static string NawCheckWanted(Sim cat, Sim mild)
        {
            GameObject old = sSccThings[0], whole = sSccThings[1];
            InteractionDefinition d = ScratchObject.Singleton;
            if (!ShortcutOn("scratchagain")) return "scratchagain is off; verdict: SETUP";
            if (!ScaScratched(old) || whole.Repairable.Broken) return "the chairs are not one scratched and one whole; verdict: SETUP";
            if (ScaHasPost(old.LotCurrent)) return "there is a scratching post or condo on the lot; verdict: SETUP";
            SccNeed(cat, CommodityKind.CatScratch, -40f);
            float early = SccScore(cat, d, old), earlyWhole = SccScore(cat, d, whole);
            SccNeed(cat, CommodityKind.CatScratch, -80f);
            float worse = SccScore(cat, d, old);
            SccNeed(cat, CommodityKind.CatScratch, -65f);
            float low = SccScore(cat, d, old), lowWhole = SccScore(cat, d, whole);
            sScaLots[old.LotCurrent.LotId].Has = true;   // as with a usable post
            float post = SccScore(cat, d, old);
            sScaLots.Clear();
            SccNeed(mild, CommodityKind.CatScratch, -65f);
            float gentle = SccScore(mild, d, old);
            cat.TraitManager.AddElement(TraitNames.DestructivePet);
            Simulator.Sleep(10u);
            SccNeed(cat, CommodityKind.CatScratch, -65f);
            float trait = SccScore(cat, d, whole);
            string line = "cat without a post: at -65 scratched " + SccN(low) + ", whole " + SccN(lowWhole) + ", at -80 scratched " + SccN(worse) + ", at -40 scratched " + SccN(early) + " and whole " + SccN(earlyWhole) + "; with a post at -65 scratched " + SccN(post)
                + "; cat with NonDestructivePet at -65 " + SccN(gentle) + "; with DestructivePet at -65 whole " + SccN(trait);
            if (lowWhole <= 0f) return line + "; verdict: SETUP";
            return line + SccVerdict(low < lowWhole + 30f, low > lowWhole + 45f && worse >= low && early < earlyWhole + 20f && post < lowWhole + 30f && gentle < 60f);
        }

        // A real floor outdoors above level 0 with a way down to a yard where a dog may dig: every tile of the lot is asked, first the home, then the homes of other families. The dog becomes a member of the family
        // of that lot, as the game lets a dog dig by itself at home only. Random points (until multi-30a) mostly hung in the air or missed a small porch. said: what was looked at.
        static bool NawPorch(Sim dog, out Vector3 porch, out string said)
        {
            porch = Vector3.Invalid;
            List<Lot> lots = new List<Lot>();
            lots.Add(dog.LotHome);
            foreach (Lot l in LotManager.AllLots)
                if (l != null && !l.IsWorldLot && !l.IsCommunityLot && l != dog.LotHome && l.Household != null && l.Household.CanAddSpeciesToHousehold(dog.SimDescription.Species)) lots.Add(l);
            int begun = System.Environment.TickCount, seen = 0, floors = 0, noYard = 0, noWay = 0;
            foreach (Lot lot in lots)
            {
                if (System.Environment.TickCount - begun > 300000) break;
                seen++;
                List<Vector3> tiles = NawFloors(lot);
                if (tiles.Count == 0) continue;
                floors++;
                Vector3 yard = SccGround(lot);
                if (!ScaDigGround(lot, yard)) { noYard++; continue; }
                int step = Math.Max(1, tiles.Count / 12);   // about twelve places, spread over all of them
                for (int i = 0; i < tiles.Count; i += step)
                {
                    dog.SetPosition(tiles[i]);
                    Simulator.Sleep(5u);
                    if (!dog.IsOutside || dog.LotCurrent != lot || !NawUp(dog.Position) || !NawOnFloor(dog) || !dog.CreateRoute().PlanToPoint(yard).Succeeded()) continue;
                    porch = tiles[i];
                    if (lot != dog.LotHome)
                    {
                        dog.Household.Remove(dog.SimDescription);
                        lot.Household.Add(dog.SimDescription);
                        Simulator.Sleep(5u);
                    }
                    said = (lot.Name ?? "") + " (" + (lot.Address ?? "") + "), lot " + seen + " of " + lots.Count;
                    if (dog.LotHome == lot) return true;
                    said = "found a raised floor at " + said + ", but the dog did not join that family, her home is now " + (dog.LotHome == null ? "none" : dog.LotHome.Name);
                    return false;
                }
                noWay++;
            }
            said = "no raised floor outdoors with a way to a yard: " + seen + " of " + lots.Count + " homes looked at: " + floors + " with a raised floor outdoors, of these " + noYard + " without a yard, " + noWay + " without a way down";
            return false;
        }

        static List<Vector3> NawFloors(Lot lot)
        {
            List<Vector3> found = new List<Vector3>();
            Vector3 zero = lot.Corners[0], x = lot.Corners[1] - zero, z = lot.Corners[3] - zero;
            int nx = (int)Math.Round(x.Length()), nz = (int)Math.Round(z.Length()), asked = 0;
            for (int level = 1; level <= 2; level++)
                for (int i = 0; i < nx; i++)
                    for (int k = 0; k < nz; k++)
                    {
                        if (++asked % 400 == 0) Simulator.Sleep(1u);
                        Vector3 pos = zero + x * ((i + 0.5f) / nx) + z * ((k + 0.5f) / nz);
                        pos.y = World.GetLevelHeight(pos.x, pos.z, level);
                        LotLocation at = LotLocation.Invalid;
                        if (World.GetLotLocation(pos, ref at) == lot.LotId && at.mLevel == level && World.HasSolidFloor(lot.LotId, at) && World.GetRoomId(pos, eRoomDefinition.LightBlocking) == 0) found.Add(pos);
                    }
            return found;
        }

        static bool NawOnFloor(Sim dog)
        {
            LotLocation at = LotLocation.Invalid;
            ulong lot = World.GetLotLocation(dog.Position, ref at);
            return lot != 0 && lot != ulong.MaxValue && World.HasSolidFloor(lot, at);
        }

        static string NawPlace(Sim dog)
        {
            LotLocation at = LotLocation.Invalid;
            World.GetLotLocation(dog.Position, ref at);
            return dog.Position.x.ToString("0.0") + "/" + dog.Position.y.ToString("0.0") + "/" + dog.Position.z.ToString("0.0") + " level " + at.mLevel + (NawOnFloor(dog) ? " on a floor" : " no floor");
        }

        // With the fix up to three rounds: both random points of the yard can miss on a small one, and another order can push the digging aside before the need has risen (multi-29t). What she did in each is told.
        static string NawCheckDig(Sim dog)
        {
            Vector3 porch;
            string lot, rounds = "";
            SccIdle(dog);
            if (!NawPorch(dog, out porch, out lot)) return lot + "; verdict: SETUP";
            bool on = ShortcutOn("digfromground");
            int aside = 0;
            for (int round = 1; ; round++)
            {
                SccIdle(dog);
                SccNeed(dog, CommodityKind.DogDestruction, -95f);
                dog.SetPosition(porch);
                Simulator.Sleep(5u);
                sScaNoDig.Clear();
                string from = NawPlace(dog), where = "nowhere", other = "none";
                int done = PatchCounters()[kNaw + 5];
                InteractionInstance order = ((InteractionDefinition)Sim.DogDigAutonomy.Singleton).CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                if (!NawUp(dog.Position) || !NawOnFloor(dog) || order == null || !dog.InteractionQueue.Add(order)) return "at " + lot + " the dog is not on the porch or does not take the order (" + from + ")" + rounds + "; verdict: SETUP";
                bool dug = false, yard = false, over = false, pushed = false;
                ExitReason why = ExitReason.None;
                for (int start = System.Environment.TickCount; System.Environment.TickCount - start < 90000; Simulator.Sleep(1u))
                {
                    foreach (InteractionInstance i in dog.InteractionQueue.InteractionList)
                        if (!(i is Sim.DogDigAutonomy) && !(i is Sim.DogDig))
                        {
                            other = NwlName(i) + " " + i.GetPriority().Level;
                            pushed |= i.GetPriority() > order.GetPriority();
                        }
                    over = !SccDigs(dog);
                    if (over) break;
                    Sim.DogDig dig = dog.CurrentInteraction as Sim.DogDig;
                    if (dig == null) continue;
                    why |= dog.ExitReason;
                    if (dug || dig.mCurrentStateMachine == null) continue;   // with it she stands at the spot and digs
                    dug = true;
                    yard = !NawUp(dog.Position);
                    where = NawPlace(dog);
                }
                float need = dog.Motives.GetValue(CommodityKind.DogDestruction);
                bool barred = ScaCannotDig(dog), ran = PatchCounters()[kNaw + 5] > done;
                pushed |= (why & ExitReason.HigherPriorityNext) != ExitReason.None;
                if (!over) SccIdle(dog);
                rounds += "; round " + round + ": dug " + dug + " at " + where + (over ? "" : ", not over") + ", the fix searched " + ran + ", need " + SccN(need) + ", barred " + barred + ", reason " + why + ", other order " + other;
                DiagLine("digfromground: " + lot + " from " + from + rounds);
                string line = "dog at -95 on a raised place at " + lot + " from " + from + rounds;
                bool good = over && dug && yard && ran && !barred && need > -70f;
                if (!on || good) return line + SccVerdict(!on && over && !dug && barred && need < -90f, good);
                bool cut = over && dug && yard && ran && !barred && pushed;
                if (cut) aside++;
                if (round < 3 && (cut || over && !dug)) continue;
                // the digging began in the yard every time and was pushed aside every time: this says nothing about the fix
                return line + (aside == 3 ? "; always pushed aside by another order; verdict: SETUP" : SccVerdict(false, false));
            }
        }
    }
}
