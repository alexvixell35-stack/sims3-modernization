using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Full-moon nights and zombies (docs/6702). Six switches, all ON by default. No tuning value changes. Counters: would / fixed /
    // errors. [verified, decompiled] each.
    //   fullmoonresume     [56040-56042] LunarCycleManager.CreateLunarCycle (once per world load) only sets alarms for the next sunset,
    //     so a save loaded during a full-moon night has no more zombie spawns and no full-moon light. Both are started again, five
    //     minutes later: NRaas Overwatch keeps a moon phase of its own and sets it only after the load.
    //   moonendclean       [56043-56045] EndLunarCycle (world exit) forgets the zombie spawn alarm and the static list of tonight's
    //     zombies, which keeps the old world's Sims in memory until the next sunrise.
    //   zombiepickfit      [56046-56048] a full-moon pick (IsZombifiable) may be a Sim who cannot turn: a ghost, a pregnant Sim, a
    //     transformed one. It uses up one of the tuned picks, or is moved to the lot for nothing. The moodlet's own tests are asked.
    //   zombiebiteagain    [56049-56051] a Sim bitten by a second zombie before the first bite took effect runs ApplyZombieEffect
    //     again. The moodlet is only renewed, no outfit comes, and the wait for it never ends.
    //   zombiedeathsocials [56052-56054] Urnstone.KillSim hides the socials of a dying Sim and then removes its moodlets. Taking a
    //     zombie moodlet away shows them again, so others chat with the dying Sim.
    //   moondialfx         [56055-56057] MoonDial.StartLunarFX forgets the effect that still plays. EA stops it first. NRaas Overwatch
    //     does not, and asks for the wrong picture: a dial shows the full moon on a new-moon day, and the pictures pile up.
    public static partial class Fixes
    {
        const int kFnResume = 56040, kFnEnd = 56043, kFnFit = 56046, kFnBite = 56049, kFnDeath = 56052, kFnDial = 56055;
        const BindingFlags kFnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sFnAlarm = typeof(LunarCycleManager).GetField("mZombieAlarm", kFnAll);
        static readonly FieldInfo sFnZombies = typeof(LunarCycleManager).GetField("sFullMoonZombies", kFnAll);
        static readonly FieldInfo sFnLight = typeof(LunarCycleManager).GetField("mLunarEffectsAlarm", kFnAll);
        static readonly FieldInfo sFnDialFx = typeof(MoonDial).GetField("mLunarFX", kFnAll);
        static readonly FieldInfo sFnLightDelay = typeof(LunarCycleManager).GetField("kLunarEffectsDelayHours", kFnAll);
        static readonly MethodInfo sFnSpawn = typeof(LunarCycleManager).GetMethod("PossiblySpawnZombie", kFnAll, null, Type.EmptyTypes, null);

        // One would / fixed count; true when the switch is on.
        static bool FnOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplyFullMoonNight()
        {
            if (ShortcutOn("fullmoonresume"))
            {
                if (sFnAlarm == null || sFnLight == null || sFnLightDelay == null || sFnSpawn == null) AppliedLog().Add("fullmoonresume: not found: LunarCycleManager.mZombieAlarm / mLunarEffectsAlarm / kLunarEffectsDelayHours / PossiblySpawnZombie");
                else Patch(typeof(LunarCycleManager), "CreateLunarCycle", Type.EmptyTypes, typeof(FnStartHook), "StartHook", "StartOrig");
            }
            if (ShortcutOn("moonendclean"))
            {
                if (sFnAlarm == null || sFnZombies == null) AppliedLog().Add("moonendclean: not found: LunarCycleManager.mZombieAlarm / sFullMoonZombies");
                else Patch(typeof(LunarCycleManager), "EndLunarCycle", Type.EmptyTypes, typeof(FnEndHook), "EndHook", "EndOrig");
            }
            if (ShortcutOn("zombiepickfit"))
                Patch(typeof(LunarCycleManager), "IsZombifiable", new Type[] { typeof(SimDescription) }, typeof(FnPickHook), "FitHook", "FitOrig");
            if (ShortcutOn("zombiebiteagain"))
            {
                Type t = typeof(Sim).GetNestedType("ApplyZombieEffect", BindingFlags.Public | BindingFlags.NonPublic);
                if (t == null) AppliedLog().Add("zombiebiteagain: not found: Sim.ApplyZombieEffect");
                else Patch(t, "Run", Type.EmptyTypes, typeof(FnBiteHook), "BiteHook", "BiteOrig");
            }
            if (ShortcutOn("zombiedeathsocials"))
                Patch(typeof(BuffTransformation.BuffTransformationInstance), "RemoveEffects", new Type[] { typeof(Sim), typeof(BuffInstance) }, typeof(FnDeathHook), "EffectsHook", "EffectsOrig");
            if (ShortcutOn("moondialfx"))
            {
                if (sFnDialFx == null) AppliedLog().Add("moondialfx: not found: MoonDial.mLunarFX");
                else Patch(typeof(MoonDial), "StartLunarFX", new Type[] { typeof(string) }, typeof(FnDialHook), "DialHook", "DialOrig");
            }
        }

        // Pure: hours since the last sunset, at this hour of the day.
        internal static float FnSinceSunset(float hour, float sunset) { return hour >= sunset ? hour - sunset : hour + 24f - sunset; }

        // Pure: is this Sim dying (EA has set how, and it is no ghost yet)?
        internal static bool FnDying(bool hasDeathStyle, bool ghost) { return hasDeathStyle && !ghost; }

        public class FnStartHook
        {
            public static void StartHook()
            {
                StartOrig();
                // the phase may still change: Overwatch sets its own one minute after the load. 5 minutes is EA's first delay of the zombie alarm.
                try { if (SimClock.IsNightTime()) AlarmManager.Global.AddAlarm(5f, TimeUnit.Minutes, FnResume, "Ts3Fixes.FullMoonResume", AlarmType.NeverPersisted, null); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFnResume + 2]++; }
            }
            public static void StartOrig() { }
        }

        // A full-moon night goes on after a load: the last lines of TriggerLunarEvents. The first wave, the notice and the moonrise event are not repeated.
        static void FnResume()
        {
            try
            {
                if (!SimClock.IsNightTime() || !SimClock.IsFullMoon() || (AlarmHandle)sFnAlarm.GetValue(null) != AlarmHandle.kInvalidHandle) return;
                if (!FnOn("fullmoonresume", kFnResume)) return;
                AlarmHandle h = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), sFnSpawn),
                    LunarCycleManager.kTimeBetweenZombieSpawnChecks, TimeUnit.Minutes, "Alarm for spawning zombies", AlarmType.NeverPersisted, null);
                AlarmManager.Global.AlarmWillYield(h);
                sFnAlarm.SetValue(null, h);  // EA's sunrise event removes it
                // no light alarm: Overwatch's "disable full moon lighting" took it away
                if ((AlarmHandle)sFnLight.GetValue(null) != AlarmHandle.kInvalidHandle
                    && FnSinceSunset(SimClock.CurrentTime().Hour, World.GetSunsetTime()) >= (float)sFnLightDelay.GetValue(null)) World.SetLightingValues(LightTuning.FullMoon);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFnResume + 2]++; }
        }

        public class FnDialHook
        {
            public void DialHook(string fxName)
            {
                // EA's own callers stop the effect first, so a dial that has one already shows today's phase
                if (sFnDialFx.GetValue(this) != null && FnOn("moondialfx", kFnDial)) return;
                DialOrig(fxName);
            }
            public void DialOrig(string fxName) { }
        }

        public class FnEndHook
        {
            public static void EndHook()
            {
                EndOrig();
                try
                {
                    AlarmHandle h = (AlarmHandle)sFnAlarm.GetValue(null);
                    List<SimDescription> zombies = (List<SimDescription>)sFnZombies.GetValue(null);
                    if (h == AlarmHandle.kInvalidHandle && zombies.Count == 0) return;
                    if (!FnOn("moonendclean", kFnEnd)) return;
                    AlarmManager.Global.RemoveAlarm(h);
                    sFnAlarm.SetValue(null, AlarmHandle.kInvalidHandle);
                    zombies.Clear();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFnEnd + 2]++; }
            }
            public static void EndOrig() { }
        }

        // Would BuffManager.AddElement(Zombie) take this Sim? The tests of BuffManager.AddBuff, in its order.
        static bool FnFits(SimDescription d)
        {
            if (d.IsGhost || d.IsPregnant || d.DeathStyle != SimDescription.DeathType.None) return false;
            BuffInstance zombie;
            if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.Zombie, out zombie)) return true;
            if ((d.GetCASAGSAvailabilityFlags() & zombie.mBuff.AvailabilityFlags) == 0) return false;
            Sim sim = d.CreatedSim;
            if (sim == null || sim.BuffManager == null) return true;  // not in the world: nothing more to ask
            if (!zombie.mBuff.ShouldAdd(sim.BuffManager, MoodAxis.None, int.MaxValue)) return false;
            foreach (BuffInstance b in sim.BuffManager.List) if (b.mBuff.ShouldBlock(zombie.mBuff)) return false;
            return true;
        }

        public class FnPickHook
        {
            public static bool FitHook(SimDescription simdesc)
            {
                if (!FitOrig(simdesc)) return false;
                try { if (!FnFits(simdesc) && FnOn("zombiepickfit", kFnFit)) return false; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFnFit + 2]++; }
                return true;
            }
            public static bool FitOrig(SimDescription simdesc) { return false; }
        }

        public class FnBiteHook
        {
            public bool BiteHook()
            {
                try
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    if (s != null && s.BuffManager != null && s.BuffManager.HasAnyElement(BuffNames.Zombie, BuffNames.PermaZombie) && FnOn("zombiebiteagain", kFnBite)) return true;  // already turned
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFnBite + 2]++; }
                return BiteOrig();
            }
            public bool BiteOrig() { return true; }
        }

        public class FnDeathHook
        {
            public void EffectsHook(Sim actor, BuffInstance bi)
            {
                SimDescription d = actor == null ? null : actor.SimDescription;
                bool hidden = d != null && !d.ShowSocialsOnSim && FnDying(d.DeathStyle != SimDescription.DeathType.None, d.IsGhost);
                EffectsOrig(actor, bi);
                if (hidden && d.ShowSocialsOnSim && FnOn("zombiedeathsocials", kFnDeath)) d.ShowSocialsOnSim = false;
            }
            public void EffectsOrig(Sim actor, BuffInstance bi) { }
        }
    }
}
