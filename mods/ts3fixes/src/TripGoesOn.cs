using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/12705. Three places that forget to ask whether the Sim is one of the player's. All ON, slots would / done / errors. [verified, decompiled]
    //   tripgoeson     [123150-123152] GrimReaperSituation.DeathCheckForAbandonedChildren ends the trip for the last grown Sim of any household with a child.
    //                  Urnstone.CheckForAbandonedChildren, EA's sister test, asks IsActive. It orders the social worker for local children, but not while a pet tries to save the dead Sim: then this
    //                  method has to, and on a trip it does not. So with the step left out the hook does what EA's method does at home.
    //                  Another fix of ours (ensorcelroommate, docs/12371) hooks the same method for the played family only: the two stack in either order.
    //   djnotice       [123160-123162] DJTurntable.RequestMusic shows "Hey DJ" and its WaitForRequest "Thanks DJ" for anybody in town.
    //   alienbabyquiet [123170-123172] AlienUtils.MaleHaveBabyHome.GetNewBorns asks and lets the player name the baby also for a father who is not played.
    //                  Pregnancy.HaveBabyHome.GetNewBorns, for women, asks IsSelectable. An NPC roommate (IsNeverSelectable) lives with the played family: for him the question stays.
    public static partial class Fixes
    {
        const int kTgodpf = 123150, kDjn = 123160, kAbqdpf = 123170;
        static readonly FieldInfo sDjnGenre = typeof(DJTurntable.RequestMusic).GetField("mGenreIndex", kInstAll);
        static ObjectGuid sDjnGuest = ObjectGuid.InvalidObjectGuid;  // his next notice is the "Thanks DJ" that nobody is to see
        static ObjectGuid sDjnWatch = ObjectGuid.InvalidObjectGuid;  // check only: count the notices of this Sim
        static int sDjnShown;

        static void ApplyTripGoesOn()
        {
            Patch(typeof(GrimReaperSituation), "DeathCheckForAbandonedChildren", new Type[] { typeof(Sim) }, typeof(TgodpfHook), "CheckHook", "CheckOrig");
            Patch(typeof(DJTurntable.RequestMusic), "AnimateSimsForRequest", Type.EmptyTypes, typeof(DjnAskHook), "AskHook", "AskOrig");
            Patch(typeof(StyledNotification), "Show", new Type[] { typeof(StyledNotification.Format) }, typeof(DjnShowHook), "ShowHook", "ShowOrig");
            Patch(typeof(DJTurntable.WaitForRequest), "WaitForLoop", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(DjnWaitHook), "WaitHook", "WaitOrig");
            Patch(typeof(AlienUtils.MaleHaveBabyHome), "GetNewBorns", Type.EmptyTypes, typeof(AbqdpfHook), "BornHook", "BornOrig");
        }

        static void TgodpfError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- tripgoeson --------------------------------------------------------------------------------------------------

        // A trip, and a dead Sim who is not of the family that travels.
        static bool TgodpfLocal(Sim sim)
        {
            Household h = sim == null ? null : sim.Household;
            return h != null && Sim.ActiveActor != null && GameStates.IsOnVacation && !h.IsActive && h != GameStates.TravelHousehold;
        }

        // EA's reason to end the trip: a child is left and no grown Sim.
        internal static bool TgodpfOrphans(Household h)
        {
            bool child = false;
            foreach (SimDescription d in h.AllSimDescriptions)
            {
                if (d.IsPet) continue;
                if (d.ChildOrBelow) child = true;
                else if (d.DeathStyle == SimDescription.DeathType.None || d.IsPlayableGhost) return false;
            }
            return child;
        }

        public class TgodpfHook
        {
            public void CheckHook(Sim sim)
            {
                bool on = false;
                try
                {
                    if (TgodpfLocal(sim))
                    {
                        on = ShortcutOn("tripgoeson");
                        if (TgodpfOrphans(sim.Household)) PatchCounters()[on ? kTgodpf + 1 : kTgodpf]++;
                        // EA's branch for no trip. A worker who is asked for already is not asked for twice. Death himself can be the Sim here: his household has no lot
                        if (on && ((GrimReaperSituation)(object)this).PetSavior == null && sim.Household.LotHome != null) GrimReaperSituation.CheckForAbandonedChildren(sim.Household);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { TgodpfError("tripgoeson", kTgodpf, e); }
                if (!on) CheckOrig(sim);
            }
            public void CheckOrig(Sim sim) { }
        }

        // ---- djnotice ----------------------------------------------------------------------------------------------------

        // The player's business: the guest or the DJ is played, or the booth stands at the family's home (a DJ for your party).
        static bool DjnOurs(Sim guest, DJTurntable booth)
        {
            if (guest == null || booth == null || guest.IsSelectable || (booth.DJOwnerSim != null && booth.DJOwnerSim.IsSelectable)) return true;
            Lot home = Household.ActiveHouseholdLot;
            return home != null && booth.LotCurrent == home;
        }

        public class DjnAskHook
        {
            public void AskHook()
            {
                DJTurntable.RequestMusic r = null;
                int genre = -1;
                try
                {
                    DJTurntable.RequestMusic me = (DJTurntable.RequestMusic)(object)this;
                    genre = (int)sDjnGenre.GetValue(me);
                    if (genre >= 0 && genre < DJTurntable.kGenreNames.Length - 1 && me.Target.DJOwnerSim != null && !DjnOurs(me.Actor, me.Target))
                    {
                        if (!ShortcutOn("djnotice")) PatchCounters()[kDjn]++;
                        else
                        {
                            sDjnGenre.SetValue(me, -1);  // EA's method reads it for the notice only; the song itself is the booth's RequestedGenre
                            r = me;
                            PatchCounters()[kDjn + 1]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { TgodpfError("djnotice", kDjn, e); }
                try { AskOrig(); }
                finally { if (r != null) sDjnGenre.SetValue(r, genre); }
            }
            public void AskOrig() { }
        }

        public class DjnWaitHook
        {
            public void WaitHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                bool mute = false;
                try
                {
                    DJTurntable.WaitForRequest w = (DJTurntable.WaitForRequest)(object)this;
                    DJTurntable b = w.Target;
                    // EA's case for "Thanks DJ": the song he asked for is playing
                    if (b != null && b.DJOwnerSim != null && b.ChangedGenre && b.RequestedGenre == b.CurrentGenre && !DjnOurs(w.Actor, b))
                    {
                        mute = ShortcutOn("djnotice");
                        if (mute) sDjnGuest = w.Actor.ObjectId;  // EA shows it before anything here can wait
                        else PatchCounters()[kDjn]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { TgodpfError("djnotice", kDjn, e); }
                try { WaitOrig(smc, loopData); }
                finally { if (mute) sDjnGuest = ObjectGuid.InvalidObjectGuid; }
            }
            public void WaitOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        public class DjnShowHook
        {
            public static StyledNotification ShowHook(StyledNotification.Format format)
            {
                if (sDjnGuest != ObjectGuid.InvalidObjectGuid && format.mObject1 == sDjnGuest && format.mStyle == StyledNotification.NotificationStyle.kSystemMessage && ShortcutOn("djnotice"))
                {
                    sDjnGuest = ObjectGuid.InvalidObjectGuid;
                    PatchCounters()[kDjn + 1]++;
                    return null;  // EA's caller does not use it
                }
                if (sDjnWatch != ObjectGuid.InvalidObjectGuid && format.mObject1 == sDjnWatch && format.mStyle == StyledNotification.NotificationStyle.kSystemMessage) sDjnShown++;
                return ShowOrig(format);
            }
            public static StyledNotification ShowOrig(StyledNotification.Format format) { return null; }
        }

        // ---- alienbabyquiet ----------------------------------------------------------------------------------------------

        // The birth without a window, with EA's own steps: room at the father's = the baby is his, else it goes to the aliens (EA's answer "no").
        // It keeps the name that Genetics.MakeAlien gave it; EA takes that away only to ask the player for one.
        static void AbqdpfBirth(AlienUtils.MaleHaveBabyHome b)
        {
            Sim dad = b.Actor;
            b.mNewborns = new List<Sim>();
            Sims3.Gameplay.Gameflow.Singleton.DisableSave(b, "Gameplay/ActorSystems/Pregnancy:DisableSave");
            bool room = dad.Household.NumActorMembersCountingPregnancy < 8;  // EA's test, read once: hhcapadd (docs/3802) answers the first read with the full cap
            SimDescription baby = Genetics.MakeAlien(CASAgeGenderFlags.Baby, RandomUtil.CoinFlip() ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), 1f, false);
            baby.LastName = dad.LastName;
            Genetics.AssignTraits(baby, null, dad.SimDescription, false, dad.MoodManager.MoodValue, new Random());
            dad.Genealogy.AddChild(baby.Genealogy);
            SimDescription alien = SimDescription.Find(b.AlienParentID);
            if (alien != null && alien.Genealogy != null) alien.Genealogy.AddChild(baby.Genealogy);
            (room ? dad.Household : Household.AlienHousehold).Add(baby);
            Sim s = baby.Instantiate(Vector3.Empty);
            s.GreetSimOnLot(dad.LotCurrent);
            s.SetPosition(dad.Position);
            Pregnancy.TotallyHideBaby(s);
            b.mNewborns.Add(s);
        }

        public class AbqdpfHook
        {
            public void BornHook()
            {
                bool quiet = false;
                AlienUtils.MaleHaveBabyHome b = null;
                try
                {
                    b = (AlienUtils.MaleHaveBabyHome)(object)this;
                    Sim dad = b.Actor;
                    if (dad != null && dad.Household != null && !dad.Household.IsActive)  // not IsSelectable: that is false for a roommate of the played family too
                    {
                        quiet = ShortcutOn("alienbabyquiet");
                        int people, pets;
                        dad.Household.GetNumberOfSimsAndPets(true, out people, out pets);
                        if (!quiet && people < 8) PatchCounters()[kAbqdpf]++;  // EA asks only then
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { TgodpfError("alienbabyquiet", kAbqdpf, e); }
                if (!quiet) { BornOrig(); return; }
                try { AbqdpfBirth(b); PatchCounters()[kAbqdpf + 1]++; }
                catch (ResetException) { throw; }
                catch (Exception e) { TgodpfError("alienbabyquiet", kAbqdpf, e); throw; }  // as from EA's method: a second birth on top would be worse
            }
            public void BornOrig() { }
        }
    }
}
