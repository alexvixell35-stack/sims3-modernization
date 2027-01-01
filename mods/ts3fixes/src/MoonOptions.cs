using System;
using System.Reflection;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // The Options dialog's season and moon page, and the moon icon's tooltip (docs/6701). Three switches, all ON by default. No
    // tuning value changes. Counters: would / fixed / errors. [verified, decompiled] each.
    //   optionsweatherkeep [56020-56022] OptionsDialog.ApplySeasonChanges runs on every OK and re-rolls the weather and the forecast
    //     when any of its settings "changed". Its test for the fixed moon phase compares tonight's real phase with the dropdown, so
    //     with the normal moon cycle it is nearly always true. The temperature unit and the moon settings re-roll it too. The
    //     forecast is now re-rolled only when a season or a kind of weather was changed.
    //   moonlockapply      [56023-56025] choosing the fixed phase that shows tonight does nothing: EA sets the phase only when it
    //     differs from tonight's or from the stored one, and switching the cycle off has just cleared the native lock. The phase is
    //     set whenever the fixed phase was just switched on.
    //   moontooltip        [56026-56028] the moon icon's tooltip counts the days to the full moon, but is rebuilt only when the phase
    //     changes. In a 10-day cycle some phases last two days, and the count is one too high on the second.
    public static partial class Fixes
    {
        const int kMoWeather = 56020, kMoLock = 56023, kMoTip = 56026;
        const BindingFlags kMoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        // the settings that change what weather can come: every SeasonData field except the temperature unit and the moon's
        static readonly string[] kMoSeason = { "mSummerLength", "mSummerEnabled", "mFallLength", "mFallEnabled", "mWinterLength", "mWinterEnabled",
            "mSpringLength", "mSpringEnabled", "mHailEnabled", "mRainEnabled", "mSnowEnabled", "mFogEnabled" };
        static readonly Type sMoData = typeof(OptionsDialog).GetNestedType("SeasonData", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sMoNew = typeof(OptionsDialog).GetField("mNewSeasonData", kMoAll);
        static readonly FieldInfo sMoOld = typeof(OptionsDialog).GetField("mOldSeasonData", kMoAll);
        static readonly FieldInfo sMoFixed = sMoData == null ? null : sMoData.GetField("mLunarPhaseEnabled", kMoAll);
        static readonly FieldInfo sMoPhase = sMoData == null ? null : sMoData.GetField("mLunarPhaseVal", kMoAll);
        static readonly FieldInfo sMoLast = typeof(SimDisplay).GetField("mLastMoonPhase", kMoAll);
        static readonly FieldInfo sMoIcon = typeof(SimDisplay).GetField("mLunarCycleIcon", kMoAll);
        static FieldInfo[] sMoFields;
        static bool sMoKeep;  // true while ApplySeasonChanges runs with no season setting changed

        // One would / fixed count; true when the switch is on.
        static bool MoOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplyMoonOptions()
        {
            bool weather = ShortcutOn("optionsweatherkeep"), moonLock = ShortcutOn("moonlockapply");
            if (weather || moonLock || ShortcutOn("moonoption"))
            {
                string missing = sMoNew == null || sMoOld == null || sMoFixed == null || sMoPhase == null ? "OptionsDialog season data" : "";
                FieldInfo[] fields = new FieldInfo[kMoSeason.Length];
                for (int i = 0; i < fields.Length && missing.Length == 0; i++)
                {
                    fields[i] = sMoData.GetField(kMoSeason[i], kMoAll);
                    if (fields[i] == null) missing = "SeasonData." + kMoSeason[i];
                }
                if (missing.Length > 0) AppliedLog().Add("optionsweatherkeep, moonlockapply, moonoption: not found: " + missing);
                else
                {
                    sMoFields = fields;
                    Patch(typeof(OptionsDialog), "ApplySeasonChanges", Type.EmptyTypes, typeof(MoApplyHook), "SeasonHook", "SeasonOrig");
                    if (weather) Patch(typeof(Sims3.Gameplay.UI.OptionsModel), "ResetWeatherQueue", Type.EmptyTypes, typeof(MoWeatherHook), "ResetHook", "ResetOrig");
                }
            }
            if (ShortcutOn("moontooltip"))
            {
                if (sMoLast == null || sMoIcon == null) AppliedLog().Add("moontooltip: not found: SimDisplay.mLastMoonPhase / mLunarCycleIcon");
                else Patch(typeof(SimDisplay), "OnLunarCycleUpdate", new Type[] { typeof(uint) }, typeof(MoTipHook), "UpdateHook", "UpdateOrig");
            }
        }

        // Pure: must the phase be set by hand? Only when this OK switched the fixed phase on.
        internal static bool MoSetPhase(bool fixedNow, bool fixedBefore) { return fixedNow && !fixedBefore; }

        // Pure: is any season or weather setting different?
        internal static bool MoChanged(object[] now, object[] before)
        {
            for (int i = 0; i < now.Length; i++) if (!now[i].Equals(before[i])) return true;
            return false;
        }

        static object[] MoValues(object data)
        {
            object[] v = new object[sMoFields.Length];
            for (int i = 0; i < v.Length; i++) v[i] = sMoFields[i].GetValue(data);
            return v;
        }

        public class MoApplyHook
        {
            public void SeasonHook()
            {
                SeasonHook_v037();
                SgoMoonChosen();  // moonoption (SeasonsGo.cs, docs/12710)
            }

            // SeasonHook as released in v0.3.7. Frozen.
            public void SeasonHook_v037()
            {
                bool keep = false, set = false;
                int phase = 0;
                try
                {
                    object now = sMoNew.GetValue(this), before = sMoOld.GetValue(this);  // EA's body makes them equal at its end
                    keep = !MoChanged(MoValues(now), MoValues(before));
                    phase = (int)sMoPhase.GetValue(now);
                    set = GameUtils.IsInstalled(ProductVersion.EP7) && MoSetPhase((bool)sMoFixed.GetValue(now), (bool)sMoFixed.GetValue(before));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMoWeather + 2]++; }
                sMoKeep = keep;
                try { SeasonOrig(); }
                finally { sMoKeep = false; }
                if (!set) return;
                try { if (MoOn("moonlockapply", kMoLock)) World.SetLunarPhase(phase); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMoLock + 2]++; }
            }
            public void SeasonOrig() { }
        }

        public class MoWeatherHook
        {
            public void ResetHook()
            {
                if (sMoKeep && MoOn("optionsweatherkeep", kMoWeather)) return;
                ResetOrig();
            }
            public void ResetOrig() { }
        }

        // The text EA's OnLunarCycleUpdate builds for this phase, with today's count.
        static string MoTipText(uint phase)
        {
            string text = Responder.Instance.LocalizationModel.LocalizeString("UI/LunarCycle:MoonString" + (phase + 1));
            int days = World.GetNumDaysUntilFullMoon();
            return days > 0 ? text + "\n" + Responder.Instance.LocalizationModel.LocalizeString("UI/LunarCycle:NextFullMoon", days) : text;
        }

        public class MoTipHook
        {
            public void UpdateHook(uint moonPhase)
            {
                bool same = (uint)sMoLast.GetValue(this) == moonPhase;
                UpdateOrig(moonPhase);
                if (!same) return;  // EA has just built the text
                try
                {
                    Window icon = sMoIcon.GetValue(this) as Window;
                    string text = MoTipText(moonPhase);
                    if (icon != null && icon.TooltipText != text && MoOn("moontooltip", kMoTip)) icon.TooltipText = text;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMoTip + 2]++; }
            }
            public void UpdateOrig(uint moonPhase) { }
        }
    }
}
