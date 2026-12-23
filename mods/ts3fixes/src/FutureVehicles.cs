using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Hoverboards and jetpacks (docs/8400). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   hoverboardlotmode [71000-71002] a ride keeps the use mode of the board, so an NPC takes hover cars and taxis again
    //   jetpacksocialran  [71003-71005] a jetpack social that never took off counts no flight and stops nobody's skill gain
    //   skillgainqueued   [71006-71008] cancelling a waiting "Spar" or "Take Stairs to Top" stops no skill gain that is running
    //   jetpackspotmemo   [71009-71011] the jetpack menu remembers its search for room per flyer and target
    public static partial class Fixes
    {
        const int kFvhBoard = 71000, kFvhSocial = 71003, kFvhQueued = 71006, kFvhSpot = 71009;
        const BindingFlags kFvhAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FvhDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FvhTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FvhDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FvhHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void FvhVoidFn();
        static readonly FieldInfo sFvhAlways = typeof(Hoverboard).GetField("mUsingHoverboardAlways", kFvhAll), sFvhOnLot = typeof(Hoverboard).GetField("mUsingHoverboardOnLot", kFvhAll),
            sFvhRider = typeof(Hoverboard.RidingHoverboardPosture).GetField("mActor", kFvhAll), sFvhBoard = typeof(Hoverboard.RidingHoverboardPosture).GetField("mHoverboard", kFvhAll),
            sFvhResult = typeof(SocialInteraction).GetField("mResultCode", kFvhAll);
        static readonly Type sFvhSpar = typeof(MartialArts).GetNestedType("Spar", kFvhAll);
        static readonly MethodInfo sFvhSocialEnd = typeof(SocialInteractionA).GetMethod("Cleanup", kFvhAll);

        static void ApplyFutureVehicles()
        {
            Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sFvhWas.Clear(); };  // boards taken out in the game played before
            if (ShortcutOn("hoverboardlotmode") && FvhHave("hoverboardlotmode", sFvhAlways, "Hoverboard.mUsingHoverboardAlways") && FvhHave("hoverboardlotmode", sFvhOnLot, "Hoverboard.mUsingHoverboardOnLot")
                && FvhHave("hoverboardlotmode", sFvhRider, "RidingHoverboardPosture.mActor") && FvhHave("hoverboardlotmode", sFvhBoard, "RidingHoverboardPosture.mHoverboard"))
            {
                Patch(typeof(Hoverboard), "OnRemoveFromInventory", new Type[] { typeof(IGameObject), typeof(Inventory) }, typeof(FvhTakeHook), "TakeHook", "TakeOrig");
                Patch(typeof(Hoverboard.RidingHoverboardPosture), "CleanUpPosture", Type.EmptyTypes, typeof(FvhRideHook), "EndHook", "EndOrig");
            }
            if (ShortcutOn("jetpacksocialran") && FvhHave("jetpacksocialran", sFvhResult, "SocialInteraction.mResultCode") && FvhHave("jetpacksocialran", sFvhSocialEnd, "SocialInteractionA.Cleanup"))
            {
                Patch(typeof(Jetpack.JetPackKiss), "Cleanup", Type.EmptyTypes, typeof(FvhKissHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(Jetpack.JetPackSlowDance), "Cleanup", Type.EmptyTypes, typeof(FvhDanceHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(Jetpack.JetPackWoohoo), "Cleanup", Type.EmptyTypes, typeof(FvhWoohooHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(Jetpack.JetPackShowOffFlyingSkills), "Cleanup", Type.EmptyTypes, typeof(FvhTrickHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(Jetpack.FlyAroundWith), "Cleanup", Type.EmptyTypes, typeof(FvhFlyWithHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(Jetpack.PrankWhileFlying), "Cleanup", Type.EmptyTypes, typeof(FvhPrankHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(SocialCallback), "AfterFlyingWith", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(FvhAfterHook), "AfterHook", "AfterOrig");
            }
            if (ShortcutOn("skillgainqueued") && FvhHave("skillgainqueued", sFvhSpar, "MartialArts.Spar"))
            {
                Patch(sFvhSpar, "Cleanup", Type.EmptyTypes, typeof(FvhSparHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(EiffelTower.TakeElevatorToTop), "Cleanup", Type.EmptyTypes, typeof(FvhStairsHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("jetpackspotmemo"))
                Patch(typeof(Jetpack), "CheckSpaceForFlyAroundJig", new Type[] { typeof(Sim), typeof(Sim), typeof(SocialJig).MakeByRefType(), typeof(bool), typeof(bool) }, typeof(FvhSpotHook), "CheckHook", "CheckOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is "always" (no cars) the mode after the ride? was: the mode when the ride began. A board that EA gave to an NPC is "on lot":
        // an NPC cannot choose, so "always" on it can only be left over from an earlier ride.
        internal static bool FvhMode(bool was, bool onLot, bool player) { return was && (player || !onLot); }

        // Did a social with the jetpack take place? It ran, and both Sims met.
        internal static bool FvhFlew(bool started, bool met) { return started && met; }

        // May the last answer be used? Same place of the flyer and same place of the other Sim, not older than ten sim-minutes.
        internal static bool FvhSame(bool sameActorSpot, bool sameTargetSpot, float minutes) { return sameActorSpot && sameTargetSpot && minutes >= 0f && minutes < 10f; }

        // ---- hoverboardlotmode -------------------------------------------------------------------------------------------

        static readonly Dictionary<ulong, bool> sFvhWas = new Dictionary<ulong, bool>();  // board -> "always" when it left the inventory

        public class FvhTakeHook
        {
            public void TakeHook(IGameObject o, Inventory inv)
            {
                try { sFvhWas[((Hoverboard)(object)this).ObjectId.Value] = (bool)sFvhAlways.GetValue(this); }  // EA's own handler clears it next
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFvhBoard + 2]++; }
                TakeOrig(o, inv);
            }
            public void TakeOrig(IGameObject o, Inventory inv) { }
        }

        public class FvhRideHook
        {
            public void EndHook()
            {
                EndOrig();
                try
                {
                    Hoverboard b = sFvhBoard.GetValue(this) as Hoverboard;
                    Sim s = sFvhRider.GetValue(this) as Sim;
                    if (b == null || b.HasBeenDestroyed || s == null) return;
                    bool was, onLot = (bool)sFvhOnLot.GetValue(b), player = s.IsSelectable;
                    if (!sFvhWas.TryGetValue(b.ObjectId.Value, out was)) was = !onLot;  // the ride began before a load
                    sFvhWas.Remove(b.ObjectId.Value);
                    if (FvhMode(was, onLot, player) || !(bool)sFvhAlways.GetValue(b) || !FvhTry("hoverboardlotmode", kFvhBoard)) return;
                    b.UsingHoverboardAlways = false;
                    FvhDone(!(bool)sFvhAlways.GetValue(b), kFvhBoard);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFvhBoard + 2]++; }
            }
            public void EndOrig() { }
        }

        // ---- jetpacksocialran --------------------------------------------------------------------------------------------

        // True: the social never took off, and what is left of its end (EA's base class) has been done here.
        static bool FvhNeverFlew(object self)
        {
            SocialInteractionA i = (SocialInteractionA)self;
            try
            {
                bool started = i.InteractionStartedAt.Ticks != 0;
                if (FvhFlew(started, sFvhResult.GetValue(i).ToString() == "Succeeded") || !FvhTry("jetpacksocialran", kFvhSocial)) return false;
                if (started)
                {
                    if (i.Actor != null && !i.Actor.HasBeenDestroyed) Animation.ForceAnimation(i.Actor.ObjectId, false);
                    if (i.Target != null && !i.Target.HasBeenDestroyed) Animation.ForceAnimation(i.Target.ObjectId, false);
                }
                FvhDone(true, kFvhSocial);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFvhSocial + 2]++; return false; }
            ((FvhVoidFn)Bind(typeof(FvhVoidFn), i, sFvhSocialEnd))();
            return true;
        }

        public class FvhKissHook
        {
            public void CleanupHook() { if (!FvhNeverFlew(this)) CleanupOrig(); }
            public void CleanupOrig() { }
        }

        public class FvhDanceHook
        {
            public void CleanupHook() { if (!FvhNeverFlew(this)) CleanupOrig(); }
            public void CleanupOrig() { }
        }

        public class FvhWoohooHook
        {
            public void CleanupHook() { if (!FvhNeverFlew(this)) CleanupOrig(); }
            public void CleanupOrig() { }
        }

        public class FvhTrickHook
        {
            public void CleanupHook() { if (!FvhNeverFlew(this)) CleanupOrig(); }
            public void CleanupOrig() { }
        }

        public class FvhFlyWithHook
        {
            public void CleanupHook() { if (!FvhNeverFlew(this)) CleanupOrig(); }
            public void CleanupOrig() { }
        }

        public class FvhPrankHook
        {
            public void CleanupHook() { if (!FvhNeverFlew(this)) CleanupOrig(); }
            public void CleanupOrig() { }
        }

        // "Fly Around With" counts the flight here and again in its Cleanup: once is right, and the Cleanup also runs for a flight cut short.
        public class FvhAfterHook
        {
            public static void AfterHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                FutureSkill f = null;
                int n = 0;
                try
                {
                    f = actor.SkillManager.AddElement(SkillNames.Future) as FutureSkill;
                    if (f != null) n = f.JetPackTravel;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFvhSocial + 2]++; }
                AfterOrig(actor, target, interaction, topic, i);
                try
                {
                    if (f == null || f.JetPackTravel <= n || !(i is Jetpack.FlyAroundWith) || !FvhTry("jetpacksocialran", kFvhSocial)) return;
                    f.JetPackTravel = n;
                    FvhDone(f.JetPackTravel == n, kFvhSocial);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFvhSocial + 2]++; }
            }
            public static void AfterOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- skillgainqueued ---------------------------------------------------------------------------------------------

        // True: this order never began, so only the end of EA's base class has been run.
        static bool FvhNeverBegan(object self, bool mine, Type cls)
        {
            InteractionInstance i = (InteractionInstance)self;
            MethodInfo end = null;
            try
            {
                if (!mine || i.InteractionStartedAt.Ticks != 0 || !FvhTry("skillgainqueued", kFvhQueued)) return false;
                end = cls.BaseType.GetMethod("Cleanup", kFvhAll);
                FvhDone(end != null, kFvhQueued);
                if (end == null) return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFvhQueued + 2]++; return false; }
            ((FvhVoidFn)Bind(typeof(FvhVoidFn), i, end))();
            return true;
        }

        public class FvhSparHook
        {
            public void CleanupHook() { if (!FvhNeverBegan(this, true, sFvhSpar)) CleanupOrig(); }
            public void CleanupOrig() { }
        }

        public class FvhStairsHook
        {
            // the elevator version shares its bill with the group in Cleanup, so only the stairs are taken
            public void CleanupHook()
            {
                object self = this;
                if (!FvhNeverBegan(self, ((InteractionInstance)self).InteractionDefinition is EiffelTower.TakeElevatorToTop.StairsDefinition, typeof(EiffelTower.TakeElevatorToTop))) CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- jetpackspotmemo ---------------------------------------------------------------------------------------------

        class FvhSpot { public Vector3 Me, Other; public bool Room; public DateAndTime At; }
        static readonly Dictionary<ulong, FvhSpot> sFvhSpots = new Dictionary<ulong, FvhSpot>();  // one per flyer
        static readonly Vector3 kFvhNowhere = new Vector3(-9999f, -9999f, -9999f);

        public class FvhSpotHook
        {
            public static bool CheckHook(Sim a, Sim t, ref SocialJig jig, bool quiet, bool testOnly)
            {
                if (!testOnly || !quiet || a == null || t == null) return CheckOrig(a, t, ref jig, quiet, testOnly);
                FvhSpot m = null;
                bool on = false;
                try
                {
                    ulong id = a.ObjectId.Value;
                    bool known = sFvhSpots.TryGetValue(id, out m) && FvhSame(m.Me == a.Position, m.Other == t.Position, SimClock.ElapsedTime(TimeUnit.Minutes, m.At));
                    bool eaSearches = a.Position != Jetpack.mJigStartLocation;
                    // EA keeps one answer for the whole town and looks only at the flyer's place, but searches around the other Sim
                    on = known == eaSearches ? FvhTry("jetpackspotmemo", kFvhSpot) : ShortcutOn("jetpackspotmemo");
                    if (on && known)
                    {
                        if (eaSearches) FvhDone(true, kFvhSpot);
                        return m.Room;
                    }
                    if (on && !eaSearches) { Jetpack.mJigStartLocation = kFvhNowhere; FvhDone(true, kFvhSpot); }  // EA's answer is for another Sim: search
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFvhSpot + 2]++; }
                bool r = CheckOrig(a, t, ref jig, quiet, testOnly);
                try
                {
                    if (m == null)
                    {
                        if (sFvhSpots.Count > 200) sFvhSpots.Clear();
                        sFvhSpots[a.ObjectId.Value] = m = new FvhSpot();
                    }
                    m.Me = a.Position; m.Other = t.Position; m.Room = r; m.At = SimClock.CurrentTime();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFvhSpot + 2]++; }
                return r;
            }
            public static bool CheckOrig(Sim a, Sim t, ref SocialJig jig, bool quiet, bool testOnly) { return false; }
        }
    }
}
