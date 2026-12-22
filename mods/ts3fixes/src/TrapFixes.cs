using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Door;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // Tomb traps, floor switches, statues and doors (docs/7602), each fix with its own switch, all ON by default (EA bug fixes, one
    // saving). Every Sim (docs/1024). No puzzle gets easier: triggers, locks and solutions stay. All causes [verified, decompiled].
    //   torchedshared: BuffTorched is one object for every Sim, and keeps "was singed" and the panic broadcaster in fields. A second
    //     burning Sim overwrites them: the first broadcaster never ends. Now each Sim has its own. A load drops the ones left in saves.
    //   traploadkeep: TombTrap.RefreshState goes to the previous state and back to refresh itself, with every side effect, at each load:
    //     the alarm that ends a timed burst goes, the trigger is sent again, a disarmed trap fires. Now only what a refresh needs.
    //   hiddenswitchcount: a floor switch that is still hidden counts the statues moved on it, but not off it, and then counts as pressed when it
    //     appears: no trigger, puzzle stuck. Now a hidden switch counts nothing; EA's OnShow looks for the statue on top.
    //   switchresetnear: FloorSwitch.ResetSwitchState counts every statue within 1.2 m. Now, as everywhere else in EA's code, within 0.8 m and
    //     only statues that can press a switch.
    //   shelldoorsting: an open tomb entrance plays its "mystery" sting at every load. Now only when it opens.
    //   statuehoveronce: hovering over a movable statue tests push and pull on every mouse event, and each test creates and destroys an
    //     object. Now the answer is kept for one Sim minute while statue, side and Sim are where they were.
    // Counters: would / fixed / errors each: [65040-65042] torchedshared, [65043-65045] traploadkeep, [65046-65048]
    // hiddenswitchcount, [65049-65051] switchresetnear, [65052-65054] shelldoorsting, [65055-65057] statuehoveronce. 65058-65069 spare.
    public static partial class Fixes
    {
        const int kWtpTorch = 65040, kWtpLoad = 65043, kWtpHidden = 65046, kWtpNear = 65049, kWtpDoor = 65052, kWtpHover = 65055;
        const BindingFlags kWtpAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void WtpFn();

        static void ApplyTrapFixes()
        {
            Type[] bb = { typeof(BuffManager), typeof(BuffInstance) };
            if (ShortcutOn("torchedshared"))
            {
                if (sWtpSinged == null || sWtpPanic == null) AppliedLog().Add("torchedshared: BuffTorched's fields not found, EA's code stays");
                else
                {
                    Patch(typeof(BuffTorched), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(WtpTorchHook), "AddHook", "AddOrig");
                    Patch(typeof(BuffTorched), "OnTimeout", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(Buff.OnTimeoutReasons) }, typeof(WtpTorchHook), "TimeHook", "TimeOrig");
                    Patch(typeof(BuffTorched), "OnRemoval", bb, typeof(WtpTorchHook), "EndHook", "EndOrig");
                    World.OnWorldLoadFinishedEventHandler -= WtpWorldLoaded;
                    World.OnWorldLoadFinishedEventHandler += WtpWorldLoaded;
                }
            }
            if (ShortcutOn("traploadkeep"))
            {
                if (sWtpState == null || sWtpType == null) AppliedLog().Add("traploadkeep: TombTrap's fields not found, EA's code stays");
                else Patch(typeof(TombTrap), "RefreshState", Type.EmptyTypes, typeof(WtpLoadHook), "RefreshHook", "RefreshOrig");
            }
            if (ShortcutOn("hiddenswitchcount") || ShortcutOn("switchresetnear"))
            {
                if (sWtpPresses == null || sWtpVisible == null || sWtpAble == null) AppliedLog().Add("hiddenswitchcount / switchresetnear: FloorSwitch's fields not found, EA's code stays");
                else
                {
                    if (ShortcutOn("hiddenswitchcount"))
                    {
                        Patch(typeof(FloorSwitch), "PushSwitch", new Type[] { typeof(Sim) }, typeof(WtpSwitchHook), "PushHook", "PushOrig");
                        Patch(typeof(FloorSwitch), "OnShow", Type.EmptyTypes, typeof(WtpSwitchHook), "ShowHook", "ShowOrig");
                    }
                    if (ShortcutOn("switchresetnear")) Patch(typeof(FloorSwitch), "ResetSwitchState", Type.EmptyTypes, typeof(WtpResetHook), "ResetHook", "ResetOrig");
                }
            }
            if (ShortcutOn("shelldoorsting"))
            {
                if (sWtpOpened == null) AppliedLog().Add("shelldoorsting: ShellDoor.mHasBeenOpened not found, EA's code stays");
                else
                {
                    Patch(typeof(NonAnimatedDoor), "OnStartup", Type.EmptyTypes, typeof(WtpStartHook), "StartHook", "StartOrig");
                    Patch(typeof(ShellDoor), "OnOpen", Type.EmptyTypes, typeof(WtpOpenHook), "OpenHook", "OpenOrig");
                }
            }
            if (ShortcutOn("statuehoveronce")) Patch(typeof(PushableStatue), "TestInteraction", null, typeof(WtpHoverHook), "TestHook", "TestOrig");
        }

        static void WtpCount(string sw, int slot) { PatchCounters()[ShortcutOn(sw) ? slot + 1 : slot]++; }

        // EA's private void method of this name on this object, that class's own body
        static WtpFn WtpDo(object o, Type t, string name) { return (WtpFn)Bind(typeof(WtpFn), o, t.GetMethod(name, kWtpAny | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null)); }

        // ---- torchedshared ----

        static readonly FieldInfo sWtpSinged = typeof(BuffTorched).GetField("mHadSingedBuff", kWtpAny), sWtpPanic = typeof(BuffTorched).GetField("mPanicReactionBroadcaster", kWtpAny),
            sWtpLotData = typeof(Lot).GetField("mSavedData", kWtpAny);
        class WtpFire { public bool Singed; public ReactionBroadcaster Panic; }
        static readonly Dictionary<Sim, WtpFire> sWtpFires = new Dictionary<Sim, WtpFire>();

        static void WtpWorldLoaded(object sender, EventArgs e)
        {
            sWtpFires.Clear();
            try { if (ShortcutOn("torchedshared")) WtpDropPanic(null); } catch (Exception) { PatchCounters()[kWtpTorch + 2]++; }
        }

        // The panic broadcasters of BuffTorched on every lot: of this Sim, or (null) of Sims who do not burn. Returns how many ended.
        static int WtpDropPanic(Sim of)
        {
            if (sWtpLotData == null) return 0;
            List<ReactionBroadcaster> drop = new List<ReactionBroadcaster>();
            foreach (Lot lot in LotManager.AllLots)
            {
                object data = lot == null ? null : sWtpLotData.GetValue(lot);
                IList all = data == null ? null : data.GetType().GetField("mReactions", kWtpAny).GetValue(data) as IList;
                if (all == null) continue;
                foreach (object o in all)
                {
                    ReactionBroadcaster b = o as ReactionBroadcaster;
                    if (b == null || b.OnEnterCallback == null || b.OnEnterCallback.Method == null || b.OnEnterCallback.Method.DeclaringType != typeof(BuffTorched)) continue;
                    Sim s = b.BroadcastingObject as Sim;
                    if (of != null ? s == of : s == null || s.HasBeenDestroyed || s.BuffManager == null || !s.BuffManager.HasElement(BuffNames.Torched)) drop.Add(b);
                }
            }
            foreach (ReactionBroadcaster b in drop) { b.Dispose(); if (of == null) PatchCounters()[kWtpTorch + 1]++; }
            return drop.Count;
        }

        public class WtpTorchHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                AddOrig(bm, bi, travelReaddition);
                try
                {
                    object self = this;
                    Sim s = bm.Actor;
                    WtpFire f;
                    bool second = false;
                    foreach (Sim o in sWtpFires.Keys) if (o != s) second = true;
                    if (second) WtpCount("torchedshared", kWtpTorch);
                    if (sWtpFires.TryGetValue(s, out f) && f.Panic != null) f.Panic.Dispose();
                    f = new WtpFire();
                    f.Singed = (bool)sWtpSinged.GetValue(self);
                    if (ShortcutOn("torchedshared"))
                    {
                        f.Panic = (ReactionBroadcaster)sWtpPanic.GetValue(self);
                        sWtpPanic.SetValue(self, null);
                    }
                    sWtpFires[s] = f;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtpTorch + 2]++; }
            }
            public void TimeHook(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason)
            {
                WtpFire f;
                if (ShortcutOn("torchedshared")) sWtpSinged.SetValue((object)this, sWtpFires.TryGetValue(bm.Actor, out f) && f.Singed);
                TimeOrig(bm, bi, reason);
            }
            public void EndHook(BuffManager bm, BuffInstance bi)
            {
                WtpFire f;
                Sim s = bm.Actor;
                bool known = sWtpFires.TryGetValue(s, out f);
                sWtpFires.Remove(s);
                if (ShortcutOn("torchedshared")) sWtpPanic.SetValue((object)this, known ? f.Panic : null);  // EA ends the one in the field
                EndOrig(bm, bi);
                try { if (!known && ShortcutOn("torchedshared")) WtpDropPanic(s); }  // he was on fire when the game was saved
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtpTorch + 2]++; }
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }
            public void TimeOrig(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason) { }
            public void EndOrig(BuffManager bm, BuffInstance bi) { }
        }

        // ---- traploadkeep ----

        const int kWtpArmedHidden = 1, kWtpArmedVisible = 2, kWtpFiring = 3;  // TombTrap.TrapState
        static readonly FieldInfo sWtpState = typeof(TombTrap).GetField("mTrapState", kWtpAny), sWtpPrev = typeof(TombTrap).GetField("mPreviousTrapState", kWtpAny),
            sWtpType = typeof(TombTrap).GetField("mTrapType", kWtpAny);

        // Pure: does a trap in this state watch for Sims on it?
        internal static bool WtpWatches(int state, bool noType) { return state == kWtpFiring || ((state == kWtpArmedHidden || state == kWtpArmedVisible) && !noType); }

        public class WtpLoadHook
        {
            public void RefreshHook()
            {
                object self = this;
                try
                {
                    int state = Convert.ToInt32(sWtpState.GetValue(self)), prev = Convert.ToInt32(sWtpPrev.GetValue(self));
                    if (state != prev && (state == kWtpFiring || prev == kWtpFiring)) WtpCount("traploadkeep", kWtpLoad);  // EA fires here
                    if (ShortcutOn("traploadkeep"))
                    {
                        // what a refresh needs: the volume callback, the look and the constant effect with its alarm; the alarm that ends a burst stays
                        WtpDo(self, typeof(TombTrap), "CleanupBroadcaster")();
                        WtpDo(self, typeof(TombTrap), "UpdateVisualState")();
                        if (WtpWatches(state, Convert.ToInt32(sWtpType.GetValue(self)) == 0)) WtpDo(self, typeof(TombTrap), "SetupBroadcaster")();
                        WtpDo(self, typeof(TombTrap), "EndFiringConstantly")();
                        if (state == kWtpFiring) WtpDo(self, typeof(TombTrap), "BeginFiringConstantly")();
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtpLoad + 2]++; }
                RefreshOrig();
            }
            public void RefreshOrig() { }
        }

        // ---- hiddenswitchcount, switchresetnear ----

        static readonly FieldInfo sWtpPresses = typeof(FloorSwitch).GetField("mNumPresses", kWtpAny), sWtpVisible = typeof(HideableTombObject).GetField("mIsVisible", kWtpAny),
            sWtpAble = typeof(PushableStatue).GetField("mAbleToActivateSwitch", kWtpAny);

        public class WtpSwitchHook
        {
            public bool PushHook(Sim sim)
            {
                object self = this;
                if (!(bool)sWtpVisible.GetValue(self))
                {
                    WtpCount("hiddenswitchcount", kWtpHidden);
                    if (ShortcutOn("hiddenswitchcount")) return false;
                }
                return PushOrig(sim);
            }
            public void ShowHook()
            {
                // it was hidden until now, so nothing has pressed it: a count from an older save would keep it "pressed"
                if (ShortcutOn("hiddenswitchcount")) sWtpPresses.SetValue((object)this, 0);
                ShowOrig();
            }
            public bool PushOrig(Sim sim) { return false; }
            public void ShowOrig() { }
        }

        // Pure: is a statue at this squared distance on the switch? (PushableStatue.kSearchRadiusFloorSwitch, 0.8 m)
        internal static bool WtpOnSwitch(float distanceSquared) { return distanceSquared < 0.64f; }

        public class WtpResetHook
        {
            public void ResetHook()
            {
                FloorSwitch f = (FloorSwitch)(object)this;
                try
                {
                    List<PushableStatue> on = new List<PushableStatue>();
                    int ea = 0;
                    foreach (PushableStatue p in Queries.GetObjects<PushableStatue>(f.Position, 1.2f))
                    {
                        ea++;
                        if (WtpOnSwitch((p.Position - f.Position).LengthSqr()) && (bool)sWtpAble.GetValue(p)) on.Add(p);
                    }
                    if (on.Count != ea)
                    {
                        WtpCount("switchresetnear", kWtpNear);
                        if (ShortcutOn("switchresetnear"))
                        {
                            WtpDo(f, typeof(FloorSwitch), "StopEffects")();
                            sWtpPresses.SetValue(f, 0);
                            foreach (PushableStatue p in on) f.PushSwitch();
                            return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtpNear + 2]++; }
                ResetOrig();
            }
            public void ResetOrig() { }
        }

        // ---- shelldoorsting ----

        static readonly FieldInfo sWtpOpened = typeof(ShellDoor).GetField("mHasBeenOpened", kWtpAny);
        static object sWtpStarting;  // the door whose OnStartup runs

        public class WtpStartHook
        {
            public void StartHook()
            {
                object was = sWtpStarting;
                sWtpStarting = this;
                try { StartOrig(); }
                finally { sWtpStarting = was; }
            }
            public void StartOrig() { }
        }

        public class WtpOpenHook
        {
            public void OpenHook()
            {
                object self = this;
                if (ReferenceEquals(sWtpStarting, self))
                {
                    WtpCount("shelldoorsting", kWtpDoor);
                    if (ShortcutOn("shelldoorsting"))
                    {
                        WtpDo(self, typeof(NonAnimatedDoor), "OnOpen")();
                        ShellDoor d = (ShellDoor)self;
                        d.DisableFootprint(ResourceUtils.HashString32("shellDoor_ftpShape"));
                        d.EnableFootprint(ResourceUtils.HashString32("shellDoor_ftpShape_pathing"));
                        sWtpOpened.SetValue(self, true);
                        return;
                    }
                }
                OpenOrig();
            }
            public void OpenOrig() { }
        }

        // ---- statuehoveronce ----

        class WtpAnswer
        {
            public PushableStatue Statue; public Slot Side; public IActor Actor; public Vector3 At, ActorAt; public long Until; public bool Can, Any;
            public bool Same(PushableStatue s, Slot side, IActor a, long now) { return Statue == s && Side == side && Actor == a && now <= Until && now >= Until - WtpMinute() && At == s.Position && ActorAt == a.Position; }
        }
        static readonly WtpAnswer[] sWtpAnswers = { new WtpAnswer(), new WtpAnswer() };  // pull, push
        static FieldInfo sWtpPush;

        static long WtpMinute() { return SimClock.ConvertToTicks(1f, TimeUnit.Minutes); }

        public class WtpHoverHook
        {
            // def is EA's private PushableStatue.Move.Definition
            public bool TestHook(object def, ref InteractionInstanceParameters parameters, ref bool hasAnyInteraction)
            {
                WtpAnswer a = null;
                PushableStatue s = (PushableStatue)(object)this;
                Slot side = Slot.None;
                long now = 0;
                try
                {
                    if (sWtpPush == null) sWtpPush = def.GetType().GetField("Push", kWtpAny);
                    if (!s.InUse && parameters.Actor != null)
                    {
                        a = sWtpAnswers[(bool)sWtpPush.GetValue(def) ? 1 : 0];
                        side = s.GetNearestRoutingSlot(parameters.Hit.mPoint);
                        now = SimClock.CurrentTicks;
                        if (a.Same(s, side, parameters.Actor, now))
                        {
                            WtpCount("statuehoveronce", kWtpHover);
                            if (ShortcutOn("statuehoveronce")) { if (a.Any) hasAnyInteraction = true; return a.Can; }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtpHover + 2]++; a = null; }
                bool any = false, can = TestOrig(def, ref parameters, ref any);
                if (any) hasAnyInteraction = true;
                if (a != null) { a.Statue = s; a.Side = side; a.Actor = parameters.Actor; a.At = s.Position; a.ActorAt = parameters.Actor.Position; a.Until = now + WtpMinute(); a.Can = can; a.Any = any; }
                return can;
            }
            public bool TestOrig(object def, ref InteractionInstanceParameters parameters, ref bool hasAnyInteraction) { return false; }
        }
    }
}
