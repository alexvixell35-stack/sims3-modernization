using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of FiveSlips.cs (docs/12601), one per switch. They call EA's own methods on the played household and put everything back.
    public static partial class Fixes
    {
        delegate string FsForce(Sim a, Sim b, bool on);
        delegate void FsCard(StateMachineClient smc, IEvent evt);
        delegate bool FsKnows();

        public static object EnergyPaintCheck(string what) { return FsCheck("energypaint", kFsPaint, what, FsPaintForce); }
        public static object PetDoorLockCheck(string what) { return FsCheck("petdoorlock", kFsDoor, what, what == "list" ? (FsForce)FsDoorListForce : FsDoorForce); }
        public static object ThankYouGoneCheck(string what) { return FsCheck("thankyougone", kFsNote, what, FsNoteForce); }
        public static object PonderBuffCheck(string what) { return FsCheck("ponderbuff", kFsPonder, what, FsPonderForce); }
        public static object TriviaBooksCheck(string what) { return FsCheck("triviabooks", kFsTrivia, what, FsTriviaForce); }

        static object FsCheck(string sw, int slot, string what, FsForce force)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else
                {
                    Sim a = PlumbBob.SelectedActor, b = null;
                    if (a != null) foreach (Sim s in a.Household.Sims) if (s != a && s.IsHuman) { b = s; break; }
                    line += b == null ? "two Sims needed; verdict: UNKNOWN" : force(a, b, on);
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        static string FsVerdict(bool good, bool broken, bool on) { return "; verdict: " + (good && on ? "FIXED" : broken && !on ? "BROKEN" : "WRONG"); }

        static string FsPaintForce(Sim a, Sim b, bool on)
        {
            SkillManager m = a.SkillManager;
            float paint = m.GetSkillGainModifier(SkillNames.Painting), sport = m.GetSkillGainModifier(SkillNames.Athletic);
            a.BuffManager.RemoveElement(BuffNames.BoundlessCreativeEnergy);
            bool added = a.BuffManager.AddElement(BuffNames.BoundlessCreativeEnergy, Origin.None);
            float with = m.GetSkillGainModifier(SkillNames.Painting) - paint;
            a.BuffManager.RemoveElement(BuffNames.BoundlessCreativeEnergy);
            float p = m.GetSkillGainModifier(SkillNames.Painting) - paint, s = m.GetSkillGainModifier(SkillNames.Athletic) - sport;
            m.AddToSkillGainModifier(SkillNames.Painting, -p);
            m.AddToSkillGainModifier(SkillNames.Athletic, -s);
            bool ok = added && with > 0.5f;
            return "moodlet " + added + ", painting with it +" + with.ToString("0.##") + "; after it: painting " + p.ToString("0.##") + ", athletic " + s.ToString("0.##")
                + FsVerdict(ok && Math.Abs(p) < 0.01f && Math.Abs(s) < 0.01f, ok && p > 0.5f && s < -0.5f, on);
        }

        static string FsDoorForce(Sim a, Sim b, bool on)
        {
            CommonDoor door = null;
            foreach (CommonDoor d in Sims3.Gameplay.Queries.GetObjects<CommonDoor>(a.LotHome)) { door = d; break; }
            if (door == null) return "no door at home; verdict: UNKNOWN";
            CommonDoor.tLock kind = door.LockType;
            SimDescription owner = door.LockOwner;
            int side = door.OneWayRoomDestinationId;
            Sim c = FsStranger(a);
            if (c == null) return "no stranger; verdict: UNKNOWN";
            string route = "", member, stranger;
            bool kept;
            try
            {
                door.SetLockTypeAndOwner(CommonDoor.tLock.SelectedHousehold, a.SimDescription);
                bool set = door.IsAllowedThrough(b) && !door.IsAllowedThrough(c);
                if (!set) return "the lock does not work before the scratch; verdict: UNKNOWN";
                try { route = door.RouteSimToSlotWithoutPassingThroughDoor(b, Slot.None).ToString(); }
                catch (Exception ex) { route = ex.GetType().Name; }  // no real slot: the route may fail or succeed (both were seen), the verdict does not depend on it
                kept = door.LockOwner == a.SimDescription && door.LockType == CommonDoor.tLock.SelectedHousehold;
                member = FsPass(door, b);
                stranger = FsPass(door, c);
            }
            finally { door.SetLockTypeAndOwner(kind, owner, side); }
            return "door locked for the household, scratch route " + route + "; owner kept " + kept + ", household member may pass " + member + ", stranger may pass " + stranger + FsVerdict(kept && member == "True" && stranger == "False", !kept && stranger != "False", on);
        }

        // A lock with a list of Sims: the scratch must not end in an error, and the door must still hear it when a listed Sim leaves the household.
        // "the call by Invoke" is the way before the repair, made here once to show the case: it throws when another fix has swapped CommonDoor.SetHouseholdCallback.
        static string FsDoorListForce(Sim a, Sim b, bool on)
        {
            FieldInfo ev = typeof(Household).GetField("HouseholdSimsChanged", kFsInst);
            if (ev == null || sFsOwnerWatch == null) return "missing: " + (ev == null ? "Household.HouseholdSimsChanged" : "CommonDoor.SetHouseholdCallback") + "; verdict: UNKNOWN";
            Household home = a.LotHome == null ? null : a.LotHome.Household;
            if (home == null) return "no household at home; verdict: UNKNOWN";
            CommonDoor door = null;
            foreach (CommonDoor d in Sims3.Gameplay.Queries.GetObjects<CommonDoor>(a.LotHome)) if (d.LotCurrent == a.LotHome) { door = d; break; }
            if (door == null) return "no door at home; verdict: UNKNOWN";
            CommonDoor.tLock kind = door.LockType;
            SimDescription owner = door.LockOwner;
            int side = door.OneWayRoomDestinationId;
            List<ulong> was = new List<ulong>(door.OwnerList);
            bool heard = FsListener(ev, home, door) != null;
            MethodInfo byInvoke = typeof(CommonDoor).GetMethod("SetHouseholdCallback", kFsInst);  // swapinvoke-ok: the old way, called once to show that it throws
            string old = "works", route;
            bool before, after, listed, left = false;
            try
            {
                List<SimDescription> two = new List<SimDescription>();
                two.Add(a.SimDescription);
                two.Add(b.SimDescription);
                door.SetLockTypeOwnerList(two);
                before = FsListener(ev, home, door) != null;
                if (!before || door.OwnerList.Count != 2) return "the list lock was not set (listener " + before + ", names " + door.OwnerList.Count + "); verdict: UNKNOWN";
                try { byInvoke.Invoke(door, null); }
                catch (ResetException) { throw; }
                catch (Exception ex) { old = "throws " + ex.GetType().Name; }
                try { route = door.RouteSimToSlotWithoutPassingThroughDoor(b, Slot.None).ToString(); }  // True or False are both fine here, only an error counts
                catch (ResetException) { throw; }
                catch (Exception ex) { route = "threw " + ex.GetType().Name; }
                listed = door.LockType == CommonDoor.tLock.OwnerList && door.OwnerList.Count == 2 && door.OwnerList.Contains(a.SimDescription.SimDescriptionId) && door.OwnerList.Contains(b.SimDescription.SimDescriptionId);
                Household.HouseholdSimsChangedCallback hears = FsListener(ev, home, door);
                after = hears != null;
                if (after)
                {
                    hears(HouseholdEvent.kSimRemoved, b, home);  // only this door is told, nobody leaves
                    left = door.OwnerList.Count == 1 && !door.OwnerList.Contains(b.SimDescription.SimDescriptionId);
                }
            }
            finally
            {
                door.SetLockTypeAndOwner(kind, owner, side);
                door.OwnerList.Clear();
                door.OwnerList.AddRange(was);
                if (heard) ((FsWatch)Bind(typeof(FsWatch), door, sFsOwnerWatch))();
            }
            bool calm = route == "True" || route == "False";
            return "door locked with a list of two, the call by Invoke " + old + "; scratch route " + route + ", list kept " + listed + ", door listens before " + before + " after " + after + ", a listed Sim who leaves is taken off " + left
                + FsVerdict(calm && listed && after && left, calm && listed && !after, on);
        }

        // this door's own entry among those who are told when the household changes
        static Household.HouseholdSimsChangedCallback FsListener(FieldInfo ev, Household home, CommonDoor door)
        {
            Delegate all = (Delegate)ev.GetValue(home);
            if (all != null) foreach (Delegate d in all.GetInvocationList()) if (d.Target == (object)door) return (Household.HouseholdSimsChangedCallback)d;
            return null;
        }

        static Sim FsStranger(Sim a)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.IsHuman && s.Household != null && s.Household != a.Household && s.Service == null && s.SimDescription.IsValidDescription) return s;
            return null;
        }

        static string FsPass(CommonDoor door, Sim s)
        {
            try { return door.IsAllowedThrough(s).ToString(); }
            catch (NullReferenceException) { return "threw"; }
        }

        static string FsNoteForce(Sim a, Sim b, bool on)
        {
            if (sFsCouple == null) return "field not found; verdict: UNKNOWN";
            Relationship couple = Relationship.Get(a, b, true);
            List<ulong> before = couple.SimsNeedingThankyouLetters;
            InteractionInstance<Sim, Mailbox> write = (InteractionInstance<Sim, Mailbox>)Activator.CreateInstance(sFsNotes, true);
            write.InstanceActor = a;
            write.Actor = a;
            sFsCouple.SetValue(write, couple);
            FsCard card = (FsCard)Bind(typeof(FsCard), write, sFsNotes.GetMethod("OnCardComplete", kFsInst));
            const ulong nobody = 1234567890123UL;
            Sim guest = FsStranger(a);
            if (guest == null || SimDescription.Find(nobody) != null) return "no guest; verdict: UNKNOWN";
            string last, real;
            bool done = false;
            bool ended;
            try
            {
                couple.SimsNeedingThankyouLetters = new List<ulong>(new ulong[] { nobody });
                try { card(null, null); last = "ok"; } catch (NullReferenceException) { last = "threw"; }
                ended = couple.SimsNeedingThankyouLetters == null && a.HasExitReason(ExitReason.Finished);
                a.RemoveExitReason(ExitReason.Finished);
                couple.SimsNeedingThankyouLetters = new List<ulong>(new ulong[] { guest.SimDescription.SimDescriptionId });
                try { card(null, null); done = couple.SimsNeedingThankyouLetters == null; real = done ? "note for a real guest written" : "note for a real guest not written"; } catch (Exception ex) { real = "note for a real guest " + ex.GetType().Name; }
                a.RemoveExitReason(ExitReason.Finished);
            }
            finally { couple.SimsNeedingThankyouLetters = before; }
            return "note for a guest who is gone " + last + ", writing ends " + ended + "; " + real + FsVerdict(last == "ok" && ended && done, last == "threw" && !ended && done, on);
        }

        static string FsPonderForce(Sim a, Sim b, bool on)
        {
            if (sFsChance == null) return "field not found; verdict: UNKNOWN";
            PonderBuffSync();
            float given = (float)sFsChance.GetValue(null);
            int hits = 0;
            for (int i = 0; i < 4000; i++) if (!RandomUtil.RandomChance01(given)) hits++;  // the expression in EA's Run
            float real = hits / 4000f;
            return "tuned chance " + sFsEaChance.ToString("0.##") + ", moodlet in " + (real * 100f).ToString("0") + " % of 4000 rolls" + FsVerdict(Math.Abs(real - sFsEaChance) < 0.05f, Math.Abs(real - (1f - sFsEaChance)) < 0.05f, on);
        }

        static int FsKnown(Sim asker, Sim asked)
        {
            InteractionInstance<Sim, Sim> quiz = new Sim.TriviaChallenge();
            quiz.Actor = asker;
            quiz.Target = asked;
            FsKnows knows = (FsKnows)Bind(typeof(FsKnows), quiz, typeof(Sim.TriviaChallenge).GetMethod("IsAnswerCorrect", kFsInst));
            int n = 0;
            for (int i = 0; i < 100; i++) if (knows()) n++;
            return quiz.Actor == asker ? n : -1;
        }

        static string FsTriviaForce(Sim a, Sim b, bool on)
        {
            Dictionary<string, Sims3.Gameplay.Objects.ReadBookData> books = a.ReadBookDataList;
            if (books == null) return "no book list; verdict: UNKNOWN";
            List<string> mine = new List<string>();
            int reader, other;
            try
            {
                for (int i = 0; i < 150; i++) { string k = "fiveslips" + i; if (!books.ContainsKey(k)) { books.Add(k, null); mine.Add(k); } }
                other = FsKnown(a, b);
                reader = FsKnown(b, a);
            }
            finally { foreach (string k in mine) books.Remove(k); }
            return "a Sim with 150 read books asks: right answers of 100 " + other + "; is asked: " + reader + FsVerdict(reader == 100 && other >= 0 && other < 80, other == 100 && reader >= 0 && reader < 80, on);
        }
    }
}
