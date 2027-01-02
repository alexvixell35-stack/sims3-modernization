using System;
using Sims3.Gameplay;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Objects;

namespace Ts3Fixes
{
    // Harness checks of PetNeedsWise.cs (docs/12787). Each makes its own Sims in the played family on the home lot ("make"), asks the game's own scoring of free will ("force"),
    // and takes everything away ("clean"). "orders" gives the foal's real bottle order towards a sleeping, a busy and a free woman and names how each ended.
    // All of them run in a task of their own: ask again until the answer is there. What is kept over a wait lies in static fields.
    public static partial class Fixes
    {
        delegate string PnwStep(string what, Sim me);

        static readonly List<SimDescription> sPnwMade = new List<SimDescription>();
        static readonly List<GameObject> sPnwThings = new List<GameObject>();
        static bool sPnwBusy;
        static PnwStep sPnwNow;
        static int sPnwWho;  // whose order is waited for
        static int sPnwSince;  // since when the lying down of "petgetup force" goes on
        const int kPnwLieSeconds = 240;  // it must be over before the harness stops asking (400 s)
        static string sPnwSaid = "", sPnwSaidTo = "", sPnwText = "";
        static InteractionInstance sPnwOrder;
        static readonly FieldInfo sPnwSleeps = typeof(Sim).GetField("mIsSleeping", kInstAll), sPnwResult = typeof(SocialInteraction).GetField("mResultCode", kInstAll);

