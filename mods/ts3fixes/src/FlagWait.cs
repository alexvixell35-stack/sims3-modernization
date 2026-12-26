using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // flagwait / flagwaithh (kFlagWait / kFlagWaitHh, default off; docs/939 §5). [verified, decompiled] The docs/939 §4
    // sibling leads: a Sim's interaction sleeps in `while (field) Simulator.Sleep(n);` until something else flips the field,
    // with no cancel test and no cap; when that something stops first, the Sim waits for good.
    //   1 ToyOven.Bake (child)            `while (plate.Parent != null)` after "Exit - Finished": the plate leaves the oven in
    //                                     animation event 111's callback (unparent + inventory); no event = forever
    //   2 BabyBasket.InBabyBasket (baby)  `while (!ExitBabyBasket)`: set by the Sim that takes the baby out (Pregnancy)
    //   3 PingPongTable.PlayPingPong (B)  `while (!mSimYCanExit)`: set by person A's Run at its ends
    //   4 Shower.TakeShower               `while (HavingWooHoo)`: set when the partner's Shower.WooHoo is queued, cleared at
    //                                     its end or Cleanup; a WooHoo dropped from the queue unstarted never clears it
    //   5 TattooChair.GiveTattoo          `while (mWaitForFailureTattoo)`: set in an object alarm's callback (try/finally)
    //   6 DJTurntable.DoPlay              `while (mDjShouldStopWaitingForTurntable)`: cleared only by a 10-minute alarm
    // (BarAdvanced.PutDownCarriedObjectHelper.Wait, the seventh lead, is barputdownwait's (Scan84.cs) and stays there.)
    // Fix: 2 is EA's 8-line body with the wait's extra exit (the baby is no longer in this basket). 1 and 3-6 keep EA's
    // body untouched: a thin Run wrapper registers the running interaction with one shared watcher task, which reads the
    // field every 30 ticks and flips it only when EA would wait forever: the owner stopped for kFlagWaitGraceMinutes
    // (FlagWaitCore.Step) or the field held for the site's cap (kFlagWaitCapMinutes; site 1 kFlagWaitToyOvenMinutes, where
    // the owner is an animation event). The flip is what the owner would have done: 1 the callback's unparent + inventory,
    // 3 mSimYCanExit = true, 4 HavingWooHoo = false, 5 the flag cleared, 6 the alarm callback's clear + alarm removal.
    // EA's own loop then ends and EA's code after it runs. While the owner runs and the cap is not reached nothing changes.
    // Scope (HhSharedCore.Scope on the waiting Sim): flagwait = Sims the player does not control, flagwaithh = household and
    // selected Sims. Saved stacks: every hook yields (stub + swap-stack-audit row); a watch is not saved (after a load the
    // resumed interaction runs as EA).
    // Counters: [6850] waits ended because the owner was gone, [6851] by the cap, [6852..6857] per site 1-6, [6858] out of
    // scope, [6859] errors, [6865] interactions watched, [6866] watcher passes. Check: FlagWaitCheck run.
    public static partial class Fixes
    {
        const BindingFlags kFwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static FieldInfo sFwOvenSlot, sFwPpIsX, sFwPpSimX, sFwPpCanExit, sFwPpPersonB, sFwTattoo, sFwDjFlag, sFwDjAlarm;
        static Type sFwPingPong, sFwGiveTattoo;
        static bool sFwReady;
        static readonly FlagWaitCore.Watcher sFwWatcher = new FlagWaitCore.Watcher();
        static readonly List<FwEntry> sFwList = new List<FwEntry>();

        sealed class FwEntry { public int Site; public InteractionInstance Inst; public Sim Waiter; public long Missing = -1, Held = -1; public int NotCurrent; public bool Done; }

        static void ApplyFlagWait()
        {
            sFwPingPong = typeof(PingPongTable).GetNestedType("PlayPingPong", kFwAll);
            sFwGiveTattoo = typeof(TattooChair).GetNestedType("GiveTattoo", kFwAll);
            sFwOvenSlot = typeof(ToyOven).GetField("kOvenContainmentSlot", kFwAll);
            if (sFwPingPong != null)
            {
                sFwPpIsX = sFwPingPong.GetField("mIsSimX", kFwAll); sFwPpSimX = sFwPingPong.GetField("mSimX", kFwAll);
                sFwPpCanExit = sFwPingPong.GetField("mSimYCanExit", kFwAll); sFwPpPersonB = sFwPingPong.GetField("mInteractionPersonB", kFwAll);
            }
            sFwTattoo = sFwGiveTattoo != null ? sFwGiveTattoo.GetField("mWaitForFailureTattoo", kFwAll) : null;
            sFwDjFlag = typeof(DJTurntable.DoPlay).GetField("mDjShouldStopWaitingForTurntable", kFwAll);
            sFwDjAlarm = typeof(DJTurntable.DoPlay).GetField("mDjAlarmHandle", kFwAll);
            if (sFwPingPong == null || sFwGiveTattoo == null || sFwOvenSlot == null || sFwPpIsX == null || sFwPpSimX == null || sFwPpCanExit == null
                || sFwPpPersonB == null || sFwTattoo == null || sFwDjFlag == null || sFwDjAlarm == null)
            { AppliedLog().Add("flagwait: EA members not found, not patched"); return; }
            Patch(typeof(ToyOven.Bake), "Run", Type.EmptyTypes, typeof(FwOvenHook), "Hook", "Orig");
            Patch(typeof(BabyBasket.InBabyBasket), "Run", Type.EmptyTypes, typeof(FwBasketHook), "Hook", "Orig");
            Patch(typeof(PingPongTable).GetNestedType("PlayPingPong", kFwAll), "Run", Type.EmptyTypes, typeof(FwPingHook), "Hook", "Orig");
            Patch(typeof(Shower.TakeShower), "Run", Type.EmptyTypes, typeof(FwShowerHook), "Hook", "Orig");
            Patch(typeof(TattooChair).GetNestedType("GiveTattoo", kFwAll), "Run", Type.EmptyTypes, typeof(FwTattooHook), "Hook", "Orig");
            Patch(typeof(DJTurntable.DoPlay), "Run", Type.EmptyTypes, typeof(FwDjHook), "Hook", "Orig");
            sFwReady = EpLive(typeof(FwOvenHook), 1).Length == 0 && EpLive(typeof(FwBasketHook), 1).Length == 0 && EpLive(typeof(FwPingHook), 1).Length == 0
                && EpLive(typeof(FwShowerHook), 1).Length == 0 && EpLive(typeof(FwTattooHook), 1).Length == 0 && EpLive(typeof(FwDjHook), 1).Length == 0;
        }

        static bool FwScope(Sim waiter)
        {
            if (sFwOvenSlot == null || waiter == null) return false;
            bool on = ShortcutOn("flagwait"), hh = ShortcutOn("flagwaithh");
            if (!on && !hh) return false;
            if (HhSharedCore.Scope(true, true, IsPlayerSim(waiter), on, hh) == HhSharedCore.kGo) return true;
            PatchCounters()[6858]++;
            return false;
        }

        static long FwGrace() { return SimClock.ConvertToTicks(Math.Max(0.1f, Instantiator.kFlagWaitGraceMinutes), TimeUnit.Minutes); }
        static long FwCap(int site)
        {
            float m = site == 1 ? Instantiator.kFlagWaitToyOvenMinutes : Instantiator.kFlagWaitCapMinutes;
            return SimClock.ConvertToTicks(Math.Max(1f, m), TimeUnit.Minutes);
        }
        static bool FwGone(Sim s) { return s == null || s.HasBeenDestroyed || s.InteractionQueue == null; }
        static void FwLog(string s) { int[] c = PatchCounters(); if (c[6850] + c[6851] <= 20) DiagLine("flagwait: " + s); }

        // the wrapper's registration (null: switch off or out of scope)
        static FwEntry FwAdd(int site, InteractionInstance ii)
        {
            Sim w = ii != null ? ii.InstanceActor : null;
            if (!FwScope(w)) return null;
            FwEntry e = new FwEntry();
            e.Site = site; e.Inst = ii; e.Waiter = w;
            sFwList.Add(e);
            PatchCounters()[6865]++;
            int gen; if (sFwWatcher.Start(out gen)) Simulator.AddObject(new LoopTask(delegate { FwWatch(gen); }));
            return e;
        }
        static void FwRemove(FwEntry e) { if (e != null) { e.Done = true; sFwList.Remove(e); } }
        // save-safe pair for the sleeping wrappers (SaveHold, docs/1016 §20): the frame keeps only the token. A token lost to a load
        // leaves the entry to FwWatch's own drop once the interaction is no longer current.
        static long FwBegin(int site, object hookThis) { return SaveHold.Put(FwAdd(site, hookThis as InteractionInstance)); }
        static void FwEnd(long t) { FwRemove(SaveHold.Get<FwEntry>(t)); SaveHold.Drop(t); }

        // one task for every watched interaction; ends when none is left
        static void FwWatch(int gen)
        {
            try
            {
                while (sFwWatcher.Live(gen) && sFwList.Count > 0)
                {
                    PatchCounters()[6866]++;
                    long now = SimClock.CurrentTicks, grace = FwGrace();
                    for (int i = sFwList.Count - 1; i >= 0; i--)
                    {
                        FwEntry e = sFwList[i];
                        try
                        {
                            // a wrapper whose finally never ran (a reset kills the task): drop it once the interaction is gone
                            if (FwGone(e.Waiter) || e.Waiter.CurrentInteraction != e.Inst) { if (++e.NotCurrent >= 2) sFwList.RemoveAt(i); continue; }
                            e.NotCurrent = 0;
                            FwPass(e, now, grace);
                        }
                        catch (Exception) { PatchCounters()[6859]++; sFwList.RemoveAt(i); }
                    }
                    Simulator.Sleep(30u);
                }
            }
            finally { sFwWatcher.End(gen); }
        }

        static void FwPass(FwEntry e, long now, long grace)
        {
            bool held, known = true, runs = true;
            object ii = e.Inst;
            Sim w = e.Waiter;
            ServingContainer plate = null;
            switch (e.Site)
            {
                case 1:  // the cooked plate is still in the oven slot after cooking ended (the exit animation takes seconds)
                    {
                        // only once the child is at the oven in the Bake state machine (a resumed Bake walks there first)
                        ToyOven.Bake bake = (ToyOven.Bake)ii;
                        ToyOven oven = bake.Target;
                        plate = oven != null && bake.mCurrentStateMachine != null ? oven.GetContainedObject((Slot)sFwOvenSlot.GetValue(null)) as ServingContainer : null;
                        held = plate != null && plate.CookingProcess != null && plate.CookingProcess.IsDoneCooking;
                        known = false;
                        break;
                    }
                case 3:
                    {
                        Sim master = sFwPpSimX.GetValue(ii) as Sim;
                        held = FlagWaitCore.PingPongWaiter(master != null, master == w || (bool)sFwPpIsX.GetValue(ii)) && !(bool)sFwPpCanExit.GetValue(ii);
                        InteractionInstance mi = held && !FwGone(master) ? master.CurrentInteraction : null;
                        runs = mi != null && sFwPingPong.IsInstanceOfType(mi) && sFwPpPersonB.GetValue(mi) == ii;
                        break;
                    }
                case 4:
                    {
                        Shower.TakeShower ts = (Shower.TakeShower)ii;
                        held = ts.HavingWooHoo;
                        runs = held && FwShowerPartner(ts);
                        break;
                    }
                case 5:
                    held = (bool)sFwTattoo.GetValue(ii);
                    known = false;
                    break;
                case 6:
                    {
                        held = (bool)sFwDjFlag.GetValue(ii);
                        AlarmHandle h = (AlarmHandle)sFwDjAlarm.GetValue(ii);
                        runs = h != AlarmHandle.kInvalidHandle && AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
                        break;
                    }
                default: return;
            }
            int v = FlagWaitCore.Step(held, known, runs, now, grace, FwCap(e.Site), ref e.Missing, ref e.Held);
            if (v != FlagWaitCore.kOwnerGone && v != FlagWaitCore.kCap) return;
            switch (e.Site)
            {
                case 1:  // PutPlateInInventoryHelper.Callback's work
                    if (!plate.UnParent()) plate.Destroy();
                    else { plate.RemoveFromWorld(); w.Inventory.TryToAdd(plate); }
                    break;
                case 3: sFwPpCanExit.SetValue(ii, true); break;
                case 4: ((Shower.TakeShower)ii).HavingWooHoo = false; break;
                case 5: sFwTattoo.SetValue(ii, false); break;
                case 6:  // CheckForDjToRouteToTableAgain's work
                    {
                        AlarmHandle h = (AlarmHandle)sFwDjAlarm.GetValue(ii);
                        sFwDjFlag.SetValue(ii, false);
                        w.RemoveAlarm(h);
                        sFwDjAlarm.SetValue(ii, AlarmHandle.kInvalidHandle);
                        break;
                    }
            }
            int[] c = PatchCounters();
            c[v == FlagWaitCore.kCap ? 6851 : 6850]++;
            c[6851 + e.Site]++;
            FwLog(w.FullName + " " + e.Inst.GetType().Name + ": " + (v == FlagWaitCore.kCap ? "field held past the cap" : "owner gone") + ", released");
            e.Held = -1; e.Missing = -1;
        }

        // a Sim near the shower runs or still queues the Shower.WooHoo that set HavingWooHoo on this TakeShower
        static bool FwShowerPartner(Shower.TakeShower ts)
        {
            GameObject sh = ts.Target as GameObject;
            if (sh == null) return false;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(sh.Position, 8f))
            {
                if (FwGone(s)) continue;
                foreach (InteractionInstance q in s.InteractionQueue.InteractionList)
                {
                    Shower.WooHoo wh = q as Shower.WooHoo;
                    if (wh != null && wh.TakeShowerInst == ts) return true;
                }
            }
            return false;
        }

        // ---- 1 ToyOven.Bake.Run (child)
        public class FwOvenHook
        {
            public bool Hook()
            {
                long t = FwBegin(1, this);
                if (t == 0) return Orig();
                try { return Orig(); } finally { FwEnd(t); }
            }
            // Hook as released in v0.3.7, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool Hook_v037()
            {
                FwEntry e = FwAdd(1, (object)this as InteractionInstance);
                if (e == null) return Orig();
                try { return Orig(); } finally { FwRemove(e); }
            }
            public bool Orig() { return false; } // receives ToyOven+Bake.Run's original body
        }

        // ---- 2 BabyBasket.InBabyBasket.Run (baby): EA's body, the wait also ends when the baby left this basket
        public class FwBasketHook
        {
            public bool Hook()
            {
                BabyBasket.InBabyBasket ci = (object)this as BabyBasket.InBabyBasket;
                Sim baby = ci != null ? ci.Actor : null;
                if (baby == null || !FwScope(baby)) return Orig();
                BabyBasket basket = ci.Target;
                long missing = -1, held = -1, grace = FwGrace(), cap = FwCap(2);
                for (;;)
                {
                    int v;
                    try
                    {
                        bool inBasket = basket != null && !basket.HasBeenDestroyed && baby.Parent == basket;
                        v = FlagWaitCore.Step(!ci.ExitBabyBasket, true, inBasket, SimClock.CurrentTicks, grace, 0, ref missing, ref held);
                    }
                    catch (Exception) { PatchCounters()[6859]++; v = FlagWaitCore.kWait; }
                    if (v == FlagWaitCore.kDone) return true;
                    if (v == FlagWaitCore.kOwnerGone)
                    {
                        int[] c = PatchCounters(); c[6850]++; c[6853]++;
                        FwLog(baby.FullName + " InBabyBasket: no longer in the basket, released");
                        return true;
                    }
                    Simulator.Sleep(10u);
                }
            }
            public bool Orig() { return false; } // receives BabyBasket+InBabyBasket.Run's original body
        }

        // ---- 3 PingPongTable.PlayPingPong.Run, 4 Shower.TakeShower.Run, 5 TattooChair.GiveTattoo.Run, 6 DJTurntable.DoPlay.Run
        public class FwPingHook
        {
            public bool Hook()
            {
                long t = FwBegin(3, this);
                if (t == 0) return Orig();
                try { return Orig(); } finally { FwEnd(t); }
            }
            // Hook as released in v0.3.7, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool Hook_v037()
            {
                FwEntry e = FwAdd(3, (object)this as InteractionInstance);
                if (e == null) return Orig();
                try { return Orig(); } finally { FwRemove(e); }
            }
            public bool Orig() { return false; } // receives PingPongTable+PlayPingPong.Run's original body
        }
        public class FwShowerHook
        {
            public bool Hook()
            {
                long t = FwBegin(4, this);
                if (t == 0) return Orig();
                try { return Orig(); } finally { FwEnd(t); }
            }
            // Hook as released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool Hook_v035()
            {
                FwEntry e = FwAdd(4, (object)this as InteractionInstance);
                if (e == null) return Orig();
                try { return Orig(); } finally { FwRemove(e); }
            }
            public bool Orig() { return false; } // receives Shower+TakeShower.Run's original body
        }
        public class FwTattooHook
        {
            public bool Hook()
            {
                long t = FwBegin(5, this);
                if (t == 0) return Orig();
                try { return Orig(); } finally { FwEnd(t); }
            }
            // Hook as released in v0.3.7, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool Hook_v037()
            {
                FwEntry e = FwAdd(5, (object)this as InteractionInstance);
                if (e == null) return Orig();
                try { return Orig(); } finally { FwRemove(e); }
            }
            public bool Orig() { return false; } // receives TattooChair+GiveTattoo.Run's original body
        }
        public class FwDjHook
        {
            public bool Hook()
            {
                long t = FwBegin(6, this);
                if (t == 0) return Orig();
                try { return Orig(); } finally { FwEnd(t); }
            }
            // Hook as released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool Hook_v035()
            {
                FwEntry e = FwAdd(6, (object)this as InteractionInstance);
                if (e == null) return Orig();
                try { return Orig(); } finally { FwRemove(e); }
            }
            public bool Orig() { return false; } // receives DJTurntable+DoPlay.Run's original body
        }

        public static string FlagWaitCheck(string what)
        {
            int[] c = PatchCounters();
            long m = -1, h = -1;
            bool rule = FlagWaitCore.Step(false, true, false, 0, 10, 100, ref m, ref h) == FlagWaitCore.kDone
                && FlagWaitCore.Step(true, true, true, 0, 10, 100, ref m, ref h) == FlagWaitCore.kWait
                && FlagWaitCore.Step(true, true, false, 1, 10, 100, ref m, ref h) == FlagWaitCore.kWait
                && FlagWaitCore.Step(true, true, false, 11, 10, 100, ref m, ref h) == FlagWaitCore.kOwnerGone;
            return "flagwait check: hooks live " + sFwReady + ", rule " + (rule ? "ok" : "BROKEN") + ", flagwait " + (ShortcutOn("flagwait") ? "on" : "off")
                + ", flagwaithh " + (ShortcutOn("flagwaithh") ? "on" : "off") + ", watched now " + sFwList.Count + "; owner gone " + c[6850] + ", cap " + c[6851]
                + " (toy oven " + c[6852] + ", basket " + c[6853] + ", ping pong " + c[6854] + ", shower " + c[6855] + ", tattoo " + c[6856] + ", dj " + c[6857]
                + "), out of scope " + c[6858] + ", errors " + c[6859] + ", watched " + c[6865] + ", passes " + c[6866];
        }
    }
}
