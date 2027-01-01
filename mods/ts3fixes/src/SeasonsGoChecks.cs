using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of SeasonsGo.cs (docs/12710). Each is one step. Real: EA's making and closing of the seasons, its own setters, its one update, the
    // options window's apply. Forced: the town's own seasons are put aside and stand-ins used, "on a trip" and "another town in Edit Town" are set
    // without leaving, the clock, the moon. Everything is put back in the same step. Test game only, never saved.
    public static partial class Fixes
    {
        delegate string SgoStep();

        public static object SeasonOptionsCheck(string what) { return SgoCheck("seasonoptions", what, kSgoOpt, SgoOptForce); }
        public static object SeasonReturnCheck(string what) { return SgoCheck("seasonreturn", what, kSgoBack, SgoBackForce); }
        public static object MoonOptionCheck(string what) { return SgoCheck("moonoption", what, kSgoMoon, SgoMoonForce); }

        static object SgoCheck(string sw, string what, int slot, SgoStep force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what != "force") line += "force|result";
                else
                {
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += force();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static SgoRun SgoCall(Type t, object o, string name) { return (SgoRun)Bind(typeof(SgoRun), o, t.GetMethod(name, kMoAll, null, Type.EmptyTypes, null)); }

        // The town's own seasons put aside; the next question for Seasons makes new ones, as in a town that has none.
        static SeasonsManager SgoPark()
        {
            SeasonsManager own = (SeasonsManager)sSgoInst.GetValue(null);
            if (own == null || sSgoProg.GetValue(own) == null) return null;
            sSgoInst.SetValue(null, null);
            SeasonsManager.PreWorldStartup();
            return own;
        }

        static void SgoUnpark(SeasonsManager own)
        {
            if (sSgoInst.GetValue(null) != null) SeasonsManager.Shutdown();
            sSgoInst.SetValue(null, own);
            SeasonsManager.PreWorldStartup();
            sSgoHome = null;
            SgoCall(typeof(SeasonsManager), own, "RestoreWeatherEffects")();
            if (SeasonsManager.CurrentSeason != Season.Fall) EventTracker.SendEvent(new SeasonTransitionEvent(SeasonsManager.CurrentSeason, Season.Fall));  // the stand-ins had told the town of a fall
            EventTracker.SendEvent(EventTypeId.kCurrentSeasonLengthChanged);  // the holiday is worked out again from the town's own season
        }

        // Home, made from the computer's options; then the player changes three of them. Null when it stands, else what is missing.
        static string SgoHomeMade(out uint longer)
        {
            longer = 0u;
            if (!SeasonsManager.Enabled) return "stand-in for home made False; verdict: SETUP";
            uint len = SeasonsManager.GetSeasonLength(Season.Summer);
            longer = len == 14u ? 21u : 14u;
            if (!SeasonsManager.GetSeasonEnabled(Season.Summer) || !SeasonsManager.GetSeasonEnabled(Season.Winter) || !SeasonsManager.IsWeatherEnabled(Weather.Snow))
                return "summer, winter and snow on in the computer's options False; verdict: SETUP";
            SeasonsManager.ForceRequestSeason(Season.Fall);
            SeasonsManager.SetSeasonLength(Season.Summer, longer);
            SeasonsManager.SetSeasonEnabled(Season.Winter, false);
            SeasonsManager.SetWeatherEnabled(Weather.Snow, false);
            bool home = SeasonsManager.CurrentSeason == Season.Fall && SgoHas(longer) == 3;
            return home ? null : "at home set False; verdict: SETUP";
        }

        // How many of the three settings are those of home.
        static int SgoHas(uint longer)
        {
            return (SeasonsManager.GetSeasonEnabled(Season.Winter) ? 0 : 1) + (SeasonsManager.GetSeasonLength(Season.Summer) == longer ? 1 : 0) + (SeasonsManager.IsWeatherEnabled(Weather.Snow) ? 0 : 1);
        }

        // One town closed and the next one, which has no seasons yet, opened.
        static void SgoNextTown()
        {
            SeasonsManager.Shutdown();
            SeasonsManager.PreWorldStartup();
            SeasonsManager.PostWorldStartup();
        }

        static string SgoOptForce()
        {
            FieldInfo going = typeof(GameStates).GetField("sIsChangingWorlds", kMoAll), trip = typeof(GameStates).GetField("sTravelData", kMoAll);
            if (going == null || trip == null) return "GameStates fields found False; verdict: SETUP";
            object goingWas = going.GetValue(null), tripWas = trip.GetValue(null);
            if ((bool)goingWas || tripWas != null) return "no trip under way False; verdict: SETUP";
            if (GameStates.sEditOtherWorldData != null) return "no other town open in Edit Town False; verdict: SETUP";
            SeasonsManager own = SgoPark();
            if (own == null) return "a town with seasons False; verdict: SETUP";
            try
            {
                uint longer;
                string missing = SgoHomeMade(out longer);
                if (missing != null) return missing;
                // the first trip
                trip.SetValue(null, Activator.CreateInstance(trip.FieldType, true));
                going.SetValue(null, true);
                if (!SgoGoing()) return "on the way True expected, False found; verdict: SETUP";
                SgoNextTown();
                bool winter = SeasonsManager.GetSeasonEnabled(Season.Winter), length = SeasonsManager.GetSeasonLength(Season.Summer) == longer, snow = SeasonsManager.IsWeatherEnabled(Weather.Snow);
                bool free = SeasonsManager.CurrentSeason == Season.Summer;
                // the player changes one there; the next visit finds seasons that are there already
                SeasonsManager.SetSeasonEnabled(Season.Winter, !winter);
                SeasonsManager there = (SeasonsManager)sSgoInst.GetValue(null), again = (SeasonsManager)Activator.CreateInstance(typeof(SeasonsManager), true);
                FieldInfo weather = typeof(SeasonsManager).GetField("mWeatherManager", kMoAll);
                sSgoProg.SetValue(again, sSgoProg.GetValue(there));
                weather.SetValue(again, weather.GetValue(there));
                sSgoLast.SetValue(again, sSgoLast.GetValue(there));
                sSgoInst.SetValue(null, again);
                there.Destroy();
                SeasonsManager.PostWorldStartup();
                bool kept = SeasonsManager.GetSeasonEnabled(Season.Winter) == !winter;
                // home again without a trip, then two towns one after the other in Edit Town; winter is changed in the first of them
                going.SetValue(null, goingWas);
                trip.SetValue(null, tripWas);
                SeasonsManager.Shutdown();
                SeasonsManager.PreWorldStartup();
                missing = SgoHomeMade(out longer);
                if (missing != null) return "for Edit Town: " + missing;
                GameStates.EditOtherWorldData edit = new GameStates.EditOtherWorldData();
                edit.mState = GameStates.EditOtherWorldData.EditOtherWorldState.EditOtherWorld;
                GameStates.sEditOtherWorldData = edit;
                SgoNextTown();
                int first = SgoHas(longer);
                SeasonsManager.SetSeasonEnabled(Season.Winter, !SeasonsManager.GetSeasonEnabled(Season.Winter));
                SgoNextTown();
                int second = SgoHas(longer);
                // from there to the main menu; the next game was itself saved with a town open in Edit Town, and has nothing of this home
                SeasonsManager.Shutdown();
                GameStates.sEditOtherWorldData = null;
                bool held = sSgoHome != null;
                SeasonsManager.PreWorldStartup();
                edit = new GameStates.EditOtherWorldData();
                edit.mState = GameStates.EditOtherWorldData.EditOtherWorldState.EditOtherWorld;
                GameStates.sEditOtherWorldData = edit;
                SeasonsManager.PostWorldStartup();
                int other = SgoHas(longer);
                bool all = !winter && length && !snow && first == 3 && second == 3, none = winter && !length && snow && first == 0 && second == 0;
                return "first visit: winter on " + winter + ", summer as long as at home " + length + ", snow on " + snow + "; begins in its own season " + free
                    + "; changed there and kept on the next visit " + kept + "; opened in Edit Town: settings of home " + first + " of 3, in the next town " + second + " of 3; noted until the main menu " + held + ", in another game after it " + other + " of 3; verdict: "
                    + (!free || !kept || !held || other != 0 ? "UNEXPECTED" : none ? "BROKEN" : all ? "FIXED" : "WRONG");
            }
            finally
            {
                going.SetValue(null, goingWas);
                trip.SetValue(null, tripWas);
                GameStates.sEditOtherWorldData = null;
                SgoUnpark(own);
            }
        }

        static string SgoBackForce()
        {
            const float gone = 4f;
            Type pt = sSgoProg.FieldType, ut = typeof(SeasonsManager).GetNestedType("UpdateData", BindingFlags.NonPublic | BindingFlags.Public);
            FieldInfo part = pt.GetField("mProgress", kMoAll), end = pt.GetField("mExpectedEndTime", kMoAll);
            MethodInfo update = ut == null ? null : pt.GetMethod("Update", kMoAll, null, new Type[] { ut }, null);  // swapinvoke-ok: the Update of a season, which nothing swaps
            if (part == null || end == null || update == null) return "season fields found False; verdict: SETUP";
            SeasonsManager own = SgoPark();
            if (own == null) return "a town with seasons False; verdict: SETUP";
            long clock = SimClock.TicksAdvanced;
            try
            {
                // the saved university town: two days into a fall of seven
                if (!SeasonsManager.Enabled) return "stand-in made False; verdict: SETUP";
                object m = sSgoInst.GetValue(null), p = sSgoProg.GetValue(m);
                // In the first two days of a town the season would begin before the clock does, and the game counts that start wrongly.
                SimClock.TicksAdvanced += SimClock.ConvertToTicks(7f, TimeUnit.Days);
                SeasonsManager.SetSeasonLength(Season.Fall, 7u);
                SeasonsManager.ForceRequestSeason(Season.Fall);
                DateAndTime now = SimClock.CurrentTime();
                sSgoStart.SetValue(p, SimClock.Subtract(now, TimeUnit.Days, 2f));
                end.SetValue(p, SimClock.Subtract((DateAndTime)end.GetValue(p), TimeUnit.Days, 2f));
                part.SetValue(p, 2f / 7f);
                sSgoLast.SetValue(m, now);
                float days = SeasonsManager.DaysElapsed, left = SeasonsManager.ExpectedDaysUntilEndOfSeason, was = (float)part.GetValue(p);
                // SimClockUtils.OnFinishedLoadingSaveGameEventHandler in a university world, then the first round of SeasonsManager.Simulate
                SimClock.TicksAdvanced += SimClock.ConvertToTicks(gone, TimeUnit.Days);
                SeasonsManager.AdjustSeasonTimeValues(gone);
                DateAndTime then = SimClock.CurrentTime();
                float hours = SimClock.ElapsedTime(TimeUnit.Hours, (DateAndTime)sSgoLast.GetValue(m), then);
                update.Invoke(p, new object[] { Activator.CreateInstance(ut, new object[] { then, hours < 0f ? 0f : hours }) });
                float daysNow = SeasonsManager.DaysElapsed, leftNow = SeasonsManager.ExpectedDaysUntilEndOfSeason, isNow = (float)part.GetValue(p);
                bool clean = SeasonsManager.CurrentSeason == Season.Fall && Math.Abs(SimClock.ElapsedTime(TimeUnit.Days, now, then) - gone) < 0.01f && Math.Abs(leftNow - left) < 0.55f;
                bool jump = isNow - was > 0.5f && daysNow - days > 3.5f, still = Math.Abs(isNow - was) < 0.01f && Math.Abs(daysNow - days) < 0.05f;
                return "fall, 4 days skipped, days left as before " + clean + "; part of the season gone " + was.ToString("0.00") + ", on return " + isNow.ToString("0.00") + "; its day moved on by "
                    + (int)Math.Round(daysNow - days) + "; verdict: " + (!clean ? "UNEXPECTED" : jump ? "BROKEN" : still ? "FIXED" : "WRONG");
            }
            finally
            {
                SimClock.TicksAdvanced = clock;
                SgoUnpark(own);
            }
        }

        static readonly string[] kSgoMoonKeys = { "EnableLunarCycle", "EnableLunarPhase", "LunarCycleLength", "LunarPhaseLength" };

        // The moon page with a fixed phase that was fixed before too, applied as OK does: true when the full-moon night still goes on afterwards.
        static bool SgoMoonPage(int before, int now)
        {
            object d = FormatterServices.GetUninitializedObject(typeof(OptionsDialog));
            typeof(OptionsDialog).GetField("mOptionsModel", kMoAll).SetValue(d, Sims3.UI.Responder.Instance.OptionsModel);
            object data = sMoOld.GetValue(d);  // a boxed copy
            sMoData.GetField("mLunarCycleLength", kMoAll).SetValue(data, World.GetLunarCycle() + 1);
            sMoFixed.SetValue(data, true);
            sMoPhase.SetValue(data, before);
            sMoOld.SetValue(d, data);
            sMoPhase.SetValue(data, now);
            sMoNew.SetValue(d, data);
            SgoCall(typeof(OptionsDialog), d, "ApplySeasonChanges")();
            AlarmHandle h = (AlarmHandle)sFnAlarm.GetValue(null);
            return h != AlarmHandle.kInvalidHandle && AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
        }

        static string SgoMoonForce()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP7)) return "Supernatural installed False; verdict: SETUP";
            if (sMoData == null || sMoNew == null || sMoOld == null || sMoFixed == null || sMoPhase == null || sFnAlarm == null || sSgoSunrise == null) return "fields found False; verdict: SETUP";
            if (PlumbBob.SelectedActor == null) return "a selected Sim False; verdict: SETUP";
            uint[] options = new uint[kSgoMoonKeys.Length];
            for (int i = 0; i < options.Length; i++) DeviceConfig.GetOption(kSgoMoonKeys[i], out options[i]);
            int cycle = World.GetLunarCycle(), phase = World.GetLunarPhase(), picks = LunarCycleManager.kNumSimsToBeZombifiedOnFullMoon;
            SgoRun sunrise = (SgoRun)Bind(typeof(SgoRun), null, sSgoSunrise);
            try
            {
                sunrise();  // in case a full-moon night is on
                LunarCycleManager.kNumSimsToBeZombifiedOnFullMoon = 0;  // nobody in town is bitten for the test
                World.ForceLunarPhase(0);  // the moon fixed on full and in force, as EA sets it when a game with that option is loaded (CreateLunarCycle)
                bool full = World.GetLunarPhase() == 0;
                SgoCall(typeof(LunarCycleManager), null, "TriggerLunarEvents")();
                bool begun = (AlarmHandle)sFnAlarm.GetValue(null) != AlarmHandle.kInvalidHandle;
                bool same = SgoMoonPage(0, 0), other = SgoMoonPage(0, 4);
                int now = World.GetLunarPhase();
                return "moon fixed on full and in force " + full + ", its night begun " + begun + "; OK without a change, goes on " + same + "; fixed phase 4 chosen and there at once " + (now == 4) + ", goes on " + other + "; verdict: "
                    + (!full || !begun || !same || now != 4 ? "UNEXPECTED" : other ? "BROKEN" : "FIXED");
            }
            finally
            {
                sunrise();
                LunarCycleManager.kNumSimsToBeZombifiedOnFullMoon = picks;
                for (int i = 0; i < options.Length; i++) DeviceConfig.SetOption(kSgoMoonKeys[i], options[i]);
                World.SetLunarCycle(cycle);
                World.ForceLunarPhase(phase);
                if (options[1] == 0u) World.SetLunarCycle(cycle);  // the normal cycle again; tonight's phase stays as it was and the cycle moves it on the next morning
                DeviceConfig.SaveOptions();  // EA's apply saved the test's choice
            }
        }
    }
}
