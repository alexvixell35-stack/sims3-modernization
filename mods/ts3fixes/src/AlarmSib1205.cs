using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/907 (typed pass of the docs/986 alarm rules, 2026-12-05): alarms an interaction stores in a field and nothing
    // removes when the interaction ends (ALARMNOTEARDOWN, typed: owner, callback, teardown reach over the whole program),
    // and Dispose overrides that call base.Destroy() where EA meant base.Dispose() (DISPOSENOBASE). All switches off.
    //
    // alarmteardown2. [verified, decompiled]
    //  - RabbitHole.MetaRabbitHoleInteraction (the meta-autonomy venue visits: AutonomouslyShopInRabbitHole, GoToCityHall,
    //    AttendShow, AttendGame, VisitHospital, GoForMealInRestaurant, and EnterRabbitHoleWithDate) arms
    //    mNPCFinishedWaitingAlarm on the rabbit hole (TimerFinished: Actor.AddExitReason(Finished)) and then DoLoop(Default).
    //    Nothing ever removes it. When the visit ends early (a cancel, a higher-priority push, a reset), the alarm fires
    //    hours later on the rabbit hole and adds ExitReason.Finished to whatever the Sim does then, ending that interaction.
    //  - RabbitHole.EnterAndExitRabbitHole.InRabbitHole: the same with mFinishedAlarm (TimeToLeaveCallback, 30 minutes).
    //  - Sprinkler.PlayWithSprinkler.Run arms mJumpAlarm on the lot (owner null) and removes it only after its DoLoop on the
    //    normal path; its callback JumpOverSprinkler re-arms itself, so a reset during the play leaves a timer that re-arms
    //    every few minutes for the rest of the session on the dead interaction (NeverPersisted: gone after a reload).
    //  Fix as EA meant: when the interaction ends (its Cleanup, which runs on every end and after a reset), the stored alarm,
    //  if still pending, is removed with EA's own call. The sprinkler's leftover changes nothing a player sees, so it acts for
    //  every Sim; the rabbit-hole alarm ends a later interaction, so household and selected Sims need alarmteardown2hh.
    //  Counters: [7520] stray rabbit-hole alarms removed, [7521] left (switch off or household gate), [7522] errors,
    //  [7523] stray sprinkler alarms removed, [7524] left (switch off), [7525] errors.
    //
    // disposebase3. [verified, decompiled] PinballMachine, PinballMachineDecades and BBallArcade override Dispose and end it
    // with base.Destroy() (a non-virtual call to GameObject.Destroy: unparent, destroy contained objects, take the object out
    // of the object manager) instead of base.Dispose(). GameObject.Dispose never runs for them: Sims' queued interactions on
    // the machine are not purged, alarms it owns (AlarmManager.OnDispose) and its components stay, kEventObjectDisposed is
    // never sent. EA's Destroy call is kept as is (vanilla runs it and it is harmless at that point); after it GameObject.Dispose
    // runs, the order an ordinary deleted object goes through (Destroy, then Dispose). Mechanism of disposebase (Batch582eLogic).
    //  Counters: [7526] base disposes run, [7527] disposes seen with the switch off, [7528] errors.
    //
    // alarmrearm2 (WRONGMANAGER, a typed rule of this pass). [verified, decompiled] GameObject.AddAlarm* on an object that
    // is not a Sim files the alarm in its lot's AlarmManager (Global only with no lot); AlarmManager.Global.RemoveAlarm then
    // finds nothing (handles are per manager), and the reverse holds for a Global alarm removed through the wrapper. EA
    // clears the field anyway, so the old alarm keeps running with no handle and the next arm adds another:
    //  - BeekeepingBox.ProduceHoney stops its repeating "Produce Honey" alarm on Global when the store is full; Harvest
    //    then arms a new one. Every full-then-harvest cycle adds one more repeating alarm (AlwaysPersisted: saved), so
    //    honey comes N times as fast after N cycles.
    //  - BowlingLane.StopTimers removes its daily cosmic on / off alarms on Global; DoReset then StartTimers arms a new
    //    pair: one more saved pair per lane reset on an arcade lot.
    //  - CrowdMonster.ProcessEvent(kShowEnd) removes the previous "DestroyCrowd" alarm (armed on Global) through the
    //    wrapper: with two show ends within an hour the first alarm clears the crowd of the next show mid-show, and the
    //    second then dereferences the null crowd (a script error in the alarm callback).
    //  Fix as EA meant: after EA's own remove, the old handle is removed again in the manager that holds it. Object
    //  timers, no Sim choice: no household split. Saves that already hold duplicates keep them (no save work).
    //  Counters: [7529] old alarms removed in the right manager, [7530] seen with the switch off, [7531] errors.
    public static partial class Fixes
    {
        static readonly Type sAsSprinklerPlay = typeof(Sprinkler).GetNestedType("PlayWithSprinkler", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sAsJumpAlarm = sAsSprinklerPlay != null ? sAsSprinklerPlay.GetField("mJumpAlarm", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
        static readonly FieldInfo sAsEnterExitAlarm = typeof(RabbitHole.EnterAndExitRabbitHole).GetField("mFinishedAlarm", BindingFlags.Instance | BindingFlags.NonPublic);
        // runtime interaction type -> its MetaRabbitHoleInteraction<,> wait-alarm field (null: not a meta visit)
        static readonly Dictionary<Type, FieldInfo> sAsMetaField = new Dictionary<Type, FieldInfo>();

        static void ApplyAlarmSib1205()
        {
            if (sAsSprinklerPlay == null || sAsJumpAlarm == null) AppliedLog().Add("alarmteardown2: not found: Sprinkler.PlayWithSprinkler.mJumpAlarm");
            else Patch(sAsSprinklerPlay, "Cleanup", Type.EmptyTypes, typeof(AsSprinklerCleanupHook), "CleanupHook", "CleanupOrig");
            if (sAsEnterExitAlarm == null) AppliedLog().Add("alarmteardown2: not found: RabbitHole.EnterAndExitRabbitHole.mFinishedAlarm");
            // MetaRabbitHoleInteraction<,> and RabbitHoleInteraction<,> are generic (their Cleanup cannot be swapped once for
            // all closed types): the end of every interaction is InteractionInstance.Cleanup, which every override chains to.
            Patch(typeof(InteractionInstance), "Cleanup", Type.EmptyTypes, typeof(AsIiCleanupHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(PinballMachine), "Dispose", Type.EmptyTypes, typeof(BDb3PinballHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(PinballMachineDecades), "Dispose", Type.EmptyTypes, typeof(BDb3DecadesHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(BBallArcade), "Dispose", Type.EmptyTypes, typeof(BDb3ArcadeHook), "DisposeHook", "DisposeOrig");
            if (sAsHoney == null || sAsCosmicOn == null || sAsCosmicOff == null || sAsCrowdAlarm == null) AppliedLog().Add("alarmrearm2: not found: a BeekeepingBox / BowlingLane / CrowdMonster alarm field");
            Patch(typeof(BeekeepingBox), "ProduceHoney", Type.EmptyTypes, typeof(AsHoneyHook), "ProduceHoneyHook", "ProduceHoneyOrig");
            if (sAsLane != null) Patch(sAsLane, "StopTimers", Type.EmptyTypes, typeof(AsBowlingHook), "StopTimersHook", "StopTimersOrig");
            Patch(typeof(CrowdMonster), "ProcessEvent", new Type[] { typeof(ShowEventType) }, typeof(AsCrowdHook), "ProcessEventHook", "ProcessEventOrig");
        }

        static FieldInfo AsMetaField(Type t)
        {
            FieldInfo f;
            if (sAsMetaField.TryGetValue(t, out f)) return f;
            f = null;
            for (Type b = t; b != null && b != typeof(InteractionInstance); b = b.BaseType)
                if (b.IsGenericType && b.GetGenericTypeDefinition() == typeof(RabbitHole.MetaRabbitHoleInteraction<,>))
                { f = b.GetField("mNPCFinishedWaitingAlarm", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); break; }
            sAsMetaField[t] = f;  // one entry per interaction type: bounded by the game's type count
            return f;
        }

        // At the end of an interaction: a pending rabbit-hole wait alarm of a meta visit or EnterAndExitRabbitHole is removed.
        // Alarm work only: safe in a Cleanup that runs during a reset.
        static void AsRabbitHoleEnd(InteractionInstance me)
        {
            if (me == null || me is IImmediateInteraction) return;
            FieldInfo f = AsMetaField(me.GetType());
            FieldInfo g = sAsEnterExitAlarm != null && me is RabbitHole.EnterAndExitRabbitHole ? sAsEnterExitAlarm : null;
            if (f == null && g == null) return;
            try
            {
                GameObject rh = me.Target as GameObject;
                if (rh == null) return;
                Sim a = me.InstanceActor;
                bool acts = AlarmSib1205Core.Acts(ShortcutOn("alarmteardown2"), ShortcutOn("alarmteardown2hh"), IsPlayerSim(a));
                for (int i = 0; i < 2; i++)
                {
                    FieldInfo fi = i == 0 ? f : g;
                    if (fi == null) continue;
                    AlarmHandle h = (AlarmHandle)fi.GetValue(me);
                    if (!AlarmSib1205Core.Stray(h != AlarmHandle.kInvalidHandle, rh.GetTimeLeft(h, TimeUnit.Minutes))) continue;
                    if (!acts) { PatchCounters()[7521]++; continue; }
                    rh.RemoveAlarm(h);
                    fi.SetValue(me, AlarmHandle.kInvalidHandle);
                    PatchCounters()[7520]++;
                }
            }
            catch (Exception) { PatchCounters()[7522]++; }
        }

        static void AsSprinklerEnd(InteractionInstance me)
        {
            try
            {
                if (me == null || sAsJumpAlarm == null) return;
                AlarmHandle h = (AlarmHandle)sAsJumpAlarm.GetValue(me);
                GameObject s = me.Target as GameObject;
                if (h == AlarmHandle.kInvalidHandle || s == null || s.LotCurrent == null || s.LotCurrent.AlarmManager == null) return;
                AlarmManager am = s.LotCurrent.AlarmManager;
                if (!AlarmSib1205Core.Stray(true, am.GetTimeLeft(h, TimeUnit.Minutes))) return;
                if (!ShortcutOn("alarmteardown2")) { PatchCounters()[7524]++; return; }
                am.RemoveAlarm(h);       // EA's own call at the end of Run
                sAsJumpAlarm.SetValue(me, AlarmHandle.kInvalidHandle);
                PatchCounters()[7523]++;
            }
            catch (Exception) { PatchCounters()[7525]++; }
        }

        public class AsIiCleanupHook
        {
            public void CleanupHook()
            {
                try { CleanupOrig(); }
                finally { AsRabbitHoleEnd((InteractionInstance)(object)this); }
            }
            public void CleanupOrig() { } // receives InteractionInstance.Cleanup
        }
        public class AsSprinklerCleanupHook
        {
            public void CleanupHook()
            {
                try { CleanupOrig(); }
                finally { AsSprinklerEnd((InteractionInstance)(object)this); }
            }
            public void CleanupOrig() { } // receives Sprinkler.PlayWithSprinkler.Cleanup
        }

        // ---- disposebase3: GameObject.Dispose after the override (whose last call is EA's base.Destroy()) ----
        static bool Db3Before()
        {
            if (DbRunBase(ShortcutOn("disposebase3"))) return true;
            PatchCounters()[7527]++;
            return false;
        }
        public abstract class BDb3PinballHook : GameObject
        {
            public void DisposeHook()
            {
                DisposeOrig();
                if (!Db3Before()) return;
                try { base.Dispose(); PatchCounters()[7526]++; } catch (Exception) { PatchCounters()[7528]++; }
            }
            public void DisposeOrig() { } // receives PinballMachine.Dispose
        }
        public abstract class BDb3DecadesHook : GameObject
        {
            public void DisposeHook()
            {
                DisposeOrig();
                if (!Db3Before()) return;
                try { base.Dispose(); PatchCounters()[7526]++; } catch (Exception) { PatchCounters()[7528]++; }
            }
            public void DisposeOrig() { } // receives PinballMachineDecades.Dispose
        }
        public abstract class BDb3ArcadeHook : GameObject
        {
            public void DisposeHook()
            {
                DisposeOrig();
                if (!Db3Before()) return;
                try { base.Dispose(); PatchCounters()[7526]++; } catch (Exception) { PatchCounters()[7528]++; }
            }
            public void DisposeOrig() { } // receives BBallArcade.Dispose
        }

        // ---- alarmrearm2: the old handle removed again in the manager that holds it ----
        const BindingFlags kAsInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sAsHoney = typeof(BeekeepingBox).GetField("mHoneyProductionAlarm", kAsInst);
        // BowlingLane is internal to Sims3GameplayObjects: by name, as BowlingLane.cs does
        static readonly Type sAsLane = typeof(BeekeepingBox).Assembly.GetType("Sims3.Gameplay.Objects.HobbiesSkills.BowlingLane");
        static readonly FieldInfo sAsCosmicOn = sAsLane != null ? sAsLane.GetField("mCosmicOnAlarm", kAsInst) : null;
        static readonly FieldInfo sAsCosmicOff = sAsLane != null ? sAsLane.GetField("mCosmicOffAlarm", kAsInst) : null;
        static readonly FieldInfo sAsCrowdAlarm = typeof(CrowdMonster).GetField("mDestroyCrowdAlarm", kAsInst);

        static AlarmHandle AsGet(FieldInfo f, object o)
        {
            try { return f != null ? (AlarmHandle)f.GetValue(o) : AlarmHandle.kInvalidHandle; }
            catch (Exception) { PatchCounters()[7531]++; return AlarmHandle.kInvalidHandle; }
        }

        // before = the handle EA held, after = the field once EA's code ran. EA cleared or replaced it: remove the old
        // handle in the manager that holds it (lotSide: through the GameObject wrapper, the lot's manager; else Global).
        static void AsRearm(GameObject o, AlarmHandle before, AlarmHandle after, bool lotSide)
        {
            if (o == null || !AlarmSib1205Core.Rearmed(before != AlarmHandle.kInvalidHandle, before != after)) return;
            if (!ShortcutOn("alarmrearm2")) { PatchCounters()[7530]++; return; }
            try
            {
                if (lotSide) o.RemoveAlarm(before); else AlarmManager.Global.RemoveAlarm(before);
                PatchCounters()[7529]++;
            }
            catch (Exception) { PatchCounters()[7531]++; }
        }

        public class AsHoneyHook
        {
            public void ProduceHoneyHook()
            {
                GameObject me = (GameObject)(object)this;
                AlarmHandle h = AsGet(sAsHoney, me);
                ProduceHoneyOrig();
                AsRearm(me, h, AsGet(sAsHoney, me), true);
            }
            public void ProduceHoneyOrig() { } // receives BeekeepingBox.ProduceHoney
        }
        public class AsBowlingHook
        {
            public void StopTimersHook()
            {
                GameObject me = (GameObject)(object)this;
                AlarmHandle on = AsGet(sAsCosmicOn, me), off = AsGet(sAsCosmicOff, me);
                StopTimersOrig();
                AsRearm(me, on, AsGet(sAsCosmicOn, me), true);
                AsRearm(me, off, AsGet(sAsCosmicOff, me), true);
            }
            public void StopTimersOrig() { } // receives BowlingLane.StopTimers
        }
        public class AsCrowdHook
        {
            public void ProcessEventHook(ShowEventType e)
            {
                GameObject me = (GameObject)(object)this;
                AlarmHandle h = AsGet(sAsCrowdAlarm, me);
                ProcessEventOrig(e);
                AsRearm(me, h, AsGet(sAsCrowdAlarm, me), false);
            }
            public void ProcessEventOrig(ShowEventType e) { } // receives CrowdMonster.ProcessEvent
        }

        // ---- harness check: AlarmSib1205Check("alarmteardown2" | "disposebase3", "run" | "result") ----
        public static object AlarmSib1205Check(string sw, string what)
        {
            int first = sw == "alarmteardown2" ? 7520 : sw == "disposebase3" ? 7526 : sw == "alarmrearm2" ? 7529 : -1;
            if (first < 0) return "AlarmSib1205Check <alarmteardown2|disposebase3|alarmrearm2> <run|result>";
            string[] names = sw == "disposebase3" ? new[] { "base disposes run", "seen with switch off", "errors" }
                : sw == "alarmrearm2" ? new[] { "old alarms removed in the right manager", "seen with switch off", "errors" }
                : new[] { "rabbit-hole alarms removed", "left (off or gate)", "errors", "sprinkler alarms removed", "sprinkler left (off)", "sprinkler errors" };
            string counters = B582Counters(sw, first, names, sw == "alarmteardown2" && sAsJumpAlarm == null ? "Sprinkler.PlayWithSprinkler.mJumpAlarm" : "");
            if (what == "result") return counters;
            if (what != "run") return "AlarmSib1205Check " + sw + " <run|result>";
            bool on = ShortcutOn(sw);
            if (sw == "alarmrearm2")
            {
                bool found = sAsHoney != null && sAsCosmicOn != null && sAsCosmicOff != null && sAsCrowdAlarm != null;
                bool fixedRa = on && found && AlarmSib1205Core.Rearmed(true, true) && !AlarmSib1205Core.Rearmed(true, false);
                bool ctl = !AlarmSib1205Core.Rearmed(false, true);
                return B582Line(sw, on, "old handle removed in its own manager (fields found=" + found + ")", fixedRa, "no old handle / unchanged -> EA=" + ctl, ctl, "", counters);
            }
            if (sw == "disposebase3")
                return B582Line(sw, on, "GameObject.Dispose runs after the override", DbRunBase(on), "switch off keeps EA's skip=" + !DbRunBase(false), !DbRunBase(false), "", counters);
            bool fixedNow = on && AlarmSib1205Core.Stray(true, 120f) && AlarmSib1205Core.Acts(true, false, false);
            bool controls = !AlarmSib1205Core.Stray(false, 120f) && !AlarmSib1205Core.Stray(true, 0f) && !AlarmSib1205Core.Acts(false, true, false)
                && !AlarmSib1205Core.Acts(true, false, true);
            string meta = AsMetaField(typeof(RabbitHole.EnterRabbitHoleWithDate)) != null ? "meta field found" : "meta field MISSING";
            return B582Line(sw, on, "pending stored alarm removed at the interaction's end (" + meta + ")", fixedNow && meta == "meta field found",
                "fired / invalid / off / household without gate -> EA=" + controls, controls, "", counters);
        }
    }
}
