using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros for docs/12216 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The active Sim's marks are changed for the test and put back; genderprefkeep makes a real trip per arm (op do on the trip).
    public static partial class Handlers
    {
        static void RegisterForceTripLoss()
        {
            Dispatcher.Register("genderprefkeep_force", delegate (Args a) { return FtlRun(a, 0); });
        }

        static readonly string[] kFtlSwitch = { "genderprefkeep" };
        static readonly int[] kFtlWould = { 113900 };
        const BindingFlags kFtlAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtlBase;
        static bool sFtlSet;
        delegate void FtlVoid();
        static bool sFtlBug;
        static string sFtlWhat;
        static ulong sFtlId;
        static int sFtlOldW, sFtlOldM;
        static bool sFtlOldAdopted, sFtlOldCas;
        static TraitNames sFtlTrait;
        static string sFtlTrip;
        static FieldInfo FtlF(string name) { return typeof(SimDescription).GetField(name, kFtlAll); }
        static FieldInfo FtlTrained() { return typeof(TraitManager).GetField("mTrainedTraits", kFtlAll); }
        static string FtlState(SimDescription d)
        {
            return "women " + FtlF("mGenderPreferenceFemale").GetValue(d) + ", men " + FtlF("mGenderPreferenceMale").GetValue(d) + ", adopted " + d.WasAdopted
                + ", born in game " + !d.WasCasCreated + ", trained mark " + d.TraitManager.HasTraitBeenTrained(sFtlTrait);
        }

        // What happens on the trip: one step of EA's towards men (+2, and -1 for women).
        static object FtlDo(string what, Dictionary<string, object> r)
        {
            SimDescription d = SimDescription.Find(sFtlId);
            if (d == null || !GameUtils.IsAnyTravelBasedWorld()) throw new McpException("the Sim is not on a trip");
            string before = FtlState(d);
            ((FtlVoid)Delegate.CreateDelegate(typeof(FtlVoid), d, typeof(SimDescription).GetMethod("InternalIncreaseGenderPreferenceMale", kFtlAll)))();  // bind-ok: EA's concrete method
            sFtlTrip = "on arrival " + before;
            r["trip"] = sFtlTrip;
            return r;
        }

        static object FtlRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtlSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtlUndo(); sFtlSet = true; FtlSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtlSet; FtlUndo(); return r; }
            if (!sFtlSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 113902) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtlBase = (int[])c.Clone(); FtlTrigger(part, r); return r; }
            if (op == "do") return FtlDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFtlBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtlWould[part];
            int would = c[ws] - sFtlBase[ws], fixd = c[ws + 1] - sFtlBase[ws + 1], err = c[ws + 2] - sFtlBase[ws + 2];
            bool bug;
            string detail = FtlRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtlSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtlSwitch[part];
            switch (sw)
            {
                case "genderprefkeep":
                {
                    Sim a = Sim.ActiveActor;
                    if (a == null) throw new McpException("no active Sim");
                    if (GameUtils.IsAnyTravelBasedWorld()) throw new McpException("not at home");
                    SimDescription d = a.SimDescription;
                    sFtlId = d.SimDescriptionId;
                    sFtlOldW = (int)FtlF("mGenderPreferenceFemale").GetValue(d);
                    sFtlOldM = (int)FtlF("mGenderPreferenceMale").GetValue(d);
                    sFtlOldAdopted = d.WasAdopted;
                    sFtlOldCas = d.WasCasCreated;
                    sFtlTrait = TraitNames.Unknown;
                    foreach (Trait t in d.TraitManager.List) if (!t.IsHidden && !t.IsReward) { sFtlTrait = t.Guid; break; }
                    if (sFtlTrait == TraitNames.Unknown) throw new McpException("the active Sim has no trait");
                    FtlF("mGenderPreferenceFemale").SetValue(d, 4);
                    FtlF("mGenderPreferenceMale").SetValue(d, -2);
                    d.WasAdopted = true;
                    d.WasCasCreated = false;
                    FtlTrained().SetValue(d.TraitManager, new List<TraitNames>(new TraitNames[] { sFtlTrait }));
                    sFtlTrip = "no step";
                    break;
                }
            }
        }

        static void FtlTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtlSwitch[part];
            switch (sw)
            {
                case "genderprefkeep":
                {
                    SimDescription d = SimDescription.Find(sFtlId);
                    r["home"] = FtlState(d);
                    break;
                }
            }
        }

        static string FtlRead(int part, out bool bug)
        {
            switch (kFtlSwitch[part])
            {
                case "genderprefkeep":
                {
                    SimDescription d = SimDescription.Find(sFtlId);
                    if (d == null || GameUtils.IsAnyTravelBasedWorld()) throw new McpException("the Sim is not back home");
                    if (sFtlTrip == "no step") throw new McpException("nothing was changed on the trip");
                    sFtlBug = (int)FtlF("mGenderPreferenceFemale").GetValue(d) != 3 || (int)FtlF("mGenderPreferenceMale").GetValue(d) != 0 || !d.WasAdopted || d.WasCasCreated || !d.TraitManager.HasTraitBeenTrained(sFtlTrait);
                    sFtlWhat = "set out with women 4, men -2 and all marks, " + sFtlTrip + "; one step towards men there; back home " + FtlState(d) + " (right: women 3, men 0, all True)";
                    break;
                }
            }
            bug = sFtlBug;
            return sFtlWhat;
        }

        static void FtlUndo()
        {
            SimDescription d = sFtlId == 0 ? null : SimDescription.Find(sFtlId);
            if (d != null)
            {
                FtlF("mGenderPreferenceFemale").SetValue(d, sFtlOldW);
                FtlF("mGenderPreferenceMale").SetValue(d, sFtlOldM);
                d.WasAdopted = sFtlOldAdopted;
                d.WasCasCreated = sFtlOldCas;
                FtlTrained().SetValue(d.TraitManager, null);
            }
            sFtlId = 0;
            sFtlBug = false; sFtlWhat = null;
            sFtlSet = false; sFtlBase = null;
        }
    }
}
