using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // A family that looks after its animals (docs/12790). All ON by default. Orders of the player are never replaced, nobody is moved. No tuning file is changed, nothing new in a save.
    // [verified, decompiled and read in the shipped tuning]
    //
    //   petlonely        Nothing in the game links a lonely pet with the free will of its people, and at Social -90 the social worker takes the animals. The pet's own request
    //                    (Sim.PetInitateSocial) has no Social gain itself, the person has to come and talk. Its walk (PetFollow.LoopDelegate) counts three failures and then only
    //                    stops taking the exit reason away; the request is never handed to the person. Here: every 10 minutes one free person at home talks to the loneliest
    //                    pet at -61 or lower (the game's own TalkToPet: 25 for the pet, 15 for the person), and a request whose walk failed is answered by a walk of the person.
    //   eatbeforesleep   The wish for food of a dog is the same from -36 to -60, so sleep can win, and the sleep ends only when energy is full. Here a grown pet at hunger -35 or
    //                    lower with food ready does not want to sleep yet; after an hour without a meal it may.
    //   petbowlneeded    FillBowl and ScatterHay offer a need that never changes, so a starving animal counts as much as a full one. Here three times as much with a hungry one.
    //   horsedighungry   Digging offers a horse 100 hunger and gives none. A quarter for a hungry grown horse, so it grazes instead. (HorseDig itself, the player's order, is left alone.)
    public static partial class Fixes
    {
        const int kLptLonely = 126100;  // pets somebody could have talked to (off) / people sent (on) / errors / nobody free / talks after which Social had risen / requests lost after failed walks (off) / handed over (on) / people the game's own test refused
        const int kLptEat = 126110;     // sleeps the fix would hold back (off) / held back (on) / errors / given up after an hour
        const int kLptBowl = 126120;    // offers the fix would raise (off) / raised (on) / errors
        const int kLptDig = 126130;     // offers the fix would lower (off) / lowered (on) / errors
        const float kLptLonelyAt = -61f, kLptHungry = -35f, kLptNeed = -60f, kLptDislike = -20f;
        const float kLptEvery = 10f, kLptPetHours = 1f, kLptPetGoodHours = 3f, kLptPersonHours = 2f, kLptWaitMinutes = 60f;

        const string kLptObj = "Sims3.Gameplay.Abstracts.GameObject", kLptSim = "Sims3.Gameplay.Actors.Sim", kLptBed = "Sims3.Gameplay.Objects.Beds.PetBed";
        static readonly string[] kLptSleeps = {
            "Sims3.Gameplay.InteractionsShared.SleepAndNapOnObject+Definition|" + kLptObj, kLptBed + "+SleepPet+Definition|" + kLptBed, kLptBed + "+SleepPet+SmallBedDefinition|" + kLptBed,
            "Sims3.Gameplay.Objects.Pets.PetHouse+Sleep+PetHouseSleepDefinition|Sims3.Gameplay.Objects.Pets.PetHouse", kLptSim + "+HorseNap+Definition|" + kLptSim,
            "Sims3.Gameplay.Objects.Pets.BoxStall+HorseNap+Definition|Sims3.Gameplay.Objects.Pets.BoxStall" };
        const string kLptFill = "Sims3.Gameplay.Objects.Pets.PetBowl+FillBowl+FillDefinition|Sims3.Gameplay.Objects.Pets.PetBowl",
            kLptHay = "Sims3.Gameplay.Objects.Decorations.HayBale+ScatterHay+Definition|Sims3.Gameplay.Objects.Decorations.HayBale", kLptDigRow = kLptSim + "+HorseDigAutonomy+Definition|" + kLptSim;

        sealed class LptRow { public InteractionTuning Tuning; public ScoringFunctionDelegate Before; }
        sealed class LptTalk { public Sim Pet, Person; public InteractionInstance Order; public float Social; public long At; }
        sealed class LptHold { public long Since, Last, FreeUntil; }
        sealed class LptFood { public bool Ready; public long At; }

        static readonly Dictionary<string, LptRow> sLptRows = new Dictionary<string, LptRow>();
        static readonly ScoringFunctionDelegate sLptSleepScore = new ScoringFunctionDelegate(LptSleepScore), sLptFillScore = new ScoringFunctionDelegate(LptFillScore),
            sLptHayScore = new ScoringFunctionDelegate(LptHayScore), sLptDigScore = new ScoringFunctionDelegate(LptDigScore);
        static readonly FieldInfo sLptFails = typeof(Sim.PetFollow).GetField("mRouteFailures", kInstAll), sLptMaxFails = typeof(Sim.PetFollow).GetField("kMaxRouteFailures", kStaticAll);

        // In memory only.
        static readonly Dictionary<ulong, long> sLptPetUntil = new Dictionary<ulong, long>(), sLptPersonUntil = new Dictionary<ulong, long>();
        static readonly Dictionary<ulong, LptHold> sLptHolds = new Dictionary<ulong, LptHold>();
        static readonly Dictionary<ulong, LptFood> sLptFoods = new Dictionary<ulong, LptFood>();
        static readonly Dictionary<ulong, LptFood> sLptCare = new Dictionary<ulong, LptFood>();  // by lot and kind of food: is an animal hungry without food?
        static LptTalk sLptTalk;                     // the one order out at a time
        static InteractionInstance sLptLost;         // the last request seen whose walk failed
        static AlarmHandle sLptAlarm = AlarmHandle.kInvalidHandle;
        static AlarmManager sLptAlarmOwner;          // a loaded world has a new manager, in which the old number may be a stranger's alarm
        static List<Sim> sLptOnly;                   // check only: nobody else is looked at, and a test Sim may have its free will paused
        static bool sLptRaw;                         // check only: what an offer scores without this fix

        static void ApplyPetCare()
        {
            if (sLptFails == null || sLptMaxFails == null) AppliedLog().Add("petlonely: not found: Sim.PetFollow.mRouteFailures or kMaxRouteFailures");
            else Patch(typeof(Sim.PetFollow), "LoopDelegate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(LptWalkHook), "WalkHook", "WalkOrig");
            LptAttachAll();
            World.OnWorldLoadStartedEventHandler -= LptLoadStarted;
            World.OnWorldLoadStartedEventHandler += LptLoadStarted;
            World.OnWorldLoadFinishedEventHandler -= LptLoadFinished;
            World.OnWorldLoadFinishedEventHandler += LptLoadFinished;
        }

        static void LptLoadStarted(object sender, EventArgs e) { LptForget(); LptAttachAll(); }

        static void LptLoadFinished(object sender, EventArgs e)
        {
            LptForget();
            LptAttachAll();
            try
            {
                if (AlarmManager.Global == null) return;
                if (sLptAlarm != AlarmHandle.kInvalidHandle && object.ReferenceEquals(sLptAlarmOwner, AlarmManager.Global)) AlarmManager.Global.RemoveAlarm(sLptAlarm);
                sLptAlarmOwner = AlarmManager.Global;
                sLptAlarm = AlarmManager.Global.AddAlarmRepeating(kLptEvery, TimeUnit.Minutes, delegate { if (sPwnHold) return; LptLook(); PfrLook(); }, kLptEvery, TimeUnit.Minutes, "Ts3Fixes.PetCare", AlarmType.NeverPersisted, null);
            }
            catch (Exception ex) { LptError("petlonely", kLptLonely, ex); }
        }

        static void LptForget()
        {
            sLptPetUntil.Clear(); sLptPersonUntil.Clear(); sLptHolds.Clear(); sLptFoods.Clear(); sLptCare.Clear();
            sLptTalk = null; sLptLost = null;
            PfrForget();
        }

        static void LptError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static float LptNeed(Sim s, CommodityKind k) { return s.Motives != null && s.Motives.HasMotive(k) ? s.Motives.GetValue(k) : 100f; }
        static long LptNow() { return SimClock.CurrentTicks; }
        static long LptIn(float hours) { return SimClock.CurrentTicks + SimClock.ConvertToTicks(hours, TimeUnit.Hours); }
        static float LptMinutes(long from) { return SimClock.ConvertFromTicks(SimClock.CurrentTicks - from, TimeUnit.Minutes); }

        // ---- petlonely -------------------------------------------------------------------------------------------------------

        static bool LptResting(Dictionary<ulong, long> until, Sim s)
        {
            long t;
            return until.TryGetValue(s.SimDescription.SimDescriptionId, out t) && LptNow() < t;
        }

        // Every 10 minutes of the game, and by the check. Never sleeps.
        static void LptLook()
        {
            try
            {
                if (!GameStates.IsLiveState) return;
                LptSettle();
                Household family = Household.ActiveHousehold;
                if (family == null || family.LotHome == null) return;
                bool on = ShortcutOn("petlonely"), urgent = on && PwnUrgent(family);  // petwarned (PetFriend.cs)
                if (sLptTalk != null && (!urgent || sPwnSecond != null)) { if (on) LptReport(family, "somebody is with another pet already"); return; }
                if (family.LotHome.IsFireOnLot()) { if (on) LptReport(family, "a fire burns at home"); return; }
                int sent = 0;
                foreach (Sim pet in LptLonely(family))
                {
                    InteractionInstance order;
                    if (!on)
                    {
                        if (LptPerson(pet, null, out order) == null) { PatchCounters()[kLptLonely + 3]++; continue; }
                        PatchCounters()[kLptLonely]++;
                        sLptPetUntil[pet.SimDescription.SimDescriptionId] = LptIn(kLptPetHours);
                        return;
                    }
                    if (!LptSend(pet, null)) { PatchCounters()[kLptLonely + 3]++; continue; }
                    PatchCounters()[kLptLonely + 1]++;
                    sent++;
                    if (!urgent || sPwnSecond != null) return;
                }
                if (!on) return;
                if (urgent) PwnWake(family);
                if (sent == 0) LptReport(family, null);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LptError("petlonely", kLptLonely, e); }
        }

        // The loneliest first.
        static List<Sim> LptLonely(Household family)
        {
            List<Sim> r = new List<Sim>();
            foreach (Sim pet in family.Pets)
            {
                if (pet == null || pet.HasBeenDestroyed || pet.SimDescription == null || sLptOnly != null && !sLptOnly.Contains(pet)) continue;
                float social = LptNeed(pet, CommodityKind.Social);
                if (social > kLptLonelyAt || pet.LotCurrent != family.LotHome || LptResting(sLptPetUntil, pet) || PwnTalked(pet) || !LptPetFree(pet, null)) continue;
                int at = 0;
                while (at < r.Count && LptNeed(r[at], CommodityKind.Social) <= social) at++;
                r.Insert(at, pet);
            }
            return r;
        }

        static bool LptOrdered(InteractionInstance i) { return !i.Autonomous || i.GetPriority().Level >= InteractionPriorityLevel.UserDirected; }

        // Not asleep, eating, talking, ridden, tied up or on an order of the player. A request of its own that can still come to something is left alone. asked: this request has failed.
        static bool LptPetFree(Sim pet, InteractionInstance asked) { return LptPetWhy(pet, asked) == null; }

        // The reason why not, for the log. null: free.
        static string LptPetWhy(Sim pet, InteractionInstance asked)
        {
            if (!pet.InWorld || pet.InteractionQueue == null || pet.Posture == null) return "not there";
            if (pet.IsSleeping) return "asleep";
            if (pet.IsInBeingRiddenPosture || !pet.Posture.AllowsNormalSocials()) return "cannot be talked to in " + pet.Posture.GetType().Name;
            foreach (InteractionInstance i in pet.InteractionQueue.InteractionList)
            {
                if (object.ReferenceEquals(i, asked)) continue;
                if (i is SocialInteraction) return "in a talk";
                if (i is ISleeping) return "going to sleep";
                if (i.Target is IPetFoodSource) return "eating";
                if (LptOrdered(i)) return "on an order";
                if (LptIsRequest(i) && i.Target is Sim && LptPersonRank((Sim)i.Target, pet) >= 0) return "asking " + ((Sim)i.Target).FirstName + " itself";
            }
            return null;
        }

        static bool LptIsRequest(InteractionInstance i) { return i != null && i.GetType() == typeof(Sim.PetInitateSocial); }

        // -1: not now. 0: nothing to do. 1: one thing of his own free will, which he finishes first.
        static int LptPersonRank(Sim p, Sim pet) { int n; return LptPersonWhy(p, pet, out n) == null ? n : -1; }

        // The reason why not now, for the log. null: he can be sent, and n things are in his queue.
        static string LptPersonWhy(Sim p, Sim pet, out int n)
        {
            n = 0;
            if (p == null || p.HasBeenDestroyed || p.SimDescription == null) return "gone";
            if (!p.IsHuman || !p.SimDescription.ChildOrAbove) return "too young";
            if (p.IsAtWork) return "at work";
            if (!p.InWorld || p.LotCurrent != pet.LotCurrent) return "away";
            if (p.IsSleeping) return "asleep";
            if (p.InteractionQueue == null || p.Posture == null || p.IsInRidingPosture || !p.Posture.AllowsNormalSocials()) return "cannot talk in " + (p.Posture == null ? "no posture" : p.Posture.GetType().Name);
            if (p.SimRoutingComponent == null || p.SimRoutingComponent.IsInCarSequence()) return "in a car";
            if (FirefighterSituation.IsSimOnFire(p) || p.BuffManager.HasElement(BuffNames.BabyIsComing)) return "burning or in labour";
            if (sLptOnly != null) { if (!sLptOnly.Contains(p)) return "not in this check"; }
            else if (!AutonomyRestrictions.IsAnyAutonomyEnabled(p) || AutonomyRestrictions.sDisableAutonomyForSelectedSim && p == Sim.ActiveActor) return "free will is off";
            string need = PwnNeedTooLow(p);
            if (need != null) return need;
            foreach (InteractionInstance i in p.InteractionQueue.InteractionList)
            {
                // An order of the player, a talk, sleep, or something with an animal: a pet that is asking him already, feeding
                if (LptOrdered(i)) return "on an order";
                if (++n > 1) return "two things to do";
                if (i is SocialInteraction || i is ISleeping || i.Target is IPetFoodSource || i.Target is Sim && ((Sim)i.Target).IsPet) return "busy with " + i.GetType().Name;
            }
            return null;
        }

        // The nearest: who has nothing to do before who has, the same room before another, grown ones before children. Somebody whom the game's own test of the talk refuses (a loner who is
        // no friend of the pet, a Plumbot without the chip for it) is nobody to send: the next nearest is taken. order: the tested talk of the one found.
        static Sim LptPerson(Sim pet, InteractionInstance asked, out InteractionInstance order)
        {
            order = null;
            if (!LptPetFree(pet, asked)) return null;
            Sim best = null;
            float least = float.MaxValue;
            foreach (Sim p in pet.Household.Sims)
            {
                int rank = LptPersonRank(p, pet);
                if (rank < 0 || LptResting(sLptPersonUntil, p)) continue;
                Relationship r = Relationship.Get(p, pet, false);
                if (r != null && r.CurrentLTRLiking < kLptDislike) continue;
                float far = p.GetDistanceToObject(pet) + rank * 30f + (p.RoomId == pet.RoomId ? 0f : 10f) + (p.SimDescription.TeenOrAbove ? 0f : 8f);
                if (far >= least) continue;
                InteractionInstance talk = LptTalkOf(pet, p);
                if (talk == null) { PatchCounters()[kLptLonely + 7]++; continue; }
                order = talk;
                least = far;
                best = p;
            }
            return best;
        }

        // The game's own order with the priority of free will: its own tests decide, and every other order goes first. null: refused.
        static InteractionInstance LptTalkOf(Sim pet, Sim person)
        {
            InteractionInstance order = Sim.TalkToPet.Singleton.CreateInstance(pet, person, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            return order != null && order.Test() ? order : null;
        }

        // The pet's hour begins only when somebody was really sent. Whoever does not take the order rests, and the next one is asked.
        static bool LptSend(Sim pet, InteractionInstance asked)
        {
            InteractionInstance order;
            Sim person = LptPerson(pet, asked, out order);
            while (person != null && !person.InteractionQueue.Add(order))
            {
                PatchCounters()[kLptLonely + 7]++;
                sLptPersonUntil[person.SimDescription.SimDescriptionId] = LptIn(kLptPetHours);
                person = LptPerson(pet, asked, out order);
            }
            if (person == null) return false;
            sLptPetUntil[pet.SimDescription.SimDescriptionId] = LptIn(sPwnNow ? kPwnPetHours : kLptPetHours);
            // A request to somebody who cannot answer, or whose walk failed, would hold the pet back for up to an hour.
            InteractionInstance own = pet.InteractionQueue.GetCurrentInteraction();
            if (LptIsRequest(own) && !LptOrdered(own)) pet.InteractionQueue.CancelInteraction(own, false);
            sLptPersonUntil[person.SimDescription.SimDescriptionId] = LptIn(sPwnNow ? kPwnPersonHours : kLptPersonHours);
            LptTalk t = new LptTalk();
            t.Pet = pet; t.Person = person; t.Order = order; t.Social = LptNeed(pet, CommodityKind.Social); t.At = LptNow();
            if (sLptTalk == null) sLptTalk = t;
            else { sPwnSecond = t; PatchCounters()[kPwnWarned + 4]++; }
            if (sPwnNow) PatchCounters()[kPwnWarned + 1]++;
            return true;
        }

        // Have the orders come to an end, and did they help?
        static void LptSettle()
        {
            sLptTalk = LptSettled(sLptTalk);
            sPwnSecond = LptSettled(sPwnSecond);
        }

        // The talk itself while it goes on, else null.
        static LptTalk LptSettled(LptTalk t)
        {
            if (t == null) return null;
            bool gone = t.Pet == null || t.Pet.HasBeenDestroyed || t.Pet.SimDescription == null || t.Person == null || t.Person.HasBeenDestroyed || t.Person.InteractionQueue == null, late = false;
            if (!gone && t.Person.InteractionQueue.HasInteraction(t.Order))
            {
                if (LptMinutes(t.At) < (sPwnNow ? kPwnWaitMinutes : LpaWait()) || t.Person.InteractionQueue.IsRunning(t.Order, true)) return t;
                t.Person.InteractionQueue.CancelInteraction(t.Order, false);  // he is still busy with his own things: somebody else next time
                late = true;
            }
            if (gone) return null;
            float social = LptNeed(t.Pet, CommodityKind.Social);
            if (social < t.Social + 10f)
            {
                DiagLine("petlonely: " + t.Person.FirstName + " was sent to " + t.Pet.FirstName + " and its Social did not rise (" + (int)t.Social + " to " + (int)social + " in " + (int)LptMinutes(t.At) + " minutes, "
                    + (late ? "he never began" : "the talk ended or was given up") + ")");
                LpaSooner(t, late);  // PetCareAgain.cs
                return null;
            }
            PatchCounters()[kLptLonely + 4]++;
            sLptPetUntil[t.Pet.SimDescription.SimDescriptionId] = LptIn(sPwnNow ? kPwnPetGoodHours : kLptPetGoodHours);
            return null;
        }

        // After each round of a pet's own request: three walks in a row have failed. The game keeps it walking for up to an hour and tells nobody. Now the person comes to the pet.
        static void LptAfterWalk(Sim.PetFollow me)
        {
            try
            {
                if (!LptIsRequest(me) || LptOrdered(me) || object.ReferenceEquals(me, sLptLost) || (int)sLptFails.GetValue(me) < (int)sLptMaxFails.GetValue(null)) return;
                sLptLost = me;
                Sim pet = me.Actor;
                if (pet == null || pet.Household == null || pet.Household != Household.ActiveHousehold || pet.LotCurrent == null || pet.LotCurrent != pet.LotHome) return;
                if (!ShortcutOn("petlonely")) { PatchCounters()[kLptLonely + 5]++; return; }
                if (!pet.HasExitReason(ExitReason.RouteFailed)) pet.AddExitReason(ExitReason.RouteFailed);
                LptSettle();
                if (sLptTalk != null || LptNeed(pet, CommodityKind.Social) >= 0f || LptResting(sLptPetUntil, pet) || pet.LotCurrent.IsFireOnLot()) return;
                if (LptSend(pet, me)) PatchCounters()[kLptLonely + 6]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LptError("petlonely", kLptLonely, e); }
        }

        public class LptWalkHook
        {
            public void WalkHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                WalkOrig(smc, loopData);  // walks and sleeps
                LptAfterWalk((Sim.PetFollow)(object)this);
            }
            public void WalkOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }  // receives Sim.PetFollow.LoopDelegate
        }

        // ---- the scoring functions of the other three ------------------------------------------------------------------------

        static void LptAttachAll()
        {
            try
            {
                foreach (string s in kLptSleeps) LptAttach(s, sLptSleepScore);
                LptAttach(kLptFill, sLptFillScore);
                LptAttach(kLptHay, sLptHayScore);
                LptAttach(kLptDigRow, sLptDigScore);
            }
            catch (Exception e) { LptError("petcare", kLptEat, e); }
        }

        static InteractionTuning LptTuning(string row)
        {
            int i = row.IndexOf('|');
            return AutonomyTuning.GetTuning(row.Substring(0, i), row.Substring(i + 1));
        }

        // What is there already is kept and asked first. Once per tuning: when another fix has put its own function over ours, ours is still asked by it and is not set again.
        static void LptAttach(string row, ScoringFunctionDelegate ours)
        {
            InteractionTuning t = LptTuning(row);
            if (t == null || object.ReferenceEquals(t.ScoringFunction, ours)) return;
            if (t.ScoringFunction != null && t.ScoringFunctionOnlyAppliesToSpecificCommodity != CommodityKind.None) return;  // it weighs one need only, ours weighs the order
            LptRow r;
            if (sLptRows.TryGetValue(row, out r) && object.ReferenceEquals(r.Tuning, t) && !object.Equals(r.Before, t.ScoringFunction)) return;
            r = new LptRow();
            r.Tuning = t;
            r.Before = t.ScoringFunction;
            sLptRows[row] = r;
            t.ScoringFunction = ours;
        }

        static float LptBefore(string row, Sim actor, InteractionObjectPair iop)
        {
            LptRow r;
            return sLptRows.TryGetValue(row, out r) && r.Before != null ? r.Before(actor, iop) : 1f;
        }

        // The six sleeps share one function: the row is known by the tuning of the offer.
        static string LptSleepRow(InteractionObjectPair iop)
        {
            LptRow r;
            InteractionTuning t = iop.Tuning;
            foreach (string s in kLptSleeps) if (sLptRows.TryGetValue(s, out r) && object.ReferenceEquals(r.Tuning, t)) return s;
            return kLptSleeps[0];
        }

        static bool LptGrownAtHome(Sim pet)
        {
            return pet != null && pet.IsPet && pet.SimDescription != null && !pet.SimDescription.Child && pet.Motives != null && pet.LotHome != null && pet.LotCurrent == pet.LotHome;
        }

        // ---- eatbeforesleep --------------------------------------------------------------------------------------------------

        public static float LptSleepScore(Sim actor, InteractionObjectPair iop)
        {
            float before = LptBefore(LptSleepRow(iop), actor, iop);
            try
            {
                if (sLptRaw || before == 0f || !LptGrownAtHome(actor) || LptNeed(actor, CommodityKind.Hunger) > kLptHungry || LptNeed(actor, CommodityKind.Energy) <= kLptNeed) return before;
                if (LptIsNap(iop.InteractionDefinition) || !LptFoodReady(actor)) return before;
                if (!ShortcutOn("eatbeforesleep")) { PatchCounters()[kLptEat]++; return before; }
                if (!LptHoldOn(actor)) return before;
                PatchCounters()[kLptEat + 1]++;
                return 0f;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LptError("eatbeforesleep", kLptEat, e); return before; }
        }

        // Pet beds offer the nap and the sleep with the same tuning.
        static bool LptIsNap(InteractionDefinition d)
        {
            FieldInfo f = d == null ? null : d.GetType().GetField("mIsNap", kInstAll);
            return f != null && f.FieldType == typeof(bool) && (bool)f.GetValue(d);
        }

        static bool LptFoodReady(Sim pet)
        {
            ulong id = pet.ObjectId.Value;
            LptFood f;
            if (sLptFoods.TryGetValue(id, out f) && LptNow() >= f.At && LptMinutes(f.At) < 2f) return f.Ready;
            if (sLptFoods.Count > 300) sLptFoods.Clear();
            f = new LptFood();
            f.At = LptNow();
            f.Ready = pet.IsHorse ? pet.Posture is IInBoxStallPosture || pet.IsOutside || LptHasPile(pet.LotCurrent) : LptHasFullBowl(pet.LotCurrent, true);
            sLptFoods[id] = f;
            return f.Ready;
        }

        static bool LptHasPile(Lot lot) { return lot.GetObjects<HayPile>().Length > 0; }

        static bool LptHasFullBowl(Lot lot, bool free)
        {
            foreach (PetBowl b in lot.GetObjects<PetBowl>()) if (b.HasFood && (!free || !b.InUse)) return true;
            return false;
        }

        // No animal is kept awake: after an hour without a meal it may sleep, and is left in peace for three hours.
        static bool LptHoldOn(Sim pet)
        {
            ulong id = pet.ObjectId.Value;
            long now = LptNow();
            LptHold h;
            if (!sLptHolds.TryGetValue(id, out h))
            {
                if (sLptHolds.Count > 300) sLptHolds.Clear();
                sLptHolds[id] = h = new LptHold();
                h.Since = h.Last = now;
            }
            if (now < h.FreeUntil) return false;
            if (now < h.Last || LptMinutes(h.Last) > kLptWaitMinutes) h.Since = now;  // another evening
            h.Last = now;
            if (LptMinutes(h.Since) < kLptWaitMinutes) return true;
            h.FreeUntil = LptIn(3f);
            PatchCounters()[kLptEat + 3]++;
            return false;
        }

        // ---- petbowlneeded ---------------------------------------------------------------------------------------------------

        public static float LptFillScore(Sim actor, InteractionObjectPair iop) { return LptCareScore(actor, iop, LptBefore(kLptFill, actor, iop), false); }
        public static float LptHayScore(Sim actor, InteractionObjectPair iop) { return LptCareScore(actor, iop, LptBefore(kLptHay, actor, iop), true); }

        static float LptCareScore(Sim actor, InteractionObjectPair iop, float before, bool hay)
        {
            try
            {
                if (sLptRaw || before == 0f || actor == null || !actor.IsHuman || actor.Household == null || iop.Target == null) return before;
                Lot home = actor.LotHome;
                if (home == null || iop.Target.LotCurrent != home || !LptNobodyFeeds(actor.Household, home, hay)) return before;
                if (LptNeed(actor, CommodityKind.Hunger) < kLptNeed || LptNeed(actor, CommodityKind.Energy) < kLptNeed || LptNeed(actor, CommodityKind.Bladder) < kLptNeed
                    || LptNeed(actor, CommodityKind.Hygiene) < kLptNeed || LptNeed(actor, CommodityKind.Fun) < kLptNeed || LptNeed(actor, CommodityKind.Social) < kLptNeed) return before;
                if (home.IsFireOnLot()) return before;
                if (!ShortcutOn("petbowlneeded")) { PatchCounters()[kLptBowl]++; return before; }
                PatchCounters()[kLptBowl + 1]++;
                return before * 3f;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LptError("petbowlneeded", kLptBowl, e); return before; }
        }

        // An animal of the home is hungry and no food of its kind is ready. Kept for two minutes per home.
        static bool LptNobodyFeeds(Household family, Lot home, bool hay)
        {
            ulong key = home.LotId * 2uL + (hay ? 1uL : 0uL);
            LptFood f;
            if (sLptCare.TryGetValue(key, out f) && LptNow() >= f.At && LptMinutes(f.At) < 2f) return f.Ready;
            if (sLptCare.Count > 300) sLptCare.Clear();
            f = new LptFood();
            f.At = LptNow();
            foreach (Sim pet in family.Pets)
            {
                if (pet == null || pet.SimDescription == null || sLptOnly != null && !sLptOnly.Contains(pet) || pet.IsHorse != hay || hay && pet.SimDescription.Child || pet.LotCurrent != home || LptNeed(pet, CommodityKind.Hunger) > kLptHungry) continue;
                if (!hay ? LptHasFullBowl(home, false) : LptHasPile(home) || LptHasStall(home, pet)) break;
                f.Ready = true;
                break;
            }
            sLptCare[key] = f;
            return f.Ready;
        }

        static bool LptHasStall(Lot home, Sim horse)
        {
            if (horse.Posture is IInBoxStallPosture) return true;
            foreach (BoxStall b in home.GetObjects<BoxStall>()) if (!b.InUse) return true;
            return false;
        }

        // ---- horsedighungry --------------------------------------------------------------------------------------------------

        public static float LptDigScore(Sim actor, InteractionObjectPair iop)
        {
            float before = LptBefore(kLptDigRow, actor, iop);
            try
            {
                if (sLptRaw || before == 0f || !LptGrownAtHome(actor) || !actor.IsHorse || LptNeed(actor, CommodityKind.Hunger) > kLptHungry) return before;
                if (!ShortcutOn("horsedighungry")) { PatchCounters()[kLptDig]++; return before; }
                PatchCounters()[kLptDig + 1]++;
                return before * 0.25f;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LptError("horsedighungry", kLptDig, e); return before; }
        }
    }
}
