using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Work that is left half done (docs/12339). Four EA bugs, karaokeupgrade OFF, the others ON, switches read per call. No tuning value changes. [verified, decompiled]
    // Counters are would / fixed / errors.
    //
    //   karaokeupgrade  [117591-117593] OFF: the synthesizer upgrade of the karaoke machine starts with the numbers of the other upgrade (called from UfaHook, UpgradeFailAlarm.cs)
    //   paintingstuck   [117594-117596] a started picture is measured with the painter's speed of today, not with the times stored on the easel; counts every look
    //   botstationoff   [117597-117599] the bot making station stays switched on after a cancelled nanite or trait chip
    //   routineupgrade  [117600-117602] the Store's routine machine breaks although the upgrade was cancelled before it could fail
    // No static of ours holds anything of the world.
    public static partial class Fixes
    {
        const int kHfdKaraoke = 117591, kHfdPaint = 117594, kHfdStation = 117597, kHfdRoutine = 117600;
        const BindingFlags kHfdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sHfdSpent = typeof(Easel).GetField("mPaintTimeSpent", kHfdAll), sHfdPerStage = typeof(Easel).GetField("mTimePerStage", kHfdAll),
            sHfdFirst = typeof(Easel).GetField("kTimeToFirstStage", kHfdAll);
        static readonly FieldInfo sHfdUpTime = typeof(UpgradableComponent).GetField("mUpgradeTime", kHfdAll), sHfdUpStart = typeof(UpgradableComponent).GetField("mUpgradeStartTime", kHfdAll);

        static void ApplyHalfDone()
        {
            if (sHfdSpent != null && sHfdPerStage != null && sHfdFirst != null)
            {
                Patch(typeof(Easel), "GetPercentComplete", new Type[] { typeof(Sim) }, typeof(HfdPercentHook), "Hook", "Orig");
                Patch(typeof(Easel), "GetPaintTimeRemaining", new Type[] { typeof(Sim) }, typeof(HfdRemainHook), "Hook", "Orig");
            }
            else AppliedLog().Add("paintingstuck: a field of Easel was not found, not patched");
            Patch(typeof(BotMakingStation.CreateNanites), "Cleanup", Type.EmptyTypes, typeof(HfdNaniteHook), "Hook", "Orig");
            Patch(typeof(BotMakingStation.CreateTraitChip), "Cleanup", Type.EmptyTypes, typeof(HfdChipHook), "Hook", "Orig");
            if (sHfdUpTime != null && sHfdUpStart != null) Patch(typeof(RoutineMachine), "UpdateGeometry", Type.EmptyTypes, typeof(HfdRoutineHook), "Hook", "Orig");
            else AppliedLog().Add("routineupgrade: a field of UpgradableComponent was not found, not patched");
        }

        // The case is there: count it. True: the switch is on, do it.
        static bool HfdCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void HfdError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- karaokeupgrade

        // Before EA's StartUpgrade. The work stage and the end of the order use kUpgradeTuningSingingSynth, only the start is handed the
        // "unbreakable" numbers. Other numbers than these two come from a mod and stay.
        static Handiness.UpgradeTuning HfdStartTuning(Upgrade goal, InteractionInstance inst, Handiness.UpgradeTuning tuning)
        {
            if (goal != Upgrade.SingingSynthesizer) return tuning;
            try
            {
                KaraokeMachine k = inst.Target as KaraokeMachine;
                Handiness.UpgradeTuning own = KaraokeMachine.kUpgradeTuningSingingSynth;
                if (k == null || own == null || own == tuning || k.Repairable == null || tuning != k.Repairable.UpgradeTuning) return tuning;
                if (HfdCase("karaokeupgrade", kHfdKaraoke)) return own;
            }
            catch (Exception e) { HfdError("karaokeupgrade", kHfdKaraoke, e); }
            return tuning;
        }

        // ---- paintingstuck

        // All minutes of the picture on this easel by its own stage times: EA ends the last stage at exactly this sum (GetStageTimeComplete(4)). 0 = none stored.
        static float HfdPictureTime(Easel easel)
        {
            if (easel.CurrentCanvas == null) return 0f;
            float per = (float)sHfdPerStage.GetValue(easel);
            return per > 0f ? (float)sHfdFirst.GetValue(null) + per * 4f : 0f;
        }

        // Do the two totals differ by more than rounding?
        internal static bool HfdOtherSpeed(float stored, float today) { return stored > 0f && Math.Abs(stored - today) > 0.01f; }

        public class HfdPercentHook
        {
            public float Hook(Sim s)
            {
                float ea = Orig(s);
                try
                {
                    Easel easel = (Easel)(object)this;
                    float stored = HfdPictureTime(easel);
                    if (stored <= 0f || !HfdOtherSpeed(stored, Easel.GetTotalPaintTime(s, easel.CurrentCanvas.Size, easel.CurrentCanvas.IsPortrait))) return ea;
                    if (HfdCase("paintingstuck", kHfdPaint)) return (float)sHfdSpent.GetValue(easel) / stored;
                }
                catch (Exception e) { HfdError("paintingstuck", kHfdPaint, e); }
                return ea;
            }
            public float Orig(Sim s) { return 0f; }  // receives Easel.GetPercentComplete's original body
        }

        public class HfdRemainHook
        {
            public float Hook(Sim s)
            {
                float ea = Orig(s);
                try
                {
                    if (!ShortcutOn("paintingstuck")) return ea;
                    Easel easel = (Easel)(object)this;
                    float stored = HfdPictureTime(easel);
                    if (stored > 0f) return stored - (float)sHfdSpent.GetValue(easel);
                }
                catch (Exception e) { HfdError("paintingstuck", kHfdPaint, e); }
                return ea;
            }
            public float Orig(Sim s) { return 0f; }  // receives Easel.GetPaintTimeRemaining's original body
        }

        // ---- botstationoff

        // Did this order leave after it had switched the station on, and not by its normal end? EA's ends by "Finished" switch it off themselves.
        static bool HfdStationLeft(InteractionInstance<Sim, BotMakingStation> order)
        {
            Sim a = order.Actor;
            return order.mCurrentStateMachine != null && a != null && order.Target != null
                && (a.HasExitReason(ExitReason.CancelExternal) || !a.HasExitReason(ExitReason.Finished));
        }

        static void HfdStationOff(Sim actor, BotMakingStation station)
        {
            try
            {
                if (station.HasBeenDestroyed) return;
                foreach (Sim x in station.ActorsUsingMe) if (x != null && x != actor) return;
                if (HfdCase("botstationoff", kHfdStation)) station.SetGeometryState("off");
            }
            catch (Exception e) { HfdError("botstationoff", kHfdStation, e); }
        }

        public class HfdNaniteHook
        {
            public void Hook()
            {
                InteractionInstance<Sim, BotMakingStation> o = (InteractionInstance<Sim, BotMakingStation>)(object)this;
                Sim a = o.Actor;
                BotMakingStation t = o.Target;
                bool left = HfdStationLeft(o);
                Orig();
                if (left) HfdStationOff(a, t);
            }
            public void Orig() { }  // receives BotMakingStation.CreateNanites.Cleanup's original body
        }

        public class HfdChipHook
        {
            public void Hook()
            {
                InteractionInstance<Sim, BotMakingStation> o = (InteractionInstance<Sim, BotMakingStation>)(object)this;
                Sim a = o.Actor;
                BotMakingStation t = o.Target;
                bool left = HfdStationLeft(o);
                Orig();
                if (left) HfdStationOff(a, t);
            }
            public void Orig() { }  // receives BotMakingStation.CreateTraitChip.Cleanup's original body
        }

        // ---- routineupgrade

        // EA's order calls UpdateGeometry right after its loop and then breaks the machine when UpgradeResult says "Failure". That is still the
        // roll of the start: StopUpgrade, which makes "Cancelled" of it, comes later. For an attempt that ended before the failure was due the
        // roll becomes "BadFailure" here: that part of the order does nothing with it, and StopUpgrade makes "Cancelled" of it just the same.
        static void HfdRoutineRoll(RoutineMachine m)
        {
            try
            {
                UpgradableComponent c = m.UpgradableComponent;
                if (c == null || c.UpgradeResult != UpgradeResult.Failure) return;
                bool upgrading = false;
                foreach (Sim x in m.ActorsUsingMe)
                {
                    RoutineMachine.UpgradeBase o = x == null ? null : x.CurrentInteraction as RoutineMachine.UpgradeBase;
                    if (o != null && o.Target == m) upgrading = true;
                }
                if (!upgrading || SimClock.ElapsedTime(TimeUnit.Minutes, (DateAndTime)sHfdUpStart.GetValue(c)) >= (float)sHfdUpTime.GetValue(c)) return;
                if (HfdCase("routineupgrade", kHfdRoutine)) c.UpgradeResult = UpgradeResult.BadFailure;
            }
            catch (Exception e) { HfdError("routineupgrade", kHfdRoutine, e); }
        }

        public class HfdRoutineHook
        {
            private void Hook()
            {
                Orig();
                HfdRoutineRoll((RoutineMachine)(object)this);
            }
            private void Orig() { }  // receives RoutineMachine.UpdateGeometry's original body
        }
    }
}
