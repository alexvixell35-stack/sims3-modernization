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
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Company for lonely animals, second part (docs/12797, on top of petlonely in PetCare.cs). Both ON by default, played family only. In memory only, no hook of its own.
    // [verified, decompiled and read in the shipped tuning]
    //
    //   petfriend   One finished social between two animals gives each of them 25, but a dog's own wish for it is only 13 % used at Social -61 and full at -89, while the social worker's
    //               limit is -90. Here a lonely animal at -45 or lower gets another free animal of the family as company, by the game's own Sim.SocializeWith and the priority of free will.
    //   petwarned   The game warns at -90 and comes back four hours later; until then nobody of the family does anything by himself. Here petlonely works in an urgent way from -75 on.
    //               The warning itself needs no look of its own: a pet it is about is far below -75 already.
    public static partial class Fixes
    {
        const int kPfrFriend = 126210;  // pets that could have had company (off) / sent to a friend (on) / errors / no friend free / visits after which Social had risen
        const int kPwnWarned = 126215;  // looks with a pet in need (off) / people sent in the urgent way (on) / errors / pets woken / a second person at the same time
        const float kPfrLonelyAt = -45f, kPwnNeedAt = -75f, kPwnPersonNeed = -80f, kPwnWakeAt = -80f, kPwnWakeHours = 6f;
        const float kPwnPetHours = 0.5f, kPwnPetGoodHours = 1f, kPwnPersonHours = 0.34f, kPwnWaitMinutes = 30f, kPwnUpMinutes = 2f;

        static readonly Dictionary<ulong, long> sPfrUntil = new Dictionary<ulong, long>(), sPwnWokenUntil = new Dictionary<ulong, long>(), sLptSaidUntil = new Dictionary<ulong, long>();
        static readonly Dictionary<ulong, ulong> sPfrFailed = new Dictionary<ulong, ulong>();  // the friend with whom it came to nothing last time
        static LptTalk sPfrTalk;     // the one visit of a pet to a pet at a time; Person is the friend
        static LptTalk sPwnSecond;   // the second person out in the urgent way
        static bool sPwnNow;         // a pet of the family is in need
        static Sim sPwnUp;           // just woken, on its feet in a moment
        static int sPwnTries;
        static string sLptLastSaid = "";  // the last line of the log, for the check
        static bool sPwnHold;        // check only: the look of every 10 minutes waits, the check looks itself

        static void PfrForget()
        {
            sPfrUntil.Clear(); sPwnWokenUntil.Clear(); sLptSaidUntil.Clear(); sPfrFailed.Clear();
            sPfrTalk = null; sPwnSecond = null; sPwnNow = false; sPwnUp = null; sPwnTries = 0;
        }

        static ulong PfrId(Sim s) { return s.SimDescription.SimDescriptionId; }
        static bool PfrIsThere(Sim s) { return s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.InteractionQueue != null; }
        static bool PwnTalked(Sim pet) { return sLptTalk != null && sLptTalk.Pet == pet || sPwnSecond != null && sPwnSecond.Pet == pet; }

        // ---- petfriend -------------------------------------------------------------------------------------------------------

        // Every 10 minutes of the game, after the look for people, and by the check. Never sleeps.
        static void PfrLook()
        {
            try
            {
                if (!GameStates.IsLiveState) return;
                PfrSettle();
                Household family = Household.ActiveHousehold;
                if (sPfrTalk != null || family == null || family.LotHome == null || family.LotHome.IsFireOnLot()) return;
                foreach (Sim pet in PfrLonely(family))
                {
                    InteractionInstance order;
                    Sim friend = PfrPartner(pet, false, out order);
                    if (friend == null) { PatchCounters()[kPfrFriend + 3]++; continue; }
                    if (!ShortcutOn("petfriend"))
                    {
                        PatchCounters()[kPfrFriend]++;
                        sPfrUntil[PfrId(pet)] = LptIn(kLptPetHours);
                        return;
                    }
                    if (PfrSend(pet, friend, order)) return;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LptError("petfriend", kPfrFriend, e); }
        }

        static bool PfrSend(Sim pet, Sim friend, InteractionInstance order)
        {
            sPfrUntil[PfrId(pet)] = LptIn(kLptPetHours);
            if (!pet.InteractionQueue.Add(order)) { PfrComesToNothing(pet, friend); return false; }
            InteractionInstance own = pet.InteractionQueue.GetCurrentInteraction();
            if (LptIsRequest(own) && !LptOrdered(own)) pet.InteractionQueue.CancelInteraction(own, false);  // nobody can answer it, see LptPetWhy
            LptTalk t = new LptTalk();
            t.Pet = pet; t.Person = friend; t.Order = order; t.Social = LptNeed(pet, CommodityKind.Social); t.At = LptNow();
            sPfrTalk = t;
            PatchCounters()[kPfrFriend + 1]++;
            return true;
        }

        static void PfrComesToNothing(Sim pet, Sim friend)
        {
            if (sPfrFailed.Count > 300) sPfrFailed.Clear();
            sPfrFailed[PfrId(pet)] = PfrId(friend);
        }

        // The loneliest first.
        static List<Sim> PfrLonely(Household family)
        {
            List<Sim> r = new List<Sim>();
            foreach (Sim pet in family.Pets)
            {
                if (!PfrIsThere(pet) || pet.LotCurrent != family.LotHome || PwnTalked(pet) || LptResting(sPfrUntil, pet) || !PfrMayAct(pet) || pet.InteractionQueue.Count > 1) continue;
                float social = LptNeed(pet, CommodityKind.Social);
                if (social > kPfrLonelyAt || !LptPetFree(pet, null)) continue;
                int at = 0;
                while (at < r.Count && LptNeed(r[at], CommodityKind.Social) <= social) at++;
                r.Insert(at, pet);
            }
            return r;
        }

        // Free will is on, and it is not the one the player steers alone.
        static bool PfrMayAct(Sim s)
        {
            return sLptOnly != null ? sLptOnly.Contains(s) : AutonomyRestrictions.IsAnyAutonomyEnabled(s) && !(AutonomyRestrictions.sDisableAutonomyForSelectedSim && s == Sim.ActiveActor);
        }

        // The nearest friend: the same room before another, a liking from 0 up before a worse one (a hiss fills Social too, but costs liking), a lonely one before a contented one, and not
        // the one with whom it came to nothing last time when there is another. The game's own test of the order decides at the end. idle: only one with nothing at all to do.
        static Sim PfrPartner(Sim pet, bool idle, out InteractionInstance order)
        {
            order = null;
            Sim best = null;
            float least = float.MaxValue;
            ulong failed;
            if (!sPfrFailed.TryGetValue(PfrId(pet), out failed)) failed = 0uL;
            foreach (Sim f in pet.Household.Pets)
            {
                if (f == pet || !PfrIsThere(f) || f.LotCurrent != pet.LotCurrent || PwnTalked(f) || !PfrMayAct(f) || !LptPetFree(f, null) || idle && f.InteractionQueue.Count > 0) continue;
                if (LptNeed(f, CommodityKind.Energy) < kLptNeed || LptNeed(f, CommodityKind.Hunger) < kLptNeed || PfrStallBetween(pet, f)) continue;
                Relationship r = Relationship.Get(pet, f, false);
                float liking = r == null ? 0f : r.CurrentLTRLiking;
                if (liking < kLptDislike) continue;
                float far = pet.GetDistanceToObject(f) + (pet.RoomId == f.RoomId ? 0f : 10f) + (liking < 0f ? 30f : 0f) + (LptNeed(f, CommodityKind.Social) < 0f ? 0f : 8f) + (PfrId(f) == failed ? 1000f : 0f);
                if (far >= least) continue;
                InteractionInstance visit = Sim.SocializeWith.Singleton.CreateInstance(f, pet, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                if (visit == null || !visit.Test()) continue;
                order = visit;
                least = far;
                best = f;
            }
            return best;
        }

        // A horse in its closed stall reaches only who is in there with it.
        static bool PfrStallBetween(Sim a, Sim b)
        {
            return (a.Posture is IInBoxStallPosture || b.Posture is IInBoxStallPosture) && !object.ReferenceEquals(a.Posture.Container, b.Posture.Container);
        }

        // Sim.SocializeWith only chooses the social and ends at once, so the social after it is waited for, and only a real rise counts.
        static void PfrSettle()
        {
            LptTalk t = sPfrTalk;
            if (t == null) return;
            if (!PfrIsThere(t.Pet) || !PfrIsThere(t.Person)) { sPfrTalk = null; return; }
            float social = LptNeed(t.Pet, CommodityKind.Social), minutes = LptMinutes(t.At);
            if (social >= t.Social + 10f)
            {
                sPfrTalk = null;
                PatchCounters()[kPfrFriend + 4]++;
                sPfrUntil[PfrId(t.Pet)] = LptIn(kLptPetGoodHours);
                sPfrFailed.Remove(PfrId(t.Pet));
                return;
            }
            bool waits = t.Pet.InteractionQueue.HasInteraction(t.Order), talks = false;
            foreach (InteractionInstance i in t.Pet.InteractionQueue.InteractionList) if (i is SocialInteraction) talks = true;
            if (minutes < 5f || minutes < kLptWaitMinutes && (waits || talks)) return;
            if (waits && !t.Pet.InteractionQueue.IsRunning(t.Order, true)) t.Pet.InteractionQueue.CancelInteraction(t.Order, false);
            sPfrTalk = null;
            PfrComesToNothing(t.Pet, t.Person);
            DiagLine("petfriend: " + t.Pet.FirstName + " was sent to " + t.Person.FirstName + " and its Social did not rise (" + (int)t.Social + " to " + (int)social + " in " + (int)minutes + " minutes, "
                + (waits ? "it never began" : talks ? "still at it" : "no social came of it") + ")");
        }

        // ---- petwarned -------------------------------------------------------------------------------------------------------

        // A pet of the family at home has Social or Hunger at -75 or lower. At the start the rests from before are forgotten.
        static bool PwnUrgent(Household family)
        {
            bool need = false;
            foreach (Sim pet in family.Pets)
            {
                if (!PfrIsThere(pet) || pet.LotCurrent != family.LotHome || sLptOnly != null && !sLptOnly.Contains(pet)) continue;
                if (LptNeed(pet, CommodityKind.Social) <= kPwnNeedAt || LptNeed(pet, CommodityKind.Hunger) <= kPwnNeedAt) { need = true; break; }
            }
            if (need && !ShortcutOn("petwarned")) { PatchCounters()[kPwnWarned]++; need = false; }
            if (need && !sPwnNow) { sLptPetUntil.Clear(); sLptPersonUntil.Clear(); }
            return sPwnNow = need;
        }

        // The person's own needs: all six at -60, in the urgent way only the three that end in an accident, at -80. null: fine.
        static string PwnNeedTooLow(Sim p)
        {
            float limit = sPwnNow ? kPwnPersonNeed : kLptNeed;
            if (LptNeed(p, CommodityKind.Hunger) < limit) return "too hungry";
            if (LptNeed(p, CommodityKind.Energy) < limit) return "too tired";
            if (LptNeed(p, CommodityKind.Bladder) < limit) return "has to go to the toilet";
            if (sPwnNow) return null;
            if (LptNeed(p, CommodityKind.Hygiene) < limit) return "too dirty";
            if (LptNeed(p, CommodityKind.Fun) < limit) return "too bored";
            return LptNeed(p, CommodityKind.Social) < limit ? "too lonely" : null;
        }

        // One pet at a time that sleeps by its own choice, is very lonely and no longer tired, and only when somebody is free for it right now. Once in six hours.
        static void PwnWake(Household family)
        {
            if (sPwnUp != null || sLptTalk != null && sPwnSecond != null) return;
            foreach (Sim pet in family.Pets)
            {
                if (!PfrIsThere(pet) || pet.LotCurrent != family.LotHome || !pet.IsSleeping || !PfrMayAct(pet) || PwnTalked(pet) || pet.Posture is IInBoxStallPosture) continue;
                if (LptNeed(pet, CommodityKind.Social) > kPwnWakeAt || LptNeed(pet, CommodityKind.Energy) < 0f || LptResting(sPwnWokenUntil, pet)) continue;
                InteractionInstance sleep = pet.InteractionQueue.GetCurrentInteraction();
                // Two that snuggle share one sleep: waking one would wake the other, who may be tired.
                if (sleep == null || sleep.LinkedInteractionInstance != null || !PwnAllOwn(pet) || !PwnCompanyFree(pet)) continue;
                // The reason of a click: it gets up calmly. CanceledByScript is a fright for a sleeper on the floor or on furniture (SleepAndNapOnObject.Run).
                if (!pet.InteractionQueue.CancelInteraction(sleep.Id, ExitReason.UserCanceled)) continue;
                sPwnWokenUntil[PfrId(pet)] = LptIn(kPwnWakeHours);
                PatchCounters()[kPwnWarned + 3]++;
                sPwnUp = pet;
                sPwnTries = 0;
                PwnSoon();
                return;
            }
        }

        static bool PwnAllOwn(Sim pet)
        {
            foreach (InteractionInstance i in pet.InteractionQueue.InteractionList) if (LptOrdered(i)) return false;
            return true;
        }

        // The game's test of a talk refuses every sleeping pet, so the person is judged by our own rules here, and by the one of the game's that is known (a loner talks to friends only).
        // Only who has nothing to do counts: behind something of his own the talk could come too late, and the sleep would be lost for nothing.
        static bool PwnCompanyFree(Sim pet)
        {
            foreach (Sim p in pet.Household.Sims)
            {
                if (LptPersonRank(p, pet) != 0 || LptResting(sLptPersonUntil, p)) continue;
                Relationship r = Relationship.Get(p, pet, false);
                if (r != null && r.CurrentLTRLiking < kLptDislike || p.HasTrait(TraitNames.Loner) && (r == null || !r.AreFriends())) continue;
                return true;
            }
            InteractionInstance order;
            return ShortcutOn("petfriend") && sPfrTalk == null && PfrPartner(pet, true, out order) != null;
        }

        static void PwnSoon()
        {
            AlarmManager.Global.AddAlarm(kPwnUpMinutes, TimeUnit.Minutes, delegate { PwnAfterSleep(); }, "Ts3Fixes.PetFriend", AlarmType.NeverPersisted, null);
        }

        // The woken pet gets its company as soon as it is on its feet; after ten minutes the usual look goes on without it.
        static void PwnAfterSleep()
        {
            try
            {
                Sim pet = sPwnUp;
                if (pet == null) return;
                if (!PfrIsThere(pet) || pet.LotCurrent == null || pet.LotCurrent != pet.LotHome || pet.Household != Household.ActiveHousehold || pet.LotCurrent.IsFireOnLot()
                    || !ShortcutOn("petwarned") || !ShortcutOn("petlonely")) { sPwnUp = null; return; }
                if (!LptPetFree(pet, null))
                {
                    if (++sPwnTries < 5) PwnSoon(); else sPwnUp = null;
                    return;
                }
                sPwnUp = null;
                if (PwnTalked(pet)) return;
                if ((sLptTalk == null || sPwnSecond == null) && LptSend(pet, null)) { PatchCounters()[kLptLonely + 1]++; return; }
                InteractionInstance order;
                Sim friend = ShortcutOn("petfriend") && sPfrTalk == null ? PfrPartner(pet, false, out order) : PfrNobody(out order);
                if (friend == null || !PfrSend(pet, friend, order)) DiagLine("petwarned: " + pet.FirstName + " was woken, and nobody was free any more");
            }
            catch (ResetException) { throw; }
            catch (Exception e) { sPwnUp = null; LptError("petwarned", kPwnWarned, e); }
        }

        static Sim PfrNobody(out InteractionInstance order) { order = null; return null; }

        // ---- the log ---------------------------------------------------------------------------------------------------------

        // Nobody was sent in this look: why, for each lonely pet at home. At most one line per pet and hour. why: what held for all of them. A pet somebody was sent to a short while ago is
        // not named.
        static void LptReport(Household family, string why)
        {
            foreach (Sim pet in family.Pets)
            {
                if (!PfrIsThere(pet) || pet.LotCurrent != family.LotHome || sLptOnly != null && !sLptOnly.Contains(pet) || LptNeed(pet, CommodityKind.Social) > kLptLonelyAt) continue;
                if (PwnTalked(pet) || LptResting(sLptPetUntil, pet) || LptResting(sLptSaidUntil, pet)) continue;
                if (sLptSaidUntil.Count > 300) sLptSaidUntil.Clear();
                sLptSaidUntil[PfrId(pet)] = LptIn(1f);
                string line = "petlonely: nobody sent to " + pet.FirstName + " (Social " + (int)LptNeed(pet, CommodityKind.Social) + ", Hunger " + (int)LptNeed(pet, CommodityKind.Hunger) + ", Energy "
                    + (int)LptNeed(pet, CommodityKind.Energy) + (sPwnNow ? ", urgent" : "") + "): " + (why == null ? "" : why + "; ") + "the pet: " + (LptPetWhy(pet, null) ?? "free");
                foreach (Sim p in family.Sims) if (PfrIsThere(p)) line += "; " + p.FirstName + ": " + LptSaidOf(p, pet);
                sLptLastSaid = line;
                DiagLine(line);
            }
        }

        static string LptSaidOf(Sim p, Sim pet)
        {
            int n;
            string no = LptPersonWhy(p, pet, out n);
            if (no != null) return no;
            if (LptResting(sLptPersonUntil, p)) return "resting from the last talk";
            Relationship r = Relationship.Get(p, pet, false);
            if (r != null && r.CurrentLTRLiking < kLptDislike) return "dislikes it";
            return LptTalkOf(pet, p) == null ? "refused by the game's test" : "free";
        }
    }
}
