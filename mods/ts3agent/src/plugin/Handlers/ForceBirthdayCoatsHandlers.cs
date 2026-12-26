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
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/11300 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sim is made for the test and never enters the world; undo disposes of her.
    public static partial class Handlers
    {
        static void RegisterForceBirthdayCoats()
        {
            Dispatcher.Register("ageupouterwear_force", delegate (Args a) { return FbcRun(a, 0); });
        }

        static readonly string[] kFbcSwitch = { "ageupouterwear" };
        static readonly int[] kFbcWould = { 100000 };
        const BindingFlags kFbcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFbcBase;
        static bool sFbcSet;
        delegate void FbcVoidFn();
        static object FbcGet(object o, Type t, string f) { return t.GetField(f, kFbcAll).GetValue(o); }
        static void FbcSet(object o, Type t, string f, object v) { t.GetField(f, kFbcAll).SetValue(o, v); }
        static Delegate FbcFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFbcAll)); }  // bind-ok: EA's concrete methods

        static SimDescription sFbcSim;
        static int sFbcHad;
        static ResourceKey sFbcCoat;
        static object sFbcTask;
        static bool sFbcBug;
        static string sFbcWhat;
        delegate object FbcStartFn(bool agingDown);

        static string FbcParts(SimOutfit o)
        {
            string s = "";
            if (o != null) foreach (CASPart p in o.Parts) if (p.BodyType == BodyTypes.UpperBody || p.BodyType == BodyTypes.FullBody) s += p.Key.InstanceId.ToString("x") + " ";
            return s.Trim();
        }

        static object FbcRun(Args a, int part)
        {
            RequireLive();
            string sw = kFbcSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FbcUndo(); sFbcSet = true; FbcSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFbcSet; FbcUndo(); return r; }
            if (!sFbcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 100002) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFbcBase = (int[])c.Clone(); FbcTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFbcBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFbcWould[part];
            int would = c[ws] - sFbcBase[ws], fixd = c[ws + 1] - sFbcBase[ws + 1], err = c[ws + 2] - sFbcBase[ws + 2];
            bool bug;
            string detail = FbcRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FbcSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFbcSwitch[part];
            switch (sw)
            {
                case "ageupouterwear":
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP8)) throw new McpException("ageupouterwear_force: Seasons is not installed");
                    sFbcSim = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    sFbcSim.FirstName = "Coat"; sFbcSim.LastName = "Test";
                    Household.NpcHousehold.Add(sFbcSim);
                    if (sFbcSim.GetOutfitCount(OutfitCategories.Outerwear) == 0)
                    {
                        SimBuilder b = new SimBuilder();
                        SimOutfit coat = null;
                        try { OutfitUtils.MakeCategoryOutfitUsingEveryday(b, OutfitCategories.Outerwear, sFbcSim, ref coat); }
                        finally { b.Dispose(); }
                    }
                    sFbcHad = sFbcSim.GetOutfitCount(OutfitCategories.Outerwear);
                    if (sFbcHad == 0) throw new McpException("ageupouterwear_force: the test Sim gets no coat");
                    AgingManager.Singleton.AddSimDescription(sFbcSim);
                    r["coats"] = sFbcHad;
                    break;
                }
            }
        }

        static void FbcTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFbcSwitch[part];
            switch (sw)
            {
                case "ageupouterwear":
                {
                    r["coat"] = FbcParts(sFbcSim.GetOutfit(OutfitCategories.Outerwear, 0));
                    sFbcCoat = sFbcSim.GetOutfit(OutfitCategories.Outerwear, 0).Key;
                    // EA's own build of the clothes for the next age, on its own task; a Sim who is not in the world gets them at once
                    sFbcTask = ((FbcStartFn)Delegate.CreateDelegate(typeof(FbcStartFn), sFbcSim.AgingState, typeof(AgingState).GetMethod("StartSimBuilderTask", kFbcAll, null, new Type[] { typeof(bool) }, null)))(false);  // bind-ok: made at the call, so the hook is met
                    FbcSet(sFbcSim.AgingState, typeof(AgingState), "SimBuilderTask", null);  // else the game's aging stops the task: this Sim has no birthday
                    break;
                }
            }
        }

        static string FbcRead(int part, out bool bug)
        {
            object task = sFbcTask;
            bool aged = sFbcSim.Age != CASAgeGenderFlags.YoungAdult;  // EA has used the clothes and dropped the task already
            if (!aged && (task == null || !(bool)FbcGet(task, typeof(SimBuilderTask), "Done")))
            {
                System.Collections.IDictionary made = task == null ? null : FbcGet(task, typeof(SimBuilderTask), "NewOutfits") as System.Collections.IDictionary;
                throw new McpException("ageupouterwear_force: the clothes are not ready yet: task " + (task == null ? "gone" : "begun " + (FbcGet(task, typeof(SimBuilderTask), "SimBuilder") != null)
                    + ", kinds made " + (made == null ? 0 : made.Count) + ", swap pending " + FbcGet(task, typeof(SimBuilderTask), "SwapPending") + ", alive " + (Simulator.GetProxy(((SimBuilderTask)task).ObjectId) != null)));
            }
            if (!aged && (bool)FbcGet(task, typeof(SimBuilderTask), "Failed")) throw new McpException("ageupouterwear_force: EA's build failed: " + FbcGet(task, typeof(SimBuilderTask), "FailureException"));
            int n = sFbcSim.GetOutfitCount(OutfitCategories.Outerwear);
            sFbcBug = n < sFbcHad;
            sFbcWhat = "coats before the birthday " + sFbcHad + ", after it " + n + (n > 0 ? ", coat " + FbcParts(sFbcSim.GetOutfit(OutfitCategories.Outerwear, 0)) + ", rebuilt " + (sFbcSim.GetOutfit(OutfitCategories.Outerwear, 0).Key != sFbcCoat) : "");
            bug = sFbcBug;
            return sFbcWhat;
        }

        static void FbcUndo()
        {
            if (sFbcSim != null)
            {
                if (sFbcTask != null) { ((SimBuilderTask)sFbcTask).Stop(); sFbcTask = null; }
                if (sFbcSim.AgingState != null) ((FbcVoidFn)FbcFn(typeof(FbcVoidFn), sFbcSim.AgingState, typeof(AgingState), "AbortSimBuilderTask"))();
                if (sFbcSim.Household != null) sFbcSim.Household.Remove(sFbcSim);
                sFbcSim.Dispose();
            }
            sFbcSim = null; sFbcWhat = null; sFbcBug = false; sFbcHad = 0;
            sFbcSet = false; sFbcBase = null;
        }
    }
}
