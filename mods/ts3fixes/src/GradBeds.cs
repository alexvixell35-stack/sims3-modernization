using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Six small bugs of things that go on after they are over (docs/12287). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   murphyhalffree     [116223-116225] ON  a bed half claimed by a Sim who turned away is free again
    //   gradguestgone      [116226-116228] ON  a graduation guest who left, or whom the player plays, isn't ordered home at the end
    //   gradsoundonce      [116229-116231] ON  the annex has its background sounds once, not once more per ceremony
    //   movekeeproommates  [116232-116234] OFF the roommates go when the move is confirmed, not when its window opens
    //   harpcolouralarm    [116235-116237] ON  the laser harp's colour alarm ends with the lasers
    //   selfregcancel      [116238-116240] ON  a clicked away "Register as Self-Employed" sends nobody to the city hall
    public static partial class Fixes
    {
        const int kGrbBed = 116223, kGrbGuest = 116226, kGrbSound = 116229, kGrbMove = 116232, kGrbHarp = 116235, kGrbReg = 116238;
        const BindingFlags kGrbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sGrbRelax = typeof(Bed).Assembly.GetType("Sims3.Gameplay.Objects.Beds.EnterRelaxing");
        static readonly Type sGrbSleep = typeof(Bed).Assembly.GetType("Sims3.Gameplay.Objects.Beds.EnterSleeping");
        static readonly FieldInfo sGrbGuests = typeof(Annex).GetField("mLocalVisitors", kGrbAll);
        static readonly FieldInfo sGrbSoundOf = typeof(AmbientSoundObject).GetField("mSound", kGrbAll);
        static readonly FieldInfo sGrbSource = typeof(GameEntryMovingModel).GetField("mSourceSimList", kGrbAll);
        static readonly FieldInfo sGrbAlarm = typeof(LaserHarp).GetField("mColorChangeAlarm", kGrbAll);
        static readonly Type sGrbCall = typeof(Phone).GetNestedType("CallRegisterAsSelfEmployed", kGrbAll);

        static bool GrbTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static bool GrbHave(string sw, object what, string name)
        {
            if (what != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplyGradBeds()
        {
            if (ShortcutOn("murphyhalffree") && GrbHave("murphyhalffree", sGrbRelax, "EnterRelaxing") && GrbHave("murphyhalffree", sGrbSleep, "EnterSleeping"))
            {
                Patch(sGrbRelax, "Run", Type.EmptyTypes, typeof(GrbRelaxHook), "RelaxHook", "RelaxOrig");
                Patch(sGrbSleep, "Run", Type.EmptyTypes, typeof(GrbSleepHook), "SleepHook", "SleepOrig");
            }
            if (ShortcutOn("gradguestgone") && GrbHave("gradguestgone", sGrbGuests, "Annex.mLocalVisitors"))
                Patch(typeof(Annex), "CleanUpGraduationCeremony", Type.EmptyTypes, typeof(GrbGuestHook), "GuestHook", "GuestOrig");
            if (ShortcutOn("gradsoundonce") && GrbHave("gradsoundonce", sGrbSoundOf, "AmbientSoundObject.mSound"))
                Patch(typeof(Annex), "AddAmbientSounds", new Type[] { typeof(string[]) }, typeof(GrbSoundHook), "SoundHook", "SoundOrig");
            if (ShortcutOn("movekeeproommates") && GrbHave("movekeeproommates", sGrbSource, "GameEntryMovingModel.mSourceSimList"))
            {
                Patch(typeof(RoommateManager), "StopAcceptingRoommates", new Type[] { typeof(bool) }, typeof(GrbKickHook), "KickHook", "KickOrig");
                Patch(typeof(MovingDialog), "Show", new Type[] { typeof(IMovingModel) }, typeof(GrbShowHook), "ShowHook", "ShowOrig");
                Patch(typeof(GameplayMovingModel), "Reset", Type.EmptyTypes, typeof(GrbModelHook), "ResetHook", "ResetOrig");
                Patch(typeof(GameplayMovingModel), "Apply", Type.EmptyTypes, typeof(GrbModelHook), "ConfirmHook", "ConfirmOrig");
                World.OnWorldLoadFinishedEventHandler -= GrbWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += GrbWorldLoaded;
            }
            if (ShortcutOn("harpcolouralarm") && GrbHave("harpcolouralarm", sGrbAlarm, "LaserHarp.mColorChangeAlarm"))
                Patch(typeof(LaserHarp), "StopLasers", new Type[] { typeof(VisualEffect.TransitionType) }, typeof(GrbHarpHook), "StopHook", "StopOrig");
            if (ShortcutOn("selfregcancel"))
            {
                ApplyPlayerClick();
                if (GrbHave("selfregcancel", sGrbCall, "Phone.CallRegisterAsSelfEmployed"))
                    Patch(sGrbCall, "OnPhoneFinished", Type.EmptyTypes, typeof(GrbPhoneHook), "PhoneHook", "PhoneOrig");
                Patch(typeof(Computer.RegisterAsSelfEmployedComputer), "Run", Type.EmptyTypes, typeof(GrbComputerHook), "RunHook", "RunOrig");
                Patch(typeof(RegisterAsSelfEmployedNewspaper), "DoFindJob", new Type[] { typeof(bool) }, typeof(GrbPaperHook), "PaperHook", "PaperOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this half claimed for nothing? The order came to nothing, the half is marked with its Sim, and he isn't in or on this bed.
        internal static bool GrbClaimLeft(bool done, bool marked, bool onBed) { return !done && marked && !onBed; }

        // Does EA's "go home" still belong to this guest? He is at the annex or has an order there, and nobody plays him.
        internal static bool GrbSendHome(bool played, bool here, bool coming) { return !played && (here || coming); }

        // ---- murphyhalffree ------------------------------------------------------------------------------------------------
        // Route claims the half when the Sim stands at the bed. Two ends of Run right behind it leave without a posture, and only the
        // posture gives the half back.

        // Postures lie on top of each other: whatever he does on the bed, one of them is the bed's.
        static bool GrbOnBed(Sim s, Bed bed)
        {
            for (Posture p = s.Posture; p != null; p = p.PreviousPosture) if (p.Container == bed) return true;
            return false;
        }

        static void GrbFreeHalf(object order, bool done)
        {
            if (done) return;
            try
            {
                InteractionInstance me = order as InteractionInstance;
                Bed bed = me.Target as Bed;
                Sim s = me.InstanceActor;
                if (bed == null || bed.HasBeenDestroyed || s == null || s.HasBeenDestroyed || bed.PartComp == null) return;
                BedData half = bed.GetPartContaining(s);
                if (!GrbClaimLeft(done, half != null, GrbOnBed(s, bed)) || !GrbTry("murphyhalffree", kGrbBed)) return;
                bed.SetContainedObject(half, null);
                PatchCounters()[kGrbBed + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGrbBed + 2]++; }
        }

        public class GrbRelaxHook
        {
            public bool RelaxHook()
            {
                bool done = RelaxOrig();
                GrbFreeHalf(this, done);
                return done;
            }
            public bool RelaxOrig() { return false; }
        }

        public class GrbSleepHook
        {
            public bool SleepHook()
            {
                bool done = SleepOrig();
                GrbFreeHalf(this, done);
                return done;
            }
            public bool SleepOrig() { return false; }
        }

        // ---- gradguestgone -------------------------------------------------------------------------------------------------
        // EA orders everybody on the guest list home and then empties the list. Who isn't concerned is taken off it first.

        static bool GrbComing(Sim s, Annex annex)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && i.Target != null && (i.Target == annex || i.Target == annex.RabbitHoleProxy)) return true;
            return false;
        }

        public class GrbGuestHook
        {
            public void GuestHook()
            {
                try
                {
                    Annex annex = (object)this as Annex;
                    List<SimDescription> guests = (List<SimDescription>)sGrbGuests.GetValue(annex);
                    Lot here = annex.RabbitHoleProxy == null ? annex.LotCurrent : annex.RabbitHoleProxy.LotCurrent;
                    for (int k = guests.Count - 1; k >= 0; k--)
                    {
                        Sim s = guests[k] == null ? null : guests[k].CreatedSim;
                        if (s == null || s.InteractionQueue == null || s.LotHome == null) continue;  // EA orders none of these home
                        if (GrbSendHome(s.IsSelectable, s.LotCurrent == here, GrbComing(s, annex)) || !GrbTry("gradguestgone", kGrbGuest)) continue;
                        guests.RemoveAt(k);
                        PatchCounters()[kGrbGuest + 1]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGrbGuest + 2]++; }
                GuestOrig();
            }
            public void GuestOrig() { }
        }

        // ---- gradsoundonce ---------------------------------------------------------------------------------------------------
        // Every caller means "these sounds now", none means "these too". EA's ServoBotArena clears the list first, so does this.

        static bool GrbPlaying(List<AmbientSoundObject> list)
        {
            foreach (AmbientSoundObject a in list)
            {
                ObjectSound s = (ObjectSound)sGrbSoundOf.GetValue(a);
                if (s != null && s.IsPlaying()) return true;
            }
            return false;
        }

        public class GrbSoundHook
        {
            public void SoundHook(string[] soundNames)
            {
                bool play = false, cleared = false;
                Annex annex = (object)this as Annex;
                try
                {
                    if (annex.AmbientSounds.Count > 0 && GrbTry("gradsoundonce", kGrbSound))
                    {
                        play = GrbPlaying(annex.AmbientSounds);  // a played Sim is inside and hears them
                        annex.ClearAmbientSounds(annex);
                        cleared = true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGrbSound + 2]++; }
                SoundOrig(soundNames);
                if (!cleared) return;
                try
                {
                    if (play) foreach (AmbientSoundObject a in annex.AmbientSounds) a.StartSound();
                    PatchCounters()[kGrbSound + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGrbSound + 2]++; }
            }
            public void SoundOrig(string[] soundNames) { }
        }

        // ---- movekeeproommates -----------------------------------------------------------------------------------------------
        // After the player's yes the computer and the phone send the roommates away and then open the window. Here the sending away waits
        // for the confirmed move. Until then the window shows the household without them, as in EA's game.

        static bool sGrbNow;  // the confirmed move sends them away: this call isn't held (the move order is still running)
        static ulong sGrbHeldFor;  // the Sim whose order asked, between EA's two calls
        static GameplayMovingModel sGrbModel;  // the open window's model, while its roommates are still there

        static void GrbWorldLoaded(object sender, EventArgs e) { sGrbNow = false; sGrbHeldFor = 0; sGrbModel = null; }

        // The Sim whose move order calls this now, or null: other callers (the service is ended, the way home from university) keep EA's way.
        static Sim GrbMover()
        {
            Sim s = GameObject.GetObject<Sim>(Simulator.CurrentTask);
            InteractionInstance i = s == null || s.InteractionQueue == null ? null : s.CurrentInteraction;
            return i is Computer.Move || i is Phone.CallToMove ? s : null;
        }

        static void GrbWithout(GameplayMovingModel m)
        {
            Dictionary<ISimDescription, bool> list = (Dictionary<ISimDescription, bool>)sGrbSource.GetValue(m);
            List<ISimDescription> mates = new List<ISimDescription>();
            foreach (ISimDescription d in list.Keys) if (Household.RoommateManager.IsNPCRoommate(d.SimDescriptionId)) mates.Add(d);
            foreach (ISimDescription d in mates) list.Remove(d);
        }

        public class GrbKickHook
        {
            public void KickHook(bool kickExistingRoommates)
            {
                try
                {
                    Sim s = kickExistingRoommates ? GrbMover() : null;
                    if (s != null && !sGrbNow && GrbTry("movekeeproommates", kGrbMove)) { sGrbHeldFor = s.SimDescription.SimDescriptionId; return; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGrbMove + 2]++; }
                KickOrig(kickExistingRoommates);
            }
            public void KickOrig(bool kickExistingRoommates) { }
        }

        public class GrbShowHook
        {
            public static bool ShowHook(IMovingModel model)
            {
                ulong held = sGrbHeldFor;
                sGrbHeldFor = 0;
                GameplayMovingModel m = null;
                if (held != 0)
                {
                    try
                    {
                        Sim s = GrbMover();
                        if (s != null && s.SimDescription.SimDescriptionId == held)
                        {
                            m = model as GameplayMovingModel;
                            sGrbModel = m;
                            if (m != null) GrbWithout(m);
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kGrbMove + 2]++; }
                }
                try { return ShowOrig(model); }
                finally
                {
                    if (m != null)
                    {
                        if (sGrbModel == m) PatchCounters()[kGrbMove + 1]++;  // no move: the roommates stay
                        sGrbModel = null;
                    }
                }
            }
            public static bool ShowOrig(IMovingModel model) { return false; }
        }

        public class GrbModelHook
        {
            public void ResetHook()
            {
                ResetOrig();
                GameplayMovingModel m = (object)this as GameplayMovingModel;
                if (m != sGrbModel) return;
                try { GrbWithout(m); }  // EA lists the household anew
                catch (Exception) { PatchCounters()[kGrbMove + 2]++; }
            }
            public void ResetOrig() { }

            public void ConfirmHook()
            {
                if ((object)this as GameplayMovingModel == sGrbModel && sGrbModel != null)
                {
                    sGrbModel = null;
                    sGrbNow = true;
                    try { Household.RoommateManager.StopAcceptingRoommates(true); }  // the move is confirmed: EA's step, now
                    finally { sGrbNow = false; }
                }
                ConfirmOrig();
            }
            public void ConfirmOrig() { }
        }

        // ---- harpcolouralarm -------------------------------------------------------------------------------------------------
        // EA removes the alarm when there is none ("==" for "!="). StartLasers makes a new one when random colours are chosen.

        public class GrbHarpHook
        {
            public void StopHook(VisualEffect.TransitionType vfxTransitionType)
            {
                StopOrig(vfxTransitionType);
                try
                {
                    LaserHarp harp = (object)this as LaserHarp;
                    AlarmHandle h = (AlarmHandle)sGrbAlarm.GetValue(harp);
                    if (h == AlarmHandle.kInvalidHandle || !GrbTry("harpcolouralarm", kGrbHarp)) return;
                    harp.RemoveAlarm(h);
                    sGrbAlarm.SetValue(harp, AlarmHandle.kInvalidHandle);
                    PatchCounters()[kGrbHarp + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGrbHarp + 2]++; }
            }
            public void StopOrig(VisualEffect.TransitionType vfxTransitionType) { }
        }

        // ---- selfregcancel ---------------------------------------------------------------------------------------------------
        // Phone, computer and newspaper put the visit to the city hall behind themselves without looking whether they were cancelled.
        // Only the player's own click counts (PlayerClick.cs): what EA interrupts goes on afterwards, as before.

        static void GrbDropVisit(object order)
        {
            try
            {
                InteractionInstance me = order as InteractionInstance;
                Sim s = me.InstanceActor;
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || !PlcByPlayer(me)) return;
                InteractionInstance visit = null;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                    if (i is CityHall.RegisterAsSelfEmployed && i.GroupId == me.GroupId && !s.InteractionQueue.IsRunning(i, true)) visit = i;
                if (visit == null || !GrbTry("selfregcancel", kGrbReg)) return;
                if (s.InteractionQueue.CancelInteraction(visit.Id, ExitReason.CanceledByScript)) PatchCounters()[kGrbReg + 1]++;
                else PatchCounters()[kGrbReg + 2]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGrbReg + 2]++; }
        }

        public class GrbPhoneHook
        {
            public void PhoneHook() { PhoneOrig(); GrbDropVisit(this); }
            public void PhoneOrig() { }
        }

        public class GrbComputerHook
        {
            public bool RunHook() { bool r = RunOrig(); GrbDropVisit(this); return r; }
            public bool RunOrig() { return false; }
        }

        public class GrbPaperHook
        {
            public bool PaperHook(bool bFromInventory) { bool r = PaperOrig(bFromInventory); GrbDropVisit(this); return r; }
            public bool PaperOrig(bool bFromInventory) { return false; }
        }
    }
}
