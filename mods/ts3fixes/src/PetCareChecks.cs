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
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Objects;

namespace Ts3Fixes
{
    // Harness checks of PetCare.cs (docs/12790). Each makes its own people and animals in the played family on the home lot ("make"), runs the fix's own look and the game's own
    // talk or scoring ("force") and takes everything away ("clean"). All in a task of their own: ask again until the answer is there. What is kept over a wait lies in static fields.
    public static partial class Fixes
    {
        delegate string LptStep(string what, Sim me);

        static readonly List<SimDescription> sLptMade = new List<SimDescription>();
        static readonly List<GameObject> sLptThings = new List<GameObject>();
        static bool sLptBusy;
        static LptStep sLptStep;
        static string sLptSaid = "", sLptSaidTo = "", sLptText = "";
        static readonly FieldInfo sLptSleeping = typeof(Sim).GetField("mIsSleeping", kInstAll), sLptUnits = typeof(PetBowl).GetField("mFoodUnits", kInstAll);

        static object LptCheck(string sw, string what, int slot, LptStep step)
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
            if (sLptBusy) return head + "running";
            if (sLptSaidTo == key) return head + sLptSaid;  // asked again: the same answer
            if (what != "make" && what != "old" && what != "force" && what != "clean") return head + "make, force, result or clean";
            sLptBusy = true;
            sLptStep = step;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { LptRun(head, key, what, slot); }
                finally { sLptBusy = false; }
            }));
            return head + "running";
        }

        static void LptRun(string head, string key, string what, int slot)
        {
            try
            {
                if (what == "make" || what == "clean") { LptLetGo(); Simulator.Sleep(5u); sLptText = LptAway(); }
                if (what != "clean")
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP5)) sLptText = "Pets is not installed; verdict: SETUP";
                    else if (Sim.ActiveActor == null || Sim.ActiveActor.Household == null || Sim.ActiveActor.Household.LotHome == null) sLptText = "no played family with a home; verdict: SETUP";
                    else
                    {
                        if (what == "force") for (int i = 0; i < 10 && slot + i < PatchCounters().Length; i++) PatchCounters()[slot + i] = 0;
                        sLptText = sLptStep(what, Sim.ActiveActor);
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { sLptText = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sLptRaw = false; sLptOnly = null; sPwnHold = false; }
            sLptSaid = sLptText;
            sLptSaidTo = key;
            CbDiag(head + sLptText);  // whole, in pieces: a log line holds 470 characters
        }

        static void LptLetGo()
        {
            foreach (SimDescription d in sLptMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (s == null || s.HasBeenDestroyed) continue;
                    sLptSleeping.SetValue(s, false);
                    s.InteractionQueue.CancelAllInteractions();
                    s.AddExitReason(ExitReason.CanceledByScript);
                    s.SetObjectToReset();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { DiagLine("petcare: letting go of " + d.FirstName + " failed: " + e.GetType().Name + " " + e.Message); }
        }

        static string LptAway()
        {
            string bad = "";
            LptForget();
            foreach (SimDescription d in sLptMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.UnParent(); s.Destroy(); }
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            int n = sLptMade.Count;
            sLptMade.Clear();
            foreach (GameObject o in sLptThings)
                try { if (!o.HasBeenDestroyed) o.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + o.GetType().Name + " " + e.GetType().Name; }
            sLptThings.Clear();
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static Sim LptSimAt(int i) { Sim s = i < sLptMade.Count ? sLptMade[i].CreatedSim : null; return s == null || s.HasBeenDestroyed ? null : s; }

        static bool LptYard(GameObject o, Lot home)
        {
            Vector3 pos = home.EntryPoint(), fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd)) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            return true;
        }

        static string LptMake(Sim me, CASAgeGenderFlags species)
        {
            SimDescription d = species == CASAgeGenderFlags.Human ? Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue)
                : GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            if (d == null) return "no " + species + " could be made; verdict: SETUP";
            d.FirstName = "Care" + sLptMade.Count; d.LastName = "Lptpet";
            sLptMade.Add(d);
            me.Household.Add(d);
            Sim s = d.Instantiate(me.LotHome.EntryPoint());
            if (s == null) return d.FirstName + " did not come into the world; verdict: SETUP";
            s.Autonomy.IncrementAutonomyDisabled();
            s.TraitManager.RemoveAllElements();  // a trait has its own likings
            s.Motives.MaxEverything();
            return LptYard(s, me.LotHome) ? null : "no free ground for " + d.FirstName + "; verdict: SETUP";
        }

        static string LptPut(GameObject o, string name, Lot home)
        {
            if (o == null) return "no " + name + " could be made; verdict: SETUP";
            sLptThings.Add(o);
            if (!LptYard(o, home)) return "no free ground for the " + name + "; verdict: SETUP";
            o.AddToWorld();
            return null;
        }

        static string LptThere(Sim me, int n)
        {
            for (int i = 0; i < n; i++)
            {
                Sim s = LptSimAt(i);
                if (s == null || s.LotCurrent != me.LotHome) return "test Sim " + i + (s == null ? " is gone" : " is not on the home lot " + me.LotHome.Name + " but at " + s.Position) + "; verdict: SETUP";
                s.Motives.MaxEverything();
            }
            return null;
        }

        static string LptN(float f) { return f.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture); }
        static string LptVerdict(bool broken, bool fixedNow) { return "; verdict: " + (broken ? "BROKEN" : fixedNow ? "FIXED" : "WRONG"); }

        // Within one tick of the clock the game may keep what a Sim wants: a need set by hand counts only when the clock has moved on.
        static void LptTick()
        {
            long was = SimClock.CurrentTicks;
            for (int i = 0; i < 300 && SimClock.CurrentTicks == was; i++) Simulator.Sleep(1u);
        }

        // ---- petlonely -------------------------------------------------------------------------------------------------------

        static string LptLonelyStep(string what, Sim me)
        {
            if (what == "make")
            {
                string w = LptMake(me, CASAgeGenderFlags.Human) ?? LptMake(me, CASAgeGenderFlags.Human) ?? LptMake(me, CASAgeGenderFlags.Cat) ?? LptMake(me, CASAgeGenderFlags.Horse);
                if (w != null) return w;
                for (int i = 0; i < 2; i++) for (int k = 2; k < 4; k++) Relationship.Get(LptSimAt(i), LptSimAt(k), true).LTR.SetLiking(50f);
                return "two women, a cat and a horse ready True";
            }
            if (ShortcutOn("petfriend")) return "petfriend is on, the cat and the horse could keep each other company; verdict: SETUP";
            string no = LptThere(me, 4);
            if (no != null) return no;
            if (me.LotHome.IsFireOnLot()) return "a fire burns at home; verdict: SETUP";
            sLptOnly = new List<Sim>();
            for (int i = 0; i < 4; i++) sLptOnly.Add(LptSimAt(i));
            LptForget();
            string found = LptStill("before the start");
            string guards = LptGuards();
            if (found.Length > 0) CbDiag("petlonely: " + found);
            if (guards.IndexOf("SETUP", StringComparison.Ordinal) >= 0) return guards;
            bool cat = LptLonelyOne(2), again = LptSecondTime(2);
            LptForget();
            bool horse = LptLonelyOne(3);
            LptForget();
            bool lost = LptLostOne(2);
            LptSimAt(2).Motives.SetValue(CommodityKind.Social, 50f);
            bool right = guards == kLptGuardsRight && !again;
            return guards + "; Social at -65, two free women: the cat's Social rose by 15 or more " + cat + ", the horse's " + horse + "; lonely again in the same hour, somebody sent " + again
                + "; after three failed walks of the cat's own request somebody came and its Social rose " + lost + LptVerdict(right && !cat && !horse && !lost, right && cat && horse && lost);
        }

        const string kLptGuardsRight = "one woman asleep, one on an order of the player: somebody found False; a need at -70 False; a cat at -50 looked at False; the nearer one refused by the game's own test, the other one is taken True";

        static string LptGuards()
        {
            Sim a = LptSimAt(0), b = LptSimAt(1), cat = LptSimAt(2);
            if (LptPersonRank(a, cat) != 0 || LptPersonRank(b, cat) != 0) return "a woman is not free at the start (" + LptDoing(a, cat) + "; " + LptDoing(b, cat) + "); verdict: SETUP";
            if (LptFound(cat) == null) return "neither woman is free, or the cat is not (" + a.InteractionQueue.Count + ", " + b.InteractionQueue.Count + ", " + cat.InteractionQueue.Count + "); verdict: SETUP";
            bool found, needy, early;
            b.InteractionQueue.Add(Sim.WaitToBeTalkedTo.Singleton.CreateInstance(a, b, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            bool took = b.InteractionQueue.GetHeadInteraction() is Sim.WaitToBeTalkedTo;
            try { sLptSleeping.SetValue(a, true); found = LptFound(cat) != null; }
            finally { sLptSleeping.SetValue(a, false); b.InteractionQueue.CancelAllInteractions(); b.AddExitReason(ExitReason.CanceledByScript); b.SetObjectToReset(); }
            if (!took) return "the busy woman did not take her order; verdict: SETUP";
            string between = LptStill("after the order");  // else a woman is refused as busy, not for her need
            if (between.Length > 0) CbDiag("petlonely: " + between);
            if (LptPersonRank(a, cat) != 0 || LptPersonRank(b, cat) != 0) return "a woman is not free again (" + LptDoing(a, cat) + "; " + LptDoing(b, cat) + "); " + between + "; verdict: SETUP";
            b.Motives.SetValue(CommodityKind.Hunger, -70f);
            a.Motives.SetValue(CommodityKind.Energy, -70f);
            needy = LptFound(cat) != null;
            a.Motives.MaxEverything();
            b.Motives.MaxEverything();
            cat.Motives.SetValue(CommodityKind.Social, -50f);
            early = LptLonely(cat.Household).Count > 0;
            cat.Motives.SetValue(CommodityKind.Social, 50f);
            string next = LptNext(cat);
            if (next.IndexOf("SETUP", StringComparison.Ordinal) >= 0) return next;
            Simulator.Sleep(30u);
            return "one woman asleep, one on an order of the player: somebody found " + found + "; a need at -70 " + needy + "; a cat at -50 looked at " + early + next;
        }

        // Until all who take part (sLptOnly) have nothing to do. The game gives even a Sim without free will things of her own to do (run multi-29d: one thing in the queue of the
        // woman who never had an order of ours). These are taken away, and named in the log (when it does not help, in the answer too), so that the next run says what they were.
        static string LptStill(string when)
        {
            string r = "";
            Sim cat = LptSimAt(2);
            for (int n = 0; n < 900; n++)
            {
                bool still = true;
                for (int i = 0; i < 4; i++)
                {
                    Sim s = LptSimAt(i);
                    if (s == null || cat == null) return r + " test Sim " + i + " or the cat is gone";
                    if (sLptOnly != null && !sLptOnly.Contains(s)) continue;  // takes no part: LptPersonRank is -1 for her for ever (run multi-30a)
                    if (s.InteractionQueue.Count == 0 && (i > 1 || LptPersonRank(s, cat) == 0)) continue;
                    still = false;
                    if (n % 150 != 20) continue;  // what ends by itself may do so first
                    if (r.Length < 600) r += (r.Length == 0 ? when + " taken away:" : ",") + " " + LptDoing(s, cat);
                    s.InteractionQueue.CancelAllInteractions();
                    if (n > 300) s.AddExitReason(ExitReason.CanceledByScript);
                }
                if (still) return r;
                Simulator.Sleep(1u);
            }
            return r + "; still busy after 900 rounds";
        }

        static string LptDoing(Sim s, Sim cat)
        {
            int n;
            string why = s.IsHuman ? LptPersonWhy(s, cat, out n) : LptPetWhy(s, null);
            string r = s.FirstName + " rank " + LptPersonRank(s, cat) + (why == null ? "" : " (" + why + ")") + ", " + (s.Posture == null ? "no posture" : s.Posture.GetType().Name) + ", queue";
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                r += " [" + i.GetType().FullName.Replace("Sims3.Gameplay.", "") + (i.Autonomous ? " own" : " ordered") + " " + i.GetPriority().Level + (s.InteractionQueue.IsRunning(i, true) ? " running" : " waiting")
                    + " at " + (i.Target == null ? "nothing" : i.Target is Sim ? ((Sim)i.Target).FullName : i.Target.GetType().Name) + "]";  // for a talk of somebody else: who began it
            return r + (s.InteractionQueue.Count == 0 ? " empty" : "");
        }

        static Sim LptFound(Sim cat) { InteractionInstance order; return LptPerson(cat, null, out order); }

        // The nearer woman becomes a loner who is no friend of the cat: the game itself refuses her talk by free will. The other one has to be found.
        static string LptNext(Sim cat)
        {
            Sim near = LptFound(cat);
            if (near == null) return "no woman is free after the needs; verdict: SETUP";
            Relationship r = Relationship.Get(near, cat, true);
            try
            {
                near.TraitManager.AddElement(TraitNames.Loner);
                r.LTR.SetLiking(0f);
                if (!near.HasTrait(TraitNames.Loner) || r.AreFriends()) return "the nearer woman is no loner, or still a friend of the cat; verdict: SETUP";
                if (LptTalkOf(cat, near) != null) return "the game lets a loner talk to a strange cat; verdict: SETUP";
                Sim other = LptFound(cat);
                return "; the nearer one refused by the game's own test, the other one is taken " + (other != null && other != near);
            }
            finally { near.TraitManager.RemoveElement(TraitNames.Loner); r.LTR.SetLiking(50f); }
        }

        // The look of every 10 minutes, then the game's own talk until the PET's Social has risen. Without an order there is nothing to wait for but the clock.
        static bool LptLonelyOne(int who)
        {
            LptCalm();
            LptSimAt(who).Motives.SetValue(CommodityKind.Social, -65f);
            LptLook();
            DiagLine("petlonely: the look for " + LptSimAt(who).FirstName + ": somebody sent " + (sLptTalk != null) + "; " + LptDoing(LptSimAt(0), LptSimAt(who)) + "; " + LptDoing(LptSimAt(1), LptSimAt(who)));
            return LptRose(who, -65f);
        }

        // Until the talk before has wound down and all four stand free again.
        static void LptCalm()
        {
            for (int n = 0; n < 400; n++)
            {
                int busy = 0;
                for (int i = 0; i < 4; i++) if (LptSimAt(i) != null) busy += LptSimAt(i).InteractionQueue.Count;
                if (busy == 0) return;
                Simulator.Sleep(5u);
            }
        }

        static bool LptRose(int who, float from)
        {
            int start = System.Environment.TickCount, limit = sLptTalk != null ? 90000 : 15000;
            while (System.Environment.TickCount - start < limit)
            {
                if (LptSimAt(who) == null) return false;
                if (LptNeed(LptSimAt(who), CommodityKind.Social) >= from + 15f) return LptLetFinish();
                Simulator.Sleep(5u);
            }
            return false;
        }

        static bool LptLetFinish()
        {
            for (int i = 0; i < 2000 && sLptTalk != null; i++) { LptSettle(); Simulator.Sleep(5u); }
            return PatchCounters()[kLptLonely + 4] > 0;
        }

        static bool LptSecondTime(int who)
        {
            LptSimAt(who).Motives.SetValue(CommodityKind.Social, -65f);
            int sent = PatchCounters()[kLptLonely + 1];
            LptLook();
            bool r = PatchCounters()[kLptLonely + 1] > sent;
            LptSimAt(who).Motives.SetValue(CommodityKind.Social, 50f);
            return r;
        }

        // SIMULATED: the three failed walks are written into the request, and its time is up, so that the game's round ends without a walk. The round itself is the game's own method.
        static bool LptLostOne(int who)
        {
            Sim pet = LptSimAt(who);
            ActionData talk = ActionData.Get("Talk To Pet");
            if (talk == null) return false;
            LptCalm();
            pet.Motives.SetValue(CommodityKind.Social, -40f);
            Sim.PetInitateSocial ask = new Sim.PetInitateSocial.PetInitateSocialDefinition(talk).CreateInstance(LptSimAt(0), pet, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true) as Sim.PetInitateSocial;
            if (ask == null) return false;
            ask.mTimeToFollowInMinutes = 0f;
            sLptFails.SetValue(ask, sLptMaxFails.GetValue(null));
            InteractionInstance.LoopData data = new InteractionInstance.LoopData();
            data.mLifeTime = 1f;
            PatchCounters()[kLptLonely + 4] = 0;
            ask.LoopDelegate(null, data);
            pet.RemoveExitReason(ExitReason.Finished | ExitReason.RouteFailed);
            return LptRose(who, -40f);
        }

        public static object PetLonelyCheck(string what) { return LptCheck("petlonely", what, kLptLonely, LptLonelyStep); }

        // ---- the scores ------------------------------------------------------------------------------------------------------

        // How many times the game's own number for a choice by free will; -1 when the game itself does not want it. Only for a need that scores at every hour.
        static float LptTimes(Sim s, InteractionObjectPair offer)
        {
            sLptFoods.Clear(); sLptCare.Clear();
            float raw;
            sLptRaw = true;
            try { raw = s.Autonomy.CalculateScoreForObjectInteraction(offer); }
            finally { sLptRaw = false; }
            return raw <= 0f ? -1f : (float)Math.Round(s.Autonomy.CalculateScoreForObjectInteraction(offer) / raw, 2);
        }

        // The same for the scoring function alone, by which the game multiplies what the needs score: energy above -60 scores only from 22 to 6, and a full need scores nothing.
        static float LptFactor(Sim s, InteractionObjectPair offer)
        {
            if (offer.Tuning == null || offer.Tuning.ScoringFunction == null) return 1f;
            sLptFoods.Clear(); sLptCare.Clear();
            float raw;
            sLptRaw = true;
            try { raw = offer.Tuning.ScoringFunction(s, offer); }
            finally { sLptRaw = false; }
            return raw <= 0f ? -1f : (float)Math.Round(offer.Tuning.ScoringFunction(s, offer) / raw, 2);
        }

        static InteractionObjectPair LptOffer(GameObject o, string order)
        {
            foreach (InteractionObjectPair p in o.Interactions)
            {
                Type t = p.InteractionDefinition.GetType();
                if (t.DeclaringType != null && t.DeclaringType.Name == order) return p;
            }
            return null;
        }

        static PetBowl LptBowl() { foreach (GameObject o in sLptThings) if (o is PetBowl && !o.HasBeenDestroyed) return (PetBowl)o; return null; }

        static string LptMakeBowl(Sim me) { return LptPut(GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98A4ADUL, 0x319E4F1Du, 0x48000000u)) as PetBowl, "bowl", me.LotHome); }

        // Bowls of the family itself, full or empty: a full one would answer for ours.
        static bool LptOtherFood(Lot home)
        {
            foreach (PetBowl b in home.GetObjects<PetBowl>()) if (b != LptBowl() && b.HasFood) return true;
            return false;
        }

        static void LptFillTo(int units) { if (units > 0) LptBowl().MaxFoodUnits(Quality.Any); else sLptUnits.SetValue(LptBowl(), 0); }

        // ---- eatbeforesleep --------------------------------------------------------------------------------------------------

        static string LptEatStep(string what, Sim me)
        {
            if (what == "make")
                return LptMake(me, CASAgeGenderFlags.Dog) ?? LptMake(me, CASAgeGenderFlags.Horse) ?? LptMakeBowl(me)
                    ?? LptPut(GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98AA06UL, 0x319E4F1Du, 0x48000000u)) as PetBedLarge, "pet bed", me.LotHome) ?? "a dog, a horse, a bowl and a pet bed ready True";
            string no = LptThere(me, 2);
            if (no != null) return no;
            if (LptBowl() == null || LptOtherFood(me.LotHome)) return "no bowl of ours, or the family has a full one of its own; verdict: SETUP";
            Sim dog = LptSimAt(0), horse = LptSimAt(1);
            InteractionObjectPair sleep = null;
            foreach (GameObject o in sLptThings) if (o is PetBedLarge) sleep = LptOffer(o, "SleepPet");
            if (sleep == null || sleep.Tuning == null) return "the bed offers no sleep; verdict: SETUP";
            LptForget();
            LptNeeds(dog, -50f, -40f);
            LptNeeds(horse, -50f, -40f);
            LptFillTo(8);
            LptTick();
            return LptEatLook(dog, horse, sleep);
        }

        static void LptNeeds(Sim s, float hunger, float energy) { s.Motives.SetValue(CommodityKind.Hunger, hunger); s.Motives.SetValue(CommodityKind.Energy, energy); }

        static string LptEatLook(Sim dog, Sim horse, InteractionObjectPair sleep)
        {
            InteractionObjectPair nap = new InteractionObjectPair(Sim.HorseNap.Singleton, horse);
            if (nap.Tuning == null) return "the nap on the grass has no tuning; verdict: SETUP";
            if (!horse.IsOutside) return "the horse is not outdoors; verdict: SETUP";
            float main = LptFactor(dog, sleep), hors = LptFactor(horse, nap);
            LptHold h;
            float late = -1f;
            if (sLptHolds.TryGetValue(dog.ObjectId.Value, out h)) { h.Since = LptNow() - SimClock.ConvertToTicks(61f, TimeUnit.Minutes); late = LptFactor(dog, sleep); }
            else late = LptFactor(dog, sleep);
            sLptHolds.Clear();
            LptFillTo(0);
            float empty = LptFactor(dog, sleep);
            LptFillTo(8);
            LptNeeds(dog, 0f, -40f);
            float full = LptFactor(dog, sleep);
            LptNeeds(dog, -50f, -70f);
            float tired = LptFactor(dog, sleep);
            bool same = late == 1f && empty == 1f && full == 1f && tired == 1f;
            string r = "hunger -50, energy -40, a full bowl: the dog's sleep x" + LptN(main) + ", the horse's on the grass x" + LptN(hors)
                + "; after an hour without a meal x" + LptN(late) + ", empty bowl x" + LptN(empty) + ", hunger 0 x" + LptN(full) + ", energy -70 x" + LptN(tired);
            if (main < 0f || hors < 0f) return r + "; x-1 = another function forbids it already; verdict: SETUP";
            return r + LptVerdict(same && main == 1f && hors == 1f, same && main == 0f && hors == 0f);
        }

        public static object EatBeforeSleepCheck(string what) { return LptCheck("eatbeforesleep", what, kLptEat, LptEatStep); }

        // ---- petbowlneeded ---------------------------------------------------------------------------------------------------

        static string sLptNoHay;  // why there is no bale; null: there is one

        // The square bale of the base game (hayBaleSquare, class HayBaleSquare). 0x98AD3B of Pets, used first, is "hayStorage", a thing without a script. Without a bale the bowl is tested all the same.
        static string LptMakeHay(Lot home)
        {
            HayBale b = null;
            try
            {
                b = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x9E8UL, 0x319E4F1Du, 0u)) as HayBale;
                string w = LptPut(b, "hay", home);
                if (w == null) return null;
                if (b != null) { sLptThings.Remove(b); b.Destroy(); }
                return w.Replace("; verdict: SETUP", "");
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                if (b != null) { sLptThings.Remove(b); b.Destroy(); }
                return "failed: " + e.GetType().Name + " " + e.Message.Replace("\n", " ");
            }
        }

        static string LptBowlStep(string what, Sim me)
        {
            if (what == "make")
            {
                string w = LptMake(me, CASAgeGenderFlags.Human) ?? LptMake(me, CASAgeGenderFlags.Dog) ?? LptMake(me, CASAgeGenderFlags.Horse) ?? LptMakeBowl(me);
                if (w != null) return w;
                sLptNoHay = LptMakeHay(me.LotHome);
                return "a woman, a dog, a horse and a bowl ready True, hay " + (sLptNoHay ?? "True");
            }
            string no = LptThere(me, 3);
            if (no != null) return no;
            if (LptBowl() == null || LptOtherFood(me.LotHome)) return "no bowl of ours, or the family has a full one of its own; verdict: SETUP";
            Sim woman = LptSimAt(0), dog = LptSimAt(1), horse = LptSimAt(2);
            InteractionObjectPair fill = LptOffer(LptBowl(), "FillBowl");
            if (fill == null || fill.Tuning == null) return "the bowl offers no filling; verdict: SETUP";
            sLptOnly = new List<Sim>(new Sim[] { woman, dog, horse });  // a hungry pet of the family itself must not count
            LptFillTo(0);
            dog.Motives.SetValue(CommodityKind.Hunger, -45f);
            LptTick();
            float main = LptFactor(woman, fill);
            dog.Motives.SetValue(CommodityKind.Hunger, 50f);
            float content = LptFactor(woman, fill);
            dog.Motives.SetValue(CommodityKind.Hunger, -45f);
            woman.Motives.SetValue(CommodityKind.Energy, -70f);
            float tired = LptFactor(woman, fill);
            woman.Motives.MaxEverything();
            LptFillTo(8);
            float full = LptFactor(woman, fill);
            bool same = content == 1f && tired == 1f && full == 1f;
            string r = "an empty bowl and a dog at hunger -45: filling x" + LptN(main) + "; dog at 50 x" + LptN(content) + ", woman with energy -70 x" + LptN(tired) + ", full bowl x" + LptN(full) + LptHayLook(woman, horse);
            if (main < 0f) return r + "; x-1 = another function forbids it already; verdict: SETUP";
            return r + LptVerdict(same && main == 1f, same && main == 3f);
        }

        // Evidence: only when hay could be made, and only with no stall and no pile at home.
        static string LptHayLook(Sim woman, Sim horse)
        {
            InteractionObjectPair scatter = null;
            foreach (GameObject o in sLptThings) if (o is HayBale) scatter = LptOffer(o, "ScatterHay");
            if (scatter == null) return "; no hay to scatter could be made, hay not tested (" + (sLptNoHay ?? "the bale offers no scattering") + ")";
            horse.Motives.SetValue(CommodityKind.Hunger, -45f);
            return "; a hungry horse, piles at home " + LptHasPile(horse.LotCurrent) + ", a free stall " + LptHasStall(horse.LotCurrent, horse) + ": hay x" + LptN(LptFactor(woman, scatter));
        }

        public static object PetBowlNeededCheck(string what) { return LptCheck("petbowlneeded", what, kLptBowl, LptBowlStep); }

        // ---- horsedighungry --------------------------------------------------------------------------------------------------

        static string LptDigStep(string what, Sim me)
        {
            if (what == "make") return LptMake(me, CASAgeGenderFlags.Horse) ?? "a horse ready True";
            string no = LptThere(me, 1);
            if (no != null) return no;
            Sim horse = LptSimAt(0);
            InteractionObjectPair dig = new InteractionObjectPair((InteractionDefinition)Sim.HorseDigAutonomy.Singleton, horse);
            if (dig.Tuning == null) return "digging has no tuning; verdict: SETUP";
            horse.Motives.SetValue(CommodityKind.Hunger, -50f);
            LptTick();
            float main = LptTimes(horse, dig);
            horse.Motives.SetValue(CommodityKind.Hunger, 50f);
            float content = LptFactor(horse, dig);
            string r = "a horse at hunger -50: digging x" + LptN(main) + "; at hunger 50 x" + LptN(content);
            if (main < 0f) return r + "; x-1 = the game itself does not want it; verdict: SETUP";
            return r + LptVerdict(main == 1f && content == 1f, main == 0.25f && content == 1f);
        }

        public static object HorseDigHungryCheck(string what) { return LptCheck("horsedighungry", what, kLptDig, LptDigStep); }
    }
}
