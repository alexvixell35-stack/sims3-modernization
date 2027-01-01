using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Seasons that do not go along on a trip, and a fixed full moon whose night goes on after the option was changed (docs/12710). Three switches, all ON by default (EA bugs). No tuning
    // change, nothing new in a save. [verified, decompiled] each.
    //   seasonoptions  while a town is loaded the season, length and weather options are kept in that town only. University and the future make their
    //     seasons anew when they are opened for the first time, by a trip or from Edit Town, from the options of the computer, so what the player had
    //     switched off is on there. Noted when home is left, put in when the new seasons are made. A town that has its seasons already keeps them.
    //   seasonreturn   SimClockUtils moves the clock on to the next Monday when the family is back in a saved university town, and moves the end of the
    //     season along, but not its start nor the time of the last update: the first update then counts the skipped days as season gone by.
    //   moonoption     only for a moon that the options hold fixed on full: another fixed phase chosen in the night shows at once, but the events of the
    //     full-moon night go on until sunrise. Now EA's sunrise event runs then: no more zombies, those of that night turn back, the light goes. A werewolf
    //     has a sunrise alarm of their own and stays changed until then. With the normal cycle a new phase shows the next morning only (the native
    //     lock, docs/6701, EA's design): the moon is still full that night, and so the night is left alone.
    //     The hook is MoApplyHook in MoonOptions.cs.
    public static partial class Fixes
    {
        const int kSgoOpt = 123300;   // arrivals without the options (off) / with them (on) / errors / settings carried
        const int kSgoBack = 123310;  // season jumps (off) / seasons kept (on) / errors
        const int kSgoMoon = 123320;  // nights that went on (off) / ended (on) / errors

        static readonly FieldInfo sSgoInst = typeof(SeasonsManager).GetField("sInstance", kMoAll), sSgoProg = typeof(SeasonsManager).GetField("mProgressManager", kMoAll),
            sSgoLast = typeof(SeasonsManager).GetField("mLastUpdateTime", kMoAll), sSgoStart = sSgoProg == null ? null : sSgoProg.FieldType.GetField("mStartTime", kMoAll);
        static readonly MethodInfo sSgoSunrise = typeof(LunarCycleManager).GetMethod("CreateSolarEvent", kMoAll, null, Type.EmptyTypes, null);

        delegate void SgoRun();

        // The options of the home that was just left, for a trip or for another town in Edit Town. Kept until the way back or the main menu. Not in the save.
        sealed class SgoOptions
        {
            internal readonly List<Season> Seasons = new List<Season>();
            internal readonly List<uint> Length = new List<uint>();
            internal readonly List<bool> On = new List<bool>();
            internal readonly List<Weather> Kinds = new List<Weather>();
            internal readonly List<bool> Comes = new List<bool>();
        }
        static SgoOptions sSgoHome;

        static void ApplySeasonsGo()
        {
            string missing = sSgoInst == null ? "sInstance" : sSgoProg == null ? "mProgressManager" : sSgoLast == null ? "mLastUpdateTime" : sSgoStart == null ? "ProgressManager.mStartTime" : null;
            if (missing != null) AppliedLog().Add("seasonoptions, seasonreturn: not found: SeasonsManager." + missing);
            else
            {
                Patch(typeof(SeasonsManager), "Shutdown", Type.EmptyTypes, typeof(SgoLeaveHook), "ShutdownHook", "ShutdownOrig");
                Patch(typeof(SeasonsManager), "PreWorldStartup", Type.EmptyTypes, typeof(SgoLeaveHook), "BeforeHook", "BeforeOrig");
                Patch(typeof(SeasonsManager), "OnStartup", Type.EmptyTypes, typeof(SgoArriveHook), "StartupHook", "StartupOrig");
                Patch(typeof(SeasonsManager), "AdjustSeasonTimeValues", new Type[] { typeof(float) }, typeof(SgoClockHook), "AdjustHook", "AdjustOrig");
            }
            if (sSgoSunrise == null || sFnAlarm == null) AppliedLog().Add("moonoption: not found: LunarCycleManager.CreateSolarEvent / mZombieAlarm");
        }

        // ---- seasonoptions
        // From the order to travel until the family has arrived. The way home is not meant: home has its own options.
        static bool SgoGoing() { return GameStates.IsTravelling && GameStates.IsStartingVacation; }

        // Edit Town opens university, the future or a vacation world, visited before or not. Not the way back from there, nor to home's own map.
        static bool SgoEditing() { return GameStates.sEditOtherWorldData != null && GameStates.sEditOtherWorldData.mState == GameStates.EditOtherWorldData.EditOtherWorldState.EditOtherWorld; }

        static SgoOptions SgoRead()
        {
            SgoOptions o = new SgoOptions();
            foreach (Season s in Enum.GetValues(typeof(Season)))
            {
                o.Seasons.Add(s);
                o.Length.Add(SeasonsManager.GetSeasonLength(s));
                o.On.Add(SeasonsManager.GetSeasonEnabled(s));
            }
            foreach (Weather w in Enum.GetValues(typeof(Weather)))
            {
                o.Kinds.Add(w);
                o.Comes.Add(SeasonsManager.IsWeatherEnabled(w));
            }
            return o;
        }

        // The settings that differ here; with set they are put in, by EA's own setters. No season is begun by hand: when the one that runs is switched off,
        // the setter lets it end as it does for the player.
        static int SgoDiffer(SgoOptions o, bool set)
        {
            int n = 0;
            for (int i = 0; i < o.Seasons.Count; i++)
            {
                if (SeasonsManager.GetSeasonLength(o.Seasons[i]) == o.Length[i]) continue;
                n++;
                if (set) SeasonsManager.SetSeasonLength(o.Seasons[i], o.Length[i]);
            }
            for (int i = 0; i < o.Seasons.Count; i++)
            {
                if (SeasonsManager.GetSeasonEnabled(o.Seasons[i]) == o.On[i]) continue;
                n++;
                if (set) SeasonsManager.SetSeasonEnabled(o.Seasons[i], o.On[i]);
            }
            for (int i = 0; i < o.Kinds.Count; i++)
            {
                if (SeasonsManager.IsWeatherEnabled(o.Kinds[i]) == o.Comes[i]) continue;
                n++;
                if (set) SeasonsManager.SetWeatherEnabled(o.Kinds[i], o.Comes[i]);
            }
            if (set && n > 0) SeasonsManager.ResetWeatherQueue();  // as the options window does
            return n;
        }

        public class SgoLeaveHook
        {
            public static void ShutdownHook()
            {
                try
                {
                    object m = sSgoInst.GetValue(null);
                    bool going = SgoGoing();
                    if (!going && !SgoEditing()) sSgoHome = null;
                    // from one town to the next in Edit Town the note stays that of home
                    else if (m != null && sSgoProg.GetValue(m) != null && (going || sSgoHome == null)) sSgoHome = SgoRead();
                }
                catch (ResetException) { throw; }
                catch (Exception) { sSgoHome = null; PatchCounters()[kSgoOpt + 2]++; }
                ShutdownOrig();
            }
            public static void ShutdownOrig() { }

            // EA calls this before any world file is loaded, in worlds without seasons too. After the main menu EA has cleared the trip and the Edit Town
            // data and those of the save are not in yet, so the note of the last game goes here. On a trip and between towns in Edit Town they are set.
            // (Not PersistStatic.MainMenuLoading: ImportTravellingHousehold sets it back to true on a trip before the new seasons are made.)
            public static void BeforeHook()
            {
                if (!SgoGoing() && !SgoEditing()) sSgoHome = null;
                BeforeOrig();
            }
            public static void BeforeOrig() { }
        }

        public class SgoArriveHook
        {
            public void StartupHook()
            {
                bool made = sSgoProg.GetValue(this) == null;  // false: the seasons came out of a save
                StartupOrig();
                if (!SgoGoing() && !SgoEditing()) sSgoHome = null;  // the family is home
                if (!made || sSgoHome == null) return;
                int[] c = PatchCounters();
                try
                {
                    if (SgoDiffer(sSgoHome, false) == 0) return;
                    if (!ShortcutOn("seasonoptions")) { c[kSgoOpt]++; return; }
                    c[kSgoOpt + 3] += SgoDiffer(sSgoHome, true);
                    c[kSgoOpt + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSgoOpt + 2]++; }
            }
            public void StartupOrig() { }
        }

        // ---- seasonreturn
        static void SgoMove(FieldInfo f, object o, float days)
        {
            DateAndTime t = (DateAndTime)f.GetValue(o);
            if (t == DateAndTime.Invalid) return;
            t = SimClock.Add(t, TimeUnit.Days, days);
            DateAndTime now = SimClock.CurrentTime();
            f.SetValue(o, t > now ? now : t);
        }

        public class SgoClockHook
        {
            // Before EA's body: that one draws the weather of the next week anew, and asks the season's start for it.
            public static void AdjustHook(float numDays)
            {
                int[] c = PatchCounters();
                try
                {
                    object m = sSgoInst.GetValue(null), p = m == null ? null : sSgoProg.GetValue(m);
                    if (p != null && numDays > 0f)
                    {
                        if (!ShortcutOn("seasonreturn")) c[kSgoBack]++;
                        else
                        {
                            SgoMove(sSgoStart, p, numDays);
                            SgoMove(sSgoLast, m, numDays);
                            c[kSgoBack + 1]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSgoBack + 2]++; }
                AdjustOrig(numDays);
            }
            public static void AdjustOrig(float numDays) { }
        }

        // ---- moonoption
        // After the moon page of the options was applied. The zombie alarm is there from sunset to sunrise of a full-moon night and at no other time. The
        // phase read here is tonight's: a new one shows at once only when a fixed phase was in force already, else this returns with the moon still full.
        static void SgoMoonChosen()
        {
            int[] c = PatchCounters();
            try
            {
                if (sSgoSunrise == null || sFnAlarm == null || !GameUtils.IsInstalled(ProductVersion.EP7) || World.GetLunarPhase() == 0) return;
                if ((AlarmHandle)sFnAlarm.GetValue(null) == AlarmHandle.kInvalidHandle) return;
                if (!ShortcutOn("moonoption")) { c[kSgoMoon]++; return; }
                ((SgoRun)Bind(typeof(SgoRun), null, sSgoSunrise))();
                c[kSgoMoon + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSgoMoon + 2]++; }
        }
    }
}
