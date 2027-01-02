using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of drinkinpeace (TalkOrders.cs, docs/10000). A horse and a woman of their own family are greeted guests on the home lot, beside a water trough the
    // repro bought ("before" notes the troughs that were there already; only the new one is used and taken away). The horse drinks by EA's own order, then the woman sets out to talk to it with EA's SocializeWith, marked as her own choice. SIMULATED: both
    // orders are pushed instead of picked, and the thirst is set. The answer names who cut the drink.
    public static partial class Fixes
    {
        static readonly List<SimDescription> sDkpMade = new List<SimDescription>();  // the horse, the woman
        static WaterTrough sDkpTrough;
        static List<ObjectGuid> sDkpBefore;  // troughs on the home lot that are not ours; null = not noted
        static string sDkpSaid = "", sDkpAsked = "", sDkpCutter = "";
        static bool sDkpBusy;
        static int sDkpTaken, sDkpRefused, sDkpByRule;  // her orders: taken / refused / refused while drinkinpeace said no
        const float kDkpThirst = -60f;

        // "before", "make", "force" and "clean" run in a task of their own; ask again until the answer is there.
        public static object DrinkInPeaceCheck(string what)
        {
            bool on = ShortcutOn("drinkinpeace");
            string head = "drinkinpeace " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            if (sDkpBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + kTkoDrink + "=" + c[kTkoDrink] + ", done " + (kTkoDrink + 1) + "=" + c[kTkoDrink + 1] + ", errors " + (kTkoDrink + 2) + "=" + c[kTkoDrink + 2];
                DiagLine(line);
                return line;
            }
            if (sDkpSaid.Length > 0 && sDkpAsked == key) return head + sDkpSaid;
            if (what != "before" && what != "make" && what != "force" && what != "clean") return head + "unknown word; verdict: SETUP";
            sDkpBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { DkpRun(head, key, what, on); }
                finally { sDkpBusy = false; }
            }));
            return head + "running";
        }

        static void DkpRun(string head, string key, string what, bool on)
        {
            string r;
            try { r = what == "clean" ? DkpClean() : what == "before" ? DkpBefore() : what == "make" ? DkpMake() : DkpForce(on); }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: SETUP"; }
            sDkpSaid = r;
            sDkpAsked = key;
            DiagLine(head + r);
        }

        static Sim DkpSim(int i) { return i < sDkpMade.Count ? sDkpMade[i].CreatedSim : null; }

        static bool DkpEmpty(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < 600 && s.InteractionQueue.Count > 0; i++) Simulator.Sleep(1);
            return s.InteractionQueue.Count == 0;
        }

        static string DkpAway(SimDescription d)
        {
            try
            {
                Sim s = d.CreatedSim;
                MovedSims().Remove(d.FirstName + " " + d.LastName);
                if (s != null) { DkpEmpty(s); s.RemoveSimGreetedOnLot(s.LotCurrent); }
                if (d.Household != null) d.Household.Remove(d);
                if (s != null) s.Destroy();
                return "";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return " " + d.FirstName + " " + e.GetType().Name; }
        }

        static Lot DkpHome()
        {
            Sim a = Sim.ActiveActor;
            return a != null ? a.SimDescription.LotHome : null;
        }

        // Before the trough is bought: which ones belong to the player or to another check?
        static string DkpBefore()
        {
            string old = DkpClean();
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old + "; verdict: SETUP";
            Lot lot = DkpHome();
            if (lot == null) return "no home lot; verdict: SETUP";
            List<ObjectGuid> there = new List<ObjectGuid>();
            foreach (WaterTrough t in lot.GetObjects<WaterTrough>()) there.Add(t.ObjectId);
            sDkpBefore = there;
            return "noted True, troughs there already " + there.Count;
        }

        // The bought trough, null = none that is new.
        static WaterTrough DkpNew()
        {
            Lot lot = DkpHome();
            if (lot == null || sDkpBefore == null) return null;
            foreach (WaterTrough t in lot.GetObjects<WaterTrough>()) if (!sDkpBefore.Contains(t.ObjectId)) return t;
            return null;
        }

        static string DkpClean()
        {
            string bad = "";
            int n = sDkpMade.Count;
            for (int i = n - 1; i >= 0; i--) bad += DkpAway(sDkpMade[i]);
            sDkpMade.Clear();
            if (sDkpTrough == null) sDkpTrough = DkpNew();
            bool trough = sDkpTrough != null && !sDkpTrough.HasBeenDestroyed;
            if (trough) sDkpTrough.Destroy();
            sDkpTrough = null;
            sDkpBefore = null;
            return "cleaned " + n + " test Sims, trough " + trough + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static Sim DkpPlace(SimDescription d, Household h, string first, Lot lot)
        {
            d.FirstName = first;
            d.LastName = "Dkpeace";
            h.Add(d);
            sDkpMade.Add(d);
            Sim s = d.Instantiate(sDkpTrough.Position);
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.Motives.MaxEverything();
            Vector3 at, facing;
            if (GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(sDkpTrough.Position), out at, out facing)) s.SetPosition(at);
            s.GreetSimOnLot(lot);
            return s;
        }

        static string DkpMake()
        {
            if (sDkpBefore == null) return "say before first, then buy a trough; verdict: SETUP";
            if (sDkpMade.Count > 0) return "test Sims of an earlier make are there, clean first; verdict: SETUP";
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; verdict: SETUP";
            Lot lot = DkpHome();
            if (lot == null) return "no home lot; verdict: SETUP";
            sDkpTrough = DkpNew();
            if (sDkpTrough == null || !sDkpTrough.InWorld) return "no new water trough on the home lot (the step before buys one); verdict: SETUP";
            sDkpTrough.TroughFilled();
            Household h = Household.Create();
            h.Name = "Dkpeace";
            Sim horse = DkpPlace(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse), h, "Dusty", lot);
            Sim her = DkpPlace(Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), h, "Dora", lot);
            if (horse == null || her == null) return "a test Sim was not placed; verdict: SETUP";
            Relationship.Get(her, horse, true).LTR.SetLiking(60f);
            Simulator.Sleep(10);  // the lot they stand on is noted a moment later
            bool there = horse.LotCurrent == lot && her.LotCurrent == lot, greeted = horse.IsGreetedOnLot(lot) && her.IsGreetedOnLot(lot);
            return "ready " + (there && greeted) + ", other troughs " + sDkpBefore.Count + ", on the home lot " + there + ", greeted " + greeted;
        }

        static InteractionTestResult DkpAsk(Sim her, Sim horse, bool byItself)
        {
            GreyedOutTooltipCallback tip = null;
            return SocialInteractionA.Definition.CanSocializeWith(null, her, horse, byItself, ref tip);
        }

        static InteractionInstance DkpPush(InteractionDefinition def, IGameObject target, Sim actor)
        {
            InteractionInstance i = def.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            return i != null && actor.InteractionQueue.Add(i) ? i : null;
        }

        // Drinking = the thirst goes up while the order runs.
        static bool DkpDrinking(Sim horse, InteractionInstance drink)
        {
            for (int i = 0; i < 1500 && !drink.Cancelled && horse.InteractionQueue.Count > 0; i++)
            {
                if (horse.CurrentInteraction == drink && horse.Motives.GetValue(CommodityKind.HorseThirst) > kDkpThirst + 3f) return true;
                Simulator.Sleep(1);
            }
            return false;
        }

        // The drink was called off: who stands behind the horse's half of a talk?
        static bool DkpCut(Sim horse, InteractionInstance drink)
        {
            if (!drink.Cancelled && horse.InteractionQueue.HasInteraction(drink)) return false;
            sDkpCutter = "nobody";
            foreach (InteractionInstance i in horse.InteractionQueue.InteractionList)
            {
                Sim who = i is SocialInteractionB ? i.Target as Sim : null;
                if (who != null) { sDkpCutter = who.FullName; break; }
            }
            sDkpCutter += " (" + drink.CancelledReason + ")";
            return true;
        }

        // Her try lasts until the drink is cut or her queue is empty. True = cut.
        static bool DkpTalk(Sim her, Sim horse, InteractionInstance drink, InteractionDefinition def)
        {
            horse.Motives.SetValue(CommodityKind.HorseThirst, kDkpThirst);  // so that the drink does not end by itself
            int no = PatchCounters()[kTkoDrink + 1];
            bool taken = DkpPush(def, horse, her) != null;  // the game tests an order as it is added, in the same tick
            if (taken) sDkpTaken++;
            else
            {
                sDkpRefused++;
                if (PatchCounters()[kTkoDrink + 1] > no) sDkpByRule++;
                return DkpCut(horse, drink);
            }
            for (int i = 0; i < 1200; i++)
            {
                if (DkpCut(horse, drink)) return true;
                if (her.InteractionQueue.Count == 0) break;
                Simulator.Sleep(1);
            }
            return DkpCut(horse, drink);
        }

        // The test says no to her. FIXED only when each of the four orders was refused by our rule and the horse drinks on.
        static string DkpKept(bool on, bool cut, bool still)
        {
            if (cut || on && sDkpTaken > 0) return "WRONG";
            if (!on) return "NOBUG";
            return sDkpByRule < 4 ? "SETUP, an order was refused for another reason" : still ? "FIXED" : "SETUP, the drink ended by itself";
        }

        static string DkpForce(bool on)
        {
            Sim horse = DkpSim(0), her = DkpSim(1);
            if (horse == null || her == null || sDkpTrough == null || sDkpTrough.HasBeenDestroyed) return "make first; verdict: SETUP";
            for (int i = 0; i < 10; i++) PatchCounters()[kTkoDrink + i] = 0;
            sDkpCutter = "";
            sDkpTaken = sDkpRefused = sDkpByRule = 0;
            if (!DkpEmpty(horse) || !DkpEmpty(her)) return "their orders do not end; verdict: SETUP";
            InteractionTestResult idle = DkpAsk(her, horse, true);
            string say = "horse at rest: her own choice " + idle;
            if (idle != InteractionTestResult.Pass) return say + "; verdict: SETUP";

            horse.Motives.SetValue(CommodityKind.HorseThirst, kDkpThirst);
            InteractionInstance drink = DkpPush(WaterTrough.DrinkWater.Singleton, sDkpTrough, horse);
            if (drink == null) return say + "; the order to drink was refused; verdict: SETUP";
            if (!DkpDrinking(horse, drink)) return say + "; the horse did not drink, order cancelled " + drink.Cancelled + " " + drink.CancelledReason + "; verdict: SETUP";
            InteractionTestResult own = DkpAsk(her, horse, true), order = DkpAsk(her, horse, false);
            say += "; drinking: gives thirst " + drink.SatisfiesCommodity(CommodityKind.HorseThirst) + ", gives hunger " + drink.SatisfiesCommodity(CommodityKind.Hunger)
                + ", her own choice " + own + ", order of the player " + order;

            bool cut = false;
            int tries = 0;
            while (!cut && tries < 4)
            {
                cut = DkpTalk(her, horse, drink, tries < 2 ? (InteractionDefinition)Sim.SocializeWith.Singleton : Sim.TalkToPet.Singleton);
                tries++;
                if (!cut) Simulator.Sleep(10);
            }
            bool byHer = sDkpCutter.IndexOf("Dora", StringComparison.Ordinal) >= 0;
            bool still = !cut && horse.CurrentInteraction == drink;
            say += "; her orders to talk: taken " + sDkpTaken + ", refused " + sDkpRefused + ", by drinkinpeace " + sDkpByRule + "; drink cut " + cut + (cut ? " by " + sDkpCutter : ", still drinking " + still);
            string v = order != InteractionTestResult.Pass ? "SETUP" : own == InteractionTestResult.Social_TargetIsEatingOrPeeing ? DkpKept(on, cut, still)
                : on || own != InteractionTestResult.Pass ? "WRONG" : cut && byHer ? "BROKEN" : "SETUP, she did not cut it";
            DkpEmpty(her);
            DkpEmpty(horse);
            return say + "; verdict: " + v;
        }
    }
}
