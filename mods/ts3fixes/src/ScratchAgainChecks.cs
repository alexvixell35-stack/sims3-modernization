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
        delegate InteractionInstance ScaCureFn(BuffManager m, CommodityKind c, bool isExtreme);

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
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + kScaErr + "=" + c[kScaErr];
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
                        PatchCounters()[slot] = PatchCounters()[slot + 1] = PatchCounters()[kScaErr] = 0;
                        sScaLots.Clear();
                        sScaNoDig.Clear();
                        if (SccSim(0) == null || SccSim(1) == null || sSccThings.Count < 2) sSccText = "the test animals or chairs are gone; verdict: SETUP";
                        else if (sw == "scratchagain") sSccText = SccScratch(SccSim(0), SccSim(1));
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

        static bool SccYard(GameObject o, Lot home)
        {
            Vector3 pos = home.EntryPoint(), fwd = Vector3.UnitZ;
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
            GameObject like = SccLike();
            if (like == null) return "no chair in this world that can be scratched; verdict: SETUP";
            for (int i = 0; i < 2; i++)
            {
                GameObject o = GlobalFunctions.CreateObject(like.GetResourceKeyForClone(false), home.EntryPoint(), 0, Vector3.UnitZ) as GameObject;
                if (o == null) return "no chair made; verdict: SETUP";
                sSccThings.Add(o);
                if (!SccYard(o, home)) return "no free ground for a chair; verdict: SETUP";
            }
            for (int i = 0; i < 2; i++)
            {
                SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, sw == "scratchagain" ? CASAgeGenderFlags.Cat : CASAgeGenderFlags.Dog);
                if (d == null) return "no animal made; verdict: SETUP";
                d.FirstName = "Claw" + i; d.LastName = "Sccpet";
                sSccMade.Add(d);
                me.Household.Add(d);
                Sim s = d.Instantiate(home.EntryPoint());
                if (s == null) return "animal " + i + " did not come into the world; verdict: SETUP";
                s.Autonomy.IncrementAutonomyDisabled();
                s.TraitManager.RemoveAllElements();
                if (sw == "scratchagain" && i == 1) s.TraitManager.AddElement(TraitNames.NonDestructivePet);
                s.Motives.MaxEverything();
                if (!SccYard(s, home)) return "no free ground for an animal; verdict: SETUP";
            }
            Simulator.Sleep(10u);
            sSccThings[0].Repairable.BreakObject(SccSim(0), false);
            return "two animals, one scratched and one whole " + like.GetType().Name + " ready " + (ScaScratched(sSccThings[0]) && !sSccThings[1].Repairable.Broken);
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
            // A route to it failed six sim-minutes ago: the offer has to be much smaller for a while.
            object blocked = sSccBlocked.GetValue(old);
            sSccBlocked.SetValue(old, SimClock.CurrentTicks - SimClock.ConvertToTicks(6f, TimeUnit.Minutes));
            float mildBlocked = SccScore(mild, d, old);
            sSccBlocked.SetValue(old, blocked);
            SccNeed(cat, CommodityKind.CatScratch, 50f);
            float fullOld = SccScore(cat, d, old), fullWhole = SccScore(cat, d, whole);
            string scores = "cat at -80: scratched " + SccN(catOld) + ", whole " + SccN(catWhole) + "; cat with the trait at -95: scratched " + SccN(mildOld) + ", whole " + SccN(mildWhole) + ", after a failed way " + SccN(mildBlocked) + ", at -40 " + SccN(early) + "; cat at 50: scratched " + SccN(fullOld) + ", whole " + SccN(fullWhole)
                + "; the player may click the scratched one " + click;
            if (catWhole <= 0f) return scores + "; verdict: SETUP";

            // The order itself, by the animal's own idea.
            int breaks = SccBreaks(old);
            InteractionInstance order = d.CreateInstance(old, mild, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            bool taken = order.Test() && mild.InteractionQueue.Add(order);
            string run = "refused";
            float need = -95f;
            if (taken)
            {
                bool over = SccWait(mild, order, 300);
                need = mild.Motives.GetValue(CommodityKind.CatScratch);
                if (!over) { mild.InteractionQueue.CancelAllInteractions(); mild.AddExitReason(ExitReason.CanceledByScript); }
                run = (over ? "over" : "not over") + ", need " + SccN(need) + ", breaks +" + (SccBreaks(old) - breaks);
            }
            return scores + "; her own scratch on it: " + run + SccVerdict(catOld <= 0f && mildOld <= 0f && !taken,
                catOld > catWhole && mildOld > 0f && mildWhole <= 0f && mildBlocked < mildOld / 2f && early <= 0f && fullOld < Math.Max(0f, fullWhole) + 5f && !click && taken && need > -20f && SccBreaks(old) == breaks);
        }

        static int SccBreaks(GameObject o) { return (int)sSccBreaks.GetValue(o.Repairable); }

        static bool SccWait(Sim s, InteractionInstance order, int seconds)
        {
            for (int start = System.Environment.TickCount; s.InteractionQueue.HasInteraction(order) || s.InteractionQueue.IsRunning(order, true); Simulator.Sleep(5u))
                if (System.Environment.TickCount - start > seconds * 1000) return false;
            return true;
        }

        static string SccDigSearch(Sim dog)
        {
            SccNeed(dog, CommodityKind.DogDestruction, -95f);
            dog.Autonomy.DecrementAutonomyDisabled();
            InteractionInstance got;
            bool again;
            try
            {
                if (!AutonomyRestrictions.IsAutoSolveEnabled(dog, true)) return "free will is off for this dog; verdict: SETUP";
                if (SccScore(dog, (InteractionDefinition)Sim.DogDigAutonomy.Singleton, dog) <= 0f) return "the dog may not dig by itself here; verdict: SETUP";
                if (!ScaSpot(dog)) return "no spot to dig on this lot, or no way to it; verdict: SETUP";
                ScaCureFn cureOf = (ScaCureFn)Bind(typeof(ScaCureFn), null, typeof(BuffManager).GetMethod("CreateInteractionForAutoSolveBuff", kInstAll));  // bind-ok: EA's private method (hooked)
                ScaNoteNoDig(dog);   // as after a dig that failed: the search must leave digging alone
                again = cureOf(dog.BuffManager, CommodityKind.DogDestruction, true) is Sim.DogDigAutonomy;
                sScaNoDig.Clear();
                got = cureOf(dog.BuffManager, CommodityKind.DogDestruction, true);
            }
            finally { dog.Autonomy.IncrementAutonomyDisabled(); }
            string cure = got == null ? "nothing" : got is ScratchObject ? "furniture" : got is Sim.DogDigAutonomy ? "digging" : got.GetType().Name;
            if (got != null && !(got is ScratchObject) && !(got is Sim.DogDigAutonomy)) return "the search found a toy or something else first (" + cure + "); verdict: SETUP";
            // and the order itself
            string run = "";
            float need = -95f;
            if (got is Sim.DogDigAutonomy)
            {
                if (!dog.InteractionQueue.Add(got)) return "the order was not taken; verdict: WRONG";
                for (int start = System.Environment.TickCount; dog.InteractionQueue.Count > 0 && System.Environment.TickCount - start < 200000; ) Simulator.Sleep(5u);
                need = dog.Motives.GetValue(CommodityKind.DogDestruction);
                run = ", need after digging " + SccN(need);
            }
            return "for a dog at -95 at home the search finds " + cure + run + "; after a failed dig it finds digging " + again + SccVerdict(!(got is Sim.DogDigAutonomy), need > -70f && !again);
        }

        static InteractionDefinition SccChew() { return (InteractionDefinition)sScaChew.DeclaringType.GetField("Singleton", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static).GetValue(null); }

        static string SccEvening(Sim dog)
        {
            InteractionDefinition dig = (InteractionDefinition)Sim.DogDigAutonomy.Singleton;
            GameObject toy = GlobalFunctions.CreateObjectOutOfWorld("chewToyBone", ProductVersion.EP5) as ChewToy;
            if (toy == null) return "no chew toy made; verdict: SETUP";
            sSccThings.Add(toy);
            toy.AddToWorld();
            if (!SccYard(toy, dog.LotHome)) return "no free ground for the toy; verdict: SETUP";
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
            for (int i = 0; i < 3; i++)
            {
                SccNeed(one, CommodityKind.DogDestruction, -50f);
                SccNeed(two, CommodityKind.DogDestruction, -50f);
                InteractionInstance order = d.CreateInstance(two, one, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!one.InteractionQueue.Add(order)) return "the fight was not taken; verdict: SETUP";
                bool over = SccWait(one, order, 120);
                float a = one.Motives.GetValue(CommodityKind.DogDestruction), b = two.Motives.GetValue(CommodityKind.DogDestruction);
                if (!over) { one.InteractionQueue.CancelAllInteractions(); one.AddExitReason(ExitReason.CanceledByScript); SccWait(one, order, 20); }
                if (a > -45f) return "after the fight the attacker is at " + SccN(a) + ", the attacked dog at " + SccN(b) + " (both began at -50)" + SccVerdict(b <= -50f, b > -45f);
            }
            return "no fight took place in three tries; verdict: SETUP";
        }
    }
}
