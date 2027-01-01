using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Hud;
using Sims3.UI;

namespace Ts3Fixes
{
    // Homes, moves and admirers (docs/12745). Four bugs of the game, each switch ON by default, read per call. No tuning change, nothing new in a save.
    //
    //   burglarhome    [124580-124582] a burglar in a second home of the family can be fought and arrested, as in the first.
    //     CheckForBurglarSpawn sends burglars to owned second homes too, but the test of "Fight!", the end of the fight and the burglar's own half-hourly look
    //     for the police all ask for the family's first home. Here they ask for the lot of the burglary, also when police are at the first home for
    //     another reason: a burglar no officer was sent to leaves, and an officer of the first home is not given the arrest.
    //   botmovein      [124590-124592] the move window for a role Plumbot lists that Plumbot, not all role Plumbots of the town (one shared household).
    //     The game does this for the alien and mermaid households. Those two and the Plumbots' household also stay when their last member leaves:
    //     the game takes them off its list together with their alarms (alien visits), but goes on using them.
    //   roommatepets   [124600-124602] the only human of a home with pets is not taken as a roommate. Children are the matter of roommateparent (docs/12368).
    //   admirerwait    [124610-124612] the daily alarms of an admirer are set again while neither Sim can be played now. The game ends the admirer for good.
    //     Dead or removed Sims, two Sims of one home and everything else keep the game's own answer.
    // Counters per switch: would (off) / done (on) / errors.
    public static partial class Fixes
    {
        const int kMhmBurglar = 124580, kMhmBots = 124590, kMhmPets = 124600, kMhmAdmirer = 124610;
        const BindingFlags kMhmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void MhmVoidFn();

        static readonly FieldInfo sMhmSource = typeof(GameEntryMovingModel).GetField("mSourceHousehold", kMhmAll), sMhmMover = typeof(GameplayMovingModel).GetField("mSimMoving", kMhmAll),
            sMhmRel = typeof(AttractionNPCBehaviorController).GetField("mParentRelationship", kMhmAll), sMhmDateHandle = typeof(AttractionNPCBehaviorController).GetField("mDateAlarmHandle", kMhmAll);
        static readonly MethodInfo sMhmDate = typeof(AttractionNPCBehaviorController).GetMethod("AttractionDateAlarm", kMhmAll, null, Type.EmptyTypes, null),
            sMhmSetGift = typeof(AttractionNPCBehaviorController).GetMethod("SetGiftAlarm", kMhmAll, null, Type.EmptyTypes, null),
            sMhmSetLetter = typeof(AttractionNPCBehaviorController).GetMethod("SetLoveLetterAlarm", kMhmAll, null, Type.EmptyTypes, null);
        static Lot sMhmAsk;  // the burgled home while AfterFight runs for it: the police list of the first home is then the one of this lot
        static ObjectGuid sMhmThief = ObjectGuid.InvalidObjectGuid;  // the test of "Fight!" runs for every menu: counted once per burglar

