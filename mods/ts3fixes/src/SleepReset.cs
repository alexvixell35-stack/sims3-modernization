using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12356: two sleeping places that forget a reward, and two reactions that outlive a reset. Read per call; the hooks always go in.
    // [verified, decompiled and IL] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   trancesleepplaces [118171-118173] ON  Meditative Trance Sleep and the Sleeping Elixir count in the tree house and the resort room too
    //   hypnoreset        [118174-118176] ON  a Sim reset during a hypnotizer trick no longer leaves the onlookers reacting to an idle machine
    //   tentwoohooreset   [118177-118179] ON  a Sim reset during WooHoo in a tent or igloo no longer leaves it making Sims nearby react
    public static partial class Fixes
    {
        const int kSrzSleep = 118171, kSrzHypno = 118174, kSrzTent = 118177;
        const BindingFlags kSrzAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sSrzTree = typeof(Treehouse).GetNestedType("Sleep", BindingFlags.Public | BindingFlags.NonPublic),
            sSrzTrick = typeof(Hypnotizer).GetNestedType("HypnotizeInteractionBase", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sSrzWatch = typeof(Hypnotizer).GetField("mTrickWatchBroadcast", kSrzAll), sSrzEnd = typeof(Hypnotizer).GetField("mTrickCompleteBroadcast", kSrzAll),
            sSrzTent = typeof(Tent).GetField("mWooHooBroadcaster", kSrzAll), sSrzIgloo = typeof(Igloo).GetField("mWooHooBroadcaster", kSrzAll);

        // The case is there: count it. True: the switch is on, do it.
        static bool SrzCase(bool on, int slot)
        {
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void SrzError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplySleepReset()
        {
            if (sSrzTree == null) AppliedLog().Add("trancesleepplaces: Treehouse.Sleep not found, not patched");
            else
            {
                Patch(typeof(InteractionInstance), "BeginCommodityUpdates", Type.EmptyTypes, typeof(SrzTreeHook), "Hook", "Orig");
                Patch(typeof(InteractionInstance), "BeginCommodityUpdates", new Type[] { typeof(float) }, typeof(SrzResortHook), "Hook", "Orig");
            }
            if (sSrzTrick == null || sSrzWatch == null || sSrzEnd == null) AppliedLog().Add("hypnoreset: a member of Hypnotizer not found, not patched");
            else Patch(typeof(InteractionInstance), "Cleanup", Type.EmptyTypes, typeof(SrzHypnoHook), "Hook", "Orig");
            if (sSrzTent == null || sSrzIgloo == null) AppliedLog().Add("tentwoohooreset: Tent or Igloo.mWooHooBroadcaster not found, not patched");
            else Patch(typeof(WooHoo), "Cleanup", Type.EmptyTypes, typeof(SrzTentHook), "Hook", "Orig");
        }

        // ---- trancesleepplaces

        // EA's own two factors, multiplied as BedSleep does it.
        internal static float SrzFactor(bool trance, bool elixir, float tranceRate, float elixirRate) { return (trance ? tranceRate : 1f) * (elixir ? elixirRate : 1f); }

        // Energy first, at the higher rate: EA's call after it leaves out a motive that already runs. BedSleep and the sleeping bag do it so.
        // The motives other than Energy keep EA's rate.
        static void SrzRest(InteractionInstance order, float place)
        {
            try
            {
                Sim s = order.InstanceActor;
                if (s == null || s.TraitManager == null || s.BuffManager == null) return;
                float f = SrzFactor(s.HasTrait(TraitNames.MeditativeTranceSleep), s.BuffManager.HasElement(BuffNames.TurboSleep),
                    TraitTuning.MeditativeTranceSleepEnergyGainMultiplier, SleepingElixirPotion.kSleepPotionEnergyGainMultiplier);
                if (f == 1f || !SrzCase(ShortcutOn("trancesleepplaces"), kSrzSleep)) return;
                order.BeginCommodityUpdate(CommodityKind.Energy, place * f);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SrzError("trancesleepplaces", kSrzSleep, e); }
        }

        public class SrzTreeHook
        {
            public void Hook()
            {
                if (((object)this).GetType() == sSrzTree) SrzRest((InteractionInstance)(object)this, 1f);
                Orig();
            }
            public void Orig() { }
        }

        public class SrzResortHook
        {
            public void Hook(float multiplier)
            {
                if ((object)this is ResortTower.TurnInForTheNight) SrzRest((InteractionInstance)(object)this, multiplier);
                Orig(multiplier);
            }
            public void Orig(float multiplier) { }
        }

        // ---- the two reactions

        // Ends a reaction the broken-off order has left running, and lets the object forget it, so that the next one starts a new one.
        // EndBroadcast pushes nobody from now on; the lot takes it away at its next look, outside the reset. An object that is sold or
        // destroyed has lost its lot: the lot drops the reaction by itself.
        static void SrzEnd(object of, FieldInfo f)
        {
            ReactionBroadcaster b = (ReactionBroadcaster)f.GetValue(of);
            if (b == null) return;
            b.EndBroadcast();
            f.SetValue(of, null);
        }

        // ---- hypnoreset

        // Both tricks end their reactions before StandardExit. An order that has begun and has not come that far was cut off. One that
        // was cancelled while it waited never began, so the trick of somebody else goes on.
        internal static bool SrzCutOff(bool begun, bool left, bool live) { return begun && !left && live; }

        public class SrzHypnoHook
        {
            public void Hook()
            {
                object me = this;
                if (me is Hypnotizer.PerformTrick || sSrzTrick.IsInstanceOfType(me)) SrzTrickOver((InteractionInstance)me);
                Orig();  // calls StandardExit itself, so the look has to come first
            }
            public void Orig() { }
        }

        static void SrzTrickOver(InteractionInstance order)
        {
            try
            {
                Hypnotizer h = order.Target as Hypnotizer;
                if (h == null || !SrzCutOff(order.StandardEntryCalled, order.StandardExitCalled, sSrzWatch.GetValue(h) != null || sSrzEnd.GetValue(h) != null)
                    || !SrzCase(ShortcutOn("hypnoreset"), kSrzHypno)) return;
                SrzEnd(h, sSrzWatch);
                SrzEnd(h, sSrzEnd);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SrzError("hypnoreset", kSrzHypno, e); }
        }

        // ---- tentwoohooreset

        static FieldInfo SrzTentField(object bed) { return bed is Tent ? sSrzTent : bed is Igloo ? sSrzIgloo : null; }

        // EA's Pre/PostWooHooBehavior set and clear IsWooHooing on the order that leads, so it still stands only if the end was missed.
        // The bed is the one EA gave to the animation, else the one the Sim lies in: the reset empties the queue before it ends the posture.
        static object SrzBed(WooHoo w)
        {
            object bed = w.mCurrentStateMachine != null ? w.mCurrentStateMachine.GetActor("bed") : null;
            return bed ?? (w.Actor != null && w.Actor.Posture != null ? w.Actor.Posture.Container : null);
        }

        public class SrzTentHook
        {
            public void Hook()
            {
                try
                {
                    WooHoo w = (WooHoo)(object)this;
                    if (w.IsWooHooing)
                    {
                        object bed = SrzBed(w);
                        FieldInfo f = SrzTentField(bed);
                        if (f != null && f.GetValue(bed) != null && SrzCase(ShortcutOn("tentwoohooreset"), kSrzTent)) SrzEnd(bed, f);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SrzError("tentwoohooreset", kSrzTent, e); }
                Orig();
            }
            public void Orig() { }
        }
    }
}
