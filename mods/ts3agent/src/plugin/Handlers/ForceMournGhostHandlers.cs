using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12220 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The dead Sim, his grave and his ghost are made for the test and removed again by undo.
    public static partial class Handlers
    {
        static void RegisterForceMournGhost()
        {
            Dispatcher.Register("mournghosthome_force", delegate (Args a) { return FmgqRun(a, 0); });
            Dispatcher.Register("ghosthomeback_force", delegate (Args a) { return FmgqRun(a, 1); });
        }

        static readonly string[] kFmgqSwitch = { "mournghosthome", "ghosthomeback" };
        static readonly int[] kFmgqWould = { 112400, 112403 };
        const BindingFlags kFmgqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmgqBase;
        static bool sFmgqSet;
        delegate void FmgqVoid();
        static SimDescription sFmgqDead;
        static Urnstone sFmgqStone;
        static bool sFmgqBug;
        static string sFmgqWhat;

        // EA's mourning at this grave, ended: Cleanup is what takes the household away.
        static void FmgqMourn()
        {
            Type t = typeof(Urnstone).GetNestedType("Mourn", kFmgqAll);
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFmgqAll).GetValue(null);
            d.CreateInstance(sFmgqStone, Sim.ActiveActor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Cleanup();
        }

        // A pass of the fix, without the wait after a load.
        static void FmgqStep(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name);
                if (m == null) continue;
                ((FmgqVoid)Delegate.CreateDelegate(typeof(FmgqVoid), m))();  // bind-ok: our own static method
                return;
            }
            throw new McpException("Fixes." + name + " not found (older ts3fixes package)");
        }

        static object FmgqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmgqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmgqUndo(); sFmgqSet = true; FmgqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmgqSet; FmgqUndo(); return r; }
            if (!sFmgqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112405) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmgqBase = (int[])c.Clone(); FmgqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmgqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmgqWould[part];
            int would = c[ws] - sFmgqBase[ws], fixd = c[ws + 1] - sFmgqBase[ws + 1], err = c[ws + 2] - sFmgqBase[ws + 2];
            bool bug;
            string detail = FmgqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmgqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFmgqSwitch[part];
            switch (sw)
            {
                case "mournghosthome":
                {
                    sFmgqDead = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    if (sFmgqDead == null) throw new McpException("no test Sim");
                    sFmgqDead.FirstName = "Test"; sFmgqDead.LastName = "Ghost";
                    sFmgqDead.SetDeathStyle(SimDescription.DeathType.OldAge, false);
                    sFmgqStone = Urnstone.CreateGrave(sFmgqDead, false, true);
                    Sim a = Sim.ActiveActor;
                    if (sFmgqStone == null || a == null) throw new McpException("no grave or no active Sim");
                    if (!GlobalFunctions.PlaceAtGoodLocation(sFmgqStone, new World.FindGoodLocationParams(a.Position), false)) throw new McpException("no place for the grave");
                    if (!sFmgqStone.GhostSpawn(true)) throw new McpException("the ghost did not come out");
                    sFmgqStone.CreateAlarmReturnToGrave(false);
                    break;
                }
                case "ghosthomeback":
                {
                    sFmgqDead = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    if (sFmgqDead == null) throw new McpException("no test Sim");
                    sFmgqDead.FirstName = "Test"; sFmgqDead.LastName = "Ghost";
                    sFmgqDead.SetDeathStyle(SimDescription.DeathType.OldAge, false);
                    sFmgqStone = Urnstone.CreateGrave(sFmgqDead, false, true);
                    Sim a = Sim.ActiveActor;
                    if (sFmgqStone == null || a == null) throw new McpException("no grave or no active Sim");
                    if (!GlobalFunctions.PlaceAtGoodLocation(sFmgqStone, new World.FindGoodLocationParams(a.Position), false)) throw new McpException("no place for the grave");
                    if (!sFmgqStone.GhostSpawn(true)) throw new McpException("the ghost did not come out");
                    sFmgqStone.CreateAlarmReturnToGrave(false);

                    Household.NpcHousehold.Remove(sFmgqDead);
                    if (sFmgqDead.Household != null) throw new McpException("the ghost still has a household");
                    break;
                }
            }
        }

        static void FmgqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmgqSwitch[part];
            switch (sw)
            {
                case "mournghosthome":
                {
                    FmgqMourn();
                    sFmgqBug = sFmgqDead.Household == null;
                    sFmgqWhat = "a Sim has mourned at the grave of a ghost who is out: household of the ghost " + (sFmgqBug ? "none" : "kept");
                    break;
                }
                case "ghosthomeback":
                {
                    FmgqStep("MghMend");
                    sFmgqBug = sFmgqDead.Household == null;
                    sFmgqWhat = "after the pass that follows a load: household of the stranded ghost " + (sFmgqBug ? "none" : "given back");
                    break;
                }
            }
        }

        static string FmgqRead(int part, out bool bug)
        {
            bug = sFmgqBug;
            return sFmgqWhat;
        }

        static void FmgqUndo()
        {
            if (sFmgqDead != null)
            {
                Sim g = sFmgqDead.CreatedSim;
                if (sFmgqDead.Household != null) sFmgqDead.Household.Remove(sFmgqDead);
                if (g != null) g.Destroy();
            }
            if (sFmgqStone != null && !sFmgqStone.HasBeenDestroyed) sFmgqStone.Destroy();  // disposes the description too
            sFmgqDead = null; sFmgqStone = null; sFmgqWhat = null; sFmgqBug = false;
            sFmgqSet = false; sFmgqBase = null;
        }
    }
}
