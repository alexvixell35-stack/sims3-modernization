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
using Sims3.UI.Hud;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/7202 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   simbotfullhome_force:   a Sim with a household of eight makes a SimBot; EA's AdoptFrankenSim. BROKEN = it stays in the service household.
    //   bestfriendarrive_force: a SimBot in the active household that is hidden and has no introduction queued; the fix's own last step. BROKEN = hidden.
    //   simbotcurefire_force:   a SimBot is cured. BROKEN = still immune to fire.
    //   simbothum_force:        EA's SetupInstantiatedSim for a SimBot whose hum is kept from before. BROKEN = the old sound is kept.
    //   simbotwalkwater_force:  EA's PostProcessWalkStyle for a SimBot that dives. BROKEN = FrankenSimWalk.
    //   simbotguards_force:     EA's Repair on a SimBot that is not shut down. BROKEN = it throws.
    //   lovetesterhuman_force:  the love tester's occult test for a human and a vampire. BROKEN = no high chemistry.
    // undo destroys everybody who was made.
    public static partial class Handlers
    {
        static void RegisterForceSimBots()
        {
            Dispatcher.Register("simbotfullhome_force", delegate (Args a) { return SbfqRun(a, 0); });
            Dispatcher.Register("bestfriendarrive_force", delegate (Args a) { return SbfqRun(a, 1); });
            Dispatcher.Register("simbotcurefire_force", delegate (Args a) { return SbfqRun(a, 2); });
            Dispatcher.Register("simbothum_force", delegate (Args a) { return SbfqRun(a, 3); });
            Dispatcher.Register("simbotwalkwater_force", delegate (Args a) { return SbfqRun(a, 4); });
            Dispatcher.Register("simbotguards_force", delegate (Args a) { return SbfqRun(a, 5); });
            Dispatcher.Register("lovetesterhuman_force", delegate (Args a) { return SbfqRun(a, 6); });
        }

        static readonly string[] kSbfqSwitch = { "simbotfullhome", "bestfriendarrive", "simbotcurefire", "simbothum", "simbotwalkwater", "simbotguards", "lovetesterhuman" };
        static readonly int[] kSbfqWould = { 61060, 61063, 61066, 61069, 61072, 61075, 61078 };
        const BindingFlags kSbfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sSbfqBase;
        static bool sSbfqSet;

        delegate Sim.WalkStyle SbfqStyle(Sim.WalkStyle style, float fDistance);
        delegate bool SbfqBool();
        static Household sSbfqHome;
        static Sim sSbfqMaker, sSbfqBot;
        static SimDescription sSbfqDesc;
        static LoveTesterMachine sSbfqTester;
        static bool sSbfqBug;
        static string sSbfqWhat;

        static MethodInfo SbfqFix(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t != null ? t.GetMethod(name, kSbfqAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
        }

        static object SbfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kSbfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { SbfqUndo(); sSbfqSet = true; SbfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sSbfqSet; SbfqUndo(); return r; }
            if (!sSbfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 61080) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sSbfqBase = (int[])c.Clone(); SbfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sSbfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kSbfqWould[part];
            int would = c[ws] - sSbfqBase[ws], fixd = c[ws + 1] - sSbfqBase[ws + 1], err = c[ws + 2] - sSbfqBase[ws + 2];
            bool bug;
            string detail = SbfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void SbfqSetup(int part, Dictionary<string, object> r)
        {
            sSbfqMaker = Sim.ActiveActor;
            if (sSbfqMaker == null || !sSbfqMaker.IsHuman) { sSbfqMaker = null; throw new McpException("the active Sim must be human"); }
            if (part == 0)
            {
                sSbfqHome = Household.Create();
                for (int i = 0; i < 8; i++) sSbfqHome.Add(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult));
                sSbfqMaker = sSbfqHome.AllSimDescriptions[0].Instantiate(Vector3.OutOfWorld);
            }
            if (part == 6)
            {
                if (sSbfqMaker.OccultManager.CurrentOccultTypes != OccultTypes.None) throw new McpException("lovetesterhuman_force: the active Sim must be an ordinary human");
                foreach (LoveTesterMachine m in Sims3.Gameplay.Queries.GetObjects<LoveTesterMachine>()) if (m != null && !m.HasBeenDestroyed) { sSbfqTester = m; break; }
                if (sSbfqTester == null) throw new McpException("lovetesterhuman_force: no love tester in the world (the repro's buy_object step buys one)");
                sSbfqDesc = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult);
                Household.NpcHousehold.Add(sSbfqDesc);
                sSbfqDesc.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false);
                if (!sSbfqDesc.IsVampire) throw new McpException("no vampire (Late Night is not installed)");
                sSbfqBot = sSbfqDesc.Instantiate(Vector3.OutOfWorld);
            }
            else
            {
                sSbfqBot = OccultFrankenstein.CreateFrankenStein(sSbfqMaker, CASAgeGenderFlags.None, true);
                if (sSbfqBot == null || !sSbfqBot.SimDescription.IsFrankenstein) throw new McpException("no SimBot (Ambitions is not installed)");
                sSbfqDesc = sSbfqBot.SimDescription;
            }
            if (part == 1)
            {
                if (!sSbfqMaker.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) throw new McpException("bestfriendarrive_force: the active household is full");
                Household.NpcHousehold.RemoveSimKeepHousehold(sSbfqDesc);
                sSbfqMaker.Household.Add(sSbfqDesc);
                sSbfqDesc.IsNeverSelectable = true;
            }
            if (part == 3 && sSbfqBot.OccultManager.LoopingSound == null) throw new McpException("simbothum_force: EA kept no sound");
            r["sim"] = sSbfqDesc.FullName;
        }

        static void SbfqTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                if (sSbfqHome.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) throw new McpException("simbotfullhome_force: the household is not full");
                OccultFrankenstein.AdoptFrankenSim(sSbfqMaker, sSbfqBot);
                sSbfqBug = sSbfqDesc.Household == Household.NpcHousehold;
                sSbfqWhat = "SimBot still in the service household " + sSbfqBug;
            }
            else if (part == 1)
            {
                SbfqFix("SbReveal").Invoke(null, new object[] { sSbfqBot });
                sSbfqBug = sSbfqDesc.IsNeverSelectable;
                sSbfqWhat = "SimBot of the household cannot be selected " + sSbfqBug;
            }
            else if (part == 2)
            {
                sSbfqDesc.OccultManager.RemoveOccultType(OccultTypes.Frankenstein);
                sSbfqBug = sSbfqDesc.TraitManager.HasElement(TraitNames.ImmuneToFire);
                sSbfqWhat = "cured SimBot still immune to fire " + sSbfqBug;
            }
            else if (part == 3)
            {
                object was = sSbfqBot.OccultManager.LoopingSound;
                ((OccultFrankenstein)sSbfqBot.OccultManager.GetOccultType(OccultTypes.Frankenstein)).SetupInstantiatedSim(sSbfqBot);
                sSbfqBug = sSbfqBot.OccultManager.LoopingSound == was;
                sSbfqWhat = "the hum of the old Sim object is kept " + sSbfqBug;
            }
            else if (part == 4)
            {
                SimWalkStyleRules rules = new SimWalkStyleRules(sSbfqBot);
                Sim.WalkStyle style = ((SbfqStyle)Delegate.CreateDelegate(typeof(SbfqStyle), rules, typeof(SimWalkStyleRules).GetMethod("PostProcessWalkStyle", kSbfqAll)))(Sim.WalkStyle.ScubaDive, 10f);  // bind-ok: EA's concrete private method
                sSbfqBug = style == Sim.WalkStyle.FrankenSimWalk;
                sSbfqWhat = "walk style of a diving SimBot " + style;
            }
            else if (part == 5)
            {
                InteractionInstance i = OccultFrankenstein.RepairFrankenstein.Singleton.CreateInstance(sSbfqBot, sSbfqMaker, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sSbfqBug = false;
                try { ((SbfqBool)Delegate.CreateDelegate(typeof(SbfqBool), i, typeof(OccultFrankenstein.RepairFrankenstein).GetMethod("Run", kSbfqAll | BindingFlags.DeclaredOnly)))(); }  // bind-ok: EA's concrete method
                catch (NullReferenceException) { sSbfqBug = true; }
                sSbfqWhat = "Repair on a SimBot that is awake throws " + sSbfqBug;
            }
            else
            {
                Type use = typeof(LoveTesterMachine).GetNestedType("UseWith", kSbfqAll);
                InteractionInstance i = ((InteractionDefinition)use.GetField("Singleton", kSbfqAll).GetValue(null)).CreateInstance(sSbfqTester, sSbfqMaker, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                use.GetField("mOtherSim", kSbfqAll).SetValue(i, sSbfqBot);
                sSbfqBug = !((SbfqBool)Delegate.CreateDelegate(typeof(SbfqBool), i, use.GetMethod("IsOccultWithHighChemistry", kSbfqAll)))();  // bind-ok: EA's concrete private method
                sSbfqWhat = "human and vampire without high chemistry " + sSbfqBug;
            }
        }

        static string SbfqRead(int part, out bool bug)
        {
            bug = sSbfqBug;
            return sSbfqWhat;
        }

        static void SbfqUndo()
        {
            if (sSbfqDesc != null)
            {
                Household h = sSbfqDesc.Household;
                if (sSbfqDesc.CreatedSim != null) sSbfqDesc.CreatedSim.Destroy();
                if (h != null)
                {
                    h.RemoveSimKeepHousehold(sSbfqDesc);
                    if (!h.IsSpecialHousehold && !h.IsActive && h.AllSimDescriptions.Count == 0) h.Destroy();
                }
                sSbfqDesc.Dispose();
            }
            if (sSbfqHome != null)
            {
                foreach (SimDescription d in new List<SimDescription>(sSbfqHome.AllSimDescriptions)) { if (d.CreatedSim != null) d.CreatedSim.Destroy(); sSbfqHome.RemoveSimKeepHousehold(d); d.Dispose(); }
                sSbfqHome.Destroy();
            }
            sSbfqHome = null; sSbfqMaker = sSbfqBot = null; sSbfqDesc = null; sSbfqTester = null; sSbfqBug = false; sSbfqWhat = null;
            sSbfqSet = false; sSbfqBase = null;
        }
    }
}
