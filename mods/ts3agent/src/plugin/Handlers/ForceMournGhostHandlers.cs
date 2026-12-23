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
            Dispatcher.Register("mournghosthome_force", delegate (Args a) { return FmgRun(a, 0); });
            Dispatcher.Register("ghosthomeback_force", delegate (Args a) { return FmgRun(a, 1); });
        }

        static readonly string[] kFmgSwitch = { "mournghosthome", "ghosthomeback" };
        static readonly int[] kFmgWould = { 112400, 112403 };
        const BindingFlags kFmgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmgBase;
        static bool sFmgSet;
        delegate void FmgVoid();
        static SimDescription sFmgDead;
        static Urnstone sFmgStone;
        static bool sFmgBug;
        static string sFmgWhat;

        // EA's mourning at this grave, ended: Cleanup is what takes the household away.
        static void FmgMourn()
        {
            Type t = typeof(Urnstone).GetNestedType("Mourn", kFmgAll);
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFmgAll).GetValue(null);
            d.CreateInstance(sFmgStone, Sim.ActiveActor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Cleanup();
        }

        // A pass of the fix, without the wait after a load.
        static void FmgStep(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name);
                if (m == null) continue;
                ((FmgVoid)Delegate.CreateDelegate(typeof(FmgVoid), m))();  // bind-ok: our own static method
                return;
            }
            throw new McpException("Fixes." + name + " not found (older ts3fixes package)");
        }

        static object FmgRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmgUndo(); sFmgSet = true; FmgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmgSet; FmgUndo(); return r; }
            if (!sFmgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112405) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmgBase = (int[])c.Clone(); FmgTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmgBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmgWould[part];
            int would = c[ws] - sFmgBase[ws], fixd = c[ws + 1] - sFmgBase[ws + 1], err = c[ws + 2] - sFmgBase[ws + 2];
            bool bug;
            string detail = FmgRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmgSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFmgSwitch[part];
            switch (sw)
            {
                case "mournghosthome":
                {
                    sFmgDead = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    if (sFmgDead == null) throw new McpException("no test Sim");
                    sFmgDead.FirstName = "Test"; sFmgDead.LastName = "Ghost";
                    sFmgDead.SetDeathStyle(SimDescription.DeathType.OldAge, false);
                    sFmgStone = Urnstone.CreateGrave(sFmgDead, false, true);
                    Sim a = Sim.ActiveActor;
                    if (sFmgStone == null || a == null) throw new McpException("no grave or no active Sim");
                    if (!GlobalFunctions.PlaceAtGoodLocation(sFmgStone, new World.FindGoodLocationParams(a.Position), false)) throw new McpException("no place for the grave");
                    if (!sFmgStone.GhostSpawn(true)) throw new McpException("the ghost did not come out");
                    sFmgStone.CreateAlarmReturnToGrave(false);
                    break;
                }
                case "ghosthomeback":
                {
                    sFmgDead = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    if (sFmgDead == null) throw new McpException("no test Sim");
                    sFmgDead.FirstName = "Test"; sFmgDead.LastName = "Ghost";
                    sFmgDead.SetDeathStyle(SimDescription.DeathType.OldAge, false);
                    sFmgStone = Urnstone.CreateGrave(sFmgDead, false, true);
                    Sim a = Sim.ActiveActor;
                    if (sFmgStone == null || a == null) throw new McpException("no grave or no active Sim");
                    if (!GlobalFunctions.PlaceAtGoodLocation(sFmgStone, new World.FindGoodLocationParams(a.Position), false)) throw new McpException("no place for the grave");
                    if (!sFmgStone.GhostSpawn(true)) throw new McpException("the ghost did not come out");
                    sFmgStone.CreateAlarmReturnToGrave(false);

                    Household.NpcHousehold.Remove(sFmgDead);
                    if (sFmgDead.Household != null) throw new McpException("the ghost still has a household");
                    break;
                }
            }
        }

        static void FmgTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmgSwitch[part];
            switch (sw)
            {
                case "mournghosthome":
                {
                    FmgMourn();
                    sFmgBug = sFmgDead.Household == null;
                    sFmgWhat = "a Sim has mourned at the grave of a ghost who is out: household of the ghost " + (sFmgBug ? "none" : "kept");
                    break;
                }
                case "ghosthomeback":
                {
                    FmgStep("MghMend");
                    sFmgBug = sFmgDead.Household == null;
                    sFmgWhat = "after the pass that follows a load: household of the stranded ghost " + (sFmgBug ? "none" : "given back");
                    break;
                }
            }
        }

        static string FmgRead(int part, out bool bug)
        {
            bug = sFmgBug;
            return sFmgWhat;
        }

        static void FmgUndo()
        {
            if (sFmgDead != null)
            {
                Sim g = sFmgDead.CreatedSim;
                if (sFmgDead.Household != null) sFmgDead.Household.Remove(sFmgDead);
                if (g != null) g.Destroy();
            }
            if (sFmgStone != null && !sFmgStone.HasBeenDestroyed) sFmgStone.Destroy();  // disposes the description too
            sFmgDead = null; sFmgStone = null; sFmgWhat = null; sFmgBug = false;
            sFmgSet = false; sFmgBase = null;
        }
    }
}