        static void MhmError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyMoveHome()
        {
            Patch(typeof(SocialTest), "TestFight", new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() },
                typeof(MhmFightHook), "TestHook", "TestOrig");
            Patch(typeof(SocialCallback), "AfterFight", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) },
                typeof(MhmFightHook), "AfterHook", "AfterOrig");
            Patch(typeof(BurglarSituation.WaitToBeFought), "DoLotCheck", Type.EmptyTypes, typeof(MhmLookHook), "LookHook", "LookOrig");
            Patch(typeof(Service), "GetSimsAssignedToLot", new Type[] { typeof(Lot) }, typeof(MhmPoliceHook), "SentHook", "SentOrig");

            if (sMhmSource == null || sMhmMover == null) AppliedLog().Add("botmovein: not found: mSourceHousehold or mSimMoving of the moving model");
            else
            {
                Patch(typeof(MovingDialog), "Show", new Type[] { typeof(IMovingModel) }, typeof(MhmShowHook), "ShowHook", "ShowOrig");
                Patch(typeof(GameplayMovingModel), "Reset", Type.EmptyTypes, typeof(MhmModelHook), "ResetHook", "ResetOrig");
            }
            Patch(typeof(Household), "HandleLastSimsDeath", Type.EmptyTypes, typeof(MhmHouseHook), "LastHook", "LastOrig");

            Patch(typeof(RoommateManager), "CanBeRoommate", new Type[] { typeof(SimDescription) }, typeof(MhmRoommateHook), "RoommateHook", "RoommateOrig");

            if (sMhmRel == null || sMhmDateHandle == null || sMhmDate == null || sMhmSetGift == null || sMhmSetLetter == null)
                AppliedLog().Add("admirerwait: a member of AttractionNPCBehaviorController was not found, not patched");
            else
            {
                Patch(typeof(AttractionNPCBehaviorController), "AttractionDateAlarm", Type.EmptyTypes, typeof(MhmAdmirerHook), "DateHook", "DateOrig");
                Patch(typeof(AttractionNPCBehaviorController), "AttractionGiftAlarm", Type.EmptyTypes, typeof(MhmAdmirerHook), "GiftHook", "GiftOrig");
                Patch(typeof(AttractionNPCBehaviorController), "AttractionLoveLetterAlarm", Type.EmptyTypes, typeof(MhmAdmirerHook), "LetterHook", "LetterOrig");
            }
        }

        // ---- burglarhome ----

        static bool MhmElsewhere(Lot lot) { return lot != null && Household.ActiveHousehold != null && lot != Household.ActiveHousehold.LotHome; }

        static BurglarSituation MhmBurglary(Sim thief)
        {
            BurglarSituation b = thief == null || thief.Service == null || thief.Service.ServiceType != ServiceType.Burglar ? null : ServiceSituation.FindServiceSituationInvolving(thief) as BurglarSituation;
            return b != null && MhmElsewhere(b.Lot) ? b : null;
        }

        static bool MhmParent(Sim a, Sim b)
        {
            return a.Genealogy != null && b.Genealogy != null && (a.Genealogy.IsParentOrStepParent(b.Genealogy) || b.Genealogy.IsParentOrStepParent(a.Genealogy));
        }

        static bool MhmUnreal(Sim s)
        {
            OccultImaginaryFriend f;
            return OccultImaginaryFriend.TryGetOccultFromSim(s, out f) && !f.IsReal;
        }

        // The game said no. Was the lot its only reason? Its other tests, in its order.
        static bool MhmMayFight(Sim actor, Sim thief, ActiveTopic topic, bool autonomous)
        {
            try
            {
                BurglarSituation b = actor == null ? null : MhmBurglary(thief);
                if (b == null || b.HasBeenApprehended || b.HasBeenDefeated || thief.LotCurrent != b.Lot) return false;
                GreyedOutTooltipCallback tip = null;
                if (SocialTest.TestBarBrawl(actor, thief, topic, autonomous, ref tip) || MhmUnreal(actor) || MhmUnreal(thief)) return false;
                SimDescription x = actor.SimDescription, y = thief.SimDescription;
                if ((!x.TeenOrBelow || !y.TeenOrBelow) && (!x.YoungAdultOrAbove || !y.YoungAdultOrAbove)) return false;
                if (!actor.IsBrave && !actor.BuffManager.HasElement(BuffNames.OddlyPowerful) && !actor.TraitManager.HasElement(TraitNames.CanApprehendBurglar)) return false;
                if (MhmParent(actor, thief)) return false;  // parentfight refuses these in any home
                bool on = ShortcutOn("burglarhome");
                if (sMhmThief != thief.ObjectId) { sMhmThief = thief.ObjectId; PatchCounters()[on ? kMhmBurglar + 1 : kMhmBurglar]++; }
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MhmError("burglarhome", kMhmBurglar, e); return false; }
        }

        // The officer EA would take for this lot: the first one sent there, if he is not leaving.
        static Sim MhmOfficer(Lot lot)
        {
            if (lot == null || Police.Instance == null) return null;
            List<Sim> l = Police.Instance.GetSimsAssignedToLot(lot);
            PoliceSituation p = l.Count == 0 ? null : ServiceSituation.FindServiceSituationInvolving(l[0]) as PoliceSituation;
            return p == null || p.Child is PoliceSituation.Leave ? null : l[0];
        }

        // The burgled home, when its burglar is about to lose and the game's look at the first home gives another answer. null = the game's step is right.
        static Lot MhmWrongHome(Sim thief, InteractionInstance i)
        {
            try
            {
                SocialInteractionA a = i as SocialInteractionA;
                BurglarSituation b = a == null || !a.ActorWinsFight ? null : MhmBurglary(thief);
                if (b == null || b.HasBeenApprehended || MhmOfficer(b.Lot) == MhmOfficer(Household.ActiveHousehold.LotHome)) return null;
                bool on = ShortcutOn("burglarhome");
                PatchCounters()[on ? kMhmBurglar + 1 : kMhmBurglar]++;
                return on ? b.Lot : null;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MhmError("burglarhome", kMhmBurglar, e); return null; }
        }

        // After the game's step. It asked for the officers of this home, but starts the arrest only when the officer stands on the first home's lot,
        // and sends the burglar off otherwise. An officer still on his way: the game's answer stays (burglarwaitcop, docs/9400, lets the burglar wait).
        static void MhmArrest(Sim thief)
        {
            try
            {
                BurglarSituation b = MhmBurglary(thief);
                Sim officer = b == null || b.HasBeenApprehended || !b.HasBeenDefeated ? null : MhmOfficer(b.Lot);
                if (officer == null || officer.LotCurrent != b.Lot) return;
                BurglarSituation.SetToWaitToBeApprehendedState(thief);
                PoliceSituation.SetToArrestingBurglarState(officer, thief);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MhmError("burglarhome", kMhmBurglar, e); }
        }

        // true = answered here, by the officers sent to this home: with one the burglar goes on waiting for the fight, without one he leaves.
        static bool MhmLooked(BurglarSituation b)
        {
            try
            {
                if (b == null || !MhmElsewhere(b.Lot) || Police.Instance == null) return false;
                Lot home = Household.ActiveHousehold.LotHome;
                bool here = Police.Instance.GetSimsAssignedToLot(b.Lot).Count > 0, there = home != null && Police.Instance.GetSimsAssignedToLot(home).Count > 0;
                if (here == there && home != null) return false;  // the game's answer is the same
                if (!ShortcutOn("burglarhome")) { PatchCounters()[kMhmBurglar]++; return false; }
                if (!here) b.SetToLeave();
                PatchCounters()[kMhmBurglar + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MhmError("burglarhome", kMhmBurglar, e); return false; }
        }

        public class MhmFightHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return TestOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback) || MhmMayFight(actor, target, topic, isAutonomous);
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }  // receives SocialTest.TestFight

            public static void AfterHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                Lot lot = MhmWrongHome(target, i);
                if (lot == null) { AfterOrig(actor, target, interaction, topic, i); return; }
                sMhmAsk = lot;
                try { AfterOrig(actor, target, interaction, topic, i); }
                finally { sMhmAsk = null; }
                MhmArrest(target);
            }
            public static void AfterOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }  // receives SocialCallback.AfterFight
        }

        public class MhmLookHook
        {
            public void LookHook()
            {
                if (!MhmLooked(((BurglarSituation.WaitToBeFought)(object)this).Parent)) LookOrig();
            }
            public void LookOrig() { }  // receives BurglarSituation.WaitToBeFought.DoLotCheck
        }

        public class MhmPoliceHook
        {
            public List<Sim> SentHook(Lot lot)
            {
                bool other = sMhmAsk != null && (object)this is Police && Household.ActiveHousehold != null && lot == Household.ActiveHousehold.LotHome;
                return SentOrig(other ? sMhmAsk : lot);
            }
            public List<Sim> SentOrig(Lot lot) { return null; }  // receives Service.GetSimsAssignedToLot
        }

        // ---- botmovein ----

        // The constructors cannot be hooked; the window is the only place their model goes to. Its "start again" button (Reset) lists the household anew.
        static void MhmBotAlone(GameplayMovingModel m, bool opens)
        {
            try
            {
                Household h = m == null ? null : sMhmSource.GetValue(m) as Household;
                if (h == null || !h.IsServobotHousehold) return;
                Sim bot = sMhmMover.GetValue(m) as Sim;
                Dictionary<ISimDescription, bool> others = m.GetSims(true);
                if (bot == null || others == null) return;
                if (!ShortcutOn("botmovein")) { if (opens) PatchCounters()[kMhmBots]++; return; }
                others.Clear();
                if (!opens) return;
                string last = bot.SimDescription.LastName;
                m.SetHouseholdName(true, string.IsNullOrEmpty(last) ? bot.SimDescription.FullName : last);  // Plumbots have one name only
                PatchCounters()[kMhmBots + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MhmError("botmovein", kMhmBots, e); }
        }

        static bool MhmTownHome(Household h)
        {
            try
            {
                if (!h.IsAlienHousehold && !h.IsMermaidHousehold && !h.IsServobotHousehold) return false;
                if (!ShortcutOn("botmovein")) { PatchCounters()[kMhmBots]++; return false; }
                PatchCounters()[kMhmBots + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MhmError("botmovein", kMhmBots, e); return false; }
        }

        public class MhmShowHook
        {
            public static bool ShowHook(IMovingModel model)
            {
                MhmBotAlone(model as GameplayMovingModel, true);
                return ShowOrig(model);
            }
            public static bool ShowOrig(IMovingModel model) { return false; }  // receives MovingDialog.Show
        }

        public class MhmModelHook
        {
            public void ResetHook()
            {
                ResetOrig();
                MhmBotAlone((object)this as GameplayMovingModel, false);
            }
            public void ResetOrig() { }  // receives GameplayMovingModel.Reset
        }

        public class MhmHouseHook
        {
            public void LastHook()
            {
                if (!MhmTownHome((Household)(object)this)) LastOrig();
            }
            public void LastOrig() { }  // receives Household.HandleLastSimsDeath
        }

        // ---- roommatepets ----

        static bool MhmPetsAlone(SimDescription d)
        {
            Household h = d == null ? null : d.Household;
            if (h == null || h.IsSpecialHousehold || h == Household.ActiveHousehold) return false;
            bool pet = false;
            foreach (SimDescription m in h.AllSimDescriptions)
            {
                if (m == null || m == d || (m.IsDead && !m.IsPlayableGhost)) continue;
                if (m.IsPet) pet = true;
                else if (m.TeenOrAbove) return false;
            }
            return pet;
        }

        static bool MhmRefuses(SimDescription d)
        {
            try
            {
                if (!MhmPetsAlone(d)) return false;
                if (!ShortcutOn("roommatepets")) { PatchCounters()[kMhmPets]++; return false; }
                PatchCounters()[kMhmPets + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MhmError("roommatepets", kMhmPets, e); return false; }
        }

        public class MhmRoommateHook
        {
            public bool RoommateHook(SimDescription simDesc) { return RoommateOrig(simDesc) && !MhmRefuses(simDesc); }
            public bool RoommateOrig(SimDescription simDesc) { return false; }  // receives RoommateManager.CanBeRoommate(SimDescription)
        }

        // ---- admirerwait ----

        static bool MhmLives(SimDescription d) { return d != null && d.IsValid && d.IsValidDescription && (!d.IsDead || d.IsPlayableGhost) && d.Household != null; }

        // Both Sims are alive and still know each other, but neither can be played at this moment: another family is played, or the Sim has no body just now.
        static bool MhmAway(AttractionNPCBehaviorController c)
        {
            if (GameStates.IsTravelling || GameStates.IsOnVacation) return false;
            Relationship r = sMhmRel.GetValue(c) as Relationship;
            if (r == null || r.AttractionNPCController != c || !MhmLives(r.SimDescriptionA) || !MhmLives(r.SimDescriptionB)) return false;
            if (r.SimDescriptionA.Household == r.SimDescriptionB.Household || r.GetASelectableSimIfAny() != null) return false;
            Dictionary<SimDescription, Relationship> t;
            Relationship now;
            return Relationship.sAllRelationships.TryGetValue(r.SimDescriptionA, out t) && t != null && t.TryGetValue(r.SimDescriptionB, out now) && object.ReferenceEquals(now, r);
        }

        // true = this alarm is set for tomorrow and nothing else happens. kind: 0 date, 1 gift, 2 love letter.
        static bool MhmTomorrow(AttractionNPCBehaviorController c, int kind)
        {
            try
            {
                if (!MhmAway(c)) return false;
                if (!ShortcutOn("admirerwait")) { PatchCounters()[kMhmAdmirer]++; return false; }
                if (kind != 0) ((MhmVoidFn)Bind(typeof(MhmVoidFn), c, kind == 1 ? sMhmSetGift : sMhmSetLetter))();
                else
                {
                    // SetDateAlarm asks for the played Sim's job. The game's hour for a day without work.
                    AlarmTimerCallback cb = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), c, sMhmDate);
                    float hour = RandomUtil.GetFloat(PhoneService.HourItsTooEarlyToCall, PhoneService.HourItsTooLateToCall);
                    sMhmDateHandle.SetValue(c, AlarmManager.Global.AddAlarmDayNonRepeating(hour, SimClock.DayAfter(SimClock.CurrentDayOfWeek), cb, "Attraction Date Alarm", AlarmType.AlwaysPersisted, c));
                }
                PatchCounters()[kMhmAdmirer + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MhmError("admirerwait", kMhmAdmirer, e); return false; }
        }

        public class MhmAdmirerHook
        {
            public void DateHook() { if (!MhmTomorrow((AttractionNPCBehaviorController)(object)this, 0)) DateOrig(); }
            public void DateOrig() { }  // receives AttractionNPCBehaviorController.AttractionDateAlarm
            public void GiftHook() { if (!MhmTomorrow((AttractionNPCBehaviorController)(object)this, 1)) GiftOrig(); }
            public void GiftOrig() { }  // receives AttractionGiftAlarm
            public void LetterHook() { if (!GameUtils.IsInstalled(ProductVersion.EP8) || !MhmTomorrow((AttractionNPCBehaviorController)(object)this, 2)) LetterOrig(); }
            public void LetterOrig() { }  // receives AttractionLoveLetterAlarm
        }
    }
}