        static object PnwCheck(string sw, string what, int slot, PnwStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (sPnwBusy) return head + "running";
            if (sPnwSaidTo == key) return head + sPnwSaid;  // asked again: the same answer
            if (what != "make" && what != "force" && what != "orders" && what != "old" && what != "need" && what != "clean") return head + "make, force, orders, old, need, result or clean";
            sPnwBusy = true;
            sPnwNow = step;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { PnwRun(head, key, what, slot); }
                finally { sPnwBusy = false; }
            }));
            return head + "running";
        }

        static void PnwRun(string head, string key, string what, int slot)
        {
            try
            {
                if (what == "make" || what == "clean") { PnwLetGo(); Simulator.Sleep(5u); sPnwText = PnwAway(); }
                if (what != "clean")
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP5)) sPnwText = "Pets is not installed; verdict: SETUP";
                    else if (Sim.ActiveActor == null || Sim.ActiveActor.Household == null || Sim.ActiveActor.Household.LotHome == null) sPnwText = "no played family with a home; verdict: SETUP";
                    else
                    {
                        if (what == "force" || what == "old" || what == "need") for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                        sPnwText = sPnwNow(what, Sim.ActiveActor);
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { sPnwText = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sPnwRaw = false; sPnwOldRule = false; sPnwHour = -1f; }
            sPnwSaid = sPnwText;
            sPnwSaidTo = key;
            DiagLine(head + sPnwText);
        }

        static void PnwLetGo()
        {
            foreach (SimDescription d in sPnwMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (s == null || s.HasBeenDestroyed) continue;
                    sPnwSleeps.SetValue(s, false);
                    PetSurfacePosture lies = s.Posture as PetSurfacePosture;
                    GameObject under = lies == null ? null : lies.Container as PetSurfacePosture.PetSurfaceFloorJig;
                    if (under != null && !sPnwThings.Contains(under)) sPnwThings.Add(under);
                    s.InteractionQueue.CancelAllInteractions();
                    s.AddExitReason(ExitReason.CanceledByScript);
                    s.SetObjectToReset();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { DiagLine("petneedswise: letting go of " + d.FirstName + " failed: " + e.GetType().Name + " " + e.Message); }
        }

        static string PnwAway()
        {
            string bad = "";
            foreach (SimDescription d in sPnwMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (s != null && !s.HasBeenDestroyed) { sPnwLet.Remove(s.ObjectId.Value); s.InteractionQueue.CancelAllInteractions(); s.UnParent(); s.Destroy(); }
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            int n = sPnwMade.Count;
            sPnwMade.Clear();
            foreach (GameObject o in sPnwThings)
                try { if (!o.HasBeenDestroyed) o.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + o.GetType().Name + " " + e.GetType().Name; }
            sPnwThings.Clear();
            sPnwOrder = null; sPnwAsked = null; sPnwAskedAt = -1;
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static Sim PnwSim(int i) { Sim s = i < sPnwMade.Count ? sPnwMade[i].CreatedSim : null; return s == null || s.HasBeenDestroyed ? null : s; }

        static bool PnwYard(GameObject o, Lot home)
        {
            Vector3 pos = home.EntryPoint(), fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd)) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            return true;
        }

        static string PnwMake(Sim me, CASAgeGenderFlags age, CASAgeGenderFlags species)
        {
            SimDescription d = species == CASAgeGenderFlags.Human ? Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue)
                : GeneticsPet.MakeRandomPet(age, CASAgeGenderFlags.Female, species);
            if (d == null) return "no " + age + " " + species + " could be made; verdict: SETUP";
            d.FirstName = "Need" + sPnwMade.Count; d.LastName = "Pnwpet";
            sPnwMade.Add(d);
            me.Household.Add(d);
            Sim s = d.Instantiate(me.LotHome.EntryPoint());
            if (s == null) return d.FirstName + " did not come into the world; verdict: SETUP";
            s.Autonomy.IncrementAutonomyDisabled();
            s.TraitManager.RemoveAllElements();  // a trait has its own likings
            s.Motives.MaxEverything();
            return PnwYard(s, me.LotHome) ? null : "no free ground for " + d.FirstName + "; verdict: SETUP";
        }

        static bool PnwGone()
        {
            Sim s = PnwSim(sPnwWho);
            return sPnwOrder == null || s == null || !s.InteractionQueue.HasInteraction(sPnwOrder) && !s.InteractionQueue.IsRunning(sPnwOrder, true);
        }

        // Until the order of this test Sim has left its queue.
        static bool PnwWait(int who, int seconds)
        {
            int start = System.Environment.TickCount;
            sPnwWho = who;
            while (!PnwGone())
            {
                if (System.Environment.TickCount - start > seconds * 1000) return false;
                Simulator.Sleep(1u);
            }
            return true;
        }

        // The game's own number for a choice by free will. raw = without what this fix adds.
        static float PnwScore(Sim s, InteractionDefinition d, GameObject target, bool raw)
        {
            sPnwRaw = raw;
            sPnwAskedAt = -1;
            try { return s.Autonomy.CalculateScoreForObjectInteraction(new InteractionObjectPair(d, target)); }
            finally { sPnwRaw = false; }
        }

        // How many times the game's number; -1 when the game itself does not want it.
        static float PnwTimes(Sim s, InteractionDefinition d, GameObject target, float hour)
        {
            sPnwHour = hour;
            try
            {
                float raw = PnwScore(s, d, target, true);
                return raw <= 0f ? -1f : (float)Math.Round(PnwScore(s, d, target, false) / raw, 2);
            }
            finally { sPnwHour = -1f; }
        }

        static string PnwN(float f) { return f.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture); }

        static string PnwVerdict(bool broken, bool fixedNow) { return "; verdict: " + (broken ? "BROKEN" : fixedNow ? "FIXED" : "WRONG"); }

        // ---- foalsupper: make, force, orders --------------------------------------------------------------------------------

        static string PnwFoalStep(string what, Sim me)
        {
            if (what == "make")
            {
                for (int i = 0; i < 3; i++) { string w = PnwMake(me, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Human); if (w != null) return w; }
                return PnwMake(me, CASAgeGenderFlags.Child, CASAgeGenderFlags.Horse) ?? "three women and a foal ready True";
            }
            for (int i = 0; i < 4; i++) if (PnwSim(i) == null || PnwSim(i).LotCurrent != me.LotHome) return "test Sim " + i + " is not on the home lot; verdict: SETUP";
            if (!PnwSim(3).IsFoal) return "the young horse is no foal; verdict: SETUP";
            return what == "orders" ? PnwOrders(PnwSim(0), PnwSim(1), PnwSim(2), PnwSim(3)) : PnwFoalForce(PnwSim(0), PnwSim(1), PnwSim(2), PnwSim(3));
        }

        // An order of the player that lasts: the game's own "wait to be talked to".
        static bool PnwOccupy(Sim s, Sim other)
        {
            s.InteractionQueue.Add(Sim.WaitToBeTalkedTo.Singleton.CreateInstance(other, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            InteractionInstance head = s.InteractionQueue.GetHeadInteraction();
            return head is Sim.WaitToBeTalkedTo && head.GetPriority().Level >= InteractionPriorityLevel.UserDirected;
        }

        static void PnwRelease(Sim s) { s.InteractionQueue.CancelAllInteractions(); s.AddExitReason(ExitReason.CanceledByScript); }

        // The order the test itself gave ends: without the wait it would be named as something from outside.
        static void PnwIdle(Sim s) { for (int i = 0; i < 300 && s.InteractionQueue.Count > 0; i++) Simulator.Sleep(1u); }

        // What a Sim has to do right now, with whom and who wanted it.
        static string PnwDoes(Sim s)
        {
            string r = s.IsSleeping ? "sleeps" : "";
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                string what = i.GetType().FullName;
                GameObject to = i.Target as GameObject;
                r += (r.Length == 0 ? "" : ", ") + what.Substring(what.LastIndexOf('.') + 1) + " with " + (to is Sim ? ((Sim)to).FullName : to == null ? "nothing" : to.GetType().Name)
                    + " " + i.GetPriority().Level + (i.Autonomous ? " by free will" : "");
            }
            return r;
        }

        // The test Sims share the yard with a whole family and with Sims of earlier checks: what somebody gave this one to do is named in "had", taken back and waited for.
        static bool PnwQuiet(Sim s, int seconds, ref string had)
        {
            for (int start = System.Environment.TickCount; ; Simulator.Sleep(10u))
            {
                string does = PnwDoes(s);
                if (does.Length == 0) return true;
                does = s.FirstName + ": " + does;
                if (had.IndexOf(does, StringComparison.Ordinal) < 0 && had.Length < 300) had += (had.Length == 0 ? "" : "; ") + does;
                if (System.Environment.TickCount - start > seconds * 1000) return false;
                s.InteractionQueue.CancelAllInteractions();
            }
        }

        // Our speed fix desireslope keeps the worth of a need for one tick of the game clock: without the wait the next score would be that of the old need.
        static void PnwSet(Sim s, CommodityKind k, float v)
        {
            s.Motives.SetValue(k, v);
            long was = SimClock.CurrentTicks;
            for (int i = 0; i < 300 && SimClock.CurrentTicks == was; i++) Simulator.Sleep(1u);
        }

        static bool PnwTold(Sim person, Sim foal)
        {
            return Sim.BottleFeedFoal.SimActor_Singleton.CreateInstance(foal, person, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Test();
        }

        // Measured again, three times at most, when one of the two women was given something to do meanwhile: such numbers say nothing.
        static string PnwFoalForce(Sim sleeper, Sim busy, Sim free, Sim foal)
        {
            string had = "";
            for (int i = 0; i < 3; i++)
            {
                PnwSet(foal, CommodityKind.Hunger, -60f);
                if (!PnwQuiet(free, 30, ref had) || !PnwQuiet(busy, 30, ref had)) return "a woman does not get free (" + had + "); verdict: SETUP";
                if (!PnwOccupy(busy, free))
                {
                    had += (had.Length == 0 ? "" : "; ") + "order of the busy one not first: " + PnwDoes(busy);
                    PnwRelease(busy);
                    PnwIdle(busy);
                    continue;
                }
                string r = PnwFoalScores(sleeper, busy, free, foal), now = PnwDoes(free);
                if (now.Length == 0) return (had.Length == 0 ? "" : "(taken back first: " + had + ") ") + r;
                had += (had.Length == 0 ? "" : "; ") + "while measuring the free one: " + now;
                PnwIdle(busy);
            }
            return "one of the two women was given something to do each time (" + had + "); verdict: SETUP";
        }

        static string PnwFoalScores(Sim sleeper, Sim busy, Sim free, Sim foal)
        {
            InteractionDefinition bottle = Sim.BottleFeedFoal.FoalActor_Singleton;
            bool asleep, onOrder, full, told;
            float times, evening, noon, rawSleeper, rawBusy;
            try
            {
                sPnwSleeps.SetValue(sleeper, true);
                rawSleeper = PnwScore(foal, bottle, sleeper, true);
                rawBusy = PnwScore(foal, bottle, busy, true);
                asleep = PnwScore(foal, bottle, sleeper, false) > 0f;
                onOrder = PnwScore(foal, bottle, busy, false) > 0f;
                times = PnwTimes(foal, bottle, free, 12f);
                PnwSet(foal, CommodityKind.Hunger, 10f);
                evening = PnwTimes(foal, bottle, free, 19f);
                noon = PnwTimes(foal, bottle, free, 12f);
                PnwSet(foal, CommodityKind.Hunger, 60f);
                full = PnwScore(foal, bottle, free, false) > 0f;
                PnwSet(foal, CommodityKind.Hunger, -60f);
                told = PnwTold(free, foal) && PnwTold(busy, foal);
            }
            finally { sPnwSleeps.SetValue(sleeper, false); PnwRelease(busy); }
            if (rawSleeper <= 0f || rawBusy <= 0f || times < 0f) return "the game's own score: sleeping " + PnwN(rawSleeper) + ", busy " + PnwN(rawBusy) + ", free times " + PnwN(times) + "; verdict: SETUP";
            return "at hunger -60 the foal would go to a sleeping woman " + asleep + ", to one on an order of the player " + onOrder + ", to a free one x" + PnwN(times) + "; at hunger 10 in the evening x" + PnwN(evening)
                + ", at noon x" + PnwN(noon) + "; at hunger 60 " + full + "; the player may send them to feed it " + told
                + PnwVerdict(asleep && onOrder && times == 1f && full && told, !asleep && !onOrder && times == 8f && (evening < 0f || evening == 4f && noon == 3f) && !full && told);
        }

        static string PnwOneOrder(Sim foal, Sim person, int seconds)
        {
            foal.Motives.SetValue(CommodityKind.Hunger, -60f);
            sPnwOrder = Sim.BottleFeedFoal.FoalActor_Singleton.CreateInstance(person, foal, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            if (!foal.InteractionQueue.Add(sPnwOrder)) return "not taken (its test says no)";
            DateAndTime since = SimClock.CurrentTime();
            bool over = PnwWait(3, seconds);
            float min = SimClock.ElapsedTime(TimeUnit.Minutes, since);
            if (!over) { foal.InteractionQueue.CancelAllInteractions(); PnwWait(3, 10); }
            return (over ? "over after " : "still there after ") + PnwN(min) + " min, result " + sPnwResult.GetValue(sPnwOrder) + ", hunger " + PnwN(foal.Motives.GetValue(CommodityKind.Hunger));
        }

        // Evidence, both arms alike: how the real order ends. It proves or refutes that the orders that end at once are those towards people who cannot answer.
        static string PnwOrders(Sim sleeper, Sim busy, Sim free, Sim foal)
        {
            string a, b, c, had = "";
            PnwIdle(busy);  // the order of "force" ends
            try { sPnwSleeps.SetValue(sleeper, true); a = PnwOneOrder(foal, sleeper, 40); }
            finally { sPnwSleeps.SetValue(sleeper, false); }
            try { b = PnwOccupy(busy, free) ? PnwOneOrder(foal, busy, 60) : "she did not take her order"; }
            finally { PnwRelease(busy); }
            PnwQuiet(free, 30, ref had);
            c = (had.Length == 0 ? "" : "(taken back first: " + had + ") ") + PnwOneOrder(foal, free, 150);
            return "the foal's real order to a sleeping woman: " + a + "; to a busy one: " + b + "; to a free one: " + c + "; fed by the free one " + (foal.Motives.GetValue(CommodityKind.Hunger) > 50f);
        }

        public static object FoalSupperCheck(string what) { return PnwCheck("foalsupper", what, kPnwFoal, PnwFoalStep); }

        // ---- petgetup: make, force ------------------------------------------------------------------------------------------

        static string PnwUpStep(string what, Sim me)
        {
            if (what == "make")
            {
                string w = PnwMake(me, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Dog) ?? PnwMake(me, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Cat) ?? PnwMake(me, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Dog);
                if (w != null) return w;
                PetBowl b = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98A4ADUL, 0x319E4F1Du, 0x48000000u)) as PetBowl;  // the cheap bowl
                if (b == null) return "no bowl could be made; verdict: SETUP";
                sPnwThings.Add(b);
                if (!PnwYard(b, me.LotHome)) return "no free ground for the bowl; verdict: SETUP";
                b.AddToWorld();
                b.MaxFoodUnits(Quality.Any);
                return "two dogs, a cat and a full bowl ready " + b.HasFood;
            }
            if (what != "force") return "make|force|result|clean";
            for (int i = 0; i < 3; i++) if (PnwSim(i) == null || PnwSim(i).LotCurrent != me.LotHome) return "test animal " + i + " is not on the home lot; verdict: SETUP";
            return PnwUpForce(PnwSim(0), PnwSim(1), PnwSim(2));
        }

        // By its own choice, as free will gives it: on the animal itself.
        static bool PnwLie(int i, ref string orders)
        {
            sPnwOrder = PetSurfacePosture.LayDownHere.Singleton.CreateInstance(PnwSim(i), PnwSim(i), new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true);
            return PnwLies(i, "by itself", ref orders);
        }

        // By the player: a click on the ground beside it. Refused on the animal itself (LayDownHere.Definition.Test). "said": what became of every spot.
        static bool PnwLieSent(int i, ref string said, ref string orders)
        {
            Dictionary<string, int> no = new Dictionary<string, int>();
            string first = "";
            bool lies = false;
            for (int spot = 0, tries = 0; spot < 24 && tries < 3 && !lies && PnwSim(i) != null && PnwLeft() > 0; spot++)
            {
                string heights, why = PnwClick(PnwSim(i), spot, out heights);
                if (why != null)
                {
                    int n;
                    no.TryGetValue(why, out n);
                    no[why] = n + 1;
                    if (first.Length == 0) first = ", the first one " + heights;
                    continue;
                }
                tries++;
                lies = PnwLies(i, "by click " + tries + " at " + heights, ref orders);
            }
            said = "";
            foreach (KeyValuePair<string, int> k in no) said += (said.Length == 0 ? "" : ", ") + k.Key + " x" + k.Value;
            said = "spots refused: " + (said.Length == 0 ? "none" : said + first);
            return lies;
        }

        // The order of a click on the ground at one of 24 spots, 1.5, 3 and 5 m around; null = given, else why not. A click hits the floor one sees, and on a lot
        // that can lie above the bare terrain: the height is that of the floor the animal stands on.
        static string PnwClick(Sim s, int spot, out string heights)
        {
            double turn = spot * Math.PI / 4;
            float far = spot < 8 ? 1.5f : spot < 16 ? 3f : 5f;
            Vector3 p = s.Position;
            p.x += far * (float)Math.Cos(turn);
            p.z += far * (float)Math.Sin(turn);
            float bare = World.GetTerrainHeight(p.x, p.z);
            p.y = s.Level > 0 ? World.GetLevelHeight(p.x, p.z, s.Level) : bare;
            heights = "floor " + PnwN(p.y) + ", bare terrain " + PnwN(bare) + ", dog " + PnwN(s.Position.y) + " on level " + s.Level;
            LotLocation at = LotLocation.Invalid;
            if (World.GetLotLocationAtFloor(p, ref at) != s.LotHome.LotId) return "not on the home lot";
            if (at.mRoom != 0) return "in a room";
            GameObjectHit hit = new GameObjectHit(GameObjectHitType.LotTerrain);
            hit.mPoint = p;
            InteractionInstanceParameters click = new InteractionInstanceParameters(new InteractionObjectPair(PetSurfacePosture.LayDownHere.Singleton, Terrain.Singleton), s,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true, hit);
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult test = PetSurfacePosture.LayDownHere.Singleton.Test(ref click, ref tip);
            if (!InteractionDefinitionUtilities.IsPass(test)) return "by the game's test " + test;
            sPnwOrder = PetSurfacePosture.LayDownHere.Singleton.CreateInstanceFromParameters(ref click);
            return sPnwOrder == null ? "no order made" : null;
        }

        static int PnwLeft() { return kPnwLieSeconds - (System.Environment.TickCount - sPnwSince) / 1000; }

        // Gives the order and waits for its end. One that does not end is taken back, or the next would wait behind it. "orders": how it went.
        static bool PnwLies(int i, string how, ref string orders)
        {
            Sim s = PnwSim(i);
            int left = PnwLeft();
            if (s == null || left <= 0) return false;
            string name = s.FirstName;
            Vector3 from = s.Position;
            bool taken = s.InteractionQueue.Add(sPnwOrder), over = taken && PnwWait(i, Math.Min(60, left));
            s = PnwSim(i);
            string end = "is gone";
            if (s != null) end = (taken ? over ? "over" : "not over in time" : "not taken") + ", walked " + PnwN((s.Position - from).Length()) + " m, exit reason " + s.ExitReason + ", does " + PnwDoes(s);
            if (s != null && taken && !over)
            {
                s.InteractionQueue.CancelAllInteractions();
                end += PnwWait(i, 10) ? ", taken back" : ", could not be taken back";
                s = PnwSim(i);
            }
            bool lies = s != null && PnwDown(s);
            orders += "; " + name + " " + how + ": " + end + ", lies " + lies;
            return lies;
        }

        static void PnwNeeds(Sim s, float hunger, float bladder)
        {
            s.Motives.MaxEverything();
            s.Motives.SetValue(CommodityKind.Hunger, hunger);
            PnwSet(s, CommodityKind.Bladder, bladder);
        }

        // The cat is asked at hunger -20: no need yet for the fix, but the bowl counts. At 0 and above a full belly is worth nothing to the game (its hunger curve is flat there).
        static bool PnwWants(Sim s, float hunger, float bladder)
        {
            PnwNeeds(s, hunger, bladder);
            return PnwScore(s, PetBowl.EatFood.Singleton, sPnwThings[0], false) > 0f;
        }

        // Both do without an animal that got up: PnwUpForce looks at that after the measurement.
        static bool PnwHeld(Sim s) { PetSurfacePosture lies = s.Posture as PetSurfacePosture; return lies != null && (DateAndTime)sPnwStamp.GetValue(lies) != DateAndTime.Invalid; }
        static void PnwHourFromNow(Sim s) { PetSurfacePosture lies = s.Posture as PetSurfacePosture; if (lies != null) lies.SetPreferSurfacePostureTimeStamp(); }

        static string PnwUpForce(Sim dog, Sim cat, Sim sent)
        {
            if (sPnwThings.Count == 0 || sPnwThings[0].HasBeenDestroyed || !((PetBowl)sPnwThings[0]).HasFood) return "the bowl is gone or empty; verdict: SETUP";
            bool dogUp = PnwWants(dog, -45f, 90f), catUp = PnwWants(cat, -20f, -40f), catIdle = PnwWants(cat, -20f, 90f);
            if (!dogUp || !catUp || !catIdle) return "standing, the dog wants the bowl at hunger -45 " + dogUp + ", the cat at -20 with bladder -40 " + catUp + ", with bladder 90 " + catIdle + "; verdict: SETUP";
            PnwNeeds(dog, 50f, 90f); PnwNeeds(cat, 50f, 90f); PnwNeeds(sent, 50f, 90f);
            // One that walks to its place can push another one up again: whoever stands is told again, three rounds and kPnwLieSeconds at most.
            string said = "not clicked", orders = "";
            sPnwSince = System.Environment.TickCount;
            for (int i = 0; i < 3 && PnwLeft() > 0 && !PnwAllLie(dog, cat, sent); i++)
            {
                orders = "; round " + (i + 1);  // the last round is told
                if (!PnwDown(sent) && !PnwLieSent(2, ref said, ref orders)) break;
                if (!PnwDown(dog)) PnwLie(0, ref orders);
                if (!PnwDown(cat)) PnwLie(1, ref orders);
            }
            if (!PnwAllLie(dog, cat, sent)) return PnwWhoLies(dog, cat, sent) + (PnwLeft() > 0 ? "" : "; stopped after " + kPnwLieSeconds + " s") + "; verdict: SETUP; clicks for that dog: " + said + orders;
            string r = PnwUpLook(dog, cat, sent);
            return PnwAllLie(dog, cat, sent) ? r : "one got up while it was measured: " + PnwWhoLies(dog, cat, sent) + "; verdict: SETUP";
        }

        static bool PnwDown(Sim s) { return !s.HasBeenDestroyed && s.Posture is PetSurfacePosture; }
        static bool PnwAllLie(Sim dog, Sim cat, Sim sent) { return PnwDown(dog) && PnwDown(cat) && PnwDown(sent); }
        static string PnwWhoLies(Sim dog, Sim cat, Sim sent) { return "lies: dog " + PnwDown(dog) + ", cat " + PnwDown(cat) + ", dog sent by the player " + PnwDown(sent); }

        static string PnwUpLook(Sim dog, Sim cat, Sim sent)
        {
            bool d = PnwHeld(dog), c = PnwHeld(cat), p = PnwHeld(sent);
            if (!d || !c || p) return "the game's hour runs: dog " + d + ", cat " + c + ", dog sent by the player " + p + "; verdict: SETUP";
            PnwHourFromNow(dog);  // the game gave both their hour; it counts from now, as lying down took a while
            PnwHourFromNow(cat);
            PnwWants(dog, 0f, 90f);
            bool dogStays = PnwHeld(dog), catIdle = PnwWants(cat, -20f, 90f), catStays = PnwHeld(cat);  // no need: the hour must go on
            bool hungry = PnwWants(dog, -45f, 90f), ended = !PnwHeld(dog);
            bool must = PnwWants(cat, -20f, -40f), catEnded = !PnwHeld(cat);
            bool told = PnwWants(sent, -45f, 90f);
            PnwHourFromNow(dog);  // it found nothing and lay down again
            bool again = PnwWants(dog, -45f, 90f);
            bool same = dogStays && catStays && !catIdle && !again && told;
            return "lying down by themselves and without need, the hour goes on: dog at hunger 0 " + dogStays + ", cat at hunger -20 " + catStays + " (wants the full bowl " + catIdle
                + "); at hunger -45 the dog wants it " + hungry + ", its hour ended " + ended + ", lain down again in that hour " + again
                + "; the cat at hunger -20 that has to go out (bladder -40) wants it " + must + ", its hour ended " + catEnded + "; a dog sent to lie down by the player wants it at -45 " + told
                + PnwVerdict(same && !hungry && !must && !ended && !catEnded, same && hungry && must && ended && catEnded);
        }

        public static object PetGetUpCheck(string what) { return PnwCheck("petgetup", what, kPnwUp, PnwUpStep); }

        // ---- pettired: make, force, old, need ------------------------------------------------------------------------------------------

        static string PnwTiredStep(string what, Sim me)
        {
            if (what == "make") return PnwMake(me, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Dog) ?? PnwMake(me, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Horse)
                ?? PnwMake(me, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Cat) ?? "a dog, a horse and a cat ready True";
            if (what == "old" || what == "need") return PnwRunNeed(PnwSim(0), PnwSim(1), PnwSim(2), what == "old");
            if (what != "force") return "make|force|old|need|result|clean";
            Sim dog = PnwSim(0), horse = PnwSim(1);
            if (dog == null || horse == null) return "no dog or no horse; verdict: SETUP";
            CommodityKind[] wishes = { CommodityKind.Fun, CommodityKind.HorseExercise };
            foreach (CommodityKind k in wishes) for (int i = 0; i < 2; i++) if (PnwSim(i).Motives.HasMotive(k)) PnwSim(i).Motives.SetValue(k, -55f);  // the horse wants to run, but is not yet in want (below -60)
            string a = PnwDay(dog, (InteractionDefinition)Sim.RunAround.Singleton), b = PnwDay(horse, (InteractionDefinition)Sim.GallopAround.Singleton);
            PnwLoad(null, null);  // as at the next load of a world
            string a2 = PnwDay(dog, (InteractionDefinition)Sim.RunAround.Singleton), b2 = PnwDay(horse, (InteractionDefinition)Sim.GallopAround.Singleton);
            string r = "dog runs about " + a + "; horse gallops " + b + "; the same after the next load " + (a == a2 && b == b2) + "; table: elder at 13 h " + PnwN(PnwLively(13f, 50f, true, false, false)) + ", lively cat at 2 h " + PnwN(PnwLively(2f, 60f, false, true, false));
            if (a.IndexOf("x-1", StringComparison.Ordinal) >= 0 || b.IndexOf("x-1", StringComparison.Ordinal) >= 0) return r + "; x-1 = the game itself does not want it; verdict: SETUP";
            return r + PnwVerdict(a == kPnwSame && b == kPnwSame, a == kPnwLess && b == kPnwLess && a == a2 && b == b2);
        }

        const string kPnwSame = "rested at 10 h x1, at 2 h x1, energy -30 x1, energy -60 x1", kPnwLess = "rested at 10 h x1, at 2 h x0.25, energy -30 x0.25, energy -60 x0";

        static string PnwDay(Sim s, InteractionDefinition d)
        {
            PnwSet(s, CommodityKind.Energy, 50f);
            string r = "rested at 10 h x" + PnwN(PnwTimes(s, d, s, 10f));
            PnwSet(s, CommodityKind.Energy, 20f);
            r += ", at 2 h x" + PnwN(PnwTimes(s, d, s, 2f));
            PnwSet(s, CommodityKind.Energy, -30f);
            r += ", energy -30 x" + PnwN(PnwTimes(s, d, s, 10f));
            PnwSet(s, CommodityKind.Energy, -60f);
            r += ", energy -60 x" + PnwN(PnwTimes(s, d, s, 10f));
            PnwSet(s, CommodityKind.Energy, 90f);
            return r;
        }

        const string kPnwNeedOld = "exercise -80 x0.25, -55 x0.25; energy -30: exercise -80 x0.25, -55 x0.25; energy -60: exercise -80 x0",
            kPnwNeedNew = "exercise -80 x1, -55 x0.25; energy -30: exercise -80 x0.5, -55 x0.25; energy -60: exercise -80 x0";

        // A horse in want of a run at 2 h. "old" = by the rule as first built (no switch of the player's: the one who tests turns it back). Dog and cat must be the same in both.
        static string PnwRunNeed(Sim dog, Sim horse, Sim cat, bool old)
        {
            if (!ShortcutOn("pettired")) return "the switch is off; verdict: SETUP";
            if (dog == null || horse == null || cat == null) return "no dog, no horse or no cat; verdict: SETUP";
            if (!horse.Motives.HasMotive(CommodityKind.HorseExercise)) return "the horse has no need to run; verdict: SETUP";
            sPnwOldRule = old;
            string h = "exercise -80 x" + PnwGallops(horse, 20f, -80f) + ", -55 x" + PnwGallops(horse, 20f, -55f) + "; energy -30: exercise -80 x" + PnwGallops(horse, -30f, -80f)
                + ", -55 x" + PnwGallops(horse, -30f, -55f) + "; energy -60: exercise -80 x" + PnwGallops(horse, -60f, -80f);
            PnwSet(horse, CommodityKind.Energy, 90f);
            if (dog.Motives.HasMotive(CommodityKind.Fun)) dog.Motives.SetValue(CommodityKind.Fun, -60f);
            PnwSet(dog, CommodityKind.Energy, 20f);
            PnwSet(cat, CommodityKind.Energy, 20f);
            string d = PnwN(PnwTimes(dog, (InteractionDefinition)Sim.RunAround.Singleton, dog, 2f)), c = PnwCatTimes(cat);
            string r = (old ? "old rule" : "new rule") + ", horse at 2 h, energy 20: " + h + "; dog at 2 h x" + d + ", cat x" + c
                + "; table in want: at 2 h with energy -20 " + PnwN(PnwLively(2f, -20f, false, false, true)) + ", elder at 13 h " + PnwN(PnwLively(13f, 50f, true, false, true));
            if (h.IndexOf("x-1", StringComparison.Ordinal) >= 0 || d == "-1") return r + "; x-1 = the game itself does not want it; verdict: SETUP";
            bool same = d == "0.25" && c == "0.25";
            return r + PnwVerdict(same && h == kPnwNeedOld, same && h == kPnwNeedNew);
        }

        static string PnwGallops(Sim horse, float energy, float exercise)
        {
            PnwSet(horse, CommodityKind.Energy, energy);
            PnwSet(horse, CommodityKind.HorseExercise, exercise);
            return PnwN(PnwTimes(horse, (InteractionDefinition)Sim.GallopAround.Singleton, horse, 2f));
        }

        // The cat is asked of our own function alone: how much the game offers a cat here is not what is looked at.
        static string PnwCatTimes(Sim cat)
        {
            sPnwHour = 2f;
            try { return PnwN(PnwTiredScore(cat, new InteractionObjectPair((InteractionDefinition)Sim.RunAround.Singleton, cat))); }
            finally { sPnwHour = -1f; }
        }

        public static object PetTiredCheck(string what) { return PnwCheck("pettired", what, kPnwTired, PnwTiredStep); }
    }
}
