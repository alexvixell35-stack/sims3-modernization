using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Things that go on, or count, as they should (docs/12723). Four switches, all ON by default. No tuning value changes, nothing new in a save.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   dollhousequeued  [123800-123802] a third child's play order that never began does not end the play of two others at a dollhouse
    //   weddingguests    [123810-123812] guests of the daily resort wedding are free people, teen or older
    //   meditatehours    [123820-123822] the minutes of a meditation count once
    //   billstrip        [123830-123832] bills in a traveller's pocket go back into the home mailbox before the town is saved
    //
    // The domino table has the same fault as the dollhouse; dominoqueued (docs/12401) is its fix, so there is none here.
    public static partial class Fixes
    {
        const int kGgnDoll = 123800, kGgnWed = 123810, kGgnMed = 123820, kGgnBill = 123830;
        static readonly Type sGgnPlay = typeof(DollHouse).GetNestedType("Play", kGgnAll), sGgnMedit = typeof(MartialArts).GetNestedType("Meditate", kGgnAll), sGgnKin = typeof(ResortManager).GetNestedType("IsBloodRelationHelper", kGgnAll);
        static readonly FieldInfo sGgnSocial = typeof(DollHouse).GetField("mBeingSociallyPlayed", kGgnAll), sGgnHours = typeof(MartialArts).GetField("mHoursSpentMeditating", kGgnAll);
        const BindingFlags kGgnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static bool GgnHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplyGamesGoOn()
        {
            if (GgnHave("dollhousequeued", sGgnPlay, "DollHouse+Play") && GgnHave("dollhousequeued", sGgnSocial, "DollHouse.mBeingSociallyPlayed"))
                Patch(sGgnPlay, "Cleanup", Type.EmptyTypes, typeof(GgnDollHook), "CleanupHook", "CleanupOrig");
            if (GgnHave("weddingguests", sGgnKin, "ResortManager+IsBloodRelationHelper"))
                Patch(typeof(Household), "AllTownieSimDescriptions", new Type[] { typeof(Predicate<SimDescription>) }, typeof(GgnGuestHook), "TownHook", "TownOrig");
            if (GgnHave("meditatehours", sGgnMedit, "MartialArts+Meditate") && GgnHave("meditatehours", sGgnHours, "MartialArts.mHoursSpentMeditating")
                && Patch(typeof(MartialArts), "StartDisciplinedFunCommodity", new Type[] { typeof(InteractionInstance) }, typeof(GgnBeginHook), "BeginHook", "BeginOrig"))
                Patch(typeof(Skill), "TestForNewLifetimeOpp", Type.EmptyTypes, typeof(GgnOppHook), "OppHook", "OppOrig");
            Patch(typeof(GameStates), "LeavePetUrnstonesAtHome", new Type[] { typeof(Household) }, typeof(GgnLeaveHook), "LeaveHook", "LeaveOrig");
        }

        // ---- dollhousequeued: EA runs Cleanup for every order that leaves the queue, and this one ends the social play without asking who began it --------

        public class GgnDollHook
        {
            public void CleanupHook()
            {
                DollHouse kept = null;
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    DollHouse d = i.Target as DollHouse;
                    if (d != null && !i.StandardEntryCalled && d.IsBeingSociallyPlayed)
                    {
                        if (ShortcutOn("dollhousequeued")) kept = d;
                        else PatchCounters()[kGgnDoll]++;
                    }
                    if (kept != null) sGgnSocial.SetValue(kept, false);  // StopSocialPlay then does nothing; the rest of EA's body runs
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGgnDoll + 2]++; kept = null; }
                try { CleanupOrig(); }
                finally { if (kept != null) { sGgnSocial.SetValue(kept, true); PatchCounters()[kGgnDoll + 1]++; } }
            }
            public void CleanupOrig() { } // receives DollHouse.Play.Cleanup
        }

        // ---- weddingguests: ResortManager.TryHaveWedding asks for the relatives of the couple and then for anybody grown. Only these two questions are
        // filtered here, so the draw of the couple (and resortweddingpair, docs/9800, which hooks it) is untouched. -------------------------------------

        static bool GgnPlayed(Sim s) { return s != null && (s.IsSelectable || s.Household != null && s.Household == Household.ActiveHousehold); }

        static bool GgnGuestList(Predicate<SimDescription> ask)
        {
            if (ask == null) return false;
            if (ask.Target != null) return ask.Target.GetType() == sGgnKin;
            return ask.Method.DeclaringType == typeof(ResortManager) && ask.Method.Name == "IsYoungAdultOrOlder";
        }

        // In no situation (service, event, visit, group or date), not at work, not on the family's lot, and not busy with a played Sim.
        static bool GgnFree(Sim s, List<Sim> played)
        {
            if (s == null || s.HasBeenDestroyed) return true;
            if (s.Autonomy != null && s.Autonomy.SituationComponent != null && s.Autonomy.SituationComponent.Situations.Count > 0) return false;
            if (s.Occupation != null && s.Occupation.IsAtWork) return false;
            if (s.LotCurrent != null && Household.ActiveHousehold != null && s.LotCurrent == Household.ActiveHousehold.LotHome) return false;
            InteractionInstance i = s.CurrentInteraction;
            if (i != null && GgnPlayed(i.Target as Sim)) return false;
            foreach (Sim p in played)
            {
                i = p.CurrentInteraction;
                if (i != null && i.Target == s) return false;
            }
            return true;
        }

        static bool GgnGuest(SimDescription d, List<Sim> played)
        {
            return d != null && d.IsHuman && d.TeenOrAbove && !d.HasActiveRole && !d.IsServicePerson && GgnFree(d.CreatedSim, played);
        }

        public class GgnGuestHook
        {
            public static List<SimDescription> TownHook(Predicate<SimDescription> validateSimPredicate)
            {
                List<SimDescription> all = TownOrig(validateSimPredicate);
                try
                {
                    if (all == null || all.Count == 0 || !GgnGuestList(validateSimPredicate)) return all;
                    List<Sim> played = new List<Sim>();
                    if (Household.ActiveHousehold != null) foreach (Sim s in Household.ActiveHousehold.AllActors) if (s != null) played.Add(s);
                    List<SimDescription> fit = new List<SimDescription>();
                    foreach (SimDescription d in all) if (GgnGuest(d, played)) fit.Add(d);
                    if (fit.Count == all.Count) return all;
                    if (!ShortcutOn("weddingguests")) { PatchCounters()[kGgnWed]++; return all; }
                    PatchCounters()[kGgnWed + 1]++;
                    return fit;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGgnWed + 2]++; }
                return all;
            }
            public static List<SimDescription> TownOrig(Predicate<SimDescription> validateSimPredicate) { return null; } // receives Household.AllTownieSimDescriptions
        }

        // ---- meditatehours: EA adds DateAndTime.Hour, which holds the minutes already, and the minutes once more --------------------------------------
        // The time is noted where EA begins to count, and the number is set right between EA's addition and its look at the challenge.

        class GgnMed { public float Hours; public DateAndTime At; }
        static readonly Dictionary<ulong, GgnMed> sGgnMeds = new Dictionary<ulong, GgnMed>();  // by Sim, from the start of a meditation to its end

        // added = n + 2f for n whole hours and the part f of one. Two (n, f) fit, half an hour apart; the clock since the start tells which.
        internal static float GgnTrue(float added, float clock)
        {
            float n = (float)Math.Floor(added), a = (n + added) / 2f, b = (n - 1f + added) / 2f, day = clock % 24f;
            float h = n >= 1f && Math.Abs(b - day) < Math.Abs(a - day) ? b : a;
            return h + 24f * (float)Math.Floor((clock - h) / 24f + 0.5f);  // EA's Hour starts again after a day
        }

        static void GgnBegan(InteractionInstance i)
        {
            try
            {
                if (i == null || i.GetType() != sGgnMedit || i.InstanceActor == null) return;
                MartialArts k = i.InstanceActor.SkillManager.GetSkill<MartialArts>(SkillNames.MartialArts);
                if (k == null) return;
                GgnMed m = new GgnMed();
                m.Hours = (float)sGgnHours.GetValue(k);
                m.At = SimClock.CurrentTime();
                sGgnMeds[i.InstanceActor.SimDescription.SimDescriptionId] = m;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGgnMed + 2]++; }
        }

        static void GgnEnded(MartialArts k)
        {
            try
            {
                GgnMed m;
                if (k.SkillOwner == null || !sGgnMeds.TryGetValue(k.SkillOwner.SimDescriptionId, out m)) return;
                float added = (float)sGgnHours.GetValue(k) - m.Hours, clock = SimClock.ElapsedTime(TimeUnit.Hours, m.At);
                if (added == 0f) return;  // another look at the challenges while the Sim meditates
                sGgnMeds.Remove(k.SkillOwner.SimDescriptionId);
                if (added < 0f || clock < 0f) return;  // another game was loaded in between
                float right = GgnTrue(added, clock);
                if (Math.Abs(right - clock) > 0.25f || Math.Abs(added - right) < 0.01f) return;  // broken off before, or whole hours
                if (!ShortcutOn("meditatehours")) { PatchCounters()[kGgnMed]++; return; }
                sGgnHours.SetValue(k, m.Hours + right);
                PatchCounters()[kGgnMed + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGgnMed + 2]++; }
        }

        public class GgnBeginHook
        {
            public static void BeginHook(InteractionInstance ii)
            {
                GgnBegan(ii);
                BeginOrig(ii);
            }
            public static void BeginOrig(InteractionInstance ii) { } // receives MartialArts.StartDisciplinedFunCommodity
        }

        public class GgnOppHook
        {
            public bool OppHook()
            {
                if (sGgnMeds.Count > 0)
                {
                    MartialArts k = (object)this as MartialArts;
                    if (k != null) GgnEnded(k);
                }
                return OppOrig();
            }
            public bool OppOrig() { return false; } // receives Skill.TestForNewLifetimeOpp
        }

        // ---- billstrip: a bill is never packed for a trip, and on return EA empties the travellers' pockets in the home town, so
        // the bill is gone without being paid. EA calls LeavePetUrnstonesAtHome only when a trip from home begins, before it saves the town. The day alarm of
        // the bill runs already and stays; Mailbox.AddMail would start none for a visible letter, but the inventory is used directly, as GrabMail does.
        // Household.UnpaidBills was set to 0 when the bill was written, so tripbillsmerge (docs/2052) does not count it again. --------------------------

        static void GgnPost(Inventory from, Mailbox box, Household h)
        {
            if (from == null) return;
            foreach (Bill b in from.FindAll<Bill>(false))
            {
                if (b == null || b.HasBeenDestroyed || b.OriginatingHousehold != h) continue;
                if (!ShortcutOn("billstrip")) { PatchCounters()[kGgnBill]++; continue; }
                if (!from.TryToRemove(b)) { PatchCounters()[kGgnBill + 2]++; continue; }
                if (box.Inventory.TryToAdd(b)) PatchCounters()[kGgnBill + 1]++;
                else { from.TryToAdd(b); PatchCounters()[kGgnBill + 2]++; }
            }
        }

        static void GgnLeave(Household h)
        {
            try
            {
                List<ulong> who = GameStates.TravelerIds;
                Mailbox box = h == null ? null : Mailbox.GetMailboxOnLot(h.LotHome);
                if (who == null || box == null || box.Inventory == null) return;
                foreach (ulong id in who)
                {
                    SimDescription d = h.FindMember(id);
                    if (d != null && d.CreatedSim != null) GgnPost(d.CreatedSim.Inventory, box, h);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGgnBill + 2]++; }
        }

        public class GgnLeaveHook
        {
            public static void LeaveHook(Household household)
            {
                GgnLeave(household);
                LeaveOrig(household);
            }
            public static void LeaveOrig(Household household) { } // receives GameStates.LeavePetUrnstonesAtHome
        }
    }
}
