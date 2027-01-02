using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // docs/2326: faults of NRaas Hybrid and Tempest. Nothing here does anything without the mod.
    //   spellfail: Hybrid rolls for a failed spell after it took the wand out of the inventory, and then finds no wand there, so a witch never fails. With a second wand the backfire is rolled on a success.
    //     A fairy allowed to cast witch spells fails whenever they know more than the spell asks for.
    //   spellduel: Hybrid asks both duelists for the level and the strength of a big spell. The duel then ends without a word.
    //   earlyholiday: Tempest never holds a holiday set to day 1 or 2 of a season, which is also where its default falls in a season of 3 days.
    public static partial class Fixes
    {
        static bool sMmTried;
        static Type sMmDuel;
        static FieldInfo sMmWitch;
        static MethodInfo sMmWand, sMmMinLevel, sMmSettings, sMmHolidays, sMmActualDay, sMmSeasonDay;
        static readonly FieldInfo sMmStart = typeof(HolidayManager).GetField("mStartDateTimeOfHoliday", kInstAll);

        static void ApplyModMagic()
        {
            World.OnWorldLoadFinishedEventHandler += MmLoaded;
        }

        static void MmLoaded(object sender, EventArgs e)
        {
            if (sMmTried) return;
            sMmTried = true;
            try { MmHybrid(GameAssembly("NRaasHybrid")); } catch (Exception x) { DiagLine("modmagic hybrid: " + x.Message); }
            try { MmTempest(GameAssembly("NRaasTempest")); } catch (Exception x) { DiagLine("modmagic tempest: " + x.Message); }
        }

        static void MmHybrid(Assembly mod)
        {
            if (mod == null) return;
            const BindingFlags all = kInstAll | BindingFlags.Static;
            Type control = mod.GetType("NRaas.HybridSpace.MagicControls.MagicControl"), witch = mod.GetType("NRaas.HybridSpace.MagicControls.WitchControl"), fairy = mod.GetType("NRaas.HybridSpace.MagicControls.FairyControl");
            MethodInfo roll = witch.GetMethod("IsFailure", kInstAll);
            sMmWand = roll.GetParameters()[1].ParameterType.GetProperty("Wand").GetGetMethod();
            sMmMinLevel = control.GetMethod("GetMinSkillLevel", kInstAll);
            sMmWitch = witch.GetField("sControl", all);
            sMmDuel = mod.GetType("NRaas.HybridSpace.Interactions.SpellcastingDuelEx+Definition");
            if (sMmWand != null && sMmMinLevel != null)
            {
                Patch(witch, "IsFailure", null, typeof(MmWitchHook), "FailHook", "FailOrig");
                Patch(fairy, "IsFailure", null, typeof(MmFairyHook), "FailHook", "FailOrig");
            }
            if (sMmWitch != null && sMmDuel != null) Patch(control, "GetBestControl", null, typeof(MmBestHook), "BestHook", "BestOrig");
        }

        static void MmTempest(Assembly mod)
        {
            if (mod == null) return;
            const BindingFlags all = kInstAll | BindingFlags.Static;
            Type main = mod.GetType("NRaas.Tempest"), settings = mod.GetType("NRaas.TempestSpace.PersistedSettings");
            sMmSettings = main.GetProperty("Settings", all).GetGetMethod(true);
            sMmSeasonDay = main.GetMethod("GetCurrentSeasonDay", all);
            sMmHolidays = settings.GetMethod("GetHolidays", all);
            sMmActualDay = settings.GetMethod("GetActualDay", all);
            Type holidays = mod.GetType("NRaas.TempestSpace.Helpers.HolidayManagerEx");
            if (sMmStart != null && sMmSeasonDay != null && sMmHolidays != null && sMmActualDay != null) Patch(holidays, "CalculateDateTimeOfHoliday", null, typeof(MmHolidayHook), "DayHook", "DayOrig");
        }

        public class MmWitchHook
        {
            public bool FailHook(Sim actor, object proxy, object definition, out bool epicFailure)
            {
                MagicWand wand = ShortcutOn("spellfail") ? sMmWand.Invoke(proxy, null) as MagicWand : null;
                if (wand == null) return FailOrig(actor, proxy, definition, out epicFailure);
                int level = (int)sMmMinLevel.Invoke(this, new object[] { definition });
                bool failed = !RandomUtil.RandomChance(wand.SuccessChance(actor, level, actor.SkillManager.GetSkillLevel(SkillNames.Spellcasting)));
                epicFailure = failed && RandomUtil.RandomChance(wand.EpicFailChance(actor));
                return failed;
            }

            public bool FailOrig(Sim actor, object proxy, object definition, out bool epicFailure) { epicFailure = false; return false; }   // receives the mod's body
        }

        public class MmFairyHook
        {
            public bool FailHook(Sim actor, object proxy, object definition, out bool epicFailure)
            {
                if (!ShortcutOn("spellfail")) return FailOrig(actor, proxy, definition, out epicFailure);
                epicFailure = false;
                return actor.SkillManager.GetSkillLevel(SkillNames.FairyMagic) < (int)sMmMinLevel.Invoke(this, new object[] { definition });
            }

            public bool FailOrig(Sim actor, object proxy, object definition, out bool epicFailure) { epicFailure = false; return false; }   // receives the mod's body
        }

        public class MmBestHook
        {
            public static object BestHook(Sim sim, object definition)
            {
                object control = BestOrig(sim, definition);
                if (control != null || !sMmDuel.IsInstanceOfType(definition) || !sim.SimDescription.IsWitch || !ShortcutOn("spellduel")) return control;
                return sMmWitch.GetValue(null);
            }

            public static object BestOrig(Sim sim, object definition) { return null; }   // receives the mod's body
        }

        // is a holiday of this season set to day 1 or 2? The mod counts a day less than 3 as no day at all
        static bool MmEarly(Season season, out Season which)
        {
            which = season;
            object days = sMmHolidays.Invoke(sMmSettings.Invoke(null, null), new object[] { season });
            foreach (object day in (IEnumerable)days.GetType().GetProperty("Days").GetValue(days, null))
            {
                uint actual = (uint)sMmActualDay.Invoke(null, new object[] { day.GetType().GetProperty("RelativeDay").GetValue(day, null), season });
                if (actual != 1 && actual != 2) continue;
                uint own = (uint)day.GetType().GetMethod("GetActualDay").Invoke(day, new object[] { season });
                if (own != 0 && own <= actual) continue;   // a later version of the mod counts these days right
                which = (Season)day.GetType().GetField("mSeason").GetValue(day);
                return true;
            }
            return false;
        }

        public class MmHolidayHook
        {
            public static void DayHook(HolidayManager ths, ref Season season)
            {
                Season which;
                if (!ShortcutOn("earlyholiday") || !MmEarly(season, out which)) { DayOrig(ths, ref season); return; }
                // the first whole day of the season, worked out as the mod does
                DateAndTime now = SimClock.CurrentTime(), first = SimClock.Subtract(now, TimeUnit.Hours, now.Hour);
                first = SimClock.Subtract(first, TimeUnit.Days, (int)sMmSeasonDay.Invoke(null, null) - 1);
                if (first.Ticks >= now.Ticks) { sMmStart.SetValue(ths, first); season = which; return; }
                DayOrig(ths, ref season);
                DateAndTime start = (DateAndTime)sMmStart.GetValue(ths);
                if (start != DateAndTime.Invalid && start > SeasonsManager.ExpectedEndTime) sMmStart.SetValue(ths, DateAndTime.Invalid);   // day 1 became a day millions of years ahead
            }

            public static void DayOrig(HolidayManager ths, ref Season season) { }   // receives the mod's body
        }
    }
}
