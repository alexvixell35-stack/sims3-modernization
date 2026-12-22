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
            Dispatcher.Register("simbotfullhome_force", delegate (Args a) { return SbfRun(a, 0); });
            Dispatcher.Register("bestfriendarrive_force", delegate (Args a) { return SbfRun(a, 1); });
            Dispatcher.Register("simbotcurefire_force", delegate (Args a) { return SbfRun(a, 2); });
            Dispatcher.Register("simbothum_force", delegate (Args a) { return SbfRun(a, 3); });
            Dispatcher.Register("simbotwalkwater_force", delegate (Args a) { return SbfRun(a, 4); });
            Dispatcher.Register("simbotguards_force", delegate (Args a) { return SbfRun(a, 5); });
            Dispatcher.Register("lovetesterhuman_force", delegate (Args a) { return SbfRun(a, 6); });
        }

        static readonly string[] kSbfSwitch = { "simbotfullhome", "bestfriendarrive", "simbotcurefire", "simbothum", "simbotwalkwater", "simbotguards", "lovetesterhuman" };
        static readonly int[] kSbfWould = { 61060, 61063, 61066, 61069, 61072, 61075, 61078 };
        const BindingFlags kSbfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sSbfBase;
        static bool sSbfSet;

        delegate Sim.WalkStyle SbfStyle(Sim.WalkStyle style, float fDistance);
        delegate bool SbfBool();
        static Household sSbfHome;
        static Sim sSbfMaker, sSbfBot;
        static SimDescription sSbfDesc;
        static LoveTesterMachine sSbfTester;
        static bool sSbfBug;
        static string sSbfWhat;

        static MethodInfo SbfFix(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t != null ? t.GetMethod(name, kSbfAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
        }

        static object SbfRun(Args a, int part)
        {
            RequireLive();
            string sw = kSbfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { SbfUndo(); sSbfSet = true; SbfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sSbfSet; SbfUndo(); return r; }
            if (!sSbfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 61080) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sSbfBase = (int[])c.Clone(); SbfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sSbfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kSbfWould[part];
            int would = c[ws] - sSbfBase[ws], fixd = c[ws + 1] - sSbfBase[ws + 1], err = c[ws + 2] - sSbfBase[ws + 2];
            bool bug;
            string detail = SbfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void SbfSetup(int part, Dictionary<string, object> r)
        {
            sSbfMaker = Sim.ActiveActor;
            if (sSbfMaker == null || !sSbfMaker.IsHuman) { sSbfMaker = null; throw new McpException("the active Sim must be human"); }
            if (part == 0)
            {
                sSbfHome = Household.Create();
                for (int i = 0; i < 8; i++) sSbfHome.Add(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult));
                sSbfMaker = sSbfHome.AllSimDescriptions[0].Instantiate(Vector3.OutOfWorld);
            }
            if (part == 6)
            {
                if (sSbfMaker.OccultManager.CurrentOccultTypes != OccultTypes.None) throw new McpException("lovetesterhuman_force: the active Sim must be an ordinary human");
                foreach (LoveTesterMachine m in Sims3.Gameplay.Queries.GetObjects<LoveTesterMachine>()) if (m != null && !m.HasBeenDestroyed) { sSbfTester = m; break; }
                if (sSbfTester == null) throw new McpException("lovetesterhuman_force: no love tester in the world (the repro's buy_object step buys one)");
                sSbfDesc = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult);
                Household.NpcHousehold.Add(sSbfDesc);
                sSbfDesc.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false);
                if (!sSbfDesc.IsVampire) throw new McpException("no vampire (Late Night is not installed)");
                sSbfBot = sSbfDesc.Instantiate(Vector3.OutOfWorld);
            }
            else
            {
                sSbfBot = OccultFrankenstein.CreateFrankenStein(sSbfMaker, CASAgeGenderFlags.None, true);
                if (sSbfBot == null || !sSbfBot.SimDescription.IsFrankenstein) throw new McpException("no SimBot (Ambitions is not installed)");
                sSbfDesc = sSbfBot.SimDescription;
            }
            if (part == 1)
            {
                if (!sSbfMaker.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) throw new McpException("bestfriendarrive_force: the active household is full");
                Household.NpcHousehold.RemoveSimKeepHousehold(sSbfDesc);
                sSbfMaker.Household.Add(sSbfDesc);
                sSbfDesc.IsNeverSelectable = true;
            }
            if (part == 3 && sSbfBot.OccultManager.LoopingSound == null) throw new McpException("simbothum_force: EA kept no sound");
            r["sim"] = sSbfDesc.FullName;
        }

        static void SbfTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                if (sSbfHome.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) throw new McpException("simbotfullhome_force: the household is not full");
                OccultFrankenstein.AdoptFrankenSim(sSbfMaker, sSbfBot);
                sSbfBug = sSbfDesc.Household == Household.NpcHousehold;
                sSbfWhat = "SimBot still in the service household " + sSbfBug;
            }
            else if (part == 1)
            {
                SbfFix("SbReveal").Invoke(null, new object[] { sSbfBot });
                sSbfBug = sSbfDesc.IsNeverSelectable;
                sSbfWhat = "SimBot of the household cannot be selected " + sSbfBug;
            }
            else if (part == 2)
            {
                sSbfDesc.OccultManager.RemoveOccultType(OccultTypes.Frankenstein);
                sSbfBug = sSbfDesc.TraitManager.HasElement(TraitNames.ImmuneToFire);
                sSbfWhat = "cured SimBot still immune to fire " + sSbfBug;
            }
            else if (part == 3)
            {
                object was = sSbfBot.OccultManager.LoopingSound;
                ((OccultFrankenstein)sSbfBot.OccultManager.GetOccultType(OccultTypes.Frankenstein)).SetupInstantiatedSim(sSbfBot);
                sSbfBug = sSbfBot.OccultManager.LoopingSound == was;
                sSbfWhat = "the hum of the old Sim object is kept " + sSbfBug;
            }
            else if (part == 4)
            {
                SimWalkStyleRules rules = new SimWalkStyleRules(sSbfBot);
                Sim.WalkStyle style = ((SbfStyle)Delegate.CreateDelegate(typeof(SbfStyle), rules, typeof(SimWalkStyleRules).GetMethod("PostProcessWalkStyle", kSbfAll)))(Sim.WalkStyle.ScubaDive, 10f);  // bind-ok: EA's concrete private method
                sSbfBug = style == Sim.WalkStyle.FrankenSimWalk;
                sSbfWhat = "walk style of a diving SimBot " + style;
            }
            else if (part == 5)
            {
                InteractionInstance i = OccultFrankenstein.RepairFrankenstein.Singleton.CreateInstance(sSbfBot, sSbfMaker, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sSbfBug = false;
                try { ((SbfBool)Delegate.CreateDelegate(typeof(SbfBool), i, typeof(OccultFrankenstein.RepairFrankenstein).GetMethod("Run", kSbfAll | BindingFlags.DeclaredOnly)))(); }  // bind-ok: EA's concrete method
                catch (NullReferenceException) { sSbfBug = true; }
                sSbfWhat = "Repair on a SimBot that is awake throws " + sSbfBug;
            }
            else
            {
                Type use = typeof(LoveTesterMachine).GetNestedType("UseWith", kSbfAll);
                InteractionInstance i = ((InteractionDefinition)use.GetField("Singleton", kSbfAll).GetValue(null)).CreateInstance(sSbfTester, sSbfMaker, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                use.GetField("mOtherSim", kSbfAll).SetValue(i, sSbfBot);
                sSbfBug = !((SbfBool)Delegate.CreateDelegate(typeof(SbfBool), i, use.GetMethod("IsOccultWithHighChemistry", kSbfAll)))();  // bind-ok: EA's concrete private method
                sSbfWhat = "human and vampire without high chemistry " + sSbfBug;
            }
        }

        static string SbfRead(int part, out bool bug)
        {
            bug = sSbfBug;
            return sSbfWhat;
        }

        static void SbfUndo()
        {
            if (sSbfDesc != null)
            {
                Household h = sSbfDesc.Household;
                if (sSbfDesc.CreatedSim != null) sSbfDesc.CreatedSim.Destroy();
                if (h != null)
                {
                    h.RemoveSimKeepHousehold(sSbfDesc);
                    if (!h.IsSpecialHousehold && !h.IsActive && h.AllSimDescriptions.Count == 0) h.Destroy();
                }
                sSbfDesc.Dispose();
            }
            if (sSbfHome != null)
            {
                foreach (SimDescription d in new List<SimDescription>(sSbfHome.AllSimDescriptions)) { if (d.CreatedSim != null) d.CreatedSim.Destroy(); sSbfHome.RemoveSimKeepHousehold(d); d.Dispose(); }
                sSbfHome.Destroy();
            }
            sSbfHome = null; sSbfMaker = sSbfBot = null; sSbfDesc = null; sSbfTester = null; sSbfBug = false; sSbfWhat = null;
            sSbfSet = false; sSbfBase = null;
        }
    }
}
