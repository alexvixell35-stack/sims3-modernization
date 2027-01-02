using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // Harness checks of ScratchAgain.cs (docs/12798): "make" puts two test animals of the played family and two chairs in the yard, "force" asks the game's own test, score, search or fight, "clean" takes all away.
    // Each step runs in a task of its own: ask again until the answer is there. Fires on the home lot are put out at the start and the end.
    public static partial class Fixes
    {
        delegate InteractionInstance ScaCureFn(CommodityKind c, bool isExtreme);

        static readonly List<SimDescription> sSccMade = new List<SimDescription>();
        static readonly List<GameObject> sSccThings = new List<GameObject>();   // 0 scratched, 1 whole
        static readonly System.Reflection.FieldInfo sSccBreaks = typeof(RepairableComponent).GetField("mNumberOfBreaks", kInstAll);
        static readonly System.Reflection.FieldInfo sSccBlocked = typeof(GameObject).GetField("mLastBlocked", kInstAll);
        static bool sSccBusy;
        static string sSccSaid = "", sSccSaidTo = "", sSccText = "";

        public static object ScratchAgainCheck(string what) { return SccCheck("scratchagain", what, kSca); }
        public static object DogDigSearchCheck(string what) { return SccCheck("dogdigsearch", what, kSca + 2); }
        public static object DogEveningDigCheck(string what) { return SccCheck("dogeveningdig", what, kSca + 4); }
        public static object PetFightBothCheck(string what) { return SccCheck("petfightboth", what, kSca + 6); }

        static object SccCheck(string sw, string what, int slot)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + SccErrSlot(slot) + "=" + c[SccErrSlot(slot)];
                DiagLine(line);
                return line;
            }
            if (what != "make" && what != "force" && what != "clean") return head + "make, force, result or clean";
            if (sSccBusy) return head + "running";
            if (sSccSaidTo == key) return head + sSccSaid;   // asked again: the same answer
            sSccBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { SccRun(sw, head, key, what, slot); }
                finally { sSccBusy = false; }
            }));
            return head + "running";
        }

        static int SccErrSlot(int slot) { return slot >= kNaw ? kNawErr : kScaErr; }

        static void SccRun(string sw, string head, string key, string what, int slot)
        {
            try
            {
                Sim me = Sim.ActiveActor;
                Lot home = me == null || me.Household == null ? null : me.Household.LotHome;
                if (home != null && what != "force") SccFires(home);
                if (what != "force") sSccText = SccAway();
                if (what != "clean")
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP5)) sSccText = "Pets is not installed; verdict: SETUP";
                    else if (home == null) sSccText = "no played family with a home; verdict: SETUP";
                    else if (what == "make") sSccText = SccMake(sw, me, home);
                    else
                    {
                        PatchCounters()[slot] = PatchCounters()[slot + 1] = PatchCounters()[SccErrSlot(slot)] = 0;
                        sNawRows.Clear();
                        sScaLots.Clear();
                        sScaNoDig.Clear();
                        if (SccSim(0) == null || sw != "dogdigsearch" && sw != "digfromground" && SccSim(1) == null || sw != "petfightboth" && sSccThings.Count < 2) sSccText = "the test animals or chairs are gone; verdict: SETUP";
                        else if (sw == "scratchagain") sSccText = SccScratch(SccSim(0), SccSim(1));
                        else if (sw == "needafterwake") sSccText = NawCheckWake(SccSim(0));
                        else if (sw == "scratchwanted") sSccText = NawCheckWanted(SccSim(0), SccSim(1));
                        else if (sw == "digfromground") sSccText = NawCheckDig(SccSim(0));
                        else if (sw == "dogdigsearch") sSccText = SccDigSearch(SccSim(0));
                        else if (sw == "dogeveningdig") sSccText = SccEvening(SccSim(0));
                        else sSccText = SccFight(SccSim(0), SccSim(1));
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { sSccText = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sScaHour = -1f; }
            sSccSaid = sSccText;
            sSccSaidTo = key;
            DiagLine(head + sSccText);
        }

        static void SccFires(Lot home) { foreach (Fire f in home.GetObjects<Fire>()) if (!f.HasBeenDestroyed) f.ExtinguishFireNow(true); }

        static Sim SccSim(int i) { Sim s = i < sSccMade.Count ? sSccMade[i].CreatedSim : null; return s == null || s.HasBeenDestroyed ? null : s; }

        static string SccAway()
        {
            string bad = "";
            foreach (SimDescription d in sSccMade)
            {
                Sim s = d.CreatedSim;
                if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.AddExitReason(ExitReason.CanceledByScript); s.SetObjectToReset(); }
            }
            if (sSccMade.Count > 0) Simulator.Sleep(5u);
            foreach (SimDescription d in sSccMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (s != null && !s.HasBeenDestroyed) s.Destroy();
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            int n = sSccMade.Count;
            sSccMade.Clear();
            foreach (GameObject o in sSccThings) if (!o.HasBeenDestroyed) o.Destroy();
            sSccThings.Clear();
            return "cleaned " + n + " test animals" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // Free grass, dirt or sand on the ground of the lot: the entry point can be on a raised porch, where no dog may dig. Without such a place the entry point is taken.
        static Vector3 SccGround(Lot home)
        {
            GameObject hole = GlobalFunctions.CreateObjectOutOfWorld("dogDigHole", ProductVersion.EP5) as GameObject;
            if (hole == null) return home.EntryPoint();
            try
            {
                for (int i = 0; i < 40; i++, Simulator.Sleep(1u))
                {
                    sbyte[] ground = new sbyte[1];
                    Vector3 pos = home.GetRandomPosition(false, true, TerrainType.LotTerrain, ground), fwd = Vector3.UnitZ;
                    if (pos == Vector3.Invalid || pos == Vector3.Zero) continue;
                    if (!GlobalFunctions.FindGoodLocationNearby(hole, ref pos, ref fwd, 0f, GlobalFunctions.FindGoodLocationStrategies.All,
                        FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.LocatorMustBeOnGrassDirtOrSand)) continue;
                    if (ScaDigGround(home, pos)) return pos;
                }
            }
            finally { hole.Destroy(); }
            return home.EntryPoint();
        }

        static bool SccPut(GameObject o, Vector3 pos)
        {
            Vector3 fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd)) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            return true;
        }

        // Something the game lets animals scratch, as small as a chair: a copy of the first one that is there.
        static GameObject SccLike()
        {
            foreach (GameObject o in Queries.GetObjects<GameObject>())
            {
                if (o is IPetBed || o is IAmGnome || o is IBandInstrument || o.InUse || !(o is ISittable) || o.Repairable == null || o.Repairable.ObjectRepairableType != RepairableComponent.RepairableType.Scratched) continue;
                Vector3 size = o.BoundingBox.max - o.BoundingBox.min;
                if (size.x < 1.3f && size.z < 1.3f) return o;
            }
            return null;
        }

        static string SccMake(string sw, Sim me, Lot home)
        {
            bool chairs = sw != "petfightboth";   // two dogs that fight need free ground and no fresh damage to look at
            Vector3 spot = SccGround(home);
            GameObject like = SccLike();
            if (chairs && like == null) return "no chair in this world that can be scratched; verdict: SETUP";
            for (int i = 0; chairs && i < 2; i++)
            {
                GameObject o = GlobalFunctions.CreateObject(like.GetResourceKeyForClone(false), home.EntryPoint(), 0, Vector3.UnitZ) as GameObject;
                if (o == null) return "no chair made; verdict: SETUP";
                sSccThings.Add(o);
                if (!SccPut(o, spot + Vector3.UnitX * (4f * i))) return "no free ground for a chair; verdict: SETUP";
            }
            bool cats = sw == "scratchagain" || sw == "needafterwake" || sw == "scratchwanted";
            int animals = sw == "dogdigsearch" || sw == "digfromground" ? 1 : 2;   // a second dog beside her could win the search with a fight (FightPet cures the same need)
            for (int i = 0; i < animals; i++)
            {
                SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, cats ? CASAgeGenderFlags.Cat : CASAgeGenderFlags.Dog);
                if (d == null) return "no animal made; verdict: SETUP";
                d.FirstName = "Claw" + i; d.LastName = "Sccpet";
                sSccMade.Add(d);
                me.Household.Add(d);
                Sim s = d.Instantiate(home.EntryPoint());
                if (s == null) return "animal " + i + " did not come into the world; verdict: SETUP";
                s.Autonomy.IncrementAutonomyDisabled();
                s.TraitManager.RemoveAllElements();
                if (cats && i == 1) s.TraitManager.AddElement(TraitNames.NonDestructivePet);
                s.Motives.MaxEverything();
                if (!SccPut(s, spot + Vector3.UnitZ * 2f)) return "no free ground for an animal; verdict: SETUP";
            }
            Simulator.Sleep(10u);
            if (!chairs) return "two dogs ready " + (SccSim(0) != null && SccSim(1) != null);
            sSccThings[0].Repairable.BreakObject(SccSim(0), false);
            return (animals == 1 ? "one dog" : "two animals") + ", one scratched and one whole " + like.GetType().Name + " ready " + (ScaScratched(sSccThings[0]) && !sSccThings[1].Repairable.Broken);
        }

        // desireslope keeps the worth of a need for one tick of the game clock.
        static void SccNeed(Sim s, CommodityKind k, float v)
        {
            s.Motives.SetValue(k, v);
            long was = SimClock.CurrentTicks;
            for (int i = 0; i < 300 && SimClock.CurrentTicks == was; i++) Simulator.Sleep(1u);
        }

        static float SccScore(Sim s, InteractionDefinition d, GameObject o)
        {
            return new InteractionObjectPair(d, o).TestAndCalculateScore(s.Autonomy, AutonomySearchType.Autonomy, InteractionFlags.Autonomous);
        }

        static string SccN(float f) { return f.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture); }
        static string SccVerdict(bool broken, bool good) { return "; verdict: " + (broken ? "BROKEN" : good ? "FIXED" : "WRONG"); }

        static string SccScratch(Sim cat, Sim mild)
        {
            GameObject old = sSccThings[0], whole = sSccThings[1];
            InteractionDefinition d = ScratchObject.Singleton;
            if (!ScaScratched(old) || whole.Repairable.Broken) return "the chairs are not one scratched and one whole; verdict: SETUP";
            if (ScaHasPost(old.LotCurrent)) return "there is a scratching post or condo on the lot; verdict: SETUP";
            SccNeed(cat, CommodityKind.CatScratch, -80f);
            float catOld = SccScore(cat, d, old), catWhole = SccScore(cat, d, whole);
            bool click = d.CreateInstance(old, cat, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Test();
            SccNeed(mild, CommodityKind.CatScratch, -40f);
            float early = SccScore(mild, d, old);
            SccNeed(mild, CommodityKind.CatScratch, -95f);
            float mildOld = SccScore(mild, d, old), mildWhole = SccScore(mild, d, whole);
            // The game takes 50 off the offer for the trait (measured): a whole chair is refused until the need is down to about -76.
            float[] needs = new float[] { -65f, -70f, -80f };
            float last = 0f;
            bool offOld = true, offWhole = true, rising = true;
            string between = "";
            // A route to it failed six sim-minutes ago: the offer has to be much smaller for a while.
            object blocked = sSccBlocked.GetValue(old);
            sSccBlocked.SetValue(old, SimClock.CurrentTicks - SimClock.ConvertToTicks(6f, TimeUnit.Minutes));
            float mildBlocked = SccScore(mild, d, old);
            sSccBlocked.SetValue(old, blocked);
            foreach (float n in needs)
            {
                SccNeed(mild, CommodityKind.CatScratch, n);
                float o = SccScore(mild, d, old), w = SccScore(mild, d, whole);
                between += ", at " + SccN(n) + " " + SccN(o) + " and " + SccN(w);
                offOld &= o <= 0f;
                offWhole &= w <= 0f || n < -75f;
                rising &= o > last;
                last = o;
            }
            rising &= mildOld > last;
            SccNeed(cat, CommodityKind.CatScratch, 50f);
            float fullOld = SccScore(cat, d, old), fullWhole = SccScore(cat, d, whole);
            string scores = "cat at -80: scratched " + SccN(catOld) + ", whole " + SccN(catWhole) + "; cat with the trait at -95: scratched " + SccN(mildOld) + ", whole " + SccN(mildWhole) + ", after a failed way " + SccN(mildBlocked) + between + ", at -40 scratched " + SccN(early) + "; cat at 50: scratched " + SccN(fullOld) + ", whole " + SccN(fullWhole)
                + "; the player may click the scratched one " + click;
            if (catWhole <= 0f) return scores + "; verdict: SETUP";

            // The order itself, by the animal's own idea. An order that ends on the way is given again; one that reached the scratching is judged as it is.
            // The tables give 150 an hour and 45 to 60 sim-minutes: from -95 the need gets above -20 after 30 minutes of scratching.
            int breaks = SccBreaks(old);
            bool taken, began = false;
            string run = "";
            float need = -95f;
            int start = System.Environment.TickCount;
            for (int i = 1; ; i++)
            {
                SccPut(mild, old.Position + Vector3.UnitZ * 1.5f);
                SccNeed(mild, CommodityKind.CatScratch, -95f);
                taken = SccOwnScratch(mild, old, out began, ref run);
                need = mild.Motives.GetValue(CommodityKind.CatScratch);
                if (!taken || began || i == 5 || System.Environment.TickCount - start > 80000) break;
            }
            run = run.TrimStart() + (taken ? ", need " + SccN(need) + ", breaks +" + (SccBreaks(old) - breaks) : "");
            bool broken = catOld <= 0f && mildOld <= 0f && offOld && !taken;
            if (taken && !began)
            {
                // Did the place keep her away, or the fix? A cat without the trait on the whole chair shows it: that is the game's own way.
                bool whole1;
                string control = "";
                SccPut(cat, whole.Position + Vector3.UnitZ * 1.5f);
                SccNeed(cat, CommodityKind.CatScratch, -80f);
                SccOwnScratch(cat, whole, out whole1, ref control);
                run += "; a cat on the whole chair:" + control;
                if (!whole1) return scores + "; her own scratch on it: " + run + "; no cat gets to a chair here; verdict: SETUP";
            }
            return scores + "; her own scratch on it: " + run + SccVerdict(broken,
                catOld > catWhole && mildOld > mildWhole && offWhole && rising && mildBlocked < mildOld / 2f && early <= 0f && fullOld < Math.Max(0f, fullWhole) + 5f && !click && taken && began && need > -20f && SccBreaks(old) == breaks);
        }

        // One order of free will. began: the cat stood at the thing and its scratching had started. said gets how it went: minutes of scratching and the last reason to stop.
        static bool SccOwnScratch(Sim cat, GameObject o, out bool began, ref string said)
        {
            began = false;
            ScratchObject order = ScratchObject.Singleton.CreateInstance(o, cat, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true) as ScratchObject;
            if (order == null || !order.Test() || !cat.InteractionQueue.Add(order)) { said += " refused"; return false; }
            long from = 0, last = 0;
            ExitReason why = ExitReason.None;
            bool over = true;
            Vector3 at = cat.Position;
            for (int start = System.Environment.TickCount; cat.InteractionQueue.HasInteraction(order) || cat.InteractionQueue.IsRunning(order, true); Simulator.Sleep(1u))
            {
                if (order.mCurrentStateMachine != null)
                {
                    if (!began) from = SimClock.CurrentTicks;
                    began = true;
                    last = SimClock.CurrentTicks;
                }
                if (cat.ExitReason != ExitReason.None) why = cat.ExitReason;
                if (System.Environment.TickCount - start > 120000) { over = false; break; }
            }
            if (cat.ExitReason != ExitReason.None) why = cat.ExitReason;   // the game clears it only when the next order starts
            if (!over) { cat.InteractionQueue.CancelAllInteractions(); cat.AddExitReason(ExitReason.CanceledByScript); SccWait(cat, order, 20); }
            // On the way: no step = no way or refused at the start; near the thing = the turn failed.
            string way = " ended on the way, went " + SccN((cat.Position - at).Length()) + " m, " + SccN(cat.GetDistanceToObject(o)) + " m off, allowed now " + ScratchObject.Singleton.CreateInstance(o, cat, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true).Test();
            said += (began ? " scratched " + SccN(SimClock.ConvertFromTicks(last - from, TimeUnit.Minutes)) + " min" : way) + (over ? "" : ", not over") + " (reason " + why + ")";
            return true;
        }

        // Nothing left over from before.
        static void SccIdle(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            s.AddExitReason(ExitReason.CanceledByScript);
            for (int i = 0; i < 100 && s.InteractionQueue.Count > 0; i++) Simulator.Sleep(5u);
        }

        static int SccBreaks(GameObject o) { return (int)sSccBreaks.GetValue(o.Repairable); }

        static bool SccWait(Sim s, InteractionInstance order, int seconds)
        {
            for (int start = System.Environment.TickCount; s.InteractionQueue.HasInteraction(order) || s.InteractionQueue.IsRunning(order, true); Simulator.Sleep(5u))
                if (System.Environment.TickCount - start > seconds * 1000) return false;
            return true;
        }

        // Is her digging still in the queue? The free order puts the real one behind itself before it ends.
        static bool SccDigs(Sim dog)
        {
            foreach (InteractionInstance i in dog.InteractionQueue.InteractionList) if (i is Sim.DogDigAutonomy || i is Sim.DogDig) return true;
            return false;
        }

        static string SccDigSearch(Sim dog)
        {
            // The place first, while her free will is still off: no order of her own may come before the digging.
            bool spot = ScaSpot(dog);
            int begun = System.Environment.TickCount;
            for (int i = 0; !spot && i < 12 && System.Environment.TickCount - begun < 60000; i++)   // another place on the lot
            {
                if (!SccPut(dog, SccGround(dog.LotHome))) continue;
                Simulator.Sleep(10u);
                spot = ScaSpot(dog);
            }
            if (!spot) return "no spot to dig on this lot, or no way to it; verdict: SETUP";
            SccNeed(dog, CommodityKind.DogDestruction, -95f);
            dog.Autonomy.DecrementAutonomyDisabled();
            InteractionInstance got;
            bool again;
            try
            {
                if (!AutonomyRestrictions.IsAutoSolveEnabled(dog, true)) return "free will is off for this dog; verdict: SETUP";
                if (SccScore(dog, (InteractionDefinition)Sim.DogDigAutonomy.Singleton, dog) <= 0f) return "the dog may not dig by itself here; verdict: SETUP";
                // Bound to this dog's own manager. Bound to null, with the manager as first argument, the method ran without an object and the game crashed at 0x00E549BA (multi-29m).
                ScaCureFn cureOf = (ScaCureFn)Bind(typeof(ScaCureFn), dog.BuffManager, typeof(BuffManager).GetMethod("CreateInteractionForAutoSolveBuff", kInstAll));  // bind-ok: EA's private method (hooked)
                ScaNoteNoDig(dog);   // as after a dig that failed: the search must leave digging alone
                again = cureOf(CommodityKind.DogDestruction, true) is Sim.DogDigAutonomy;
                sScaNoDig.Clear();
                got = cureOf(CommodityKind.DogDestruction, true);
            }
            finally { dog.Autonomy.IncrementAutonomyDisabled(); }
            string cure = got == null ? "nothing" : got is ScratchObject ? "furniture" : got is Sim.DogDigAutonomy ? "digging" : got.GetType().Name;
            if (got != null && !(got is ScratchObject) && !(got is Sim.DogDigAutonomy)) return "the search found a toy or something else first (" + cure + "); verdict: SETUP";
            // and the order itself
            string run = "";
            float need = -95f;
            bool dug = false, over = false;
            if (got is Sim.DogDigAutonomy)
            {
                SccIdle(dog);
                SccNeed(dog, CommodityKind.DogDestruction, -95f);
                if (!dog.InteractionQueue.Add(got)) return "the order was not taken; verdict: WRONG";
                for (int start = System.Environment.TickCount; System.Environment.TickCount - start < 200000; Simulator.Sleep(5u))
                {
                    over = !SccDigs(dog);
                    if (over) break;
                    Sim.DogDig dig = dog.CurrentInteraction as Sim.DogDig;
                    dug |= dig != null && dig.mCurrentStateMachine != null;   // she stands at the spot and digs
                }
                need = dog.Motives.GetValue(CommodityKind.DogDestruction);
                if (!over) SccIdle(dog);
                run = ", she dug " + dug + (over ? "" : ", not over") + ", need after digging " + SccN(need);
            }
            return "for a dog at -95 at home the search finds " + cure + run + "; after a failed dig it finds digging " + again + SccVerdict(!(got is Sim.DogDigAutonomy), over && dug && need > -70f && !again);
        }

        static InteractionDefinition SccChew() { return (InteractionDefinition)sScaChew.DeclaringType.GetField("Singleton", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static).GetValue(null); }

        static string SccEvening(Sim dog)
        {
            InteractionDefinition dig = (InteractionDefinition)Sim.DogDigAutonomy.Singleton;
            GameObject toy = GlobalFunctions.CreateObjectOutOfWorld("chewToyBone", ProductVersion.EP5) as ChewToy;
            if (toy == null) return "no chew toy made; verdict: SETUP";
            sSccThings.Add(toy);
            toy.AddToWorld();
            if (!SccPut(toy, dog.Position)) return "no free ground for the toy; verdict: SETUP";
            Simulator.Sleep(10u);
            SccNeed(dog, CommodityKind.DogDestruction, 20f);
            sScaHour = 21f;
            float evening = SccScore(dog, dig, dog), toyEvening = SccScore(dog, SccChew(), toy);
            ScaNoteNoDig(dog);   // as after a dig that failed
            float failed = SccScore(dog, dig, dog);
            sScaNoDig.Clear();
            sScaHour = 12f;
            float noon = SccScore(dog, dig, dog), toyNoon = SccScore(dog, SccChew(), toy);
            sScaHour = 21f;
            SccNeed(dog, CommodityKind.DogDestruction, 90f);
            float full = SccScore(dog, dig, dog);
            SccNeed(dog, CommodityKind.DogDestruction, 20f);
            SccNeed(dog, CommodityKind.Hunger, -60f);
            float hungry = SccScore(dog, dig, dog);
            SccNeed(dog, CommodityKind.Hunger, 100f);
            SccNeed(dog, CommodityKind.DogDestruction, -95f);
            sScaHour = 12f;
            float need = SccScore(dog, dig, dog);
            if (need <= 0f) return "the dog may not dig by itself here; verdict: SETUP";
            return "digging at need 20: at 21 h " + SccN(evening) + ", at 12 h " + SccN(noon) + ", after a failed dig " + SccN(failed) + ", hungry " + SccN(hungry) + "; chew toy at 21 h " + SccN(toyEvening) + ", at 12 h " + SccN(toyNoon) + "; at need 90 at 21 h " + SccN(full) + "; at need -95 at 12 h " + SccN(need)
                + SccVerdict(evening <= noon && toyEvening <= toyNoon, evening >= 50f && evening <= 100f && toyEvening > toyNoon && toyEvening >= evening && failed < 20f && noon < 20f && hungry < 20f && full < 20f);
        }

        static string SccFight(Sim one, Sim two)
        {
            InteractionDefinition d = new Sim.FightPet.FightPetDefinition();
            int[] c = PatchCounters();
            int tries = 0, fights = 0;
            string why = "";
            for (int start = System.Environment.TickCount; tries < 10 && System.Environment.TickCount - start < 240000; )
            {
                tries++;
                // Both free, close together on open ground, and nothing left over from the last try.
                SccIdle(one);
                SccIdle(two);
                Vector3 spot = SccGround(one.LotHome);
                if (!SccPut(one, spot) || !SccPut(two, spot + Vector3.UnitX * 2f)) { why = "no free ground"; continue; }
                Simulator.Sleep(30u);
                SccNeed(one, CommodityKind.DogDestruction, -50f);
                SccNeed(two, CommodityKind.DogDestruction, -50f);
                int before = c[kSca + 6] + c[kSca + 7];
                InteractionInstance order = d.CreateInstance(two, one, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!one.InteractionQueue.Add(order)) { why = "order refused"; continue; }
                bool over = SccWait(one, order, 90);
                float a = one.Motives.GetValue(CommodityKind.DogDestruction), b = two.Motives.GetValue(CommodityKind.DogDestruction);
                if (!over) { one.InteractionQueue.CancelAllInteractions(); one.AddExitReason(ExitReason.CanceledByScript); SccWait(one, order, 20); }
                bool fought = c[kSca + 6] + c[kSca + 7] > before;   // the two dogs were at it: counted in both arms
                if (fought) fights++;
                why = (over ? "over" : "not over") + ", fight begun " + fought + ", attacker at " + SccN(a) + ", attacked at " + SccN(b) + ", reasons " + one.ExitReason + " / " + two.ExitReason;
                if (a > -45f) return "after the fight the attacker is at " + SccN(a) + ", the attacked dog at " + SccN(b) + " (both began at -50), try " + tries + SccVerdict(b <= -50f, b > -45f);
            }
            return "no whole fight in " + tries + " tries (" + fights + " begun; the last: " + why + "); verdict: SETUP";
        }
    }
}
