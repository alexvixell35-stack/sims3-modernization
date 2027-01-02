using System;
using System.Collections.Generic;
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
        const int kNclGallopMinutes = 75;  // need -50 to 100 at 200 an hour is 45 minutes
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

        static bool NclPut(Sim s, Lot lot)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(lot.EntryPoint()), out pos, out fwd)) return false;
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

        // The game's own gallop of a horse nobody sees. Judged by the order and the need.
        static string NclGallopForce()
        {
            string miss = NclMissing();
            if (miss != null) return miss;
            Sim horse = NclSim(1);
            if (!NclPut(horse, sNclFrom)) return "no place for the horse; verdict: SETUP";
            Simulator.Sleep(5);
            horse.Motives.SetValue(CommodityKind.HorseExercise, -50f);
            InteractionInstance ii = NclOrder(Sim.GallopAround.Singleton as InteractionDefinition, horse, horse);
            if (ii == null) return "the gallop was not taken; verdict: SETUP";
            DateAndTime start = SimClock.CurrentTime();
            bool ran = false, over = false, seen = false;
            float passed = 0f;
            while (passed < kNclGallopMinutes && !over)
            {
                Simulator.Sleep(10);
                if (horse.HasBeenDestroyed) return "the horse is gone; verdict: SETUP";
                passed = SimClock.ElapsedTime(TimeUnit.Minutes, start);
                bool now = horse.CurrentInteraction == ii;
                ran |= now;
                seen |= horse.Autonomy.IsSufficientlyOnScreenForHighLODSimulation;
                over = ran && !now;
            }
            float need = horse.Motives.GetValue(CommodityKind.HorseExercise);
            string line = "gallop of an unseen horse, autonomous " + ii.Autonomous + ", ran " + ran + ", seen " + seen + ", over " + over + " after " + (int)passed + " sim-min, exercise " + (int)need;
            if (!ran || seen || (over && (passed < 30f || need < 90f))) return line + "; verdict: SETUP";
            return line + "; verdict: " + (!over ? "BROKEN" : ShortcutOn("needclock") ? "FIXED" : "NOBUG");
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
