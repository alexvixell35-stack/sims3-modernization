using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;

namespace Ts3Fixes
{
    // butlercookpath (tuning kButlerCookPath, ON by default: restores EA's intended behavior; docs/2493). EA bug fix [verified, decompiled]:
    // BabysitterSituationBase.Babysitting.CheckForChild (every 10 sim-minutes, babysitter and butler alike) calls the static
    // Babysitter.CanAttendToSim / Babysitter.AttendToNeedsOfSim. EA wrote the butler's own versions as instance members and
    // never calls them: BabysitterSituationBase.AttendToNeedsOfSim (the only caller of the virtual ShouldStartPreparingFoodFor)
    // has no callers; ButlerSituation.ShouldStartPreparingFoodFor (hunger <= Butler.MinHungerBeforeStartCooking and decaying;
    // a sleeping Sim only within TimeCanStartCookBeforeSimWakes of waking), ButlerSituation.CanAttendToSim (anyone at home)
    // and ButlerSituation.PrepareFood(checkForElapsedTime: true) (TimeBetweenSuccessfulCookingSessions cooldown, then the
    // ButlerCook state: a group meal with a call to meal when more than one Sim is hungry) are reached only from the
    // player's Ask to Cook (PrepareFood(false)). The static path cooks one serving for any "hungry" child, asleep or not,
    // with no cooldown (its checkForElapsedTime is ignored), and never cooks for a teen or adult.
    // Fix, for a butler whose situation is not leaving (LeaveLot, NPCIsFired) or exited, inside its CheckForChild:
    //   CanAttendToSim: EA's answer, or the butler's own (at home), never a pet.
    //   AttendToNeedsOfSim: the butler's ShouldStartPreparingFoodFor (EA's override, by reflection: it is protected) for a
    //   non-toddler, fewer servings on the lot (EA's NumFoodOnLot) than Sims the butler would start cooking for -> EA's
    //   ButlerSituation.PrepareFood(true). Otherwise a child gets EA's static body for its lonely Chat, except when EA's static
    //   hunger branch would cook (that is the butler's rule's call now); an adult is only cooked for.
    // The babysitter (BabysitterSituation) keeps EA's static path: the base virtual equals it.
    // Stacking: CheckForChild is also swapped by svcleavealarm (docs/2137) and, if installed, by other mods; the swaps chain
    // (each hook calls the body below it), and this hook only sets a window around the body below, so the order does not
    // matter. CanAttendToSim is also swapped by babysitpets (docs/2490, pets refused); chained the same way.
    // Every lot (EA bug fix: a service NPC's cooking choice; nothing teleported, faked or saved differently). The hooks go
    // in only when the switch is on at load.
    // Counters [13150] butler checks run with the butler's rules, [13151] butler meals started (PrepareFood(true)),
    // [13152] adults attended (fed by the butler's rule), [13153] EA static cooking left to the butler's rule, [13154] errors.
    public static partial class Fixes
    {
        const int kBcpChecks = 13150, kBcpMeals = 13151, kBcpAdults = 13152, kBcpStatic = 13153, kBcpErrors = 13154, kBcpWould = 14080;
        static ButlerSituation sBcpButler;  // the butler whose CheckForChild runs now (the sim thread only)
        static readonly MethodInfo sBcpShouldStart = typeof(ButlerSituation).GetMethod("ShouldStartPreparingFoodFor",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Sim) }, null);

        static void ApplyButlerCookPath()
        {
            if (!ShortcutOn("butlercookpath")) return;
            Patch(typeof(BabysitterSituationBase.Babysitting), "CheckForChild", Type.EmptyTypes, typeof(BcpCheckHook), "CheckHook", "CheckOrig");
            Patch(typeof(Babysitter), "CanAttendToSim", new Type[] { typeof(Sim) }, typeof(BcpCanHook), "CanHook", "CanOrig");
            Patch(typeof(Babysitter), "AttendToNeedsOfSim", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(bool) }, typeof(BcpAttendHook), "AttendHook", "AttendOrig");
        }

        static bool BcpShouldStart(ButlerSituation b, Sim s)
        {
            return sBcpShouldStart != null && (bool)sBcpShouldStart.Invoke(b, new object[] { s });
        }

        // Sims the butler would start cooking for now: attended (EA's or the butler's rule, no pet), not a toddler or baby,
        // and the butler's own hunger rule.
        static int BcpWanting(ButlerSituation b)
        {
            int n = 0;
            foreach (Sim s in Babysitter.GetExtendedHouseholdSims(b.Lot))
            {
                if (s == null || s.SimDescription == null || s.SimDescription.ToddlerOrBelow) continue;
                if (!ButlerCookPathCore.CanAttend(BcpCanHook.CanOrig(s), s.IsPet, b.CanAttendToSim(s))) continue;
                if (BcpShouldStart(b, s)) n++;
            }
            return n;
        }

        static string BcpStateName(ButlerSituation b)
        {
            return b.Child != null ? b.Child.GetType().Name : "";
        }

        // Agent check (repro butlercookpath-check): hooks, switch, counters; per butler on a lot, its state and how many Sims
        // its own rule would cook for against the servings on the lot.
        public static string ButlerCookPathCheck(string what)
        {
            int[] c = PatchCounters();
            string butlers = "";
            try
            {
                foreach (ButlerSituation b in Situation.GetSituations<ButlerSituation>())
                {
                    if (b == null || b.Worker == null || b.Lot == null) continue;
                    butlers += " [" + BcpStateName(b) + " wanting=" + BcpWanting(b) + " food=" + Babysitter.NumFoodOnLot(b.Worker, Quality.Neutral) + "]";
                }
            }
            catch (Exception e) { butlers += " scan failed: " + e.GetType().Name; }
            if (what == "result")
            {
                string line = "butlercookpath result (switch " + (ShortcutOn("butlercookpath") ? "on" : "off") + "): would " + kBcpWould + "=" + c[kBcpWould]
                    + ", fixed " + kBcpMeals + "=" + c[kBcpMeals] + ", errors " + kBcpErrors + "=" + c[kBcpErrors] + ", checks " + kBcpChecks + "=" + c[kBcpChecks]
                    + ", adults " + kBcpAdults + "=" + c[kBcpAdults] + ", static " + kBcpStatic + "=" + c[kBcpStatic];
                DiagLine(line);
                return line;
            }
            return "butlercookpath " + what + ": hooks=" + (EpSwapCount(typeof(BcpCheckHook)) + EpSwapCount(typeof(BcpCanHook)) + EpSwapCount(typeof(BcpAttendHook)))
                + "/3 switch=" + (ShortcutOn("butlercookpath") ? 1 : 0) + " shouldstart=" + (sBcpShouldStart != null ? 1 : 0) + " butlers:" + (butlers.Length == 0 ? " none" : butlers)
                + "; would=" + c[kBcpWould] + " checks=" + c[kBcpChecks] + " meals=" + c[kBcpMeals] + " adults=" + c[kBcpAdults] + " static=" + c[kBcpStatic] + " errors=" + c[kBcpErrors];
        }

        // Swapped onto BabysitterSituationBase+Babysitting.CheckForChild: `this` is EA's step. Sets the butler window around
        // the body below (EA's, or another fix's swap that chains to EA's).
        public class BcpCheckHook
        {
            public void CheckHook()
            {
                ButlerSituation b = null;
                bool on = ShortcutOn("butlercookpath");
                try
                {
                    BabysitterSituationBase sit = ((BabysitterSituationBase.Babysitting)(object)this).Parent;
                    ButlerSituation bs = sit as ButlerSituation;
                    if (bs != null && ButlerCookPathCore.UseButlerRules(true, true, bs.SituationExited, BcpStateName(bs))) b = bs;
                    // would: the butler's rule wants a meal that EA's static body will not start (read-only count)
                    if (!on && b != null && b.Worker != null && b.Worker.LotCurrent != null && BcpWanting(b) > Babysitter.NumFoodOnLot(b.Worker, Quality.Neutral))
                        PatchCounters()[kBcpWould]++;
                }
                catch (Exception) { PatchCounters()[kBcpErrors]++; }
                if (!on || b == null) { CheckOrig(); return; }
                ButlerSituation prev = sBcpButler;
                sBcpButler = b;
                PatchCounters()[kBcpChecks]++;
                try { CheckOrig(); }
                finally { sBcpButler = prev; }
            }
            public void CheckOrig() { } // receives BabysitterSituationBase+Babysitting.CheckForChild
        }

        // Swapped onto Babysitter.CanAttendToSim(Sim).
        public class BcpCanHook
        {
            public static bool CanHook(Sim sim)
            {
                bool ea = CanOrig(sim);
                ButlerSituation b = sBcpButler;
                if (ea || b == null || sim == null) return ea;
                try { return ButlerCookPathCore.CanAttend(false, sim.IsPet, b.CanAttendToSim(sim)); }
                catch (Exception) { PatchCounters()[kBcpErrors]++; return ea; }
            }
            public static bool CanOrig(Sim sim) { return false; } // receives Babysitter.CanAttendToSim
        }

        // Swapped onto Babysitter.AttendToNeedsOfSim(Sim, Sim, bool, bool).
        public class BcpAttendHook
        {
            public static bool AttendHook(Sim worker, Sim sim, bool attendingToChild, bool preparingFood)
            {
                ButlerSituation b = sBcpButler;
                if (b == null || worker == null || sim == null || worker != b.Worker) return AttendOrig(worker, sim, attendingToChild, preparingFood);
                int v;
                try
                {
                    bool toddler = sim.SimDescription.ToddlerOrBelow;
                    bool start = !preparingFood && !toddler && BcpShouldStart(b, sim);
                    int food = start ? Babysitter.NumFoodOnLot(worker, Quality.Neutral) : 0;
                    int wanting = start ? BcpWanting(b) : 0;
                    bool eaAttends = BcpCanHook.CanOrig(sim);
                    v = ButlerCookPathCore.Attend(preparingFood, toddler, start, food, wanting, eaAttends, false, false);
                    if (v == ButlerCookPathCore.kCook)
                    {
                        if (b.PrepareFood(true))
                        {
                            PatchCounters()[kBcpMeals]++;
                            if (!eaAttends) PatchCounters()[kBcpAdults]++;
                            return true;
                        }
                        v = ButlerCookPathCore.Attend(preparingFood, toddler, start, food, wanting, eaAttends, false, true);
                    }
                    if (v == ButlerCookPathCore.kEaLonely)
                    {
                        // EA's static hunger branch: not cooking, not a toddler, hungry, fewer servings than hungry members
                        bool eaWouldCook = !preparingFood && !toddler && sim.Motives.IsHungry()
                            && Babysitter.NumFoodOnLot(worker, Quality.Neutral) < Babysitter.ValidHungryHouseholdMembers(worker).Count;
                        v = ButlerCookPathCore.Attend(preparingFood, toddler, start, food, wanting, eaAttends, eaWouldCook, true);
                        if (eaWouldCook) PatchCounters()[kBcpStatic]++;
                    }
                }
                catch (Exception) { PatchCounters()[kBcpErrors]++; return AttendOrig(worker, sim, attendingToChild, preparingFood); }
                return v == ButlerCookPathCore.kEaLonely && AttendOrig(worker, sim, attendingToChild, preparingFood);
            }
            public static bool AttendOrig(Sim worker, Sim sim, bool attendingToChild, bool preparingFood) { return false; } // receives Babysitter.AttendToNeedsOfSim
        }
    }
}
