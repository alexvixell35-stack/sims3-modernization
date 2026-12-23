using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // What only a finished action may do, and what only the last Sim may switch off (docs/12293). Three switches, all ON by
    // default. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   cleanwishdone    [116323-116325] a cancelled clean of a toilet or sink does not fulfil the wish to clean it
    //   rabbitwoohoofx   [116326-116328] a visitor who leaves a building does not switch off the WooHoo effect of a couple inside
    //   scratchwear      [116329-116331] a cancelled scratch does not wear the scratching post
    public static partial class Fixes
    {
        const int kDnwClean = 116323, kDnwWoo = 116326, kDnwPost = 116329;
        const BindingFlags kDnwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly MethodInfo sDnwTrap = typeof(Toilet.Clean).GetMethod("TriggerTrapCallback", kDnwAll);
        static readonly MethodInfo sDnwSinkRoute = typeof(Sink).GetMethod("RouteToSink", kDnwAll, null, new Type[] { typeof(InteractionInstance) }, null);
        static readonly MethodInfo sDnwSinkMachine = typeof(Sink).GetMethod("GetStateMachine", kDnwAll, null, new Type[] { typeof(Sim), typeof(string) }, null);
        static readonly FieldInfo sDnwSinkUser = typeof(Sink).GetField("mSimUsingSink", kDnwAll), sDnwStool = typeof(Sink.CleanSink).GetField("mStool", kDnwAll);
        static readonly Type sDnwScratch = typeof(ScratchingPost).GetNestedType("Scratch", kDnwAll);
        static readonly MethodInfo sDnwWear = typeof(ScratchingPost).GetMethod("DecrementDurability", kDnwAll, null, Type.EmptyTypes, null);
        static readonly Type sDnwCaravanA = typeof(GypsyCaravan).GetNestedType("WooHooCaravanA", kDnwAll), sDnwCaravanB = typeof(GypsyCaravan).GetNestedType("WooHooCaravanB", kDnwAll);
        static bool sDnwPostIn;  // the hook that does the wear is in

        delegate bool DnwRouteFn(InteractionInstance i);
        delegate StateMachineClient DnwMachineFn(Sim s, string entry);
        delegate void DnwVoidFn();

        // Before ApplyCleanDefer: its hook on Toilet.Clean.Run then calls the body installed here.
        static void ApplyDoneOnly()
        {
            if (ShortcutOn("cleanwishdone"))
            {
                if (DnwHave("cleanwishdone", sDnwTrap, "Toilet+Clean.TriggerTrapCallback")) Patch(typeof(Toilet.Clean), "Run", Type.EmptyTypes, typeof(DnwToiletHook), "RunHook", "RunOrig");
                if (DnwHave("cleanwishdone", sDnwSinkRoute, "Sink.RouteToSink") && DnwHave("cleanwishdone", sDnwSinkMachine, "Sink.GetStateMachine") && DnwHave("cleanwishdone", sDnwSinkUser, "Sink.mSimUsingSink") && DnwHave("cleanwishdone", sDnwStool, "Sink+CleanSink.mStool"))
                    Patch(typeof(Sink.CleanSink), "Run", Type.EmptyTypes, typeof(DnwSinkHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("rabbitwoohoofx"))
            {
                // every building that has an effect, except ResortTower: its TurnOffWooHooEffect stops nothing
                Patch(typeof(Arboretum), "TurnOffWooHooEffect", Type.EmptyTypes, typeof(DnwArboretumHook), "OffHook", "OffOrig");
                Patch(typeof(CityHall), "TurnOffWooHooEffect", Type.EmptyTypes, typeof(DnwCityHallHook), "OffHook", "OffOrig");
                Patch(typeof(EiffelTower), "TurnOffWooHooEffect", Type.EmptyTypes, typeof(DnwEiffelHook), "OffHook", "OffOrig");
                Patch(typeof(GypsyCaravan), "TurnOffWooHooEffect", Type.EmptyTypes, typeof(DnwCaravanHook), "OffHook", "OffOrig");
                Patch(typeof(Mausoleum), "TurnOffWooHooEffect", Type.EmptyTypes, typeof(DnwMausoleumHook), "OffHook", "OffOrig");
                Patch(typeof(MilitaryBase), "TurnOffWooHooEffect", Type.EmptyTypes, typeof(DnwMilitaryHook), "OffHook", "OffOrig");
                Patch(typeof(ScienceLab), "TurnOffWooHooEffect", Type.EmptyTypes, typeof(DnwScienceHook), "OffHook", "OffOrig");
                Patch(typeof(ServoBotArena), "TurnOffWooHooEffect", Type.EmptyTypes, typeof(DnwArenaHook), "OffHook", "OffOrig");
                Patch(typeof(StellarObservatory), "TurnOffWooHooEffect", Type.EmptyTypes, typeof(DnwStellarHook), "OffHook", "OffOrig");
                Patch(typeof(Theatre), "TurnOffWooHooEffect", Type.EmptyTypes, typeof(DnwTheatreHook), "OffHook", "OffOrig");
                Patch(typeof(VaultOfAntiquity), "TurnOffWooHooEffect", Type.EmptyTypes, typeof(DnwVaultHook), "OffHook", "OffOrig");
            }
            if (ShortcutOn("scratchwear") && DnwHave("scratchwear", sDnwScratch, "ScratchingPost+Scratch") && DnwHave("scratchwear", sDnwWear, "ScratchingPost.DecrementDurability"))
            {
                sDnwPostIn = Patch(sDnwScratch, "Run", Type.EmptyTypes, typeof(DnwScratchHook), "RunHook", "RunOrig");
                if (sDnwPostIn) Patch(typeof(ScratchingPost), "DecrementDurability", Type.EmptyTypes, typeof(DnwWearHook), "WearHook", "WearOrig");
            }
        }

        static bool DnwHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the object clean, so that the wish counts? The result of the loop is no proof: it is also true when the time runs out.
        internal static bool DnwCleaned(bool stageDone, bool stillDirty) { return stageDone || !stillDirty; }

        // Leave the effect on for now? Only when a visit is cleaned up while a couple is at it.
        internal static bool DnwKeep(bool fromCleanup, bool coupleInside) { return fromCleanup && coupleInside; }

        // Did this scratch start and end early?
        internal static bool DnwBroken(bool started, bool finished) { return started && !finished; }

        // ---- cleanwishdone ---------------------------------------------------------------------------------------------------

        // The event, sent only when the object is clean. Read right after CleanStop.
        static bool DnwIsClean(Sim a, CleanableComponent c) { return DnwCleaned(a.HasExitReason(ExitReason.StageComplete), c.NeedsToBeCleaned); }

        static void DnwSend(EventTypeId id, Sim a, bool clean)
        {
            if (clean) EventTracker.SendEvent(id, a);
            else PatchCounters()[kDnwClean + 1]++;
        }

        // Switch off: EA's own body has run and sent the event.
        static void DnwCleanWould(InteractionInstance i, Sim a)
        {
            try
            {
                CleanableComponent c = i.StandardEntryCalled && a != null && i.Target != null ? i.Target.Cleanable : null;
                if (c != null && !DnwIsClean(a, c)) PatchCounters()[kDnwClean]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDnwClean + 2]++; }
        }

        public abstract class DnwToiletHook : Toilet.Clean
        {
            // EA's body; only the line with the event is changed
            public bool RunHook()
            {
                if (!ShortcutOn("cleanwishdone"))
                {
                    bool r = RunOrig();
                    DnwCleanWould(this, Actor);
                    return r;
                }
                if (!Actor.RouteToSlotAndCheckInUse(Target, Slot.RoutingSlot_0)) return false;
                CleanableComponent cleanable = Target.Cleanable;
                if (!cleanable.NeedsToBeCleaned) return false;
                StandardEntry();
                Actor.LookAtManager.DisableLookAts();
                StateMachineClient smc = Target.GetStateMachine(Actor);
                smc.AddOneShotScriptEventHandler(200u, (SacsEventHandler)Bind(typeof(SacsEventHandler), this, sDnwTrap));
                Target.PutUpSeat(smc);
                smc.RequestState("x", "clean");
                cleanable.CleanStart(this);
                BeginCommodityUpdates();
                bool ok = DoLoop(ExitReason.Default);
                EndCommodityUpdates(ok);
                cleanable.CleanStop(this);
                bool clean = DnwIsClean(Actor, cleanable);
                Target.PutDownSeat(smc);
                Target.FlushToilet(Actor, smc, true);
                smc.RequestState("x", "Exit");
                DnwSend(EventTypeId.kCleanedToilet, Actor, clean);
                Actor.LookAtManager.EnableLookAts();
                StandardExit();
                return ok;
            }
            public bool RunOrig() { return false; }
        }

        public abstract class DnwSinkHook : Sink.CleanSink
        {
            // EA's body; only the line with the event is changed
            public bool RunHook()
            {
                if (!ShortcutOn("cleanwishdone"))
                {
                    bool r = RunOrig();
                    DnwCleanWould(this, Actor);
                    return r;
                }
                if (!((DnwRouteFn)Bind(typeof(DnwRouteFn), Target, BodyOn(Target.GetType(), sDnwSinkRoute)))(this)) return false;
                CleanableComponent cleanable = Target.Cleanable;
                if (!cleanable.NeedsToBeCleaned) return false;
                StandardEntry();
                sDnwSinkUser.SetValue(Target, Actor);
                StateMachineClient smc = ((DnwMachineFn)Bind(typeof(DnwMachineFn), Target, sDnwSinkMachine))(Actor, "Enter");
                if (Actor.SimDescription.Child)
                {
                    GameObject stool = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("ChildStool") as GameObject;
                    sDnwStool.SetValue(this, stool);
                    smc.SetActor("stepStool", stool);
                }
                smc.RequestState("x", "Loop Clean");
                cleanable.CleanStart(this);
                BeginCommodityUpdates();
                bool ok = DoLoop(ExitReason.Default);
                EndCommodityUpdates(ok);
                cleanable.CleanStop(this);
                bool clean = DnwIsClean(Actor, cleanable);
                smc.RequestState("x", "Exit Working");
                DnwSend(EventTypeId.kCleanedSink, Actor, clean);
                sDnwSinkUser.SetValue(Target, null);
                StandardExit();
                return ok;
            }
            public bool RunOrig() { return false; }
        }

        // ---- rabbitwoohoofx ----------------------------------------------------------------------------------------------------

        // Is a couple at it in this building? The mark stays on their visit until it is over.
        static bool DnwCouple(RabbitHole rh)
        {
            foreach (Sim s in new List<Sim>(rh.ActorsUsingMe))
            {
                InteractionInstance i = s != null && !s.HasBeenDestroyed ? s.CurrentInteraction : null;
                if (i == null || i.Target == null) continue;
                RabbitHole.VisitRabbitHole v = i as RabbitHole.VisitRabbitHole;
                EiffelTower.TakeElevatorToTop e = i as EiffelTower.TakeElevatorToTop;
                if (v != null ? v.IsGettingItOn : e != null && e.IsGettingItOn) return true;
                Type t = i.GetType();
                if (rh is GypsyCaravan && (t == sDnwCaravanA || t == sDnwCaravanB)) return true;  // the caravan's own WooHoo
            }
            return false;
        }

        // Is the effect on? (off again already when the couple's visit has ended the normal way)
        static bool DnwLit(RabbitHole rh)
        {
            for (Type t = rh.GetType(); t != null && t != typeof(RabbitHole); t = t.BaseType)
            {
                FieldInfo f = t.GetField("mWooHooEffect", kDnwAll);
                if (f != null) return f.GetValue(rh) != null;
            }
            return false;
        }

        // Is the caller the Cleanup of a visit? (frames of ours and of the swapped method are skipped)
        static bool DnwFromCleanup()
        {
            Assembly ours = typeof(Fixes).Assembly;
            for (int i = 1; i < 8; i++)
            {
                MethodBase m = new System.Diagnostics.StackFrame(i, false).GetMethod();
                if (m == null) return false;
                Type t = m.DeclaringType;
                if (m.Name == "TurnOffWooHooEffect" || (t != null && t.Assembly == ours)) continue;
                return m.Name == "Cleanup" && t != null && t.IsGenericType && t.GetGenericTypeDefinition() == typeof(RabbitHole.VisitRabbitHoleBase<>);
            }
            return false;
        }

        // True: the effect stays on for now, and one tick later it is switched off if nobody is at it any more. The Sim whose visit
        // is cleaned up may be one of the couple: a tick later that visit is no longer the current one.
        static bool DnwStays(object building)
        {
            try
            {
                RabbitHole rh = (RabbitHole)building;
                if (rh.HasBeenDestroyed || !DnwLit(rh) || !DnwKeep(true, DnwCouple(rh)) || !DnwFromCleanup()) return false;
                bool on = ShortcutOn("rabbitwoohoofx");
                Simulator.AddObject(new LoopTask(delegate { DnwLookAgain(rh, on); }));
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDnwWoo + 2]++; }
            return false;
        }

        static void DnwLookAgain(RabbitHole rh, bool on)
        {
            Simulator.Sleep(0u);
            if (rh.HasBeenDestroyed) return;
            bool still = true;
            try { still = DnwCouple(rh); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDnwWoo + 2]++; still = false; }
            if (still) PatchCounters()[on ? kDnwWoo + 1 : kDnwWoo]++;
            else if (on) rh.TurnOffWooHooEffect();
        }

        public class DnwArboretumHook { public void OffHook() { if (!DnwStays(this)) OffOrig(); } public void OffOrig() { } }
        public class DnwCityHallHook { public void OffHook() { if (!DnwStays(this)) OffOrig(); } public void OffOrig() { } }
        public class DnwEiffelHook { public void OffHook() { if (!DnwStays(this)) OffOrig(); } public void OffOrig() { } }
        public class DnwCaravanHook { public void OffHook() { if (!DnwStays(this)) OffOrig(); } public void OffOrig() { } }
        public class DnwMausoleumHook { public void OffHook() { if (!DnwStays(this)) OffOrig(); } public void OffOrig() { } }
        public class DnwMilitaryHook { public void OffHook() { if (!DnwStays(this)) OffOrig(); } public void OffOrig() { } }
        public class DnwScienceHook { public void OffHook() { if (!DnwStays(this)) OffOrig(); } public void OffOrig() { } }
        public class DnwArenaHook { public void OffHook() { if (!DnwStays(this)) OffOrig(); } public void OffOrig() { } }
        public class DnwStellarHook { public void OffHook() { if (!DnwStays(this)) OffOrig(); } public void OffOrig() { } }
        public class DnwTheatreHook { public void OffHook() { if (!DnwStays(this)) OffOrig(); } public void OffOrig() { } }
        public class DnwVaultHook { public void OffHook() { if (!DnwStays(this)) OffOrig(); } public void OffOrig() { } }

        // ---- scratchwear -----------------------------------------------------------------------------------------------------

        // Is a scratch on this post between its start and its end? Read from the game each time, so it holds after a load too.
        static bool DnwScratching(ScratchingPost p)
        {
            foreach (Sim s in new List<Sim>(p.ActorsUsingMe))
            {
                InteractionInstance i = s != null && !s.HasBeenDestroyed ? s.CurrentInteraction : null;
                if (i != null && i.Target == p && sDnwScratch.IsInstanceOfType(i) && i.StandardEntryCalled && !i.StandardExitCalled) return true;
            }
            return false;
        }

        public class DnwScratchHook
        {
            public bool RunHook()
            {
                bool done = RunOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    ScratchingPost p = i.Target as ScratchingPost;
                    if (p == null || p.HasBeenDestroyed || !i.StandardEntryCalled) return done;
                    bool on = ShortcutOn("scratchwear");
                    if (DnwBroken(true, done)) PatchCounters()[on ? kDnwPost + 1 : kDnwPost]++;
                    else if (on) ((DnwVoidFn)Bind(typeof(DnwVoidFn), p, sDnwWear))();  // the scratch is over: EA's own wear
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDnwPost + 2]++; }
                return done;
            }
            public bool RunOrig() { return false; }
        }

        public class DnwWearHook
        {
            // EA's call from inside the scratch waits for the hook above
            public void WearHook()
            {
                bool wait = false;
                try { wait = sDnwPostIn && ShortcutOn("scratchwear") && DnwScratching((ScratchingPost)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDnwPost + 2]++; }
                if (!wait) WearOrig();
            }
            public void WearOrig() { }
        }
    }
}
