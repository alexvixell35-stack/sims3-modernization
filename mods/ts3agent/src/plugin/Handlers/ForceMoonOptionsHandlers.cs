using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using System.Runtime.Serialization;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6701 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   optionsweatherkeep_force: an Options dialog (no window) with the current season settings and no change, the normal moon cycle and
    //                             a fixed-phase dropdown on another phase than tonight's; trigger runs its ApplySeasonChanges, as OK does.
    //                             BROKEN = the weather queue was drawn again.
    //   moonlockapply_force:      the same dialog at 5:00, 2-day cycle, with the fixed phase just switched on and set to tonight's phase;
    //                             the job then moves the clock past sunrise + 2 h. BROKEN = the moon moved on.
    //   moontooltip_force:        the moon icon's tooltip as left by the day before; trigger sends EA's daily update with the same phase.
    //                             BROKEN = the text is still yesterday's.
    // undo puts the option values, the moon cycle and the tooltip back.
    public static partial class Handlers
    {
        static void RegisterForceMoonOptions()
        {
            Dispatcher.Register("optionsweatherkeep_force", delegate (Args a) { return MofRun(a, 0); });
            Dispatcher.Register("moonlockapply_force", delegate (Args a) { return MofRun(a, 1); });
            Dispatcher.Register("moontooltip_force", delegate (Args a) { return MofRun(a, 2); });
        }

        static readonly string[] kMofSwitch = { "optionsweatherkeep", "moonlockapply", "moontooltip" };
        static readonly int[] kMofWould = { 56020, 56023, 56026 };
        const BindingFlags kMofAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sMofBase;
        static bool sMofSet;
        delegate void MofVoid();
        delegate void MofUint(uint v);
        static readonly string[] kMofKeys = { "EnableLunarCycle", "EnableLunarPhase", "LunarCycleLength", "LunarPhaseLength" };
        static uint[] sMofOptions;
        static int sMofCycle, sMofPhase;
        static object sMofDialog;
        static Window sMofIcon;
        static string sMofText, sMofBefore;

        static FieldInfo MofField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kMofAll);
            if (f == null) throw new McpException("force: " + t.Name + "." + name + " not found");
            return f;
        }

        // Every queued weather with its end time: a new draw changes it.
        static string MofQueue()
        {
            object seasons = MofField(typeof(SeasonsManager), "sInstance").GetValue(null);
            if (seasons == null) throw new McpException("optionsweatherkeep_force: Seasons is off");
            object weather = MofField(seasons.GetType(), "mWeatherManager").GetValue(seasons);
            string s = "";
            foreach (object f in (System.Collections.IEnumerable)MofField(weather.GetType(), "mWeatherQueue").GetValue(weather))
                s += MofField(f.GetType(), "mType").GetValue(f) + "@" + ((DateAndTime)MofField(f.GetType(), "mEndTime").GetValue(f)).Ticks + " ";
            return s;
        }

        // An Options dialog without its window, with old and new season data that differ only in the named fields.
        static void MofMakeDialog(int phase, bool fixedNow, bool fixedBefore)
        {
            sMofDialog = FormatterServices.GetUninitializedObject(typeof(OptionsDialog));
            IOptionsModel model = Sims3.UI.Responder.Instance.OptionsModel;
            MofField(typeof(OptionsDialog), "mOptionsModel").SetValue(sMofDialog, model);
            FieldInfo now = MofField(typeof(OptionsDialog), "mNewSeasonData"), old = MofField(typeof(OptionsDialog), "mOldSeasonData");
            object data = now.GetValue(sMofDialog);  // a boxed copy
            Type t = data.GetType();
            MofField(t, "mLunarCycleLength").SetValue(data, World.GetLunarCycle() + 1);
            MofField(t, "mLunarPhaseVal").SetValue(data, phase);
            MofField(t, "mLunarPhaseEnabled").SetValue(data, fixedBefore);
            MofField(t, "mLunarCycleEnabled").SetValue(data, !fixedBefore);
            old.SetValue(sMofDialog, data);
            MofField(t, "mLunarPhaseEnabled").SetValue(data, fixedNow);
            MofField(t, "mLunarCycleEnabled").SetValue(data, !fixedNow);
            now.SetValue(sMofDialog, data);
        }

        static object MofRun(Args a, int part)
        {
            RequireLive();
            string sw = kMofSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { MofUndo(); sMofSet = true; MofSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sMofSet; MofUndo(); return r; }
            if (!sMofSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 56028) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sMofBase = (int[])c.Clone(); MofTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sMofBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kMofWould[part];
            int would = c[ws] - sMofBase[ws], fixd = c[ws + 1] - sMofBase[ws + 1], err = c[ws + 2] - sMofBase[ws + 2];
            bool bug;
            string detail = MofRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void MofSetup(int part, Dictionary<string, object> r)
        {
            string sw = kMofSwitch[part];
            if (part == 2)
            {
                SimDisplay d = MofField(typeof(SimDisplay), "sInstance").GetValue(null) as SimDisplay;
                sMofIcon = d == null ? null : MofField(typeof(SimDisplay), "mLunarCycleIcon").GetValue(d) as Window;
                if (sMofIcon == null) throw new McpException(sw + "_force: no moon icon on screen (Supernatural needed)");
                sMofDialog = d;
                sMofText = sMofIcon.TooltipText;
                sMofIcon.TooltipText = "yesterday's count";
                return;
            }
            sMofCycle = World.GetLunarCycle();
            sMofOptions = new uint[kMofKeys.Length];
            for (int i = 0; i < kMofKeys.Length; i++) DeviceConfig.GetOption(kMofKeys[i], out sMofOptions[i]);
            if (part == 0)
            {
                sMofPhase = World.GetLunarPhase();
                MofMakeDialog((sMofPhase + 1) % 8, false, false);
                return;
            }
            for (int n = 0; SimClock.Hours24 != 5 && n < 24; n++) SimClock.AddOneHour();
            World.SetLunarCycle(0);
            sMofPhase = World.GetLunarPhase();
            r["phase"] = sMofPhase;
            MofMakeDialog(sMofPhase, true, false);
        }

        static void MofTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 2)
            {
                ((MofUint)Delegate.CreateDelegate(typeof(MofUint), sMofDialog, typeof(SimDisplay).GetMethod("OnLunarCycleUpdate", kMofAll)))((uint)MofField(typeof(SimDisplay), "mLastMoonPhase").GetValue(sMofDialog));  // bind-ok: EA's concrete, non-generic method on an instance of its own class (Invoke on a hooked method throws)
                return;
            }
            if (part == 0) sMofBefore = MofQueue();
            ((MofVoid)Delegate.CreateDelegate(typeof(MofVoid), sMofDialog, typeof(OptionsDialog).GetMethod("ApplySeasonChanges", kMofAll)))();  // bind-ok: EA's concrete, non-generic method on an instance of its own class (Invoke on a hooked method throws)
            if (part == 0) r["queue_kept"] = MofQueue() == sMofBefore;
        }

        static string MofRead(int part, out bool bug)
        {
            if (part == 0)
            {
                bug = MofQueue() != sMofBefore;
                return "OK with no change, weather drawn again " + bug;
            }
            if (part == 1)
            {
                int now = World.GetLunarPhase();
                if (SimClock.Hours24 < 9) throw new McpException("moonlockapply_force: read runs after 9:00");
                bug = now != sMofPhase;
                return "fixed phase chosen " + sMofPhase + ", phase the next morning " + now;
            }
            bug = sMofIcon.TooltipText == "yesterday's count";
            return "tooltip still from the day before " + bug;
        }

        static void MofUndo()
        {
            if (sMofIcon != null) sMofIcon.TooltipText = sMofText;
            if (sMofOptions != null)
            {
                for (int i = 0; i < kMofKeys.Length; i++) DeviceConfig.SetOption(kMofKeys[i], sMofOptions[i]);
                DeviceConfig.SaveOptions();
                World.SetLunarCycle(sMofCycle);
                if (sMofOptions[1] != 0) World.SetLunarPhase((int)sMofOptions[3]);
            }
            sMofIcon = null; sMofText = null; sMofBefore = null; sMofOptions = null; sMofDialog = null;
            sMofSet = false; sMofBase = null;
        }
    }
}
